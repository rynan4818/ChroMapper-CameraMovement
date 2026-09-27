using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

internal static class BookmarkOverlayLifetimeChecks
{
    private static List<Camera> stack;
    private static bool Stack(ref List<Camera> __result) { __result = stack; return false; }
    public static IEnumerator Run(string[] args)
    {
        int count = 0; void Check(bool ok, string message) { count++; if (!ok) throw new Exception("Bookmark overlay: " + message); }
        var harmony = new Harmony("CameraMovement.Tests.BookmarkOverlay");
        var objects = new List<GameObject>();
        GameObject Owned(string name, bool active = false) { var go = new GameObject(name); go.SetActive(active); objects.Add(go); return go; }
        try
        {
            harmony.Patch(typeof(UniversalAdditionalCameraData).GetProperty("cameraStack").GetGetMethod(),
                new HarmonyMethod(typeof(BookmarkOverlayLifetimeChecks), nameof(Stack)));
            foreach (int mode in new[] { 0, 1, 2 })
            {
                var host = Owned("Owned overlay host");
                var hostCamera = host.AddComponent<Camera>(); hostCamera.enabled = false;
                int bit = 1 << 26; hostCamera.cullingMask = mode == 1 ? 1 : 1 | bit;
                int initialMask = hostCamera.cullingMask;
                var other = Owned("Owned foreign overlay").AddComponent<Camera>(); other.enabled = false;
                stack = new List<Camera> { other };
                var root = Owned("Owned overlay controller");
                var canvas = root.AddComponent<Canvas>();
                var controller = root.AddComponent<BookmarkLinesRenderingOrderController>();
                controller.effectingCanvas = canvas; controller.bookmarkLines = root; controller.cm_MapEditorCamera = host;
                controller.BookmakLinesCameraINIT(true);
                var overlay = controller.bookmarkLinesCamera;
                Check(overlay != null && stack.Count == 2 && stack[0] == other && stack[1] == overlay, "owned overlay added alongside foreign camera: " + mode);
                controller.BookmakLinesCameraINIT(true);
                Check(stack.Count == 2, "repeat setup does not add duplicate: " + mode);
                controller.BookmakLinesCameraINIT(false);
                Check(!overlay.gameObject.activeSelf && (hostCamera.cullingMask & bit) != 0, "toggle hides overlay and restores main visibility: " + mode);
                controller.BookmakLinesCameraINIT(true);
                hostCamera.cullingMask |= 1 << 10;
                root.SetActive(true);
                yield return null;
                if (mode == 2) Object.Destroy(host);
                Object.Destroy(root);
                yield return null; yield return null;
                Check(overlay == null && stack.Count == 1 && stack[0] == other, "destroy removes only owned overlay and releases camera: " + mode);
                if (mode != 2)
                    Check((hostCamera.cullingMask & bit) == (initialMask & bit) && (hostCamera.cullingMask & (1 << 10)) != 0,
                        "destroy restores owned culling bit without changing foreign bit: " + mode);
            }
            Console.WriteLine("PASS bookmark overlay lifetime checks=" + count);
        }
        finally
        {
            foreach (var go in objects) if (go != null) Object.DestroyImmediate(go);
            stack = null; harmony.UnpatchSelf();
        }
    }
}
