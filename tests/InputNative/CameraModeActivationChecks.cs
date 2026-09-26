using System;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using UnityEngine;
using UnityEngine.InputSystem;

internal static class CameraModeActivationChecks
{
    internal static void Run(Action<bool, string> check, Action<Key[]> keys, GameObject root,
        DefaultCameraController standard, PlusCameraController plus, OrbitCameraController orbit)
    {
        // Invoked inside CameraModeLifecycleChecks' cursor-suppressed, owned action scope.
        int savedWindow = MultiDisplayController.activeWindowNumber;
        bool savedEnabled = Options.Instance.cameraMovementEnable, savedMarker = Options.Instance.orbitTargetObject;
        var normalField = typeof(UI).GetField("<keyDisable>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
        object savedNormal = normalField.GetValue(null);
        bool savedLogging = Debug.unityLogger.logEnabled;
        var savedDefaultInput = standard.customStandaloneInputModule;
        var savedPlusInput = plus.customStandaloneInputModule;
        var targetPosition = orbit.targetObject.transform.position;
        float distance = orbit.distance, azimuth = orbit.azimuthalAngle, elevation = orbit.elevationAngle;
        var targetArrays = new[] { standard.targetCamera, plus.targetCamera, orbit.targetCamera };
        var savedTargets = targetArrays.Select(array => array.ToArray()).ToArray();
        var entries = new[] { standard.defaultActiveAction, plus.plusActiveAction, orbit.orbitActiveAction };
        Action<InputAction.CallbackContext>[] callbacks = { standard.OnDefaultActive, plus.OnPlusActive, orbit.OnOrbitActive };
        Action[] shutdown = { standard.Shutdown, plus.Shutdown, orbit.Shutdown };
        var cameraObjects = new GameObject[3];
        var moduleObject = new GameObject("Owned inactive pointer module"); moduleObject.SetActive(false);
        moduleObject.transform.SetParent(root.transform, false);
        var pointer = moduleObject.AddComponent<CustomStandaloneInputModule>();
        void Stop()
        {
            Options.Instance.cameraMovementEnable = false;
            keys(new Key[0]);
            foreach (var stop in shutdown) stop();
        }
        void Assert(bool ok, string text) => check(ok, "Camera activation: " + text);
        try
        {
            standard.customStandaloneInputModule = plus.customStandaloneInputModule = pointer;
            normalField.SetValue(null, true);
            orbit.targetObject.transform.position = Vector3.zero;
            for (int window = 0; window < 3; window++)
            {
                cameraObjects[window] = new GameObject("Owned activation camera " + window);
                cameraObjects[window].SetActive(false); cameraObjects[window].transform.SetParent(root.transform, false);
                var camera = cameraObjects[window].AddComponent<Camera>(); camera.enabled = false;
                foreach (var array in targetArrays) array[window] = camera;
            }
            for (int mode = 0; mode < entries.Length; mode++)
            {
                entries[mode].performed += callbacks[mode];
                try
                {
                    for (int window = 0; window < 3; window++)
                    {
                        Stop(); Options.Instance.cameraMovementEnable = true; Options.Instance.orbitTargetObject = true;
                        MultiDisplayController.activeWindowNumber = window;
                        cameraObjects[window].transform.position = new Vector3(0, 0, 10);
                        entries[mode].Enable(); keys(new[] { Key.F8 });
                        bool active = mode == 0 ? standard.canDefaultCamera : mode == 1 ? plus.canPlusCamera : orbit.canOrbitCamera;
                        Assert(active && entries.Where((entry, index) => index != mode).All(entry => !entry.enabled),
                            "mode " + mode + " activates only the selected mode for window " + window);
                        Assert(cameraObjects[window].transform.position == new Vector3(0, 0, 10) &&
                            (mode != 2 || Near(orbit.distance, 10) && Near(orbit.azimuthalAngle, 90) &&
                             Near(orbit.elevationAngle, 90) && orbit.targetPosObject.activeSelf),
                            "activation preserves pose and computes orbit coordinates/marker for window " + window);
                        keys(new Key[0]);
                        Assert(!standard.canDefaultCamera && !plus.canPlusCamera && !orbit.canOrbitCamera,
                            "release deactivates mode " + mode + " in window " + window);
                    }
                }
                finally { Stop(); entries[mode].performed -= callbacks[mode]; }
            }
            entries[2].performed += callbacks[2];
            try
            {
                var positions = new[] { new Vector3(10, 10, 0), new Vector3(-10, 0, 0), new Vector3(0, 0, -10), Vector3.up * 10, Vector3.down * 10 };
                var distances = new[] { Mathf.Sqrt(200), 10, 10, 10, 10 };
                var azimuths = new[] { 0f, 180, 270, 90, 90 };
                var elevations = new[] { 45f, 90, 90, 10, 160 };
                MultiDisplayController.activeWindowNumber = 1;
                for (int i = 0; i < positions.Length; i++)
                {
                    Stop(); Options.Instance.cameraMovementEnable = true;
                    cameraObjects[1].transform.position = positions[i];
                    entries[2].Enable(); keys(new[] { Key.F8 });
                    Assert(orbit.canOrbitCamera && Near(orbit.distance, distances[i]) &&
                        Near(orbit.azimuthalAngle, azimuths[i]) && Near(orbit.elevationAngle, elevations[i]),
                        "orbit quadrant and elevation clamp fixture " + i);
                }
                foreach (bool noWindow in new[] { true, false })
                {
                    Stop(); Options.Instance.cameraMovementEnable = true;
                    MultiDisplayController.activeWindowNumber = noWindow ? -1 : 1;
                    if (!noWindow) orbit.targetCamera[1] = null;
                    entries[2].Enable(); keys(new[] { Key.F8 });
                    Assert(!orbit.canOrbitCamera, "orbit rejects " + (noWindow ? "no active window" : "a missing target camera"));
                }
            }
            finally { Stop(); entries[2].performed -= callbacks[2]; }
        }
        finally
        {
            Stop();
            for (int i = 0; i < targetArrays.Length; i++) Array.Copy(savedTargets[i], targetArrays[i], 3);
            MultiDisplayController.activeWindowNumber = savedWindow;
            Options.Instance.cameraMovementEnable = savedEnabled; Options.Instance.orbitTargetObject = savedMarker;
            normalField.SetValue(null, savedNormal);
            standard.customStandaloneInputModule = savedDefaultInput; plus.customStandaloneInputModule = savedPlusInput;
            orbit.targetObject.transform.position = targetPosition;
            orbit.distance = distance; orbit.azimuthalAngle = azimuth; orbit.elevationAngle = elevation;
            Debug.unityLogger.logEnabled = savedLogging;
            foreach (var obj in cameraObjects) if (obj != null) UnityEngine.Object.DestroyImmediate(obj);
            UnityEngine.Object.DestroyImmediate(moduleObject);
        }
    }
    private static bool Near(float actual, float expected) => Mathf.Abs(actual - expected) < .01f;
}

