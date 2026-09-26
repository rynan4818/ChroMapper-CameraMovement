using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using ChroMapper_CameraMovement.Input;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;

// Run after NativeCallbacks / InputQueueChecks, before PluginBindings and Panels.
// Exercises the existing CoreInputPolicy facade, not its private cache field/type.
internal static class CoreInputBindingChecks
{
    internal static void Run(Action<bool, string> check)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        CMInput originalHost = CMInputCallbackInstaller.InputInstance;
        bool originalCapturing = CoreInputPolicy.Capturing;
        string originalJson = originalHost?.asset.ToJson();
        CMInput temporaryHost = null;
        var ownedMaps = new List<InputActionMap>();
        Exception failure = null;
        var cleanupErrors = new List<Exception>();
        try
        {
            ProjectionCases(check);
            CoreInputPolicy.Dispose();
            temporaryHost = new CMInput();
            CMInputCallbackInstaller.InputInstance = temporaryHost;
            var draft = EmptyDraft();
            var definition = ShortcutCatalog.Find("bookmarkChange");
            CacheLifetime(check, draft, definition);

            CMInputCallbackInstaller.InputInstance = temporaryHost;
            var save = temporaryHost.asset.FindAction("Saving/Save", true);
            Projection(check, save, false, "generated Save chord", "<Keyboard>/ctrl|<Keyboard>/s");
            var saveCandidate = Binding("<Keyboard>/s", "<Keyboard>/ctrl");
            string hostBefore = temporaryHost.asset.ToJson(), draftBefore = JsonConvert.SerializeObject(draft);
            string warnings = CoreInputPolicy.Conflict(saveCandidate, draft, definition);
            Check(check, Parts(warnings).Count(x => x == "ChroMapper: Saving / Save") == 1,
                "current host and generated default contribute the same Save label only once");
            Check(check, temporaryHost.asset.ToJson() == hostBefore && JsonConvert.SerializeObject(draft) == draftBefore,
                "Conflict reads host bindings and its draft without changing either");
            for (int i = 0; i < save.bindings.Count; i++) save.ApplyBindingOverride(i, "");
            Projection(check, save, false, "disabled effective Save bindings");
            warnings = CoreInputPolicy.Conflict(saveCandidate, draft, definition);
            Check(check, Parts(warnings).Count(x => x == "ChroMapper: Saving / Save") == 1,
                "the generated default still reports Save after all current-host Save bindings are overridden empty");

            var map = new InputActionMap("Binding Fixture"); ownedMaps.Add(map); temporaryHost.asset.AddActionMap(map);
            var first = map.AddAction("=First", InputActionType.Button);
            first.AddBinding("<Keyboard>/f8"); first.AddBinding("<Keyboard>/f8");
            map.AddAction("Ctrl", InputActionType.Button).AddCompositeBinding("ButtonWithOneModifier")
                .With("modifier", "<Keyboard>/leftCtrl").With("button", "<Keyboard>/f8");
            map.AddAction("CtrlShift", InputActionType.Button).AddCompositeBinding("ButtonWithTwoModifiers")
                .With("modifier1", "<Keyboard>/shift").With("modifier2", "<Keyboard>/ctrl").With("button", "<Keyboard>/f8");
            map.AddAction("Alt", InputActionType.Button).AddCompositeBinding("ButtonWithOneModifier")
                .With("modifier", "<Keyboard>/alt").With("button", "<Keyboard>/f8");
            map.AddAction("+Hidden", InputActionType.Button, "<Keyboard>/f8");
            var internalMap = new InputActionMap("+Binding Fixture"); ownedMaps.Add(internalMap); temporaryHost.asset.AddActionMap(internalMap);
            internalMap.AddAction("Hidden map action", InputActionType.Button, "<Keyboard>/f8");

            HostSubset(check, draft, definition, Binding("<Keyboard>/f8"), "First", "Ctrl", "CtrlShift", "Alt");
            HostSubset(check, draft, definition, Binding("<Keyboard>/f8", "<Keyboard>/ctrl"), "First", "Ctrl", "CtrlShift");
            HostSubset(check, draft, definition, Binding("<Keyboard>/f8", "<Keyboard>/ctrl", "<Keyboard>/shift"), "First", "Ctrl", "CtrlShift");
            HostSubset(check, draft, definition, Binding("<Keyboard>/f8", "<Keyboard>/shift"), "First", "CtrlShift");
            HostSubset(check, draft, definition, Binding("<Keyboard>/f8", "<Keyboard>/alt"), "First", "Alt");
            HostSubset(check, draft, definition, Binding("<KEYBOARD>/F8", "<Keyboard>/ctrl"), "First", "Ctrl", "CtrlShift");
            PluginConflicts(check, definition);
            OverlapCases(check);
            Check(check, originalHost == null || originalHost.asset.ToJson() == originalJson, "the caller's original host bindings remain unchanged");
        }
        catch (Exception e) { failure = e; }
        finally
        {
            Cleanup(() => CoreInputPolicy.Dispose(), cleanupErrors);
            CMInputCallbackInstaller.InputInstance = originalHost;
            CoreInputPolicy.Capturing = originalCapturing;
            foreach (var map in ownedMaps) Cleanup(() => map.Dispose(), cleanupErrors);
            if (temporaryHost != null) Cleanup(() => temporaryHost.Dispose(), cleanupErrors);
            Cleanup(() => Check(check, ReferenceEquals(CMInputCallbackInstaller.InputInstance, originalHost) &&
                CoreInputPolicy.Capturing == originalCapturing && (originalHost == null || originalHost.asset.ToJson() == originalJson),
                "fixture restores the original host and capture state"), cleanupErrors);
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Core input binding checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void ProjectionCases(Action<bool, string> check)
    {
        using (var action = new InputAction("Projection simple", InputActionType.Button))
        {
            Projection(check, action, false, "empty action");
            action.AddBinding("/Keyboard/a"); action.AddBinding("<Mouse>/rightButton");
            Projection(check, action, false, "single bindings normalize legacy paths and retain order", "<Keyboard>/a", "<Mouse>/rightButton");
            action.ApplyBindingOverride(0, "<Keyboard>/b");
            Projection(check, action, false, "effective binding override", "<Keyboard>/b", "<Mouse>/rightButton");
            Projection(check, action, true, "defaults ignore binding overrides", "<Keyboard>/a", "<Mouse>/rightButton");
            action.ApplyBindingOverride(0, "");
            Projection(check, action, false, "empty effective path is omitted", "<Mouse>/rightButton");
        }
        using (var action = new InputAction("Projection modifier", InputActionType.Button))
        {
            action.AddCompositeBinding("ButtonWithOneModifier").With("modifier", "/Keyboard/rightCtrl").With("button", "/Keyboard/s");
            Projection(check, action, false, "modifier alias normalization", "<Keyboard>/ctrl|<Keyboard>/s");
            action.ApplyBindingOverride(2, "<Keyboard>/f8");
            Projection(check, action, false, "composite part override", "<Keyboard>/ctrl|<Keyboard>/f8");
            Projection(check, action, true, "defaults retain original composite parts", "<Keyboard>/ctrl|<Keyboard>/s");
            action.ApplyBindingOverride(0, "2DVector");
            Projection(check, action, false, "effective composite kind controls expansion", "<Keyboard>/rightCtrl", "<Keyboard>/f8");
            Projection(check, action, true, "defaults retain the original composite kind", "<Keyboard>/ctrl|<Keyboard>/s");
        }
        using (var action = new InputAction("Projection adjacent composites"))
        {
            action.AddBinding("<Keyboard>/tab");
            action.AddCompositeBinding("ButtonWithTwoModifiers").With("modifier1", "<Keyboard>/leftShift")
                .With("modifier2", "<Keyboard>/rightCtrl").With("button", "<Keyboard>/f8");
            action.AddCompositeBinding("2DVector").With("up", "<Keyboard>/w").With("down", "<Keyboard>/s")
                .With("left", "<Keyboard>/a").With("right", "<Keyboard>/d");
            action.AddCompositeBinding("2DVector"); // Empty composite must not emit a phantom shortcut.
            action.AddCompositeBinding("ButtonWithTwoModifiers").With("modifier1", "<Keyboard>/leftCtrl")
                .With("modifier2", "<Keyboard>/rightCtrl").With("button", "<Keyboard>/f9");
            action.AddBinding("<Mouse>/leftButton");
            action.AddCompositeBinding("ButtonWithOneModifier").With("modifier", "<Keyboard>/alt");
            Projection(check, action, false, "adjacent composites flush separately; 2D parts stay single; modifier order/dedup and incomplete tail are retained",
                "<Keyboard>/tab", "<Keyboard>/ctrl|<Keyboard>/shift|<Keyboard>/f8", "<Keyboard>/w", "<Keyboard>/s", "<Keyboard>/a", "<Keyboard>/d",
                "<Keyboard>/ctrl|<Keyboard>/f9", "<Mouse>/leftButton", "<Keyboard>/alt");
        }
    }

    private static void CacheLifetime(Action<bool, string> check, InputSettings draft, ShortcutDefinition definition)
    {
        CMInputCallbackInstaller.InputInstance = null;
        var before = AssetIds();
        Check(check, CoreInputPolicy.Conflict(new ShortcutBinding(), draft, definition) == "" && AssetIds().SetEquals(before),
            "unassigned candidates return early without creating the default input asset");
        var candidate = Binding("<Keyboard>/s", "<Keyboard>/ctrl");
        string first = CoreInputPolicy.Conflict(candidate, draft, definition);
        var firstAssets = AssetIds();
        int[] created = firstAssets.Except(before).ToArray();
        Check(check, created.Length == 1 && Parts(first).Contains("ChroMapper: Saving / Save"),
            "with no active host, Conflict creates one native default asset and reads its Save binding");
        Check(check, CoreInputPolicy.Conflict(candidate, draft, definition) == first && AssetIds().SetEquals(firstAssets),
            "repeated Conflict reuses the default asset and warning order");
        CoreInputPolicy.Capturing = true; CoreInputPolicy.Dispose();
        Check(check, !CoreInputPolicy.Capturing, "Dispose clears capture state");
        var beforeRecreate = AssetIds();
        string second = CoreInputPolicy.Conflict(candidate, draft, definition);
        int[] recreated = AssetIds().Except(beforeRecreate).ToArray();
        Check(check, second == first && recreated.Length == 1 && !created.Contains(recreated[0]),
            "Conflict after Dispose creates a different default asset and preserves its warnings");
        // Do not require the old Unity asset to disappear immediately: destruction can
        // be deferred until the end of the frame, independently of the cache being cleared.
    }

    private static void PluginConflicts(Action<bool, string> check, ShortcutDefinition definition)
    {
        var draft = EmptyDraft();
        foreach (string id in new[] { "previewKeyBinding", "scriptMapperKeyBinding", "bookmarkChange", "bookmarkCheck", "inputFocusMoveKeyBinding", "plusActiveKeyBinding" })
            draft.Bindings[id] = Binding("<Keyboard>/f8");
        string[] expected = { "CameraMovement: Preview", "CameraMovement: ScriptMapper Run", "CameraMovement: Check" };
        string warnings = CoreInputPolicy.Conflict(Binding("<Keyboard>/f8"), draft, definition);
        Check(check, Parts(warnings).Where(x => x.StartsWith("CameraMovement: ", StringComparison.Ordinal)).SequenceEqual(expected),
            "plugin conflicts retain catalog order, exclude self, and exclude non-overlapping Text Input/CameraPlus categories");
        Check(check, Parts(warnings).Take(expected.Length).SequenceEqual(expected), "plugin warnings precede native-host warnings");
        draft.Bindings["bookmarkCheck"].Modifiers = new[] { "<Keyboard>/ctrl" };
        Check(check, Parts(CoreInputPolicy.Conflict(Binding("<Keyboard>/f8"), draft, definition))
            .Where(x => x.StartsWith("CameraMovement: ", StringComparison.Ordinal)).SequenceEqual(expected.Take(2)),
            "plugin matching requires equal signatures, unlike native modifier subset matching");
        draft.Bindings["previewKeyBinding"].Modifiers = new[] { "<Keyboard>/shift", "<Keyboard>/ctrl" };
        Check(check, Parts(CoreInputPolicy.Conflict(Binding("<Keyboard>/F8", "<Keyboard>/ctrl", "<Keyboard>/shift"), draft, definition))
            .Where(x => x.StartsWith("CameraMovement: ", StringComparison.Ordinal)).SequenceEqual(new[] { "CameraMovement: Preview" }),
            "plugin signature comparison ignores modifier order and key case");
    }

    private static void OverlapCases(Action<bool, string> check)
    {
        var cases = new[] {
            Tuple.Create("previewKeyBinding", "bookmarkChange", true), Tuple.Create("previewKeyBinding", "orbitActiveKeyBinding", false),
            Tuple.Create("inputFocusMoveKeyBinding", "input1upKeyBinding", true), Tuple.Create("inputFocusMoveKeyBinding", "previewKeyBinding", false),
            Tuple.Create("plusActiveKeyBinding", "plusZrotActiveKeyBinding", true), Tuple.Create("plusActiveKeyBinding", "defaultCameraActiveKeyBinding", false)
        };
        foreach (var item in cases)
        {
            var a = ShortcutCatalog.Find(item.Item1); var b = ShortcutCatalog.Find(item.Item2);
            Check(check, CoreInputPolicy.Overlap(a, b) == item.Item3 && CoreInputPolicy.Overlap(b, a) == item.Item3,
                "category overlap is symmetric and retains the literal rule for " + item.Item1 + " / " + item.Item2);
        }
    }

    private static void HostSubset(Action<bool, string> check, InputSettings draft, ShortcutDefinition definition, ShortcutBinding candidate, params string[] expected)
    {
        string warnings = CoreInputPolicy.Conflict(candidate, draft, definition);
        string[] actual = Parts(warnings).Where(x => x.StartsWith("ChroMapper: Binding Fixture / ", StringComparison.Ordinal)).ToArray();
        Check(check, actual.SequenceEqual(expected.Select(x => "ChroMapper: Binding Fixture / " + x)) &&
            !Parts(warnings).Any(x => x.StartsWith("ChroMapper: +Binding Fixture / ", StringComparison.Ordinal)),
            "native conflicts preserve insertion order, unique trimmed labels, internal exclusions, and either-direction modifier subsets: " + Describe(candidate));
    }
    private static void Projection(Action<bool, string> check, InputAction action, bool defaults, string description, params string[] expected)
    {
        var before = action.bindings.ToArray(); bool enabled = action.enabled;
        var projected = CoreInputPolicy.Bindings(action, defaults).ToArray();
        Check(check, projected.Select(Describe).SequenceEqual(expected), "Bindings " + description + ": " + string.Join(", ", projected.Select(Describe)));
        if (projected.Length > 0)
        {
            projected[0].Key = "changed-projection";
            if (projected[0].Modifiers.Length > 0) projected[0].Modifiers[0] = "changed-modifier";
        }
        Check(check, action.enabled == enabled && action.bindings.SequenceEqual(before) &&
            CoreInputPolicy.Bindings(action, defaults).Select(Describe).SequenceEqual(expected),
            "Bindings returns independent projection values without editing/enabling the source: " + description);
    }
    private static InputSettings EmptyDraft()
    { var value = InputSettings.Defaults(); foreach (var id in value.Bindings.Keys.ToArray()) value.Bindings[id] = new ShortcutBinding(); return value; }
    private static ShortcutBinding Binding(string key, params string[] modifiers) => new ShortcutBinding { Key = key, Modifiers = modifiers };
    private static string Describe(ShortcutBinding value) => string.Join("|", value.Modifiers.Concat(new[] { value.Key }));
    private static string[] Parts(string value) => value.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries);
    private static HashSet<int> AssetIds() => new HashSet<int>(Resources.FindObjectsOfTypeAll<InputActionAsset>().Select(x => x.GetInstanceID()));
    private static void Check(Action<bool, string> check, bool value, string message)
    { check(value, "Core input bindings: " + message); if (!value) throw new InvalidOperationException(message); }
    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
}
