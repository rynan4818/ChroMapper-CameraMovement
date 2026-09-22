using System;
using System.Globalization;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Util;
using ScriptMapper.Core.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChroMapper_CameraMovement.UserInterface
{
    internal sealed partial class EasingPicker
    {
        private GameObject driftView;
        private EasingCurveGraphic driftCurve;
        private Slider driftXSlider, driftYSlider;
        private TextMeshProUGUI driftCurrent, driftXValue, driftYValue, driftCode, driftHint;
        private string driftXText = "6", driftYText = "6";
        private bool refreshingDrift;

        private void BuildDriftView()
        {
            driftView = View("Drift details");
            driftCurrent = Label(driftView.transform, "Current Drift curve", "Drift", 12, 10, -45, 228, 26);
            Label(driftView.transform, "Drift axes", "Time (X) / Progress (Y) · Drag to adjust", 10, 10, -67, 228, 16);
            driftCurve = new GameObject("Drift curve", typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<EasingCurveGraphic>();
            driftCurve.transform.SetParent(driftView.transform, false);
            UI.MoveTransform(driftCurve.transform, 220, 140, 0, 1, 14, -79, 0, 1);
            driftCurve.gameObject.AddComponent<DriftCurveInput>().Changed = (x, y) => ApplyDrift(FormatDrift(x), FormatDrift(y));
            driftXValue = Label(driftView.transform, "Drift X value", "", 12, 10, -239, 228, 22);
            driftXSlider = DriftSlider("Drift X slider", -260, .1f, 9.9f, value => ChangeDriftValue(true, value));
            driftYValue = Label(driftView.transform, "Drift Y value", "", 12, 10, -288, 228, 22);
            driftYSlider = DriftSlider("Drift Y slider", -309, 0, 10, value => ChangeDriftValue(false, value));
            driftCode = Label(driftView.transform, "Drift code", "", 11, 10, -332, 228, 18);
            driftHint = Label(driftView.transform, "Drift hint", "", 10, 10, -356, 228, 28);
            driftHint.enableWordWrapping = true;
            foreach (var label in new[] { driftCurrent, driftXValue, driftYValue, driftCode }) {
                label.enableWordWrapping = false; label.overflowMode = TextOverflowModes.Ellipsis;
            }
            driftView.SetActive(false);
        }
        private Slider DriftSlider(string name, float y, float minimum, float maximum, UnityEngine.Events.UnityAction<float> changed)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Slider));
            obj.transform.SetParent(driftView.transform, false);
            UI.MoveTransform(obj.transform, 216, 18, 0, 1, 16, y, 0, .5f);
            obj.GetComponent<Image>().color = Color.clear;
            var track = new GameObject("Track", typeof(RectTransform), typeof(Image));
            track.transform.SetParent(obj.transform, false);
            UI.MoveTransform(track.transform, 216, 4, .5f, .5f, 0, 0);
            track.GetComponent<Image>().color = new Color(.38f, .44f, .48f);
            var area = new GameObject("Handle area", typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(obj.transform, false);
            UI.MoveTransform(area, 204, 18, .5f, .5f, 0, 0);
            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            handle.SetParent(area, false); handle.sizeDelta = new Vector2(12, 0);
            var handleImage = handle.GetComponent<Image>(); handleImage.color = new Color(.45f, .87f, 1);
            var slider = obj.GetComponent<Slider>(); slider.minValue = minimum; slider.maxValue = maximum;
            slider.handleRect = handle; slider.targetGraphic = handleImage;
            slider.onValueChanged.AddListener(changed);
            return slider;
        }
        internal void ShowDrift()
        {
            if (driftView.activeSelf) return;
            if (listView.activeSelf) savedScroll = listScroll.verticalNormalizedPosition;
            listScroll.StopMovement(); listView.SetActive(false); powerView.SetActive(false); driftView.SetActive(true);
            linear.gameObject.SetActive(false); back.gameObject.SetActive(true); title.text = "Drift easing";
            RefreshDrift(); RefreshSelection();
        }
        private void RefreshDrift()
        {
            var choice = currentChoice ?? EasingChoice.Find(selectedCode);
            bool mapped = choice != null && choice.TryGetDrift(out _, out _);
            if (mapped) choice.TryGetDrift(out driftXText, out driftYText);
            else { driftXText = "6"; driftYText = "6"; }
            PythonNumeric.TryFloat(driftXText.ToUpperInvariant(), out double x);
            PythonNumeric.TryFloat(driftYText.ToUpperInvariant(), out double y);
            refreshingDrift = true;
            try {
                driftXSlider.SetValueWithoutNotify((float)Math.Max(.1, Math.Min(9.9, x)));
                driftYSlider.SetValueWithoutNotify((float)Math.Max(0, Math.Min(10, y)));
            } finally { refreshingDrift = false; }
            driftCurve.Initialize(choice);
            driftCurve.SetControlPoint(mapped, x / 10, y / 10);
            driftCurrent.text = mapped ? "Drift" : "Current: " + (choice?.Name ?? currentName ?? "Not set");
            driftXValue.text = "Time (X): " + driftXText + " · " + Percent(x);
            driftYValue.text = "Progress (Y): " + driftYText + " · " + Percent(y);
            driftCode.text = mapped ? "Code: " + choice.Code : "Pending: Drift_6_6";
            bool outside = x < .1 || x > 9.9 || y < 0 || y > 10;
            string usage = mapped ? "Drag the point or adjust X/Y." : "Not applied · Drag graph or adjust X/Y.";
            if (outside) usage = "Imported X/Y outside slider range.\nOther values stay unchanged.";
            if (!driftCurve.HasValidPlot) usage = "Curve unavailable. Adjust X/Y." + (outside ? "\nImported X/Y outside slider range." : "");
            if (!canInsert) usage = "Copy only · " + (outside ? "Imported X/Y outside slider range." : "Adjust X/Y, then Copy.");
            driftHint.text = usage;
        }
        private static string Percent(double value) => double.IsInfinity(value * 10) ? "outside range" : (value * 10).ToString("0.###", CultureInfo.InvariantCulture) + "%";
        private static string FormatDrift(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
        private void ChangeDriftValue(bool changeX, float value)
        {
            if (refreshingDrift) return;
            double rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);
            string text = FormatDrift(Math.Max(changeX ? .1 : 0, Math.Min(changeX ? 9.9 : 10, rounded)));
            ApplyDrift(changeX ? text : driftXText, changeX ? driftYText : text);
        }
        private void ApplyDrift(string x, string y)
        {
            var choice = EasingChoice.CreateDrift(x, y);
            if (choice == null) return;
            currentChoice = choice; selectedCode = choice.Code;
            if (canInsert) select(choice.Code);
            RefreshDrift(); RefreshSelection();
        }
    }
}
