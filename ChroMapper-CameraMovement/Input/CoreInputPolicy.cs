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
            => CoreInputBindingInfo.Bindings(action, defaults);
        internal static string Conflict(ShortcutBinding candidate, InputSettings draft, ShortcutDefinition definition)
            => CoreInputBindingInfo.Conflict(candidate, draft, definition);
        internal static bool Overlap(ShortcutDefinition a, ShortcutDefinition b)
        {
            if (a.Category == "Text Input" || b.Category == "Text Input") return a.Category == b.Category;
            if (a.Category == b.Category) return true;
            return (a.Category == "General" || a.Category == "Bookmarks") && (b.Category == "General" || b.Category == "Bookmarks");
        }
        internal static void Dispose()
        { Capturing = false; CoreInputBindingInfo.Dispose(); }
    }
}
