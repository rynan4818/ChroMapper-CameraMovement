using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using ChroMapper_CameraMovement.Util;
using ScriptMapper.Core;

// ScriptMapperRuntime.Program.Main: after creating scratch and entering its try,
// before CheckFrameScheduling(), call LoggerWatcherBoundaryChecks.Run(Check, scratch).
// This suite links the real Logger and FileWatcher already; no extra product link.
// OS notifications are disabled on the owned watcher. Protected FSW event raisers
// exercise the product's real registered delegates deterministically. The existing
// ScriptMapperInputs watcher suite remains responsible for real OS integration.
internal static class LoggerWatcherBoundaryChecks
{
    private const BindingFlags HiddenInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo NativeWatcher = typeof(ScriptMapperFileWatcher).GetField("watcher", HiddenInstance);

    internal static void Run(Action<bool, string> check, string scratch)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        var parent = Path.GetFullPath(scratch).TrimEnd(Path.DirectorySeparatorChar);
        var root = Path.Combine(parent, "LoggerWatcher-" + Guid.NewGuid().ToString("N"));
        ScriptMapperFileWatcher watcher = null, missingWatcher = null;
        Exception failure = null;
        var cleanupErrors = new List<Exception>();
        void Assert(bool value, string message) => check(value, "Logger/watcher boundary: " + message);
        try
        {
            Logger(Assert);
            Directory.CreateDirectory(root);
            watcher = new ScriptMapperFileWatcher(root);
            var native = (FileSystemWatcher)NativeWatcher.GetValue(watcher);
            native.EnableRaisingEvents = false;
            var used = Path.Combine(root, "script", "used.json");
            var script = Path.Combine(root, "script");
            var oldPath = Path.Combine(root, "old.json");
            var newPath = Path.Combine(root, "new.json");

            Rename(native, root, "old.json", "new.json");
            Assert(watcher.Consume(new[] { oldPath }) && !watcher.Consume(new[] { oldPath, newPath }),
                "the registered rename callback queues the old path and Consume drains the complete event");
            Rename(native, root, "old.json", "new.json");
            Assert(watcher.Consume(new[] { newPath }) && !watcher.Consume(new[] { newPath }),
                "the registered rename callback also queues the new path for dependencies absent before the rename");
            Change(native, root, Path.Combine("script", "used.json"));
            Raise(native, "OnError", new ErrorEventArgs(new InternalBufferOverflowException("owned fixture overflow")));
            Assert(watcher.Consume(null) && !watcher.Consume(new[] { used }),
                "the registered error callback invalidates once even with null dependencies and still drains queued paths");
            Change(native, root, Path.Combine("script", "used.json"));
            Assert(watcher.Consume(new[] { used.ToUpperInvariant() }),
                "a file dependency matches notifications without case sensitivity");
            Change(native, root, "script");
            Assert(watcher.Consume(new[] { Path.Combine(script, "nested", "missing.json") }),
                "a changed parent directory affects an absent nested dependency");
            Change(native, root, "script");
            Assert(!watcher.Consume(new[] { Path.Combine(root, "script2", "used.json") }),
                "a sibling directory sharing only a text prefix does not match");
            Change(native, root, Path.Combine("script", "unused.json"));
            Assert(!watcher.Consume(new[] { script + Path.DirectorySeparatorChar }),
                "a directory sentinel does not make every child file relevant");
            Change(native, root, "script" + Path.DirectorySeparatorChar);
            Assert(watcher.Consume(new[] { script + Path.DirectorySeparatorChar }),
                "matching directory paths retain relevance with trailing separators");
            Change(native, root, Path.Combine("script", "used.json"));
            Assert(!watcher.Consume(null) && !watcher.Consume(new[] { used }),
                "null dependencies suppress ordinary changes but still drain them");
            Change(native, root, "unrelated-before.json");
            Change(native, root, Path.Combine("script", "used.json"));
            Change(native, root, "unrelated-after.json");
            Assert(watcher.Consume(new[] { used }) && !watcher.Consume(new[] { Path.Combine(root, "unrelated-after.json") }),
                "a relevant change does not stop the drain before later irrelevant changes");
            Change(native, root, Path.Combine("script", "used.json"));
            watcher.Dispose();
            Assert(watcher.Consume(new[] { used }) && !watcher.Consume(new[] { used }),
                "Dispose closes the native watcher without discarding already queued dependency changes");

            var missingRoot = Path.Combine(root, "created-later");
            missingWatcher = new ScriptMapperFileWatcher(missingRoot);
            bool initiallyMissing = NativeWatcher.GetValue(missingWatcher) == null;
            Directory.CreateDirectory(missingRoot);
            Assert(initiallyMissing && NativeWatcher.GetValue(missingWatcher) == null &&
                !missingWatcher.Consume(new[] { Path.Combine(missingRoot, "input.csv") }),
                "a watcher constructed for a missing directory does not start automatically when that directory appears");
        }
        catch (Exception e) { failure = e; }
        finally
        {
            Cleanup(() => missingWatcher?.Dispose(), cleanupErrors);
            Cleanup(() => watcher?.Dispose(), cleanupErrors);
            Cleanup(() =>
            {
                if (!StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(Path.GetFullPath(root)), parent) ||
                    !Path.GetFileName(root).StartsWith("LoggerWatcher-", StringComparison.Ordinal))
                    throw new InvalidOperationException("Refusing to clean a fixture outside its scratch directory.");
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }, cleanupErrors);
            Cleanup(() => Assert(!Directory.Exists(root), "all owned watchers are disposed and the owned scratch tree is removed"), cleanupErrors);
        }
        if (cleanupErrors.Count != 0)
        {
            if (failure != null) cleanupErrors.Insert(0, failure);
            throw new AggregateException("Logger/watcher boundary checks or cleanup failed.", cleanupErrors);
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void Logger(Action<bool, string> check)
    {
        var log = new ScriptMapperLogger();
        for (int i = 0; i <= 2000; i++)
        {
            string line = "line-" + i.ToString(CultureInfo.InvariantCulture);
            if ((i & 1) == 0) log.Log(line); else log.LogDebug(line);
        }
        var lines = Lines(log);
        check(lines.Length == 2000 && lines[0] == "line-1" && lines[1999] == "line-2000" &&
            log.WarningCount == 0 && log.LastWarning == null && log.LastError == null,
            "normal/debug text retains the newest 2000 lines in order without manufacturing severity");

        var warnings = new ScriptMapperLogger();
        for (int i = 0; i <= 2000; i++) warnings.LogWarning("warning-" + i.ToString(CultureInfo.InvariantCulture));
        lines = Lines(warnings);
        check(warnings.Warnings.Count == 2000 && warnings.Warnings[0] == "BEAT Unknown | Unknown command | warning-0" &&
            warnings.Warnings[1999] == "BEAT Unknown | Unknown command | warning-1999" && warnings.WarningCount == 2001 &&
            warnings.LastWarning == "warning-2000" && lines.Length == 2000 && lines[0] == "warning-1" && lines[1999] == "warning-2000",
            "warning details retain the first 2000 entries while text retains the latest 2000 and count/last warning keep advancing");
        warnings.LogError("last error");
        lines = Lines(warnings);
        check(warnings.LastError == "last error" && warnings.LastWarning == "last error" && warnings.WarningCount == 2002 &&
            warnings.Warnings.Count == 2000 && warnings.Warnings[1999].EndsWith("warning-1999", StringComparison.Ordinal) &&
            lines.Length == 2000 && lines[0] == "warning-2" && lines[1999] == "last error",
            "errors advance error/warning state and rolling text even after the detail limit has been reached");

        var context = new ScriptMapperLogger();
        context.LogWarning("before context");
        context.Mapper = new ScriptMapperService(context);
        DiagnosticContext(context.Mapper, 8.25, "first known");
        context.LogWarning("located");
        check(context.WarningGrid == 8.25 && context.WarningCommand == "first known" &&
            context.Warnings[0] == "BEAT Unknown | Unknown command | before context" &&
            context.Warnings[1] == "BEAT 8.25 | first known | located",
            "an initial warning without a mapper does not prevent the first known diagnostic location from being retained");
        DiagnosticContext(context.Mapper, 12.5, "later context");
        context.LogError("located error"); context.Log("ordinary after error");
        check(context.WarningGrid == 8.25 && context.WarningCommand == "first known" && context.WarningCount == 3 &&
            context.LastError == "located error" && context.LastWarning == "located error" &&
            context.Warnings[2] == "BEAT 12.5 | later context | located error",
            "later details use their own invariant location while summary keeps the first known location and ordinary logs preserve severity");
    }

    private static string[] Lines(ScriptMapperLogger logger) => logger.Text.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
    private static void DiagnosticContext(ScriptMapperService mapper, double beat, string command) =>
        typeof(ScriptMapperService).GetMethod("SetDiagnosticContext", HiddenInstance, null, new[] { typeof(double), typeof(string) }, null)
            .Invoke(mapper, new object[] { beat, command });
    private static void Change(FileSystemWatcher watcher, string root, string name) =>
        Raise(watcher, "OnChanged", new FileSystemEventArgs(WatcherChangeTypes.Changed, root, name));
    private static void Rename(FileSystemWatcher watcher, string root, string oldName, string newName) =>
        Raise(watcher, "OnRenamed", new RenamedEventArgs(WatcherChangeTypes.Renamed, root, newName, oldName));
    private static void Raise(FileSystemWatcher watcher, string name, EventArgs args) =>
        typeof(FileSystemWatcher).GetMethod(name, HiddenInstance, null, new[] { args.GetType() }, null).Invoke(watcher, new object[] { args });
    private static void Cleanup(Action action, List<Exception> errors) { try { action(); } catch (Exception e) { errors.Add(e); } }
}
