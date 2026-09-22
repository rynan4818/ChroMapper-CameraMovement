using System;
using System.Collections.Generic;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Util;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChroMapper_CameraMovement.UserInterface
{
    internal sealed class EasingPicker
    {
        internal GameObject Root { get; }
        private const float Width = 248, Height = 402, Gap = 8;
        private readonly RectTransform editor;
        private readonly Action<string> select;
        private readonly TextMeshProUGUI selected, hint;
        private readonly UIButton copy;
        private readonly Dictionary<string, UIButton> buttons = new Dictionary<string, UIButton>();
        private readonly Vector3[] corners = new Vector3[4];
        private string selectedCode = "False";
        private bool canInsert;
        private string copyOnlyReason;
        private string currentName;

        internal EasingPicker(RectTransform editor, Action<string> select)
        {
            this.editor = editor; this.select = select;
            Root = new GameObject("Transition Easing Picker", typeof(RectTransform));
            Root.SetActive(false);
            Root.transform.SetParent(editor, false);
            UI.MoveTransform(Root.transform, Width, Height, 0, 1, editor.rect.width + Gap, 0, 0, 1);
            UI.AttachImage(Root, new Color(.15f, .17f, .19f));
            Label(Root.transform, "Title", "Easing", 14, 8, -18, 232, 22);
            Label(Root.transform, "Axes", "Time → Progress · Hover to animate", 10, 8, -37, 232, 17);
            Label(Root.transform, "Family heading", "Family", 10, 12, -55, 46, 18);
            for (int i = 0; i < 3; i++) Label(Root.transform, "Direction " + i, new[] { "In", "Out", "InOut" }[i], 11, 62 + 56 * i, -55, 52, 18);
            var viewport = new GameObject("Easing viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewport.transform.SetParent(Root.transform, false);
            UI.MoveTransform(viewport.transform, 226, 226, 0, 1, 12, -67, 0, 1);
            viewport.GetComponent<Image>().color = new Color(.11f, .13f, .15f);
            var content = new GameObject("Easing choices", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(viewport.transform, false);
            UI.MoveTransform(content, 220, EasingChoice.Families.Length * 54, 0, 1, 0, 0, 0, 1);
            for (int row = 0; row < EasingChoice.Families.Length; row++)
                Label(content, EasingChoice.Families[row], EasingChoice.Families[row], 10, 2, -27 - row * 54, 46, 20);
            foreach (var choice in EasingChoice.Standard) {
                int row = Array.IndexOf(EasingChoice.Families, choice.Family);
                var button = UI.AddButton(content, choice.Code, "", () => SelectChoice(choice.Code));
                UI.MoveTransform(button.transform, 52, 46, 0, 1, 50 + choice.Direction * 56, -27 - row * 54, 0, .5f);
                button.Text.gameObject.SetActive(false);
                if (button.Image != null) button.Image.gameObject.SetActive(false);
                button.gameObject.AddComponent<Tooltip>().TooltipOverride = choice.Description;
                var curve = new GameObject("Curve " + choice.Name, typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<EasingCurveGraphic>();
                curve.transform.SetParent(button.transform, false);
                UI.MoveTransform(curve.transform, 46, 40, .5f, .5f, 0, 0);
                curve.Initialize(choice);
                buttons.Add(choice.Code, button);
            }
            var scroll = viewport.AddComponent<ScrollRect>(); scroll.viewport = (RectTransform)viewport.transform;
            scroll.content = content; scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 28;
            var barObject = new GameObject("Easing scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            barObject.transform.SetParent(Root.transform, false);
            UI.MoveTransform(barObject.transform, 6, 226, 0, 1, 240, -67, 0, 1);
            barObject.GetComponent<Image>().color = new Color(.23f, .25f, .27f);
            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            handle.SetParent(barObject.transform, false); handle.anchorMin = Vector2.zero; handle.anchorMax = Vector2.one;
            handle.offsetMin = handle.offsetMax = Vector2.zero;
            handle.GetComponent<Image>().color = new Color(.6f, .7f, .74f);
            var scrollbar = barObject.GetComponent<Scrollbar>(); scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handle; scrollbar.targetGraphic = handle.GetComponent<Image>();
            scroll.verticalScrollbar = scrollbar;
            selected = Label(Root.transform, "Selected easing", "Linear · False", 12, 10, -310, 228, 24);
            hint = Label(Root.transform, "Insertion hint", "", 10, 10, -344, 228, 38);
            hint.enableWordWrapping = true;
            var linear = UI.AddButton(Root.transform, "False", "Linear", 11, () => SelectChoice("False"));
            UI.MoveTransform(linear.transform, 72, 24, 0, 1, 10, -382, 0, .5f); buttons.Add("False", linear);
            copy = UI.AddButton(Root.transform, "Copy easing", "Copy", 11, () => { if (selectedCode != null) GUIUtility.systemCopyBuffer = selectedCode; });
            UI.MoveTransform(copy.transform, 70, 24, 0, 1, 89, -382, 0, .5f);
            var close = UI.AddButton(Root.transform, "Close easing", "Close", 11, Hide);
            UI.MoveTransform(close.transform, 72, 24, 0, 1, 166, -382, 0, .5f);
            Root.SetActive(false);
        }
        private static TextMeshProUGUI Label(Transform parent, string name, string value, int size, float x, float y, float w, float h)
        {
            var pair = UI.AddLabel(parent, name, value, TextAlignmentOptions.Center, size);
            UI.MoveTransform(pair.Item1, w, h, 0, 1, x, y, 0, .5f);
            pair.Item2.raycastTarget = false; pair.Item2.richText = false; return pair.Item2;
        }
        internal void Refresh(TransitionInput input, bool editable)
        {
            canInsert = input.CanInsert && editable;
            copyOnlyReason = editable ? input.Reason : "Reopen the editor to change this bookmark.";
            selectedCode = input.CurrentCode; currentName = input.CurrentName;
            RefreshSelection();
        }
        private void SelectChoice(string code)
        {
            if (EasingChoice.Find(code) == null) return;
            selectedCode = code;
            if (canInsert) select(code);
            RefreshSelection();
        }
        private void RefreshSelection()
        {
            var choice = EasingChoice.Find(selectedCode);
            selected.text = choice != null ? choice.Name + " · " + choice.Code : "Current: " + currentName;
            copy.Button.interactable = choice != null;
            hint.text = canInsert ? (choice != null && choice.HasOvershoot ? "Amber parts move beyond the endpoints.\nTry the generated camera preview." : "Click a curve to update the draft.\nApply / Use Draft when ready.") : "Copy only\n" + copyOnlyReason;
            foreach (var pair in buttons) {
                var image = pair.Value.GetComponent<Image>();
                image.color = pair.Key == selectedCode ? new Color(.32f, .56f, .66f) : new Color(.20f, .23f, .26f);
                pair.Value.Button.targetGraphic = image;
            }
        }
        internal void Toggle()
        {
            if (Root.activeSelf) { Hide(); return; }
            Root.SetActive(true); Root.transform.SetAsLastSibling(); editor.SetAsLastSibling(); TickPlacement();
        }
        internal void Hide()
        {
            UI.ClearCurrentInputSelection(Root); Root.SetActive(false); TickPlacement();
        }
        // Uses canvas coordinates, so placement also works with ChroMapper's UI scaling.
        internal void TickPlacement()
        {
            var area = editor.parent as RectTransform;
            if (area == null || area.rect.width <= 0 || area.rect.height <= 0) return;
            float combined = editor.rect.width + (Root.activeSelf ? Width + Gap : 0);
            float scale = Mathf.Min(1, Mathf.Max(1, area.rect.width - 16) / combined, Mathf.Max(1, area.rect.height - 16) / editor.rect.height);
            editor.localScale = Vector3.one * scale;
            editor.GetWorldCorners(corners);
            var bottom = area.InverseTransformPoint(corners[0]); var top = area.InverseTransformPoint(corners[2]);
            float dx = Mathf.Max(0, area.rect.xMin + 8 - bottom.x) - Mathf.Max(0, top.x - area.rect.xMax + 8);
            float dy = Mathf.Max(0, area.rect.yMin + 8 - bottom.y) - Mathf.Max(0, top.y - area.rect.yMax + 8);
            editor.anchoredPosition += new Vector2(dx, dy); bottom.x += dx; top.x += dx;
            if (!Root.activeSelf) return;
            bool right = area.rect.xMax - 8 - top.x >= (Width + Gap) * scale;
            if (!right && bottom.x - area.rect.xMin - 8 < (Width + Gap) * scale) {
                editor.anchoredPosition += new Vector2(area.rect.xMin + 8 - bottom.x, 0); right = true;
            }
            ((RectTransform)Root.transform).anchoredPosition = new Vector2(right ? editor.rect.width + Gap : -Width - Gap, 0);
        }
    }
}
