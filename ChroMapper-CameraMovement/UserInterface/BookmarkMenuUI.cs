using System.Linq;
using TMPro;
using ChroMapper_CameraMovement.Util;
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
        private UIDropdown quickCommandDropdown;
        private UIButton quickCommandApplyButton;
        private EasingPicker easingPicker;
        private string[] quickCommands = new string[0];
        private SplineEditor activeEditorInstance;
        private UIButton splineEditButton;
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
            easingPicker?.Hide();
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
            UI.MoveTransform(button.transform, 38, 20, 0, 1, 723, -38);
            UI.RemoveTooltips(button.gameObject);
            _bookmarkMoveMenu = UI.SetMenu(new GameObject("Bookmark Move"), topBarCanvas, () => { },
                170, 42, 0, 0, 0.5f, 0.5f, 0.5f, 0.5f);
            var apply = UI.AddButton(_bookmarkMoveMenu.transform, "Apply", "Apply", ApplyMove);
            UI.MoveTransform(apply.transform, 70, 24, 0.5f, 0.5f, -40, 0);
            var cancel = UI.AddButton(_bookmarkMoveMenu.transform, "Cancel", "Cancel", CancelMove);
            UI.MoveTransform(cancel.transform, 70, 24, 0.5f, 0.5f, 40, 0);
            _bookmarkMoveMenu.SetActive(false);
        }

        public int currentBookmarkNo = 0;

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
            _cameraMovementBookmarkMenu = UI.SetMenu(new GameObject("CameraMovement Bookmark"), topBarCanvas, AnchoredPosSave, 750, 55, Options.Instance.bookmarkUIAnchoredPosX, Options.Instance.bookmarkUIAnchoredPosY, 0.7f, 0.09f);

            var currentBookmarkLabel = UI.AddLabel(_cameraMovementBookmarkMenu.transform, "", "", TextAlignmentOptions.Left, 12);
            UI.MoveTransform(currentBookmarkLabel.Item1, 448, 20, 0, 1, 306, -14);
            currentBookmarkLabelText = currentBookmarkLabel.Item2;

            currentBookmarkLabelText.overflowMode = TextOverflowModes.Ellipsis;
            currentBookmarkLabelText.enableWordWrapping = false;
            currentBookmarkLabelText.richText = false;

            var bookmarkMenuInput = UI.AddTextInput(_cameraMovementBookmarkMenu.transform, "No.-", "No.-", "", (value) =>
            {
                if (activeEditorInstance != null)
                {
                    ForceStopSplineEdit();
                }
                RefreshTransition();
            });
            UI.MoveTransform(bookmarkMenuInput.Item1, 70, 20, 0, 1, 43, -14);
            bookmarkMenuInputLabel = bookmarkMenuInput.Item2;
            bookmarkMenuInputLabel.alignment = TextAlignmentOptions.Left;
            bookmarkMenuInputLabel.overflowMode = TextOverflowModes.Ellipsis;
            bookmarkMenuInputLabel.enableWordWrapping = false;
            UI.MoveTransform(bookmarkMenuInput.Item3.transform, 496, 20, 0, 1, 326, -38);
            bookmarkMenuInputText = bookmarkMenuInput.Item3;
            bookmarkMenuInputText.name = "Command input";
            bookmarkMenuInputText.InputField.textComponent.fontSize = 14;

            var bookmarkMenuCopyButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Copy to Edit", "Copy", () =>
            {
                bookmarkMenuInputText.InputField.text = currentBookmarkLabelText.text;
                if (activeEditorInstance != null)
                {
                    ForceStopSplineEdit();
                }
            });
            bookmarkMenuCopyButton.Text.fontSize = 10;
            UI.MoveTransform(bookmarkMenuCopyButton.transform, 34, 20, 0, 1, 25, -38);

            var bookmarkMenuClearButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Clear", "Clear", () =>
            {
                bookmarkMenuInputText.InputField.text = "";
                if (activeEditorInstance != null)
                {
                    ForceStopSplineEdit();
                }
            });
            bookmarkMenuClearButton.Text.fontSize = 10;
            UI.MoveTransform(bookmarkMenuClearButton.transform, 30, 20, 0, 1, 60, -38);

            var check = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Check", "Check", () => ExecuteShortcut("bookmarkCheck"));
            UI.MoveTransform(check.transform, 38, 20, 0, 1, 643, -14);
            UI.RemoveTooltips(check.gameObject);

            var bookmarkMenuNewButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "New", "New", () =>
            {
                if (bookmarkMenuInputText.InputField.text.Trim() != "")
                    movementController._bookmarkController.BookmarkNew(bookmarkMenuInputText.InputField.text);
            });
            UI.MoveTransform(bookmarkMenuNewButton.transform, 34, 20, 0, 1, 594, -38);

            var bookmarkMenuChangeButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Change", "Change", () =>
            {
                ExecuteShortcut("bookmarkChange");
            });
            UI.MoveTransform(bookmarkMenuChangeButton.transform, 54, 20, 0, 1, 641, -38);
            UI.RemoveTooltips(bookmarkMenuChangeButton.gameObject);

            var bookmarkMenuDeleteButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Delete", "Del", () =>
            {
                ExecuteShortcut("bookmarkDelete");
            });
            UI.MoveTransform(bookmarkMenuDeleteButton.transform, 30, 20, 0, 1, 686, -38);
            UI.RemoveTooltips(bookmarkMenuDeleteButton.gameObject);

            quickCommandDropdown = UI.AddDropdown(_cameraMovementBookmarkMenu.transform,
                new System.Collections.Generic.List<string>(), 0, _ => { });
            quickCommandDropdown.name = "Quick commands";
            UI.MoveTransform(quickCommandDropdown.transform, 64, 20, 0, 1, 589, -14);
            UI.ConfigureQuickCommandDropdown(quickCommandDropdown, 11);
            quickCommandApplyButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Insert quick command", "+", 13, () =>
            {
                int selected = quickCommandDropdown.Dropdown.value;
                if (selected >= 0 && selected < quickCommands.Length)
                    bookmarkMenuInputText.InputField.text += quickCommands[selected];
            });
            UI.MoveTransform(quickCommandApplyButton.transform, 20, 20, 0, 1, 544, -14);
            RefreshQuickCommands();
            var transition = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Transition", "Ease", 11, ToggleTransition);
            UI.MoveTransform(transition.transform, 32, 20, 0, 1, 681, -14);
            UI.RemoveTooltips(quickCommandApplyButton.gameObject);
            UI.RemoveTooltips(transition.gameObject);

            splineEditButton = UI.AddButton(_cameraMovementBookmarkMenu.transform, "Spline", "Spline", OnSplineEditButtonPressed);
            splineEditButton.Text.fontSize = 10;
            UI.MoveTransform(splineEditButton.transform, 42, 20, 0, 1, 721, -14);

            AddMoveControls(topBarCanvas);
            foreach (var button in _cameraMovementBookmarkMenu.GetComponentsInChildren<UIButton>())
            {
                // The compact buttons keep only two pixels of horizontal padding.
                var textRect = button.Text.rectTransform;
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = new Vector2(2, 0);
                textRect.offsetMax = new Vector2(-2, 0);
                button.Text.margin = Vector4.zero;
                button.Text.enableWordWrapping = false;
                button.Text.fontSize = Mathf.Min(button.Text.fontSize, 11);
            }
            CommandEditor = new BookmarkCommandEditor(this, topBarCanvas);
            easingPicker = new EasingPicker((RectTransform)_cameraMovementBookmarkMenu.transform, SelectTransition, true);
            _cameraMovementBookmarkMenu.AddComponent<PanelLifetime>().Closed = () => easingPicker.Hide();
            RefreshTransition();
            _cameraMovementBookmarkMenu.SetActive(Options.Instance.cameraMovementEnable && Options.Instance.bookmarkEdit);
        }

        internal void RefreshQuickCommands()
        {
            if (quickCommandDropdown == null) return;
            int index = quickCommandDropdown.Dropdown.value;
            string selected = index >= 0 && index < quickCommands.Length ? quickCommands[index] : null;
            // stop is always available, first, and selected when the toolbar is created.
            // The editable list remains separate so existing saved commands are preserved.
            quickCommands = new[] { "stop" }.Concat(Options.Instance.QuickCommands).ToArray();
            quickCommandDropdown.SetOptions(quickCommands.Select(value => value.Replace("\r", " ").Replace("\n", " ")).ToList());
            int next = System.Array.IndexOf(quickCommands, selected);
            quickCommandDropdown.Dropdown.SetValueWithoutNotify(next >= 0 ? next : 0);
            quickCommandDropdown.Dropdown.RefreshShownValue();
            quickCommandDropdown.Dropdown.interactable = true;
            quickCommandApplyButton.Button.interactable = true;
        }

        private void ToggleTransition()
        {
            if (easingPicker.Root.activeSelf) { easingPicker.Hide(); return; }
            ForceStopSplineEdit();
            RefreshTransition();
            easingPicker.Toggle();
        }

        private void RefreshTransition()
            => easingPicker?.Refresh(TransitionInput.Read(bookmarkMenuInputText.InputField.text), activeEditorInstance == null);

        private void SelectTransition(string code)
        {
            if (activeEditorInstance != null) return;
            if (TransitionInput.TryReplace(bookmarkMenuInputText.InputField.text, code, out var updated, out _))
                bookmarkMenuInputText.InputField.text = updated;
            RefreshTransition();
        }

        internal void Tick()
        {
            CommandEditor?.Tick();
            if (easingPicker == null) return;
            if (!Options.Instance.cameraMovementEnable || _cameraMovementBookmarkMenu == null || !_cameraMovementBookmarkMenu.activeInHierarchy)
                easingPicker.Hide();
            else if (easingPicker.Root.activeSelf) easingPicker.TickPlacement();
        }

        /// <summary>
        /// Spline 編集ボタンが押された時のトグルロジック
        /// </summary>
        private void OnSplineEditButtonPressed()
        {
            easingPicker?.Hide();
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

            if (bookmarkMenuInputText != null && bookmarkMenuInputText.InputField != null)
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
                if (bookmarkMenuInputText != null && bookmarkMenuInputText.InputField != null)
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
            easingPicker?.Hide();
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
