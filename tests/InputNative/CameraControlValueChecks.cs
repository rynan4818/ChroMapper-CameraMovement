using System;
using System.Globalization;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class CameraControlValueChecks
{
    internal static void Run(Action<bool, string> check, bool includeClipboard = true)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        var optionsField = typeof(Options).GetField("instance", flags);
        var savedOptions = optionsField.GetValue(null);
        var savedMain = CameraMovementController.cm_MapEditorCamera;
        var savedSub = CameraMovementController.subCamera;
        var savedLayout = CameraMovementController.layoutCamera;
        var savedCulture = CultureInfo.CurrentCulture;
        float savedFov = Settings.Instance.CameraFOV;
        var root = new GameObject("Owned camera value fixture"); root.SetActive(false);
        void Assert(bool ok, string text) => check(ok, "Camera control values: " + text);
        try
        {
            optionsField.SetValue(null, new Options { originXoffset=1, originYoffset=2, originZoffset=3,
                avatarCameraScale=2, originMatchOffsetY=3, originMatchOffsetZ=-5, cameraMovementEnable=false });
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var controller = root.AddComponent<CameraMovementController>();
            var menu = new CameraControlMenuUI { movementController = controller };
            var cameras = new Camera[3];
            for (int i=0;i<3;i++) {
                var obj = new GameObject("Owned values camera " + i); obj.SetActive(false); obj.transform.SetParent(root.transform, false);
                cameras[i] = obj.AddComponent<Camera>(); cameras[i].enabled = false;
            }
            CameraMovementController.cm_MapEditorCamera = cameras[0].gameObject;
            CameraMovementController.subCamera = cameras[1]; CameraMovementController.layoutCamera = cameras[2];
            foreach (int selection in new[] { 0,1,2,3 })
            {
                Options.Instance.cameraControlSub = selection == 1 || selection == 3;
                Options.Instance.cameraControlLay = selection == 2 || selection == 3;
                int target = selection == 3 ? 1 : selection;
                foreach (var camera in cameras) { camera.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); camera.fieldOfView = 53; }
                Settings.Instance.CameraFOV = 61;
                controller.CameraPositionAndRotationSet(new Vector3(4,5,6), new Vector3(10,20,30));
                controller.CameraFOVSet(67);
                Assert(Vector3.Distance(cameras[target].transform.position, new Vector3(10,17,13)) < .001f &&
                    Quaternion.Angle(cameras[target].transform.rotation, Quaternion.Euler(10,20,30)) < .01f &&
                    controller.CameraTransformGet() == cameras[target].transform &&
                    Vector3.Distance(controller.CameraPositionGet(), new Vector3(4,5,6)) < .001f && controller.CameraFOVGet() == 67,
                    "selected transform and pose round-trip " + selection);
                Assert(Settings.Instance.CameraFOV == (target == 0 ? 67 : 61) &&
                    cameras[0].fieldOfView == 53 && (target == 0 || cameras[target].fieldOfView == 67),
                    "global FOV belongs only to main selection " + selection);
                bool othersUnchanged = true;
                for (int i=0;i<3;i++) if (i != target)
                    othersUnchanged &= cameras[i].transform.position == Vector3.zero && cameras[i].fieldOfView == 53;
                Assert(othersUnchanged, "unselected cameras unchanged " + selection);
                menu.CameraPosRotSet(CameraControlMenuUI.CameraItem.PosX, 7);
                Assert(Vector3.Distance(controller.CameraPositionGet(), new Vector3(7,5,6)) < .001f &&
                    Quaternion.Angle(controller.CameraTransformGet().rotation, Quaternion.Euler(10,20,30)) < .01f &&
                    menu.cameraPosRotNoUpdate, "UI changes one axis and marks text refresh " + selection);
            }
            if (!includeClipboard) return;
            var paste = typeof(CameraControlMenuUI).GetMethod("ApplyPastedCameraValues", flags);
            var format = typeof(CameraControlMenuUI).GetMethod("FormatCameraValues", flags);
            if (paste == null || format == null) throw new MissingMethodException("Camera value boundary missing.");
            Options.Instance.cameraControlSub = true; Options.Instance.cameraControlLay = false;
            foreach (var text in new[] { "q_4_5_6_10_20_30_67", "4\t5\t6\tFALSE\t10\t20\t30\t67", "label\t4\t5\t6\tFALSE\t10\t20\t30\t67" })
            {
                paste.Invoke(menu, new object[] { text, new Vector3(7,8,9), new Vector3(1,2,3) });
                Assert(Vector3.Distance(cameras[1].transform.position, new Vector3(12,21,19)) < .001f &&
                    Quaternion.Angle(cameras[1].transform.rotation, Quaternion.Euler(10,20,30)) < .01f &&
                    cameras[1].fieldOfView == 67, "q/tab/label input preserves existing additional origin offset: " + text.Replace('\t','|'));
            }
            cameras[1].fieldOfView = 72;
            paste.Invoke(menu, new object[] { "q_bad_5_6_10_20_30_bad", new Vector3(7,8,9), new Vector3(1,2,3) });
            Assert(Vector3.Distance(cameras[1].transform.position, new Vector3(18,21,19)) < .001f &&
                cameras[1].fieldOfView == 72, "invalid position/FOV values retain the supplied/current fallback");
            foreach (var culture in new[] { "en-US", "fr-FR" })
            foreach (bool q in new[] { true, false })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var text = (string)format.Invoke(null, new object[] { new Vector3(1.25f,-2.5f,3.75f), new Vector3(10,20,30), 65.5f, q });
                string expected = q ? "q_1.25_-2.5_3.75_10_20_30_65.5" : "1.25\t-2.5\t3.75\tFALSE\t10\t20\t30\t65.5";
                if (culture == "fr-FR") expected = expected.Replace('.', ',');
                Assert(text == expected, "existing copy format/rounding/current culture: " + culture + " q=" + q);
            }
        }
        finally
        {
            CameraMovementController.cm_MapEditorCamera = savedMain;
            CameraMovementController.subCamera = savedSub; CameraMovementController.layoutCamera = savedLayout;
            optionsField.SetValue(null, savedOptions); CultureInfo.CurrentCulture = savedCulture; Settings.Instance.CameraFOV = savedFov;
            Object.DestroyImmediate(root);
        }
    }
}

