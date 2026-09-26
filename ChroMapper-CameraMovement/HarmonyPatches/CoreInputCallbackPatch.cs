using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ChroMapper_CameraMovement.Input;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChroMapper_CameraMovement.HarmonyPatches
{
    // Decorate the actual delegates registered by ChroMapper. This also covers inherited/generic consumers,
    // and keeps native Blockers, cancellation forwarding and subscribe/unsubscribe bookkeeping intact.
    [HarmonyPatch(typeof(CMInputCallbackInstaller), "AddEventHandler")]
    internal static class CoreInputCallbackPatch
    {
        private static readonly FieldInfo Handlers = AccessTools.Field(typeof(CMInputCallbackInstaller), "allEventHandlers");
        private static readonly HashSet<object> Wrapped = new HashSet<object>();
        internal static int WrappedCount => Wrapped.Count;
        internal static string Failure { get; private set; }
        private static void Postfix()
        {
            var list = Handlers?.GetValue(null) as IList;
            if (list?.Count > 0) Wrap(list[list.Count - 1]);
        }
        internal static void WrapExisting()
        {
            var list = Handlers?.GetValue(null) as IList;
            if (list == null) { Failure = "ChroMapper input callback API was not found."; return; }
            foreach (var entry in list) Wrap(entry);
        }
        private static void Wrap(object entry)
        {
            if (Wrapped.Contains(entry)) return;
            try
            {
                var type = entry.GetType();
                var handlerField = AccessTools.Field(type, "Handler");
                var original = (Action<InputAction.CallbackContext>)handlerField.GetValue(entry);
                var eventInfo = (EventInfo)AccessTools.Field(type, "EventInfo").GetValue(entry);
                var eventObject = AccessTools.Field(type, "EventObject").GetValue(entry);
                var disabled = (bool)AccessTools.Field(type, "IsDisabled").GetValue(entry);
                Action<InputAction.CallbackContext> filtered = context => {
                    // Always deliver release: a key that began before a policy change must be able to stop.
                    if (context.canceled || !CoreInputPolicy.Blocked(context.action)) original(context);
                };
                handlerField.SetValue(entry, filtered);
                if (!disabled)
                {
                    eventInfo.RemoveEventHandler(eventObject, original);
                    eventInfo.AddEventHandler(eventObject, filtered);
                }
                Wrapped.Add(entry);
            }
            catch (Exception e) { Failure = "Individual input restrictions unavailable: " + e.Message; Debug.LogError(Failure); }
        }
        internal static void Clear() { Wrapped.Clear(); Failure = null; }
    }
    [HarmonyPatch(typeof(CMInputCallbackInstaller), "ClearAllEvents")]
    internal static class CoreInputClearPatch
    { private static void Postfix() => CoreInputCallbackPatch.Clear(); }
}
