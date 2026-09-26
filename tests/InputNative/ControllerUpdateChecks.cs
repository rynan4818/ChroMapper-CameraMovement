using System;
using System.Collections.Generic;
using System.Reflection;
using ChroMapper_CameraMovement.CameraPlus;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.UserInterface;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class ControllerUpdateChecks
{
    private const BindingFlags Flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private static readonly List<string> trace=new List<string>();
    private static CameraMovementController controller;
    private static float time;
    private static bool Spy(MethodBase __originalMethod)
    {
        string name=__originalMethod.Name;
        if (name=="MovementPositionReset") name=__originalMethod.DeclaringType==typeof(CameraMovement)?"camera reset":"recorder reset";
        if (name=="CameraUpdate") name="camera@"+controller.beforeSeconds;
        trace.Add(name);
        return false;
    }
    private static bool Clock(ref float __result) {__result=time;return false;}
    internal static void Run(Action<bool,string> check)
    {
        var harmony=new Harmony("CameraMovement.Tests.ControllerUpdate");
        var saved=new Dictionary<FieldInfo,object>();
        void Set(Type type,string name,object value) {var f=type.GetField(name,Flags);saved.Add(f,f.GetValue(null));f.SetValue(null,value);}
        void Patch(Type type,string name,params Type[] parameters)
        {
            var method=parameters.Length==0?type.GetMethod(name,Flags):type.GetMethod(name,Flags,null,parameters,null);
            if(method==null) throw new Exception("Missing update spy: "+type.Name+"."+name);
            harmony.Patch(method,new HarmonyMethod(typeof(ControllerUpdateChecks).GetMethod(nameof(Spy),Flags)));
        }
        var avatar=typeof(VRMAvatarController).GetProperty("avatar",Flags);
        object oldAvatar=avatar.GetValue(null);
        var root=new GameObject("Owned Update fixture");root.SetActive(false);
        try
        {
            Set(typeof(Options),"instance",new Options {cameraMovementEnable=true,movementPlayer=true,cameraDirectionScrollReversal=false});
            controller=root.AddComponent<CameraMovementController>();
            var main=new GameObject("Owned main");main.transform.SetParent(root.transform,false);main.AddComponent<Camera>().enabled=false;
            var audio=root.AddComponent<AudioTimeSyncController>();
            Set(typeof(CameraMovementController),"cm_MapEditorCamera",main);
            Set(typeof(CameraMovementController),"atsc",audio);
            Set(typeof(CameraMovementController),"movementPlayerController",new MovementPlayerController());
            Set(typeof(UI),"_inputSettingsMenu",null);Set(typeof(UI),"_bookmarkMenuUI",null);Set(typeof(UI),"_settingMenuUI",null);
            Set(typeof(UI),"_mainMenuUI",new MainMenuUI());
            Set(typeof(UI),"_cameraControlMenuUI",new CameraControlMenuUI());
            controller._cameraMovement=new CameraMovement();controller._bookmarkController=new BookmarkController();
            controller.beforePositon=main.transform.position;controller.beforeRotation=main.transform.rotation;
            controller.beforeFOV=Settings.Instance.CameraFOV;
            avatar.SetValue(null,null);
            Patch(typeof(ScriptMapperController),"Tick");Patch(typeof(UI),"QueuedActionMaps");
            Patch(typeof(CameraMovement),"MovementPositionReset");
            Patch(typeof(MovementPlayerController),"MovementPositionReset");
            Patch(typeof(BookmarkController),"BookMarkUpdate");
            Patch(typeof(CameraMovement),"CameraUpdate",typeof(float),typeof(GameObject),typeof(Camera),typeof(Vector3));
            Patch(typeof(MovementPlayerController),"MovementUpdate");
            Patch(typeof(CameraControlMenuUI),"CameraPosRotUpdate");
            Patch(typeof(MainMenuUI),"UpdateCounter");Patch(typeof(CameraMovementController),"OscSend");
            harmony.Patch(typeof(AudioTimeSyncController).GetProperty("CurrentSeconds").GetGetMethod(),
                new HarmonyMethod(typeof(ControllerUpdateChecks).GetMethod(nameof(Clock),Flags)));
            var update=typeof(CameraMovementController).GetMethod("Update",Flags);
            void Case(string label,float before,float now,bool reload,bool enabled,bool loading,bool recorder,string expected)
            {
                controller.beforeSeconds=before;time=now;controller._reload=reload;controller.movementPlayerLoadActive=loading;
                Options.Instance.cameraMovementEnable=enabled;Options.Instance.movementPlayer=recorder;
                trace.Clear();update.Invoke(controller,null);
                check(string.Join(",",trace)==expected,"Update order: "+label+" actual="+string.Join(",",trace));
                bool advances=enabled&&(reload||before!=now);
                check(controller.beforeSeconds==(advances?now:before),"Update clock: "+label);
                check(controller._reload==(advances?false:reload),"Update reload flag: "+label);
            }
            const string ticks="Tick,QueuedActionMaps";
            Case("disabled",1,2,true,false,false,true,ticks);
            Case("same time",2,2,false,true,false,true,ticks);
            Case("forward",1,2,false,true,false,true,ticks+",BookMarkUpdate,camera@2,MovementUpdate,UpdateCounter,OscSend");
            Case("rewind",3,2,false,true,false,true,ticks+",camera reset,recorder reset,BookMarkUpdate,camera@2,MovementUpdate,UpdateCounter,OscSend");
            Case("reload at same time",2,2,true,true,false,true,ticks+",BookMarkUpdate,camera@2,MovementUpdate,UpdateCounter,OscSend");
            Case("loading recorder",1,2,false,true,true,true,ticks+",BookMarkUpdate,camera@2,UpdateCounter,OscSend");
            Case("recorder off",1,2,false,true,false,false,ticks+",BookMarkUpdate,camera@2,UpdateCounter,OscSend");
            main.transform.position=Vector3.right;
            Case("camera only",2,2,false,true,false,false,ticks+",CameraPosRotUpdate,OscSend");
            main.transform.position=Vector3.up;
            Case("time and camera",1,2,false,true,false,false,ticks+",BookMarkUpdate,camera@2,UpdateCounter,OscSend,CameraPosRotUpdate,OscSend");
            Case("camera stable",2,2,false,true,false,false,ticks);
        }
        finally
        {
            harmony.UnpatchSelf();
            foreach(var item in saved) item.Key.SetValue(null,item.Value);
            avatar.SetValue(null,oldAvatar);
            Object.DestroyImmediate(root);controller=null;trace.Clear();
        }
    }
}
