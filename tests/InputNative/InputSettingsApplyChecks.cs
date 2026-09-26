using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Input;
using ChroMapper_CameraMovement.UserInterface;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;
using Object = UnityEngine.Object;

// Run after Panels has closed its InputSettingsMenu, before BookmarkDispatch.
internal static class InputSettingsApplyChecks
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const string WarningSentinel = "Apply fixture: retain the existing load warning";
    private const string RuleId = "Actions/Undo (Method 1)";
    private static Observation active;

    internal static void Run(Action<bool, string> check, string scratch, Action<Key[]> tap)
    {
        if (check == null || tap == null) throw new ArgumentNullException(check == null ? nameof(check) : nameof(tap));
        if (string.IsNullOrWhiteSpace(scratch)) throw new ArgumentException("A scratch directory is required.", nameof(scratch));
        string scratchRoot = Path.GetFullPath(scratch).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string directory = Path.Combine(scratchRoot, "InputSettingsApply-" + Guid.NewGuid().ToString("N"));
        GuardPath(directory, scratchRoot);
        if (Directory.Exists(directory) || File.Exists(directory)) throw new InvalidOperationException("The fixture directory must be new.");
        var currentField = RequiredField(typeof(InputSettings), "current");
        var warningField = RequiredField(typeof(InputSettings), "<LoadWarning>k__BackingField");
        var disabledField = RequiredField(typeof(UI), "<keyDisable>k__BackingField");
        var options = RequiredField(typeof(Options), "instance").GetValue(null) as Options;
        // Do not invoke either singleton getter before replacing the input profile.
        Require(check, options != null && active == null, "fixture requires initialized Options and no nested Apply check");
        Require(check, ((IDictionary)RequiredField(typeof(CameraInputBindings), "registered").GetValue(null)).Count == 0,
            "fixture starts with no registered plugin actions to rebuild");
        Require(check, ReferenceEquals(ChroMapper_CameraMovement.Plugin.movement, null) && ReferenceEquals(CameraMovementController.orbitCamera, null) &&
            ReferenceEquals(CameraMovementController.plusCamera, null) && ReferenceEquals(CameraMovementController.defaultCamera, null) && UI._inputSettingsMenu == null,
            "fixture starts after panel shutdown, with no live camera holds");
        Require(check, PersistentUI.Instance != null && PersistentUI.Instance.ButtonPrefab != null &&
            PersistentUI.Instance.ButtonPrefab.Text != null, "fixture reuses the initialized native UI prefab");

        var originalCurrent = (InputSettings)currentField.GetValue(null);
        string originalJson = originalCurrent == null ? null : Snapshot(originalCurrent);
        object originalWarning = warningField.GetValue(null);
        object originalDisabled = disabledField.GetValue(null);
        bool originalMappingDisable = options.mappingDisable, originalCapturing = CoreInputPolicy.Capturing;
        var originalMain = UI._mainMenuUI;
        var originalCamera = UI._cameraControlMenuUI;
        var originalBookmarks = UI._bookmarkMenuUI;
        var previousObservation = active;
        GameObject root = null;
        InputAction action = null;
        var harmony = new Harmony("camera.input.apply.checks." + Guid.NewGuid().ToString("N"));
        Exception failure = null;
        var cleanupErrors = new List<Exception>();
        try
        {
            Directory.CreateDirectory(directory);
            var live = InputSettings.Defaults();
            live.CoreRules[RuleId] = new CoreInputRule { Normal = true, Camera = false };
            string liveJson = Snapshot(live);
            currentField.SetValue(null, live);
            warningField.SetValue(null, WarningSentinel);
            options.mappingDisable = false; // KeyDisableCheck must not dereference unrelated scene menus.
            CoreInputPolicy.Capturing = false;
            disabledField.SetValue(null, true);
            root = NewRoot("Input settings Apply fixture", null);
            var mainRoot = NewRoot("Main", root.transform);
            var cameraRoot = NewRoot("Camera", root.transform);
            var bookmarkRoot = NewRoot("Bookmarks", root.transform);
            var mainButton = Button("Script Mapper Run", mainRoot.transform);
            var previewButton = Button("Preview", cameraRoot.transform);
            var bookmarkLabel = Object.Instantiate(PersistentUI.Instance.ButtonPrefab.Text, bookmarkRoot.transform, false);
            UI._mainMenuUI = new MainMenuUI { _cameraMovementMainMenu = mainRoot };
            UI._cameraControlMenuUI = new CameraControlMenuUI { _cameraControlMenu = cameraRoot };
            RequiredField(typeof(CameraControlMenuUI), "previewButton").SetValue(UI._cameraControlMenuUI, previewButton);
            UI._bookmarkMenuUI = new BookmarkMenuUI { _cameraMovementBookmarkMenu = bookmarkRoot };
            RequiredField(typeof(BookmarkMenuUI), "shortcutKeysLabel").SetValue(UI._bookmarkMenuUI, bookmarkLabel);
            UI._mainMenuUI.RefreshKeybindLabels();
            UI._cameraControlMenuUI.RefreshKeybindLabels();
            UI._bookmarkMenuUI.RefreshShortcutLabels();
            Func<string[]> labels = () => new[] { mainButton.Text.text, previewButton.Text.text, bookmarkLabel.text };
            string[] beforeLabels = labels();
            Require(check, beforeLabels.SequenceEqual(new[] { "Script Mapper Run [F3]", "Prv[F4]",
                "Change: F9   |   Check: F10   |   Del: F12   |   Move: Insert" }), "initial labels match the live profile");

            action = new InputAction("Apply fixture bookmark", InputActionType.Button);
            CameraInputBindings.Single(action, "bookmarkChange");
            int performed = 0;
            action.performed += context => { if (CameraInputBindings.ShouldDispatch(context)) performed++; };
            action.Enable();
            tap(new[] { Key.F9 });
            tap(new[] { Key.LeftCtrl, Key.F8 });
            Require(check, performed == 1, "native action initially uses F9, not the draft chord");
            string[] beforeBindings = BindingPaths(action);

            var draft = live.Copy();
            draft.Bindings["bookmarkChange"] = new ShortcutBinding { Key = "<Keyboard>/f8", Modifiers = new[] { "<Keyboard>/ctrl" } };
            draft.Bindings["scriptMapperKeyBinding"].Key = "<Keyboard>/f6";
            draft.Bindings["previewKeyBinding"].Key = "<Keyboard>/f7";
            draft.CoreRules[RuleId].Normal = false;
            draft.CoreRules[RuleId].Camera = true;
            Require(check, draft.Validate() == null, "failure fixture uses an otherwise valid draft");
            string draftJson = Snapshot(draft);
            var observation = new Observation { Action = action, Draft = draft, ExpectedJson = draftJson,
                Labels = labels, BeforeLabels = beforeLabels };
            active = observation;
            harmony.Patch(AccessTools.Method(typeof(CameraInputBindings), "Reapply"),
                prefix: new HarmonyMethod(typeof(InputSettingsApplyChecks), nameof(OnReapply)));
            harmony.Patch(AccessTools.Method(typeof(InputSettings), "UIRefresh"),
                prefix: new HarmonyMethod(typeof(InputSettingsApplyChecks), nameof(OnUIRefresh)));

            string blocked = Path.Combine(directory, "existing-directory");
            Directory.CreateDirectory(blocked);
            string sentinel = Path.Combine(blocked, "sentinel.txt");
            File.WriteAllText(sentinel, "preserve directory contents");
            observation.Path = blocked;
            Require(check, !InputSettings.Apply(draft, blocked, out var error) && !string.IsNullOrEmpty(error),
                "Apply reports a filesystem save failure");
            Require(check, ReferenceEquals(InputSettings.Current, live) && Snapshot(live) == liveJson,
                "failed Apply preserves the current profile identity and values");
            Require(check, Snapshot(draft) == draftJson, "failed Apply does not mutate its draft");
            Require(check, observation.Trace.Count == 0, "failed Apply invokes neither Reapply nor UIRefresh");
            Require(check, InputSettings.LoadWarning == WarningSentinel && UI.keyDisable && labels().SequenceEqual(beforeLabels),
                "failed Apply preserves the load warning, key-disable state, and all shortcut labels");
            Require(check, action.enabled && BindingPaths(action).SequenceEqual(beforeBindings),
                "failed Apply preserves enabled state and action bindings");
            tap(new[] { Key.F9 });
            tap(new[] { Key.LeftCtrl, Key.F8 });
            Require(check, performed == 2, "failed Apply keeps the old key effective and the draft chord inactive");
            Require(check, File.ReadAllText(sentinel) == "preserve directory contents" &&
                Directory.GetFiles(directory, "*.tmp", SearchOption.AllDirectories).Length == 0,
                "failed Apply preserves the existing directory and removes its temporary file");

            string saved = Path.Combine(directory, "applied.json");
            observation.Path = saved;
            Require(check, InputSettings.Apply(draft, saved, out error) && error == null, "Apply saves a valid draft to its explicit path");
            var applied = InputSettings.Current;
            Require(check, File.Exists(saved) && SameJson(File.ReadAllText(saved), draftJson) && Snapshot(applied) == draftJson,
                "successful Apply persists and installs the complete draft");
            Require(check, !ReferenceEquals(applied, draft) && !ReferenceEquals(applied, live) &&
                !ReferenceEquals(applied.Bindings, draft.Bindings) && !ReferenceEquals(applied.CoreRules, draft.CoreRules) &&
                draft.Bindings.All(x => !ReferenceEquals(applied.Bindings[x.Key], x.Value) &&
                    (x.Value.Modifiers.Length == 0 || !ReferenceEquals(applied.Bindings[x.Key].Modifiers, x.Value.Modifiers))) &&
                draft.CoreRules.All(x => !ReferenceEquals(applied.CoreRules[x.Key], x.Value)),
                "Apply copies the profile, dictionaries, bindings, modifier arrays, and core rules");
            Require(check, Snapshot(live) == liveJson && Snapshot(draft) == draftJson, "successful Apply leaves both input profiles unchanged");
            Require(check, observation.Trace.SequenceEqual(new[] { "Reapply", "UIRefresh" }),
                "successful Apply invokes Reapply then UIRefresh exactly once");
            Require(check, observation.Error == null && observation.SavedBeforeReapply && observation.ReplacedBeforeReapply,
                "file save and current replacement precede Reapply: " + observation.Error);
            Require(check, observation.ReboundBeforeUIRefresh && observation.LabelsWaitedForUIRefresh,
                "action bindings update before UIRefresh, while labels wait for UIRefresh");
            Require(check, InputSettings.LoadWarning == WarningSentinel && !UI.keyDisable && action.enabled,
                "success retains the load warning, refreshes key-disable state, and preserves action enablement");
            Require(check, labels().SequenceEqual(new[] { "Script Mapper Run [F6]", "Prv[F7]",
                "Change: Ctrl + F8   |   Check: F10   |   Del: F12   |   Move: Insert" }),
                "success refreshes main-menu, preview, and bookmark labels");
            tap(new[] { Key.F9 });
            Require(check, performed == 2, "successful Apply removes the old key");
            tap(new[] { Key.LeftCtrl, Key.F8 });
            Require(check, performed == 3, "successful Apply enables the new chord through native input");

            string[] appliedLabels = labels();
            draft.Bindings["bookmarkChange"].Key = "<Keyboard>/f11";
            draft.Bindings["bookmarkChange"].Modifiers[0] = "<Keyboard>/alt";
            draft.CoreRules[RuleId].Normal = true;
            draft.Bindings.Remove("previewKeyBinding");
            draft.CoreRules.Clear();
            Require(check, Snapshot(applied) == draftJson && SameJson(File.ReadAllText(saved), draftJson) && labels().SequenceEqual(appliedLabels),
                "later draft edits cannot mutate the installed profile, saved file, or labels");
            tap(new[] { Key.LeftAlt, Key.F11 });
            tap(new[] { Key.LeftCtrl, Key.F8 });
            Require(check, performed == 4, "later draft edits cannot change the installed native chord");
        }
        catch (Exception e) { failure = e; }
        finally
        {
            active = previousObservation;
            Cleanup(() => harmony.UnpatchSelf(), cleanupErrors);
            if (action != null)
            {
                Cleanup(() => CameraInputBindings.Forget(action), cleanupErrors);
                Cleanup(() => action.Dispose(), cleanupErrors);
            }
            Cleanup(() => currentField.SetValue(null, originalCurrent), cleanupErrors);
            Cleanup(() => warningField.SetValue(null, originalWarning), cleanupErrors);
            Cleanup(() => disabledField.SetValue(null, originalDisabled), cleanupErrors);
            options.mappingDisable = originalMappingDisable;
            CoreInputPolicy.Capturing = originalCapturing;
            UI._mainMenuUI = originalMain;
            UI._cameraControlMenuUI = originalCamera;
            UI._bookmarkMenuUI = originalBookmarks;
            if (root != null) Cleanup(() => Object.DestroyImmediate(root), cleanupErrors);
            Cleanup(() => { GuardPath(directory, scratchRoot); if (Directory.Exists(directory)) Directory.Delete(directory, true); }, cleanupErrors);
            Cleanup(() => Require(check, ReferenceEquals(currentField.GetValue(null), originalCurrent) &&
                (originalCurrent == null || Snapshot(originalCurrent) == originalJson) && Equals(warningField.GetValue(null), originalWarning) &&
                Equals(disabledField.GetValue(null), originalDisabled) && options.mappingDisable == originalMappingDisable &&
                CoreInputPolicy.Capturing == originalCapturing && ReferenceEquals(UI._mainMenuUI, originalMain) &&
                ReferenceEquals(UI._cameraControlMenuUI, originalCamera) && ReferenceEquals(UI._bookmarkMenuUI, originalBookmarks) &&
                ((IDictionary)RequiredField(typeof(CameraInputBindings), "registered").GetValue(null)).Count == 0,
                "fixture restores active settings, warning, UI state, Options, and action registrations"), cleanupErrors);
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Input settings Apply checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class Observation
    {
        internal InputAction Action;
        internal InputSettings Draft;
        internal string Path, ExpectedJson;
        internal Func<string[]> Labels;
        internal string[] BeforeLabels;
        internal readonly List<string> Trace = new List<string>();
        internal bool SavedBeforeReapply, ReplacedBeforeReapply, ReboundBeforeUIRefresh, LabelsWaitedForUIRefresh;
        internal Exception Error;
    }
    private static void OnReapply()
    {
        var value = active;
        if (value == null) return;
        value.Trace.Add("Reapply");
        try
        {
            value.SavedBeforeReapply = File.Exists(value.Path) && SameJson(File.ReadAllText(value.Path), value.ExpectedJson);
            value.ReplacedBeforeReapply = !ReferenceEquals(InputSettings.Current, value.Draft) && Snapshot(InputSettings.Current) == value.ExpectedJson;
        }
        catch (Exception e) { value.Error = e; }
    }
    private static void OnUIRefresh()
    {
        var value = active;
        if (value == null) return;
        value.Trace.Add("UIRefresh");
        try
        {
            value.ReboundBeforeUIRefresh = BindingPaths(value.Action).SequenceEqual(new[] { "<Keyboard>/ctrl", "<Keyboard>/f8" });
            value.LabelsWaitedForUIRefresh = value.Labels().SequenceEqual(value.BeforeLabels);
        }
        catch (Exception e) { value.Error = e; }
    }
    private static GameObject NewRoot(string name, Transform parent)
    {
        var result = new GameObject(name, typeof(RectTransform));
        result.SetActive(false);
        if (parent != null) result.transform.SetParent(parent, false);
        return result;
    }
    private static UIButton Button(string name, Transform parent)
    {
        var result = Object.Instantiate(PersistentUI.Instance.ButtonPrefab, parent, false);
        result.name = name;
        ((RectTransform)result.transform).sizeDelta = new Vector2(1000, 40);
        return result;
    }
    private static string[] BindingPaths(InputAction action) => action.bindings.Where(x => !x.isComposite).Select(x => x.effectivePath).ToArray();
    private static string Snapshot(InputSettings value) => JsonConvert.SerializeObject(value);
    private static bool SameJson(string left, string right) => JToken.DeepEquals(JToken.Parse(left), JToken.Parse(right));
    private static FieldInfo RequiredField(Type type, string name) => type.GetField(name, Flags) ?? throw new MissingFieldException(type.FullName, name);
    private static void Require(Action<bool, string> check, bool condition, string message)
    {
        check(condition, "Input settings Apply: " + message);
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
    private static void GuardPath(string path, string scratchRoot)
    {
        string full = Path.GetFullPath(path);
        string persistent = Path.GetFullPath(Application.persistentDataPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.Equals(Path.GetDirectoryName(full), scratchRoot, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(full).StartsWith("InputSettingsApply-", StringComparison.Ordinal) ||
            string.Equals(full, persistent, StringComparison.OrdinalIgnoreCase) || full.StartsWith(persistent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Apply checks require their own scratch directory outside persistentDataPath.");
        for (string cursor = full; !string.IsNullOrEmpty(cursor); cursor = Path.GetDirectoryName(cursor))
            if ((Directory.Exists(cursor) || File.Exists(cursor)) && (File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Apply fixture paths must not traverse a reparse point.");
    }
}
