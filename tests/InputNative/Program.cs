using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.HarmonyPatches;
using ChroMapper_CameraMovement.Input;
using ChroMapper_CameraMovement.UserInterface;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;
using Object = UnityEngine.Object;

internal static class Program
{
    private static int checks;
    private static Keyboard keyboard;
    private static Mouse mouse;
    private static CMInput host;
    private static CMInputCallbackInstaller installer;
    private static Harmony harmony;
    private static string output;
    private static int changes, deletes, drafts, moves, selectedBookmark;
    internal static Font FontSource = null;
    private static readonly BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static void Check(bool ok, string description) { checks++; if (!ok) throw new Exception("FAIL: " + description); }
    private static void Set(object obj, string name, object value) => obj.GetType().GetField(name, flags).SetValue(obj, value);
    private static object Call(object obj, string method, params object[] values) => obj.GetType().GetMethod(method, flags).Invoke(obj, values);
    private static T Inactive<T>(string name) where T : UnityEngine.Component
    { var g = new GameObject(name, typeof(RectTransform)); g.SetActive(false); return g.AddComponent<T>(); }
    private static void Profile(InputSettings value) => typeof(InputSettings).GetField("current", flags).SetValue(null, value);
    private static bool ChangeSpy(int bookmarkNo) { changes++; selectedBookmark = bookmarkNo; return false; }
    private static bool DeleteSpy(int bookmarkNo) { deletes++; selectedBookmark = bookmarkNo; return false; }
    private static bool DraftSpy() { drafts++; return false; }
    private static bool MoveSpy() { moves++; return false; }
    private static void NormalScope(bool value) => typeof(UI).GetField("<keyDisable>k__BackingField", flags).SetValue(null, value);
    private static void Keys(params Key[] keys)
    {
        InputSystem.Update();
        InputState.Change(keyboard, new KeyboardState(keys), InputUpdateType.Dynamic);
    }
    private static void Tap(params Key[] keys)
    {
        // Real chords press modifiers before the button; InputSystem enforces this ordering.
        var modifiers = keys.Where(x => x == Key.LeftCtrl || x == Key.LeftShift || x == Key.LeftAlt).ToArray();
        if (modifiers.Length > 0) Keys(modifiers);
        Keys(keys); Keys();
    }
    private sealed class ForeignOwner { }
    private class GenericProbe<T>
    {
        internal int Performed, Canceled;
        public void Receive(InputAction.CallbackContext context) { if (context.performed) Performed++; if (context.canceled) Canceled++; }
    }
    private sealed class Probe : GenericProbe<int> { }
    private static Probe Listen(InputAction action, Type map)
    {
        var probe = new Probe();
        foreach (var name in new[] { "performed", "canceled" })
            typeof(CMInputCallbackInstaller).GetMethod("AddEventHandler", flags).Invoke(null,
                new object[] { typeof(InputAction).GetEvent(name), action, probe, typeof(Probe).GetMethod("Receive"), map });
        return probe;
    }
    public static int Main(string[] args)
    {
        output = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "camera-input-native");
        Directory.CreateDirectory(output);
        try
        {
            typeof(Options).GetField("instance", flags).SetValue(null, new Options { cameraMovementEnable = true });
            var nativeSettings = Settings.Instance;
            Profile(InputSettings.Defaults());
            InputSystem.settings.updateMode = UnityEngine.InputSystem.InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.settings.shortcutKeysConsumeInput = false;
            keyboard = InputSystem.AddDevice<Keyboard>("CameraMovementTestKeyboard");
            mouse = InputSystem.AddDevice<Mouse>("CameraMovementTestMouse");
            host = new CMInput(); CMInputCallbackInstaller.InputInstance = host; host.Enable();
            installer = Inactive<CMInputCallbackInstaller>("Native installer");
            typeof(CMInputCallbackInstaller).GetField("instance", flags).SetValue(null, installer);
            ShortcutDisplayChecks.Run(Check);
            Persistence(); InputSettingsPersistenceChecks.Run(Check, output); CoreInputRuntimeChecks.Run(Check, Keys, () => Call(installer, "Update"), () => Call(installer, "ClearAllEvents")); NativeCallbacks(); InputQueueChecks.Run(Check, () => Call(installer, "Update")); CoreInputBindingChecks.Run(Check); PluginBindings(); Panels();
            File.WriteAllText(Path.Combine(output, "result.txt"), "PASS input native checks=" + checks);
            Console.WriteLine("PASS input native checks=" + checks);
            return 0;
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(output, "result.txt"), e.ToString()); Console.WriteLine(e); return 1; }
        finally
        {
            BookmarkShortcuts.Dispose(); CoreInputPolicy.Capturing = false; Options.Instance.cameraMovementEnable = false;
            if (installer != null) Call(installer, "ClearAllEvents");
            harmony?.UnpatchSelf(); host?.Dispose();
            if (keyboard != null) InputSystem.RemoveDevice(keyboard); if (mouse != null) InputSystem.RemoveDevice(mouse);
        }
    }
    private static void Persistence()
    {
        var legacy = new Options { previewKeyBinding = "<Keyboard>/f8" };
        var settings = InputSettings.Load(Path.Combine(output, "missing.json"), legacy, out var warning);
        Check(settings.Binding("previewKeyBinding").Key == "<Keyboard>/f8" && warning == "", "legacy migration");
        Check(ShortcutCatalog.All.Length == 35, "catalog completeness");
        foreach (var d in ShortcutCatalog.All) Check(d.Default().Valid(d), "valid default " + d.Id);
        foreach (var id in new[] { "bookmarkChange", "bookmarkCheck", "bookmarkDelete", "bookmarkMove" })
            Check(!host.asset.actionMaps.SelectMany(x => x.bindings).Any(x => string.Equals(x.path, settings.Binding(id).Key, StringComparison.OrdinalIgnoreCase)), "default conflict " + id);
        Check(new ShortcutBinding { Key = "<Keyboard>/1" }.Valid(ShortcutCatalog.Find("bookmarkChange")), "digit control accepted");
        Check(!new ShortcutBinding { Key = "<Keyboard>/999" }.Valid(ShortcutCatalog.Find("bookmarkChange")), "invalid numeric enum path rejected");
        var invalid = InputSettings.Defaults();
        invalid.Bindings["input1upKeyBinding"].Modifiers = new[] { "<Keyboard>/shift" };
        Check(invalid.Validate() != null, "derived numeric binding cannot duplicate its base");
        invalid = InputSettings.Defaults(); invalid.Bindings["bookmarkCheck"] = invalid.Binding("bookmarkChange").Copy();
        Check(invalid.Validate() != null, "simultaneous commands cannot share exact binding");
        settings.Bindings["bookmarkChange"] = new ShortcutBinding { Key = "<Keyboard>/f9", Modifiers = new[] { "<Keyboard>/ctrl" } };
        settings.Bindings["previewKeyBinding"] = new ShortcutBinding();
        settings.CoreRules["Actions/Undo (Method 1)"] = new CoreInputRule { Normal = false, Camera = true };
        string path = Path.Combine(output, "input-profile.json");
        Check(settings.Save(path, out var error), "save profile: " + error);
        Check(settings.Save(path, out error) && File.Exists(path + ".bak"), "atomic replacement with backup");
        var loaded = InputSettings.Load(path, legacy, out warning);
        Check(loaded.Binding("previewKeyBinding").Key == "", "unassigned survives legacy fallback");
        Check(loaded.Binding("bookmarkChange").Signature == settings.Binding("bookmarkChange").Signature, "chord roundtrip");
        Check(!loaded.Rule("Actions", "Undo (Method 1)").Normal && loaded.Rule("Actions", "Undo (Method 1)").Camera, "rules roundtrip");
        File.WriteAllText(path, "{\"Version\":1,\"Bindings\":{\"bookmarkChange\":{\"Key\":\"bad\"},\"bookmarkCheck\":{\"Key\":\"<Keyboard>/f8\",\"Modifiers\":[]}}}");
        loaded = InputSettings.Load(path, legacy, out warning);
        Check(warning.Length > 0 && loaded.Binding("bookmarkChange").Key == "<Keyboard>/f9" && loaded.Binding("bookmarkCheck").Key == "<Keyboard>/f8", "bad entry does not lose good entry");
        Check(!settings.Save(output, out error), "save failure reported");
        Profile(InputSettings.Defaults());
    }
    private static void NativeCallbacks()
    {
        UI.ResetTransientStateForShutdown(true); NormalScope(true);
        var undo = host.asset.FindAction("Actions/Undo (Method 1)", true);
        using (var direct = new InputAction("test keyboard", InputActionType.Button, "<Keyboard>/f8"))
        {
            direct.Enable(); Keys(Key.F8);
            Check(keyboard.f8Key.isPressed && direct.phase == InputActionPhase.Performed, "validation keyboard delivers actual input actions");
            Keys();
        }
        var undoProbe = Listen(undo, typeof(CMInput.IActionsActions));
        harmony = new Harmony("camera.input.native.tests");
        harmony.CreateClassProcessor(typeof(CoreInputCallbackPatch)).Patch();
        harmony.CreateClassProcessor(typeof(CoreInputClearPatch)).Patch();
        CoreInputCallbackPatch.WrapExisting();
        var redo = host.asset.FindAction("Actions/Redo (Method 1)", true);
        var redoProbe = Listen(redo, typeof(CMInput.IActionsActions));
        var saveProbe = Listen(host.asset.FindAction("Saving/Save", true), typeof(CMInput.ISavingActions));
        var positionProbe = Listen(host.asset.FindAction("+Utils/Mouse Movement", true), typeof(CMInput.IUtilsActions));
        Check(CoreInputCallbackPatch.Failure == null && CoreInputCallbackPatch.WrappedCount >= 6, "native delegates wrapped");
        Tap(Key.LeftCtrl, Key.Z); Check(undoProbe.Performed == 0, "legacy undo blocked");
        InputState.Change(mouse, new MouseState { position = new Vector2(120, 100) }, InputUpdateType.Dynamic);
        Check(positionProbe.Performed == 0, "legacy shared mouse tracking default preserved");
        InputSettings.Current.CoreRules[CoreInputPolicy.Id(undo)] = new CoreInputRule { Normal = false };
        InputState.Change(mouse, new MouseState { position = new Vector2(240, 150) }, InputUpdateType.Dynamic);
        Check(positionProbe.Performed > 0, "allowing a native operation restores its shared position dependency");
        Tap(Key.LeftCtrl, Key.Z); Tap(Key.LeftCtrl, Key.Y); Tap(Key.LeftCtrl, Key.S);
        Check(undoProbe.Performed == 1 && redoProbe.Performed == 0 && saveProbe.Performed == 1,
            "individual action within same map: undo=" + undoProbe.Performed + ", redo=" + redoProbe.Performed + ", save=" + saveProbe.Performed);
        Keys(Key.LeftCtrl, Key.Z); int canceled = undoProbe.Canceled;
        InputSettings.Current.CoreRules[CoreInputPolicy.Id(undo)].Normal = true;
        Keys(); Check(undoProbe.Canceled > canceled, "canceled delivered after restriction changes");
        InputSettings.Current.CoreRules[CoreInputPolicy.Id(undo)].Normal = false;
        CMInputCallbackInstaller.DisableActionMaps(typeof(ForeignOwner), new[] { typeof(CMInput.IActionsActions) }); Call(installer, "Update");
        int before = undoProbe.Performed; NormalScope(false); Tap(Key.LeftCtrl, Key.Z);
        Check(undoProbe.Performed == before && CMInputCallbackInstaller.IsActionMapDisabled(typeof(CMInput.IActionsActions)), "foreign owner remains blocked");
        CMInputCallbackInstaller.ClearDisabledActionMaps(typeof(ForeignOwner), new[] { typeof(CMInput.IActionsActions) }); Call(installer, "Update");
        Tap(Key.LeftCtrl, Key.Z); Check(undoProbe.Performed == before + 1, "native delegate reenabled after foreign owner releases");
        CoreInputPolicy.Capturing = true; Tap(Key.LeftCtrl, Key.S); Check(saveProbe.Performed == 1, "rebind captures even save"); CoreInputPolicy.Capturing = false;
        NormalScope(true);
        var playback = host.asset.FindAction("Playback/Toggle Playing", true);
        var playProbe = Listen(playback, typeof(CMInput.IPlaybackActions));
        Tap(Key.Space); Check(playProbe.Performed == 1, "playback allowed normally");
        var camera = Inactive<DefaultCameraController>("Camera"); CameraMovementController.defaultCamera = camera; camera.canDefaultCamera = true;
        Tap(Key.Space); Check(playProbe.Performed == 1, "camera only playback suppression");
        InputSettings.Current.CoreRules[CoreInputPolicy.Id(playback)] = new CoreInputRule { Camera = false };
        Tap(Key.Space); Check(playProbe.Performed == 2, "camera rule independently configurable");
        camera.canDefaultCamera = false; CameraMovementController.defaultCamera = null;
        typeof(UI).GetField("textInputLockActive", flags).SetValue(null, true);
        Tap(Key.LeftCtrl, Key.Z); Check(undoProbe.Performed == before + 1, "text focus blocks newly allowed shortcut");
        typeof(UI).GetField("textInputLockActive", flags).SetValue(null, false);
        Call(installer, "ClearAllEvents"); Check(CoreInputCallbackPatch.WrappedCount == 0, "callbacks released on scene cleanup");
        Profile(InputSettings.Defaults()); NormalScope(false);
    }
    private static void PluginBindings()
    {
        var a = new InputAction("plain", InputActionType.Button); var b = new InputAction("modified", InputActionType.Button);
        InputSettings.Current.Bindings["bookmarkCheck"] = new ShortcutBinding { Key = "<Keyboard>/f9", Modifiers = new[] { "<Keyboard>/ctrl" } };
        CameraInputBindings.Single(a, "bookmarkChange"); CameraInputBindings.Single(b, "bookmarkCheck");
        int plain = 0, modified = 0;
        a.performed += context => { if (CameraInputBindings.ShouldDispatch(context)) plain++; };
        b.performed += context => { if (CameraInputBindings.ShouldDispatch(context)) modified++; };
        a.Enable(); b.Enable(); Tap(Key.LeftCtrl, Key.F9);
        Check(plain == 0 && modified == 1, "exact modifier prevents double action");
        Keys(Key.F9); InputSystem.Update(); InputSystem.Update(); Keys();
        Check(plain == 1 && modified == 1, "hold invokes once");
        InputSettings.Current.Bindings["bookmarkChange"] = new ShortcutBinding { Key = "<Keyboard>/f10" }; CameraInputBindings.Reapply();
        Tap(Key.F9); Check(plain == 1, "old binding removed live"); Tap(Key.F10); Check(plain == 2, "new binding effective live");
        InputSettings.Current.Bindings["bookmarkChange"] = new ShortcutBinding(); CameraInputBindings.Reapply();
        Tap(Key.F10); Check(plain == 2, "clear removes shortcut");
        var axis = new InputAction("sub camera axis");
        CameraInputBindings.Axis(axis, "2DVector", "up", "subRectUp", "down", "subRectDown", "left", "subRectLeft", "right", "subRectRight"); axis.Enable();
        foreach (var id in new[] { "subRectUp", "subRectDown", "subRectLeft", "subRectRight" }) InputSettings.Current.Bindings[id] = new ShortcutBinding();
        CameraInputBindings.Reapply();
        Check(axis.bindings.Count == 0 && axis.ReadValue<Vector2>() == Vector2.zero, "clearing every axis part leaves no invalid composite");
        CameraInputBindings.Forget(axis); axis.Dispose();
        InputSettings.Current.Bindings["bookmarkChange"] = new ShortcutBinding { Key = "<Keyboard>/ctrl" };
        CameraInputBindings.Reapply(); Tap(Key.LeftCtrl); Check(plain == 3, "standalone modifier can be assigned as a command key");
        CameraInputBindings.Forget(a); CameraInputBindings.Forget(b); a.Dispose(); b.Dispose(); Profile(InputSettings.Defaults());
    }
    private static TMP_FontAsset FontAsset()
    {
        var font = FontSource ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        return TMP_FontAsset.CreateFontAsset(font);
    }
    private static void Stretch(Transform transform)
    {
        var rect = (RectTransform)transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(5, 0); rect.offsetMax = new Vector2(-5, 0);
    }
    private static void Panels()
    {
        var tmp = ScriptableObject.CreateInstance<TMP_Settings>(); typeof(TMP_Settings).GetField("s_Instance", flags).SetValue(null, tmp);
        var font = FontAsset(); Check(font != null && font.material != null, "UI font");
        Set(tmp, "m_defaultFontAsset", font);
        Set(tmp, "m_leadingCharacters", new TextAsset(""));
        Set(tmp, "m_followingCharacters", new TextAsset(""));
        int errors = 0;
        Application.LogCallback onLog = (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; Console.WriteLine(message + "\n" + stack); } };
        Application.logMessageReceived += onLog;
        var persistent = Inactive<PersistentUI>("Persistent");
        typeof(PersistentUI).GetField("<Instance>k__BackingField", flags).SetValue(null, persistent);
        persistent.Sprites = Inactive<Sprites>("Sprites");
        var button = Inactive<UIButton>("Button"); button.Transform = (RectTransform)button.transform; button.Button = button.gameObject.AddComponent<Button>();
        button.Text = Inactive<TextMeshProUGUI>("Text"); button.Text.transform.SetParent(button.transform, false); button.Text.font = font; button.Text.gameObject.SetActive(true);
        Stretch(button.Text.transform); button.Text.alignment = TextAlignmentOptions.Center;
        button.Image = Inactive<Image>("Icon"); button.Image.transform.SetParent(button.transform, false); button.gameObject.AddComponent<Image>().color = new Color(.3f,.3f,.3f); button.gameObject.SetActive(true); persistent.ButtonPrefab = button;
        button.gameObject.AddComponent<Tooltip>().TooltipOverride = "Inherited popup";
        button.Text.gameObject.AddComponent<Tooltip>().TooltipOverride = "Inherited text popup";
        var field = Inactive<UITextInput>("Input"); field.Transform = (RectTransform)field.transform; field.gameObject.AddComponent<Image>(); field.InputField = field.gameObject.AddComponent<TMP_InputField>();
        var text = Inactive<TextMeshProUGUI>("Input text"); text.transform.SetParent(field.transform, false); text.font = font; text.gameObject.SetActive(true);
        field.InputField.textComponent = text; field.InputField.textViewport = (RectTransform)text.transform; field.gameObject.SetActive(true); persistent.TextInputPrefab = field;
        Stretch(text.transform); field.GetComponent<Image>().color = new Color(.15f,.15f,.15f);
        var dropdown = Inactive<UIDropdown>("Dropdown"); dropdown.Transform = (RectTransform)dropdown.transform; dropdown.gameObject.AddComponent<Image>(); dropdown.Dropdown = dropdown.gameObject.AddComponent<TMP_Dropdown>();
        var caption = Inactive<TextMeshProUGUI>("Caption"); caption.transform.SetParent(dropdown.transform, false); caption.font = font; caption.gameObject.SetActive(true); dropdown.Dropdown.captionText = caption; dropdown.gameObject.SetActive(true); persistent.DropdownPrefab = dropdown;
        Stretch(caption.transform); caption.fontSize = 12; caption.alignment = TextAlignmentOptions.MidlineLeft;
        dropdown.GetComponent<Image>().color = new Color(.3f,.3f,.3f);
        var dialog = Inactive<CM_DialogBox>("Dialog"); var group = dialog.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0; Set(dialog, "group", group); Set(persistent, "dialogBox", dialog);
        var inputBox = Inactive<CM_InputBox>("Input box"); group = inputBox.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0; Set(inputBox, "group", group); Set(persistent, "inputBox", inputBox);
        new GameObject("Strobe Generator", typeof(RectTransform), typeof(Image), typeof(Toggle));
        var canvas = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        ((RectTransform)canvas.transform).sizeDelta = new Vector2(1280, 900);
        UI.ResetTransientStateForShutdown(true);
        UI._settingMenuUI._cameraMovementSettingMenu = new GameObject("More Settings"); UI._settingMenuUI._cameraMovementSettingMenu.SetActive(false);
        UI._bookmarkMenuUI._cameraMovementBookmarkMenu = new GameObject("Bookmarks"); UI._bookmarkMenuUI._cameraMovementBookmarkMenu.SetActive(false);
        UI._cameraControlMenuUI._cameraControlMenu = new GameObject("Camera controls"); UI._cameraControlMenuUI._cameraControlMenu.SetActive(false);
        UI._multiDisplayUI._cameraMovementMultiDisplay = new GameObject("Multi"); UI._multiDisplayUI._cameraMovementMultiDisplay.SetActive(false);
        UI._movementPlayerUI._movementPlayerMenu = new GameObject("Player"); UI._movementPlayerUI._movementPlayerMenu.SetActive(false);
        ChroMapper_CameraMovement.Plugin.movement = null;
        var moreSettings = UI._settingMenuUI._cameraMovementSettingMenu;
        var toolbar = UI._bookmarkMenuUI._cameraMovementBookmarkMenu;
        moreSettings.transform.SetParent(canvas.transform, false); toolbar.transform.SetParent(canvas.transform, false);
        var panel = new InputSettingsMenu(); UI._inputSettingsMenu = panel; panel.Create(canvas.GetComponent<CanvasGroup>());
        toolbar.SetActive(true); toolbar.transform.SetAsLastSibling(); panel.Open(false);
        Check(panel.Root.transform.GetSiblingIndex() == canvas.transform.childCount - 1, "keybind settings opens above a raised bookmark toolbar");
        toolbar.SetActive(false);
        Check(panel.IsOpen && panel.Root.GetComponentsInChildren<UIButton>().Count(x => x.name.StartsWith("Binding ")) == 35, "35 editable shortcut rows");
        InputCaptureChecks.Run(Check, panel, Keys, state => {
            InputSystem.Update(); InputState.Change(mouse, state, InputUpdateType.Dynamic);
        });
        Call(panel, "StartCapture", "bookmarkCheck"); Call(panel, "CaptureTick"); Keys(Key.F8); Call(panel, "CaptureTick"); Keys(); Call(panel, "CaptureTick");
        var draft = (InputSettings)panel.GetType().GetField("draft", flags).GetValue(panel);
        Check(draft.Binding("bookmarkCheck").Key.Equals("<Keyboard>/f8", StringComparison.OrdinalIgnoreCase) && !CoreInputPolicy.Capturing, "UI capture commits on release");
        Check(InputSettings.Current.Binding("bookmarkCheck").Key == "<Keyboard>/f10", "draft has not changed live settings");
        Call(panel, "StartCapture", "bookmarkChange"); Call(panel, "CaptureTick"); Keys(Key.Escape); Call(panel, "CaptureTick"); Keys(); Call(panel, "CaptureTick");
        Check(!CoreInputPolicy.Capturing && draft.Binding("bookmarkChange").Key == "<Keyboard>/f9", "UI escape cancels and unlocks");
        Call(panel, "StartCapture", "bookmarkCheck"); Call(panel, "CaptureTick");
        Keys(Key.LeftCtrl); Call(panel, "CaptureTick"); Keys(Key.LeftCtrl, Key.LeftShift, Key.F8); Call(panel, "CaptureTick");
        Keys(); Call(panel, "CaptureTick");
        Check(draft.Binding("bookmarkCheck").Modifiers.Length == 2, "UI captures a two-modifier chord");
        Call(panel, "StartCapture", "bookmarkCheck"); Call(panel, "CaptureTick");
        Keys(Key.LeftCtrl); Call(panel, "CaptureTick"); Keys(Key.LeftCtrl, Key.LeftShift); Call(panel, "CaptureTick");
        Keys(); Call(panel, "CaptureTick"); Call(panel, "CaptureTick");
        Check(draft.Binding("bookmarkCheck").Key == "<Keyboard>/shift" && draft.Binding("bookmarkCheck").Modifiers.SequenceEqual(new[] { "<Keyboard>/ctrl" }), "modifier-only chord retains its companion modifier");
        Call(panel, "StartCapture", "splineDrag"); Call(panel, "CaptureTick");
        InputSystem.Update(); InputState.Change(mouse, new MouseState().WithButton(MouseButton.Right), InputUpdateType.Dynamic); Call(panel, "CaptureTick");
        InputSystem.Update(); InputState.Change(mouse, new MouseState(), InputUpdateType.Dynamic); Call(panel, "CaptureTick");
        Check(draft.Binding("splineDrag").Key == "<Mouse>/rightButton", "UI captures mouse button");
        InputSettingsRowChecks.Run(Check, panel);
        toolbar.SetActive(true); toolbar.transform.SetAsLastSibling();
        panel.Close(); Check(!panel.IsOpen, "cancel closes panel");
        Check(moreSettings.activeSelf && moreSettings.transform.GetSiblingIndex() == canvas.transform.childCount - 1, "returning from keybinds brings More Settings above the toolbar");
        toolbar.transform.SetAsLastSibling();
        panel.Open(true); Check(panel.Root.GetComponentsInChildren<Toggle>().Length > 250, "native per-action rule rows");
        Check(panel.Root.transform.GetSiblingIndex() == canvas.transform.childCount - 1 && !moreSettings.activeSelf, "Mapping Disable settings opens above a raised toolbar");
        toolbar.SetActive(false);
        Check(panel.Root.GetComponentsInChildren<Toggle>().All(t => t.graphic.gameObject.activeSelf == t.isOn), "checkbox marks visibly match initial rule values");
        var toggles = panel.Root.GetComponentsInChildren<Toggle>(); toggles.First(x => x.interactable && !ReferenceEquals(x, panel.GetType().GetField("internalToggle", flags).GetValue(panel))).isOn ^= true;
        Check(InputSettings.Current.CoreRules.Count == 0, "core toggles edit a draft");
        Canvas.ForceUpdateCanvases();
        RenderPanel(panel, canvas, "mapping-panel.png");
        ExpandRow(panel, canvas, "mapping-details.png");
        panel.Close();
        Check(moreSettings.activeSelf && moreSettings.transform.GetSiblingIndex() == canvas.transform.childCount - 1, "returning from Mapping Disable brings More Settings to the front");
        toolbar.SetActive(true); toolbar.transform.SetAsLastSibling(); panel.Open(false);
        Check(panel.Root.transform.GetSiblingIndex() == canvas.transform.childCount - 1, "reopening keybinds restores the front position");
        toolbar.SetActive(false); Canvas.ForceUpdateCanvases(); RenderPanel(panel, canvas, "keybind-panel.png");
        ExpandRow(panel, canvas, "keybind-details.png");
        panel.Shutdown(); Check(!CoreInputPolicy.Capturing && !panel.IsOpen, "shutdown releases capture and panel");
        UI._inputSettingsMenu = null;
        InputSettingsApplyChecks.Run(Check, output, Tap);
        BookmarkDispatch(); TextInputInteractionChecks.Run(Check, canvas.transform, Keys);
        CameraModeLifecycleChecks.Run(Check, Keys);
        CameraControlValueChecks.Run(Check);
        SplineOutputChecks.Run(Check);
        SplineLifecycleObservations.Run(Check); ControllerUpdateChecks.Run(Check); MovementPlayerUiChecks.Run(Check, canvas.GetComponent<CanvasGroup>()); MultiDisplayUiChecks.Run(Check, canvas.GetComponent<CanvasGroup>()); PackageExportUiChecks.Run(Check, canvas.GetComponent<CanvasGroup>(), output);
        Application.logMessageReceived -= onLog; Check(errors == 0, "UI logs no errors: " + errors);
    }
    private static void ExpandRow(InputSettingsMenu panel, GameObject canvas, string screenshot)
    {
        var list = panel.Root.GetComponentInChildren<ScrollRect>();
        var row = list.content.Cast<Transform>().First(t => t.gameObject.activeSelf);
        string name = row.name;
        row.GetComponent<Button>().onClick.Invoke();
        row = list.content.Cast<Transform>().First(t => t.gameObject.activeSelf && t.name == name);
        var details = row.Find("Details").GetComponent<TextMeshProUGUI>();
        Canvas.ForceUpdateCanvases();
        Check(details.text.Length > 0 && ((RectTransform)row).rect.height > 60 && !details.isTextOverflowing,
            "row details expand inside the panel");
        var rows = list.content.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => (RectTransform)t).ToArray();
        Check(rows.Zip(rows.Skip(1), (a, b) => -a.anchoredPosition.y + a.rect.height <= -b.anchoredPosition.y).All(x => x),
            "expanded rows do not overlap");
        Check(!panel.Root.GetComponentsInChildren<Tooltip>(true).Any(t => t.enabled), "input panels have no hover popups");
        RenderPanel(panel, canvas, screenshot);
        list.content.anchoredPosition = new Vector2(0, 35);
        row.GetComponent<Button>().onClick.Invoke();
        row = list.content.Cast<Transform>().First(t => t.gameObject.activeSelf && t.name == name);
        Check(row.Find("Details") == null && ((RectTransform)row).rect.height == 60 && Math.Abs(list.content.anchoredPosition.y - 35) < .1f,
            "closing details keeps the scroll position");
    }
    private static void BookmarkDispatch()
    {
        // Spy only on operation boundaries: keyboard dispatch must reach the same operations as buttons.
        harmony.Patch(AccessTools.Method(typeof(BookmarkController), "BookmarkChange"), prefix: new HarmonyMethod(typeof(Program), nameof(ChangeSpy)));
        harmony.Patch(AccessTools.Method(typeof(BookmarkController), "BookmarkDelete"), prefix: new HarmonyMethod(typeof(Program), nameof(DeleteSpy)));
        harmony.Patch(AccessTools.Method(typeof(BookmarkMenuUI), "OpenCommandEditor"), prefix: new HarmonyMethod(typeof(Program), nameof(DraftSpy)));
        harmony.Patch(AccessTools.Method(typeof(BookmarkMenuUI), "OpenMove"), prefix: new HarmonyMethod(typeof(Program), nameof(MoveSpy)));
        var menu = UI._bookmarkMenuUI;
        var movement = Inactive<CameraMovementController>("Bookmark runtime");
        menu.movementController = movement;
        movement._bookmarkController = new BookmarkController();
        menu.currentBookmarkNo = 2; menu._cameraMovementBookmarkMenu.SetActive(true);
        BookmarkShortcuts.Initialize();
        Tap(Key.F9); Check(changes == 1 && selectedBookmark == 2, "F9 targets selected bookmark Change");
        Keys(Key.F10); InputSystem.Update(); InputSystem.Update(); Keys(); Check(drafts == 1, "F10 opens draft Check once while held");
        Tap(Key.F12); Check(deletes == 1 && selectedBookmark == 2, "F12 enters existing deletion confirmation operation");
        Tap(Key.Insert); Tap(Key.Insert); Check(moves == 2, "Insert reaches Move and cancel operation");
        menu.currentBookmarkNo = 0; Tap(Key.F9); Tap(Key.F12); Check(changes == 1 && deletes == 1, "no selected bookmark is harmless");
        menu._cameraMovementBookmarkMenu.SetActive(false); Tap(Key.F10); Check(drafts == 1, "hidden bookmark panel blocks shortcuts");
        menu._cameraMovementBookmarkMenu.SetActive(true);
        CoreInputPolicy.Capturing = true; Tap(Key.F10); Check(drafts == 1, "capturing blocks bookmark shortcuts"); CoreInputPolicy.Capturing = false;
        var events = new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
        menu.bookmarkMenuInputText = Object.Instantiate(PersistentUI.Instance.TextInputPrefab, menu._cameraMovementBookmarkMenu.transform);
        events.SetSelectedGameObject(menu.bookmarkMenuInputText.gameObject); typeof(UI).GetField("textInputLockActive", flags).SetValue(null, true);
        Check(BookmarkShortcuts.CanExecute("bookmarkCheck"), "default bookmark function key allowed in bookmark text field");
        InputSettings.Current.Bindings["bookmarkCheck"] = new ShortcutBinding { Key = "<Keyboard>/a" };
        Check(!BookmarkShortcuts.CanExecute("bookmarkCheck"), "printable rebind defers to text entry");
        events.SetSelectedGameObject(PersistentUI.Instance.TextInputPrefab.gameObject);
        Check(!BookmarkShortcuts.CanExecute("bookmarkChange"), "another input field blocks bookmark shortcuts");
        typeof(UI).GetField("textInputLockActive", flags).SetValue(null, false); events.SetSelectedGameObject(null);
        BookmarkShortcuts.Dispose(); menu.movementController = null; menu._cameraMovementBookmarkMenu.SetActive(false);
        Profile(InputSettings.Defaults());
    }
    private static void RenderPanel(InputSettingsMenu panel, GameObject canvasObject, string name)
    {
        var cameraObject = new GameObject("UI camera"); var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .08f, .08f); camera.orthographic = true;
        var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
        var texture = new RenderTexture(1000, 780, 24); camera.targetTexture = texture; Canvas.ForceUpdateCanvases(); camera.Render();
        var old = RenderTexture.active; RenderTexture.active = texture; var image = new Texture2D(1000, 780, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1000, 780), 0, 0); image.Apply(); File.WriteAllBytes(Path.Combine(output, name), image.EncodeToPNG());
        RenderTexture.active = old; camera.targetTexture = null; Object.DestroyImmediate(image); Object.DestroyImmediate(texture); Object.DestroyImmediate(cameraObject);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
    }
}
