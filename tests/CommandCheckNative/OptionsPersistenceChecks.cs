using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.CompilerServices;
using System.Threading;
using ChroMapper_CameraMovement.Configuration;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Run once in isolated Unity before the command and UI checks.
// Exercise the public facade before and after persistence refactoring.
internal static class OptionsPersistenceChecks
{
    internal static void Run(Action<bool, string> check, string outputDirectory)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("A test output directory is required.", nameof(outputDirectory));
        new Fixture(check, outputDirectory).Run();
    }

    private sealed class Fixture
    {
        private readonly Action<bool, string> check;
        private readonly string outputDirectory, root, settingsDirectory, path;
        private readonly FieldInfo pathField = typeof(Options).GetField("settingJsonFile", BindingFlags.Public | BindingFlags.Static);
        private readonly FieldInfo instanceField = typeof(Options).GetField("instance", BindingFlags.NonPublic | BindingFlags.Static);
        private readonly FieldInfo[] fields = typeof(Options).GetFields(BindingFlags.Public | BindingFlags.Instance);
        private readonly List<string> unexpectedLogs = new List<string>();
        private readonly List<string> fieldErrors = new List<string>();
        private string[] expectedFieldErrors = Array.Empty<string>();
        private bool redirectConfirmed;

        internal Fixture(Action<bool, string> check, string outputDirectory)
        {
            this.check = check;
            this.outputDirectory = Path.GetFullPath(outputDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            root = Path.GetFullPath(Path.Combine(this.outputDirectory, "OptionsPersistence-" + Guid.NewGuid().ToString("N")));
            settingsDirectory = Path.Combine(root, "settings");
            path = Path.Combine(settingsDirectory, "cameramovement.json");
        }

        internal void Run()
        {
            Require(pathField != null && pathField.IsInitOnly && !pathField.IsLiteral && pathField.FieldType == typeof(string), "readonly path fixture is available");
            Require(instanceField != null, "singleton fixture is available");
            Require(IsOwnedRoot() && !Directory.Exists(root), "unique test directory is beneath the requested output directory");

            // GetValue initializes Options' static fields, without loading its settings.
            string previousPath = (string)pathField.GetValue(null);
            object previousInstance = instanceField.GetValue(null);
            var previousCulture = Thread.CurrentThread.CurrentCulture;
            var previousUiCulture = Thread.CurrentThread.CurrentUICulture;
            bool created = false, subscribed = false, pathChanged = false;
            Exception failure = null;
            try
            {
                Require(!string.Equals(Path.GetFullPath(previousPath), path, StringComparison.OrdinalIgnoreCase), "test path differs from the original settings path");
                Directory.CreateDirectory(settingsDirectory);
                created = true;
                Application.logMessageReceived += OnLog;
                subscribed = true;
                SetCulture("en-US");

                // Never call the product writer until the original reader proves that
                // this Unity/Mono runtime uses the redirected field from product code.
                pathChanged = true;
                pathField.SetValue(null, path);
                Require((string)pathField.GetValue(null) == path && ReadPublicPath() == path, "readonly path replacement is visible");
                string sentinel = "options-path-probe-" + Guid.NewGuid().ToString("N");
                WriteInput(new JObject { ["quickCommand1"] = sentinel }.ToString());
                Require(Options.SettingLoad().quickCommand1 == sentinel, "public reader uses the temporary path before any product save");
                redirectConfirmed = true;

                MissingFile();
                IndividualFields();
                JsonShapes();
                ReadFailures();
                RoundTrip("en-US", "1.25");
                RoundTrip("de-DE", "1,25");
                SetCulture("en-US");
                SaveFailures();

                Require(ReferenceEquals(instanceField.GetValue(null), previousInstance), "explicit load/save leaves the cached singleton unchanged");
                Require(unexpectedLogs.Count == 0, "no unexpected error logs: " + string.Join("\n", unexpectedLogs));
                Console.WriteLine("PASS Options persistence characterization (public facade, isolated path)");
            }
            catch (Exception e) { failure = e; }
            finally
            {
                var cleanupErrors = new List<Exception>();
                if (subscribed) Cleanup(() => Application.logMessageReceived -= OnLog, cleanupErrors);
                Cleanup(() => Thread.CurrentThread.CurrentCulture = previousCulture, cleanupErrors);
                Cleanup(() => Thread.CurrentThread.CurrentUICulture = previousUiCulture, cleanupErrors);
                if (pathChanged)
                    Cleanup(() => {
                        pathField.SetValue(null, previousPath);
                        if ((string)pathField.GetValue(null) != previousPath) throw new InvalidOperationException("Options settings path was not restored.");
                    }, cleanupErrors);
                Cleanup(() => instanceField.SetValue(null, previousInstance), cleanupErrors);
                if (created)
                    Cleanup(() => {
                        if (!IsOwnedRoot()) throw new InvalidOperationException("Refusing to delete a directory outside the fixture root.");
                        if (Directory.Exists(root)) Directory.Delete(root, true);
                    }, cleanupErrors);
                if (cleanupErrors.Count != 0)
                {
                    if (failure != null) cleanupErrors.Insert(0, failure);
                    failure = new AggregateException("Options persistence fixture cleanup failed.", cleanupErrors);
                }
            }
            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        }

        private void MissingFile()
        {
            File.Delete(path);
            SameFields(new Options(), Options.SettingLoad(), "missing file returns all defaults");
            Require(!File.Exists(path), "missing-file load does not create settings");
        }

        private void IndividualFields()
        {
            // Deliberately not in field declaration order. Valid settings on both
            // sides of the bad field must survive; unknown fields are ignored.
            var text = new JObject {
                ["scriptFileName"] = "after-invalid.json",
                ["avatarHeadHight"] = "not-a-float",
                ["avatarFileName"] = "before-invalid.avatar",
                ["avatar"] = false,
                ["bookmarkWidth"] = 23,
                ["unknownFutureSetting"] = new JArray(1, 2, 3)
            }.ToString();
            var loaded = Load(text, "avatarHeadHight");
            Require(loaded.avatarFileName == "before-invalid.avatar" && loaded.scriptFileName == "after-invalid.json", "valid fields before and after a bad field survive");
            Require(loaded.avatarHeadHight == new Options().avatarHeadHight, "bad field retains its own default");
            Require(!loaded.avatar && loaded.bookmarkWidth == 23, "JSON boolean and integer values are accepted");
            Require(loaded.quickCommand2 == new Options().quickCommand2, "omitted field retains its default");
            Require(File.ReadAllText(path) == text, "load does not rewrite or repair the source file");

            var nulls = Load("{\"avatarFileName\":null,\"avatarHeadHight\":null,\"bookmarkWidth\":null,\"scriptFileName\":null}");
            SameFields(new Options(), nulls, "explicit JSON null is skipped like a missing field");
        }

        private void JsonShapes()
        {
            foreach (string text in new[] { "[]", "[1,true,{\"anything\":2}]", "null", "\"scalar\"" })
                SameFields(new Options(), Load(text), "non-object JSON root keeps defaults: " + text);

            // SimpleJSON exposes an empty Value for container nodes. A string field
            // therefore becomes empty, while numeric/bool conversion reports errors.
            var loaded = Load("{\"avatarFileName\":{},\"scriptFileName\":[],\"avatar\":1,\"avatarHeadHight\":[],\"bookmarkWidth\":{},\"quickCommand1\":\"after-shapes\"}",
                "avatar", "avatarHeadHight", "bookmarkWidth");
            Require(loaded.avatarFileName == "" && loaded.scriptFileName == "", "container values keep the legacy empty-string conversion");
            var defaults = new Options();
            Require(loaded.avatar == defaults.avatar && loaded.avatarHeadHight == defaults.avatarHeadHight && loaded.bookmarkWidth == defaults.bookmarkWidth,
                "invalid bool and numeric containers retain their defaults");
            Require(loaded.quickCommand1 == "after-shapes", "type errors do not stop subsequent fields");
        }

        private void ReadFailures()
        {
            WriteInput("]");
            ExpectException(() => Options.SettingLoad(), e => e.GetType().Name == "JSONParseException", "malformed JSON exception propagates");
            Require(File.ReadAllText(path) == "]", "failed parse leaves the source file untouched");

            WriteInput("{\"quickCommand1\":\"locked-reader\"}");
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                ExpectException(() => Options.SettingLoad(), e => e is IOException, "file read failure propagates");
        }

        private void RoundTrip(string culture, string expectedFloat)
        {
            SetCulture(culture);
            var options = new Options {
                avatarFileName = "folder/日本語 \"quoted\".avatar",
                avatarHeadHight = 1.25f,
                avatar = false,
                bookmarkWidth = 23,
                quickCommand1 = "line1\nline2\\literal"
            };
            Save(options);
            var json = JObject.Parse(File.ReadAllText(path));
            Require(json.Properties().Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(fields.Select(f => f.Name).OrderBy(x => x, StringComparer.Ordinal)), culture + " preserves the public instance-field schema");
            Require(json.Properties().All(p => p.Value.Type == JTokenType.String), culture + " saves all field values as JSON strings");
            Require((string)json["avatarHeadHight"] == expectedFloat && (string)json["avatar"] == "False" && (string)json["bookmarkWidth"] == "23",
                culture + " preserves the legacy current-culture numeric and bool text");
            SameFields(options, Options.SettingLoad(), culture + " roundtrip restores every field, including escaped strings");
            Require(Directory.GetFiles(settingsDirectory).Length == 1, culture + " save adds no backup or temporary files");
        }

        private void SaveFailures()
        {
            const string preserved = "{\"quickCommand1\":\"preserve-on-save-failure\"}";
            WriteInput(preserved);
            var nullString = new Options { quickCommand1 = null };
            ExpectException(() => Save(nullString), e => e is NullReferenceException, "null field serialization exception propagates");
            Require(File.ReadAllText(path) == preserved, "serialization fails before truncating the existing file");

            using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                ExpectException(() => Save(new Options()), e => e is IOException, "file write failure propagates");
            Require(File.ReadAllText(path) == preserved, "locked destination remains unchanged");

            File.Delete(path);
            Directory.Delete(settingsDirectory, false);
            ExpectException(() => Save(new Options()), e => e is DirectoryNotFoundException, "save with a missing parent directory fails");
            Require(!Directory.Exists(settingsDirectory) && !File.Exists(path), "Options save does not create its parent directory");
        }

        private Options Load(string text, params string[] errors)
        {
            WriteInput(text);
            fieldErrors.Clear();
            expectedFieldErrors = errors;
            Options result;
            try { result = Options.SettingLoad(); }
            finally { expectedFieldErrors = Array.Empty<string>(); }
            Require(fieldErrors.Count == errors.Length && errors.All(name => fieldErrors.Count(x => x == name) == 1),
                "field conversion reports only the expected errors: " + string.Join(", ", errors));
            return result;
        }

        private void Save(Options options)
        {
            if (!redirectConfirmed || (string)pathField.GetValue(null) != path || ReadPublicPath() != path)
                throw new InvalidOperationException("Refusing product save because the temporary path has not been verified.");
            options.SettingSave();
        }

        private void WriteInput(string text)
        {
            if (!IsOwnedRoot() || !string.Equals(Path.GetDirectoryName(path), settingsDirectory, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Fixture input path is outside its owned directory.");
            File.WriteAllText(path, text);
        }

        private void SameFields(Options expected, Options actual, string message)
        {
            var differences = fields.Where(f => !Equals(f.GetValue(expected), f.GetValue(actual))).Select(f => f.Name).ToArray();
            Require(differences.Length == 0, message + (differences.Length == 0 ? "" : ": " + string.Join(", ", differences)));
        }

        private void ExpectException(Action action, Func<Exception, bool> expected, string message)
        {
            Exception observed = null;
            try { action(); } catch (Exception e) { observed = e; }
            Require(observed != null && expected(observed), message + "; actual=" + (observed?.GetType().FullName ?? "no exception"));
        }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            string field = type == LogType.Error ? expectedFieldErrors.FirstOrDefault(name =>
                message.StartsWith("Optiong " + name + " member to load ERROR!.", StringComparison.Ordinal)) : null;
            if (field == null) unexpectedLogs.Add(type + ": " + message);
            else
            {
                fieldErrors.Add(field);
                Console.WriteLine("EXPECTED Options field conversion error: " + field);
            }
        }

        private bool IsOwnedRoot() =>
            string.Equals(Path.GetDirectoryName(root), outputDirectory, StringComparison.OrdinalIgnoreCase) &&
            Path.GetFileName(root).StartsWith("OptionsPersistence-", StringComparison.Ordinal);

        private void Require(bool condition, string message)
        {
            check(condition, "Options persistence: " + message);
            // Safety guards must still stop if a future caller only counts failures.
            if (!condition) throw new InvalidOperationException(message);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ReadPublicPath() => Options.settingJsonFile;

        private static void SetCulture(string name)
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(name);
            Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo(name);
        }

        private static void Cleanup(Action action, List<Exception> errors)
        {
            try { action(); } catch (Exception e) { errors.Add(e); }
        }
    }
}
