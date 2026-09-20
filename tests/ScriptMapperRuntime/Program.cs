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
 static void Pump(){for(int i=0;i<2000;i++){c.Tick();if(!c._scriptMapperAlive)return;Thread.Sleep(2);}throw new Exception("Work did not finish");}
 static void Change(string text){ScriptMapperInput.Command=text;c.NotifyChanged();UnityEngine.Time.realtimeSinceStartup+=.2f;c.Tick();}
 static void Manual(){c.ScriptMapperRun();var stack=new Stack<IEnumerator>();stack.Push(CoroutineStarter.Instance.Active);for(int i=0;stack.Count>0&&i<5000;i++){c.Tick();var e=stack.Peek();if(!e.MoveNext()){(e as IDisposable)?.Dispose();stack.Pop();}else if(e.Current is IEnumerator nested)stack.Push(nested);Thread.Sleep(2);}Check(stack.Count==0&&!c._scriptMapperAlive,"Manual completes and unlocks");}
 static int Main(string[] args){
 if(args.Length==1){if(Path.GetFileName(args[0])=="fail.dat")return 3;File.WriteAllText(Path.Combine(Path.GetDirectoryName(args[0]),"SongScript.json"),"{\"Movements\":[{\"Duration\":1}]}");return 0;}
 string scratch=Path.Combine(Path.GetTempPath(),"MapperRuntime-"+Guid.NewGuid().ToString("N"));try{
  c.Tick();UnityEngine.Time.realtimeSinceStartup=.2f;Pump();Check(Plugin.movement.Applied==1,"Initial generation");
  c.NotifyChanged();UnityEngine.Time.realtimeSinceStartup+=.2f;Pump();Check(Plugin.movement.Applied==1,"Identical input cache");
  ScriptMapperInput.Block=true;ScriptMapperInput.Release.Reset();Change("side2");Check(ScriptMapperInput.Entered.Wait(3000),"Old request started");
  Change("top3");Check(Plugin.movement.Applied==1,"No stale publication during work");ScriptMapperInput.Block=false;ScriptMapperInput.Release.Set();Pump();
  Check(Plugin.movement.Applied==2,"Only latest request published");
  CameraMovementController.atsc.IsPlaying=true;Change("center3");Pump();Check(Plugin.movement.Applied==2,"Playing defers publication");
  c.NotifyChanged();UnityEngine.Time.realtimeSinceStartup+=.2f;Pump();CameraMovementController.atsc.IsPlaying=false;Pump();Check(Plugin.movement.Applied==3,"Deferred survives equal-content edit");
  Change("q_broken");Pump();Check(Plugin.movement.Applied==3,"Failure retains good camera");
  Check(c.HasError&&c.ErrorDetails.Contains("q_broken")&&c.ErrorGrid.HasValue&&c.ErrorBookmarkCommand=="q_broken","Detailed command and location retained");
  Check(c.ErrorDetails.Contains("Exception Details")&&c.ErrorDetails.Contains("Generation Log"),"Exception and core log exposed");
  int errorVersion=c.ErrorVersion;Change("q_broken");Pump();Check(c.ErrorVersion==errorVersion,"Repeated failure does not notify again");
  Change("side3");Pump();Check(Plugin.movement.Applied==4,"Recovery after failure");Check(!c.HasError,"Success clears current error");
  Options.Instance.scriptMapperCSharp=false;c.Tick();UnityEngine.Time.realtimeSinceStartup+=2;Pump();Check(Plugin.movement.Applied==4,"Python mode never auto generates");
  Options.Instance.scriptMapperCSharp=true;c.Tick();UnityEngine.Time.realtimeSinceStartup+=.2f;Pump();Check(Plugin.movement.Applied==5,"Engine switch regenerates");
  ScriptMapperInput.Command="center4";BeatmapActionContainer.Undo();UnityEngine.Time.realtimeSinceStartup+=.2f;Pump();Check(Plugin.movement.Applied==6,"Undo refreshes");
  ScriptMapperInput.Command="center5";BeatmapActionContainer.Redo();UnityEngine.Time.realtimeSinceStartup+=.2f;Pump();Check(Plugin.movement.Applied==7,"Redo refreshes");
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
  Options.Instance.scriptMapperCSharp=true;Options.Instance.scriptMapperAutoPreview=true;c.Tick();UnityEngine.Time.realtimeSinceStartup+=.2f;Pump();
  int beforeWarning=Plugin.movement.Applied;Change("unknown");Pump();
  Check(!c.HasError&&c.HasWarnings&&Plugin.movement.Applied==beforeWarning+1,"Warning output still applied");
  Check(c.ShowWarningNotification&&c.WarningDetails.Contains("unknown")&&c.WarningGrid.HasValue,"Warning notice has message and location");
  int warningVersion=c.WarningVersion;c.InvalidatePreview();UnityEngine.Time.realtimeSinceStartup+=.2f;Pump();Check(c.WarningVersion==warningVersion,"Repeated warning does not notify again");
  Options.Instance.scriptMapperShowWarnings=false;Check(!c.ShowWarningNotification&&c.HasWarnings&&c.LastLog.Contains("unknown"),"Warning toggle preserves log");
  Options.Instance.scriptMapperShowWarnings=true;Check(c.ShowWarningNotification,"Warning toggle re-enabled");
  Change("center2");Pump();Check(!c.HasWarnings,"Clean generation clears warning");
  Change("q_broken");Pump();Options.Instance.scriptMapperShowWarnings=false;Check(c.HasError&&!c.ShowWarningNotification,"Warning setting cannot suppress errors");
  c.Shutdown();Check(!c._scriptMapperAlive,"Shutdown releases manual gate");
  Console.WriteLine("PASS "+checks+" runtime scenarios");return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}finally{c.Shutdown();ScriptMapperInput.Release.Set();if(Directory.Exists(scratch)&&Path.GetDirectoryName(scratch)==Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)&&Path.GetFileName(scratch).StartsWith("MapperRuntime-"))Directory.Delete(scratch,true);}}
}
