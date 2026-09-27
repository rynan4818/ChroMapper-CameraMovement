using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ChroMapper_CameraMovement.Util;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class AssetBundleLifetimeChecks
{
    public static IEnumerator Run(string[] args)
    {
        int count = 0;
        void Check(bool value, string message) { count++; if (!value) throw new Exception("AssetBundle lifetime: " + message); }
        string path = Path.GetFullPath(Path.Combine(args[0], "../../fixtures-compatible/ownedmodels"));
        var models = new List<GameObject>();
        int Loaded() => AssetBundle.GetAllLoadedAssetBundles().Count(bundle => bundle.name == "ownedmodels");
        IEnumerator Drive(IEnumerator routine)
        {
            while (routine.MoveNext())
            {
                var operation = routine.Current as AsyncOperation;
                Console.WriteLine("OBSERVE native yield: " + routine.Current?.GetType().FullName + "; async=" + (operation != null));
                if (operation != null)
                {
                    while (!operation.isDone) yield return null;
                    Console.WriteLine("OBSERVE native ready: " + operation.isDone);
                }
                else yield return null;
            }
        }
        Check(File.Exists(path) && Loaded() == 0, "owned fixture exists and has no prior loaded instance");
        try
        {
            var probe = AssetBundle.LoadFromFile(path);
            Check(probe != null && probe.name == "ownedmodels", "fixture bundle opens with the expected identity");
            Console.WriteLine("OBSERVE fixture assets: " + string.Join(",", probe.GetAllAssetNames()));
            probe.Unload(true);
            foreach (string name in new[] { "_CustomAvatar", "_CustomSaber" })
            {
                int calls = 0; GameObject received = null;
                var load = Drive(UnityUtility.AssetLoadCoroutine(path, name, 25, (ok, model) => {
                    calls++; if (model != null) models.Add(model); if (ok) received = model;
                }));
                while (load.MoveNext()) yield return load.Current;
                Check(calls == 1 && received != null, name + " loads one native prefab");
                Check(received.GetComponentsInChildren<Transform>(true).All(child => child.gameObject.layer == 25), name + " sets all child layers");
                Check(Loaded() == 0, name + " unloads bundle after successful transfer");
            }
            int completed = 0;
            var canceled = UnityUtility.AssetLoadCoroutine(path, "_CustomAvatar", 25, (_, model) => {
                completed++; if (model != null) models.Add(model);
            });
            Check(canceled.MoveNext(), "native file load begins before cancellation");
            var pending = canceled.Current as AssetBundleCreateRequest;
            Check(pending != null, "first yield exposes the actual native request");
            ((IDisposable)canceled).Dispose();
            while (!pending.isDone) yield return null;
            yield return null; yield return null;
            Check(completed == 0 && Loaded() == 0, "cancel during native file load unloads without callback");

            int failures = 0;
            var missing = Drive(UnityUtility.AssetLoadCoroutine(path, "_MissingFixtureAsset", 25, (ok, model) => {
                if (!ok && model == null) failures++;
            }));
            while (missing.MoveNext()) yield return missing.Current;
            Check(failures == 1 && Loaded() == 0, "missing prefab reports failure once and unloads");

            int throwingCalls = 0; GameObject rejected = null;
            var throwing = Drive(UnityUtility.AssetLoadCoroutine(path, "_CustomAvatar", 25, (ok, model) => {
                throwingCalls++; rejected = model; if (model != null) models.Add(model);
                throw new InvalidOperationException("expected consumer failure");
            }));
            while (throwing.MoveNext()) yield return throwing.Current;
            yield return null;
            Check(throwingCalls == 1 && rejected == null && Loaded() == 0, "throwing consumer destroys undelivered model and does not receive a second callback");

            var noConsumer = Drive(UnityUtility.AssetLoadCoroutine(path, "_CustomAvatar", 25, null));
            while (noConsumer.MoveNext()) yield return noConsumer.Current;
            yield return null;
            Check(Loaded() == 0 && Resources.FindObjectsOfTypeAll<GameObject>().Count(go => go.name == "_CustomAvatar(Clone)") == 1,
                "null consumer leaves only the previously accepted avatar");
            Console.WriteLine("PASS asset bundle lifetime checks=" + count);
        }
        finally
        {
            foreach (var model in models) if (model != null) Object.DestroyImmediate(model);
            foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles().Where(bundle => bundle.name == "ownedmodels").ToArray()) bundle.Unload(true);
        }
    }
}
