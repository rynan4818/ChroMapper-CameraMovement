using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Util;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class SceneResourceScopeChecks
{
    private const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static bool OptionsLoad(ref MovementPlayerOptions __result) { __result = new MovementPlayerOptions(); return false; }
    public static IEnumerator Run(string[] args)
    {
        int count = 0; void Check(bool ok, string message) { count++; if (!ok) throw new Exception("Scene resources: " + message); }
        var allObjects = new List<GameObject>(); var allMaterials = new List<Material>();
        GameObject Go(string name) { var go = new GameObject(name); go.SetActive(false); allObjects.Add(go); return go; }
        Material Mat() { var material = new Material(Shader.Find("Sprites/Default")); allMaterials.Add(material); return material; }
        var saved = typeof(CameraMovementController).GetFields(Flags).Where(f => f.IsStatic && !f.IsLiteral && !f.IsInitOnly).ToDictionary(f => f, f => f.GetValue(null));
        var optionField = typeof(Options).GetField("instance", Flags); var originalOptions = optionField.GetValue(null);
        var harmony = new Harmony("CameraMovement.Tests.SceneResources");
        var scope = new SceneResourceScope();
        try
        {
            var host = Go("Owned host with foreign resources");
            var originalChild = Go("Owned layer child"); originalChild.transform.SetParent(host.transform);
            var changedChild = Go("Owned externally changed layer"); changedChild.transform.SetParent(host.transform);
            host.layer = 8; originalChild.layer = 9; changedChild.layer = 10;
            scope.SetLayer(host, 11); changedChild.layer = 12;
            var ownedObject = scope.Own(Go("Owned disposable object"));
            var ownedComponent = scope.Own(host.AddComponent<BoxCollider>());
            var material = scope.Own(Mat()); scope.Own(material);
            var foreignMaterial = Mat();
            var renderer = ownedObject.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            Check(ReferenceEquals(renderer.sharedMaterial, material), "registered material is the actual rendered instance");

            var audio = Go("Owned audio").AddComponent<AudioTimeSyncController>();
            var existing = Go("Owned foreign track A").AddComponent<Track>();
            var track = scope.Own(Go("Owned plugin track")).AddComponent<Track>();
            var later = Go("Owned foreign track B").AddComponent<Track>();
            var field = typeof(AudioTimeSyncController).GetField("otherTracks", Flags);
            field.SetValue(audio, new[] { existing });
            scope.AttachTrack(audio, track); scope.AttachTrack(audio, track);
            Check(((Track[])field.GetValue(audio)).SequenceEqual(new[] { existing, track }), "track attached once");
            field.SetValue(audio, new[] { existing, track, later });
            int cleanups = 0;
            scope.AddCleanup(() => cleanups++);
            scope.Dispose(); scope.Dispose();
            Check(cleanups == 1, "repeated dispose runs each cleanup once");
            Check(((Track[])field.GetValue(audio)).SequenceEqual(new[] { existing, later }), "owned track removal preserves later foreign additions");
            Check(host.layer == 8 && originalChild.layer == 9 && changedChild.layer == 12, "layer restoration preserves another writer's change");
            yield return null; yield return null;
            Check(ownedObject == null && ownedComponent == null && material == null && track == null, "owned object component material and track destroyed");
            Check(host != null && existing != null && later != null && foreignMaterial != null, "foreign resources remain alive");
            var late = Mat(); bool rejected = false;
            try { scope.Own(late); } catch (ObjectDisposedException) { rejected = true; }
            yield return null;
            Check(rejected && late == null, "late registration is rejected and cleaned");
            scope.AddCleanup(() => cleanups++);
            Check(cleanups == 2, "late cleanup is not lost");

            foreach (var f in saved.Keys) f.SetValue(null, null);
            optionField.SetValue(null, new Options());
            harmony.Patch(typeof(MovementPlayerOptions).GetMethod("SettingLoad"), new HarmonyMethod(typeof(SceneResourceScopeChecks), nameof(OptionsLoad)));
            var root = Go("Owned partially initialized runtime");
            var owner = root.AddComponent<CameraMovementController>();
            var start = (IEnumerator)typeof(CameraMovementController).GetMethod("Start", Flags).Invoke(owner, null);
            Exception failure = null;
            try { start.MoveNext(); } catch (Exception error) { failure = error; }
            var parts = new[] { CameraMovementController.avatarHead, CameraMovementController.avatarArm, CameraMovementController.avatarLeg,
                CameraMovementController.avatarBody, CameraMovementController.avatarHair };
            allObjects.AddRange(parts.Where(part => part != null));
            Check(failure != null && parts.All(part => part != null) && CameraMovementController.bookmarkLines == null,
                "partial native Start reaches avatar creation before missing host template");
            Check(!owner.CanUseRuntime, "failed native Start automatically ends runtime ownership");
            owner.ShutdownPluginRuntimeState(true);
            yield return null; yield return null;
            Check(parts.All(part => part == null) && root.GetComponents<DefaultCameraController>().Length == 0 &&
                root.GetComponents<PlusCameraController>().Length == 0 && root.GetComponents<OrbitCameraController>().Length == 0,
                "partial startup shutdown releases parts and attached camera controllers");
            owner.ShutdownPluginRuntimeState(true);
            Check(root != null && !owner.CanUseRuntime, "partial repeated shutdown keeps caller object and ends ownership");
            Console.WriteLine("PASS scene resource scope checks=" + count);
        }
        finally
        {
            scope.Dispose(); harmony.UnpatchSelf();
            foreach (var go in allObjects) if (go != null) Object.DestroyImmediate(go);
            foreach (var material in allMaterials) if (material != null) Object.DestroyImmediate(material);
            foreach (var value in saved) value.Key.SetValue(null, value.Value);
            optionField.SetValue(null, originalOptions);
        }
    }
}
