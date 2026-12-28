using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Simulation;

namespace Chimera.Core.Micro.Psychology;

public enum BrainWantKind : byte
{
    None = 0,
    Eat = 1,
    Sleep = 2,
    Safety = 3,
    BondHelp = 4,
    Explore = 5,
    Comfort = 6,
    Heal = 7,
    Ritual = 8
}

/// <summary>
/// The Sensory Membrane: the sole gateway through which external world state may enter
/// the dwarf's Brain Bubble (zero telepathic bypass).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SensoryMembraneInput
{
    public float SightThreat01;
    public float SightBeauty01;
    public float SightPeerDistress01;
    public float SoundAlarm01;
    public float TouchPain01;
    public float TouchComfort01;
    public float TastePalatability01;
    public float ThermoStress01;

    // Physical exertion & goal-resolution signals
    public float Exertion01;
    public float CaloricIntake01;
    public float RestGain01;
    public float SafetyCleared01;
    public float SocialBondGain01;
    public float ExplorationNovelty01;
    public float HealingGain01;
    public float RitualGain01;
}

/// <summary>
/// Deterministic brain-parameterization derived from DwarfGenome + TraitPsychologyProfile.
/// Ensures offspring brain baselines, empathy, and dopamine sensitivity are a deterministic
/// outcome of parental genetics.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct BrainBubbleGenomeTraits
{
    public readonly float MetabolicRate;
    public readonly float CaloricEfficiency;
    public readonly float PainSensitivity;
    public readonly float DopamineSensitivity;
    public readonly float Empathy;
    public readonly float Neuroticism;
    public readonly float Curiosity;
    public readonly float ConformityWeight;

    public BrainBubbleGenomeTraits(
        float metabolicRate,
        float caloricEfficiency,
        float painSensitivity,
        float dopamineSensitivity,
        float empathy,
        float neuroticism,
        float curiosity,
        float conformityWeight)
    {
        MetabolicRate = Math.Clamp(metabolicRate, 0.5f, 2.5f);
        CaloricEfficiency = Math.Clamp(caloricEfficiency, 0.5f, 2.0f);
        PainSensitivity = Math.Clamp(painSensitivity, 0.1f, 3.0f);
        DopamineSensitivity = Math.Clamp(dopamineSensitivity, 0.15f, 1.5f);
        Empathy = Math.Clamp(empathy, 0.0f, 1.0f);
        Neuroticism = Math.Clamp(neuroticism, 0.0f, 1.0f);
        Curiosity = Math.Clamp(curiosity, 0.05f, 1.0f);
        ConformityWeight = Math.Clamp(conformityWeight, 0.0f, 1.0f);
    }

    public static BrainBubbleGenomeTraits FromGenomeAndTraits(
        in DwarfGenome genome,
        in TraitPsychologyProfile profile)
    {
        float empathy = Math.Clamp(
            0.35f * genome.SocialMimicryDrive +
            0.35f * genome.TeachingWillingness +
            0.30f * profile.Agreeableness,
            0.0f, 1.0f);

        float dopamineSens = Math.Clamp(0.45f + 0.65f * genome.TeachingJoyBonus, 0.15f, 1.5f);
        float curiosity = Math.Clamp(0.30f + 0.40f * profile.Openness + 0.30f * (1.0f - genome.ConformityWeight), 0.05f, 1.0f);

        return new BrainBubbleGenomeTraits(
            genome.MetabolicRate,
            genome.CaloricEfficiency,
            genome.PainSensitivity,
            dopamineSens,
            empathy,
            profile.Neuroticism,
            curiosity,
            genome.ConformityWeight);
    }
}

/// <summary>
/// Unmanaged, 0-GC state of an individual dwarf's Brain Bubble:
/// internal homeostatic signals, Want sliders, satiation-gated Dopamine, Mood, and Inner Senate.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BrainBubbleState
{
    // Homeostatic / Affective Signals [0, 1]
    public float Hunger01;
    public float Fatigue01;
    public float Fear01;
    public float EmpathyDistress01;
    public float CuriosityDrive01;
    public float Discomfort01;
    public float Pain01;
    public float RitualNeed01;

    // Goal / Want Sliders [0, 1]
    public float WantEat01;
    public float WantSleep01;
    public float WantSafety01;
    public float WantBondHelp01;
    public float WantExplore01;
    public float WantComfort01;
    public float WantHeal01;
    public float WantRitual01;

    // Neurochemical Reward & Mood
    public float DopamineLevel01;
    public float LastDopamineDelta;
    public float Mood01;
    public BrainWantKind DominantWant;

    // Integrated Core Sub-engines
    public ActiveInferenceCuriosityEngine CuriosityEngine;
    public TriadicInnerSenateState InnerSenate;

    public static BrainBubbleState CreateDefault(in BrainBubbleGenomeTraits traits) => new()
    {
        Hunger01 = 0.15f,
        Fatigue01 = 0.10f,
        Fear01 = 0.0f,
        EmpathyDistress01 = 0.0f,
        CuriosityDrive01 = traits.Curiosity * 0.5f,
        Discomfort01 = 0.10f,
        Pain01 = 0.0f,
        RitualNeed01 = traits.ConformityWeight * 0.25f,

        WantEat01 = 0.15f,
        WantSleep01 = 0.10f,
        WantSafety01 = 0.0f,
        WantBondHelp01 = 0.0f,
        WantExplore01 = traits.Curiosity * 0.4f,
        WantComfort01 = 0.10f,
        WantHeal01 = 0.0f,
        WantRitual01 = traits.ConformityWeight * 0.20f,

        DopamineLevel01 = UnifiedSomaticState.TonicDopamineSetpoint,
        LastDopamineDelta = 0.0f,
        Mood01 = MoodConstants.BaselineMood,
        DominantWant = BrainWantKind.None,
        CuriosityEngine = ActiveInferenceCuriosityEngine.CreateDefault(),
        InnerSenate = TriadicInnerSenateState.CreateDefault(
            ambition: traits.Curiosity,
            paranoia: traits.Neuroticism,
            dogma: traits.ConformityWeight)
    };
}

/// <summary>
/// Pure C#, 0-GC closed-loop brain engine unifying homeostatic drives, sensory membrane inputs,
/// satiation-gated dopamine reward, ContinuousMoodModel, and TriadicInnerSenate.
/// </summary>
public static class BrainBubbleClosedLoopEngine
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeSatiationGatedDopamine(
        float wantBefore01,
        float satisfaction01,
        float dopamineSensitivity,
        float tolerance01 = 0.0f)
    {
        float w = Math.Clamp(wantBefore01, 0.0f, 1.0f);
        float s = Math.Clamp(satisfaction01, 0.0f, 1.0f);
        float t = Math.Clamp(tolerance01, 0.0f, 0.95f);
        return Math.Clamp(dopamineSensitivity, 0.0f, 2.0f) * w * s * (1.0f - t);
    }

    public static void StepTick(
        ref BrainBubbleState state,
        in BrainBubbleGenomeTraits traits,
        in SensoryMembraneInput sensory,
        float dtSeconds)
    {
        float dt = Math.Clamp(dtSeconds, 0.0f, 1.0f);
        float exertion = Math.Clamp(sensory.Exertion01, 0.0f, 1.0f);

        // 1. Homeostatic depletion & sensory transduction
        float caloricBurn = (0.004f + 0.016f * exertion) * (traits.MetabolicRate / traits.CaloricEfficiency) * dt;
        state.Hunger01 = Math.Clamp(state.Hunger01 + caloricBurn, 0.0f, 1.0f);

        float fatigueGain = (0.003f + 0.014f * exertion) * traits.MetabolicRate * dt;
        state.Fatigue01 = Math.Clamp(state.Fatigue01 + fatigueGain, 0.0f, 1.0f);

        float threatSignal = Math.Max(sensory.SightThreat01, sensory.SoundAlarm01);
        float fearTarget = Math.Clamp(threatSignal * (0.65f + 0.70f * traits.Neuroticism), 0.0f, 1.0f);
        state.Fear01 = MoveToward(state.Fear01, fearTarget, dt * 1.5f);

        float empathySignal = Math.Clamp(sensory.SightPeerDistress01 * traits.Empathy, 0.0f, 1.0f);
        state.EmpathyDistress01 = MoveToward(state.EmpathyDistress01, empathySignal, dt * 1.2f);

        float painSignal = Math.Clamp((sensory.TouchPain01 + sensory.ThermoStress01 * 0.5f) * traits.PainSensitivity, 0.0f, 1.0f);
        state.Pain01 = MoveToward(state.Pain01, painSignal, dt * 2.0f);

        float comfortTarget = Math.Clamp(1.0f - (0.6f * sensory.TouchComfort01 + 0.4f * sensory.SightBeauty01), 0.0f, 1.0f);
        state.Discomfort01 = MoveToward(state.Discomfort01, comfortTarget, dt * 0.8f);

        state.CuriosityDrive01 = Math.Clamp(state.CuriosityDrive01 + traits.Curiosity * 0.006f * dt, 0.0f, 1.0f);
        state.RitualNeed01 = Math.Clamp(state.RitualNeed01 + traits.ConformityWeight * 0.004f * dt, 0.0f, 1.0f);

        // 2. Drive -> Want coupling
        state.WantEat01 = Math.Clamp(Math.Max(state.WantEat01, state.Hunger01 * (1.0f + 0.15f * sensory.TastePalatability01)), 0.0f, 1.0f);
        state.WantSleep01 = Math.Clamp(Math.Max(state.WantSleep01, state.Fatigue01), 0.0f, 1.0f);
        state.WantSafety01 = Math.Clamp(Math.Max(state.WantSafety01, state.Fear01), 0.0f, 1.0f);
        state.WantBondHelp01 = Math.Clamp(Math.Max(state.WantBondHelp01, state.EmpathyDistress01), 0.0f, 1.0f);
        state.WantExplore01 = Math.Clamp(Math.Max(state.WantExplore01, state.CuriosityDrive01), 0.0f, 1.0f);
        state.WantComfort01 = Math.Clamp(Math.Max(state.WantComfort01, state.Discomfort01), 0.0f, 1.0f);
        state.WantHeal01 = Math.Clamp(Math.Max(state.WantHeal01, state.Pain01), 0.0f, 1.0f);
        state.WantRitual01 = Math.Clamp(Math.Max(state.WantRitual01, state.RitualNeed01), 0.0f, 1.0f);

        // 3. Goal Satiation -> Satiation-Gated Dopamine & Want Reduction
        float dopamineGain = 0.0f;
        dopamineGain += ApplySatiationLoop(ref state.Hunger01, ref state.WantEat01, sensory.CaloricIntake01, traits.DopamineSensitivity);
        dopamineGain += ApplySatiationLoop(ref state.Fatigue01, ref state.WantSleep01, sensory.RestGain01, traits.DopamineSensitivity);
        dopamineGain += ApplySatiationLoop(ref state.Fear01, ref state.WantSafety01, sensory.SafetyCleared01, traits.DopamineSensitivity);
        dopamineGain += ApplySatiationLoop(ref state.EmpathyDistress01, ref state.WantBondHelp01, sensory.SocialBondGain01, traits.DopamineSensitivity);
        dopamineGain += ApplySatiationLoop(ref state.CuriosityDrive01, ref state.WantExplore01, sensory.ExplorationNovelty01, traits.DopamineSensitivity);
        dopamineGain += ApplySatiationLoop(ref state.Discomfort01, ref state.WantComfort01, sensory.TouchComfort01 * 0.10f * dt, traits.DopamineSensitivity);
        dopamineGain += ApplySatiationLoop(ref state.Pain01, ref state.WantHeal01, sensory.HealingGain01, traits.DopamineSensitivity);
        dopamineGain += ApplySatiationLoop(ref state.RitualNeed01, ref state.WantRitual01, sensory.RitualGain01, traits.DopamineSensitivity);

        // Tonic dopamine baseline decay + phasic reward spike
        float decayedDopamine = MoveToward(state.DopamineLevel01, UnifiedSomaticState.TonicDopamineSetpoint, 0.12f * dt);
        float nextDopamine = Math.Clamp(decayedDopamine + dopamineGain, 0.0f, 1.0f);
        state.LastDopamineDelta = nextDopamine - state.DopamineLevel01;
        state.DopamineLevel01 = nextDopamine;

        // 4. Select Dominant Want
        state.DominantWant = SelectDominantWant(in state);

        // 5. Couple into ContinuousMoodModel (canonical 0.32f baseline) & TriadicInnerSenate
        float hungerMood = ContinuousMoodModel.EvaluateHungerMoodOffset(1.0f - state.Hunger01);
        float restMood = ContinuousMoodModel.EvaluateRestMoodOffset(1.0f - state.Fatigue01);
        float comfortMood = ContinuousMoodModel.EvaluateComfortMoodOffset(1.0f - state.Discomfort01);
        float dopamineJoy = (state.DopamineLevel01 - UnifiedSomaticState.TonicDopamineSetpoint) * 30.0f;
        float painOffset = -(state.Pain01 * 25.0f);
        float fearOffset = -(state.Fear01 * 20.0f);
        state.Mood01 = ContinuousMoodModel.CalculateTargetMood(
            hungerOffset: hungerMood,
            restOffset: restMood,
            joyOffset: dopamineJoy,
            comfortOffset: comfortMood,
            beautyOffset: 0.0f,
            roomSizeOffset: 0.0f,
            painOffset: painOffset,
            thermalOffset: 0.0f,
            memoryMoodSum: fearOffset,
            traitMoodOffset: 0.0f,
            baselineMood: MoodConstants.BaselineMood);

        state.InnerSenate.MetabolicSatiety = 1.0f - state.Hunger01;
        state.InnerSenate.CognitiveStability = Math.Clamp(state.Mood01 * (1.0f - 0.35f * traits.Neuroticism), 0.0f, 1.0f);
        state.CuriosityEngine.CuriosityExplorationDrive = state.WantExplore01;
    }

    /// <summary>
    /// Steps <see cref="BrainBubbleState"/> and projects/syncs all affective drives, mood,
    /// dopamine, and <see cref="TriadicInnerSenateState"/> onto <see cref="UnifiedSomaticState"/> (0B GC).
    /// </summary>
    public static void StepTick(
        ref UnifiedSomaticState somatic,
        ref BrainBubbleState state,
        in BrainBubbleGenomeTraits traits,
        in SensoryMembraneInput sensory,
        float dtSeconds)
    {
        StepTick(ref state, in traits, in sensory, dtSeconds);
        ProjectToSomatic(in state, ref somatic);
    }

    /// <summary>
    /// Projects <see cref="BrainBubbleState"/> drives, mood, dopamine, and senate onto <see cref="UnifiedSomaticState"/> (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ProjectToSomatic(in BrainBubbleState state, ref UnifiedSomaticState somatic)
    {
        somatic.ProjectFromBrainBubble(in state);
        somatic.TargetMood01 = Math.Clamp(state.Mood01, 0.0f, 1.0f);
    }

    /// <summary>
    /// Synchronizes <see cref="BrainBubbleState"/> from <see cref="UnifiedSomaticState"/> (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SyncFromSomatic(in UnifiedSomaticState somatic, ref BrainBubbleState state)
    {
        somatic.SyncToBrainBubble(ref state);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ApplySatiationLoop(
        ref float signal01,
        ref float want01,
        float satisfaction01,
        float dopamineSensitivity)
    {
        float sat = Math.Clamp(satisfaction01, 0.0f, 1.0f);
        if (sat <= 0.0001f) return 0.0f;

        float reward = ComputeSatiationGatedDopamine(want01, sat, dopamineSensitivity);
        signal01 = Math.Clamp(signal01 - sat, 0.0f, 1.0f);
        want01 = Math.Clamp(want01 - sat * 1.15f, 0.0f, 1.0f);
        return reward;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float MoveToward(float current, float target, float maxDelta)
    {
        if (MathF.Abs(target - current) <= maxDelta) return target;
        return current + MathF.Sign(target - current) * maxDelta;
    }

    private static BrainWantKind SelectDominantWant(in BrainBubbleState s)
    {
        BrainWantKind best = BrainWantKind.None;
        float bestVal = 0.05f;

        void Consider(BrainWantKind k, float v)
        {
            if (v > bestVal) { bestVal = v; best = k; }
        }

        Consider(BrainWantKind.Eat, s.WantEat01);
        Consider(BrainWantKind.Sleep, s.WantSleep01);
        Consider(BrainWantKind.Safety, s.WantSafety01);
        Consider(BrainWantKind.BondHelp, s.WantBondHelp01);
        Consider(BrainWantKind.Explore, s.WantExplore01);
        Consider(BrainWantKind.Comfort, s.WantComfort01);
        Consider(BrainWantKind.Heal, s.WantHeal01);
        Consider(BrainWantKind.Ritual, s.WantRitual01);
        return best;
    }
}
