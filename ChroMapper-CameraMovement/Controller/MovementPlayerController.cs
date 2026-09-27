using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Util;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ChroMapper_CameraMovement.Controller
{
    public class MovementJson
    {
        public int objectCount { get; set; }
        public int recordCount { get; set; }
        public string levelID { get; set; }
        public string songName { get; set; }
        public string serializedName { get; set; }
        public string difficulty { get; set; }
        public List<Setting> Settings { get; set; }
        public int recordFrameRate { get; set; }
        public List<string> objectNames { get; set; }
        public List<Scale> objectScales { get; set; }
        public List<NUllObject> recordNullObjects { get; set; }
    }
    public class Setting
    {
        public string name { get; set; }
        public string type { get; set; }
        public List<string> topObjectStrings { get; set; }
        public string rescaleString { get; set; }
        public List<string> searchStirngs { get; set; }
        public List<string> exclusionStrings { get; set; }
    }
    public class Scale
    {
        public float x { get; set; }
        public float y { get; set; }
        public float z { get; set; }
    }
    public class NUllObject
    {
        public float songTime { get; set; }
        public int objIndex { get; set; }
    }
    public class MovementData
    {
        public float songTime { get; set; }
        public List<Vector3> position { get; set; }
        public List<Quaternion> rotation { get; set; }
    }
    public class MovementPlayerController
    {
        public static SemaphoreSlim RecordsSemaphore = new SemaphoreSlim(1, 1);
        public MovementJson _metaData;
        public List<MovementData> _movementData;
        public bool _init;
        public bool _initActive;
        public List<(Transform, int)> _movementModels;
        public float nextSongTime;
        public int eventID;
        public Vector3 _avatarScale;
        public Vector3 _saberScale;
        public string _loadMovementFileName;
        public GameObject _loadAvatarModel;
        public GameObject _loadSaberModel;

        public void MovementUpdate(float currentSeconds)
        {
            if (!this._init || this._metaData == null || this._movementData == null)
                return;
            float movePerc = UpdateMovementProgress(currentSeconds);
            for (int i = 0; i < this._movementModels.Count; i++)
            {
                var modle = this._movementModels[i].Item1;
                if (modle == null) continue;
                var StartPos = this._movementData[this.eventID].position[i];
                var EndPos = this._movementData[this.eventID + 1].position[i];
                var pos = UnityUtility.LerpVector3(StartPos, EndPos, movePerc);
                var StartRot = this._movementData[this.eventID].rotation[i];
                var EndRot = this._movementData[this.eventID + 1].rotation[i];
                var rot = UnityUtility.LerpQuaternion(StartRot, EndRot, movePerc);
                pos.y += Options.Instance.avatarYoffset;
                pos *= Options.Instance.avatarCameraScale;
                pos.y += Options.Instance.originMatchOffsetY;
                pos.z += Options.Instance.originMatchOffsetZ;
                modle.position = pos;
                modle.rotation = rot;
            }
        }
        private float UpdateMovementProgress(float currentSeconds)
        {
            //this.nextSongTime = _movementData[this.eventID + 1].songTime; これい入れるとインデックス0の位置がなぜかTポーズなので表示が崩れる
            while (this.nextSongTime <= currentSeconds)
            {
                this.eventID++;
                if (this.eventID + 1 >= this._movementData.Count)
                {
                    this.eventID = this._movementData.Count - 2;
                    this.nextSongTime = _movementData[this.eventID + 1].songTime;
                    break;
                }
                this.nextSongTime = _movementData[this.eventID + 1].songTime;
            }
            var movementStartTime = this._movementData[this.eventID].songTime;
            var difference = this.nextSongTime - movementStartTime;
            var current = currentSeconds - movementStartTime;
            float movePerc;
            if (difference == 0)
                movePerc = 1;
            else
                movePerc = Mathf.Clamp(current / difference, 0, 1);
            return movePerc;
        }

        public void MovementPositionReset()
        {
            nextSongTime = 0;
            this.eventID = 0;
        }

        private object pendingLoad;

        internal void CancelPendingLoad()
        {
            pendingLoad = null;
            _initActive = false;
            _init = false;
            _loadMovementFileName = null;
        }

        public Task SetMovementDataAsync(GameObject avatarModel, GameObject saberModel)
        {
            return SetMovementDataAsync(avatarModel, saberModel, ReadMetaDataAsync, ReadRecordFramesAsync);
        }

        internal async Task SetMovementDataAsync(GameObject avatarModel, GameObject saberModel,
            Func<string, Task<MovementJson>> readMetadata,
            Func<string, MovementJson, int[], Vector3, List<MovementData>, Task> readFrames)
        {
            if (_initActive)
                return;
            string path = CameraMovementController.movementPlayerOptions.movementFileName;
            if (avatarModel == null && saberModel == null || !File.Exists(path))
            {
                CancelPendingLoad();
                return;
            }
            if (_init && _loadMovementFileName == path && avatarModel == _loadAvatarModel && saberModel == _loadSaberModel)
            {
                MovementPositionReset();
                if (avatarModel != null) avatarModel.transform.localScale = _avatarScale;
                if (saberModel != null) saberModel.transform.localScale = _saberScale;
                return;
            }
            var request = new object();
            pendingLoad = request;
            _loadMovementFileName = null;
            _init = false;
            _initActive = true;
            float cameraScale = Options.Instance.avatarCameraScale;
            var avatarScale = Vector3.one * Options.Instance.avatarScale * cameraScale;
            var saberScale = Vector3.one * cameraScale;
            var origin = new Vector3(Options.Instance.originXoffset, Options.Instance.originYoffset, Options.Instance.originZoffset);
            string deletePattern = Options.Instance.deletePattan;
            bool Current() => ReferenceEquals(pendingLoad, request) &&
                CameraMovementController.movementPlayerOptions.movementFileName == path &&
                (ReferenceEquals(avatarModel, null) || avatarModel != null) &&
                (ReferenceEquals(saberModel, null) || saberModel != null);
            try
            {
                var metadata = await readMetadata(path);
                if (!Current())
                    return;
                if (metadata == null || metadata.recordCount < 2 || metadata.objectNames == null || metadata.Settings == null)
                {
                    Debug.Log("Load Movment Data Error");
                    return;
                }
                var frames = new List<MovementData>();
                var models = new List<(Transform, int)>();
                var deletePattan = new Regex(deletePattern, RegexOptions.Compiled | RegexOptions.CultureInvariant);
                if (avatarModel != null)
                    MapModelTransforms(avatarModel, "Avatar", deletePattan, ref avatarScale, metadata, models, cameraScale);
                if (saberModel != null)
                    MapModelTransforms(saberModel, "Saber", deletePattan, ref saberScale, metadata, models, cameraScale);
                await readFrames(path, metadata, models.Select(model => model.Item2).ToArray(), origin, frames);
                if (!Current() || frames.Count != metadata.recordCount || models.Any(model => model.Item1 == null))
                    return;
                _metaData = metadata;
                _movementData = frames;
                _movementModels = models;
                _avatarScale = avatarScale;
                _saberScale = saberScale;
                _loadAvatarModel = avatarModel;
                _loadSaberModel = saberModel;
                MovementPositionReset();
                _init = true;
                _loadMovementFileName = path;
                if (avatarModel != null) avatarModel.transform.localScale = avatarScale;
                if (saberModel != null) saberModel.transform.localScale = saberScale;
            }
            finally
            {
                if (ReferenceEquals(pendingLoad, request))
                {
                    pendingLoad = null;
                    _initActive = false;
                }
            }
        }

        private static void MapModelTransforms(GameObject model, string modelType, Regex deletePattan, ref Vector3 scale,
            MovementJson metadata, List<(Transform, int)> models, float cameraScale)
        {
            Debug.Log("Load Movment Data:" + modelType);
            var topObjectPattans = new List<Regex>();
            var rescalePattans = new List<Regex>();
            foreach (var setting in metadata.Settings)
            {
                if (setting.type == modelType)
                {
                    foreach (var topObjectString in setting.topObjectStrings)
                        topObjectPattans.Add(new Regex(topObjectString, RegexOptions.Compiled | RegexOptions.CultureInvariant));
                    if (setting.rescaleString != null)
                        rescalePattans.Add(new Regex(setting.rescaleString, RegexOptions.Compiled | RegexOptions.CultureInvariant));
                }
            }
            var modelTree = model.GetComponentsInChildren<Transform>(true);
            var topNameLength = modelTree[0].name.Length + 1;
            for (var i = 1; i < modelTree.Length; i++)
            {
                var name = modelTree[i].GetFullPathName().Substring(topNameLength);
                for (var j = 0; j < metadata.objectNames.Count; j++)
                {
                    var objectName = metadata.objectNames[j];
                    foreach (var rescalePattan in rescalePattans)
                    {
                        if (rescalePattan.IsMatch(objectName))
                        {
                            scale = new Vector3(metadata.objectScales[j].x, metadata.objectScales[j].y, metadata.objectScales[j].z) * cameraScale;
                            break;
                        }
                    }
                    foreach (var topObjectPattan in topObjectPattans)
                        objectName = topObjectPattan.Replace(objectName, string.Empty);
                    objectName = deletePattan.Replace(objectName, string.Empty);
                    if (objectName == name)
                    {
                        models.Add((modelTree[i], j));
    #if DEBUG
                        Debug.Log(name);
    #endif
                        break;
                    }
                }
            }
        }

        public async Task<MovementJson> ReadMetaDataAsync(string path)
        {
            MovementJson result = null;
            try
            {
                await Task.Run(() =>
                {
                    result = MovementRecordReader.ReadMetaData(path);
                });
            }
            catch (Exception ex)
            {
                Debug.Log(ex.ToString());
                result = null;
            }
            return result;
        }
        public Task ReadRecordDataAsync(string path)
        {
            var indexes = _movementModels.Select(model => model.Item2).ToArray();
            var origin = new Vector3(Options.Instance.originXoffset, Options.Instance.originYoffset, Options.Instance.originZoffset);
            return ReadRecordFramesAsync(path, _metaData, indexes, origin, _movementData);
        }

        private static async Task ReadRecordFramesAsync(string path, MovementJson metadata, int[] indexes, Vector3 origin, List<MovementData> frames)
        {
            int recordCount = metadata.recordCount;
            int objectCount = metadata.objectNames.Count;
            try
            {
                await Task.Run(() => MovementRecordReader.ReadRecordData(path, recordCount, objectCount, indexes, origin, frames));
            }
            catch (Exception ex)
            {
                Debug.Log(ex.ToString());
            }
        }

        public async Task<MovementJson> ReadRecordFileAsync(string path)
        {
            MovementJson result;
            var json = await this.ReadAllTextAsync(path);
            try
            {
                if (json == null)
                    throw new JsonReaderException($"Json file error {path}");
                result = await Task.Run(() => JsonConvert.DeserializeObject<MovementJson>(json));
                if (result == null)
                    throw new JsonReaderException($"Empty json {path}");
            }
            catch (JsonException ex)
            {
                Debug.LogError(ex.ToString());
                result = null;
            }
            return result;
        }
        public async Task<string> ReadAllTextAsync(string path)
        {
            FileInfo fileInfo;
            try
            {
                fileInfo = new FileInfo(path);
            }
            catch
            {
                return null;
            }
            if (!fileInfo.Exists || fileInfo.Length == 0)
                return null;
            string result;
            await RecordsSemaphore.WaitAsync();
            try
            {
                using (var sr = new StreamReader(path))
                {
                    result = await sr.ReadToEndAsync();
                }
            }
            catch (Exception e)
            {
                Debug.LogError(e.ToString());
                result = null;
            }
            finally
            {
                RecordsSemaphore.Release();
            }
            return result;
        }
    }
}
