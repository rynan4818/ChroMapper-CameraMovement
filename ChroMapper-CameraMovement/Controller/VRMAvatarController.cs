using System;
using UnityEngine;
using System.IO;
using VRM;
using VRMShaders;
using UniGLTF;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Util;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace ChroMapper_CameraMovement.Controller
{
    public class VRMAvatarController : IDisposable
    {
        public static RuntimeGltfInstance avatar { set; get; }
        public static GameObject cm_MapEditorCamera { set; get; }
        public static VRMBlendShapeProxy m_proxy { set; get; }
        public static VRMLookAtHead lookAt { set; get; }
        public static Blinker m_blink { set; get; }
        public static Animation animation { set; get; }
        public static bool loadActive { set; get; } = false;
        public static List<(Transform, Vector3, Quaternion, Vector3)> defaultTransform { set; get; }
        public static BlendShapeController blendShapeController { set; get; }
        public Task LoadModelAsync()
        {
            return LoadModelAsync(LoadRuntimeModelAsync);
        }

        private static Task<RuntimeGltfInstance> LoadRuntimeModelAsync(string path)
        {
            VrmUtility.MaterialGeneratorCallback materialCallback = (glTF_VRM_extensions vrm) => new VRMUrpMaterialDescriptorGenerator(vrm);
            return VrmUtility.LoadAsync(path, new RuntimeOnlyAwaitCaller(), materialCallback);
        }

        private static object activeRequest;
        private object pendingRequest;
        private RuntimeGltfInstance ownedAvatar;
        private bool disposed;

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            CancelPendingLoad();
            if (ReferenceEquals(avatar, ownedAvatar))
                ClearAvatarState();
            if (ownedAvatar != null)
            {
                ownedAvatar.gameObject.SetActive(false);
                GameObject.Destroy(ownedAvatar.gameObject);
            }
            ownedAvatar = null;
        }

        private static void ClearAvatarState()
        {
            avatar = null;
            m_proxy = null;
            lookAt = null;
            m_blink = null;
            animation = null;
            defaultTransform = null;
            blendShapeController = null;
        }

        internal void CancelPendingLoad()
        {
            if (pendingRequest == null)
                return;
            if (ReferenceEquals(activeRequest, pendingRequest))
            {
                activeRequest = null;
                loadActive = false;
            }
            pendingRequest = null;
        }

        internal async Task LoadModelAsync(Func<string, Task<RuntimeGltfInstance>> loadModel)
        {
            if (disposed || loadActive)
                return;
            string path = Options.Instance.avatarFileName;
            if (!File.Exists(path))
            {
                Debug.LogError("Avatar File ERR!");
                return;
            }
            var request = new object();
            activeRequest = pendingRequest = request;
            loadActive = true;
            try
            {
                if (avatar != null)
                {
                    GameObject.Destroy(avatar.gameObject);
                    ClearAvatarState();
                }
                ownedAvatar = null;
                RuntimeGltfInstance loaded;
                try
                {
                    loaded = await loadModel(path);
                }
                catch
                {
                    Debug.LogWarning("VRM Avatar Load Error!");
                    return;
                }
                if (!ReferenceEquals(activeRequest, request) ||
                    !string.Equals(path, Options.Instance.avatarFileName, StringComparison.OrdinalIgnoreCase))
                {
                    if (loaded != null)
                        GameObject.Destroy(loaded.gameObject);
                    return;
                }
                avatar = loaded;
                try
                {
                    ApplyLoadedModel();
                    ownedAvatar = loaded;
                }
                catch
                {
                    if (avatar != null)
                        GameObject.Destroy(avatar.gameObject);
                    ClearAvatarState();
                    throw;
                }
            }
            finally
            {
                if (ReferenceEquals(activeRequest, request))
                {
                    activeRequest = null;
                    loadActive = false;
                }
                if (ReferenceEquals(pendingRequest, request))
                    pendingRequest = null;
            }
        }


        private static void ApplyLoadedModel()
        {
            avatar.EnableUpdateWhenOffscreen();
            avatar.ShowMeshes();
            UnityUtility.AllSetLayer(avatar.gameObject, CameraMovementController.avatarLayer);
            AvatarTransformSet();
            AvatarOptionLoad();
            SpringBoneEnable();
        }

        public static void AvatarOptionLoad()
        {
            lookAt = avatar.GetComponent<VRMLookAtHead>();
            if (lookAt == null)
                return;
            if (cm_MapEditorCamera == null)
                cm_MapEditorCamera = GameObject.Find("MapEditor Camera");
            lookAt.Target = cm_MapEditorCamera != null ? cm_MapEditorCamera.transform : null;
            lookAt.UpdateType = UpdateType.LateUpdate;
            m_blink = avatar.gameObject.AddComponent<Blinker>();
            animation = avatar.GetComponent<Animation>();
            if (animation != null && animation.clip != null)
                animation.Play(animation.clip.name);
            m_proxy = avatar.GetComponent<VRMBlendShapeProxy>();
            if (m_proxy == null)
                return;
            blendShapeController = new BlendShapeController
            {
                m_proxy = m_proxy,
                m_blink = m_blink
            };
            blendShapeController.Setup();
        }

        public static void AvatarTransformSet()
        {
            if (avatar == null)
                return;
            var position = new Vector3(Options.Instance.originXoffset, Options.Instance.originYoffset + Options.Instance.avatarYoffset, Options.Instance.originZoffset);
            position *= Options.Instance.avatarCameraScale;
            avatar.Root.transform.position = new Vector3(position.x, position.y + Options.Instance.originMatchOffsetY, position.z + Options.Instance.originMatchOffsetZ);
            avatar.Root.transform.rotation = Quaternion.Euler(Vector3.zero);
            avatar.Root.transform.localScale = new Vector3(Options.Instance.avatarScale, Options.Instance.avatarScale, Options.Instance.avatarScale) * Options.Instance.avatarCameraScale;
            if (lookAt != null)
                lookAt.enabled = Options.Instance.avatarLookAt;
            if (m_blink != null)
                m_blink.enabled = Options.Instance.avatarBlinker;
            if (animation && animation.clip != null)
                animation.enabled = Options.Instance.avatarAnimation;
            defaultTransform = UnityUtility.CaptureTransforms(avatar.Root);
        }
        public static void SpringBoneEnable()
        {
            if (avatar == null || avatar.Root == null)
                return;
            foreach (var springBone in avatar.Root.GetComponentsInChildren<VRMSpringBone>())
                springBone.enabled = Options.Instance.vrmSpringBone;
        }

        public static void SetDefaultTransform()
        {
            UnityUtility.RestoreTransforms(defaultTransform);
        }

        public static void AvatarEnable()
        {
            if (avatar != null)
                avatar.Root.SetActive(true);
        }

        public static void AvatarDisable()
        {
            if (avatar != null)
                avatar.Root.SetActive(false);
        }
    }
}
