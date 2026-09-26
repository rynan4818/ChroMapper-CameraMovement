using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ChroMapper_CameraMovement.Util;

// Run after Program.Scheduling(), passing the existing unique Scratch directory.
// Uses the linked CommandCheckSession contract; no scene objects or persistent settings.
internal static class CommandCheckSessionChecks
{
    internal static void Run(Action<bool, string> check, string scratchDirectory)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        if (string.IsNullOrWhiteSpace(scratchDirectory)) throw new ArgumentException("Scratch directory is required.", nameof(scratchDirectory));
        FaultAndRecovery(check);
        StaleCompletion(check, false);
        StaleCompletion(check, true);
        CurrentCancellation(check);
        foreach (string outcome in new[] { "success", "fault", "cancel" }) DisposeWhileRunning(check, outcome);
        Dependencies(check, scratchDirectory);
        NullReadsAndCompletedDispose(check);
    }

    private static void FaultAndRecovery(Action<bool, string> check)
    {
        using (var test = new SessionCase())
        {
            test.Start();
            test.Gates[0].Completion.SetException(new AggregateException(new InvalidOperationException("session worker fault")));
            test.WaitForWorker();
            Check(check, test.Session.Result == null && test.Notifications.SequenceEqual(new[] { "<null>" }),
                "worker completion does not publish until the caller ticks");
            test.Tick();
            Check(check, test.Session.Result?.Status == "Error" && !test.Session.Result.Valid &&
                !test.Session.Result.Warning && test.Session.Result.Details.Contains("System.InvalidOperationException: session worker fault"),
                "current worker fault publishes its base exception as an error result");
            Check(check, test.Notifications.SequenceEqual(new[] { "<null>", "Error" }) &&
                test.NotificationThreads.All(t => t == test.CallerThread) && test.CaptureThreads.All(t => t == test.CallerThread) &&
                test.Gates[0].Thread != test.CallerThread,
                "capture and Changed run on the caller while generation runs on a worker");
            test.Session.Invalidate(test.Frame);
            Check(check, test.Session.Result == null && test.Notifications.SequenceEqual(new[] { "<null>", "Error", "<null>" }),
                "invalidating a failed result clears it and notifies synchronously");
            test.Tick(); test.Gates[1].WaitEntered();
            var recovered = new CommandCheckResult { Status = "recovered", Valid = true };
            test.Gates[1].Completion.SetResult(recovered); test.Deliver();
            Check(check, ReferenceEquals(test.Session.Result, recovered) && test.Captures == 2 &&
                test.Notifications.SequenceEqual(new[] { "<null>", "Error", "<null>", "recovered" }),
                "a new revision can recover after a worker fault");
            test.Tick(); test.Tick();
            Check(check, ReferenceEquals(test.Session.Result, recovered) && test.Captures == 2 && test.Calls == 2 && test.Notifications.Count == 4,
                "idle ticks neither recapture nor redeliver a completed result");
        }
    }

    private static void StaleCompletion(Action<bool, string> check, bool canceled)
    {
        using (var test = new SessionCase())
        {
            test.Start(); test.Session.Invalidate(test.Frame);
            if (canceled) test.Gates[0].Completion.SetCanceled();
            else test.Gates[0].Completion.SetException(new InvalidOperationException("obsolete fault"));
            test.Deliver(); test.Gates[1].WaitEntered();
            Check(check, test.Gates[0].Token.IsCancellationRequested && test.Session.Result == null &&
                test.Notifications.SequenceEqual(new[] { "<null>", "<null>" }) && test.Captures == 2 && test.Calls == 2,
                "obsolete " + (canceled ? "cancellation" : "fault") + " is discarded before one replacement worker starts");
            var latest = new CommandCheckResult { Status = "latest", Valid = true };
            test.Gates[1].Completion.SetResult(latest); test.Deliver();
            Check(check, ReferenceEquals(test.Session.Result, latest) && test.Notifications.SequenceEqual(new[] { "<null>", "<null>", "latest" }),
                "only the replacement revision publishes after obsolete " + (canceled ? "cancellation" : "fault"));
        }
    }

    private static void CurrentCancellation(Action<bool, string> check)
    {
        using (var test = new SessionCase())
        {
            test.Start(); test.Gates[0].Completion.SetCanceled(); test.Deliver();
            Check(check, !test.Gates[0].Token.IsCancellationRequested && test.Session.Result == null &&
                test.Notifications.SequenceEqual(new[] { "<null>" }),
                "a canceled current worker produces no Error result or completion notification");
            test.Tick(); test.Tick();
            Check(check, test.Captures == 1 && test.Calls == 1 && test.Session.Result == null && test.Notifications.Count == 1,
                "current cancellation does not retry without another invalidation");
            test.Session.Invalidate(test.Frame); test.Tick(); test.Gates[1].WaitEntered();
            var retried = new CommandCheckResult { Status = "retried", Valid = true };
            test.Gates[1].Completion.SetResult(retried); test.Deliver();
            Check(check, ReferenceEquals(test.Session.Result, retried) && test.Captures == 2 &&
                test.Notifications.SequenceEqual(new[] { "<null>", "<null>", "retried" }),
                "explicit invalidation restarts after a canceled current worker");
        }
    }

    private static void DisposeWhileRunning(Action<bool, string> check, string outcome)
    {
        using (var test = new SessionCase())
        {
            test.Start();
            var worker = test.Worker;
            test.Session.Dispose();
            Check(check, test.Gates[0].Token.IsCancellationRequested && test.Session.Result == null && test.Notifications.Count == 1,
                "Dispose cancels a running " + outcome + " worker without notifying or publishing");
            if (outcome == "fault") test.Gates[0].Completion.SetException(new InvalidOperationException("disposed worker fault"));
            else if (outcome == "cancel") test.Gates[0].Completion.SetCanceled();
            else test.Gates[0].Completion.SetResult(new CommandCheckResult { Status = "too late", Valid = true });
            WaitCompleted(worker);
            test.Tick();
            Check(check, test.Session.Result == null && test.Notifications.SequenceEqual(new[] { "<null>" }) && test.Captures == 1,
                "late " + outcome + " completion cannot reach a disposed session");
            test.Session.Dispose(); test.Session.Invalidate(test.Frame); test.Tick();
            Check(check, test.Session.Result == null && test.Captures == 1 && test.Calls == 1 && test.Notifications.Count == 1,
                "repeated Dispose and later input cannot restart a disposed " + outcome + " session");
        }
    }

    private static void Dependencies(Action<bool, string> check, string scratchDirectory)
    {
        // Only this owned directory is written. The parent's Scratch cleanup removes it.
        string directory = Path.Combine(Path.GetFullPath(scratchDirectory), "session", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string dependency = Path.Combine(directory, "dependency.txt");
        File.WriteAllText(dependency, "first");
        var drafts = new List<CommandDraft>();
        using (var test = new SessionCase(() =>
        {
            var input = new ScriptMapperInput {
                MapPath = Path.Combine(directory, "virtual-map.dat"),
                ReadPaths = new[] { dependency }
            };
            // Injected generation uses an actual external-file stamp, without capturing a live map.
            input.FrozenStamp = input.DependencyStamp();
            var draft = new CommandDraft { Input = input };
            drafts.Add(draft); return draft;
        }))
        {
            test.Start();
            File.WriteAllText(dependency, "second, with a different length");
            var obsolete = new CommandCheckResult { Status = "obsolete dependency", Valid = true, Draft = drafts[0] };
            test.Gates[0].Completion.SetResult(obsolete); test.Deliver();
            Check(check, test.Session.Result == null && ReferenceEquals(test.Session.ReadPaths, drafts[0].Input.ReadPaths) &&
                test.Notifications.SequenceEqual(new[] { "<null>", "<null>" }),
                "changed dependency publishes read paths but invalidates the stale result");
            test.Session.Tick(test.Frame);
            Check(check, test.Captures == 1 && test.Calls == 1 && test.Notifications.Count == 2,
                "dependency invalidation defers recapture until a later frame");
            test.Tick(); test.Gates[1].WaitEntered();
            Check(check, test.Captures == 2 && drafts[1].Input.FrozenStamp != drafts[0].Input.FrozenStamp &&
                ReferenceEquals(test.Session.ReadPaths, drafts[0].Input.ReadPaths),
                "the next frame captures fresh dependencies while retaining the last published read paths");
            var fresh = new CommandCheckResult { Status = "fresh dependency", Valid = true, Draft = drafts[1] };
            test.Gates[1].Completion.SetResult(fresh); test.Deliver();
            Check(check, ReferenceEquals(test.Session.Result, fresh) && ReferenceEquals(test.Session.ReadPaths, drafts[1].Input.ReadPaths) &&
                test.Notifications.SequenceEqual(new[] { "<null>", "<null>", "fresh dependency" }),
                "unchanged fresh dependencies permit exactly one result delivery");
            test.Session.Invalidate(test.Frame);
            Check(check, test.Session.Result == null && ReferenceEquals(test.Session.ReadPaths, drafts[1].Input.ReadPaths) &&
                test.Notifications.Last() == "<null>",
                "editing clears the result but retains read paths for file watching");
        }
    }

    private static void NullReadsAndCompletedDispose(Action<bool, string> check)
    {
        using (var test = new SessionCase())
        {
            test.Start();
            var result = new CommandCheckResult { Status = "no read paths", Valid = true,
                Draft = new CommandDraft { Input = new ScriptMapperInput { ReadPaths = null, FrozenStamp = "not used" } } };
            test.Gates[0].Completion.SetResult(result); test.Deliver();
            Check(check, ReferenceEquals(test.Session.Result, result) && test.Session.ReadPaths == null,
                "null read paths skip the dependency stamp check");
            test.Session.Dispose();
            Check(check, ReferenceEquals(test.Session.Result, result) && test.Notifications.SequenceEqual(new[] { "<null>", "no read paths" }),
                "Dispose retains an already delivered result without a final Changed notification");
        }
    }

    private static void Check(Action<bool, string> check, bool value, string message) => check(value, "Command session: " + message);

    private static void WaitCompleted(Task task)
    {
        if (task == null) throw new InvalidOperationException("Expected a running session worker.");
        if (!SpinWait.SpinUntil(() => task.IsCompleted, 5000)) throw new TimeoutException("Session worker did not finish.");
        // Cleanup also observes intentionally faulted workers after disposal.
        if (task.IsFaulted) { var ignored = task.Exception; }
    }

    private sealed class Gate : IDisposable
    {
        internal readonly TaskCompletionSource<CommandCheckResult> Completion = new TaskCompletionSource<CommandCheckResult>();
        private readonly ManualResetEventSlim entered = new ManualResetEventSlim();
        internal CancellationToken Token;
        internal int Thread;
        internal Task<CommandCheckResult> Generate(CancellationToken token)
        { Token = token; Thread = System.Threading.Thread.CurrentThread.ManagedThreadId; entered.Set(); return Completion.Task; }
        internal void WaitEntered() { if (!entered.Wait(5000)) throw new TimeoutException("Session worker did not start."); }
        public void Dispose() => entered.Dispose();
    }

    private sealed class SessionCase : IDisposable
    {
        // Reflection is used only to wait for Task.Run's outer task; assertions use the session API.
        // Waiting on the injected task alone would race its unwrapping continuation.
        private static readonly FieldInfo Running = typeof(CommandCheckSession).GetField("running", BindingFlags.Instance | BindingFlags.NonPublic);
        internal readonly CommandCheckSession Session;
        internal readonly Gate[] Gates = { new Gate(), new Gate() };
        internal readonly List<string> Notifications = new List<string>();
        internal readonly List<int> NotificationThreads = new List<int>(), CaptureThreads = new List<int>();
        internal readonly int CallerThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
        internal int Frame, Captures, Calls;
        internal Task Worker => (Task)Running.GetValue(Session);
        internal SessionCase(Func<CommandDraft> capture = null)
        {
            Session = new CommandCheckSession(() => {
                Captures++; CaptureThreads.Add(System.Threading.Thread.CurrentThread.ManagedThreadId);
                return capture == null ? null : capture();
            }, (draft, token) => {
                int index = Interlocked.Increment(ref Calls) - 1;
                if (index >= Gates.Length) throw new InvalidOperationException("Unexpected extra session worker.");
                return Gates[index].Generate(token);
            });
            Session.Changed += () => {
                Notifications.Add(Session.Result?.Status ?? "<null>");
                NotificationThreads.Add(System.Threading.Thread.CurrentThread.ManagedThreadId);
            };
        }
        internal void Start() { Session.Invalidate(Frame); Tick(); Gates[0].WaitEntered(); }
        internal void Tick() => Session.Tick(++Frame);
        internal void WaitForWorker() => WaitCompleted(Worker);
        internal void Deliver() { WaitForWorker(); Tick(); }
        public void Dispose()
        {
            var worker = Worker;
            Session.Dispose();
            foreach (var gate in Gates) gate.Completion.TrySetCanceled();
            try { if (worker != null) WaitCompleted(worker); }
            finally { foreach (var gate in Gates) gate.Dispose(); }
        }
    }
}
