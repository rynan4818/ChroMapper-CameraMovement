using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using ScriptMapper.Core;

namespace ChroMapper_CameraMovement.Util
{
    internal sealed class ScriptMapperInput
    {
        internal string MapPath, MapJson, InfoJson, BookmarkPath, BookmarkJson, AudioPath, AudioJson;
        internal string FrozenStamp, EditorSignature;
        internal string[] ReadPaths;
        private Dictionary<string, string> files, stamps;
        private List<string> dirs;
        internal string Directory => Path.GetDirectoryName(MapPath);
        internal static object EditorContext => BeatSaberSongContainer.Instance.Map;

        // Called on editing notifications, not from an idle timer. No full-map
        // serializer here: note direction/geometry, lights, colors and map.Time
        // cannot change the script. Preserve bookmark/BPM array order.
        internal static string ReadEditorSignature()
        {
            var song = BeatSaberSongContainer.Instance;
            var map = song.Map;
            int version = Settings.Instance.MapVersion;
            var lastNote = version == 2 ? map.Notes.LastOrDefault() :
                map.Notes.LastOrDefault(n => version == 3 ? (n.Type == 0 || n.Type == 1) && !n.CustomFake : n.Type != 3);
            var state = new JObject {
                ["path"] = Path.Combine(song.Info.Directory, song.MapDifficultyInfo.BeatmapFileName),
                ["version"] = version, ["infoVersion"] = song.Info.MajorVersion,
                ["bpm"] = song.Info.BeatsPerMinute,
                ["bookmarks"] = new JArray(map.Bookmarks.Select(b => new JArray(b.JsonTime, b.Name))),
                ["bpmEvents"] = new JArray(map.BpmEvents.Select(b => new JArray(b.JsonTime, b.Bpm))),
                ["lastNote"] = lastNote == null ? JValue.CreateNull() : new JValue(lastNote.JsonTime),
                ["defaults"] = Settings.Instance.SaveWithoutDefaultValues,
                ["precision"] = Settings.Instance.TimeValueDecimalPrecision,
                ["bpmPrecision"] = Settings.Instance.BpmTimeValueDecimalPrecision
            };
            if (version == 2) state["legacyBpm"] = new JArray(map.Events.Where(e => e.Type == 100)
                .Select(e => new JArray(e.JsonTime, e.FloatValue)));
            // The host can preserve old custom input if the live list is empty.
            foreach (string name in new[] { "_BPMChanges", "_bookmarks", "bookmarks" })
                if (map.CustomData != null && map.CustomData.HasKey(name)) state[name] = JToken.Parse(map.CustomData[name].ToString());
            if (version == 4 || song.Info.MajorVersion == 4) {
                state["characteristic"] = song.MapDifficultyInfo.Characteristic;
                state["difficulty"] = song.MapDifficultyInfo.Difficulty;
                state["audioFile"] = song.Info.AudioDataFilename;
                state["frequency"] = song.LoadedSongFrequency;
                state["samples"] = song.LoadedSongSamples;
                state["empty"] = (bool)typeof(Beatmap.Base.BaseDifficulty).GetMethod("IsEmpty", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(map, null);
            }
            return state.ToString(Newtonsoft.Json.Formatting.None);
        }

        // Include light-event edits here: a legacy BPM event can be changed into a light event.
        // The small input key then rejects ordinary light edits without capturing the map.
        internal static bool MayAffectInput(BeatmapAction action) => action?.Data == null || action.Data.Any(o =>
            o is Beatmap.Base.Customs.BaseBookmark || o is Beatmap.Base.BaseBpmEvent || o is Beatmap.Base.BaseNote ||
            o is Beatmap.Base.BaseEvent);

        internal static ScriptMapperInput CaptureDraft(int targetIndex, float beat, string command, out int outputIndex)
        {
            var source = BeatSaberSongContainer.Instance.Map;
            // Host Clone() calls SaveCustom() on some source objects. Copy model fields
            // directly so neither cloning nor serialization can edit the live map.
            ScriptMapperDiagnosticTrace.Write("copy map bookmarks=" + source.Bookmarks.Count);
            Beatmap.Base.BaseDifficulty map;
            using (ScriptMapperDiagnosticTrace.Stage("copy map")) map = (Beatmap.Base.BaseDifficulty)CopyForSerialization(source);
            Beatmap.Base.Customs.BaseBookmark candidate;
            if (targetIndex >= 0) {
                if (targetIndex >= map.Bookmarks.Count) throw new InvalidOperationException("The selected bookmark no longer exists.");
                candidate = map.Bookmarks[targetIndex]; candidate.Name = command;
            } else {
                // Match BookmarkManager.AddBookmark: append, then stable sort by JsonTime.
                candidate = new Beatmap.Base.Customs.BaseBookmark { JsonTime = beat, Name = command };
                map.Bookmarks.Add(candidate);
                map.Bookmarks = map.Bookmarks.OrderBy(x => x.JsonTime).ToList();
            }
            outputIndex = map.Bookmarks.IndexOf(candidate);
            using (ScriptMapperDiagnosticTrace.Stage("serialize captured map"))
                return Capture(map, (Beatmap.Info.BaseInfo)CopyForSerialization(BeatSaberSongContainer.Instance.Info));
        }

        private sealed class IdentityComparer : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
        }
        private static object CopyForSerialization(object value, Dictionary<object, object> seen = null, int depth = 0, string path = "map")
        {
            // Allocate shells first, then fill them iteratively. Host event Next/Prev
            // links can span the entire map and must not consume the call stack.
            if (seen == null) seen = new Dictionary<object, object>(new IdentityComparer());
            var pending = new Queue<Action>();
            var cloneMethod = typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            object Allocate(object source, string location)
            {
                if (source == null) return null;
                if (seen.TryGetValue(source, out var existing)) return existing;
                // Keep diagnostic paths bounded even for very long reference chains.
                if (location.Length > 240) location = "..." + location.Substring(location.Length - 200);
                if (source is SimpleJSON.JSONNode json) {
                    CheckJsonTree(json, new HashSet<object>(new IdentityComparer()), 0, location);
                    var jsonCopy = json.Clone();
                    seen[source] = jsonCopy;
                    return jsonCopy;
                }
                var type = source.GetType();
                if (source is System.Collections.IDictionary dictionary) {
                    var copy = (System.Collections.IDictionary)Activator.CreateInstance(type);
                    seen[source] = copy;
                    pending.Enqueue(() => {
                        foreach (System.Collections.DictionaryEntry entry in dictionary)
                            copy.Add(entry.Key, Allocate(entry.Value, location + ".dictionaryValue"));
                    });
                    return copy;
                }
                if (source is System.Collections.IList list) {
                    var copy = type.IsArray ? (System.Collections.IList)Array.CreateInstance(type.GetElementType(), list.Count) :
                        (System.Collections.IList)Activator.CreateInstance(type);
                    seen[source] = copy;
                    pending.Enqueue(() => {
                        for (int i = 0; i < list.Count; i++) {
                            var item = Allocate(list[i], location + "[" + i + "]");
                            if (type.IsArray) copy[i] = item; else copy.Add(item);
                        }
                    });
                    return copy;
                }
                if (!(source is Beatmap.Base.BaseItem)) return source;
                var result = cloneMethod.Invoke(source, null);
                seen[source] = result;
                pending.Enqueue(() => {
                    for (var current = type; current != typeof(object); current = current.BaseType)
                        foreach (var field in current.GetFields(System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                            field.SetValue(result, Allocate(field.GetValue(source), location + "." + field.Name));
                });
                return result;
            }
            var root = Allocate(value, path);
            while (pending.Count > 0) pending.Dequeue()();
            return root;
        }

        private static void CheckJsonTree(SimpleJSON.JSONNode node, HashSet<object> active, int depth, string path)
        {
            if (ReferenceEquals(node, null)) return;
            if (depth > 64 || !active.Add(node)) {
                ScriptMapperDiagnosticTrace.Write("JSON COPY GUARD depth=" + depth + " path=" + path + " type=" + node.GetType().FullName);
                throw new InvalidOperationException("Diagnostic JSON copy guard: cyclic or excessively deep data at " + path);
            }
            try {
                int index = 0;
                foreach (var child in node.Children) CheckJsonTree(child, active, depth + 1, path + ".json[" + index++ + "]");
            } finally { active.Remove(node); }
        }

        internal static ScriptMapperInput Capture(Beatmap.Base.BaseDifficulty draftMap = null, Beatmap.Info.BaseInfo draftInfo = null)
        {
            var song = BeatSaberSongContainer.Instance;
            var map = draftMap ?? song.Map;
            var infoModel = draftInfo ?? song.Info;
            var path = Path.GetFullPath(Path.Combine(song.Info.Directory, song.MapDifficultyInfo.BeatmapFileName));
            var info = JObject.Parse((infoModel.MajorVersion == 4 ? Beatmap.Info.V4Info.GetOutputJson(infoModel) : Beatmap.Info.V2Info.GetOutputJson(infoModel)).ToString());
            var version = Settings.Instance.MapVersion;
            // Keep the host's exact save serializers as the generation input.
            var mapJson = version == 2 ? Beatmap.V2.V2Difficulty.GetOutputJson(map) :
                version == 3 ? Beatmap.V3.V3Difficulty.GetOutputJson(map) :
                version == 4 ? Beatmap.V4.V4Difficulty.GetOutputJson(map) : throw new NotSupportedException("Unsupported beatmap save format.");
            var input = new ScriptMapperInput { MapPath = path, MapJson = mapJson.ToString(), InfoJson = info.ToString(Newtonsoft.Json.Formatting.None) };
            if (version >= 4) {
                input.BookmarkPath = Path.Combine(song.Info.Directory, "Bookmarks", "ChroMapper." + song.MapDifficultyInfo.Characteristic + song.MapDifficultyInfo.Difficulty + ".bookmarks.dat");
                input.BookmarkJson = typeof(Beatmap.Base.BaseDifficulty).GetMethod("GetOfficialBookmarkOutputJson", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(map, new object[] { song.MapDifficultyInfo.Characteristic, song.MapDifficultyInfo.Difficulty }).ToString();
            }
            if (song.Info.MajorVersion == 4) {
                var bpmInfo = new Beatmap.Info.BaseBpmInfo().InitWithSongContainerInstance();
                if (bpmInfo.AudioSamples > 0 && !(bool)typeof(Beatmap.Base.BaseDifficulty).GetMethod("IsEmpty", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(map, null)) {
                    bpmInfo.BpmRegions = Beatmap.Info.BaseBpmInfo.GetBpmInfoRegions(map.BpmEvents,song.Info.BeatsPerMinute,bpmInfo.AudioSamples,bpmInfo.AudioFrequency);
                    input.AudioPath = Path.Combine(song.Info.Directory,Beatmap.Info.BaseBpmInfo.GetOutputFileName(song.Info.MajorVersion,song.Info));
                    input.AudioJson = Beatmap.Info.V4AudioData.GetOutputJson(bpmInfo).ToString();
                }
            }
            input.EditorSignature = ReadEditorSignature();
            return input;
        }

        internal ScriptMapperSnapshot Freeze(out string fingerprint, string[] previousReads = null)
        {
            var paths = DependencyPaths().ToArray();
            ReadDependencyFiles(paths);
            files[MapPath] = MapJson;
            files[Path.Combine(Directory,"info.dat")] = InfoJson;
            if (BookmarkPath != null) files[BookmarkPath] = BookmarkJson;
            if (AudioPath != null) files[AudioPath] = AudioJson;
            ReadPaths = previousReads ?? files.Keys.Concat(paths).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            SetFrozenStamp();
            fingerprint = Fingerprint();
            return new ScriptMapperSnapshot(MapPath, files, dirs);
        }
        private void ReadDependencyFiles(string[] paths)
        {
            files = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            stamps = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            dirs = new List<string>();
            foreach (var path in paths) {
                var before = Stamp(path);
                if (File.Exists(path)) files[path] = File.ReadAllText(path);
                if (before != Stamp(path)) throw new IOException("Input files are being updated. Please generate again.");
                stamps[path] = before;
            }
            var scriptDir = Path.Combine(Directory,"script");
            if (System.IO.Directory.Exists(scriptDir)) dirs.Add(scriptDir);
        }

        internal void RecordReads(ScriptMapperSnapshot snapshot)
        {
            ReadPaths = snapshot.AccessedPaths;
            SetFrozenStamp();
        }
        internal string Fingerprint()
        {
            var inputs = new JObject {
                ["path"] = MapPath,
                ["map"] = ScriptMapperInputProjection.Map(MapJson),
                ["info"] = ScriptMapperInputProjection.Info(InfoJson, MapPath)
            };
            foreach (var path in ReadPaths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase)) {
                if (Same(path, MapPath) || Same(path, Path.Combine(Directory,"info.dat"))) continue;
                if (path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) { inputs[path] = dirs.Contains(path.TrimEnd(Path.DirectorySeparatorChar), StringComparer.OrdinalIgnoreCase); continue; }
                if (!files.TryGetValue(path, out var text)) { inputs[path] = JValue.CreateNull(); continue; }
                if (Same(path, BookmarkPath) || path.EndsWith(".bookmarks.dat", StringComparison.OrdinalIgnoreCase))
                    inputs[path] = ScriptMapperInputProjection.Bookmarks(JObject.Parse(text)["bookmarks"]);
                else if (Same(path, AudioPath) || Same(path, AudioFilePath())) inputs[path] = ScriptMapperInputProjection.Audio(text);
                else if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) {
                    // Keep malformed referenced JSON in the key so fixing it retries generation.
                    try { inputs[path] = JToken.Parse(text); } catch (Newtonsoft.Json.JsonException) { inputs[path] = text; }
                } else inputs[path] = text;
            }
            return Hash(ScriptMapperInputProjection.Canonical(inputs));
        }
        private bool IsLive(string path) => Same(path, MapPath) || Same(path, Path.Combine(Directory,"info.dat")) || Same(path, BookmarkPath) || Same(path, AudioPath);
        private IEnumerable<string> ExternalReads => ReadPaths.Where(p => !IsLive(p));
        private void SetFrozenStamp() => FrozenStamp = BuildDependencyStamp(p => stamps.TryGetValue(p, out var stamp) ? stamp : "missing");
        internal string DependencyStamp() => BuildDependencyStamp(Stamp);
        private string BuildDependencyStamp(Func<string, string> getStamp) => string.Join("\n", ExternalReads
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).Select(p => p + ":" + getStamp(p)));
        private static string Stamp(string path) { if (path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) return System.IO.Directory.Exists(path) ? "directory" : "missing"; var f = new FileInfo(path); return f.Exists ? f.Length + ":" + f.LastWriteTimeUtc.Ticks : "missing"; }
        private string AudioFilePath()
        {
            var name = (string)JObject.Parse(InfoJson)["audio"]?["audioDataFilename"];
            return string.IsNullOrEmpty(name) ? null : Path.GetFullPath(Path.Combine(Directory, name));
        }
        private IEnumerable<string> DependencyPaths()
        {
            var paths = new List<string> { Path.Combine(Directory,"input.csv"), Path.Combine(Directory,"script") + Path.DirectorySeparatorChar };
            var audio = AudioFilePath(); if (audio != null) paths.Add(audio);
            var scripts = Path.Combine(Directory,"script");
            if (System.IO.Directory.Exists(scripts)) paths.AddRange(System.IO.Directory.GetFiles(scripts,"*.json",SearchOption.AllDirectories));
            var bookmarks = Path.Combine(Directory,"Bookmarks");
            if (System.IO.Directory.Exists(bookmarks)) paths.AddRange(System.IO.Directory.GetFiles(bookmarks,"*.dat"));
            return paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase);
        }
        private static bool Same(string a, string b) => b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        internal static string Hash(string value)
        { using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value))); }

        internal bool MatchesSavedMap()
        {
            bool equal = ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Map(File.ReadAllText(MapPath))) ==
                ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Map(MapJson));
            if (BookmarkPath != null) equal &= File.Exists(BookmarkPath) && ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Bookmarks(JObject.Parse(File.ReadAllText(BookmarkPath))["bookmarks"])) ==
                ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Bookmarks(JObject.Parse(BookmarkJson)["bookmarks"]));
            if (AudioPath != null) equal &= File.Exists(AudioPath) && ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Audio(File.ReadAllText(AudioPath))) == ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Audio(AudioJson));
            equal &= ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Info(File.ReadAllText(Path.Combine(Directory,"info.dat")),MapPath)) ==
                ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Info(InfoJson,MapPath));
            return equal;
        }
    }
}
