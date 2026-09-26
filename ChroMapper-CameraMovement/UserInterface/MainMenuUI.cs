using UnityEngine;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using System.Text.RegularExpressions;
using TMPro;
using System;

namespace ChroMapper_CameraMovement.UserInterface
{
    public class MainMenuUI
    {
        public GameObject _cameraMovementMainMenu;
        public static CameraMovementController movementController;
        public static GameObject cm_MapEditorCamera;
        public UIButton mainMenuCounterButton;
        public float counterOffset = 0;

        internal void RefreshKeybindLabels()
        {
            if (_cameraMovementMainMenu == null) return;
            foreach (var button in _cameraMovementMainMenu.GetComponentsInChildren<UIButton>(true))
            {
                if (button.name == "Script Mapper Run")
                {
                    var caption = "Script Mapper Run [" + InputSettings.Current.Binding("scriptMapperKeyBinding").Display + "]";
                    button.SetText(caption);
                    button.Text.enableWordWrapping = false;
                    button.Text.overflowMode = TextOverflowModes.Ellipsis;
                    UI.RemoveTooltips(button.gameObject);
                    if (button.Text.GetPreferredValues(caption).x > ((RectTransform)button.transform).rect.width - 10)
                        button.gameObject.AddComponent<Tooltip>().TooltipOverride = caption;
                }
            }
        }

        public void UpdateCounter()
        {
            var counter = CameraMovementController.atsc.CurrentSeconds - counterOffset;
            mainMenuCounterButton.Text.text = $"{Math.Truncate(counter)} s:{Math.Round(counter % 1.0f *60)} f";
        }

        public void AnchoredPosSave()
        {
            Options.Instance.mainMenuUIAnchoredPosX = _cameraMovementMainMenu.GetComponent<RectTransform>().anchoredPosition.x;
            Options.Instance.mainMenuUIAnchoredPosY = _cameraMovementMainMenu.GetComponent<RectTransform>().anchoredPosition.y;
        }

        public void AddMenu(CanvasGroup topBarCanvas)
        {
            movementController = Plugin.movement;
            //Main Menu
            _cameraMovementMainMenu = UI.SetMenu(new GameObject("CameraMovement Menu"), topBarCanvas, AnchoredPosSave, 170, 340, Options.Instance.mainMenuUIAnchoredPosX, Options.Instance.mainMenuUIAnchoredPosY);
            var cameraMovementTitle = UI.AddCheckbox(_cameraMovementMainMenu.transform, "CameraMovement", "CameraMovement", new Vector2(-17, -19), Options.Instance.cameraMovementEnable, (check) =>
            {
                Options.Instance.cameraMovementEnable = check;
                if (check)
                {
                    UI._bookmarkMenuUI._cameraMovementBookmarkMenu.SetActive(Options.Instance.bookmarkEdit);
                    UI._cameraControlMenuUI._cameraControlMenu.SetActive(Options.Instance.cameraControl);
                    Plugin.movement.KeyEnable();
                }
                else
                {
                    UI.HideMenu(UI._bookmarkMenuUI._cameraMovementBookmarkMenu, false);
                    UI.HideMenu(UI._cameraControlMenuUI._cameraControlMenu, false);
                    UI.HideMenu(UI._settingMenuUI._cameraMovementSettingMenu, false);
                    UI.HideMenu(UI._multiDisplayUI._cameraMovementMultiDisplay, false);
                    UI.HideMenu(UI._movementPlayerUI._movementPlayerMenu, false);
                    UI.HideMenu(UI._packageExportMenuUI._cameraMovementPackageExportMenu, false);
                    Plugin.movement.ShutdownPluginRuntimeState(false);
                }
                movementController._bookmarkController?.BookMarkChangeUpdate();
                movementController.Reload();
            });
            cameraMovementTitle.Item2.fontSize = 16;
            cameraMovementTitle.Item2.alignment = TextAlignmentOptions.Center;
            UI.MoveTransform(cameraMovementTitle.Item1, 110, 24, 0.5f, 1, 0, -15);
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "Movement Enable", "Movement Enable", new Vector2(0, -40), Options.Instance.movement, (check) =>
            {
                Options.Instance.movement = check;
                if (!Options.Instance.cameraMovementEnable) return;
                movementController.Reload();
                UI.KeyDisableCheck();
            });
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "UI Hidden", "UI Hidden", new Vector2(0, -55), Options.Instance.uIhidden, (check) =>
            {
                Options.Instance.uIhidden = check;
                if (!Options.Instance.cameraMovementEnable) return;
                movementController.UiHidden();
                UI.KeyDisableCheck();
            });
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "NJS Editor Scale", "NJS Editor Scale", new Vector2(0, -70), Settings.Instance.NoteJumpSpeedForEditorScale, (check) =>
            {
                Settings.Instance.NoteJumpSpeedForEditorScale = check;
                Settings.ManuallyNotifySettingUpdatedEvent("NoteJumpSpeedForEditorScale", Settings.Instance.NoteJumpSpeedForEditorScale);
            });
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "Turn To Head", "Turn To Head", new Vector2(0, -85), Options.Instance.turnToHead, (check) =>
            {
                Options.Instance.turnToHead = check;
                if (!Options.Instance.cameraMovementEnable) return;
                movementController.Reload();
            });
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "Avatar", "Avatar", new Vector2(0, -100), Options.Instance.avatar, (check) =>
            {
                Options.Instance.avatar = check;
                if (!Options.Instance.cameraMovementEnable) return;
                movementController.Reload();
            });
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "Bookmark Lines", "Bookmark Lines", new Vector2(0, -115), Options.Instance.bookmarkLines, (check) =>
            {
                Options.Instance.bookmarkLines = check;
                if (!Options.Instance.cameraMovementEnable) return;
                movementController.Reload();
                UI.KeyDisableCheck();
            });
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "Sub Camera", "Sub Camera", new Vector2(0, -130), Options.Instance.subCamera, (check) =>
            {
                Options.Instance.subCamera = check;
                if (!Options.Instance.cameraMovementEnable) return;
                movementController.Reload();
                UI.KeyDisableCheck();
            });
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "Bookmark Edit", "Bookmark Edit", new Vector2(0, -145), Options.Instance.bookmarkEdit, (check) =>
            {
                Options.Instance.bookmarkEdit = check;
                if (!Options.Instance.cameraMovementEnable) return;
                if (check)
                    UI._bookmarkMenuUI._cameraMovementBookmarkMenu.SetActive(true);
                else
                    UI.HideMenu(UI._bookmarkMenuUI._cameraMovementBookmarkMenu, false);
                UI.KeyDisableCheck();
            });
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "Camera Control", "Camera Control", new Vector2(0, -160), Options.Instance.cameraControl, (check) =>
            {
                Options.Instance.cameraControl = check;
                if (!Options.Instance.cameraMovementEnable) return;
                if (check)
                    UI._cameraControlMenuUI._cameraControlMenu.SetActive(true);
                else
                    UI.HideMenu(UI._cameraControlMenuUI._cameraControlMenu, false);
                UI.KeyDisableCheck();
            });
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "Movement Player", "Movement Player", new Vector2(0, -175), Options.Instance.movementPlayer, (check) =>
            {
                Options.Instance.movementPlayer = check;
                if (!Options.Instance.cameraMovementEnable) return;
                movementController.Reload();
            });
            UI.AddCheckbox(_cameraMovementMainMenu.transform, "OSC Sender", "OSC Sender", new Vector2(0, -190), movementController.oscSender, (check) =>
            {
                movementController.oscSender = check;
                if (!Options.Instance.cameraMovementEnable) return;
                movementController.OscSenderSet();
            });

            var mainMenuMoreSettingsButton = UI.AddButton(_cameraMovementMainMenu.transform, "More Settings", "More Settings", () =>
            {
                if (!Options.Instance.cameraMovementEnable) return;
                UI._settingMenuUI._cameraMovementSettingMenu.SetActive(true);
                UI.KeyDisableCheck();
            });
            UI.MoveTransform(mainMenuMoreSettingsButton.transform, 70, 23, 0.28f, 1, 0, -212);

            var mainMenuReloadButton = UI.AddButton(_cameraMovementMainMenu.transform, "Reload", "Reload", () =>
            {
                if (!Options.Instance.cameraMovementEnable) return;
                movementController.Reload();
            });
            UI.MoveTransform(mainMenuReloadButton.transform, 70, 23, 0.72f, 1, 0, -212);

            var mainMenuMultiDisplayButton = UI.AddButton(_cameraMovementMainMenu.transform, "Multi Display", "Multi Display", () =>
            {
                if (!Options.Instance.cameraMovementEnable) return;
                UI._multiDisplayUI._cameraMovementMultiDisplay.SetActive(true);
                UI.KeyDisableCheck();
            });
            UI.MoveTransform(mainMenuMultiDisplayButton.transform, 70, 23, 0.28f, 1, 0, -238);

            var regexKey = new Regex(@"<\w+>/");
            var mainMenuScriptMapperRunButton = UI.AddButton(_cameraMovementMainMenu.transform, "Script Mapper Run", $"Script Mapper Run [{regexKey.Replace(Options.Instance.scriptMapperKeyBinding, "").ToUpper()}]", () =>
            {
                if (!Options.Instance.cameraMovementEnable) return;
                ScriptMapperController.Instance.ScriptMapperRun();
            });
            UI.MoveTransform(mainMenuScriptMapperRunButton.transform, 70, 23, 0.72f, 1, 0, -238);

            var mainMenuSettingSaveButton = UI.AddButton(_cameraMovementMainMenu.transform, "Setting Save", "Setting Save", () =>
            {
                Options.Instance.SettingSave();
            });
            UI.MoveTransform(mainMenuSettingSaveButton.transform, 70, 23, 0.28f, 1, 0, -264);

            var movementPlayerButton = UI.AddButton(_cameraMovementMainMenu.transform, "Movement Player", "Movement Player", () =>
            {
                if (!Options.Instance.cameraMovementEnable) return;
                UI._movementPlayerUI.settingBackup();
                UI._movementPlayerUI._movementPlayerMenu.SetActive(true);
                UI.KeyDisableCheck();
            });
            UI.MoveTransform(movementPlayerButton.transform, 70, 23, 0.72f, 1, 0, -264);

            var packageExportButton = UI.AddButton(_cameraMovementMainMenu.transform, "Export Package", "Export Package", () =>
            {
                if (!Options.Instance.cameraMovementEnable) return;
                UI._packageExportMenuUI.OpenMenu();
            });
            UI.MoveTransform(packageExportButton.transform, 70, 23, 0.28f, 1, 0, -290);

            var mainMenuCloseButton = UI.AddButton(_cameraMovementMainMenu.transform, "Close", "Close", () =>
            {
                UI.HideMenu(_cameraMovementMainMenu, false);
            });
            UI.MoveTransform(mainMenuCloseButton.transform, 70, 23, 0.72f, 1, 0, -290);

            mainMenuCounterButton = UI.AddButton(_cameraMovementMainMenu.transform, "Counter", "0 s:0 f", () =>
            {
                counterOffset = CameraMovementController.atsc.CurrentSeconds;
                UpdateCounter();
            });
            UI.MoveTransform(mainMenuCounterButton.transform, 70, 23, 0.28f, 1, 0, -316);

            RefreshKeybindLabels();
            _cameraMovementMainMenu.SetActive(false);
            UI._extensionBtn.Click = () =>
            {
                if (_cameraMovementMainMenu.activeSelf)
                    UI.HideMenu(_cameraMovementMainMenu, false);
                else
                    _cameraMovementMainMenu.SetActive(true);
            };
        }
    }
}
