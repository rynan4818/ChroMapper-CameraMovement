using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;

namespace ChroMapper_CameraMovement.Input
{
    // Binding descriptions and conflict warnings own their default-input lookup separately from runtime blocking.
    internal static class CoreInputBindingInfo
    {
        internal static IEnumerable<ShortcutBinding> Bindings(InputAction action, bool defaults = false)
        {
            var parts = new List<string>();
            string kind = null;
            foreach (var binding in action.bindings)
            {
                string path = defaults ? binding.path : binding.effectivePath;
                if (binding.isComposite)
                {
                    foreach (var item in Expand(kind, parts)) yield return item;
                    parts.Clear(); kind = path;
                }
                else if (binding.isPartOfComposite) { if (!string.IsNullOrEmpty(path)) parts.Add(ShortcutBinding.Normalize(path)); }
                else
                {
                    foreach (var item in Expand(kind, parts)) yield return item;
                    parts.Clear(); kind = null;
                    if (!string.IsNullOrEmpty(path)) yield return new ShortcutBinding { Key = ShortcutBinding.Normalize(path) };
                }
            }
            foreach (var item in Expand(kind, parts)) yield return item;
        }
        private static IEnumerable<ShortcutBinding> Expand(string kind, List<string> parts)
        {
            if (parts.Count == 0) yield break;
            if (kind != null && kind.IndexOf("Modifier", StringComparison.OrdinalIgnoreCase) >= 0 && parts.Count >= 2)
                yield return new ShortcutBinding { Key = parts.Last(), Modifiers = parts.Take(parts.Count - 1).Select(x => ShortcutBinding.Modifier(x) ?? x).ToArray() }.Normalized();
            else foreach (var path in parts) yield return new ShortcutBinding { Key = path };
        }
        private static CMInput defaults;
        internal static string Conflict(ShortcutBinding candidate, InputSettings draft, ShortcutDefinition definition)
        {
            if (candidate.Key.Length == 0) return "";
            var warnings = new List<string>();
            foreach (var other in ShortcutCatalog.All.Where(x => x.Id != definition.Id))
            {
                if (draft.Binding(other.Id).Signature == candidate.Signature && CoreInputPolicy.Overlap(definition, other))
                    warnings.Add("CameraMovement: " + other.Name);
            }
            if (defaults == null) defaults = new CMInput();
            var seen = new HashSet<string>();
            foreach (var action in CoreInputPolicy.Actions().Concat(defaults.asset.actionMaps.SelectMany(x => x.actions)))
            {
                if (CoreInputPolicy.Internal(action)) continue;
                foreach (var binding in Bindings(action))
                {
                    if (!string.Equals(binding.Key, candidate.Key, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!binding.Modifiers.All(candidate.Modifiers.Contains) && !candidate.Modifiers.All(binding.Modifiers.Contains)) continue;
                    var label = action.actionMap.name + " / " + action.name.TrimStart('=');
                    if (seen.Add(label)) warnings.Add("ChroMapper: " + label);
                }
            }
            return string.Join("; ", warnings);
        }
        internal static void Dispose()
        { defaults?.Dispose(); defaults = null; }
    }
}
