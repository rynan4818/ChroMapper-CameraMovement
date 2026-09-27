using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.Util;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

internal static class AssetModelLoadChecks
{
    private static Action<bool,GameObject> complete;
    private static int loads;
    private static string requested;
    private static IEnumerator Empty(){yield break;}
    private static bool Read(string assetFile,Action<bool,GameObject> result,ref IEnumerator __result)
    {loads++;requested=assetFile;complete=result;__result=Empty();return false;}
    public static IEnumerator Run(string[] args)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        int checks=0;void Check(bool ok,string message){checks++;if(!ok)throw new Exception("Asset model: "+message);}
        var fields=new Dictionary<FieldInfo,object>();var properties=new Dictionary<PropertyInfo,object>();
        void Set(Type type,string name,object value){var f=type.GetField(name,flags);fields.Add(f,f.GetValue(null));f.SetValue(null,value);}
        void SetProperty(Type type,string name,object value){var p=type.GetProperty(name,flags);properties.Add(p,p.GetValue(null));p.SetValue(null,value);}
        var harmony=new Harmony("CameraMovement.Tests.AssetModels");
        var owner=new GameObject("Owned asset controller");owner.SetActive(false);
        var models=new List<GameObject>();
        GameObject Model(){var model=new GameObject("Owned asset model");models.Add(model);var child=new GameObject("Bone");child.transform.SetParent(model.transform,false);return model;}
        string avatarPath=Path.Combine(args[0],"owned.avatar"),saberPath=Path.Combine(args[0],"owned.saber"),nextPath=Path.Combine(args[0],"next.avatar");
        foreach(var path in new[]{avatarPath,saberPath,nextPath})File.WriteAllText(path,"controlled reader");
        try
        {
            Set(typeof(Options),"instance",new Options {avatarFileName=avatarPath,cameraMovementEnable=true,customAvatar=true,avatar=true,movementPlayer=true,
                avatarCameraScale=2,avatarScale=3,originXoffset=1,originMatchOffsetY=10,originMatchOffsetZ=20});
            Set(typeof(CameraMovementController),"movementPlayerOptions",new MovementPlayerOptions {saberFileName=saberPath,saberEnabled=true});
            Set(typeof(CameraMovementController),"avatarModel",null);Set(typeof(CameraMovementController),"saberModel",null);
            SetProperty(typeof(CameraMovementController),"avatarDefaultTransform",null);SetProperty(typeof(CameraMovementController),"saberDefaultTransform",null);
            SetProperty(typeof(VRMAvatarController),"avatar",null);
            var controller=owner.AddComponent<CameraMovementController>();
            harmony.Patch(typeof(UnityUtility).GetMethod("AssetLoadCoroutine",flags),new HarmonyMethod(typeof(AssetModelLoadChecks).GetMethod(nameof(Read),flags)));
            loads=0;var normal=controller.CustomAvatarLoad();
            Check(normal.MoveNext()&&controller.customAvatarLoad==1&&requested==avatarPath,"normal request begins and waits");
            Check(!controller.CustomAvatarLoad().MoveNext()&&loads==1,"normal duplicate request suppressed");
            var avatar=Model();complete(true,avatar);Check(!normal.MoveNext(),"normal completes");
            Check(CameraMovementController.avatarModel==avatar&&controller.currentAvatarFile==avatarPath&&controller.customAvatarLoad==2,"normal result assigned");
            Check(avatar.transform.localScale==Vector3.one*6&&avatar.transform.position==new Vector3(2,10,20)&&avatar.activeSelf,"normal pose/visibility");
            Check(CameraMovementController.avatarDefaultTransform.Count==3,"normal snapshot root duplicate and bone retained");
            Check(!controller.CustomAvatarLoad().MoveNext()&&loads==1,"normal reuse skips read");
            var saber=controller.CustomrSaberload();Check(saber.MoveNext()&&controller.customSaberLoad==1&&requested==saberPath,"saber request waits");
            Check(!controller.CustomrSaberload().MoveNext()&&loads==2,"saber duplicate request suppressed");
            var saberModel=Model();complete(true,saberModel);Check(!saber.MoveNext(),"saber completes");
            Check(CameraMovementController.saberModel==saberModel&&controller.currentSaberFile==saberPath&&controller.customSaberLoad==2,"saber result assigned");
            Check(saberModel.transform.localScale==Vector3.one*2&&saberModel.transform.position==new Vector3(2,10,20)&&saberModel.activeSelf,"saber pose/visibility");
            CameraMovementController.movementPlayerOptions.saberEnabled=false;
            Check(!controller.CustomrSaberload().MoveNext()&&!saberModel.activeSelf&&loads==2,"saber reuse obeys visibility");
            Object.Destroy(avatar.transform.GetChild(0).gameObject);
            yield return null;
            Check(!controller.CustomAvatarLoad().MoveNext() && avatar != null, "destroyed bone does not prevent reuse");
            UnityUtility.RestoreTransforms(null);
            Check(avatar.transform.localScale == Vector3.one * 6, "empty restoration preserves live model");
            Options.Instance.avatarFileName=nextPath;
            normal=controller.CustomAvatarLoad();Check(normal.MoveNext(),"normal replacement begins");
            complete(false,null);Check(!normal.MoveNext()&&controller.customAvatarLoad==0&&CameraMovementController.avatarModel==null,"normal failure releases loading state");
            yield return null;Check(avatar==null,"old normal model released");
            normal=controller.CustomAvatarLoad();Check(normal.MoveNext(),"normal failure can retry");
            var retry=Model();complete(true,retry);Check(!normal.MoveNext()&&controller.customAvatarLoad==2&&CameraMovementController.avatarModel==retry,"normal retry succeeds");
            Options.Instance.avatarFileName=avatarPath;
            normal=controller.CustomAvatarLoad();Check(normal.MoveNext(),"changed path request begins");
            var pathLate=Model();Options.Instance.avatarFileName=nextPath;
            complete(true,pathLate);Check(!normal.MoveNext()&&CameraMovementController.avatarModel==null&&controller.customAvatarLoad==0,
                "old path result is rejected instead of cached under new path");
            yield return null;Check(pathLate==null,"old path result is destroyed");
            Options.Instance.avatarFileName=avatarPath;
            normal=controller.CustomAvatarLoad();Check(normal.MoveNext(),"cancel request begins");
            var oldComplete=complete;
            controller.ShutdownPluginRuntimeState(false);
            Check(controller.customAvatarLoad==0,"disable cancels normal model busy");
            var nextLoad=controller.CustomAvatarLoad();Check(nextLoad.MoveNext(),"new normal request can begin before old completion");
            var nextComplete=complete;var late=Model();oldComplete(true,late);
            Check(!normal.MoveNext()&&controller.customAvatarLoad==1&&CameraMovementController.avatarModel==null,
                "old completion and finally retain newer request busy");
            yield return null;Check(late==null,"canceled normal model is destroyed");
            var newest=Model();nextComplete(true,newest);
            Check(!nextLoad.MoveNext()&&CameraMovementController.avatarModel==newest&&controller.customAvatarLoad==2,
                "new normal result survives old completion");

            controller.currentSaberFile="";CameraMovementController.movementPlayerOptions.saberEnabled=true;
            saber=controller.CustomrSaberload();Check(saber.MoveNext(),"saber cancel request begins");
            oldComplete=complete;
            controller.ShutdownPluginRuntimeState(false);
            Check(controller.customSaberLoad==0,"disable cancels saber busy");
            var nextSaber=controller.CustomrSaberload();Check(nextSaber.MoveNext(),"saber can retry while old request waits");
            nextComplete=complete;var lateSaber=Model();oldComplete(true,lateSaber);
            Check(!saber.MoveNext()&&controller.customSaberLoad==1&&CameraMovementController.saberModel==null,"old saber callback preserves new busy");
            yield return null;Check(lateSaber==null,"canceled saber model is destroyed");
            var newestSaber=Model();nextComplete(true,newestSaber);
            Check(!nextSaber.MoveNext()&&CameraMovementController.saberModel==newestSaber,"new saber result applies");

            controller.currentAvatarFile="";normal=controller.CustomAvatarLoad();Check(normal.MoveNext(),"final shutdown request begins");
            oldComplete=complete;controller.ShutdownPluginRuntimeState(true);
            var afterDispose=Model();oldComplete(true,afterDispose);
            Check(!normal.MoveNext()&&CameraMovementController.avatarModel==null,"disposed controller rejects model result");
            yield return null;Check(afterDispose==null,"disposed controller result is destroyed");
            Check(newestSaber == null && newest == null && saberModel == null, "final shutdown destroys all accepted models");
            Check(CameraMovementController.saberModel == null && CameraMovementController.saberDefaultTransform == null,
                "final shutdown clears owned model cache");
            controller.ShutdownPluginRuntimeState(true);
            Check(!controller.CustomAvatarLoad().MoveNext()&&!controller.CustomrSaberload().MoveNext(),"disposed controller cannot start more loads");
            Console.WriteLine("PASS asset model checks="+checks);
        }
        finally
        {
            harmony.UnpatchSelf();foreach(var p in fields)p.Key.SetValue(null,p.Value);foreach(var p in properties)p.Key.SetValue(null,p.Value);
            Object.DestroyImmediate(owner);foreach(var model in models)if(model!=null)Object.DestroyImmediate(model);
            foreach(var path in new[]{avatarPath,saberPath,nextPath})if(File.Exists(path))File.Delete(path);
            complete=null;
        }
    }
}

