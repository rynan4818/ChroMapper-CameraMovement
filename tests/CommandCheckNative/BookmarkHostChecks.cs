using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Beatmap.Base.Customs;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

static class BookmarkHostChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private sealed class Observation
    {
        internal BookmarkRenderingController Rendering;
        internal object GridTarget, CreateTarget, DeleteTarget, DialogTarget;
        internal object[] GridArgs, CreateArgs, DeleteArgs, DialogArgs;
        internal int GridCalls, CreateCalls, DeleteCalls, DialogCalls, ActionCalls, NetworkCalls;
    }
    private static Observation observation;

    // UiChecks.Run: call just after movement._bookmarkController is initialized, before opening its editor.
    // The real host methods are patched only for argument/receiver observation. Their bodies, including
    // the dialog, CRUD, Undo-stack mutation and network delivery, are deliberately NOT exercised here.
    // No Save/Apply or filesystem API is called. The map is the caller's isolated in-memory fixture.
    public static void Run(Action<bool, string> check, BookmarkController controller)
    {
        if (check == null || controller == null) throw new ArgumentNullException("bookmark host fixture");
        if (observation != null) throw new InvalidOperationException("Bookmark host checks cannot run recursively.");
        var song = BeatSaberSongContainer.Instance;
        var map = song == null ? null : song.Map;
        var manager = controller.bookmarkManager;
        var persistent = PersistentUI.Instance;
        if (map == null || manager == null || persistent == null)
            throw new InvalidOperationException("Bookmark host checks require the initialized UiChecks fixture.");
        var containersField = typeof(BookmarkManager).GetField("bookmarkContainers", Flags);
        var actionEventField = typeof(BeatmapActionContainer).GetField("ActionCreatedEvent", Flags);
        var originalHostContainers = (List<BookmarkContainer>)containersField.GetValue(manager);
        var originalControllerContainers = controller.bookmarkContainers;
        var originalRendering = controller.bookmarkRenderingController;
        var originalEvent = (Delegate)actionEventField.GetValue(null);
        if (originalHostContainers == null || originalHostContainers.Count < 2 ||
            originalHostContainers.Any(item => item == null) ||
            originalEvent?.GetInvocationList().Any(item => item.Target is MultiNetListener) == true)
            throw new InvalidOperationException("Use an isolated fixture with at least two bookmarks and no network subscriber.");
        var hostOrder = originalHostContainers.ToArray();
        var mapBookmarks = map.Bookmarks; var mapOrder = mapBookmarks.ToArray();
        var data = mapOrder.Select(item => (Bookmark: item, Beat: item.JsonTime, SongBeat: item.SongBpmTime, Name: item.Name, Color: item.Color)).ToArray();
        var options = Options.Instance;
        bool savedLines = options.bookmarkLines, savedEnabled = options.cameraMovementEnable;
        int updates = 0, ordinaryCalls = 0;
        Action changed = () => updates++;
        Action<BeatmapAction> ordinary = _ => ordinaryCalls++;
        var seen = new Observation();
        var harmony = new Harmony("cameramovement.tests.bookmark-host." + Guid.NewGuid().ToString("N"));
        GameObject renderingObject = null;
        var patched = new List<MethodInfo>();

        MethodInfo HostMethod(Type type, string name, params Type[] parameters)
        {
            var method = type.GetMethod(name, Flags, null, parameters, null);
            if (method == null) throw new MissingMethodException(type.FullName, name);
            return method;
        }
        void Patch(MethodInfo method, string prefix)
        {
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BookmarkHostChecks), prefix));
            patched.Add(method);
        }
        void UseContainers(List<BookmarkContainer> value)
        {
            containersField.SetValue(manager, value); controller.BookmarkContainerGet();
        }
        Action<int> RequestDelete(int number)
        {
            int count = seen.DialogCalls;
            controller.BookmarkDelete(number);
            check(seen.DialogCalls == count + 1 && ReferenceEquals(seen.DialogTarget, persistent) &&
                seen.DialogArgs.Length == 5 && (string)seen.DialogArgs[0] == "Mapper" &&
                (string)seen.DialogArgs[1] == "bookmark.delete" && seen.DialogArgs[2] is Action<int> &&
                (PersistentUI.DialogBoxPresetType)seen.DialogArgs[3] == PersistentUI.DialogBoxPresetType.YesNo,
                "Delete requests the host localized Yes/No dialog with a deferred callback");
            return (Action<int>)seen.DialogArgs[2];
        }

        try
        {
            observation = seen;
            Patch(HostMethod(typeof(BookmarkRenderingController), "RefreshBookmarkGridLine", typeof(object)), nameof(GridPrefix));
            Patch(HostMethod(typeof(BookmarkManager), "CreateNewBookmark", typeof(string), typeof(Color?)), nameof(CreatePrefix));
            Patch(HostMethod(typeof(BookmarkContainer), "HandleDeleteBookmark", typeof(int)), nameof(DeletePrefix));
            Patch(HostMethod(typeof(PersistentUI), "ShowDialogBox", typeof(string), typeof(string), typeof(Action<int>),
                typeof(PersistentUI.DialogBoxPresetType), typeof(object[])), nameof(DialogPrefix));
            Patch(HostMethod(typeof(BeatmapActionContainer), "AddAction", typeof(BeatmapAction), typeof(bool)), nameof(ActionPrefix));
            var networkMethod = HostMethod(typeof(MultiNetListener), "BeatmapActionContainer_ActionCreatedEvent", typeof(BeatmapAction));
            Patch(networkMethod, nameof(NetworkPrefix));
            // This inactive synthetic renderer never runs Start or subscribes. Its real OnDestroy would
            // clear shared setting notifications, so suppress cleanup only for this owned test component.
            Patch(HostMethod(typeof(BookmarkRenderingController), "OnDestroy"), nameof(RenderingDestroyPrefix));
            renderingObject = new GameObject("Bookmark host reflection renderer"); renderingObject.SetActive(false);
            seen.Rendering = renderingObject.AddComponent<BookmarkRenderingController>();
            controller.bookmarkRenderingController = seen.Rendering;
            manager.BookmarksUpdated += changed;
            options.bookmarkLines = false;

            controller.BookmarkContainerGet();
            check(ReferenceEquals(controller.bookmarkContainers, originalHostContainers), "container lookup returns the host's exact mutable list");
            var replacement = hostOrder.Reverse().ToList(); UseContainers(replacement);
            check(ReferenceEquals(controller.bookmarkContainers, replacement) && ReferenceEquals(controller.GetBookmark(1), hostOrder.Last()),
                "container lookup reacquires a replaced host list and numbered lookup uses the replacement");
            check(controller.GetBookmark(0) == null && controller.GetBookmark(replacement.Count + 1) == null,
                "numbered lookup remains one-based and rejects both out-of-range sides");
            UseContainers(originalHostContainers);
            check(ReferenceEquals(controller.bookmarkContainers, originalHostContainers), "container lookup returns to the original host list without retaining a replacement");

            foreach (bool enabled in new[] { true, false })
            {
                options.cameraMovementEnable = enabled; int count = seen.GridCalls;
                controller.BookmarkTrackSet();
                check(seen.GridCalls == count + 1 && ReferenceEquals(seen.GridTarget, seen.Rendering) &&
                    seen.GridArgs.Length == 1 && seen.GridArgs[0] == null,
                    "grid refresh reaches the real host method with one null argument, plugin enabled=" + enabled);
            }
            options.cameraMovementEnable = savedEnabled;

            foreach (string name in new[] { "  center2,<tag>\t  ", "", null })
            {
                int count = seen.CreateCalls; controller.BookmarkNew(name);
                check(seen.CreateCalls == count + 1 && ReferenceEquals(seen.CreateTarget, manager) &&
                    seen.CreateArgs.Length == 2 && Equals(seen.CreateArgs[0], name) && seen.CreateArgs[1] == null,
                    "New forwards the raw name and null color without adding normalization or validation");
            }

            var target = hostOrder[0];
            var confirm = RequestDelete(1); UseContainers(replacement); int deletes = seen.DeleteCalls;
            confirm(0);
            check(seen.DeleteCalls == deletes + 1 && ReferenceEquals(seen.DeleteTarget, target) &&
                seen.DeleteArgs.Length == 1 && Equals(seen.DeleteArgs[0], 0),
                "confirmation deletes the captured container even after its visible number changes");
            UseContainers(originalHostContainers);
            var cancel = RequestDelete(1); deletes = seen.DeleteCalls; cancel(1);
            check(seen.DeleteCalls == deletes, "canceling the host dialog does not enter HandleDeleteBookmark");
            confirm = RequestDelete(1); UseContainers(hostOrder.Skip(1).ToList()); deletes = seen.DeleteCalls; confirm(0);
            check(seen.DeleteCalls == deletes, "confirmation ignores a target removed from the current container list");
            UseContainers(originalHostContainers);
            confirm = RequestDelete(1); deletes = seen.DeleteCalls;
            song.Map = Beatmap.V2.V2Difficulty.GetFromJson(SimpleJSON.JSON.Parse(
                "{\"_version\":\"2.0.0\",\"_notes\":[],\"_obstacles\":[],\"_events\":[]}"), "isolated-bookmark-host-other.dat");
            confirm(0); song.Map = map;
            check(seen.DeleteCalls == deletes, "confirmation cannot delete a captured target after switching to another non-null map");
            int dialogs = seen.DialogCalls; controller.BookmarkDelete(0); controller.BookmarkDelete(hostOrder.Length + 1);
            check(seen.DialogCalls == dialogs && seen.DeleteCalls == deletes, "an invalid bookmark number never opens confirmation or calls host deletion");

            check(controller.MoveBookmark(target, target.Data.JsonTime, out var error) && error == null && seen.ActionCalls == 0,
                "without a network target a same-beat move succeeds without creating an action");
            BeatmapActionContainer.ActionCreatedEvent += ordinary;
            check(controller.MoveBookmark(target, target.Data.JsonTime, out error) && error == null && seen.ActionCalls == 0,
                "an ordinary action subscriber is not treated as United Mapping");
            // Bind the actual host method to an actual MultiNetListener type without its constructor,
            // sockets or NetManager. The method body is additionally suppressed above and must not run.
            var listener = (MultiNetListener)FormatterServices.GetUninitializedObject(typeof(MultiNetListener));
            var network = (Action<BeatmapAction>)Delegate.CreateDelegate(typeof(Action<BeatmapAction>), listener, networkMethod);
            BeatmapActionContainer.ActionCreatedEvent += network;
            check(ReferenceEquals(network.Target, listener) && network.Target is MultiNetListener,
                "network guard fixture supplies a real MultiNetListener delegate target");
            check(!controller.MoveBookmark(target, target.Data.JsonTime, out error) &&
                error == "Move is available in local editing only (United Mapping is active)." && seen.ActionCalls == 0,
                "a network-target subscriber is rejected before even a same-beat move reaches AddAction");
            check(!controller.MoveBookmark(target, target.Data.JsonTime + 1, out error) &&
                error == "Move is available in local editing only (United Mapping is active)." && seen.ActionCalls == 0,
                "a network-target subscriber blocks a changed-beat move before the local action is created");
            BeatmapActionContainer.ActionCreatedEvent -= network;
            check(controller.MoveBookmark(target, target.Data.JsonTime, out error) && error == null && seen.ActionCalls == 0,
                "removing the network target restores local no-op behavior while an ordinary subscriber remains");
            BeatmapActionContainer.ActionCreatedEvent -= ordinary;
            check(Equals(actionEventField.GetValue(null), originalEvent) && ordinaryCalls == 0 && seen.NetworkCalls == 0 && updates == 0,
                "host boundary checks never invoke action subscribers or bookmark-update listeners");
            check(ReferenceEquals(song.Map, map) && ReferenceEquals(map.Bookmarks, mapBookmarks) &&
                map.Bookmarks.SequenceEqual(mapOrder) && originalHostContainers.SequenceEqual(hostOrder) &&
                data.All(item => item.Bookmark.JsonTime == item.Beat && item.Bookmark.SongBpmTime == item.SongBeat &&
                    item.Bookmark.Name == item.Name && item.Bookmark.Color == item.Color),
                "suppressed host bodies leave map identity, bookmark order, names, colors and beat values unchanged");
        }
        finally
        {
            try
            {
                actionEventField.SetValue(null, originalEvent); manager.BookmarksUpdated -= changed;
                song.Map = map; map.Bookmarks = mapBookmarks;
                if (!mapBookmarks.SequenceEqual(mapOrder)) { mapBookmarks.Clear(); mapBookmarks.AddRange(mapOrder); }
                if (!originalHostContainers.SequenceEqual(hostOrder)) { originalHostContainers.Clear(); originalHostContainers.AddRange(hostOrder); }
                foreach (var item in data)
                {
                    if (item.Bookmark.JsonTime != item.Beat) item.Bookmark.JsonTime = item.Beat;
                    item.Bookmark.Name = item.Name; item.Bookmark.Color = item.Color;
                }
                containersField.SetValue(manager, originalHostContainers); controller.bookmarkContainers = originalControllerContainers;
                controller.bookmarkRenderingController = originalRendering;
                options.bookmarkLines = savedLines; options.cameraMovementEnable = savedEnabled;
            }
            finally
            {
                try { if (renderingObject != null) Object.DestroyImmediate(renderingObject); }
                finally { harmony.UnpatchSelf(); observation = null; }
            }
        }
        check(Equals(actionEventField.GetValue(null), originalEvent) &&
            ReferenceEquals(containersField.GetValue(manager), originalHostContainers) &&
            ReferenceEquals(controller.bookmarkContainers, originalControllerContainers) &&
            ReferenceEquals(controller.bookmarkRenderingController, originalRendering) &&
            options.bookmarkLines == savedLines && options.cameraMovementEnable == savedEnabled &&
            patched.All(method => Harmony.GetPatchInfo(method)?.Owners.Contains(harmony.Id) != true),
            "host boundary checks restore fixture references and Options and remove every temporary prefix and event subscriber");
    }

    private static bool GridPrefix(object __instance, object[] __args)
    { var p = observation; if (p == null) return true; p.GridCalls++; p.GridTarget = __instance; p.GridArgs = __args.ToArray(); return false; }
    private static bool CreatePrefix(object __instance, object[] __args)
    { var p = observation; if (p == null) return true; p.CreateCalls++; p.CreateTarget = __instance; p.CreateArgs = __args.ToArray(); return false; }
    private static bool DeletePrefix(object __instance, object[] __args)
    { var p = observation; if (p == null) return true; p.DeleteCalls++; p.DeleteTarget = __instance; p.DeleteArgs = __args.ToArray(); return false; }
    private static bool DialogPrefix(object __instance, object[] __args)
    { var p = observation; if (p == null) return true; p.DialogCalls++; p.DialogTarget = __instance; p.DialogArgs = __args.ToArray(); return false; }
    private static bool ActionPrefix()
    { if (observation == null) return true; observation.ActionCalls++; return false; }
    private static bool NetworkPrefix()
    { if (observation == null) return true; observation.NetworkCalls++; return false; }
    private static bool RenderingDestroyPrefix(BookmarkRenderingController __instance)
        => observation == null || !ReferenceEquals(__instance, observation.Rendering);
}
