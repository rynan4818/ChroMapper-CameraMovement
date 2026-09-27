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
        private readonly Dictionary<(Object, string), object> values = new Dictionary<(Object, string), object>();

        private sealed class OwnedValue<T>
        {
            private readonly Object target;
            private readonly Func<T> read;
            private readonly Action<T> write;
            private readonly T original;
            private T last;
            private bool changed;
            internal OwnedValue(Object target, Func<T> read, Action<T> write)
            { this.target = target; this.read = read; this.write = write; original = read(); }
            internal void Change(Action action)
            {
                try { action(); }
                finally { if (target != null) { last = read(); changed = true; } }
            }
            internal void Restore()
            {
                if (target != null && changed && EqualityComparer<T>.Default.Equals(read(), last))
                    write(original);
            }
        }

        internal void ChangeValue<T>(Object target, string property, Func<T> read, Action<T> write, Action change)
        {
            if (disposed || target == null) return;
            var key = (target, property);
            if (!values.TryGetValue(key, out var entry))
            {
                var value = new OwnedValue<T>(target, read, write);
                values.Add(key, value);
                AddCleanup(value.Restore);
                entry = value;
            }
            ((OwnedValue<T>)entry).Change(change);
        }

        internal void SetValue<T>(Object target, string property, Func<T> read, Action<T> write, T value)
            => ChangeValue(target, property, read, write, () => write(value));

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
            values.Clear();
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
