using System;
using System.Collections.Generic;
using System.Linq;
using ChroMapper_CameraMovement.Configuration;
using TMPro;
using UnityEngine;

namespace ChroMapper_CameraMovement.UserInterface
{
    internal sealed class QuickCommandMenuUI
    {
        internal GameObject Root { get; }
        internal bool IsOpen => Root != null && Root.activeInHierarchy;
        private readonly Action<Options> saveOptions;
        private readonly UIDropdown list;
        private readonly UITextInput command;
        private readonly UIButton add, update, remove;
        private readonly TextMeshProUGUI message;
        private List<string> draft = new List<string>();
        private bool refreshing;

        internal QuickCommandMenuUI(CanvasGroup canvas, Action<Options> saveOptions = null)
        {
            this.saveOptions = saveOptions ?? (options => options.SettingSave());
            Root = UI.SetMenu(new GameObject("Quick Commands"), canvas, () => { }, 440, 264, -55, -20);
            UI.AddLabel(Root.transform, "Title", "Quick Commands", new Vector2(0, -18), 400);
            list = UI.AddDropdown(Root.transform, new List<string> { "(empty)" }, 0, index =>
            {
                if (!refreshing) Select(index);
            });
            list.name = "Command list";
            UI.MoveTransform(list.transform, 400, 26, 0, 1, 220, -50);
            UI.ConfigureQuickCommandDropdown(list, 12);
            command = UI.AddTextInput(Root.transform, "Command", "", TextAlignmentOptions.TopLeft, 12, _ => RefreshButtons());
            UI.MoveTransform(command.transform, 400, 72, 0, 1, 220, -106);
            command.InputField.lineType = TMP_InputField.LineType.MultiLineNewline;
            command.InputField.textComponent.richText = false;
            command.InputField.textComponent.enableWordWrapping = true;
            add = Button("Add", 100, -162, () =>
            {
                string value = command.InputField.text.Trim();
                if (value.Length == 0) return;
                draft.Add(value); RefreshList(draft.Count - 1);
            });
            update = Button("Update", 180, -162, () =>
            {
                string value = command.InputField.text.Trim();
                int index = list.Dropdown.value;
                if (value.Length == 0 || index < 0 || index >= draft.Count) return;
                draft[index] = value; RefreshList(index);
            });
            remove = Button("Remove", 260, -162, () =>
            {
                int index = list.Dropdown.value;
                if (index < 0 || index >= draft.Count) return;
                draft.RemoveAt(index); RefreshList(Mathf.Min(index, draft.Count - 1));
            });
            message = UI.AddLabel(Root.transform, "Status", "", TextAlignmentOptions.Center, 11).Item2;
            UI.MoveTransform(message.transform, 400, 34, 0, 1, 220, -199);
            message.richText = false; message.enableWordWrapping = true;
            Button("Save", 300, -240, Save);
            Button("Cancel", 380, -240, Close);
            Root.AddComponent<PanelLifetime>().Closed = () =>
            {
                UI.ClearCurrentInputSelection(Root);
                list.Dropdown.Hide();
                UI.KeyDisableCheck();
            };
            Root.SetActive(false);
        }

        private UIButton Button(string caption, float x, float y, UnityEngine.Events.UnityAction click)
        {
            var button = UI.AddButton(Root.transform, caption, caption, 12, click);
            UI.MoveTransform(button.transform, 72, 26, 0, 1, x, y);
            UI.RemoveTooltips(button.gameObject);
            return button;
        }

        internal void Open()
        {
            UI.ClearCurrentInputSelection();
            UI.HideMenu(UI._settingMenuUI?._cameraMovementSettingMenu, false);
            draft = Options.Instance.QuickCommands.ToList();
            message.text = "Add / Update / Remove, then Save. Cancel discards changes.";
            RefreshList(0);
            Root.SetActive(true); Root.transform.SetAsLastSibling();
            UI.KeyDisableCheck();
        }

        private void RefreshList(int selected)
        {
            refreshing = true;
            try
            {
                list.SetOptions(draft.Count == 0 ? new List<string> { "(empty)" }
                    : draft.Select((value, index) => (index + 1) + ". " + value.Replace("\r", " ").Replace("\n", " ")).ToList());
                list.Dropdown.SetValueWithoutNotify(Mathf.Clamp(selected, 0, Mathf.Max(0, draft.Count - 1)));
                list.Dropdown.RefreshShownValue();
                list.Dropdown.interactable = draft.Count != 0;
            }
            finally { refreshing = false; }
            Select(list.Dropdown.value);
        }

        private void Select(int index)
        {
            command.InputField.SetTextWithoutNotify(index >= 0 && index < draft.Count ? draft[index] : "");
            RefreshButtons();
        }

        private void RefreshButtons()
        {
            bool hasText = !string.IsNullOrWhiteSpace(command.InputField.text);
            if (add != null) add.Button.interactable = hasText;
            if (update != null) update.Button.interactable = hasText && draft.Count != 0;
            if (remove != null) remove.Button.interactable = draft.Count != 0;
        }

        private void Save()
        {
            var options = Options.Instance;
            var previous = options.HasQuickCommandList ? options.QuickCommands : null;
            options.SetQuickCommands(draft);
            try { saveOptions(options); }
            catch (Exception e)
            {
                options.SetQuickCommands(previous);
                message.text = "Save failed: " + e.Message;
                return;
            }
            UI._bookmarkMenuUI?.RefreshQuickCommands();
            Close();
        }

        internal void Close()
        {
            if (Root != null) UI.HideMenu(Root);
        }
    }
}
