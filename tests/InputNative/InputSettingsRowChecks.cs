using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Input;
using ChroMapper_CameraMovement.UserInterface;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;

internal static class InputSettingsRowChecks
{
    private const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Fields).GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Fields).SetValue(target, value);
    private static string Snapshot(object value) => JsonConvert.SerializeObject(value);

    // Call after the existing capture cases, while the idle keybind panel is still open,
    // immediately before panel.Close() / panel.Open(true). No Apply or file API is used.
    internal static void Run(Action<bool, string> check, InputSettingsMenu panel)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        if (panel == null || !panel.IsOpen || Get<bool>(panel, "coreMode") || CoreInputPolicy.Capturing ||
            Get<string>(panel, "captureId") != null || Get<bool>(panel, "releasePending") || UI.TextInputLocked ||
            UI.inputFocusMoveActive || Get<string>(panel, "categoryName") != "All" ||
            Get<UITextInput>(panel, "search").InputField.text.Length != 0 || Get<HashSet<string>>(panel, "expandedRows").Count != 0 ||
            (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null) || !Released())
            throw new InvalidOperationException("Row checks require an open, idle, unfiltered keybind panel with released devices.");

        var currentField = typeof(InputSettings).GetField("current", Fields);
        var warningField = typeof(InputSettings).GetField("<LoadWarning>k__BackingField", Fields);
        var optionsField = typeof(Options).GetField("instance", Fields);
        var savedCurrent = (InputSettings)currentField.GetValue(null);
        var savedOptions = (Options)optionsField.GetValue(null);
        var savedDraft = Get<InputSettings>(panel, "draft");
        if (savedCurrent == null || savedOptions == null || savedDraft == null || !ReferenceEquals(UI._inputSettingsMenu, panel))
            throw new InvalidOperationException("Row checks require the initialized native panel fixture.");
        string currentJson = Snapshot(savedCurrent), draftJson = Snapshot(savedDraft), optionsJson = Snapshot(savedOptions);
        var currentCopy = savedCurrent.Copy(); var draftCopy = savedDraft.Copy();
        var optionValues = typeof(Options).GetFields(BindingFlags.Instance | BindingFlags.Public)
            .ToDictionary(field => field, field => field.GetValue(savedOptions));
        object savedWarning = warningField.GetValue(null);
        var content = Get<RectTransform>(panel, "content");
        var scroll = Get<ScrollRect>(panel, "scroll");
        Vector2 scrollPosition = content.anchoredPosition, scrollVelocity = scroll.velocity;
        Vector3 panelScale = panel.Root.transform.localScale;
        var status = Get<TextMeshProUGUI>(panel, "message");
        string statusText = status.text; Color statusColor = status.color;
        bool applyEnabled = Get<UIButton>(panel, "apply").Button.interactable;
        bool armed = Get<bool>(panel, "armed"), showInternal = Get<bool>(panel, "showInternal");
        bool internalChecked = Get<Toggle>(panel, "internalToggle").isOn;
        int bulkScope = Get<UIDropdown>(panel, "bulkScope").Dropdown.value;
        float nextStatusUpdate = Get<float>(panel, "nextStatusUpdate");
        var observedInput = Get<CMInput>(panel, "observedInput");
        string observedBindings = Get<string>(panel, "observedBindings");
        var moreSettings = UI._settingMenuUI._cameraMovementSettingMenu;
        bool moreSettingsActive = moreSettings.activeSelf;
        bool inputEndEdit = UI.inputEndEdit, inputSelect = UI.inputSelect;
        var keyDisableField = typeof(UI).GetField("<keyDisable>k__BackingField", Fields);
        object keyDisable = keyDisableField.GetValue(null);
        Exception failure = null;
        var cleanupErrors = new List<Exception>();

        InputSettings Draft() => Get<InputSettings>(panel, "draft");
        Transform[] Rows() => content.Cast<Transform>().Where(x => x.gameObject.activeSelf).ToArray();
        Transform Row(string id) => Rows().Single(x => x.name == "Input row " + id);
        string[] RowIds() => Rows().Select(x => x.name.Substring("Input row ".Length)).ToArray();
        void RowButton(string id, string name) => Row(id).GetComponentsInChildren<UIButton>().Single(x => x.name == name).Button.onClick.Invoke();
        void MenuButton(string name) => panel.Root.GetComponentsInChildren<UIButton>().Single(x => x.name == name && x.gameObject.activeInHierarchy).Button.onClick.Invoke();
        void Search(string value) => Get<UITextInput>(panel, "search").InputField.text = value;
        void Category(string name)
        {
            int index = Get<List<string>>(panel, "categories").IndexOf(name);
            if (index < 0) throw new InvalidOperationException("Fixture category not found: " + name);
            Get<UIDropdown>(panel, "category").Dropdown.value = index;
        }
        string Details(string id) => Row(id).Find("Details").GetComponent<TextMeshProUGUI>().text;
        Toggle[] RuleToggles(string id) => Row("core:" + id).GetComponentsInChildren<Toggle>()
            .OrderBy(x => ((RectTransform)x.transform).anchoredPosition.x).ToArray();
        string OutsideActions() => Snapshot(Draft().CoreRules.Where(x => !x.Key.StartsWith("Actions/", StringComparison.Ordinal))
            .OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value));
        void Assert(bool condition, string description)
        {
            check(condition, "Input settings rows: " + description);
            if (!condition) throw new InvalidOperationException(description);
        }

        try
        {
            panel.Open(false);
            Assert(!ReferenceEquals(Draft(), savedDraft) && !ReferenceEquals(Draft(), savedCurrent), "checks use a separate working draft");
            MenuButton("Reset All");
            Assert(Rows().Length == 35 && Draft().Bindings.Count == 35, "all shortcut rows remain available after Reset All");

            var examples = new[] {
                new[] { "input100modifierKeyBinding", "Text Input / 100 / 1000 step modifier\nKey: Shift\nUse with step keys. Choose Ctrl, Shift or Alt." },
                new[] { "dragWindowKeyBinding", "General / Drag panels\nKey: Shift\nHold to drag a panel. Single key only." },
                new[] { "inputFocusMoveKeyBinding", "Text Input / Next input\nKey: Tab\nCameraMovement text fields. Add up to one: Ctrl, Shift, Alt." },
                new[] { "bookmarkChange", "Bookmarks / Change\nKey: F9\nEdit the selected bookmark. Add up to two: Ctrl, Shift, Alt." }
            };
            foreach (var item in examples)
            {
                string id = "shortcut:" + item[0];
                Row(id).GetComponent<Button>().onClick.Invoke();
                Assert(Details(id).StartsWith(item[1], StringComparison.Ordinal), "details retain the literal limit and scope for " + item[0]);
                Assert(((RectTransform)Row(id)).rect.height > 60 && Row(id).Find(item[0]).GetComponent<TextMeshProUGUI>().text.StartsWith("- ", StringComparison.Ordinal),
                    "expanded row increases its height and marks its heading: " + item[0]);
            }
            const string steps = "shortcut:input100modifierKeyBinding";
            Assert(Details(steps).Contains("\n100 steps: Shift + (F1 / F2)\n1000 steps: Shift + (F3 / F4)"), "100 and 1000 steps describe their distinct base keys");
            RowButton("shortcut:input1upKeyBinding", "Clear");
            Assert(Details(steps).Contains("100 steps: Shift + (No key / F2)") && Details(steps).Contains("1000 steps: Shift + (F3 / F4)"),
                "clearing a one-step key updates only its 100-step description");
            RowButton("shortcut:input10downKeyBinding", "Clear");
            Assert(Details(steps).Contains("1000 steps: Shift + (F3 / No key)"), "1000-step description reads the current ten-step draft keys");
            MenuButton("Reset All");
            Assert(ShortcutCatalog.All.All(x => Draft().Binding(x.Id).Key == x.DefaultPath && Draft().Binding(x.Id).Modifiers.Length == 0) &&
                status.text == "Defaults loaded. Click Apply to save.", "keybind Reset All restores every catalog default and reports an unsaved change");
            RowButton("shortcut:bookmarkChange", "Clear");
            Assert(Draft().Binding("bookmarkChange").Key == "" && Draft().Binding("bookmarkChange").Modifiers.Length == 0 &&
                Row("shortcut:bookmarkChange").GetComponentsInChildren<UIButton>().Single(x => x.name == "Binding bookmarkChange").Text.text == "No key",
                "Clear removes the key and modifiers and updates the visible caption");
            RowButton("shortcut:bookmarkChange", "Reset");
            Assert(Draft().Binding("bookmarkChange").Key == "<Keyboard>/f9" && Details("shortcut:bookmarkChange").Contains("\nKey: F9\n"),
                "row Reset restores its default and refreshes expanded details");

            Search(" f9 ");
            Assert(RowIds().SequenceEqual(new[] { "shortcut:bookmarkChange" }), "search trims whitespace and matches the displayed binding, case-insensitively");
            Category("General");
            Assert(Rows().Length == 0, "category and search filters are combined");
            Search("");
            string[] general = { "shortcut:previewKeyBinding", "shortcut:scriptMapperKeyBinding", "shortcut:dragWindowKeyBinding" };
            Assert(RowIds().SequenceEqual(general), "General category shows only its three definitions in catalog order");
            Category("All"); Search("gEnErAl");
            Assert(RowIds().SequenceEqual(general), "search includes the category name and ignores letter case");
            Search("no-row-matches-this-query");
            Assert(Rows().Length == 0 && Math.Abs(content.sizeDelta.y - 292) < .01f, "empty search results keep the minimum list height");
            Search("");
            Assert(Row("shortcut:bookmarkChange").Find("Details") != null, "filtering retains the expanded-row selection");
            content.anchoredPosition = new Vector2(0, 35);
            Row("shortcut:bookmarkChange").GetComponent<Button>().onClick.Invoke();
            Assert(Row("shortcut:bookmarkChange").Find("Details") == null && ((RectTransform)Row("shortcut:bookmarkChange")).rect.height == 60 &&
                Math.Abs(content.anchoredPosition.y - 35) < .01f, "collapsing details keeps the current scroll offset");
            Row("shortcut:bookmarkChange").GetComponent<Button>().onClick.Invoke();
            var rects = Rows().Select(x => (RectTransform)x).ToArray();
            Assert(Row("shortcut:bookmarkChange").Find("Details") != null && Math.Abs(content.anchoredPosition.y - 35) < .01f &&
                rects.Zip(rects.Skip(1), (a, b) => -a.anchoredPosition.y + a.rect.height <= -b.anchoredPosition.y).All(x => x),
                "expanding details keeps scroll and moves following rows without overlap");
            Assert(Snapshot(savedCurrent) == currentJson && Snapshot(savedDraft) == draftJson,
                "shortcut row operations leave Current and the caller's original draft unchanged");

            panel.Open(true);
            MenuButton("Reset All");
            Category("Saving"); Search("Save");
            var outside = RuleToggles("Saving/Save");
            if (outside.Length != 2 || outside.Any(x => !x.interactable)) throw new InvalidOperationException("Saving/Save fixture row must have two editable toggles.");
            outside[0].isOn = true; outside[1].isOn = true;
            string outsideBefore = OutsideActions();
            Category("Actions"); Search("Undo (Method 1)");
            Assert(RowIds().SequenceEqual(new[] { "core:Actions/Undo (Method 1)" }), "core search shows one selected action within its category");
            var toggles = RuleToggles("Actions/Undo (Method 1)");
            Assert(toggles.Length == 2 && toggles.All(x => x.interactable) && toggles[0].isOn && !toggles[1].isOn,
                "Actions row starts with the Normal-blocked and Camera-allowed defaults");
            toggles[0].isOn = false;
            Assert(!Draft().Rule("Actions", "Undo (Method 1)").Normal && !Draft().Rule("Actions", "Undo (Method 1)").Camera &&
                toggles.All(x => x.graphic.gameObject.activeSelf == x.isOn), "Normal toggle updates only its draft rule and visible mark");
            toggles[1].isOn = true;
            Assert(!Draft().Rule("Actions", "Undo (Method 1)").Normal && Draft().Rule("Actions", "Undo (Method 1)").Camera,
                "Camera toggle is independent of Normal");
            toggles[0].isOn = true;
            Assert(Draft().Rule("Actions", "Undo (Method 1)").Normal && Draft().Rule("Actions", "Undo (Method 1)").Camera,
                "changing Normal again preserves the selected Camera value");

            var group = CoreInputPolicy.Actions().Where(x => x.actionMap.name == "Actions" && !x.name.StartsWith("+", StringComparison.Ordinal)).ToArray();
            if (group.Length < 2 || !group.Any(x => x.name == "Redo (Method 1)")) throw new InvalidOperationException("Actions bulk fixture requires a hidden sibling action.");
            var camerasBefore = group.ToDictionary(x => x.name, x => Draft().Rule("Actions", x.name).Camera);
            Get<UIDropdown>(panel, "bulkScope").Dropdown.value = 0;
            MenuButton("Allow group");
            Assert(group.All(x => !Draft().Rule("Actions", x.name).Normal) && !Draft().Rule("Actions", "Redo (Method 1)").Normal,
                "Normal Allow group affects the entire category, including the action hidden by search");
            Assert(group.All(x => Draft().Rule("Actions", x.name).Camera == camerasBefore[x.name]) && OutsideActions() == outsideBefore,
                "Normal bulk preserves every Camera value and rules in another category");
            Get<UIDropdown>(panel, "bulkScope").Dropdown.value = 1;
            MenuButton("Block group");
            Assert(group.All(x => Draft().Rule("Actions", x.name).Camera), "Camera Block group also includes actions hidden by search");
            Assert(group.All(x => !Draft().Rule("Actions", x.name).Normal) && OutsideActions() == outsideBefore &&
                RowIds().SequenceEqual(new[] { "core:Actions/Undo (Method 1)" }), "Camera bulk preserves Normal, other categories, and the active filter");
            Assert(status.text == "Group changed. Click Apply to save.", "bulk changes report that the draft still needs Apply");
            string keybindsBeforeReset = Snapshot(Draft().Bindings);
            MenuButton("Reset All");
            Assert(Draft().CoreRules.Count == 0 && Snapshot(Draft().Bindings) == keybindsBeforeReset &&
                status.text == "Defaults loaded. Click Apply to save.", "core Reset All clears all rule categories while retaining shortcut bindings");
            Assert(ReferenceEquals(currentField.GetValue(null), savedCurrent) && Snapshot(savedCurrent) == currentJson &&
                Snapshot(savedDraft) == draftJson && Equals(warningField.GetValue(null), savedWarning) &&
                ReferenceEquals(optionsField.GetValue(null), savedOptions) && Snapshot(savedOptions) == optionsJson,
                "all row operations affect only the working draft, not Current, its warning, original draft, or Options");
        }
        catch (Exception e) { failure = e; }
        finally
        {
            Cleanup(() => { if (Snapshot(savedCurrent) != currentJson) Restore(savedCurrent, currentCopy); currentField.SetValue(null, savedCurrent); }, cleanupErrors);
            Cleanup(() => { if (Snapshot(savedDraft) != draftJson) Restore(savedDraft, draftCopy); }, cleanupErrors);
            Cleanup(() => { warningField.SetValue(null, savedWarning); foreach (var entry in optionValues) entry.Key.SetValue(savedOptions, entry.Value); optionsField.SetValue(null, savedOptions); }, cleanupErrors);
            Cleanup(() => {
                panel.CancelCapture(); panel.Open(false); Set(panel, "draft", savedDraft); Set(panel, "showInternal", showInternal);
                var internalToggle = Get<Toggle>(panel, "internalToggle"); internalToggle.SetIsOnWithoutNotify(internalChecked); internalToggle.graphic.gameObject.SetActive(internalChecked);
                Get<UIDropdown>(panel, "bulkScope").Dropdown.SetValueWithoutNotify(bulkScope);
                typeof(InputSettingsMenu).GetMethod("BuildRows", Fields).Invoke(panel, new object[] { false });
            }, cleanupErrors);
            Cleanup(() => {
                content.anchoredPosition = scrollPosition; scroll.velocity = scrollVelocity; panel.Root.transform.localScale = panelScale;
                status.text = statusText; status.color = statusColor; Get<UIButton>(panel, "apply").Button.interactable = applyEnabled;
                Set(panel, "armed", armed); Set(panel, "nextStatusUpdate", nextStatusUpdate); Set(panel, "observedInput", observedInput); Set(panel, "observedBindings", observedBindings);
                moreSettings.SetActive(moreSettingsActive);
            }, cleanupErrors);
            Cleanup(() => { UI.KeyDisableCheck(); CameraInputBindings.RefreshEnabled(); }, cleanupErrors);
            Cleanup(() => { keyDisableField.SetValue(null, keyDisable); UI.inputEndEdit = inputEndEdit; UI.inputSelect = inputSelect; }, cleanupErrors);
            Cleanup(() => Assert(panel.IsOpen && !Get<bool>(panel, "coreMode") && ReferenceEquals(Draft(), savedDraft) &&
                ReferenceEquals(currentField.GetValue(null), savedCurrent) && Get<string>(panel, "categoryName") == "All" &&
                Get<UITextInput>(panel, "search").InputField.text == "" && Get<HashSet<string>>(panel, "expandedRows").Count == 0 &&
                content.anchoredPosition == scrollPosition && status.text == statusText && status.color == statusColor &&
                Released() && !CoreInputPolicy.Capturing, "fixture restores the caller's keybind mode, draft/current, filters, expansion, scroll, and status"), cleanupErrors);
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Input settings row checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void Restore(InputSettings target, InputSettings source)
    { var copy = source.Copy(); target.Version = copy.Version; target.Bindings = copy.Bindings; target.CoreRules = copy.CoreRules; }
    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
    private static bool Released() => (Keyboard.current == null || !Keyboard.current.anyKey.isPressed) &&
        (Mouse.current == null || !Mouse.current.leftButton.isPressed && !Mouse.current.rightButton.isPressed &&
            !Mouse.current.middleButton.isPressed && !Mouse.current.forwardButton.isPressed && !Mouse.current.backButton.isPressed);
}
