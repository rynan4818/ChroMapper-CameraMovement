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
    internal static class CameraInputBindings
    {
        private sealed class Registration
        {
            internal InputAction Action;
            internal Action Build;
            internal Func<ShortcutBinding> Binding;
            internal bool Exact;
        }
        private static readonly Dictionary<InputAction, Registration> registered = new Dictionary<InputAction, Registration>();
        internal static void Single(InputAction action, string id)
        {
            Register(action, () => Add(action, InputSettings.Current.Binding(id)),
                () => InputSettings.Current.Binding(id), ShortcutCatalog.Find(id).Exact);
        }
        internal static void Combination(InputAction action, string keyId, string modifierId)
        {
            ShortcutBinding Binding()
            {
                var b = InputSettings.Current.Binding(keyId).Copy();
                var modifier = InputSettings.Current.Binding(modifierId).Key;
                if (modifier.Length == 0) return new ShortcutBinding();
                b.Modifiers = b.Modifiers.Concat(new[] { ShortcutBinding.Modifier(modifier) ?? modifier }).Distinct().OrderBy(x => x).ToArray();
                return b;
            }
            Register(action, () => Add(action, Binding()), Binding, true);
        }
        internal static void Axis(InputAction action, string composite, params string[] partAndId)
        {
            Register(action, () => {
                if (!Enumerable.Range(0, partAndId.Length / 2).Any(i => InputSettings.Current.Binding(partAndId[i * 2 + 1]).Key.Length != 0)) return;
                var syntax = action.AddCompositeBinding(composite);
                for (int i = 0; i < partAndId.Length; i += 2)
                {
                    var key = InputSettings.Current.Binding(partAndId[i + 1]).Key;
                    if (key.Length != 0) syntax = syntax.With(partAndId[i], key);
                }
            }, null, false);
        }
        private static void Register(InputAction action, Action builder, Func<ShortcutBinding> binding, bool exact)
        {
            var entry = new Registration { Action = action, Build = builder, Binding = binding, Exact = exact };
            registered[action] = entry;
            Rebuild(entry);
        }
        private static void Add(InputAction action, ShortcutBinding binding)
        {
            if (binding.Key.Length == 0) return;
            if (binding.Modifiers.Length == 0) action.AddBinding(binding.Key);
            else if (binding.Modifiers.Length == 1) action.AddCompositeBinding("ButtonWithOneModifier")
                .With("modifier", binding.Modifiers[0]).With("button", binding.Key);
            else if (binding.Modifiers.Length == 2) action.AddCompositeBinding("ButtonWithTwoModifiers")
                .With("modifier1", binding.Modifiers[0]).With("modifier2", binding.Modifiers[1]).With("button", binding.Key);
        }
        private static void Rebuild(Registration entry)
        {
            bool enabled = entry.Action.enabled;
            entry.Action.Disable();
            while (entry.Action.bindings.Count > 0) entry.Action.ChangeBinding(0).Erase();
            entry.Build();
            if (enabled) entry.Action.Enable();
        }
        internal static bool ShouldDispatch(InputAction.CallbackContext context)
        {
            if (context.canceled) return true;
            if (CoreInputPolicy.Capturing) return false;
            if (!registered.TryGetValue(context.action, out var entry) || !entry.Exact) return true;
            return ModifiersMatch(entry.Binding(), Keyboard.current);
        }
        internal static bool ModifiersMatch(ShortcutBinding binding, Keyboard keyboard)
        {
            if (keyboard == null) return binding.Modifiers.Length == 0;
            string mainModifier = ShortcutBinding.Modifier(binding.Key);
            bool Expected(string modifier) => binding.Modifiers.Contains(modifier) || mainModifier == modifier;
            return keyboard.ctrlKey.isPressed == Expected("<Keyboard>/ctrl") &&
                keyboard.shiftKey.isPressed == Expected("<Keyboard>/shift") &&
                keyboard.altKey.isPressed == Expected("<Keyboard>/alt");
        }
        internal static void Reapply()
        {
            StopHolds();
            foreach (var entry in registered.Values.ToArray()) Rebuild(entry);
            RefreshEnabled();
        }
        internal static void StopHolds()
        {
            CameraMovementController.orbitCamera?.Deactivate();
            CameraMovementController.plusCamera?.Deactivate();
            CameraMovementController.defaultCamera?.Deactivate();
            if (Plugin.movement != null) Plugin.movement.dragWindowKeyEnable = false;
        }
        internal static void RefreshEnabled()
        {
            if (Plugin.movement == null || CameraMovementController.previewAction == null) return;
            if (CoreInputPolicy.Capturing || UI.TextInputLocked || UI._inputSettingsMenu?.IsOpen == true) Plugin.movement.KeyDisable();
            else Plugin.movement.KeyEnable();
            if (!CoreInputPolicy.Capturing && !UI.TextInputLocked && Options.Instance.cameraMovementEnable && UI._inputSettingsMenu?.IsOpen == true)
                CameraMovementController.dragWindowsAction?.Enable();
            BookmarkShortcuts.RefreshEnabled();
        }
        internal static void Forget(InputAction action) { if (action != null) registered.Remove(action); }
    }
}
