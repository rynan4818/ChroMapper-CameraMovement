using System;
using System.Collections.Generic;
using System.Globalization;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Util;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChroMapper_CameraMovement.UserInterface
{
    internal sealed partial class EasingPicker
    {
        internal GameObject Root { get; }
        private const float Width = 248, Height = 402, Gap = 8;
        private readonly RectTransform editor;
        private readonly bool compactOwner;
        private Transform savedOwnerParent;
        private int savedOwnerSiblingIndex = -1;
        private readonly Action<string> select;
        private readonly TextMeshProUGUI selected, hint;
        private readonly TextMeshProUGUI title, powerCurrent, powerValue, powerCode, powerHint;
        private readonly UIButton copy;
        private readonly UIButton linear, back;
        private readonly GameObject listView, powerView;
        private readonly ScrollRect listScroll;
        private readonly Slider powerSlider;
        private readonly Toggle[] powerDirections = new Toggle[3];
        private readonly ToggleGroup powerDirectionGroup;
        private readonly EasingCurveGraphic powerCurve;
        private readonly Dictionary<string, UIButton> buttons = new Dictionary<string, UIButton>();
        private readonly Vector3[] corners = new Vector3[4];
        private string selectedCode = "False";
        private bool canInsert;
        private string copyOnlyReason;
        private string currentName;
        private EasingChoice currentChoice;
        private string powerText = "2";
        private int powerDirection;
        private bool refreshingPower, normalizedPowerSlider, powerMapped, applyingPower;
        private double powerMaximum = 10;
        private float savedScroll = 1;

        internal EasingPicker(RectTransform editor, Action<string> select) : this(editor, select, false) { }

        internal EasingPicker(RectTransform editor, Action<string> select, bool compactOwner)
        {
            this.editor = editor; this.select = select; this.compactOwner = compactOwner;
            Root = new GameObject("Transition Easing Picker", typeof(RectTransform));
            Root.SetActive(false);
            Root.transform.SetParent(editor, false);
            UI.MoveTransform(Root.transform, Width, Height, 0, 1, editor.rect.width + Gap, 0, 0, 1);
            UI.AttachImage(Root, new Color(.15f, .17f, .19f));
            title = Label(Root.transform, "Title", "Easing", 14, 8, -18, 232, 22);
            listView = View("Easing list");
            powerView = View("Power details");
            Label(listView.transform, "Axes", "Time (X) / Progress (Y) · Hover to animate", 10, 8, -37, 232, 17);
            Label(listView.transform, "Family heading", "Family", 10, 12, -55, 46, 18);
            for (int i = 0; i < 3; i++) Label(listView.transform, "Direction " + i, new[] { "In", "Out", "InOut" }[i], 11, 62 + 56 * i, -55, 52, 18);
            var viewport = new GameObject("Easing viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewport.transform.SetParent(listView.transform, false);
            UI.MoveTransform(viewport.transform, 226, 198, 0, 1, 12, -67, 0, 1);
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
                var curve = new GameObject("Curve " + choice.Name, typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<EasingCurveGraphic>();
                curve.transform.SetParent(button.transform, false);
                UI.MoveTransform(curve.transform, 46, 40, .5f, .5f, 0, 0);
                curve.Initialize(choice);
                buttons.Add(choice.Code, button);
            }
            listScroll = viewport.AddComponent<ScrollRect>(); listScroll.viewport = (RectTransform)viewport.transform;
            listScroll.content = content; listScroll.horizontal = false; listScroll.vertical = true;
            listScroll.movementType = ScrollRect.MovementType.Clamped; listScroll.scrollSensitivity = 28;
            var barObject = new GameObject("Easing scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            barObject.transform.SetParent(listView.transform, false);
            UI.MoveTransform(barObject.transform, 6, 198, 0, 1, 240, -67, 0, 1);
            barObject.GetComponent<Image>().color = new Color(.23f, .25f, .27f);
            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            handle.SetParent(barObject.transform, false); handle.anchorMin = Vector2.zero; handle.anchorMax = Vector2.one;
            handle.offsetMin = handle.offsetMax = Vector2.zero;
            handle.GetComponent<Image>().color = new Color(.6f, .7f, .74f);
            var scrollbar = barObject.GetComponent<Scrollbar>(); scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handle; scrollbar.targetGraphic = handle.GetComponent<Image>();
            listScroll.verticalScrollbar = scrollbar;
            selected = Label(listView.transform, "Selected easing", "Linear · False", 12, 10, -283, 228, 24);
            hint = Label(listView.transform, "Insertion hint", "", 10, 10, -314, 228, 36);
            hint.enableWordWrapping = true;
            var power = UI.AddButton(listView.transform, "Power easing", "Power...", 11, ShowPower);
            UI.MoveTransform(power.transform, 108, 24, 0, 1, 12, -350, 0, .5f);
            var drift = UI.AddButton(listView.transform, "Drift easing", "Drift...", 11, ShowDrift);
            UI.MoveTransform(drift.transform, 108, 24, 0, 1, 128, -350, 0, .5f);
            powerCurrent = Label(powerView.transform, "Current power curve", "", 12, 10, -45, 228, 26);
            Label(powerView.transform, "Power axes", "Time (X) / Progress (Y) · Hover to animate", 10, 10, -67, 228, 16);
            powerCurve = new GameObject("Power curve", typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<EasingCurveGraphic>();
            powerCurve.transform.SetParent(powerView.transform, false);
            UI.MoveTransform(powerCurve.transform, 220, 146, 0, 1, 14, -79, 0, 1);
            powerDirectionGroup = powerView.AddComponent<ToggleGroup>();
            powerDirectionGroup.allowSwitchOff = false;
            for (int i = 0; i < 3; i++) {
                int direction = i;
                string name = new[] { "In", "Out", "InOut" }[i];
                var option = new GameObject("Power direction " + name, typeof(RectTransform), typeof(Image), typeof(Toggle));
                option.transform.SetParent(powerView.transform, false);
                UI.MoveTransform(option.transform, 70, 24, 0, 1, 14 + 74 * i, -245, 0, .5f);
                var background = option.GetComponent<Image>(); background.color = new Color(.24f, .28f, .31f);
                var mark = new GameObject("Selected", typeof(RectTransform), typeof(Image));
                mark.transform.SetParent(option.transform, false);
                UI.MoveTransform(mark.transform, 6, 6, 0, .5f, 8, 0);
                var markImage = mark.GetComponent<Image>(); markImage.color = new Color(.45f, .87f, 1);
                Label(option.transform, "Direction name", name, 11, 16, -12, 51, 22);
                var toggle = option.GetComponent<Toggle>(); toggle.group = powerDirectionGroup;
                toggle.toggleTransition = UnityEngine.UI.Toggle.ToggleTransition.None;
                toggle.targetGraphic = background; toggle.graphic = markImage;
                toggle.onValueChanged.AddListener(on => { if (on) ChangePowerDirection(direction); });
                powerDirections[i] = toggle;
            }
            powerValue = Label(powerView.transform, "Power value", "Power (P): 2", 12, 10, -277, 228, 22);
            var sliderObject = new GameObject("Power slider", typeof(RectTransform), typeof(Image), typeof(Slider));
            sliderObject.transform.SetParent(powerView.transform, false);
            UI.MoveTransform(sliderObject.transform, 216, 20, 0, 1, 16, -302, 0, .5f);
            sliderObject.GetComponent<Image>().color = Color.clear;
            var track = new GameObject("Track", typeof(RectTransform), typeof(Image));
            track.transform.SetParent(sliderObject.transform, false);
            UI.MoveTransform(track.transform, 216, 4, .5f, .5f, 0, 0);
            track.GetComponent<Image>().color = new Color(.38f, .44f, .48f);
            var slidingArea = new GameObject("Handle area", typeof(RectTransform)).GetComponent<RectTransform>();
            slidingArea.SetParent(sliderObject.transform, false);
            UI.MoveTransform(slidingArea, 202, 20, .5f, .5f, 0, 0);
            var sliderHandle = new GameObject("Handle", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            sliderHandle.SetParent(slidingArea, false);
            sliderHandle.anchorMin = sliderHandle.anchorMax = new Vector2(.5f, .5f);
            // Slider drives the vertical anchors to fill the 20px handle area.
            sliderHandle.sizeDelta = new Vector2(12, 0);
            var sliderImage = sliderHandle.GetComponent<Image>(); sliderImage.color = new Color(.45f, .87f, 1);
            powerSlider = sliderObject.GetComponent<Slider>(); powerSlider.minValue = 1; powerSlider.maxValue = 10;
            powerSlider.handleRect = sliderHandle; powerSlider.targetGraphic = sliderImage;
            powerSlider.onValueChanged.AddListener(ChangePowerValue);
            powerCode = Label(powerView.transform, "Power code", "", 11, 10, -326, 228, 20);
            powerHint = Label(powerView.transform, "Power hint", "", 10, 10, -352, 228, 28);
            powerHint.enableWordWrapping = true;
            BuildDriftView();
            linear = UI.AddButton(Root.transform, "False", "Linear", 11, () => SelectChoice("False"));
            UI.MoveTransform(linear.transform, 72, 24, 0, 1, 10, -382, 0, .5f); buttons.Add("False", linear);
            back = UI.AddButton(Root.transform, "Back easing", "Back", 11, ShowList);
            UI.MoveTransform(back.transform, 72, 24, 0, 1, 10, -382, 0, .5f);
            copy = UI.AddButton(Root.transform, "Copy easing", "Copy", 11, () => { if (selectedCode != null) GUIUtility.systemCopyBuffer = selectedCode; });
            UI.MoveTransform(copy.transform, 70, 24, 0, 1, 89, -382, 0, .5f);
            var close = UI.AddButton(Root.transform, "Close easing", "Close", 11, Hide);
            UI.MoveTransform(close.transform, 72, 24, 0, 1, 166, -382, 0, .5f);
            powerView.SetActive(false); back.gameObject.SetActive(false);
            UI.RemoveTooltips(Root);
            Root.SetActive(false);
        }
        private GameObject View(string name)
        {
            var view = new GameObject(name, typeof(RectTransform));
            view.transform.SetParent(Root.transform, false);
            UI.MoveTransform(view.transform, Width, Height, 0, 1, 0, 0, 0, 1);
            return view;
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
            selectedCode = input.CurrentCode; currentName = input.CurrentName; currentChoice = input.CurrentChoice;
            if (powerView.activeSelf) {
                if (!applyingPower) powerMaximum = 10;
                RefreshPower();
            }
            if (driftView.activeSelf) RefreshDrift();
            RefreshSelection();
        }
        private void SelectChoice(string code)
        {
            if (EasingChoice.Find(code) == null) return;
            selectedCode = code; currentChoice = EasingChoice.Find(code);
            if (canInsert) select(code);
            RefreshSelection();
        }
        internal void ShowPower()
        {
            if (powerView.activeSelf) return;
            if (listView.activeSelf) savedScroll = listScroll.verticalNormalizedPosition;
            powerMaximum = 10;
            driftView.SetActive(false);
            listScroll.StopMovement(); listView.SetActive(false); powerView.SetActive(true);
            linear.gameObject.SetActive(false); back.gameObject.SetActive(true); title.text = "Power easing";
            RefreshPower(); RefreshSelection();
        }
        internal void ShowList()
        {
            if (!powerView.activeSelf && !driftView.activeSelf) return;
            powerView.SetActive(false); driftView.SetActive(false); listView.SetActive(true);
            linear.gameObject.SetActive(true); back.gameObject.SetActive(false); title.text = "Easing";
            listScroll.verticalNormalizedPosition = savedScroll;
            RefreshSelection();
        }
        private void RefreshPower()
        {
            var choice = currentChoice ?? EasingChoice.Find(selectedCode);
            powerMapped = choice != null && choice.TryGetPower(out _, out _);
            if (powerMapped) choice.TryGetPower(out powerDirection, out powerText);
            else { powerDirection = choice != null && choice.Direction >= 0 ? choice.Direction : 0; powerText = "2"; }
            double exponent;
            if (!double.TryParse(powerText, NumberStyles.Float, CultureInfo.InvariantCulture, out exponent) ||
                double.IsNaN(exponent) || double.IsInfinity(exponent) || exponent < 1) exponent = 2;
            refreshingPower = true;
            try {
                powerDirectionGroup.allowSwitchOff = !powerMapped;
                for (int i = 0; i < powerDirections.Length; i++) powerDirections[i].SetIsOnWithoutNotify(powerMapped && i == powerDirection);
                powerMaximum = Math.Max(powerMaximum, Math.Max(10, exponent));
                // Slider uses floats; only very large existing exponents need a
                // normalized handle range. The original numeric text is retained.
                normalizedPowerSlider = powerMaximum > float.MaxValue;
                // Both possible ranges contain 1. Move there without notification
                // before changing bounds so Unity cannot emit a clamping callback.
                powerSlider.SetValueWithoutNotify(1);
                powerSlider.minValue = normalizedPowerSlider ? 0 : 1;
                powerSlider.maxValue = normalizedPowerSlider ? 1 : (float)powerMaximum;
                powerSlider.SetValueWithoutNotify(normalizedPowerSlider ? (float)((exponent - 1) / (powerMaximum - 1)) : (float)exponent);
            } finally { refreshingPower = false; }
            powerCurve.Initialize(choice);
            powerCurrent.text = choice?.Name ?? currentName ?? "Current curve";
            powerValue.text = "Power (P): " + powerText;
            powerCode.text = "Code: " + (choice?.Code ?? currentName ?? "Not set");
            string usage = powerMapped ? "Adjust Power or direction to update the draft." : "Adjust Power or direction to replace this curve.";
            if (!powerCurve.HasValidPlot) usage = "Curve unavailable. Adjust Power to choose a curve.";
            powerHint.text = canInsert ? usage : "Copy only · Choose Power, then Copy.";
        }
        private void ChangePowerDirection(int direction)
        {
            if (refreshingPower || (powerMapped && direction == powerDirection)) return;
            ApplyPower(direction, powerText);
        }
        private void ChangePowerValue(float value)
        {
            if (refreshingPower) return;
            double exponent = normalizedPowerSlider ? 1 + (powerMaximum - 1) * value : value;
            exponent = Math.Max(1, Math.Round(exponent, 1, MidpointRounding.AwayFromZero));
            ApplyPower(powerDirection, exponent.ToString("0.#", CultureInfo.InvariantCulture));
        }
        private void ApplyPower(int direction, string exponent)
        {
            var choice = EasingChoice.CreatePower(direction, exponent);
            if (choice == null) return;
            powerDirection = direction; powerText = exponent;
            currentChoice = choice; selectedCode = choice.Code;
            applyingPower = true;
            try { if (canInsert) select(choice.Code); }
            finally { applyingPower = false; }
            RefreshPower(); RefreshSelection();
        }
        private void RefreshSelection()
        {
            var choice = EasingChoice.Find(selectedCode);
            selected.text = choice != null ? choice.Name + " · " + choice.Code : "Current: " + currentName;
            copy.Button.interactable = choice != null;
            hint.text = canInsert ? (choice != null && choice.HasOvershoot ? "Amber parts move beyond the endpoints.\nTry the generated camera preview." : (compactOwner ? "Click a curve to update the command input." : "Click a curve to update the draft.\nApply / Use Draft when ready.")) : "Copy only\n" + copyOnlyReason;
            foreach (var pair in buttons) {
                var image = pair.Value.GetComponent<Image>();
                image.color = pair.Key == selectedCode ? new Color(.32f, .56f, .66f) : new Color(.20f, .23f, .26f);
                pair.Value.Button.targetGraphic = image;
            }
        }
        internal void Toggle()
        {
            if (Root.activeSelf) { Hide(); return; }
            if (compactOwner)
            {
                savedOwnerParent = editor.parent;
                savedOwnerSiblingIndex = editor.GetSiblingIndex();
            }
            Root.SetActive(true); Root.transform.SetAsLastSibling(); editor.SetAsLastSibling(); TickPlacement();
        }
        internal void Hide()
        {
            if (Root != null)
            {
                ShowList();
                UI.ClearCurrentInputSelection(Root); Root.SetActive(false); TickPlacement();
            }
            // Raising the toolbar is temporary; settings must keep their normal stacking order.
            if (savedOwnerSiblingIndex >= 0 && editor != null && savedOwnerParent != null && editor.parent == savedOwnerParent)
                editor.SetSiblingIndex(savedOwnerSiblingIndex);
            savedOwnerParent = null;
            savedOwnerSiblingIndex = -1;
        }
        private void PlaceAboveToolbar(RectTransform area)
        {
            if (!Root.activeSelf) return;
            // Move/scale only the popup: opening it must not change the saved toolbar position.
            float ownerX = area.InverseTransformVector(editor.TransformVector(Vector3.right)).magnitude;
            float ownerY = area.InverseTransformVector(editor.TransformVector(Vector3.up)).magnitude;
            if (ownerX <= 0 || ownerY <= 0) return;
            float scale = Mathf.Min(1, Mathf.Max(1, area.rect.width - 16) / (Width * ownerX),
                Mathf.Max(1, area.rect.height - 16) / (Height * ownerY));
            Root.transform.localScale = Vector3.one * scale;
            editor.GetWorldCorners(corners);
            var bottom = area.InverseTransformPoint(corners[0]);
            var top = area.InverseTransformPoint(corners[2]);
            float width = Width * ownerX * scale, height = Height * ownerY * scale;
            float x = Mathf.Clamp(top.x - width, area.rect.xMin + 8, area.rect.xMax - width - 8);
            float y = top.y + Gap + height <= area.rect.yMax - 8 ? top.y + Gap + height : bottom.y - Gap;
            y = Mathf.Clamp(y, area.rect.yMin + height + 8, area.rect.yMax - 8);
            Root.transform.position = area.TransformPoint(new Vector3(x, y, 0));
        }

        // Uses canvas coordinates, so placement also works with ChroMapper's UI scaling.
        internal void TickPlacement()
        {
            var area = editor.parent as RectTransform;
            if (area == null || area.rect.width <= 0 || area.rect.height <= 0) return;
            if (compactOwner) { PlaceAboveToolbar(area); return; }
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
