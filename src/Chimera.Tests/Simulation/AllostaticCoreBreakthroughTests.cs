using System;
using System.Numerics;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Logistics;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Psychology;
using Chimera.Core.Simulation;
using Xunit;

namespace Chimera.Tests.Simulation;

/// <summary>
/// Independent Invariant VI behavioral + 0B steady-state GC test suite for Project Chimera's
/// Milestone 1 Allostatic Core breakthrough subsystems:
/// <see cref="CausalFluxBus"/>, <see cref="AllostaticPriority"/>, <see cref="BotMultiHorizonRingBuffer"/>,
/// <see cref="AllostaticLoadVector"/>, <see cref="SomaticLatentPolicy"/>, and their closed-loop
/// <see cref="ChimeraObservatoryEngine"/> wiring.
/// </summary>
public sealed class AllostaticCoreBreakthroughTests
{
    [Fact]
    public void CausalFluxBus_BoundedCapacity256RingOverwrite_EvictsOldestAndPreservesRecent()
    {
        var bus = new CausalFluxBus();
        Assert.Equal(256, CausalFluxBus.Capacity);

        // Invalid quanta must be silently rejected without mutating ring state.
        bus.Emit(CausalFluxQuantum.Create(Vector3.Zero, 1.0f, 5.0f, 1UL, CausalFluxKind.None));
        bus.Emit(CausalFluxQuantum.Create(Vector3.Zero, 0.0f, 5.0f, 1UL, CausalFluxKind.Thermal));
        bus.Emit(CausalFluxQuantum.Create(Vector3.Zero, float.NaN, 5.0f, 1UL, CausalFluxKind.Thermal));
        bus.Emit(CausalFluxQuantum.Create(Vector3.Zero, 1.0f, -1.0f, 1UL, CausalFluxKind.Thermal));
        bus.Emit(CausalFluxQuantum.Create(new Vector3(float.PositiveInfinity, 0f, 0f), 1.0f, 5.0f, 1UL, CausalFluxKind.Thermal));
        Assert.Equal(0, bus.ActiveCount);
        Assert.Equal(0UL, bus.TotalEmittedCount);

        // Emit 300 spatially separated quanta so slots 0..43 are overwritten by 256..299.
        const int totalEmits = 300;
        for (int i = 0; i < totalEmits; i++)
        {
            var pos = new Vector3(i * 100.0f, 0.0f, 0.0f);
            bus.Emit(CausalFluxQuantum.Create(
                pos,
                magnitude: 1.0f + i * 0.01f,
                radiusMeters: 10.0f,
                emittedTick: (ulong)(i + 1),
                kind: CausalFluxKind.Thermal,
                sourcePillarId: (byte)(i & 0xFF)));
        }

        Assert.Equal(CausalFluxBus.Capacity, bus.ActiveCount);
        Assert.Equal((ulong)totalEmits, bus.TotalEmittedCount);

        Span<CausalFluxQuantum> recent = stackalloc CausalFluxQuantum[CausalFluxBus.Capacity];
        int copied = bus.CopyRecent(recent);
        Assert.Equal(CausalFluxBus.Capacity, copied);

        // Most-recent-first ordering: index 0 is emit #299 (tick 300), index 255 is emit #44 (tick 45).
        Assert.Equal(300UL, recent[0].EmittedTick);
        Assert.Equal(45UL, recent[CausalFluxBus.Capacity - 1].EmittedTick);

        // Evicted entries (0 and 43) must no longer contribute when sampled at their isolated positions.
        Assert.Equal(0.0f, bus.Sample(new Vector3(0.0f, 0.0f, 0.0f), CausalFluxKind.Thermal, 300UL));
        Assert.Equal(0.0f, bus.Sample(new Vector3(4300.0f, 0.0f, 0.0f), CausalFluxKind.Thermal, 300UL));

        // Retained entries (44 and 299) must remain live in the ring.
        Assert.True(bus.Sample(new Vector3(4400.0f, 0.0f, 0.0f), CausalFluxKind.Thermal, 300UL) > 0.0f);
        Assert.True(bus.Sample(new Vector3(29900.0f, 0.0f, 0.0f), CausalFluxKind.Thermal, 300UL) > 0.0f);
    }

    [Fact]
    public void CausalFluxBus_SpatialFalloffAndDeterministicTickDecay_AreExactAndReproducible()
    {
        var busA = new CausalFluxBus();
        var busB = new CausalFluxBus();

        var sourcePos = new Vector3(10.0f, 0.0f, 10.0f);
        var qSeismic = CausalFluxQuantum.Create(
            sourcePos,
            magnitude: 2.0f,
            radiusMeters: 10.0f,
            emittedTick: 100UL,
            kind: CausalFluxKind.SeismicStrain,
            sourcePillarId: 3);

        busA.Emit(qSeismic);
        busB.Emit(qSeismic);

        // Future emissions (emittedTick > currentTick) must not leak backward in time.
        Assert.Equal(0.0f, busA.Sample(sourcePos, CausalFluxKind.SeismicStrain, 99UL));

        // Linear spatial falloff at emission tick: 1 - (dist / radius).
        Assert.Equal(2.0f, busA.Sample(sourcePos, CausalFluxKind.SeismicStrain, 100UL), 4);
        Assert.Equal(1.0f, busA.Sample(new Vector3(15.0f, 0.0f, 10.0f), CausalFluxKind.SeismicStrain, 100UL), 4);
        Assert.Equal(0.0f, busA.Sample(new Vector3(20.0f, 0.0f, 10.0f), CausalFluxKind.SeismicStrain, 100UL), 4);

        // Exponential tick-stamped decay: exp(-age / halfLife).
        float atHalfLife = busA.Sample(sourcePos, CausalFluxKind.SeismicStrain, 220UL, halfLifeTicks: 120.0f);
        Assert.Equal(2.0f * MathF.Exp(-1.0f), atHalfLife, 4);

        // Dominant kind/position selection across multiple concurrent flux kinds.
        var thermalPos = new Vector3(12.0f, 0.0f, 10.0f);
        var qThermal = CausalFluxQuantum.Create(
            thermalPos,
            magnitude: 5.0f,
            radiusMeters: 10.0f,
            emittedTick: 220UL,
            kind: CausalFluxKind.Thermal,
            sourcePillarId: 1);
        busA.Emit(qThermal);
        busB.Emit(qThermal);

        float totalA = busA.SampleWithDominant(sourcePos, CausalFluxKind.None, 220UL, out var domKindA, out var domPosA);
        float totalB = busB.SampleWithDominant(sourcePos, CausalFluxKind.None, 220UL, out var domKindB, out var domPosB);

        Assert.Equal(totalA, totalB);
        Assert.Equal(CausalFluxKind.Thermal, domKindA);
        Assert.Equal(domKindA, domKindB);
        Assert.Equal(thermalPos, domPosA);
        Assert.Equal(domPosA, domPosB);
        Assert.Equal(busA.SampleAny(sourcePos, 220UL), totalA, 5);
    }

    [Fact]
    public void AllostaticPriority_ContinuousScalingAndSchmittHysteresis_EnforcesMinHoldTicks30()
    {
        Assert.Equal(30, AllostaticPriority.MinHoldTicks);

        // Continuous [0, 1] scaling & NaN/Infinity safety.
        float pZero = AllostaticPriority.ComputePriority01(0.0f, 0.0f, 0.0f);
        float pLow = AllostaticPriority.ComputePriority01(0.15f, 0.25f, 0.10f);
        float pMid = AllostaticPriority.ComputePriority01(0.80f, 0.60f, 0.40f);
        float pHigh = AllostaticPriority.ComputePriority01(4.0f, 1.0f, 1.0f);
        float pNan = AllostaticPriority.ComputePriority01(float.NaN, float.PositiveInfinity, float.NegativeInfinity);

        Assert.Equal(0.0f, pZero);
        Assert.True(pLow > pZero && pLow < pMid && pMid < pHigh);
        Assert.InRange(pHigh, 0.0f, 1.0f);
        Assert.InRange(pNan, 0.0f, 1.0f);

        // CausalFluxBus-backed priority evaluation.
        var bus = new CausalFluxBus();
        var center = new Vector3(32.0f, 12.0f, 32.0f);
        bus.Emit(CausalFluxQuantum.Create(center, 2.5f, 16.0f, 100UL, CausalFluxKind.KineticShockwave));
        float pNear = AllostaticPriority.ComputePriority01(bus, center, 100UL, nearestAgentDistanceMeters: 2.0f, predictionError01: 0.65f);
        float pFar = AllostaticPriority.ComputePriority01(bus, new Vector3(200.0f, 12.0f, 200.0f), 100UL, nearestAgentDistanceMeters: 60.0f, predictionError01: 0.0f);
        Assert.True(pNear >= AllostaticPriority.Promote60HzThreshold);
        Assert.Equal(0.0f, pFar);

        // Schmitt-trigger hysteresis: immediate upward promotion, gated downward demotion (>= 30 ticks).
        var state = AllostaticPriorityState.CreateDefault();
        Assert.Equal(AllostaticPriority.Divisor1Hz, state.RateDivisor);

        // Promote 1Hz -> 4Hz -> 15Hz -> 60Hz immediately.
        int div4 = AllostaticPriority.StepHysteresis(ref state, 0.25f, 1UL);
        Assert.Equal(AllostaticPriority.Divisor4Hz, div4);
        Assert.Equal(0, state.TicksSinceLastPromotion);

        int div15 = AllostaticPriority.StepHysteresis(ref state, 0.50f, 2UL);
        Assert.Equal(AllostaticPriority.Divisor15Hz, div15);
        Assert.Equal(0, state.TicksSinceLastPromotion);

        int div60 = AllostaticPriority.StepHysteresis(ref state, 0.78f, 3UL);
        Assert.Equal(AllostaticPriority.Divisor60Hz, div60);
        Assert.Equal(0, state.TicksSinceLastPromotion);

        // Hold inside hysteresis deadband [0.58, 0.70) past MinHoldTicks: must remain 60Hz.
        for (ulong t = 4UL; t < 40UL; t++)
        {
            int d = AllostaticPriority.StepHysteresis(ref state, 0.62f, t);
            Assert.Equal(AllostaticPriority.Divisor60Hz, d);
        }

        // Re-promote cleanly to reset hold timer, then drop to 0.0f:
        // must stay 60Hz for ticks 1..29 after promotion, and demote on tick 30.
        state = AllostaticPriorityState.CreateDefault();
        Assert.Equal(AllostaticPriority.Divisor60Hz, AllostaticPriority.StepHysteresis(ref state, 0.85f, 100UL));
        Assert.Equal(0, state.TicksSinceLastPromotion);

        for (int hold = 1; hold < AllostaticPriority.MinHoldTicks; hold++)
        {
            int d = AllostaticPriority.StepHysteresis(ref state, 0.0f, 100UL + (ulong)hold);
            Assert.Equal(AllostaticPriority.Divisor60Hz, d);
            Assert.Equal(hold, state.TicksSinceLastPromotion);
        }

        int demotedDiv = AllostaticPriority.StepHysteresis(ref state, 0.0f, 100UL + (ulong)AllostaticPriority.MinHoldTicks);
        Assert.Equal(AllostaticPriority.Divisor1Hz, demotedDiv);

        // Verify ShouldStepThisTick cadence counts across 60 ticks.
        int steps60 = 0, steps15 = 0, steps4 = 0, steps1 = 0;
        var s60 = new AllostaticPriorityState { RateDivisor = AllostaticPriority.Divisor60Hz };
        var s15 = new AllostaticPriorityState { RateDivisor = AllostaticPriority.Divisor15Hz };
        var s4 = new AllostaticPriorityState { RateDivisor = AllostaticPriority.Divisor4Hz };
        var s1 = new AllostaticPriorityState { RateDivisor = AllostaticPriority.Divisor1Hz };
        for (ulong t = 0UL; t < 60UL; t++)
        {
            if (s60.ShouldStepThisTick(t)) steps60++;
            if (s15.ShouldStepThisTick(t)) steps15++;
            if (s4.ShouldStepThisTick(t)) steps4++;
            if (s1.ShouldStepThisTick(t)) steps1++;
        }
        Assert.Equal(60, steps60);
        Assert.Equal(15, steps15);
        Assert.Equal(4, steps4);
        Assert.Equal(1, steps1);
    }

    [Fact]
    public void SomaticLatentPolicy_And_BotMultiHorizonRingBuffer_EmitSpike1sAndAdaptGoals()
    {
        Assert.Equal((byte)8, BotReflectionTrigger.FlagDiscomfortSpike1s);

        var ring = default(BotMultiHorizonRingBuffer);
        ring.Reset();

        var calmSliders = new BotSomaticSliders
        {
            Flow = 0.7f,
            Safety = 0.8f,
            Novelty = 0.5f,
            Energy = 0.7f,
            Openness = 0.5f
        };
        Assert.Equal(0.0f, calmSliders.ComputeDiscomfort(), 5);

        BotReflectionTrigger trigger = default;
        // Pre-60 ticks: even a sudden jump at tick 59 must NOT emit FlagDiscomfortSpike1s (requires TickIndex >= 60).
        for (ulong t = 0UL; t < 59UL; t++)
        {
            ring.RecordTick(new BotHorizonSnapshot
            {
                TickIndex = t,
                Position = new Vector3(t * 0.1f, 10.0f, 0.0f),
                Discomfort = calmSliders.ComputeDiscomfort(),
                Flow = calmSliders.Flow,
                Safety = calmSliders.Safety,
                Novelty = calmSliders.Novelty,
                Energy = calmSliders.Energy,
                Openness = calmSliders.Openness,
                ActiveGoalId = (byte)BotGoalId.ForageOrPatrol
            }, out trigger);
            Assert.Equal(0, trigger.ReasonFlags & BotReflectionTrigger.FlagDiscomfortSpike1s);
        }

        // Tick 59 calm, then Tick 60 sudden discomfort spike -> DeltaDiscomfort1s > 0.25f triggers FlagDiscomfortSpike1s = 8.
        ring.RecordTick(new BotHorizonSnapshot
        {
            TickIndex = 59UL,
            Position = new Vector3(5.9f, 10.0f, 0.0f),
            Discomfort = 0.0f,
            Flow = calmSliders.Flow,
            Safety = calmSliders.Safety,
            Novelty = calmSliders.Novelty,
            Energy = calmSliders.Energy,
            Openness = calmSliders.Openness,
            ActiveGoalId = (byte)BotGoalId.ForageOrPatrol
        }, out trigger);
        Assert.Equal(0, trigger.ReasonFlags & BotReflectionTrigger.FlagDiscomfortSpike1s);

        var spikedSliders = new BotSomaticSliders
        {
            Flow = -0.8f,
            Safety = -0.9f,
            Novelty = -0.4f,
            Energy = -0.6f,
            Openness = -0.5f
        };
        float spikedDiscomfort = spikedSliders.ComputeDiscomfort();
        Assert.True(spikedDiscomfort > 0.25f);

        ring.RecordTick(new BotHorizonSnapshot
        {
            TickIndex = 60UL,
            Position = new Vector3(6.0f, 10.0f, 0.0f),
            Discomfort = spikedDiscomfort,
            Flow = spikedSliders.Flow,
            Safety = spikedSliders.Safety,
            Novelty = spikedSliders.Novelty,
            Energy = spikedSliders.Energy,
            Openness = spikedSliders.Openness,
            ActiveGoalId = (byte)BotGoalId.ForageOrPatrol
        }, out trigger);

        Assert.True(trigger.IsTriggered);
        Assert.Equal(BotReflectionTrigger.FlagDiscomfortSpike1s, (byte)(trigger.ReasonFlags & BotReflectionTrigger.FlagDiscomfortSpike1s));
        Assert.True(trigger.DeltaDiscomfort1s > 0.25f);

        // Verify AllostaticLoadVector normalization & sensitivity to somatic/pharmacokinetic stress.
        var genome = DwarfGenome.CreateDefault(ChimeraObservatoryEngine.DefaultTestSeed);
        var traits = BrainBubbleGenomeTraits.FromGenomeAndTraits(in genome, TraitPsychologyProfile.CreateDefault());
        var calmBrain = BrainBubbleState.CreateDefault(in traits);
        var stressedBrain = calmBrain;
        stressedBrain.Hunger01 = 0.85f;
        stressedBrain.Fatigue01 = 0.70f;
        stressedBrain.Pain01 = 0.82f;
        stressedBrain.Fear01 = 0.75f;
        stressedBrain.Discomfort01 = 0.90f;

        var cleanPk = PawnAlchemicalState.CreateClean();
        var withdrawalPk = cleanPk;
        withdrawalPk.Substance = FantasySubstanceKind.BerserkerDraught;
        withdrawalPk.Tolerance = 0.70f;
        withdrawalPk.AddictionSeverity = 0.65f;
        withdrawalPk.WithdrawalProgress = 0.80f;

        var calmLoad = AllostaticLoadVector.FromBotState(in calmBrain, daylight01: 0.9f, heat01: 0.0f, pressure01: 0.0f);
        var acuteLoad = AllostaticLoadVector.FromBotAndAlchemical(in stressedBrain, in withdrawalPk, daylight01: 0.05f, heat01: 0.85f, pressure01: 0.70f);

        var somaticTensor = ColonistSomaticTensor.CreateHealthy();
        somaticTensor.Hunger = 0.92f;
        somaticTensor.Thirst = 0.88f;
        var unifiedLoad = AllostaticLoadVector.FromUnifiedState(in calmBrain, in somaticTensor, in cleanPk, daylight01: 0.8f, heat01: 0.0f, pressure01: 0.0f);

        Assert.InRange(calmLoad.TotalLoad01, 0.0f, 1.0f);
        Assert.InRange(acuteLoad.TotalLoad01, 0.0f, 1.0f);
        Assert.True(acuteLoad.TotalLoad01 > calmLoad.TotalLoad01 + 0.40f);
        Assert.True(acuteLoad.PharmacokineticLoad01 > 0.75f);
        Assert.True(unifiedLoad.MetabolicLoad01 >= 0.85f);

        // Evaluate SomaticLatentPolicy on the acute spike + CausalFluxBus hazard cue.
        var fluxBus = new CausalFluxBus();
        var botPos = new Vector3(6.0f, 10.0f, 0.0f);
        fluxBus.Emit(CausalFluxQuantum.Create(
            new Vector3(11.0f, 10.0f, 0.0f),
            magnitude: 2.0f,
            radiusMeters: 12.0f,
            emittedTick: 60UL,
            kind: CausalFluxKind.Thermal,
            sourcePillarId: 1));

        var policy = SomaticLatentPolicy.CreateDefault();
        var distilled = DistilledPolicyWeights.CreateDefault();
        float initialCaution = policy.CautionBias01;
        float safetyBefore = spikedSliders.Safety;

        var eval = policy.EvaluateAndAdapt(
            currentTick: 60UL,
            botPos: botPos,
            ref spikedSliders,
            in ring,
            in trigger,
            in acuteLoad,
            fluxBus,
            ref distilled,
            heat01: 0.85f,
            pressure01: 0.70f);

        Assert.Equal((byte)1, eval.AdaptedPolicy);
        Assert.Equal((ushort)1, policy.AdaptationCount);
        Assert.Equal(
            BotReflectionTrigger.FlagDiscomfortSpike1s,
            (byte)(policy.LastTriggerFlags & BotReflectionTrigger.FlagDiscomfortSpike1s));
        Assert.True(policy.CautionBias01 > initialCaution);
        Assert.True(spikedSliders.Safety < safetyBefore);
        Assert.Equal(BotGoalId.FleeHazard, eval.Goal);
        Assert.Equal(BotGoalId.FleeHazard, policy.ActiveGoal);
        Assert.Equal((byte)1, eval.EmitBioElectricAlarm);
        Assert.True(eval.BioElectricAlarmMagnitude > 0.25f);
        Assert.True(eval.DominantFluxDirection.X > 0.9f);
        Assert.Equal(1u, distilled.ObservedSamples);

        // Verify distinct BotGoalId adaptations across metabolic, circadian, social, and investigative regimes.
        BotReflectionTrigger noTrigger = default;
        var hungerBrain = calmBrain;
        hungerBrain.Hunger01 = 0.98f;
        var hungerLoad = AllostaticLoadVector.FromBotState(in hungerBrain, daylight01: 0.85f, heat01: 0.0f, pressure01: 0.0f);
        var seekFoodEval = policy.EvaluateAndAdaptReadOnly(70UL, botPos, in calmSliders, in ring, in noTrigger, in hungerLoad, null, ref distilled);
        Assert.Equal(BotGoalId.SeekFood, seekFoodEval.Goal);

        var sleepEval = policy.EvaluateAndAdaptReadOnly(71UL, botPos, in calmSliders, in ring, in noTrigger, in calmLoad, null, ref distilled, isSleepingInBed: true);
        Assert.Equal(BotGoalId.IdleSleep, sleepEval.Goal);

        var bioBus = new CausalFluxBus();
        bioBus.Emit(CausalFluxQuantum.Create(new Vector3(8.0f, 10.0f, 0.0f), magnitude: 0.8f, radiusMeters: 10.0f, emittedTick: 72UL, kind: CausalFluxKind.BioElectricSomatic));
        var socialPolicy = SomaticLatentPolicy.CreateDefault();
        socialPolicy.SocialAffinityBias01 = 0.90f;
        var socialEval = socialPolicy.EvaluateAndAdaptReadOnly(72UL, botPos, in calmSliders, in ring, in noTrigger, in calmLoad, bioBus, ref distilled, nearPeer: true);
        Assert.Equal(BotGoalId.SocializeOrTeach, socialEval.Goal);

        var stagnantTrigger = new BotReflectionTrigger
        {
            ReasonFlags = BotReflectionTrigger.FlagStagnation1m,
            Triggered = 1,
            DeltaPos1m = 0.25f
        };
        var explorePolicy = SomaticLatentPolicy.CreateDefault();
        explorePolicy.ExplorationBias01 = 0.90f;
        var mildBus = new CausalFluxBus();
        mildBus.Emit(CausalFluxQuantum.Create(new Vector3(10.0f, 10.0f, 0.0f), magnitude: 0.45f, radiusMeters: 10.0f, emittedTick: 73UL, kind: CausalFluxKind.Thermal));
        var exploreEval = explorePolicy.EvaluateAndAdapt(73UL, botPos, ref calmSliders, in ring, in stagnantTrigger, in calmLoad, mildBus, ref distilled);
        Assert.Equal(BotGoalId.InvestigateFlux, exploreEval.Goal);
        Assert.True(explorePolicy.ExplorationBias01 > 0.90f);
    }

    [Fact]
    public void ObservatoryEngine_ClosedLoopBotReflectionTrigger_AdaptsSomaticPolicyAndEmitsBioElectricFlux()
    {
        var obs = new ChimeraObservatoryEngine(ChimeraObservatoryEngine.DefaultTestSeed, anchorX: 16, anchorZ: 16, initialBots: 4);

        // Build full 1-second (60+ tick) baseline horizons before inducing acute shockwave hazard.
        obs.StepTicks(65);
        Assert.Equal(65UL, obs.CurrentTick);

        var bots = new ObservatoryBotSnapshot[obs.ActiveBotCount];
        int botCount = obs.CopyBotSnapshots(bots);
        Assert.Equal(4, botCount);

        var baselineAdaptations = new ushort[botCount];
        var baselineCaution = new float[botCount];
        for (int i = 0; i < botCount; i++)
        {
            Assert.True(obs.TryGetBotSomaticPolicy(i, out var p, out _));
            baselineAdaptations[i] = p.AdaptationCount;
            baselineCaution[i] = p.CautionBias01;
        }

        // Induce acute local hazard directly at Bot #0's position.
        Vector3 targetPos = bots[0].Position;
        obs.TriggerBlast(targetPos.X, targetPos.Z, peakOverpressurePa: 8500.0f);

        bool sawSpike1s = false;
        bool sawPolicyAdapted = false;
        bool sawBioElectricFlux = false;
        bool sawFleeHazard = false;

        Span<CausalFluxQuantum> recentFlux = stackalloc CausalFluxQuantum[64];

        for (int step = 0; step < 20; step++)
        {
            obs.StepTicks(1);

            for (int i = 0; i < botCount; i++)
            {
                if (obs.TryGetBotHorizons(i, out _, out _, out _, out _, out var trig) &&
                    (trig.ReasonFlags & BotReflectionTrigger.FlagDiscomfortSpike1s) != 0 &&
                    trig.DeltaDiscomfort1s > 0.25f)
                {
                    sawSpike1s = true;
                }

                if (obs.TryGetBotSomaticPolicy(i, out var pol, out var goal))
                {
                    if (pol.AdaptationCount > baselineAdaptations[i] &&
                        pol.LastReflectionTick >= 65UL &&
                        pol.CautionBias01 > baselineCaution[i])
                    {
                        sawPolicyAdapted = true;
                    }
                    if (goal == BotGoalId.FleeHazard)
                    {
                        sawFleeHazard = true;
                    }
                    if (pol.LastBioElectricEmitTick >= 65UL)
                    {
                        int copied = obs.FluxBus.CopyRecent(recentFlux);
                        for (int k = 0; k < copied; k++)
                        {
                            if (recentFlux[k].Kind == CausalFluxKind.BioElectricSomatic &&
                                recentFlux[k].EmittedTick >= 65UL &&
                                recentFlux[k].Magnitude > 0.0f)
                            {
                                sawBioElectricFlux = true;
                                break;
                            }
                        }
                    }
                }
            }

            if (sawSpike1s && sawPolicyAdapted && sawBioElectricFlux && sawFleeHazard)
            {
                break;
            }
        }

        Assert.True(sawSpike1s, "Acute blast hazard must trigger BotReflectionTrigger.FlagDiscomfortSpike1s (8).");
        Assert.True(sawPolicyAdapted, "Discomfort spike must adapt TryGetBotSomaticPolicy (AdaptationCount & CautionBias01).");
        Assert.True(sawFleeHazard, "Adapted SomaticLatentPolicy must select BotGoalId.FleeHazard under acute blast stress.");
        Assert.True(sawBioElectricFlux, "Adapted SomaticLatentPolicy must emit CausalFluxKind.BioElectricSomatic into FluxBus.");
        Assert.True(obs.FluxBus.Sample(targetPos, CausalFluxKind.BioElectricSomatic, obs.CurrentTick) > 0.0f);
    }

    [Fact]
    public void AllostaticCoreAndObservatoryEngine_SteadyState1000Ticks_ZeroByteGcAllocation()
    {
        // 1. Standalone Allostatic Core Loop (CausalFluxBus + AllostaticPriority + BotMultiHorizonRingBuffer + SomaticLatentPolicy)
        var bus = new CausalFluxBus();
        var priorityState = AllostaticPriorityState.CreateDefault();
        var ring = default(BotMultiHorizonRingBuffer);
        ring.Reset();
        var policy = SomaticLatentPolicy.CreateDefault();
        var distilled = DistilledPolicyWeights.CreateDefault();
        var sliders = new BotSomaticSliders { Flow = 0.5f, Safety = 0.6f, Novelty = 0.4f, Energy = 0.7f, Openness = 0.5f };
        var genome = DwarfGenome.CreateDefault(ChimeraObservatoryEngine.DefaultTestSeed);
        var traits = BrainBubbleGenomeTraits.FromGenomeAndTraits(in genome, TraitPsychologyProfile.CreateDefault());
        var brain = BrainBubbleState.CreateDefault(in traits);
        var pk = PawnAlchemicalState.CreateClean();
        var botPos = new Vector3(16.0f, 12.0f, 16.0f);
        Span<CausalFluxQuantum> scratchRecent = stackalloc CausalFluxQuantum[16];

        // Warm-up 70 ticks so all JIT paths, rings, and branch targets are hot.
        for (ulong t = 0UL; t < 70UL; t++)
        {
            StepStandaloneAllostaticTick(t, botPos, bus, ref priorityState, ref ring, ref policy, ref distilled, ref sliders, in brain, in pk, scratchRecent);
        }

        long coreGcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 70UL; t < 1070UL; t++)
        {
            StepStandaloneAllostaticTick(t, botPos, bus, ref priorityState, ref ring, ref policy, ref distilled, ref sliders, in brain, in pk, scratchRecent);
        }
        long coreGcDelta = GC.GetAllocatedBytesForCurrentThread() - coreGcBefore;

        Assert.Equal(0L, coreGcDelta);
        Assert.Equal(CausalFluxBus.Capacity, bus.ActiveCount);

        // 2. Full ChimeraObservatoryEngine closed-loop 1,000-tick steady-state 0B GC check.
        var obs = new ChimeraObservatoryEngine(ChimeraObservatoryEngine.DefaultTestSeed, anchorX: 16, anchorZ: 16, initialBots: 8);
        obs.StepTicks(65);
        obs.TriggerBlast(obs.BarnOrigin.X, obs.BarnOrigin.Z, peakOverpressurePa: 7500.0f);
        obs.StepTicks(15);

        long obsGcBefore = GC.GetAllocatedBytesForCurrentThread();
        obs.StepTicks(1000);
        long obsGcDelta = GC.GetAllocatedBytesForCurrentThread() - obsGcBefore;

        Assert.Equal(0L, obsGcDelta);
        Assert.Equal(1080UL, obs.CurrentTick);
        Assert.True(obs.TryGetBotUnifiedSomatic(0, out var botSoma));
        Assert.True(float.IsFinite(botSoma.Mood01));
    }

    [Fact]
    public void UnifiedSomaticState_LyapunovRelaxation_Baseline032_AndZeroGc()
    {
        var defaultSoma = UnifiedSomaticState.CreateDefault();
        Assert.Equal(MoodConstants.BaselineMood, defaultSoma.Mood01, 5);
        Assert.Equal(0.32f, defaultSoma.Mood01, 5);
        Assert.Equal(MoodConstants.BaselineMood, defaultSoma.TargetMood01, 5);
        Assert.Equal(UnifiedSomaticState.TonicDopamineSetpoint, defaultSoma.DopamineLevel01, 5);
        Assert.Equal(0.0f, defaultSoma.ComputeLyapunovDiscomfort(), 5);

        // Perturb all affective drives, sliders, trauma, and PK load -> verify monotone Delta V <= 0 under unforced relaxation
        var soma = defaultSoma;
        soma.Hunger01 = 0.85f;
        soma.Fatigue01 = 0.70f;
        soma.Fear01 = 0.80f;
        soma.EmpathyDistress01 = 0.55f;
        soma.Pain01 = 0.75f;
        soma.Discomfort01 = 0.90f;
        soma.DopamineLevel01 = 0.95f;
        soma.ChronicTraumaPenalty = 35.0f;
        soma.PharmacokineticLoad = 0.75f;
        soma.PoissonBreakHazardRate = 0.45f;
        soma.Sliders = new BotSomaticSliders { Flow = -0.8f, Safety = -0.9f, Novelty = -0.4f, Energy = -0.7f, Openness = -0.5f };

        float vPrev = soma.ComputeLyapunovDiscomfort();
        Assert.True(vPrev > 1.0f);

        // Warmup JIT
        var warm = soma;
        warm.StepSomaticManifold(1.0f / 60.0f);
        _ = warm.ComputeLyapunovDiscomfort();

        bool allFinite = true;
        bool monotonic = true;
        int failTick = -1;
        float failPrev = 0.0f;
        float failCurr = 0.0f;

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 1000; t++)
        {
            soma.StepSomaticManifold(1.0f / 60.0f);
            float vCurr = soma.ComputeLyapunovDiscomfort();
            if (!float.IsFinite(vCurr))
            {
                allFinite = false;
                break;
            }
            if (vCurr > vPrev + 1e-6f)
            {
                monotonic = false;
                failTick = t;
                failPrev = vPrev;
                failCurr = vCurr;
                break;
            }
            vPrev = vCurr;
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(allFinite, "Lyapunov discomfort produced non-finite value.");
        Assert.True(monotonic, $"Lyapunov discomfort increased at tick {failTick}: {failPrev} -> {failCurr}");
        Assert.True(vPrev < 0.05f, $"Expected relaxation near equilibrium, got {vPrev}");

        // NaN/Infinity resilience
        var nanSoma = defaultSoma;
        nanSoma.Mood01 = float.NaN;
        nanSoma.Fear01 = float.PositiveInfinity;
        nanSoma.Sliders.Safety = float.NegativeInfinity;
        nanSoma.StepSomaticManifold(1.0f / 60.0f);
        Assert.True(float.IsFinite(nanSoma.Mood01));
        Assert.True(float.IsFinite(nanSoma.ComputeLyapunovDiscomfort()));
    }

    private static void StepStandaloneAllostaticTick(
        ulong tick,
        Vector3 botPos,
        CausalFluxBus bus,
        ref AllostaticPriorityState priorityState,
        ref BotMultiHorizonRingBuffer ring,
        ref SomaticLatentPolicy policy,
        ref DistilledPolicyWeights distilled,
        ref BotSomaticSliders sliders,
        in BrainBubbleState brain,
        in PawnAlchemicalState pk,
        Span<CausalFluxQuantum> scratchRecent)
    {
        if ((tick & 3UL) == 0UL)
        {
            bus.Emit(CausalFluxQuantum.Create(
                botPos + new Vector3((tick % 7UL) - 3.0f, 0.0f, 2.0f),
                magnitude: 1.25f,
                radiusMeters: 14.0f,
                emittedTick: tick,
                kind: CausalFluxKind.SeismicStrain,
                sourcePillarId: 1));
        }

        _ = bus.CopyRecent(scratchRecent);

        float stressWave = 0.5f + 0.5f * MathF.Sin(tick * 0.1f);
        sliders.Safety = 0.8f - stressWave * 1.4f;
        var hSnap = new BotHorizonSnapshot
        {
            TickIndex = tick,
            Position = botPos + new Vector3(tick * 0.05f, 0.0f, 0.0f),
            Discomfort = sliders.ComputeDiscomfort(),
            Flow = sliders.Flow,
            Safety = sliders.Safety,
            Novelty = sliders.Novelty,
            Energy = sliders.Energy,
            Openness = sliders.Openness,
            ActiveGoalId = (byte)policy.ActiveGoal
        };
        ring.RecordTick(in hSnap, out var trigger);

        var load = AllostaticLoadVector.FromBotAndAlchemical(in brain, in pk, daylight01: 0.75f, heat01: stressWave * 0.4f, pressure01: 0.2f);
        var eval = policy.EvaluateAndAdapt(
            tick,
            hSnap.Position,
            ref sliders,
            in ring,
            in trigger,
            in load,
            bus,
            ref distilled);

        if (eval.EmitBioElectricAlarm != 0)
        {
            bus.Emit(CausalFluxQuantum.Create(
                hSnap.Position,
                eval.BioElectricAlarmMagnitude,
                12.0f,
                tick,
                CausalFluxKind.BioElectricSomatic,
                sourcePillarId: 2));
        }

        _ = AllostaticPriority.EvaluateAndStep(
            ref priorityState,
            bus,
            hSnap.Position,
            tick,
            nearestAgentDistanceMeters: 3.0f,
            predictionError01: eval.PredictionError01);
    }
}
