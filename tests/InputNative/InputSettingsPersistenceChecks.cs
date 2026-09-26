using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Input;
using Newtonsoft.Json;
using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;

static class InputSettingsPersistenceChecks
{
    public static void Run(Action<bool, string> check, string scratch)
    {
        if (string.IsNullOrWhiteSpace(scratch)) throw new ArgumentException("A scratch directory is required.", nameof(scratch));
        string scratchRoot = Path.GetFullPath(scratch);
        string directory = Path.GetFullPath(Path.Combine(scratchRoot, "input-settings-persistence-" + Guid.NewGuid().ToString("N")));
        if (!IsWithin(directory, scratchRoot) || IsWithin(directory, Path.GetDirectoryName(Path.GetFullPath(InputSettings.FilePath))))
            throw new InvalidOperationException("Persistence checks must use a scratch directory outside persistentDataPath.");

        // Read the existing singleton field without invoking Current or loading the real settings file.
        var currentField = typeof(InputSettings).GetField("current", BindingFlags.Static | BindingFlags.NonPublic);
        var current = (InputSettings)currentField.GetValue(null);
        string currentJson = current == null ? null : Snapshot(current);
        string currentWarning = InputSettings.LoadWarning;
        var legacy = new Options { previewKeyBinding = "<Keyboard>/f8", scriptMapperKeyBinding = "<Keyboard>/f7" };
        string legacyJson = JsonConvert.SerializeObject(legacy);
        Directory.CreateDirectory(directory);

        LoadFailures(check, directory, legacy);
        LoadEntries(check, directory, legacy);
        SaveChecks(check, directory, legacy);

        check(ReferenceEquals(current, currentField.GetValue(null)) &&
            (current == null || Snapshot(current) == currentJson) && InputSettings.LoadWarning == currentWarning,
            "explicit input profile Load/Save leaves the active profile and its load warning unchanged");
        check(JsonConvert.SerializeObject(legacy) == legacyJson, "input profile fallback does not mutate legacy Options");
        check(Directory.GetFiles(directory, "*.tmp", SearchOption.AllDirectories).Length == 0,
            "input profile persistence leaves no temporary files in its scratch directory");
        // Keep only these isolated fixtures for inspection; the caller owns their output directory.
    }

    private static bool IsWithin(string path, string directory)
    {
        string parent = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(path, parent, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string Snapshot(InputSettings value) => JsonConvert.SerializeObject(value, Formatting.Indented);

    private static InputSettings LoadJson(Action<bool, string> check, string directory, string name, string json,
        Options legacy, out string warning)
    {
        string path = Path.Combine(directory, name + ".json");
        File.WriteAllText(path, json);
        byte[] before = File.ReadAllBytes(path);
        var loaded = InputSettings.Load(path, legacy, out warning);
        check(File.ReadAllBytes(path).SequenceEqual(before) && !File.Exists(path + ".bak"),
            "loading an input profile does not rewrite or back up its source: " + name);
        return loaded;
    }

    private static void LoadFailures(Action<bool, string> check, string directory, Options legacy)
    {
        string defaults = Snapshot(InputSettings.Defaults(legacy));
        var malformed = new[] {
            (Name: "broken-json", Json: "{"),
            (Name: "array-document", Json: "[]"),
            (Name: "missing-version", Json: "{}"),
            (Name: "null-version", Json: "{\"Version\":null}"),
            (Name: "unsupported-version", Json: "{\"Version\":2,\"Bindings\":{\"previewKeyBinding\":{\"Key\":\"<Keyboard>/f6\"}}}"),
            (Name: "invalid-version", Json: "{\"Version\":\"invalid\"}"),
            (Name: "null-bindings", Json: "{\"Version\":1,\"Bindings\":null,\"CoreRules\":{\"Future/Action\":{\"Normal\":false,\"Camera\":true}}}"),
            (Name: "array-bindings", Json: "{\"Version\":1,\"Bindings\":[],\"CoreRules\":{\"Future/Action\":{\"Normal\":false,\"Camera\":true}}}"),
            (Name: "scalar-bindings", Json: "{\"Version\":1,\"Bindings\":42}"),
            (Name: "string-bindings", Json: "{\"Version\":1,\"Bindings\":\"invalid\"}")
        };
        foreach (var item in malformed)
        {
            var loaded = LoadJson(check, directory, item.Name, item.Json, legacy, out var warning);
            check(Snapshot(loaded) == defaults && warning.StartsWith("Cannot load input settings: ", StringComparison.Ordinal),
                "malformed input profile returns legacy/default values with a whole-file warning: " + item.Name);
        }

        string locked = Path.Combine(directory, "locked-load.json");
        File.WriteAllText(locked, "{\"Version\":1,\"Bindings\":{\"previewKeyBinding\":{\"Key\":\"<Keyboard>/f6\"}}}");
        byte[] original = File.ReadAllBytes(locked);
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var loaded = InputSettings.Load(locked, legacy, out var warning);
            check(Snapshot(loaded) == defaults && warning.StartsWith("Cannot load input settings: ", StringComparison.Ordinal),
                "locked input profile reports the read failure and retains legacy/default values");
        }
        check(File.ReadAllBytes(locked).SequenceEqual(original) && !File.Exists(locked + ".bak"),
            "failed input profile load preserves the locked source");
    }

    private static void LoadEntries(Action<bool, string> check, string directory, Options legacy)
    {
        // Missing Bindings is accepted; an explicit non-object Bindings root is not (covered above).
        var missing = LoadJson(check, directory, "missing-bindings",
            "{\"Version\":1,\"CoreRules\":{\"Future/Action\":{\"Normal\":false,\"Camera\":true}}}", legacy, out var warning);
        check(warning == "" && missing.Binding("previewKeyBinding").Key == legacy.previewKeyBinding &&
            missing.CoreRules.Count == 1 && !missing.Rule("Future", "Action").Normal && missing.Rule("Future", "Action").Camera,
            "missing binding section preserves legacy values and still reads rule overrides");

        foreach (string root in new[] { "null", "[]", "42", "true", "\"invalid\"" })
        {
            var loaded = LoadJson(check, directory, "non-object-rules-" + Guid.NewGuid().ToString("N"),
                "{\"Version\":1,\"Bindings\":{\"previewKeyBinding\":{\"Key\":\"<Keyboard>/f6\"}},\"CoreRules\":" + root + "}", legacy, out warning);
            check(warning == "" && loaded.Binding("previewKeyBinding").Key == "<Keyboard>/f6" && loaded.CoreRules.Count == 0,
                "non-object rule section is ignored without discarding a valid binding: " + root);
        }

        var mixed = LoadJson(check, directory, "mixed-entries",
            "{\"Version\":1,\"Bindings\":{" +
            "\"previewKeyBinding\":[],\"scriptMapperKeyBinding\":null," +
            "\"bookmarkChange\":{\"Key\":\"bad\",\"Modifiers\":[]}," +
            "\"bookmarkCheck\":{\"Key\":\"<Keyboard>/f6\",\"Modifiers\":[]}," +
            "\"futureShortcut\":{\"Key\":\"<Keyboard>/f5\"}}," +
            "\"CoreRules\":{" +
            "\"Actions/Good\":{\"Normal\":false,\"Camera\":true}," +
            "\"Actions/WrongType\":{\"Normal\":\"false\",\"Camera\":true}," +
            "\"Actions/MissingCamera\":{\"Normal\":false}," +
            "\"Actions/Null\":null,\"Actions/Array\":[],\"Actions/Scalar\":7," +
            "\"Future/Action\":{\"Normal\":true,\"Camera\":false}}}", legacy, out warning);
        check(mixed.Binding("previewKeyBinding").Key == legacy.previewKeyBinding &&
            mixed.Binding("scriptMapperKeyBinding").Key == legacy.scriptMapperKeyBinding &&
            mixed.Binding("bookmarkChange").Key == "<Keyboard>/f9" && mixed.Binding("bookmarkCheck").Key == "<Keyboard>/f6",
            "invalid binding entries fall back individually while valid entries survive");
        check(!mixed.Bindings.ContainsKey("futureShortcut") && mixed.Bindings.Count == ShortcutCatalog.All.Length,
            "unknown binding IDs are ignored without adding to the known catalog");
        check(new[] { "Preview", "ScriptMapper Run", "Change" }.All(name => warning.Contains(name + ": key could not be loaded.")),
            "invalid binding entries retain their individual warning labels");
        check(mixed.CoreRules.Count == 2 && !mixed.Rule("Actions", "Good").Normal && mixed.Rule("Actions", "Good").Camera &&
            mixed.Rule("Future", "Action").Normal && !mixed.Rule("Future", "Action").Camera,
            "valid and unknown rule IDs survive malformed neighboring entries");
        check(new[] { "WrongType", "MissingCamera", "Null", "Array", "Scalar" }.All(name =>
            !mixed.CoreRules.ContainsKey("Actions/" + name) && warning.Contains("Actions/" + name + ": rule could not be loaded.")),
            "invalid rule entries are omitted with individual warnings");

        var normalized = LoadJson(check, directory, "normalized-bindings",
            "{\"Version\":1,\"Bindings\":{" +
            "\"previewKeyBinding\":{\"Key\":\"\",\"Modifiers\":[]}," +
            "\"bookmarkChange\":{\"Key\":\" /Keyboard/f6 \",\"Modifiers\":[\"<Keyboard>/leftCtrl\",\"<Keyboard>/rightCtrl\"]}}}", legacy, out warning);
        check(warning == "" && normalized.Binding("previewKeyBinding").Key == "" &&
            normalized.Binding("bookmarkChange").Key == "<Keyboard>/f6" &&
            normalized.Binding("bookmarkChange").Modifiers.SequenceEqual(new[] { "<Keyboard>/ctrl" }),
            "load preserves explicit unassignment and normalizes paths and duplicate modifier aliases");

        var duplicate = LoadJson(check, directory, "duplicate-bindings",
            "{\"Version\":1,\"Bindings\":{\"bookmarkCheck\":{\"Key\":\"<Keyboard>/f9\",\"Modifiers\":[]}}}", legacy, out warning);
        check(warning == "" && duplicate.Binding("bookmarkCheck").Key == "<Keyboard>/f9" && duplicate.Validate() != null,
            "load retains individually valid duplicates for later validation instead of silently replacing them");
    }

    private static void SaveChecks(Action<bool, string> check, string directory, Options legacy)
    {
        string path = Path.Combine(directory, "nested", "profile.json");
        var initial = InputSettings.Defaults(legacy);
        string initialJson = Snapshot(initial);
        check(initial.Save(path, out var error) && error == null, "first input profile save creates its parent directory: " + error);
        byte[] first = File.ReadAllBytes(path);
        check(File.ReadAllText(path) == initialJson && !File.Exists(path + ".bak") && Snapshot(initial) == initialJson,
            "first save writes the profile without a backup or candidate mutation");

        var replacement = initial.Copy();
        replacement.Bindings["previewKeyBinding"] = new ShortcutBinding();
        replacement.Bindings["bookmarkChange"] = new ShortcutBinding { Key = "<Keyboard>/f6", Modifiers = new[] { "<Keyboard>/ctrl" } };
        replacement.CoreRules["Future/Action"] = new CoreInputRule { Normal = false, Camera = true };
        string replacementJson = Snapshot(replacement);
        check(replacement.Save(path, out error) && error == null, "second input profile save replaces the target: " + error);
        byte[] second = File.ReadAllBytes(path);
        check(File.ReadAllBytes(path + ".bak").SequenceEqual(first) && File.ReadAllText(path) == replacementJson && Snapshot(replacement) == replacementJson,
            "replacement backup contains the previous target bytes and leaves the candidate unchanged");
        var reloaded = InputSettings.Load(path, legacy, out var warning);
        check(warning == "" && Snapshot(reloaded) == replacementJson, "saved replacement and rule override round trip without legacy fallback");
        check(initial.Save(path, out error), "third input profile save succeeds with an existing backup: " + error);
        check(File.ReadAllBytes(path).SequenceEqual(first) && File.ReadAllBytes(path + ".bak").SequenceEqual(second),
            "each successful replacement backs up the immediately previous target");

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            check(!replacement.Save(path, out error) && !string.IsNullOrEmpty(error), "locked target rejects an input profile save with an error");
        }
        check(File.ReadAllBytes(path).SequenceEqual(first) && File.ReadAllBytes(path + ".bak").SequenceEqual(second) && Snapshot(replacement) == replacementJson,
            "locked save preserves target, backup, and candidate");
        CheckNoTemporaryFiles(check, path, "locked replacement");

        var invalidKey = initial.Copy(); invalidKey.Bindings["previewKeyBinding"] = new ShortcutBinding { Key = "invalid" };
        var duplicate = initial.Copy(); duplicate.Bindings["bookmarkCheck"] = duplicate.Binding("bookmarkChange").Copy();
        var nullBinding = initial.Copy(); nullBinding.Bindings["bookmarkChange"] = null;
        var nullBindings = initial.Copy(); nullBindings.Bindings = null;
        var invalid = new[] { invalidKey, duplicate, nullBinding, nullBindings };
        for (int i = 0; i < invalid.Length; i++)
        {
            string before = Snapshot(invalid[i]);
            check(!invalid[i].Save(path, out error) && !string.IsNullOrEmpty(error), "invalid input profile save reports failure: " + i);
            check(File.ReadAllBytes(path).SequenceEqual(first) && File.ReadAllBytes(path + ".bak").SequenceEqual(second) && Snapshot(invalid[i]) == before,
                "invalid save preserves target, backup, and invalid candidate: " + i);
            CheckNoTemporaryFiles(check, path, "invalid profile " + i);
        }

        string directoryTarget = Path.Combine(directory, "directory-target.json");
        Directory.CreateDirectory(directoryTarget);
        check(!replacement.Save(directoryTarget, out error) && !string.IsNullOrEmpty(error), "directory target reports a failed move after temporary output");
        check(Directory.Exists(directoryTarget) && Directory.GetFileSystemEntries(directoryTarget).Length == 0 &&
            !File.Exists(directoryTarget + ".bak") && Snapshot(replacement) == replacementJson,
            "failed move preserves directory target and candidate without creating a backup");
        CheckNoTemporaryFiles(check, directoryTarget, "failed first move");
    }

    private static void CheckNoTemporaryFiles(Action<bool, string> check, string path, string operation)
    {
        check(Directory.GetFiles(Path.GetDirectoryName(path), Path.GetFileName(path) + ".*.tmp").Length == 0,
            "temporary input profile is removed after " + operation);
    }
}
