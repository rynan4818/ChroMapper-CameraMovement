using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using CameraInputSettings = ChroMapper_CameraMovement.Configuration.InputSettings;
using Object = UnityEngine.Object;

internal static class SplineEditingLifecycleChecks
{
    public static IEnumerator Run(string[] args)
    {
        int checks = 0;
        void Check(bool ok, string message) { checks++; if (!ok) throw new Exception("Spline editing: " + message); }
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var profileField = typeof(CameraInputSettings).GetField("current", flags);
        var savedProfile = profileField.GetValue(null);
        var registry = (IDictionary)typeof(CameraInputBindings).GetField("registered", flags).GetValue(null);
        int registeredBefore = registry.Count;
        GameObject ownedCamera = null;
        using (var environment = new SplineOutputChecks.EnvironmentState())
        {
            try
            {
                profileField.SetValue(null, CameraInputSettings.Defaults());
                SplineOutputChecks.RequireNativeRuntime();
                if (Camera.main == null) {
                    ownedCamera = new GameObject("Owned Spline lifecycle camera");
                    ownedCamera.tag = "MainCamera"; ownedCamera.AddComponent<Camera>();
                }
                var main = Camera.main;
                var position = main.transform.position; var rotation = main.transform.rotation; float fov = main.fieldOfView;
                const string command = "spline,q_0_0_0_0_0_0_60,q_6_0_0_0_0_0_60";
                foreach (bool complete in new[] { false, true })
                {
                    using (var fixture = new SplineOutputChecks.Fixture())
                    {
                        fixture.Editor.gameObject.SetActive(true); // Exercise real Awake and later OnDestroy.
                        var drag = (InputAction)SplineOutputChecks.Field(fixture.Editor, "splineDragAction");
                        var mouse = (InputAction)SplineOutputChecks.Field(fixture.Editor, "mousePositionAction");
                        Check(drag != null && mouse != null && registry.Count == registeredBefore + 1, "Awake registers owned drag");
                        fixture.StartEditing(command);
                        Check(fixture.Editor.IsEditing && drag.enabled && mouse.enabled && fixture.Blocks.Count == 1, "start enables editing");
                        fixture.StartEditing("");
                        Check(!fixture.Editor.IsEditing && !drag.enabled && !mouse.enabled && fixture.Blocks.Count == 0,
                            "empty restart disables inputs and clears old editing state");
                        yield return null;
                        Check(fixture.Objects.All(obj => obj == null) && fixture.Materials.All(material => material == null), "empty restart releases old resources");
                        fixture.StartEditing(command);
                        Exception failure = null;
                        try { fixture.StartEditing("spline,q_1_2_3_0_0_bad_60"); } catch (Exception e) { failure = e; }
                        Check(failure is FormatException && !fixture.Editor.IsEditing && !drag.enabled && !mouse.enabled && fixture.Blocks.Count == 0,
                            "failed restart releases inputs and partial blocks while preserving the exception");
                        yield return null;
                        Check(fixture.Objects.All(obj => obj == null) && fixture.Materials.All(material => material == null), "failed restart releases every allocation");
                        fixture.StartEditing(command);
                        if (complete) {
                            string result = fixture.Editor.CompleteEditingAndDestroy();
                            Check(result == "spline,0,1.6,0,q_0_0_0_0_0_0_60,q_6_0_0_0_0_0_60", "Complete preserves canonical output");
                        } else fixture.Editor.CancelEditingAndDestroy();
                        Check(!fixture.Editor.IsEditing && !drag.enabled && !mouse.enabled && fixture.Blocks.Count == 0, "Complete/Cancel stops immediately");
                        yield return null;
                        Check(fixture.Editor == null && registry.Count == registeredBefore &&
                            fixture.Objects.All(obj => obj == null) && fixture.Materials.All(material => material == null),
                            "OnDestroy forgets owned bindings and releases resources");
                        Check(main.transform.position == position && Quaternion.Angle(main.transform.rotation, rotation) < .01f && main.fieldOfView == fov,
                            "main camera pose and FOV stay unchanged");
                    }
                }
            }
            finally
            {
                profileField.SetValue(null, savedProfile);
                if (ownedCamera != null) Object.DestroyImmediate(ownedCamera);
            }
        }
        Check(registry.Count == registeredBefore && ReferenceEquals(profileField.GetValue(null), savedProfile), "fixture restores profile and registrations");
        Console.WriteLine("PASS spline editing checks=" + checks);
    }
}

