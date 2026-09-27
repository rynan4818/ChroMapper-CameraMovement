using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using HarmonyLib;
using UniGLTF;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class ModelCoordinatorChecks
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static TaskCompletionSource<bool> vrmTask, recordTask;
    private static int vrmReads, recordReads;
    private static GameObject requestedAvatar, requestedSaber;
    private static bool VrmRead(ref Task __result) { vrmReads++; __result = vrmTask.Task; return false; }
    private static bool RecordRead(GameObject avatarModel, GameObject saberModel, ref Task __result)
    { recordReads++; requestedAvatar = avatarModel; requestedSaber = saberModel; __result = recordTask.Task; return false; }
    private static bool Pose() => false;
    private static bool Faults(IEnumerator routine) { try { routine.MoveNext(); return false; } catch (AggregateException) { return true; } }
    public static IEnumerator Run(string[] args)
    {
        int count = 0; void Check(bool ok, string message) { count++; if (!ok) throw new Exception("Model coordinator: " + message); }
        var saved = new Dictionary<FieldInfo, object>();
        void Set(Type type, string name, object value) { var f = type.GetField(name, Flags); saved.Add(f, f.GetValue(null)); f.SetValue(null, value); }
        var root = new GameObject("Owned coordinator"); root.SetActive(false);
        var models = new List<GameObject>();
        RuntimeGltfInstance Model() { var go = new GameObject("Owned coordinator VRM"); models.Add(go); return go.AddComponent<RuntimeGltfInstance>(); }
        var oldVrm = VRMAvatarController.avatar;
        var harmony = new Harmony("CameraMovement.Tests.ModelCoordinator");
        string path = Path.Combine(args[0], "coordinator.vrm");
        File.WriteAllText(path, "controlled VRM reader");
        CameraMovementController owner = null;
        try
        {
            Set(typeof(Options), "instance", new Options { avatarFileName = path, avatar = true, customAvatar = true, cameraMovementEnable = true, movementPlayer = true });
            Set(typeof(CameraMovementController), "vrmAvatarController", new VRMAvatarController());
            Set(typeof(CameraMovementController), "movementPlayerController", new MovementPlayerController());
            Set(typeof(CameraMovementController), "movementPlayerOptions", new MovementPlayerOptions { movementFileName = path + ".movement" });
            Set(typeof(CameraMovementController), "avatarModel", null); Set(typeof(CameraMovementController), "saberModel", null);
            Set(typeof(CameraMovementController), "atsc", null);
            VRMAvatarController.avatar = null;
            owner = root.AddComponent<CameraMovementController>();
            harmony.Patch(typeof(VRMAvatarController).GetMethod("LoadModelAsync", Type.EmptyTypes), new HarmonyMethod(typeof(ModelCoordinatorChecks), nameof(VrmRead)));
            harmony.Patch(typeof(MovementPlayerController).GetMethod("SetMovementDataAsync", new[] { typeof(GameObject), typeof(GameObject) }), new HarmonyMethod(typeof(ModelCoordinatorChecks), nameof(RecordRead)));
            harmony.Patch(typeof(VRMAvatarController).GetMethod("SetDefaultTransform"), new HarmonyMethod(typeof(ModelCoordinatorChecks), nameof(Pose)));
            harmony.Patch(typeof(VRMAvatarController).GetMethod("AvatarTransformSet"), new HarmonyMethod(typeof(ModelCoordinatorChecks), nameof(Pose)));

            vrmTask = new TaskCompletionSource<bool>();
            var load = owner.VRMAvatarLoadAsync();
            Check(load.MoveNext() && owner.vrmAvatarLoad == 1, "VRM waits for reader");
            vrmTask.SetException(new IOException("expected VRM failure"));
            Check(Faults(load) && owner.vrmAvatarLoad == 0 && owner.currentAvatarFile == "", "VRM fault releases busy without caching path");
            vrmTask = new TaskCompletionSource<bool>(); load = owner.VRMAvatarLoadAsync();
            Check(load.MoveNext() && !owner.VRMAvatarLoadAsync().MoveNext(), "VRM retry rejects duplicate");
            vrmTask.SetResult(true);
            Check(!load.MoveNext() && owner.vrmAvatarLoad == 0 && owner.currentAvatarFile == "", "empty VRM result is not cached");
            vrmTask = new TaskCompletionSource<bool>(); load = owner.VRMAvatarLoadAsync(); load.MoveNext();
            var loaded = Model(); VRMAvatarController.avatar = loaded; vrmTask.SetResult(true);
            Check(!load.MoveNext() && owner.vrmAvatarLoad == 2 && owner.currentAvatarFile == path, "successful VRM records path");
            int reads = vrmReads;
            Check(!owner.VRMAvatarLoadAsync().MoveNext() && vrmReads == reads, "ready VRM reuses model");

            owner.currentAvatarFile = "";
            vrmTask = new TaskCompletionSource<bool>(); var oldTask = vrmTask; var oldLoad = owner.VRMAvatarLoadAsync(); oldLoad.MoveNext();
            owner.ShutdownPluginRuntimeState(false);
            vrmTask = new TaskCompletionSource<bool>(); var next = owner.VRMAvatarLoadAsync(); next.MoveNext();
            oldTask.SetException(new IOException("expected obsolete VRM failure"));
            Check(!oldLoad.MoveNext() && owner.vrmAvatarLoad == 1, "old VRM failure preserves newer busy");
            vrmTask.SetResult(true); next.MoveNext();
            Check(owner.vrmAvatarLoad == 2, "new VRM request completes after old failure");
            Options.Instance.avatar = false;
            Check(!owner.VRMAvatarLoadAsync().MoveNext() && !loaded.gameObject.activeSelf, "hidden VRM has no new reader request");
            Options.Instance.avatar = true;

            recordReads = 0; owner.vrmAvatarLoad = 1;
            var movement = owner.MovementPlayerLoad();
            Check(movement.MoveNext() && owner.movementPlayerLoadActive && recordReads == 0, "Recorder waits for model completion");
            Check(!owner.MovementPlayerLoad().MoveNext(), "Recorder duplicate is rejected while waiting");
            owner.ShutdownPluginRuntimeState(false);
            Check(!movement.MoveNext() && !owner.movementPlayerLoadActive && recordReads == 0, "cancel releases model wait without starting reader");

            var normal = new GameObject("Owned coordinator avatar"); models.Add(normal); CameraMovementController.avatarModel = normal;
            var saber = new GameObject("Owned coordinator saber"); models.Add(saber); CameraMovementController.saberModel = saber;
            owner.customAvatarLoad = 2; owner.customSaberLoad = 2;
            recordTask = new TaskCompletionSource<bool>(); movement = owner.MovementPlayerLoad();
            Check(movement.MoveNext() && recordReads == 1 && requestedAvatar == normal && requestedSaber == saber, "Recorder selects the ready model pair");
            recordTask.SetException(new IOException("expected Recorder failure"));
            Check(Faults(movement) && !owner.movementPlayerLoadActive, "Recorder exception releases busy");
            recordTask = new TaskCompletionSource<bool>(); movement = owner.MovementPlayerLoad(); movement.MoveNext(); recordTask.SetResult(true);
            Check(!movement.MoveNext() && !owner.movementPlayerLoadActive, "Recorder retries and finishes without a clock during partial setup");

            recordTask = new TaskCompletionSource<bool>(); var oldRecordTask = recordTask;
            var oldMovement = owner.MovementPlayerLoad(); oldMovement.MoveNext(); owner.ShutdownPluginRuntimeState(false);
            recordTask = new TaskCompletionSource<bool>(); var newestMovement = owner.MovementPlayerLoad(); newestMovement.MoveNext();
            oldRecordTask.SetException(new IOException("expected obsolete Recorder failure"));
            Check(!oldMovement.MoveNext() && owner.movementPlayerLoadActive, "old Recorder failure preserves newer busy");
            recordTask.SetResult(true); newestMovement.MoveNext();
            Check(!owner.movementPlayerLoadActive, "new Recorder completes after cancellation");
            recordTask = new TaskCompletionSource<bool>(); movement = owner.MovementPlayerLoad(); movement.MoveNext();
            Options.Instance.movementPlayer = false; recordTask.SetResult(true);
            Check(!movement.MoveNext() && !owner.movementPlayerLoadActive && !CameraMovementController.movementPlayerController._init,
                "Recorder disabled during read cannot remain ready");
            owner.ShutdownPluginRuntimeState(true);
            Check(!owner.VRMAvatarLoadAsync().MoveNext() && !owner.MovementPlayerLoad().MoveNext(), "disposed coordinator cannot start async models");
            Console.WriteLine("PASS model coordinator checks=" + count);
        }
        finally
        {
            owner?.ShutdownPluginRuntimeState(true);
            harmony.UnpatchSelf();
            Object.DestroyImmediate(root); foreach (var model in models) if (model != null) Object.DestroyImmediate(model);
            foreach (var item in saved) item.Key.SetValue(null, item.Value);
            VRMAvatarController.avatar = oldVrm;
            if (File.Exists(path)) File.Delete(path);
        }
        yield break;
    }
}
