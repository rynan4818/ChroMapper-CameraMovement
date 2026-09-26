using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;
using System.Collections.Generic;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace ChroMapper_CameraMovement.Input
{
    internal static class BookmarkShortcuts
    {
        private static readonly List<InputAction> actions = new List<InputAction>();
        internal static void Initialize()
        {
            Dispose();
            foreach (var id in new[] { "bookmarkChange", "bookmarkCheck", "bookmarkDelete", "bookmarkMove" })
            {
                var action = new InputAction(id, InputActionType.Button);
                CameraInputBindings.Single(action, id);
                action.performed += context => {
                    if (!CameraInputBindings.ShouldDispatch(context) || !CanExecute(id)) return;
                    UI.ClearCurrentInputSelection();
                    UI._bookmarkMenuUI.ExecuteShortcut(id);
                };
                actions.Add(action);
            }
            RefreshEnabled();
        }
        internal static bool CanExecute(string id)
        {
            var menu = UI._bookmarkMenuUI;
            if (!Options.Instance.cameraMovementEnable || CoreInputPolicy.Capturing || UI._inputSettingsMenu?.IsOpen == true ||
                menu?._cameraMovementBookmarkMenu == null || !menu._cameraMovementBookmarkMenu.activeInHierarchy ||
                menu.CommandEditor?.Root.activeInHierarchy == true || PauseManager.IsPaused || SceneTransitionManager.IsLoading) return false;
            if (PersistentUI.Instance != null && (PersistentUI.Instance.DialogBoxIsEnabled || PersistentUI.Instance.InputBoxIsEnabled)) return false;
            if (!string.IsNullOrEmpty(UnityEngine.Input.compositionString)) return false;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (UI.TextInputLocked)
            {
                var field = menu.bookmarkMenuInputText;
                if (field == null || selected == null || !selected.transform.IsChildOf(field.transform)) return false;
                return InputSettings.Current.Binding(id).SafeInText;
            }
            return selected == null || UI.IsPluginUIObject(selected);
        }
        internal static void RefreshEnabled()
        {
            bool enable = Options.Instance.cameraMovementEnable && !CoreInputPolicy.Capturing;
            foreach (var action in actions) { if (enable) action.Enable(); else action.Disable(); }
        }
        internal static void Dispose()
        {
            foreach (var action in actions) { CameraInputBindings.Forget(action); action.Dispose(); }
            actions.Clear();
        }
        internal static void Suspend() { foreach (var action in actions) action.Disable(); }
    }
}
