using System;
using System.Collections;
using System.Linq;

// Run with InputValidation -cameraDeferredType SplineDeferredChecks.
// Each yield advances a real PlayMode frame; no UI or real ChroMapper is started.
internal static class SplineDeferredChecks
{
    public static IEnumerator Run(string[] args)
    {
        int checks = 0;
        void Check(bool value, string message) {
            checks++;
            if (!value) throw new InvalidOperationException("Spline resources: " + message);
        }
        SplineOutputChecks.RequireNativeRuntime();
        using (var environment = new SplineOutputChecks.EnvironmentState())
        {
            for (int cycle = 0; cycle < 3; cycle++)
            foreach (bool invalid in new[] { false, true })
            {
                using (var fixture = new SplineOutputChecks.Fixture())
                {
                    Exception failure = null;
                    try { fixture.Parse(invalid ? "spline,q_1_2_3_0_0_bad_60" :
                        "spline,q_0_0_0_0_0_0_60,q_6_0_0_0_0_0_60"); }
                    catch (Exception e) { failure = e; }
                    Check(invalid ? failure is FormatException : failure == null, "parse outcome cycle=" + cycle);
                    Check(fixture.Objects.Count > 0 && fixture.Materials.Count > 0, "real owned resources created");
                    fixture.CleanupProduct();
                    yield return null;
                    Check(fixture.Objects.All(obj => obj == null), "GameObjects remain after cleanup frame; invalid=" + invalid);
                    Check(fixture.Materials.All(material => material == null), "Materials remain after cleanup frame; invalid=" + invalid);
                    fixture.CleanupProduct();
                    yield return null;
                    Check(fixture.Blocks.Count == 0, "second cleanup remains empty");
                }
            }
        }
        Console.WriteLine("PASS spline resource checks=" + checks);
    }
}

