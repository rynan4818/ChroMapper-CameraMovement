using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Util;
using Newtonsoft.Json;
using ScriptMapper.Core;
using ScriptMapper.Core.Models;
using ScriptMapper.Core.Utils;
using TMPro;
using UnityEngine;

static class EasingChecks
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static object Field(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Flags).SetValue(obj, value);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Flags).Invoke(obj, args);
    const string Start = "q_+0.5000_1.500_-3.00_0_0_0_60";
    const string End = "q_2.000_2_-1_0_20_0_80";
    const string Pair = Start + "," + End;
    sealed class QuietLog : ScriptMapper.Core.Abstractions.ILogger {
        public void Log(string s) { } public void LogDebug(string s) { }
        public void LogWarning(string s) { } public void LogError(string s) { }
    }
    internal static void Run(Action<bool, string> check, object editor)
    {
        var expectedNames = (from family in new[] { "Sine", "Quad", "Cubic", "Quart", "Quint", "Expo", "Circ", "Back", "Elastic", "Bounce" }
                             from direction in new[] { "In", "Out", "InOut" } select direction + family).ToArray();
        check(EaseUtils.SupportedEasingNames.Count == 30 && expectedNames.All(n => EaseUtils.SupportedEasingNames.Contains(n)), "standard easing catalog incomplete");
        bool readOnly = false;
        try { ((IList<string>)EaseUtils.SupportedEasingNames)[0] = "Changed"; } catch (NotSupportedException) { readOnly = true; }
        check(readOnly, "catalog can modify the core's registration");
        foreach (var choice in EasingChoice.Standard.Concat(new[] { EasingChoice.Linear })) {
            bool accepted = TransitionInput.TryReplace(Pair + ",ISine", choice.Code, out var actual, out _);
            check(accepted && actual == (choice == EasingChoice.Linear ? Pair : Pair + "," + choice.Code), "selection modified q coordinates: " + choice.Name);
            var draft = CommandDraft.Capture(0, 0, actual);
            var result = ScriptMapperCommandCheck.Run(draft, CancellationToken.None).GetAwaiter().GetResult();
            // Compare short helper output against the independently typed full function name.
            string full = choice.Code == "False" ? "False" : choice.Name;
            var manual = CommandDraft.Capture(0, 0, Pair + "," + full);
            var output = new ScriptMapperService(new QuietLog()).MapSnapshotAsync(manual.Input.Freeze(out _)).GetAwaiter().GetResult();
            check(result.Valid && result.Json == JsonConvert.SerializeObject(output), "helper differs from typed full easing: " + choice.Name);
            if (choice.HasOvershoot) GeneratedOvershoot(check, choice, result, editor);
        }
        var cases = new Dictionary<string, string> {
            { Pair, Pair + ",IOSine" }, { Start, Start + ",stop,IOSine" },
            { Pair + ",", Pair + ",IOSine" }, { Pair + ", easeInQuad  ", Pair + ",IOSine" },
            { "->" + End, "->" + End + ",IOSine" }, { "->" + End + ",ISine", "->" + End + ",IOSine" },
            { "center$X1.250$F80,next,I2.5", "center$X1.250$F80,next,IOSine" }
        };
        foreach (var pair in cases) check(TransitionInput.TryReplace(pair.Key, "IOSine", out var changed, out _) && changed == pair.Value, "wrong editable span: " + pair.Key);
        foreach (string text in new[] { "", " ", ",side3", "center2,", "->", "#avatarOFF", "fill4,center2,side3", "copy0", "spline,q_0,q_1", "bspline,q_0,q_1", "rotate3,1", "vibro1", "script,foo", "center2,side3,rot1_0", "center2,side3,vib0.5,ISine", "center2,side3,rvib_THE_CLOSEUP,1,1", "center2,side3,ISine,tail", "center->side" })
            check(!TransitionInput.TryReplace(text, "IOSine", out var unchanged, out var reason) && unchanged == text && reason.Length > 0, "unsafe insertion accepted: " + text);
        var linearCases = new Dictionary<string, string> {
            { Pair + ",IOSine", Pair }, { Pair + ",False", Pair }, { Pair + ",", Pair },
            { Pair + ", Drift_8_2  ", Pair }, { Pair + ",I2.5", Pair },
            { Pair, Pair }, { Start, Start }, { "  " + Start + "  ", "  " + Start + "  " },
            { "->" + End + ",IOSine", "->" + End }, { "->" + End, "->" + End },
            { "center2,stop,False", "center2,stop" }
        };
        foreach (var pair in linearCases) {
            check(TransitionInput.TryReplace(pair.Key, "False", out var changed, out _) && changed == pair.Value,
                "Linear failed to remove only transition: " + pair.Key);
            check(TransitionInput.Read(changed).CurrentName == "Linear", "Removed transition not recognized as Linear");
        }
        foreach (var text in new[] { "spline,q_0,q_1", "center2,side3,rot1_0", "center2,side3,IOSine,tail" })
            check(!TransitionInput.TryReplace(text, "False", out var unchanged, out _) && unchanged == text,
                "Linear removed a special command parameter");
        check(TransitionInput.Read(Pair).CurrentCode == "False" && TransitionInput.Read(Pair + ",False").CurrentCode == "False", "implicit Linear not recognized");
        check(TransitionInput.Read(Pair + ",false").CurrentName == "Custom", "case-sensitive False silently normalized");
        check(TransitionInput.Read(Pair + ",ease").CurrentCode == "IOCubic", "ease alias not recognized");
        check(TransitionInput.Read(Pair + ",I2.5").CurrentName == "In2.5" && TransitionInput.Read(Pair + ",Drift_8_2").CurrentName == "Drift", "custom easing current value lost");
        check(!TransitionInput.TryReplace(Pair, "Linear", out _, out _), "unsupported literal Linear inserted");
        check(EasingChoice.Standard.Single(c => c.Code == "IBack").Function(.25) < 0 && EasingChoice.Standard.Single(c => c.Code == "OBack").Function(.75) > 1, "curves lost raw overshoot");

        Call(editor, "Open", new object[] { null });
        var command = (UITextInput)Field(editor, "command"); command.InputField.text = Pair + ",ISine";
        var session = Field(editor, "session"); long revision = (long)Field(session, "revision");
        var picker = Field(editor, "easingPicker");
        var root = (GameObject)picker.GetType().GetProperty("Root", Flags).GetValue(picker);
        check(((UIButton)Field(editor, "transitionButton")).GetComponentsInChildren<Tooltip>(true).Length == 0, "Transition retained an inherited tooltip");
        check(((UIButton)Field(editor, "status")).GetComponentsInChildren<Tooltip>(true).Length == 0, "status retained an inherited tooltip");
        check(((Tooltip)Field(editor, "lampTooltip")) != null, "status lamp diagnostic tooltip was removed");
        ((UIButton)Field(editor, "status")).Button.onClick.Invoke();
        var details = (GameObject)Field(editor, "details");
        check(details.activeSelf, "status click no longer opens diagnostics");
        details.GetComponentsInChildren<UIButton>(true).Single(b => b.name == "Copy details").Button.onClick.Invoke();
        check(GUIUtility.systemCopyBuffer == ((TextMeshProUGUI)Field(editor, "diagnosticText")).text, "Copy Details lost diagnostic contents");
        details.GetComponentsInChildren<UIButton>(true).Single(b => b.name == "Close details").Button.onClick.Invoke();
        ((UIButton)Field(editor, "transitionButton")).Button.onClick.Invoke();
        check(root.activeSelf && command.InputField.text == Pair + ",ISine" && (long)Field(session, "revision") == revision, "opening picker changes input or regenerates");
        var buttons = root.GetComponentsInChildren<UIButton>(true);
        check(buttons.Count(b => EasingChoice.Find(b.name) != null) == 31, "picker missing choices");
        foreach (var button in buttons.Where(b => EasingChoice.Find(b.name) != null))
            check(button.GetComponentsInChildren<Tooltip>(true).Length == 0, "curve retained an inherited tooltip: " + button.name);
        var curve = root.GetComponentsInChildren<UnityEngine.Component>().First(c => c != null && c.GetType().Name == "EasingCurveGraphic");
        Call(curve, "OnPointerEnter", new object[] { null }); Call(curve, "OnPointerExit", new object[] { null });
        check((long)Field(session, "revision") == revision, "hover regenerated the map");
        buttons.Single(b => b.name == "IOSine").Button.onClick.Invoke();
        check(command.InputField.text == Pair + ",IOSine" && (long)Field(session, "revision") > revision, "curve click did not update draft");
        revision = (long)Field(session, "revision");
        buttons.Single(b => b.name == "IOSine").Button.onClick.Invoke();
        check((long)Field(session, "revision") == revision, "same choice caused redundant generation");
        buttons.Single(b => b.name == "False").Button.onClick.Invoke();
        check(command.InputField.text == Pair && ((UIButton)Field(editor, "transitionButton")).Text.text == "Transition: Linear",
            "Linear button did not remove transition / refresh label");
        revision = (long)Field(session, "revision");
        buttons.Single(b => b.name == "False").Button.onClick.Invoke();
        check((long)Field(session, "revision") == revision && command.InputField.text == Pair, "Repeated Linear changed input or regenerated");
        buttons.Single(b => b.name == "OQuad").Button.onClick.Invoke();
        check(command.InputField.text == Pair + ",OQuad", "later choice lost");
        Call(session, "Invalidate", -1);
        int frame = 0; var deadline = DateTime.UtcNow.AddSeconds(15);
        while (session.GetType().GetProperty("Result", Flags).GetValue(session) == null && DateTime.UtcNow < deadline) { Call(session, "Tick", frame++); Thread.Sleep(1); }
        check(((UIButton)Field(editor, "status")).Text.text == "Valid" && Field(Field(editor, "preview"), "camera") != null, "choice did not reach a valid camera preview");
        command.InputField.text = Pair + ",easeInOutCubic";
        check(((UIButton)Field(editor, "transitionButton")).Text.text == "Transition: InOutCubic", "typed alias not reflected in picker");
        command.InputField.text = Pair + ",I2.5";
        check(((TextMeshProUGUI)Field(picker, "selected")).text.Contains("I2.5"), "numeric current value replaced by old choice");
        command.InputField.text = Pair + ",rot1_0";
        revision = (long)Field(session, "revision"); buttons.Single(b => b.name == "IOSine").Button.onClick.Invoke();
        check(command.InputField.text == Pair + ",rot1_0" && (long)Field(session, "revision") == revision, "picker damaged effect parameters");
        check(((TextMeshProUGUI)Field(picker, "hint")).text.StartsWith("Copy only"), "unsupported format not explained");
        Call(picker, "Hide"); check(!root.activeSelf && command.InputField.text == Pair + ",rot1_0", "closing picker changed draft");
        Call(editor, "Close"); check(!root.activeSelf, "closing editor left picker open");
        PowerEasingChecks.Run(check, editor);
        DriftEasingChecks.Run(check, editor);
    }

    static void GeneratedOvershoot(Action<bool, string> check, EasingChoice choice, CommandCheckResult result, object editor)
    {
        // Raw easing formulas overshot even in the old Core. Verify the actual
        // product generation path, not just this test assembly's linked sources.
        // This catches a stale merged Core even if the external Core is current.
        var product = editor.GetType().Assembly;
        var draftType = product.GetType("ChroMapper_CameraMovement.Util.CommandDraft", true);
        var checkType = product.GetType("ChroMapper_CameraMovement.Util.ScriptMapperCommandCheck", true);
        const BindingFlags staticFlags = BindingFlags.Static | BindingFlags.NonPublic;
        var draft = draftType.GetMethod("Capture", staticFlags).Invoke(null, new object[] { 0, 0f, Pair + "," + choice.Code });
        var task = (Task)checkType.GetMethod("Run", staticFlags).Invoke(null, new object[] { draft, CancellationToken.None });
        task.GetAwaiter().GetResult();
        var generated = task.GetType().GetProperty("Result").GetValue(task);
        string json = (string)Field(generated, "Json");
        double start = (double)Field(generated, "Start"), end = (double)Field(generated, "End");
        check((bool)Field(generated, "Valid") && json == result.Json && start == result.Start && end == result.End,
              "product generation differs from current Core: " + choice.Name);
        const double startX = .5, endX = 2, margin = .01;
        var script = JsonConvert.DeserializeObject<SongScriptData>(json);
        var samples = new List<(double Time, double X)>();
        decimal cursor = 0;
        foreach (var movement in script.Movements) {
            double time = (double)cursor + movement.Duration / 2;
            if (time >= start && time < end)
                samples.Add((time, (movement.StartPos.x + movement.EndPos.x) / 2));
            cursor += (decimal)movement.Duration + (decimal)movement.Delay;
        }
        check(samples.Count > 1, "no generated easing interval: " + choice.Name);
        var before = samples.OrderBy(s => s.X).First();
        var after = samples.OrderByDescending(s => s.X).First();
        var seeks = new List<(double Time, bool BeforeStart)>();
        if (choice.Direction != 1) {
            check(before.X < startX - margin, "generated easing lost start overshoot: " + choice.Name);
            seeks.Add((before.Time, true));
        }
        if (choice.Direction != 0) {
            check(after.X > endX + margin, "generated easing lost end overshoot: " + choice.Name);
            seeks.Add((after.Time, false));
        }
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;

        // Exercise the product CommandMiniPreview instance. Seeking via its clock
        // avoids real-time waits; midpoint extrema are away from segment boundaries.
        var preview = Field(editor, "preview");
        var input = (UITextInput)Field(editor, "command");
        var root = (GameObject)editor.GetType().GetProperty("Root", Flags).GetValue(editor);
        string originalText = input.InputField.text;
        bool originalOpen = root.activeSelf, originalMovement = Options.Instance.movement;
        float originalFov = Settings.Instance.CameraFOV;
        try {
            Options.Instance.movement = true;
            Call(preview, "Load", json, start, end);
            var camera = (Camera)Field(preview, "camera");
            check(camera != null && camera.targetTexture != null && camera.targetTexture.IsCreated(),
                  "overshoot preview camera was not created: " + choice.Name);
            foreach (var seek in seeks) {
                Set(preview, "clock", Time.realtimeSinceStartup - (float)(seek.Time - start));
                Set(preview, "previous", float.PositiveInfinity);
                Call(preview, "Tick", Vector3.up);
                double scriptX = camera.transform.position.x / Options.Instance.avatarCameraScale - Options.Instance.originXoffset;
                check(seek.BeforeStart ? scriptX < startX - margin : scriptX > endX + margin,
                      "mini camera lost " + (seek.BeforeStart ? "start" : "end") + " overshoot: " + choice.Name);
            }
            check(Settings.Instance.CameraFOV == originalFov, "overshoot preview changed editor FOV: " + choice.Name);
            check(input.InputField.text == originalText && root.activeSelf == originalOpen,
                  "overshoot preview modified command UI: " + choice.Name);
        }
        finally {
            Call(preview, "Dispose");
            Options.Instance.movement = originalMovement;
            Settings.Instance.CameraFOV = originalFov;
        }
        check(Field(preview, "camera") == null && Field(preview, "texture") == null && Field(preview, "displayMaterial") == null,
              "overshoot preview leaked resources: " + choice.Name);
    }
}
