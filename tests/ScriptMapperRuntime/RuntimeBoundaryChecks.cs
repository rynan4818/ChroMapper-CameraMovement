using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ChroMapper_CameraMovement;
using ChroMapper_CameraMovement.CameraPlus;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.Util;

// Run after the existing Main shutdown check, before its PASS output:
// RuntimeBoundaryChecks.Run(Check, scratch);
// Requires only the additive observers/control defaults in ScriptMapperRuntimeStubs-B08.cs.
internal static class RuntimeBoundaryChecks
{
    internal static void Run(Action<bool, string> check, string scratchDirectory)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        if (string.IsNullOrWhiteSpace(scratchDirectory)) throw new ArgumentException("Scratch directory is required.", nameof(scratchDirectory));
        string root = Path.Combine(Path.GetFullPath(scratchDirectory), "runtime-boundary-" + Guid.NewGuid().ToString("N"));
        using (var state = new EnvironmentState())
        {
            SavedSuccess(check, root);
            SavedMapMismatch(check, root);
            CandidateRejected(check, root);
            CommitMismatch(check, root, false);
            CommitMismatch(check, root, true);
            ShutdownReentry(check, root);
            ManualReentry(check, root, false);
            ManualReentry(check, root, true);
            StaleFault(check, root);
            PreviewDoesNotWrite(check, root);
        }
        // All files belong to the parent's Scratch cleanup; no process is launched here.
    }

    private static void SavedSuccess(Action<bool, string> check, string root)
    {
        using (var test = new RuntimeCase(root, "saved-success"))
        {
            bool candidateSawOldFiles = false, applySawOutputsAndLog = false, finishedSawCommit = false;
            CameraMovement.Data.LoadObserver = json => { test.Events.Add("candidate"); candidateSawOldFiles = test.FilesUnchanged(); return true; };
            test.Movement.ApplyObserver = () => {
                test.Events.Add("apply");
                applySawOutputsAndLog = File.ReadAllText(test.Output) != RuntimeCase.OldOutput &&
                    File.ReadAllText(test.CustomOutput) == File.ReadAllText(test.Output) &&
                    File.ReadAllText(test.Log) != RuntimeCase.OldLog && Directory.GetFiles(test.LogDirectory).Length == 2;
            };
            test.Controller.ScriptMapperFinished += () => {
                finishedSawCommit = test.Movement.Applied == 1 && test.Controller.Status == "Saved Successfully" &&
                    test.Controller._scriptMapperAlive && File.ReadAllText(test.Output) != RuntimeCase.OldOutput;
            };
            using (var operation = test.Save()) operation.Finish();
            Check(check, test.Events.SequenceEqual(new[] { "save", "candidate", "apply", "finished" }),
                "manual save orders host Save, candidate validation, camera Apply, and Finished");
            Check(check, candidateSawOldFiles && applySawOutputsAndLog && finishedSawCommit,
                "candidate validation precedes output/log writes and Finished observes the committed camera/status");
            Check(check, test.Finished == 1 && !test.Controller._scriptMapperAlive && test.Controller._scriptMapperCoroutine == null,
                "successful save notifies once and releases its manual coroutine gate");
        }
    }

    private static void SavedMapMismatch(Action<bool, string> check, string root)
    {
        using (var test = new RuntimeCase(root, "saved-map-mismatch"))
        {
            ScriptMapperInput.SavedMapMatches = false;
            using (var operation = test.Save()) operation.Finish();
            Check(check, test.FilesUnchanged() && test.Captures == 1 && test.Freezes == 0 && test.Movement.Applied == 0 && test.Finished == 0,
                "saved-map mismatch rejects before generation and leaves every sentinel file unchanged");
            Check(check, test.Controller.HasError && test.Controller.ErrorSummary.StartsWith("Save Verification Failed:", StringComparison.Ordinal) &&
                !test.Controller._scriptMapperAlive && test.Controller._scriptMapperCoroutine == null,
                "saved-map mismatch reports the verification phase and releases the manual gate");
        }
    }

    private static void CandidateRejected(Action<bool, string> check, string root)
    {
        using (var test = new RuntimeCase(root, "candidate-rejected"))
        {
            CameraMovement.Data.LoadObserver = json => { test.Events.Add("candidate"); return false; };
            using (var operation = test.Save()) operation.Finish();
            Check(check, test.FilesUnchanged() && test.Movement.Applied == 0 && test.Finished == 0 &&
                test.Events.SequenceEqual(new[] { "save", "candidate" }),
                "rejected camera candidate preserves both outputs and logs without Apply or Finished");
            Check(check, test.Controller.HasError && test.Controller.ErrorSummary.StartsWith("Input or Preview Failed:", StringComparison.Ordinal) &&
                !test.Controller._scriptMapperAlive,
                "candidate rejection precedes the Write Failed phase and releases the manual gate");
        }
    }

    private static void CommitMismatch(Action<bool, string> check, string root, bool dependency)
    {
        using (var test = new RuntimeCase(root, dependency ? "commit-dependency" : "commit-signature"))
        using (var operation = test.Save())
        {
            operation.UntilWorker();
            WaitCompleted(test.Worker);
            // No NotifyChanged here: the completed result must detect the mismatch at its own commit gate.
            if (dependency) ScriptMapperInput.DependencyStampValue = "changed after generation";
            else ScriptMapperInput.Command = "side7";
            operation.Finish();
            Check(check, test.FilesUnchanged() && test.Movement.Applied == 0 && test.Finished == 0 && test.Events.SequenceEqual(new[] { "save" }),
                "completed manual generation with changed " + (dependency ? "dependency stamp" : "editor signature") + " cannot write or publish");
            Check(check, test.Captures == 1 && test.Freezes == 1 && !test.Controller.HasError && !test.Controller._scriptMapperAlive &&
                test.Controller.Status != "Saved Successfully",
                "commit mismatch invalidates the result without labeling it a save success or starting another manual worker");
        }
    }

    private static void ShutdownReentry(Action<bool, string> check, string root)
    {
        using (var test = new RuntimeCase(root, "shutdown-reentry"))
        {
            Options.Instance.scriptMapperAutoPreview = true;
            BlockNextFreeze(); test.StartPreview(); WaitEntered();
            Task oldWorker = test.Worker;
            test.Controller.Shutdown();
            Check(check, ReferenceEquals(test.Worker, oldWorker) && test.Controller._scriptMapperAlive && !test.Controller.HasCurrentPreview,
                "Shutdown retains the outstanding worker until it can be drained and releases the preview flag");
            test.Tick(); test.Tick();
            Check(check, ReferenceEquals(test.Worker, oldWorker) && test.Captures == 1 && test.Freezes == 1 && test.Movement.Applied == 0,
                "reentry cannot launch a second worker while the canceled old worker is still blocked");
            ReleaseFreeze(); WaitCompleted(oldWorker);
            test.PumpUntil(() => test.Movement.Applied == 1 && !test.Controller._scriptMapperAlive);
            Check(check, test.Captures == 2 && test.Freezes == 2 && !test.Controller.HasError && test.Controller.HasCurrentPreview,
                "after draining the old worker reentry publishes exactly one fresh preview");
            test.Controller.Shutdown(); long revision = test.Revision;
            ScriptMapperInput.Command = "side8";
            BeatmapActionContainer.Change(); BeatmapActionContainer.Undo(); BeatmapActionContainer.Redo();
            Check(check, test.Revision == revision && test.Captures == 2 && test.Freezes == 2 && !test.Controller._scriptMapperAlive,
                "Shutdown removes action subscriptions so later host notifications cannot queue work");
        }
    }

    private static void ManualReentry(Action<bool, string> check, string root, bool started)
    {
        using (var test = new RuntimeCase(root, "manual-reentry-" + started))
        {
            CameraMovementController.autoSave.IsSaving = true;
            test.Controller.ScriptMapperRun();
            var old = CoroutineStarter.Instance.Active;
            if (started) Check(check, old.MoveNext(), "old manual operation waits for host save");
            test.Controller.Shutdown();
            test.Controller.ScriptMapperRun();
            var current = test.Controller._scriptMapperCoroutine;
            Check(check, current != null && test.Controller._scriptMapperAlive, "new manual operation owns its gate");
            Check(check, !old.MoveNext() && ReferenceEquals(current, test.Controller._scriptMapperCoroutine) &&
                test.Controller._scriptMapperAlive, "old coroutine completion preserves the new manual gate and handle");
            ((IDisposable)old).Dispose();
            Check(check, test.Events.Count == 0 && test.FilesUnchanged(), "obsolete manual operation cannot save the host or write outputs");
            CameraMovementController.autoSave.IsSaving = false;
            using (var operation = test.Save()) operation.Finish();
            Check(check, test.Finished == 1 && test.Movement.Applied == 1 && !test.Controller._scriptMapperAlive,
                "new manual operation alone saves and publishes");
        }
    }

    private static void StaleFault(Action<bool, string> check, string root)
    {
        using (var test = new RuntimeCase(root, "stale-fault"))
        {
            Options.Instance.scriptMapperAutoPreview = true;
            ScriptMapperInput.FreezeError = new InvalidOperationException("obsolete freeze failure");
            BlockNextFreeze(); test.StartPreview(); WaitEntered();
            Task oldWorker = test.Worker;
            ScriptMapperInput.Command = "side3"; ScriptMapperInput.FreezeError = null;
            test.Controller.NotifyChanged();
            Check(check, test.Captures == 1 && test.Freezes == 1 && test.Movement.Applied == 0,
                "new input waits for the old worker even when its frozen request will fail");
            ReleaseFreeze(); WaitCompleted(oldWorker); test.Tick();
            Check(check, !test.Controller.HasError && test.Controller.ErrorVersion == 0 && !test.Controller.LastLog.Contains("obsolete freeze failure"),
                "fault from an obsolete revision cannot publish an error or replace the current log");
            test.PumpUntil(() => test.Movement.Applied == 1 && !test.Controller._scriptMapperAlive);
            Check(check, test.Captures == 2 && test.Freezes == 2 && ScriptMapperInput.LastFrozenCommand == "side3" && !test.Controller.HasError,
                "one latest worker succeeds after the stale fault is discarded");
        }
    }

    private static void PreviewDoesNotWrite(Action<bool, string> check, string root)
    {
        using (var test = new RuntimeCase(root, "preview-sentinels"))
        {
            Options.Instance.scriptMapperAutoPreview = true;
            test.StartPreview(); test.PumpUntil(() => test.Movement.Applied == 1 && !test.Controller._scriptMapperAlive);
            Check(check, test.FilesUnchanged() && test.Controller.HasCurrentPreview,
                "initial automatic preview leaves map/info, both SongScripts, logs, and directory contents unchanged");
            test.Change("side3"); test.PumpUntil(() => test.Movement.Applied == 2 && !test.Controller._scriptMapperAlive);
            Check(check, test.FilesUnchanged(), "updated automatic preview does not persist any generated files");
            var goodCamera = test.Movement.Last;
            test.Change("q_broken"); test.PumpUntil(() => test.Controller.HasError && !test.Controller._scriptMapperAlive);
            Check(check, test.FilesUnchanged() && test.Movement.Applied == 2 && ReferenceEquals(test.Movement.Last, goodCamera),
                "failed automatic generation retains both the good camera and every file");
            test.Change("center3"); test.PumpUntil(() => test.Movement.Applied == 3 && !test.Controller._scriptMapperAlive);
            Check(check, test.FilesUnchanged() && !test.Controller.HasError,
                "recovery updates the preview without writing outputs or diagnostic logs");
            test.Change("unknown"); test.PumpUntil(() => test.Movement.Applied == 4 && !test.Controller._scriptMapperAlive);
            Check(check, test.FilesUnchanged() && test.Controller.HasWarnings && !test.Controller.HasError,
                "warning output can update the automatic preview without file writes");
            Check(check, test.Events.Count == 0 && test.Finished == 0,
                "automatic success, warning, failure, and recovery never call host Save or the manual Finished event");
        }
    }

    private static void Check(Action<bool, string> check, bool value, string message) => check(value, "Runtime boundary: " + message);
    private static void BlockNextFreeze() { ScriptMapperInput.Block = true; ScriptMapperInput.Entered.Reset(); ScriptMapperInput.Release.Reset(); }
    private static void ReleaseFreeze() { ScriptMapperInput.Block = false; ScriptMapperInput.Release.Set(); }
    private static void WaitEntered() { if (!ScriptMapperInput.Entered.Wait(5000)) throw new TimeoutException("The controlled Freeze did not start."); }
    private static void WaitCompleted(Task task)
    {
        if (task == null) throw new InvalidOperationException("Expected a runtime worker.");
        if (!SpinWait.SpinUntil(() => task.IsCompleted, 15000)) throw new TimeoutException("The runtime worker did not finish.");
        if (task.IsFaulted) { var ignored = task.Exception; }
    }

    private sealed class RuntimeCase : IDisposable
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        internal const string OldOutput = "old output sentinel", OldLog = "old log sentinel";
        internal readonly ScriptMapperController Controller = new ScriptMapperController();
        internal readonly CameraMovementController Movement = new CameraMovementController();
        internal readonly List<string> Events = new List<string>();
        internal readonly string Root, Output, CustomOutput, Log, LogDirectory;
        private readonly Dictionary<string, byte[]> files;
        private readonly string[] directories;
        private readonly int initialCaptures, initialFreezes;
        private SaveOperation operation;
        internal int Finished;
        internal Task Worker => (Task)typeof(ScriptMapperController).GetField("running", Flags).GetValue(Controller);
        internal long Revision => (long)typeof(ScriptMapperController).GetField("revision", Flags).GetValue(Controller);
        internal int Captures => ScriptMapperInput.CaptureCount - initialCaptures;
        internal int Freezes => ScriptMapperInput.FreezeCount - initialFreezes;
        internal RuntimeCase(string parent, string name)
        {
            Root = Path.Combine(parent, name);
            string directory = Path.Combine(Root, "CustomWIPLevels", "Fixture");
            string custom = Path.Combine(Root, "CustomLevels", "Fixture");
            Directory.CreateDirectory(directory); Directory.CreateDirectory(custom);
            LogDirectory = Path.Combine(directory, "logs"); Directory.CreateDirectory(LogDirectory);
            CameraMovementController.Path = Path.Combine(directory, "map.dat");
            Output = Path.Combine(directory, "SongScript.json"); CustomOutput = Path.Combine(custom, "SongScript.json");
            Log = Path.Combine(directory, "log_latest.txt");
            File.WriteAllText(CameraMovementController.Path, "map sentinel");
            File.WriteAllText(Path.Combine(directory, "info.dat"), "info sentinel");
            File.WriteAllText(Output, OldOutput); File.WriteAllText(CustomOutput, OldOutput); File.WriteAllText(Log, OldLog);
            File.WriteAllText(Path.Combine(LogDirectory, "preserved.txt"), "historical log sentinel");
            files = Directory.GetFiles(Root, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);
            directories = Directory.GetDirectories(Root, "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
            Options.Instance = new Options { scriptMapperAutoPreview = false };
            Plugin.movement = Movement;
            CameraMovementController.atsc = new Clock(); CameraMovementController.autoSave = new Saver { SaveObserver = () => Events.Add("save") };
            CoroutineStarter.Instance = new CoroutineStarter(); CameraMovement.Data.LoadObserver = null;
            ScriptMapperInput.Command = "center2"; ScriptMapperInput.Bpm = 120; ScriptMapperInput.Context = new object();
            ScriptMapperInput.DependencyStampValue = "same"; ScriptMapperInput.SavedMapMatches = true; ScriptMapperInput.FreezeError = null;
            ReleaseFreeze(); ScriptMapperInput.Entered.Reset();
            initialCaptures = ScriptMapperInput.CaptureCount; initialFreezes = ScriptMapperInput.FreezeCount;
            Controller.ScriptMapperFinished += () => { Finished++; Events.Add("finished"); };
        }
        internal bool FilesUnchanged()
        {
            var paths = Directory.GetFiles(Root, "*", SearchOption.AllDirectories);
            return paths.Length == files.Count && paths.All(path => files.TryGetValue(path, out var content) && content.SequenceEqual(File.ReadAllBytes(path))) &&
                directories.SequenceEqual(Directory.GetDirectories(Root, "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.OrdinalIgnoreCase));
        }
        internal void Tick() { UnityEngine.Time.frameCount++; UnityEngine.Time.realtimeSinceStartup += .01f; Controller.Tick(); }
        internal void StartPreview() { Controller.Tick(); Tick(); }
        internal void Change(string command) { ScriptMapperInput.Command = command; Controller.NotifyChanged(); Tick(); }
        internal void PumpUntil(Func<bool> complete)
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (!complete() && DateTime.UtcNow < deadline) { Tick(); Thread.Sleep(1); }
            if (!complete()) throw new TimeoutException("Runtime boundary condition did not complete.");
        }
        internal SaveOperation Save() { operation = new SaveOperation(this); return operation; }
        public void Dispose()
        {
            Options.Instance.cameraMovementEnable = false;
            ReleaseFreeze();
            Task worker = Worker;
            try
            {
                Controller.Shutdown();
                if (worker != null) WaitCompleted(worker);
                // Drain the completed task/CTS with the feature disabled, preventing reentry.
                Controller.Tick();
            }
            finally
            {
                try { operation?.Dispose(); }
                finally { Controller.Shutdown(); CameraMovement.Data.LoadObserver = null; }
            }
        }
    }

    private sealed class SaveOperation : IDisposable
    {
        private readonly RuntimeCase owner;
        private readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        internal SaveOperation(RuntimeCase owner)
        { this.owner = owner; owner.Controller.ScriptMapperRun(); stack.Push(CoroutineStarter.Instance.Active); }
        private void Step()
        {
            owner.Tick();
            var current = stack.Peek();
            if (!current.MoveNext()) { (current as IDisposable)?.Dispose(); stack.Pop(); }
            else if (current.Current is IEnumerator nested) stack.Push(nested);
        }
        internal void UntilWorker()
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (owner.Worker == null && stack.Count != 0 && DateTime.UtcNow < deadline) { Step(); Thread.Sleep(1); }
            if (owner.Worker == null) throw new InvalidOperationException("Manual generation never produced a worker.");
        }
        internal void Finish()
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (stack.Count != 0 && DateTime.UtcNow < deadline) { Step(); Thread.Sleep(1); }
            if (stack.Count != 0) throw new TimeoutException("Manual boundary operation did not finish.");
        }
        public void Dispose() { while (stack.Count != 0) (stack.Pop() as IDisposable)?.Dispose(); }
    }

    private sealed class EnvironmentState : IDisposable
    {
        private readonly Options options = Options.Instance;
        private readonly CameraMovementController movement = Plugin.movement;
        private readonly Clock clock = CameraMovementController.atsc;
        private readonly Saver saver = CameraMovementController.autoSave;
        private readonly string path = CameraMovementController.Path;
        private readonly CoroutineStarter starter = CoroutineStarter.Instance;
        private readonly Func<string, bool> loadObserver = CameraMovement.Data.LoadObserver;
        private readonly int frame = UnityEngine.Time.frameCount, captures = ScriptMapperInput.CaptureCount, freezes = ScriptMapperInput.FreezeCount;
        private readonly float time = UnityEngine.Time.realtimeSinceStartup;
        private readonly string command = ScriptMapperInput.Command, lastCommand = ScriptMapperInput.LastFrozenCommand, stamp = ScriptMapperInput.DependencyStampValue;
        private readonly double bpm = ScriptMapperInput.Bpm;
        private readonly object context = ScriptMapperInput.Context;
        private readonly bool block = ScriptMapperInput.Block, matches = ScriptMapperInput.SavedMapMatches;
        private readonly Exception freezeError = ScriptMapperInput.FreezeError;
        private readonly ManualResetEventSlim entered = ScriptMapperInput.Entered, release = ScriptMapperInput.Release;
        private readonly ManualResetEventSlim ownEntered = new ManualResetEventSlim(), ownRelease = new ManualResetEventSlim(true);
        internal EnvironmentState() { ScriptMapperInput.Entered = ownEntered; ScriptMapperInput.Release = ownRelease; }
        public void Dispose()
        {
            Options.Instance = options; Plugin.movement = movement;
            CameraMovementController.atsc = clock; CameraMovementController.autoSave = saver; CameraMovementController.Path = path;
            CoroutineStarter.Instance = starter; CameraMovement.Data.LoadObserver = loadObserver;
            UnityEngine.Time.frameCount = frame; UnityEngine.Time.realtimeSinceStartup = time;
            ScriptMapperInput.CaptureCount = captures; ScriptMapperInput.FreezeCount = freezes;
            ScriptMapperInput.Command = command; ScriptMapperInput.LastFrozenCommand = lastCommand; ScriptMapperInput.Bpm = bpm; ScriptMapperInput.Context = context;
            ScriptMapperInput.DependencyStampValue = stamp; ScriptMapperInput.SavedMapMatches = matches; ScriptMapperInput.FreezeError = freezeError; ScriptMapperInput.Block = block;
            ScriptMapperInput.Entered = entered; ScriptMapperInput.Release = release;
            ownEntered.Dispose(); ownRelease.Dispose();
        }
    }
}
