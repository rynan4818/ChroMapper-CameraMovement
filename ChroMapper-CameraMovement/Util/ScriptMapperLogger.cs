using System;
using System.Collections.Generic;
using ScriptMapper.Core;
using ScriptMapper.Core.Abstractions;

namespace ChroMapper_CameraMovement.Util
{
    internal sealed class ScriptMapperLogger : ILogger
    {
        private readonly Queue<string> lines = new Queue<string>();
        internal ScriptMapperService Mapper;
        internal string LastError { get; private set; }
        internal string LastWarning { get; private set; }
        internal readonly List<string> Warnings = new List<string>();
        internal int WarningCount { get; private set; }
        internal double? WarningGrid { get; private set; }
        internal string WarningCommand { get; private set; }
        internal string Text => string.Join(Environment.NewLine,lines);
        public void Log(string message) { if(lines.Count>=2000)lines.Dequeue();lines.Enqueue(message); }
        private void Warn(string message) {
            LastWarning=message;WarningCount++;
            var grid=Mapper?.CurrentBookmarkGrid;
            var command=Mapper?.CurrentBookmarkCommand;
            if(!WarningGrid.HasValue && grid.HasValue){WarningGrid=grid;WarningCommand=command;}
            if(Warnings.Count<2000)Warnings.Add("BEAT "+(grid?.ToString(System.Globalization.CultureInfo.InvariantCulture)??"Unknown")+" | "+(command??"Unknown command")+" | "+message);
        }
        public void LogWarning(string message) {Warn(message);Log(message);}
        public void LogError(string message) {LastError=message;Warn(message);Log(message);}
        public void LogDebug(string message) {Log(message);}
    }
}
