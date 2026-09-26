using System;
using System.Globalization;
using System.Reflection;
using ChroMapper_CameraMovement.CameraPlus;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using UnityEngine;
using Object = UnityEngine.Object;

// Call after Program.CameraIsolation(), before UiChecks.Run():
// CameraPlaybackChecks.Run(Check);
// Uses the product CameraMovement with owned disabled Cameras: no render, clock or file I/O.
internal static class CameraPlaybackChecks
{
    private const string Minimal = "{\"StartPos\":{},\"EndPos\":{}}";
    private const string Linear = "{\"StartPos\":{\"x\":0,\"y\":2,\"z\":-4,\"FOV\":60}," +
        "\"EndPos\":{\"x\":8,\"y\":6,\"z\":4,\"FOV\":80}," +
        "\"StartRot\":{\"x\":0,\"y\":350,\"z\":0},\"EndRot\":{\"x\":0,\"y\":10,\"z\":0}," +
        "\"Duration\":4,\"Delay\":2,\"EaseTransition\":false}";

    internal static void Run(Action<bool, string> check)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        var instance = typeof(Options).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        object originalOptions = instance.GetValue(null);
        var culture = CultureInfo.CurrentCulture;
        float originalFov = Settings.Instance.CameraFOV;
        Camera main = null, sub = null, comparison = null;
        try
        {
            instance.SetValue(null, new Options {
                movement = false, avatar = true, turnToHead = false, maxDurationErrorOffset = false,
                originXoffset = 1, originYoffset = 2, originZoffset = 3, avatarCameraScale = 2,
                originMatchOffsetY = 3, originMatchOffsetZ = -5, durationErrorWarning = .05f
            });
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Settings.Instance.CameraFOV = 71;
            main = NewCamera("Playback fixture main");
            sub = NewCamera("Playback fixture sub");
            comparison = NewCamera("Playback fixture comparison");
            JsonValues(check);
            Playback(check, main, sub, comparison);
        }
        finally
        {
            try
            {
                if (comparison != null) Object.DestroyImmediate(comparison.gameObject);
                if (sub != null) Object.DestroyImmediate(sub.gameObject);
                if (main != null) Object.DestroyImmediate(main.gameObject);
            }
            finally
            {
                instance.SetValue(null, originalOptions);
                CultureInfo.CurrentCulture = culture;
                Settings.Instance.CameraFOV = originalFov;
            }
        }
    }

    private static void JsonValues(Action<bool, string> check)
    {
        var data = new CameraMovement.CameraData();
        bool loaded = data.LoadFromJson(Json(Minimal), false);
        var m = data.Movements[0];
        Check(check, loaded && m.StartPos == Vector3.zero && m.EndPos == Vector3.zero &&
            m.StartRot == Vector3.zero && m.EndRot == Vector3.zero && m.StartHeadOffset == Vector3.zero &&
            m.EndHeadOffset == Vector3.zero && m.StartFOV == 0 && m.EndFOV == 0 && m.Duration == 0 && m.Delay == 0 &&
            m.EaseTransition && !m.TurnToHead && !m.TurnToHeadHorizontal && m.SectionVisibleObject == null,
            "missing optional values preserve zero pose/FOV/duration and original flags");

        const string numeric = "{\"StartPos\":{\"x\":1.25,\"y\":2,\"z\":3,\"FOV\":55}," +
            "\"EndPos\":{\"x\":4.5,\"y\":5,\"z\":6,\"FOV\":85}," +
            "\"StartRot\":{\"x\":7,\"y\":8,\"z\":9},\"EndRot\":{\"x\":10,\"y\":11,\"z\":12}," +
            "\"StartHeadOffset\":{\"x\":13,\"y\":14,\"z\":15},\"EndHeadOffset\":{\"x\":16,\"y\":17,\"z\":18}," +
            "\"Duration\":2,\"Delay\":0.5,\"TurnToHead\":true,\"TurnToHeadHorizontal\":true,\"EaseTransition\":false," +
            "\"VisibleObject\":{\"avatar\":false,\"ui\":true}}";
        loaded = data.LoadFromJson(Json(numeric), false); m = data.Movements[0];
        Check(check, loaded && m.StartPos == new Vector3(1.25f, 2, 3) && m.EndPos == new Vector3(4.5f, 5, 6) &&
            m.StartRot == new Vector3(7, 8, 9) && m.EndRot == new Vector3(10, 11, 12) &&
            m.StartHeadOffset == new Vector3(13, 14, 15) && m.EndHeadOffset == new Vector3(16, 17, 18) &&
            m.StartFOV == 55 && m.EndFOV == 85 && m.Duration == 2 && m.Delay == .5f &&
            m.TurnToHead && m.TurnToHeadHorizontal && !m.EaseTransition &&
            m.SectionVisibleObject.avatar == false && m.SectionVisibleObject.ui == true,
            "numeric JSON is converted through the string DTO with all pose/section values intact");

        data.LoadFromJson("{\"ActiveInPauseMenu\":false,\"TurnToHeadUseCameraSetting\":true,\"Movements\":[" + Minimal + "]}", false);
        data.LoadFromJson(Json(Minimal), false);
        Check(check, !data.ActiveInPauseMenu && data.TurnToHeadUseCameraSetting,
            "missing root flags retain the previous load's flags");
        Check(check, !data.LoadFromJson("null", false) && !data.LoadFromJson("{}", false) &&
            data.LoadFromJson("{\"Movements\":[]}", false) && data.Movements.Count == 0,
            "null/missing movement array is rejected but an empty array is accepted");

        const string clamped = "{\"StartPos\":{},\"EndPos\":{},\"Duration\":-1}";
        data.LoadFromJson(Json(clamped), false);
        Check(check, !data.LoadFromJson("]", false) && data.Movements.Count == 0 && data.MaxDurationError == 0 &&
            data.MinDurationError == 0 && data.TotalDurationError == 0 && !data.durationErrorWarning &&
            !data.ActiveInPauseMenu && data.TurnToHeadUseCameraSetting,
            "syntax failure clears movements/statistics but retains root flags");
        Exception partial = Capture(() => data.LoadFromJson(Json(clamped,
            "{\"StartPos\":{\"x\":\"bad\",\"y\":0,\"z\":0},\"EndPos\":{}}"), false));
        Check(check, partial is FormatException && data.Movements.Count == 1 && Near(data.Movements[0].Duration, .01f) &&
            Near(data.MaxDurationError, 1.01f) && data.TotalDurationError == 0 && !data.durationErrorWarning,
            "value failure propagates after retaining earlier entries and intermediate duration statistics");

        foreach (var row in new[] { new[] { "en-US", "1,5", "2,5" }, new[] { "de-DE", "1.5", "2.5" } })
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(row[0]);
            loaded = data.LoadFromJson(Json(DecimalPose(row[1], row[2])), false);
            Check(check, loaded && Near(data.Movements[0].StartPos.x, 1.5f) && Near(data.Movements[0].EndPos.x, 2.5f),
                "alternate decimal separator preserves pose in " + row[0]);
        }
        foreach (string name in new[] { "ja-JP", "en-US", "de-DE", "fr-FR" })
        foreach (string separator in new[] { ".", "," })
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
            var root = Newtonsoft.Json.Linq.JObject.Parse(Json(DecimalPose("1" + separator + "5", "2" + separator + "5")));
            var entry = root["Movements"][0];
            entry["StartRot"] = new Newtonsoft.Json.Linq.JObject {
                ["x"] = "12" + separator + "5", ["y"] = "13" + separator + "5", ["z"] = "14" + separator + "5"
            };
            entry["EndRot"] = new Newtonsoft.Json.Linq.JObject {
                ["x"] = "22" + separator + "5", ["y"] = "23" + separator + "5", ["z"] = "24" + separator + "5"
            };
            loaded = data.LoadFromJson(root.ToString(Newtonsoft.Json.Formatting.None), false);
            Check(check, loaded && Near(data.Movements[0].StartPos.x, 1.5f) && Near(data.Movements[0].EndPos.x, 2.5f) &&
                data.Movements[0].StartRot == new Vector3(12.5f, 13.5f, 14.5f) &&
                data.Movements[0].EndRot == new Vector3(22.5f, 23.5f, 24.5f),
                "start/end pose use the same decimal normalization in " + name + " with " + separator);
        }
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        loaded = data.LoadFromJson(Json("{\"StartPos\":{\"y\":\"bad\"},\"EndPos\":{\"y\":\"bad\"}}"), false);
        Check(check, loaded && data.Movements[0].StartPos == Vector3.zero && data.Movements[0].EndPos == Vector3.zero,
            "an absent x skips the complete vector including otherwise invalid y");
        loaded = data.LoadFromJson(Json(clamped), false);
        Check(check, loaded && Near(data.Movements[0].Duration, .01f) && Near(data.MaxDurationError, 1.01f) &&
            data.MinDurationError == 0 && Near(data.TotalDurationError, 1.01f) && data.durationErrorWarning,
            "duration clamp and raw decimal accumulation retain their distinct values");
    }

    private static void Playback(Action<bool, string> check, Camera main, Camera sub, Camera comparison)
    {
        var normal = Ready(Json(Linear));
        // Literal expected poses: origin offset, then scale, then origin-match adjustment.
        var times = new[] { 0f, 1f, 2f, 4f, 5f };
        var positions = new[] { new Vector3(2, 11, -7), new Vector3(6, 13, -3), new Vector3(10, 15, 1),
            new Vector3(18, 19, 9), new Vector3(18, 19, 9) };
        var yaw = new[] { 350f, 355f, 0f, 10f, 10f };
        var fov = new[] { 60f, 65f, 70f, 80f, 80f };
        for (int i = 0; i < times.Length; i++)
        {
            normal.CameraUpdate(times[i], main.gameObject, sub, Vector3.up);
            Check(check, Pose(sub, positions[i], yaw[i], fov[i]), "linear fixed pose at " + times[i] + " seconds");
        }
        normal.CameraUpdate(6, main.gameObject, sub, Vector3.up);
        Check(check, Pose(sub, new Vector3(2, 11, -7), 350, 60) && normal.eventID == 1 &&
            normal.movementStartTime == 6 && normal.movementNextStartTime == 12,
            "next-start equality loops to the next segment start after the delay");

        var cubic = Ready(Json(Linear.Replace("\"EaseTransition\":false", "\"EaseTransition\":true")));
        cubic.CameraUpdate(1, null, sub, Vector3.up, false);
        bool firstQuarter = Pose(sub, new Vector3(3, 11.5f, -6), 351.25f, 61.25f);
        cubic.CameraUpdate(3, null, sub, Vector3.up, false);
        Check(check, firstQuarter && Pose(sub, new Vector3(17, 18.5f, 8), 8.75f, 78.75f),
            "cubic ease preserves the two literal quarter-point poses");

        string first = Linear.Replace("\"Duration\":4,\"Delay\":2", "\"Duration\":2,\"Delay\":0");
        string inherited = "{\"StartPos\":{},\"EndPos\":{},\"Duration\":2,\"EaseTransition\":false}";
        var fastPreview = Ready(Json(first, inherited)); var fastNormal = Ready(Json(first, inherited));
        fastPreview.CameraUpdate(2.5f, null, sub, Vector3.up, false);
        fastNormal.CameraUpdate(2.5f, main.gameObject, comparison, Vector3.up);
        Check(check, Near(sub.fieldOfView, 80) && Near(comparison.fieldOfView, 71) &&
            fastPreview.eventID == 2 && fastPreview.movementStartTime == 2,
            "skipped-segment preview carries completed FOV; normal playback retains its prior sampled FOV");

        var zero = Ready(Json(Linear.Replace("\"Duration\":4,\"Delay\":2", "\"Delay\":1")));
        zero.movePerc = .25f; zero.CameraUpdate(.5f, null, sub, Vector3.up, false);
        Check(check, Near(zero.movePerc, .25f) && Pose(sub, new Vector3(6, 13, -3), 355, 65),
            "an omitted zero duration with a positive delay retains the prior interpolation fraction");

        Options.Instance.maxDurationErrorOffset = true;
        var offset = Ready(Json(Linear)); offset.data.MaxDurationError = .5f;
        offset.CameraUpdate(.5f, null, sub, Vector3.up, false);
        bool corrected = Pose(sub, new Vector3(6, 13, -3), 355, 65);
        offset.data.durationErrorWarning = true; offset.CameraUpdate(.5f, null, sub, Vector3.up, false);
        bool warningSkips = Pose(sub, new Vector3(4, 12, -5), 352.5f, 62.5f);
        offset.data.durationErrorWarning = false; Options.Instance.movement = true;
        offset.CameraUpdate(.5f, null, sub, Vector3.up, false);
        Check(check, corrected && warningSkips && Pose(sub, new Vector3(4, 12, -5), 352.5f, 62.5f),
            "duration correction applies only without warnings and with movement disabled");
        Options.Instance.maxDurationErrorOffset = false;

        var applied = Ready(Json(Linear)); main.fieldOfView = 53;
        applied.CameraUpdate(1, main.gameObject, sub, Vector3.up);
        Check(check, Pose(main, new Vector3(6, 13, -3), 355, 53) && Near(Settings.Instance.CameraFOV, 65) &&
            Pose(sub, new Vector3(6, 13, -3), 355, 65), "movement-enabled normal playback updates main pose and global FOV");
        Vector3 sentinel = new Vector3(123, 234, 345); Quaternion sentinelRotation = Quaternion.Euler(17, 27, 37);
        main.transform.SetPositionAndRotation(sentinel, sentinelRotation); Settings.Instance.CameraFOV = 79;
        applied.CameraUpdate(2, main.gameObject, sub, Vector3.up, false);
        Check(check, main.transform.position == sentinel && Quaternion.Angle(main.transform.rotation, sentinelRotation) < .001f &&
            Settings.Instance.CameraFOV == 79 && Pose(sub, new Vector3(10, 15, 1), 0, 70),
            "independent preview leaves main pose and global FOV unchanged even when movement is enabled");
        Options.Instance.movement = false;

        normal.NowFOV = 73; normal.movePerc = .6f; normal.MovementPositionReset();
        bool resetFields = normal.eventID == 0 && normal.movementNextStartTime == 0 && normal.NowFOV == 73 && normal.movePerc == .6f;
        normal.CameraUpdate(1, main.gameObject, sub, Vector3.up);
        Check(check, resetFields && Pose(sub, new Vector3(6, 13, -3), 355, 65),
            "rewind reset clears only segment cursor/time before fixed-time reevaluation");
        var unloaded = new CameraMovement();
        sub.transform.SetPositionAndRotation(sentinel, sentinelRotation); sub.fieldOfView = 77;
        unloaded.CameraUpdate(float.NaN, main.gameObject, sub, Vector3.up, false);
        Check(check, sub.transform.position == sentinel && Quaternion.Angle(sub.transform.rotation, sentinelRotation) < .001f &&
            sub.fieldOfView == 77, "unloaded data returns before preview time validation or camera writes");
        var finite = Ready(Json(Linear));
        Check(check, Capture(() => finite.CameraUpdate(float.NaN, null, sub, Vector3.up, false)) is InvalidOperationException &&
            Capture(() => finite.CameraUpdate(float.PositiveInfinity, null, sub, Vector3.up, false)) is InvalidOperationException &&
            finite.eventID == 0, "loaded independent preview rejects nonfinite time before advancing segments");

        int avatarBit = 1 << CameraMovementController.avatarLayer, unrelated = (1 << 3) | (1 << 7);
        main.cullingMask = sub.cullingMask = unrelated | avatarBit; Options.Instance.movement = true;
        var visibility = Ready(Json("{\"StartPos\":{},\"EndPos\":{},\"Duration\":1,\"VisibleObject\":{\"avatar\":false}}", inherited));
        visibility.CameraUpdate(0, main.gameObject, sub, Vector3.up);
        Check(check, main.cullingMask == unrelated && sub.cullingMask == unrelated,
            "section visibility changes only the avatar bit in both enabled cameras");
        visibility.CameraUpdate(1, main.gameObject, sub, Vector3.up, false);
        Check(check, main.cullingMask == unrelated && sub.cullingMask == (unrelated | avatarBit) && visibility.avatarLayer,
            "leaving an explicit section restores the default avatar bit only on the preview target");

        HeadTracking(check, main, sub, sentinel, sentinelRotation);
    }

    private static void HeadTracking(Action<bool, string> check, Camera main, Camera sub,
        Vector3 sentinel, Quaternion sentinelRotation)
    {
        // At t=2 the unscaled offset position is (5,6,3), the scaled final position is
        // (10,15,1), and target matching produces direction (95,97,92).
        var position = new Vector3(10, 15, 1);
        var look = Quaternion.LookRotation(new Vector3(95, 97, 92));
        foreach (bool horizontal in new[] { false, true })
        foreach (bool updateMain in new[] { false, true })
        foreach (bool movement in new[] { false, true })
        {
            Options.Instance.movement = movement;
            Options.Instance.turnToHead = horizontal;
            Settings.Instance.CameraFOV = 79;
            main.fieldOfView = 53;
            main.transform.SetPositionAndRotation(sentinel, sentinelRotation);
            sub.transform.SetPositionAndRotation(sentinel, sentinelRotation);
            var tracking = Ready(Json(Linear));
            tracking.data.TurnToHeadUseCameraSetting = horizontal;
            var entry = tracking.data.Movements[0];
            entry.TurnToHead = !horizontal;
            entry.TurnToHeadHorizontal = horizontal;
            entry.StartRot = new Vector3(12, 350, 24);
            entry.EndRot = new Vector3(12, 10, 24);
            var expected = horizontal ? Quaternion.Euler(12, look.eulerAngles.y, 24) : look;
            tracking.CameraUpdate(2, main.gameObject, sub, new Vector3(100, 100, 100), updateMain);
            string context = "horizontal=" + horizontal + "; updateMain=" + updateMain + "; movement=" + movement;
            Check(check, Vector3.Distance(sub.transform.position, position) < .0001f &&
                Quaternion.Angle(sub.transform.rotation, expected) < .01f && Near(sub.fieldOfView, 70),
                "head tracking updates preview pose/FOV and preserves horizontal pitch/roll: " + context);
            bool mainChanges = updateMain && movement;
            Check(check, Vector3.Distance(main.transform.position, mainChanges ? position : sentinel) < .0001f &&
                Quaternion.Angle(main.transform.rotation, mainChanges ? expected : sentinelRotation) < .01f &&
                Near(Settings.Instance.CameraFOV, mainChanges ? 70 : 79) && Near(main.fieldOfView, 53),
                "head tracking respects main pose/global FOV ownership: " + context);
        }
    }

    private static string Json(params string[] entries) => "{\"Movements\":[" + string.Join(",", entries) + "]}";
    private static string DecimalPose(string start, string end) => "{\"StartPos\":{\"x\":\"" + start +
        "\",\"y\":0,\"z\":0},\"EndPos\":{\"x\":\"" + end + "\",\"y\":0,\"z\":0}}";
    private static CameraMovement Ready(string json)
    {
        var result = new CameraMovement { NowFOV = 71 };
        if (!result.data.LoadFromJson(json, false) || result.data.Movements.Count == 0)
            throw new InvalidOperationException("Invalid playback test fixture JSON.");
        result.dataLoaded = true; result.MovementPositionReset(); return result;
    }
    private static Camera NewCamera(string name) { var camera = new GameObject(name).AddComponent<Camera>(); camera.enabled = false; return camera; }
    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < .0001f;
    private static bool Pose(Camera camera, Vector3 position, float yaw, float fov) =>
        Vector3.Distance(camera.transform.position, position) < .0001f &&
        Quaternion.Angle(camera.transform.rotation, Quaternion.Euler(0, yaw, 0)) < .001f && Near(camera.fieldOfView, fov);
    private static Exception Capture(Action action) { try { action(); return null; } catch (Exception e) { return e; } }
    private static void Check(Action<bool, string> check, bool condition, string message) => check(condition, "Camera playback: " + message);
}
