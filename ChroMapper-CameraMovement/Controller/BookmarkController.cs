using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using Beatmap.Base;
using Beatmap.Base.Customs;
using System.IO;
using System.Text;
using UnityEngine;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using SFB;

namespace ChroMapper_CameraMovement.Controller
{
    public class BookmarkController
    {
        public BookmarkManager bookmarkManager;
        public BookmarkRenderingController bookmarkRenderingController;
        public List<BookmarkContainer> bookmarkContainers;
        public AudioTimeSyncController atsc;
        public BookmarkLinesController bookmarkLinesController { get; set; }
        public void BookmarkContainerGet()
        {
            Type type = bookmarkManager.GetType();
            FieldInfo field = type.GetField("bookmarkContainers", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
            bookmarkContainers = (List<BookmarkContainer>)(field.GetValue(bookmarkManager));
        }
        public void BookmarkTrackSet()
        {
            Type type = bookmarkRenderingController.GetType();
            MethodInfo method = type.GetMethod("RefreshBookmarkGridLine", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
            method.Invoke(bookmarkRenderingController, new object[] { null });
            if (Options.Instance.bookmarkLines && Options.Instance.cameraMovementEnable)
                bookmarkLinesController.RefreshBookmarkLines(bookmarkContainers);
        }
        public void BookmarkWidthChange()
        {
            var bookmarkWidth = Settings.Instance.BookmarkTimelineWidth;
            if (Options.Instance.cameraMovementEnable)
                bookmarkWidth = Options.Instance.bookmarkWidth;
            bookmarkContainers.ForEach(container =>
            {
                var rectTransform = (RectTransform)container.transform;
                rectTransform.sizeDelta = new Vector2(bookmarkWidth, rectTransform.sizeDelta.y);
            });
        }
        public void BookMarkChangeUpdate()
        {
            if (!Options.Instance.cameraMovementEnable) return;
            ScriptMapperController.Instance.NotifyChanged();
            BookmarkContainerGet();
            BookmarkWidthChange();
            BookmarkTrackSet();
            BookMarkUpdate();
        }
        public void BookMarkUpdate()
        {
            if (bookmarkContainers.Count > 0)
            {
                var lastBookmark = UI._bookmarkMenuUI.CommandEditor?.EditTarget ?? UI._bookmarkMenuUI.UpdateMove() ?? bookmarkContainers.FindLast(x => x.Data.SongBpmTime <= atsc.CurrentSongBpmTime);
                bookmarkLinesController?.SetEditTarget(Options.Instance.cameraMovementEnable && Options.Instance.bookmarkEdit &&
                    UI._bookmarkMenuUI._cameraMovementBookmarkMenu.activeInHierarchy ? lastBookmark : null);
                if (bookmarkContainers.IndexOf(lastBookmark) == -1)
                {
                    UI._bookmarkMenuUI.CurrentBookmarkUpdate("", 0, 0);
                }
                else
                {
                    UI._bookmarkMenuUI.CurrentBookmarkUpdate(lastBookmark.Data.Name, bookmarkContainers.IndexOf(lastBookmark) + 1, lastBookmark.Data.JsonTime);
                }
            }
            else
            {
                UI._bookmarkMenuUI.CancelMove();
                bookmarkLinesController?.SetEditTarget(null);
                UI._bookmarkMenuUI.CurrentBookmarkUpdate("", 0, 0);
            }
        }
        public void BookmarkExport()
        {
            var paths = StandaloneFileBrowser.SaveFilePanel("Bookmark Export CSV File", BeatSaberSongContainer.Instance.Info.Directory, "bookmark.csv", "csv");
            if (paths.Length > 0)
            {
                var sb = new StringBuilder();
                bookmarkContainers.ForEach(container =>
                {
                    var row = $"{container.Data.JsonTime},\"{container.Data.Name}\"";
                    sb.AppendLine(row);
                });
                try
                {
                    using (var file = new StreamWriter(paths, false))
                    {
                        file.Write(sb.ToString());
                    }
                }
                catch
                {
                    Debug.LogError("Bookmark CSV File Write ERROR");
                }
            }
        }
        public void BookmarkImport()
        {
            var paths = StandaloneFileBrowser.OpenFilePanel("Bookmark Import CSV File", BeatSaberSongContainer.Instance.Info.Directory, "csv", false)[0];
            if (File.Exists(paths))
            {
                var replaceBookmak = new List<(float, string)>();
                try
                {
                    using (var sr = new StreamReader(paths))
                    {
                        while (!sr.EndOfStream)
                        {
                            var line = sr.ReadLine();
                            var values = line.Split(new Char[] { ',' }, 2);
                            var name = values[1].Replace("\"", "");
                            float time;
                            if (float.TryParse(values[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture.NumberFormat, out time))
                            {
                                replaceBookmak.Add((time, name));
                            }
                        }
                    }
                }
                catch
                {
                    Debug.LogError("Bookmark CSV File Import ERROR");
                    return;
                }
                if (replaceBookmak.Count > 0)
                {
                    //このやり方は駄目なので、ちゃんとしたやリ方を考える
                    /*
                    bookmarkContainers.ForEach(container =>
                    {
                        Type type = container.GetType();
                        MethodInfo method = type.GetMethod("HandleDeleteBookmark", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
                        method.Invoke(container, new object[] { 0 });
                    });
                    replaceBookmak.ForEach(bookmark =>
                    {
                        atsc.MoveToTimeInBeats(bookmark.Item1);
                        Type type = bookmarkManager.GetType();
                        MethodInfo method;
                        try
                        {
                            method = type.GetMethod("HandleNewBookmarkName", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
                            method.Invoke(bookmarkManager, new object[1] { bookmark.Item2 });
                        }
                        catch
                        {
                            //2022.2.7 "New bookmark dialog remade with CMUI"  SHA-1:795115393a1fb265ee6b77f7616941ce62b0e208 での変更対応
                            method = type.GetMethod("CreateNewBookmark", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
                            method.Invoke(bookmarkManager, new object[2] { bookmark.Item2, null });
                        }
                    });
                    */
                }
            }
        }
        public BookmarkContainer GetBookmark(int bookmarkNo)
        {
            BookmarkContainerGet();
            return bookmarkNo > 0 && bookmarkNo <= bookmarkContainers.Count ? bookmarkContainers[bookmarkNo - 1] : null;
        }

        public bool MoveBookmark(BookmarkContainer target, float beat, out string error)
        {
            error = null;
            BookmarkContainerGet();
            if (target == null || !bookmarkContainers.Contains(target))
                error = "This bookmark no longer exists. Reopen Move.";
            else if (float.IsNaN(beat) || float.IsInfinity(beat) || beat < 0)
                error = "Beat must be a finite number greater than or equal to 0.";
            // The host's network protocol only supports its built-in action types.
            else if ((typeof(BeatmapActionContainer).GetField("ActionCreatedEvent", BindingFlags.Static | BindingFlags.NonPublic)
                ?.GetValue(null) as Delegate)?.GetInvocationList().Any(x => x.Target is MultiNetListener) == true)
                error = "Move is available in local editing only (United Mapping is active).";
            if (error != null) return false;
            if (target.Data.JsonTime == beat) return true;
            BeatmapActionContainer.AddAction(new BookmarkMoveAction(bookmarkManager, bookmarkRenderingController,
                BeatSaberSongContainer.Instance.Map, target.Data, target.Data.JsonTime, beat), true);
            return true;
        }

        public void BookmarkChange(int bookmarkNo)
        {
            var bookmarkContainer = GetBookmark(bookmarkNo);
            if (bookmarkContainer == null) return;
            if (Options.Instance.cameraMovementEnable && UI._bookmarkMenuUI?.CommandEditor != null) {
                UI._bookmarkMenuUI.OpenCommandEditor(bookmarkContainer);
                return;
            }
            PersistentUI.Instance.ShowInputBox("Mapper", "bookmark.update.dialog", (res) =>
            {
                if (string.IsNullOrEmpty(res) || string.IsNullOrWhiteSpace(res)) return;
                bookmarkContainer.Data.Name = res;
                bookmarkManager.BookmarksUpdated.Invoke();
                bookmarkContainer.UpdateUIText();
            }
            , null, bookmarkContainer.Data.Name);
        }
        public void BookmarkDelete(int bookmarkNo)
        {
            var target = GetBookmark(bookmarkNo);
            var map = BeatSaberSongContainer.Instance.Map;
            if (target == null) return;
            PersistentUI.Instance.ShowDialogBox("Mapper", "bookmark.delete", (res) =>
            {
                if (res == 0 && target != null && BeatSaberSongContainer.Instance.Map == map && bookmarkContainers.Contains(target))
                {
                    var bookmarkContainer = target;
                    Type type = bookmarkContainer.GetType();
                    MethodInfo method = type.GetMethod("HandleDeleteBookmark", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
                    method.Invoke(bookmarkContainer, new object[] { res });
                }
            }
            , PersistentUI.DialogBoxPresetType.YesNo);
        }
        public void BookmarkNew(string bookmarkName)
        {
            Type type = bookmarkManager.GetType();
            MethodInfo method;
            method = type.GetMethod("CreateNewBookmark", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
            method.Invoke(bookmarkManager, new object[2] { bookmarkName, null });
        }

        public void Start()
        {
            bookmarkManager = UnityEngine.Object.FindObjectOfType<BookmarkManager>();
            bookmarkRenderingController = UnityEngine.Object.FindObjectOfType<BookmarkRenderingController>();
            bookmarkManager.BookmarksUpdated += BookMarkChangeUpdate;
            BookMarkChangeUpdate();
        }
        public void OnDestroy()
        {
            bookmarkManager.BookmarksUpdated -= BookMarkChangeUpdate;
        }
    }
}
