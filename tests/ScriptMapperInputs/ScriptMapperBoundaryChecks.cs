using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Beatmap.Base.Customs;
using ChroMapper_CameraMovement.Util;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// ScriptMapperInputs.Program.Main: call once after the version loop, immediately
// before Projection(): ScriptMapperBoundaryChecks.Run(Check);
// All inputs are owned managed objects. No host singleton/settings/map, Unity
// object, filesystem, event, or patch state is changed, even if an assertion fails.
// Complements (does not repeat) CommandCheck's 10k-event traversal and UiChecks'
// broad depth/cycle rejection: exact limits, mixed-container aliases, and format
// selection below each have one small set of assertions.
internal static class ScriptMapperBoundaryChecks
{
    private static readonly MethodInfo CopyMethod = typeof(ScriptMapperInput).GetMethod(
        "CopyForSerialization", BindingFlags.Static | BindingFlags.NonPublic);

    internal static void Run(Action<bool, string> check)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        JsonBoundary(check);
        GraphBoundary(check);
        ProjectionBoundary(check);
    }

    private static void JsonBoundary(Action<bool, string> check)
    {
        var depth64 = Chain(64);
        var depth64Copy = (SimpleJSON.JSONArray)Copy(depth64, "boundary-depth64");
        SimpleJSON.JSONNode original = depth64, copied = depth64Copy;
        bool separate = true;
        for (int i = 0; i < 64; i++)
        {
            separate &= !ReferenceEquals(original, copied) && original.Count == 1 && copied.Count == 1;
            original = original[0]; copied = copied[0];
        }
        check(separate && !ReferenceEquals(original, copied) && original.Count == 0 && copied.Count == 0,
            "Input boundary: JSON at exactly depth 64 copies every level without aliasing the source");
        check(Guarded(Chain(65), "boundary-depth65", ".json[0]"),
            "Input boundary: JSON at depth 65 is rejected with the diagnostic path");
        var cycle = new SimpleJSON.JSONObject();
        var child = new SimpleJSON.JSONArray();
        cycle["child"] = child; child.Add(cycle);
        check(Guarded(cycle, "boundary-cycle", ".json[0].json[0]") && ReferenceEquals(child[0], cycle),
            "Input boundary: a mixed object/array JSON cycle is rejected without breaking the source edge");

        var shared = new SimpleJSON.JSONObject(); shared["value"] = 3;
        var container = new SimpleJSON.JSONArray(); container.Add(shared); container.Add(shared);
        var jsonRoots = (object[])Copy(new object[] { container, container }, "boundary-json-alias");
        var jsonCopy = (SimpleJSON.JSONArray)jsonRoots[0];
        check(ReferenceEquals(jsonRoots[0], jsonRoots[1]) && !ReferenceEquals(jsonCopy, container) &&
            !ReferenceEquals(jsonCopy[0], shared) && !ReferenceEquals(jsonCopy[0], jsonCopy[1]) &&
            jsonCopy[0]["value"].AsInt == 3 && jsonCopy[1]["value"].AsInt == 3,
            "Input boundary: seen preserves repeated JSON roots while host JSON.Clone independently copies shared descendants");
    }

    private static void GraphBoundary(Action<bool, string> check)
    {
        var shared = new BaseBookmark { JsonTime = 8, Name = "shared" };
        var key = new BaseBookmark { JsonTime = 1, Name = "key" };
        var opaque = new object();
        var list = new ArrayList();
        var dictionary = new Hashtable();
        var array = new object[3];
        list.Add(shared); list.Add(dictionary); list.Add(list);
        dictionary.Add(key, list); dictionary.Add("shared", shared); dictionary.Add("array", array);
        array[0] = dictionary; array[1] = shared;
        var source = new object[] { shared, shared, list, list, dictionary, dictionary, array, array, key, opaque, null };
        var clone = (object[])Copy(source, "boundary-mixed-graph");
        var copiedBookmark = (BaseBookmark)clone[0];
        var copiedList = (ArrayList)clone[2];
        var copiedDictionary = (Hashtable)clone[4];
        var copiedArray = (object[])clone[6];
        check(!ReferenceEquals(clone, source) && clone.Length == source.Length && clone[10] == null && ReferenceEquals(clone[9], opaque),
            "Input boundary: object-array shape/null are copied while unsupported opaque objects remain shared");
        check(!ReferenceEquals(copiedBookmark, shared) && ReferenceEquals(clone[0], clone[1]) &&
            ReferenceEquals(copiedList[0], copiedBookmark) && ReferenceEquals(copiedDictionary["shared"], copiedBookmark) &&
            ReferenceEquals(copiedArray[1], copiedBookmark) && copiedBookmark.JsonTime == 8 && copiedBookmark.Name == "shared",
            "Input boundary: a BaseItem shared by list/dictionary/array becomes one independent copied object");
        check(!ReferenceEquals(copiedList, list) && ReferenceEquals(clone[2], clone[3]) &&
            ReferenceEquals(copiedList[2], copiedList) && ReferenceEquals(copiedList[1], copiedDictionary) &&
            !ReferenceEquals(copiedDictionary, dictionary) && ReferenceEquals(clone[4], clone[5]) &&
            ReferenceEquals(copiedDictionary[key], copiedList),
            "Input boundary: list self-cycles and list/dictionary back-edges retain their copied identities");
        check(!ReferenceEquals(clone[8], key) && copiedDictionary.Keys.Cast<object>().Any(k => ReferenceEquals(k, key)) &&
            !copiedDictionary.Keys.Cast<object>().Any(k => ReferenceEquals(k, clone[8])),
            "Input boundary: dictionary keys remain the original objects even when that key is copied elsewhere as a value");
        check(!ReferenceEquals(copiedArray, array) && ReferenceEquals(clone[6], clone[7]) && copiedArray.Length == 3 &&
            ReferenceEquals(copiedArray[0], copiedDictionary) && ReferenceEquals(copiedDictionary["array"], copiedArray) && copiedArray[2] == null,
            "Input boundary: repeated arrays and dictionary/array cycles retain order, identity and null slots");
        copiedBookmark.Name = "changed"; copiedList.Add("only clone");
        copiedDictionary.Remove("shared"); copiedArray[2] = "only clone";
        check(shared.Name == "shared" && list.Count == 3 && ReferenceEquals(list[2], list) && dictionary.Count == 3 &&
            ReferenceEquals(dictionary["shared"], shared) && ReferenceEquals(dictionary[key], list) &&
            array[2] == null && ReferenceEquals(array[0], dictionary),
            "Input boundary: mutating copied objects and containers leaves all source values and cycle edges unchanged");
    }

    private static void ProjectionBoundary(Action<bool, string> check)
    {
        var first = Map("{\"_customData\":{\"_bookmarks\":[{\"_time\":8,\"_name\":\"first\",\"color\":1},{\"_time\":8,\"_name\":\"second\"}]}}");
        var reverse = Map("{\"_customData\":{\"_bookmarks\":[{\"_time\":8,\"_name\":\"second\"},{\"_time\":8,\"_name\":\"first\"}]}}");
        check(first["v2Bookmarks"].Select(b => (string)b["_name"]).SequenceEqual(new[] { "first", "second" }) &&
            Canonical(first) != Canonical(reverse) && first["v2Bookmarks"][0]["color"] == null,
            "Input boundary: equal-beat bookmark command order affects the key while unrelated bookmark fields are omitted");
        var absent = Map("{}");
        var nullBookmarks = Map("{\"_customData\":{\"_bookmarks\":null}}");
        var emptyBookmarks = Map("{\"_customData\":{\"_bookmarks\":[]}}");
        check(absent.Property("v2Bookmarks") == null && nullBookmarks["v2Bookmarks"].Type == JTokenType.Null &&
            emptyBookmarks["v2Bookmarks"] is JArray empty && empty.Count == 0 &&
            new[] { Canonical(absent), Canonical(nullBookmarks), Canonical(emptyBookmarks) }.Distinct().Count() == 3,
            "Input boundary: missing, explicit null and empty bookmark arrays remain distinct projected inputs");
        var formats = Map("{\"_customData\":{\"_bookmarks\":[]},\"customData\":{\"bookmarks\":[{\"b\":2,\"n\":\"v3\"}]},\"_bookmarks\":[{\"_time\":4,\"_name\":\"legacy\"}]}");
        check(formats.Count == 3 && formats["v2Bookmarks"] is JArray v2 && v2.Count == 0 &&
            (string)formats["v3Bookmarks"][0]["n"] == "v3" && (string)formats["legacyBookmarks"][0]["_name"] == "legacy",
            "Input boundary: projection retains all three bookmark sources instead of selecting a single parser fallback");

        var emptyNotes = Map("{\"_notes\":[],\"colorNotes\":[{\"b\":99}]}");
        var nullNotes = Map("{\"_notes\":null,\"colorNotes\":[{\"b\":99}]}");
        var absentNotes = Map("{\"colorNotes\":[{\"b\":99}]}");
        check(emptyNotes.Property("lastNote") == null && (int)nullNotes["lastNote"]["b"] == 99 &&
            JToken.DeepEquals(nullNotes, absentNotes),
            "Input boundary: an empty _notes array wins over colorNotes, while missing/null _notes falls back to colorNotes");
        var v2Last = Map("{\"_notes\":[{\"_time\":40},{\"_time\":3}],\"colorNotes\":[{\"b\":99}]}");
        var v3Last = Map("{\"colorNotes\":[{\"b\":40},{\"b\":3}]}");
        check((int)v2Last["lastNote"]["_time"] == 3 && v2Last["lastNote"]["b"] == null && (int)v3Last["lastNote"]["b"] == 3,
            "Input boundary: the last array element defines the terminal note, preserving _notes priority rather than taking the largest beat");

        var mapPath = Path.Combine(Path.GetTempPath(), "Projection-only-no-files", "ExpertPlus.dat");
        const string info = "{\"difficultyBeatmaps\":[{\"beatmapDataFilename\":\"expertplus.dat\",\"characteristic\":\"wrong-case\",\"difficulty\":\"ExpertPlus\"},{\"beatmapDataFilename\":\"ExpertPlus.dat\",\"characteristic\":\"Standard\",\"difficulty\":\"ExpertPlus\",\"ignored\":1},{\"beatmapDataFilename\":\"Other.dat\",\"characteristic\":\"wrong-file\",\"difficulty\":\"ExpertPlus\"},{\"beatmapDataFilename\":\"ExpertPlus.dat\",\"characteristic\":\"Lawless\",\"difficulty\":\"ExpertPlus\"}]}";
        var difficulty = ScriptMapperInputProjection.Info(info, mapPath)["difficulty"];
        check(difficulty.Select(d => (string)d["characteristic"]).SequenceEqual(new[] { "Standard", "Lawless" }) &&
            difficulty.All(d => (string)d["beatmapDataFilename"] == "ExpertPlus.dat" && d["ignored"] == null),
            "Input boundary: v4 difficulty selection uses the exact-case basename and retains every matching entry in source order");
        var noDifficulties = (JObject)ScriptMapperInputProjection.Info("{}", mapPath);
        var noMatch = (JObject)ScriptMapperInputProjection.Info("{\"difficultyBeatmaps\":[{\"beatmapDataFilename\":\"expertplus.dat\"}]}", mapPath);
        check(noDifficulties.Property("difficulty") == null && noMatch["difficulty"] is JArray unmatched && unmatched.Count == 0,
            "Input boundary: a missing v4 difficulty list differs from an existing list with no exact filename match");

        var canonicalSource = JObject.Parse("{\"z\":1,\"a\":[{\"y\":2,\"x\":1},{\"x\":3}]}");
        var before = canonicalSource.ToString(Formatting.None);
        var reorderedProperties = JObject.Parse("{\"a\":[{\"x\":1,\"y\":2},{\"x\":3}],\"z\":1}");
        var reorderedArray = JObject.Parse("{\"a\":[{\"x\":3},{\"x\":1,\"y\":2}],\"z\":1}");
        check(Canonical(canonicalSource) == Canonical(reorderedProperties) && Canonical(canonicalSource) != Canonical(reorderedArray) &&
            canonicalSource.ToString(Formatting.None) == before,
            "Input boundary: canonicalization ignores object property order, preserves array order, and never mutates its source");
    }

    private static SimpleJSON.JSONArray Chain(int depth)
    {
        var root = new SimpleJSON.JSONArray(); var current = root;
        for (int i = 0; i < depth; i++) { var next = new SimpleJSON.JSONArray(); current.Add(next); current = next; }
        return root;
    }
    private static bool Guarded(object value, string path, string pathSuffix)
    {
        try { Copy(value, path); return false; }
        catch (InvalidOperationException e)
        {
            return e.Message.StartsWith("Diagnostic JSON copy guard:", StringComparison.Ordinal) && e.Message.Contains(path + pathSuffix);
        }
    }
    private static object Copy(object value, string path)
    {
        try { return CopyMethod.Invoke(null, new object[] { value, null, 0, path }); }
        catch (TargetInvocationException e) when (e.InnerException != null)
        { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); throw; }
    }
    private static JObject Map(string json) => (JObject)ScriptMapperInputProjection.Map(json);
    private static string Canonical(JToken token) => ScriptMapperInputProjection.Canonical(token);
}
