using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class SceneGeometryChecks
{
    private const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public static IEnumerator Run(string[] args)
    {
        int count = 0; void Check(bool ok, string message) { count++; if (!ok) throw new Exception("Scene geometry: " + message); }
        var optionField = typeof(Options).GetField("instance", Flags); var options = optionField.GetValue(null);
        var saved = typeof(CameraMovementController).GetFields(Flags).Where(f => f.IsStatic && !f.IsLiteral && !f.IsInitOnly).ToDictionary(f => f, f => f.GetValue(null));
        var allObjects = new List<GameObject>(); var allMaterials = new List<Material>();
        try
        {
            foreach (var field in saved.Keys) field.SetValue(null, null);
            foreach (int mode in new[] { 0, 1, 2 })
            {
                optionField.SetValue(null, new Options { subCameraNoUI = mode > 0, layoutCameraNoUI = mode == 2, subCameraModelTrailTime = 3.5f });
                var root = new GameObject("Owned geometry controller"); root.SetActive(false); allObjects.Add(root);
                var owner = root.AddComponent<CameraMovementController>();
                typeof(CameraMovementController).GetMethod("CreateSimpleAvatar", Flags).Invoke(owner, null);
                var parts = new[] { CameraMovementController.avatarHead, CameraMovementController.avatarArm, CameraMovementController.avatarBody,
                    CameraMovementController.avatarLeg, CameraMovementController.avatarHair };
                allObjects.AddRange(parts);
                Check(parts.All(part => part != null && !part.activeSelf && part.layer == 25), "five inactive avatar parts on layer 25: " + mode);
                Check(parts.All(part => part.GetComponent<Collider>() != null), "existing primitive colliders retained: " + mode);
                typeof(CameraMovementController).GetMethod("CreatePreviewCameras", Flags).Invoke(owner, null);
                var sub = CameraMovementController.subCamera; var layout = CameraMovementController.layoutCamera;
                var arrow = CameraMovementController.subCameraArrow; var trail = CameraMovementController.subCameraArrowTrail;
                allObjects.Add(sub.gameObject); allObjects.Add(layout.gameObject);
                Check(sub.name == "Preview Camera" && layout.name == "Sub Camera" && !sub.gameObject.activeSelf && !layout.gameObject.activeSelf &&
                    sub.clearFlags == CameraClearFlags.SolidColor && layout.clearFlags == CameraClearFlags.SolidColor, "camera identity activity and clear flags: " + mode);
                int hidden = (1 << 11) | (1 << 26) | (1 << 27);
                Check(sub.cullingMask == (mode > 0 ? ~hidden : -1) && layout.cullingMask == (mode == 2 ? ~hidden : -1), "camera visibility masks: " + mode);
                Check(arrow.transform.parent == sub.transform && !arrow.activeSelf && arrow.transform.childCount == 3 &&
                    arrow.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == 27), "arrow hierarchy and layer: " + mode);
                Check(!trail.enabled && trail.startWidth == .1f && trail.endWidth == .02f && trail.time == 3.5f, "trail settings: " + mode);
                var materials = arrow.GetComponentsInChildren<Renderer>(true).Select(renderer => renderer.sharedMaterial).ToArray();
                allMaterials.AddRange(materials);
                Check(materials.Length == 4 && materials.Distinct().Count() == 4 && materials.All(material => material != null && material.shader.name == "Sprites/Default"),
                    "four independent arrow materials: " + mode);
                owner.ShutdownPluginRuntimeState(true);
                yield return null; yield return null;
                Check(parts.All(part => part != null) && sub != null && layout != null && materials.All(material => material != null),
                    "observed original shutdown leaves generated geometry and materials: " + mode);
                foreach (var item in allObjects) if (item != null && item != root) Object.DestroyImmediate(item);
                foreach (var material in allMaterials) if (material != null) Object.DestroyImmediate(material);
            }
            Console.WriteLine("PASS scene geometry checks=" + count);
        }
        finally
        {
            foreach (var item in allObjects) if (item != null) Object.DestroyImmediate(item);
            foreach (var material in allMaterials) if (material != null) Object.DestroyImmediate(material);
            foreach (var item in saved) item.Key.SetValue(null, item.Value);
            optionField.SetValue(null, options);
        }
    }
}
