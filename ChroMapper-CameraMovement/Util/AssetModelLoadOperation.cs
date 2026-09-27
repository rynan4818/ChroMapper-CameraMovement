using System;
using System.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChroMapper_CameraMovement.Util
{
    // Native requests outlive a stopped coroutine. Their completion handlers own the bundle
    // until it is released, even after the caller has stopped listening.
    internal sealed class AssetModelLoadOperation
    {
        private readonly string path;
        private readonly string assetName;
        private readonly int layer;
        private readonly Action<bool, GameObject> result;
        private AssetBundle bundle;
        private bool canceled;
        private bool finished;

        internal AssetModelLoadOperation(string path, string assetName, int layer, Action<bool, GameObject> result)
        {
            this.path = path;
            this.assetName = assetName;
            this.layer = layer;
            this.result = result;
        }

        internal IEnumerator Run()
        {
            var request = AssetBundle.LoadFromFileAsync(path);
            request.completed += _ => OnBundleLoaded(request);
            try
            {
                yield return request;
                while (!finished) yield return null;
            }
            finally
            {
                canceled = true;
            }
        }

        private void OnBundleLoaded(AssetBundleCreateRequest request)
        {
            bundle = request.assetBundle;
            if (canceled || bundle == null)
            {
                Complete(false, null, bundle == null ? "Asset Load1 ERR!" : null);
                return;
            }
            try
            {
                var assets = bundle.LoadAssetWithSubAssetsAsync<GameObject>(assetName);
                assets.completed += _ => OnAssetLoaded(assets);
            }
            catch
            {
                Complete(false, null, "Asset Load2 ERR!");
            }
        }

        private void OnAssetLoaded(AssetBundleRequest request)
        {
            if (canceled || request.asset == null)
            {
                Complete(false, null, request.asset == null ? "Asset Load2 ERR!" : null);
                return;
            }
            GameObject model = null;
            try
            {
                model = (GameObject)Object.Instantiate(request.asset);
                UnityUtility.AllSetLayer(model, layer);
            }
            catch
            {
                Complete(false, model, "Asset model Instantiate ERR!");
                return;
            }
            Complete(true, model, null);
        }

        private void Complete(bool success, GameObject model, string error)
        {
            bool transferred = false;
            try
            {
                if (canceled) return;
                if (error != null) Debug.LogError(error);
                if (result == null) return;
                result(success, success ? model : null);
                transferred = success;
            }
            catch
            {
                Debug.LogError("Asset model callback ERR!");
            }
            finally
            {
                if (!transferred && model != null) Object.Destroy(model);
                try { if (bundle != null) bundle.Unload(!transferred); }
                finally { bundle = null; finished = true; }
            }
        }
    }
}
