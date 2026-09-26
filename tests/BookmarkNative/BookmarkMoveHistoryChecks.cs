using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Beatmap.Base.Customs;
using ChroMapper_CameraMovement.Controller;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class BookmarkMoveHistoryChecks
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static FieldInfo Field(Type type, string name) => type.GetField(name, Flags) ?? throw new MissingFieldException(type.FullName, name);

    // BookmarkNative/Program.Run: call immediately after constructing controller, before the invalid-beat loop:
    // BookmarkMoveHistoryChecks.Run(Check, controller);
    // The existing 4/8/12-beat fixture (120 BPM, then 240 BPM at beat 8) is borrowed and restored.
    // AddAction, instance Undo/Redo, BookmarkMoveAction, timeline refresh, and notifications run without Harmony suppression.
    // Private host fields are used only to isolate the fixture's history, observers, and empty renderer cache.
    internal static void Run(Action<bool, string> check, BookmarkController controller)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        var song = BeatSaberSongContainer.Instance;
        var manager = controller?.bookmarkManager;
        var rendering = controller?.bookmarkRenderingController;
        if (song == null || song.Map == null || manager == null || rendering == null)
            throw new InvalidOperationException("Move history checks require BookmarkNative's initialized controller and map.");
        var map = song.Map;
        var containersField = Field(typeof(BookmarkManager), "bookmarkContainers");
        var containers = (List<BookmarkContainer>)containersField.GetValue(manager);
        if (containers == null || containers.Count != 3 || !ReferenceEquals(controller.bookmarkContainers, containers) ||
            !containers.Select(x => x.Data.JsonTime).SequenceEqual(new[] { 4f, 8f, 12f }) ||
            !map.Bookmarks.SequenceEqual(containers.Select(x => x.Data)))
            throw new InvalidOperationException("Call Move history checks before the existing action checks alter the 4/8/12 fixture.");

        var originalContainers = containers.ToArray();
        var originalMapList = map.Bookmarks;
        var originalMapOrder = originalMapList.ToArray();
        var snapshots = originalContainers.Select(x => new {
            Container = x, Data = x.Data, Beat = x.Data.JsonTime, SongBeat = x.Data.SongBpmTime,
            Name = x.Data.Name, Color = x.Data.Color,
            Position = ((RectTransform)x.transform).anchoredPosition, Tooltip = x.GetComponent<Tooltip>().TooltipOverride
        }).ToArray();
        var originalUpdates = manager.BookmarksUpdated;
        var historyInstanceField = Field(typeof(BeatmapActionContainer), "instance");
        var historyListField = Field(typeof(BeatmapActionContainer), "beatmapActions");
        object originalHistory = historyInstanceField.GetValue(null);
        var originalHistoryList = originalHistory == null ? null : (List<BeatmapAction>)historyListField.GetValue(originalHistory);
        var originalHistoryOrder = originalHistoryList?.ToArray();
        var originalHistoryActive = originalHistoryOrder?.Select(x => x.Active).ToArray();
        var eventFields = new[] { "ActionCreatedEvent", "ActionUndoEvent", "ActionRedoEvent" }
            .Select(name => Field(typeof(BeatmapActionContainer), name)).ToArray();
        var originalEvents = eventFields.Select(x => x.GetValue(null)).ToArray();
        bool originalNodeActive = NodeEditorController.IsActive;
        var selectionEventField = Field(typeof(SelectionController), "SelectionChangedEvent");
        object originalSelectionEvent = selectionEventField.GetValue(null);
        var cacheField = Field(typeof(BookmarkRenderingController), "renderedBookmarks");
        object originalCache = cacheField.GetValue(rendering);
        var owned = new List<GameObject>();
        var created = new List<BeatmapAction>();
        var undone = new List<BeatmapAction>();
        var redone = new List<BeatmapAction>();
        var cleanupErrors = new List<Exception>();
        Exception failure = null;
        int updates = 0;

        void Assert(bool value, string description)
        {
            check(value, "Bookmark move history: " + description);
            if (!value) throw new InvalidOperationException(description);
        }
        GameObject Inactive(string name, bool rect = false)
        {
            var go = rect ? new GameObject(name, typeof(RectTransform)) : new GameObject(name);
            owned.Add(go); go.SetActive(false); return go;
        }
        bool DataUnchanged() => snapshots.All(x => ReferenceEquals(x.Container.Data, x.Data) && x.Data.Name == x.Name && x.Data.Color == x.Color) &&
            snapshots.Skip(1).All(x => x.Data.JsonTime == x.Beat && x.Data.SongBpmTime == x.SongBeat);
        bool Order(params BookmarkContainer[] expected) => containers.SequenceEqual(expected) &&
            map.Bookmarks.SequenceEqual(expected.Select(x => x.Data)) && ReferenceEquals(containersField.GetValue(manager), containers);

        try
        {
            var history = Inactive("Move history fixture").AddComponent<BeatmapActionContainer>();
            var node = Inactive("Move history node editor").AddComponent<NodeEditorController>();
            historyInstanceField.SetValue(null, history);
            Field(typeof(BeatmapActionContainer), "nodeEditor").SetValue(history, node);
            NodeEditorController.IsActive = false; // ObjectWasSelected takes its real queued-update path without opening an editor.
            var actions = (List<BeatmapAction>)historyListField.GetValue(history);
            eventFields[0].SetValue(null, (Action<BeatmapAction>)(action => created.Add(action)));
            eventFields[1].SetValue(null, (Action<BeatmapAction>)(action => undone.Add(action)));
            eventFields[2].SetValue(null, (Action<BeatmapAction>)(action => redone.Add(action)));
            manager.BookmarksUpdated = () => updates++;
            cacheField.SetValue(rendering, Activator.CreateInstance(cacheField.FieldType));
            var target = originalContainers[0]; var next = originalContainers[1]; var last = originalContainers[2];

            Assert(controller.MoveBookmark(target, 4, out var error) && error == null && actions.Count == 0 &&
                created.Count == 0 && updates == 0 && ReferenceEquals(map.Bookmarks, originalMapList) && Order(target, next, last),
                "same-beat success neither creates history nor refreshes/replaces bookmark lists");
            Assert(controller.MoveBookmark(target, 16, out error) && error == null, "public MoveBookmark accepts a valid changed beat");
            Assert(actions.Count == 1 && created.Count == 1 && ReferenceEquals(created[0], actions[0]) &&
                actions[0].Active && !actions[0].Networked && actions[0].Comment == "Move Bookmark" &&
                ReferenceEquals(actions[0].Data.Single(), target.Data) && updates == 1 && redone.Count == 0,
                "AddAction registers one local named action, runs its initial Redo, and emits only Created");
            var move = actions[0];
            Assert(target.Data.JsonTime == 16 && target.Data.SongBpmTime == 12 && Order(next, last, target) &&
                !ReferenceEquals(map.Bookmarks, originalMapList), "move keeps container/Data identity, replaces map list, and converts beats across the BPM change");
            Assert(Math.Abs(((RectTransform)target.transform).anchoredPosition.x - 980f / 120 * 12) < .001f &&
                DataUnchanged() && (bool)Field(typeof(NodeEditorController), "queuedUpdate").GetValue(node),
                "real timeline refresh and node-editor notification run while bookmark names/colors remain unchanged");
            history.Undo();
            Assert(!move.Active && target.Data.JsonTime == 4 && target.Data.SongBpmTime == 4 && Order(target, next, last) &&
                updates == 2 && undone.Count == 1 && ReferenceEquals(undone[0], move) && actions.Count == 1,
                "instance Undo restores the original beat/order and emits one Undo event");
            history.Redo();
            Assert(move.Active && target.Data.JsonTime == 16 && Order(next, last, target) && updates == 3 &&
                redone.Count == 1 && ReferenceEquals(redone[0], move) && created.Count == 1,
                "instance Redo reuses the same action and emits Redo without another Created event");
            history.Undo();
            Assert(target.Data.JsonTime == 4 && updates == 4 && undone.Count == 2 && DataUnchanged(),
                "a second Undo is reversible without changing name/color/Data identity");

            Assert(controller.MoveBookmark(target, 8, out error) && error == null && Order(target, next, last),
                "public move to an existing beat preserves the original equal-beat order");
            Assert(actions.Count == 1 && !ReferenceEquals(actions[0], move) && created.Count == 2 && updates == 5,
                "the host discards the undone branch when a new local move is added");
            var equal = actions[0];
            var extraObject = Inactive("Move history later bookmark", true);
            extraObject.AddComponent<UnityEngine.UI.Image>(); extraObject.AddComponent<Tooltip>();
            var extra = extraObject.AddComponent<BookmarkContainer>();
            var extraData = Beatmap.V2.Customs.V2Bookmark.GetFromJson(SimpleJSON.JSON.Parse(
                "{\"_time\":8,\"_name\":\"later same beat\",\"_color\":[1,0,1,1]}"));
            extra.Init(manager, extraData);
            // Place the new item first to distinguish the saved original order from current container order.
            containers.Insert(0, extra); map.Bookmarks.Insert(0, extra.Data);
            history.Undo();
            Assert(!equal.Active && target.Data.JsonTime == 4 && Order(target, next, extra, last),
                "Undo retains a later-added bookmark and places it after original bookmarks at the same beat");
            history.Redo();
            Assert(equal.Active && target.Data.JsonTime == 8 && Order(target, next, extra, last) &&
                ReferenceEquals(extra.Data, extraData) && extra.Data.Name == "later same beat" && DataUnchanged(),
                "Redo restores original tie order ahead of the later-added bookmark without replacing its Data");
            history.Undo();
            containers.Remove(extra); map.Bookmarks.Remove(extra.Data);

            var otherMap = Beatmap.V2.V2Difficulty.GetFromJson(SimpleJSON.JSON.Parse(
                "{\"_version\":\"2.0.0\",\"_notes\":[],\"_obstacles\":[],\"_events\":[]}"), "move-history-other.dat");
            // Sharing the Data deliberately proves that map identity itself is a guard.
            otherMap.Bookmarks = new List<BaseBookmark> { target.Data };
            var otherList = otherMap.Bookmarks; var guardedList = map.Bookmarks; int beforeUpdates = updates, beforeRedos = redone.Count;
            song.Map = otherMap;
            history.Redo();
            Assert(equal.Active && redone.Count == beforeRedos + 1 && ReferenceEquals(redone.Last(), equal) &&
                updates == beforeUpdates && target.Data.JsonTime == 4 && ReferenceEquals(map.Bookmarks, guardedList) &&
                ReferenceEquals(otherMap.Bookmarks, otherList) && otherList.Count == 1 && ReferenceEquals(otherList[0], target.Data),
                "another non-null map blocks editing even with shared Data, while the host advances Active and Redo notification");
            song.Map = null; int beforeUndos = undone.Count;
            history.Undo();
            Assert(!equal.Active && undone.Count == beforeUndos + 1 && target.Data.JsonTime == 4 && updates == beforeUpdates &&
                ReferenceEquals(map.Bookmarks, guardedList), "a cleared map during scene transition also blocks editing while Undo notification still advances");
            song.Map = map;
            history.Redo();
            Assert(target.Data.JsonTime == 8 && Order(target, next, last) && updates == beforeUpdates + 1,
                "restoring the original map permits later real Redo again");

            guardedList = map.Bookmarks; int dataIndex = guardedList.IndexOf(target.Data);
            guardedList.Remove(target.Data); beforeUpdates = updates; beforeUndos = undone.Count;
            history.Undo();
            Assert(!equal.Active && undone.Count == beforeUndos + 1 && ReferenceEquals(undone.Last(), equal) &&
                target.Data.JsonTime == 8 && updates == beforeUpdates && ReferenceEquals(map.Bookmarks, guardedList) &&
                !guardedList.Contains(target.Data) && containers.Contains(target),
                "a removed map bookmark is not resurrected by Undo, although the host still changes history state");
            guardedList.Insert(dataIndex, target.Data); history.Redo();
            Assert(equal.Active && updates == beforeUpdates + 1 && Order(target, next, last),
                "restoring map membership allows the existing action to refresh again");

            int containerIndex = containers.IndexOf(target); containers.Remove(target);
            guardedList = map.Bookmarks; beforeUpdates = updates; beforeUndos = undone.Count;
            history.Undo();
            Assert(!equal.Active && undone.Count == beforeUndos + 1 && target.Data.JsonTime == 8 && updates == beforeUpdates &&
                ReferenceEquals(map.Bookmarks, guardedList) && guardedList.Contains(target.Data) && !containers.Contains(target),
                "a missing manager container prevents Undo from editing Data still present in the map");
            containers.Insert(containerIndex, target); history.Redo();
            Assert(equal.Active && updates == beforeUpdates + 1 && Order(target, next, last),
                "restoring the original container permits the action to run again");

            var replacement = new List<BookmarkContainer> { last, next, target };
            containersField.SetValue(manager, replacement); beforeUpdates = updates;
            history.Undo();
            Assert(target.Data.JsonTime == 4 && updates == beforeUpdates + 1 &&
                ReferenceEquals(containersField.GetValue(manager), replacement) && replacement.SequenceEqual(originalContainers) &&
                containers.SequenceEqual(originalContainers) && map.Bookmarks.SequenceEqual(originalMapOrder),
                "an existing action reacquires and edits the manager's replacement list in place");
            Assert(actions.Count == 1 && created.Count == 2 && DataUnchanged(), "all later Undo/Redo operations reuse history without creating actions");
        }
        catch (Exception e) { failure = e; }
        finally
        {
            // Restore map identity before JsonTime setters recalculate SongBpmTime against the host's current map.
            Cleanup(() => song.Map = map, cleanupErrors);
            foreach (var saved in snapshots)
            {
                Cleanup(() => { saved.Data.JsonTime = saved.Beat; saved.Data.Name = saved.Name; saved.Data.Color = saved.Color; }, cleanupErrors);
                Cleanup(() => ((RectTransform)saved.Container.transform).anchoredPosition = saved.Position, cleanupErrors);
                Cleanup(() => saved.Container.GetComponent<Tooltip>().TooltipOverride = saved.Tooltip, cleanupErrors);
            }
            Cleanup(() => { containers.Clear(); containers.AddRange(originalContainers); containersField.SetValue(manager, containers); controller.bookmarkContainers = containers; }, cleanupErrors);
            Cleanup(() => { originalMapList.Clear(); originalMapList.AddRange(originalMapOrder); map.Bookmarks = originalMapList; }, cleanupErrors);
            Cleanup(() => manager.BookmarksUpdated = originalUpdates, cleanupErrors);
            Cleanup(() => cacheField.SetValue(rendering, originalCache), cleanupErrors);
            Cleanup(() => historyInstanceField.SetValue(null, originalHistory), cleanupErrors);
            for (int i = 0; i < eventFields.Length; i++)
            { int index = i; Cleanup(() => eventFields[index].SetValue(null, originalEvents[index]), cleanupErrors); }
            for (int i = owned.Count - 1; i >= 0; i--)
            { var go = owned[i]; Cleanup(() => { if (go != null) Object.DestroyImmediate(go); }, cleanupErrors); }
            NodeEditorController.IsActive = originalNodeActive;
            Cleanup(() => selectionEventField.SetValue(null, originalSelectionEvent), cleanupErrors);
            Cleanup(() => Assert(ReferenceEquals(song.Map, map) && ReferenceEquals(map.Bookmarks, originalMapList) &&
                map.Bookmarks.SequenceEqual(originalMapOrder) && Order(originalContainers) && ReferenceEquals(controller.bookmarkContainers, containers) && DataUnchanged() &&
                snapshots.All(x => x.Data.JsonTime == x.Beat && x.Data.SongBpmTime == x.SongBeat &&
                    ((RectTransform)x.Container.transform).anchoredPosition == x.Position && x.Container.GetComponent<Tooltip>().TooltipOverride == x.Tooltip) &&
                ReferenceEquals(manager.BookmarksUpdated, originalUpdates) && ReferenceEquals(cacheField.GetValue(rendering), originalCache) &&
                ReferenceEquals(historyInstanceField.GetValue(null), originalHistory) &&
                (originalHistoryList == null || ReferenceEquals(historyListField.GetValue(originalHistory), originalHistoryList) &&
                    originalHistoryList.SequenceEqual(originalHistoryOrder) && originalHistoryList.Select(x => x.Active).SequenceEqual(originalHistoryActive)) &&
                eventFields.Select((field, i) => ReferenceEquals(field.GetValue(null), originalEvents[i])).All(x => x) &&
                NodeEditorController.IsActive == originalNodeActive && ReferenceEquals(selectionEventField.GetValue(null), originalSelectionEvent) && owned.All(x => x == null),
                "fixture restores original map/list/Data/UI positions, event delegates, history, node state, and destroys every owned object"), cleanupErrors);
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Bookmark move history checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
}
