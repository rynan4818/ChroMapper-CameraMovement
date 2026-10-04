using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

static class UiChecks
{
    // Set by the Unity runner when a default TMP font is not installed.
    internal static Font FontSource = null;
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static object Field(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Flags).SetValue(obj, value);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Flags).Invoke(obj, args);
    static T Inactive<T>(string name) where T : UnityEngine.Component { var obj = new GameObject(name, typeof(RectTransform)); obj.SetActive(false); return obj.AddComponent<T>(); }
    public static void Run(Action<bool, string> check)
    {
        var copyMethod = typeof(ChroMapper_CameraMovement.Util.ScriptMapperInput).GetMethod("CopyForSerialization", BindingFlags.Static | BindingFlags.NonPublic);
        var cycle = new SimpleJSON.JSONObject(); cycle["self"] = cycle;
        bool cycleBlocked = false;
        try { copyMethod.Invoke(null, new object[] { cycle, null, 0, "test-cycle" }); }
        catch (TargetInvocationException e) { cycleBlocked = e.InnerException is InvalidOperationException; }
        check(cycleBlocked, "diagnostic copy failed to stop cyclic JSON");
        var deep = new SimpleJSON.JSONArray(); var current = deep;
        for (int i=0;i<70;i++) { var next = new SimpleJSON.JSONArray(); current.Add(next); current=next; }
        bool depthBlocked = false;
        try { copyMethod.Invoke(null, new object[] { deep, null, 0, "test-depth" }); }
        catch (TargetInvocationException e) { depthBlocked = e.InnerException is InvalidOperationException; }
        check(depthBlocked, "diagnostic copy failed to stop deep JSON");
        var shared = new SimpleJSON.JSONObject(); shared["value"] = 3;
        var normal = new SimpleJSON.JSONArray(); normal.Add(shared); normal.Add(shared);
        var copied = (SimpleJSON.JSONNode)copyMethod.Invoke(null, new object[] { normal, null, 0, "test-shared" });
        check(copied.ToString() == normal.ToString(), "shared JSON incorrectly treated as cycle");
        var trace = typeof(ChroMapper_CameraMovement.Util.ScriptMapperInput).Assembly.GetType("ChroMapper_CameraMovement.Util.ScriptMapperDiagnosticTrace");
        check(trace.GetField("FilePath", BindingFlags.Static | BindingFlags.NonPublic) == null, "release trace retains a diagnostic file target");
        var tmpSettings = ScriptableObject.CreateInstance<TMP_Settings>();
        typeof(TMP_Settings).GetField("s_Instance", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, tmpSettings);
        int loggedErrors = 0;
        Application.LogCallback onLog = (message, stack, type) => { if (type == LogType.Exception || type == LogType.Error) loggedErrors++; };
        Application.logMessageReceived += onLog;
        // Opening diagnostic details forces ContentSizeFitter to measure TMP
        // text. Give the synthetic prefabs a real font/material, like the host,
        // rather than bypassing layout or suppressing its errors.
        var font = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(f => f != null && f.material != null);
        if (font == null) font = TMP_FontAsset.CreateFontAsset(FontSource ?? Resources.GetBuiltinResource<Font>("Arial.ttf"));
        check(font != null && font.material != null, "native UI fixture has no usable TMP font");
        Set(tmpSettings, "m_defaultFontAsset", font);
        Set(tmpSettings, "m_leadingCharacters", new TextAsset(""));
        Set(tmpSettings, "m_followingCharacters", new TextAsset(""));
        var persistent = Inactive<PersistentUI>("Persistent test UI");
        typeof(PersistentUI).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, persistent);
        persistent.Sprites = Inactive<Sprites>("Sprites");
        var button = Inactive<UIButton>("Button prefab");
        button.Transform = (RectTransform)button.transform; button.Button = button.gameObject.AddComponent<Button>();
        button.gameObject.AddComponent<Image>().color = new Color(.3f, .3f, .3f);
        button.Text = Inactive<TextMeshProUGUI>("Button text"); button.Text.transform.SetParent(button.transform, false);
        button.Text.font = font;
        button.Text.gameObject.SetActive(true); PreviewRangeUiChecks.Stretch((RectTransform)button.Text.transform);
        button.Text.alignment = TextAlignmentOptions.Center;
        button.Image = Inactive<Image>("Button icon"); button.Image.transform.SetParent(button.transform, false);
        // Exercise tooltip removal on components inherited from real UI prefabs,
        // including inactive descendants rather than only explicitly added tips.
        button.gameObject.AddComponent<Tooltip>().TooltipOverride = "Inherited button tooltip";
        button.Image.gameObject.AddComponent<Tooltip>().TooltipOverride = "Inherited child tooltip";
        button.gameObject.SetActive(true); persistent.ButtonPrefab = button;
        var input = Inactive<UITextInput>("Input prefab"); input.Transform = (RectTransform)input.transform;
        input.gameObject.AddComponent<Image>().color = new Color(.15f, .15f, .15f); input.InputField = input.gameObject.AddComponent<TMP_InputField>();
        var inputViewport = new GameObject("Input viewport", typeof(RectTransform), typeof(RectMask2D));
        inputViewport.transform.SetParent(input.transform, false); PreviewRangeUiChecks.Stretch((RectTransform)inputViewport.transform);
        var inputText = Inactive<TextMeshProUGUI>("Input text"); inputText.transform.SetParent(inputViewport.transform, false);
        inputText.font = font;
        inputText.gameObject.SetActive(true); PreviewRangeUiChecks.Stretch((RectTransform)inputText.transform);
        input.InputField.textComponent = inputText; input.InputField.textViewport = (RectTransform)inputViewport.transform;
        input.gameObject.SetActive(true); persistent.TextInputPrefab = input;
        var dropdown = Inactive<UIDropdown>("Dropdown prefab");
        dropdown.Transform = (RectTransform)dropdown.transform;
        dropdown.gameObject.AddComponent<Image>().color = new Color(.25f, .25f, .25f);
        dropdown.Dropdown = dropdown.gameObject.AddComponent<TMP_Dropdown>();
        var caption = Inactive<TextMeshProUGUI>("Caption");
        caption.transform.SetParent(dropdown.transform, false); caption.font = font;
        caption.fontSize = 14; caption.gameObject.SetActive(true);
        // Match the host JustDropdown prefab, including its oversized inner padding.
        dropdown.Transform.sizeDelta = new Vector2(160, 30);
        var captionRect = (RectTransform)caption.transform;
        captionRect.anchorMin = Vector2.zero; captionRect.anchorMax = Vector2.one;
        captionRect.anchoredPosition = new Vector2(-7.5f, -.5f);
        captionRect.sizeDelta = new Vector2(-35, -13);
        dropdown.Dropdown.captionText = caption;
        var arrow = Inactive<TextMeshProUGUI>("Arrow"); arrow.transform.SetParent(dropdown.transform, false);
        arrow.font = font; arrow.fontSize = 10; arrow.text = "v"; arrow.alignment = TextAlignmentOptions.Center;
        UI.MoveTransform(arrow.transform, 12, 12, 1, .5f, -15, 0); arrow.gameObject.SetActive(true);
        var template = Inactive<ScrollRect>("Template"); template.transform.SetParent(dropdown.transform, false);
        template.gameObject.AddComponent<Image>().color = new Color(.2f, .2f, .2f);
        var templateRect = (RectTransform)template.transform;
        templateRect.anchorMin = Vector2.zero; templateRect.anchorMax = new Vector2(1, 0);
        templateRect.pivot = new Vector2(.5f, 1); templateRect.anchoredPosition = new Vector2(0, 2);
        templateRect.sizeDelta = new Vector2(0, 150);
        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        viewport.transform.SetParent(template.transform, false); PreviewRangeUiChecks.Stretch((RectTransform)viewport.transform);
        var content = new GameObject("Content", typeof(RectTransform)); content.transform.SetParent(viewport.transform, false);
        var contentRect = (RectTransform)content.transform;
        contentRect.anchorMin = new Vector2(0, 1); contentRect.anchorMax = Vector2.one;
        contentRect.pivot = new Vector2(.5f, 1); contentRect.sizeDelta = new Vector2(0, 20);
        var item = Inactive<Toggle>("Item"); item.transform.SetParent(content.transform, false);
        var itemRect = (RectTransform)item.transform;
        itemRect.anchorMin = new Vector2(0, .5f); itemRect.anchorMax = new Vector2(1, .5f);
        itemRect.sizeDelta = new Vector2(0, 20);
        var itemImage = item.gameObject.AddComponent<Image>(); itemImage.color = new Color(.3f, .3f, .3f);
        item.targetGraphic = itemImage;
        var itemText = Inactive<TextMeshProUGUI>("Item Label"); itemText.transform.SetParent(item.transform, false);
        itemText.font = font; itemText.fontSize = 16; itemText.alignment = TextAlignmentOptions.Left;
        itemText.enableAutoSizing = true; itemText.fontSizeMin = 10; itemText.fontSizeMax = 16;
        var itemTextRect = (RectTransform)itemText.transform;
        itemTextRect.anchorMin = Vector2.zero; itemTextRect.anchorMax = Vector2.one;
        itemTextRect.anchoredPosition = new Vector2(5, -.5f); itemTextRect.sizeDelta = new Vector2(-30, -3);
        itemText.gameObject.SetActive(true); item.gameObject.SetActive(true);
        template.viewport = (RectTransform)viewport.transform; template.content = contentRect; template.horizontal = false;
        dropdown.Dropdown.template = templateRect; dropdown.Dropdown.itemText = itemText;
        dropdown.gameObject.SetActive(true); persistent.DropdownPrefab = dropdown;
        var toggle = new GameObject("Strobe Generator", typeof(RectTransform), typeof(Image), typeof(Toggle));
        var canvas = new GameObject("Test canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        // Match the host canvas; a default world-space test canvas can appear in the mini camera.
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var movement = Inactive<CameraMovementController>("Movement"); ChroMapper_CameraMovement.Plugin.movement = movement;
        var menu = new BookmarkMenuUI(); UI._bookmarkMenuUI = menu;
        Options.Instance.cameraMovementEnable = true; Options.Instance.bookmarkEdit = true; Options.Instance.mappingDisable = false;
        UI.ResetTransientStateForShutdown(true);
        menu.AddMenu(canvas.GetComponent<CanvasGroup>());
        var manager = Inactive<BookmarkManager>("Bookmark manager");
        var containers = new List<BookmarkContainer>();
        foreach (var data in BeatSaberSongContainer.Instance.Map.Bookmarks) {
            var c = Inactive<BookmarkContainer>("Bookmark"); c.gameObject.AddComponent<Image>(); c.gameObject.AddComponent<Tooltip>(); c.Init(manager, data); containers.Add(c);
        }
        Set(manager, "bookmarkContainers", containers); int updates = 0; manager.BookmarksUpdated += () => updates++;
        var time = Inactive<AudioTimeSyncController>("Time"); time.MapInfo = BeatSaberSongContainer.Instance.Info;
        CameraMovementController.atsc = time;
        movement._bookmarkController = new BookmarkController { bookmarkManager = manager, bookmarkContainers = containers, atsc = time };
        BookmarkHostChecks.Run(check, movement._bookmarkController);
        var editor = Field(menu, "CommandEditor");
        var root = (GameObject)editor.GetType().GetProperty("Root", Flags).GetValue(editor);
        check(root != null && !root.activeSelf, "UI constructor left screen open");
        var lower = new[] {"Check", "New", "Change", "Delete", "Move"}.Select(name => menu._cameraMovementBookmarkMenu.transform.Find(name).GetComponent<UIButton>()).ToArray();
        check(string.Join("/", lower.Select(b => b.Text.text)) == "Check/New/Change/Del/Move", "button captions");
        CompactBookmarkUiChecks.Layout(check, menu);
        check(lower.Where(b => b.name != "New").All(b => !b.GetComponentsInChildren<Tooltip>(true).Any(t => t.enabled)),
            "bookmark shortcut buttons have no hover popups");
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) {
            Call(editor, "Open", containers[0]);
            var session = Field(editor, "session"); Call(session, "Invalidate", -1); Call(session, "Tick", 0);
            int frame = 1; var deadline = DateTime.UtcNow.AddSeconds(10);
            while (session.GetType().GetProperty("Result", Flags).GetValue(session) == null && DateTime.UtcNow < deadline) {
                Call(session, "Tick", frame++); System.Threading.Thread.Sleep(1);
            }
            var preview = Field(editor, "preview"); var cam = (Camera)Field(preview, "camera");
            check(cam != null && cam.targetTexture != null && cam.targetTexture.IsCreated(), "green result did not create preview texture");
            var restart = (UIButton)Field(editor, "restart");
            check(restart.Button.interactable, "Restart disabled on valid preview");
            var originalResult = session.GetType().GetProperty("Result", Flags).GetValue(session);
            var originalMovement = Field(preview, "movement");
            restart.Button.onClick.Invoke();
            Vector3 firstPosition = cam.transform.position; Quaternion firstRotation = cam.transform.rotation; float firstFov = cam.fieldOfView;
            Set(preview, "clock", Time.realtimeSinceStartup - .7f);
            Call(preview, "Tick", Vector3.up);
            cam.transform.position = new Vector3(999, 999, 999); cam.transform.rotation = Quaternion.Euler(90, 90, 90); cam.fieldOfView = 120;
            restart.Button.onClick.Invoke();
            check((float)Field(preview, "previous") == (float)Field(preview, "start"), "Restart did not evaluate exact interval start");
            check(Vector3.Distance(cam.transform.position, firstPosition) < .0001f && Quaternion.Angle(cam.transform.rotation, firstRotation) < .001f && Math.Abs(cam.fieldOfView - firstFov) < .0001f, "Restart retained stale camera state");
            check(ReferenceEquals(originalMovement, Field(preview, "movement")) && ReferenceEquals(originalResult, session.GetType().GetProperty("Result", Flags).GetValue(session)), "Restart regenerated or replaced preview data");
            Call(preview, "Tick", Vector3.up);
            var playback = (ChroMapper_CameraMovement.CameraPlus.CameraMovement)Field(preview, "movement");
            playback.movementNextStartTime = 1e20f;
            bool stalledTimeline = false;
            try { playback.CameraUpdate(1e20f, null, cam, Vector3.up, false); }
            catch (InvalidOperationException) { stalledTimeline = true; }
            check(stalledTimeline, "preview seek failed to reject non-advancing float timeline");
            restart.Button.onClick.Invoke();
            cam.backgroundColor = Color.magenta; cam.Render();
            var saved = RenderTexture.active; RenderTexture.active = cam.targetTexture;
            var pixel = new Texture2D(1, 1, TextureFormat.RGB24, false); pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); pixel.Apply();
            check(pixel.GetPixel(0, 0).r > .8f && pixel.GetPixel(0, 0).b > .8f, "mini camera did not render into its texture");
            UnityEngine.Object.DestroyImmediate(pixel); RenderTexture.active = saved;
            var display = (Material)Field(preview, "displayMaterial");
            check(display != null && ((RawImage)Field(preview, "image")).material == display, "preview display material not assigned");
            PreviewRenderingChecks.Run(check, display);
            PreviewContinuity(check, preview, session.GetType().GetProperty("Result", Flags).GetValue(session));
            MiniPreviewResourceChecks.Run(check, preview);
            display = (Material)Field(preview, "displayMaterial");
            ((UITextInput)Field(editor, "command")).InputField.text = "invalid pending input";
            check(Field(preview, "camera") == null && ((UIButton)Field(editor, "status")).Text.text == "Checking...", "editing left an obsolete green preview running");
            check(display == null && Field(preview, "displayMaterial") == null, "editing leaked the old display material");
            check(!restart.Button.interactable, "Restart enabled while checking");
            Call(editor, "Close"); check(Field(preview, "camera") == null && Field(preview, "texture") == null, "Close leaked preview resources");
        }
        QuickCommandChecks.Run(check, menu, canvas);
        CompactBookmarkUiChecks.Run(check, menu, editor, canvas);
        EasingChecks.Run(check, editor);
        EasingBoundaryChecks.Run(check, Field(editor, "easingPicker"));
        PreviewRangeUiChecks.Run(check, menu, editor, canvas);
        menu.bookmarkMenuInputText.InputField.text = "original draft";
        Call(editor, "Open", new object[] { null });
        var field = (UITextInput)Field(editor, "command"); field.InputField.text = "side3";
        Call(editor, "Close"); check(menu.bookmarkMenuInputText.InputField.text == "original draft" && updates == 0, "draft Cancel applied changes");
        Call(editor, "Open", new object[] { null }); field.InputField.text = "side3"; Call(editor, "Apply");
        check(menu.bookmarkMenuInputText.InputField.text == "side3" && updates == 0 && containers.Count == 2, "Use Draft created bookmark");
        string original = containers[0].Data.Name;
        Call(editor, "Open", containers[0]); field.InputField.text = "center4"; Call(editor, "Close");
        check(containers[0].Data.Name == original && updates == 0, "Change Cancel applied edit");
        Call(editor, "Open", containers[0]); field.InputField.text = "center4"; menu.currentBookmarkNo = 2; Call(editor, "Apply");
        check(containers[0].Data.Name == "center4" && containers[1].Data.Name == "stop" && updates == 1, "Change edited a different target");
        Call(editor, "Open", containers[0]); field.InputField.text = "side5"; containers[0].Data.Name = "external"; Call(editor, "Apply");
        check(containers[0].Data.Name == "external" && !((UIButton)Field(editor, "apply")).Button.interactable && updates == 1, "external edit overwritten");
        Call(editor, "Close"); containers[0].Data.Name = original;
        Call(editor, "Open", containers[0]); UnityEngine.Object.DestroyImmediate(containers[0].gameObject); Call(editor, "OnInputChanged");
        check(!((UIButton)Field(editor, "apply")).Button.interactable, "destroyed target treated as new draft"); Call(editor, "Close");
        check(!root.activeSelf, "editor did not close");
        Application.logMessageReceived -= onLog;
        check(loggedErrors == 0, "UI logged errors: " + loggedErrors);
        // Prevent scene teardown from invoking the real plugin's uninitialized runtime cleanup.
        ChroMapper_CameraMovement.Plugin.movement = null; UI._bookmarkMenuUI = null;
    }

    static void PreviewContinuity(Action<bool, string> check, object preview, object result)
    {
        string json = (string)Field(result, "Json");
        double start = (double)Field(result, "Start"), end = (double)Field(result, "End");
        float clock = Time.realtimeSinceStartup - .73f;
        Set(preview, "clock", clock);
        float initialFov = (float)Field(preview, "initialFov");
        Call(preview, "PauseForRefresh"); Call(preview, "PauseForRefresh");
        check(Field(preview, "camera") == null && Field(preview, "texture") == null && Field(preview, "displayMaterial") == null,
            "PauseForRefresh retained old camera resources");
        check((float)Field(preview, "clock") == clock, "PauseForRefresh reset the loop phase");
        Call(preview, "Load", json, start, end);
        check((float)Field(preview, "clock") == clock && (float)Field(preview, "initialFov") == initialFov,
            "same-interval refresh reset phase or initial FOV");
        check(Field(preview, "camera") != null, "same-interval refresh failed to replace camera resources");
        Call(preview, "Load", json, start, end);
        check((float)Field(preview, "clock") == clock, "direct same-interval reload reset phase");
        Call(preview, "PauseForRefresh");
        Call(preview, "Load", json, start, end + .0000000001);
        check((float)Field(preview, "clock") != clock, "changed double interval reused previous phase");
        Set(preview, "clock", clock);
        Call(preview, "Dispose"); Call(preview, "Load", json, start, end);
        check((float)Field(preview, "clock") != clock, "Dispose followed by reopening reused previous phase");
    }
}
