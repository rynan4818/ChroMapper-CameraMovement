using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using HarmonyLib;
using UnityEngine;
using CameraPlugin=ChroMapper_CameraMovement.Plugin;
using Object=UnityEngine.Object;

internal static class MultiDisplayChecks
{
    private const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    internal sealed class FakeDisplays : MultiDisplayController.IDisplayApi
    {
        public int Count {get;set;}=3;
        public bool[] Active=new bool[3];
        public List<int> Activated=new List<int>();
        public bool Throw;
        public bool IsActive(int index)=>Active[index];
        public void Activate(int index){if(Throw)throw new InvalidOperationException("owned activation failure");Active[index]=true;Activated.Add(index);}
    }
    private static int reloads,saves;
    private static bool Reload(){reloads++;return false;}
    private static bool Save(){saves++;return false;}
    public static IEnumerator Run(string[] args)
    {
        int count=0;void Check(bool ok,string why){count++;if(!ok)throw new Exception("Multi display: "+why);}
        var saved=new Dictionary<FieldInfo,object>();
        void Set(Type t,string name,object value){var f=t.GetField(name,Flags);saved.Add(f,f.GetValue(null));f.SetValue(null,value);}
        var savedDisplays=MultiDisplayController.Displays;
        var api=WindowController.Api;var sizes=WindowController.windowSizes;var fake=new WindowChecks.FakeApi();
        var root=new GameObject("Owned multi display fixture");root.SetActive(false);
        var harmony=new Harmony("CameraMovement.Tests.MultiDisplay");reloads=0;saves=0;
        try
        {
            Set(typeof(Options),"instance",new Options());
            var movement=root.AddComponent<CameraMovementController>();Set(typeof(CameraPlugin),"movement",movement);
            var multi=root.AddComponent<MultiDisplayController>();
            var orbit=root.AddComponent<OrbitCameraController>();var plus=root.AddComponent<PlusCameraController>();var normal=root.AddComponent<DefaultCameraController>();
            Set(typeof(CameraMovementController),"orbitCamera",orbit);Set(typeof(CameraMovementController),"plusCamera",plus);Set(typeof(CameraMovementController),"defaultCamera",normal);
            Camera Cam(string name){var go=new GameObject(name);go.transform.SetParent(root.transform,false);var cam=go.AddComponent<Camera>();cam.enabled=false;return cam;}
            var sub=Cam("Owned sub" );var layout=Cam("Owned layout");
            Set(typeof(CameraMovementController),"subCamera",sub);Set(typeof(CameraMovementController),"layoutCamera",layout);
            Set(typeof(MultiDisplayController),"activeWindow",1);Set(typeof(MultiDisplayController),"subActive",false);
            Set(typeof(MultiDisplayController),"activeWindowNumber",-1);Set(typeof(MultiDisplayController),"createDisplayActive",false);
            Set(typeof(MultiDisplayController),"windowInfos",new (bool,IntPtr,int,int,string)[3]);
            WindowController.Api=fake;WindowController.windowSizes=new Dictionary<IntPtr,(int,int)>();
            harmony.Patch(typeof(CameraMovementController).GetMethod("Reload",Flags),new HarmonyMethod(typeof(MultiDisplayChecks).GetMethod(nameof(Reload),Flags)));
            harmony.Patch(typeof(Options).GetMethod("SettingSave",Flags),new HarmonyMethod(typeof(MultiDisplayChecks).GetMethod(nameof(Save),Flags)));
            multi.SetTargetDisplay();Check(reloads==0,"one display does not reload");
            Check(!multi.SaveWindowLayout()&&!multi.ResetWindowLayout(),"one display layout operations decline");
            multi.Update();Check(MultiDisplayController.activeWindowNumber==0,"single window focus");
            void Targets(Camera first,Camera second,string label)
            {Check(orbit.targetCamera[1]==first&&orbit.targetCamera[2]==second&&plus.targetCamera[1]==first&&plus.targetCamera[2]==second&&normal.targetCamera[1]==first&&normal.targetCamera[2]==second,label);}
            MultiDisplayController.activeWindow=2;Options.Instance.subWindow=true;Options.Instance.layoutWindow=false;
            multi.SetTargetDisplay();Targets(sub,null,"sub targets for all modes");
            Check(sub.gameObject.activeSelf&&!layout.gameObject.activeSelf&&sub.targetDisplay==1&&sub.rect==new Rect(0,0,1,1)&&MultiDisplayController.subActive&&reloads==1,"sub placement");
            Options.Instance.subWindow=false;Options.Instance.layoutWindow=true;multi.SetTargetDisplay();Targets(layout,null,"layout targets for all modes");
            Check(layout.gameObject.activeSelf&&layout.targetDisplay==1&&sub.targetDisplay==0&&!MultiDisplayController.subActive&&reloads==2,"layout placement");
            MultiDisplayController.activeWindow=3;Options.Instance.subWindow=true;multi.SetTargetDisplay();Targets(sub,layout,"both targets for all modes");
            Check(sub.targetDisplay==1&&layout.targetDisplay==2&&sub.gameObject.activeSelf&&layout.gameObject.activeSelf&&reloads==3,"both placement");
            for(int i=0;i<3;i++)MultiDisplayController.windowInfos[i]=(true,new IntPtr(41+i),1200,800,"fixture"+i);
            Check(multi.SaveWindowLayout()&&saves==1&&Options.Instance.mainDisplayPosX==-100&&Options.Instance.mainDisplayWidth==1200&&Options.Instance.subDisplay1Height==800&&Options.Instance.subDisplay2PosY==80,"saved native geometry");
            fake.Read=false;Check(!multi.SaveWindowLayout()&&saves==1&&Options.Instance.mainDisplayWidth==1200,"failed geometry read preserves saved layout");
            Check(!multi.ResetWindowLayout()&&Options.Instance.mainDisplayWidth==1200,"failed reset read preserves saved layout");fake.Read=true;
            fake.Move=false;Check(!multi.ResetWindowLayout()&&Options.Instance.mainDisplayWidth==1200,"failed reset write preserves saved layout");fake.Move=true;
            int positions=fake.Positions;Check(multi.ResetWindowLayout()&&fake.Positions==positions+3,"reset repositions three windows");
            Check(Options.Instance.mainDisplayWidth==0&&Options.Instance.subDisplay1Width==0&&Options.Instance.subDisplay2Width==0&&fake.Width==600&&fake.Height==400&&saves==1,"reset dimensions and explicit-save contract");
            fake.Window=new IntPtr(42);multi.Update();Check(MultiDisplayController.activeWindowNumber==1,"secondary focus");
            fake.Window=new IntPtr(100);multi.Update();Check(MultiDisplayController.activeWindowNumber==-1,"foreign foreground ignored");
            MultiDisplayController.createDisplayActive=true;MultiDisplayController.activeWindowNumber=2;multi.Update();Check(MultiDisplayController.activeWindowNumber==2,"creation suspends focus refresh");
            Set(typeof(MultiDisplayController),"ownedDisplays",new HashSet<int>());
            Set(typeof(MultiDisplayController),"activeCreation",null);
            var devices=new FakeDisplays();MultiDisplayController.Displays=devices;
            MultiDisplayController.createDisplayActive=false;MultiDisplayController.activeWindow=1;devices.Count=1;
            multi.CreateDisplay();Check(!MultiDisplayController.createDisplayActive,"insufficient displays decline creation");
            devices.Count=3;MultiDisplayController.activeWindow=3;multi.CreateDisplay();Check(!MultiDisplayController.createDisplayActive,"maximum windows decline creation");
            MultiDisplayController.activeWindow=1;devices.Active[1]=true;multi.CreateDisplay();Check(!MultiDisplayController.createDisplayActive,"OBSERVE already active display blocks retry");
            devices.Active[1]=false;Options.Instance.subWindow=true;Options.Instance.layoutWindow=true;
            Options.Instance.mainDisplayWidth=1000;Options.Instance.mainDisplayHeight=800;
            Options.Instance.subDisplay1Width=500;Options.Instance.subDisplay1Height=400;Options.Instance.subDisplay2Width=600;Options.Instance.subDisplay2Height=400;
            IEnumerator Start()=> (IEnumerator)typeof(MultiDisplayController).GetMethod("DelayWindow",Flags).Invoke(multi,null);
            void Finish(IEnumerator r){int steps=0;while(r.MoveNext()){if(++steps>20)throw new Exception("creation did not terminate");}(r as IDisposable)?.Dispose();}
            positions=fake.Positions;Finish(Start());
            Check(MultiDisplayController.activeWindow==3&&!MultiDisplayController.createDisplayActive&&string.Join(",",devices.Activated)=="1,2","three-display creation order and completion");
            Check(fake.Positions==positions+5&&fake.Width==1000&&fake.Height==800,"saved layout follows scaled window creation");
            MultiDisplayController.activeWindow=2;MultiDisplayController.windowInfos[1].Item5=MultiDisplayController.subWindowName;
            Options.Instance.subWindow=false;Options.Instance.layoutWindow=true;Finish(Start());
            Check(MultiDisplayController.windowInfos[1].Item5==MultiDisplayController.layoutWindowName&&fake.Title==MultiDisplayController.layoutWindowName&&devices.Activated.Count==2,"reuse renames existing display");
            MultiDisplayController.activeWindow=1;devices.Active[1]=false;devices.Throw=true;bool failed=false;
            try{Finish(Start());}catch(InvalidOperationException){failed=true;}
            Check(failed&&!MultiDisplayController.createDisplayActive,"creation failure releases busy");
            MultiDisplayController.createDisplayActive=false;devices.Throw=false;
            var canceled=Start();Check(canceled.MoveNext(),"creation yields after activation");(canceled as IDisposable)?.Dispose();
            Check(!MultiDisplayController.createDisplayActive,"canceled creation releases busy");
            MultiDisplayController.createDisplayActive=false;MultiDisplayController.activeWindow=1;devices.Count=2;
            Options.Instance.subWindow=true;Options.Instance.layoutWindow=true;Finish(Start());
                        Check(MultiDisplayController.activeWindow==2&&sub.targetDisplay==1&&!layout.gameObject.activeSelf&&normal.targetCamera[2]==null,"capacity prefers sub and never targets nonexistent display");
            int activations=devices.Activated.Count;MultiDisplayController.activeWindow=1;Finish(Start());
            Check(devices.Activated.Count==activations&&!MultiDisplayController.createDisplayActive,"owned active display can be reused after cancellation");
            MultiDisplayController.activeWindow=1;fake.Read=false;Finish(Start());
            Check(MultiDisplayController.activeWindow==1&&!MultiDisplayController.createDisplayActive&&!MultiDisplayController.windowInfos[1].Item1,"missing native window does not mark creation complete");
            fake.Read=true;Finish(Start());Check(MultiDisplayController.activeWindow==2,"native window failure can retry");
            MultiDisplayController.activeWindow=2;MultiDisplayController.windowInfos[1].Item5=MultiDisplayController.subWindowName;
            Options.Instance.subWindow=false;Options.Instance.layoutWindow=true;fake.Read=false;Finish(Start());
            Check(MultiDisplayController.windowInfos[1].Item5==MultiDisplayController.subWindowName&&!MultiDisplayController.createDisplayActive,"failed rename preserves window identity");
            Console.WriteLine("PASS multi display checks="+count);yield break;
        }
        finally
        {
            harmony.UnpatchSelf();foreach(var pair in saved)pair.Key.SetValue(null,pair.Value);
            MultiDisplayController.Displays=savedDisplays;WindowController.Api=api;WindowController.windowSizes=sizes;Object.DestroyImmediate(root);
        }
    }
}
