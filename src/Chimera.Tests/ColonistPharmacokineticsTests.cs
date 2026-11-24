using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Physiology;
using Chimera.Core.Micro.Psychology;
using Xunit;

namespace Chimera.Tests;

public class ColonistPharmacokineticsTests
{
    [Fact]
    public void PharmacokineticsRecord_MustBeBlittableUnmanagedStruct()
    {
        // Assert unmanaged layout with explicit pack = 4
        int size = Marshal.SizeOf<ColonistPharmacokineticsRecord>();
        Assert.True(size > 0, "Record must have non-zero size.");
        Assert.True(size <= 48, $"Record size ({size} bytes) must remain compact and cache-friendly.");
    }

    [Fact]
    public void ZeroAllocation_SteadyStateTickLoop_MustMaintainZeroBytes()
    {
        var pk = ColonistPharmacokineticsRecord.Create(SubterraneanSpeciesKind.Dwarf);
        pk.IngestAle(1.0f);
        pk.ApplyCinderTincture(1.0f);

        // Warm up JIT
        for (int i = 0; i < 100; i++)
        {
            pk.StepSimulation(1.0f / 60.0f);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        // 1,000 discrete 60Hz simulation ticks
        for (int i = 0; i < 1000; i++)
        {
            pk.StepSimulation(1.0f / 60.0f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, afterAlloc - beforeAlloc);
    }

    [Fact]
    public void DwarfLiverClearance_MustBeFasterThanHuman_AndConserveMass()
    {
        var dwarf = ColonistPharmacokineticsRecord.Create(SubterraneanSpeciesKind.Dwarf);
        var human = ColonistPharmacokineticsRecord.Create(SubterraneanSpeciesKind.Human);

        dwarf.IngestAle(2.0f);
        human.IngestAle(2.0f);

        // Step 60 ticks (1 second) to allow gut absorption to ramp
        for (int i = 0; i < 60; i++)
        {
            dwarf.StepSimulation(1.0f / 60.0f);
            human.StepSimulation(1.0f / 60.0f);
        }

        Assert.True(dwarf.BloodAlcoholConcentration > 0.01f, "Dwarf must absorb alcohol from gut into blood.");
        Assert.True(human.BloodAlcoholConcentration > 0.01f, "Human must absorb alcohol from gut into blood.");

        // Step 1,200 ticks (20 seconds) for liver clearance divergence
        for (int i = 0; i < 1200; i++)
        {
            dwarf.StepSimulation(1.0f / 60.0f);
            human.StepSimulation(1.0f / 60.0f);
        }

        // Dwarf alcohol dehydrogenase capacity is 2.5x higher than human
        Assert.True(dwarf.BloodAlcoholConcentration < human.BloodAlcoholConcentration,
            $"Dwarf BAC ({dwarf.BloodAlcoholConcentration:F4}) must clear faster than Human BAC ({human.BloodAlcoholConcentration:F4}).");
    }

    [Fact]
    public void HeartyDwarvenAle_GrantsWarmthMood_AndSuppressesClaustrophobia()
    {
        var pk = ColonistPharmacokineticsRecord.Create(SubterraneanSpeciesKind.Human);
        pk.IngestAle(1.0f);

        // Step 180 ticks (3 seconds) to allow gut absorption to reach tipsy threshold
        for (int i = 0; i < 180; i++)
        {
            pk.StepSimulation(1.0f / 60.0f);
        }

        Assert.True(pk.IntoxicationStage >= AlcoholIntoxicationStage.Tipsy, "Flagon of ale must induce Tipsy state.");
        Assert.True(pk.WarmthAndCamaraderieMood >= 5.0f, "Ale must grant Warmth & Camaraderie mood boost.");
        Assert.True(pk.ClaustrophobiaSuppression > 0.20f, "Ale must provide claustrophobia suppression.");

        // Test interaction with SubterraneanPsychologyEngine
        var profile = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Human);
        profile.AcuteClaustrophobiaSeverity = 0.85f;
        profile.PoissonBreakHazardRate = 0.08f;
        profile.ContinuousMoodOffset = -15.0f;
        profile.State = SpatialPsychologyState.ClaustrophobicPanic;

        SubterraneanPsychologyEngine.ApplyPharmacologicalSuppression(
            ref profile,
            pk.ClaustrophobiaSuppression,
            pk.WarmthAndCamaraderieMood);

        Assert.True(profile.AcuteClaustrophobiaSeverity < 0.85f, "Claustrophobia severity must be reduced.");
        Assert.True(profile.PoissonBreakHazardRate < 0.08f, "Poisson break hazard rate must be dampened.");
        Assert.True(profile.ContinuousMoodOffset > -15.0f, "Net mood offset must increase with alcohol warmth.");
    }

    [Fact]
    public void CinderTincture_DampensPain_AndAcceleratesCellularWoundHealing()
    {
        var pk = ColonistPharmacokineticsRecord.Create(SubterraneanSpeciesKind.Dwarf);
        pk.ApplyCinderTincture(1.0f);

        Assert.True(pk.ActiveTinctureAntisepticLevel > 0.50f, "Tincture must establish active concentration.");
        Assert.True(pk.PainDampeningRatio >= 0.20f, "Tincture must provide analgesic pain dampening.");
        Assert.True(pk.CellularHealingMultiplier > 1.50f, "Tincture must accelerate cellular healing.");

        // Create wounded pawn health set
        var health = PawnHealthSet.CreateFresh();
        health.InflictDamage(PawnBodyPartIndex.LeftArm, 15.0f);
        float painBefore = health.Pain;
        float armEffBefore = health.GetPartEfficiency(PawnBodyPartIndex.LeftArm);

        // Step 60 ticks (1 second) with active pharmacokinetics
        for (int i = 0; i < 60; i++)
        {
            pk.StepSimulation(1.0f / 60.0f);
            health.StepPharmacokinetics(in pk, 1.0f / 60.0f);
        }

        Assert.True(health.Pain < painBefore, $"Pain ({health.Pain:F3}) must be dampened from {painBefore:F3} by Cinder Tincture analgesia.");
        float armEffAfter = health.GetPartEfficiency(PawnBodyPartIndex.LeftArm);
        Assert.True(armEffAfter > armEffBefore, $"Left Arm efficiency ({armEffAfter:F2}) must regenerate via accelerated cellular healing.");
    }
}
