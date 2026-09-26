using System;
using System.Globalization;
using System.Linq;

// Optional separate call after SplineOutputChecks.Run(Check), before any product fix:
// SplineLifecycleObservations.Run(Check);
// Observes allocations without asserting that a suspected leak is required behavior.
// No material getter, delayed frame wait, UI activation, or input activation.
internal static class SplineLifecycleObservations
{
    internal static void Run(Action<bool, string> check)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        using (var environment = new SplineOutputChecks.EnvironmentState())
        {
            SplineOutputChecks.RequireNativeRuntime();
            using (var fixture = new SplineOutputChecks.Fixture())
            {
                fixture.Parse("spline,q_0_0_0_0_0_0_60,q_6_0_0_0_0_0_60");
                int objects = fixture.Objects.Count, materials = fixture.Materials.Count;
                fixture.CleanupProduct();
                int detached = fixture.Blocks.Count;
                // Flush only the owned GameObjects already scheduled by Cleanup.
                // Their shared materials are observed before fixture-only material cleanup.
                // This is a synchronous sample, not proof that a later fix's queued
                // Material.Destroy has finished at the end of a PlayMode frame.
                fixture.DestroyOwnedObjects();
                int liveMaterials = fixture.Materials.Count(m => m != null);
                Console.WriteLine("OBSERVE spline cleanup (synchronous sample): objects=" + objects + "; materials=" + materials +
                    "; remainingBlocks=" + detached + "; liveMaterialsAfterGameObjects=" + liveMaterials);
                check(objects == 4 && materials > 0 && detached == 0,
                    "Spline observation: normal cleanup is exercised with owned handles/path and real shared materials");
            }
            using (var fixture = new SplineOutputChecks.Fixture())
            {
                Exception failure = null;
                try { fixture.Parse("spline,q_1_2_3_0_0_bad_60"); }
                catch (Exception e) { failure = e; }
                int registered = fixture.Blocks.Count;
                fixture.CleanupProduct();
                int survivors = fixture.Objects.Count(o => o != null);
                Console.WriteLine("OBSERVE spline parse failure: exception=" + (failure?.GetType().Name ?? "none") +
                    "; registeredBlocks=" + registered + "; ownedObjects=" + fixture.Objects.Count +
                    "; liveObjectsAfterCleanup=" + survivors + "; sharedMaterials=" + fixture.Materials.Count(m => m != null));
                check(failure is FormatException && registered == 0 && fixture.Objects.Count == 1,
                    "Spline observation: invalid rz reaches the real parse failure after creating one handle");
            }
            using (var fixture = new SplineOutputChecks.Fixture())
            {
                fixture.Parse("BSPLINE.cnct,q_0_0_0_0_0_0_60,q_6_0_0_0_0_0_60");
                Console.WriteLine("OBSERVE spline uppercase/dotted flags: " + fixture.Output());
            }
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            using (var fixture = new SplineOutputChecks.Fixture())
            {
                fixture.Parse("spline,1.5,2.5,3.5,q_1.5_2.5_3.5_0_0_0_60");
                Console.WriteLine("OBSERVE spline de-DE target versus q coordinates: " + fixture.Output());
            }
        }
    }
}
