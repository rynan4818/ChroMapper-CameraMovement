using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChroMapper_CameraMovement.Util
{
    internal sealed class SceneResourceScope : IDisposable
    {
        private readonly List<Object> objects = new List<Object>();
        private readonly List<Action> cleanup = new List<Action>();
        private bool disposed;

        internal T Own<T>(T value) where T : Object
        {
            if (value == null) return value;
            if (disposed)
            {
                Object.Destroy(value);
                throw new ObjectDisposedException(nameof(SceneResourceScope));
            }
            if (!objects.Any(item => ReferenceEquals(item, value))) objects.Add(value);
            return value;
        }

        internal void AddCleanup(Action action)
        {
            if (disposed) action();
            else cleanup.Add(action);
        }

        internal void AttachTrack(AudioTimeSyncController audio, Track track)
        {
            var field = typeof(AudioTimeSyncController).GetField("otherTracks", BindingFlags.Instance | BindingFlags.NonPublic);
            var tracks = (Track[])field.GetValue(audio) ?? Array.Empty<Track>();
            if (tracks.Any(item => ReferenceEquals(item, track))) return;
            field.SetValue(audio, tracks.Concat(new[] { track }).ToArray());
            AddCleanup(() =>
            {
                if (audio == null) return;
                var current = (Track[])field.GetValue(audio);
                if (current != null)
                    field.SetValue(audio, current.Where(item => !ReferenceEquals(item, track)).ToArray());
            });
        }

        internal void SetLayer(GameObject root, int layer)
        {
            var original = root.GetComponentsInChildren<Transform>(true)
                .Select(item => (Object: item.gameObject, Layer: item.gameObject.layer)).ToArray();
            AddCleanup(() =>
            {
                foreach (var item in original)
                    if (item.Object != null && item.Object.layer == layer)
                        item.Object.layer = item.Layer;
            });
            UnityUtility.AllSetLayer(root, layer);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (int i = cleanup.Count - 1; i >= 0; i--)
                TryCleanup(cleanup[i]);
            cleanup.Clear();
            for (int i = objects.Count - 1; i >= 0; i--)
            {
                var owned = objects[i];
                TryCleanup(() =>
                {
                    if (owned == null) return;
                    if (owned is GameObject gameObject) gameObject.SetActive(false);
                    else if (owned is Behaviour behaviour) behaviour.enabled = false;
                    Object.Destroy(owned);
                });
            }
            objects.Clear();
        }

        private static void TryCleanup(Action action)
        {
            try { action(); }
            catch (Exception error) { Debug.LogError("CameraMovement cleanup failed: " + error); }
        }
    }
}
