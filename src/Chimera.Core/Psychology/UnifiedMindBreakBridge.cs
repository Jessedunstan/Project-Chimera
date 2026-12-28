using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Simulation;

namespace Chimera.Core.Psychology;

/// <summary>
/// High-level job priority override emitted by the unified mind-break bridge.
/// </summary>
public enum UnifiedJobPriorityOverride : byte
{
    None = 0,
    ClaimWorkshopForArtifact = 1,
    ExecuteMentalBreak = 2,
    SeekSafetyOrRetreat = 3,
    SeekFoodOrRest = 4,
    SeekSocialOrRitual = 5
}

/// <summary>
/// Tunable continuous thresholds governing mood synchronization, DF Strange Mood triggering,
/// and creative obsession decay. Strictly unmanaged, zero GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct UnifiedMindConfig
{
    public readonly float MoodBlendAlpha;
    public readonly float CreativeObsessionThreshold;
    public readonly float MoodCollapseThreshold;
    public readonly uint StrangeMoodTimeoutTicks;
    public readonly float RefractoryDecayPerSec;

    public UnifiedMindConfig(
        float moodBlendAlpha,
        float creativeObsessionThreshold,
        float moodCollapseThreshold,
        uint strangeMoodTimeoutTicks,
        float refractoryDecayPerSec)
    {
        MoodBlendAlpha = Math.Clamp(moodBlendAlpha, 0.05f, 0.95f);
        CreativeObsessionThreshold = Math.Clamp(creativeObsessionThreshold, 0.30f, 0.98f);
        MoodCollapseThreshold = Math.Clamp(moodCollapseThreshold, 0.05f, 0.50f);
        StrangeMoodTimeoutTicks = Math.Max(600u, strangeMoodTimeoutTicks);
        RefractoryDecayPerSec = Math.Clamp(refractoryDecayPerSec, 0.0005f, 1.0f);
    }

    public static UnifiedMindConfig CreateDefault() => new(
        moodBlendAlpha: 0.35f,
        creativeObsessionThreshold: 0.78f,
        moodCollapseThreshold: 0.22f,
        strangeMoodTimeoutTicks: 18000u,
        refractoryDecayPerSec: 0.008f);
}

/// <summary>
/// Persistent unmanaged bridge state linking BrainBubble, TriadicInnerSenate,
/// MentalBreakStateMachine, and DF Strange Moods without heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct UnifiedMindBridgeState
{
    public float CreativeObsession01;
    public float ObsessionRefractory01;
    public float LastExternalMood01;
    public float LastSyncedMood01;
    public ulong LastStepMicroTick;
    public ulong TotalSyncedSteps;
    public uint StrangeMoodsTriggeredCount;
    public uint MentalBreaksSyncedCount;
    public SenateDeliberationResult LastSenateResult;

    public static UnifiedMindBridgeState CreateDefault(float initialMood01 = MoodConstants.BaselineMood) => new()
    {
        CreativeObsession01 = 0.10f,
        ObsessionRefractory01 = 0.0f,
        LastExternalMood01 = Math.Clamp(initialMood01, 0.0f, 1.0f),
        LastSyncedMood01 = Math.Clamp(initialMood01, 0.0f, 1.0f),
        LastStepMicroTick = 0,
        TotalSyncedSteps = 0,
        StrangeMoodsTriggeredCount = 0,
        MentalBreaksSyncedCount = 0,
        LastSenateResult = default
    };
}

/// <summary>
/// Blittable unmanaged output directive from <see cref="UnifiedMindBreakBridge.StepUnifiedMind"/>.
/// Drives social friction, job priority overrides, artifact claims, and mental break state.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct UnifiedMindDirective : IEquatable<UnifiedMindDirective>
{
    public float SyncedMood01;
    public float SocialFrictionDelta;
    public float CreativeObsession01;
    public float SenateConsensusScore;
    public TriadicVoiceType DominantSenateVoice;
    public BrainWantKind DominantWant;
    public UnifiedJobPriorityOverride JobPriorityOverride;
    public PawnJobKind SuggestedJobKind;
    public StagedBreakTier BreakTier;
    public MentalBreakTier MachineBreakTier;
    public MentalBreakDefId ActiveBreakDef;
    public DfStrangeMoodType ActiveStrangeMood;
    public byte IsArtifactClaimActive;
    public byte IsInMentalBreak;
    public byte DidTriggerStrangeMood;
    public byte DidTriggerMentalBreak;

    public readonly bool ArtifactClaimActive => IsArtifactClaimActive != 0;
    public readonly bool InMentalBreak => IsInMentalBreak != 0;
    public readonly bool TriggeredStrangeMood => DidTriggerStrangeMood != 0;
    public readonly bool TriggeredMentalBreak => DidTriggerMentalBreak != 0;

    public readonly bool Equals(UnifiedMindDirective other) =>
        SyncedMood01.Equals(other.SyncedMood01) &&
        SocialFrictionDelta.Equals(other.SocialFrictionDelta) &&
        CreativeObsession01.Equals(other.CreativeObsession01) &&
        SenateConsensusScore.Equals(other.SenateConsensusScore) &&
        DominantSenateVoice == other.DominantSenateVoice &&
        DominantWant == other.DominantWant &&
        JobPriorityOverride == other.JobPriorityOverride &&
        SuggestedJobKind == other.SuggestedJobKind &&
        BreakTier == other.BreakTier &&
        MachineBreakTier == other.MachineBreakTier &&
        ActiveBreakDef == other.ActiveBreakDef &&
        ActiveStrangeMood == other.ActiveStrangeMood &&
        IsArtifactClaimActive == other.IsArtifactClaimActive &&
        IsInMentalBreak == other.IsInMentalBreak &&
        DidTriggerStrangeMood == other.DidTriggerStrangeMood &&
        DidTriggerMentalBreak == other.DidTriggerMentalBreak;

    public override readonly bool Equals(object? obj) => obj is UnifiedMindDirective other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(SyncedMood01);
        hash.Add(SocialFrictionDelta);
        hash.Add(CreativeObsession01);
        hash.Add(SenateConsensusScore);
        hash.Add(DominantSenateVoice);
        hash.Add(DominantWant);
        hash.Add(JobPriorityOverride);
        hash.Add(SuggestedJobKind);
        hash.Add(BreakTier);
        hash.Add(MachineBreakTier);
        hash.Add(ActiveBreakDef);
        hash.Add(ActiveStrangeMood);
        hash.Add(IsArtifactClaimActive);
        hash.Add(IsInMentalBreak);
        hash.Add(DidTriggerStrangeMood);
        hash.Add(DidTriggerMentalBreak);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Pure C#, 0B steady-state GC bridge unifying <see cref="BrainBubbleState"/>,
/// <see cref="MentalBreakStateMachine"/>, <see cref="TriadicInnerSenateState"/>,
/// and <see cref="DfArtifactWorkshopEngine"/> Strange Moods into a single coherent step.
/// </summary>
public static class UnifiedMindBreakBridge
{
    /// <summary>
    /// Synchronizes <see cref="UnifiedSomaticState"/> with <see cref="StepUnifiedMind"/> outputs (0B GC).
    /// </summary>
    public static UnifiedMindDirective StepUnifiedMind(
        ref UnifiedSomaticState somatic,
        ref BrainBubbleState brainBubble,
        ref TriadicInnerSenateState externalSenate,
        MentalBreakStateMachine? breakMachine,
        ref DfStrangeMoodState strangeMood,
        ref UnifiedMindBridgeState bridgeState,
        in TraitPsychologyProfile profile,
        ThoughtMemoryPool? memoryPool,
        uint actorEntityId,
        ulong microTickIndex,
        ref float externalMood01,
        in UnifiedMindConfig config,
        float dtSeconds = 1.0f / 60.0f,
        float creativeObsessionSlider01 = 0.5f,
        bool evaluateMentalBreakTick = true)
    {
        var directive = StepUnifiedMind(
            ref brainBubble,
            ref externalSenate,
            breakMachine,
            ref strangeMood,
            ref bridgeState,
            in profile,
            memoryPool,
            actorEntityId,
            microTickIndex,
            ref externalMood01,
            in config,
            dtSeconds,
            creativeObsessionSlider01,
            evaluateMentalBreakTick);

        SyncSomaticState(ref somatic, in brainBubble, in bridgeState, in directive);
        return directive;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SyncSomaticState(
        ref UnifiedSomaticState somatic,
        in BrainBubbleState brainBubble,
        in UnifiedMindBridgeState bridgeState,
        in UnifiedMindDirective directive)
    {
        somatic.ProjectFromBrainBubble(in brainBubble);
        somatic.Mood01 = directive.SyncedMood01;
        somatic.TargetMood01 = bridgeState.LastSyncedMood01;
        if (directive.InMentalBreak)
        {
            somatic.Flags |= UnifiedSomaticState.FlagInMentalBreak;
        }
        else
        {
            somatic.Flags &= unchecked((ushort)~UnifiedSomaticState.FlagInMentalBreak);
        }
    }

    public static UnifiedMindDirective StepUnifiedMind(
        ref BrainBubbleState brainBubble,
        ref TriadicInnerSenateState externalSenate,
        MentalBreakStateMachine? breakMachine,
        ref DfStrangeMoodState strangeMood,
        ref UnifiedMindBridgeState bridgeState,
        in TraitPsychologyProfile profile,
        ThoughtMemoryPool? memoryPool,
        uint actorEntityId,
        ulong microTickIndex,
        ref float externalMood01,
        float dtSeconds = 1.0f / 60.0f,
        float creativeObsessionSlider01 = 0.5f,
        bool evaluateMentalBreakTick = true)
    {
        UnifiedMindConfig defaultConfig = UnifiedMindConfig.CreateDefault();
        return StepUnifiedMind(
            ref brainBubble,
            ref externalSenate,
            breakMachine,
            ref strangeMood,
            ref bridgeState,
            in profile,
            memoryPool,
            actorEntityId,
            microTickIndex,
            ref externalMood01,
            in defaultConfig,
            dtSeconds,
            creativeObsessionSlider01,
            evaluateMentalBreakTick);
    }

    public static UnifiedMindDirective StepUnifiedMind(
        ref BrainBubbleState brainBubble,
        ref TriadicInnerSenateState externalSenate,
        MentalBreakStateMachine? breakMachine,
        ref DfStrangeMoodState strangeMood,
        ref UnifiedMindBridgeState bridgeState,
        in TraitPsychologyProfile profile,
        ThoughtMemoryPool? memoryPool,
        uint actorEntityId,
        ulong microTickIndex,
        ref float externalMood01,
        in UnifiedMindConfig config,
        float dtSeconds = 1.0f / 60.0f,
        float creativeObsessionSlider01 = 0.5f,
        bool evaluateMentalBreakTick = true)
    {
        float dt = Math.Clamp(dtSeconds, 0.0f, 1.0f);
        bridgeState.ObsessionRefractory01 = Math.Clamp(
            bridgeState.ObsessionRefractory01 - (config.RefractoryDecayPerSec * dt),
            0.0f,
            1.0f);

        // 1. Bidirectional Mood Synchronization (BrainBubbleState.Mood01 <-> externalMood01)
        float clampedExternalMood = Math.Clamp(externalMood01, 0.0f, 1.0f);
        float clampedBubbleMood = Math.Clamp(brainBubble.Mood01, 0.0f, 1.0f);
        float syncedMood = Math.Clamp(
            (clampedExternalMood * (1.0f - config.MoodBlendAlpha)) + (clampedBubbleMood * config.MoodBlendAlpha),
            0.0f,
            1.0f);

        brainBubble.Mood01 = syncedMood;
        externalMood01 = syncedMood;
        bridgeState.LastExternalMood01 = clampedExternalMood;
        bridgeState.LastSyncedMood01 = syncedMood;

        // 2. Bidirectional TriadicInnerSenate Synchronization (BrainBubble.InnerSenate <-> externalSenate)
        float syncedSatiety = Math.Clamp(
            0.5f * Math.Clamp(externalSenate.MetabolicSatiety, 0.0f, 1.0f) +
            0.5f * (1.0f - Math.Clamp(brainBubble.Hunger01, 0.0f, 1.0f)),
            0.0f,
            1.0f);
        float syncedStability = Math.Clamp(syncedMood * (1.0f - 0.35f * Math.Clamp(profile.Neuroticism, 0.0f, 1.0f)), 0.0f, 1.0f);

        externalSenate.MetabolicSatiety = syncedSatiety;
        externalSenate.CognitiveStability = syncedStability;
        brainBubble.InnerSenate.MetabolicSatiety = syncedSatiety;
        brainBubble.InnerSenate.CognitiveStability = syncedStability;
        brainBubble.InnerSenate.AmbitionWeight = externalSenate.AmbitionWeight;
        brainBubble.InnerSenate.ParanoiaWeight = externalSenate.ParanoiaWeight;
        brainBubble.InnerSenate.DogmaticWeight = externalSenate.DogmaticWeight;

        SenateDeliberationResult senateResult = bridgeState.LastSenateResult;
        if (evaluateMentalBreakTick || bridgeState.TotalSyncedSteps == 0)
        {
            float rewardPotential = Math.Clamp(
                0.35f + 0.45f * brainBubble.DopamineLevel01 + 0.20f * brainBubble.CuriosityDrive01,
                0.0f,
                1.0f);
            float perceivedRisk = Math.Clamp(
                0.15f + 0.55f * brainBubble.Fear01 + 0.30f * brainBubble.Pain01,
                0.0f,
                1.0f);
            float traditionAlignment = Math.Clamp(
                0.35f + 0.40f * profile.Conscientiousness + 0.25f * brainBubble.RitualNeed01,
                0.0f,
                1.0f);

            senateResult = externalSenate.Deliberate(rewardPotential, perceivedRisk, traditionAlignment);
            brainBubble.InnerSenate.LastDeliberationScore = externalSenate.LastDeliberationScore;
            brainBubble.InnerSenate.TotalDilemmasResolved = externalSenate.TotalDilemmasResolved;
            bridgeState.LastSenateResult = senateResult;
        }

        // 3. Synchronize MentalBreakStateMachine with Mood & DF Strange Mood Insanity
        bool wasInBreak = breakMachine != null && breakMachine.IsInMentalBreak;
        bool isPyro = profile.HasTrait(PawnTraitFlags.Pyromaniac);

        if (breakMachine != null)
        {
            if (strangeMood.InsanityResult != DfInsanityType.None && !breakMachine.IsInMentalBreak)
            {
                MentalBreakTier insanityTier = strangeMood.InsanityResult == DfInsanityType.Berserk
                    ? MentalBreakTier.Extreme
                    : MentalBreakTier.Major;
                breakMachine.TriggerBreak(insanityTier, isPyro, (long)microTickIndex);
            }
            else if (evaluateMentalBreakTick && memoryPool != null)
            {
                breakMachine.TickMentalState(
                    (long)microTickIndex,
                    syncedMood,
                    profile.Neuroticism,
                    isPyro,
                    memoryPool);
            }
        }

        bool isInBreakNow = breakMachine != null && breakMachine.IsInMentalBreak;
        byte didTriggerBreak = (byte)(!wasInBreak && isInBreakNow ? 1 : 0);
        if (didTriggerBreak != 0)
        {
            bridgeState.MentalBreaksSyncedCount++;
        }

        // 4. Evaluate Creative Obsession & Trigger DF Strange Moods on Mood Collapse or Peak Obsession
        float pioneerDrive = externalSenate.GetEffectivePioneerWeight();
        float stressSpark = syncedMood < config.MoodCollapseThreshold
            ? Math.Clamp((config.MoodCollapseThreshold - syncedMood) / Math.Max(0.05f, config.MoodCollapseThreshold), 0.0f, 1.0f)
              * (0.40f + 0.60f * Math.Clamp(profile.Openness, 0.0f, 1.0f))
            : 0.0f;

        float peakDrive = Math.Clamp(
            0.35f * pioneerDrive +
            0.30f * Math.Clamp(profile.Openness, 0.0f, 1.0f) +
            0.25f * Math.Clamp(brainBubble.DopamineLevel01, 0.0f, 1.0f) +
            0.20f * Math.Clamp(brainBubble.CuriosityDrive01, 0.0f, 1.0f),
            0.0f,
            1.0f);

        float sliderScale = Math.Clamp(0.70f + 0.60f * creativeObsessionSlider01, 0.50f, 1.50f);
        float targetObsession = Math.Clamp(MathF.Max(peakDrive, stressSpark) * sliderScale, 0.0f, 1.0f);
        float obsessionStep = evaluateMentalBreakTick ? Math.Max(dt, 0.15f) : dt * 0.25f;
        bridgeState.CreativeObsession01 = MoveToward(bridgeState.CreativeObsession01, targetObsession, obsessionStep);

        byte didTriggerStrangeMood = 0;
        bool canTriggerStrangeMood = strangeMood.MoodType == DfStrangeMoodType.None &&
                                     !isInBreakNow &&
                                     bridgeState.ObsessionRefractory01 <= 0.05f;

        if (canTriggerStrangeMood)
        {
            bool obsessionPeak = bridgeState.CreativeObsession01 >= config.CreativeObsessionThreshold &&
                                 senateResult.ConsensusScore > 0.05f;
            bool moodCollapseInspiration = syncedMood <= config.MoodCollapseThreshold &&
                                           (profile.Openness >= 0.45f || pioneerDrive >= 0.45f);

            if (obsessionPeak || moodCollapseInspiration)
            {
                ulong seedHash = SplitMix64(((ulong)actorEntityId << 32) ^ microTickIndex ^ (ulong)bridgeState.TotalSyncedSteps);
                DfStrangeMoodType selectedMoodType = SelectStrangeMoodType(in profile, moodCollapseInspiration, seedHash);
                DfCraftingDemandFlags demands = SelectDemands(selectedMoodType, seedHash);

                strangeMood = new DfStrangeMoodState(
                    crafterEntityId: actorEntityId,
                    moodType: selectedMoodType,
                    demandsRequired: demands,
                    startMicroTick: microTickIndex,
                    timeoutTicks: config.StrangeMoodTimeoutTicks);
                strangeMood.IsWorkshopClaimed = true;

                didTriggerStrangeMood = 1;
                bridgeState.ObsessionRefractory01 = 1.0f;
                bridgeState.StrangeMoodsTriggeredCount++;
            }
        }

        // 5. Resolve Artifact-Claiming Break Tier, Social Friction Delta, and Job Priority Override
        bool artifactClaimActive = strangeMood.MoodType != DfStrangeMoodType.None &&
                                   !strangeMood.IsCompleted &&
                                   strangeMood.InsanityResult == DfInsanityType.None;

        StagedBreakTier resolvedBreakTier = ResolveBreakTier(
            isInBreakNow ? breakMachine!.CurrentTier : MentalBreakTier.None,
            artifactClaimActive,
            strangeMood.MoodType);

        float socialFriction = ComputeSocialFrictionDelta(
            in senateResult,
            isInBreakNow ? breakMachine!.CurrentTier : MentalBreakTier.None,
            artifactClaimActive,
            strangeMood.MoodType);

        ResolveJobPriority(
            isInBreakNow,
            artifactClaimActive,
            brainBubble.DominantWant,
            in senateResult,
            brainBubble.Fear01,
            out UnifiedJobPriorityOverride jobOverride,
            out PawnJobKind suggestedJob);

        bridgeState.LastStepMicroTick = microTickIndex;
        bridgeState.TotalSyncedSteps++;

        return new UnifiedMindDirective
        {
            SyncedMood01 = syncedMood,
            SocialFrictionDelta = socialFriction,
            CreativeObsession01 = bridgeState.CreativeObsession01,
            SenateConsensusScore = senateResult.ConsensusScore,
            DominantSenateVoice = senateResult.DominantVoice,
            DominantWant = brainBubble.DominantWant,
            JobPriorityOverride = jobOverride,
            SuggestedJobKind = suggestedJob,
            BreakTier = resolvedBreakTier,
            MachineBreakTier = breakMachine?.CurrentTier ?? MentalBreakTier.None,
            ActiveBreakDef = breakMachine?.ActiveBreakDef ?? MentalBreakDefId.None,
            ActiveStrangeMood = strangeMood.MoodType,
            IsArtifactClaimActive = (byte)(artifactClaimActive ? 1 : 0),
            IsInMentalBreak = (byte)(isInBreakNow ? 1 : 0),
            DidTriggerStrangeMood = didTriggerStrangeMood,
            DidTriggerMentalBreak = didTriggerBreak
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static StagedBreakTier ResolveBreakTier(
        MentalBreakTier machineTier,
        bool artifactClaimActive,
        DfStrangeMoodType strangeMoodType)
    {
        if (machineTier != MentalBreakTier.None)
        {
            return machineTier switch
            {
                MentalBreakTier.Extreme => StagedBreakTier.Extreme,
                MentalBreakTier.Major => StagedBreakTier.Major,
                _ => StagedBreakTier.Minor
            };
        }

        if (artifactClaimActive)
        {
            return (strangeMoodType == DfStrangeMoodType.Fell || strangeMoodType == DfStrangeMoodType.Possessed)
                ? StagedBreakTier.Major
                : StagedBreakTier.Minor;
        }

        return StagedBreakTier.None;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeSocialFrictionDelta(
        in SenateDeliberationResult senateResult,
        MentalBreakTier machineTier,
        bool artifactClaimActive,
        DfStrangeMoodType strangeMoodType)
    {
        float friction = senateResult.NetSocialFrictionDelta;

        friction += machineTier switch
        {
            MentalBreakTier.Extreme => 1.00f,
            MentalBreakTier.Major => 0.65f,
            MentalBreakTier.Minor => 0.35f,
            _ => 0.0f
        };

        if (artifactClaimActive)
        {
            friction += (strangeMoodType == DfStrangeMoodType.Fell || strangeMoodType == DfStrangeMoodType.Macabre)
                ? 0.50f
                : (strangeMoodType == DfStrangeMoodType.Secretive || strangeMoodType == DfStrangeMoodType.Possessed)
                    ? 0.25f
                    : 0.10f;
        }

        if (senateResult.DominantVoice == TriadicVoiceType.Guardian && senateResult.IsApproved == 0)
        {
            friction += 0.20f;
        }

        return Math.Clamp(friction, 0.0f, 2.5f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ResolveJobPriority(
        bool isInMentalBreak,
        bool artifactClaimActive,
        BrainWantKind dominantWant,
        in SenateDeliberationResult senateResult,
        float fear01,
        out UnifiedJobPriorityOverride priorityOverride,
        out PawnJobKind suggestedJob)
    {
        if (isInMentalBreak)
        {
            priorityOverride = UnifiedJobPriorityOverride.ExecuteMentalBreak;
            suggestedJob = PawnJobKind.ExecuteBreakDirective;
            return;
        }

        if (artifactClaimActive)
        {
            priorityOverride = UnifiedJobPriorityOverride.ClaimWorkshopForArtifact;
            suggestedJob = PawnJobKind.ConstructStructure;
            return;
        }

        if (dominantWant == BrainWantKind.Safety ||
            (senateResult.DominantVoice == TriadicVoiceType.Guardian && senateResult.IsApproved == 0 && fear01 > 0.55f))
        {
            priorityOverride = UnifiedJobPriorityOverride.SeekSafetyOrRetreat;
            suggestedJob = PawnJobKind.FleeHazard;
            return;
        }

        if (dominantWant == BrainWantKind.Eat)
        {
            priorityOverride = UnifiedJobPriorityOverride.SeekFoodOrRest;
            suggestedJob = PawnJobKind.SeekFood;
            return;
        }

        if (dominantWant == BrainWantKind.Sleep)
        {
            priorityOverride = UnifiedJobPriorityOverride.SeekFoodOrRest;
            suggestedJob = PawnJobKind.SeekBed;
            return;
        }

        if (dominantWant == BrainWantKind.Ritual || dominantWant == BrainWantKind.BondHelp)
        {
            priorityOverride = UnifiedJobPriorityOverride.SeekSocialOrRitual;
            suggestedJob = PawnJobKind.SeekRecreation;
            return;
        }

        priorityOverride = UnifiedJobPriorityOverride.None;
        suggestedJob = PawnJobKind.Idle;
    }

    private static DfStrangeMoodType SelectStrangeMoodType(
        in TraitPsychologyProfile profile,
        bool fromMoodCollapse,
        ulong seedHash)
    {
        if (fromMoodCollapse &&
            (profile.HasTrait(PawnTraitFlags.Bloodlust) || profile.HasTrait(PawnTraitFlags.Psychopath) || profile.HasTrait(PawnTraitFlags.Volatile)))
        {
            return (seedHash & 1UL) == 0 ? DfStrangeMoodType.Fell : DfStrangeMoodType.Macabre;
        }

        if (profile.Neuroticism > 0.65f)
        {
            return (seedHash & 1UL) == 0 ? DfStrangeMoodType.Secretive : DfStrangeMoodType.Possessed;
        }

        return (seedHash % 3UL) == 0 ? DfStrangeMoodType.Secretive : DfStrangeMoodType.Fey;
    }

    private static DfCraftingDemandFlags SelectDemands(DfStrangeMoodType moodType, ulong seedHash)
    {
        if (moodType == DfStrangeMoodType.Fell || moodType == DfStrangeMoodType.Macabre)
        {
            return DfCraftingDemandFlags.Bones | DfCraftingDemandFlags.Cloth;
        }

        return (seedHash % 3UL) switch
        {
            0 => DfCraftingDemandFlags.MetalBars | DfCraftingDemandFlags.CutGems,
            1 => DfCraftingDemandFlags.RawStone | DfCraftingDemandFlags.RoughGems,
            _ => DfCraftingDemandFlags.WoodLogs | DfCraftingDemandFlags.MetalBars
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float MoveToward(float current, float target, float maxDelta)
    {
        if (MathF.Abs(target - current) <= maxDelta) return target;
        return current + MathF.Sign(target - current) * maxDelta;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
