using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

// Build only with PythonProcessFixture.csproj (WinExe). It never opens a console.
// The production RunPython method passes exactly one map path; the filename selects
// an isolated test behavior. This is a process-lifetime fixture, not real Python.
internal static class PythonProcessFixture
{
    private const string Permit = "CameraMovement isolated Python process fixture";

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length != 1) return 70;
            string map = Path.GetFullPath(args[0]);
            string directory = Path.GetDirectoryName(map);
            string folder = Path.GetFileName(directory);
            if (!folder.StartsWith("PythonProcess-", StringComparison.Ordinal) ||
                !Guid.TryParseExact(folder.Substring("PythonProcess-".Length), "N", out _) ||
                File.ReadAllText(map) != Permit) return 71;
            string name = Path.GetFileNameWithoutExtension(map);
            if (!name.StartsWith("PythonFixture-", StringComparison.Ordinal) ||
                Path.GetExtension(map) != ".dat") return 72;
            string mode = name.Substring("PythonFixture-".Length);
            if (mode != "success" && mode != "stale" && mode != "missing" &&
                mode != "invalid" && mode != "nonzero" && mode != "hang") return 73;

            string ready = Path.Combine(directory, "ready.fixture");
            using (var self = Process.GetCurrentProcess()) File.WriteAllText(ready + ".tmp", self.Id.ToString());
            File.Move(ready + ".tmp", ready);
            var timer = Stopwatch.StartNew();
            // A bounded guard also releases a helper left behind by a crashed harness.
            while (!File.Exists(Path.Combine(directory, "continue.fixture")))
            { if (timer.Elapsed.TotalSeconds > 20) return 74; Thread.Sleep(5); }
            if (mode == "hang")
            { while (timer.Elapsed.TotalSeconds < 20) Thread.Sleep(5); return 75; }
            if (mode == "stale" || mode == "missing") return 0;
            File.WriteAllText(Path.Combine(directory, "SongScript.json"), mode == "invalid" ?
                "this is not JSON" : "{\"Movements\":[{\"Duration\":1}]}");
            if (mode == "success") File.WriteAllText(Path.Combine(directory, "python-log.txt"), "owned child log");
            return mode == "nonzero" ? 3 : 0;
        }
        catch { return 76; }
    }
}
