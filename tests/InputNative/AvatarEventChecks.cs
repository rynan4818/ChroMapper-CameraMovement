using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using VRM;
using Object=UnityEngine.Object;

internal static class AvatarEventChecks
{
    private static Dictionary<BlendShapeKey,float> applied;
    private static int applications;
    private static bool Apply(IEnumerable<KeyValuePair<BlendShapeKey,float>> __0)
    {applications++;applied=__0.ToDictionary(p=>p.Key,p=>p.Value);return false;}
    public static IEnumerator Run(string[] args)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        int count=0;void Check(bool ok,string message){count++;if(!ok)throw new Exception("Avatar events: "+message);}
        var optionField=typeof(Options).GetField("instance",flags);var savedOptions=optionField.GetValue(null);
        var savedBlend=VRMAvatarController.blendShapeController;var savedBlink=VRMAvatarController.m_blink;
        var noBlinkDefault=NalulunaAvatarsEventController.DefaultNoBlinkKeys.ToArray();
        var noChangeDefault=NalulunaAvatarsEventController.DefaultNoDefaultBlendShapeChangeKeys.ToArray();
        var root=new GameObject("Owned avatar events");root.SetActive(false);
        var assets=new List<Object>();var harmony=new Harmony("CameraMovement.Tests.AvatarEvents");
        string path=Path.Combine(args[0],"owned-avatar-events.json");
        try
        {
            optionField.SetValue(null,new Options {avatarBlinker=true});
            var proxy=root.AddComponent<VRMBlendShapeProxy>();var avatar=ScriptableObject.CreateInstance<BlendShapeAvatar>();assets.Add(avatar);
            avatar.Clips=new List<BlendShapeClip>();
            foreach(var preset in new[]{BlendShapePreset.Neutral,BlendShapePreset.Joy,BlendShapePreset.A,BlendShapePreset.Blink})
            {
                var clip=ScriptableObject.CreateInstance<BlendShapeClip>();clip.Preset=preset;clip.BlendShapeName=preset.ToString();
                avatar.Clips.Add(clip);assets.Add(clip);
            }
            proxy.BlendShapeAvatar=avatar;
            var blink=root.AddComponent<Blinker>();VRMAvatarController.m_blink=blink;
            harmony.Patch(typeof(VRMBlendShapeProxy).GetMethod("SetValues"),new HarmonyMethod(typeof(AvatarEventChecks).GetMethod(nameof(Apply),flags)));
            var blend=new BlendShapeController {m_proxy=proxy,m_blink=blink};VRMAvatarController.blendShapeController=blend;blend.Setup();
            var neutral=BlendShapeKey.CreateFromPreset(BlendShapePreset.Neutral);var joy=BlendShapeKey.CreateFromPreset(BlendShapePreset.Joy);var a=BlendShapeKey.CreateFromPreset(BlendShapePreset.A);
            Check(applied[neutral]==1&&applied[joy]==0,"setup neutral");
            var events=root.AddComponent<NalulunaAvatarsEventController>();events._scriptFile=path;
            var data=new NalulunaAvatarsEvents {
                _settings=new EventSetting {blendShapesNoBlinkUser=new List<string>{" joy "},noDefaultBlendShapeChangeKeys=new List<string>{"JOY"}},
                _events=new List<Events>{
                    new Events {_time=3,_key="SetBlendShapeNeutral",_value="A,0.3"},
                    new Events {_time=1,_duration=1,_key="BlendShape",_value="Joy,0.8"},
                    new Events {_time=.5f,_key="StopAutoBlink"},
                    new Events {_time=2.5f,_key="StartAutoBlink"}}};
            File.WriteAllText(path,JsonConvert.SerializeObject(data));Check(events.LoadEventData(),"load valid events");
            var frames=blend.songTimeBlendShapeKeys;
            float[] times={0,.5f,1,1.166f,2,2.166f,2.5f,3,3.166f};
            Check(frames.Count==times.Length&&frames.Select((f,i)=>Math.Abs(f.Item1-times[i])<.0001f).All(x=>x),"fixed transition times");
            Check(frames[3].Item2[joy]==.8f&&frames[3].Item2[neutral]==1&&!frames[3].Item3,"custom no blink/no default change");
            Check(frames[8].Item2[a]==.3f&&frames[8].Item2[neutral]==0&&frames[8].Item3,"neutral replacement");
            blend.SongTimeReset();blend.SongTimeUpdate(1.083f);
            Check(Math.Abs(applied[joy]-.4f)<.001f&&applied[neutral]==1&&!blink.enabled,"fixed halfway interpolation and blink");
            blend.SongTimeUpdate(4);Check(applied[a]==.3f&&blink.enabled,"past final frame");
            blend.SongTimeReset();blend.SongTimeUpdate(0);Check(applied[neutral]==1&&applied[joy]==0,"rewind");
            var value=events.GetValue(" joy ,bad");Check(value.Item1.Count==1&&value.Item1[0].Equals(joy)&&value.Item2[0]==1,"invalid strength defaults to one");
            Check(events.GetValue("unknown,.8").Item1.Count==0,"unknown key ignored");
            Check(events.GetValue("JOY,0.25").Item2[0]==.25f,"invariant decimal");
            Check(events.LoadEventData()&&ReferenceEquals(frames,blend.songTimeBlendShapeKeys),"unchanged file timestamp cached");
            Check(NalulunaAvatarsEventController.DefaultNoBlinkKeys.Count==noBlinkDefault.Length&&
                NalulunaAvatarsEventController.DefaultNoDefaultBlendShapeChangeKeys.Count==noChangeDefault.Length,"shared defaults unchanged");
            events.ResetEventData();Check(events.LoadEventData(),"reload");
            Check(events.noBlinkKeys.Count==noBlinkDefault.Length+1&&events.noDefaultBlendShapeChangeKeys.Count==noChangeDefault.Length+1,"repeat load does not accumulate");
            var second=root.AddComponent<NalulunaAvatarsEventController>();
            Check(second.noBlinkKeys.Count==noBlinkDefault.Length&&second.noDefaultBlendShapeChangeKeys.Count==noChangeDefault.Length,"second instance gets only defaults");
            events.noBlinkKeys.Add(a);events.noDefaultBlendShapeChangeKeys.Add(joy);
            Check(second.noBlinkKeys.Count==noBlinkDefault.Length&&NalulunaAvatarsEventController.DefaultNoBlinkKeys.Count==noBlinkDefault.Length&&
                second.noDefaultBlendShapeChangeKeys.Count==noChangeDefault.Length&&NalulunaAvatarsEventController.DefaultNoDefaultBlendShapeChangeKeys.Count==noChangeDefault.Length,
                "instance list edits cannot mutate other owner or defaults");
            File.WriteAllText(path,"{\"_events\":[]}");events.ResetEventData();Check(!events.LoadEventData(),"empty event file rejected");
            Check(events.LoadFromJson("{}"),"public JSON valid empty model");
            Check(!events.LoadFromJson("{")&&events._nalulunaAvatarsEvents==null,"malformed JSON clears prior parsed object");
            Check(events.GetValue(null).Item1.Count==0&&events.GetValue(" ").Item1.Count==0,"missing value is ignored");
            data._events.Insert(0,null);data._events.Add(new Events {_time=10,_duration=1,_key="BlendShape",_value=null});
            data._settings.blendShapesNoBlinkUser.Add(null);data._settings.noDefaultBlendShapeChangeKeys.Add(" ");
            File.WriteAllText(path,JsonConvert.SerializeObject(data));events.ResetEventData();
            Check(events.LoadEventData()&&blend.songTimeBlendShapeKeys.Count==times.Length,"null entries and missing values do not break valid events");
            Check(events.LoadFromJson("{}"),"valid JSON succeeds after parse failure");
            var keys=new List<BlendShapeKey>{joy};var strength=new List<float>{.2f};blend.SetFace(keys,strength);
            Check(applied[joy]==.2f,"initial caller list applied");
            strength[0]=.9f;blend.SetFace(keys,strength);
            Check(applied[joy]==.9f,"mutated caller values trigger application");
            keys[0]=a;blend.SetFace(keys,strength);
            Check(applied[a]==.9f&&applied[joy]==0,"mutated caller keys trigger application");
            int sent=applications;blend.SetFace(new List<BlendShapeKey>{a},new List<float>{.9f});
            Check(applications==sent,"equal copied values do not reapply");
            blend.SetFace(neutral,1);sent=applications;
            var otherRoot=new GameObject("Owned replacement proxy");otherRoot.transform.SetParent(root.transform,false);
            var otherProxy=otherRoot.AddComponent<VRMBlendShapeProxy>();otherProxy.BlendShapeAvatar=avatar;
            blend.m_proxy=otherProxy;blend.Setup();
            Check(applications==sent+1&&applied[neutral]==1,"setup applies neutral to replacement proxy despite equal cached values");
            events.ResetEventData();Check(events.LoadEventData(),"restore cached source before target replacement");
            var replacement=new BlendShapeController {m_proxy=proxy,m_blink=blink};replacement.Setup();
            VRMAvatarController.blendShapeController=replacement;
            Check(events.LoadEventData()&&replacement.songTimeBlendShapeKeys!=null&&replacement.songTimeBlendShapeKeys.Count==times.Length,
                "unchanged source applies to replacement controller");
            VRMAvatarController.blendShapeController=null;Check(!events.LoadEventData(),"missing target does not report applied");
            var waiting=new BlendShapeController {m_proxy=proxy,m_blink=blink};VRMAvatarController.blendShapeController=waiting;
            Check(!events.LoadEventData(),"target without clips waits for setup");waiting.Setup();
            Check(events.LoadEventData()&&waiting.songTimeBlendShapeKeys!=null&&waiting.songTimeBlendShapeKeys.Count==times.Length,"same timestamp retries when target becomes ready");
            Console.WriteLine("PASS avatar event checks="+count);
            yield break;
        }
        finally
        {
            harmony.UnpatchSelf();optionField.SetValue(null,savedOptions);VRMAvatarController.blendShapeController=savedBlend;VRMAvatarController.m_blink=savedBlink;
            NalulunaAvatarsEventController.DefaultNoBlinkKeys.Clear();NalulunaAvatarsEventController.DefaultNoBlinkKeys.AddRange(noBlinkDefault);
            NalulunaAvatarsEventController.DefaultNoDefaultBlendShapeChangeKeys.Clear();NalulunaAvatarsEventController.DefaultNoDefaultBlendShapeChangeKeys.AddRange(noChangeDefault);
            Object.DestroyImmediate(root);foreach(var asset in assets)Object.DestroyImmediate(asset);if(File.Exists(path))File.Delete(path);applied=null;
        }
    }
}
