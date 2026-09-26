using System;
using System.IO;
using System.Globalization;
using Beatmap.Base;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.Util;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChroMapper_CameraMovement.UserInterface
{
    internal sealed class BookmarkCommandEditor
    {
        private readonly BookmarkMenuUI owner;
        internal GameObject Root { get; }
        internal BookmarkContainer EditTarget => active && !conflict ? target : null;
        private readonly UITextInput command;
        private readonly TextMeshProUGUI title, engine, interval, overlay, diagnosticText;
        private readonly UIButton status, apply, transitionButton, restart;
        private readonly UITextInput beforeInput, afterInput;
        private readonly UIButton beforeMinus, beforePlus, afterMinus, afterPlus;
        private int beforeCount, afterCount;
        private bool updatingRangeControls;
        private readonly EasingPicker easingPicker;
        private readonly Image lamp;
        private readonly GameObject details;
        private readonly ScrollRect detailScroll;
        private readonly CommandMiniPreview preview;
        private CommandCheckSession session;
        private ScriptMapperFileWatcher watcher;
        private BaseDifficulty map;
        private BookmarkContainer target;
        private float beat;
        private string originalCommand;
        private bool active, conflict;

        internal BookmarkCommandEditor(BookmarkMenuUI owner, CanvasGroup canvas)
        {
            this.owner = owner;
            Root = UI.SetMenu(new GameObject("Bookmark Command Check"), canvas, () => { }, 360, 432, 18, -85, 0, 1, 0, 1);
            title = Label("Title", "", 12, 0, -18, 328, 24);
            engine = Label("Engine", "C# Check · Current scene / camera motion only", 10, 0, -39, 328, 18);
            command = UI.AddTextInput(Root.transform, "Command draft", "", TextAlignmentOptions.TopLeft, 12, _ => Invalidate());
            UI.MoveTransform(command.transform, 328, 48, 0.5f, 1, 0, -74);
            command.InputField.lineType = TMP_InputField.LineType.MultiLineNewline;
            command.InputField.textComponent.richText = false;
            command.InputField.textComponent.enableWordWrapping = true;
            transitionButton = UI.AddButton(Root.transform, "Transition", "Transition: Linear", 11, () => easingPicker.Toggle());
            UI.MoveTransform(transitionButton.transform, 148, 25, 0.5f, 1, -90, -114);
            transitionButton.Text.overflowMode = TextOverflowModes.Ellipsis;
            RemoveTooltips(transitionButton.gameObject);
            status = UI.AddButton(Root.transform, "Command status", "Checking...", 12, () => ShowDetails(!details.activeSelf));
            UI.MoveTransform(status.transform, 78, 25, 0.5f, 1, 51, -114);
            status.Text.richText = false;
            status.Text.overflowMode = TextOverflowModes.Ellipsis;
            RemoveTooltips(status.gameObject);
            var lampObject = new GameObject("Status lamp", typeof(RectTransform), typeof(Image));
            lampObject.transform.SetParent(Root.transform, false);
            UI.MoveTransform(lampObject.transform, 18, 18, 0.5f, 1, -1, -114);
            lamp = lampObject.GetComponent<Image>();
            lamp.sprite = PersistentUI.Instance.Sprites.Background; lamp.type = Image.Type.Sliced;
            var lampTip = lampObject.AddComponent<Tooltip>();
            // Keep hover diagnostics on the lamp; the status button opens full details on click.
            lampTooltip = lampTip;
            restart = UI.AddButton(Root.transform, "Restart preview", "Restart", 12, RestartPreview);
            UI.MoveTransform(restart.transform, 68, 25, 0.5f, 1, 130, -114);
            restart.Button.interactable = false;
            RemoveTooltips(restart.gameObject);
            var imageObject = new GameObject("Mini preview", typeof(RectTransform), typeof(RawImage));
            imageObject.transform.SetParent(Root.transform, false);
            UI.MoveTransform(imageObject.transform, 328, 184.5f, 0.5f, 1, 0, -221.25f);
            var image = imageObject.GetComponent<RawImage>(); image.raycastTarget = false;
            preview = new CommandMiniPreview(image);
            overlay = Label("Preview status", "Checking...", 13, 0, -221, 312, 90);
            overlay.richText = false;
            Label("Before label", "Before", 11, -140, -340, 48, 24);
            beforeInput = CountInput("Before", -59, value => CommitCount(true, value));
            beforeMinus = CountButton("Before minus", "-", -99, () => ChangeCount(true, beforeCount - 1));
            beforePlus = CountButton("Before plus", "+", -19, () => ChangeCount(true, beforeCount + 1));
            Label("After label", "After", 11, 28, -340, 48, 24);
            afterInput = CountInput("After", 109, value => CommitCount(false, value));
            afterMinus = CountButton("After minus", "-", 69, () => ChangeCount(false, afterCount - 1));
            afterPlus = CountButton("After plus", "+", 149, () => ChangeCount(false, afterCount + 1));
            UI.SetTextInputFocusMove(beforeInput, afterInput);
            UI.SetTextInputFocusMove(afterInput, beforeInput);
            Label("Range help", "0 = selected only", 10, 0, -362, 328, 16);
            interval = Label("Interval", "", 10, 0, -382, 328, 18);
            interval.richText = false; interval.enableWordWrapping = false;
            interval.enableAutoSizing = true; interval.fontSizeMin = 8; interval.fontSizeMax = 10;
            RefreshRangeControls(null);
            apply = UI.AddButton(Root.transform, "Apply draft", "Apply", Apply);
            UI.MoveTransform(apply.transform, 112, 26, 0.5f, 1, -62, -411);
            var cancel = UI.AddButton(Root.transform, "Cancel", "Cancel", Close);
            UI.MoveTransform(cancel.transform, 100, 26, 0.5f, 1, 62, -411);

            details = new GameObject("Command details", typeof(RectTransform)); details.transform.SetParent(Root.transform, false);
            UI.MoveTransform(details.transform, 328, 194, 0.5f, 1, 0, -226);
            UI.AttachImage(details, new Color(0.12f, 0.12f, 0.12f, 1));
            var viewport = new GameObject("Details viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewport.transform.SetParent(details.transform, false);
            UI.MoveTransform(viewport.transform, 310, 153, 0.5f, 1, 0, -7, 0.5f, 1);
            viewport.GetComponent<Image>().color = new Color(0.12f, 0.12f, 0.12f, 1);
            var text = UI.AddLabel(viewport.transform, "Diagnostic text", "", TextAlignmentOptions.TopLeft, 12);
            diagnosticText = text.Item2; diagnosticText.richText = false; diagnosticText.enableWordWrapping = true;
            UI.MoveTransform(text.Item1, 294, 145, 0, 1, 5, -5, 0, 1);
            text.Item1.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            detailScroll = viewport.AddComponent<ScrollRect>(); detailScroll.viewport = (RectTransform)viewport.transform;
            detailScroll.content = text.Item1; detailScroll.horizontal = false; detailScroll.vertical = true;
            detailScroll.movementType = ScrollRect.MovementType.Clamped; detailScroll.scrollSensitivity = 25;
            var copy = UI.AddButton(details.transform, "Copy details", "Copy Details", () => GUIUtility.systemCopyBuffer = diagnosticText.text);
            UI.MoveTransform(copy.transform, 120, 24, 0.5f, 1, -67, -178);
            var dismiss = UI.AddButton(details.transform, "Close details", "Close", () => ShowDetails(false));
            UI.MoveTransform(dismiss.transform, 90, 24, 0.5f, 1, 65, -178);
            easingPicker = new EasingPicker((RectTransform)Root.transform, SelectTransition);
            details.SetActive(false); Root.SetActive(false);
        }
        private readonly Tooltip lampTooltip;
        private static void RemoveTooltips(GameObject button)
        {
            foreach (var tip in button.GetComponentsInChildren<Tooltip>(true)) {
                tip.enabled = false;
                if (Application.isPlaying) UnityEngine.Object.Destroy(tip);
                else UnityEngine.Object.DestroyImmediate(tip);
            }
        }
        private TextMeshProUGUI Label(string name, string value, int size, float x, float y, float w, float h)
        {
            var pair = UI.AddLabel(Root.transform, name, value, TextAlignmentOptions.Center, size);
            UI.MoveTransform(pair.Item1, w, h, 0.5f, 1, x, y);
            pair.Item2.raycastTarget = false; return pair.Item2;
        }
        private UITextInput CountInput(string name, float x, Action<string> commit)
        {
            var input = UI.AddTextInput(Root.transform, name + " count", "0", TextAlignmentOptions.Center, 12, _ => { });
            UI.MoveTransform(input.transform, 48, 24, 0.5f, 1, x, -340);
            input.InputField.contentType = TMP_InputField.ContentType.IntegerNumber;
            input.InputField.lineType = TMP_InputField.LineType.SingleLine;
            input.InputField.characterLimit = 10;
            input.InputField.onFocusSelectAll = true;
            input.InputField.textComponent.richText = false;
            input.InputField.onEndEdit.AddListener(value => commit(value));
            RemoveTooltips(input.gameObject);
            return input;
        }
        private UIButton CountButton(string name, string caption, float x, Action click)
        {
            var button = UI.AddButton(Root.transform, name, caption, 12, () => click());
            UI.MoveTransform(button.transform, 22, 24, 0.5f, 1, x, -340);
            RemoveTooltips(button.gameObject);
            return button;
        }
        private void CommitCount(bool before, string text)
        {
            if (updatingRangeControls) return;
            // Ten digits can exceed Int32; still clamp the value to the available bookmarks.
            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                ChangeCount(before, value);
            else RefreshRangeControls(session?.Result);
        }
        private void ChangeCount(bool before, long value)
        {
            if (updatingRangeControls || !active || conflict) return;
            var result = session?.Result;
            if (result?.Valid != true || result.Draft == null) { RefreshRangeControls(result); return; }
            int max = before ? result.Draft.TargetIndex : result.Draft.Bookmarks.Length - result.Draft.TargetIndex - 1;
            int count = (int)Math.Max(0, Math.Min(value, max));
            bool changed = count != (before ? beforeCount : afterCount);
            if (before) beforeCount = count; else afterCount = count;
            RefreshRangeControls(result);
            if (changed) RefreshPreview(result, true);
        }
        private void RefreshRangeControls(CommandCheckResult result)
        {
            if (updatingRangeControls) return;
            updatingRangeControls = true;
            try {
                var range = result?.Range(beforeCount, afterCount);
                if (range != null) { beforeCount = range.Before; afterCount = range.After; }
                beforeInput.InputField.SetTextWithoutNotify(beforeCount.ToString(CultureInfo.InvariantCulture));
                afterInput.InputField.SetTextWithoutNotify(afterCount.ToString(CultureInfo.InvariantCulture));
                bool ready = active && !conflict && result?.Valid == true;
                int beforeMax = result?.Draft?.TargetIndex ?? 0;
                int afterMax = result?.Draft == null ? 0 : result.Draft.Bookmarks.Length - result.Draft.TargetIndex - 1;
                beforeInput.InputField.interactable = ready && beforeMax > 0;
                afterInput.InputField.interactable = ready && afterMax > 0;
                beforeMinus.Button.interactable = ready && beforeCount > 0;
                beforePlus.Button.interactable = ready && beforeCount < beforeMax;
                afterMinus.Button.interactable = ready && afterCount > 0;
                afterPlus.Button.interactable = ready && afterCount < afterMax;
            } finally { updatingRangeControls = false; }
        }
        internal void Open(BookmarkContainer bookmark)
        {
            Close();
            beforeCount = afterCount = 0;
            RefreshRangeControls(null);
            UI.ClearCurrentInputSelection();
            originalTargetWasDraft = bookmark == null;
            target = bookmark; map = BeatSaberSongContainer.Instance.Map;
            beat = target != null ? target.Data.JsonTime : CameraMovementController.atsc.CurrentJsonTime;
            originalCommand = target != null ? target.Data.Name : owner.bookmarkMenuInputText.InputField.text;
            command.InputField.SetTextWithoutNotify(originalCommand);
            conflict = false; active = true; Root.SetActive(true); Root.transform.SetAsLastSibling();
            var number = target != null ? owner.movementController._bookmarkController.bookmarkContainers.IndexOf(target) + 1 : 0;
            title.text = target != null ? $"Change Bookmark #{number} · BEAT {beat:0.####}" : $"New Bookmark · Draft · BEAT {beat:0.####}";
            apply.SetText(target != null ? "Apply" : "Use Draft");
            try {
                session = new CommandCheckSession(Capture);
                session.Changed += RefreshResult;
                watcher = new ScriptMapperFileWatcher(Path.GetDirectoryName(CameraMovementController.MapGet()));
                ScriptMapperController.Instance.InputChanged += OnInputChanged;
                Invalidate();
            } catch (Exception e) { ScriptMapperDiagnosticTrace.Error("editor open failed", e); Conflict(e.ToString()); }
            owner.movementController._bookmarkController.BookMarkUpdate();
            UI.KeyDisableCheck();
        }
        private CommandDraft Capture()
        {
            if (!TargetUnchanged()) throw new InvalidOperationException("The bookmark changed outside this editor. Reopen Change.");
            var index = target != null ? map.Bookmarks.IndexOf(target.Data) : -1;
            return CommandDraft.Capture(index, beat, command.InputField.text);
        }
        private bool TargetUnchanged() => BeatSaberSongContainer.Instance != null && ReferenceEquals(map, BeatSaberSongContainer.Instance.Map) &&
            (target == null ? originalTargetWasDraft : map.Bookmarks.Contains(target.Data) && target.Data.JsonTime == beat && target.Data.Name == originalCommand);
        // Unity destroys a deleted container; retain the original mode independently of its null equality.
        private bool originalTargetWasDraft;
        private void OnInputChanged()
        {
            if (!active || conflict) return;
            if (!TargetUnchanged()) { Conflict("This bookmark was changed, moved or deleted. Reopen Change."); return; }
            Invalidate();
        }
        private void RefreshTransition()
        {
            var input = TransitionInput.Read(command.InputField.text);
            transitionButton.SetText("Transition: " + input.CurrentName);
            easingPicker.Refresh(input, active && !conflict);
        }
        private void SelectTransition(string code)
        {
            if (!active || conflict) return;
            if (TransitionInput.TryReplace(command.InputField.text, code, out var updated, out _))
                command.InputField.text = updated;
            RefreshTransition();
        }
        private void Invalidate()
        {
            if (!active || conflict) return;
            RefreshTransition();
            restart.Button.interactable = false;
            apply.Button.interactable = !string.IsNullOrWhiteSpace(command.InputField.text);
            session?.Invalidate(Time.frameCount);
        }
        private void Conflict(string message)
        {
            conflict = true; session?.Dispose(); session = null; preview.Dispose();
            RefreshRangeControls(null);
            easingPicker.Hide(); RefreshTransition();
            restart.Button.interactable = false;
            apply.Button.interactable = false;
            SetStatus("Reopen editor", Color.red, message);
            overlay.gameObject.SetActive(true); overlay.text = message;
        }
        internal void Tick()
        {
            if (!active) return;
            if (!Options.Instance.cameraMovementEnable || Root == null || !Root.activeInHierarchy ||
                owner._cameraMovementBookmarkMenu == null || !owner._cameraMovementBookmarkMenu.activeInHierarchy || BeatSaberSongContainer.Instance == null ||
                !ReferenceEquals(map, BeatSaberSongContainer.Instance.Map)) { Close(); return; }
            easingPicker.TickPlacement();
            engine.text = Options.Instance.scriptMapperCSharp ? "C# Check · Current scene / camera motion only" : "C# Check · Saving still uses Python";
            if (watcher != null && watcher.Consume(session?.ReadPaths)) Invalidate();
            session?.Tick(Time.frameCount);
            try { preview.Tick(owner.movementController.AvatarPositionGet()); }
            catch (Exception e) { ScriptMapperDiagnosticTrace.Error("preview failed", e); preview.Dispose(); SetStatus("Preview unavailable", Color.red, e.ToString()); overlay.gameObject.SetActive(true); overlay.text = "Preview unavailable"; }
        }
        private void RefreshResult()
        {
            details.SetActive(false); overlay.gameObject.SetActive(true);
            var result = session?.Result;
            RefreshRangeControls(result);
            if (result == null) { preview.PauseForRefresh(); SetStatus("Checking...", Color.gray, "Checking the latest draft in the complete map context."); overlay.text = "Checking..."; interval.text = ""; return; }
            RefreshPreview(result, false);
        }
        private void RefreshPreview(CommandCheckResult result, bool restartFromStart)
        {
            details.SetActive(false); overlay.gameObject.SetActive(true);
            SetStatus(result.Status, result.Valid ? new Color(0.3f, 1, 0.5f) : result.Warning ? new Color(1, 0.82f, 0.15f) : new Color(1, 0.35f, 0.35f), result.Details);
            var range = result.Range(beforeCount, afterCount);
            interval.text = "";
            if (range != null) {
                interval.text = $"BEAT {range.StartBeat:0.####} to " + (range.EndBeat.HasValue ? range.EndBeat.Value.ToString("0.####") : "End") +
                    (result.Valid ? $" · {Math.Max(0, range.End - range.Start):0.###} s · Loop" : "");
            }
            if (!result.Valid) { preview.Dispose(); overlay.text = result.Warning ? "Preview paused: Warning\nClick the status for details." : "Preview unavailable\nClick the status for details."; return; }
            if (range == null || !range.Playable) { preview.Dispose(); overlay.text = "No preview interval"; return; }
            try {
                preview.Load(result.Json, range.Start, range.End);
                if (restartFromStart) preview.Restart(owner.movementController.AvatarPositionGet());
                restart.Button.interactable = true; overlay.gameObject.SetActive(false);
            }
            catch (Exception e) { ScriptMapperDiagnosticTrace.Error("preview failed", e); preview.Dispose(); SetStatus("Error", Color.red, result.Details + "\n\n" + e.Message); overlay.text = "Preview unavailable"; }
        }
        private void RestartPreview()
        {
            if (!active || conflict || !restart.Button.interactable) return;
            try { preview.Restart(owner.movementController.AvatarPositionGet()); ShowDetails(false); }
            catch (Exception e) { ScriptMapperDiagnosticTrace.Error("preview failed", e); preview.Dispose(); SetStatus("Preview unavailable", Color.red, e.ToString()); overlay.gameObject.SetActive(true); overlay.text = "Preview unavailable"; }
        }
        private void SetStatus(string label, Color color, string detail)
        {
            restart.Button.interactable = false;
            status.SetText(label); lamp.color = color;
            diagnosticText.text = detail ?? "";
            string hint = detail ?? "";
            if (hint.Length > 700) hint = hint.Substring(0, 700) + "...";
            lampTooltip.TooltipOverride = hint + "\n\nClick the status for full details.";
        }
        private void ShowDetails(bool show) { if (show) ScriptMapperLogStyle.Apply(diagnosticText); details.SetActive(show); if (show) detailScroll.verticalNormalizedPosition = 1; }
        private void Apply()
        {
            if (!active || conflict || string.IsNullOrWhiteSpace(command.InputField.text)) return;
            if (!TargetUnchanged()) { Conflict("This bookmark changed outside this editor. Reopen Change."); return; }
            var text = command.InputField.text; var selected = target;
            Close();
            if (selected == null) owner.bookmarkMenuInputText.InputField.text = text;
            else {
                selected.Data.Name = text;
                owner.movementController._bookmarkController.bookmarkManager.BookmarksUpdated?.Invoke();
                selected.UpdateUIText();
            }
        }
        internal void Close()
        {
            bool wasActive = active; active = false; restart.Button.interactable = false;
            ScriptMapperController.Instance.InputChanged -= OnInputChanged;
            session?.Dispose(); session = null; watcher?.Dispose(); watcher = null; preview.Dispose();
            RefreshRangeControls(null);
            UI.ClearCurrentInputSelection(Root);
            easingPicker.Hide();
            if (Root != null) Root.SetActive(false);
            if (details != null) details.SetActive(false);
            target = null; map = null;
            if (wasActive && owner.currentBookmarkLabelText != null && owner.movementController != null && owner.movementController._bookmarkController?.bookmarkContainers != null)
                owner.movementController._bookmarkController.BookMarkUpdate();
        }
    }
}
