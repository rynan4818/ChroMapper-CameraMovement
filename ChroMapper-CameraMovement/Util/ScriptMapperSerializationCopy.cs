using System;
using System.Collections.Generic;

namespace ChroMapper_CameraMovement.Util
{
    internal static class ScriptMapperSerializationCopy
    {
        private sealed class IdentityComparer : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
        }
        internal static object Copy(object value, Dictionary<object, object> seen = null, int depth = 0, string path = "map")
        {
            // Allocate shells first, then fill them iteratively. Host event Next/Prev
            // links can span the entire map and must not consume the call stack.
            if (seen == null) seen = new Dictionary<object, object>(new IdentityComparer());
            var pending = new Queue<Action>();
            var cloneMethod = typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            object Allocate(object source, string location)
            {
                if (source == null) return null;
                if (seen.TryGetValue(source, out var existing)) return existing;
                // Keep diagnostic paths bounded even for very long reference chains.
                if (location.Length > 240) location = "..." + location.Substring(location.Length - 200);
                if (source is SimpleJSON.JSONNode json) {
                    CheckJsonTree(json, new HashSet<object>(new IdentityComparer()), 0, location);
                    var jsonCopy = json.Clone();
                    seen[source] = jsonCopy;
                    return jsonCopy;
                }
                var type = source.GetType();
                if (source is System.Collections.IDictionary dictionary) {
                    var copy = (System.Collections.IDictionary)Activator.CreateInstance(type);
                    seen[source] = copy;
                    pending.Enqueue(() => {
                        foreach (System.Collections.DictionaryEntry entry in dictionary)
                            copy.Add(entry.Key, Allocate(entry.Value, location + ".dictionaryValue"));
                    });
                    return copy;
                }
                if (source is System.Collections.IList list) {
                    var copy = type.IsArray ? (System.Collections.IList)Array.CreateInstance(type.GetElementType(), list.Count) :
                        (System.Collections.IList)Activator.CreateInstance(type);
                    seen[source] = copy;
                    pending.Enqueue(() => {
                        for (int i = 0; i < list.Count; i++) {
                            var item = Allocate(list[i], location + "[" + i + "]");
                            if (type.IsArray) copy[i] = item; else copy.Add(item);
                        }
                    });
                    return copy;
                }
                if (!(source is Beatmap.Base.BaseItem)) return source;
                var result = cloneMethod.Invoke(source, null);
                seen[source] = result;
                pending.Enqueue(() => {
                    for (var current = type; current != typeof(object); current = current.BaseType)
                        foreach (var field in current.GetFields(System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                            field.SetValue(result, Allocate(field.GetValue(source), location + "." + field.Name));
                });
                return result;
            }
            var root = Allocate(value, path);
            while (pending.Count > 0) pending.Dequeue()();
            return root;
        }

        private static void CheckJsonTree(SimpleJSON.JSONNode node, HashSet<object> active, int depth, string path)
        {
            if (ReferenceEquals(node, null)) return;
            if (depth > 64 || !active.Add(node)) {
                ScriptMapperDiagnosticTrace.Write("JSON COPY GUARD depth=" + depth + " path=" + path + " type=" + node.GetType().FullName);
                throw new InvalidOperationException("Diagnostic JSON copy guard: cyclic or excessively deep data at " + path);
            }
            try {
                int index = 0;
                foreach (var child in node.Children) CheckJsonTree(child, active, depth + 1, path + ".json[" + index++ + "]");
            } finally { active.Remove(node); }
        }
    }
}
