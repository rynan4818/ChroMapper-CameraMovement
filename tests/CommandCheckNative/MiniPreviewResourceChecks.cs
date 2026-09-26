using System;
using System.Globalization;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Call inside UiChecks' existing graphics-enabled block, after PreviewContinuity:
// MiniPreviewResourceChecks.Run(check, preview);
// The supplied instance only identifies the product type. All tested resources are owned here.
internal static class MiniPreviewResourceChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string ValidJson = "{\"Movements\":[{\"StartPos\":{\"x\":\"0\",\"y\":\"1\",\"z\":\"-2\",\"FOV\":\"60\"}," +
        "\"EndPos\":{\"x\":\"1\",\"y\":\"1\",\"z\":\"-2\",\"FOV\":\"60\"},\"Duration\":\"2\",\"Delay\":\"0\"}]}";

    internal static void Run(Action<bool, string> check, object referencePreview)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        if (referencePreview == null) throw new ArgumentNullException(nameof(referencePreview));
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            throw new InvalidOperationException("Resource checks require the existing graphics-enabled UI fixture.");
        var culture = CultureInfo.CurrentCulture;
        float settingsFov = Settings.Instance.CameraFOV;
        GameObject imageObject = null;
        object preview = null, missingImagePreview = null;
        Material foreignMaterial = null;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var type = referencePreview.GetType();
            imageObject = new GameObject("Mini preview resource fixture", typeof(RectTransform), typeof(RawImage));
            var image = imageObject.GetComponent<RawImage>();
            preview = Create(type, image);
            Load(preview, ValidJson, 0, 2);
            var initial = new Resources(preview);
            Console.WriteLine("OBSERVE mini resources: ready=" + initial.Ready + "; image=" + image.enabled + "/" + (image.texture == initial.Texture) + "/" + (image.material == initial.Material) + "; size=" + initial.Texture.width + "x" + initial.Texture.height + "; depth=" + initial.Texture.depth + "; AA=" + initial.Texture.antiAliasing + "; aspect=" + initial.Camera.aspect);
            Check(check, initial.Ready && image.enabled && image.texture == initial.Texture && image.material == initial.Material &&
                initial.Texture.width == 656 && initial.Texture.height == 369 && (initial.Texture.depth == 24 || initial.Texture.depth == 32) && initial.Texture.antiAliasing == 1 &&
                Math.Abs(initial.Camera.aspect - 16f / 9f) < .000001f,
                "Load connects an allocated 656x369 texture with a valid depth buffer and owned display material to the image and camera");
            int excluded = (1 << CameraMovementController.mappingLayer) | (1 << CameraMovementController.bookmarkLinesLayer) |
                (1 << CameraMovementController.subCameraArrowSphereLayer);
            int uiLayer = LayerMask.NameToLayer("UI"); if (uiLayer >= 0) excluded |= 1 << uiLayer;
            Check(check, initial.Camera.clearFlags == CameraClearFlags.SolidColor && initial.Camera.backgroundColor == Color.black &&
                initial.Camera.nearClipPlane == .01f && initial.Camera.farClipPlane == 1000 &&
                (initial.Camera.cullingMask & excluded) == 0 && initial.Material.hideFlags == HideFlags.HideAndDontSave,
                "render creation retains clipping, clear color, excluded layers, and private material flags");
            Load(preview, ValidJson, 0, 2);
            var replacement = new Resources(preview);
            Check(check, replacement.Ready && replacement.DifferentFrom(initial) && initial.Released,
                "direct reload releases all old native resources and allocates distinct replacements");

            foreignMaterial = new Material(replacement.Material) { name = "Foreign fixture material" };
            image.material = foreignMaterial;
            Call(preview, "PauseForRefresh");
            Check(check, Empty(preview, image) && replacement.Released && image.material == foreignMaterial && foreignMaterial != null,
                "Pause releases owned resources while retaining a replacement material owned by the caller");
            Load(preview, ValidJson, 0, 2);
            var afterPause = new Resources(preview);
            Check(check, afterPause.Ready && image.material == afterPause.Material && image.material != foreignMaterial && foreignMaterial != null,
                "loading after Pause assigns a fresh owned material without destroying the caller's material");

            var failures = new[] {
                new { Name = "malformed JSON", Json = "]", From = 0d, To = 2d, Message = "cannot be previewed" },
                new { Name = "empty movements", Json = "{\"Movements\":[]}", From = 0d, To = 2d, Message = "cannot be previewed" },
                new { Name = "NaN endpoint", Json = ValidJson, From = 0d, To = double.NaN, Message = "No preview interval" },
                new { Name = "negative start", Json = ValidJson, From = -1d, To = 2d, Message = "No preview interval" },
                new { Name = "equal endpoints", Json = ValidJson, From = 2d, To = 2d, Message = "No preview interval" },
                new { Name = "float-collapsed interval", Json = ValidJson, From = 16777216d, To = 16777217d, Message = "No preview interval" },
                new { Name = "nonfinite FOV", Json = ValidJson.Replace("\"FOV\":\"60\"", "\"FOV\":\"NaN\""), From = 0d, To = 2d, Message = "non-finite value or invalid duration" },
                new { Name = "nonpositive duration plus delay", Json = ValidJson.Replace("\"Delay\":\"0\"", "\"Delay\":\"-2\""), From = 0d, To = 2d, Message = "non-finite value or invalid duration" }
            };
            foreach (var failure in failures)
            {
                Load(preview, ValidJson, 0, 2);
                var prior = new Resources(preview);
                Exception error = LoadError(preview, failure.Json, failure.From, failure.To);
                Check(check, error is InvalidOperationException && error.Message.Contains(failure.Message) &&
                    Empty(preview, image) && prior.Released && !(bool)Field(preview, "hasTimeline"),
                    failure.Name + " rejects before resource creation and releases the preceding preview");
                // The editor's error handler does this. Load's validation failure itself is not atomic cleanup of managed movement state.
                Call(preview, "Dispose");
            }
            Load(preview, ValidJson, 0, 2);
            var recovered = new Resources(preview);
            Check(check, recovered.Ready && image.enabled && image.texture == recovered.Texture && image.material == recovered.Material,
                "valid Load can recreate native resources after all rejected loads");

            // A missing image fails immediately after the real display material allocation.
            // Characterize the current partial state; resource ownership remains with Dispose/the caller's catch.
            missingImagePreview = Create(type, null);
            Exception missingImageError = LoadError(missingImagePreview, ValidJson, 0, 2);
            var partial = new Resources(missingImagePreview);
            Check(check, missingImageError is NullReferenceException && partial.Material != null && partial.Camera == null && partial.Texture == null,
                "an image assignment failure leaves its allocated display material available for caller cleanup");
            Call(missingImagePreview, "Dispose");
            Check(check, Field(missingImagePreview, "displayMaterial") == null && Field(missingImagePreview, "movement") == null && partial.Released,
                "Dispose releases a material from a partially created preview");

            Call(preview, "Dispose"); Call(preview, "Dispose"); Call(preview, "Tick", Vector3.zero); Call(preview, "Restart", Vector3.zero);
            Check(check, Empty(preview, image) && Field(preview, "movement") == null && recovered.Released && Settings.Instance.CameraFOV == settingsFov,
                "repeated cleanup and inactive playback calls keep resources detached and preserve global FOV");
        }
        finally
        {
            try { if (missingImagePreview != null) Call(missingImagePreview, "Dispose"); }
            finally
            {
                try { if (preview != null) Call(preview, "Dispose"); }
                finally
                {
                    try { Destroy(foreignMaterial); }
                    finally
                    {
                        try { Destroy(imageObject); }
                        finally
                        {
                            try { Settings.Instance.CameraFOV = settingsFov; }
                            finally { CultureInfo.CurrentCulture = culture; }
                        }
                    }
                }
            }
        }
    }

    private static void Check(Action<bool, string> check, bool value, string message) => check(value, "Mini preview resources: " + message);
    private static object Create(Type type, RawImage image) => type.GetConstructor(Flags, null, new[] { typeof(RawImage) }, null).Invoke(new object[] { image });
    private static object Field(object target, string name) => target.GetType().GetField(name, Flags).GetValue(target);
    private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Flags).Invoke(target, args);
    private static void Load(object preview, string json, double from, double to) => Call(preview, "Load", json, from, to);
    private static Exception LoadError(object preview, string json, double from, double to)
    {
        try { Load(preview, json, from, to); return null; }
        catch (TargetInvocationException error) { return error.InnerException; }
    }
    private static bool Empty(object preview, RawImage image) => Field(preview, "camera") == null && Field(preview, "texture") == null &&
        Field(preview, "displayMaterial") == null && image.texture == null && !image.enabled;
    private static void Destroy(Object value)
    {
        if (value == null) return;
        if (Application.isPlaying) Object.Destroy(value); else Object.DestroyImmediate(value);
    }
    private sealed class Resources
    {
        internal readonly Camera Camera;
        internal readonly RenderTexture Texture;
        internal readonly Material Material;
        internal Resources(object preview)
        { Camera = (Camera)Field(preview, "camera"); Texture = (RenderTexture)Field(preview, "texture"); Material = (Material)Field(preview, "displayMaterial"); }
        internal bool Ready => Camera != null && Texture != null && Material != null && Texture.IsCreated() && Camera.targetTexture == Texture;
        internal bool DifferentFrom(Resources other) => !ReferenceEquals(Camera, other.Camera) && !ReferenceEquals(Texture, other.Texture) && !ReferenceEquals(Material, other.Material);
        // Unity's play mode defers native destruction until the end of the frame.
        // In that mode assert immediate detach/RenderTexture.Release; edit-mode checks also require destruction.
        internal bool Released => Application.isPlaying
            ? (Camera == null || (!Camera.enabled && Camera.targetTexture == null)) && (Texture == null || !Texture.IsCreated())
            : Camera == null && Texture == null && Material == null;
    }
}
