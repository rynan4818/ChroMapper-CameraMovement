using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using Newtonsoft.Json;
using UnityEngine;
using Object=UnityEngine.Object;

internal static class MovementRecordChecks
{
    private static void Write(string path,int frames=3,bool invalid=false)
    {
        var meta=new MovementJson {objectCount=2,recordCount=frames,recordFrameRate=60,
            objectNames=new List<string>{"Rig/BoneA","SaberRig/BoneS"},
            objectScales=new List<Scale>{new Scale{x=1,y=1,z=1},new Scale{x=2,y=3,z=4}},
            Settings=new List<Setting>{
                new Setting {type="Avatar",topObjectStrings=new List<string>{"^Rig/"},rescaleString="^Rig/"},
                new Setting {type="Saber",topObjectStrings=new List<string>{"^SaberRig/"},rescaleString="^SaberRig/"}}};
        using(var writer=new BinaryWriter(File.Create(path),Encoding.UTF8))
        {
            writer.Write(invalid?"{":JsonConvert.SerializeObject(meta));
            for(int i=0;i<frames;i++)
            {
                writer.Write((float)i);
                foreach(var pos in new[]{new Vector3(2*i-1,4*i-2,6*i-3),new Vector3(2*i,4*i-1,6*i-2)})
                {
                    writer.Write(pos.x);writer.Write(pos.y);writer.Write(pos.z);
                    var q=Quaternion.Euler(0,(i-1)*120,0);writer.Write(q.x);writer.Write(q.y);writer.Write(q.z);writer.Write(q.w);
                }
            }
        }
    }
    public static IEnumerator Run(string[] args)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        int count=0;void Check(bool ok,string message){count++;if(!ok)throw new Exception("Movement record: "+message);}
        var optionField=typeof(Options).GetField("instance",flags);var saved=optionField.GetValue(null);
        var savedPlayer=CameraMovementController.movementPlayerOptions;
        var avatar=new GameObject("AvatarRoot");var avatarBone=new GameObject("BoneA");avatarBone.transform.SetParent(avatar.transform,false);
        var saber=new GameObject("SaberRoot");var saberBone=new GameObject("BoneS");saberBone.transform.SetParent(saber.transform,false);
        string path=Path.Combine(args[0],"owned.movement"),bad=Path.Combine(args[0],"bad.movement"),empty=Path.Combine(args[0],"empty.movement");
        string single=Path.Combine(args[0],"one.movement"),shortFile=Path.Combine(args[0],"short.movement");
        try
        {
            optionField.SetValue(null,new Options {avatarCameraScale=2,avatarScale=3,originXoffset=1,originYoffset=2,originZoffset=3,
                avatarYoffset=.5f,originMatchOffsetY=10,originMatchOffsetZ=20,deletePattan=""});
            Write(path);Write(bad,0,true);Write(empty,0);
            Write(single,1);Write(shortFile);using(var file=File.OpenWrite(shortFile))file.SetLength(file.Length-10);
            CameraMovementController.movementPlayerOptions=new MovementPlayerOptions {movementFileName=path};
            var reader=new MovementPlayerController();
            Task<MovementJson> meta=reader.ReadMetaDataAsync(path);while(!meta.IsCompleted)yield return null;
            Check(meta.Result.objectNames.Count==2&&meta.Result.recordCount==3,"metadata values");
            foreach(int mode in new[]{3,1,2})
            {
                var player=new MovementPlayerController();
                Task task=player.SetMovementDataAsync((mode&1)!=0?avatar:null,(mode&2)!=0?saber:null);
                while(!task.IsCompleted)yield return null;
                if(mode!=3)
                {
                    Check(!task.IsFaulted&&player._init&&!player._initActive,"single model ready: "+mode);
                    Check(player._movementModels.Count==1&&player._movementModels[0].Item2==(mode==1?0:1),"single model mapping: "+mode);
                    player.MovementUpdate(1.5f);
                    Check(Vector3.Distance((mode==1?avatarBone:saberBone).transform.position,mode==1?new Vector3(6,23,38):new Vector3(8,25,40))<.001f,"single model playback: "+mode);
                    task=player.SetMovementDataAsync(mode==1?avatar:null,mode==2?saber:null);while(!task.IsCompleted)yield return null;
                    Check(!task.IsFaulted&&player.eventID==0,"single model cached reload: "+mode);
                    continue;
                }
                task.GetAwaiter().GetResult();
                Check(player._init&&!player._initActive&&player._loadMovementFileName==path,"both models ready");
                Check(player._movementModels.Count==2&&player._movementModels[0].Item1==avatarBone.transform&&player._movementModels[0].Item2==0&&
                    player._movementModels[1].Item1==saberBone.transform&&player._movementModels[1].Item2==1,"transform mapping order and indexes");
                Check(avatar.transform.localScale==Vector3.one*2&&saber.transform.localScale==new Vector3(4,6,8),"recorded rescale and camera scale");
                Check(player._movementData.Count==3&&player._movementData[1].position[0]==new Vector3(2,4,6),"binary frame positions and origin offset");
                foreach(float time in new[]{-1f,0f,1f,1.5f,2f,4f})
                {
                    player.MovementPositionReset();player.MovementUpdate(time);
                    float percent=Mathf.Clamp01(time-1);
                    Check(Vector3.Distance(avatarBone.transform.position,new Vector3(4+4*percent,19+8*percent,32+12*percent))<.001f,"avatar fixed frame "+time);
                    Check(Vector3.Distance(saberBone.transform.position,new Vector3(6+4*percent,21+8*percent,34+12*percent))<.001f,"saber fixed frame "+time);
                    float angle=percent==.5f?60:percent*120;
                    Check(Quaternion.Angle(avatarBone.transform.rotation,Quaternion.Euler(0,angle,0))<.02f,"rotation "+time);
                }
                player.MovementUpdate(2);player.MovementPositionReset();player.MovementUpdate(1);
                Check(avatarBone.transform.position==new Vector3(4,19,32),"rewind after reset");
                avatar.transform.localScale=Vector3.one;saber.transform.localScale=Vector3.one;
                task=player.SetMovementDataAsync(avatar,saber);while(!task.IsCompleted)yield return null;
                Check(!task.IsFaulted&&avatar.transform.localScale==Vector3.one*2&&saber.transform.localScale==new Vector3(4,6,8)&&player.eventID==0,"cached reload restores scale and timeline");
            }
            CameraMovementController.movementPlayerOptions.movementFileName=bad;
            var failed=new MovementPlayerController();Task invalid=failed.SetMovementDataAsync(avatar,saber);while(!invalid.IsCompleted)yield return null;
            Check(!invalid.IsFaulted&&!failed._init&&!failed._initActive,"invalid metadata releases busy");
            CameraMovementController.movementPlayerOptions.movementFileName=path;
            Task retry=failed.SetMovementDataAsync(avatar,saber);while(!retry.IsCompleted)yield return null;
            Check(!retry.IsFaulted&&failed._init&&!failed._initActive,"retry after invalid metadata");
            CameraMovementController.movementPlayerOptions.movementFileName=empty;
            var emptyPlayer=new MovementPlayerController();Task noFrames=emptyPlayer.SetMovementDataAsync(avatar,saber);while(!noFrames.IsCompleted)yield return null;
            Check(!noFrames.IsFaulted&&!emptyPlayer._init&&!emptyPlayer._initActive,"empty recording is not ready");
            Vector3 before=avatarBone.transform.position;emptyPlayer.MovementUpdate(1);
            Check(avatarBone.transform.position==before,"empty recording update is harmless");
            foreach(string invalidPath in new[]{single,shortFile})
            {
                CameraMovementController.movementPlayerOptions.movementFileName=invalidPath;
                var partial=new MovementPlayerController();Task load=partial.SetMovementDataAsync(avatar,saber);while(!load.IsCompleted)yield return null;
                Check(!load.IsFaulted&&!partial._init&&!partial._initActive,"incomplete recording rejected: "+Path.GetFileName(invalidPath));
            }
            CameraMovementController.movementPlayerOptions.movementFileName=path;Options.Instance.deletePattan="[";
            var regexPlayer=new MovementPlayerController();Task regex=regexPlayer.SetMovementDataAsync(avatar,saber);while(!regex.IsCompleted)yield return null;
            Check(regex.IsFaulted&&!regexPlayer._init&&!regexPlayer._initActive,"mapping exception releases busy");
            Options.Instance.deletePattan="";regex=regexPlayer.SetMovementDataAsync(avatar,saber);while(!regex.IsCompleted)yield return null;
            Check(!regex.IsFaulted&&regexPlayer._init&&!regexPlayer._initActive,"mapping exception can retry");
            var lifetime = MovementLoadLifetimeChecks.Run(Check, avatar, saber, path);
            while (lifetime.MoveNext()) yield return lifetime.Current;
            Console.WriteLine("PASS movement record checks="+count);
        }
        finally
        {
            optionField.SetValue(null,saved);CameraMovementController.movementPlayerOptions=savedPlayer;
            Object.DestroyImmediate(avatar);Object.DestroyImmediate(saber);
            foreach(var file in new[]{path,bad,empty,single,shortFile})if(File.Exists(file))File.Delete(file);
        }
    }
}
