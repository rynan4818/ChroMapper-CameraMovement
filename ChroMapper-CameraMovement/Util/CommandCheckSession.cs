using System;
using System.Threading;
using System.Threading.Tasks;

namespace ChroMapper_CameraMovement.Util
{
    // One worker at a time; input capture and delivery happen on the Unity main thread.
    internal sealed class CommandCheckSession : IDisposable
    {
        private readonly long traceSession = ScriptMapperDiagnosticTrace.NewSession();
        private readonly Func<CommandDraft> capture;
        private readonly Func<CommandDraft, CancellationToken, Task<CommandCheckResult>> generate;
        private Task<CommandCheckResult> running;
        private CancellationTokenSource cancel;
        private long revision, runningRevision;
        private int queuedFrame;
        private bool dirty, disposed;
        internal CommandCheckResult Result { get; private set; }
        internal string[] ReadPaths { get; private set; }
        internal event Action Changed;
        internal CommandCheckSession(Func<CommandDraft> capture, Func<CommandDraft, CancellationToken, Task<CommandCheckResult>> generate = null)
        { this.capture = capture; this.generate = generate ?? ScriptMapperCommandCheck.Run;
            ScriptMapperDiagnosticTrace.Select(traceSession, 0);
            ScriptMapperDiagnosticTrace.Write("session open diagnostic-build MVID=" + typeof(CommandCheckSession).Assembly.ManifestModule.ModuleVersionId); }
        internal void Invalidate(int frame)
        {
            if (disposed) return;
            if (!dirty) queuedFrame = frame;
            ScriptMapperDiagnosticTrace.Select(traceSession, revision + 1);
            ScriptMapperDiagnosticTrace.Write("input invalidated cancelRequested=" + (cancel != null));
            dirty = true; revision++; Result = null; cancel?.Cancel(); Changed?.Invoke();
        }
        internal void Tick(int frame)
        {
            if (disposed) return;
            ScriptMapperDiagnosticTrace.Select(traceSession, revision);
            if (running != null && running.IsCompleted) {
                ScriptMapperDiagnosticTrace.Write("task complete taskRevision=" + runningRevision + " currentRevision=" + revision + " status=" + running.Status);
                var task = running; running = null; cancel.Dispose(); cancel = null;
                if (task.IsFaulted) {
                    var error = task.Exception.GetBaseException();
                    if (runningRevision == revision) PublishError(error);
                } else if (!task.IsCanceled && runningRevision == revision) {
                    var result = task.Result;
                    ReadPaths = result.Draft?.Input.ReadPaths;
                    if (ReadPaths != null && result.Draft.Input.DependencyStamp() != result.Draft.Input.FrozenStamp) Invalidate(frame);
                    else { Result = result; Changed?.Invoke(); }
                }
            }
            if (!dirty || running != null || frame == queuedFrame) return;
            dirty = false; runningRevision = revision;
            try {
                CommandDraft draft;
                using (ScriptMapperDiagnosticTrace.Stage("capture draft")) draft = capture();
                cancel = new CancellationTokenSource(); var token = cancel.Token;
                running = Task.Run(() => generate(draft, token), token);
            } catch (Exception e) { cancel?.Dispose(); cancel = null; PublishError(e); }
        }
        private void PublishError(Exception e) {
            ScriptMapperDiagnosticTrace.Error("session failed", e);
            Result = new CommandCheckResult { Status = "Error", Details = e.ToString() };
            Changed?.Invoke();
        }
        public void Dispose()
        {
            ScriptMapperDiagnosticTrace.Select(traceSession, revision);
            ScriptMapperDiagnosticTrace.Write("session close cancelRequested=" + (cancel != null));
            disposed = true; dirty = false; revision++; cancel?.Cancel();
            if (running != null) {
                var source = cancel;
                running.ContinueWith(t => { var ignored = t.Exception; source?.Dispose(); }, TaskScheduler.Default);
            } else cancel?.Dispose();
            cancel = null; running = null; Changed = null;
        }
    }
}
