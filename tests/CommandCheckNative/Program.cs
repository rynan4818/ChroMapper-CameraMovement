using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Beatmap.Base;
using Beatmap.Base.Customs;
using ChroMapper_CameraMovement.Util;
using ChroMapper_CameraMovement.CameraPlus;
using ChroMapper_CameraMovement.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ScriptMapper.Core;
using UnityEngine;

class Program
{
    static int checks;
    static readonly string Scratch = Path.Combine(Path.GetTempPath(), "CommandCheck-" + Guid.NewGuid().ToString("N"));
    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    static int Main(string[] args)
    {
        try {
            typeof(Options).GetField("instance", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, new Options());
            PreviewRangeUiChecks.OutputDirectory = args.FirstOrDefault();
            OptionsPersistenceChecks.Run(Check, Scratch);
            MovementOptionsPersistenceChecks.Run(Check, Scratch);
            foreach (int version in new[] { 2, 3, 4 }) { Setup(version); LinkedEventChecks(); HostChecks(version); PreviewRanges(); }
            Setup(3); Diagnostics(); ContextCommands(); Scheduling(); CommandCheckSessionChecks.Run(Check, Scratch); CameraIsolation(); CameraPlaybackChecks.Run(Check); ControllerPreviewChecks.Run(Check); AvatarPoseChecks.Run(Check); UiChecks.Run(Check);
            Console.WriteLine("PASS command/native checks=" + checks); return 0;
        } catch (Exception e) { Console.WriteLine(e); return 1; }
        finally {
            if (Directory.Exists(Scratch) && Path.GetDirectoryName(Scratch) == Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar) && Path.GetFileName(Scratch).StartsWith("CommandCheck-")) Directory.Delete(Scratch, true);
        }
    }
    static CommandCheckResult Run(CommandDraft draft) => ScriptMapperCommandCheck.Run(draft, CancellationToken.None).GetAwaiter().GetResult();
    sealed class QuietLog : ScriptMapper.Core.Abstractions.ILogger {
        public void Log(string text) { } public void LogDebug(string text) { }
        public void LogWarning(string text) { } public void LogError(string text) { }
    }
    static string Generate(ScriptMapperInput input) => JsonConvert.SerializeObject(new ScriptMapperService(new QuietLog()).MapSnapshotAsync(input.Freeze(out _)).GetAwaiter().GetResult());
    static void LinkedEventChecks()
    {
        var map = BeatSaberSongContainer.Instance.Map;
        var events = map.Events;
        string baseline = Run(CommandDraft.Capture(0, 0, "side2")).Json;
        var originalCustom = map.CustomData.ToString();
        var originalBookmark = map.Bookmarks[0].Name;
        var lights = Enumerable.Range(0, 10000).Select(i => new BaseEvent { JsonTime = i * .01f, Type = 0, Value = 1 }).ToList();
        for (int i = 0; i < lights.Count; i++) {
            lights[i].Prev = i == 0 ? null : lights[i - 1];
            lights[i].Next = i + 1 == lights.Count ? null : lights[i + 1];
        }
        map.Events = events.Concat(lights).ToList();
        try {
            var method = typeof(ScriptMapperInput).GetMethod("CopyForSerialization", BindingFlags.Static | BindingFlags.NonPublic);
            // Start at a single event so breadth-first map lists cannot hide deep recursion.
            var copy = (BaseEvent)method.Invoke(null, new object[] { lights[0], null, 0, "linked-events" });
            BaseEvent prev = null;
            for (int i = 0; i < lights.Count; i++) {
                Check(copy != null && !ReferenceEquals(copy, lights[i]) && ReferenceEquals(copy.Prev, prev) && copy.JsonTime == lights[i].JsonTime, "linked event copy topology " + i);
                prev = copy; copy = copy.Next;
            }
            Check(copy == null, "linked event copy termination");
            prev.Value = 3;
            Check(lights.Last().Value == 1, "copied event aliases live event");
            var result = Run(CommandDraft.Capture(0, 0, "side2"));
            Check(result.Valid && result.Json == baseline, "linked light events changed camera generation: " + result.Details);
            Check(map.CustomData.ToString() == originalCustom && map.Bookmarks[0].Name == originalBookmark, "linked event capture changed live map");
            Check(lights.Select((e, i) => ReferenceEquals(e.Prev, i == 0 ? null : lights[i - 1]) && ReferenceEquals(e.Next, i + 1 == lights.Count ? null : lights[i + 1])).All(x => x), "capture changed live event links");
        } finally { map.Events = events; }
    }
    static void HostChecks(int version)
    {
        var song = BeatSaberSongContainer.Instance; var map = song.Map;
        // Serializers normally write CustomData and insert BPM 0. Draft checks must not.
        map.BpmEvents.RemoveAll(x => x.JsonTime == 0);
        map.Notes[0].CustomTrack = SimpleJSON.JSON.Parse("\"draft-test\"");
        var custom = map.Notes[0].CustomData.ToString(); var data = map.CustomData.ToString();
        var bpmCount = map.BpmEvents.Count; var original = map.Bookmarks[0]; var oldText = original.Name;
        var draft = CommandDraft.Capture(0, 0, "side2");
        Check(map.Bookmarks[0] == original && original.Name == oldText && map.Bookmarks.Count == 2, "v" + version + " check changed live bookmarks");
        Check(map.BpmEvents.Count == bpmCount && map.Notes[0].CustomData.ToString() == custom && map.CustomData.ToString() == data, "v" + version + " serializer modified source model");
        var result = Run(draft);
        Check(result.Valid && result.End > result.Start, "v" + version + " valid draft: " + result.Details);
        Check(Math.Abs(result.End - 3) < .002, "v" + version + " BPM interval must be 1 + 6/3 seconds");
        original.Name = "side2"; string actual = Generate(ScriptMapperInput.Capture()); original.Name = oldText;
        Check(result.Json == actual, "v" + version + " edit differs from actual generation");
        var added = CommandDraft.Capture(-1, 8, "center3");
        Check(added.TargetIndex == 2 && added.Target.Beat == 8, "v" + version + " equal-beat insertion is not stable");
        var newResult = Run(added);
        var candidate = new BaseBookmark { JsonTime = 8, Name = "center3" };
        var before = map.Bookmarks; map.Bookmarks = before.Concat(new[] { candidate }).OrderBy(x => x.JsonTime).ToList();
        Check(newResult.Json == Generate(ScriptMapperInput.Capture()), "v" + version + " New candidate differs from actual AddBookmark ordering");
        map.Bookmarks = before;
        Check(!File.Exists(Path.Combine(song.Info.Directory, "SongScript.json")), "check wrote SongScript.json");
        var first = CommandDraft.Capture(-1, .5f, "center1");
        Check(first.TargetIndex == 1 && Run(first).End > 0, "v" + version + " snapped initial beat");
        var equal = CommandDraft.Capture(0, 0, "center2");
        equal.Bookmarks[1].Beat = equal.Target.Beat; // Use the serializer, not this metadata, below.
        var b = map.Bookmarks[1]; var oldBeat = b.JsonTime; b.JsonTime = 0;
        var zero = Run(CommandDraft.Capture(0, 0, "center2")); b.JsonTime = oldBeat;
        Check(zero.End == zero.Start, "v" + version + " equal beat preview must have no interval");
    }
    static void Diagnostics()
    {
        foreach (var rvib in new[] { "rvib_THE_CLOSEUP", "rvib_THE_CLOSEUP,1e-2", "rvib_THE_CLOSEUP,IOSine" }) {
            var preset = Run(CommandDraft.Capture(0, 0, "center2,side3," + rvib));
            Check(preset.Valid && !preset.Warning && !string.IsNullOrEmpty(preset.Json), "valid rvib blocked preview: " + preset.Details);
        }
        var warning = Run(CommandDraft.Capture(0, 0, "not_a_command"));
        Check(warning.Warning && !warning.Valid && warning.Details.Contains("#1") && warning.Details.Contains("BEAT 0"), "unknown command warning location: " + warning.Details);
        var error = Run(CommandDraft.Capture(0, 0, "center0x10"));
        Check(!error.Valid && !error.Warning && error.Status == "Error" && error.Details.Contains("center0x10"), "numeric error: " + error.Details);
        var empty = Run(CommandDraft.Capture(0, 0, "  "));
        Check(!empty.Valid && empty.Details.Contains("empty"), "empty draft accepted");
        var adjusted = Run(CommandDraft.Capture(0, 0, "center2$Q1"));
        Check(adjusted.Warning && adjusted.Details.Contains("Q1"), "ignored adjustment reported green");
        var map = BeatSaberSongContainer.Instance.Map; map.Bookmarks[1].Name = "center0x10";
        var blocked = Run(CommandDraft.Capture(0, 0, "center2")); map.Bookmarks[1].Name = "stop";
        Check(blocked.Status.Contains("Blocked") && blocked.Status.Contains("#2"), "other bookmark blamed on draft: " + blocked.Status);
        var post = Run(CommandDraft.Capture(0, 0, "center2,side2,easeINVALID"));
        Check(post.Warning && post.Details.Contains("#1") && !post.Details.Contains("BEAT 8"), "postprocess diagnostic lost source: " + post.Details);
    }
    static void PreviewRanges()
    {
        var map = BeatSaberSongContainer.Instance.Map; var saved = map.Bookmarks;
        try {
            map.Bookmarks = new[] { "center2", "side3", "center4", "side5", "center3", "stop" }
                .Select((s, i) => new BaseBookmark { JsonTime = i * 8, Name = s }).ToList();
            var result = Run(CommandDraft.Capture(2, 16, "center4"));
            Check(result.Valid, "range fixture: " + result.Details);
            var own = result.Range(0, 0);
            Check(own.Start == result.Start && own.End == result.End && own.StartBeat == 16 && own.EndBeat == 24,
                "zero range changed the selected interval");
            // BPM is 120 to beat 2, then 180: independently check seconds, including serialization rounding.
            foreach (var example in new[] {
                (before: 1, after: 0, from: 8.0, to: 24.0),
                (before: 0, after: 1, from: 16.0, to: 32.0),
                (before: 2, after: 2, from: 0.0, to: 40.0)
            }) {
                var range = result.Range(example.before, example.after);
                double secondsFrom = example.from == 0 ? 0 : 1 + (example.from - 2) / 3;
                double secondsTo = 1 + (example.to - 2) / 3;
                Check(range.StartBeat == example.from && range.EndBeat == example.to &&
                    Math.Abs(range.Start - secondsFrom) < .003 && Math.Abs(range.End - secondsTo) < .003,
                    "BPM-aware range does not match requested neighboring intervals");
            }
            var all = result.Range(int.MaxValue, int.MaxValue);
            var movements = JObject.Parse(result.Json)["Movements"];
            Check(all.Before == 2 && all.After == 3 && all.Start == 0 && all.EndBeat == null &&
                Math.Abs(all.End - movements.Sum(m => (double)m["Duration"])) < 1e-8, "full range did not clamp to output end");
            Check(result.Range(-20, -20).Start == own.Start && result.Range(-20, -20).End == own.End,
                "negative counts escaped the selected interval");
            var first = Run(CommandDraft.Capture(0, 0, "center2")).Range(20, 0);
            Check(first.Before == 0 && first.After == 0 && first.StartBeat == 0 && first.EndBeat == 8, "first bookmark bound");
            var last = Run(CommandDraft.Capture(5, 40, "stop")).Range(1, 20);
            Check(last.Before == 1 && last.After == 0 && last.StartBeat == 32 && last.EndBeat == null, "last bookmark bound");
            var inserted = Run(CommandDraft.Capture(-1, 20, "side4"));
            Check(inserted.Draft.TargetIndex == 3 && inserted.Range(1, 1).StartBeat == 16 && inserted.Range(1, 1).EndBeat == 32,
                "draft range used the cursor or selected bookmark instead of virtual insertion");
            map.Bookmarks[3].JsonTime = 16;
            var equal = Run(CommandDraft.Capture(2, 16, "center4"));
            Check(!equal.Range(0, 0).Playable && equal.Range(0, 1).Playable && equal.Range(0, 1).EndBeat == 32,
                "equal-beat range cannot expand to a playable neighbor");
            map.Bookmarks = new[] { new BaseBookmark { JsonTime = 0, Name = "center2" } }.ToList();
            var single = Run(CommandDraft.Capture(0, 0, "center2"));
            Check(single.Valid && single.Range(99, 99).Before == 0 && single.Range(99, 99).After == 0 &&
                single.Range(0, 0).End == single.End, "single bookmark range");
        } finally { map.Bookmarks = saved; }
    }
    static void ContextCommands()
    {
        var map = BeatSaberSongContainer.Instance.Map; var saved = map.Bookmarks;
        foreach (var commands in new[] {
            new[] {"#seed7", "random,next", "random,side2", "stop"},
            new[] {"#offset2", "center2,next", "side3", "stop"},
            new[] {"#seed0", "spline(0,1,-2),(2,1,-3)", "spline.cnct(4,2,-3),(6,1,-2)", "stop"},
            new[] {"#seed0", "spline(0,1,-2),(2,1,-3)", "spline.sync(4,2,-3),(6,1,-2)", "stop"},
            new[] {"#seed0", "fill4,center2,side2", "copy8", "stop"}
        }) {
            map.Bookmarks = commands.Select((s, i) => new BaseBookmark { JsonTime = i * 8, Name = s }).ToList();
            var result = Run(CommandDraft.Capture(1, 8, commands[1]));
            Check(result.Json != null && result.Json == Generate(ScriptMapperInput.Capture()), "context output mismatch: " + string.Join(" / ", commands) + " " + result.Details);
            var core = new ScriptMapperService(new QuietLog()); core.MapSnapshotAsync(ScriptMapperInput.Capture().Freeze(out _)).GetAwaiter().GetResult();
            Check(Math.Abs(result.Start - core.GetOutputTimeAtGrid(8)) < 1e-8 && Math.Abs(result.End - core.GetOutputTimeAtGrid(16)) < 1e-8, "wrong output interval");
            var wider = result.Range(1, 1);
            Check(Math.Abs(wider.Start - core.GetOutputTimeAtGrid(0)) < 1e-8 &&
                Math.Abs(wider.End - core.GetOutputTimeAtGrid(24)) < 1e-8 && wider.StartBeat == 0 && wider.EndBeat == 24,
                "expanded range lost offset/seed/next/spline context");
        }
        map.Bookmarks = saved;
        var cropped = new ScriptMapperService(new QuietLog());
        cropped.Map(new ScriptMapper.Core.Models.InputData {
            DefaultBpm = 120, StartGrid = 1,
            Bookmarks = new System.Collections.Generic.List<ScriptMapper.Core.Models.Bookmark> {
                new ScriptMapper.Core.Models.Bookmark(0, "center2,side3"), new ScriptMapper.Core.Models.Bookmark(8, "stop")
            }
        });
        bool rejected = false;
        try { cropped.GetOutputTimeAtGrid(8); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "range API accepted cropped data with unchanged movement count");
    }
    static void Scheduling()
    {
        int captures = 0, calls = 0, frame = 0;
        var gate = new TaskCompletionSource<CommandCheckResult>();
        var entered = new ManualResetEventSlim(); CancellationToken firstToken = default;
        var session = new CommandCheckSession(() => { captures++; return null; }, (draft, token) => {
            if (Interlocked.Increment(ref calls) == 1) { firstToken = token; entered.Set(); return gate.Task; }
            return Task.FromResult(new CommandCheckResult { Status = "latest", Valid = true });
        });
        session.Invalidate(frame); session.Invalidate(frame); session.Tick(frame);
        Check(captures == 0, "same-frame changes were not coalesced");
        session.Tick(++frame); Check(entered.Wait(5000), "worker did not start");
        session.Invalidate(frame); Check(firstToken.IsCancellationRequested, "old generation not canceled");
        gate.SetResult(new CommandCheckResult { Status = "obsolete", Valid = true });
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while ((session.Result == null || session.Result.Status != "latest") && DateTime.UtcNow < deadline) { session.Tick(++frame); Thread.Sleep(1); }
        Check(session.Result?.Status == "latest" && captures == 2, "stale result applied or duplicate job");
        session.Dispose(); session.Invalidate(frame); session.Tick(++frame); Check(captures == 2, "disposed session captured input");
        var failed = new CommandCheckSession(() => throw new InvalidOperationException("capture failure"));
        failed.Invalidate(0); failed.Tick(1); Check(failed.Result.Status == "Error" && failed.Result.Details.Contains("capture failure"), "capture error not surfaced"); failed.Dispose();
    }
    static void CameraIsolation()
    {
        var result = Run(CommandDraft.Capture(0, 0, "center2,side3"));
        var normal = new CameraMovement(); var mini = new CameraMovement();
        Check(normal.data.LoadFromJson(result.Json, false) && mini.data.LoadFromJson(result.Json, false), "camera JSON load");
        normal.dataLoaded = mini.dataLoaded = true;
        var main = new GameObject("Main test camera").AddComponent<Camera>();
        var sub = new GameObject("Normal test camera").AddComponent<Camera>();
        var preview = new GameObject("Mini test camera").AddComponent<Camera>();
        Options.Instance.movement = false;
        for (int loop = 0; loop < 2; loop++) {
            normal.MovementPositionReset(); mini.MovementPositionReset();
            for (float t = 0; t < result.End; t += .137f) {
                normal.CameraUpdate(t, main.gameObject, sub, Vector3.up);
                var oldPosition = main.transform.position; var oldRotation = main.transform.rotation; var oldFov = Settings.Instance.CameraFOV;
                mini.CameraUpdate(t, main.gameObject, preview, Vector3.up, false);
                Check(Vector3.Distance(sub.transform.position, preview.transform.position) < 1e-5f && Quaternion.Angle(sub.transform.rotation, preview.transform.rotation) < .001f && Math.Abs(sub.fieldOfView - preview.fieldOfView) < 1e-5f, "preview diverged from normal camera");
                Check(main.transform.position == oldPosition && main.transform.rotation == oldRotation && Settings.Instance.CameraFOV == oldFov, "preview edited main camera/settings");
            }
        }
        Options.Instance.movement = true; main.transform.position = new Vector3(123, 234, 345); Settings.Instance.CameraFOV = 79;
        mini.MovementPositionReset(); mini.CameraUpdate(.5f, main.gameObject, preview, Vector3.up, false);
        Check(main.transform.position == new Vector3(123, 234, 345) && Settings.Instance.CameraFOV == 79, "movement enabled preview touched main camera");
        Options.Instance.movement = false;
        UnityEngine.Object.DestroyImmediate(main.gameObject); UnityEngine.Object.DestroyImmediate(sub.gameObject); UnityEngine.Object.DestroyImmediate(preview.gameObject);
    }
    static void Setup(int version)
    {
        string dir=Path.Combine(Scratch,"CustomWIPLevels","v"+version);Directory.CreateDirectory(dir);
        string mapPath=Path.Combine(dir,"ExpertPlus.dat");
        Settings.Instance.MapVersion=2;
        var info=Beatmap.Info.V2Info.GetFromJson(SimpleJSON.JSON.Parse("{\"_version\":\"2.1.0\",\"_beatsPerMinute\":120,\"_difficultyBeatmapSets\":[{\"_beatmapCharacteristicName\":\"Standard\",\"_difficultyBeatmaps\":[{\"_difficulty\":\"ExpertPlus\",\"_difficultyRank\":9,\"_beatmapFilename\":\"ExpertPlus.dat\",\"_noteJumpMovementSpeed\":10,\"_noteJumpStartBeatOffset\":0}]}]}"));
        foreach(var p in info.GetType().GetProperties())if(p.PropertyType==typeof(string)&&p.CanRead&&p.CanWrite&&p.GetIndexParameters().Length==0&&p.GetValue(info)==null)p.SetValue(info,"");
        foreach(var d in info.DifficultySets.SelectMany(x=>x.Difficulties))foreach(var p in d.GetType().GetProperties())if(p.PropertyType==typeof(string)&&p.CanRead&&p.CanWrite&&p.GetIndexParameters().Length==0&&p.GetValue(d)==null)p.SetValue(d,"");
        if(version==4) info=Beatmap.Info.V4Info.GetFromJson(Beatmap.Info.V4Info.GetOutputJson(info));
        info.Directory=dir;
        var map=Beatmap.V2.V2Difficulty.GetFromJson(SimpleJSON.JSON.Parse("{\"_version\":\"2.5.0\",\"_notes\":[{\"_time\":4,\"_type\":0,\"_lineIndex\":1,\"_lineLayer\":1,\"_cutDirection\":0},{\"_time\":16,\"_type\":1,\"_lineIndex\":2,\"_lineLayer\":1,\"_cutDirection\":1}],\"_obstacles\":[],\"_events\":[{\"_time\":0,\"_type\":100,\"_floatValue\":120},{\"_time\":2,\"_type\":100,\"_floatValue\":180}],\"_customData\":{\"_bookmarks\":[{\"_time\":0,\"_name\":\"center2\"},{\"_time\":8,\"_name\":\"stop\"}]}}"),mapPath);
        var obj=new GameObject("Isolated ScriptMapper input");obj.SetActive(false);
        var song=obj.AddComponent<BeatSaberSongContainer>();
        typeof(BeatSaberSongContainer).GetField("<Instance>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,song);
        song.Info=info;song.Map=map;song.MapDifficultyInfo=info.DifficultySets.SelectMany(x=>x.Difficulties).First();
        song.LoadedSongSamples=48000*120;song.LoadedSongFrequency=48000;
        map.ValidateBpmEventsAndObjectTimes(120);Settings.Instance.MapVersion=version;
    }

}
