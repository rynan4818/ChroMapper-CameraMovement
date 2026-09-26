using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;

namespace ChroMapper_CameraMovement.UserInterface
{
    public class BookmarkMenuUI
    {
        public CameraMovementController movementController;
        public GameObject _cameraMovementBookmarkMenu;
        public TextMeshProUGUI currentBookmarkLabelText;
        public TextMeshProUGUI bookmarkMenuInputLabel;
        public UITextInput bookmarkMenuInputText;
        public Toggle bookmarkSetCheckboxToggle;
        public UIButton quickCommand1Button;
        public UIButton quickCommand2Button;
        public UIButton quickCommand3Button;
        public UIButton quickCommand4Button;
        public UIButton quickCommand5Button;
        private SplineEditor activeEditorInstance;
        private UIButton splineEditButton;
        private TextMeshProUGUI shortcutKeysLabel;
        internal BookmarkCommandEditor CommandEditor;

        public GameObject _bookmarkMoveMenu;
        private BookmarkContainer moveTarget;
        private Beatmap.Base.BaseDifficulty moveMap;

        public void CancelMove()
        {
            moveTarget = null;
            moveMap = null;
            movementController?._bookmarkController?.bookmarkLinesController?.SetMovePreview(null, 0);
            if (_bookmarkMoveMenu != null)
            {
                UI.ClearCurrentInputSelection(_bookmarkMoveMenu);
                _bookmarkMoveMenu.SetActive(false);
            }
        }

        private void OpenMove()
        {
            CommandEditor?.Close();
            if (moveTarget != null) { CancelMove(); return; }
            var controller = movementController._bookmarkController;
            var target = controller.GetBookmark(currentBookmarkNo);
            if (target == null) return;
            // Clear text focus without putting a modal input lock over the playback wheel.
            UI.ClearCurrentInputSelection();
            if (controller.atsc.IsPlaying) controller.atsc.TogglePlaying();
            moveTarget = target;
            moveMap = BeatSaberSongContainer.Instance.Map;
            _bookmarkMoveMenu.SetActive(true);
            UpdateMove();
        }

        public BookmarkContainer UpdateMove()
        {
            if (moveTarget == null)
            {
                if (_bookmarkMoveMenu != null && _bookmarkMoveMenu.activeSelf) CancelMove();
                return null;
            }
            var controller = movementController._bookmarkController;
            if (!Options.Instance.cameraMovementEnable || !_cameraMovementBookmarkMenu.activeInHierarchy ||
                BeatSaberSongContainer.Instance.Map != moveMap || controller.atsc.IsPlaying ||
                !controller.bookmarkContainers.Contains(moveTarget))
            {
                CancelMove();
                return null;
            }
            controller.bookmarkLinesController.SetMovePreview(moveTarget, controller.atsc.CurrentSongBpmTime);
            return moveTarget;
        }

        private void ApplyMove()
        {
            var target = UpdateMove();
            if (target == null) return;
            var controller = movementController._bookmarkController;
            var beat = controller.atsc.CurrentJsonTime;
            CancelMove();
            if (!controller.MoveBookmark(target, beat, out var error))
                PersistentUI.Instance.ShowDialogBox(error, null, PersistentUI.DialogBoxPresetType.Ok);
        }

        private void AddMoveControls(CanvasGroup topBarCanvas)
        {
            var button = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Move", "Move", () => ExecuteShortcut("bookmarkMove"));
            UI.MoveTransform(button.transform, 40, 20, 0.1f, 1, 648, -35);
            _bookmarkMoveMenu = UI.SetMenu(new GameObject("Bookmark Move"), topBarCanvas, () => { },
                170, 42, 0, 0, 0.5f, 0.5f, 0.5f, 0.5f);
            var apply = UI.AddButton(_bookmarkMoveMenu.transform, "Apply", "Apply", ApplyMove);
            UI.MoveTransform(apply.transform, 70, 24, 0.5f, 0.5f, -40, 0);
            var cancel = UI.AddButton(_bookmarkMoveMenu.transform, "Cancel", "Cancel", CancelMove);
            UI.MoveTransform(cancel.transform, 70, 24, 0.5f, 0.5f, 40, 0);
            _bookmarkMoveMenu.SetActive(false);
        }

        public int currentBookmarkNo = 0;
        public bool commandSet = false;

        internal void ExecuteShortcut(string id)
        {
            switch (id)
            {
                case "bookmarkChange":
                    if (currentBookmarkNo > 0) movementController._bookmarkController.BookmarkChange(currentBookmarkNo);
                    break;
                case "bookmarkCheck": OpenCommandEditor(null); break;
                case "bookmarkDelete":
                    if (currentBookmarkNo > 0) movementController._bookmarkController.BookmarkDelete(currentBookmarkNo);
                    break;
                case "bookmarkMove": OpenMove(); break;
            }
        }

        internal void RefreshShortcutLabels()
        {
            if (_cameraMovementBookmarkMenu == null) return;
            foreach (var button in _cameraMovementBookmarkMenu.GetComponentsInChildren<UIButton>(true))
            {
                string id = button.name == "Change" ? "bookmarkChange" : button.name == "Check" ? "bookmarkCheck" :
                    button.name == "Delete" ? "bookmarkDelete" : button.name == "Move" ? "bookmarkMove" : null;
                if (id != null) UI.RemoveTooltips(button.gameObject);
            }
            if (shortcutKeysLabel != null)
                shortcutKeysLabel.text = "Change: " + InputSettings.Current.Binding("bookmarkChange").Display +
                    "   |   Check: " + InputSettings.Current.Binding("bookmarkCheck").Display +
                    "   |   Del: " + InputSettings.Current.Binding("bookmarkDelete").Display +
                    "   |   Move: " + InputSettings.Current.Binding("bookmarkMove").Display;
        }

        public void CurrentBookmarkUpdate(string bookmarkName, int bookmarkNo, float time)
        {
            currentBookmarkNo = bookmarkNo;
            currentBookmarkLabelText.text = bookmarkName;
            bookmarkMenuInputLabel.text = bookmarkNo == 0 ? "No.-" : $"No.{bookmarkNo} [{time:0.####}]";
        }

        internal void OpenCommandEditor(BookmarkContainer target)
        {
            ForceStopSplineEdit();
            CommandEditor.Open(target);
        }

        public void AnchoredPosSave()
        {
            Options.Instance.bookmarkUIAnchoredPosX = _cameraMovementBookmarkMenu.GetComponent<RectTransform>().anchoredPosition.x;
            Options.Instance.bookmarkUIAnchoredPosY = _cameraMovementBookmarkMenu.GetComponent<RectTransform>().anchoredPosition.y;
        }

        public void AddMenu(CanvasGroup topBarCanvas)
        {
            movementController = Plugin.movement;
            //Bookmark
            _cameraMovementBookmarkMenu = UI.SetMenu(new GameObject("CameraMovement Bookmark"), topBarCanvas, AnchoredPosSave, 750, 84, Options.Instance.bookmarkUIAnchoredPosX, Options.Instance.bookmarkUIAnchoredPosY, 0.7f, 0.09f);

            var currentBookmarkLabel = UI.AddLabel(_cameraMovementBookmarkMenu.transform, "", "", TextAlignmentOptions.Left, 12);
            UI.MoveTransform(currentBookmarkLabel.Item1, 400, 20, 0.1f, 1, 210, -15);
            currentBookmarkLabelText = currentBookmarkLabel.Item2;

            var shortcutKeys = UI.AddLabel(_cameraMovementBookmarkMenu.transform, "Shortcut keys", "", TextAlignmentOptions.TopLeft, 10);
            UI.MoveTransform(shortcutKeys.Item1, 730, 30, 0, 1, 375, -65);
            shortcutKeysLabel = shortcutKeys.Item2;
            shortcutKeysLabel.richText = false;
            shortcutKeysLabel.enableWordWrapping = true;
            UI.RemoveTooltips(shortcutKeys.Item1.gameObject);

            var bookmarkSetCheckbox = UI.AddCheckbox(_cameraMovementBookmarkMenu.transform, "Set", "Set", false, (check) =>
            {
                commandSet = check;
            });
            UI.MoveTransform(bookmarkSetCheckbox.Item1, 50, 16, 0.1f, 1, -40, -37);
            UI.MoveTransform(bookmarkSetCheckbox.Item3.transform, 30, 16, 0.1f, 1, -35, -37);
            bookmarkSetCheckboxToggle = bookmarkSetCheckbox.Item3;

            var bookmarkMenuInput = UI.AddTextInput(_cameraMovementBookmarkMenu.transform, "No.-", "No.-", "", (value) =>
            {
                if (activeEditorInstance != null)
                {
                    ForceStopSplineEdit();
                }
            });
            UI.MoveTransform(bookmarkMenuInput.Item1, 150, 16, 0.1f, 1, 10, -15);
            bookmarkMenuInputLabel = bookmarkMenuInput.Item2;
            bookmarkMenuInputLabel.alignment = TextAlignmentOptions.Left;
            UI.MoveTransform(bookmarkMenuInput.Item3.transform, 410, 20, 0.1f, 1, 250, -35);
            bookmarkMenuInputText = bookmarkMenuInput.Item3;
            bookmarkMenuInputText.InputField.textComponent.fontSize = 14;

            var bookmarkMenuCopyButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Copy to Edit", "Copy to Edit", () =>
            {
                bookmarkMenuInputText.InputField.text = currentBookmarkLabelText.text;
                if (activeEditorInstance != null)
                {
                    ForceStopSplineEdit();
                }
            });
            bookmarkMenuCopyButton.Text.fontSize = 9;
            UI.MoveTransform(bookmarkMenuCopyButton.transform, 35, 20, 0.1f, 1, -10, -35);

            var bookmarkMenuClearButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Clear", "Clear", () =>
            {
                bookmarkMenuInputText.InputField.text = "";
                if (activeEditorInstance != null)
                {
                    ForceStopSplineEdit();
                }
            });
            bookmarkMenuClearButton.Text.fontSize = 10;
            UI.MoveTransform(bookmarkMenuClearButton.transform, 30, 20, 0.1f, 1, 25, -35);

            var check = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Check", "Check", () => ExecuteShortcut("bookmarkCheck"));
            UI.MoveTransform(check.transform, 40, 20, 0.1f, 1, 478, -35);

            var bookmarkMenuNewButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "New", "New", () =>
            {
                if (bookmarkMenuInputText.InputField.text.Trim() != "")
                    movementController._bookmarkController.BookmarkNew(bookmarkMenuInputText.InputField.text);
            });
            UI.MoveTransform(bookmarkMenuNewButton.transform, 34, 20, 0.1f, 1, 518, -35);

            var bookmarkMenuChangeButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Change", "Change", () =>
            {
                ExecuteShortcut("bookmarkChange");
            });
            UI.MoveTransform(bookmarkMenuChangeButton.transform, 50, 20, 0.1f, 1, 563, -35);

            var bookmarkMenuDeleteButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Delete", "Del", () =>
            {
                ExecuteShortcut("bookmarkDelete");
            });
            UI.MoveTransform(bookmarkMenuDeleteButton.transform, 34, 20, 0.1f, 1, 608, -35);

            quickCommand1Button = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Command1", Options.Instance.quickCommand1, () =>
            {
                if (commandSet)
                {
                    commandSet = false;
                    bookmarkSetCheckboxToggle.isOn = false;
                    if (bookmarkMenuInputText.InputField.text.Trim() != "")
                    {
                        Options.Instance.quickCommand1 = bookmarkMenuInputText.InputField.text.Trim();
                        quickCommand1Button.SetText(Options.Instance.quickCommand1);
                    }
                }
                else
                {
                    bookmarkMenuInputText.InputField.text += Options.Instance.quickCommand1;
                }
            });
            UI.MoveTransform(quickCommand1Button.transform, 50, 20, 0.1f, 1, 390, -15);

            quickCommand2Button = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Command2", Options.Instance.quickCommand2, () =>
            {
                if (commandSet)
                {
                    commandSet = false;
                    bookmarkSetCheckboxToggle.isOn = false;
                    if (bookmarkMenuInputText.InputField.text.Trim() != "")
                    {
                        Options.Instance.quickCommand2 = bookmarkMenuInputText.InputField.text.Trim();
                        quickCommand2Button.SetText(Options.Instance.quickCommand2);
                    }
                }
                else
                {
                    bookmarkMenuInputText.InputField.text += Options.Instance.quickCommand2;
                }
            });
            UI.MoveTransform(quickCommand2Button.transform, 50, 20, 0.1f, 1, 440, -15);

            quickCommand3Button = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Command3", Options.Instance.quickCommand3, () =>
            {
                if (commandSet)
                {
                    commandSet = false;
                    bookmarkSetCheckboxToggle.isOn = false;
                    if (bookmarkMenuInputText.InputField.text.Trim() != "")
                    {
                        Options.Instance.quickCommand3 = bookmarkMenuInputText.InputField.text.Trim();
                        quickCommand3Button.SetText(Options.Instance.quickCommand3);
                    }
                }
                else
                {
                    bookmarkMenuInputText.InputField.text += Options.Instance.quickCommand3;
                }
            });
            UI.MoveTransform(quickCommand3Button.transform, 50, 20, 0.1f, 1, 490, -15);

            quickCommand4Button = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Command4", Options.Instance.quickCommand4, () =>
            {
                if (commandSet)
                {
                    commandSet = false;
                    bookmarkSetCheckboxToggle.isOn = false;
                    if (bookmarkMenuInputText.InputField.text.Trim() != "")
                    {
                        Options.Instance.quickCommand4 = bookmarkMenuInputText.InputField.text.Trim();
                        quickCommand4Button.SetText(Options.Instance.quickCommand4);
                    }
                }
                else
                {
                    bookmarkMenuInputText.InputField.text += Options.Instance.quickCommand4;
                }
            });
            UI.MoveTransform(quickCommand4Button.transform, 50, 20, 0.1f, 1, 540, -15);

            quickCommand5Button = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Command5", Options.Instance.quickCommand5, () =>
            {
                if (commandSet)
                {
                    commandSet = false;
                    bookmarkSetCheckboxToggle.isOn = false;
                    if (bookmarkMenuInputText.InputField.text.Trim() != "")
                    {
                        Options.Instance.quickCommand5 = bookmarkMenuInputText.InputField.text.Trim();
                        quickCommand5Button.SetText(Options.Instance.quickCommand5);
                    }
                }
                else
                {
                    bookmarkMenuInputText.InputField.text += Options.Instance.quickCommand5;
                }
            });
            UI.MoveTransform(quickCommand5Button.transform, 50, 20, 0.1f, 1, 590, -15);

            splineEditButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Spline", "Spline", OnSplineEditButtonPressed);
            splineEditButton.Text.fontSize = 10;
            UI.MoveTransform(splineEditButton.transform, 50, 20, 0.1f, 1, 640, -15);

            AddMoveControls(topBarCanvas);
            CommandEditor = new BookmarkCommandEditor(this, topBarCanvas);
            RefreshShortcutLabels();
            _cameraMovementBookmarkMenu.SetActive(Options.Instance.cameraMovementEnable && Options.Instance.bookmarkEdit);
        }

        /// <summary>
        /// Spline 編集ボタンが押された時のトグルロジック
        /// </summary>
        private void OnSplineEditButtonPressed()
        {
            CommandEditor?.Close();
            if (activeEditorInstance == null)
            {
                string command = bookmarkMenuInputText.InputField.text.Trim();
                if (!command.StartsWith("spline", System.StringComparison.OrdinalIgnoreCase) && !command.StartsWith("bspline", System.StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogWarning("SplineEditor: spline コマンドではありません。");
                    return;
                }
                SplineEditor editorInstance = null;
                try
                {
                    editorInstance = new GameObject("SplineEditor_Instance").AddComponent<SplineEditor>();
                    editorInstance.StartEditing(command);
                    if (!editorInstance.IsEditing)
                    {
                        Object.Destroy(editorInstance.gameObject);
                        SetSplineEditUiState(false);
                        return;
                    }

                    activeEditorInstance = editorInstance;
                    SetSplineEditUiState(true);
                }
                catch (System.Exception e)
                {
                    Debug.LogError($"SplineEditor: 編集の開始に失敗しました。{e.Message}");
                    if (editorInstance != null)
                        Object.Destroy(editorInstance.gameObject);
                    activeEditorInstance = null;
                    SetSplineEditUiState(false);
                }
            }
            else
            {
                CompleteSplineEdit();
            }
        }

        private void SetSplineEditUiState(bool active)
        {
            if (splineEditButton != null)
                splineEditButton.SetText(active ? "Complete" : "Spline");

            if (bookmarkMenuInputText?.InputField != null)
                bookmarkMenuInputText.InputField.interactable = !active;
        }

        private void CompleteSplineEdit()
        {
            var editor = activeEditorInstance;
            activeEditorInstance = null;

            try
            {
                if (editor == null)
                    return;

                var newCommand = editor.CompleteEditingAndDestroy();
                if (bookmarkMenuInputText?.InputField != null)
                    bookmarkMenuInputText.InputField.text = newCommand;
            }
            finally
            {
                SetSplineEditUiState(false);
            }
        }

        /// <summary>
        /// 他の操作によって Spline 編集を強制停止する処理
        /// </summary>
        public void ForceStopSplineEdit()
        {
            CommandEditor?.Close();
            CancelMove();
            var editor = activeEditorInstance;
            activeEditorInstance = null;

            try
            {
                editor?.CancelEditingAndDestroy();
            }
            finally
            {
                SetSplineEditUiState(false);
            }
        }
    }
}
