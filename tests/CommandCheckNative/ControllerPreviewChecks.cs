using System;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class ControllerPreviewChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        var optionField=typeof(Options).GetField("instance",flags);
        var savedOptions=optionField.GetValue(null);
        var savedMain=CameraMovementController.cm_MapEditorCamera;
        var savedUi=CameraMovementController.cm_UIMode;
        float savedFov=Settings.Instance.CameraFOV;
        var root=new GameObject("Owned preview controller"); root.SetActive(false);
        void Assert(bool ok,string message)=>check(ok,"Controller preview: "+message);
        try
        {
            optionField.SetValue(null,new Options());
            var controller=root.AddComponent<CameraMovementController>();
            var cameraObject=new GameObject("Owned preview main"); cameraObject.SetActive(false);
            cameraObject.transform.SetParent(root.transform,false); cameraObject.AddComponent<Camera>().enabled=false;
            CameraMovementController.cm_MapEditorCamera=cameraObject;
            CameraMovementController.cm_UIMode=null;
            var enter=typeof(CameraMovementController).GetMethod("EnterPreviewMode",flags);
            var exit=typeof(CameraMovementController).GetMethod("ExitPreviewMode",flags);
            foreach(int mask in new[]{0,21,42,63})
            {
                var expectedPosition=new Vector3(mask,2,3);
                var expectedRotation=Quaternion.Euler(10,mask,30);
                Options.Instance.movement=(mask&1)!=0; Options.Instance.uIhidden=(mask&2)!=0;
                Options.Instance.bookmarkLines=(mask&4)!=0; Options.Instance.subCamera=(mask&8)!=0;
                Options.Instance.bookmarkEdit=(mask&16)!=0; Options.Instance.cameraControl=(mask&32)!=0;
                cameraObject.transform.SetPositionAndRotation(expectedPosition,expectedRotation); Settings.Instance.CameraFOV=63;
                enter.Invoke(controller,new object[]{false});
                Assert(controller.previewMode && Options.Instance.movement && !Options.Instance.uIhidden &&
                    !Options.Instance.bookmarkLines && !Options.Instance.subCamera && !Options.Instance.bookmarkEdit &&
                    !Options.Instance.cameraControl && controller.previewEve.Item1==((mask&1)!=0) &&
                    controller.previewEve.Item6==((mask&32)!=0) && controller.previewEve.Item7==expectedPosition &&
                    Quaternion.Angle(controller.previewEve.Item8,expectedRotation)<.01f && controller.previewEve.Item9==63,
                    "enter captures public tuple and changes only preview options: "+mask);
                cameraObject.transform.SetPositionAndRotation(Vector3.one,Quaternion.identity); Settings.Instance.CameraFOV=90;
                exit.Invoke(controller,new object[]{false});
                Assert(!controller.previewMode && Options.Instance.movement==((mask&1)!=0) && Options.Instance.uIhidden==((mask&2)!=0) &&
                    Options.Instance.bookmarkLines==((mask&4)!=0) && Options.Instance.subCamera==((mask&8)!=0) &&
                    Options.Instance.bookmarkEdit==((mask&16)!=0) && Options.Instance.cameraControl==((mask&32)!=0) &&
                    cameraObject.transform.position==expectedPosition && Quaternion.Angle(cameraObject.transform.rotation,expectedRotation)<.01f &&
                    Settings.Instance.CameraFOV==63, "exit restores six flags, main pose and global FOV: "+mask);
                Settings.Instance.CameraFOV=72; exit.Invoke(controller,new object[]{false});
                Assert(Settings.Instance.CameraFOV==72, "second exit does not restore twice: "+mask);
            }
            controller.previewEve=(true,false,true,false,true,false,new Vector3(7,8,9),Quaternion.identity,55f);
            controller.previewMode=true; exit.Invoke(controller,new object[]{false});
            Assert(Options.Instance.movement && Options.Instance.bookmarkLines && Options.Instance.bookmarkEdit &&
                cameraObject.transform.position==new Vector3(7,8,9) && Settings.Instance.CameraFOV==55,
                "external public tuple assignment remains compatible");
            Assert(typeof(CameraMovementController).GetField("previewEve").FieldType==
                typeof(ValueTuple<bool,bool,bool,bool,bool,bool,Vector3,ValueTuple<Quaternion,float>>),
                "public tuple runtime type remains unchanged");
        }
        finally
        {
            CameraMovementController.cm_MapEditorCamera=savedMain; CameraMovementController.cm_UIMode=savedUi;
            optionField.SetValue(null,savedOptions); Settings.Instance.CameraFOV=savedFov;
            Object.DestroyImmediate(root);
        }
    }
}

