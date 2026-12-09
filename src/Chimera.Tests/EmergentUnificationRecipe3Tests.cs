using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class EmergentUnificationRecipe3Tests
{
    [Fact]
    public void SomaticSensoryGradientResult_IsExact32ByteUnmanagedStruct()
    {
        Assert.Equal(32, Marshal.SizeOf<SomaticSensoryGradientResult>());
    }

    [Fact]
    public void RisingFloodGradient_OverridesNearbyPreyScent_DrivingUpwardEvacuation()
    {
        // Prey scent pulls +X (potential decreases toward +X -> grad = -X),
        // while rising flood below creates downward potential gradient (-Y) -> -grad pushes strongly +Y!
        var stim = SomaticSensoryStimulus.DefaultWeights;
        stim.PreyPotentialGradient = new Vector3(-0.8f, 0.0f, 0.0f);
        stim.FloodPotentialGradient = new Vector3(0.0f, -1.5f, 0.0f);

        var result = CavernLizardEcologyEngine.EvaluateSomaticSensoryGradient(in stim);

        Assert.True(result.LocomotionForce.Y > 4.0f, $"Flood hazard must drive strong upward evacuation (+Y), got {result.LocomotionForce.Y:F2}.");
        Assert.True(result.DesiredHeadingDir.Y > 0.90f, "Dominant heading must climb upward out of floodwaters.");
        Assert.True(result.HazardRepulsionMagnitude > 4.0f);
    }

    [Fact]
    public void CalmEnvironment_PreyScentPotentialWell_AttractsPredatorSmoothly()
    {
        var stim = SomaticSensoryStimulus.DefaultWeights;
        stim.PreyPotentialGradient = new Vector3(-1.2f, 0.0f, -0.5f);

        var result = CavernLizardEcologyEngine.EvaluateSomaticSensoryGradient(in stim);

        Assert.True(result.LocomotionForce.X > 1.0f);
        Assert.True(result.LocomotionForce.Z > 0.4f);
        Assert.Equal(0.0f, result.HazardRepulsionMagnitude, precision: 4);
    }

    [Fact]
    public void SeismicOverhangTremor_DrivesLateralEvacuationAwayFromEpicenter()
    {
        var stim = SomaticSensoryStimulus.DefaultWeights;
        // Tremor epicenter at +Z -> potential rises toward +Z -> grad = +Z -> -grad flees -Z
        stim.SeismicPotentialGradient = new Vector3(0.0f, 0.0f, 1.4f);

        var result = CavernLizardEcologyEngine.EvaluateSomaticSensoryGradient(in stim);
        Assert.True(result.DesiredHeadingDir.Z < -0.95f, "Creature must flee laterally away from seismic overhang.");
    }

    [Fact]
    public void Recipe3SomaticSensoryGradient_10000Evaluations_ZeroGcAndSubFrameBudget()
    {
        var stim = SomaticSensoryStimulus.DefaultWeights;
        stim.PreyPotentialGradient = new Vector3(-0.9f, 0.0f, 0.3f);
        stim.ThermalPotentialGradient = new Vector3(0.2f, -0.1f, 0.0f);
        stim.FloodPotentialGradient = new Vector3(0.0f, -0.6f, 0.0f);
        stim.SeismicPotentialGradient = new Vector3(0.4f, 0.0f, -0.5f);

        for (int i = 0; i < 200; i++)
            _ = CavernLizardEcologyEngine.EvaluateSomaticSensoryGradient(in stim);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();

        float accum = 0f;
        for (int i = 0; i < 10_000; i++)
        {
            var r = CavernLizardEcologyEngine.EvaluateSomaticSensoryGradient(in stim);
            accum += r.DominantUrgency;
        }

        long tsAfter = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        double elapsedMs = (tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency;
        Assert.True(elapsedMs < 5.0, $"10,000 Recipe 3 sensory gradient evaluations must stay under 5ms (got {elapsedMs:F3}ms).");
        Assert.True(float.IsFinite(accum));
    }
}
