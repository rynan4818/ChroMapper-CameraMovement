using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using ChroMapper_CameraMovement;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.HarmonyPatches;
using ChroMapper_CameraMovement.Input;
using ChroMapper_CameraMovement.UserInterface;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

// InputNative.Panels: after TextInputInteractionChecks.Run, before removing onLog:
// CameraModeLifecycleChecks.Run(Check, Keys);
// Inactive owned controllers receive real owned InputActions. Only the entry's
// canceled event is connected to its product callback: Start, activation gates,
// camera math and binding defaults belong to later blocks, not this fixture.
// A Harmony prefix records and suppresses UI.SetLockState. Thus no OS cursor lock
// or warp is performed; this tests the requested lock/unlock calls, not OS effects.
internal static class CameraModeLifecycleChecks
{
    private const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static List<bool> lockRequests;

    internal static void Run(Action<bool, string> check, Action<Key[]> keys)
    {
        if (check == null || keys == null) throw new ArgumentNullException(check == null ? nameof(check) : nameof(keys));
        var registry = (IDictionary)Field(typeof(CameraInputBindings), "registered").GetValue(null);
        var nativeQueues = new[] { "allEventHandlers", "disabledEventHandlers", "queuedToDisable", "queuedToEnable" }
            .Select(name => (IList)Field(typeof(CMInputCallbackInstaller), name).GetValue(null)).ToArray();
        var ownerQueues = new[] { "queuedToDisableByOwner", "queuedToEnableByOwner", "keyEnableStateByOwner" }
            .Select(name => (IDictionary)Field(typeof(UI), name).GetValue(null)).ToArray();
        var events = EventSystem.current;
        if (Keyboard.current == null || !Released() || registry.Count != 0 || nativeQueues.Any(x => x.Count != 0) ||
            ownerQueues.Any(x => x.Count != 0) || UI.TextInputLocked || CoreInputPolicy.Capturing ||
            UI.inputFocusMoveActive || UI.inputRoundActive || (events != null && events.currentSelectedGameObject != null) ||
            ChroMapper_CameraMovement.Plugin.movement != null || Cursor.lockState != CursorLockMode.None || lockRequests != null)
            throw new InvalidOperationException("Camera lifecycle checks require the idle InputNative fixture after TextInputInteractionChecks.");

        var optionsField = Field(typeof(Options), "instance");
        var savedOptions = optionsField.GetValue(null);
        var savedDefault = CameraMovementController.defaultCamera;
        var savedPlus = CameraMovementController.plusCamera;
        var savedOrbit = CameraMovementController.orbitCamera;
        var savedCursorLock = Cursor.lockState;
        bool savedCursorVisible = Cursor.visible;
        bool savedHostLockPatch = CameraController_SetLockStatePatch.OriginalSetLockStateDisable;
        bool savedCapturing = CoreInputPolicy.Capturing;
        var uiFields = new[] { "currentInputTextInput", "focusMoveList", "inputFocusMoveActive", "inputRoundActive",
            "inputEndEdit", "inputSelect", "textInputLockActive", "<keyDisable>k__BackingField", "savedMousePos" }
            .Select(name => Field(typeof(UI), name)).ToArray();
        var savedUi = uiFields.Select(field => field.GetValue(null)).ToArray();
        var focus = (IDictionary)Field(typeof(UI), "focusMoveList").GetValue(null);
        var savedFocus = focus.Keys.Cast<object>().Select(key => new DictionaryEntry(key, focus[key])).ToArray();
        var modes = new List<Mode>();
        var actions = new List<InputAction>();
        var requests = new List<bool>();
        var harmony = new Harmony("camera.mode.lifecycle.checks." + Guid.NewGuid().ToString("N"));
        GameObject root = null;
        Exception failure = null;
        var cleanupErrors = new List<Exception>();
        void Assert(bool value, string message) => check(value, "Camera lifecycle: " + message);
        void KeyState(params Key[] pressed) => keys(pressed);
        void ResetAll()
        {
            Options.Instance.cameraMovementEnable = false;
            foreach (var mode in modes) mode.Shutdown();
            KeyState();
            foreach (var mode in modes) mode.ClearTrace();
            requests.Clear();
        }
        try
        {
            optionsField.SetValue(null, new Options { cameraMovementEnable = false });
            lockRequests = requests;
            harmony.Patch(AccessTools.Method(typeof(UI), nameof(UI.SetLockState)),
                prefix: new HarmonyMethod(typeof(CameraModeLifecycleChecks), nameof(ObserveLock)));
            root = new GameObject("Owned camera lifecycle fixture"); root.SetActive(false);
            var standard = Child<DefaultCameraController>(root, "Default");
            var plus = Child<PlusCameraController>(root, "Plus");
            var orbit = Child<OrbitCameraController>(root, "Orbit");
            CameraMovementController.defaultCamera = standard;
            CameraMovementController.plusCamera = plus;
            CameraMovementController.orbitCamera = orbit;
            orbit.targetObject = new GameObject("Owned orbit target"); orbit.targetObject.transform.SetParent(root.transform, false);
            orbit.targetPosObject = new GameObject("Owned orbit marker"); orbit.targetPosObject.transform.SetParent(root.transform, false);
            orbit.offset = new Vector3(1, 2, 3); orbit.distance = 7; orbit.azimuthalAngle = 270; orbit.elevationAngle = 42;
            orbit.minElevationAngle = 10; orbit.maxElevationAngle = 160;
            modes.Add(new Mode("Default", standard,
                new[] { "defaultActiveAction", "zRotResetActiveAction", "moveActiveAction", "elevateActiveAction", "rotActiveAction" },
                new[] { "canDefaultCamera", "zRotReset", "mouseX", "mouseY", "x", "y", "z" },
                standard.Deactivate, standard.Shutdown, standard.DisposeInputActions, standard.OnDefaultActive));
            modes.Add(new Mode("Plus", plus,
                new[] { "plusActiveAction", "scrollActiveAction", "moveActiveAction", "rotActiveAction", "posActiveAction", "zRotActiveAction" },
                new[] { "canPlusCamera", "canZrotCamera", "canPosCamera", "canRotCamera", "mouseX", "mouseY" },
                plus.Deactivate, plus.Shutdown, plus.DisposeInputActions, plus.OnPlusActive));
            modes.Add(new Mode("Orbit", orbit,
                new[] { "orbitActiveAction", "orbitSubActiveAction", "orbitZrotActiveAction", "moveActiveAction", "rotActiveAction", "zoomActiveAction", "mouseMoveAction" },
                new[] { "canOrbitCamera", "canMoveCamera", "canRotCamera", "canOrbitSubCamera", "canOrbitZrotCamera", "cameraUpdate", "mouseX", "mouseY" },
                orbit.Deactivate, orbit.Shutdown, orbit.DisposeInputActions, orbit.OnOrbitActive));
            foreach (var mode in modes) mode.CreateActions(actions);
            CameraModeActivationChecks.Run(check, keys, root, standard, plus, orbit);
            var targetReference = orbit.targetObject;
            var targetArrays = modes.Select(mode => mode.Controller.GetType().GetProperty("targetCamera").GetValue(mode.Controller)).ToArray();
            bool PersistentOrbit() => ReferenceEquals(orbit.targetObject, targetReference) && orbit.offset == new Vector3(1, 2, 3) &&
                orbit.distance == 7 && orbit.azimuthalAngle == 270 && orbit.elevationAngle == 42 && orbit.minElevationAngle == 10 && orbit.maxElevationAngle == 160;

            foreach (var mode in modes)
            {
                ResetAll(); mode.EnableAll(); mode.SeedState();
                if (mode.Controller == orbit) orbit.targetPosObject.SetActive(true);
                mode.Deactivate();
                Assert(mode.Cleared() && mode.Entry.enabled && mode.Children.All(action => !action.enabled) &&
                    modes.Where(other => other != mode).All(other => !other.Entry.enabled) && requests.SequenceEqual(new[] { false }),
                    mode.Name + " Deactivate clears every transient value, stops children, keeps its entry, and requests one unlock while the plugin is off");
                requests.Clear(); mode.Deactivate();
                Assert(requests.Count == 0 && mode.Entry.enabled && mode.Cleared() && PersistentOrbit() &&
                    (mode.Controller != orbit || !orbit.targetPosObject.activeSelf),
                    mode.Name + " repeated idle Deactivate preserves persistent orbit coordinates/target and performs no extra unlock");

                ResetAll(); Options.Instance.cameraMovementEnable = true; mode.EnableAll();
                KeyState(Key.F8, Key.F9); mode.SeedState();
                if (mode.Controller == orbit) orbit.targetPosObject.SetActive(true);
                Assert(mode.All.All(action => action.phase == InputActionPhase.Performed),
                    mode.Name + " fixture supplies real held entry and child actions before cancellation checks");
                mode.ClearTrace(); requests.Clear(); mode.Deactivate();
                Assert(mode.Trace.SequenceEqual(mode.ChildNames) && mode.ClearedAtCancel.All(value => value) &&
                    mode.Entry.phase == InputActionPhase.Performed && mode.Children.All(action => !action.enabled) &&
                    modes.Where(other => other != mode).All(other => other.Entry.enabled) && requests.SequenceEqual(new[] { false }),
                    mode.Name + " held Deactivate clears state before ordered child canceled callbacks, retains the held entry, then reenables both peer entries");
                mode.ClearTrace(); requests.Clear(); CoreInputPolicy.Capturing = true;
                KeyState(); CoreInputPolicy.Capturing = false;
                Assert(mode.Trace.SequenceEqual(new[] { "entry:before", "entry:after" }) && mode.ClearedAtCancel.All(value => value) &&
                    mode.Cleared() && mode.Entry.enabled && requests.Count == 0,
                    mode.Name + " real entry release still executes canceled cleanup while shortcut capture is active");

                ResetAll(); mode.EnableAll(); KeyState(Key.F8, Key.F9); mode.SeedState();
                if (mode.Controller == orbit) orbit.targetPosObject.SetActive(true);
                mode.ClearTrace(); requests.Clear(); mode.Shutdown();
                var shutdownOrder = new[] { "entry:before" }.Concat(mode.ChildNames).Concat(new[] { "entry:after" });
                Assert(mode.Trace.SequenceEqual(shutdownOrder) && mode.ClearedAtCancel.All(value => value) && mode.Cleared() &&
                    mode.All.All(action => !action.enabled) && modes.Where(other => other != mode).All(other => !other.Entry.enabled) &&
                    requests.Count == 0 && PersistentOrbit() && (mode.Controller != orbit || !orbit.targetPosObject.activeSelf),
                    mode.Name + " held Shutdown clears state before entry cancellation recursively stops children, with no peer reenabling or direct cursor release when plugin-off");

                ResetAll(); Options.Instance.cameraMovementEnable = true; mode.EnableAll(); KeyState(Key.F8, Key.F9); mode.SeedState();
                mode.ClearTrace(); requests.Clear(); mode.Shutdown();
                bool peersEnabled = modes.Where(other => other != mode).All(other => other.Entry.enabled);
                Console.WriteLine("OBSERVE camera " + mode.Name + " Shutdown while plugin-on and entry held: peersEnabled=" + peersEnabled + "; trace=" + string.Join(",", mode.Trace));
                Assert(mode.Trace.SequenceEqual(shutdownOrder) && mode.ClearedAtCancel.All(value => value) &&
                    mode.All.All(action => !action.enabled) && !modes.Where(other => other != mode).Any(other => other.Entry.enabled) && requests.Count == 0,
                    mode.Name + " held Shutdown leaves both peer entries disabled even when plugin-on");
                mode.ClearTrace(); mode.Shutdown();
                Assert(mode.Trace.Count == 0 && mode.All.All(action => !action.enabled) && mode.Cleared() &&
                    modes.Where(other => other != mode).All(other => !other.Entry.enabled) && requests.Count == 0,
                    mode.Name + " repeated Shutdown is idempotent for its own actions and does not emit another canceled callback");
            }

            ResetAll();
            foreach (var mode in modes)
            {
                mode.EnableAll(); KeyState(Key.F8, Key.F9); mode.SeedState();
                if (mode.Controller == orbit) orbit.targetPosObject.SetActive(true);
                mode.ClearTrace(); requests.Clear(); mode.Dispose();
                Assert(mode.ActionFields.All(field => field.GetValue(mode.Controller) == null) && mode.All.All(action => !registry.Contains(action)) &&
                    (bool)Field(mode.Controller.GetType(), "inputActionsDisposed").GetValue(mode.Controller) && mode.Cleared() &&
                    (mode.Controller != orbit || orbit.targetPosObject == null) && requests.Count == 0,
                    mode.Name + " Dispose forgets every owned registration, nulls every action and releases the orbit marker reference");
                mode.ClearTrace(); mode.Dispose(); mode.Shutdown(); mode.Deactivate();
                Assert(mode.Trace.Count == 0 && mode.ActionFields.All(field => field.GetValue(mode.Controller) == null) &&
                    mode.Cleared() && PersistentOrbit() && requests.Count == 0,
                    mode.Name + " double Dispose and later plugin-off stop calls are safe with null actions");
                KeyState();
            }
            Assert(modes.Select((mode, index) => ReferenceEquals(mode.Controller.GetType().GetProperty("targetCamera").GetValue(mode.Controller), targetArrays[index])).All(value => value) &&
                registry.Count == 0 && nativeQueues.All(queue => queue.Count == 0) && ownerQueues.All(queue => queue.Count == 0) &&
                savedFocus.All(entry => focus.Contains(entry.Key) && ReferenceEquals(focus[entry.Key], entry.Value)) && focus.Count == savedFocus.Length &&
                Cursor.lockState == savedCursorLock && Cursor.visible == savedCursorVisible && CameraController_SetLockStatePatch.OriginalSetLockStateDisable == savedHostLockPatch,
                "lifecycle leaves target arrays, text-focus registrations, native owners and the actual OS cursor state untouched");
        }
        catch (Exception e) { failure = e; }
        finally
        {
            // Keep the cursor prefix installed until all owned canceled/OnDestroy callbacks finish.
            Cleanup(() => { if (optionsField.GetValue(null) != savedOptions) Options.Instance.cameraMovementEnable = false; }, cleanupErrors);
            Cleanup(() => KeyState(), cleanupErrors);
            foreach (var mode in modes) Cleanup(mode.Dispose, cleanupErrors);
            foreach (var action in actions)
            {
                Cleanup(() => CameraInputBindings.Forget(action), cleanupErrors);
                Cleanup(() => action.Dispose(), cleanupErrors);
            }
            if (root != null) Cleanup(() => Object.DestroyImmediate(root), cleanupErrors);
            CameraMovementController.defaultCamera = savedDefault;
            CameraMovementController.plusCamera = savedPlus;
            CameraMovementController.orbitCamera = savedOrbit;
            Cleanup(() => optionsField.SetValue(null, savedOptions), cleanupErrors);
            CoreInputPolicy.Capturing = savedCapturing;
            for (int i = 0; i < uiFields.Length; i++)
            { int index = i; Cleanup(() => uiFields[index].SetValue(null, savedUi[index]), cleanupErrors); }
            Cleanup(() =>
            {
                if (focus.Count == savedFocus.Length && savedFocus.All(entry => focus.Contains(entry.Key) && ReferenceEquals(focus[entry.Key], entry.Value))) return;
                focus.Clear(); foreach (var entry in savedFocus) focus.Add(entry.Key, entry.Value);
            }, cleanupErrors);
            Cleanup(() => harmony.UnpatchSelf(), cleanupErrors); lockRequests = null;
            Cleanup(() => { if (Cursor.lockState != savedCursorLock) Cursor.lockState = savedCursorLock; if (Cursor.visible != savedCursorVisible) Cursor.visible = savedCursorVisible; }, cleanupErrors);
            CameraController_SetLockStatePatch.OriginalSetLockStateDisable = savedHostLockPatch;
            Cleanup(() => Assert(root == null && registry.Count == 0 && Released() && nativeQueues.All(queue => queue.Count == 0) &&
                ownerQueues.All(queue => queue.Count == 0) && uiFields.Select((field, index) => Equals(field.GetValue(null), savedUi[index])).All(value => value) &&
                ReferenceEquals(optionsField.GetValue(null), savedOptions) && CameraMovementController.defaultCamera == savedDefault &&
                CameraMovementController.plusCamera == savedPlus && CameraMovementController.orbitCamera == savedOrbit &&
                (events == null || events.currentSelectedGameObject == null) && Cursor.lockState == savedCursorLock && Cursor.visible == savedCursorVisible &&
                CameraController_SetLockStatePatch.OriginalSetLockStateDisable == savedHostLockPatch,
                "fixture restores owned actions, released keys, camera statics, Options, UI/focus/owner state and cursor state"), cleanupErrors);
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Camera lifecycle checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class Mode
    {
        internal readonly string Name;
        internal readonly MonoBehaviour Controller;
        internal readonly FieldInfo[] ActionFields;
        private readonly FieldInfo[] transient;
        private readonly Action<InputAction.CallbackContext> canceled;
        internal readonly Action Deactivate, Shutdown, Dispose;
        internal readonly List<InputAction> All = new List<InputAction>();
        internal readonly List<string> Trace = new List<string>();
        internal readonly List<bool> ClearedAtCancel = new List<bool>();
        internal InputAction Entry => All[0];
        internal IEnumerable<InputAction> Children => All.Skip(1);
        internal IEnumerable<string> ChildNames => ActionFields.Skip(1).Select(info => info.Name);
        internal Mode(string name, MonoBehaviour controller, string[] actions, string[] values,
            Action deactivate, Action shutdown, Action dispose, Action<InputAction.CallbackContext> onCanceled)
        {
            Name = name; Controller = controller;
            ActionFields = actions.Select(field => Field(controller.GetType(), field)).ToArray();
            transient = values.Select(field => Field(controller.GetType(), field)).ToArray();
            Deactivate = deactivate; Shutdown = shutdown; Dispose = dispose; canceled = onCanceled;
        }
        internal void CreateActions(List<InputAction> owned)
        {
            for (int i = 0; i < ActionFields.Length; i++)
            {
                int index = i; string label = ActionFields[i].Name;
                var action = new InputAction(Name + " lifecycle " + label, InputActionType.Button);
                owned.Add(action); All.Add(action); ActionFields[i].SetValue(Controller, action);
                // Exercise product Forget with real registrations, but give this fixture
                // deterministic F8/F9 controls without mutating the caller's profile.
                CameraInputBindings.Single(action, "bookmarkChange");
                while (action.bindings.Count != 0) action.ChangeBinding(0).Erase();
                action.AddBinding(i == 0 ? "<Keyboard>/f8" : "<Keyboard>/f9");
                action.canceled += context =>
                {
                    Trace.Add(index == 0 ? "entry:before" : label); ClearedAtCancel.Add(Cleared());
                    if (index == 0) { canceled(context); Trace.Add("entry:after"); ClearedAtCancel.Add(Cleared()); }
                };
            }
        }
        internal void EnableAll() { foreach (var action in All) action.Enable(); }
        internal void SeedState() { foreach (var field in transient) field.SetValue(Controller, field.FieldType == typeof(bool) ? (object)true : 4.5f); }
        internal bool Cleared() => transient.All(field => field.FieldType == typeof(bool) ? !(bool)field.GetValue(Controller) : (float)field.GetValue(Controller) == 0);
        internal void ClearTrace() { Trace.Clear(); ClearedAtCancel.Clear(); }
    }

    private static bool ObserveLock(bool lockMouse) { lockRequests?.Add(lockMouse); return false; }
    private static T Child<T>(GameObject root, string name) where T : MonoBehaviour
    { var child = new GameObject("Owned " + name); child.SetActive(false); child.transform.SetParent(root.transform, false); return child.AddComponent<T>(); }
    private static FieldInfo Field(Type type, string name) => type.GetField(name, Flags) ?? throw new MissingFieldException(type.FullName, name);
    private static bool Released() => !Keyboard.current.anyKey.isPressed && (Mouse.current == null ||
        !Mouse.current.leftButton.isPressed && !Mouse.current.rightButton.isPressed && !Mouse.current.middleButton.isPressed &&
        !Mouse.current.forwardButton.isPressed && !Mouse.current.backButton.isPressed);
    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
}
