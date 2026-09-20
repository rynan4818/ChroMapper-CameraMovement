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
    /// <summary>Capture Unity-owned map data on the main thread; freeze disk dependencies on a worker.</summary>
    internal sealed class ScriptMapperInput
    {
        internal string MapPath, MapJson, InfoJson, BookmarkPath, BookmarkJson, AudioPath, AudioJson;
        internal string FrozenStamp;
        internal string EditorSignature => MapPath + "\n" + MapJson + "\n" + InfoJson + "\n" + BookmarkJson + "\n" + AudioJson;
        internal string Directory => Path.GetDirectoryName(MapPath);
        internal static ScriptMapperInput Capture()
        {
            var song = BeatSaberSongContainer.Instance;
            var path = Path.GetFullPath(Path.Combine(song.Info.Directory, song.MapDifficultyInfo.BeatmapFileName));
            var info = JObject.Parse((song.Info.MajorVersion == 4 ? Beatmap.Info.V4Info.GetOutputJson(song.Info) : Beatmap.Info.V2Info.GetOutputJson(song.Info)).ToString());
            // BaseDifficulty.ToJson is deliberately unimplemented in this host.
            // Use the exact serializers selected by BaseDifficulty.Save.
            var version = Settings.Instance.MapVersion;
            var mapJson = version == 2 ? Beatmap.V2.V2Difficulty.GetOutputJson(song.Map) :
                version == 3 ? Beatmap.V3.V3Difficulty.GetOutputJson(song.Map) :
                version == 4 ? Beatmap.V4.V4Difficulty.GetOutputJson(song.Map) : throw new NotSupportedException("Unsupported beatmap save format.");
            var input = new ScriptMapperInput { MapPath = path, MapJson = mapJson.ToString(), InfoJson = info.ToString(Newtonsoft.Json.Formatting.None) };
            if (version >= 4) {
                input.BookmarkPath = Path.Combine(song.Info.Directory, "Bookmarks", "ChroMapper." + song.MapDifficultyInfo.Characteristic + song.MapDifficultyInfo.Difficulty + ".bookmarks.dat");
                input.BookmarkJson = typeof(Beatmap.Base.BaseDifficulty).GetMethod("GetOfficialBookmarkOutputJson", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(song.Map, new object[] { song.MapDifficultyInfo.Characteristic, song.MapDifficultyInfo.Difficulty }).ToString();
            }
            if (song.Info.MajorVersion == 4) {
                var bpmInfo = new Beatmap.Info.BaseBpmInfo().InitWithSongContainerInstance();
                if (bpmInfo.AudioSamples > 0 && !(bool)typeof(Beatmap.Base.BaseDifficulty).GetMethod("IsEmpty", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(song.Map, null)) {
                    bpmInfo.BpmRegions = Beatmap.Info.BaseBpmInfo.GetBpmInfoRegions(song.Map.BpmEvents,song.Info.BeatsPerMinute,bpmInfo.AudioSamples,bpmInfo.AudioFrequency);
                    input.AudioPath = Path.Combine(song.Info.Directory,Beatmap.Info.BaseBpmInfo.GetOutputFileName(song.Info.MajorVersion,song.Info));
                    input.AudioJson = Beatmap.Info.V4AudioData.GetOutputJson(bpmInfo).ToString();
                }
            }
            return input;
        }
        internal ScriptMapperSnapshot Freeze(out string fingerprint)
        {
            string beforeAll = DependencyStamp();
            var files = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var dirs = new List<string>();
            foreach (var path in DependencyPaths()) {
                var before = new FileInfo(path);
                var stamp = before.LastWriteTimeUtc; var length = before.Length;
                var text = File.ReadAllText(path);
                var after = new FileInfo(path);
                if (stamp != after.LastWriteTimeUtc || length != after.Length) throw new IOException("Input files are being updated. Please generate again.");
                files[Path.GetFullPath(path)] = text;
            }
            var scriptDir = Path.Combine(Directory,"script");
            if (System.IO.Directory.Exists(scriptDir)) dirs.Add(scriptDir);
            files[MapPath] = MapJson;
            files[Path.Combine(Directory,"info.dat")] = InfoJson;
            if (BookmarkPath != null) files[BookmarkPath] = BookmarkJson;
            if (AudioPath != null) files[AudioPath] = AudioJson;
            FrozenStamp = DependencyStamp();
            if (beforeAll != FrozenStamp) throw new IOException("Input files are being updated. Please generate again.");
            fingerprint = Hash(string.Join("\n", files.OrderBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).Select(x=>x.Key+"\n"+x.Value)) + "\n" + string.Join("\n",dirs));
            return new ScriptMapperSnapshot(MapPath,files,dirs);
        }
        internal string DependencyStamp() => string.Join("\n", DependencyPaths().OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).Select(x=>{var f=new FileInfo(x);return x+":"+f.Length+":"+f.LastWriteTimeUtc.Ticks;}));
        private IEnumerable<string> DependencyPaths()
        {
            var paths = new List<string>();
            var csv = Path.Combine(Directory,"input.csv"); if (File.Exists(csv)) paths.Add(csv);
            var audioName = (string)JObject.Parse(InfoJson)["audio"]?["audioDataFilename"];
            if (!string.IsNullOrEmpty(audioName)) {var path=Path.Combine(Directory,audioName);if(File.Exists(path)) paths.Add(path);}
            var scripts = Path.Combine(Directory,"script");
            if (System.IO.Directory.Exists(scripts)) paths.AddRange(System.IO.Directory.GetFiles(scripts,"*.json",SearchOption.AllDirectories));
            // Include saved V4 bookmark metadata if present; live data overrides the selected difficulty.
            var bookmarks = Path.Combine(Directory,"Bookmarks");
            if (System.IO.Directory.Exists(bookmarks)) paths.AddRange(System.IO.Directory.GetFiles(bookmarks,"*.dat"));
            return paths.Distinct(StringComparer.OrdinalIgnoreCase);
        }
        internal static string Hash(string value)
        { using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value))); }
        internal bool MatchesSavedMap()
        {
            bool equal = Canonical(File.ReadAllText(MapPath)) == Canonical(MapJson);
            if (BookmarkPath != null) equal &= File.Exists(BookmarkPath) && Canonical(File.ReadAllText(BookmarkPath)) == Canonical(BookmarkJson);
            if (AudioPath != null) equal &= File.Exists(AudioPath) && Canonical(File.ReadAllText(AudioPath)) == Canonical(AudioJson);
            var savedInfo = JObject.Parse(File.ReadAllText(Path.Combine(Directory,"info.dat")));
            var expectedInfo = JObject.Parse(InfoJson);
            equal &= Canonical((savedInfo["_beatsPerMinute"] ?? savedInfo["audio"]?["bpm"]).ToString()) == Canonical((expectedInfo["_beatsPerMinute"] ?? expectedInfo["audio"]?["bpm"]).ToString());
            return equal;
        }
        private static string Canonical(string text) => JToken.Parse(text).ToString(Newtonsoft.Json.Formatting.None);
    }
}
