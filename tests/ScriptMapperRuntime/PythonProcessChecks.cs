using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ChroMapper_CameraMovement;
using ChroMapper_CameraMovement.CameraPlus;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.Util;

// Runtime.Program: after its existing controller Shutdown, call
// PythonProcessChecks.Run(Check, scratch, pathToBuiltWinExeFixture).
// Requires the B08 runtime stubs (LoadObserver/SavedMapMatches). The helper project
// is independent of Runtime and the product. No external Python or user map is used.
// This includes the old Program self-launch success/nonzero/missing-exe checks;
// remove that old self-launch block and its one-argument Main child branch so the
// console Runtime.exe is never launched by the product's UseShellExecute=true.
internal static class PythonProcessChecks
{
    private const string OldOutput = "{\"Movements\":[{\"Duration\":7}]}";

    internal static void Run(Action<bool, string> check, string scratch, string executable)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        executable = Path.GetFullPath(executable);
        if (Path.GetFileName(executable) != "CameraMovement.PythonProcessFixture.exe" ||
            !File.Exists(executable) || !IsWindowsGuiExecutable(executable))
            throw new InvalidOperationException("Build the dedicated WinExe PythonProcessFixture first; a console executable is not allowed.");
        check(true, "Python process: dedicated child has the Windows GUI subsystem and cannot allocate a console on shell launch");
        string parent = Path.GetFullPath(scratch).TrimEnd(Path.DirectorySeparatorChar);
        using (var environment = new EnvironmentState())
        {
            using (var test = new ProcessCase(check, parent, executable, "success"))
            {
                test.Start(); test.Continue(); test.Finish();
                test.Assert(test.Controller.Status == "Python Output Saved" && test.Movement.Applied == 1 &&
                    test.Finished == 1 && !ReferenceEquals(test.Movement.Last, test.Previous),
                    "a fresh successful child output is applied and publishes Finished exactly once");
                test.Assert(test.Controller.LastLog == "owned child log" && !test.Controller.HasError &&
                    File.ReadAllText(test.Output) != OldOutput, "success reads the child log and the new output");
                test.AssertReleased();
            }
            foreach (string mode in new[] { "stale", "missing", "invalid", "nonzero" })
            {
                using (var test = new ProcessCase(check, parent, executable, mode))
                {
                    test.Start(); test.Continue(); test.Finish();
                    test.Assert(test.Movement.Applied == 0 && ReferenceEquals(test.Movement.Last, test.Previous) &&
                        test.Finished == 0 && !test.Controller.HasError && test.Controller.LastLog.Length > 0,
                        mode + " output retains the camera, emits no Finished, and uses Status/LastLog rather than HasError");
                    if (mode == "invalid")
                        test.Assert(File.ReadAllText(test.Output) == "this is not JSON" &&
                            test.Controller.Status != "Python Output Saved", "invalid fresh JSON is rejected after the child write");
                    else if (mode == "nonzero")
                        test.Assert(test.ExitCode == 3 && File.ReadAllText(test.Output) != OldOutput &&
                            test.Controller.Status == "Python did not produce valid new output.",
                            "a nonzero exit rejects even a fresh valid output file");
                    else
                        test.Assert(test.Controller.Status == "Python did not produce valid new output." &&
                            (mode == "missing" ? !File.Exists(test.Output) : File.ReadAllText(test.Output) == OldOutput),
                            mode + " output fails the freshness/existence gate without modifying its file");
                    test.AssertReleased();
                }
            }
            using (var test = new ProcessCase(check, parent, executable, "missing"))
            {
                test.UseMissingExecutable(); test.Begin(); test.Finish();
                test.Assert(test.Controller.Status.StartsWith("Python ScriptMapper not found: ", StringComparison.Ordinal) &&
                    test.Movement.Applied == 0 && ReferenceEquals(test.Movement.Last, test.Previous) && test.Finished == 0,
                    "a missing executable retains the previous camera and publishes no completion");
                test.Assert(test.Controller._scriptMapperProcess == null && test.Controller._scriptMapperCoroutine == null &&
                    !test.Controller._scriptMapperAlive, "a missing executable also releases the manual gate and coroutine");
            }
            foreach (string stop in new[] { "timeout", "changed", "shutdown", "dispose" })
            {
                using (var test = new ProcessCase(check, parent, executable, "hang"))
                {
                    test.Start();
                    if (stop == "timeout")
                    {
                        UnityEngine.Time.realtimeSinceStartup = 45;
                        test.Step();
                        test.Assert(test.Controller._scriptMapperAlive && ScriptMapperController.IsProcessRunning(test.ProductProcess),
                            "the timeout comparison permits exactly 45 seconds");
                        UnityEngine.Time.realtimeSinceStartup = 46;
                    }
                    else if (stop == "changed")
                    { ScriptMapperInput.Command += "-changed"; test.Controller.NotifyChanged(); }
                    else if (stop == "shutdown") test.Controller.Shutdown();
                    else test.DisposeOperation();
                    test.Finish();
                    test.Assert(test.Movement.Applied == 0 && ReferenceEquals(test.Movement.Last, test.Previous) &&
                        test.Finished == 0 && File.ReadAllText(test.Output) == OldOutput,
                        stop + " cancels a running child without accepting output or replacing the previous camera");
                    if (stop == "timeout" || stop == "changed")
                        test.Assert(test.Controller.Status == "Python generation canceled." && !test.Controller.HasError,
                            stop + " records cancellation as status without a generation error");
                    test.AssertReleased();
                }
            }
        }
    }

    private static bool IsWindowsGuiExecutable(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var reader = new BinaryReader(stream))
        {
            if (stream.Length < 64 || reader.ReadUInt16() != 0x5A4D) return false;
            stream.Position = 0x3c; int pe = reader.ReadInt32();
            if (pe < 0 || (long)pe + 24 + 70 > stream.Length) return false;
            stream.Position = pe; if (reader.ReadUInt32() != 0x00004550) return false;
            stream.Position = pe + 24; ushort magic = reader.ReadUInt16();
            if (magic != 0x10b && magic != 0x20b) return false;
            stream.Position = pe + 24 + 68; return reader.ReadUInt16() == 2;
        }
    }

    private sealed class ProcessCase : IDisposable
    {
        private readonly Action<bool, string> check;
        private readonly string parent, root;
        private readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        private Process observation;
        internal readonly ScriptMapperController Controller = new ScriptMapperController();
        internal readonly CameraMovementController Movement = new CameraMovementController();
        internal readonly CameraMovement Previous = new CameraMovement();
        internal readonly string Output;
        internal Process ProductProcess;
        internal int Finished;
        internal int ExitCode => observation.ExitCode;

        internal ProcessCase(Action<bool, string> check, string parent, string executable, string mode)
        {
            this.check = check; this.parent = parent;
            root = Path.Combine(parent, "PythonProcess-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Output = Path.Combine(root, "SongScript.json");
            if (mode != "missing")
            { File.WriteAllText(Output, OldOutput); File.SetLastWriteTimeUtc(Output, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc)); }
            CameraMovementController.Path = Path.Combine(root, "PythonFixture-" + mode + ".dat");
            File.WriteAllText(CameraMovementController.Path, "CameraMovement isolated Python process fixture");
            Options.Instance = new Options { cameraMovementEnable = true, scriptMapperCSharp = false,
                scriptMapperAutoPreview = false, scriptMapperExe = executable, scriptMapperLog = "python-log.txt" };
            Plugin.movement = Movement; Movement.Last = Previous;
            CameraMovementController.atsc = new Clock(); CameraMovementController.autoSave = new Saver();
            CoroutineStarter.Instance = new CoroutineStarter();
            CameraMovement.Data.LoadObserver = null; ScriptMapperInput.SavedMapMatches = true;
            ScriptMapperInput.Command = "center2";
            UnityEngine.Time.realtimeSinceStartup = 0;
            Controller.ScriptMapperFinished += () => Finished++;
        }
        internal void Assert(bool condition, string text) => check(condition, "Python process: " + text);
        internal void Start()
        {
            Begin();
            Until(() => Controller._scriptMapperProcess != null, "the owned child process was not created");
            ProductProcess = Controller._scriptMapperProcess;
            observation = Process.GetProcessById(ProductProcess.Id);
            // .NET Framework needs a retained native handle to read ExitCode after
            // an externally observed process exits; GetProcessById alone keeps only its ID.
            _ = observation.Handle;
            Until(() => File.Exists(Path.Combine(root, "ready.fixture")), "the owned child did not reach its ready gate");
            if (observation.HasExited || File.ReadAllText(Path.Combine(root, "ready.fixture")) != ProductProcess.Id.ToString())
                throw new InvalidOperationException("The process ready gate did not identify the owned live child.");
        }
        internal void Begin() { Controller.ScriptMapperRun(); stack.Push(CoroutineStarter.Instance.Active); }
        internal void UseMissingExecutable() => Options.Instance.scriptMapperExe = Path.Combine(root, "missing.exe");
        internal void Continue() => File.WriteAllText(Path.Combine(root, "continue.fixture"), "continue");
        internal void Step()
        {
            if (stack.Count == 0) return;
            var current = stack.Peek();
            if (!current.MoveNext()) { (current as IDisposable)?.Dispose(); stack.Pop(); }
            else if (current.Current is IEnumerator nested) stack.Push(nested);
        }
        private void Until(Func<bool> done, string reason)
        {
            var timer = Stopwatch.StartNew();
            while (!done() && stack.Count != 0 && timer.Elapsed.TotalSeconds < 10) { Step(); Thread.Sleep(2); }
            if (!done()) throw new TimeoutException(reason + "; status=" + Controller.Status);
        }
        internal void Finish() => Until(() => stack.Count == 0, "the Python coroutine did not finish");
        internal void DisposeOperation() { while (stack.Count != 0) (stack.Pop() as IDisposable)?.Dispose(); }
        internal void AssertReleased()
        {
            bool terminated = observation != null && observation.WaitForExit(5000);
            bool disposed = false;
            try { var ignored = ProductProcess.Handle; }
            catch (InvalidOperationException) { disposed = true; }
            Assert(terminated && disposed && !ScriptMapperController.IsProcessRunning(ProductProcess) &&
                Controller._scriptMapperProcess == null && Controller._scriptMapperCoroutine == null && !Controller._scriptMapperAlive,
                "completion/cancellation terminates the owned process, disposes its wrapper, and releases both manual handles");
        }
        public void Dispose()
        {
            var errors = new List<Exception>();
            void Clean(Action action) { try { action(); } catch (Exception e) { errors.Add(e); } }
            Clean(Controller.Shutdown);
            Clean(DisposeOperation);
            // Observe actual termination before deleting files, including on assertion failure.
            if (observation != null)
            {
                Clean(() => { if (!observation.HasExited && !observation.WaitForExit(5000))
                    throw new TimeoutException("The owned Python fixture is still running."); });
                Clean(observation.Dispose);
            }
            Clean(() =>
            {
                if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(root)), parent, StringComparison.OrdinalIgnoreCase) ||
                    !Path.GetFileName(root).StartsWith("PythonProcess-", StringComparison.Ordinal))
                    throw new InvalidOperationException("Refusing to remove a directory outside the owned scratch parent.");
                if (errors.Count == 0 && Directory.Exists(root)) Directory.Delete(root, true);
            });
            if (errors.Count != 0) throw new AggregateException("Python fixture cleanup failed.", errors);
        }
    }

    private sealed class EnvironmentState : IDisposable
    {
        private readonly Options options = Options.Instance;
        private readonly CameraMovementController movement = Plugin.movement;
        private readonly Clock clock = CameraMovementController.atsc;
        private readonly Saver saver = CameraMovementController.autoSave;
        private readonly string path = CameraMovementController.Path, command = ScriptMapperInput.Command;
        private readonly CoroutineStarter starter = CoroutineStarter.Instance;
        private readonly Func<string, bool> loadObserver = CameraMovement.Data.LoadObserver;
        private readonly bool matches = ScriptMapperInput.SavedMapMatches;
        private readonly int frame = UnityEngine.Time.frameCount, captures = ScriptMapperInput.CaptureCount;
        private readonly float time = UnityEngine.Time.realtimeSinceStartup;
        public void Dispose()
        {
            Options.Instance = options; Plugin.movement = movement; CameraMovementController.atsc = clock;
            CameraMovementController.autoSave = saver; CameraMovementController.Path = path; CoroutineStarter.Instance = starter;
            CameraMovement.Data.LoadObserver = loadObserver; ScriptMapperInput.SavedMapMatches = matches;
            ScriptMapperInput.Command = command; ScriptMapperInput.CaptureCount = captures;
            UnityEngine.Time.frameCount = frame; UnityEngine.Time.realtimeSinceStartup = time;
        }
    }
}
