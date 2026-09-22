using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ChroMapper_CameraMovement.Util
{
    // Only fields read by ScriptMapper's CheckBpm / MakeRawB belong in the key.
    // Keep array order and missing-vs-empty distinctions: the Python-compatible
    // parser uses both when selecting a format and resolving equal-beat commands.
    internal static class ScriptMapperInputProjection
    {
        internal static JToken Map(string json)
        {
            var map = JObject.Parse(json);
            var result = new JObject();
            var events = map["_events"] as JArray;
            var bpmEvents = events == null ? null : new JArray(events.Where(x => (int?)x["_type"] == 100)
                .Select(x => Pick(x, "_type", "_time", "_floatValue")));
            if (bpmEvents != null) result["_events"] = bpmEvents;
            Copy(result, "_BPMChanges", ProjectArray(map["_customData"]?["_BPMChanges"], "_time", "_BPM", "_beatsPerBar"));
            Copy(result, "bpmEvents", ProjectArray(map["bpmEvents"], "b", "m"));
            Copy(result, "v2Bookmarks", Bookmarks(map["_customData"]?["_bookmarks"]));
            Copy(result, "v3Bookmarks", Bookmarks(map["customData"]?["bookmarks"]));
            Copy(result, "legacyBookmarks", Bookmarks(map["_bookmarks"]));
            var notes = map["_notes"] as JArray ?? map["colorNotes"] as JArray;
            // No note geometry, direction or color is read by MakeRawB.
            if (notes != null && notes.Count != 0) result["lastNote"] = Pick(notes.Last, "_time", "b");
            return result;
        }

        internal static JToken Info(string json, string mapPath)
        {
            var info = JObject.Parse(json);
            var result = Pick(info, "_beatsPerMinute");
            if (info["audio"] != null) result["audio"] = Pick(info["audio"], "bpm", "audioDataFilename");
            var difficulties = info["difficultyBeatmaps"] as JArray;
            if (difficulties != null) result["difficulty"] = new JArray(difficulties
                .Where(x => (string)x["beatmapDataFilename"] == Path.GetFileName(mapPath))
                .Select(x => Pick(x, "beatmapDataFilename", "characteristic", "difficulty")));
            return result;
        }

        internal static JToken Bookmarks(JToken array) => ProjectArray(array, "_time", "_name", "b", "n", "beat", "text");
        internal static JToken Audio(string json)
        {
            var audio = JObject.Parse(json);
            var result = Pick(audio, "songFrequency");
            Copy(result, "bpmData", ProjectArray(audio["bpmData"], "si", "ei", "sb", "eb"));
            return result;
        }
        internal static string Canonical(JToken token) => Sort(token).ToString(Formatting.None);
        private static JToken Sort(JToken token)
        {
            if (token is JObject obj) return new JObject(obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => new JProperty(p.Name, Sort(p.Value))));
            if (token is JArray array) return new JArray(array.Select(Sort));
            return token.DeepClone();
        }
        private static JObject Pick(JToken token, params string[] names)
        {
            var result = new JObject();
            foreach (var name in names) Copy(result, name, token?[name]);
            return result;
        }
        private static JToken ProjectArray(JToken token, params string[] names) => token is JArray array
            ? new JArray(array.Select(x => Pick(x, names))) : token?.DeepClone();
        private static void Copy(JObject target, string name, JToken value)
        { if (value != null) target[name] = value.DeepClone(); }
    }
}
