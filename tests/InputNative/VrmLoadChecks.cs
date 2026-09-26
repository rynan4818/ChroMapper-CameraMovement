using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using HarmonyLib;
using UniGLTF;
using UnityEngine;
using Object=UnityEngine.Object;

internal static class VrmLoadChecks
{
    private static readonly List<string> calls=new List<string>();
    private static bool failApply;
    private static bool Skip(MethodBase __originalMethod)
    {
        calls.Add(__originalMethod.Name);
        if (failApply && __originalMethod.Name=="AvatarOptionLoad") throw new InvalidOperationException("expected apply failure");
        return false;
    }
    public static IEnumerator Run(string[] args)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        int count=0;void Check(bool ok,string message){count++;if(!ok)throw new Exception("VRM load: "+message);}
        var optionField=typeof(Options).GetField("instance",flags);object savedOptions=optionField.GetValue(null);
        var savedAvatar=VRMAvatarController.avatar;bool savedActive=VRMAvatarController.loadActive;
        string path=Path.Combine(args[0],"owned-model.vrm");File.WriteAllText(path,"stub loader fixture");
        var harmony=new Harmony("CameraMovement.Tests.VrmLoader");
        var owned=new List<GameObject>();
        RuntimeGltfInstance Model() {var go=new GameObject("Owned VRM load");owned.Add(go);return go.AddComponent<RuntimeGltfInstance>();}
        try
        {
            optionField.SetValue(null,new Options {avatarFileName=path,cameraMovementEnable=true,customAvatar=true,avatar=true});
            foreach(var name in new[]{"EnableUpdateWhenOffscreen","ShowMeshes"})
                harmony.Patch(typeof(RuntimeGltfInstance).GetMethod(name),new HarmonyMethod(typeof(VrmLoadChecks).GetMethod(nameof(Skip),flags)));
            foreach(var name in new[]{"AvatarTransformSet","AvatarOptionLoad","SpringBoneEnable"})
                harmony.Patch(typeof(VRMAvatarController).GetMethod(name),new HarmonyMethod(typeof(VrmLoadChecks).GetMethod(nameof(Skip),flags)));
            VRMAvatarController.avatar=null;VRMAvatarController.loadActive=false;
            var loader=new VRMAvatarController();var completion=new TaskCompletionSource<RuntimeGltfInstance>();
            int loads=0;string request=null;calls.Clear();
            Task first=loader.LoadModelAsync(p=>{loads++;request=p;return completion.Task;});
            Check(!first.IsCompleted&&VRMAvatarController.loadActive&&loads==1&&request==path,"pending request captured once");
            Task duplicate=loader.LoadModelAsync(p=>{loads++;return Task.FromResult(Model());});
            Check(duplicate.IsCompleted&&loads==1,"busy request does not load twice");
            var model=Model();completion.SetResult(model);
            while(!first.IsCompleted)yield return null;
            first.GetAwaiter().GetResult();
            Check(VRMAvatarController.avatar==model&&!VRMAvatarController.loadActive,"successful result assigned and busy cleared");
            Check(string.Join(",",calls)=="EnableUpdateWhenOffscreen,ShowMeshes,AvatarTransformSet,AvatarOptionLoad,SpringBoneEnable","apply order");
            Check(model.gameObject.layer==25,"loaded model layer");
            calls.Clear();
            Task failure=loader.LoadModelAsync(p=>Task.FromException<RuntimeGltfInstance>(new IOException("expected load failure")));
            while(!failure.IsCompleted)yield return null;
            Check(!failure.IsFaulted&&!VRMAvatarController.loadActive&&VRMAvatarController.avatar==null,"failure clears active and avatar");
            Check(calls.Count==0,"failure does not apply");
            yield return null;
            Check(model==null,"old model destroyed after replacement failure");
            var retry=Model();Task retried=loader.LoadModelAsync(p=>Task.FromResult(retry));
            while(!retried.IsCompleted)yield return null;
            Check(!retried.IsFaulted&&VRMAvatarController.avatar==retry&&!VRMAvatarController.loadActive,"retry after failure succeeds");
            failApply=true;
            var broken=Model();
            Task applyFailure=loader.LoadModelAsync(p=>Task.FromResult(broken));
            while(!applyFailure.IsCompleted)yield return null;
            Check(applyFailure.IsFaulted&&!VRMAvatarController.loadActive&&VRMAvatarController.avatar==null,"apply failure releases busy and partial model");
            yield return null;
            Check(broken==null,"partial model destroyed after apply failure");
            failApply=false;
            var recovered=Model();Task recovery=loader.LoadModelAsync(p=>Task.FromResult(recovered));
            while(!recovery.IsCompleted)yield return null;
            Check(!recovery.IsFaulted&&VRMAvatarController.avatar==recovered&&!VRMAvatarController.loadActive,"retry after apply failure succeeds");
            Console.WriteLine("PASS VRM load checks="+count);
        }
        finally
        {
            failApply=false;harmony.UnpatchSelf();optionField.SetValue(null,savedOptions);VRMAvatarController.avatar=savedAvatar;VRMAvatarController.loadActive=savedActive;
            foreach(var go in owned)if(go!=null)Object.DestroyImmediate(go);
            if(File.Exists(path))File.Delete(path);
        }
    }
}
