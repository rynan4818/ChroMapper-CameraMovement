using UnityEngine;
using System;
using System.Collections;
using System.Collections.Generic;
using ChroMapper_CameraMovement.Configuration;

namespace ChroMapper_CameraMovement.Component
{
    public class MultiDisplayController : MonoBehaviour
    {
        public const string subWindowName = "CameraMovement Sub Camera";
        public const string layoutWindowName = "CameraMovement Layout Camera";
        public const string defaultWindowName = "Unity Secondary Display";
        public static (bool, IntPtr, int, int, string)[] windowInfos = new (bool, IntPtr, int, int, string)[3];
        public static int activeWindow = 1;
        public static bool createDisplayActive = false;
        public static int activeWindowNumber = -1;
        public static bool subActive = false;

        internal interface IDisplayApi
        {
            int Count { get; }
            bool IsActive(int index);
            void Activate(int index);
        }

        internal static IDisplayApi Displays { get; set; } = new UnityDisplayApi();

        private sealed class UnityDisplayApi : IDisplayApi
        {
            public int Count => Display.displays.Length;
            public bool IsActive(int index) => Display.displays[index].active;
            public void Activate(int index) => Display.displays[index].Activate();
        }

        private static HashSet<int> ownedDisplays = new HashSet<int>();
        private static object activeCreation;
        private object creation;

        private static void ActivateOwnedDisplay(int index)
        {
            if (Displays.IsActive(index))
            {
                if (!ownedDisplays.Contains(index))
                    throw new InvalidOperationException("Display is already in use.");
                return;
            }
            Displays.Activate(index);
            ownedDisplays.Add(index);
        }

        private void OnDestroy()
        {
            StopAllCoroutines();
            if (creation != null && ReferenceEquals(activeCreation, creation))
            {
                activeCreation = null;
                createDisplayActive = false;
            }
            creation = null;
        }

        public void CreateDisplay()
        {
            if (Displays.Count <= 1)
                return;
            if (activeWindow == 3)
                return;
            if (createDisplayActive)
                return;
            if (activeWindow == 1 && Displays.IsActive(1) && !ownedDisplays.Contains(1))
                return;
            if (Options.Instance.subWindow || Options.Instance.layoutWindow)
                StartCoroutine("DelayWindow");
        }
        private IEnumerator DelayWindow()
        {
            if (createDisplayActive)
                yield break;
            var token = new object();
            creation = activeCreation = token;
            createDisplayActive = true;
            try
            {
                var mainPosSize = WindowController.getWindowPosSize(Application.productName);
                var beforeActiveWindow = activeWindow;
                var windowName = subWindowName;
                if (!Options.Instance.subWindow && Options.Instance.layoutWindow)
                    windowName = layoutWindowName;
                if (activeWindow == 2 && windowInfos[1].Item5 != windowName)
                {
                    if (!WindowController.windowReplace(windowInfos[1].Item5, windowName, 0, 0, 0, 0, null, null).Item1)
                        yield break;
                    windowInfos[1].Item5 = windowName;
                    yield return new WaitForSeconds(Options.Instance.multiDislayCreateDelay); //Window操作ディレイ用
                }
                if (activeWindow == 1)
                {
                    ActivateOwnedDisplay(1);
                    yield return new WaitForSeconds(Options.Instance.multiDislayCreateDelay);
                    windowInfos[1] = windowInfos[1].Item2 != IntPtr.Zero
                        ? WindowController.windowReplace(windowInfos[1].Item2, windowName, mainPosSize.Item1 + 100, mainPosSize.Item2 + 100, 0.5, false)
                        : WindowController.windowReplace(defaultWindowName, windowName, mainPosSize.Item1 + 100, mainPosSize.Item2 + 100, 0.5, false);
                    if (!windowInfos[1].Item1)
                        yield break;
                    if (Options.Instance.subDisplay1Width != 0)
                    {
                        yield return new WaitForSeconds(Options.Instance.multiDislayCreateDelay);
                        WindowController.windowReplace(windowInfos[1].Item2, null, Options.Instance.subDisplay1PosX, Options.Instance.subDisplay1PosY, Options.Instance.subDisplay1Width, Options.Instance.subDisplay1Height, false);
                    }
                    yield return new WaitForSeconds(Options.Instance.multiDislayCreateDelay);
                    activeWindow = 2;
                }
                if (Displays.Count > 2 && activeWindow == 2 && Options.Instance.subWindow && Options.Instance.layoutWindow)
                {
                    ActivateOwnedDisplay(2);
                    yield return new WaitForSeconds(Options.Instance.multiDislayCreateDelay);
                    windowInfos[2] = windowInfos[2].Item2 != IntPtr.Zero
                        ? WindowController.windowReplace(windowInfos[2].Item2, layoutWindowName, mainPosSize.Item1 + 100, mainPosSize.Item2 + 200, 0.5, false)
                        : WindowController.windowReplace(defaultWindowName, layoutWindowName, mainPosSize.Item1 + 100, mainPosSize.Item2 + 200, 0.5, false);
                    if (!windowInfos[2].Item1)
                        yield break;
                    if (Options.Instance.subDisplay2Width != 0)
                    {
                        yield return new WaitForSeconds(Options.Instance.multiDislayCreateDelay);
                        WindowController.windowReplace(windowInfos[2].Item2, null, Options.Instance.subDisplay2PosX, Options.Instance.subDisplay2PosY, Options.Instance.subDisplay2Width, Options.Instance.subDisplay2Height, false);
                    }
                    yield return new WaitForSeconds(Options.Instance.multiDislayCreateDelay);
                    activeWindow = 3;
                }
                if (beforeActiveWindow != activeWindow)
                {
                    if (Options.Instance.mainDisplayWidth == 0)
                        windowInfos[0] = WindowController.windowReplace(Application.productName, null, mainPosSize.Item1, mainPosSize.Item2, mainPosSize.Item3, mainPosSize.Item4, false, 1);
                    else
                        windowInfos[0] = WindowController.windowReplace(Application.productName, null, Options.Instance.mainDisplayPosX, Options.Instance.mainDisplayPosY, Options.Instance.mainDisplayWidth, Options.Instance.mainDisplayHeight, false, 1);
                    yield return new WaitForSeconds(Options.Instance.multiDislayCreateDelay);
                }
                SetTargetDisplay();
            }
            finally
            {
                if (ReferenceEquals(activeCreation, token))
                {
                    activeCreation = null;
                    createDisplayActive = false;
                }
                if (ReferenceEquals(creation, token))
                    creation = null;
            }
        }
        public void SetTargetDisplay()
        {
            if (activeWindow < 2)
                return;
            if (Options.Instance.subWindow && Options.Instance.layoutWindow && activeWindow >= 3)
            {
                SetCameraTargets(CameraMovementController.subCamera, CameraMovementController.layoutCamera);
                CameraMovementController.subCamera.gameObject.SetActive(true);
                CameraMovementController.subCamera.targetDisplay = 1;
                CameraMovementController.subCamera.rect = new Rect(0, 0, 1, 1);
                CameraMovementController.layoutCamera.gameObject.SetActive(true);
                CameraMovementController.layoutCamera.targetDisplay = 2;
                subActive = true;
                Plugin.movement.Reload();
                return;
            }
            if (Options.Instance.subWindow)
            {
                SetCameraTargets(CameraMovementController.subCamera, null);
                CameraMovementController.subCamera.gameObject.SetActive(true);
                CameraMovementController.subCamera.targetDisplay = 1;
                CameraMovementController.subCamera.rect = new Rect(0, 0, 1, 1);
                CameraMovementController.layoutCamera.gameObject.SetActive(false);
                subActive = true;
            }
            else if (Options.Instance.layoutWindow)
            {
                SetCameraTargets(CameraMovementController.layoutCamera, null);
                CameraMovementController.subCamera.targetDisplay = 0;
                CameraMovementController.layoutCamera.gameObject.SetActive(true);
                CameraMovementController.layoutCamera.targetDisplay = 1;
                subActive = false;
            }
            Plugin.movement.Reload();
        }
        private static void SetCameraTargets(Camera first, Camera second)
        {
            CameraMovementController.orbitCamera.targetCamera[1] = first;
            CameraMovementController.orbitCamera.targetCamera[2] = second;
            CameraMovementController.plusCamera.targetCamera[1] = first;
            CameraMovementController.plusCamera.targetCamera[2] = second;
            CameraMovementController.defaultCamera.targetCamera[1] = first;
            CameraMovementController.defaultCamera.targetCamera[2] = second;
        }

        public bool SaveWindowLayout()
        {
            if (activeWindow < 2)
                return false;
            var mainDisplay = WindowController.getWindowPosSize(Application.productName);
            var subDisplay1 = WindowController.getWindowPosSize(windowInfos[1].Item2);
            var subDisplay2 = activeWindow == 3 ? WindowController.getWindowPosSize(windowInfos[2].Item2) : (0, 0, 0, 0);
            if (!HasWindowSize(mainDisplay) || !HasWindowSize(subDisplay1) || (activeWindow == 3 && !HasWindowSize(subDisplay2)))
                return false;
            Options.Instance.mainDisplayPosX = mainDisplay.Item1;
            Options.Instance.mainDisplayPosY = mainDisplay.Item2;
            Options.Instance.mainDisplayWidth = mainDisplay.Item3;
            Options.Instance.mainDisplayHeight = mainDisplay.Item4;
            Options.Instance.subDisplay1PosX = subDisplay1.Item1;
            Options.Instance.subDisplay1PosY = subDisplay1.Item2;
            Options.Instance.subDisplay1Width = subDisplay1.Item3;
            Options.Instance.subDisplay1Height = subDisplay1.Item4;
            if (activeWindow == 3)
            {
                Options.Instance.subDisplay2PosX = subDisplay2.Item1;
                Options.Instance.subDisplay2PosY = subDisplay2.Item2;
                Options.Instance.subDisplay2Width = subDisplay2.Item3;
                Options.Instance.subDisplay2Height = subDisplay2.Item4;
            }
            Options.Instance.SettingSave();
            return true;
        }
        private static bool HasWindowSize((int, int, int, int) rectangle)
        {
            return rectangle.Item3 > 0 && rectangle.Item4 > 0;
        }

        public bool ResetWindowLayout()
        {
            if (activeWindow < 2)
                return false;
            var mainPosSize = WindowController.getWindowPosSize(Application.productName);
            if (!HasWindowSize(mainPosSize))
                return false;
            if (!WindowController.windowReplace(windowInfos[0].Item2, null, mainPosSize.Item1, mainPosSize.Item2, mainPosSize.Item3, mainPosSize.Item4, false).Item1)
                return false;
            if (!WindowController.windowReplace(windowInfos[1].Item2, null, mainPosSize.Item1 + 100, mainPosSize.Item2 + 100, (int)(windowInfos[1].Item3 * 0.5), (int)(windowInfos[1].Item4 * 0.5), false).Item1)
                return false;
            if (activeWindow == 3 && !WindowController.windowReplace(windowInfos[2].Item2, null, mainPosSize.Item1 + 100, mainPosSize.Item2 + 300, (int)(windowInfos[2].Item3 * 0.5), (int)(windowInfos[2].Item4 * 0.5), false).Item1)
                return false;
            Options.Instance.mainDisplayPosX = 0;
            Options.Instance.mainDisplayPosY = 0;
            Options.Instance.mainDisplayWidth = 0;
            Options.Instance.mainDisplayHeight= 0;
            Options.Instance.subDisplay1PosX = 0;
            Options.Instance.subDisplay1PosY = 0;
            Options.Instance.subDisplay1Width = 0;
            Options.Instance.subDisplay1Height = 0;
            Options.Instance.subDisplay2PosX = 0;
            Options.Instance.subDisplay2PosY = 0;
            Options.Instance.subDisplay2Width = 0;
            Options.Instance.subDisplay2Height = 0;
            return true;
        }

        public void Update()
        {
            if (createDisplayActive)
                return;
            if (activeWindow == 1)
            {
                activeWindowNumber = 0;
                return;
            }
            var window = WindowController.getForegroundWindowHandle();
            activeWindowNumber = -1;
            for (int i = 0; i < activeWindow; i++)
            {
                if (windowInfos[i].Item2 == window)
                {
                    activeWindowNumber = i;
                    if (i > 0)
                        WindowController.windowAspectResize(windowInfos[i]);
                    break;
                }
            }
        }
    }
}
