using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.UserInterface;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

static class CompactBookmarkUiChecks
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static object Field(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Flags).Invoke(obj, args);
    static GameObject Root(object obj) => (GameObject)obj.GetType().GetProperty("Root", Flags).GetValue(obj);
    static Rect Bounds(RectTransform parent, Transform child)
    {
        var points = new Vector3[4]; ((RectTransform)child).GetWorldCorners(points);
        var a = parent.InverseTransformPoint(points[0]); var b = parent.InverseTransformPoint(points[2]);
        return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
    }
    static void Row(Action<bool, string> check, GameObject panel, params string[] names)
    {
        var parent = (RectTransform)panel.transform;
        var rects = names.Select(name => Bounds(parent, panel.transform.Find(name))).ToArray();
        for (int i = 0; i < rects.Length; i++)
        {
            var r = rects[i];
            check(r.xMin >= parent.rect.xMin && r.xMax <= parent.rect.xMax && r.yMin >= parent.rect.yMin && r.yMax <= parent.rect.yMax,
                names[i] + " fits in " + panel.name);
            if (i != 0) check(rects[i - 1].xMax + 1 <= r.xMin, names[i] + " does not overlap previous control");
        }
    }
    internal static void Layout(Action<bool, string> check, BookmarkMenuUI menu)
    {
        var root = menu._cameraMovementBookmarkMenu;
        check(((RectTransform)root.transform).rect.width == 750 && ((RectTransform)menu.bookmarkMenuInputText.transform).rect.width >= 496,
            "toolbar restores original width and expands the command input");
        check(menu.currentBookmarkLabelText.rectTransform.rect.width >= 448, "current bookmark gets the recovered space");
        check(root.transform.Find("Set") == null, "registration checkbox removed");
        check(root.transform.Find("Stop command") == null, "standalone stop button removed");
        Row(check, root, "Insert quick command", "Quick commands", "Check", "Transition", "Spline");
        Row(check, root, "Copy to Edit", "Clear", menu.bookmarkMenuInputText.name, "New", "Change", "Delete", "Move");
        check(root.transform.Find("Move").GetComponent<RectTransform>().anchoredPosition.y == -38, "Move is in the lower row after Del");
        var current = Bounds((RectTransform)root.transform, menu.currentBookmarkLabelText.transform);
        var number = Bounds((RectTransform)root.transform, menu.bookmarkMenuInputLabel.transform);
        var dropdown = Bounds((RectTransform)root.transform, root.transform.Find("Quick commands"));
        var apply = Bounds((RectTransform)root.transform, root.transform.Find("Insert quick command"));
        check(number.xMax <= current.xMin && current.xMax <= apply.xMin, "bookmark labels do not overlap commands or each other");
        check(dropdown.width == 64, "closed command list is compact");
    }
    internal static void SettingsLayout(Action<bool, string> check, SettingMenuUI settings)
    {
        var root = settings._cameraMovementSettingMenu;
        Row(check, root, "ScriptMapper Settings", "CameraMovement Keybinds", "Mapping Disable Settings", "Quick Commands");
        var rect = (RectTransform)root.transform;
        var added = Bounds(rect, root.transform.Find("ScriptMapper Settings"));
        var save = Bounds(rect, root.transform.Find("Setting Save"));
        check(added.yMax < save.yMin, "settings footer does not overlap existing save row");
        Capture(root, root.transform.parent.gameObject, "more-settings.png", 1000, 640, 1.6f);
    }
    internal static void Run(Action<bool, string> check, BookmarkMenuUI menu, object editor, GameObject canvas)
    {
        var input = menu.bookmarkMenuInputText.InputField;
        string savedText = input.text, clipboard = GUIUtility.systemCopyBuffer;
        try
        {
            InitialSelection(check, menu, editor);
            DropdownCaption(check, menu, canvas);
            menu.CurrentBookmarkUpdate("q_-0.55_1.29_2.21_357.3_166.4_33_30,q_1.27_-0.06_2.65_335.2_202.3_340_25,Drift", 1, 0);
            input.text = menu.currentBookmarkLabelText.text;
            Capture(menu._cameraMovementBookmarkMenu, canvas, "bookmark-toolbar.png", 1200, 150, 1.5f);
            input.text = "center3,side4";
            var toolbar = menu._cameraMovementBookmarkMenu.transform;
            Root(editor).transform.SetAsLastSibling();
            var order = canvas.transform.Cast<Transform>().ToArray();
            Call(menu, "ToggleTransition");
            var picker = Field(menu, "easingPicker");
            check(Root(picker).activeSelf, "toolbar Ease opens the easing picker");
            check(toolbar.GetSiblingIndex() == canvas.transform.childCount - 1, "open Ease is visible in front of sibling panels");
            Call(picker, "SelectChoice", "ISine");
            check(input.text == "center3,side4,ISine", "toolbar easing inserts into the command input");
            Call(picker, "SelectChoice", "OSine");
            check(input.text == "center3,side4,OSine", "toolbar easing replaces the previous transition");
            input.text = "spline;existing";
            Call(picker, "SelectChoice", "ISine");
            check(input.text == "spline;existing", "special syntax is not rewritten by easing selection");
            input.text = "center3,side4,ISine";
            Capture(menu._cameraMovementBookmarkMenu, canvas, "bookmark-easing.png", 1000, 710, 1.25f, true);
            Call(picker, "Hide");
            check(canvas.transform.Cast<Transform>().SequenceEqual(order), "closing Ease restores the original panel order");
            toolbar.SetAsFirstSibling();
            Call(picker, "Hide");
            check(toolbar.GetSiblingIndex() == 0, "repeated Ease cleanup does not reorder a closed toolbar");
            Call(menu, "ToggleTransition"); Call(menu, "ToggleTransition");
            check(!Root(picker).activeSelf && toolbar.GetSiblingIndex() == 0, "reopening Ease restores its new original order on toggle close");
            toolbar.SetSiblingIndex(Array.IndexOf(order, toolbar));
            Call(editor, "Open", new object[] { null });
            var command = ((UITextInput)Field(editor, "command")).InputField;
            var paste = (UIButton)Field(editor, "paste");
            command.text = "old text";
            GUIUtility.systemCopyBuffer = "side3,stop,ISine";
            paste.Button.onClick.Invoke();
            check(command.text == "side3,stop,ISine" && input.text == "center3,side4,ISine", "clipboard replaces draft only");
            check(!((UIButton)Field(editor, "restart")).Button.interactable && ((UIButton)Field(editor, "status")).Text.text == "Checking...",
                "clipboard replacement invalidates preview validation");
            GUIUtility.systemCopyBuffer = ""; paste.Button.onClick.Invoke();
            check(command.text == "", "empty clipboard clears the draft");
            Call(editor, "Conflict", "fixture conflict");
            GUIUtility.systemCopyBuffer = "blocked"; paste.Button.onClick.Invoke();
            check(!paste.Button.interactable && command.text == "", "conflicted draft cannot be replaced");
            Call(editor, "Close");
            Row(check, Root(editor), "Transition", "Status lamp", "Command status", "Restart preview", "Replace from clipboard");
            Console.WriteLine("PASS compact layout, toolbar easing and clipboard replacement");
        }
        finally { Call(editor, "Close"); GUIUtility.systemCopyBuffer = clipboard; input.text = savedText; }
    }

    static void InitialSelection(Action<bool, string> check, BookmarkMenuUI menu, object editor)
    {
        var previousEvents = EventSystem.current;
        GameObject eventObject = previousEvents == null ? new GameObject("Command selection EventSystem", typeof(EventSystem)) : null;
        var events = previousEvents != null ? previousEvents : eventObject.GetComponent<EventSystem>();
        // EventSystem has no ExecuteAlways; register it explicitly for this edit-mode check.
        if (eventObject != null && EventSystem.current != events) Call(events, "OnEnable");
        EventSystem.current = events;
        var selectedBefore = events.currentSelectedGameObject;
        var input = menu.bookmarkMenuInputText.InputField;
        var field = ((UITextInput)Field(editor, "command")).InputField;
        string original = input.text, clipboard = GUIUtility.systemCopyBuffer;
        int number = menu.currentBookmarkNo;
        var bookmark = menu.movementController._bookmarkController.GetBookmark(1);
        string bookmarkName = bookmark.Data.Name;
        void Click(string name) => menu._cameraMovementBookmarkMenu.transform.Find(name).GetComponent<UIButton>().Button.onClick.Invoke();
        void Activate()
        {
            // Exercise TMP's deferred activation in the native edit-mode harness.
            Call(field, "LateUpdate"); field.ForceLabelUpdate(); field.textComponent.ForceMeshUpdate();
            Call(editor, "Tick");
        }
        bool SelectedAll() => field.selectionStringAnchorPosition == field.text.Length && field.selectionStringFocusPosition == 0;
        bool Locked() => (bool)typeof(UI).GetProperty("TextInputLocked", Flags | BindingFlags.Static).GetValue(null);
        try
        {
            const string draft = "center2,\nstop,日本語😀";
            input.SetTextWithoutNotify(draft);
            Click("Check"); Activate();
            check(field.isFocused && events.currentSelectedGameObject == field.gameObject && SelectedAll() && field.text == draft,
                "Check focuses and selects the complete multiline Unicode draft");
            check(Locked(), "initial draft focus blocks mapping shortcuts");
            field.ProcessEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.C, modifiers = EventModifiers.Control });
            check(GUIUtility.systemCopyBuffer == draft, "copy after opening includes the full draft");
            GUIUtility.systemCopyBuffer = "center3,side4";
            field.ProcessEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.V, modifiers = EventModifiers.Control });
            check(field.text == "center3,side4" && input.text == draft, "paste replaces only the initially selected preview draft");
            field.stringPosition = 3;
            Call(editor, "OnInputChanged"); Call(editor, "Tick"); Activate();
            check(field.selectionStringAnchorPosition == 3 && field.selectionStringFocusPosition == 3,
                "preview invalidation and update do not reselect the edited draft");
            events.SetSelectedGameObject(null); field.Select(); field.ActivateInputField(); Activate();
            check(field.isFocused && !SelectedAll(), "refocusing an open draft does not select everything again");
            Call(editor, "Close");
            check(!field.isFocused && events.currentSelectedGameObject == null && !Locked(),
                "closing preview releases text focus and input lock");

            menu.currentBookmarkNo = 1;
            Click("Change"); Activate();
            check(field.isFocused && SelectedAll() && field.text == bookmarkName, "Change selects the complete target command");
            field.ProcessEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.S, character = 's' });
            check(field.text == "s" && bookmark.Data.Name == bookmarkName, "typing replaces selection without applying bookmark changes");
            Call(editor, "Close");
            menu.currentBookmarkNo = 1; Click("Change"); Activate();
            check(field.text == bookmarkName && SelectedAll(), "reopening Change restores and selects the original target");
            Call(editor, "Close");

            input.SetTextWithoutNotify(""); Click("Check"); Activate();
            check(field.isFocused && field.text == "" && SelectedAll(), "empty Check draft receives a caret without errors");
            Call(editor, "Close");
            Click("Check"); Call(editor, "Close");
            check(!field.isFocused && events.currentSelectedGameObject == null && !Locked(),
                "closing before deferred activation cannot refocus the hidden input");
            Console.WriteLine("PASS initial command selection, replacement, refocus and close");
        }
        finally
        {
            Call(editor, "Close"); input.SetTextWithoutNotify(original); menu.currentBookmarkNo = number;
            GUIUtility.systemCopyBuffer = clipboard;
            events.SetSelectedGameObject(selectedBefore);
            if (eventObject != null) { Call(events, "OnDisable"); Object.DestroyImmediate(eventObject); }
            if (previousEvents != null) EventSystem.current = previousEvents;
        }
    }

    static bool FullyVisible(TMP_Text text)
    {
        text.ForceMeshUpdate(true, true);
        return !text.isTextTruncated && text.textInfo.characterCount == text.text.Length &&
            text.textInfo.characterInfo.Take(text.textInfo.characterCount).All(c => c.isVisible);
    }

    static void DropdownCaption(Action<bool, string> check, BookmarkMenuUI menu, GameObject canvas)
    {
        var probe = UI.AddDropdown(canvas.transform, new System.Collections.Generic.List<string> { "center" }, 0, _ => { });
        try
        {
            UI.MoveTransform(probe.transform, 64, 20, 0, 1, 0, 0);
            probe.Dropdown.captionText.fontSize = 11;
            probe.Dropdown.captionText.enableWordWrapping = false;
            probe.Dropdown.captionText.overflowMode = TextOverflowModes.Ellipsis;
            check(probe.Dropdown.captionText.rectTransform.rect.height == 7 && !FullyVisible(probe.Dropdown.captionText),
                "host caption padding reproduces invisible or clipped selected text");
        }
        finally { Object.DestroyImmediate(probe.gameObject); }
        var dropdown = ((UIDropdown)Field(menu, "quickCommandDropdown")).Dropdown;
        int original = dropdown.value;
        try
        {
            foreach (string value in new[] { "stop", "center", "top", "side", "diagf", "diagb" })
            {
                int index = dropdown.options.FindIndex(o => o.text == value);
                check(index >= 0, "default quick command available: " + value);
                dropdown.SetValueWithoutNotify(index); dropdown.RefreshShownValue();
                check(dropdown.captionText.text == value && FullyVisible(dropdown.captionText), "selected caption is fully visible: " + value);
            }
            var caption = Bounds((RectTransform)dropdown.transform, dropdown.captionText.transform);
            var arrow = Bounds((RectTransform)dropdown.transform, dropdown.transform.Find("Arrow"));
            check(caption.xMax < arrow.xMin && caption.height == 20, "caption has full height and avoids arrow");
            check(dropdown.template.rect.width >= 180, "expanded list retains readable width");
            dropdown.SetValueWithoutNotify(1); dropdown.RefreshShownValue();
            // This native check runs in edit mode, without the usual Start/frame loop.
            Call(dropdown, "Start");
            dropdown.Show();
            var expanded = dropdown.transform.Find("Dropdown List");
            try
            {
                check(expanded != null && ((RectTransform)expanded).rect.width >= 180, "actual expanded dropdown uses wider template");
                Call(dropdown, "SetAlpha", 1f);
                Capture(menu._cameraMovementBookmarkMenu, canvas, "bookmark-dropdown.png", 1200, 550, 1.5f);
            }
            finally
            {
                // Use edit-mode teardown rather than TMP's delayed coroutine destruction.
                ((System.Collections.IList)Field(dropdown, "m_Items")).Clear();
                if (expanded != null) Object.DestroyImmediate(expanded.gameObject);
                var blocker = (GameObject)Field(dropdown, "m_Blocker");
                if (blocker != null) Object.DestroyImmediate(blocker);
                dropdown.GetType().GetField("m_Dropdown", Flags).SetValue(dropdown, null);
                dropdown.GetType().GetField("m_Blocker", Flags).SetValue(dropdown, null);
            }
        }
        finally { dropdown.SetValueWithoutNotify(original); dropdown.RefreshShownValue(); }
    }

    internal static void Capture(GameObject root, GameObject canvasObject, string name, int width, int height, float scale, bool easing = false)
    {
        string output = PreviewRangeUiChecks.OutputDirectory;
        if (string.IsNullOrEmpty(output) || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var rect = (RectTransform)root.transform;
        var anchors = rect.anchorMin; var max = rect.anchorMax; var pivot = rect.pivot;
        var position = rect.anchoredPosition; var priorScale = rect.localScale; bool active = root.activeSelf;
        var canvas = canvasObject.GetComponent<Canvas>();
        var priorMode = canvas.renderMode; var priorCamera = canvas.worldCamera;
        var cameraObject = new GameObject("Compact UI capture camera"); var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .08f, .08f); camera.orthographic = true;
        var texture = new RenderTexture(width, height, 24); var oldTexture = RenderTexture.active;
        Texture2D image = null;
        var siblings = canvasObject.transform.Cast<Transform>().Where(t => t != root.transform && t.gameObject.activeSelf).Select(t => t.gameObject).ToArray();
        try
        {
            foreach (var sibling in siblings) sibling.SetActive(false);
            root.SetActive(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            camera.targetTexture = texture;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(0, easing ? -height / 2 + 55 : 0); rect.localScale = Vector3.one * scale;
            Canvas.ForceUpdateCanvases();
            if (easing)
            {
                var picker = Field(UI._bookmarkMenuUI, "easingPicker");
                var before = rect.anchoredPosition; var beforeScale = rect.localScale;
                Call(picker, "TickPlacement");
                var bounds = Bounds((RectTransform)canvasObject.transform, Root(picker).transform);
                var area = ((RectTransform)canvasObject.transform).rect;
                if (bounds.xMin < area.xMin || bounds.xMax > area.xMax || bounds.yMin < area.yMin || bounds.yMax > area.yMax ||
                    before != rect.anchoredPosition || beforeScale != rect.localScale)
                    throw new Exception("Toolbar easing must fit on screen without changing toolbar position or scale");
            }
            foreach (var text in root.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();
            foreach (var mask in root.GetComponentsInChildren<UnityEngine.UI.RectMask2D>()) mask.PerformClipping();
            if (name == "bookmark-dropdown.png")
            {
                var popup = root.GetComponentsInChildren<Canvas>().First(c => c.name == "Dropdown List");
                var captions = popup.GetComponentsInChildren<TMP_Text>();
                if (captions.Length != 6 || captions.Any(text => text.canvasRenderer.cull || !FullyVisible(text)))
                    throw new Exception("Expanded default command captions must all render visibly");
                Console.WriteLine("PASS expanded dropdown captions are visible with host item sizing");
            }
            camera.Render(); RenderTexture.active = texture;
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
            Directory.CreateDirectory(output); File.WriteAllBytes(Path.Combine(output, name), image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = oldTexture; camera.targetTexture = null;
            if (image != null) Object.DestroyImmediate(image);
            Object.DestroyImmediate(texture); Object.DestroyImmediate(cameraObject);
            canvas.renderMode = priorMode; canvas.worldCamera = priorCamera;
            rect.anchorMin = anchors; rect.anchorMax = max; rect.pivot = pivot; rect.anchoredPosition = position; rect.localScale = priorScale;
            root.SetActive(active);
            foreach (var sibling in siblings) sibling.SetActive(true);
        }
    }
}
