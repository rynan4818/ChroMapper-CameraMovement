using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using ChroMapper_CameraMovement.Util;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ScriptMapper.Core;

// ScriptMapperInputs.Program.HostInputs: immediately after baseline Generate/ReadPaths,
// before the host map is modified, call once: if (version == 2) ScriptMapperFreezeChecks.Run(Check, baseline, Scratch);
// Uses only a fresh directory below the caller's scratch tree. The borrowed template,
// live map, settings, and production input files are never modified.
internal static class ScriptMapperFreezeChecks
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private static readonly FieldInfo SnapshotFiles = typeof(ScriptMapperSnapshot).GetField("Files", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo SnapshotDirectories = typeof(ScriptMapperSnapshot).GetField("Directories", BindingFlags.Instance | BindingFlags.NonPublic);

    internal static void Run(Action<bool, string> check, ScriptMapperInput template, string scratch)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        if (template == null) throw new ArgumentNullException(nameof(template));
        var scratchPath = Path.GetFullPath(scratch).TrimEnd(Path.DirectorySeparatorChar);
        var root = Path.Combine(scratchPath, "FreezeStamp-" + Guid.NewGuid().ToString("N"));
        var directory = Path.Combine(root, "CustomWIPLevels", "fixture");
        var map = Path.Combine(directory, "ExpertPlus.dat");
        var info = Path.Combine(directory, "info.dat");
        var csv = Path.Combine(directory, "input.csv");
        var script = Path.Combine(directory, "script");
        var scriptSentinel = script + Path.DirectorySeparatorChar;
        var used = Path.Combine(script, "used.json");
        var nested = Path.Combine(script, "nested", "extra.json");
        var bookmark = Path.Combine(directory, "Bookmarks", "ChroMapper.StandardExpertPlus.bookmarks.dat");
        var otherBookmark = Path.Combine(directory, "Bookmarks", "Other.bookmarks.dat");
        var audio = Path.Combine(directory, "AudioData.dat");
        var templateReads = template.ReadPaths;
        var templateStamp = template.FrozenStamp;
        var templateKey = template.Fingerprint();
        var templateMap = template.MapJson;
        var templateInfo = template.InfoJson;
        var input = new ScriptMapperInput { MapPath = map, MapJson = templateMap, InfoJson = templateInfo };
        Exception failure = null;
        var cleanupErrors = new List<Exception>();
        void Assert(bool value, string message) => check(value, "Input freeze: " + message);
        try
        {
            Directory.CreateDirectory(directory);
            var missing = input.Freeze(out _);
            Assert(SamePaths(Files(missing).Keys, map, info) && !File.Exists(map) && !File.Exists(info),
                "a missing disk map/info is supplied only by live JSON without writing either file");
            Assert(SamePaths(input.ReadPaths, map, info, csv, scriptSentinel),
                "default reads retain the absent CSV and script directory sentinel");
            Assert(input.FrozenStamp == csv + ":missing\n" + scriptSentinel + ":missing" && input.DependencyStamp() == input.FrozenStamp,
                "missing dependency stamps are sorted and exclude the live map/info");
            Directory.CreateDirectory(script);
            Assert(input.DependencyStamp() != input.FrozenStamp && !Directories(missing).Contains(script),
                "creating a missing directory changes the current stamp but not the frozen directory set");
            var emptyDirectory = input.Freeze(out _);
            Assert(input.FrozenStamp == csv + ":missing\n" + scriptSentinel + ":directory" &&
                input.DependencyStamp() == input.FrozenStamp && Directories(emptyDirectory).Contains(script),
                "an existing empty script directory is captured using the directory sentinel");

            Write(csv, "command,値\n");
            Write(used, "{\"Movements\":[]}");
            Write(nested, "{\"value\":1}");
            Write(Path.Combine(script, "ignored.txt"), "not JSON");
            Write(Path.Combine(directory, "ignored.json"), "{}");
            Write(Path.Combine(directory, "Bookmarks", "nested", "ignored.dat"), "not a direct bookmark");
            Write(otherBookmark, "{\"bookmarks\":[{\"b\":5,\"n\":\"stop\"}]}");
            Write(bookmark, "{\"bookmarks\":[{\"b\":9,\"n\":\"disk\"}]}");
            Write(audio, "{\"songFrequency\":24000,\"bpmData\":[]}");
            Write(map, "disk map is deliberately not JSON");
            Write(info, "disk info is deliberately not JSON");
            var liveInfo = JObject.Parse(templateInfo);
            liveInfo["audio"] = new JObject { ["bpm"] = 120, ["audioDataFilename"] = "AudioData.dat" };
            input.InfoJson = liveInfo.ToString(Formatting.None);
            input.BookmarkPath = bookmark;
            input.BookmarkJson = "{\"bookmarks\":[{\"b\":0,\"n\":\"center2\"}]}";
            input.AudioPath = audio;
            input.AudioJson = "{\"songFrequency\":48000,\"bpmData\":[]}";
            var all = input.Freeze(out var allKey);
            var allFiles = Files(all);
            Assert(SamePaths(allFiles.Keys, map, info, csv, used, nested, bookmark, otherBookmark, audio),
                "collection reads recursive script JSON and direct bookmark DAT only, plus CSV/audio/live files");
            Assert(allFiles[map] == input.MapJson && allFiles[info] == input.InfoJson &&
                allFiles[bookmark] == input.BookmarkJson && allFiles[audio] == input.AudioJson,
                "live map/info/bookmark/audio replace their disk contents after dependency collection");
            Assert(allFiles[used.ToUpperInvariant()] == "{\"Movements\":[]}" && allFiles[csv].Contains("値"),
                "snapshot paths are case insensitive and collected text preserves Unicode");
            Assert(Directories(all).Contains(script) && Directories(all).Contains(Path.GetDirectoryName(nested)),
                "snapshot keeps the explicit script directory and parents of collected nested files");
            Assert(SamePaths(input.ReadPaths, allFiles.Keys.Concat(new[] { scriptSentinel }).ToArray()),
                "default reads cover every frozen file and the distinct script directory sentinel");
            var expectedAllStamp = otherBookmark + ":" + FileStamp(otherBookmark) + "\n" +
                csv + ":" + FileStamp(csv) + "\n" + scriptSentinel + ":directory\n" +
                nested + ":" + FileStamp(nested) + "\n" + used + ":" + FileStamp(used);
            Assert(input.FrozenStamp == expectedAllStamp && input.DependencyStamp() == expectedAllStamp,
                "external stamps contain sorted full paths, byte lengths and UTC ticks while all four live paths are excluded");

            var changedUsed = "{\"Movements\":[],\"changed\":true}";
            Write(used, changedUsed);
            Assert(input.DependencyStamp() != input.FrozenStamp && input.Fingerprint() == allKey,
                "external content changes invalidate the current stamp without changing an already frozen fingerprint");
            Assert(allFiles[used] == "{\"Movements\":[]}",
                "a returned snapshot retains its text after the disk file changes");
            var changed = input.Freeze(out var changedKey);
            Assert(changedKey != allKey && Files(changed)[used] == changedUsed && input.DependencyStamp() == input.FrozenStamp,
                "a new freeze observes external edits and captures matching current/frozen stamps");
            var changedStamp = input.FrozenStamp;
            Write(map, "another disk-only map"); Write(info, "another disk-only info");
            Write(bookmark, "another disk-only bookmark"); Write(audio, "another disk-only audio");
            Assert(input.DependencyStamp() == changedStamp,
                "changing any live-backed disk file does not invalidate external dependency stamps");
            var liveAgain = input.Freeze(out var liveKey);
            Assert(liveKey == changedKey && Files(liveAgain)[map] == input.MapJson && Files(liveAgain)[info] == input.InfoJson &&
                Files(liveAgain)[bookmark] == input.BookmarkJson && Files(liveAgain)[audio] == input.AudioJson,
                "live JSON wins again on a later freeze even when live-backed disk content is malformed");

            File.Delete(csv);
            // Deliberately unsorted: caller ownership and stamp ordering are separate contracts.
            var previousReads = new[] { used, scriptSentinel, info, csv, map };
            var selected = input.Freeze(out var selectedKey, previousReads);
            Assert(ReferenceEquals(input.ReadPaths, previousReads) && input.ReadPaths.SequenceEqual(previousReads),
                "previous reads are retained by reference without reordering or expanding them");
            Assert(Files(selected).ContainsKey(nested) && Files(selected).ContainsKey(otherBookmark) && !Files(selected).ContainsKey(csv),
                "previous reads restrict the key/stamp but do not restrict dependency collection");
            var selectedStamp = input.FrozenStamp;
            Write(nested, "{\"value\":2222}");
            var ignoredChangeStamp = input.DependencyStamp();
            var selectedAgain = input.Freeze(out var selectedAgainKey, previousReads);
            Assert(selectedKey == selectedAgainKey && selectedStamp == ignoredChangeStamp && input.FrozenStamp == selectedStamp &&
                Files(selectedAgain)[nested] == "{\"value\":2222}",
                "an unread file edit is still collected while the selected fingerprint and stamps remain stable");
            Assert(selectedStamp == csv + ":missing\n" + scriptSentinel + ":directory\n" + used + ":" + FileStamp(used),
                "selected stamps sort unsorted reads and retain missing dependencies without including live files");

            // This is the real snapshot reader, not a reflection-written accessedPaths set.
            // The borrowed v2 fixture has BPM events and inline bookmarks, so its actual
            // reads are map/info and the missing CSV; script/bookmark/audio stay unread.
            var output = new ScriptMapperService(new QuietLog()).MapSnapshotAsync(selectedAgain).GetAwaiter().GetResult();
            Assert(JObject.Parse(JsonConvert.SerializeObject(output))["Movements"].Any() &&
                !File.Exists(Path.Combine(directory, "SongScript.json")),
                "real snapshot generation succeeds from live input and does not write an output file");
            input.RecordReads(selectedAgain);
            Assert(SamePaths(input.ReadPaths, selectedAgain.AccessedPaths) && SamePaths(input.ReadPaths, map, info, csv),
                "RecordReads adopts the real reader's complete set including the absent CSV existence check");
            Assert(input.ReadPaths.Length < previousReads.Length && !input.ReadPaths.Contains(used, Paths) &&
                !input.ReadPaths.Contains(scriptSentinel, Paths) && input.FrozenStamp == csv + ":missing" &&
                input.DependencyStamp() == input.FrozenStamp,
                "recording reads shrinks the old selection and immediately rebuilds its frozen stamp");
            var recordedKey = input.Fingerprint();
            Write(used, "{\"Movements\":[],\"nowUnread\":true,\"extra\":1234}");
            Assert(input.DependencyStamp() == input.FrozenStamp && input.Fingerprint() == recordedKey,
                "an external file removed from the actual read set no longer invalidates key or stamp");
            Write(csv, "created after generation");
            Assert(input.DependencyStamp() != input.FrozenStamp && !Files(selectedAgain).ContainsKey(csv) &&
                input.ReadPaths.Contains(csv, Paths),
                "creating a previously missing consumed file invalidates the stamp while the prior snapshot stays missing");

            IOException lockedError = null;
            using (File.Open(nested, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try { input.Freeze(out _, previousReads); }
                catch (IOException e) { lockedError = e; }
            }
            Assert(lockedError != null,
                "an exclusively locked collected JSON throws IOException even when absent from previous reads");
            Assert(Files(selectedAgain)[used] == changedUsed && Files(selectedAgain)[nested] == "{\"value\":2222}" &&
                !Files(selectedAgain).ContainsKey(csv),
                "a later failed freeze cannot mutate an already returned snapshot");
            var recovered = input.Freeze(out _, previousReads);
            Assert(ReferenceEquals(input.ReadPaths, previousReads) && input.DependencyStamp() == input.FrozenStamp &&
                Files(recovered)[csv] == "created after generation" && Files(recovered)[nested] == "{\"value\":2222}",
                "a new freeze recovers after the file lock is released and reads the current files");
        }
        catch (Exception e) { failure = e; }
        finally
        {
            try
            {
                if (!Paths.Equals(Path.GetDirectoryName(Path.GetFullPath(root)), scratchPath) ||
                    !Path.GetFileName(root).StartsWith("FreezeStamp-", StringComparison.Ordinal))
                    throw new InvalidOperationException("Refusing to clean a fixture outside its scratch directory.");
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
            catch (Exception e) { cleanupErrors.Add(e); }
            try
            {
                Assert(!Directory.Exists(root) && ReferenceEquals(template.ReadPaths, templateReads) &&
                    template.FrozenStamp == templateStamp && template.MapJson == templateMap && template.InfoJson == templateInfo &&
                    template.Fingerprint() == templateKey,
                    "fixture removes its owned scratch tree and leaves the borrowed input and host state untouched");
            }
            catch (Exception e) { cleanupErrors.Add(e); }
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Input freeze checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static Dictionary<string, string> Files(ScriptMapperSnapshot snapshot) =>
        (Dictionary<string, string>)SnapshotFiles.GetValue(snapshot);
    private static HashSet<string> Directories(ScriptMapperSnapshot snapshot) =>
        (HashSet<string>)SnapshotDirectories.GetValue(snapshot);
    private static bool SamePaths(IEnumerable<string> actual, params string[] expected) =>
        new HashSet<string>(actual, Paths).SetEquals(expected);
    private static string FileStamp(string path)
    {
        var file = new FileInfo(path);
        return file.Length + ":" + file.LastWriteTimeUtc.Ticks;
    }
    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }
}
