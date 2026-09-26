using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Newtonsoft.Json.Linq;
using ScriptMapper.Core;
namespace UnityEngine {public static class Time{public static float realtimeSinceStartup;public static int frameCount;}public static class Mathf{public static int Clamp(int n,int a,int b)=>Math.Max(a,Math.Min(b,n));}public class Coroutine{} }
public class BeatmapAction{}
public static class BeatmapActionContainer {public static event Action<BeatmapAction> ActionCreatedEvent,ActionUndoEvent,ActionRedoEvent;public static void Change()=>ActionCreatedEvent?.Invoke(new BeatmapAction());public static void Undo()=>ActionUndoEvent?.Invoke(new BeatmapAction());public static void Redo()=>ActionRedoEvent?.Invoke(new BeatmapAction());}
namespace ChroMapper_CameraMovement.Configuration {public class Options {public static Options Instance=new Options();public bool cameraMovementEnable=true,scriptMapperCSharp=true,scriptMapperAutoPreview=true,scriptMapperShowWarnings=true,scriptMapperApplyWhilePlaying;public string scriptMapperExe="missing.exe",scriptMapperLog="log_latest.txt";} }
namespace ChroMapper_CameraMovement.CameraPlus {public class CameraMovement {public bool dataLoaded;public Data data=new Data();public class Data {public static Func<string,bool> LoadObserver;public JArray Movements;public bool LoadFromJson(string text){Movements=(JArray)JObject.Parse(text)["Movements"];return Movements!=null&&(LoadObserver?.Invoke(text)??true);}}} }
namespace ChroMapper_CameraMovement.Component {
 public class Clock {public bool IsPlaying;}
 public class Saver {public bool IsSaving;public Action SaveObserver;public void Save(){SaveObserver?.Invoke();} }
 public class CameraMovementController {public static Clock atsc=new Clock();public static Saver autoSave=new Saver();public static string Path="D:/Test/CustomWIPLevels/A/map.dat";public static string MapGet()=>Path;public int Applied;public CameraPlus.CameraMovement Last;public Action ApplyObserver;public void ApplyGeneratedCamera(CameraPlus.CameraMovement c){Applied++;Last=c;ApplyObserver?.Invoke();} }
 public class CoroutineStarter {public static CoroutineStarter Instance=new CoroutineStarter();public IEnumerator Active;public UnityEngine.Coroutine StartCoroutine(IEnumerator e){Active=e;return new UnityEngine.Coroutine();}}
}
namespace ChroMapper_CameraMovement {public static class Plugin {public static Component.CameraMovementController movement=new Component.CameraMovementController();} }
namespace ChroMapper_CameraMovement.Util {
 internal class ScriptMapperInput {
  internal static int FreezeCount,CaptureCount;internal static string LastFrozenCommand;
  internal static double Bpm=120;internal static object Context=new object();internal static object EditorContext=>Context;internal string[] ReadPaths=new string[0];
  internal static string Command="center2";internal string command=Command,map=Component.CameraMovementController.Path;internal double bpm=Bpm;
  internal static ManualResetEventSlim Entered=new ManualResetEventSlim(),Release=new ManualResetEventSlim(true);internal static bool Block;
  internal static string DependencyStampValue="same";internal static bool SavedMapMatches=true;internal static Exception FreezeError;private readonly Exception freezeError=FreezeError;internal string FrozenStamp=DependencyStampValue;
  internal string MapPath=>map;internal string Directory=>System.IO.Path.GetDirectoryName(map);
  internal string EditorSignature=>map+command+bpm;
  internal static string ReadEditorSignature()=>Component.CameraMovementController.Path+Command+Bpm;
  internal static bool MayAffectInput(BeatmapAction action)=>true;
  internal void RecordReads(ScriptMapperSnapshot snapshot){ReadPaths=snapshot.AccessedPaths;}
  internal string Fingerprint()=>EditorSignature;
  internal static ScriptMapperInput Capture(){CaptureCount++;return new ScriptMapperInput();}
  internal string DependencyStamp()=>DependencyStampValue;
  internal bool MatchesSavedMap()=>SavedMapMatches;
  internal ScriptMapperSnapshot Freeze(out string hash,string[] previousReads=null){Interlocked.Increment(ref FreezeCount);LastFrozenCommand=command;if(Block){Entered.Set();if(!Release.Wait(10000))throw new Exception("Gate timeout");}if(freezeError!=null)throw freezeError;hash=EditorSignature;return new ScriptMapperSnapshot(map,new Dictionary<string,string>{[map]="{\"_notes\":[],\"_customData\":{\"_bookmarks\":[{\"_time\":0,\"_name\":\""+command+"\"},{\"_time\":4,\"_name\":\"stop\"}]}}",[System.IO.Path.Combine(Directory,"info.dat")]="{\"_beatsPerMinute\":"+bpm.ToString(System.Globalization.CultureInfo.InvariantCulture)+"}"});}
 }
}
