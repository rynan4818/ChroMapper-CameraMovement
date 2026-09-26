using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;
using System;
using System.Collections.Generic;
using System.Linq;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.HarmonyPatches;
using ChroMapper_CameraMovement.Input;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace ChroMapper_CameraMovement.UserInterface
{
    internal sealed class InputSettingsMenu
    {
        internal GameObject Root { get; private set; }
        internal bool IsOpen => Root != null && Root.activeInHierarchy;
        private RectTransform content;
        private CanvasGroup canvas;
        private ScrollRect scroll;
        private UITextInput search;
        private UIDropdown category, bulkScope;
        private TextMeshProUGUI title, help, message, normalHeader, cameraHeader, internalLabel;
        private UIButton apply, allow, block;
        private Toggle internalToggle;
        private InputSettings draft;
        private bool coreMode, building, showInternal, armed, releasePending;
        private string categoryName = "All", captureId;
        private ShortcutBinding captured;
        private ShortcutBinding modifierCandidate;
        private float nextStatusUpdate;
        private readonly List<Action> updateStatuses = new List<Action>();
        private readonly List<string> categories = new List<string>();
        private readonly HashSet<string> expandedRows = new HashSet<string>();
        private CMInput observedInput;
        private string observedBindings;

        internal void Create(CanvasGroup parent)
        {
            canvas = parent;
            Root = UI.SetMenu(new GameObject("CameraMovement Input Settings"), parent, () => { }, 680, 530, 0, 0, .5f, .5f, .5f, .5f);
            title = Label(Root.transform, "Title", "", 340, -20, 640, 28, 17);
            search = UI.AddTextInput(Root.transform, "Search shortcuts", "", TextAlignmentOptions.Left, 12, _ => { if (!building) BuildRows(); });
            if (search.InputField.placeholder is TMP_Text placeholder) placeholder.text = "Search...";
            UI.MoveTransform(search.transform, 250, 28, 0, 1, 142, -55);
            category = UI.AddDropdown(Root.transform, new List<string> { "All" }, 0, index => {
                if (building || index >= categories.Count) return;
                categoryName = categories[index]; BuildRows();
            });
            UI.MoveTransform(category.transform, 260, 28, 0, 1, 408, -55);
            internalToggle = Check(Root.transform, 570, -55, false, value => { showInternal = value; BuildRows(); });
            internalLabel = Label(Root.transform, "Internal label", "Internal", 619, -55, 76, 24, 11);
            help = Label(Root.transform, "Help", "", 340, -91, 646, 38, 11);
            help.enableWordWrapping = true;
            normalHeader = Label(Root.transform, "Normal header", "Normal", 512, -122, 76, 22, 11);
            cameraHeader = Label(Root.transform, "Camera header", "Camera active", 604, -122, 98, 22, 11);
            var viewport = new GameObject("Input list viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewport.transform.SetParent(Root.transform, false);
            UI.MoveTransform(viewport.transform, 646, 292, 0, 1, 340, -283);
            viewport.GetComponent<Image>().color = new Color(.15f, .15f, .15f, 1);
            content = new GameObject("Input rows", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(viewport.transform, false);
            content.anchorMin = content.anchorMax = new Vector2(0, 1); content.pivot = new Vector2(0, 1);
            scroll = viewport.AddComponent<ScrollRect>(); scroll.viewport = (RectTransform)viewport.transform;
            scroll.content = content; scroll.horizontal = false; scroll.vertical = true; scroll.scrollSensitivity = 24;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var track = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            track.transform.SetParent(viewport.transform, false);
            UI.MoveTransform(track.transform, 9, 292, 1, 1, -5, -146);
            track.GetComponent<Image>().color = new Color(.1f, .1f, .1f, 1);
            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image)); handle.transform.SetParent(track.transform, false);
            var handleRect = (RectTransform)handle.transform; handleRect.anchorMin = Vector2.zero; handleRect.anchorMax = Vector2.one; handleRect.offsetMin = handleRect.offsetMax = Vector2.zero;
            handle.GetComponent<Image>().color = new Color(.6f, .6f, .6f, 1);
            var scrollbar = track.GetComponent<Scrollbar>(); scrollbar.handleRect = handleRect; scrollbar.targetGraphic = handle.GetComponent<Image>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop; scroll.verticalScrollbar = scrollbar;
            message = Label(Root.transform, "Status", "", 340, -456, 646, 42, 11); message.enableWordWrapping = true;
            apply = Button(Root.transform, "Apply", 442, -502, 75, Apply);
            Button(Root.transform, "Cancel", 527, -502, 75, Close);
            Button(Root.transform, "Reset All", 614, -502, 83, ResetAll);
            allow = Button(Root.transform, "Allow group", 69, -502, 100, () => Bulk(false));
            block = Button(Root.transform, "Block group", 179, -502, 100, () => Bulk(true));
            bulkScope = UI.AddDropdown(Root.transform, new List<string> { "Normal", "Camera active" }, 0, _ => { });
            UI.MoveTransform(bulkScope.transform, 148, 28, 0, 1, 313, -502);
            var lifetime = Root.AddComponent<InputSettingsLifetime>(); lifetime.Closed = OnHidden;
            UI.RemoveTooltips(Root);
            Root.SetActive(false);
        }
        internal void Open(bool core)
        {
            if (Root == null) return;
            CancelCapture(); coreMode = core; building = true;
            draft = InputSettings.Current.Copy(); categoryName = "All"; expandedRows.Clear();
            title.text = core ? "Mapping Disable Settings" : "CameraMovement Keybinds";
            help.text = core ? "Checked = block. Normal also applies while using the camera.\nKeys and mouse only. Menu buttons and auto-save still work. Click a row for details." :
                "Click a key to change it. Release keys to set. Esc = cancel.\nClear = no key. Reset = default. Click a row for details. Mouse axes stay fixed.";
            search.InputField.SetTextWithoutNotify("");
            internalToggle.gameObject.SetActive(core); internalLabel.gameObject.SetActive(core);
            normalHeader.gameObject.SetActive(core); cameraHeader.gameObject.SetActive(core);
            allow.gameObject.SetActive(core); block.gameObject.SetActive(core); bulkScope.gameObject.SetActive(core);
            categories.Clear(); categories.Add("All");
            categories.AddRange(core ? CoreInputPolicy.Actions().Select(x => x.actionMap.name).Distinct() : ShortcutCatalog.All.Select(x => x.Category).Distinct());
            category.SetOptions(categories); category.Dropdown.SetValueWithoutNotify(0);
            UI.HideMenu(UI._settingMenuUI._cameraMovementSettingMenu, false);
            Root.SetActive(true); building = false;
            observedInput = CMInputCallbackInstaller.InputInstance; observedBindings = BindingFingerprint();
            CoreInputCallbackPatch.WrapExisting();
            BuildRows(); SetMessage(string.IsNullOrEmpty(InputSettings.LoadWarning) ? "Click Apply to save." : InputSettings.LoadWarning);
            if (core && CoreInputCallbackPatch.Failure != null) SetMessage(CoreInputCallbackPatch.Failure, true);
            UI.KeyDisableCheck(); CameraInputBindings.RefreshEnabled();
        }
        internal void Close()
        {
            if (Root == null) return;
            CancelCapture(); draft = null; UI.HideMenu(Root, false);
            if (Options.Instance.cameraMovementEnable) UI._settingMenuUI._cameraMovementSettingMenu.SetActive(true);
            UI.KeyDisableCheck(); CameraInputBindings.RefreshEnabled();
        }
        private void OnHidden() { CancelCapture(); draft = null; CameraInputBindings.RefreshEnabled(); }
        internal void Shutdown()
        { CancelCapture(); draft = null; releasePending = false; CoreInputPolicy.Capturing = false; if (Root != null) Root.SetActive(false); }
        private void BuildRows(bool keepScroll = false)
        {
            if (draft == null || building) return;
            float offset = keepScroll ? content.anchoredPosition.y : 0;
            CancelCapture(); UI.ClearCurrentInputSelection(content.gameObject);
            foreach (Transform child in content) { child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
            updateStatuses.Clear(); int index = 0; float height = 0; var query = search.InputField.text.Trim();
            bool Matches(string group, string text) => (categoryName == "All" || categoryName == group) &&
                (query.Length == 0 || (group + " " + text).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            if (coreMode)
            {
                foreach (var action in CoreInputPolicy.Actions())
                {
                    if ((!showInternal && !CoreInputPolicy.Editable(action)) || !Matches(action.actionMap.name, action.name)) continue;
                    height += CoreRow(action, index++, height) + 2;
                }
            }
            else foreach (var definition in ShortcutCatalog.All)
                if (Matches(definition.Category, definition.Name + " " + draft.Binding(definition.Id).Display)) height += ShortcutRow(definition, index++, height) + 2;
            content.sizeDelta = new Vector2(635, Math.Max(292, height));
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, Mathf.Max(0, height - 292)));
            scroll.StopMovement(); apply.Button.interactable = !coreMode || CoreInputCallbackPatch.Failure == null;
            foreach (var update in updateStatuses) update();
        }
        private Transform Row(string id, int index, float top)
        {
            var row = new GameObject("Input row " + id, typeof(RectTransform), typeof(Image), typeof(Button)); row.transform.SetParent(content, false);
            UI.MoveTransform(row.transform, 634, 60, 0, 1, 0, -top, 0, 1);
            row.GetComponent<Image>().color = index % 2 == 0 ? new Color(.21f, .21f, .21f) : new Color(.25f, .25f, .25f);
            var click = row.GetComponent<Button>(); click.targetGraphic = row.GetComponent<Image>();
            click.navigation = new Navigation { mode = Navigation.Mode.None };
            click.onClick.AddListener(() => {
                if (!expandedRows.Add(id)) expandedRows.Remove(id);
                BuildRows(true);
            });
            return row.transform;
        }
        private float ShortcutRow(ShortcutDefinition definition, int index, float top)
        {
            string id = "shortcut:" + definition.Id; bool expanded = expandedRows.Contains(id);
            var row = Row(id, index, top); var binding = draft.Binding(definition.Id);
            string name = definition.Category + " / " + definition.Name;
            Label(row, definition.Id, (expanded ? "- " : "+ ") + name, 156, -16, 298, 24, 12);
            var key = Button(row, binding.Display, 397, -17, 168, () => StartCapture(definition.Id));
            key.name = "Binding " + definition.Id;
            Button(row, "Clear", 518, -17, 60, () => { draft.Bindings[definition.Id] = new ShortcutBinding(); BuildRows(); });
            Button(row, "Reset", 587, -17, 62, () => { draft.Bindings[definition.Id] = definition.Default(); BuildRows(); });
            string conflicts = CoreInputPolicy.Conflict(binding, draft, definition);
            var description = Label(row, "Description", conflicts.Length == 0 ? definition.Scope : "Also used: " + conflicts, 314, -43, 610, 21, 10);
            description.color = conflicts.Length == 0 ? new Color(.75f, .75f, .75f) : new Color(1, .76f, .33f);
            if (!expanded) return 60;
            return Details(row, BuildShortcutDetails(definition, binding, draft, conflicts));
        }

        private static string BuildShortcutDetails(ShortcutDefinition definition, ShortcutBinding binding, InputSettings draft, string conflicts)
        {
            string name = definition.Category + " / " + definition.Name;
            string limit = definition.ModifierOnly ? "Choose Ctrl, Shift or Alt." : definition.SingleControl ? "Single key only." :
                definition.Category == "Text Input" ? "Add up to one: Ctrl, Shift, Alt." : "Add up to two: Ctrl, Shift, Alt.";
            string details = name + "\nKey: " + binding.Display + "\n" + definition.Scope + ". " + limit;
            if (definition.Id == "input100modifierKeyBinding") details +=
                "\n100 steps: " + binding.Display + " + (" + draft.Binding("input1upKeyBinding").Display + " / " + draft.Binding("input1downKeyBinding").Display + ")" +
                "\n1000 steps: " + binding.Display + " + (" + draft.Binding("input10upKeyBinding").Display + " / " + draft.Binding("input10downKeyBinding").Display + ")";
            if (conflicts.Length != 0) details += "\nAlso used:\n" + conflicts.Replace("; ", "\n");
            return details;
        }
        private float CoreRow(InputAction action, int index, float top)
        {
            string id = CoreInputPolicy.Id(action), rowId = "core:" + id;
            bool expanded = expandedRows.Contains(rowId);
            var row = Row(rowId, index, top);
            var rule = CoreInputPolicy.EffectiveRule(draft, action).Copy(); bool editable = CoreInputPolicy.Editable(action);
            string name = action.actionMap.name + " / " + action.name.TrimStart('+', '=');
            Label(row, "Name", (expanded ? "- " : "+ ") + name, 223, -15, 426, 24, 12);
            var normal = Check(row, 495, -16, rule.Normal, value => { rule.Normal = value; draft.CoreRules[id] = rule; });
            var camera = Check(row, 587, -16, rule.Camera, value => { rule.Camera = value; draft.CoreRules[id] = rule; });
            normal.interactable = camera.interactable = editable;
            var keys = Label(row, "Keys", string.Join(" / ", CoreInputPolicy.Bindings(action).Select(x => x.Display)), 201, -43, 382, 23, 10);
            var state = Label(row, "Current state", "", 512, -43, 222, 23, 10);
            updateStatuses.Add(() => {
                state.text = (editable ? "" : "Internal: ") + CoreInputPolicy.Status(action);
                state.color = CoreInputPolicy.Blocked(action) ? new Color(1, .76f, .33f) : new Color(.7f, .9f, .7f);
            });
            return expanded ? Details(row, name + "\nKeys: " + (keys.text.Length == 0 ? "None" : keys.text) +
                (editable ? "" : "\nAuto: follows related actions. This row cannot be changed.")) : 60;
        }
        private static float Details(Transform row, string text)
        {
            var details = Label(row, "Details", text, 10, -64, 610, 24, 11);
            details.enableWordWrapping = true; details.alignment = TextAlignmentOptions.TopLeft;
            details.overflowMode = TextOverflowModes.Overflow;
            float height = Mathf.Ceil(details.GetPreferredValues(text, 610, float.PositiveInfinity).y) + 4;
            UI.MoveTransform(details.transform, 610, height, 0, 1, 10, -64, 0, 1);
            ((RectTransform)row).sizeDelta = new Vector2(634, 72 + height);
            return 72 + height;
        }
        private void Bulk(bool value)
        {
            if (draft == null) return;
            foreach (var action in CoreInputPolicy.Actions())
            {
                if (!CoreInputPolicy.Editable(action) || (categoryName != "All" && categoryName != action.actionMap.name)) continue;
                var rule = draft.Rule(action.actionMap.name, action.name).Copy();
                if (bulkScope.Dropdown.value == 0) rule.Normal = value; else rule.Camera = value;
                draft.CoreRules[CoreInputPolicy.Id(action)] = rule;
            }
            BuildRows(); SetMessage("Group changed. Click Apply to save.");
        }
        private void ResetAll()
        {
            if (draft == null) return;
            if (coreMode) draft.CoreRules.Clear(); else foreach (var d in ShortcutCatalog.All) draft.Bindings[d.Id] = d.Default();
            BuildRows(); SetMessage("Defaults loaded. Click Apply to save.");
        }
        private void Apply()
        {
            if (captureId != null || draft == null || (coreMode && CoreInputCallbackPatch.Failure != null)) return;
            string validation = draft.Validate();
            if (validation != null) { SetMessage(validation, true); return; }
            if (!InputSettings.Apply(draft, out var error)) { SetMessage("Cannot save: " + error, true); return; }
            SetMessage("Saved. Changes are active.");
        }
        private void StartCapture(string id)
        {
            CancelCapture(); UI.ClearCurrentInputSelection(); captureId = id; armed = false; captured = null; modifierCandidate = null;
            releasePending = false; CoreInputPolicy.Capturing = true; CameraInputBindings.RefreshEnabled(); apply.Button.interactable = false;
            SetMessage(ShortcutCatalog.Find(id).Name + ": Press a key. Esc = cancel.");
        }
        internal void CancelCapture()
        {
            bool wasCapturing = captureId != null || CoreInputPolicy.Capturing;
            captureId = null; captured = null; modifierCandidate = null; releasePending = wasCapturing && !AllReleased();
            CoreInputPolicy.Capturing = releasePending;
            if (apply != null) apply.Button.interactable = !coreMode || CoreInputCallbackPatch.Failure == null;
            if (wasCapturing) CameraInputBindings.RefreshEnabled();
        }
        private static bool AllReleased() => (Keyboard.current == null || !Keyboard.current.anyKey.isPressed) &&
            (Mouse.current == null || !new[] { Mouse.current.leftButton, Mouse.current.rightButton, Mouse.current.middleButton, Mouse.current.forwardButton, Mouse.current.backButton }.Any(x => x.isPressed));
        private void CaptureTick()
        {
            if (releasePending && AllReleased()) { releasePending = false; CoreInputPolicy.Capturing = false; CameraInputBindings.RefreshEnabled(); }
            if (captureId == null) return;
            if (!armed) { if (AllReleased()) armed = true; return; }
            var keyboard = Keyboard.current;
            if (keyboard?.escapeKey.wasPressedThisFrame == true) { CancelCapture(); SetMessage("Key change canceled."); return; }
            if (captured != null)
            {
                if (!AllReleased()) return;
                string id = captureId; var binding = captured.Normalized(); var definition = ShortcutCatalog.Find(id);
                if (!binding.Valid(definition)) { CancelCapture(); SetMessage("This key combination is not supported. Click the row for details.", true); return; }
                draft.Bindings[id] = binding; CancelCapture(); BuildRows(); SetMessage(definition.Name + " = " + binding.Display + " (click Apply to save)"); return;
            }
            CapturePressedControls(keyboard);
        }

        private void CapturePressedControls(Keyboard keyboard)
        {
            var pressed = new List<ButtonControl>();
            if (keyboard != null) pressed.AddRange(keyboard.allKeys.Where(x => x.wasPressedThisFrame));
            if (Mouse.current != null) pressed.AddRange(new[] { Mouse.current.leftButton, Mouse.current.rightButton, Mouse.current.middleButton, Mouse.current.forwardButton, Mouse.current.backButton }.Where(x => x.wasPressedThisFrame));
            foreach (var control in pressed)
            {
                string path = control is KeyControl key ? "<Keyboard>/" + key.name : "<Mouse>/" + control.name;
                var mod = ShortcutBinding.Modifier(path);
                var mods = new List<string>();
                if (keyboard?.ctrlKey.isPressed == true) mods.Add("<Keyboard>/ctrl");
                if (keyboard?.shiftKey.isPressed == true) mods.Add("<Keyboard>/shift");
                if (keyboard?.altKey.isPressed == true) mods.Add("<Keyboard>/alt");
                if (mod != null) { modifierCandidate = new ShortcutBinding { Key = mod, Modifiers = mods.Where(x => x != mod).ToArray() }; continue; }
                captured = new ShortcutBinding { Key = path, Modifiers = mods.ToArray() };
                SetMessage(captured.Display + " - release keys to set."); break;
            }
            if (captured == null && modifierCandidate != null && AllReleased()) captured = modifierCandidate;
        }
        internal void Tick()
        {
            CaptureTick(); if (!IsOpen) return;
            var rect = canvas.transform as RectTransform;
            if (rect != null) Root.transform.localScale = Vector3.one * Mathf.Max(.1f, Mathf.Min(1, Mathf.Min((rect.rect.width - 20) / 680, (rect.rect.height - 20) / 530)));
            if (Time.unscaledTime < nextStatusUpdate) return;
            nextStatusUpdate = Time.unscaledTime + .4f; string bindings = BindingFingerprint();
            if (observedInput != CMInputCallbackInstaller.InputInstance || observedBindings != bindings)
            { observedInput = CMInputCallbackInstaller.InputInstance; observedBindings = bindings; BuildRows(); }
            foreach (var update in updateStatuses) update();
        }
        private static string BindingFingerprint() => string.Join("|", CoreInputPolicy.Actions().SelectMany(x => x.bindings).Select(x => x.effectivePath));
        private void SetMessage(string text, bool error = false)
        { if (message != null) { message.text = text; message.color = error ? new Color(1, .55f, .5f) : Color.white; } }
        private static TextMeshProUGUI Label(Transform parent, string name, string text, float x, float y, float width, float height, float font)
        {
            var item = UI.AddLabel(parent, name, text, TextAlignmentOptions.MidlineLeft, font);
            UI.MoveTransform(item.Item1, width, height, 0, 1, x, y);
            item.Item2.richText = false; item.Item2.enableWordWrapping = false; item.Item2.overflowMode = TextOverflowModes.Ellipsis;
            UI.RemoveTooltips(item.Item1.gameObject); return item.Item2;
        }
        private static UIButton Button(Transform parent, string text, float x, float y, float width, Action click)
        {
            var button = UI.AddButton(parent, text, text, 11, () => click());
            UI.MoveTransform(button.transform, width, 27, 0, 1, x, y); button.Text.richText = false; button.Text.overflowMode = TextOverflowModes.Ellipsis;
            UI.RemoveTooltips(button.gameObject); return button;
        }
        private static Toggle Check(Transform parent, float x, float y, bool value, Action<bool> changed)
        {
            var obj = new GameObject("Toggle", typeof(RectTransform), typeof(Image), typeof(Toggle)); obj.transform.SetParent(parent, false);
            UI.MoveTransform(obj.transform, 20, 20, 0, 1, x, y); obj.GetComponent<Image>().color = new Color(.1f, .1f, .1f);
            var mark = new GameObject("Mark", typeof(RectTransform), typeof(Image)); mark.transform.SetParent(obj.transform, false);
            UI.MoveTransform(mark.transform, 12, 12, .5f, .5f, 0, 0); mark.GetComponent<Image>().color = new Color(.2f, .75f, .9f);
            var toggle = obj.GetComponent<Toggle>(); toggle.targetGraphic = obj.GetComponent<Image>(); toggle.graphic = mark.GetComponent<Image>();
            toggle.toggleTransition = Toggle.ToggleTransition.None;
            toggle.SetIsOnWithoutNotify(value);
            mark.SetActive(value);
            toggle.onValueChanged.AddListener(v => { mark.SetActive(v); changed(v); });
            return toggle;
        }
    }
    internal sealed class InputSettingsLifetime : MonoBehaviour
    { internal Action Closed; private void OnDisable() => Closed?.Invoke(); }
}
