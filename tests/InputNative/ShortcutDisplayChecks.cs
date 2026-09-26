using System;
using System.Linq;
using ChroMapper_CameraMovement.Input;

// Pure characterization checks: no files, devices, scene objects, or global settings.
internal static class ShortcutDisplayChecks
{
    // Expected paths and captions are literals, independent of Pretty/Normalize.
    private static readonly string[][] Defaults = {
        new[] { "previewKeyBinding", "<Keyboard>/f4", "F4" },
        new[] { "scriptMapperKeyBinding", "<Keyboard>/f3", "F3" },
        new[] { "dragWindowKeyBinding", "<Keyboard>/shift", "Shift" },
        new[] { "bookmarkChange", "<Keyboard>/f9", "F9" },
        new[] { "bookmarkCheck", "<Keyboard>/f10", "F10" },
        new[] { "bookmarkDelete", "<Keyboard>/f12", "F12" },
        new[] { "bookmarkMove", "<Keyboard>/insert", "Insert" },
        new[] { "inputFocusMoveKeyBinding", "<Keyboard>/tab", "Tab" },
        new[] { "input1upKeyBinding", "<Keyboard>/f1", "F1" },
        new[] { "input1downKeyBinding", "<Keyboard>/f2", "F2" },
        new[] { "input10upKeyBinding", "<Keyboard>/f3", "F3" },
        new[] { "input10downKeyBinding", "<Keyboard>/f4", "F4" },
        new[] { "input100modifierKeyBinding", "<Keyboard>/shift", "Shift" },
        new[] { "orbitActiveKeyBinding", "<Keyboard>/alt", "Alt" },
        new[] { "orbitSubActiveKeyBinding", "<Keyboard>/ctrl", "Ctrl" },
        new[] { "orbitZrotActiveKeyBinding", "<Keyboard>/shift", "Shift" },
        new[] { "orbitMoveActiveKeyBinding", "<Mouse>/leftButton", "Mouse left Button" },
        new[] { "orbitRotActiveKeyBinding", "<Mouse>/rightButton", "Mouse right Button" },
        new[] { "plusActiveKeyBinding", "<Keyboard>/z", "Z" },
        new[] { "plusZrotActiveKeyBinding", "<Mouse>/leftButton", "Mouse left Button" },
        new[] { "plusPosActiveKeyBinding", "<Mouse>/middleButton", "Mouse middle Button" },
        new[] { "plusRotActiveKeyBinding", "<Mouse>/rightButton", "Mouse right Button" },
        new[] { "defaultCameraActiveKeyBinding", "<Mouse>/rightButton", "Mouse right Button" },
        new[] { "defaultCameraElevatePositiveKeyBinding", "<Keyboard>/space", "Space" },
        new[] { "defaultCameraElevateNegativeKeyBinding", "<Keyboard>/ctrl", "Ctrl" },
        new[] { "defaultCameraMoveUpKeyBinding", "<Keyboard>/w", "W" },
        new[] { "defaultCameraMoveLeftKeyBinding", "<Keyboard>/a", "A" },
        new[] { "defaultCameraMoveDownKeyBinding", "<Keyboard>/s", "S" },
        new[] { "defaultCameraMoveRightKeyBinding", "<Keyboard>/d", "D" },
        new[] { "defaultCameraZrotResetKeyBinding", "<Keyboard>/z", "Z" },
        new[] { "subRectUp", "<Keyboard>/upArrow", "Up Arrow" },
        new[] { "subRectDown", "<Keyboard>/downArrow", "Down Arrow" },
        new[] { "subRectLeft", "<Keyboard>/leftArrow", "Left Arrow" },
        new[] { "subRectRight", "<Keyboard>/rightArrow", "Right Arrow" },
        new[] { "splineDrag", "<Mouse>/leftButton", "Mouse left Button" }
    };

    internal static void Run(Action<bool, string> check)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        check(Defaults.Length == 35 && ShortcutCatalog.All.Select(x => x.Id).SequenceEqual(Defaults.Select(x => x[0])),
            "shortcut display: all 35 default IDs and their catalog order remain fixed");
        foreach (var row in Defaults)
        {
            var definition = ShortcutCatalog.Find(row[0]);
            var binding = definition.Default();
            check(definition.DefaultPath == row[1] && binding.Key == row[1] && binding.Modifiers != null && binding.Modifiers.Length == 0,
                "shortcut display: default path and empty modifiers for " + row[0]);
            Display(check, binding, row[2], row[0]);
        }

        var prettyCases = new[] {
            new[] { null, "" }, new[] { "", "" }, new[] { " \t\r\n", "" },
            new[] { "  <Keyboard>/f12  ", "F12" },
            new[] { "/Keyboard/leftShift", "Left Shift" },
            new[] { "/Mouse/middleButton", "Mouse middle Button" },
            new[] { "<Keyboard>/pageDown", "Page Down" },
            new[] { "<Keyboard>/numpadEnter", "Numpad Enter" },
            new[] { "<Keyboard>/rightCtrl", "Right Ctrl" },
            new[] { "<Mouse>/forwardButton", "Mouse forward Button" },
            new[] { "<Mouse>/backButton", "Mouse back Button" },
            new[] { "<Mouse>/LEFTButton", "Mouse LEFTButton" },
            new[] { "<Keyboard>/F12", "F12" },
            new[] { "<keyboard>/pageDown", "<keyboard>/page Down" },
            new[] { "<MOUSE>/leftButton", "<MOUSE>/left Button" },
            new[] { "/keyboard/leftShift", "/keyboard/left Shift" },
            new[] { "<Gamepad>/buttonSouth", "<Gamepad>/button South" },
            new[] { "leftCTRL", "Left CTRL" }, new[] { "XMLParser", "XMLParser" },
            new[] { "myDevice/leftButton", "My Device/left Button" }
        };
        foreach (var row in prettyCases)
            check(ShortcutBinding.Pretty(row[0]) == row[1], "shortcut Pretty: " + (row[0] ?? "<null>") + " => " + row[1]);

        Display(check, new ShortcutBinding(), "No key", "unassigned");
        Display(check, new ShortcutBinding { Modifiers = new[] { "<Keyboard>/ctrl" } }, "No key", "unassigned ignores modifiers");
        Display(check, new ShortcutBinding { Modifiers = null }, "No key", "unassigned does not enumerate null modifiers");
        Display(check, new ShortcutBinding { Key = " \t " }, "", "whitespace key has an empty caption, not No key");
        Display(check, new ShortcutBinding { Key = "/Keyboard/f8", Modifiers = new[] { "<Keyboard>/shift", "<Keyboard>/ctrl" } },
            "Shift + Ctrl + F8", "modifier order then legacy main key");
        Display(check, new ShortcutBinding { Key = "<Keyboard>/f8", Modifiers = new[] { "<Keyboard>/ctrl", "<Keyboard>/shift" } },
            "Ctrl + Shift + F8", "opposite modifier order remains opposite");
        Display(check, new ShortcutBinding { Key = "<Keyboard>/f8", Modifiers = new[] { "<Keyboard>/shift", "<Keyboard>/shift" } },
            "Shift + Shift + F8", "duplicate modifiers are preserved");
        Display(check, new ShortcutBinding { Key = " /Mouse/leftButton ", Modifiers = new[] { "/Keyboard/rightCtrl" } },
            "Right Ctrl + Mouse left Button", "display formats without rewriting legacy paths or modifier aliases");
        Display(check, new ShortcutBinding { Key = "<Mouse>/leftButton", Modifiers = new[] { "", null, "<Keyboard>/alt" } },
            " +  + Alt + Mouse left Button", "empty modifier captions retain their separators");
        Display(check, new ShortcutBinding { Key = "<keyboard>/f8" }, "<keyboard>/f8", "device prefix case is preserved");

        Display(check, new ShortcutBinding { Key = null }, null, "null Key keeps its existing exception", typeof(NullReferenceException));
        Display(check, new ShortcutBinding { Key = "<Keyboard>/f8", Modifiers = null }, null,
            "assigned key with null modifiers keeps its existing exception", typeof(ArgumentNullException));
    }

    private static void Display(Action<bool, string> check, ShortcutBinding binding, string expected, string description, Type expectedException = null)
    {
        string key = binding.Key;
        string[] modifiers = binding.Modifiers;
        string[] values = modifiers?.ToArray();
        string actual = null;
        Exception failure = null;
        try { actual = binding.Display; }
        catch (Exception e) { failure = e; }
        check(expectedException == null ? failure == null && actual == expected : failure?.GetType() == expectedException,
            "shortcut display: " + description + "; actual=" + (failure == null ? actual : failure.GetType().Name));
        check(binding.Key == key && ReferenceEquals(binding.Modifiers, modifiers) &&
            (modifiers == null || modifiers.SequenceEqual(values)), "shortcut display leaves its key and modifier array unchanged: " + description);
    }
}
