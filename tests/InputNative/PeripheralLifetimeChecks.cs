using System;
using System.Collections;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.HarmonyPatches;
using ChroMapper_CameraMovement.UserInterface;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;
using CameraPlugin = ChroMapper_CameraMovement.Plugin;

internal static class PeripheralLifetimeChecks
{
    public static IEnumerator Run(string[] args)
    {
        int count=0;void Check(bool ok,string why){count++;if(!ok)throw new Exception("Peripheral lifetime: "+why);}
        var previous=CameraPlugin.movement;
        var field=typeof(Options).GetField("instance",BindingFlags.Static|BindingFlags.NonPublic);var options=field.GetValue(null);
        var root=new GameObject("Owned drag root",typeof(RectTransform));root.SetActive(false);
        var canvasRoot=new GameObject("Owned drag canvas");canvasRoot.SetActive(false);
        CameraMovementController controller=null;
        try
        {
            field.SetValue(null,new Options {cameraMovementEnable=false});
            var first=CoroutineStarter.Instance;
            Check(ReferenceEquals(first,CoroutineStarter.Instance),"coroutine runner reused");
            int ticks=0;IEnumerator Work(){while(true){ticks++;yield return null;}}
            first.StartCoroutine(Work());
            yield return null;Check(ticks>0,"native coroutine runs");
            CoroutineStarter.Shutdown();int stopped=ticks;
            var next=CoroutineStarter.Instance;
            yield return null;yield return null;
            Check(ticks==stopped&&first==null&&next!=null&&ReferenceEquals(next,CoroutineStarter.Instance),"old runner shutdown cannot clear replacement");
            Object.DestroyImmediate(next.gameObject);
            var recreated=CoroutineStarter.Instance;
            Check(recreated!=null,"destroyed native runner can be recreated");
            CoroutineStarter.Shutdown();CoroutineStarter.Shutdown();
            yield return null;Check(recreated==null,"repeated runner shutdown releases owned object");
            var drag=root.AddComponent<DragWindowController>();var canvas=canvasRoot.AddComponent<Canvas>();canvas.scaleFactor=2;drag.canvas=canvas;
            var data=new PointerEventData(null){delta=new Vector2(10,20)};
            int moved=0;drag.OnDragWindow+=()=>moved++;
            CameraPlugin.movement=null;drag.OnDrag(data);
            Check(moved==0&&((RectTransform)root.transform).anchoredPosition==Vector2.zero,"late drag without runtime is ignored");
            controller=root.AddComponent<CameraMovementController>();controller.BeginRuntime();CameraPlugin.movement=controller;
            drag.OnDrag(data);Check(moved==0,"drag key must be enabled");
            controller.dragWindowKeyEnable=true;drag.OnDrag(data);
            Check(moved==1&&((RectTransform)root.transform).anchoredPosition==new Vector2(5,10),"live drag keeps canvas scale and callback behavior");
            controller.ShutdownPluginRuntimeState(true);controller.dragWindowKeyEnable=true;drag.OnDrag(data);
            Check(moved==1&&canvasRoot!=null,"disposed runtime cannot move surviving UI or destroy host canvas");
            if(Cursor.lockState!=CursorLockMode.Locked)
            {
                CameraController_SetLockStatePatch.OriginalSetLockStateDisable=true;
                UI.SetLockState(false);
                Check(!CameraController_SetLockStatePatch.OriginalSetLockStateDisable,"already unlocked cursor still releases host patch");
            }
            else throw new Exception("Expected unlocked cursor in isolated validation");
            Console.WriteLine("PASS peripheral lifetime checks="+count);
        }
        finally
        {
            CoroutineStarter.Shutdown();controller?.ShutdownPluginRuntimeState(true);
            CameraPlugin.movement=previous;Object.DestroyImmediate(root);Object.DestroyImmediate(canvasRoot);field.SetValue(null,options);
        }
    }
}

