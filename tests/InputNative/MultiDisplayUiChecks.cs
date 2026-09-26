using System;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using UnityEngine;
using Object=UnityEngine.Object;
using CameraPlugin=ChroMapper_CameraMovement.Plugin;

internal static class MultiDisplayUiChecks
{
    internal static void Run(Action<bool,string> check,CanvasGroup canvas)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        var field=typeof(Options).GetField("instance",flags);var options=field.GetValue(null);
        var displays=MultiDisplayController.Displays;int active=MultiDisplayController.activeWindow;
        var movement=CameraPlugin.movement;var owner=new GameObject("Owned Multi Display UI");owner.SetActive(false);
        var keyField=typeof(UI).GetField("<keyDisable>k__BackingField",flags);var key=keyField.GetValue(null);
        MultiDisplayUI menu=null;
        void Assert(bool ok,string why)=>check(ok,"Multi display UI: "+why);
        void Build(int count,int created,bool sub,bool layout)
        {
            if(menu?._cameraMovementMultiDisplay!=null)Object.DestroyImmediate(menu._cameraMovementMultiDisplay);
            field.SetValue(null,new Options {mappingDisable=false,cameraMovementEnable=true,subWindow=sub,layoutWindow=layout});
            MultiDisplayController.Displays=new MultiDisplayChecks.FakeDisplays {Count=count};MultiDisplayController.activeWindow=created;
            menu=new MultiDisplayUI();menu.AddMenu(canvas);
        }
        try
        {
            CameraPlugin.movement=owner.AddComponent<CameraMovementController>();
            Build(1,1,false,false);Assert(menu._message.text=="Not multi-display!"&&menu._subWindow==null,"one monitor message without window controls");
            Build(2,1,true,true);Assert(menu._subWindow.isOn&&!menu._layoutWindow.isOn&&Options.Instance.subWindow&&!Options.Instance.layoutWindow,"two monitors normalize both selection");
            menu._layoutWindow.isOn=true;Assert(!menu._subWindow.isOn&&!Options.Instance.subWindow&&Options.Instance.layoutWindow&&menu._message.text==MultiDisplayUI.noteEnoughDisplayMessage,"layout toggle replaces sub when capacity is two");
            menu._subWindow.isOn=true;Assert(!menu._layoutWindow.isOn&&!Options.Instance.layoutWindow&&Options.Instance.subWindow,"sub toggle replaces layout");
            MultiDisplayController.activeWindow=2;menu._subWindow.isOn=false;
            Assert(menu._layoutWindow.isOn&&Options.Instance.layoutWindow&&!Options.Instance.subWindow&&menu._message.text==MultiDisplayUI.deleteDisplayMessage,"created display remains assigned when sub is unchecked");
            menu._layoutWindow.isOn=false;Assert(menu._subWindow.isOn&&Options.Instance.subWindow&&!Options.Instance.layoutWindow,"created display remains assigned when layout is unchecked");
            Build(3,1,true,false);menu._layoutWindow.isOn=true;
            Assert(Options.Instance.subWindow&&Options.Instance.layoutWindow&&menu._message.text=="","three monitors allow both");
            MultiDisplayController.activeWindow=3;menu._subWindow.isOn=false;menu._layoutWindow.isOn=false;
            Assert(menu._subWindow.isOn&&menu._layoutWindow.isOn&&Options.Instance.subWindow&&Options.Instance.layoutWindow,"two created displays cannot be deleted by toggles");
            menu._cameraMovementMultiDisplay.SetActive(true);
            menu._cameraMovementMultiDisplay.GetComponentsInChildren<UIButton>(true).Single(b=>b.name=="Close").Button.onClick.Invoke();
            Assert(!menu._cameraMovementMultiDisplay.activeSelf&&menu._message.text=="","close hides and clears status");
        }
        finally
        {
            if(menu?._cameraMovementMultiDisplay!=null)Object.DestroyImmediate(menu._cameraMovementMultiDisplay);
            field.SetValue(null,options);MultiDisplayController.Displays=displays;MultiDisplayController.activeWindow=active;
            CameraPlugin.movement=movement;keyField.SetValue(null,key);Object.DestroyImmediate(owner);
        }
    }
}
