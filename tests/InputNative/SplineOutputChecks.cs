using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using UnityEngine;
using Object = UnityEngine.Object;

// InputNative: call Run(Check) at the end of Panels in its existing PlayMode run.
// Native objects are required, but no renderer/camera is used to render an image.
// The inactive editor never activates input actions; original parse/rebuild/update
// entry points are invoked so later private helper extraction does not alter locators.
internal static class SplineOutputChecks
{
    internal const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Q0 = "q_0_0_0_0_0_0_60", Q6 = "q_6_0_0_0_0_0_60";
    private const string Q12 = "q_12_0_0_0_0_0_60", Q18 = "q_18_0_0_0_0_0_60";
    private const string ShaderName = "Legacy Shaders/Particles/Alpha Blended Premultiply";

    internal static void Run(Action<bool, string> check)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        using (var environment = new EnvironmentState())
        {
            RequireNativeRuntime();
            Outputs(check);
            Lines(check);
        }
    }

    private static void Outputs(Action<bool, string> check)
    {
        var rows = new[] {
            new[] { "spline,q_1.234_2_-3_40_50_6.24_60.4,q_4_5_6_7_8_-2.26_81.6,IOQuad,cnct,sync,r1",
                "spline,0,1.6,0,q_1.23_2_-3_0_0_6.2_60,q_4_5_6_0_0_-2.3_82,IOQuad,cnct,sync,r1" },
            new[] { "spline,1,2,3," + Q0, "spline,1,2,3," + Q0 },
            new[] { "spline,1,2,3,4,5,6,7," + Q0, "spline,1,2,3,4,5,6," + Q0 },
            new[] { "spline,1,2," + Q0, "spline,0,1.6,0," + Q0 },
            new[] { "spline,sync,cnct,IOQuad," + Q0 + ",r1,Other,cnct,sync",
                "spline,0,1.6,0," + Q0 + ",IOQuad,cnct,sync,r1,Other" },
            new[] { "bspline," + Q0 + "," + Q6, "bspline,0,1.6,0," + Q0 + "," + Q6 },
            new[] { "spline,ISine,r2", "spline,0,1.6,0,ISine,r2" }
        };
        foreach (var row in rows)
        {
            using (var fixture = new Fixture())
            {
                fixture.Parse(row[0]);
                Check(check, fixture.Output() == row[1], "canonical output: " + row[0]);
            }
        }
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline," + Q0, "bspline," + Q6 + ",sync");
            Check(check, fixture.Output() == "spline,0,1.6,0," + Q0 + " bspline,0,1.6,0," + Q6 + ",sync",
                "multiple blocks retain order and exactly one separating space");
        }
        foreach (string culture in new[] { "en-US", "de-DE" })
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            using (var fixture = new Fixture())
            {
                fixture.Parse("spline,q_1.23_-2.34_3.45_7_8_9.1_60");
                Check(check, fixture.Output() == "spline,0,1.6,0,q_1.23_-2.34_3.45_0_0_9.1_60",
                    "q coordinates and output formatting stay invariant in " + culture);
            }
        }
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        Options.Instance.originXoffset = 1; Options.Instance.originYoffset = 2; Options.Instance.originZoffset = 3;
        Options.Instance.avatarCameraScale = 2; Options.Instance.originMatchOffsetY = 3; Options.Instance.originMatchOffsetZ = -5;
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline," + Q0);
            fixture.Handle(0, 0).transform.position = new Vector3(6, 13, -3);
            Check(check, fixture.Output() == "spline,0,1.6,0,q_2_3_-2_0_0_0_60",
                "a moved handle converts by match subtraction, division, then origin subtraction");
        }
        Options.Instance.avatarCameraScale = 0;
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline," + Q0);
            fixture.Handle(0, 0).transform.position = new Vector3(7, 8, 9);
            Check(check, fixture.Output() == "spline,0,3,-5,q_7_8_9_0_0_0_60",
                "zero scale retains the existing EditorToFinal early-return behavior");
        }
        NeutralOptions();
    }

    private static void Lines(Action<bool, string> check)
    {
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline,ISine"); fixture.UpdateLines();
            Check(check, fixture.Path(0).positionCount == 0, "a block with no camera handles has no path vertices");
        }
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline," + Q0); fixture.UpdateLines();
            Check(check, fixture.Path(0).positionCount == 0, "one unconnected camera handle has no path vertices");
        }
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline," + Q0 + "," + Q6); fixture.UpdateLines();
            var line = fixture.Path(0);
            Check(check, line.positionCount == 21 && X(line, 0, 0) && X(line, 5, 1.21875f) &&
                X(line, 10, 3) && X(line, 15, 4.78125f) && X(line, 20, 6),
                "two-point Catmull-Rom path retains 20 subdivisions and literal quarter samples");
        }
        using (var fixture = new Fixture())
        {
            fixture.Parse("bspline," + Q0 + "," + Q6); fixture.UpdateLines();
            var line = fixture.Path(0);
            Check(check, line.positionCount == 21 && X(line, 0, 1) && X(line, 10, 3) && X(line, 20, 5),
                "two-point B-spline keeps its approximated endpoints rather than forcing handle positions");
        }
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline," + Q0 + "," + Q6 + "," + Q12); fixture.UpdateLines();
            var line = fixture.Path(0);
            Check(check, line.positionCount == 42 && X(line, 0, 0) && X(line, 10, 2.625f) &&
                X(line, 20, 6) && X(line, 21, 6) && X(line, 31, 9.375f) && X(line, 41, 12),
                "adjacent segments retain duplicated boundary samples and neighboring control guides");
        }
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline," + Q0 + "," + Q6, "spline," + Q12 + "," + Q18 + ",cnct"); fixture.UpdateLines();
            var first = fixture.Path(0); var next = fixture.Path(1);
            Check(check, first.positionCount == 21 && X(first, 10, 2.625f) && next.positionCount == 42 &&
                X(next, 0, 6) && X(next, 10, 9) && X(next, 20, 12) && X(next, 41, 18),
                "cnct uses the prior last/second-last handles and the next block's first handle as guides");
        }
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline," + Q6, "spline," + Q12 + ",cnct"); fixture.UpdateLines();
            var next = fixture.Path(1);
            Check(check, fixture.Path(0).positionCount == 0 && next.positionCount == 21 &&
                X(next, 0, 6) && X(next, 10, 9) && X(next, 20, 12),
                "cnct with only one previous handle duplicates the start guide");
        }
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline," + Q0 + "," + Q6 + ",cnct"); fixture.UpdateLines();
            var line = fixture.Path(0);
            Check(check, line.positionCount == 21 && X(line, 0, 0) && X(line, 10, 3) && X(line, 20, 6),
                "cnct without a previous block keeps the ordinary endpoint guides");
        }
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline," + Q0 + "," + Q6, "spline," + Q12 + "," + Q18 + ",sync"); fixture.UpdateLines();
            var first = fixture.Path(0); var next = fixture.Path(1);
            Check(check, first.positionCount == 21 && X(first, 10, 3) && next.positionCount == 21 &&
                X(next, 0, 12) && X(next, 10, 15) && X(next, 20, 18),
                "sync is preserved in output but does not introduce cnct drawing guides");
        }
        using (var fixture = new Fixture())
        {
            fixture.Parse("spline,1,2,3,4,5,6," + Q0); fixture.UpdateLines();
            var target = fixture.TargetPath(0);
            Check(check, target != null && target.positionCount == 2 &&
                Near(target.GetPosition(0), new Vector3(1, 2, 3)) && Near(target.GetPosition(1), new Vector3(4, 5, 6)),
                "a moving target path remains the two literal target endpoints");
        }
    }

    internal static void RequireNativeRuntime()
    {
        // The product uses Renderer.material and Object.Destroy. Exercise that
        // original path in PlayMode instead of introducing EditMode-only warnings.
        if (!Application.isPlaying)
            throw new InvalidOperationException("Spline checks require the existing isolated native PlayMode runner.");
        if (Shader.Find(ShaderName) == null)
            throw new InvalidOperationException("The native Spline fixture requires the product's existing shader: " + ShaderName);
    }
    private static void NeutralOptions()
    {
        Options.Instance.originXoffset = Options.Instance.originYoffset = Options.Instance.originZoffset = 0;
        Options.Instance.originMatchOffsetY = Options.Instance.originMatchOffsetZ = 0;
        Options.Instance.avatarCameraScale = 1;
    }
    private static bool Near(Vector3 actual, Vector3 expected) => Vector3.Distance(actual, expected) < .0001f;
    private static bool X(LineRenderer line, int index, float x) => Near(line.GetPosition(index), new Vector3(x, 0, 0));
    private static void Check(Action<bool, string> check, bool condition, string text) => check(condition, "Spline output: " + text);
    internal static object Field(object instance, string name) => instance.GetType().GetField(name, Hidden).GetValue(instance);
    internal static object Call(object instance, string name, params object[] arguments)
    {
        try { return instance.GetType().GetMethod(name, Hidden).Invoke(instance, arguments); }
        catch (TargetInvocationException e) when (e.InnerException != null)
        { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw(); throw; }
    }

    internal sealed class EnvironmentState : IDisposable
    {
        private readonly FieldInfo instance = typeof(Options).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        private readonly object options;
        private readonly CultureInfo culture = CultureInfo.CurrentCulture;
        internal EnvironmentState()
        {
            options = instance.GetValue(null); instance.SetValue(null, new Options()); NeutralOptions();
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        }
        public void Dispose() { instance.SetValue(null, options); CultureInfo.CurrentCulture = culture; }
    }

    internal sealed class Fixture : IDisposable
    {
        internal readonly SplineEditor Editor;
        internal readonly List<GameObject> Objects = new List<GameObject>();
        internal readonly HashSet<Material> Materials = new HashSet<Material>();
        private readonly HashSet<int> preexistingMaterials;
        internal IList Blocks => (IList)Field(Editor, "splineBlocks");
        internal Fixture()
        {
            preexistingMaterials = new HashSet<int>(Resources.FindObjectsOfTypeAll<Material>().Select(m => m.GetInstanceID()));
            var root = new GameObject("Owned inactive Spline fixture " + Guid.NewGuid().ToString("N"));
            root.SetActive(false); Editor = root.AddComponent<SplineEditor>();
            if (Field(Editor, "splineDragAction") != null || Field(Editor, "mousePositionAction") != null)
            { Object.DestroyImmediate(root); throw new InvalidOperationException("The isolated inactive editor unexpectedly activated input actions."); }
        }
        internal void Parse(params string[] commands)
        {
            foreach (string command in commands)
            {
                // Product-created objects are not parented and partial parse failures
                // can occur before the block owns them. Compare IDs only across this
                // synchronous call in the isolated runner; never select existing names.
                var previous = new HashSet<int>(Resources.FindObjectsOfTypeAll<GameObject>().Select(g => g.GetInstanceID()));
                try { Call(Editor, "ParseAndCreateBlock", command); }
                finally
                {
                    foreach (var obj in Resources.FindObjectsOfTypeAll<GameObject>())
                    {
                        if (previous.Contains(obj.GetInstanceID())) continue;
                        if (!(obj.name.StartsWith("Handle_", StringComparison.Ordinal) || obj.name.StartsWith("SplineLine_", StringComparison.Ordinal) ||
                            obj.name.StartsWith("TargetLine_", StringComparison.Ordinal) || obj.name == "TargetStart" || obj.name == "TargetEnd"))
                            continue;
                        Objects.Add(obj);
                        foreach (var renderer in obj.GetComponents<Renderer>())
                        {
                            // sharedMaterial observes the instance made by the product.
                            // Reading material here would manufacture another allocation.
                            var material = renderer.sharedMaterial;
                            if (material != null && !preexistingMaterials.Contains(material.GetInstanceID())) Materials.Add(material);
                            renderer.enabled = false;
                        }
                    }
                }
            }
        }
        internal GameObject Handle(int block, int index) => (GameObject)((IList)Field(Blocks[block], "Handles"))[index];
        internal LineRenderer Path(int block) => (LineRenderer)Field(Blocks[block], "PathLineRenderer");
        internal LineRenderer TargetPath(int block) => (LineRenderer)Field(Blocks[block], "TargetLineRenderer");
        internal string Output() => (string)Call(Editor, "RebuildCommandString");
        internal void UpdateLines() => Call(Editor, "UpdateAllLineRenderers");
        internal void CleanupProduct() => Call(Editor, "Cleanup");
        internal void DestroyOwnedObjects()
        {
            foreach (var obj in Objects) if (obj != null) Object.DestroyImmediate(obj);
        }
        public void Dispose()
        {
            try { if (Editor != null) CleanupProduct(); }
            finally
            {
                try { DestroyOwnedObjects(); }
                finally
                {
                    try { foreach (var material in Materials) if (material != null) Object.DestroyImmediate(material); }
                    finally { if (Editor != null) Object.DestroyImmediate(Editor.gameObject); }
                }
            }
        }
    }
}
