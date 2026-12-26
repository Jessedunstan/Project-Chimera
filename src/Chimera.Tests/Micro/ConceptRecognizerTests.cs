using System;
using Chimera.Core.Micro.Perception;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class ConceptRecognizerTests
{
    [Fact]
    public void RegisteredScripts_ContainsAtLeast50ScriptsAcrossAllActiveConcepts()
    {
        ReadOnlySpan<MicroScriptDef> scripts = ConceptRecognizerEngine.RegisteredScripts;
        Assert.True(scripts.Length >= 50, $"Expected >= 50 scripts, found {scripts.Length}");
        Assert.Equal(scripts.Length, ConceptRecognizerEngine.ScriptCount);

        uint seenConceptMask = 0;
        for (int i = 0; i < scripts.Length; i++)
        {
            MicroScriptDef def = scripts[i];
            Assert.NotEqual(ConceptKind.None, def.Concept);
            Assert.True(def.ScriptId > 0);
            Assert.InRange(def.DataPointsRequired, 1, 8);
            Assert.InRange(def.BasePriority, 0.0f, 1.0f);
            Assert.InRange(def.BaseThreatLevel01, 0.0f, 1.0f);
            seenConceptMask |= 1U << (int)def.Concept;

            for (int j = i + 1; j < scripts.Length; j++)
            {
                Assert.NotEqual(def.ScriptId, scripts[j].ScriptId);
            }
        }

        foreach (ConceptKind kind in Enum.GetValues<ConceptKind>())
        {
            if (kind == ConceptKind.None)
                continue;

            Assert.True(
                (seenConceptMask & (1U << (int)kind)) != 0,
                $"ConceptKind.{kind} has no registered MicroScriptDef.");
        }
    }

    [Fact]
    public void EvaluateGlance_1000Ticks_AllocatesZeroBytesAndRespectsMaxConcurrentBudget()
    {
        var scheduler = new ConceptScheduler(maxConcurrentScripts: 8);
        var tightScheduler = new ConceptScheduler(maxConcurrentScripts: 3);

        var input = new ConceptObservationInput
        {
            Motion01 = 0.45f,
            BlinkRateHz = 0.25f,
            FaceVisible01 = 0.70f,
            SkinToneRatio = 0.35f,
            Verticality01 = 0.75f,
            LeafGreenRatio = 0.40f,
            WindowRect01 = 0.65f,
            HandObjectGlint01 = 0.80f,
            FlameFlicker01 = 0.60f,
            WaterSpecular01 = 0.45f,
            CrowdDensity01 = 0.55f,
            DistanceMeters = 18.0f,
            SecondsUnmoving = 0.0f
        };

        // Warmup JIT
        ConceptGlanceResult warmup = scheduler.EvaluateGlance(in input);
        Assert.InRange(warmup.ScriptsExecutedCount, 1, 8);
        ConceptGlanceResult tightWarmup = tightScheduler.EvaluateGlance(in input);
        Assert.InRange(tightWarmup.ScriptsExecutedCount, 1, 3);

        long before = GC.GetAllocatedBytesForCurrentThread();
        int maxObserved = 0;
        int tightMaxObserved = 0;

        for (int i = 0; i < 1000; i++)
        {
            ConceptObservationInput tickInput = input;
            tickInput.Motion01 = 0.30f + (i % 5) * 0.1f;

            ConceptGlanceResult res = scheduler.EvaluateGlance(in tickInput);
            if (res.ScriptsExecutedCount > maxObserved)
                maxObserved = res.ScriptsExecutedCount;

            ConceptGlanceResult tightRes = tightScheduler.EvaluateGlance(in tickInput);
            if (tightRes.ScriptsExecutedCount > tightMaxObserved)
                tightMaxObserved = tightRes.ScriptsExecutedCount;
        }

        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.InRange(maxObserved, 1, 8);
        Assert.InRange(tightMaxObserved, 1, 3);
    }

    [Fact]
    public void EvaluateGlance_FaceVisible_InfersConnectedBodyModelEvenWhenBodyOccluded()
    {
        var scheduler = new ConceptScheduler(maxConcurrentScripts: 8);
        var occludedBodyInput = new ConceptObservationInput
        {
            FaceVisible01 = 0.78f,
            SkinToneRatio = 0.25f,
            Verticality01 = 0.0f, // Body occluded behind wall/cover
            Motion01 = 0.05f,
            BlinkRateHz = 0.20f,
            DistanceMeters = 6.0f
        };

        ConceptGlanceResult result = scheduler.EvaluateGlance(in occludedBodyInput);

        Assert.True(result.HasConcept(ConceptKind.Face));
        Assert.True(result.InferredBodyModel);
        Assert.False(result.IsAssumedDead);
    }

    [Fact]
    public void EvaluateGlance_UnblinkingAndUnmovingOver6Seconds_InfersDeadBody()
    {
        var scheduler = new ConceptScheduler(maxConcurrentScripts: 8);
        var corpseInput = new ConceptObservationInput
        {
            BlinkRateHz = 0.01f,
            Motion01 = 0.005f,
            SecondsUnmoving = 7.5f,
            SkinToneRatio = 0.30f,
            DistanceMeters = 8.0f
        };

        ConceptGlanceResult result = scheduler.EvaluateGlance(in corpseInput);

        Assert.True(result.HasConcept(ConceptKind.DeadBody));
        Assert.True(result.IsAssumedDead);
        Assert.True(result.InferredBodyModel);
    }

    [Fact]
    public void EvaluateGlance_HouseAndWindowMotion_ZoomsIntoWavingAndHeldWeaponThreat()
    {
        var scheduler = new ConceptScheduler(maxConcurrentScripts: 8);

        var unarmedWindowInput = new ConceptObservationInput
        {
            Verticality01 = 0.72f,
            WindowRect01 = 0.65f,
            Motion01 = 0.45f,
            HandObjectGlint01 = 0.10f,
            DistanceMeters = 20.0f
        };

        ConceptGlanceResult unarmedResult = scheduler.EvaluateGlance(in unarmedWindowInput);
        Assert.True(unarmedResult.HasConcept(ConceptKind.House));
        Assert.True(unarmedResult.HasConcept(ConceptKind.Window));
        Assert.True(unarmedResult.HasConcept(ConceptKind.WavingInWindow));
        Assert.False(unarmedResult.HasConcept(ConceptKind.HeldWeapon));

        var armedWindowInput = unarmedWindowInput;
        armedWindowInput.HandObjectGlint01 = 0.85f;

        ConceptGlanceResult armedResult = scheduler.EvaluateGlance(in armedWindowInput);

        Assert.True(armedResult.HasConcept(ConceptKind.House));
        Assert.True(armedResult.HasConcept(ConceptKind.Window));
        Assert.True(armedResult.HasConcept(ConceptKind.WavingInWindow));
        Assert.True(armedResult.HasConcept(ConceptKind.HeldWeapon));
        Assert.True(armedResult.ThreatLevel01 > unarmedResult.ThreatLevel01);
        Assert.True(armedResult.ThreatLevel01 >= 0.85f);

        // Verify hierarchical execution order: coarse House precedes Window -> WavingInWindow -> HeldWeapon
        ReadOnlySpan<ConceptKind> order = armedResult.GetExecutedConcepts();
        int houseIdx = IndexOfConcept(order, ConceptKind.House);
        int windowIdx = IndexOfConcept(order, ConceptKind.Window);
        int wavingIdx = IndexOfConcept(order, ConceptKind.WavingInWindow);
        int weaponIdx = IndexOfConcept(order, ConceptKind.HeldWeapon);

        Assert.True(houseIdx >= 0 && windowIdx > houseIdx);
        Assert.True(wavingIdx > windowIdx);
        Assert.True(weaponIdx > wavingIdx);
    }

    private static int IndexOfConcept(ReadOnlySpan<ConceptKind> span, ConceptKind target)
    {
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return i;
        }
        return -1;
    }

    [Fact]
    public void ConceptScriptRefiner_ShrinksDataPointsInHostileTrials_RollsBackOnFailureAndLocks()
    {
        var scheduler = new ConceptScheduler(maxConcurrentScripts: 8);
        var refiner = new ConceptScriptRefiner(minSurvivalScore: 0.85f);

        Span<HostileTrialCase> hostileCases = stackalloc HostileTrialCase[3];
        hostileCases[0] = new HostileTrialCase(
            new ConceptObservationInput
            {
                Verticality01 = 0.72f,
                WindowRect01 = 0.65f,
                Motion01 = 0.45f,
                HandObjectGlint01 = 0.85f,
                DistanceMeters = 20.0f
            },
            ConceptKind.HeldWeapon,
            minimumExpectedThreat01: 0.80f,
            expectsInferredBodyModel: true);
        hostileCases[1] = new HostileTrialCase(
            new ConceptObservationInput
            {
                BlinkRateHz = 0.0f,
                Motion01 = 0.0f,
                SecondsUnmoving = 8.0f,
                SkinToneRatio = 0.30f,
                DistanceMeters = 9.0f
            },
            ConceptKind.DeadBody,
            minimumExpectedThreat01: 0.20f,
            expectsInferredBodyModel: true,
            expectsAssumedDead: true);
        hostileCases[2] = new HostileTrialCase(
            new ConceptObservationInput
            {
                FlameFlicker01 = 0.85f,
                DistanceMeters = 10.0f
            },
            ConceptKind.FireHazard,
            minimumExpectedThreat01: 0.60f);

        // Warmup
        var warmupRefiner = new ConceptScriptRefiner(0.85f);
        warmupRefiner.RefineUntilLocked(in scheduler, hostileCases);

        long before = GC.GetAllocatedBytesForCurrentThread();
        refiner.RefineUntilLocked(in scheduler, hostileCases);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.True(refiner.IsLocked);
        Assert.Equal(3, refiner.LockedDataPoints);
        Assert.Equal(3, refiner.CurrentDataPoints);
        Assert.True(refiner.LastSurvivalScore < refiner.MinSurvivalScore);
        Assert.Equal(5, refiner.TrialCount); // 8, 6, 4, 3 pass; 2 fails -> rolls back to 3

        // Direct step-by-step rollback verification
        var manualRefiner = new ConceptScriptRefiner(minSurvivalScore: 0.85f);
        Assert.Equal(8, manualRefiner.CurrentDataPoints);
        Assert.True(manualRefiner.StepTrial(0.95f)); // 8 -> 6
        Assert.Equal(6, manualRefiner.CurrentDataPoints);
        Assert.True(manualRefiner.StepTrial(0.92f)); // 6 -> 4
        Assert.Equal(4, manualRefiner.CurrentDataPoints);
        Assert.False(manualRefiner.StepTrial(0.60f)); // 4 fails -> rolls back to 6 and locks
        Assert.True(manualRefiner.IsLocked);
        Assert.Equal(6, manualRefiner.LockedDataPoints);
        Assert.Equal(6, manualRefiner.CurrentDataPoints);
    }
}
