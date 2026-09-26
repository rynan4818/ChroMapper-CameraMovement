using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Input;
using ChroMapper_CameraMovement.UserInterface;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;
using Object = UnityEngine.Object;

internal static class TextInputInteractionChecks
{
    private const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static FieldInfo Field(Type type, string name) => type.GetField(name, Flags) ?? throw new MissingFieldException(type.FullName, name);
    private static object UiValue(string name) => Field(typeof(UI), name).GetValue(null);
    private static string Snapshot(object value) => JsonConvert.SerializeObject(value);

    // Call at the end of Panels, after BookmarkDispatch has created an EventSystem and disposed its shortcuts:
    // TextInputInteractionChecks.Run(Check, canvas.transform, Keys);
    // Direct owned InputActions need no installer callbacks or owner locks; do not flush another owner's queues.
    internal static void Run(Action<bool, string> check, Transform parent, Action<Key[]> keys)
    {
        if (check == null || keys == null) throw new ArgumentNullException(check == null ? nameof(check) : nameof(keys));
        var events = EventSystem.current;
        if (parent == null || events == null || events.currentSelectedGameObject != null || PersistentUI.Instance?.TextInputPrefab == null ||
            Keyboard.current == null || !Released() || UI.TextInputLocked || UI.inputFocusMoveActive || UI.inputRoundActive || CoreInputPolicy.Capturing ||
            !ReferenceEquals(ChroMapper_CameraMovement.Plugin.movement, null) || UI._inputSettingsMenu != null)
            throw new InvalidOperationException("Text interaction checks require the idle native UI fixture after BookmarkDispatch.");
        var registered = (IDictionary)Field(typeof(CameraInputBindings), "registered").GetValue(null);
        // There are no borrowed host callbacks/locks at this point in InputNative. This fixture never calls the host's queue APIs.
        var nativeLists = new[] { "allEventHandlers", "disabledEventHandlers", "queuedToDisable", "queuedToEnable" }
            .Select(name => (IList)Field(typeof(CMInputCallbackInstaller), name).GetValue(null)).ToArray();
        if (registered.Count != 0 || nativeLists.Any(x => x.Count != 0))
            throw new InvalidOperationException("Text interaction checks must not borrow registered actions, callbacks, or pending owner locks.");

        var currentField = Field(typeof(InputSettings), "current");
        var warningField = Field(typeof(InputSettings), "<LoadWarning>k__BackingField");
        var optionsField = Field(typeof(Options), "instance");
        var originalCurrent = (InputSettings)currentField.GetValue(null);
        var originalOptions = (Options)optionsField.GetValue(null);
        if (originalCurrent == null || originalOptions == null || UiValue("focusMoveList") == null)
            throw new InvalidOperationException("Text interaction checks require initialized settings and the existing input-field registry.");
        string currentJson = Snapshot(originalCurrent), optionsJson = Snapshot(originalOptions);
        object originalWarning = warningField.GetValue(null);
        var originalCulture = Thread.CurrentThread.CurrentCulture;
        var originalUICulture = Thread.CurrentThread.CurrentUICulture;
        var originalMain = UI._mainMenuUI;
        var savedFields = new[] { "currentInputTextInput", "focusMoveList", "inputFocusMoveActive", "inputRoundActive",
            "inputEndEdit", "inputSelect", "textInputLockActive", "<keyDisable>k__BackingField", "eventsystem" }
            .Select(name => Field(typeof(UI), name)).ToDictionary(field => field, field => field.GetValue(null));
        var actions = new List<InputAction>();
        GameObject root = null, external = null;
        Exception failure = null;
        var cleanupErrors = new List<Exception>();
        int changes = 0, step = 1;

        void Assert(bool condition, string description)
        {
            check(condition, "Text input interactions: " + description);
            if (!condition) throw new InvalidOperationException(description);
        }
        void KeyState(params Key[] values) => keys(values);
        void Select(UITextInput input)
        {
            events.SetSelectedGameObject(null);
            events.SetSelectedGameObject(input.gameObject);
            // Exercise the actual listener installed by UI.AddTextInput even without an EventSystem input module.
            input.InputField.onSelect.Invoke(input.InputField.text);
        }
        void Register(string name, string id, Action<InputAction.CallbackContext> callback)
        {
            var action = new InputAction(name, InputActionType.Button);
            actions.Add(action);
            CameraInputBindings.Single(action, id);
            action.performed += callback;
            action.canceled += callback;
            action.Enable();
        }
        void RoundCase(UITextInput input, string before, int up, string expected, string culture, string description)
        {
            KeyState(); SetCulture(culture); Select(input);
            input.InputField.SetTextWithoutNotify(before); step = up; int priorChanges = changes;
            KeyState(Key.F1);
            Assert(input.InputField.text == expected && UI.inputRoundActive && changes - priorChanges == (before == expected ? 0 : 1),
                description + "; expected=" + expected + ", actual=" + input.InputField.text);
            KeyState();
            Assert(!UI.inputRoundActive && input.InputField.text == expected, "release clears the round guard without another edit: " + description);
        }

        try
        {
            currentField.SetValue(null, InputSettings.Defaults());
            Field(typeof(UI), "focusMoveList").SetValue(null, Activator.CreateInstance(UiValue("focusMoveList").GetType()));
            Field(typeof(UI), "currentInputTextInput").SetValue(null, null);
            UI.eventsystem = events;
            root = new GameObject("Text interaction fixture", typeof(RectTransform)); root.transform.SetParent(parent, false);
            external = new GameObject("Outside text interaction fixture", typeof(RectTransform)); external.transform.SetParent(parent, false);
            UI._mainMenuUI = new MainMenuUI { _cameraMovementMainMenu = root };
            UITextInput Input(string name, int? digits) => UI.AddTextInput(root.transform, name, "1.25", TextAlignmentOptions.Left, 12, _ => changes++, digits);
            var two = Input("Two decimal digits", 2);
            var three = Input("Three decimal digits", 3);
            var one = Input("One decimal digit", 1);
            var noRound = Input("No numeric rounding", null);
            UI.SetTextInputFocusMove(two, three); UI.SetTextInputFocusMove(three, two);
            Register("Fixture focus", "inputFocusMoveKeyBinding", UI.InputFocusMove);
            Register("Fixture round", "input1upKeyBinding", context => UI.InputRound(context, step));
            Register("Fixture second round", "input1downKeyBinding", context => UI.InputRound(context, 10));

            Select(two);
            Assert(UI.TextInputLocked && ReferenceEquals(UiValue("currentInputTextInput"), two) && UI.inputSelect,
                "registered onSelect acquires the text lock and records the current field");
            two.InputField.onEndEdit.Invoke(two.InputField.text);
            Assert(!UI.TextInputLocked && UiValue("currentInputTextInput") == null && UI.inputEndEdit,
                "registered onEndEdit releases the lock and clears the current field");
            Select(two); two.InputField.onDeselect.Invoke(two.InputField.text);
            Assert(!UI.TextInputLocked && UiValue("currentInputTextInput") == null, "registered onDeselect also releases the text lock");
            Select(two); KeyState(Key.Tab);
            Assert(UI.inputFocusMoveActive && ReferenceEquals(UiValue("currentInputTextInput"), three) &&
                events.currentSelectedGameObject == three.gameObject && UI.TextInputLocked, "Tab moves to the linked registered field while keeping the lock");
            KeyState(Key.Tab); InputSystem.Update();
            Assert(ReferenceEquals(UiValue("currentInputTextInput"), three) && events.currentSelectedGameObject == three.gameObject,
                "holding Tab does not move a second time");
            KeyState();
            Assert(!UI.inputFocusMoveActive && UI.TextInputLocked && ReferenceEquals(UiValue("currentInputTextInput"), three),
                "Tab release clears only the focus-move guard");
            KeyState(Key.Tab); KeyState();
            Assert(events.currentSelectedGameObject == two.gameObject && ReferenceEquals(UiValue("currentInputTextInput"), two),
                "a new Tab press can follow the next registered link");
            UI.ClearCurrentInputSelection(external);
            Assert(events.currentSelectedGameObject == two.gameObject && UI.TextInputLocked,
                "clearing a different scope leaves the selected field and lock alone");
            UI.ClearCurrentInputSelection(root);
            Assert(events.currentSelectedGameObject == null && !UI.TextInputLocked && UiValue("currentInputTextInput") == null,
                "clearing the containing scope deselects and unlocks its field");

            // Re-create a stale lock through the real onSelect listener, simulating a missed deselect notification.
            events.SetSelectedGameObject(external); two.InputField.onSelect.Invoke(two.InputField.text);
            if (!UI.TextInputLocked) throw new InvalidOperationException("Stale external-selection fixture did not acquire a lock.");
            UI.ValidateTextInputInterceptionState();
            Assert(!UI.TextInputLocked && UiValue("currentInputTextInput") == null && events.currentSelectedGameObject == external,
                "validation releases a stale text lock without changing an external selection");
            Select(two); two.gameObject.SetActive(false); two.InputField.onSelect.Invoke(two.InputField.text);
            if (!UI.TextInputLocked) throw new InvalidOperationException("Stale hidden-selection fixture did not acquire a lock.");
            UI.ValidateTextInputInterceptionState();
            Assert(!UI.TextInputLocked && UiValue("currentInputTextInput") == null, "validation releases a lock whose selected field is hidden");
            two.gameObject.SetActive(true);

            SetCulture("en-US"); Select(two); two.InputField.SetTextWithoutNotify("1.25"); step = 1; int beforeChanges = changes;
            KeyState(Key.F1);
            Assert(two.InputField.text == "1.26" && changes == beforeChanges + 1 && UI.inputRoundActive,
                "performed numeric action edits once and holds the global round guard");
            KeyState(Key.F1); InputSystem.Update();
            Assert(two.InputField.text == "1.26" && changes == beforeChanges + 1, "holding the numeric key does not repeat the edit");
            KeyState(Key.F1, Key.F2);
            Assert(two.InputField.text == "1.26" && changes == beforeChanges + 1, "a second performed numeric action is suppressed while the round guard is held");
            KeyState();
            Assert(!UI.inputRoundActive && two.InputField.text == "1.26", "canceled numeric actions clear the guard without changing text");

            RoundCase(two, "1.25", 1, "1.26", "en-US", "positive one-step rounding");
            RoundCase(two, "1.25", -1, "1.24", "en-US", "negative one-step rounding");
            RoundCase(one, "1.0", 10, "2", "en-US", "positive ten-step rounding");
            RoundCase(one, "1.0", -10, "0", "en-US", "negative ten-step rounding");
            RoundCase(two, "1.25", 100, "2", "en-US", "positive hundred-step rounding changes the rounding precision");
            RoundCase(two, "1.25", -100, "0", "en-US", "negative hundred-step rounding changes the rounding precision");
            RoundCase(three, "1.5", 1000, "3", "en-US", "positive midpoint rounds away from zero at a thousand steps");
            RoundCase(three, "-1.5", -1000, "-3", "en-US", "negative midpoint rounds away from zero at a thousand steps");
            RoundCase(noRound, "1.25", 1, "1.25", "en-US", "null RoundDigits leaves text unchanged but still waits for release");
            RoundCase(two, "invalid", 1, "invalid", "en-US", "invalid numeric text is retained and does not notify value listeners");
            RoundCase(two, "1.25", 1, "1,26", "de-DE", "invariant dot parsing is followed by current-culture comma formatting");
            beforeChanges = changes;
            KeyState(Key.F1);
            Assert(two.InputField.text == "1,26" && changes == beforeChanges && UI.inputRoundActive,
                "the next press cannot invariant-parse the comma text previously formatted in de-DE");
            KeyState();
            Assert(!UI.inputRoundActive && two.InputField.text == "1,26", "release after culture-dependent parse failure still clears the guard");
            Assert(ReferenceEquals(currentField.GetValue(null), originalCurrent) == false && Snapshot(originalCurrent) == currentJson &&
                ReferenceEquals(optionsField.GetValue(null), originalOptions) && Snapshot(originalOptions) == optionsJson &&
                Equals(warningField.GetValue(null), originalWarning) && nativeLists.All(x => x.Count == 0),
                "focus and rounding leave original settings, their warning, and all native owner/callback queues untouched");
        }
        catch (Exception e) { failure = e; }
        finally
        {
            Cleanup(() => KeyState(), cleanupErrors);
            foreach (var action in actions)
            {
                Cleanup(() => CameraInputBindings.Forget(action), cleanupErrors);
                Cleanup(() => action.Dispose(), cleanupErrors);
            }
            Cleanup(() => events.SetSelectedGameObject(null), cleanupErrors);
            UI._mainMenuUI = originalMain;
            if (root != null) Cleanup(() => Object.DestroyImmediate(root), cleanupErrors);
            if (external != null) Cleanup(() => Object.DestroyImmediate(external), cleanupErrors);
            Cleanup(() => currentField.SetValue(null, originalCurrent), cleanupErrors);
            Cleanup(() => warningField.SetValue(null, originalWarning), cleanupErrors);
            foreach (var item in savedFields) Cleanup(() => item.Key.SetValue(null, item.Value), cleanupErrors);
            CoreInputPolicy.Capturing = false; // Entry guard required false; no capture is started by this fixture.
            Thread.CurrentThread.CurrentCulture = originalCulture;
            Thread.CurrentThread.CurrentUICulture = originalUICulture;
            Cleanup(() => Assert(registered.Count == 0 && nativeLists.All(x => x.Count == 0) && Released() &&
                events.currentSelectedGameObject == null && ReferenceEquals(UI._mainMenuUI, originalMain) &&
                ReferenceEquals(currentField.GetValue(null), originalCurrent) && Snapshot(originalCurrent) == currentJson &&
                Equals(warningField.GetValue(null), originalWarning) && savedFields.All(x => Equals(x.Key.GetValue(null), x.Value)) &&
                ReferenceEquals(Thread.CurrentThread.CurrentCulture, originalCulture) && ReferenceEquals(Thread.CurrentThread.CurrentUICulture, originalUICulture),
                "fixture restores field registration, UI state, Current, native queues, owned actions, released keys, and both cultures"), cleanupErrors);
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Text input interaction checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void SetCulture(string name)
    { Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(name); Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo(name); }
    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
    private static bool Released() => (Keyboard.current == null || !Keyboard.current.anyKey.isPressed) &&
        (Mouse.current == null || !Mouse.current.leftButton.isPressed && !Mouse.current.rightButton.isPressed &&
            !Mouse.current.middleButton.isPressed && !Mouse.current.forwardButton.isPressed && !Mouse.current.backButton.isPressed);
}
