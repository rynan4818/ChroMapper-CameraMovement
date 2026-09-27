using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using ChroMapper_CameraMovement.CameraPlus;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Util;
using ScriptMapper.Core;
using UnityEngine;

namespace ChroMapper_CameraMovement.Controller
{
    public sealed class ScriptMapperController
    {
        private static readonly ScriptMapperController instance = new ScriptMapperController();
        public static ScriptMapperController Instance => instance;
        public bool _scriptMapperAlive => manual || running != null;
        public Coroutine _scriptMapperCoroutine;
        public Process _scriptMapperProcess;
        public event Action ScriptMapperFinished;
        public event Action InputChanged;
        public string Status { get; private set; } = "Ready";
        public string LastLog { get; private set; } = "";
        public double? ErrorGrid { get; private set; }
        public string ErrorBookmarkCommand { get; private set; }
        public int ErrorVersion { get; private set; }
        public bool HasError { get; private set; }
        public string ErrorSummary { get; private set; } = "";
        public string ErrorDetails { get; private set; } = "";
        public bool HasWarnings { get; private set; }
        public int WarningVersion { get; private set; }
        public string WarningSummary { get; private set; } = "";
        public string WarningDetails { get; private set; } = "";
        public double? WarningGrid { get; private set; }
        public string WarningCommand { get; private set; }
        public bool ShowWarningNotification => !HasError && HasWarnings && Options.Instance.scriptMapperShowWarnings;
        public double? DiagnosticGrid => HasError?ErrorGrid:(HasWarnings?WarningGrid:null);
        private string warningKey;
        private void ClearWarnings(){HasWarnings=false;warningKey=null;WarningGrid=null;WarningCommand=null;}
        private void PublishWarnings(Job job)
        {
            var logger=job.Logger;
            if(logger.WarningCount==0){ClearWarnings();return;}
            HasWarnings=true;WarningGrid=logger.WarningGrid;WarningCommand=logger.WarningCommand;
            WarningSummary="Generated with Warnings ("+logger.WarningCount+")\n"+logger.LastWarning;
            string list=string.Join("\n",logger.Warnings);
            WarningDetails=WarningSummary+"\nBeatmap: "+job.Input.MapPath+"\n\nWarning Messages (up to 2000)\n"+list+"\n\nGeneration Log (last 2000 lines)\n"+logger.Text;
            string key=job.Input.MapPath+"\n"+logger.WarningCount+"\n"+list;
            if(key!=warningKey){warningKey=key;WarningVersion++;}
            LastLog=WarningDetails;Status+=" / "+WarningSummary;
        }
        private string errorKey;
        private void ClearError() { HasError=false;errorKey=null;ErrorGrid=null;ErrorBookmarkCommand=null; }
        private void ReportError(Exception error,string phase)
        {
            if(error is OperationCanceledException)return;
            var log=error.Data["ScriptMapperLog"] as string ?? "";
            var reason=error.Data["ScriptMapperReason"] as string;
            ErrorGrid=error.Data["ScriptMapperGrid"] as double?;
            ErrorSummary=phase+": "+(string.IsNullOrWhiteSpace(reason)?error.Message:reason+" / "+error.Message);
            var command=error.Data["ScriptMapperCommand"] as string;
            ErrorBookmarkCommand=command;
            var map=error.Data["ScriptMapperMap"] as string;
            if(map==null){try{map=CameraMovementController.MapGet();}catch{map="Unavailable";}}
            string key=map+"\n"+ErrorSummary+"\n"+ErrorGrid+"\n"+command;
            ErrorDetails="Time: "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\n"+ErrorSummary+
                "\nBeatmap: "+map+"\nBookmark Beat: "+(ErrorGrid.HasValue?ErrorGrid.Value.ToString(System.Globalization.CultureInfo.InvariantCulture):"Unavailable")+
                "\nCommand: "+(command??"Unavailable")+"\nOutput: "+(error.Data["ScriptMapperOutput"] as string ?? "Not written / Not applicable")+"\n\nException Details (including referenced paths when available)\n"+error+
                "\n\nGeneration Log (last 2000 lines)\n"+log;
            ClearWarnings();LastLog=ErrorDetails;Status=ErrorSummary;HasError=true;
            if(key!=errorKey){errorKey=key;ErrorVersion++;}
        }
        private long revision, runningRevision;
        private string context, lastFingerprint;
        private bool dirty, manual, subscribed, appliedPreview;
        private object manualRequest;
        public bool HasCurrentPreview => appliedPreview && Options.Instance.cameraMovementEnable && Options.Instance.scriptMapperCSharp && Options.Instance.scriptMapperAutoPreview &&
            context==CameraMovementController.MapGet()+"|"+Options.Instance.scriptMapperCSharp && ReferenceEquals(editorContext,ScriptMapperInput.EditorContext);
        private object editorContext;
        private string observedEditorSignature;
        private string[] readPaths, watchPaths;
        private ScriptMapperFileWatcher inputWatcher;
        private bool externalChangePending;
        private int pendingFrame;
        private CancellationTokenSource cts;
        private Task<Job> running;
        private Job deferred;
        private sealed class Job {
            internal long Revision; internal string Context, Fingerprint, Json;
            internal ScriptMapperService Mapper; internal ScriptMapperLogger Logger;
            internal ScriptMapperInput Input;
            internal bool Write, Unchanged; internal double Milliseconds;
        }
        public void InvalidatePreview() { lastFingerprint=null;observedEditorSignature=null;NotifyChanged(); }
        public void NotifyHostInputChanged() { if(context!=null)NotifyChanged(); }
        public void NotifyChanged()
        {
            try {
                var signature=ScriptMapperInput.ReadEditorSignature();
                if(signature==observedEditorSignature)return;
                observedEditorSignature=signature;
                InputChanged?.Invoke();
                QueueGeneration();
            } catch(Exception e) { ReportError(e,"Input Failed"); }
        }
        private void QueueGeneration()
        {
            if(!dirty)pendingFrame=Time.frameCount;
            revision++;dirty=true;cts?.Cancel();
        }
        private void OnAction(BeatmapAction action) { if(ScriptMapperInput.MayAffectInput(action))NotifyChanged(); }
        private void ObserveInput(ScriptMapperInput input) { readPaths=input.ReadPaths;watchPaths=readPaths; }
        public void Shutdown()
        {
            ClearError();ClearWarnings();appliedPreview=false;revision++;dirty=false;deferred=null;cts?.Cancel();context=null;lastFingerprint=null;manual=false;manualRequest=null;_scriptMapperCoroutine=null;
            if(running!=null)running.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
            DisposeProcess(_scriptMapperProcess);_scriptMapperProcess=null;
            inputWatcher?.Dispose();inputWatcher=null;editorContext=null;observedEditorSignature=null;readPaths=null;watchPaths=null;externalChangePending=false;
            if(subscribed){BeatmapActionContainer.ActionCreatedEvent-=OnAction;BeatmapActionContainer.ActionUndoEvent-=OnAction;BeatmapActionContainer.ActionRedoEvent-=OnAction;subscribed=false;}
        }
        public void Tick()
        {
            string phase="Input or Preview Failed";
            try {
                bool enabled=Options.Instance.cameraMovementEnable;
                var key=enabled ? CameraMovementController.MapGet()+"|"+Options.Instance.scriptMapperCSharp : null;
                var currentEditor=enabled?ScriptMapperInput.EditorContext:null;
                if(key!=context||!ReferenceEquals(currentEditor,editorContext)) {
                    Shutdown();context=key;editorContext=currentEditor;
                    if(enabled) {
                        var map=CameraMovementController.MapGet();var directory=Path.GetDirectoryName(map);
                        watchPaths=new[]{map,Path.Combine(directory,"info.dat"),Path.Combine(directory,"input.csv"),Path.Combine(directory,"script")+Path.DirectorySeparatorChar};
                        inputWatcher=new ScriptMapperFileWatcher(directory);
                        NotifyChanged();
                    }
                }
                if(inputWatcher!=null&&inputWatcher.Consume(watchPaths))externalChangePending=true;
                if(externalChangePending&&!manual){externalChangePending=false;QueueGeneration();}
                if(enabled&&!subscribed){BeatmapActionContainer.ActionCreatedEvent+=OnAction;BeatmapActionContainer.ActionUndoEvent+=OnAction;BeatmapActionContainer.ActionRedoEvent+=OnAction;subscribed=true;}
                if(running!=null&&running.IsCompleted) {
                    var task=running;running=null;cts?.Dispose();cts=null;
                    if(task.IsFaulted) {if(runningRevision==revision){var error=task.Exception.GetBaseException();if(error.Data["ScriptMapperReadPaths"] is string[] failedReads){readPaths=failedReads;watchPaths=failedReads;}ReportError(error,"Generation Failed");}else{var ignored=task.Exception;}}
                    else if(!task.IsCanceled) {
                        var job=task.Result;
                        if(job.Revision==revision&&job.Context==context) {
                            ObserveInput(job.Input);
                            if(job.Unchanged&&deferred!=null&&deferred.Fingerprint==job.Fingerprint) {
                                deferred.Revision=revision;deferred.Input=job.Input;
                            }
                        }
                        if(job.Revision==revision&&job.Context==context&&(enabled||job.Write) &&
                            (ScriptMapperInput.ReadEditorSignature()!=job.Input.EditorSignature||job.Input.DependencyStamp()!=job.Input.FrozenStamp)) {QueueGeneration();}
                        if(job.Revision==revision&&job.Context==context&&(enabled||job.Write)&&!job.Unchanged) {
                            LastLog=job.Logger.Text;
                            if(job.Write) {
                                // Main-thread gate and commit are indivisible with respect to editor events.
                                var candidate=ReadCandidate(job.Json);
                                phase="Write Failed";
                                CommitSavedJob(job, candidate, enabled);
                            } else if(CameraMovementController.atsc.IsPlaying&&!Options.Instance.scriptMapperApplyWhilePlaying) {deferred=job;ClearError();Status="Generated: Apply on Stop";PublishWarnings(job);}
                            else Accept(job);

                        }
                    }
                }
                if(!enabled)return;
                if(deferred!=null&&(!CameraMovementController.atsc.IsPlaying||Options.Instance.scriptMapperApplyWhilePlaying)){var job=deferred;deferred=null;if(job.Revision==revision&&job.Context==context){if(ScriptMapperInput.ReadEditorSignature()==job.Input.EditorSignature&&job.Input.DependencyStamp()==job.Input.FrozenStamp)Accept(job);else QueueGeneration();}}
                if(!Options.Instance.scriptMapperCSharp||!Options.Instance.scriptMapperAutoPreview||manual)return;
                if(dirty&&running==null&&pendingFrame!=Time.frameCount){dirty=false;StartJob(ScriptMapperInput.Capture(),false);}
            }catch(Exception e){ReportError(e,phase);}
        }
        private void CommitSavedJob(Job job, CameraMovement candidate, bool enabled)
        {
            try {
                job.Mapper.CreateFile(Path.GetDirectoryName(CameraMovementController.MapGet()));
            } catch (Exception e) {
                e.Data["ScriptMapperLog"] = job.Logger.Text;
                e.Data["ScriptMapperOutput"] = Path.Combine(job.Input.Directory, "SongScript.json");
                throw;
            }
            ClearError();
            SaveLog(job.Logger.Text);
            if (enabled) {
                Plugin.movement.ApplyGeneratedCamera(candidate);
                appliedPreview = true;
            }
            Status = "Saved Successfully";
            PublishWarnings(job);
            lastFingerprint = job.Fingerprint;
            ScriptMapperFinished?.Invoke();
        }

        private void StartJob(ScriptMapperInput input,bool write)
        {
            observedEditorSignature=input.EditorSignature;
            var previousReads=readPaths;
            cts=new CancellationTokenSource();var token=cts.Token;
            long version=revision;runningRevision=version;string requestContext=context;string previous=deferred?.Fingerprint??lastFingerprint;
            if(write)Status="Generating...";
            running=Task.Run(async()=>{
                token.ThrowIfCancellationRequested();var snapshot=input.Freeze(out var fingerprint,previousReads);
                var job=new Job{Revision=version,Context=requestContext,Fingerprint=fingerprint,Write=write,Input=input};
                if(!write&&fingerprint==previous){job.Unchanged=true;return job;}
                return await GenerateSnapshotJobAsync(job, snapshot, token).ConfigureAwait(false);
            },token);
        }
        private static async Task<Job> GenerateSnapshotJobAsync(Job job, ScriptMapperSnapshot snapshot, CancellationToken token)
        {
            var input = job.Input;
            var logger=new ScriptMapperLogger();var mapper=new ScriptMapperService(logger);logger.Mapper=mapper;var timer=Stopwatch.StartNew();
            ScriptMapper.Core.Models.SongScriptData data;
            try {data=await mapper.MapSnapshotAsync(snapshot,token).ConfigureAwait(false);
                if(data.Movements.Count==0)throw new InvalidDataException("Output is empty. Keeping the previous preview.");}
            catch(Exception e){
                input.RecordReads(snapshot);e.Data["ScriptMapperReadPaths"]=input.ReadPaths;
                if(mapper.CurrentBookmarkGrid.HasValue)e.Data["ScriptMapperGrid"]=mapper.CurrentBookmarkGrid.Value;
                e.Data["ScriptMapperCommand"]=mapper.CurrentBookmarkCommand;e.Data["ScriptMapperMap"]=input.MapPath;
                e.Data["ScriptMapperLog"]=logger.Text;e.Data["ScriptMapperReason"]=logger.LastError;throw;}
            token.ThrowIfCancellationRequested();
            input.RecordReads(snapshot);job.Fingerprint=input.Fingerprint();
            job.Json=JsonConvert.SerializeObject(data);job.Mapper=mapper;job.Logger=logger;job.Milliseconds=timer.Elapsed.TotalMilliseconds;return job;
        }

        private static CameraMovement ReadCandidate(string json)
        {
            var candidate=new CameraMovement();
            if(!candidate.data.LoadFromJson(json)||candidate.data.Movements.Count==0)throw new InvalidDataException("Could not load the generated camera script.");
            candidate.dataLoaded=true;return candidate;
        }
        private void Accept(Job job)
        {
            lastFingerprint=job.Fingerprint;
            Plugin.movement.ApplyGeneratedCamera(ReadCandidate(job.Json));appliedPreview=true;ClearError();
            Status=$"Preview Updated / Not Saved ({job.Milliseconds:F0} ms)";
            PublishWarnings(job);
        }
        public void ScriptMapperRun()
        {
            if(manual)return;
            Tick();QueueGeneration();dirty=false;manual=true;
            var request = manualRequest = new object();
            try
            {
                var coroutine = CoroutineStarter.Instance.StartCoroutine(SaveAndRun(request, revision, context));
                if (ReferenceEquals(manualRequest, request)) _scriptMapperCoroutine = coroutine;
            }
            catch
            {
                if (ReferenceEquals(manualRequest, request)) { manualRequest = null; manual = false; _scriptMapperCoroutine = null; }
                throw;
            }
        }
        private IEnumerator SaveAndRun(object owner, long request, string key)
        {
            try {
                if (!ReferenceEquals(manualRequest, owner) || request != revision || key != context) yield break;
                float deadline=Time.realtimeSinceStartup+45;
                while(CameraMovementController.autoSave.IsSaving){if(request!=revision||key!=context||Time.realtimeSinceStartup>deadline)yield break;yield return null;}
                Status="Saving beatmap...";try {CameraMovementController.autoSave.Save();}catch(Exception e){ReportError(e,"Beatmap Save Failed");yield break;}yield return null;
                while(CameraMovementController.autoSave.IsSaving||running!=null) {
                    if(Time.realtimeSinceStartup>deadline){ReportError(new TimeoutException("Timed out waiting for saving or generation."),"Save Wait Failed");yield break;}
                    if(request!=revision||key!=context){Status="Write canceled because the beatmap changed.";yield break;}
                    yield return null;
                }
                if(request!=revision||key!=context)yield break;
                ScriptMapperInput input;
                try {input=ScriptMapperInput.Capture();if(!input.MatchesSavedMap())throw new IOException("The saved beatmap differs from the editor. Save and try again.");}
                catch(Exception e){ReportError(e,"Save Verification Failed");yield break;}
                if(Options.Instance.scriptMapperCSharp) {StartJob(input,true);while(running!=null) {if(!ReferenceEquals(manualRequest,owner))yield break;yield return null;}}
                else yield return RunPython(input,request,key);
            } finally {if(ReferenceEquals(manualRequest,owner)){manualRequest=null;manual=false;_scriptMapperCoroutine=null;}}
        }
        private IEnumerator RunPython(ScriptMapperInput input,long request,string key)
        {
            string executable=Path.GetFullPath(Path.Combine(Environment.CurrentDirectory,Options.Instance.scriptMapperExe));
            if(!File.Exists(executable)){Status="Python ScriptMapper not found: "+executable;yield break;}
            string output=Path.Combine(input.Directory,"SongScript.json");
            DateTime before=File.Exists(output)?File.GetLastWriteTimeUtc(output):DateTime.MinValue;
            var process=new Process{StartInfo=new ProcessStartInfo{FileName=executable,Arguments="\""+input.MapPath+"\"",UseShellExecute=true,WorkingDirectory=Environment.CurrentDirectory}};
            _scriptMapperProcess=process;
            try {
                try{process.Start();Status="Generating with Python...";}catch(Exception e){Status="Launch Failed: "+e.Message;yield break;}
                float deadline=Time.realtimeSinceStartup+45;
                while(IsProcessRunning(process)) {
                    if(request!=revision||key!=context||Time.realtimeSinceStartup>deadline){Status="Python generation canceled.";yield break;}
                    yield return null;
                }
                if(request!=revision||key!=context)yield break;
                try {
                    if(process.ExitCode!=0||!File.Exists(output)||File.GetLastWriteTimeUtc(output)==before)throw new IOException("Python did not produce valid new output.");
                    Plugin.movement.ApplyGeneratedCamera(ReadCandidate(File.ReadAllText(output)));
                    var log=Path.Combine(input.Directory,Options.Instance.scriptMapperLog);LastLog=File.Exists(log)?File.ReadAllText(log):"Log file not found.";
                    Status="Python Output Saved";ScriptMapperFinished?.Invoke();
                }catch(Exception e){Status=e.Message;LastLog=e.ToString();}
            }finally{DisposeProcess(process);if(ReferenceEquals(_scriptMapperProcess,process))_scriptMapperProcess=null;}
        }
        private void SaveLog(string text)
        {
            try {string dir=Path.GetDirectoryName(CameraMovementController.MapGet());File.WriteAllText(Path.Combine(dir,"log_latest.txt"),text);Directory.CreateDirectory(Path.Combine(dir,"logs"));File.WriteAllText(Path.Combine(dir,"logs","log_"+DateTime.Now.ToString("yyyy-MM-dd HH_mm_ss_fff")+".txt"),text);}
            catch(Exception e){LastLog+="\nLog Save Failed: "+e.Message;}
        }
        public static bool IsProcessRunning(Process process) {try{return process!=null&&!process.HasExited;}catch(InvalidOperationException){return false;}}
        public static void DisposeProcess(Process process) {if(process==null)return;try{if(!process.HasExited)process.Kill();}catch(InvalidOperationException){}finally{process.Dispose();}}
    }
}
