using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Util;
using static ChroMapper_CameraMovement.Component.CameraMovementController;

namespace ChroMapper_CameraMovement.Controller
{
    internal sealed class CameraModelLoader
    {
        private readonly CameraMovementController owner;
        private GameObject ownedAvatar;
        private GameObject ownedSaber;

        internal void ReleaseOwnedModels()
        {
            if (ReferenceEquals(avatarModel, ownedAvatar))
            {
                avatarModel = null;
                avatarDefaultTransform = null;
            }
            if (ReferenceEquals(saberModel, ownedSaber))
            {
                saberModel = null;
                saberDefaultTransform = null;
            }
            ownedAvatar = ownedSaber = null;
        }

        private object avatarRequest;
        private object saberRequest;
        private object vrmRequest;
        private object movementRequest;
        private VRMAvatarController pendingVrm;
        private MovementPlayerController pendingRecorder;
        private bool IsCurrentRuntime => owner != null && owner.CanUseRuntime;

        internal void CancelPendingLoads()
        {
            avatarRequest = null;
            saberRequest = null;
            vrmRequest = null;
            movementRequest = null;
            pendingVrm?.CancelPendingLoad();
            pendingVrm = null;
            pendingRecorder?.CancelPendingLoad();
            pendingRecorder = null;
            if (!IsCurrentRuntime) return;
            owner.vrmAvatarLoad = VRMAvatarController.avatar != null ? 2 : 0;
            owner.movementPlayerLoadActive = false;
            owner.customAvatarLoad = avatarModel != null ? 2 : 0;
            owner.customSaberLoad = saberModel != null ? 2 : 0;
        }

        internal CameraModelLoader(CameraMovementController owner) { this.owner = owner; }

        public IEnumerator VRMAvatarLoadAsync()
        {
            if (!IsCurrentRuntime) yield break;
            string path = Options.Instance.avatarFileName;
            if (!Regex.IsMatch(Path.GetExtension(path), @"\.vrm$", RegexOptions.IgnoreCase) ||
                !Options.Instance.customAvatar || !Options.Instance.avatar || !Options.Instance.cameraMovementEnable)
            {
                VRMAvatarController.AvatarDisable();
                yield break;
            }
            if (owner.vrmAvatarLoad == 1 || vrmAvatarController == null) yield break;
            var request = new object();
            var loader = vrmAvatarController;
            vrmRequest = request;
            pendingVrm = loader;
            owner.vrmAvatarLoad = 1;
            owner.customAvatarLoad = 0;
            if (avatarModel != null)
            {
                Object.Destroy(avatarModel);
                avatarModel = null;
                avatarDefaultTransform = null;
                Resources.UnloadUnusedAssets();
            }
            bool Current() => IsCurrentRuntime && ReferenceEquals(vrmRequest, request) &&
                ReferenceEquals(vrmAvatarController, loader) && path == Options.Instance.avatarFileName &&
                Options.Instance.customAvatar && Options.Instance.avatar && Options.Instance.cameraMovementEnable;
            try
            {
                if (owner.currentAvatarFile != path || VRMAvatarController.avatar == null)
                {
                    owner.currentAvatarFile = "";
                    var task = loader.LoadModelAsync();
                    yield return new WaitUntil(() => task.IsCompleted);
                    var error = task.Exception;
                    if (!Current()) yield break;
                    if (task.IsFaulted) throw error;
                    if (task.IsCanceled) yield break;
                    if (VRMAvatarController.avatar != null)
                        owner.currentAvatarFile = path;
                }
                else
                {
                    VRMAvatarController.SetDefaultTransform();
                    VRMAvatarController.AvatarTransformSet();
                    VRMAvatarController.AvatarEnable();
                }
            }
            finally
            {
                if (ReferenceEquals(vrmRequest, request))
                {
                    if (!Current()) loader.CancelPendingLoad();
                    vrmRequest = null;
                    pendingVrm = null;
                    owner.vrmAvatarLoad = VRMAvatarController.avatar != null ? 2 : 0;
                }
            }
        }

        public IEnumerator CustomAvatarLoad()
        {
            if (!IsCurrentRuntime || owner.customAvatarLoad == 1)
                yield break;
            string path = Options.Instance.avatarFileName;
            if (Regex.IsMatch(Path.GetExtension(path), @"\.avatar$", RegexOptions.IgnoreCase) &&
                (owner.currentAvatarFile != path || avatarModel == null) && Options.Instance.customAvatar && Options.Instance.cameraMovementEnable)
            {
                var request = new object();
                avatarRequest = request;
                owner.customAvatarLoad = 1;
                owner.vrmAvatarLoad = 0;
                owner.currentAvatarFile = "";
                VRMAvatarController.AvatarDisable();
                if (avatarModel != null)
                {
                    Object.Destroy(avatarModel);
                    avatarModel = null;
                    avatarDefaultTransform = null;
                    Resources.UnloadUnusedAssets();
                }
                bool Current() => IsCurrentRuntime && ReferenceEquals(avatarRequest, request) &&
                    path == Options.Instance.avatarFileName && Options.Instance.customAvatar && Options.Instance.cameraMovementEnable;
                try
                {
                    if (File.Exists(path))
                    {
                        yield return UnityUtility.AssetLoadCoroutine(path, "_CustomAvatar", avatarLayer, (result, model) =>
                        {
                            if (!Current() || !result || model == null)
                            {
                                if (model != null) Object.Destroy(model);
                                return;
                            }
                            var pose = UnityUtility.CaptureTransforms(model);
                            avatarModel = ownedAvatar = owner.OwnRuntimeObject(model);
                            avatarDefaultTransform = pose;
                            owner.currentAvatarFile = path;
                        });
                    }
                    else
                        Debug.LogError("Avatar File ERR!");
                    if (!Current()) yield break;
                }
                finally
                {
                    if (ReferenceEquals(avatarRequest, request))
                    {
                        avatarRequest = null;
                        owner.customAvatarLoad = avatarModel != null ? 2 : 0;
                    }
                }
            }
            ApplyCustomAvatarDisplay();
        }

        internal void ApplyCustomAvatarDisplay()
        {
            if (!IsCurrentRuntime) return;
            if (avatarModel == null)
            {
                owner.customAvatarLoad = 0;
            }
            else
            {
                owner.customAvatarLoad = 2;
                UnityUtility.RestoreTransforms(avatarDefaultTransform);
                avatarModel.transform.localScale = new Vector3(Options.Instance.avatarScale, Options.Instance.avatarScale, Options.Instance.avatarScale) * Options.Instance.avatarCameraScale;
                var avatarPosition = new Vector3(Options.Instance.originXoffset, Options.Instance.originYoffset + Options.Instance.avatarYoffset, Options.Instance.originZoffset) * Options.Instance.avatarCameraScale;
                avatarPosition.y = Options.Instance.originMatchOffsetY;
                avatarPosition.z = Options.Instance.originMatchOffsetZ;
                avatarModel.transform.localPosition = avatarPosition;
                if (Options.Instance.customAvatar && Options.Instance.avatar && Options.Instance.cameraMovementEnable)
                {
                    avatarModel.SetActive(true);
                }
                else
                {
                    avatarModel.SetActive(false);
                }
            }
        }

        public IEnumerator CustomrSaberload()
        {
            if (!IsCurrentRuntime || owner.customSaberLoad == 1)
                yield break;
            string path = movementPlayerOptions.saberFileName;
            if (Regex.IsMatch(Path.GetExtension(path), @"\.saber", RegexOptions.IgnoreCase) &&
                (owner.currentSaberFile != path || saberModel == null) && Options.Instance.movementPlayer && Options.Instance.cameraMovementEnable)
            {
                var request = new object();
                saberRequest = request;
                owner.customSaberLoad = 1;
                owner.currentSaberFile = "";
                if (saberModel != null)
                {
                    Object.Destroy(saberModel);
                    saberModel = null;
                    saberDefaultTransform = null;
                    Resources.UnloadUnusedAssets();
                }
                bool Current() => IsCurrentRuntime && ReferenceEquals(saberRequest, request) &&
                    path == movementPlayerOptions.saberFileName && Options.Instance.movementPlayer && Options.Instance.cameraMovementEnable;
                try
                {
                    if (File.Exists(path))
                    {
                        yield return UnityUtility.AssetLoadCoroutine(path, "_CustomSaber", avatarLayer, (result, model) =>
                        {
                            if (!Current() || !result || model == null)
                            {
                                if (model != null) Object.Destroy(model);
                                return;
                            }
                            var pose = UnityUtility.CaptureTransforms(model);
                            saberModel = ownedSaber = owner.OwnRuntimeObject(model);
                            saberDefaultTransform = pose;
                            owner.currentSaberFile = path;
                        });
                    }
                    else
                        Debug.LogError("Saber File ERR!");
                    if (!Current()) yield break;
                }
                finally
                {
                    if (ReferenceEquals(saberRequest, request))
                    {
                        saberRequest = null;
                        owner.customSaberLoad = saberModel != null ? 2 : 0;
                    }
                }
            }
            ApplyCustomSaberDisplay();
        }
        internal void ApplyCustomSaberDisplay()
        {
            if (!IsCurrentRuntime) return;
            if (saberModel == null)
            {
                owner.customSaberLoad = 0;
            }
            else
            {
                owner.customSaberLoad = 2;
                UnityUtility.RestoreTransforms(saberDefaultTransform);
                saberModel.transform.localScale = Vector3.one * Options.Instance.avatarCameraScale;
                var saberPosition = new Vector3(Options.Instance.originXoffset, Options.Instance.originYoffset + Options.Instance.avatarYoffset, Options.Instance.originZoffset) * Options.Instance.avatarCameraScale;
                saberPosition.y = Options.Instance.originMatchOffsetY;
                saberPosition.z = Options.Instance.originMatchOffsetZ;
                saberModel.transform.localPosition = saberPosition;
                if (Options.Instance.movementPlayer && Options.Instance.cameraMovementEnable && CameraMovementController.movementPlayerOptions.saberEnabled)
                {
                    saberModel.SetActive(true);
                }
                else
                {
                    saberModel.SetActive(false);
                }
            }
        }

        public IEnumerator MovementPlayerLoad()
        {
            if (!IsCurrentRuntime || movementRequest != null || movementPlayerController == null ||
                !Options.Instance.movementPlayer || !Options.Instance.cameraMovementEnable)
                yield break;
            var request = new object();
            var recorder = movementPlayerController;
            string path = movementPlayerOptions.movementFileName;
            movementRequest = request;
            pendingRecorder = recorder;
            owner.movementPlayerLoadActive = true;
            bool Current() => IsCurrentRuntime && ReferenceEquals(movementRequest, request) &&
                ReferenceEquals(movementPlayerController, recorder) && path == movementPlayerOptions.movementFileName &&
                Options.Instance.movementPlayer && Options.Instance.cameraMovementEnable;
            try
            {
                while (owner.vrmAvatarLoad == 1 || owner.customAvatarLoad == 1 || owner.customSaberLoad == 1)
                {
                    if (!Current()) yield break;
                    yield return null;
                }
                if (!Current()) yield break;
                GameObject avatar = null;
                if (owner.customAvatarLoad == 2 && avatarModel != null)
                    avatar = avatarModel;
                else if (owner.vrmAvatarLoad == 2 && VRMAvatarController.avatar != null)
                    avatar = VRMAvatarController.avatar.Root;
                GameObject saber = null;
                if (owner.customSaberLoad == 2 && saberModel != null)
                    saber = saberModel;
                var task = recorder.SetMovementDataAsync(avatar, saber);
                yield return new WaitUntil(() => task.IsCompleted);
                var error = task.Exception;
                if (!Current()) yield break;
                if (task.IsFaulted) throw error;
                if (task.IsCanceled) yield break;
                if (atsc != null)
                    recorder.MovementUpdate(atsc.CurrentSeconds);
            }
            finally
            {
                if (ReferenceEquals(movementRequest, request))
                {
                    if (!Current()) recorder.CancelPendingLoad();
                    movementRequest = null;
                    pendingRecorder = null;
                    owner.movementPlayerLoadActive = false;
                }
            }
        }

    }
}
