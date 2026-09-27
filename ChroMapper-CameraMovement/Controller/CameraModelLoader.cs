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
        internal CameraModelLoader(CameraMovementController owner) { this.owner = owner; }

        public IEnumerator VRMAvatarLoadAsync()
        {
            if (!Regex.IsMatch(Path.GetExtension(Options.Instance.avatarFileName), @"\.vrm$", RegexOptions.IgnoreCase) || owner.vrmAvatarLoad == 1)
                yield break;
            owner.vrmAvatarLoad = 1;
            owner.customAvatarLoad = 0;
            if (avatarModel != null)
            {
                Object.Destroy(avatarModel);
                Resources.UnloadUnusedAssets();
            }
            if (Options.Instance.customAvatar && Options.Instance.avatar && Options.Instance.cameraMovementEnable)
            {
                if (owner.currentAvatarFile != Options.Instance.avatarFileName)
                {
                    owner.currentAvatarFile = Options.Instance.avatarFileName;
                    var task = vrmAvatarController.LoadModelAsync();
                    yield return new WaitUntil(() => task.IsCompleted);
                    if (task.IsFaulted && task.Exception != null)
                        throw task.Exception;
                }
                else
                {
                    VRMAvatarController.SetDefaultTransform();
                    VRMAvatarController.AvatarTransformSet();
                    VRMAvatarController.AvatarEnable();
                }
            }
            else
            {
                VRMAvatarController.AvatarDisable();
            }
            if (VRMAvatarController.avatar == null)
                owner.vrmAvatarLoad = 0;
            else
                owner.vrmAvatarLoad = 2;
        }

        public IEnumerator CustomAvatarLoad()
        {
            if (owner.customAvatarLoad == 1)
                yield break;
            if (Regex.IsMatch(Path.GetExtension(Options.Instance.avatarFileName), @"\.avatar$", RegexOptions.IgnoreCase) && owner.currentAvatarFile != Options.Instance.avatarFileName && Options.Instance.customAvatar && Options.Instance.cameraMovementEnable)
            {
                owner.customAvatarLoad = 1;
                owner.vrmAvatarLoad = 0;
                owner.currentAvatarFile = "";
                VRMAvatarController.AvatarDisable();
                if (avatarModel != null)
                {
                    Object.Destroy(avatarModel);
                    Resources.UnloadUnusedAssets();
                }
                if (File.Exists(Options.Instance.avatarFileName))
                {
                    yield return UnityUtility.AssetLoadCoroutine(Options.Instance.avatarFileName, "_CustomAvatar", avatarLayer,(result, model) =>
                    {
                        if (result)
                        {
                            owner.currentAvatarFile = Options.Instance.avatarFileName;
                            avatarModel = model;
                            avatarDefaultTransform = UnityUtility.CaptureTransforms(avatarModel);
                        }
                        else
                            avatarModel = null;
                    });
                }
                else
                {
                    Debug.LogError("Avatar File ERR!");
                }
            }
            ApplyCustomAvatarDisplay();
        }

        internal void ApplyCustomAvatarDisplay()
        {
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
            if (owner.customSaberLoad == 1)
                yield break;
            if (Regex.IsMatch(Path.GetExtension(movementPlayerOptions.saberFileName), @"\.saber", RegexOptions.IgnoreCase) && owner.currentSaberFile != movementPlayerOptions.saberFileName && Options.Instance.movementPlayer && Options.Instance.cameraMovementEnable)
            {
                owner.customSaberLoad = 1;
                if (saberModel != null)
                {
                    Object.Destroy(saberModel);
                    Resources.UnloadUnusedAssets();
                }
                var saberFile = movementPlayerOptions.saberFileName;
                if (File.Exists(saberFile))
                {
                    yield return UnityUtility.AssetLoadCoroutine(saberFile, "_CustomSaber", avatarLayer, (result, model) =>
                    {
                        if (result)
                        {
                            owner.currentSaberFile = saberFile;
                            saberModel = model;
                            saberDefaultTransform = UnityUtility.CaptureTransforms(saberModel);
                        }
                        else
                        {
                            saberModel = null;
                        }
                    });
                }
                else
                {
                    Debug.LogError("Saber File ERR!");
                }
            }
            ApplyCustomSaberDisplay();
        }
        internal void ApplyCustomSaberDisplay()
        {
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
            if (!Options.Instance.movementPlayer || !Options.Instance.cameraMovementEnable)
                yield break;
            owner.movementPlayerLoadActive = true;
            if (owner.vrmAvatarLoad == 1)
                yield return new WaitUntil(() => owner.vrmAvatarLoad != 1);
            if (owner.customAvatarLoad == 1)
                yield return new WaitUntil(() => owner.customAvatarLoad != 1);
            if (owner.customSaberLoad == 1)
                yield return new WaitUntil(() => owner.customSaberLoad != 1);
            GameObject avatar = null;
            if (owner.customAvatarLoad == 2 && avatarModel != null)
                avatar = avatarModel;
            else if (owner.vrmAvatarLoad == 2 && VRMAvatarController.avatar != null)
                avatar = VRMAvatarController.avatar.Root;
            GameObject saber = null;
            if (owner.customSaberLoad == 2 && saberModel != null)
                saber = saberModel;
            var task = movementPlayerController.SetMovementDataAsync(avatar, saber);
            yield return new WaitUntil(() => task.IsCompleted);
            if (task.IsFaulted && task.Exception != null)
                throw task.Exception;
            owner.movementPlayerLoadActive = false;
            movementPlayerController.MovementUpdate(atsc.CurrentSeconds);
        }

    }
}
