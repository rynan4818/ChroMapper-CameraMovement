using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Run against the unchanged product first. The caller owns and removes outputDirectory
// (Program.Scratch); all files created here stay in its unique settings/movement-* child.
static class MovementOptionsPersistenceChecks
{
    private static readonly string[] FieldNames = {
        "movementFileName", "saberFileName", "saberEnabled", "playersPlaceOffset"
    };

    public static void Run(Action<bool, string> check, string outputDirectory)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("A temporary output directory is required.", nameof(outputDirectory));
        string parent = Path.GetFullPath(outputDirectory);
        string temporaryRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!parent.StartsWith(temporaryRoot, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Movement settings checks must run below Path.GetTempPath().", nameof(outputDirectory));
        string scratch = Path.Combine(parent, "settings", "movement-" + Guid.NewGuid().ToString("N"));

        var instance = typeof(BeatSaberSongContainer).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
        if (instance == null) throw new InvalidOperationException("The isolated song fixture cannot replace the song singleton.");
        object originalSong = instance.GetValue(null);
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        GameObject fixture = null;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var info = Beatmap.Info.V2Info.GetFromJson(SimpleJSON.JSON.Parse(
                "{\"_version\":\"2.1.0\",\"_beatsPerMinute\":120,\"_difficultyBeatmapSets\":[]}"));
            fixture = new GameObject("Isolated movement settings");
            fixture.SetActive(false); // BeatSaberSongContainer.Awake would destroy the existing singleton.
            var song = fixture.AddComponent<BeatSaberSongContainer>();
            song.Info = info;
            instance.SetValue(null, song);

            // Establish the current host's reflection order independently of JSON insertion order.
            // Expected values below are explicit, not a copy of the product's conversion loop.
            string[] memberOrder = typeof(MovementPlayerOptions).GetMembers(BindingFlags.Instance | BindingFlags.Public)
                .OfType<FieldInfo>().Select(field => field.Name).ToArray();
            check(memberOrder.SequenceEqual(FieldNames), "movement settings fixture member order: " + string.Join(",", memberOrder));

            MissingAndPartial(check, info, scratch);
            ReadFailures(check, info, scratch);
            RoundTrips(check, info, scratch);
            InvalidFields(check, info, scratch);
            CultureCrossRead(check, info, scratch);
            SaveFailures(check, info, scratch);
        }
        finally
        {
            try { if (fixture != null) UnityEngine.Object.DestroyImmediate(fixture); }
            finally
            {
                try { instance.SetValue(null, originalSong); }
                finally
                {
                    try { CultureInfo.CurrentCulture = originalCulture; }
                    finally { CultureInfo.CurrentUICulture = originalUiCulture; }
                }
            }
        }
    }

    private static void MissingAndPartial(Action<bool, string> check, Beatmap.Info.BaseInfo info, string scratch)
    {
        info.Directory = Path.Combine(scratch, "missing", "song");
        string path = MovementPlayerOptions.GetSettingFile();
        check(path == Path.Combine(info.Directory, "Movement_Player_Setting.json"), "movement settings use the active song directory and existing filename");
        CheckValues(check, MovementPlayerOptions.SettingLoad(), "", "", true, 0, "missing file defaults");
        check(!Directory.Exists(info.Directory), "missing movement settings load does not create the song directory");

        Write(info, Path.Combine(scratch, "partial"), new JObject {
            ["movementFileName"] = "recording-only.movement", ["futureOption"] = new JObject { ["nested"] = 7 }
        });
        CheckValues(check, ReadUnchanged(check), "recording-only.movement", "", true, 0, "missing fields retain defaults and unknown fields are ignored");
        Write(info, Path.Combine(scratch, "empty-object"), new JObject());
        CheckValues(check, ReadUnchanged(check), "", "", true, 0, "empty object defaults");
        Write(info, Path.Combine(scratch, "typed-values"), new JObject {
            ["saberEnabled"] = false, ["playersPlaceOffset"] = 1.25
        });
        CheckValues(check, ReadUnchanged(check), "", "", false, 1.25f, "JSON boolean and number values are accepted");
        Write(info, Path.Combine(scratch, "explicit-nulls"), new JObject {
            ["movementFileName"] = JValue.CreateNull(), ["saberFileName"] = JValue.CreateNull(),
            ["saberEnabled"] = JValue.CreateNull(), ["playersPlaceOffset"] = JValue.CreateNull()
        });
        CheckValues(check, ReadUnchanged(check), "", "", true, 0, "explicit JSON null is skipped like a missing field");
    }

    private static void ReadFailures(Action<bool, string> check, Beatmap.Info.BaseInfo info, string scratch)
    {
        Write(info, Path.Combine(scratch, "malformed-json"), new JObject());
        string path = MovementPlayerOptions.GetSettingFile();
        File.WriteAllText(path, "]");
        byte[] preserved = File.ReadAllBytes(path);
        Exception failure = Catch(() => MovementPlayerOptions.SettingLoad());
        check(failure?.GetType().Name == "JSONParseException", "movement settings malformed JSON exception propagates: " + failure?.GetType().Name);
        check(preserved.SequenceEqual(File.ReadAllBytes(path)), "movement settings failed parse preserves the input bytes");

        Write(info, Path.Combine(scratch, "locked-reader"), new JObject { ["movementFileName"] = "read-lock.movement" });
        path = MovementPlayerOptions.GetSettingFile();
        preserved = File.ReadAllBytes(path);
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            failure = Catch(() => MovementPlayerOptions.SettingLoad());
        check(failure is IOException, "movement settings exclusive file lock read failure propagates: " + failure?.GetType().Name);
        check(preserved.SequenceEqual(File.ReadAllBytes(path)), "movement settings failed read preserves the input bytes");
    }

    private static void RoundTrips(Action<bool, string> check, Beatmap.Info.BaseInfo info, string scratch)
    {
        foreach (string culture in new[] { "en-US", "de-DE" })
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            info.Directory = Path.Combine(scratch, "roundtrip-" + culture, "new", "parent");
            var source = new MovementPlayerOptions {
                movementFileName = "folder\\日本語\\\"record\"\n\t.movement",
                saberFileName = "  saber path\\example.saber  ", saberEnabled = false, playersPlaceOffset = 1.25f
            };
            check(!Directory.Exists(info.Directory), "movement settings fixture starts without a parent: " + culture);
            source.SettingSave();
            string path = MovementPlayerOptions.GetSettingFile();
            check(Directory.Exists(info.Directory) && File.Exists(path), "movement settings save creates missing parent directories: " + culture);
            var json = JObject.Parse(File.ReadAllText(path));
            check(json.Properties().Select(property => property.Name).SequenceEqual(FieldNames), "movement settings save writes exactly the four fields in member order: " + culture);
            check(json.Properties().All(property => property.Value.Type == JTokenType.String), "movement settings save keeps every JSON value a string: " + culture);
            check((string)json["saberEnabled"] == "False" && (string)json["playersPlaceOffset"] == (culture == "de-DE" ? "1,25" : "1.25"),
                "movement settings save retains bool casing and current-culture float text: " + culture);
            CheckValues(check, ReadUnchanged(check), source.movementFileName, source.saberFileName, false, 1.25f,
                "movement settings escaped strings and numeric roundtrip: " + culture);

            // A shorter second save must replace old text, including fields from a future file.
            json["futureOption"] = new string('x', 400);
            File.WriteAllText(path, json.ToString(Formatting.Indented));
            new MovementPlayerOptions().SettingSave();
            var overwritten = JObject.Parse(File.ReadAllText(path));
            check(overwritten.Properties().Select(property => property.Name).SequenceEqual(FieldNames), "movement settings overwrite removes old unknown fields without trailing text: " + culture);
            CheckValues(check, MovementPlayerOptions.SettingLoad(), "", "", true, 0, "movement settings default save roundtrip: " + culture);
        }
    }

    private static void InvalidFields(Action<bool, string> check, Beatmap.Info.BaseInfo info, string scratch)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var invalidBoolean = new JObject {
            ["movementFileName"] = "earlier.movement", ["saberFileName"] = "earlier.saber",
            ["saberEnabled"] = "not-a-bool", ["playersPlaceOffset"] = "2.75"
        };
        foreach (bool reverseJson in new[] { false, true })
        {
            var properties = reverseJson ? invalidBoolean.Properties().Reverse() : invalidBoolean.Properties();
            var reordered = new JObject(properties.Select(property => new JProperty(property.Name, property.Value.DeepClone())));
            Write(info, Path.Combine(scratch, reverseJson ? "invalid-bool-reverse" : "invalid-bool-forward"), reordered);
            var loaded = LoadWithErrors(check, new[] { "saberEnabled" });
            CheckValues(check, loaded, "", "", true, 2.75f,
                "invalid bool resets earlier fields but later member loads, independent of JSON order: " + reverseJson);
        }

        Write(info, Path.Combine(scratch, "invalid-last-field"), new JObject {
            ["playersPlaceOffset"] = "not-a-float", ["saberEnabled"] = "False",
            ["saberFileName"] = "earlier.saber", ["movementFileName"] = "earlier.movement"
        });
        CheckValues(check, LoadWithErrors(check, new[] { "playersPlaceOffset" }), "", "", true, 0,
            "invalid last member resets all settings even when it is the first JSON property");

        Write(info, Path.Combine(scratch, "two-invalid-fields"), new JObject {
            ["movementFileName"] = "earlier.movement", ["saberFileName"] = "earlier.saber",
            ["saberEnabled"] = "not-a-bool", ["playersPlaceOffset"] = "not-a-float"
        });
        CheckValues(check, LoadWithErrors(check, new[] { "saberEnabled", "playersPlaceOffset" }), "", "", true, 0,
            "load continues after a field error and each later invalid member resets again");
    }

    private static void CultureCrossRead(Action<bool, string> check, Beatmap.Info.BaseInfo info, string scratch)
    {
        foreach (string writtenCulture in new[] { "en-US", "de-DE" })
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(writtenCulture);
            info.Directory = Path.Combine(scratch, "cross-culture-" + writtenCulture);
            new MovementPlayerOptions { playersPlaceOffset = 1.25f }.SettingSave();
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(writtenCulture == "en-US" ? "de-DE" : "en-US");
            // Characterize the existing CurrentCulture conversion, including its surprising
            // interpretation of the other locale's decimal separator as a grouping separator.
            CheckValues(check, ReadUnchanged(check), "", "", true, 125f,
                "movement settings retain current-culture cross-read behavior from " + writtenCulture);
        }
    }

    private static void SaveFailures(Action<bool, string> check, Beatmap.Info.BaseInfo info, string scratch)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var source = new MovementPlayerOptions {
            movementFileName = "keep.movement", saberFileName = "keep.saber", saberEnabled = false, playersPlaceOffset = -3.5f
        };
        Write(info, Path.Combine(scratch, "failed-serialization"), new JObject { ["movementFileName"] = "preserved.movement" });
        byte[] preserved = File.ReadAllBytes(MovementPlayerOptions.GetSettingFile());
        Exception failure = Catch(() => new MovementPlayerOptions { movementFileName = null }.SettingSave());
        check(failure is NullReferenceException, "movement settings null string serialization failure propagates: " + failure?.GetType().Name);
        check(preserved.SequenceEqual(File.ReadAllBytes(MovementPlayerOptions.GetSettingFile())), "movement settings serialization fails before truncating the existing file");

        Write(info, Path.Combine(scratch, "locked-writer"), new JObject { ["movementFileName"] = "write-lock.movement" });
        string path = MovementPlayerOptions.GetSettingFile();
        preserved = File.ReadAllBytes(path);
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            failure = Catch(source.SettingSave);
        check(failure is IOException, "movement settings exclusive file lock write failure propagates: " + failure?.GetType().Name);
        check(preserved.SequenceEqual(File.ReadAllBytes(path)), "movement settings failed locked write preserves the input bytes");

        info.Directory = Path.Combine(scratch, "failed-serialization-new-parent", "nested");
        path = MovementPlayerOptions.GetSettingFile();
        check(!Directory.Exists(info.Directory), "movement settings null serialization fixture starts without a parent");
        failure = Catch(() => new MovementPlayerOptions { movementFileName = null }.SettingSave());
        check(failure is NullReferenceException, "movement settings null string serialization after parent creation propagates: " + failure?.GetType().Name);
        check(Directory.Exists(info.Directory) && !File.Exists(path), "movement settings creates the missing parent before serialization fails without creating a settings file");

        string parentFile = Path.Combine(scratch, "blocked-parent");
        // Set Directory while it is absent: BaseInfo's setter probes Info.dat.
        info.Directory = parentFile;
        File.WriteAllText(parentFile, "parent-file-sentinel");
        failure = Catch(source.SettingSave);
        check(IsFileFailure(failure), "movement settings parent creation failure propagates: " + failure?.GetType().Name);
        check(File.ReadAllText(parentFile) == "parent-file-sentinel", "movement settings failed parent creation preserves the blocking file");
        CheckValues(check, source, "keep.movement", "keep.saber", false, -3.5f, "failed save leaves the settings object unchanged");

        info.Directory = Path.Combine(scratch, "blocked-target");
        path = MovementPlayerOptions.GetSettingFile();
        Directory.CreateDirectory(path);
        string sentinel = Path.Combine(path, "keep.txt");
        File.WriteAllText(sentinel, "target-directory-sentinel");
        failure = Catch(source.SettingSave);
        check(IsFileFailure(failure), "movement settings writing to a directory propagates failure: " + failure?.GetType().Name);
        check(Directory.Exists(path) && File.ReadAllText(sentinel) == "target-directory-sentinel", "movement settings failed write preserves the existing directory and contents");
    }

    private static void Write(Beatmap.Info.BaseInfo info, string directory, JObject json)
    {
        info.Directory = directory;
        Directory.CreateDirectory(directory);
        File.WriteAllText(MovementPlayerOptions.GetSettingFile(), json.ToString(Formatting.Indented));
    }

    private static MovementPlayerOptions ReadUnchanged(Action<bool, string> check)
    {
        string path = MovementPlayerOptions.GetSettingFile();
        byte[] before = File.ReadAllBytes(path);
        var loaded = MovementPlayerOptions.SettingLoad();
        check(before.SequenceEqual(File.ReadAllBytes(path)), "movement settings load leaves its input bytes unchanged");
        return loaded;
    }

    private static MovementPlayerOptions LoadWithErrors(Action<bool, string> check, string[] fields)
    {
        var errors = new List<string>();
        Application.LogCallback onLog = (message, stack, type) => {
            if (type == LogType.Error || type == LogType.Exception) errors.Add(message);
        };
        Application.logMessageReceived += onLog;
        MovementPlayerOptions loaded;
        try { loaded = ReadUnchanged(check); }
        finally { Application.logMessageReceived -= onLog; }
        check(errors.Count == fields.Length && fields.Select((field, index) => errors[index].Contains(" " + field + " member to load ERROR!")).All(value => value),
            "movement settings report each invalid member in traversal order: " + string.Join(",", fields));
        return loaded;
    }

    private static void CheckValues(Action<bool, string> check, MovementPlayerOptions options,
        string movement, string saber, bool enabled, float offset, string description)
    {
        check(options != null && options.movementFileName == movement && options.saberFileName == saber &&
            options.saberEnabled == enabled && options.playersPlaceOffset == offset, description);
    }

    private static Exception Catch(Action action)
    {
        try { action(); return null; }
        catch (Exception exception) { return exception; }
    }

    private static bool IsFileFailure(Exception exception) => exception is IOException || exception is UnauthorizedAccessException;
}
