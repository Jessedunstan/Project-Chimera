using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Physiology;
using Xunit;

namespace Chimera.Tests;

public class SubterraneanSporeInhalationTests
{
    [Fact]
    public void RespiratoryState_MustBeBlittableUnmanagedStruct()
    {
        int size = Marshal.SizeOf<ColonistRespiratoryState>();
        Assert.True(size > 0, "Respiratory state must have non-zero size.");
        Assert.True(size <= 48, $"Respiratory state size ({size} bytes) must remain compact and cache-friendly.");
    }

    [Fact]
    public void ZeroAllocation_SteadyStateSporeTickLoop_MustMaintainZeroBytes()
    {
        var resp = ColonistRespiratoryState.CreateDefault();
        resp.EquipGasMask();

        // Warm up JIT
        for (int i = 0; i < 100; i++)
        {
            resp.StepSimulation(0.65f, 1.0f / 60.0f);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        // 1,000 discrete 60Hz simulation ticks
        for (int i = 0; i < 1000; i++)
        {
            resp.StepSimulation(0.65f, 1.0f / 60.0f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, afterAlloc - beforeAlloc);
    }

    [Fact]
    public void GasMask_MustFilter95PercentOfAirborneSpores()
    {
        var bareLungs = ColonistRespiratoryState.CreateDefault();
        var maskedLungs = ColonistRespiratoryState.CreateDefault();
        maskedLungs.EquipGasMask();

        const float ambientSporeDensity = SubterraneanSporeInhalationEngine.Cavern1SporeForestBaseDensity; // 0.65f

        // Step 600 ticks (10 seconds) in dense Cavern Layer 1 Spore Forest
        for (int i = 0; i < 600; i++)
        {
            bareLungs.StepSimulation(ambientSporeDensity, 1.0f / 60.0f);
            maskedLungs.StepSimulation(ambientSporeDensity, 1.0f / 60.0f);
        }

        Assert.True(bareLungs.PulmonarySporeLoad > 0.20f,
            $"Unprotected lungs ({bareLungs.PulmonarySporeLoad:F3}) must accumulate severe spore load.");
        Assert.True(maskedLungs.PulmonarySporeLoad < 0.05f,
            $"Gas mask protected lungs ({maskedLungs.PulmonarySporeLoad:F3}) must filter ~95% of spores.");
        Assert.True(maskedLungs.SicknessStage == SporeSicknessStage.Clear,
            "Masked colonist must remain Clear of spore sickness.");
        Assert.True(bareLungs.SicknessStage >= SporeSicknessStage.MildIrritation,
            "Unprotected colonist must develop spore sickness.");
    }

    [Fact]
    public void FungalBronchitis_TriggersCoughingSpasms_AndSlowsLocomotion()
    {
        var resp = ColonistRespiratoryState.CreateDefault();
        resp.PulmonarySporeLoad = 0.45f; // Fungal Bronchitis stage

        Assert.Equal(SporeSicknessStage.FungalBronchitis, resp.SicknessStage);
        Assert.True(resp.BreathingCapacityMultiplier <= 0.70f, "Bronchitis must impair breathing capacity.");
        Assert.True(resp.MoodOffset <= -10.0f, "Bronchitis must impose mood penalty.");

        // Step until involuntary coughing spasm triggers (spasm interval <= 10s = 600 ticks)
        bool triggeredCough = false;
        for (int i = 0; i < 600; i++)
        {
            resp.StepSimulation(0.50f, 1.0f / 60.0f);
            if (resp.InCoughingSpasm)
            {
                triggeredCough = true;
                Assert.Equal(0.20f, resp.LocomotionMultiplier); // Spastic stoppage
                break;
            }
        }

        Assert.True(triggeredCough, "Fungal Bronchitis must trigger involuntary coughing spasms.");
    }

    [Fact]
    public void CinderTincture_SanitizesPulmonarySporeLoad_AndRelievesCoughing()
    {
        var resp = ColonistRespiratoryState.CreateDefault();
        resp.PulmonarySporeLoad = 0.50f;
        resp.InCoughingSpasm = true;

        float loadBefore = resp.PulmonarySporeLoad;

        // Apply therapeutic antiseptic cleansing
        resp.ApplyAntisepticCleansing(0.80f);

        Assert.True(resp.PulmonarySporeLoad < loadBefore, "Tincture wash must reduce pulmonary spore load.");
        Assert.False(resp.InCoughingSpasm, "Antiseptic cleansing must halt active coughing spasms.");
        Assert.True(resp.PulmonarySporeLoad <= 0.30f, "Spore load must be cleansed down toward mild/clear threshold.");
    }

    [Fact]
    public void AmbientSporeDensity_DerivesProcedurallyFromCavern1AndFlora()
    {
        // Surface elevation (Y = 64) outside shelter
        float surfaceSpore = SubterraneanSporeInhalationEngine.CalculateAmbientSporeDensity(0, 64, 0, isInsideSealedShelter: false, isNearSporeTreeOrCrops: false);
        Assert.Equal(0.0f, surfaceSpore);

        // Cavern Layer 1 Spore Forest (Y = 85)
        float cavernSpore = SubterraneanSporeInhalationEngine.CalculateAmbientSporeDensity(0, 85, 0, isInsideSealedShelter: false, isNearSporeTreeOrCrops: false);
        Assert.True(cavernSpore >= 0.65f, "Cavern Layer 1 must have heavy baseline spore density.");

        // Cavern Layer 1 near mature Spore Flora
        float denseSpore = SubterraneanSporeInhalationEngine.CalculateAmbientSporeDensity(0, 85, 0, isInsideSealedShelter: false, isNearSporeTreeOrCrops: true);
        Assert.True(denseSpore >= 0.90f, "Proximity to spore trees must saturate local atmosphere.");

        // Inside sealed shelter in Cavern 1
        float sealedSpore = SubterraneanSporeInhalationEngine.CalculateAmbientSporeDensity(0, 85, 0, isInsideSealedShelter: true, isNearSporeTreeOrCrops: true);
        Assert.Equal(0.0f, sealedSpore);
    }
}
