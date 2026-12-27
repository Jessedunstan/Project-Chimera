using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Logistics;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Psychology;

namespace Chimera.Core.Simulation;

/// <summary>
/// Typed goal identifier stored in <see cref="BotHorizonSnapshot.ActiveGoalId"/> (preserving byte ABI).
/// </summary>
public enum BotGoalId : byte
{
    IdleSleep = 0,
    ForageOrPatrol = 1,
    SeekFood = 2,
    FleeHazard = 3,
    SocializeOrTeach = 4,
    InvestigateFlux = 5
}

/// <summary>
/// Dimensionless [0..1] allostatic load vector unifying circadian (<see cref="WorldDaylightCycle"/>),
/// somatic (<see cref="BrainBubbleState"/> / <see cref="ColonistSomaticTensor"/>), and pharmacokinetic
/// (<see cref="PawnAlchemicalState"/>) drives (0B GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AllostaticLoadVector
{
    public float CircadianLoad01;
    public float MetabolicLoad01;
    public float FatigueLoad01;
    public float NociceptiveLoad01;
    public float PharmacokineticLoad01;
    public float CognitiveLoad01;

    public readonly float TotalLoad01 => Math.Clamp(
        0.15f * CircadianLoad01 +
        0.20f * MetabolicLoad01 +
        0.18f * FatigueLoad01 +
        0.22f * NociceptiveLoad01 +
        0.13f * PharmacokineticLoad01 +
        0.12f * CognitiveLoad01,
        0.0f,
        1.0f);

    public static AllostaticLoadVector FromBotState(
        in BrainBubbleState brain,
        float daylight01,
        float heat01,
        float pressure01)
    {
        var cleanAlchemical = PawnAlchemicalState.CreateClean();
        return FromBotAndAlchemical(in brain, in cleanAlchemical, daylight01, heat01, pressure01);
    }

    public static AllostaticLoadVector FromBotAndAlchemical(
        in BrainBubbleState brain,
        in PawnAlchemicalState alchemical,
        float daylight01,
        float heat01,
        float pressure01)
    {
        AlchemicalPharmacokineticsEngine.EvaluateActiveEffects(
            in alchemical,
            out _,
            out _,
            out _,
            out _,
            out float withdrawalMoodPenalty);

        float nocturnal = WorldDaylightCycle.ComputeNocturnalActivity01(daylight01);
        float pkLoad = Math.Clamp(
            MathF.Max(
                alchemical.WithdrawalProgress,
                0.50f * alchemical.Tolerance + 0.50f * alchemical.AddictionSeverity + MathF.Max(0.0f, withdrawalMoodPenalty) * 0.02f),
            0.0f,
            1.0f);

        return new AllostaticLoadVector
        {
            CircadianLoad01 = Math.Clamp(nocturnal * (0.45f + 0.55f * brain.Fatigue01), 0.0f, 1.0f),
            MetabolicLoad01 = Math.Clamp(brain.Hunger01, 0.0f, 1.0f),
            FatigueLoad01 = Math.Clamp(brain.Fatigue01, 0.0f, 1.0f),
            NociceptiveLoad01 = Math.Clamp(MathF.Max(MathF.Max(brain.Pain01, brain.Fear01), MathF.Max(heat01, pressure01)), 0.0f, 1.0f),
            PharmacokineticLoad01 = pkLoad,
            CognitiveLoad01 = Math.Clamp(brain.Discomfort01, 0.0f, 1.0f)
        };
    }

    public static AllostaticLoadVector FromUnifiedState(
        in BrainBubbleState brain,
        in ColonistSomaticTensor somatic,
        in PawnAlchemicalState alchemical,
        float daylight01,
        float heat01,
        float pressure01)
    {
        var baseVec = FromBotAndAlchemical(in brain, in alchemical, daylight01, heat01, pressure01);
        baseVec.MetabolicLoad01 = Math.Clamp(MathF.Max(baseVec.MetabolicLoad01, 0.50f * (somatic.Hunger + somatic.Thirst)), 0.0f, 1.0f);
        baseVec.FatigueLoad01 = Math.Clamp(MathF.Max(baseVec.FatigueLoad01, somatic.Fatigue), 0.0f, 1.0f);
        baseVec.CognitiveLoad01 = Math.Clamp(MathF.Max(baseVec.CognitiveLoad01, somatic.CognitiveStress), 0.0f, 1.0f);
        return baseVec;
    }
}

/// <summary>
/// Unmanaged output of one <see cref="SomaticLatentPolicy.EvaluateAndAdapt"/> step (0B GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SomaticPolicyEvaluation
{
    public BotGoalId Goal;
    public byte AdaptedPolicy;
    public byte EmitBioElectricAlarm;
    public byte Reserved;
    public float NoveltyBiasMod;
    public float SocialBiasMod;
    public float ComfortBiasMod;
    public float CautionBiasMod;
    public float PredictionError01;
    public float LocalHazardFlux;
    public float LocalBioElectricFlux;
    public float BioElectricAlarmMagnitude;
    public Vector3 DominantFluxDirection;
}

/// <summary>
/// Pure C# predictive homeostatic policy mapping <see cref="BotSomaticSliders"/>,
/// <see cref="BotMultiHorizonRingBuffer"/> prediction errors (<c>1s/1m/1h</c>),
/// <see cref="AllostaticLoadVector"/>, and <see cref="CausalFluxBus"/> cues into
/// <see cref="BotGoalId"/> and continuous slider/policy bias at 0B steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SomaticLatentPolicy
{
    public BotGoalId ActiveGoal;
    public byte LastTriggerFlags;
    public ushort AdaptationCount;
    public float ExplorationBias01;
    public float CautionBias01;
    public float SocialAffinityBias01;
    public float HorizonError1s;
    public float HorizonError1m;
    public float HorizonError1h;
    public float LastPredictionError01;
    public ulong LastReflectionTick;
    public ulong LastBioElectricEmitTick;

    public static SomaticLatentPolicy CreateDefault() => new()
    {
        ActiveGoal = BotGoalId.ForageOrPatrol,
        LastTriggerFlags = 0,
        AdaptationCount = 0,
        ExplorationBias01 = 0.35f,
        CautionBias01 = 0.25f,
        SocialAffinityBias01 = 0.35f,
        HorizonError1s = 0.0f,
        HorizonError1m = 0.0f,
        HorizonError1h = 0.0f,
        LastPredictionError01 = 0.0f,
        LastReflectionTick = 0UL,
        LastBioElectricEmitTick = 0UL
    };

    public SomaticPolicyEvaluation EvaluateAndAdaptReadOnly(
        ulong currentTick,
        Vector3 botPos,
        in BotSomaticSliders sliders,
        in BotMultiHorizonRingBuffer horizons,
        in BotReflectionTrigger trigger,
        in AllostaticLoadVector load,
        CausalFluxBus? fluxBus,
        ref DistilledPolicyWeights distilledPolicy,
        bool isSleepingInBed = false,
        bool nearBed = false,
        bool nearPeer = false,
        float heat01 = 0.0f,
        float pressure01 = 0.0f)
    {
        BotSomaticSliders localSliders = sliders;
        return EvaluateAndAdapt(
            currentTick,
            botPos,
            ref localSliders,
            in horizons,
            in trigger,
            in load,
            fluxBus,
            ref distilledPolicy,
            isSleepingInBed,
            nearBed,
            nearPeer,
            heat01,
            pressure01);
    }

    public SomaticPolicyEvaluation EvaluateAndAdapt(
        ulong currentTick,
        Vector3 botPos,
        ref BotSomaticSliders sliders,
        in BotMultiHorizonRingBuffer horizons,
        in BotReflectionTrigger trigger,
        in AllostaticLoadVector load,
        CausalFluxBus? fluxBus,
        ref DistilledPolicyWeights distilledPolicy,
        bool isSleepingInBed = false,
        bool nearBed = false,
        bool nearPeer = false,
        float heat01 = 0.0f,
        float pressure01 = 0.0f)
    {
        float err1s = 0.0f;
        float err1m = 0.0f;
        float err1h = 0.0f;
        if (horizons.HasData)
        {
            horizons.GetHorizons(out var now, out var sec1, out var min1, out var hour1);
            err1s = MathF.Abs(now.Discomfort - sec1.Discomfort);
            err1m = MathF.Abs(now.Discomfort - min1.Discomfort);
            err1h = MathF.Abs(now.Discomfort - hour1.Discomfort);
        }
        if (trigger.DeltaDiscomfort1s > err1s) err1s = trigger.DeltaDiscomfort1s;
        HorizonError1s = float.IsFinite(err1s) ? err1s : 0.0f;
        HorizonError1m = float.IsFinite(err1m) ? err1m : 0.0f;
        HorizonError1h = float.IsFinite(err1h) ? err1h : 0.0f;

        float predErr01 = Math.Clamp(HorizonError1s * 1.40f + HorizonError1m * 0.75f + HorizonError1h * 0.45f, 0.0f, 1.0f);
        LastPredictionError01 = predErr01;

        float totalFlux = 0.0f;
        float bioFlux = 0.0f;
        var dominantKind = CausalFluxKind.None;
        Vector3 dominantPos = botPos;
        if (fluxBus != null)
        {
            totalFlux = fluxBus.SampleWithDominant(botPos, CausalFluxKind.None, currentTick, out dominantKind, out dominantPos);
            bioFlux = fluxBus.Sample(botPos, CausalFluxKind.BioElectricSomatic, currentTick);
        }
        float hazardFlux = MathF.Max(0.0f, totalFlux - bioFlux);

        Vector3 fluxDir = Vector3.Zero;
        if (dominantKind != CausalFluxKind.None)
        {
            Vector3 delta = dominantPos - botPos;
            if (delta.LengthSquared() > 0.0001f)
            {
                fluxDir = Vector3.Normalize(delta);
            }
        }

        byte adapted = 0;
        byte emitAlarm = 0;
        float alarmMag = 0.0f;

        bool spike1s = trigger.IsTriggered && (trigger.ReasonFlags & BotReflectionTrigger.FlagDiscomfortSpike1s) != 0;
        bool spike1m = trigger.IsTriggered && (trigger.ReasonFlags & BotReflectionTrigger.FlagDiscomfortSpike1m) != 0;
        bool stagnant = trigger.IsTriggered && (trigger.ReasonFlags & BotReflectionTrigger.FlagStagnation1m) != 0;
        bool degraded1h = trigger.IsTriggered && (trigger.ReasonFlags & BotReflectionTrigger.FlagDegradation1h) != 0;

        if (trigger.IsTriggered)
        {
            LastTriggerFlags = trigger.ReasonFlags;
            LastReflectionTick = currentTick;
            if (AdaptationCount < ushort.MaxValue) AdaptationCount++;

            if (spike1s || spike1m)
            {
                float boost = spike1s ? 0.14f : 0.09f;
                CautionBias01 = Math.Clamp(CautionBias01 + boost, 0.0f, 1.0f);
                sliders.Safety = Math.Clamp(sliders.Safety - boost, -1.0f, 1.0f);
            }
            if (stagnant)
            {
                ExplorationBias01 = Math.Clamp(ExplorationBias01 + 0.15f, 0.0f, 1.0f);
                sliders.Novelty = Math.Clamp(sliders.Novelty + 0.12f, -1.0f, 1.0f);
            }
            if (degraded1h)
            {
                CautionBias01 = Math.Clamp(CautionBias01 + 0.08f, 0.0f, 1.0f);
                SocialAffinityBias01 = Math.Clamp(SocialAffinityBias01 + 0.10f, 0.0f, 1.0f);
            }

            var obs = new NeuroObservation
            {
                FoodDeficit = load.MetabolicLoad01,
                RestDeficit = load.FatigueLoad01,
                BoredomDeficit = stagnant ? Math.Clamp(0.65f + ExplorationBias01 * 0.30f, 0.0f, 1.0f) : 0.25f,
                ComfortDeficit = load.CognitiveLoad01,
                PainSlider = load.NociceptiveLoad01,
                HeatDamageSlider = Math.Clamp(heat01, 0.0f, 1.0f),
                TraumaProximity = Math.Clamp(MathF.Max(pressure01, MathF.Min(1.0f, hazardFlux * 0.40f)), 0.0f, 1.0f),
                JoyProximity = nearPeer ? 0.60f : 0.20f,
                HedonicDelta1s = -HorizonError1s,
                HedonicDelta1m = -HorizonError1m,
                OffspringRisk = 0.0f,
                StrangerThreat = Math.Clamp(hazardFlux * 0.35f, 0.0f, 1.0f)
            };

            float fleeTarget = (spike1s || spike1m || load.NociceptiveLoad01 > 0.45f || hazardFlux > 0.35f)
                ? Math.Clamp(0.65f + CautionBias01 * 0.35f, 0.0f, 1.0f)
                : 0.15f;
            float foodTarget = Math.Clamp(load.MetabolicLoad01 + load.PharmacokineticLoad01 * 0.35f, 0.0f, 1.0f);
            float manipTarget = stagnant ? Math.Clamp(0.75f + ExplorationBias01 * 0.25f, 0.0f, 1.0f) : 0.35f;
            float socialTarget = (degraded1h || bioFlux > 0.25f)
                ? Math.Clamp(0.65f + SocialAffinityBias01 * 0.30f, 0.0f, 1.0f)
                : 0.30f;

            float angle = (currentTick % 360UL) * 0.017453292f;
            float moveX = stagnant ? MathF.Cos(angle) : -fluxDir.X * fleeTarget;
            float moveZ = stagnant ? MathF.Sin(angle) : -fluxDir.Z * fleeTarget;

            var target = new NeuroActionIntent
            {
                MoveX = Math.Clamp(moveX, -1.0f, 1.0f),
                MoveZ = Math.Clamp(moveZ, -1.0f, 1.0f),
                SeekFoodWeight = foodTarget,
                FleeHazardWeight = fleeTarget,
                ManipulateObjectWeight = manipTarget,
                SocializeOrTeachWeight = socialTarget
            };

            distilledPolicy.ObserveDemonstration(in obs, in target, learningRate: spike1s ? 0.06f : 0.03f);
            adapted = 1;

            if ((spike1s || spike1m || load.NociceptiveLoad01 > 0.50f) &&
                (LastBioElectricEmitTick == 0UL || currentTick - LastBioElectricEmitTick >= 15UL))
            {
                emitAlarm = 1;
                alarmMag = Math.Clamp(0.45f + predErr01 * 0.55f + load.NociceptiveLoad01 * 0.35f, 0.25f, 1.50f);
                LastBioElectricEmitTick = currentTick;
            }
        }
        else
        {
            CautionBias01 += (0.25f - CautionBias01) * 0.005f;
            ExplorationBias01 += (0.35f - ExplorationBias01) * 0.003f;
            SocialAffinityBias01 += (0.35f - SocialAffinityBias01) * 0.003f;
        }

        // Select BotGoalId continuously across somatic, circadian, PK, and flux cues
        float sleepScore = isSleepingInBed
            ? 1.50f
            : (load.FatigueLoad01 * 0.70f + load.CircadianLoad01 * 0.45f + (nearBed ? 0.15f : 0.0f));
        float fleeScore = load.NociceptiveLoad01 * 0.95f
            + MathF.Min(1.0f, hazardFlux * 0.65f)
            + CautionBias01 * 0.35f
            + (spike1s ? 0.40f : 0.0f);
        float foodScore = load.MetabolicLoad01 * 0.95f + load.PharmacokineticLoad01 * 0.40f;
        float investigateScore = ((dominantKind != CausalFluxKind.None && hazardFlux < 0.60f)
                ? MathF.Min(0.85f, (bioFlux + hazardFlux) * 0.55f)
                : 0.0f)
            + ExplorationBias01 * 0.45f
            + (stagnant ? 0.35f : 0.0f);
        float socialScore = (nearPeer ? 0.35f : 0.05f)
            + SocialAffinityBias01 * 0.45f
            + MathF.Min(0.45f, bioFlux * 0.40f)
            - load.NociceptiveLoad01 * 0.50f;
        float patrolScore = 0.40f + ExplorationBias01 * 0.30f + MathF.Max(0.0f, sliders.Energy) * 0.15f;

        BotGoalId bestGoal = BotGoalId.ForageOrPatrol;
        float bestScore = patrolScore;

        if (sleepScore > bestScore) { bestScore = sleepScore; bestGoal = BotGoalId.IdleSleep; }
        if (foodScore > bestScore) { bestScore = foodScore; bestGoal = BotGoalId.SeekFood; }
        if (socialScore > bestScore) { bestScore = socialScore; bestGoal = BotGoalId.SocializeOrTeach; }
        if (investigateScore > bestScore) { bestScore = investigateScore; bestGoal = BotGoalId.InvestigateFlux; }
        if (fleeScore > bestScore) { bestGoal = BotGoalId.FleeHazard; }

        ActiveGoal = bestGoal;

        return new SomaticPolicyEvaluation
        {
            Goal = bestGoal,
            AdaptedPolicy = adapted,
            EmitBioElectricAlarm = emitAlarm,
            Reserved = 0,
            NoveltyBiasMod = (ExplorationBias01 - 0.35f) * 0.04f,
            SocialBiasMod = (SocialAffinityBias01 - 0.35f) * 0.04f,
            ComfortBiasMod = -CautionBias01 * 0.04f,
            CautionBiasMod = CautionBias01,
            PredictionError01 = predErr01,
            LocalHazardFlux = hazardFlux,
            LocalBioElectricFlux = bioFlux,
            BioElectricAlarmMagnitude = alarmMag,
            DominantFluxDirection = fluxDir
        };
    }
}
