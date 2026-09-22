using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using ChroMapper_CameraMovement.Util;
using Newtonsoft.Json;
using ScriptMapper.Core;
using ScriptMapper.Core.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

static class DriftEasingChecks
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const string Pair = "q_+0.5000_1.500_-3.00_0_0_0_60,q_2.000_2_-1_0_20_0_80";
    static object Field(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Flags).Invoke(obj, args);
    sealed class QuietLog : ScriptMapper.Core.Abstractions.ILogger {
        public void Log(string s) { } public void LogDebug(string s) { }
        public void LogWarning(string s) { } public void LogError(string s) { }
    }
    internal static void Run(Action<bool, string> check, object editor)
    {
        var culture = CultureInfo.CurrentCulture;
        try {
            foreach (string locale in new[] { "en-US", "de-DE" }) {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(locale);
                foreach (string code in new[] { "Drift", "Drift_6_6", "Drift_8_2", "Drift_2_8", "Drift_10_10",
                    "Drift_8.12340_2.34560", "Drift_6_0", "Drift_6_10", "easeDrift_+8e0_2e0", "Drift_12_2" }) {
                    var choice = EasingChoice.Find(code);
                    check(choice != null && choice.TryGetDrift(out _, out _), "Drift parameters not recognized: " + code);
                    var parsed = EaseUtils.ParseEasingFunc(code, null);
                    foreach (double time in new[] { 0, .125, .5, .875, 1 })
                        check(choice.Function(time) == parsed.func(time), "Drift curve differs from Core: " + code);
                    check(TransitionInput.TryReplace(Pair + ",ISine", code, out string text, out _) && text == Pair + "," + choice.Code,
                        "Drift helper modified q coordinates: " + code);
                    var result = ScriptMapperCommandCheck.Run(CommandDraft.Capture(0, 0, text), CancellationToken.None).GetAwaiter().GetResult();
                    var typed = CommandDraft.Capture(0, 0, Pair + "," + code);
                    var manual = new ScriptMapperService(new QuietLog()).MapSnapshotAsync(typed.Input.Freeze(out _)).GetAwaiter().GetResult();
                    check(result.Valid && result.Json == JsonConvert.SerializeObject(manual), "Drift helper differs from hand input: " + code + "/" + locale);
                }
                foreach (string bad in new[] { "", "NaN", "Infinity", "1,5", "2_8", new string('9', 400) })
                    check(EasingChoice.CreateDrift(bad, "6") == null && EasingChoice.CreateDrift("6", bad) == null, "unsafe Drift parameter accepted: " + bad);
                foreach (string text in new[] { "spline,q_0,q_1", "bspline,q_0,q_1", Pair + ",rot1_0", Pair + ",vib1,Drift_8_2" })
                    check(!TransitionInput.TryReplace(text, "Drift_8_2", out string same, out _) && same == text, "Drift damaged special format");
            }
            Ui(check, editor);
        } finally { CultureInfo.CurrentCulture = culture; }
    }
    static object Wait(object session)
    {
        Call(session, "Invalidate", -1);
        int frame = 0; var limit = DateTime.UtcNow.AddSeconds(15);
        while (session.GetType().GetProperty("Result", Flags).GetValue(session) == null && DateTime.UtcNow < limit) {
            Call(session, "Tick", frame++); Thread.Sleep(1);
        }
        return session.GetType().GetProperty("Result", Flags).GetValue(session);
    }
    static void Ui(Action<bool, string> check, object editor)
    {
        Call(editor, "Open", new object[] { null });
        var command = ((UITextInput)Field(editor, "command")).InputField;
        command.text = Pair + ",Drift_8.12340_2.34560";
        var picker = Field(editor, "easingPicker"); var session = Field(editor, "session");
        var root = (GameObject)picker.GetType().GetProperty("Root", Flags).GetValue(picker);
        var editorRoot = (GameObject)editor.GetType().GetProperty("Root", Flags).GetValue(editor);
        Call(picker, "ShowList"); Call(picker, "Toggle");
        var scroll = (ScrollRect)Field(picker, "listScroll"); scroll.verticalNormalizedPosition = .31f;
        float scrollBefore = scroll.verticalNormalizedPosition;
        long revision = (long)Field(session, "revision"); string before = command.text;
        root.GetComponentsInChildren<UIButton>(true).Single(b => b.name == "Drift easing").Button.onClick.Invoke();
        var view = (GameObject)Field(picker, "driftView");
        check(view.activeSelf && !((GameObject)Field(picker, "listView")).activeSelf && !((GameObject)Field(picker, "powerView")).activeSelf, "Drift did not replace the existing drawer");
        check(command.text == before && (long)Field(session, "revision") == revision, "opening Drift rewrote precise values or generated");
        check(view.GetComponentsInChildren<Tooltip>(true).Length == 0, "Drift inherited a popup");
        var x = (Slider)Field(picker, "driftXSlider"); var y = (Slider)Field(picker, "driftYSlider");
        x.value = 7.26f;
        check(command.text == Pair + ",Drift_7.3_2.34560", "X slider rounded the untouched Y");
        command.text = Pair + ",Drift_8.12340_2.34560"; y.value = 3.16f;
        check(command.text == Pair + ",Drift_8.12340_3.2", "Y slider rounded the untouched X");
        x.value = 8; y.value = 2;
        var result = Wait(session);
        check(result != null && (bool)Field(result, "Valid"), "Drift slider preview failed");
        var target = Field(result, "Draft").GetType().GetProperty("Target", Flags).GetValue(Field(result, "Draft"));
        var typed = CommandDraft.Capture(-1, (float)(double)Field(target, "Beat"), command.text);
        var output = new ScriptMapperService(new QuietLog()).MapSnapshotAsync(typed.Input.Freeze(out _)).GetAwaiter().GetResult();
        check((string)Field(result, "Json") == JsonConvert.SerializeObject(output), "latest Drift slider produced a stale preview");
        check(Field(Field(editor, "preview"), "camera") != null, "Drift did not update mini preview camera");

        var curve = (UnityEngine.Component)Field(picker, "driftCurve");
        var gesture = curve.GetComponent("DriftCurveInput");
        check(ExecuteEvents.GetEventHandler<IDragHandler>(curve.gameObject) == curve.gameObject, "graph drag would reach the window drag handler");
        var position = editorRoot.transform.position; var scale = editorRoot.transform.localScale;
        editorRoot.transform.localScale = Vector3.one * .75f;
        var data = new PointerEventData(EventSystem.current) { pointerId = -1, button = PointerEventData.InputButton.Left };
        data.position = PlotPosition((RectTransform)curve.transform, .2f, .8f);
        ((IPointerDownHandler)gesture).OnPointerDown(data);
        ((IBeginDragHandler)gesture).OnBeginDrag(data);
        check(command.text == Pair + ",Drift_2_8", "scaled graph press did not map to X/Y");
        data.position = PlotPosition((RectTransform)curve.transform, .3f, .7f);
        ((IDragHandler)gesture).OnDrag(data);
        check(command.text == Pair + ",Drift_3_7" && editorRoot.transform.position == position, "graph drag changed panel position or wrong coordinates");
        data.position = PlotPosition((RectTransform)curve.transform, 2, -1);
        ((IDragHandler)gesture).OnDrag(data);
        check(command.text == Pair + ",Drift_9.9_0", "drag did not clamp to safe slider ranges");
        ((IPointerUpHandler)gesture).OnPointerUp(data);
        before = command.text; revision = (long)Field(session, "revision");
        data.position = PlotPosition((RectTransform)curve.transform, .5f, .5f); ((IDragHandler)gesture).OnDrag(data);
        check(command.text == before && (long)Field(session, "revision") == revision, "released graph gesture still edited command");
        data.button = PointerEventData.InputButton.Right; ((IPointerDownHandler)gesture).OnPointerDown(data);
        check(command.text == before, "right click changed Drift"); editorRoot.transform.localScale = scale;

        command.text = Pair + ",Drift"; revision = (long)Field(session, "revision");
        Call(picker, "ShowList"); Call(picker, "ShowDrift");
        check(command.text == Pair + ",Drift" && (long)Field(session, "revision") == revision && (string)Field(picker, "driftXText") == "6", "default Drift rewritten on open");
        command.text = Pair + ",Drift_12_2.34560";
        check(((TextMeshProUGUI)Field(picker, "driftHint")).text.Contains("outside slider range") && command.text.EndsWith("Drift_12_2.34560"), "imported range silently clamped");
        y.value = 3;
        check(command.text == Pair + ",Drift_12_3", "slider discarded the untouched out-of-range parameter");
        command.text = Pair + ",Drift_10_6";
        check(!(bool)curve.GetType().GetProperty("HasValidPlot", Flags).GetValue(curve) && ((TextMeshProUGUI)Field(picker, "driftHint")).text.Contains("Curve unavailable"), "non-finite endpoint was hidden or drawn");
        result = Wait(session);
        // Core's last sampled time may be just below 1 because of accumulated
        // durations. A graph endpoint failure must not rewrite Core's output.
        check(result != null && command.text == Pair + ",Drift_10_6", "endpoint check modified imported Drift");
        if ((bool)Field(result, "Valid")) {
            typed = CommandDraft.Capture(-1, (float)(double)Field(target, "Beat"), command.text);
            output = new ScriptMapperService(new QuietLog()).MapSnapshotAsync(typed.Input.Freeze(out _)).GetAwaiter().GetResult();
            check((string)Field(result, "Json") == JsonConvert.SerializeObject(output), "boundary Drift changed Core generation");
            bool nonFinite = ((string)Field(result, "Json")).Contains("NaN") || ((string)Field(result, "Json")).Contains("Infinity");
            check(nonFinite ? Field(Field(editor, "preview"), "camera") == null && ((UIButton)Field(editor, "status")).Text.text == "Error"
                : Field(Field(editor, "preview"), "camera") != null && ((UIButton)Field(editor, "status")).Text.text == "Valid",
                "boundary preview status disagrees with generated values");
        } else check(Field(Field(editor, "preview"), "camera") == null, "generation error left a camera preview");
        command.text = Pair + ",ISine"; revision = (long)Field(session, "revision");
        check(((TextMeshProUGUI)Field(picker, "driftCode")).text == "Pending: Drift_6_6" && (long)Field(session, "revision") == revision, "non-Drift input changed before interaction");
        x.value = 7;
        check(command.text == Pair + ",Drift_7_6", "non-Drift slider did not apply Drift");
        command.text = Pair + ",rot1_0"; revision = (long)Field(session, "revision"); x.value = 8; y.value = 2;
        ((UIButton)Field(picker, "copy")).Button.onClick.Invoke();
        check(command.text == Pair + ",rot1_0" && (long)Field(session, "revision") == revision && GUIUtility.systemCopyBuffer == "Drift_8_2", "Copy only modified effect or copied wrong Drift");
        before = command.text; Call(picker, "ShowList");
        check(command.text == before && Math.Abs(scroll.verticalNormalizedPosition - scrollBefore) < 1e-5 && !view.activeSelf, "Back lost scroll or modified input");
        Call(picker, "ShowPower"); check(((GameObject)Field(picker, "powerView")).activeSelf && !view.activeSelf, "Power unavailable after Drift");
        Call(picker, "ShowDrift"); Call(editor, "Close");
        check(!root.activeSelf, "closing editor left Drift open");
    }
    static Vector2 PlotPosition(RectTransform rect, float x, float y)
    {
        var r = rect.rect;
        return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(new Vector3(r.xMin + 3 + x * (r.width - 6), r.yMin + 3 + y * (r.height - 6))));
    }
}
