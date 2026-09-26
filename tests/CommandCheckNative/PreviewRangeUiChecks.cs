using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Beatmap.Base.Customs;
using ChroMapper_CameraMovement.CameraPlus;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

static class PreviewRangeUiChecks
{
    internal static string OutputDirectory;
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static object Field(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Flags).SetValue(obj, value);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Flags).Invoke(obj, args);
    static object Result(object session) => session.GetType().GetProperty("Result", Flags).GetValue(session);
    static object WaitResult(object editor)
    {
        var session = Field(editor, "session");
        Call(session, "Invalidate", -1);
        int frame = 0; var deadline = DateTime.UtcNow.AddSeconds(10);
        while (Result(session) == null && DateTime.UtcNow < deadline) { Call(session, "Tick", frame++); Thread.Sleep(1); }
        if (Result(session) == null) throw new Exception("Range UI result timed out");
        return Result(session);
    }
    static void Commit(UITextInput input, string value)
    {
        input.InputField.SetTextWithoutNotify(value);
        input.InputField.onEndEdit.Invoke(value);
    }
    internal static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(4, 0); rect.offsetMax = new Vector2(-4, 0);
    }
    internal static void Run(Action<bool, string> check, BookmarkMenuUI menu, object editor, GameObject canvasObject)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var root = (GameObject)editor.GetType().GetProperty("Root", Flags).GetValue(editor);
        var controller = menu.movementController._bookmarkController;
        var map = BeatSaberSongContainer.Instance.Map;
        var savedBookmarks = map.Bookmarks; var savedContainers = controller.bookmarkContainers;
        var containers = new List<BookmarkContainer>();
        try {
            map.Bookmarks = new[] { "center2", "side3,next", "center4,side5", "side2", "center3", "stop" }
                .Select((name, i) => new BaseBookmark { JsonTime = i * 8, Name = name }).ToList();
            foreach (var data in map.Bookmarks) {
                var obj = new GameObject("Range bookmark", typeof(RectTransform), typeof(Image), typeof(Tooltip));
                obj.SetActive(false);
                var container = obj.AddComponent<BookmarkContainer>(); container.Init(controller.bookmarkManager, data);
                containers.Add(container);
            }
            controller.bookmarkContainers = containers;
            Set(controller.bookmarkManager, "bookmarkContainers", containers);
            var before = root.transform.Find("Before count").GetComponent<UITextInput>();
            var after = root.transform.Find("After count").GetComponent<UITextInput>();
            var minusBefore = root.transform.Find("Before minus").GetComponent<UIButton>();
            var plusBefore = root.transform.Find("Before plus").GetComponent<UIButton>();
            var minusAfter = root.transform.Find("After minus").GetComponent<UIButton>();
            var plusAfter = root.transform.Find("After plus").GetComponent<UIButton>();
            var restart = (UIButton)Field(editor, "restart");
            var command = (UITextInput)Field(editor, "command");
            var preview = Field(editor, "preview");
            Call(editor, "Open", containers[2]);
            check(before.InputField.text == "0" && after.InputField.text == "0" && !before.InputField.interactable &&
                !plusAfter.Button.interactable, "new range defaults or checking lock");
            var result = WaitResult(editor);
            check((bool)Field(result, "Valid"), "range UI fixture: " + Field(result, "Details"));
            check(!minusBefore.Button.interactable && !minusAfter.Button.interactable &&
                plusBefore.Button.interactable && plusAfter.Button.interactable, "range lower bounds");
            var session = Field(editor, "session"); long revision = (long)Field(session, "revision");
            before.InputField.SetTextWithoutNotify("2");
            check((int)Field(editor, "beforeCount") == 0, "range changed before input commit");
            Commit(before, "2"); plusAfter.Button.onClick.Invoke(); plusAfter.Button.onClick.Invoke();
            check(before.InputField.text == "2" && after.InputField.text == "2" && !plusBefore.Button.interactable,
                "separate before/after controls");
            check(ReferenceEquals(result, Result(session)) && (long)Field(session, "revision") == revision &&
                Field(session, "running") == null, "changing range regenerated commands");
            var range = Call(result, "Range", 2, 2);
            check((float)Field(preview, "start") == (float)(double)Field(range, "Start") &&
                (float)Field(preview, "end") == (float)(double)Field(range, "End") &&
                (float)Field(preview, "previous") == (float)Field(preview, "start"), "range not applied at its start");
            check(((TextMeshProUGUI)Field(editor, "interval")).text.StartsWith("BEAT 0 to 40"), "displayed range is still the target only");
            CheckCamera(check, preview, (string)Field(result, "Json"));
            Set(preview, "clock", Time.realtimeSinceStartup - .7f); Call(preview, "Tick", Vector3.up);
            restart.Button.onClick.Invoke();
            check((float)Field(preview, "previous") == (float)Field(preview, "start") &&
                ReferenceEquals(result, Result(session)), "Restart did not use the expanded range");
            Layout(check, root);
            Capture(root, canvasObject, preview, "preview-range.png");
            Commit(before, ""); Commit(after, "bad");
            check(before.InputField.text == "2" && after.InputField.text == "2", "invalid counts were not restored");
            Commit(before, "-5"); Commit(after, "9999999999");
            check(before.InputField.text == "0" && after.InputField.text == "3" && !plusAfter.Button.interactable,
                "numeric count overflow did not clamp to available bookmarks");
            Commit(before, "1"); Commit(after, "1");
            float clock = Time.realtimeSinceStartup - .3f; Set(preview, "clock", clock);
            command.InputField.text = "center5";
            check(!before.InputField.interactable && !restart.Button.interactable && Field(preview, "camera") == null,
                "checking kept range controls or stale camera active");
            Commit(before, "0");
            check(before.InputField.text == "1", "pending result accepted a stale range edit");
            result = WaitResult(editor);
            check(before.InputField.text == "1" && after.InputField.text == "1" &&
                (float)Field(preview, "clock") == clock, "same-range regeneration lost counts or playback phase");
            command.InputField.text = "not_a_command"; result = WaitResult(editor);
            check(!(bool)Field(result, "Valid") && !before.InputField.interactable && !plusAfter.Button.interactable &&
                !restart.Button.interactable && Field(preview, "camera") == null, "warning allowed stale playback");
            command.InputField.text = "center5"; WaitResult(editor); Commit(before, "2");
            map.Bookmarks.RemoveAt(0); Call(editor, "OnInputChanged"); WaitResult(editor);
            check(before.InputField.text == "1" && !plusBefore.Button.interactable, "deleted neighbor did not shrink range");
            map.Bookmarks.Insert(0, containers[0].Data); Call(editor, "OnInputChanged"); WaitResult(editor);
            check(before.InputField.text == "1" && plusBefore.Button.interactable, "new neighbor did not refresh range limit");
            Call(editor, "Close"); Call(editor, "Open", containers[0]); WaitResult(editor);
            check(before.InputField.text == "0" && after.InputField.text == "0" && !before.InputField.interactable,
                "first bookmark or reopen defaults");
            Call(editor, "Close"); Call(editor, "Open", containers[5]); WaitResult(editor);
            check(!after.InputField.interactable && !plusAfter.Button.interactable, "last bookmark after bound");
            Call(editor, "Close");
            containers[3].Data.JsonTime = 16;
            Call(editor, "Open", containers[2]); WaitResult(editor);
            check(Field(preview, "camera") == null && plusAfter.Button.interactable, "zero interval cannot be expanded");
            plusAfter.Button.onClick.Invoke();
            check(Field(preview, "camera") != null && restart.Button.interactable, "neighbor did not restore zero interval preview");
            containers[3].Data.JsonTime = 24;
            Call(editor, "Close");
            menu.bookmarkMenuInputText.InputField.text = "center2";
            Call(editor, "Open", new object[] { null }); result = WaitResult(editor);
            check(before.InputField.text == "0" && after.InputField.text == "0" && (bool)Field(result, "Valid"), "new draft range defaults");
            plusAfter.Button.onClick.Invoke();
            check(after.InputField.text == "1" && ReferenceEquals(result, Result(Field(editor, "session"))) &&
                map.Bookmarks.Count == 6, "draft range applied a bookmark or regenerated output");
            Call(editor, "Close");
            check(Field(preview, "camera") == null && Field(preview, "texture") == null &&
                !before.InputField.interactable, "range close leaked resources or input");
        } finally {
            Call(editor, "Close");
            map.Bookmarks = savedBookmarks; controller.bookmarkContainers = savedContainers;
            Set(controller.bookmarkManager, "bookmarkContainers", savedContainers);
            foreach (var container in containers) Object.DestroyImmediate(container.gameObject);
        }
    }
    static void CheckCamera(Action<bool, string> check, object preview, string json)
    {
        var normal = new CameraMovement(); normal.data.LoadFromJson(json, false); normal.dataLoaded = true;
        normal.MovementPositionReset(); normal.NowFOV = (float)Field(preview, "initialFov");
        var reference = new GameObject("Range camera reference").AddComponent<Camera>();
        try {
            float from = (float)Field(preview, "start"), to = (float)Field(preview, "end");
            var mini = (Camera)Field(preview, "camera");
            foreach (float point in new[] { from, from + (to - from) * .45f, to - .001f }) {
                normal.CameraUpdate(point, null, reference, Vector3.up, false);
                Call(preview, "UpdateAt", point, Vector3.up);
                check(Vector3.Distance(mini.transform.position, reference.transform.position) < 1e-5f &&
                    Quaternion.Angle(mini.transform.rotation, reference.transform.rotation) < .001f &&
                    Math.Abs(mini.fieldOfView - reference.fieldOfView) < 1e-5f, "expanded preview camera diverged from complete script");
            }
        } finally { Object.DestroyImmediate(reference.gameObject); }
    }
    static void Layout(Action<bool, string> check, GameObject root)
    {
        var names = new[] { "Before label", "Before minus", "Before count", "Before plus", "After label", "After minus", "After count", "After plus" };
        var controls = names.Select(n => (RectTransform)root.transform.Find(n)).ToArray();
        check(controls.Zip(controls.Skip(1), (a, b) => a.anchoredPosition.x + a.rect.width / 2 <= b.anchoredPosition.x - b.rect.width / 2).All(x => x),
            "range controls overlap horizontally");
        check(controls.All(c => c.GetComponentsInChildren<Tooltip>(true).All(t => !t.enabled)), "range controls inherited hover popups");
        var preview = (RectTransform)root.transform.Find("Mini preview");
        check(preview.rect.width == 328 && preview.rect.height == 184.5f &&
            -preview.anchoredPosition.y + preview.rect.height / 2 < -controls[0].anchoredPosition.y - 12,
            "range controls overlap or shrink the mini preview");
        check(-((RectTransform)root.transform.Find("Apply draft")).anchoredPosition.y + 13 <= ((RectTransform)root.transform).rect.height,
            "apply button outside resized panel");
    }
    static void Capture(GameObject root, GameObject canvasObject, object preview, string name)
    {
        if (string.IsNullOrEmpty(OutputDirectory)) return;
        var cameraObject = new GameObject("Range UI camera"); var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .08f, .08f); camera.orthographic = true;
        var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
        var texture = new RenderTexture(640, 570, 24); camera.targetTexture = texture;
        Canvas.ForceUpdateCanvases(); ((Camera)Field(preview, "camera")).Render(); camera.Render();
        var old = RenderTexture.active; RenderTexture.active = texture; var image = new Texture2D(640, 570, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 640, 570), 0, 0); image.Apply();
        Directory.CreateDirectory(OutputDirectory); File.WriteAllBytes(Path.Combine(OutputDirectory, name), image.EncodeToPNG());
        RenderTexture.active = old; camera.targetTexture = null;
        Object.DestroyImmediate(image); Object.DestroyImmediate(texture); Object.DestroyImmediate(cameraObject);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
    }
}
