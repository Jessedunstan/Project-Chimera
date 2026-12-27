using System;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Xunit;

namespace Chimera.Tests.Anatomy;

public sealed class VisceralIntimidationTests
{
    private static readonly AnatomicalCombatSettings Settings = AnatomicalCombatSettings.FromBank(new ContinuousParameterBank());

    [Fact]
    public void EvaluateVisceralIntimidation_SeveredLimbProducesHigherSeverityThanMinorGraze()
    {
        // 1. Live combat strike comparison on the same external severable limb seed.
        var minorGraze = new StrikerGeometry(massKg: 0.2f, velocityMs: 2.0f, contactAreaMm2: 1200.0f, sharpnessRatio: 0.02f);
        var heavyCleaver = new StrikerGeometry(massKg: 40.0f, velocityMs: 22.0f, contactAreaMm2: 20.0f, sharpnessRatio: 3.5f);

        ulong matchingSeed = ulong.MaxValue;
        for (ulong seed = 0; seed < 2000; seed++)
        {
            var probeHealth = PawnHealthSet.CreateFresh();
            var probeAnatomy = new HumanoidCombatAnatomy();
            AnatomicalStrikeReport probeReport = AnatomicalCombatResolver.ResolveStrike(
                in heavyCleaver,
                seed,
                in Settings,
                probeAnatomy,
                ref probeHealth);

            if (probeReport.Severed && !probeReport.VictimDied)
            {
                matchingSeed = seed;
                break;
            }
        }

        Assert.NotEqual(ulong.MaxValue, matchingSeed);

        var grazeHealth = PawnHealthSet.CreateFresh();
        var grazeAnatomy = new HumanoidCombatAnatomy();
        AnatomicalStrikeReport grazeReport = AnatomicalCombatResolver.ResolveStrike(
            in minorGraze,
            matchingSeed,
            in Settings,
            grazeAnatomy,
            ref grazeHealth);

        var severHealth = PawnHealthSet.CreateFresh();
        var severAnatomy = new HumanoidCombatAnatomy();
        AnatomicalStrikeReport severReport = AnatomicalCombatResolver.ResolveStrike(
            in heavyCleaver,
            matchingSeed,
            in Settings,
            severAnatomy,
            ref severHealth);

        Assert.Equal(grazeReport.Part, severReport.Part);
        Assert.True(severReport.Severed);
        Assert.False(grazeReport.Severed);

        Vector3 strikePos = new(12f, 2f, -4f);
        VisceralIntimidationEvent grazeEvent = AnatomicalCombatResolver.EvaluateVisceralIntimidation(
            strikerEntityId: 1UL,
            victimEntityId: 2UL,
            in grazeReport,
            in grazeAnatomy.GetPart(grazeReport.Part),
            strikePos,
            in Settings);

        VisceralIntimidationEvent severEvent = AnatomicalCombatResolver.EvaluateVisceralIntimidation(
            strikerEntityId: 1UL,
            victimEntityId: 2UL,
            in severReport,
            in severAnatomy.GetPart(severReport.Part),
            strikePos,
            in Settings);

        Assert.True(severEvent.HasIntimidation);
        Assert.True(severEvent.IsSevered);
        Assert.True(severEvent.SeveredLimbMassKg > 0.0f);
        Assert.False(grazeEvent.IsSevered);
        Assert.Equal(0.0f, grazeEvent.SeveredLimbMassKg);
        Assert.True(
            severEvent.IntimidationIntensity01 > grazeEvent.IntimidationIntensity01,
            $"Expected severed intimidation ({severEvent.IntimidationIntensity01}) > graze ({grazeEvent.IntimidationIntensity01}).");
        Assert.True(severEvent.WoundSeverity01 > grazeEvent.WoundSeverity01);

        // 2. Controlled isolation on LeftArm: shallow skin graze vs clean amputation.
        var armAnatomyGraze = new HumanoidCombatAnatomy();
        var armGrazeReport = new AnatomicalStrikeReport(
            Part: PawnBodyPartIndex.LeftArm,
            DeepestLayer: 0,
            BoneFractured: false,
            Severed: false,
            PartDestroyed: false,
            DamageApplied: 2.0f,
            BleedRateAddedMlPerTick: 0.02f,
            VictimDied: false);

        var armAnatomySever = new HumanoidCombatAnatomy();
        ref DfBodyPartAnatomy armPart = ref armAnatomySever.GetPart(PawnBodyPartIndex.LeftArm);
        armPart.IsAmputated = true;
        var armSeverReport = new AnatomicalStrikeReport(
            Part: PawnBodyPartIndex.LeftArm,
            DeepestLayer: 3,
            BoneFractured: true,
            Severed: true,
            PartDestroyed: true,
            DamageApplied: 60.0f,
            BleedRateAddedMlPerTick: 1.5f,
            VictimDied: false);

        VisceralIntimidationEvent ctrlGraze = AnatomicalCombatResolver.EvaluateVisceralIntimidation(
            10UL, 20UL, in armGrazeReport, in armAnatomyGraze.GetPart(PawnBodyPartIndex.LeftArm), Vector3.Zero, in Settings);
        VisceralIntimidationEvent ctrlSever = AnatomicalCombatResolver.EvaluateVisceralIntimidation(
            10UL, 20UL, in armSeverReport, in armPart, Vector3.Zero, in Settings);

        Assert.True(ctrlSever.IsSevered);
        Assert.True(ctrlSever.SeveredLimbMassKg > 0.0f);
        Assert.True(ctrlSever.WoundSeverity01 > ctrlGraze.WoundSeverity01);
        Assert.True(ctrlSever.IntimidationIntensity01 > ctrlGraze.IntimidationIntensity01);
    }

    [Fact]
    public void EvaluateWitnessVisceralDelta_LineOfSightAndInverseSquareProximityFalloffModulateFearAndMorale()
    {
        var severAnatomy = new HumanoidCombatAnatomy();
        ref DfBodyPartAnatomy armPart = ref severAnatomy.GetPart(PawnBodyPartIndex.LeftArm);
        armPart.IsAmputated = true;

        var severReport = new AnatomicalStrikeReport(
            Part: PawnBodyPartIndex.LeftArm,
            DeepestLayer: 3,
            BoneFractured: true,
            Severed: true,
            PartDestroyed: true,
            DamageApplied: 75.0f,
            BleedRateAddedMlPerTick: 2.0f,
            VictimDied: false);

        VisceralIntimidationEvent intimidation = AnatomicalCombatResolver.EvaluateVisceralIntimidation(
            strikerEntityId: 100UL,
            victimEntityId: 200UL,
            in severReport,
            in armPart,
            strikeWorldPosition: Vector3.Zero,
            in Settings);

        Assert.True(intimidation.HasIntimidation);
        Assert.True(intimidation.RadiusMeters > 3.0f);

        // Blocked line-of-sight yields zero fear/morale delta even at close range.
        bool blockedSeen = AnatomicalCombatResolver.EvaluateWitnessVisceralDelta(
            in intimidation,
            witnessPosition: new Vector3(1.5f, 0f, 0f),
            hasLineOfSight: false,
            witnessAggression01: 0.2f,
            witnessFearResistance01: 0.1f,
            out float blockedFear,
            out float blockedMorale,
            out float blockedPressure);

        Assert.False(blockedSeen);
        Assert.Equal(0.0f, blockedFear);
        Assert.Equal(0.0f, blockedMorale);
        Assert.Equal(0.0f, blockedPressure);

        // Outside witness radius yields zero delta even with line-of-sight.
        bool outOfRange = AnatomicalCombatResolver.EvaluateWitnessVisceralDelta(
            in intimidation,
            witnessPosition: new Vector3(intimidation.RadiusMeters + 1.0f, 0f, 0f),
            hasLineOfSight: true,
            witnessAggression01: 0.0f,
            witnessFearResistance01: 0.0f,
            out float oobFear,
            out float oobMorale,
            out float oobPressure);

        Assert.False(outOfRange);
        Assert.Equal(0.0f, oobFear);
        Assert.Equal(0.0f, oobMorale);
        Assert.Equal(0.0f, oobPressure);

        // Inverse-square proximity falloff across d1 < d2 < d3 inside RadiusMeters.
        float r = intimidation.RadiusMeters;
        float d1 = r * 0.15f;
        float d2 = r * 0.45f;
        float d3 = r * 0.80f;

        Assert.True(AnatomicalCombatResolver.EvaluateWitnessVisceralDelta(
            in intimidation, new Vector3(d1, 0f, 0f), true, 0.0f, 0.0f,
            out float fear1, out float morale1, out float pressure1));
        Assert.True(AnatomicalCombatResolver.EvaluateWitnessVisceralDelta(
            in intimidation, new Vector3(d2, 0f, 0f), true, 0.0f, 0.0f,
            out float fear2, out float morale2, out float pressure2));
        Assert.True(AnatomicalCombatResolver.EvaluateWitnessVisceralDelta(
            in intimidation, new Vector3(d3, 0f, 0f), true, 0.0f, 0.0f,
            out float fear3, out float morale3, out float pressure3));

        Assert.True(pressure1 > pressure2 && pressure2 > pressure3 && pressure3 > 0.0f);
        Assert.True(fear1 > fear2 && fear2 > fear3 && fear3 > 0.0f);
        Assert.True(morale1 < morale2 && morale2 < morale3 && morale3 < 0.0f);

        // Verify exact quadratic proximity curve (1 - d/R)^2 when resistance = 0.
        float expected1 = Math.Clamp(intimidation.IntimidationIntensity01 * MathF.Pow(1.0f - (d1 / r), 2.0f), 0.0f, 1.0f);
        float expected2 = Math.Clamp(intimidation.IntimidationIntensity01 * MathF.Pow(1.0f - (d2 / r), 2.0f), 0.0f, 1.0f);
        Assert.Equal(expected1, pressure1, 4);
        Assert.Equal(expected2, pressure2, 4);

        // Verify resistance reduces fearDelta and aggression mitigates negative moraleDelta.
        Assert.True(AnatomicalCombatResolver.EvaluateWitnessVisceralDelta(
            in intimidation, new Vector3(d1, 0f, 0f), true, 0.9f, 0.85f,
            out float braveFear, out float braveMorale, out float bravePressure));
        Assert.True(bravePressure < pressure1);
        Assert.True(braveFear < fear1);
        Assert.True(braveMorale > morale1, "Higher aggression + resistance must yield a less negative morale delta.");
    }

    [Fact]
    public void VisceralIntimidation_RepeatedEvaluations_ZeroSteadyStateGcAndZeroNaNs()
    {
        var anatomy = new HumanoidCombatAnatomy();
        ref DfBodyPartAnatomy armPart = ref anatomy.GetPart(PawnBodyPartIndex.RightArm);
        armPart.IsAmputated = true;

        var report = new AnatomicalStrikeReport(
            Part: PawnBodyPartIndex.RightArm,
            DeepestLayer: 3,
            BoneFractured: true,
            Severed: true,
            PartDestroyed: true,
            DamageApplied: 65.0f,
            BleedRateAddedMlPerTick: 1.8f,
            VictimDied: false);

        Vector3 strikePos = new(4f, 1f, 8f);

        // Warm up JIT
        for (int i = 0; i < 100; i++)
        {
            VisceralIntimidationEvent ev = AnatomicalCombatResolver.EvaluateVisceralIntimidation(
                1UL, 2UL, in report, in armPart, strikePos, in Settings);
            _ = AnatomicalCombatResolver.EvaluateWitnessVisceralDelta(
                in ev, new Vector3(4f + (i % 10), 1f, 8f), true, 0.3f, 0.2f,
                out _, out _, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 2000; i++)
        {
            VisceralIntimidationEvent ev = AnatomicalCombatResolver.EvaluateVisceralIntimidation(
                1UL, 2UL, in report, in armPart, strikePos, in Settings);
            bool affected = AnatomicalCombatResolver.EvaluateWitnessVisceralDelta(
                in ev,
                new Vector3(4f + (i % 12) * 0.5f, 1f, 8f + (i % 5) * 0.25f),
                hasLineOfSight: (i & 3) != 0,
                witnessAggression01: (i % 10) * 0.1f,
                witnessFearResistance01: (i % 7) * 0.1f,
                out float fearDelta,
                out float moraleDelta,
                out float pressure01);

            Assert.False(float.IsNaN(ev.IntimidationIntensity01) || float.IsInfinity(ev.IntimidationIntensity01));
            Assert.False(float.IsNaN(fearDelta) || float.IsInfinity(fearDelta));
            Assert.False(float.IsNaN(moraleDelta) || float.IsInfinity(moraleDelta));
            Assert.False(float.IsNaN(pressure01) || float.IsInfinity(pressure01));
            if (affected)
            {
                Assert.True(pressure01 > 0.0f);
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
