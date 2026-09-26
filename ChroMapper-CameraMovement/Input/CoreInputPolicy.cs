using InputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;
using System;
using System.Collections.Generic;
using System.Linq;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using UnityEngine.InputSystem;

namespace ChroMapper_CameraMovement.Input
{
    internal static class CoreInputPolicy
    {
        private static readonly HashSet<string> AllowedMaps = new HashSet<string> {
            "Beatmap Objects", "Saving", "Timeline", "Bookmarks", "Editor Scale", "Song Speed", "Playback",
            "UI Mode", "Pause Menu", "Audio", "Lightshow", "Debug", "MenusExtended", "Platform Disableable Objects",
            "Refresh Map", "Event UI", "Workflows"
        };
        private static readonly HashSet<string> TextAllowedMaps = new HashSet<string> { "Beatmap Objects", "Saving", "Timeline" };
        internal static bool Capturing { get; set; }
        internal static bool CameraActive => CameraMovementController.defaultCamera?.canDefaultCamera == true ||
            CameraMovementController.plusCamera?.canPlusCamera == true || CameraMovementController.orbitCamera?.canOrbitCamera == true;
        internal static CoreInputRule DefaultRule(string map) => new CoreInputRule {
            Normal = !AllowedMaps.Contains(map), Camera = map == "Timeline" || map == "Playback"
        };
        internal static InputAction[] Actions() => CMInputCallbackInstaller.InputInstance?.asset.actionMaps.SelectMany(x => x.actions).ToArray() ?? Array.Empty<InputAction>();
        internal static string Id(InputAction action) => action.actionMap.name + "/" + action.name;
        internal static bool Internal(InputAction action) => action.actionMap.name.StartsWith("+") || action.name.StartsWith("+");
        internal static CoreInputRule EffectiveRule(InputSettings settings, InputAction action)
        {
            if (!Internal(action)) return settings.Rule(action.actionMap.name, action.name);
            // Internal position/axis updates follow their consumers. Timeline wheel remains a user-facing function.
            if (action.actionMap.name == "Timeline") return settings.Rule(action.actionMap.name, action.name);
            if (action.actionMap.name == "+Utils")
            {
                // Preserve the legacy default, but restore shared mouse/window position tracking when
                // the user allows an operation previously blocked. Placement and action containers need it.
                bool needsTracking = settings.CoreRules.Any(pair => {
                    int slash = pair.Key.IndexOf('/');
                    if (slash < 1) return false;
                    var prior = DefaultRule(pair.Key.Substring(0, slash));
                    return (prior.Normal && !pair.Value.Normal) || (prior.Camera && !pair.Value.Camera);
                });
                return new CoreInputRule { Normal = !needsTracking };
            }
            var siblings = action.actionMap.actions.Where(x => !x.name.StartsWith("+")).ToArray();
            if (action.actionMap.name.StartsWith("+") || siblings.Length == 0) return DefaultRule(action.actionMap.name);
            return new CoreInputRule { Normal = siblings.All(x => settings.Rule(x.actionMap.name, x.name).Normal),
                Camera = siblings.All(x => settings.Rule(x.actionMap.name, x.name).Camera) };
        }
        internal static bool Editable(InputAction action) => !Internal(action) || action.actionMap.name == "Timeline";

        internal static string Reason(InputAction action)
        {
            if (action?.actionMap == null) return "";
            if (Capturing && action.actionMap.name != "+Utils") return "Setting key";
            if (!Options.Instance.cameraMovementEnable) return "";
            if (UI.TextInputLocked && !TextAllowedMaps.Contains(action.actionMap.name)) return "Typing";
            if (!UI.keyDisable) return "";
            var rule = EffectiveRule(InputSettings.Current, action);
            if (rule.Normal) return "Blocked: Normal";
            if (CameraActive && rule.Camera) return "Blocked: Camera";
            return "";
        }
        internal static bool Blocked(InputAction action) => Reason(action).Length != 0;
        internal static string Status(InputAction action)
        {
            var reason = Reason(action);
            if (reason.Length != 0) return reason;
            if (!action.enabled) return "Blocked by ChroMapper";
            var typeName = "I" + new string(action.actionMap.name.Where(char.IsLetterOrDigit).ToArray()) + "Actions";
            var type = typeof(CMInput).GetNestedType(typeName);
            if (type != null && CMInputCallbackInstaller.IsActionMapDisabled(type)) return "Blocked by other UI";
            return "Allowed by CameraMovement";
        }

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
                if (draft.Binding(other.Id).Signature == candidate.Signature && Overlap(definition, other))
                    warnings.Add("CameraMovement: " + other.Name);
            }
            if (defaults == null) defaults = new CMInput();
            var seen = new HashSet<string>();
            foreach (var action in Actions().Concat(defaults.asset.actionMaps.SelectMany(x => x.actions)))
            {
                if (Internal(action)) continue;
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
        internal static bool Overlap(ShortcutDefinition a, ShortcutDefinition b)
        {
            if (a.Category == "Text Input" || b.Category == "Text Input") return a.Category == b.Category;
            if (a.Category == b.Category) return true;
            return (a.Category == "General" || a.Category == "Bookmarks") && (b.Category == "General" || b.Category == "Bookmarks");
        }
        internal static void Dispose()
        { Capturing = false; defaults?.Dispose(); defaults = null; }
    }
}
