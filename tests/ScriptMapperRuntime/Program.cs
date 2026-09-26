using System;
using System.Threading;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using ChroMapper_CameraMovement;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Util;
class Program {
 static ScriptMapperController c=new ScriptMapperController();static int checks;
 static void Check(bool v,string name){if(!v)throw new Exception(name);checks++;}
 static void TickFrame(){UnityEngine.Time.frameCount++;c.Tick();}
 static void Pump(){for(int i=0;i<2000;i++){TickFrame();if(!c._scriptMapperAlive)return;Thread.Sleep(2);}throw new Exception("Work did not finish");}
 static void Change(string text){ScriptMapperInput.Command=text;c.NotifyChanged();TickFrame();}
 static void Manual(){c.ScriptMapperRun();var stack=new Stack<IEnumerator>();stack.Push(CoroutineStarter.Instance.Active);for(int i=0;stack.Count>0&&i<5000;i++){TickFrame();var e=stack.Peek();if(!e.MoveNext()){(e as IDisposable)?.Dispose();stack.Pop();}else if(e.Current is IEnumerator nested)stack.Push(nested);Thread.Sleep(2);}Check(stack.Count==0&&!c._scriptMapperAlive,"Manual completes and unlocks");}
 static void CheckFrameScheduling(){
  c.Tick();Pump();int before=ScriptMapperInput.FreezeCount,applied=Plugin.movement.Applied;
  ScriptMapperInput.Command="side2";c.NotifyChanged();c.Tick();
  ScriptMapperInput.Command="center3";c.NotifyChanged();c.Tick();
  ScriptMapperInput.Command="top3";c.NotifyChanged();c.Tick();
  Check(!c._scriptMapperAlive&&ScriptMapperInput.FreezeCount==before,"Same-frame notifications do not start intermediate generation");
  float clock=UnityEngine.Time.realtimeSinceStartup;
  // A further change in the next frame must not restart the pending wait.
  UnityEngine.Time.frameCount++;ScriptMapperInput.Command="center4";c.NotifyChanged();c.Tick();
  Check(c._scriptMapperAlive&&UnityEngine.Time.realtimeSinceStartup==clock,"Next-frame generation starts without elapsed-time delay, even after another edit");
  Pump();Check(ScriptMapperInput.FreezeCount==before+1&&ScriptMapperInput.LastFrozenCommand=="center4"&&Plugin.movement.Applied==applied+1,"Same-frame batch generates and publishes only the latest input");
  before=ScriptMapperInput.FreezeCount;applied=Plugin.movement.Applied;
  ScriptMapperInput.Block=true;ScriptMapperInput.Entered.Reset();ScriptMapperInput.Release.Reset();Change("side3");
  Check(ScriptMapperInput.Entered.Wait(3000),"Cancellation case enters old job");
  Change("top4");Change("center5");Change("side4");
  Check(ScriptMapperInput.FreezeCount==before+1&&Plugin.movement.Applied==applied,"Edits during generation queue one latest request and no parallel job");
  ScriptMapperInput.Block=false;ScriptMapperInput.Release.Set();Pump();
  Check(ScriptMapperInput.FreezeCount==before+2&&ScriptMapperInput.LastFrozenCommand=="side4"&&Plugin.movement.Applied==applied+1,"Canceled job is discarded and latest pending edit runs without timed wait");
  applied=Plugin.movement.Applied;Change("top3");
  var task=(System.Threading.Tasks.Task)typeof(ScriptMapperController).GetField("running",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(c);
  Check(task.Wait(3000),"Old job completes before late cancellation");
  ScriptMapperInput.Command="center6";c.NotifyChanged();c.Tick();
  Check(Plugin.movement.Applied==applied,"Completed stale result is rejected after a new edit");
  Pump();Check(Plugin.movement.Applied==applied+1&&ScriptMapperInput.LastFrozenCommand=="center6","Latest result replaces discarded completed job");
  before=ScriptMapperInput.FreezeCount;int captures=ScriptMapperInput.CaptureCount;
  string status=c.Status;ScriptMapperInput.Command="side5";
  for(int i=0;i<600;i++){UnityEngine.Time.realtimeSinceStartup+=1;TickFrame();}
  Check(!c._scriptMapperAlive&&ScriptMapperInput.FreezeCount==before&&ScriptMapperInput.CaptureCount==captures&&c.Status==status,"Idle has no map capture, file scan, generation or status update");
  BeatmapActionContainer.Change();Pump();Check(ScriptMapperInput.FreezeCount==before+1&&ScriptMapperInput.LastFrozenCommand=="side5","Relevant action notification detects changed input");
  before=ScriptMapperInput.FreezeCount;captures=ScriptMapperInput.CaptureCount;
  BeatmapActionContainer.Change();BeatmapActionContainer.Undo();BeatmapActionContainer.Redo();Pump();
  Check(ScriptMapperInput.FreezeCount==before&&ScriptMapperInput.CaptureCount==captures,"Unchanged input events never capture the full map");
  applied=Plugin.movement.Applied;ScriptMapperInput.Bpm=240;BeatmapActionContainer.Change();Pump();
  Check(Plugin.movement.Applied==applied+1,"BPM-only edit generates");
  ScriptMapperInput.Bpm=120;BeatmapActionContainer.Undo();Pump();Check(Plugin.movement.Applied==applied+2,"BPM Undo generates");
  ScriptMapperInput.Bpm=240;BeatmapActionContainer.Redo();Pump();Check(Plugin.movement.Applied==applied+3,"BPM Redo generates");
  var duration=(double)Plugin.movement.Last.data.Movements[0]["Duration"];
  ScriptMapperInput.Bpm=120;c.NotifyHostInputChanged();Pump();
  Check((double)Plugin.movement.Last.data.Movements[0]["Duration"]>duration,"Base BPM notification changes generated timing");
  before=ScriptMapperInput.FreezeCount;applied=Plugin.movement.Applied;
  CameraMovementController.atsc.IsPlaying=true;Change("top6");Pump();
  Check(Plugin.movement.Applied==applied,"Playback holds latest generated result");
  Options.Instance.scriptMapperApplyWhilePlaying=true;c.NotifyChanged();TickFrame();
  Check(Plugin.movement.Applied==applied+1&&ScriptMapperInput.FreezeCount==before+1,"Apply-during-playback switch publishes held result without regeneration");
  Check(c.HasCurrentPreview,"Display reload can retain the applied unsaved preview");
  CameraMovementController.atsc.IsPlaying=false;Options.Instance.scriptMapperApplyWhilePlaying=false;
  c.Shutdown();Check(!c.HasCurrentPreview,"Scene shutdown releases the applied-preview flag");
  c=new ScriptMapperController();Plugin.movement=new CameraMovementController();ScriptMapperInput.Command="center2";
 }
 static int Main(string[] args){
 if(args.Length==1){if(Path.GetFileName(args[0])=="fail.dat")return 3;File.WriteAllText(Path.Combine(Path.GetDirectoryName(args[0]),"SongScript.json"),"{\"Movements\":[{\"Duration\":1}]}");return 0;}
 string scratch=Path.Combine(Path.GetTempPath(),"MapperRuntime-"+Guid.NewGuid().ToString("N"));try{
  CheckFrameScheduling();
  c.Tick();Pump();Check(Plugin.movement.Applied==1,"Initial generation");
  c.NotifyChanged();Pump();Check(Plugin.movement.Applied==1,"Identical input cache");
  ScriptMapperInput.Block=true;ScriptMapperInput.Entered.Reset();ScriptMapperInput.Release.Reset();Change("side2");Check(ScriptMapperInput.Entered.Wait(3000),"Old request started");
  Change("top3");Check(Plugin.movement.Applied==1,"No stale publication during work");ScriptMapperInput.Block=false;ScriptMapperInput.Release.Set();Pump();
  Check(Plugin.movement.Applied==2,"Only latest request published");
  CameraMovementController.atsc.IsPlaying=true;Change("center3");Pump();Check(Plugin.movement.Applied==2,"Playing defers publication");
  c.NotifyChanged();Pump();CameraMovementController.atsc.IsPlaying=false;Pump();Check(Plugin.movement.Applied==3,"Deferred survives equal-content edit");
  Change("q_broken");Pump();Check(Plugin.movement.Applied==3,"Failure retains good camera");
  Check(c.HasError&&c.ErrorDetails.Contains("q_broken")&&c.ErrorGrid.HasValue&&c.ErrorBookmarkCommand=="q_broken","Detailed command and location retained: "+c.ErrorDetails);
  Check(c.ErrorDetails.Contains("Exception Details")&&c.ErrorDetails.Contains("Generation Log"),"Exception and core log exposed");
  int errorVersion=c.ErrorVersion;Change("q_broken");Pump();Check(c.ErrorVersion==errorVersion,"Repeated failure does not notify again");
  Change("side3");Pump();Check(Plugin.movement.Applied==4,"Recovery after failure");Check(!c.HasError,"Success clears current error");
  Options.Instance.scriptMapperCSharp=false;c.Tick();UnityEngine.Time.realtimeSinceStartup+=2;Pump();Check(Plugin.movement.Applied==4,"Python mode never auto generates");
  Options.Instance.scriptMapperCSharp=true;c.Tick();Pump();Check(Plugin.movement.Applied==5,"Engine switch regenerates");
  ScriptMapperInput.Command="center4";BeatmapActionContainer.Undo();Pump();Check(Plugin.movement.Applied==6,"Undo refreshes");
  ScriptMapperInput.Command="center5";BeatmapActionContainer.Redo();Pump();Check(Plugin.movement.Applied==7,"Redo refreshes");
  CameraMovementController.Path=Path.Combine(scratch,"CustomWIPLevels","A","map.dat");Directory.CreateDirectory(Path.GetDirectoryName(CameraMovementController.Path));Options.Instance.scriptMapperAutoPreview=false;
  Manual();Check(File.Exists(Path.Combine(Path.GetDirectoryName(CameraMovementController.Path),"SongScript.json")),"Manual C# saves");
  int beforeWriteFailure=Plugin.movement.Applied;
  using(var locked=File.Open(Path.Combine(Path.GetDirectoryName(CameraMovementController.Path),"SongScript.json"),FileMode.Open,FileAccess.Read,FileShare.None)){Manual();Check(c.HasError&&c.ErrorSummary.StartsWith("Write Failed")&&Plugin.movement.Applied==beforeWriteFailure,"Write error reported and camera retained");Check(c.ErrorDetails.Contains("SongScript.json"),"Write target appears in details");}
  Manual();Check(!c.HasError,"Write recovery clears error");
  Options.Instance.scriptMapperCSharp=false;Options.Instance.scriptMapperExe=System.Reflection.Assembly.GetExecutingAssembly().Location;
  Manual();Check(c.Status.Contains("Python Output Saved"),"Python exit and fresh output accepted");
  CameraMovementController.Path=Path.Combine(scratch,"CustomWIPLevels","A","fail.dat");int applied=Plugin.movement.Applied;Manual();Check(Plugin.movement.Applied==applied,"Nonzero Python exit retains camera");
  Options.Instance.scriptMapperExe=Path.Combine(scratch,"missing.exe");Manual();Check(!c._scriptMapperAlive,"Missing Python exe releases gate");
  var severityLog=new ScriptMapperLogger();severityLog.Log("Normal message!");Check(severityLog.WarningCount==0,"Punctuation is not a warning");severityLog.LogWarning("warning");Check(severityLog.WarningCount==1,"Warning severity counted");
  Options.Instance.scriptMapperCSharp=true;Options.Instance.scriptMapperAutoPreview=true;c.Tick();Pump();
  int beforeWarning=Plugin.movement.Applied;Change("unknown");Pump();
  Check(!c.HasError&&c.HasWarnings&&Plugin.movement.Applied==beforeWarning+1,"Warning output still applied");
  Check(c.ShowWarningNotification&&c.WarningDetails.Contains("unknown")&&c.WarningGrid.HasValue,"Warning notice has message and location");
  int warningVersion=c.WarningVersion;c.InvalidatePreview();Pump();Check(c.WarningVersion==warningVersion,"Repeated warning does not notify again");
  Options.Instance.scriptMapperShowWarnings=false;Check(!c.ShowWarningNotification&&c.HasWarnings&&c.LastLog.Contains("unknown"),"Warning toggle preserves log");
  Options.Instance.scriptMapperShowWarnings=true;Check(c.ShowWarningNotification,"Warning toggle re-enabled");
  Change("center2");Pump();Check(!c.HasWarnings,"Clean generation clears warning");
  Change("q_broken");Pump();Options.Instance.scriptMapperShowWarnings=false;Check(c.HasError&&!c.ShowWarningNotification,"Warning setting cannot suppress errors");
  c.Shutdown();Check(!c._scriptMapperAlive,"Shutdown releases manual gate");
  RuntimeBoundaryChecks.Run(Check, scratch);
  Console.WriteLine("PASS "+checks+" runtime scenarios");return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}finally{c.Shutdown();ScriptMapperInput.Release.Set();if(Directory.Exists(scratch)&&Path.GetDirectoryName(scratch)==Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)&&Path.GetFileName(scratch).StartsWith("MapperRuntime-"))Directory.Delete(scratch,true);}}
}
