using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Beatmap.Base.Customs;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

// BookmarkNative: call BookmarkLineChecks.Run(Check) after constructing the controller,
// before its existing action/label checks. Uses only the fixture map's unchanged 0..8 beat
// conversion; all containers, labels, time/grid objects, and event observers are owned here.
// Label roots stay inactive in the hierarchy: assertions cover text/state/positions, not rendering.
internal static class BookmarkLineChecks
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    internal static void Run(Action<bool, string> check)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        var song = BeatSaberSongContainer.Instance;
        if (song == null || song.Map == null || song.Info == null)
            throw new InvalidOperationException("Bookmark line checks require the initialized BookmarkNative song/map.");
        var map = song.Map;
        var mapList = map.Bookmarks;
        var mapOrder = mapList.ToArray();
        var optionField = Field(typeof(Options), "instance");
        object oldOptions = optionField.GetValue(null);
        float oldScale = EditorScaleController.EditorScale;
        var oldScaleEvent = EditorScaleController.EditorScaleChangedEvent;
        var roots = new List<GameObject>();
        var cleanupErrors = new List<Exception>();
        Exception failure = null;
        int scaleNotifications = 0;
        Action<float> observer = value => scaleNotifications++;

        GameObject Root(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            roots.Add(go); go.SetActive(false); return go;
        }
        GameObject Child(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.SetActive(false); go.transform.SetParent(parent, false); return go;
        }
        void Assert(bool value, string description) => check(value, "Bookmark lines: " + description);

        try
        {
            var options = new Options { bookmarkLinesFontSize = 125 };
            optionField.SetValue(null, options);
            EditorScaleController.EditorScale = 2;
            EditorScaleController.EditorScaleChangedEvent = observer; // Never invoke borrowed scene subscribers.
            var root = Root("Bookmark lines owned objects");
            var manager = Child(root.transform, "Bookmark line manager").AddComponent<BookmarkManager>();
            var time = Child(root.transform, "Bookmark line time").AddComponent<AudioTimeSyncController>();
            time.MapInfo = song.Info; manager.Atsc = time;
            var timeField = Field(typeof(AudioTimeSyncController), "currentSongBpmTime");
            timeField.SetValue(time, 3f);
            var labelParent = (RectTransform)Child(root.transform, "Labels").transform;
            labelParent.gameObject.SetActive(true);
            var grid = Child(root.transform, "Front grid").transform;
            grid.localScale = new Vector3(1, 1, 8);
            var prefabObject = Child(root.transform, "Label prefab");
            var prefab = prefabObject.AddComponent<TextMeshProUGUI>();
            prefabObject.SetActive(true); // Cache starts as enabled; the real prefab also has activeSelf=true.
            var controllerObject = Root("Bookmark line controller");
            var lines = controllerObject.AddComponent<BookmarkLinesController>();
            lines.enabled = false; // Explicit lifecycle calls only; LateUpdate must not borrow the real menu.
            controllerObject.SetActive(true); // Makes real DestroyImmediate invoke OnDestroy, even though Start is manual.
            lines.atsc = time; lines.parent = labelParent; lines.frontNoteGridScaling = grid; lines.bookmarkLinePrefab = prefab;

            BookmarkContainer Bookmark(float beat, string name, Color color)
            {
                var go = Child(root.transform, name);
                go.AddComponent<UnityEngine.UI.Image>(); go.AddComponent<Tooltip>();
                var container = go.AddComponent<BookmarkContainer>();
                var data = new BaseBookmark { JsonTime = beat, Name = name, Color = color };
                if (data.SongBpmTime != beat)
                    throw new InvalidOperationException("Call before the BookmarkNative fixture's 0..8 beat conversion changes.");
                container.Init(manager, data);
                return container;
            }
            var lower = Bookmark(2, "lower", Color.red);
            var middle = Bookmark(3, "middle", Color.green);
            var upper = Bookmark(7, "upper", Color.blue);
            var initial = new List<BookmarkContainer> { lower, middle, upper };
            lines.RefreshBookmarkLines(initial);
            var lowerText = lines.bookmarkTexts[lower].Item1;
            var middleText = lines.bookmarkTexts[middle].Item1;
            var upperText = lines.bookmarkTexts[upper].Item1;
            Assert(lines.init && ReferenceEquals(lines.bookmarkContainers, initial) && lines.bookmarkTexts.Count == 3 &&
                initial.All(item => lines.bookmarkTexts[item].Item1.transform.parent == labelParent),
                "Refresh creates one real TMP label per bookmark under the supplied parent and retains the supplied list");
            Assert(Position(lowerText, 4) && Position(middleText, 6) && Position(upperText, 14),
                "new labels use fixed x/z and song-beat times EditorScale for y");
            Assert(lowerText.text.Contains("#FF000050") && lowerText.text.Contains("<size=125%>1: lower</size>") &&
                middleText.text.Contains("2: middle") && upperText.text.Contains("3: upper"),
                "Refresh formats one-based order, original color, name, and configured font percentage");
            lines.RefreshBookmarkLines(initial);
            Assert(ReferenceEquals(lines.bookmarkTexts[lower].Item1, lowerText) &&
                ReferenceEquals(lines.bookmarkTexts[middle].Item1, middleText) && ReferenceEquals(lines.bookmarkTexts[upper].Item1, upperText),
                "refreshing the same containers reuses all existing labels");
            lines.RefreshBookmarkLines(new List<BookmarkContainer> { upper, lower, middle });
            Assert(upperText.text.Contains("1: upper") && lowerText.text.Contains("2: lower") && middleText.text.Contains("3: middle") &&
                ReferenceEquals(lines.bookmarkTexts[middle].Item1, middleText), "reordering renumbers reused labels without recreating them");
            middle.Data.Name = "renamed"; middle.Data.Color = new Color(1, 1, 0, 1); options.bookmarkLinesFontSize = 80;
            lines.SetEditTarget(middle);
            lines.RefreshBookmarkLines(lines.bookmarkContainers);
            Assert(middleText.text.Contains("#FFFF0050") && middleText.text.Contains("<size=80%>") &&
                middleText.text.Contains("<mark=#BCEFFF50><b>3: renamed</b></mark>"),
                "refreshing reused labels observes changed name/color/font and preserves the selected highlight");

            var below = Bookmark(1.99f, "below", Color.white);
            var above = Bookmark(7.01f, "above", Color.white);
            var expanded = new List<BookmarkContainer> { below, lower, middle, upper, above };
            lines.RefreshBookmarkLines(expanded); // current=3, ahead=8/2=4, behind=1: inclusive [2,7].
            Assert(Visible(lines, lower, true) && Visible(lines, middle, true) && Visible(lines, upper, true),
                "both visibility boundaries are inclusive");
            Assert(Visible(lines, below, false) && Visible(lines, above, false),
                "labels just outside the behind/ahead boundaries are disabled in both object and cache");
            var aboveText = lines.bookmarkTexts[above].Item1;
            timeField.SetValue(time, 4f);
            lines.RefreshBookmarkLines(expanded);
            Assert(Visible(lines, lower, false) && Visible(lines, middle, true) && Visible(lines, above, true) &&
                ReferenceEquals(lines.bookmarkTexts[above].Item1, aboveText),
                "Refresh reevaluates visibility when current time moves and reuses newly visible labels");
            timeField.SetValue(time, 3f);
            lines.SetMovePreview(below, 3);
            var belowText = lines.bookmarkTexts[below].Item1;
            Assert(Visible(lines, below, true) && Position(belowText, 6) && below.Data.JsonTime == 1.99f,
                "a moving bookmark uses preview beat for both position and visibility without editing Data");
            Call(lines, "UpdateMoveBlink", .75f);
            lines.SetMovePreview(upper, 20);
            Assert(belowText.alpha == 1 && Position(belowText, 1.99f * 2) && Visible(lines, below, false),
                "switching the moving target restores the previous label's alpha, real position, and visibility");
            Assert(Position(upperText, 40) && Visible(lines, upper, false) && upper.Data.JsonTime == 7,
                "an out-of-range preview hides the moving label even when its stored beat is in range");
            Call(lines, "UpdateMoveBlink", .75f);
            lines.SetMovePreview(null, 0);
            Assert(upperText.alpha == 1 && Position(upperText, 14) && Visible(lines, upper, true),
                "ending a move restores normal alpha, position, and visibility");
            lines.SetMovePreview(middle, 6); Call(lines, "UpdateMoveBlink", .75f);
            lines.RefreshBookmarkLines(new List<BookmarkContainer> { lower, upper });
            Assert(lines.bookmarkTexts.Count == 2 && !lines.bookmarkTexts.ContainsKey(middle) && !lines.bookmarkTexts.ContainsKey(below) &&
                !lines.bookmarkTexts.ContainsKey(above) && ReferenceEquals(lines.bookmarkTexts[lower].Item1, lowerText) &&
                ReferenceEquals(lines.bookmarkTexts[upper].Item1, upperText),
                "Refresh removes absent containers from its cache while preserving remaining labels");
            // Destroy is deferred in PlayMode. Do not require removed label objects to be null before a frame has elapsed.
            lines.SetMovePreview(null, 0);
            Assert(Field(typeof(BookmarkLinesController), "movingTarget").GetValue(lines) == null &&
                Visible(lines, lower, true) && Visible(lines, upper, true),
                "ending a move whose cached label was removed leaves the surviving labels usable");
            var final = new List<BookmarkContainer> { lower, upper, middle };
            lines.RefreshBookmarkLines(final);
            var replacementText = lines.bookmarkTexts[middle].Item1;
            Assert(!ReferenceEquals(replacementText, middleText) && replacementText.alpha == 1 && Position(replacementText, 6) &&
                replacementText.text.Contains("<b>3: renamed</b>"),
                "re-adding a removed container creates a fresh label at its stored position with current highlight");

            Call(lines, "Start");
            var subscribers = EditorScaleController.EditorScaleChangedEvent.GetInvocationList();
            Assert(subscribers.Length == 2 && subscribers.Count(item => ReferenceEquals(item.Target, lines)) == 1 &&
                subscribers.Contains(observer), "Start subscribes exactly one instance scale handler alongside an existing observer");
            lines.SetMovePreview(middle, 6);
            EditorScaleController.EditorScale = 3;
            EditorScaleController.EditorScaleChangedEvent(999f);
            Assert(scaleNotifications == 1 && Position(lowerText, 6) && Position(upperText, 21) && Position(replacementText, 18) &&
                middle.Data.JsonTime == 3, "scale event uses the current EditorScale, including preview beat, without changing bookmark Data");
            var preservedPosition = replacementText.transform.localPosition;
            Object.DestroyImmediate(controllerObject);
            Assert(controllerObject == null && ReferenceEquals(EditorScaleController.EditorScaleChangedEvent, observer),
                "real OnDestroy unsubscribes only the controller's scale handler");
            EditorScaleController.EditorScale = 4;
            EditorScaleController.EditorScaleChangedEvent(4);
            Assert(scaleNotifications == 2 && replacementText.transform.localPosition == preservedPosition,
                "scale notifications after controller destruction cannot update the surviving owned labels");
            Assert(ReferenceEquals(song.Map, map) && ReferenceEquals(map.Bookmarks, mapList) && mapList.SequenceEqual(mapOrder),
                "all line operations leave the caller's map and bookmark list untouched");
        }
        catch (Exception e) { failure = e; }
        finally
        {
            // Destroy the controller first so OnDestroy runs against the temporary event list.
            for (int i = roots.Count - 1; i >= 0; i--)
            { var root = roots[i]; Cleanup(() => { if (root != null) Object.DestroyImmediate(root); }, cleanupErrors); }
            EditorScaleController.EditorScaleChangedEvent = oldScaleEvent;
            EditorScaleController.EditorScale = oldScale;
            Cleanup(() => optionField.SetValue(null, oldOptions), cleanupErrors);
            Cleanup(() => Assert(roots.All(root => root == null) && ReferenceEquals(optionField.GetValue(null), oldOptions) &&
                EditorScaleController.EditorScale == oldScale && ReferenceEquals(EditorScaleController.EditorScaleChangedEvent, oldScaleEvent),
                "fixture destroys all owned roots and restores Options, EditorScale, and the exact original event delegate"), cleanupErrors);
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Bookmark line checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static bool Position(TextMeshProUGUI text, float y) =>
        (text.transform.localPosition - new Vector3(-6, y, 0)).sqrMagnitude < .000001f;
    private static bool Visible(BookmarkLinesController lines, BookmarkContainer item, bool value) =>
        lines.bookmarkTexts[item].Item2 == value && lines.bookmarkTexts[item].Item1.gameObject.activeSelf == value;
    private static FieldInfo Field(Type type, string name) => type.GetField(name, Flags) ?? throw new MissingFieldException(type.FullName, name);
    private static void Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Flags).Invoke(target, args);
    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
}
