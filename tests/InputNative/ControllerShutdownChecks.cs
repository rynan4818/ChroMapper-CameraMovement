using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.UserInterface;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

internal static class ControllerShutdownChecks
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int stops;
    private static bool StopSpy() { stops++; return false; }
    private static bool CursorSpy() => false;
    public static IEnumerator Run(string[] args)
    {
        int count = 0;
        void Check(bool value, string message) { count++; if (!value) throw new Exception("Controller shutdown: " + message); }
        var saved = new Dictionary<FieldInfo, object>();
        void Set(Type type, string name, object value) {
            var field = type.GetField(name, Flags); saved.Add(field, field.GetValue(null)); field.SetValue(null, value);
        }
        var root = new GameObject("Owned partial controller"); root.SetActive(false);
        float fov = Settings.Instance.CameraFOV;
        var harmony = new Harmony("CameraMovement.Tests.ControllerShutdown");
        try
        {
            Set(typeof(Options), "instance", new Options { cameraMovementEnable = true });
            foreach (var field in typeof(CameraMovementController).GetFields(Flags).Where(f => f.IsStatic && !f.IsLiteral && !f.IsInitOnly))
                Set(typeof(CameraMovementController), field.Name, null);
            Set(typeof(UI), "_inputSettingsMenu", null); Set(typeof(UI), "_bookmarkMenuUI", null);
            foreach (string name in new[] { "currentInputTextInput", "focusMoveList", "inputFocusMoveActive", "inputRoundActive", "inputEndEdit", "inputSelect", "textInputLockActive", "<keyDisable>k__BackingField" })
            {
                var field = typeof(UI).GetField(name, Flags);
                saved.Add(field, field.GetValue(null));
            }
            harmony.Patch(typeof(ScriptMapperController).GetMethod("Shutdown"), new HarmonyMethod(typeof(ControllerShutdownChecks), nameof(StopSpy)));
            harmony.Patch(typeof(UI).GetMethod("SetLockState"), new HarmonyMethod(typeof(ControllerShutdownChecks), nameof(CursorSpy)));
            var controller = root.AddComponent<CameraMovementController>();
            CameraMovementController.defaultCamera = root.AddComponent<DefaultCameraController>();
            CameraMovementController.plusCamera = root.AddComponent<PlusCameraController>();
            CameraMovementController.orbitCamera = root.AddComponent<OrbitCameraController>();
            controller.ShutdownPluginRuntimeState(false);
            Check(!controller.SubCameraRectEnableGet(), "partly initialized shutdown accepts missing actions");
            controller.SubCameraRectEnable(true); controller.SubCameraRectDisable();
            Check(controller.subCameraRectPos, "subrect helpers accept missing action");
            var action = new InputAction("owned shutdown key", InputActionType.Button, "<Keyboard>/f8");
            CameraMovementController.previewAction = action; action.Enable();
            var camera = new GameObject("Owned dying camera");
            CameraMovementController.cm_MapEditorCamera = camera;
            controller.previewMode = true;
            controller.previewEve = (true, false, true, false, true, false, Vector3.one, Quaternion.identity, 55f);
            Object.DestroyImmediate(camera);
            controller.ShutdownPluginRuntimeState(false);
            Check(!controller.previewMode && Options.Instance.movement && Options.Instance.bookmarkLines &&
                Settings.Instance.CameraFOV == 55f, "destroyed main camera does not prevent preview option restoration");
            Check(!action.enabled && ReferenceEquals(CameraMovementController.previewAction, action), "disable preserves reusable action");
            controller.ShutdownPluginRuntimeState(true);
            Check(CameraMovementController.previewAction == null, "final shutdown disposes action");
            controller.ShutdownPluginRuntimeState(true);
            Check(CameraMovementController.previewAction == null, "repeated final shutdown remains safe");
            typeof(CameraMovementController).GetMethod("OnDestroy", Flags).Invoke(controller, null);
            Check(stops == 3, "OnDestroy and repeated disposal do not rerun shared shutdown");
            CameraMovementController.defaultCamera.Deactivate();
            CameraMovementController.plusCamera.Deactivate();
            CameraMovementController.orbitCamera.Deactivate();
            Check(true, "deactivate accepts peers with disposed actions");
            var first = root.AddComponent<CameraMovementController>();
            Check(first.BeginRuntime() && first.CanUseRuntime, "first scene claims runtime");
            var firstAction = new InputAction("owned first scene", InputActionType.Button);
            firstAction.Enable(); CameraMovementController.previewAction = firstAction;
            first._bookmarkController = new BookmarkController();
            var next = root.AddComponent<CameraMovementController>();
            Check(next.BeginRuntime() && !first.CanUseRuntime && next.CanUseRuntime &&
                CameraMovementController.previewAction == null, "next scene disposes old actions before taking ownership");
            var nextAction = new InputAction("owned next scene", InputActionType.Button);
            nextAction.Enable(); CameraMovementController.previewAction = nextAction;
            int before = stops;
            typeof(CameraMovementController).GetMethod("OnDestroy", Flags).Invoke(first, null);
            first.Reload();
            typeof(CameraMovementController).GetMethod("Update", Flags).Invoke(first, null);
            Check(stops == before && nextAction.enabled && ReferenceEquals(CameraMovementController.previewAction, nextAction),
                "old destroy reload and update cannot touch new scene actions");
            Check(!first.BeginRuntime(), "disposed scene cannot reclaim runtime");
            next.ShutdownPluginRuntimeState(false);
            Check(next.CanUseRuntime && ReferenceEquals(CameraMovementController.previewAction, nextAction) && !nextAction.enabled,
                "temporary disable retains runtime ownership and reusable action");
            next.ShutdownPluginRuntimeState(true);
            Check(!next.CanUseRuntime && CameraMovementController.previewAction == null, "final shutdown releases next scene");
            var again = root.AddComponent<CameraMovementController>();
            Check(again.BeginRuntime() && again.CanUseRuntime, "runtime can be claimed after repeated scene disposal");
            again.ShutdownPluginRuntimeState(true);
            IEnumerator FailingStart(bool fail)
            {
                yield return null;
                if (fail) throw new InvalidOperationException("expected later initialization failure");
            }
            var initializing = root.AddComponent<CameraMovementController>();
            var pendingStart = initializing.RunInitialization(FailingStart(true));
            Check(pendingStart.MoveNext() && initializing.CanUseRuntime, "initialization retains ownership while waiting");
            var blockedAction = new InputAction("owned initialization key", InputActionType.Button);
            CameraMovementController.previewAction = blockedAction;
            initializing.KeyEnable(); initializing.Reload();
            typeof(CameraMovementController).GetMethod("Update", Flags).Invoke(initializing, null);
            Check(!blockedAction.enabled, "pending initialization defers input reload and frame work");
            bool failed = false;
            try { pendingStart.MoveNext(); } catch (InvalidOperationException) { failed = true; }
            Check(failed && !initializing.CanUseRuntime && CameraMovementController.previewAction == null,
                "later initialization failure cleans input and ownership before propagating");
            initializing.KeyEnable(); initializing.KeyDisable();
            Check(true, "late input refresh ignores disposed runtime");
            var interrupted = root.AddComponent<CameraMovementController>();
            var interruptedStart = interrupted.RunInitialization(FailingStart(false));
            interruptedStart.MoveNext(); ((IDisposable)interruptedStart).Dispose();
            Check(!interrupted.CanUseRuntime, "disposed initializer releases partial runtime");
            var successful = root.AddComponent<CameraMovementController>();
            var successfulStart = successful.RunInitialization(FailingStart(false));
            Check(successfulStart.MoveNext() && !successfulStart.MoveNext() && successful.CanUseRuntime,
                "successful initialization retains runtime");
            successful.ShutdownPluginRuntimeState(true);
            Console.WriteLine("PASS controller shutdown checks=" + count);
        }
        finally
        {
            Object.DestroyImmediate(root);
            harmony.UnpatchSelf();
            foreach (var item in saved) item.Key.SetValue(null, item.Value);
            Settings.Instance.CameraFOV = fov;
        }
        yield break;
    }
}
