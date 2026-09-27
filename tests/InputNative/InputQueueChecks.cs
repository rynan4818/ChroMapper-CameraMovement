using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.HarmonyPatches;
using ChroMapper_CameraMovement.UserInterface;
using HarmonyLib;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Call after NativeCallbacks and before PluginBindings:
// InputQueueChecks.Run(Check, () => Call(installer, "Update"));
// No settings files, devices, scene objects, or new CMInput instance are created.
internal static class InputQueueChecks
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private sealed class OwnerA { }
    private sealed class OwnerB { }
    private sealed class ForeignOwner { }
    private sealed class Probe { public void Receive(InputAction.CallbackContext context) { } }
    private static readonly Type MapA = typeof(CMInput.IActionsActions), MapB = typeof(CMInput.ISavingActions);
    private static readonly Type TextOwner = typeof(UITextInput);
    private static readonly Type[] PluginOwners = {
        typeof(UI), typeof(UITextInput), typeof(DefaultCameraController), typeof(PlusCameraController), typeof(OrbitCameraController)
    };
    private static List<Dispatch> activeTrace;
    private sealed class Dispatch
    {
        internal bool Enable;
        internal Type Owner;
        internal Type[] Maps;
    }

    internal static void Run(Action<bool, string> check, Action flushNative)
    {
        if (check == null || flushNative == null) throw new ArgumentNullException(check == null ? nameof(check) : nameof(flushNative));
        new Fixture(check, flushNative).Run();
    }

    private sealed class Fixture
    {
        private readonly Action<bool, string> check;
        private readonly Action flushNative;
        private readonly IList handlers = List("allEventHandlers"), disabled = List("disabledEventHandlers");
        private readonly IList nativeDisable = List("queuedToDisable"), nativeEnable = List("queuedToEnable");
        private readonly IDictionary uiDisable = UiDictionary("queuedToDisableByOwner"), uiEnable = UiDictionary("queuedToEnableByOwner");
        private readonly IDictionary uiStates = UiDictionary("keyEnableStateByOwner");
        private readonly List<Dispatch> trace = new List<Dispatch>();
        private readonly Type[] allOwners = PluginOwners.Concat(new[] { typeof(OwnerA), typeof(OwnerB), typeof(ForeignOwner) }).ToArray();
        private object actionHandler, saveHandler;

        internal Fixture(Action<bool, string> check, Action flushNative) { this.check = check; this.flushNative = flushNative; }

        internal void Run()
        {
            var host = CMInputCallbackInstaller.InputInstance;
            object installer = Field(typeof(CMInputCallbackInstaller), "instance").GetValue(null);
            Require(host != null && installer != null && activeTrace == null, "existing host/installer and non-nested fixture are required");
            Require(handlers.Count == 0 && disabled.Count == 0 && CoreInputCallbackPatch.WrappedCount == 0 && CoreInputCallbackPatch.Failure == null,
                "native callback registry is empty before fixture registration");
            Require(NativeQueuesEmpty() && UiQueuesEmpty() && uiStates.Count == 0,
                "both queue layers and owner states are empty at entry");
            var eventSystem = EventSystem.current != null ? EventSystem.current : UI.eventsystem;
            Require(!UI.TextInputLocked && !UI.inputFocusMoveActive && !UI.inputRoundActive && !UI.inputEndEdit && !UI.inputSelect &&
                Field(typeof(UI), "currentInputTextInput").GetValue(null) == null &&
                UiDictionary("focusMoveList").Count == 0 && (eventSystem == null || eventSystem.currentSelectedGameObject == null),
                "no text focus, pending input flags, registered fields, or selected object are borrowed");

            var stateFields = new[] { "currentInputTextInput", "focusMoveList", "inputFocusMoveActive", "inputRoundActive",
                "inputEndEdit", "inputSelect", "textInputLockActive", "<keyDisable>k__BackingField" }
                .Select(name => Field(typeof(UI), name)).ToArray();
            var savedStates = stateFields.ToDictionary(field => field, field => field.GetValue(null));
            var undo = host.asset.FindAction("Actions/Undo (Method 1)", true);
            var save = host.asset.FindAction("Saving/Save", true);
            bool undoEnabled = undo.enabled, saveEnabled = save.enabled;
            var harmony = new Harmony("camera.input.queue.checks." + Guid.NewGuid().ToString("N"));
            Exception failure = null;
            var cleanupErrors = new List<Exception>();
            bool ownsRegistrations = false;
            try
            {
                ownsRegistrations = true; // Entry was empty; registration failures must also be cleaned up.
                actionHandler = Register(undo, MapA);
                saveHandler = Register(save, MapB);
                Require(handlers.Count == 2 && !CMInputCallbackInstaller.IsActionMapDisabled(MapA) && !CMInputCallbackInstaller.IsActionMapDisabled(MapB),
                    "two enabled real installer handlers establish the queue fixture");
                activeTrace = trace;
                harmony.Patch(AccessTools.Method(typeof(CMInputCallbackInstaller), "DisableActionMaps"),
                    prefix: new HarmonyMethod(typeof(InputQueueChecks), nameof(OnDisable)));
                harmony.Patch(AccessTools.Method(typeof(CMInputCallbackInstaller), "ClearDisabledActionMaps"),
                    prefix: new HarmonyMethod(typeof(InputQueueChecks), nameof(OnEnable)));

                FinalRequests();
                OwnersAndMaps();
                DispatchOrder();
                SimultaneousTextFlags();
                Shutdown();
                ObserveShutdownWithBothFlags();
                Require(undo.enabled == undoEnabled && save.enabled == saveEnabled,
                    "queue checks change callback blockers without changing InputAction enablement");
            }
            catch (Exception e) { failure = e; }
            finally
            {
                activeTrace = null;
                Cleanup(() => harmony.UnpatchSelf(), cleanupErrors);
                // Discard unsent fixture requests before draining only fixture-owned native blockers.
                Cleanup(() => { uiDisable.Clear(); uiEnable.Clear(); uiStates.Clear(); UI.inputEndEdit = false; UI.inputSelect = false; }, cleanupErrors);
                if (ownsRegistrations)
                {
                    Cleanup(() => {
                        flushNative();
                        int rounds = handlers.Cast<object>().SelectMany(x => Blockers(x).Values.Cast<int>()).DefaultIfEmpty(0).Max();
                        for (int i = 0; i < rounds; i++)
                        {
                            foreach (var owner in allOwners) CMInputCallbackInstaller.ClearDisabledActionMaps(owner, new[] { MapA, MapB });
                            flushNative();
                        }
                        if (handlers.Cast<object>().Any(x => Blockers(x).Count != 0))
                            throw new InvalidOperationException("Unexpected native blocker remains on the fixture handlers.");
                    }, cleanupErrors);
                    Cleanup(() => {
                        // No callbacks existed at entry; refuse to remove an unexpected action's callback.
                        if (handlers.Cast<object>().Any(x => !ReferenceEquals(Field(x.GetType(), "EventObject").GetValue(x), undo) &&
                            !ReferenceEquals(Field(x.GetType(), "EventObject").GetValue(x), save)))
                            throw new InvalidOperationException("Unexpected callbacks appeared during the isolated queue fixture.");
                        typeof(CMInputCallbackInstaller).GetMethod("ClearAllEvents", Flags).Invoke(installer, null);
                    }, cleanupErrors);
                }
                foreach (var item in savedStates) Cleanup(() => item.Key.SetValue(null, item.Value), cleanupErrors);
                Cleanup(() => Require(handlers.Count == 0 && disabled.Count == 0 && NativeQueuesEmpty() && UiQueuesEmpty() && uiStates.Count == 0 &&
                    CoreInputCallbackPatch.WrappedCount == 0 && savedStates.All(x => Equals(x.Key.GetValue(null), x.Value)),
                    "fixture restores callback registrations, both queue layers, owner state, and input flags"), cleanupErrors);
            }
            if (cleanupErrors.Count != 0)
            {
                if (failure != null) cleanupErrors.Insert(0, failure);
                throw new AggregateException("Input queue checks or cleanup failed.", cleanupErrors);
            }
            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        }

        private void FinalRequests()
        {
            UI.DisableAction(typeof(OwnerA), new[] { MapA, MapA });
            UI.DisableAction(typeof(OwnerA), new[] { MapA });
            UI.EnableAction(typeof(OwnerA), new[] { MapA });
            Send();
            Require(Only(true, typeof(OwnerA), MapA), "Disable then Enable emits only the final Enable request");
            flushNative(); Require(Count(actionHandler, typeof(OwnerA)) == 0, "final Enable leaves no native blocker");
            UI.EnableAction(typeof(OwnerA), new[] { MapA, MapA }); Send();
            Require(trace.Count == 0 && NativeQueuesEmpty(), "repeated Enable is suppressed across frames");

            UI.EnableAction(typeof(OwnerA), new[] { MapB });
            UI.DisableAction(typeof(OwnerA), new[] { MapB, MapB });
            UI.DisableAction(typeof(OwnerA), new[] { MapB });
            Send();
            Require(Only(false, typeof(OwnerA), MapB), "Enable then Disable emits one final Disable despite repeated maps and requests");
            Require(Count(saveHandler, typeof(OwnerA)) == 0, "UI dispatch only queues native suppression until the installer updates");
            flushNative(); Require(Count(saveHandler, typeof(OwnerA)) == 1, "installer applies exactly one blocker for the final Disable");
            UI.DisableAction(typeof(OwnerA), new[] { MapB }); Send(); flushNative();
            Require(trace.Count == 0 && Count(saveHandler, typeof(OwnerA)) == 1, "repeated Disable does not increment native blocker reference counts");
            UI.EnableAction(typeof(OwnerA), new[] { MapB, MapB }); UI.EnableAction(typeof(OwnerA), new[] { MapB }); Send(); flushNative();
            Require(Only(true, typeof(OwnerA), MapB) && Count(saveHandler, typeof(OwnerA)) == 0, "one final Enable releases the single blocker");
        }

        private void OwnersAndMaps()
        {
            UI.DisableAction(typeof(OwnerA), new[] { MapA, MapB }); UI.DisableAction(typeof(OwnerB), new[] { MapA }); Send(); flushNative();
            Require(Count(actionHandler, typeof(OwnerA)) == 1 && Count(actionHandler, typeof(OwnerB)) == 1 &&
                Count(saveHandler, typeof(OwnerA)) == 1 && Count(saveHandler, typeof(OwnerB)) == 0,
                "owner and action-map identities form independent blocker keys");
            UI.EnableAction(typeof(OwnerA), new[] { MapA }); Send(); flushNative();
            Require(Count(actionHandler, typeof(OwnerA)) == 0 && Count(actionHandler, typeof(OwnerB)) == 1 &&
                Count(saveHandler, typeof(OwnerA)) == 1 && CMInputCallbackInstaller.IsActionMapDisabled(MapA),
                "releasing one owner/map preserves the other owner and the other map");
            UI.EnableAction(typeof(OwnerB), new[] { MapA }); UI.EnableAction(typeof(OwnerA), new[] { MapB }); Send(); flushNative();
            Require(!CMInputCallbackInstaller.IsActionMapDisabled(MapA) && !CMInputCallbackInstaller.IsActionMapDisabled(MapB),
                "the native handlers resume when the last owners release");
        }

        private void DispatchOrder()
        {
            UI.DisableAction(typeof(OwnerA), new[] { MapB }); Send(); flushNative();
            UI.EnableAction(typeof(OwnerA), new[] { MapB }); // Deliberately request Enable first.
            UI.DisableAction(typeof(OwnerB), new[] { MapA }); Send();
            Require(trace.Count == 2 && Matches(trace[0], false, typeof(OwnerB), MapA) && Matches(trace[1], true, typeof(OwnerA), MapB),
                "UI dispatch sends Disable before Enable regardless of request order");
            Require(Count(actionHandler, typeof(OwnerB)) == 0 && Count(saveHandler, typeof(OwnerA)) == 1,
                "both directions remain deferred until the native queue update");
            flushNative();
            Require(Count(actionHandler, typeof(OwnerB)) == 1 && Count(saveHandler, typeof(OwnerA)) == 0, "native update applies both dispatched directions");
            UI.EnableAction(typeof(OwnerB), new[] { MapA }); Send(); flushNative();
        }

        private void SimultaneousTextFlags()
        {
            UI.DisableAction(TextOwner, new[] { MapB }); UI.DisableAction(typeof(OwnerB), new[] { MapB }); Send(); flushNative();
            UI.DisableAction(TextOwner, new[] { MapA }); UI.EnableAction(TextOwner, new[] { MapB });
            UI.DisableAction(typeof(OwnerA), new[] { MapA }); UI.EnableAction(typeof(OwnerB), new[] { MapB });
            UI.inputEndEdit = true; UI.inputSelect = true; Send();
            Require(trace.Count == 0 && NativeQueuesEmpty() && !UI.inputEndEdit && !UI.inputSelect,
                "simultaneous end/select clears its flags and defers all native dispatch for this call");
            flushNative();
            Require(Count(actionHandler, typeof(OwnerA)) == 0 && Count(saveHandler, TextOwner) == 1 && Count(saveHandler, typeof(OwnerB)) == 1,
                "the deferred call does not yet change native blockers");
            Send(); flushNative();
            Require(trace.Count == 2 && Matches(trace[0], false, typeof(OwnerA), MapA) && Matches(trace[1], true, typeof(OwnerB), MapB),
                "the next call preserves other owners' requests but discards both text-owner queues");
            Require(Count(actionHandler, TextOwner) == 0 && Count(actionHandler, typeof(OwnerA)) == 1 &&
                Count(saveHandler, TextOwner) == 1 && Count(saveHandler, typeof(OwnerB)) == 0,
                "discarded text requests leave their original native states unchanged");
            UI.DisableAction(TextOwner, new[] { MapA }); Send();
            Require(trace.Count == 0, "discarding text queues does not roll back the remembered requested state");
            // Toggle the requested state without flushing the intermediate Disable, then release.
            UI.DisableAction(TextOwner, new[] { MapB }); UI.EnableAction(TextOwner, new[] { MapB });
            UI.EnableAction(TextOwner, new[] { MapA }); UI.EnableAction(typeof(OwnerA), new[] { MapA }); Send(); flushNative();
            Require(Blockers(actionHandler).Count == 0 && Blockers(saveHandler).Count == 0, "text-owner characterization leaves no blockers for the shutdown cases");
        }

        private void Shutdown()
        {
            BlockPluginAndForeignOwners();
            Require(PluginOwners.All(x => Count(actionHandler, x) == 1) && Count(actionHandler, typeof(ForeignOwner)) == 1,
                "shutdown starts with five plugin owners and a separate foreign blocker");
            trace.Clear(); UI.ReleasePluginActionMapLocksForShutdown();
            Require(PluginOwners.All(x => Count(actionHandler, x) == 0) && Count(actionHandler, typeof(ForeignOwner)) == 1 &&
                CMInputCallbackInstaller.IsActionMapDisabled(MapA), "shutdown releases plugin owners immediately while retaining the foreign owner");
            Require(trace.Count == 5 && trace.All(x => x.Enable && PluginOwners.Contains(x.Owner) && x.Maps.Contains(MapA)) &&
                trace.Select(x => x.Owner).Distinct().Count() == 5 && NativeQueuesEmpty() && UiQueuesEmpty(),
                "shutdown dispatches only the five plugin owners and flushes the installer queues");
            CMInputCallbackInstaller.ClearDisabledActionMaps(typeof(ForeignOwner), new[] { MapA }); flushNative();
            Require(!CMInputCallbackInstaller.IsActionMapDisabled(MapA), "the foreign owner retains control of its own final release");
        }

        private void ObserveShutdownWithBothFlags()
        {
            BlockPluginAndForeignOwners();
            string before = Counts();
            UI.inputEndEdit = true; UI.inputSelect = true;
            UI.ReleasePluginActionMapLocksForShutdown();
            string released = Counts();
            int pendingDisableOwners = uiDisable.Count, pendingEnableOwners = uiEnable.Count;
            UI.ResetTransientStateForShutdown(false);
            Console.WriteLine("OBSERVE InputQueue shutdown with end/select: before=" + before + "; afterRelease=" + released +
                "; pendingUIOwners=" + pendingDisableOwners + "/" + pendingEnableOwners + "; afterReset=" + Counts() +
                "; nativeDisabled=" + CMInputCallbackInstaller.IsActionMapDisabled(MapA));
            Require(PluginOwners.All(x => Count(actionHandler, x) == 0) && Count(actionHandler, typeof(ForeignOwner)) == 1,
                "shutdown releases all plugin blockers even when end/select occur together");
            UI.ReleasePluginActionMapLocksForShutdown();
            Require(PluginOwners.All(x => Count(actionHandler, x) == 0) && Count(actionHandler, typeof(ForeignOwner)) == 1 && NativeQueuesEmpty() && UiQueuesEmpty(),
                "repeated shutdown remains safe and keeps the foreign blocker");
            UI.DisableAction(typeof(OwnerB), new[] { MapB });
            UI.ReleasePluginActionMapLocksForShutdown();
            Require(Count(saveHandler, typeof(OwnerB)) == 1 && NativeQueuesEmpty() && UiQueuesEmpty(),
                "shutdown still dispatches another owner's pending request");
            UI.EnableAction(typeof(OwnerB), new[] { MapB }); Send(); flushNative();
        }

        private void BlockPluginAndForeignOwners()
        {
            UI.DisableAction(new[] { MapA }); // Public default-owner overload must retain typeof(UI).
            foreach (var owner in PluginOwners.Where(x => x != typeof(UI))) UI.DisableAction(owner, new[] { MapA });
            CMInputCallbackInstaller.DisableActionMaps(typeof(ForeignOwner), new[] { MapA }); Send(); flushNative();
        }
        private string Counts() => string.Join(",", PluginOwners.Concat(new[] { typeof(ForeignOwner) }).Select(x => x.Name + ":" + Count(actionHandler, x)));
        private void Send() { trace.Clear(); UI.QueuedActionMaps(); }
        private bool Only(bool enable, Type owner, Type map) => trace.Count == 1 && Matches(trace[0], enable, owner, map);
        private bool NativeQueuesEmpty() => nativeDisable.Count == 0 && nativeEnable.Count == 0;
        private bool UiQueuesEmpty() => uiDisable.Count == 0 && uiEnable.Count == 0;
        private void Require(bool condition, string description)
        { check(condition, "Input queue: " + description); if (!condition) throw new InvalidOperationException(description); }
        private object Register(InputAction action, Type map)
        {
            typeof(CMInputCallbackInstaller).GetMethod("AddEventHandler", Flags).Invoke(null,
                new object[] { typeof(InputAction).GetEvent("performed"), action, new Probe(), typeof(Probe).GetMethod(nameof(Probe.Receive)), map });
            return handlers[handlers.Count - 1];
        }
    }

    private static void OnDisable(Type __0, IEnumerable<Type> __1) => activeTrace?.Add(new Dispatch { Owner = __0, Maps = __1.ToArray(), Enable = false });
    private static void OnEnable(Type __0, IEnumerable<Type> __1) => activeTrace?.Add(new Dispatch { Owner = __0, Maps = __1.ToArray(), Enable = true });
    private static bool Matches(Dispatch value, bool enable, Type owner, Type map) => value.Enable == enable && value.Owner == owner && value.Maps.SequenceEqual(new[] { map });
    private static FieldInfo Field(Type type, string name) => type.GetField(name, Flags) ?? throw new MissingFieldException(type.FullName, name);
    private static IList List(string name) => (IList)Field(typeof(CMInputCallbackInstaller), name).GetValue(null);
    private static IDictionary UiDictionary(string name) => (IDictionary)Field(typeof(UI), name).GetValue(null);
    private static IDictionary Blockers(object entry) => (IDictionary)Field(entry.GetType(), "Blockers").GetValue(entry);
    private static int Count(object entry, Type owner) => Blockers(entry).Contains(owner) ? (int)Blockers(entry)[owner] : 0;
    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
}
