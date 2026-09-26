using System;
using ChroMapper_CameraMovement.Util;
using ChroMapper_CameraMovement.CameraPlus;
using ChroMapper_CameraMovement.Configuration;
using UnityEngine;
using UnityEngine.UI;

namespace ChroMapper_CameraMovement.Component
{
    internal sealed class CommandMiniPreview : IDisposable
    {
        private readonly RawImage image;
        private Camera camera;
        private RenderTexture texture;
        private Material displayMaterial;
        private static Shader displayShader;
        private CameraMovement movement;
        private float start, end, clock, previous, initialFov;
        private bool hasTimeline;
        private double timelineFrom, timelineTo;
        internal CommandMiniPreview(RawImage image) { this.image = image; }
        internal void Load(string json, double from, double to)
        {
            using (ScriptMapperDiagnosticTrace.Stage("preview load jsonChars=" + (json == null ? 0 : json.Length) + " from=" + from + " to=" + to)) {
            bool resume = hasTimeline && from == timelineFrom && to == timelineTo;
            float resumeClock = clock, resumeFov = initialFov;
            Dispose();
            movement = new CameraMovement();
            if (!movement.data.LoadFromJson(json, false) || movement.data.Movements.Count == 0)
                throw new InvalidOperationException("The generated camera script cannot be previewed.");
            start = (float)from; end = (float)to;
            if (float.IsNaN(start) || float.IsInfinity(start) || float.IsNaN(end) || float.IsInfinity(end) || start < 0 || end <= start)
                throw new InvalidOperationException("No preview interval.");
            foreach (var m in movement.data.Movements) {
                if (!Finite(m.StartPos) || !Finite(m.EndPos) || !Finite(m.StartRot) || !Finite(m.EndRot) ||
                    !Finite(m.StartHeadOffset) || !Finite(m.EndHeadOffset) || !Finite(m.StartFOV) || !Finite(m.EndFOV) ||
                    !Finite(m.Duration) || !Finite(m.Delay) || m.Duration + m.Delay <= 0)
                    throw new InvalidOperationException("The generated script contains a non-finite value or invalid duration.");
            }
            CreateRenderResources();
            initialFov = resume ? resumeFov : Settings.Instance.CameraFOV;
            movement.dataLoaded = true; previous = float.PositiveInfinity;
            clock = resume ? resumeClock : Time.realtimeSinceStartup;
            timelineFrom = from; timelineTo = to; hasTimeline = true;
            }
        }
        private void CreateRenderResources()
        {
            displayMaterial = CreateDisplayMaterial();
            image.material = displayMaterial;
            camera = new GameObject("Command Mini Preview Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            camera.nearClipPlane = 0.01f; camera.farClipPlane = 1000;
            camera.cullingMask &= ~(1 << CameraMovementController.mappingLayer);
            camera.cullingMask &= ~(1 << CameraMovementController.bookmarkLinesLayer);
            camera.cullingMask &= ~(1 << CameraMovementController.subCameraArrowSphereLayer);
            var uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0) camera.cullingMask &= ~(1 << uiLayer);
            texture = new RenderTexture(656, 369, 24) { name = "Command Mini Preview", antiAliasing = 1 };
            texture.Create(); camera.targetTexture = texture; camera.aspect = 16f / 9f;
            image.texture = texture; image.enabled = true;
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        private static Material CreateDisplayMaterial()
        {
            if (displayShader == null) {
                const string resource = "ChroMapper_CameraMovement.Resources.commandpreview.shaders";
                using (var stream = typeof(CommandMiniPreview).Assembly.GetManifestResourceStream(resource)) {
                    if (stream == null) throw new InvalidOperationException("The command preview shader resource is missing.");
                    var bundle = AssetBundle.LoadFromStream(stream);
                    if (bundle == null) throw new InvalidOperationException("The command preview shader could not be loaded.");
                    try { displayShader = bundle.LoadAsset<Shader>("Assets/PreviewShaderBuild/CommandPreviewOpaque.shader"); }
                    finally { bundle.Unload(false); }
                }
            }
            if (displayShader == null || !displayShader.isSupported)
                throw new InvalidOperationException("The command preview shader is not supported by this graphics device.");
            // Some avatar shaders output RGB with zero alpha. A camera image is already composited;
            // applying that alpha again in the UI would reveal the grey panel instead of the avatar.
            return new Material(displayShader) { name = "Command Preview Display", hideFlags = HideFlags.HideAndDontSave };
        }
        internal void Tick(Vector3 head)
        {
            if (camera == null || movement == null) return;
            float time = start + (Time.realtimeSinceStartup - clock) % (end - start);
            UpdateAt(time, head);
        }
        internal void Restart(Vector3 head)
        {
            if (camera == null || movement == null) return;
            clock = Time.realtimeSinceStartup;
            previous = float.PositiveInfinity;
            UpdateAt(start, head);
        }
        private void UpdateAt(float time, Vector3 head)
        {
            if (time < previous) {
                ScriptMapperDiagnosticTrace.Write("preview seek seconds=" + time);
                movement.MovementPositionReset(); movement.NowFOV = initialFov;
                movement.SetCullingMask(); movement.beforeAvatarLayer = !movement.avatarLayer;
            }
            previous = time;
            movement.CameraUpdate(time, null, camera, head, false);
        }
        public void Dispose()
        {
            ScriptMapperDiagnosticTrace.Write("preview dispose");
            ReleaseResources();
            hasTimeline = false;
        }
        // Replacing the draft must release the old image without restarting the same loop.
        internal void PauseForRefresh() => ReleaseResources();
        private void ReleaseResources()
        {
            if (image != null) {
                image.texture = null; image.enabled = false;
                if (displayMaterial != null && image.material == displayMaterial) image.material = null;
            }
            if (camera != null) { camera.enabled = false; camera.targetTexture = null; Destroy(camera.gameObject); }
            if (texture != null) { texture.Release(); Destroy(texture); }
            if (displayMaterial != null) Destroy(displayMaterial);
            displayMaterial = null;
            camera = null; texture = null; movement = null;
        }
        private static void Destroy(UnityEngine.Object obj)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj); else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
