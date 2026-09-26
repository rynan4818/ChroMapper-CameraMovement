using System.Linq;
using ChroMapper_CameraMovement.Configuration;

namespace ChroMapper_CameraMovement.Input
{
    internal sealed class ShortcutDefinition
    {
        internal readonly string Id, Category, Name, DefaultPath, Scope;
        internal readonly bool SingleControl, ModifierOnly, Exact;
        internal ShortcutDefinition(string id, string category, string name, string path, string scope,
            bool singleControl = false, bool modifierOnly = false, bool exact = false)
        { Id = id; Category = category; Name = name; DefaultPath = path; Scope = scope;
            SingleControl = singleControl; ModifierOnly = modifierOnly; Exact = exact; }
        internal ShortcutBinding Legacy(Options options)
        {
            var field = typeof(Options).GetField(Id);
            var binding = new ShortcutBinding { Key = field?.GetValue(options) as string ?? DefaultPath };
            return binding.Valid(this) ? binding.Normalized() : Default();
        }
        internal ShortcutBinding Default() => new ShortcutBinding { Key = DefaultPath };
    }

    internal static class ShortcutCatalog
    {
        internal static readonly ShortcutDefinition[] All = {
            D("previewKeyBinding", "General", "Preview", "f4", "When not typing", exact:true),
            D("scriptMapperKeyBinding", "General", "ScriptMapper Run", "f3", "When not typing", exact:true),
            D("dragWindowKeyBinding", "General", "Drag panels", "shift", "Hold to drag a panel", single:true),
            D("bookmarkChange", "Bookmarks", "Change", "f9", "Edit the selected bookmark", exact:true),
            D("bookmarkCheck", "Bookmarks", "Check", "f10", "Check the draft text", exact:true),
            D("bookmarkDelete", "Bookmarks", "Del (confirm)", "f12", "Delete with confirmation", exact:true),
            D("bookmarkMove", "Bookmarks", "Move / Cancel Move", "insert", "Start or cancel Move", exact:true),
            D("inputFocusMoveKeyBinding", "Text Input", "Next input", "tab", "CameraMovement text fields", exact:true),
            D("input1upKeyBinding", "Text Input", "Increase 1 step", "f1", "Number fields", exact:true),
            D("input1downKeyBinding", "Text Input", "Decrease 1 step", "f2", "Number fields", exact:true),
            D("input10upKeyBinding", "Text Input", "Increase 10 steps", "f3", "Number fields", exact:true),
            D("input10downKeyBinding", "Text Input", "Decrease 10 steps", "f4", "Number fields", exact:true),
            D("input100modifierKeyBinding", "Text Input", "100 / 1000 step modifier", "shift", "Use with step keys", single:true, modifier:true),
            D("orbitActiveKeyBinding", "Orbit Camera", "Hold to orbit", "alt", "Orbit Camera"),
            D("orbitSubActiveKeyBinding", "Orbit Camera", "FOV modifier", "ctrl", "While using Orbit Camera", single:true),
            D("orbitZrotActiveKeyBinding", "Orbit Camera", "Z rotation modifier", "shift", "While using Orbit Camera", single:true),
            D("orbitMoveActiveKeyBinding", "Orbit Camera", "Offset drag", "<Mouse>/leftButton", "While using Orbit Camera"),
            D("orbitRotActiveKeyBinding", "Orbit Camera", "XY rotation drag", "<Mouse>/rightButton", "While using Orbit Camera"),
            D("plusActiveKeyBinding", "CameraPlus", "Hold to control", "z", "CameraPlus"),
            D("plusZrotActiveKeyBinding", "CameraPlus", "Z rotation / FOV", "<Mouse>/leftButton", "While using CameraPlus"),
            D("plusPosActiveKeyBinding", "CameraPlus", "Position drag", "<Mouse>/middleButton", "While using CameraPlus"),
            D("plusRotActiveKeyBinding", "CameraPlus", "XY rotation drag", "<Mouse>/rightButton", "While using CameraPlus"),
            D("defaultCameraActiveKeyBinding", "Default Camera", "Hold to move", "<Mouse>/rightButton", "Default Camera"),
            D("defaultCameraElevatePositiveKeyBinding", "Default Camera", "Move up", "space", "While using Default Camera", single:true),
            D("defaultCameraElevateNegativeKeyBinding", "Default Camera", "Move down", "ctrl", "While using Default Camera", single:true),
            D("defaultCameraMoveUpKeyBinding", "Default Camera", "Move forward", "w", "While using Default Camera", single:true),
            D("defaultCameraMoveLeftKeyBinding", "Default Camera", "Move left", "a", "While using Default Camera", single:true),
            D("defaultCameraMoveDownKeyBinding", "Default Camera", "Move backward", "s", "While using Default Camera", single:true),
            D("defaultCameraMoveRightKeyBinding", "Default Camera", "Move right", "d", "While using Default Camera", single:true),
            D("defaultCameraZrotResetKeyBinding", "Default Camera", "Reset Z rotation", "z", "While using Default Camera"),
            D("subRectUp", "Other", "Sub camera frame up", "upArrow", "Frame Move / Size mode", single:true),
            D("subRectDown", "Other", "Sub camera frame down", "downArrow", "Frame Move / Size mode", single:true),
            D("subRectLeft", "Other", "Sub camera frame left", "leftArrow", "Frame Move / Size mode", single:true),
            D("subRectRight", "Other", "Sub camera frame right", "rightArrow", "Frame Move / Size mode", single:true),
            D("splineDrag", "Other", "Spline handle drag", "<Mouse>/leftButton", "While editing a spline")
        };
        private static ShortcutDefinition D(string id, string category, string name, string key, string scope,
            bool single = false, bool modifier = false, bool exact = false) =>
            new ShortcutDefinition(id, category, name, key.StartsWith("<") ? key : "<Keyboard>/" + key, scope, single, modifier, exact);
        internal static ShortcutDefinition Find(string id) => All.First(x => x.Id == id);
    }
}
