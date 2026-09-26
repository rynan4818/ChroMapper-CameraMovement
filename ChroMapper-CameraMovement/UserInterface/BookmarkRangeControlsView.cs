using System;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace ChroMapper_CameraMovement.UserInterface
{
    internal sealed class BookmarkRangeControlsView
    {
        private readonly UITextInput beforeInput, afterInput;
        private readonly UIButton beforeMinus, beforePlus, afterMinus, afterPlus;

        internal BookmarkRangeControlsView(Transform parent, Action<bool, string> commit, Action<bool, int> step)
        {
            Label(parent, "Before label", "Before", -140);
            beforeInput = CountInput(parent, "Before", -59, value => commit(true, value));
            beforeMinus = CountButton(parent, "Before minus", "-", -99, () => step(true, -1));
            beforePlus = CountButton(parent, "Before plus", "+", -19, () => step(true, 1));
            Label(parent, "After label", "After", 28);
            afterInput = CountInput(parent, "After", 109, value => commit(false, value));
            afterMinus = CountButton(parent, "After minus", "-", 69, () => step(false, -1));
            afterPlus = CountButton(parent, "After plus", "+", 149, () => step(false, 1));
            UI.SetTextInputFocusMove(beforeInput, afterInput);
            UI.SetTextInputFocusMove(afterInput, beforeInput);
        }

        internal void SetCounts(int beforeCount, int afterCount)
        {
            beforeInput.InputField.SetTextWithoutNotify(beforeCount.ToString(CultureInfo.InvariantCulture));
            afterInput.InputField.SetTextWithoutNotify(afterCount.ToString(CultureInfo.InvariantCulture));
        }

        internal void SetInteractable(bool ready, int beforeCount, int afterCount, int beforeMax, int afterMax)
        {
            beforeInput.InputField.interactable = ready && beforeMax > 0;
            afterInput.InputField.interactable = ready && afterMax > 0;
            beforeMinus.Button.interactable = ready && beforeCount > 0;
            beforePlus.Button.interactable = ready && beforeCount < beforeMax;
            afterMinus.Button.interactable = ready && afterCount > 0;
            afterPlus.Button.interactable = ready && afterCount < afterMax;
        }

        private static void Label(Transform parent, string name, string value, float x)
        {
            var pair = UI.AddLabel(parent, name, value, TextAlignmentOptions.Center, 11);
            UI.MoveTransform(pair.Item1, 48, 24, 0.5f, 1, x, -340);
            pair.Item2.raycastTarget = false;
        }

        private static UITextInput CountInput(Transform parent, string name, float x, Action<string> commit)
        {
            var input = UI.AddTextInput(parent, name + " count", "0", TextAlignmentOptions.Center, 12, _ => { });
            UI.MoveTransform(input.transform, 48, 24, 0.5f, 1, x, -340);
            input.InputField.contentType = TMP_InputField.ContentType.IntegerNumber;
            input.InputField.lineType = TMP_InputField.LineType.SingleLine;
            input.InputField.characterLimit = 10;
            input.InputField.onFocusSelectAll = true;
            input.InputField.textComponent.richText = false;
            input.InputField.onEndEdit.AddListener(value => commit(value));
            UI.RemoveTooltips(input.gameObject);
            return input;
        }

        private static UIButton CountButton(Transform parent, string name, string caption, float x, Action click)
        {
            var button = UI.AddButton(parent, name, caption, 12, () => click());
            UI.MoveTransform(button.transform, 22, 24, 0.5f, 1, x, -340);
            UI.RemoveTooltips(button.gameObject);
            return button;
        }
    }
}
