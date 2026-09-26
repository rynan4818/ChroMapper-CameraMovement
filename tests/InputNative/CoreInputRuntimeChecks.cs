using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.HarmonyPatches;
using ChroMapper_CameraMovement.Input;
using ChroMapper_CameraMovement.UserInterface;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;
using Object = UnityEngine.Object;

// Call immediately BEFORE NativeCallbacks, while the native registry is empty and its
// product Harmony patches are not installed: CoreInputRuntimeChecks.Run(Check, Keys,
//     () => Call(installer, "Update"), () => Call(installer, "ClearAllEvents"));
// No settings files, binding overrides, or caller-owned callback registrations are changed.
internal static class CoreInputRuntimeChecks
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private sealed class Owner { }
    private sealed class Probe
    {
        internal int Performed, Canceled;
        public void Receive(InputAction.CallbackContext context)
        { if (context.performed) Performed++; if (context.canceled) Canceled++; }
    }

    internal static void Run(Action<bool, string> check, Action<Key[]> keys, Action flushNative, Action clearNative)
    {
        if (check == null || keys == null || flushNative == null || clearNative == null)
            throw new ArgumentNullException("Core input runtime fixture callbacks");
        var host = CMInputCallbackInstaller.InputInstance;
        var handlers = NativeList("allEventHandlers");
        var disabled = NativeList("disabledEventHandlers");
        var nativeDisable = NativeList("queuedToDisable");
        var nativeEnable = NativeList("queuedToEnable");
        var addMethod = typeof(CMInputCallbackInstaller).GetMethod("AddEventHandler", Flags);
        var clearMethod = typeof(CMInputCallbackInstaller).GetMethod("ClearAllEvents", Flags);
        Require(host != null && Field(typeof(CMInputCallbackInstaller), "instance").GetValue(null) != null,
            "existing native host and installer are required");
        Require(handlers.Count == 0 && disabled.Count == 0 && nativeDisable.Count == 0 && nativeEnable.Count == 0 &&
            CoreInputCallbackPatch.WrappedCount == 0 && CoreInputCallbackPatch.Failure == null,
            "native callbacks, owner queues, and wrapper state must be empty at entry");
        Require(!HasProductPostfix(addMethod, typeof(CoreInputCallbackPatch)) && !HasProductPostfix(clearMethod, typeof(CoreInputClearPatch)),
            "run before NativeCallbacks installs the product Harmony patches");
        Require(Keyboard.current != null && !Keyboard.current.allKeys.Any(key => key.isPressed), "the fixture starts with all keyboard keys released");

        var optionField = Field(typeof(Options), "instance");
        var currentField = Field(typeof(InputSettings), "current");
        var warningField = Field(typeof(InputSettings), "<LoadWarning>k__BackingField");
        var typingField = Field(typeof(UI), "textInputLockActive");
        var scopeField = Field(typeof(UI), "<keyDisable>k__BackingField");
        var oldOptions = optionField.GetValue(null);
        var oldCurrent = currentField.GetValue(null);
        var oldWarning = warningField.GetValue(null);
        var oldTyping = typingField.GetValue(null);
        var oldScope = scopeField.GetValue(null);
        bool oldCapturing = CoreInputPolicy.Capturing;
        var oldDefault = CameraMovementController.defaultCamera;
        var oldPlus = CameraMovementController.plusCamera;
        var oldOrbit = CameraMovementController.orbitCamera;
        string oldHostJson = host.asset.ToJson();
        var maps = new List<InputActionMap>();
        GameObject cameraObject = null;
        var harmony = new Harmony("camera.input.runtime.checks." + Guid.NewGuid().ToString("N"));
        Exception failure = null;
        var cleanupErrors = new List<Exception>();
        try
        {
            var options = new Options { cameraMovementEnable = true };
            optionField.SetValue(null, options);
            var settings = InputSettings.Defaults();
            currentField.SetValue(null, settings);
            cameraObject = new GameObject("Core policy runtime fixture");
            cameraObject.SetActive(false);
            var camera = cameraObject.AddComponent<DefaultCameraController>();
            CameraMovementController.defaultCamera = camera;
            CameraMovementController.plusCamera = null;
            CameraMovementController.orbitCamera = null;
            ReasonCases(check, maps, settings, options, camera, typingField, scopeField);
            EffectiveRuleCases(check, maps);

            CoreInputPolicy.Capturing = false;
            typingField.SetValue(null, false);
            scopeField.SetValue(null, true);
            camera.canDefaultCamera = false;
            settings.CoreRules.Clear();
            var undo = host.asset.FindAction("Actions/Undo (Method 1)", true);
            Require(undo.enabled, "the caller's native Undo action must already be enabled");
            settings.CoreRules[CoreInputPolicy.Id(undo)] = new CoreInputRule { Normal = false, Camera = false };
            var probe = Listen(addMethod, undo);
            Check(check, handlers.Count == 2 && CoreInputCallbackPatch.WrappedCount == 0, "registration initially contains two unwrapped native event handlers");
            CMInputCallbackInstaller.DisableActionMaps(typeof(Owner), new[] { typeof(CMInput.IActionsActions) });
            flushNative();
            Check(check, disabled.Count == 2 && handlers.Cast<object>().All(OwnedAndDisabled), "owner disables both original handlers before wrapping");
            var originals = handlers.Cast<object>().Select(Handler).ToArray();
            harmony.CreateClassProcessor(typeof(CoreInputCallbackPatch)).Patch();
            harmony.CreateClassProcessor(typeof(CoreInputClearPatch)).Patch();
            CoreInputCallbackPatch.WrapExisting();
            var wrapped = handlers.Cast<object>().Select(Handler).ToArray();
            CoreInputCallbackPatch.WrapExisting();
            CoreInputCallbackPatch.WrapExisting();
            Check(check, CoreInputCallbackPatch.Failure == null && CoreInputCallbackPatch.WrappedCount == 2 &&
                originals.Zip(wrapped, (original, filtered) => !ReferenceEquals(original, filtered)).All(value => value) &&
                handlers.Cast<object>().Select(Handler).Zip(wrapped, ReferenceEquals).All(value => value),
                "disabled handlers are replaced once and repeated WrapExisting keeps the same delegates");
            Check(check, disabled.Count == 2 && handlers.Cast<object>().All(OwnedAndDisabled), "wrapping preserves native disabled flags and owner blocker counts");
            TapUndo(keys);
            Check(check, probe.Performed == 0 && probe.Canceled == 1, "disabled wrapped handlers do not perform but native release forwarding fires once");
            CMInputCallbackInstaller.ClearDisabledActionMaps(typeof(Owner), new[] { typeof(CMInput.IActionsActions) });
            flushNative();
            Check(check, disabled.Count == 0 && handlers.Cast<object>().All(entry =>
                !(bool)Field(entry.GetType(), "IsDisabled").GetValue(entry) && Blockers(entry).Count == 0), "owner release reenables wrapped delegates and clears its blockers");
            int performed = probe.Performed, canceled = probe.Canceled;
            TapUndo(keys);
            Check(check, probe.Performed == performed + 1 && probe.Canceled == canceled + 1, "reenabled wrapper receives exactly one performed and one canceled callback");
            CoreInputCallbackPatch.WrapExisting();
            CoreInputCallbackPatch.WrapExisting();
            TapUndo(keys);
            Check(check, probe.Performed == performed + 2 && probe.Canceled == canceled + 2 && CoreInputCallbackPatch.WrappedCount == 2,
                "repeated wrapping while enabled does not duplicate callback subscriptions");
            clearNative();
            Check(check, handlers.Count == 0 && disabled.Count == 0 && CoreInputCallbackPatch.WrappedCount == 0 && CoreInputCallbackPatch.Failure == null,
                "native ClearAllEvents also clears the product wrapper registry");
            performed = probe.Performed; canceled = probe.Canceled;
            TapUndo(keys);
            Check(check, probe.Performed == performed && probe.Canceled == canceled, "clear removes both filtered subscriptions and native release listeners");
            var next = Listen(addMethod, undo);
            Check(check, handlers.Count == 2 && CoreInputCallbackPatch.WrappedCount == 2 && CoreInputCallbackPatch.Failure == null,
                "postfix wraps newly registered handlers after a clear");
            CoreInputCallbackPatch.WrapExisting();
            TapUndo(keys);
            Check(check, next.Performed == 1 && next.Canceled == 1 && probe.Performed == performed && probe.Canceled == canceled,
                "re-registration dispatches once to only the new consumer");
            Check(check, undo.enabled && host.asset.ToJson() == oldHostJson, "native bindings and the action enabled state remain unchanged");
        }
        catch (Exception e) { failure = e; }
        finally
        {
            Cleanup(() => { CMInputCallbackInstaller.ClearDisabledActionMaps(typeof(Owner), new[] { typeof(CMInput.IActionsActions) }); flushNative(); }, cleanupErrors);
            Cleanup(clearNative, cleanupErrors);
            Cleanup(() => CoreInputCallbackPatch.Clear(), cleanupErrors);
            Cleanup(() => keys(Array.Empty<Key>()), cleanupErrors);
            Cleanup(() => harmony.UnpatchSelf(), cleanupErrors);
            CameraMovementController.defaultCamera = oldDefault;
            CameraMovementController.plusCamera = oldPlus;
            CameraMovementController.orbitCamera = oldOrbit;
            if (cameraObject != null) Cleanup(() => Object.DestroyImmediate(cameraObject), cleanupErrors);
            foreach (var map in maps) Cleanup(() => map.Dispose(), cleanupErrors);
            Cleanup(() => optionField.SetValue(null, oldOptions), cleanupErrors);
            Cleanup(() => currentField.SetValue(null, oldCurrent), cleanupErrors);
            Cleanup(() => warningField.SetValue(null, oldWarning), cleanupErrors);
            Cleanup(() => typingField.SetValue(null, oldTyping), cleanupErrors);
            Cleanup(() => scopeField.SetValue(null, oldScope), cleanupErrors);
            CoreInputPolicy.Capturing = oldCapturing;
            Cleanup(() => Check(check, handlers.Count == 0 && disabled.Count == 0 && nativeDisable.Count == 0 && nativeEnable.Count == 0 &&
                CoreInputCallbackPatch.WrappedCount == 0 && CoreInputCallbackPatch.Failure == null &&
                !HasProductPostfix(addMethod, typeof(CoreInputCallbackPatch)) && !HasProductPostfix(clearMethod, typeof(CoreInputClearPatch)) &&
                ReferenceEquals(optionField.GetValue(null), oldOptions) && ReferenceEquals(currentField.GetValue(null), oldCurrent) &&
                Equals(warningField.GetValue(null), oldWarning) && Equals(typingField.GetValue(null), oldTyping) && Equals(scopeField.GetValue(null), oldScope) &&
                CoreInputPolicy.Capturing == oldCapturing && ReferenceEquals(CMInputCallbackInstaller.InputInstance, host),
                "fixture restores settings, UI flags, capture state, native owner queues, and Harmony registrations"), cleanupErrors);
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Core input runtime checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void ReasonCases(Action<bool, string> check, List<InputActionMap> maps, InputSettings settings,
        Options options, DefaultCameraController camera, FieldInfo typing, FieldInfo scope)
    {
        var action = Map(maps, "Actions").AddAction("Policy consumer");
        var utils = Map(maps, "+Utils").AddAction("Tracking");
        settings.CoreRules[CoreInputPolicy.Id(action)] = new CoreInputRule { Normal = true, Camera = true };
        options.cameraMovementEnable = false;
        CoreInputPolicy.Capturing = true;
        typing.SetValue(null, true); scope.SetValue(null, true); camera.canDefaultCamera = true;
        Reason(check, null, "", "null action wins over all active restrictions");
        using (var detached = new InputAction("Detached")) Reason(check, detached, "", "an action without a map wins over all active restrictions");
        Reason(check, action, "Setting key", "capture wins even while the plugin is off");
        Reason(check, utils, "", "+Utils skips capture and reaches the plugin-off allowance");
        CoreInputPolicy.Capturing = false;
        Reason(check, action, "", "plugin-off wins over typing, normal, and camera restrictions");
        options.cameraMovementEnable = true; CoreInputPolicy.Capturing = true;
        Reason(check, utils, "Typing", "+Utils capture exemption does not exempt typing restrictions");
        CoreInputPolicy.Capturing = false; scope.SetValue(null, false);
        Reason(check, action, "Typing", "typing wins even with normal scope disabled");
        foreach (string name in new[] { "Beatmap Objects", "Saving", "Timeline" })
            Reason(check, Map(maps, name).AddAction("Text allowed"), "", name + " remains allowed during typing outside normal scope");
        typing.SetValue(null, false);
        Reason(check, action, "", "scope off skips normal and active-camera rules");
        scope.SetValue(null, true);
        Reason(check, action, "Blocked: Normal", "normal restriction wins when both rule flags and camera are active");
        settings.CoreRules[CoreInputPolicy.Id(action)].Normal = false;
        Reason(check, action, "Blocked: Camera", "camera restriction is evaluated after normal allows");
        camera.canDefaultCamera = false;
        Reason(check, action, "", "camera rule is inactive without an active camera");
    }

    private static void EffectiveRuleCases(Action<bool, string> check, List<InputActionMap> maps)
    {
        var settings = InputSettings.Defaults();
        var utils = Map(maps, "+Utils").AddAction("Tracking");
        Rule(check, settings, utils, true, false, "+Utils retains the legacy default without permission restoration");
        settings.CoreRules["Malformed"] = new CoreInputRule();
        settings.CoreRules["/Missing map"] = new CoreInputRule();
        settings.CoreRules["Saving/Save"] = new CoreInputRule();
        settings.CoreRules["Actions/Undo"] = new CoreInputRule { Normal = true };
        Rule(check, settings, utils, true, false, "malformed names, already allowed rules, and unchanged blocking do not restore tracking");
        settings.CoreRules["Actions/Undo"].Normal = false;
        Rule(check, settings, utils, false, false, "restoring a normally blocked operation also restores +Utils tracking");
        settings.CoreRules.Clear();
        settings.CoreRules["Timeline/Wheel"] = new CoreInputRule { Normal = true, Camera = false };
        Rule(check, settings, utils, false, false, "restoring a camera-blocked operation independently restores +Utils tracking");

        settings.CoreRules.Clear();
        var siblings = Map(maps, "Policy siblings");
        var axis = siblings.AddAction("+Axis"); var a = siblings.AddAction("A"); var b = siblings.AddAction("B");
        settings.CoreRules[CoreInputPolicy.Id(axis)] = new CoreInputRule();
        settings.CoreRules[CoreInputPolicy.Id(a)] = new CoreInputRule { Normal = true, Camera = true };
        settings.CoreRules[CoreInputPolicy.Id(b)] = new CoreInputRule { Normal = true, Camera = true };
        Rule(check, settings, axis, true, true, "internal axis follows all consumers instead of its own override");
        settings.CoreRules[CoreInputPolicy.Id(a)].Normal = false;
        Rule(check, settings, axis, false, true, "one normal-allowed sibling restores the internal axis in normal mode");
        settings.CoreRules[CoreInputPolicy.Id(b)].Camera = false;
        Rule(check, settings, axis, false, false, "normal and camera sibling aggregation are independent");
        Rule(check, settings, a, false, true, "a non-internal action uses its own rule regardless of sibling rules");

        var timeline = Map(maps, "Timeline");
        var wheel = timeline.AddAction("+Wheel"); timeline.AddAction("Sibling");
        settings.CoreRules[CoreInputPolicy.Id(wheel)] = new CoreInputRule { Normal = true, Camera = false };
        Rule(check, settings, wheel, true, false, "Timeline internal wheel keeps its explicit rule instead of aggregating siblings");
        Check(check, CoreInputPolicy.Internal(wheel) && CoreInputPolicy.Editable(wheel) && !CoreInputPolicy.Editable(axis),
            "Timeline internal actions remain editable while ordinary internal axes do not");
        var internalMap = Map(maps, "+Private");
        var hidden = internalMap.AddAction("Axis");
        settings.CoreRules[CoreInputPolicy.Id(hidden)] = new CoreInputRule { Normal = false, Camera = true };
        Rule(check, settings, hidden, true, false, "an internal map retains its map default despite an action override");
        var noSiblings = Map(maps, "Saving").AddAction("+Axis");
        settings.CoreRules[CoreInputPolicy.Id(noSiblings)] = new CoreInputRule { Normal = true, Camera = true };
        Rule(check, settings, noSiblings, false, false, "an internal action without consumers falls back to its map default");
    }

    private static void Reason(Action<bool, string> check, InputAction action, string expected, string description)
        => Check(check, CoreInputPolicy.Reason(action) == expected && CoreInputPolicy.Blocked(action) == (expected.Length != 0), description);
    private static void Rule(Action<bool, string> check, InputSettings settings, InputAction action, bool normal, bool camera, string description)
    { var rule = CoreInputPolicy.EffectiveRule(settings, action); Check(check, rule.Normal == normal && rule.Camera == camera, description); }
    private static InputActionMap Map(List<InputActionMap> maps, string name)
    { var map = new InputActionMap(name); maps.Add(map); return map; }
    private static Probe Listen(MethodInfo add, InputAction action)
    {
        var probe = new Probe();
        foreach (string name in new[] { "performed", "canceled" })
            add.Invoke(null, new object[] { typeof(InputAction).GetEvent(name), action, probe, typeof(Probe).GetMethod("Receive"), typeof(CMInput.IActionsActions) });
        return probe;
    }
    private static void TapUndo(Action<Key[]> keys)
    { keys(new[] { Key.LeftCtrl }); keys(new[] { Key.LeftCtrl, Key.Z }); keys(Array.Empty<Key>()); }
    private static IDictionary Blockers(object entry) => (IDictionary)Field(entry.GetType(), "Blockers").GetValue(entry);
    private static object Handler(object entry) => Field(entry.GetType(), "Handler").GetValue(entry);
    private static bool OwnedAndDisabled(object entry) => (bool)Field(entry.GetType(), "IsDisabled").GetValue(entry) &&
        Blockers(entry).Count == 1 && Blockers(entry).Contains(typeof(Owner)) && (int)Blockers(entry)[typeof(Owner)] == 1;
    private static bool HasProductPostfix(MethodBase target, Type patch)
        => Harmony.GetPatchInfo(target)?.Postfixes.Any(item => item.PatchMethod.DeclaringType == patch) == true;
    private static FieldInfo Field(Type type, string name) => type.GetField(name, Flags) ?? throw new MissingFieldException(type.FullName, name);
    private static IList NativeList(string name) => (IList)Field(typeof(CMInputCallbackInstaller), name).GetValue(null);
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException("Core input runtime fixture: " + message); }
    private static void Check(Action<bool, string> check, bool condition, string message) => check(condition, "core runtime: " + message);
    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
}
