using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// UiChecks: call after EasingChecks, before PreviewRangeUiChecks:
// EasingBoundaryChecks.Run(check, Field(editor, "easingPicker"));
// Borrows only the existing UI prefab setup and product type, never the editor/session.
internal static class EasingBoundaryChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Pair = "q_0_1_-2_0_0_0_60,q_1_1_-2_0_0_0_60";
    private const string HugePower = "10000000000000000000000000000000000000000";

    internal static void Run(Action<bool, string> check, object referencePicker)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        if (referencePicker == null) throw new ArgumentNullException(nameof(referencePicker));
        var culture = CultureInfo.CurrentCulture;
        var uiType = referencePicker.GetType().Assembly.GetType("ChroMapper_CameraMovement.UserInterface.UI", true);
        var uiFields = new[] { "currentInputTextInput", "inputFocusMoveActive", "inputRoundActive", "inputEndEdit",
            "inputSelect", "textInputLockActive", "<keyDisable>k__BackingField" }
            .Select(name => uiType.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)).ToArray();
        var uiStates = uiFields.Select(field => field.GetValue(null)).ToArray();
        var selected = new List<string>();
        var roots = new List<GameObject>();
        var cleanupErrors = new List<Exception>();
        Exception failure = null;
        void Assert(bool value, string message) => check(value, "Easing boundary: " + message);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            // Hide calls UI.ClearCurrentInputSelection even for a private drawer. Isolate
            // transient focus flags so a null selection cannot release a borrowed lock or
            // refresh registered actions. The drawer creates no text inputs of its own.
            foreach (var field in uiFields) field.SetValue(null, field.FieldType == typeof(bool) ? (object)false : null);
            var areaObject = new GameObject("Easing boundary area", typeof(RectTransform));
            roots.Add(areaObject); areaObject.SetActive(false);
            var area = (RectTransform)areaObject.transform;
            area.pivot = new Vector2(.5f, .5f); area.sizeDelta = new Vector2(1000, 800);
            var editorObject = new GameObject("Easing boundary editor", typeof(RectTransform));
            editorObject.transform.SetParent(area, false);
            var editor = (RectTransform)editorObject.transform;
            editor.anchorMin = editor.anchorMax = new Vector2(.5f, .5f);
            editor.pivot = new Vector2(0, 1); editor.sizeDelta = new Vector2(400, 500);
            editor.anchoredPosition = new Vector2(-200, 250);
            var pickerType = referencePicker.GetType();
            var picker = pickerType.GetConstructor(Flags, null, new[] { typeof(RectTransform), typeof(Action<string>) }, null)
                .Invoke(new object[] { editor, new Action<string>(code => selected.Add(code)) });
            var pickerRoot = (GameObject)pickerType.GetProperty("Root", Flags).GetValue(picker);
            var transitionType = pickerType.Assembly.GetType("ChroMapper_CameraMovement.Util.TransitionInput", true);
            var read = transitionType.GetMethod("Read", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            void Refresh(string code) => Call(picker, "Refresh", read.Invoke(null, new object[] { Pair + "," + code }), true);
            void Click(string name) => pickerRoot.GetComponentsInChildren<UIButton>(true).Single(button => button.name == name).Button.onClick.Invoke();

            Refresh("I" + HugePower);
            Click("Power easing");
            var slider = (Slider)Field(picker, "powerSlider");
            var directions = (Toggle[])Field(picker, "powerDirections");
            Assert((bool)Field(picker, "normalizedPowerSlider") && slider.minValue == 0 && slider.maxValue == 1 && slider.value == 1 &&
                (string)Field(picker, "powerText") == HugePower && selected.Count == 0,
                "opening an exponent beyond float.MaxValue normalizes the handle without rewriting digits or selecting a value");
            directions[1].isOn = true;
            Assert(selected.SequenceEqual(new[] { "O" + HugePower }) && (string)Field(picker, "powerText") == HugePower &&
                slider.minValue == 0 && slider.maxValue == 1 && slider.value == 1,
                "changing direction retains the huge exponent and emits one selection");
            slider.value = 0;
            Assert(selected.SequenceEqual(new[] { "O" + HugePower, "O1" }) && (string)Field(picker, "powerText") == "1" &&
                slider.value == slider.minValue, "the normalized minimum produces power 1 without a non-finite value or duplicate callback");
            Refresh("I2.34500");
            Assert(!(bool)Field(picker, "normalizedPowerSlider") && slider.minValue == 1 && slider.maxValue == 10 &&
                Math.Abs(slider.value - 2.345f) < .00001f && (string)Field(picker, "powerText") == "2.34500" && selected.Count == 2,
                "refreshing an ordinary exponent restores the normal slider range while retaining precise input and suppressing clamp callbacks");
            slider.value = 1.25f;
            Assert(selected.Count == 3 && selected[2] == "I1.3", "actual slider input rounds a midpoint away from zero and formats invariant digits under de-DE");

            Call(picker, "Hide");
            editor.anchoredPosition = new Vector2(-200, 250);
            Call(picker, "Toggle");
            var drawer = (RectTransform)pickerRoot.transform;
            Assert(pickerRoot.activeSelf && drawer.anchoredPosition.x > 0 && editor.localScale == Vector3.one &&
                Contained(area, editor) && Contained(area, drawer), "with room on the right, opening places both unscaled panels within the canvas bounds");
            editor.anchoredPosition = new Vector2(80, 250);
            Call(picker, "TickPlacement");
            Assert(drawer.anchoredPosition.x < 0 && Contained(area, editor) && Contained(area, drawer),
                "when the right edge lacks room, the drawer moves to the available left side");
            area.sizeDelta = new Vector2(360, 300);
            editor.anchoredPosition = new Vector2(1000, -1000);
            Call(picker, "TickPlacement");
            float openScale = editor.localScale.x;
            Assert(openScale > 0 && openScale < 1 && editor.localScale.x == editor.localScale.y &&
                Contained(area, editor) && Contained(area, drawer), "a small canvas scales and relocates both panels fully inside its margins");
            Call(picker, "Hide");
            Assert(!pickerRoot.activeSelf && editor.localScale.x > openScale && editor.localScale.x <= 1 && Contained(area, editor),
                "closing the drawer returns its width allowance and enlarges the editor within the small canvas");
            area.sizeDelta = new Vector2(1000, 800);
            Call(picker, "TickPlacement");
            Assert(editor.localScale == Vector3.one && Contained(area, editor), "restoring canvas space restores full editor scale without leaving it offscreen");

            var curveObject = new GameObject("Easing boundary curve", typeof(RectTransform), typeof(CanvasRenderer));
            curveObject.transform.SetParent(area, false);
            ((RectTransform)curveObject.transform).sizeDelta = new Vector2(220, 140);
            var curveType = pickerType.Assembly.GetType("ChroMapper_CameraMovement.Component.EasingCurveGraphic", true);
            var curve = curveObject.AddComponent(curveType);
            var choiceType = pickerType.Assembly.GetType("ChroMapper_CameraMovement.Util.EasingChoice", true);
            var constructor = choiceType.GetConstructors(Flags).Single(ctor => ctor.GetParameters().Length == 8);
            object Choice(Func<double, double> function)
            {
                var delegateType = constructor.GetParameters()[4].ParameterType;
                var callback = function.Target == null ? Delegate.CreateDelegate(delegateType, function.Method)
                    : Delegate.CreateDelegate(delegateType, function.Target, function.Method);
                return constructor.Invoke(new object[] { "Boundary curve", "Boundary", "Custom", -1, callback, null, null, null });
            }
            bool ValidPlot() => (bool)curveType.GetProperty("HasValidPlot", Flags).GetValue(curve);
            using (var mesh = new VertexHelper())
            {
                Call(curve, "Initialize", Choice(time => throw new ArithmeticException("owned curve arithmetic failure")));
                Populate(curve, mesh);
                Assert(!ValidPlot() && mesh.currentVertCount == 0, "arithmetic failure while sampling leaves no invalid curve geometry");
                Call(curve, "Initialize", Choice(time => double.MaxValue));
                Populate(curve, mesh);
                Assert(!ValidPlot() && mesh.currentVertCount == 0, "a finite double that overflows the graphic's float samples is rejected");
                Call(curve, "SetControlPoint", true, .5d, .5d);
                Populate(curve, mesh);
                Assert(!ValidPlot() && mesh.currentVertCount > 0 && FiniteMesh(mesh),
                    "an unavailable curve can still show a finite control point and guides");
                Call(curve, "SetControlPoint", false, 0d, 0d);
                bool overflowOnHover = false;
                Call(curve, "Initialize", Choice(time => overflowOnHover ? double.MaxValue : time));
                Populate(curve, mesh);
                Assert(ValidPlot() && mesh.currentVertCount > 0 && FiniteMesh(mesh), "ordinary curve sampling produces finite mesh vertices");
                overflowOnHover = true;
                Call(curve, "OnPointerEnter", new object[] { null });
                Populate(curve, mesh);
                Assert(!ValidPlot() && mesh.currentVertCount == 0, "a new non-finite sample during hover invalidates and clears the already built mesh");
                Call(curve, "OnPointerExit", new object[] { null });
            }
        }
        catch (Exception e) { failure = e; }
        finally
        {
            foreach (var root in roots)
                Cleanup(() => { if (root != null) Object.DestroyImmediate(root); }, cleanupErrors);
            for (int i = 0; i < uiFields.Length; i++)
            { int index = i; Cleanup(() => uiFields[index].SetValue(null, uiStates[index]), cleanupErrors); }
            CultureInfo.CurrentCulture = culture;
            Cleanup(() => Assert(roots.All(root => root == null) && ReferenceEquals(CultureInfo.CurrentCulture, culture) &&
                uiFields.Select((field, index) => Equals(field.GetValue(null), uiStates[index])).All(value => value),
                "fixture destroys its private picker/curve tree and restores the caller's culture and transient input state"), cleanupErrors);
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Easing boundary checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static bool Contained(RectTransform area, RectTransform item)
    {
        var corners = new Vector3[4]; item.GetWorldCorners(corners);
        var bounds = area.rect;
        return corners.Select(area.InverseTransformPoint).All(point =>
            point.x >= bounds.xMin + 7.99f && point.x <= bounds.xMax - 7.99f &&
            point.y >= bounds.yMin + 7.99f && point.y <= bounds.yMax - 7.99f);
    }
    private static bool FiniteMesh(VertexHelper mesh)
    {
        var vertex = new UIVertex();
        for (int i = 0; i < mesh.currentVertCount; i++)
        {
            mesh.PopulateUIVertex(ref vertex, i);
            var p = vertex.position;
            if (!Finite(p.x) || !Finite(p.y) || !Finite(p.z)) return false;
        }
        return true;
    }
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static void Populate(object curve, VertexHelper mesh) => curve.GetType()
        .GetMethod("OnPopulateMesh", Flags, null, new[] { typeof(VertexHelper) }, null).Invoke(curve, new object[] { mesh });
    private static object Field(object target, string name) => target.GetType().GetField(name, Flags).GetValue(target);
    private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Flags).Invoke(target, args);
    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
}
