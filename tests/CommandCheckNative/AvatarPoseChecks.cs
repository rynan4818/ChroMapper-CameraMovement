using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using UnityEngine;
using Object=UnityEngine.Object;

internal static class AvatarPoseChecks
{
    private const BindingFlags Flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    internal static void Run(Action<bool,string> check)
    {
        var fields=new Dictionary<FieldInfo,object>();
        var properties=new Dictionary<PropertyInfo,object>();
        void SetField(Type type,string name,object value) {var f=type.GetField(name,Flags);fields.Add(f,f.GetValue(null));f.SetValue(null,value);}
        void SetVrm(string name,object value) {var p=typeof(VRMAvatarController).GetProperty(name,Flags);properties.Add(p,p.GetValue(null));p.SetValue(null,value);}
        void Assert(bool value,string message)=>check(value,"Avatar pose: "+message);
        void Drain(IEnumerator routine) {try {Assert(!routine.MoveNext(),"reuse requires no async load");}finally{(routine as IDisposable)?.Dispose();}}
        var owner=new GameObject("Owned Avatar controller");owner.SetActive(false);
        var vrmRoot=new GameObject("Owned VRM pose");
        var normalRoot=new GameObject("Owned Avatar pose");
        AnimationClip clip=null;
        try
        {
            SetField(typeof(Options),"instance",new Options {cameraMovementEnable=true,customAvatar=true,avatar=true,avatarFileName="reuse.txt",
                originXoffset=1,originYoffset=2,originZoffset=3,avatarYoffset=4,avatarCameraScale=2,avatarScale=3,originMatchOffsetY=10,originMatchOffsetZ=20});
            var vrmProperty=typeof(VRMAvatarController).GetProperty("avatar",Flags);
            var instance=vrmRoot.AddComponent(vrmProperty.PropertyType);
            Assert((GameObject)vrmProperty.PropertyType.GetProperty("Root").GetValue(instance)==vrmRoot,"actual RuntimeGltfInstance root");
            SetVrm("avatar",instance);SetVrm("lookAt",null);SetVrm("m_blink",null);SetVrm("animation",null);SetVrm("defaultTransform",null);
            var body=new GameObject("Body");body.transform.SetParent(vrmRoot.transform,false);body.transform.localPosition=new Vector3(1,2,3);
            var hidden=new GameObject("Hidden");hidden.transform.SetParent(vrmRoot.transform,false);hidden.SetActive(false);
            VRMAvatarController.AvatarTransformSet();
            Assert(vrmRoot.transform.position==new Vector3(2,22,26),"VRM adds matching offsets after scale");
            Assert(vrmRoot.transform.localScale==Vector3.one*6,"VRM avatar and camera scale multiply");
            Assert(vrmRoot.transform.rotation==Quaternion.identity,"VRM zero rotation");
            var saved=VRMAvatarController.defaultTransform;
            Assert(saved.Count==3 && saved[0].Item1==vrmRoot.transform && saved[1].Item1==vrmRoot.transform && saved[2].Item1==body.transform,
                "snapshot preserves duplicate root, active descendant order and excluded inactive child");
            Vector3 expectedBody=body.transform.position;
            vrmRoot.transform.position=Vector3.zero;body.transform.position=Vector3.one;
            VRMAvatarController.SetDefaultTransform();
            Assert(vrmRoot.transform.position==new Vector3(2,22,26) && body.transform.position==expectedBody,"restore world poses in original order");
            VRMAvatarController.AvatarDisable();Assert(!vrmRoot.activeSelf,"VRM disable");
            VRMAvatarController.AvatarEnable();Assert(vrmRoot.activeSelf,"VRM enable");
            var controller=owner.AddComponent<CameraMovementController>();
            var normalChild=new GameObject("Normal body");normalChild.transform.SetParent(normalRoot.transform,false);
            var defaults=new List<(Transform,Vector3,Quaternion,Vector3)> {
                (normalRoot.transform,new Vector3(7,8,9),Quaternion.Euler(10,20,30),Vector3.one),
                (normalChild.transform,new Vector3(8,10,12),Quaternion.identity,Vector3.one)};
            SetField(typeof(CameraMovementController),"avatarModel",normalRoot);
            SetVrm("blendShapeController",null);
            var d=typeof(CameraMovementController).GetProperty("avatarDefaultTransform",Flags);
            var old=d.GetValue(null);properties.Add(d,old);d.SetValue(null,defaults);
            controller.currentAvatarFile="reuse.txt";
            Drain(controller.CustomAvatarLoad());
            Assert(controller.customAvatarLoad==2 && normalRoot.activeSelf,"normal Avatar reuse ready and enabled");
            Assert(normalRoot.transform.localPosition==new Vector3(2,10,20),"normal Avatar retains existing Y/Z assignment behavior");
            Assert(normalRoot.transform.localScale==Vector3.one*6,"normal Avatar scale");
            Assert(Quaternion.Angle(normalRoot.transform.rotation,Quaternion.Euler(10,20,30))<.01f,"normal Avatar retains saved root rotation");
            Options.Instance.avatar=false;Drain(controller.CustomAvatarLoad());Assert(!normalRoot.activeSelf,"normal Avatar option disables model");
            var optionRoot=new GameObject("Owned VRM options");optionRoot.transform.SetParent(owner.transform,false);
            vrmProperty.SetValue(null,optionRoot.AddComponent(vrmProperty.PropertyType));
            var lookProperty=typeof(VRMAvatarController).GetProperty("lookAt",Flags);
            var blinkProperty=typeof(VRMAvatarController).GetProperty("m_blink",Flags);
            var look=(Behaviour)optionRoot.AddComponent(lookProperty.PropertyType);
            var blink=(Behaviour)optionRoot.AddComponent(blinkProperty.PropertyType);
            lookProperty.SetValue(null,look);blinkProperty.SetValue(null,blink);
            var animation=optionRoot.AddComponent<Animation>();
            clip=new AnimationClip {name="Owned clip",legacy=true};animation.AddClip(clip,clip.name);animation.clip=clip;
            typeof(VRMAvatarController).GetProperty("animation",Flags).SetValue(null,animation);
            var spring=(Behaviour)optionRoot.AddComponent(Assembly.Load("VRM").GetType("VRM.VRMSpringBone",true));
            foreach(bool enabled in new[]{true,false})
            {
                Options.Instance.avatarLookAt=enabled;Options.Instance.avatarBlinker=enabled;
                Options.Instance.avatarAnimation=enabled;Options.Instance.vrmSpringBone=enabled;
                VRMAvatarController.AvatarTransformSet();VRMAvatarController.SpringBoneEnable();
                Assert(look.enabled==enabled,"look option "+enabled);
                Assert(blink.enabled==enabled,"blink option "+enabled);
                Assert(animation.enabled==enabled,"animation option "+enabled);
                Assert(spring.enabled==enabled,"spring option "+enabled);
            }
            typeof(VRMAvatarController).GetProperty("avatar",Flags).SetValue(null,null);
            VRMAvatarController.AvatarTransformSet();VRMAvatarController.AvatarEnable();VRMAvatarController.AvatarDisable();
            Assert(true,"VRM missing model display methods are no-ops");
        }
        finally
        {
            foreach(var pair in fields) pair.Key.SetValue(null,pair.Value);
            foreach(var pair in properties) pair.Key.SetValue(null,pair.Value);
            Object.DestroyImmediate(owner);Object.DestroyImmediate(vrmRoot);Object.DestroyImmediate(normalRoot);
            if(clip!=null)Object.DestroyImmediate(clip);
        }
    }
}
