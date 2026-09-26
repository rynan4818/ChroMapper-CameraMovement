using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Beatmap.Base;
using Beatmap.Base.Customs;
using ChroMapper_CameraMovement.Util;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ScriptMapper.Core;
using UnityEngine;

class Program
{
    static int checks;
    static void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
    static readonly string Scratch = Path.Combine(Path.GetTempPath(), "MapperInputs-" + Guid.NewGuid().ToString("N"));
    static int Main(string[] args)
    {
        try {
            foreach (int version in new[] {2,3,4}) HostInputs(version);
            ScriptMapperBoundaryChecks.Run(Check);
            Projection(); Watcher();
            Console.WriteLine("PASS input/native checks="+checks); return 0;
        } catch(Exception e) {Console.WriteLine(e);return 1;}
        finally {
            if(Directory.Exists(Scratch) && Path.GetDirectoryName(Scratch)==Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar) && Path.GetFileName(Scratch).StartsWith("MapperInputs-"))
                Directory.Delete(Scratch,true);
        }
    }
    static string Generate(ScriptMapperInput input)
    {
        var snapshot=input.Freeze(out _);
        var mapper=new ScriptMapperService(new QuietLog());
        string output=JsonConvert.SerializeObject(mapper.MapSnapshotAsync(snapshot).GetAwaiter().GetResult());
        input.RecordReads(snapshot);
        return output;
    }
    static string Fingerprint(string[] reads) {var i=ScriptMapperInput.Capture();i.Freeze(out var key,reads);return key;}
    static void HostInputs(int version)
    {
        string dir=Path.Combine(Scratch,"CustomWIPLevels","v"+version);Directory.CreateDirectory(dir);
        string mapPath=Path.Combine(dir,"ExpertPlus.dat");
        Settings.Instance.MapVersion=2;
        var info=Beatmap.Info.V2Info.GetFromJson(SimpleJSON.JSON.Parse("{\"_version\":\"2.1.0\",\"_beatsPerMinute\":120,\"_difficultyBeatmapSets\":[{\"_beatmapCharacteristicName\":\"Standard\",\"_difficultyBeatmaps\":[{\"_difficulty\":\"ExpertPlus\",\"_difficultyRank\":9,\"_beatmapFilename\":\"ExpertPlus.dat\",\"_noteJumpMovementSpeed\":10,\"_noteJumpStartBeatOffset\":0}]}]}"));
        foreach(var p in info.GetType().GetProperties())if(p.PropertyType==typeof(string)&&p.CanRead&&p.CanWrite&&p.GetIndexParameters().Length==0&&p.GetValue(info)==null)p.SetValue(info,"");
        foreach(var d in info.DifficultySets.SelectMany(x=>x.Difficulties))foreach(var p in d.GetType().GetProperties())if(p.PropertyType==typeof(string)&&p.CanRead&&p.CanWrite&&p.GetIndexParameters().Length==0&&p.GetValue(d)==null)p.SetValue(d,"");
        if(version==4) info=Beatmap.Info.V4Info.GetFromJson(Beatmap.Info.V4Info.GetOutputJson(info));
        info.Directory=dir;
        var map=Beatmap.V2.V2Difficulty.GetFromJson(SimpleJSON.JSON.Parse("{\"_version\":\"2.5.0\",\"_notes\":[{\"_time\":4,\"_type\":0,\"_lineIndex\":1,\"_lineLayer\":1,\"_cutDirection\":0},{\"_time\":16,\"_type\":1,\"_lineIndex\":2,\"_lineLayer\":1,\"_cutDirection\":1}],\"_obstacles\":[],\"_events\":[{\"_time\":0,\"_type\":100,\"_floatValue\":120},{\"_time\":2,\"_type\":100,\"_floatValue\":180}],\"_customData\":{\"_bookmarks\":[{\"_time\":0,\"_name\":\"center2\"},{\"_time\":8,\"_name\":\"stop\"}]}}"),mapPath);
        var obj=new GameObject("Isolated ScriptMapper input");obj.SetActive(false);
        var song=obj.AddComponent<BeatSaberSongContainer>();
        typeof(BeatSaberSongContainer).GetField("<Instance>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,song);
        song.Info=info;song.Map=map;song.MapDifficultyInfo=info.DifficultySets.SelectMany(x=>x.Difficulties).First();
        song.LoadedSongSamples=48000*120;song.LoadedSongFrequency=48000;
        map.ValidateBpmEventsAndObjectTimes(120);Settings.Instance.MapVersion=version;
        var baseline=ScriptMapperInput.Capture();var original=Generate(baseline);string[] reads=baseline.ReadPaths;
        if (version == 2) ScriptMapperFreezeChecks.Run(Check, baseline, Scratch);
        string key=baseline.Fingerprint(),editorKey=ScriptMapperInput.ReadEditorSignature();
        map.Time+=50;map.Bookmarks[0].Color=Color.magenta;map.Notes[0].CutDirection=3;
        Check(editorKey==ScriptMapperInput.ReadEditorSignature(),"v"+version+" ignores elapsed mapping time, bookmark color and note direction");
        Check(key==Fingerprint(reads),"v"+version+" effective input hash ignores metadata");
        map.Bookmarks[0].Name="side2";Check(editorKey!=ScriptMapperInput.ReadEditorSignature()&&key!=Fingerprint(reads),"v"+version+" command change");map.Bookmarks[0].Name="center2";
        map.Bookmarks[1].JsonTime+=1;Check(key!=Fingerprint(reads),"v"+version+" bookmark move");map.Bookmarks[1].JsonTime-=1;
        var last=map.Notes.Last();last.JsonTime+=8;Check(editorKey!=ScriptMapperInput.ReadEditorSignature()&&key!=Fingerprint(reads),"v"+version+" terminal note time");last.JsonTime-=8;
        var bpm=map.BpmEvents.Last();bpm.Bpm=240;
        var changed=ScriptMapperInput.Capture();string bpmOutput=Generate(changed);
        Check(editorKey!=ScriptMapperInput.ReadEditorSignature()&&key!=changed.Fingerprint(),"v"+version+" BPM value detection");
        Check(original!=bpmOutput,"v"+version+" BPM value changes actual output timing");
        bpm.Bpm=180;Check(Generate(ScriptMapperInput.Capture())==original,"v"+version+" BPM Undo restores output");
        bpm.JsonTime=3;Check(key!=Fingerprint(reads),"v"+version+" BPM position detection");bpm.JsonTime=2;
        map.BpmEvents.Remove(bpm);Check(key!=Fingerprint(reads),"v"+version+" BPM deletion");map.BpmEvents.Add(bpm);
        info.BeatsPerMinute=150;Check(key!=Fingerprint(reads),"v"+version+" basic BPM");info.BeatsPerMinute=120;
        var saved=ScriptMapperInput.Capture();File.WriteAllText(mapPath,saved.MapJson);File.WriteAllText(Path.Combine(dir,"info.dat"),saved.InfoJson);
        if(saved.BookmarkPath!=null){Directory.CreateDirectory(Path.GetDirectoryName(saved.BookmarkPath));File.WriteAllText(saved.BookmarkPath,saved.BookmarkJson);}
        if(saved.AudioPath!=null)File.WriteAllText(saved.AudioPath,saved.AudioJson);
        map.Time+=10;Check(ScriptMapperInput.Capture().MatchesSavedMap(),"v"+version+" saving tolerates mapping timer");
        var snapInput=ScriptMapperInput.Capture();string fromSnapshot=Generate(snapInput);
        var fileMapper=new ScriptMapperService(new QuietLog());
        Check(fromSnapshot==JsonConvert.SerializeObject(fileMapper.Map(fileMapper.PrepareFileInput(mapPath))),"v"+version+" host snapshot and file generation parity");
        Directory.CreateDirectory(Path.Combine(dir,"script"));File.WriteAllText(Path.Combine(dir,"script","unused.json"),"{\"Movements\":[]}");
        Check(key==Fingerprint(reads),"v"+version+" unreferenced JSON ignored");
        File.WriteAllText(Path.Combine(dir,"script","used.json"),original);map.Bookmarks[0].Name="script,used";
        var referenced=ScriptMapperInput.Capture();Generate(referenced);
        Check(referenced.ReadPaths.Contains(Path.Combine(dir,"script","used.json"),StringComparer.OrdinalIgnoreCase),"v"+version+" script read recorded");
        string referenceKey=referenced.Fingerprint();
        var imported=JObject.Parse(original);imported["Movements"][0]["Duration"]=19;
        File.WriteAllText(Path.Combine(dir,"script","used.json"),imported.ToString());
        Check(referenceKey!=Fingerprint(referenced.ReadPaths),"v"+version+" referenced script edit detected");
        File.Delete(Path.Combine(dir,"script","used.json"));Check(referenceKey!=Fingerprint(referenced.ReadPaths),"v"+version+" referenced file deletion detected");
        Check(referenced.ReadPaths.Contains(Path.Combine(dir,"input.csv"),StringComparer.OrdinalIgnoreCase),"v"+version+" absent CSV existence check recorded");
        // Read-set must retain a missing script so creating it can recover a failure.
        var missing=ScriptMapperInput.Capture();var missingSnapshot=missing.Freeze(out _);
        try{new ScriptMapperService(new QuietLog()).MapSnapshotAsync(missingSnapshot).GetAwaiter().GetResult();throw new Exception("Expected missing script failure");}catch(FileNotFoundException){ }catch(Exception e){Check(e.Message.Contains("Script file missing"),"Missing file reports expected failure");}
        Check(missingSnapshot.AccessedPaths.Contains(Path.Combine(dir,"script","used.json"),StringComparer.OrdinalIgnoreCase),"v"+version+" missing reference recorded");
        if(version==2)PatchSignals(info);
        UnityEngine.Object.DestroyImmediate(obj);
    }
    static void PatchSignals(Beatmap.Info.BaseInfo info)
    {
        var controller=ChroMapper_CameraMovement.Controller.ScriptMapperController.Instance;
        var type=controller.GetType();
        var context=type.GetField("context",BindingFlags.Instance|BindingFlags.NonPublic);
        var revision=type.GetField("revision",BindingFlags.Instance|BindingFlags.NonPublic);
        var harmony=new HarmonyLib.Harmony("ScriptMapper.InputNativeTest");
        try {
            foreach(string name in new[]{"ScriptMapperBaseBpmPatch","ScriptMapperMapRefreshPatch","ScriptMapperInputSettingsPatch"})
                harmony.CreateClassProcessor(type.Assembly.GetType("ChroMapper_CameraMovement.HarmonyPatches."+name)).Patch();
            context.SetValue(controller,"native-test");controller.NotifyChanged();
            long before=(long)revision.GetValue(controller);
            typeof(Beatmap.Info.BaseInfo).GetProperty("BeatsPerMinute").SetValue(info,135f);
            Check((long)revision.GetValue(controller)>before,"Actual basic BPM setter notifies controller");
            before=(long)revision.GetValue(controller);
            typeof(Beatmap.Info.BaseInfo).GetProperty("BeatsPerMinute").SetValue(info,135f);
            Check((long)revision.GetValue(controller)==before,"Identical BPM setter does not generate");
            Settings.Instance.TimeValueDecimalPrecision++;
            Settings.ManuallyNotifySettingUpdatedEvent(nameof(Settings.TimeValueDecimalPrecision),Settings.Instance.TimeValueDecimalPrecision);
            Check((long)revision.GetValue(controller)>before,"Actual serialization setting event notifies controller");
            var refresh=typeof(RefreshMapController).GetMethod("RefreshMap",BindingFlags.Instance|BindingFlags.NonPublic);
            Check(HarmonyLib.Harmony.GetPatchInfo(refresh).Postfixes.Any(p=>p.owner==harmony.Id),"Map reload notification patch installs on actual host method");
        } finally {
            harmony.UnpatchSelf();controller.Shutdown();Settings.Instance.TimeValueDecimalPrecision=3;
        }
    }
    static string ProjectionKey(JObject map)=>ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Map(map.ToString()));
    static void Projection()
    {
        var map=JObject.Parse("{\"_customData\":{\"_BPMChanges\":[{\"_time\":8,\"_BPM\":180,\"_beatsPerBar\":4}]}}");
        string key=ProjectionKey(map);
        foreach(string field in new[]{"_time","_BPM","_beatsPerBar"}){
            var copy=(JObject)map.DeepClone();copy["_customData"]["_BPMChanges"][0][field]=5;Check(key!=ProjectionKey(copy),"Legacy BPM field "+field);
        }
        var audio="{\"songFrequency\":48000,\"bpmData\":[{\"si\":0,\"ei\":96000,\"sb\":0,\"eb\":4}]}";
        string audioKey=ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Audio(audio));
        foreach(string field in new[]{"si","ei","sb","eb"}) {var copy=JObject.Parse(audio);copy["bpmData"][0][field]=7;Check(audioKey!=ScriptMapperInputProjection.Canonical(ScriptMapperInputProjection.Audio(copy.ToString())),"V4 BPM region "+field);}
        var note=JObject.Parse("{\"_notes\":[{\"_time\":10}],\"_customData\":{\"_time\":1}}");
        var changed=(JObject)note.DeepClone();changed["_customData"]["_time"]=2;
        Check(ProjectionKey(note)==ProjectionKey(changed),"Root mapping timer excluded");changed["_notes"][0]["_time"]=20;
        Check(ProjectionKey(note)!=ProjectionKey(changed),"Note beat not confused with root mapping timer");
    }
    static void Watcher()
    {
        string dir=Path.Combine(Scratch,"Watcher");Directory.CreateDirectory(dir);
        string used=Path.Combine(dir,"input.csv");
        using(var watcher=new ScriptMapperFileWatcher(dir)){
            File.WriteAllText(Path.Combine(dir,"SongScript.json"),"{}");Thread.Sleep(100);Check(!watcher.Consume(new[]{used}),"Output save cannot trigger regeneration");
            File.WriteAllText(used,"new input");Check(Wait(watcher,new[]{used}),"Input creation notification");
            File.AppendAllText(used," update");Check(Wait(watcher,new[]{used}),"Input write notification");
            File.Move(used,used+".old");Check(Wait(watcher,new[]{used}),"Input rename notification");
            string folder=Path.Combine(dir,"script");string nested=Path.Combine(folder,"camera.json");
            Directory.CreateDirectory(folder);File.WriteAllText(nested,"{}");Check(Wait(watcher,new[]{nested}),"Missing referenced folder/file creation");
            File.Delete(nested);Check(Wait(watcher,new[]{nested}),"Referenced deletion notification");
            Thread.Sleep(100);watcher.Consume(new[]{nested,folder+Path.DirectorySeparatorChar});
            File.WriteAllText(Path.Combine(folder,"unused.json"),"{}");Thread.Sleep(100);
            Check(!watcher.Consume(new[]{nested,folder+Path.DirectorySeparatorChar}),"Unreferenced JSON does not even queue an input check");
        }
    }
    static bool Wait(ScriptMapperFileWatcher watcher,string[] paths) {for(int i=0;i<150;i++){if(watcher.Consume(paths))return true;Thread.Sleep(10);}return false;}
}
class QuietLog:ScriptMapper.Core.Abstractions.ILogger {public void Log(string x){}public void LogWarning(string x){}public void LogError(string x){}public void LogDebug(string x){} }
