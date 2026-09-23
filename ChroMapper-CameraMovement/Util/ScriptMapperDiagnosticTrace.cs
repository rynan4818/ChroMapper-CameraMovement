using System;
using System.Diagnostics;

namespace ChroMapper_CameraMovement.Util
{
    // Diagnostic call sites remain available, but release builds perform no
    // tracing, file I/O, timing, or memory sampling.
    internal static class ScriptMapperDiagnosticTrace
    {
        internal static long NewSession() => 0;
        [Conditional("SCRIPT_MAPPER_DIAGNOSTICS")]
        internal static void Select(long session, long revision) { }
        [Conditional("SCRIPT_MAPPER_DIAGNOSTICS")]
        internal static void Write(string message) { }
        [Conditional("SCRIPT_MAPPER_DIAGNOSTICS")]
        internal static void Error(string phase, Exception error) { }
        internal static IDisposable Stage(string name) => EmptyScope.Instance;
        private sealed class EmptyScope : IDisposable
        {
            internal static readonly EmptyScope Instance = new EmptyScope();
            public void Dispose() { }
        }
    }
}
