using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace ChroMapper_CameraMovement.Util
{
    // OS notifications only. No timer and no file reads on the notification thread.
    internal sealed class ScriptMapperFileWatcher : IDisposable
    {
        private readonly FileSystemWatcher watcher;
        private readonly ConcurrentQueue<string> changes = new ConcurrentQueue<string>();
        private int overflow;
        internal ScriptMapperFileWatcher(string directory)
        {
            if (!Directory.Exists(directory)) return;
            watcher = new FileSystemWatcher(directory) {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
            };
            watcher.Changed += Changed;
            watcher.Created += Changed;
            watcher.Deleted += Changed;
            watcher.Renamed += (s, e) => { changes.Enqueue(e.OldFullPath); changes.Enqueue(e.FullPath); };
            watcher.Error += (s, e) => Interlocked.Exchange(ref overflow, 1);
            watcher.EnableRaisingEvents = true;
        }
        private void Changed(object sender, FileSystemEventArgs e) => changes.Enqueue(e.FullPath);
        internal bool Consume(IEnumerable<string> dependencies)
        {
            bool relevant = Interlocked.Exchange(ref overflow, 0) != 0;
            if (!relevant && changes.IsEmpty) return false;
            var paths = dependencies?.ToArray();
            while (changes.TryDequeue(out var changed)) {
                // Directory creation/deletion/rename can affect an absent referenced file.
                if (paths != null && paths.Any(p => string.Equals(p.TrimEnd(Path.DirectorySeparatorChar), changed, StringComparison.OrdinalIgnoreCase) ||
                    p.StartsWith(changed.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                    relevant = true;
            }
            return relevant;
        }
        public void Dispose() => watcher?.Dispose();
    }
}
