using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ChroMapper_CameraMovement.Controller
{
    internal static class BookmarkHostAccess
    {
        internal static List<BookmarkContainer> GetContainers(BookmarkManager manager)
        {
            Type type = manager.GetType();
            FieldInfo field = type.GetField("bookmarkContainers", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
            return (List<BookmarkContainer>)(field.GetValue(manager));
        }

        internal static void RefreshGrid(BookmarkRenderingController rendering)
        {
            Type type = rendering.GetType();
            MethodInfo method = type.GetMethod("RefreshBookmarkGridLine", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
            method.Invoke(rendering, new object[] { null });
        }

        internal static void Create(BookmarkManager manager, string name)
        {
            Type type = manager.GetType();
            MethodInfo method;
            method = type.GetMethod("CreateNewBookmark", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
            method.Invoke(manager, new object[2] { name, null });
        }

        internal static void Delete(BookmarkContainer container, int index)
        {
            Type type = container.GetType();
            MethodInfo method = type.GetMethod("HandleDeleteBookmark", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance);
            method.Invoke(container, new object[] { index });
        }

        internal static bool HasNetworkListener()
        {
            return (typeof(BeatmapActionContainer).GetField("ActionCreatedEvent", BindingFlags.Static | BindingFlags.NonPublic)
                ?.GetValue(null) as Delegate)?.GetInvocationList().Any(x => x.Target is MultiNetListener) == true;
        }
    }
}
