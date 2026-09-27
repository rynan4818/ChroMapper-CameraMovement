using HarmonyLib;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.UserInterface;
using ChroMapper_CameraMovement.Util;
using ChroMapper_CameraMovement.Configuration;

namespace ChroMapper_CameraMovement
{
    [Plugin("Camera Movement")]
    public class Plugin
    {
        public static CameraMovementController movement;
        public static Harmony _harmony;
        public static UI _ui;
        public const string HARMONY_ID = "com.github.rynan4818.ChroMapper-CameraMovement";
        private static Plugin owner;
        private GameObject runtimeRoot;
        private int runtimeScene = -1;

        [Init]
        private void Init()
        {
            if (ReferenceEquals(owner, this)) return;
            owner?.Exit();
            owner = this;
            try
            {
                _harmony = new Harmony(HARMONY_ID);
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
                AddVRMShaders.Initialize("ChroMapper_CameraMovement.Resources.vrmavatar.shaders", "UniGLTF/UniUnlit");
                _ui = new UI();
                SceneManager.sceneLoaded += SceneLoaded;
                SceneManager.sceneUnloaded += SceneUnloaded;
                Debug.Log("Camera Movement Plugin has loaded!");
            }
            catch { Exit(); throw; }
        }

        [Exit]
        private void Exit()
        {
            if (!ReferenceEquals(owner, this)) return;
            owner = null;
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneUnloaded -= SceneUnloaded;
            try { CloseEditor(); }
            finally
            {
                try { _ui?.Dispose(); }
                finally
                {
                    _ui = null;
                    CoroutineStarter.Shutdown();
                    ChroMapper_CameraMovement.Input.CoreInputPolicy.Dispose();
                    _harmony?.UnpatchSelf();
                    _harmony = null;
                }
            }
            Debug.Log("Camera Movement:Application has closed!");
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!ReferenceEquals(owner, this)) return;
            if (scene.buildIndex == 3)
                EnterEditor(Object.FindObjectOfType<MapEditorUI>(), scene.handle);
            else if (mode == LoadSceneMode.Single)
                CloseEditor();
        }

        private void SceneUnloaded(Scene scene)
        {
            if (ReferenceEquals(owner, this) && scene.handle == runtimeScene)
                CloseEditor();
        }

        internal void EnterEditor(MapEditorUI mapEditorUI, int sceneHandle)
        {
            if (!ReferenceEquals(owner, this) || _ui == null) return;
            if (runtimeScene == sceneHandle && runtimeRoot != null && movement != null &&
                movement.CanUseRuntime && movement.isActiveAndEnabled) return;
            CloseEditor();
            if (mapEditorUI == null)
            {
                Debug.LogWarning("CameraMovement: editor UI is not ready.");
                return;
            }
            Options.Instance.cameraMovementEnable = false;
            runtimeScene = sceneHandle;
            runtimeRoot = new GameObject("CameraMovement");
            movement = runtimeRoot.AddComponent<CameraMovementController>();
            try
            {
                movement.BeginRuntime();
                _ui.AddMenu(mapEditorUI);
            }
            catch { CloseEditor(); throw; }
        }

        private void CloseEditor()
        {
            var root = runtimeRoot;
            var controller = movement;
            runtimeRoot = null;
            runtimeScene = -1;
            movement = null;
            try
            {
                if (controller != null) controller.ShutdownPluginRuntimeState(true);
            }
            finally
            {
                if (root != null)
                {
                    root.SetActive(false);
                    Object.Destroy(root);
                }
                UI.ShutdownMenus();
            }
        }
    }
}
