using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using ChroMapper_CameraMovement.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using CameraPlugin = ChroMapper_CameraMovement.Plugin;

internal static class PluginLifetimeChecks
{
    private const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static int patchCalls, shaderCalls, menuCalls;
    private static bool shaderFailure, menuFailure;
    private static bool Patch() { patchCalls++; return false; }
    private static bool Shader() { shaderCalls++; if (shaderFailure) throw new InvalidOperationException("expected shader setup failure"); return false; }
    private static bool Menu() { menuCalls++; if (menuFailure) throw new InvalidOperationException("expected menu setup failure"); return false; }
    private static void Call(CameraPlugin plugin, string name, params object[] args) => typeof(CameraPlugin).GetMethod(name, Flags).Invoke(plugin, args);
    public static IEnumerator Run(string[] args)
    {
        int count = 0; void Check(bool ok, string why) { count++; if (!ok) throw new Exception("Plugin lifetime: " + why); }
        var harmony = new Harmony("CameraMovement.Tests.PluginLifetime");
        var optionField = typeof(Options).GetField("instance", Flags); var options = optionField.GetValue(null);
        var host = new GameObject("Owned editor host"); host.SetActive(false); var editor = host.AddComponent<MapEditorUI>();
        var first = new CameraPlugin(); var next = new CameraPlugin(); var failed = new CameraPlugin();
        int Subscriptions(string eventName, CameraPlugin target)
        {
            var callbacks = (Delegate)typeof(SceneManager).GetField(eventName, Flags).GetValue(null);
            return callbacks?.GetInvocationList().Count(d => ReferenceEquals(d.Target, target)) ?? 0;
        }
        try
        {
            optionField.SetValue(null, new Options());
            harmony.Patch(typeof(Harmony).GetMethod("PatchAll", new[] { typeof(Assembly) }), new HarmonyMethod(typeof(PluginLifetimeChecks), nameof(Patch)));
            harmony.Patch(typeof(AddVRMShaders).GetMethod("Initialize"), new HarmonyMethod(typeof(PluginLifetimeChecks), nameof(Shader)));
            harmony.Patch(typeof(UI).GetMethod("AddMenu"), new HarmonyMethod(typeof(PluginLifetimeChecks), nameof(Menu)));
            Call(first, "Exit");
            Check(CameraPlugin._harmony == null && CameraPlugin._ui == null, "exit before init is safe");
            Call(first, "Init"); Call(first, "Init");
            Check(patchCalls == 1 && shaderCalls == 1 && Subscriptions("sceneLoaded", first) == 1 &&
                Subscriptions("sceneUnloaded", first) == 1, "init registers each resource once");
            first.EnterEditor(editor, 10); var firstController = CameraPlugin.movement; var firstRoot = firstController.gameObject;
            first.EnterEditor(editor, 10);
            Check(menuCalls == 1 && CameraPlugin.movement == firstController, "duplicate scene entry keeps current runtime");
            first.EnterEditor(editor, 11); var secondController = CameraPlugin.movement;
            Check(menuCalls == 2 && secondController != firstController && !firstController.CanUseRuntime &&
                !firstRoot.activeSelf && secondController.CanUseRuntime, "new scene ends old runtime before replacing it");
            var currentScene = SceneManager.GetActiveScene();
            typeof(CameraPlugin).GetField("runtimeScene", Flags).SetValue(first, currentScene.handle);
            Call(first, "SceneLoaded", currentScene, LoadSceneMode.Additive);
            Check(CameraPlugin.movement == secondController, "unrelated additive scene keeps editor runtime");
            Call(first, "SceneUnloaded", currentScene);
            Check(CameraPlugin.movement == null && !secondController.CanUseRuntime, "owned scene unload closes runtime");
            menuFailure = true; bool failedMenu = false;
            try { first.EnterEditor(editor, 12); } catch (InvalidOperationException) { failedMenu = true; }
            Check(failedMenu && CameraPlugin.movement == null, "failed menu setup releases partial runtime");
            menuFailure = false; first.EnterEditor(editor, 12);
            Check(CameraPlugin.movement != null, "scene setup can retry after menu failure");
            Call(next, "Init"); var currentUI = CameraPlugin._ui;
            Check(Subscriptions("sceneLoaded", first) == 0 && Subscriptions("sceneLoaded", next) == 1 &&
                CameraPlugin.movement == null, "new plugin owner closes prior scene and subscriptions");
            Call(first, "Exit");
            Check(ReferenceEquals(CameraPlugin._ui, currentUI), "old plugin exit preserves new owner");
            Call(next, "Exit"); Call(next, "Exit");
            Check(CameraPlugin._ui == null && CameraPlugin._harmony == null && Subscriptions("sceneUnloaded", next) == 0,
                "repeated final exit releases plugin registrations");
            shaderFailure = true; bool failedInit = false;
            try { Call(failed, "Init"); } catch (TargetInvocationException e) { failedInit = e.InnerException is InvalidOperationException; }
            Check(failedInit && CameraPlugin._ui == null && CameraPlugin._harmony == null &&
                Subscriptions("sceneLoaded", failed) == 0, "partial init failure rolls back resources");
            shaderFailure = false; Call(failed, "Init"); Call(failed, "Exit");
            Check(Subscriptions("sceneLoaded", failed) == 0, "init can retry after setup failure");
            yield return null; yield return null;
            Check(firstRoot == null && secondController == null && host != null, "only plugin runtime objects are destroyed");
            Console.WriteLine("PASS plugin lifetime checks=" + count);
        }
        finally
        {
            shaderFailure = menuFailure = false;
            Call(first, "Exit"); Call(next, "Exit"); Call(failed, "Exit");
            harmony.UnpatchSelf(); Object.DestroyImmediate(host); optionField.SetValue(null, options);
        }
    }
}

