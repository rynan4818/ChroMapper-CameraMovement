using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using UnityEngine;
using UnityEngine.Events;

static class QuickCommandChecks
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static object Field(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Flags).Invoke(obj, args);
    static string[] Commands(Options options) => (string[])typeof(Options).GetProperty("QuickCommands", Flags).GetValue(options);
    static GameObject Root(object panel) => (GameObject)panel.GetType().GetProperty("Root", Flags).GetValue(panel);
    static void Click(object panel, string name) => Root(panel).transform.Find(name).GetComponent<UIButton>().Button.onClick.Invoke();
    static Options Load(string path) => (Options)typeof(Options).Assembly.GetType("ChroMapper_CameraMovement.Configuration.OptionsPersistence")
        .GetMethod("Load", Flags).Invoke(null, new object[] { path });

    static void SettingsOrder(Action<bool, string> check, BookmarkMenuUI menu, SettingMenuUI settings, object manager, GameObject canvas)
    {
        var toolbar = menu._cameraMovementBookmarkMenu.transform;
        int original = toolbar.GetSiblingIndex();
        try
        {
            toolbar.SetAsLastSibling();
            typeof(UI).GetMethod("ShowMenu", Flags).Invoke(null, new object[] { settings._cameraMovementSettingMenu });
            check(settings._cameraMovementSettingMenu.activeSelf && settings._cameraMovementSettingMenu.transform.GetSiblingIndex() == canvas.transform.childCount - 1,
                "More Settings opens above a previously raised toolbar");
            settings._cameraMovementSettingMenu.transform.Find("ScriptMapper Settings").GetComponent<UIButton>().Button.onClick.Invoke();
            check(settings._scriptMapperMenu.activeSelf && settings._scriptMapperMenu.transform.GetSiblingIndex() == canvas.transform.childCount - 1 && !settings._cameraMovementSettingMenu.activeSelf,
                "ScriptMapper settings button opens its panel above the toolbar");
            UI.HideMenu(settings._scriptMapperMenu, false);
            Call(menu, "ToggleTransition");
            Call(manager, "Open");
            check(Root(manager).activeSelf && Root(manager).transform.GetSiblingIndex() == canvas.transform.childCount - 1,
                "Quick Commands opens above the active toolbar easing picker");
            Call(Field(menu, "easingPicker"), "Hide");
            check(Root(manager).transform.GetSiblingIndex() > toolbar.GetSiblingIndex(), "closing Ease keeps open settings above the toolbar");
        }
        finally
        {
            Call(Field(menu, "easingPicker"), "Hide"); Call(manager, "Close");
            UI.HideMenu(settings._cameraMovementSettingMenu, false); UI.HideMenu(settings._scriptMapperMenu, false);
            toolbar.SetSiblingIndex(original);
        }
    }

    public static void Run(Action<bool, string> check, BookmarkMenuUI menu, GameObject canvas)
    {
        var options = Options.Instance;
        var listField = typeof(Options).GetField("quickCommands", Flags);
        object savedList = listField.GetValue(options);
        string savedFirst = options.quickCommand1;
        string path = Path.Combine(Path.GetTempPath(), "QuickCommands-" + Guid.NewGuid().ToString("N") + ".json");
        string inputText = menu.bookmarkMenuInputText.InputField.text;
        var bookmarkNames = BeatSaberSongContainer.Instance.Map.Bookmarks.Select(b => b.Name).ToArray();
        int changes = 0;
        UnityAction<string> onInput = _ => changes++;
        menu.bookmarkMenuInputText.InputField.onValueChanged.AddListener(onInput);
        var settings = new SettingMenuUI(); var previousSettings = UI._settingMenuUI;
        UI._settingMenuUI = settings;
        try
        {
            var initial = ((UIDropdown)Field(menu, "quickCommandDropdown")).Dropdown;
            check(initial.value == 0 && initial.captionText.text == "stop", "stop is the default selection on toolbar creation");
            settings.AddMenu(canvas.GetComponent<CanvasGroup>());
            var manager = Field(settings, "QuickCommandMenu");
            // Supply the real file writer with a private fixture path, without altering static readonly paths.
            var managerType = manager.GetType();
            UnityEngine.Object.DestroyImmediate(Root(manager));
            string savePath = path;
            Action<Options> persist = value => typeof(Options).Assembly.GetType("ChroMapper_CameraMovement.Configuration.OptionsPersistence")
                .GetMethod("Save", Flags).Invoke(null, new object[] { value, savePath });
            manager = Activator.CreateInstance(managerType, Flags, null,
                new object[] { canvas.GetComponent<CanvasGroup>(), persist }, null);
            settings.GetType().GetField("QuickCommandMenu", Flags).SetValue(settings, manager);
            CompactBookmarkUiChecks.SettingsLayout(check, settings);
            SettingsOrder(check, menu, settings, manager, canvas);
            File.WriteAllText(path, "{\"quickCommand1\":\"custom-center\",\"quickCommand5\":\"日本語\",\"bookmarkUIAnchoredPosX\":\"177\"}");
            var legacy = Load(path);
            check(Commands(legacy).SequenceEqual(new[] { "custom-center", "top", "side", "diagf", "日本語" }), "legacy five commands migrate in order");
            check(new Options().bookmarkUIAnchoredPosX == 100 && legacy.bookmarkUIAnchoredPosX == 177, "new default preserves an explicitly saved position");
            File.WriteAllText(path, "{\"quickCommands\":[\"one\",4],\"quickCommand1\":\"legacy\"}");
            check(Commands(Load(path))[0] == "legacy", "malformed new list falls back to legacy commands");
            File.WriteAllText(path, "{\"quickCommands\":[],\"quickCommand1\":\"legacy\"}");
            check(Commands(Load(path)).Length == 0, "empty list is not repopulated from legacy fields");

            File.WriteAllText(path, "{\"quickCommand1\":\"path-probe\"}");
            var expected = new[] { "center", "top", "side", "diagf", "diagb", "six", "日本語 \"text\"\nnext" };
            Call(options, "SetQuickCommands", new object[] { expected });
            Call(menu, "RefreshQuickCommands");
            var dropdown = (UIDropdown)Field(menu, "quickCommandDropdown");
            var input = menu.bookmarkMenuInputText.InputField;
            input.SetTextWithoutNotify("prefix|"); changes = 0;
            dropdown.Dropdown.value = 7;
            check(input.text == "prefix|" && changes == 0, "selection does not modify command input");
            ((UIButton)Field(menu, "quickCommandApplyButton")).Button.onClick.Invoke();
            check(input.text == "prefix|" + expected[6] && changes == 1, "selected command appends once without altering its contents");
            options.quickCommand1 = "changed legacy slot";
            dropdown.Dropdown.value = 0;
            ((UIButton)Field(menu, "quickCommandApplyButton")).Button.onClick.Invoke();
            check(input.text.EndsWith("stop", StringComparison.Ordinal) && dropdown.Dropdown.captionText.text == "stop",
                "first dropdown item is fixed stop independently of legacy slots");

            Call(manager, "Open");
            check(UI.IsPluginUIObject(Root(manager)) && UI.ShouldBlockPluginShortcut(), "command settings participates in plugin UI and shortcut blocking");
            var edit = ((UITextInput)Field(manager, "command")).InputField;
            edit.text = "cancelled item"; Click(manager, "Add"); Click(manager, "Cancel");
            check(Commands(options).SequenceEqual(expected) && File.ReadAllText(path).Contains("path-probe"), "Cancel does not change options or saved data");
            dropdown.Dropdown.value = 4; // Keep diagf selected when the editable list changes.
            Call(manager, "Open");
            ((UIDropdown)Field(manager, "list")).Dropdown.value = 1;
            edit.text = " updated "; Click(manager, "Update");
            edit.text = "added"; Click(manager, "Add");
            ((UIDropdown)Field(manager, "list")).Dropdown.value = 2; Click(manager, "Remove");
            CompactBookmarkUiChecks.Capture(Root(manager), canvas, "quick-commands.png", 800, 530, 1.5f);
            Click(manager, "Save");
            var saved = new[] { "center", "updated", "diagf", "diagb", "six", expected[6], "added" };
            check(!Root(manager).activeSelf && Commands(options).SequenceEqual(saved), "Add Update Remove and Save commit the edited list");
            check(Commands(Load(path)).SequenceEqual(saved), "variable-length commands roundtrip including quotes and newlines");
            check(dropdown.Dropdown.options.Select(o => o.text).SequenceEqual(new[] { "stop" }.Concat(saved.Select(value => value.Replace("\r", " ").Replace("\n", " ")))), "Save refreshes toolbar choices after fixed stop");
            check(dropdown.Dropdown.value == 3 && dropdown.Dropdown.captionText.text == "diagf", "Save preserves selection when its index changes");

            Call(manager, "Open"); edit.text = "unsaved"; Click(manager, "Add");
            string unavailable = path + ".directory"; Directory.CreateDirectory(unavailable);
            try
            {
                savePath = unavailable; Click(manager, "Save");
                check(Root(manager).activeSelf && Commands(options).SequenceEqual(saved), "failed Save keeps draft open and restores in-memory list");
                check(((TMPro.TextMeshProUGUI)Field(manager, "message")).text.StartsWith("Save failed:"), "save failure is visible");
            }
            finally { savePath = path; Directory.Delete(unavailable); }
            Click(manager, "Cancel"); Call(manager, "Open");
            for (int i = 0; i < saved.Length; i++) Click(manager, "Remove");
            Click(manager, "Save");
            check(Commands(Load(path)).Length == 0 && dropdown.Dropdown.interactable &&
                ((UIButton)Field(menu, "quickCommandApplyButton")).Button.interactable &&
                dropdown.Dropdown.options.Count == 1 && dropdown.Dropdown.value == 0 && dropdown.Dropdown.captionText.text == "stop",
                "removing all editable commands keeps stop available and selected");
            input.SetTextWithoutNotify(""); changes = 0;
            ((UIButton)Field(menu, "quickCommandApplyButton")).Button.onClick.Invoke();
            check(input.text == "stop" && changes == 1, "stop still appends once with an empty editable list");
            check(bookmarkNames.SequenceEqual(BeatSaberSongContainer.Instance.Map.Bookmarks.Select(b => b.Name)), "quick command edits do not mutate map bookmarks");
            Console.WriteLine("PASS quick command migration, editing, persistence and cancellation");
        }
        finally
        {
            listField.SetValue(options, savedList); options.quickCommand1 = savedFirst;
            Call(menu, "RefreshQuickCommands");
            menu.bookmarkMenuInputText.InputField.SetTextWithoutNotify(inputText);
            menu.bookmarkMenuInputText.InputField.onValueChanged.RemoveListener(onInput);
            var manager = Field(settings, "QuickCommandMenu");
            if (manager != null) Call(manager, "Close");
            foreach (var panel in new[] { settings._cameraMovementSettingMenu, settings._scriptMapperMenu,
                settings._scriptMapperDiagnostics, settings._scriptMapperErrorNotice, manager == null ? null : Root(manager) })
                if (panel != null) UnityEngine.Object.DestroyImmediate(panel);
            UI._settingMenuUI = previousSettings;
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
