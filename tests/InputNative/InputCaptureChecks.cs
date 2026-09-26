using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Input;
using ChroMapper_CameraMovement.UserInterface;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;

static class InputCaptureChecks
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static T Get<T>(InputSettingsMenu panel, string name) => (T)typeof(InputSettingsMenu).GetField(name, Fields).GetValue(panel);
    private static void Set(InputSettingsMenu panel, string name, object value) => typeof(InputSettingsMenu).GetField(name, Fields).SetValue(panel, value);
    private static void Call(InputSettingsMenu panel, string method, params object[] args) => typeof(InputSettingsMenu).GetMethod(method, Fields).Invoke(panel, args);
    private static string Snapshot(object value) => JsonConvert.SerializeObject(value);

    // Call immediately after the existing "35 editable shortcut rows" check, before its capture cases.
    // Both callbacks must advance InputSystem.Update(), then deliver one state to the fixture device.
    // This suite never calls Apply, Save, Current's lazy initializer, or a real settings path.
    public static void Run(Action<bool, string> check, InputSettingsMenu panel, Action<Key[]> keys, Action<MouseState> mouse)
    {
        if (check == null || keys == null || mouse == null) throw new ArgumentNullException("capture test callbacks");
        if (panel == null || !panel.IsOpen || Get<bool>(panel, "coreMode") || CoreInputPolicy.Capturing ||
            Get<string>(panel, "captureId") != null || Get<bool>(panel, "releasePending") || UI.TextInputLocked ||
            Get<string>(panel, "categoryName") != "All" || Get<UITextInput>(panel, "search").InputField.text.Length != 0 ||
            Get<HashSet<string>>(panel, "expandedRows").Count != 0 ||
            (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null))
            throw new InvalidOperationException("Capture checks require the freshly opened, idle keybind panel.");
        if (Keyboard.current == null || Mouse.current == null || !Released())
            throw new InvalidOperationException("Capture checks require released fixture keyboard and mouse devices.");

        var currentField = typeof(InputSettings).GetField("current", Fields);
        var optionsField = typeof(Options).GetField("instance", Fields);
        var savedCurrent = (InputSettings)currentField.GetValue(null);
        var savedOptions = (Options)optionsField.GetValue(null);
        var savedDraft = Get<InputSettings>(panel, "draft");
        if (savedCurrent == null || savedOptions == null || savedDraft == null || !ReferenceEquals(UI._inputSettingsMenu, panel))
            throw new InvalidOperationException("Capture checks require the initialized native panel fixture.");
        string currentJson = Snapshot(savedCurrent), draftJson = Snapshot(savedDraft), optionsJson = Snapshot(savedOptions);
        var currentCopy = savedCurrent.Copy(); var draftCopy = savedDraft.Copy();
        var optionValues = typeof(Options).GetFields(BindingFlags.Instance | BindingFlags.Public)
            .ToDictionary(field => field, field => field.GetValue(savedOptions));
        string loadWarning = InputSettings.LoadWarning;
        var moreSettings = UI._settingMenuUI._cameraMovementSettingMenu;
        bool moreSettingsActive = moreSettings.activeSelf;
        var content = Get<RectTransform>(panel, "content"); Vector2 scrollPosition = content.anchoredPosition;
        Vector3 panelScale = panel.Root.transform.localScale;
        var status = Get<TextMeshProUGUI>(panel, "message"); string statusText = status.text; Color statusColor = status.color;
        var apply = Get<UIButton>(panel, "apply"); bool applyEnabled = apply.Button.interactable;
        bool savedArmed = Get<bool>(panel, "armed"); float nextStatusUpdate = Get<float>(panel, "nextStatusUpdate");
        var observedInput = Get<CMInput>(panel, "observedInput"); string observedBindings = Get<string>(panel, "observedBindings");
        bool inputEndEdit = UI.inputEndEdit, inputSelect = UI.inputSelect;
        var keyDisableField = typeof(UI).GetField("<keyDisable>k__BackingField", Fields);
        object keyDisable = keyDisableField.GetValue(null);

        InputSettings Draft() => Get<InputSettings>(panel, "draft");
        string Signature(string id) => Draft().Binding(id).Signature;
        void Tick() => Call(panel, "CaptureTick");
        void Release() { keys(Array.Empty<Key>()); mouse(new MouseState()); }
        void Begin(string id)
        {
            Release(); panel.CancelCapture();
            if (!panel.IsOpen) panel.Open(false);
            Call(panel, "StartCapture", id); Tick();
        }
        bool Pending() => Get<bool>(panel, "releasePending") && CoreInputPolicy.Capturing && Get<string>(panel, "captureId") == null;
        bool Idle() => !CoreInputPolicy.Capturing && !Get<bool>(panel, "releasePending") && Get<string>(panel, "captureId") == null;
        void Invalid(string id, Key[] modifiers, Key key)
        {
            Begin(id); string before = Signature(id);
            if (modifiers.Length != 0) { keys(modifiers); Tick(); }
            keys(modifiers.Concat(new[] { key }).ToArray()); Tick();
            keys(Array.Empty<Key>()); Tick();
            check(Signature(id) == before && Idle() && apply.Button.interactable &&
                status.text == "This key combination is not supported. Click the row for details.",
                "unsupported capture preserves the draft, reports its limit, and restores Apply: " + id);
        }

        try
        {
            // Keep the caller's draft object untouched, including the pre-existing capture assertions that follow.
            panel.Open(false);
            check(!ReferenceEquals(Draft(), savedDraft) && !ReferenceEquals(Draft(), savedCurrent) &&
                !ReferenceEquals(Draft().Bindings, savedCurrent.Bindings), "capture checks edit a separate working draft");

            string before = Signature("bookmarkCheck");
            keys(new[] { Key.F6 }); mouse(new MouseState().WithButton(MouseButton.Left));
            Call(panel, "StartCapture", "bookmarkCheck"); Tick();
            check(!Get<bool>(panel, "armed") && CoreInputPolicy.Capturing && !apply.Button.interactable,
                "capture waits for controls held before StartCapture and disables Apply");
            keys(Array.Empty<Key>()); Tick();
            check(!Get<bool>(panel, "armed") && Signature("bookmarkCheck") == before,
                "releasing only the pre-held keyboard does not arm while a mouse button remains held");
            mouse(new MouseState()); Tick();
            check(Get<bool>(panel, "armed") && Get<ShortcutBinding>(panel, "captured") == null && Signature("bookmarkCheck") == before,
                "the first fully released tick only arms capture");
            keys(new[] { Key.F7 }); Tick();
            check(Signature("bookmarkCheck") == before && CoreInputPolicy.Capturing,
                "pressing a candidate does not commit before release");
            keys(Array.Empty<Key>()); Tick();
            check(Draft().Binding("bookmarkCheck").Key == "<Keyboard>/f7" && Idle() && apply.Button.interactable,
                "a fresh key commits after the initial release barrier");

            Begin("bookmarkCheck"); before = Signature("bookmarkCheck");
            keys(new[] { Key.LeftCtrl }); Tick(); keys(new[] { Key.LeftCtrl, Key.F6 }); Tick();
            keys(new[] { Key.LeftCtrl }); Tick();
            check(Signature("bookmarkCheck") == before && CoreInputPolicy.Capturing,
                "releasing the main key alone does not commit while its modifier remains held");
            mouse(new MouseState().WithButton(MouseButton.Left)); Tick(); keys(Array.Empty<Key>()); Tick();
            check(Signature("bookmarkCheck") == before && CoreInputPolicy.Capturing,
                "an unrelated held mouse button also delays capture commit");
            mouse(new MouseState()); Tick();
            check(Draft().Binding("bookmarkCheck").Key == "<Keyboard>/f6" &&
                Draft().Binding("bookmarkCheck").Modifiers.SequenceEqual(new[] { "<Keyboard>/ctrl" }) && Idle(),
                "the captured chord survives partial releases and commits only after every control is released");

            Begin("bookmarkChange"); before = Signature("bookmarkChange");
            keys(new[] { Key.F6 }); Tick(); keys(new[] { Key.F6, Key.Escape }); Tick();
            check(Pending() && Signature("bookmarkChange") == before && apply.Button.interactable && status.text == "Key change canceled.",
                "Escape cancels an already captured candidate but keeps suppression until release");
            keys(new[] { Key.F6 }); Tick();
            check(Pending(), "releasing Escape alone does not release the remaining held capture key");
            keys(Array.Empty<Key>()); panel.Tick();
            check(Idle() && Signature("bookmarkChange") == before, "full release after Escape unlocks without committing the canceled key");

            Begin("bookmarkChange"); before = Signature("bookmarkChange");
            keys(new[] { Key.LeftCtrl }); Tick(); keys(new[] { Key.LeftCtrl, Key.F6 }); Tick();
            panel.CancelCapture(); check(Pending(), "explicit CancelCapture retains suppression for its held chord");
            Call(panel, "StartCapture", "bookmarkCheck"); Tick();
            check(!Get<bool>(panel, "armed") && !Get<bool>(panel, "releasePending") &&
                Get<string>(panel, "captureId") == "bookmarkCheck" && CoreInputPolicy.Capturing,
                "starting another row replaces pending cancellation with a new release barrier");
            keys(Array.Empty<Key>()); Tick(); keys(new[] { Key.F7 }); Tick(); keys(Array.Empty<Key>()); Tick();
            check(Signature("bookmarkChange") == before && Draft().Binding("bookmarkCheck").Key == "<Keyboard>/f7" &&
                Draft().Binding("bookmarkCheck").Modifiers.Length == 0 && Idle(),
                "a new capture does not reuse the previous row's candidate or modifiers");

            Begin("bookmarkChange"); var closingDraft = Draft(); before = Signature("bookmarkChange");
            keys(new[] { Key.F6 }); Tick(); panel.Close();
            check(!panel.IsOpen && Draft() == null && Pending() && closingDraft.Binding("bookmarkChange").Signature == before,
                "Close discards the pending candidate and draft while retaining the held-key suppression");
            panel.Tick(); check(Pending(), "hidden Tick keeps suppression while the closing key is still held");
            keys(Array.Empty<Key>()); panel.Tick();
            check(!panel.IsOpen && Draft() == null && Idle(), "hidden Tick releases suppression after Close without reopening the panel");

            Begin("splineDrag"); var hiddenDraft = Draft(); before = Signature("splineDrag");
            mouse(new MouseState().WithButton(MouseButton.Right)); Tick(); panel.Root.SetActive(false);
            check(!panel.IsOpen && Draft() == null && Pending() && hiddenDraft.Binding("splineDrag").Signature == before,
                "external SetActive(false) runs OnHidden and retains suppression for a held mouse button");
            panel.Tick(); check(Pending(), "a held mouse button keeps suppression while externally hidden");
            mouse(new MouseState()); panel.Tick();
            check(!panel.IsOpen && Draft() == null && Idle(), "hidden Tick releases mouse capture after external Hide");

            Begin("bookmarkCheck"); keys(new[] { Key.F6 }); Tick(); panel.Shutdown();
            check(!panel.IsOpen && Draft() == null && Idle(), "Shutdown immediately clears capture even while its key remains held");
            panel.Tick(); check(Idle(), "a hidden Tick cannot revive capture after Shutdown");
            Release(); panel.Tick(); check(Idle(), "later input release keeps a shut-down capture idle");

            Invalid("input100modifierKeyBinding", Array.Empty<Key>(), Key.F6);
            Invalid("dragWindowKeyBinding", new[] { Key.LeftCtrl }, Key.F6);
            Invalid("input1upKeyBinding", new[] { Key.LeftCtrl, Key.LeftShift }, Key.F6);
            Invalid("bookmarkCheck", new[] { Key.LeftCtrl, Key.LeftShift, Key.LeftAlt }, Key.F6);

            Begin("input100modifierKeyBinding"); before = Signature("input100modifierKeyBinding");
            keys(new[] { Key.RightAlt }); Tick(); keys(Array.Empty<Key>()); Tick();
            check(Signature("input100modifierKeyBinding") == before && CoreInputPolicy.Capturing &&
                Get<ShortcutBinding>(panel, "captured") != null,
                "a released modifier-only candidate waits for the following capture tick before commit");
            Tick();
            check(Draft().Binding("input100modifierKeyBinding").Key == "<Keyboard>/alt" &&
                Draft().Binding("input100modifierKeyBinding").Modifiers.Length == 0 && Idle(),
                "a right-side modifier is committed as its shared modifier key");

            Begin("bookmarkCheck"); keys(new[] { Key.F7, Key.F6 }); Tick(); keys(Array.Empty<Key>()); Tick();
            check(Draft().Binding("bookmarkCheck").Key == "<Keyboard>/f6",
                "simultaneous keyboard keys use keyboard control order rather than input array order");
            Begin("splineDrag"); mouse(new MouseState().WithButton(MouseButton.Right).WithButton(MouseButton.Left)); Tick();
            mouse(new MouseState()); Tick();
            check(Draft().Binding("splineDrag").Key == "<Mouse>/leftButton", "simultaneous mouse buttons prioritize left before right");
            Begin("bookmarkCheck"); keys(new[] { Key.F8 });
            // Join the keyboard callback's update instead of advancing a second frame through the mouse callback.
            InputState.Change(Mouse.current, new MouseState().WithButton(MouseButton.Left), InputUpdateType.Dynamic);
            Tick(); Release(); Tick();
            check(Draft().Binding("bookmarkCheck").Key == "<Keyboard>/f8", "a keyboard candidate precedes a mouse candidate pressed in the same update");

            Begin("bookmarkCheck"); before = Signature("bookmarkCheck"); keys(new[] { Key.F7 }); Tick();
            Call(panel, "BuildRows", false);
            check(Pending() && Signature("bookmarkCheck") == before, "rebuilding rows cancels a candidate but preserves held-key suppression");
            keys(Array.Empty<Key>()); Tick();
            check(Idle() && Signature("bookmarkCheck") == before, "release after row rebuild does not commit its discarded candidate");

            check(ReferenceEquals(savedCurrent, currentField.GetValue(null)) && Snapshot(savedCurrent) == currentJson &&
                InputSettings.LoadWarning == loadWarning, "capture, cancellation, hide, and shutdown leave the active input profile and warning unchanged");
            check(Snapshot(Draft()) != currentJson && Snapshot(savedDraft) == draftJson,
                "successful captures affect only the working draft, not the caller's original draft");
            check(ReferenceEquals(savedOptions, optionsField.GetValue(null)) && Snapshot(savedOptions) == optionsJson,
                "capture operations do not replace or mutate legacy Options");
        }
        finally
        {
            // Assertion failures also release both devices and restore the exact caller profile/draft objects.
            try { keys(Array.Empty<Key>()); }
            finally
            {
                try { mouse(new MouseState()); }
                finally
                {
                    if (Snapshot(savedCurrent) != currentJson) Restore(savedCurrent, currentCopy);
                    if (Snapshot(savedDraft) != draftJson) Restore(savedDraft, draftCopy);
                    currentField.SetValue(null, savedCurrent);
                    foreach (var entry in optionValues) entry.Key.SetValue(savedOptions, entry.Value);
                    optionsField.SetValue(null, savedOptions);
                    panel.CancelCapture(); panel.Open(false); Set(panel, "draft", savedDraft); Call(panel, "BuildRows", false);
                    content.anchoredPosition = scrollPosition; panel.Root.transform.localScale = panelScale;
                    status.text = statusText; status.color = statusColor; apply.Button.interactable = applyEnabled;
                    Set(panel, "armed", savedArmed); Set(panel, "nextStatusUpdate", nextStatusUpdate);
                    Set(panel, "observedInput", observedInput); Set(panel, "observedBindings", observedBindings);
                    moreSettings.SetActive(moreSettingsActive);
                    UI.KeyDisableCheck(); CameraInputBindings.RefreshEnabled();
                    keyDisableField.SetValue(null, keyDisable); UI.inputEndEdit = inputEndEdit; UI.inputSelect = inputSelect;
                }
            }
        }
        check(panel.IsOpen && ReferenceEquals(Get<InputSettings>(panel, "draft"), savedDraft) &&
            ReferenceEquals(currentField.GetValue(null), savedCurrent) && Released() && !CoreInputPolicy.Capturing,
            "capture suite restores its open panel, original draft/current, and released devices");
    }

    private static void Restore(InputSettings target, InputSettings source)
    {
        var copy = source.Copy(); target.Version = copy.Version; target.Bindings = copy.Bindings; target.CoreRules = copy.CoreRules;
    }

    private static bool Released() => (Keyboard.current == null || !Keyboard.current.anyKey.isPressed) &&
        (Mouse.current == null || !Mouse.current.leftButton.isPressed && !Mouse.current.rightButton.isPressed &&
            !Mouse.current.middleButton.isPressed && !Mouse.current.forwardButton.isPressed && !Mouse.current.backButton.isPressed);
}
