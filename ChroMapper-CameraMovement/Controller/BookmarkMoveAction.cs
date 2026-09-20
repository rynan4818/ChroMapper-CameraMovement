using System;
using System.Linq;
using System.Reflection;
using Beatmap.Base;
using Beatmap.Base.Customs;
using LiteNetLib.Utils;

namespace ChroMapper_CameraMovement.Controller
{
    // Keep the map and bookmark identity: undo must never affect a different difficulty.
    internal sealed class BookmarkMoveAction : BeatmapAction
    {
        private readonly BookmarkManager manager;
        private readonly BookmarkRenderingController rendering;
        private readonly BaseDifficulty map;
        private readonly BaseBookmark bookmark;
        private readonly float before, after;
        private readonly BaseBookmark[] originalOrder;

        public BookmarkMoveAction(BookmarkManager manager, BookmarkRenderingController rendering,
            BaseDifficulty map, BaseBookmark bookmark, float before, float after)
            : base(new BaseObject[] { bookmark }, "Move Bookmark")
        {
            this.manager = manager;
            this.rendering = rendering;
            this.map = map;
            this.bookmark = bookmark;
            this.before = before;
            this.after = after;
            originalOrder = map.Bookmarks.ToArray();
        }

        public override void Undo(BeatmapActionContainer.BeatmapActionParams param) => Apply(before);
        public override void Redo(BeatmapActionContainer.BeatmapActionParams param) => Apply(after);

        private void Apply(float beat)
        {
            if (manager == null || BeatSaberSongContainer.Instance.Map != map || !map.Bookmarks.Contains(bookmark)) return;
            var field = typeof(BookmarkManager).GetField("bookmarkContainers", BindingFlags.NonPublic | BindingFlags.Instance);
            var containers = (System.Collections.Generic.List<BookmarkContainer>)field.GetValue(manager);
            var container = containers.Find(x => ReferenceEquals(x.Data, bookmark));
            if (container == null) return;
            bookmark.JsonTime = beat; // Recomputes SongBpmTime using the host's BPM conversion.
            var sorted = containers.OrderBy(x => x.Data.JsonTime).ThenBy(x =>
            {
                var index = Array.IndexOf(originalOrder, x.Data);
                return index < 0 ? int.MaxValue : index;
            }).ToList(); // Restore the original equal-beat order on Undo too.
            containers.Clear();
            containers.AddRange(sorted);
            map.Bookmarks = containers.Select(x => x.Data).ToList();
            manager.RefreshBookmarkTimelinePositions();
            container.UpdateUIText();
            // The host's BookmarksUpdated handler updates text/color but not position on edits.
            rendering.ClearCachedBookmarks();
            manager.BookmarksUpdated?.Invoke();
        }

        public override void Serialize(NetDataWriter writer) => throw new NotSupportedException("Local bookmark move action.");
        public override void Deserialize(NetDataReader reader) => throw new NotSupportedException("Local bookmark move action.");
    }
}
