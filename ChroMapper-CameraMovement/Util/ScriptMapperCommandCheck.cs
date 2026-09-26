using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ScriptMapper.Core;
using ScriptMapper.Core.Abstractions;

namespace ChroMapper_CameraMovement.Util
{
    internal sealed class CommandDraft
    {
        internal ScriptMapperInput Input;
        internal Bookmark[] Bookmarks;
        internal int TargetIndex;
        internal sealed class Bookmark { internal double Beat; internal string Command; }
        internal Bookmark Target => Bookmarks[TargetIndex];
        internal double? EndBeat => TargetIndex + 1 < Bookmarks.Length ? (double?)Bookmarks[TargetIndex + 1].Beat : null;
        internal static double EffectiveBeat(double beat) => beat <= 1 ? 0 : beat;

        internal static CommandDraft Capture(int targetIndex, float beat, string text)
        {
            var input = ScriptMapperInput.CaptureDraft(targetIndex, beat, text, out var index);
            return FromInput(input, index);
        }
        internal static CommandDraft FromInput(ScriptMapperInput input, int index)
        {
            var map = JObject.Parse(input.MapJson);
            var bookmarks = map["_customData"]?["_bookmarks"] as JArray ?? map["customData"]?["bookmarks"] as JArray ?? map["_bookmarks"] as JArray;
            if ((bookmarks == null || bookmarks.Count == 0) && input.BookmarkJson != null)
                bookmarks = JObject.Parse(input.BookmarkJson)["bookmarks"] as JArray;
            if (bookmarks == null || index < 0 || index >= bookmarks.Count)
                throw new InvalidOperationException("The draft bookmark could not be found in the generation input.");
            return new CommandDraft { Input = input, TargetIndex = index, Bookmarks = bookmarks.Select(b => new Bookmark {
                Beat = (double)(b["_time"] ?? b["b"] ?? b["beat"]),
                Command = (string)(b["_name"] ?? b["n"] ?? b["text"])
            }).ToArray() };
        }
        internal string Location(double? beat, string command)
        {
            if (!beat.HasValue) return "Input / generation context";
            var matches = Enumerable.Range(0, Bookmarks.Length).Where(i =>
                (Bookmarks[i].Beat == beat.Value || EffectiveBeat(Bookmarks[i].Beat) == beat.Value) && Bookmarks[i].Command == command).ToArray();
            string number = matches.Length == 1 ? "#" + (matches[0] + 1) : "(expanded command)";
            return "Bookmark " + number + " | BEAT " + beat.Value.ToString("0.####", CultureInfo.InvariantCulture);
        }
        internal bool IsOther(double? beat, string command) => beat.HasValue &&
            (EffectiveBeat(Target.Beat) != EffectiveBeat(beat.Value) || Target.Command != command);
    }

    internal sealed class CommandCheckResult
    {
        internal string Status, Details, Json;
        internal double Start, End;
        internal double[] BookmarkTimes;
        internal bool Valid, Warning;
        internal CommandDraft Draft;
        internal CommandPreviewRange Range(int before, int after) =>
            Draft == null ? null : new CommandPreviewRange(Draft, BookmarkTimes, before, after);
    }

    internal sealed class CommandPreviewRange
    {
        internal readonly int Before, After, FirstIndex, LastIndex;
        internal readonly double StartBeat, Start, End;
        internal readonly double? EndBeat;
        internal bool Playable => Start >= 0 && End <= float.MaxValue && (float)End > (float)Start;
        internal CommandPreviewRange(CommandDraft draft, double[] times, int before, int after)
        {
            Before = Math.Max(0, Math.Min(before, draft.TargetIndex));
            After = Math.Max(0, Math.Min(after, draft.Bookmarks.Length - draft.TargetIndex - 1));
            FirstIndex = draft.TargetIndex - Before;
            LastIndex = draft.TargetIndex + After;
            StartBeat = draft.Bookmarks[FirstIndex].Beat;
            EndBeat = LastIndex + 1 < draft.Bookmarks.Length ? (double?)draft.Bookmarks[LastIndex + 1].Beat : null;
            bool hasTimes = times != null && times.Length == draft.Bookmarks.Length + 1;
            Start = hasTimes ? times[FirstIndex] : double.NaN;
            End = hasTimes ? times[LastIndex + 1] : double.NaN;
        }
    }

    internal static class ScriptMapperCommandCheck
    {
        private sealed class CheckLogger : ILogger
        {
            internal ScriptMapperService Mapper;
            internal readonly List<string> Issues = new List<string>();
            internal CommandDraft Draft;
            internal bool Other;
            private void Issue(string message) {
                Other |= Draft.IsOther(Mapper.CurrentBookmarkGrid, Mapper.CurrentBookmarkCommand);
                if (Issues.Count < 200) Issues.Add(Draft.Location(Mapper.CurrentBookmarkGrid, Mapper.CurrentBookmarkCommand) +
                    "\n" + message + "\nCommand: " + Mapper.CurrentBookmarkCommand);
            }
            public void Log(string message) { }
            public void LogDebug(string message) { }
            public void LogWarning(string message) => Issue(message);
            public void LogError(string message) => Issue(message);
        }
        internal static async Task<CommandCheckResult> Run(CommandDraft draft, CancellationToken token)
        {
            var result = new CommandCheckResult { Draft = draft };
            var logger = new CheckLogger { Draft = draft };
            var mapper = new ScriptMapperService(logger); logger.Mapper = mapper;
            ScriptMapperSnapshot snapshot = null;
            try {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(draft.Target.Command)) throw new ArgumentException("Enter a command. An empty bookmark cannot be applied.");
                using (ScriptMapperDiagnosticTrace.Stage("freeze input")) snapshot = draft.Input.Freeze(out _);
                var generationTimer = System.Diagnostics.Stopwatch.StartNew();
                ScriptMapperDiagnosticTrace.Write("BEGIN generate bookmarks=" + draft.Bookmarks.Length);
                var output = await mapper.MapSnapshotAsync(snapshot, token).ConfigureAwait(false);
                ScriptMapperDiagnosticTrace.Write("END generate ms=" + generationTimer.ElapsedMilliseconds + " movements=" + output.Movements.Count);
                token.ThrowIfCancellationRequested();
                if (output.Movements.Count == 0) throw new InvalidOperationException("No camera movements were generated.");
                using (ScriptMapperDiagnosticTrace.Stage("serialize output")) result.Json = JsonConvert.SerializeObject(output);
                // Keep only boundary times; a range change must not regenerate random/connected commands.
                var times = new double[draft.Bookmarks.Length + 1];
                var sameBeat = new Dictionary<double, double>();
                for (int i = 0; i < draft.Bookmarks.Length; i++) {
                    token.ThrowIfCancellationRequested();
                    double beat = CommandDraft.EffectiveBeat(draft.Bookmarks[i].Beat);
                    if (!sameBeat.TryGetValue(beat, out var time))
                        sameBeat[beat] = time = mapper.GetOutputTimeAtGrid(beat);
                    times[i] = time;
                }
                token.ThrowIfCancellationRequested();
                times[times.Length - 1] = output.Movements.Sum(m => m.Duration);
                result.BookmarkTimes = times;
                result.Start = times[draft.TargetIndex];
                result.End = times[draft.TargetIndex + 1];
                result.Warning = logger.Issues.Count > 0;
                result.Valid = !result.Warning;
                result.Status = result.Warning ? (logger.Other ? "Warning · see other bookmarks" : "Warning") : "Valid";
                result.Details = result.Warning ? string.Join("\n\n", logger.Issues) : "C# generation succeeded without warnings.\n" +
                    draft.Location(draft.Target.Beat, draft.Target.Command) + "\n" + draft.Target.Command;
            }
            catch (OperationCanceledException) { ScriptMapperDiagnosticTrace.Write("generation cancelled"); throw; }
            catch (Exception e) {
                ScriptMapperDiagnosticTrace.Error("generation failed", e);
                result.Status = draft.IsOther(mapper.CurrentBookmarkGrid, mapper.CurrentBookmarkCommand)
                    ? "Blocked by " + draft.Location(mapper.CurrentBookmarkGrid, mapper.CurrentBookmarkCommand) : "Error";
                result.Details = draft.Location(mapper.CurrentBookmarkGrid, mapper.CurrentBookmarkCommand) + "\n" +
                    e.ToString() + "\nCommand: " + mapper.CurrentBookmarkCommand +
                    (logger.Issues.Count > 0 ? "\n\n" + string.Join("\n\n", logger.Issues) : "");
            }
            finally { if (snapshot != null) draft.Input.RecordReads(snapshot); }
            return result;
        }
    }
}
