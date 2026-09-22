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
using UnityEngine.UI;

static class PowerEasingChecks
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const string Pair = "q_+0.5000_1.500_-3.00_0_0_0_60,q_2.000_2_-1_0_20_0_80";
    static readonly string[] Directions = { "In", "Out", "InOut" };
    static readonly string[] Prefixes = { "I", "O", "IO" };
    static object Field(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Flags).Invoke(obj, args);
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Flags).SetValue(obj, value);
    sealed class QuietLog : ScriptMapper.Core.Abstractions.ILogger {
        public void Log(string s) { } public void LogDebug(string s) { }
        public void LogWarning(string s) { } public void LogError(string s) { }
    }

    internal static void Run(Action<bool, string> check, object editor)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try {
            foreach (string culture in new[] { "en-US", "de-DE" }) {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                for (int direction = 0; direction < 3; direction++)
                    foreach (string power in new[] { "1", "2", "2.5", "2.345", "12" }) {
                        var choice = EasingChoice.CreatePower(direction, power);
                        check(choice != null && choice.Code == Prefixes[direction] + power && choice.Family == "Power", "power code/culture: " + culture + "/" + power);
                        check(choice.TryGetPower(out int actualDirection, out string actualPower) && actualDirection == direction && actualPower == power, "raw power precision: " + choice.Code);
                        check(TransitionInput.TryReplace(Pair + ",ISine", choice.Code, out string helper, out _) && helper == Pair + "," + choice.Code, "power replacement changed coordinates: " + choice.Code);
                        var current = TransitionInput.Read(helper);
                        check(current.CurrentChoice != null && current.CurrentCode == choice.Code && current.CurrentFunction != null, "power current input lost: " + choice.Code);
                        var direct = EaseUtils.ParseEasingFunc(Directions[direction] + power, null).func;
                        foreach (double t in new[] { 0, .125, .5, .875, 1 })
                            check(choice.Function(t) == direct(t) && current.CurrentFunction(t) == direct(t), "power graph differs from Core: " + choice.Code);
                        var draft = CommandDraft.Capture(0, 0, helper);
                        var checkedResult = ScriptMapperCommandCheck.Run(draft, CancellationToken.None).GetAwaiter().GetResult();
                        var typed = CommandDraft.Capture(0, 0, Pair + "," + Directions[direction] + power);
                        var manual = new ScriptMapperService(new QuietLog()).MapSnapshotAsync(typed.Input.Freeze(out _)).GetAwaiter().GetResult();
                        check(checkedResult.Valid && checkedResult.Json == JsonConvert.SerializeObject(manual), "power helper differs from manually typed command: " + choice.Code);
                    }
                var precise = EasingChoice.Find(" easeInOut2.3450 ");
                check(precise != null && precise.TryGetPower(out int d, out string p) && d == 2 && p == "2.3450", "alias formatting lost exponent digits under " + culture);
                foreach (string invalid in new[] { "", "NaN", "Infinity", "-Infinity", "0", "0.5", "-2", "2,5", new string('9', 400) })
                    check(EasingChoice.CreatePower(0, invalid) == null, "invalid/non-finite power accepted: " + invalid);
                check(EasingChoice.CreatePower(-1, "2") == null && EasingChoice.CreatePower(3, "2") == null, "invalid power direction accepted");
            }
            foreach (var pair in new[] { ("False", "1"), ("IQuad", "2"), ("OCubic", "3"), ("IOQuart", "4"), ("IQuint", "5") }) {
                var named = EasingChoice.Find(pair.Item1);
                check(named.TryGetPower(out _, out string value) && value == pair.Item2, "named power mapping: " + pair.Item1);
            }
            check(!EasingChoice.Find("ISine").TryGetPower(out _, out _) && TransitionInput.Read(Pair + ",Drift_2_8").CurrentFunction != null,
                "non-power easing cannot retain its original curve");
            Ui(check, editor);
        }
        finally { CultureInfo.CurrentCulture = originalCulture; }
    }

    static object WaitForResult(object session)
    {
        Call(session, "Invalidate", -1);
        var deadline = DateTime.UtcNow.AddSeconds(15); int frame = 0;
        while (session.GetType().GetProperty("Result", Flags).GetValue(session) == null && DateTime.UtcNow < deadline) {
            Call(session, "Tick", frame++); Thread.Sleep(1);
        }
        return session.GetType().GetProperty("Result", Flags).GetValue(session);
    }

    static void Ui(Action<bool, string> check, object editor)
    {
        Call(editor, "Open", new object[] { null });
        var command = (UITextInput)Field(editor, "command");
        command.InputField.text = Pair + ",easeInOut2.345";
        var session = Field(editor, "session");
        var picker = Field(editor, "easingPicker");
        var root = (GameObject)picker.GetType().GetProperty("Root", Flags).GetValue(picker);
        ((UIButton)Field(editor, "transitionButton")).Button.onClick.Invoke();
        var scroll = (ScrollRect)Field(picker, "listScroll");
        scroll.verticalNormalizedPosition = .37f;
        float scrollBefore = scroll.verticalNormalizedPosition;
        long revision = (long)Field(session, "revision"); string original = command.InputField.text;
        Call(picker, "ShowPower");
        check(((GameObject)Field(picker, "powerView")).activeSelf && !((GameObject)Field(picker, "listView")).activeSelf, "Power did not switch the existing panel");
        var powerCurve = Field(picker, "powerCurve");
        check(((UnityEngine.Component)powerCurve).GetComponentsInChildren<Tooltip>(true).Length == 0, "Power graph retained a tooltip");
        check((bool)powerCurve.GetType().GetProperty("HasValidPlot", Flags).GetValue(powerCurve), "finite Power curve did not plot");
        var productChoice = editor.GetType().Assembly.GetType("ChroMapper_CameraMovement.Util.EasingChoice", true);
        var makePower = productChoice.GetMethod("CreatePower", BindingFlags.Static | BindingFlags.NonPublic);
        Call(powerCurve, "Initialize", makePower.Invoke(null, new object[] { 2, "1025" }));
        check(!(bool)powerCurve.GetType().GetProperty("HasValidPlot", Flags).GetValue(powerCurve), "non-finite Core result was drawn as a valid Power curve");
        Call(powerCurve, "Initialize", makePower.Invoke(null, new object[] { 2, "2.345" }));
        check(command.InputField.text == original && (long)Field(session, "revision") == revision, "opening Power changed draft or generated");
        check((string)Field(picker, "powerText") == "2.345", "detail rounded the exponent on open");
        var directions = (Toggle[])Field(picker, "powerDirections");
        directions[1].isOn = true;
        check(command.InputField.text == Pair + ",O2.345" && (long)Field(session, "revision") > revision, "direction change rounded power or left draft unchanged");
        revision = (long)Field(session, "revision");
        Call(picker, "ChangePowerDirection", 1);
        check(command.InputField.text == Pair + ",O2.345" && (long)Field(session, "revision") == revision, "same power direction regenerated");
        var slider = (Slider)Field(picker, "powerSlider");
        slider.value = 2.54f;
        check(command.InputField.text == Pair + ",O2.5", "slider did not apply invariant 0.1 step under de-DE");
        slider.value = 3.06f;
        slider.value = 4.26f;
        var result = WaitForResult(session);
        var draft = result == null ? null : Field(result, "Draft");
        var target = draft?.GetType().GetProperty("Target", Flags).GetValue(draft);
        check(result != null && (bool)Field(result, "Valid") && target != null && (string)Field(target, "Command") == command.InputField.text,
            "latest slider input did not reach the generated result");
        var typedLatest = CommandDraft.Capture(-1, (float)(double)Field(target, "Beat"), command.InputField.text);
        var latestOutput = new ScriptMapperService(new QuietLog()).MapSnapshotAsync(typedLatest.Input.Freeze(out _)).GetAwaiter().GetResult();
        check((string)Field(result, "Json") == JsonConvert.SerializeObject(latestOutput), "rapid slider changes left a stale generated preview");
        check(((UIButton)Field(editor, "status")).Text.text == "Valid", "latest power choice did not validate");
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            check(Field(Field(editor, "preview"), "camera") != null, "power changes did not reach mini camera");
        revision = (long)Field(session, "revision"); original = command.InputField.text;
        Call(picker, "ShowList");
        check(((GameObject)Field(picker, "listView")).activeSelf && !((GameObject)Field(picker, "powerView")).activeSelf && Math.Abs(scroll.verticalNormalizedPosition - scrollBefore) < 1e-5,
            "Back lost list scroll state");
        check(command.InputField.text == original && (long)Field(session, "revision") == revision, "Back changed draft or generated");
        command.InputField.text = Pair + ",I12"; revision = (long)Field(session, "revision");
        Call(picker, "ShowPower");
        check(slider.maxValue >= 12 && (string)Field(picker, "powerText") == "12" && command.InputField.text == Pair + ",I12" && (long)Field(session, "revision") == revision,
            "out-of-range existing power was clamped or regenerated on display");
        slider.value = 11;
        check(command.InputField.text == Pair + ",I11" && slider.maxValue >= 12, "reducing an existing out-of-range power shrank the slider range");
        slider.value = 12;
        check(command.InputField.text == Pair + ",I12", "slider could not return to the original out-of-range power");
        command.InputField.text = Pair + ",IQuad"; revision = (long)Field(session, "revision"); Call(picker, "ShowPower");
        check((string)Field(picker, "powerText") == "2" && command.InputField.text == Pair + ",IQuad" && (long)Field(session, "revision") == revision,
            "named power was rewritten just by opening detail");
        command.InputField.text = Pair + ",IBack"; revision = (long)Field(session, "revision"); Call(picker, "ShowPower");
        check(command.InputField.text == Pair + ",IBack" && (long)Field(session, "revision") == revision, "non-power curve silently converted on display");
        check(directions.All(t => !t.isOn), "non-power curve misleadingly preselected a Power direction");
        directions[0].isOn = true;
        check(command.InputField.text.StartsWith(Pair + ",I", StringComparison.Ordinal) && command.InputField.text != Pair + ",IBack", "explicit direction did not activate Power for a non-power curve");
        command.InputField.text = Pair + ",rot1_0"; revision = (long)Field(session, "revision"); Call(picker, "ShowPower");
        Call(picker, "ChangePowerDirection", 2); slider.value = 2.5f;
        check(command.InputField.text == Pair + ",rot1_0" && (long)Field(session, "revision") == revision, "Copy only power controls damaged effect arguments");
        ((UIButton)Field(picker, "copy")).Button.onClick.Invoke();
        check(GUIUtility.systemCopyBuffer == "IO2.5", "Copy only did not copy the selected numeric easing");
        original = command.InputField.text; Call(picker, "Hide");
        check(!root.activeSelf && command.InputField.text == original && (long)Field(session, "revision") == revision, "closing detail changed draft or generated");
        Call(editor, "Close");
    }
}
