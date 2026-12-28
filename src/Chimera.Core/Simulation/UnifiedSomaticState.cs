using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Psychology;

namespace Chimera.Core.Simulation;

/// <summary>
/// Canonical unmanaged somatic &amp; psychological manifold unifying <see cref="BrainBubbleState"/>,
/// <see cref="ContinuousMoodModel"/> (<see cref="MoodConstants.BaselineMood"/> = 0.32f),
/// <see cref="BotSomaticSliders"/>, <see cref="AllostaticLoadVector"/>,
/// <see cref="SpatialComfortProfile"/>, <see cref="ChronicTraumaRecord"/>,
/// <see cref="PawnAlchemicalState"/>, <see cref="AllostaticPriorityState"/>, and
/// <see cref="TriadicInnerSenateState"/> at strictly 0-byte steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct UnifiedSomaticState
{
    public const float TonicDopamineSetpoint = 0.30f;

    public const ushort FlagNone = 0;
    public const ushort FlagConfined = 1 << 0;
    public const ushort FlagDeprivedOfSky = 1 << 1;
    public const ushort FlagSleeping = 1 << 2;
    public const ushort FlagInMentalBreak = 1 << 3;
    public const ushort FlagAddicted = 1 << 4;

    // Canonical Baseline (MoodConstants.BaselineMood = 0.32f) & Drives
    public float Mood01;                         // 4B authoritative mood [0..1], default 0.32f
    public float TargetMood01;                   // 4B continuous target mood [0..1]
    public float DopamineLevel01;                // 4B tonic/phasic reward [0..1], tonic setpoint 0.30f
    public float LastDopamineDelta;              // 4B
    public float Hunger01;                       // 4B
    public float Fatigue01;                      // 4B
    public float Fear01;                         // 4B
    public float EmpathyDistress01;              // 4B
    public float Pain01;                         // 4B
    public float Discomfort01;                   // 4B
    public float CuriosityDrive01;               // 4B
    public float RitualNeed01;                   // 4B

    // Constituent Unmanaged Manifolds
    public BotSomaticSliders Sliders;            // 20B (Flow, Safety, Novelty, Energy, Openness)
    public AllostaticLoadVector AllostaticLoad;  // 24B (Circadian..Cognitive)
    public float SpatialComfortOffset;           // 4B from SpatialComfortProfile
    public float PoissonBreakHazardRate;         // 4B from SpatialComfortProfile
    public float ChronicTraumaPenalty;           // 4B asymptotic penalty from ChronicTraumaRecord
    public float PharmacokineticLoad;            // 4B from PawnAlchemicalState
    public float PharmacokineticMoveMultiplier;  // 4B motor scale from PawnAlchemicalState
    public AllostaticPriorityState Priority;     // 20B (60/15/4/1Hz cadence state)
    public TriadicInnerSenateState InnerSenate;  // 32B unmanaged TriadicInnerSenate state
    public BrainWantKind DominantWant;           // 1B
    public byte SpeciesRaw;                      // 1B SubterraneanSpeciesKind
    public ushort Flags;                         // 2B

    public SubterraneanSpeciesKind Species
    {
        readonly get => SpeciesRaw <= (byte)SubterraneanSpeciesKind.Elf
            ? (SubterraneanSpeciesKind)SpeciesRaw
            : SubterraneanSpeciesKind.Dwarf;
        set => SpeciesRaw = (byte)value;
    }

    public static UnifiedSomaticState CreateDefault(SubterraneanSpeciesKind species = SubterraneanSpeciesKind.Dwarf) => new()
    {
        Mood01 = MoodConstants.BaselineMood,
        TargetMood01 = MoodConstants.BaselineMood,
        DopamineLevel01 = TonicDopamineSetpoint,
        LastDopamineDelta = 0.0f,
        Hunger01 = 0.0f,
        Fatigue01 = 0.0f,
        Fear01 = 0.0f,
        EmpathyDistress01 = 0.0f,
        Pain01 = 0.0f,
        Discomfort01 = 0.0f,
        CuriosityDrive01 = 0.15f,
        RitualNeed01 = 0.05f,
        Sliders = new BotSomaticSliders
        {
            Flow = 0.7f,
            Safety = 0.8f,
            Novelty = 0.5f,
            Energy = 0.7f,
            Openness = 0.5f
        },
        AllostaticLoad = default,
        SpatialComfortOffset = 0.0f,
        PoissonBreakHazardRate = 0.0f,
        ChronicTraumaPenalty = 0.0f,
        PharmacokineticLoad = 0.0f,
        PharmacokineticMoveMultiplier = 1.0f,
        Priority = AllostaticPriorityState.CreateDefault(),
        InnerSenate = TriadicInnerSenateState.CreateDefault(),
        DominantWant = BrainWantKind.None,
        SpeciesRaw = (byte)species,
        Flags = FlagNone
    };

    public static UnifiedSomaticState CreateDefault(
        in BrainBubbleGenomeTraits traits,
        SubterraneanSpeciesKind species = SubterraneanSpeciesKind.Dwarf)
    {
        var state = CreateDefault(species);
        state.CuriosityDrive01 = traits.Curiosity * 0.5f;
        state.RitualNeed01 = traits.ConformityWeight * 0.25f;
        state.InnerSenate = TriadicInnerSenateState.CreateDefault(
            ambition: traits.Curiosity,
            paranoia: traits.Neuroticism,
            dogma: traits.ConformityWeight);
        return state;
    }

    /// <summary>
    /// Computes the non-negative Lyapunov somatic discomfort functional L_soma(Phi_soma) >= 0.
    /// Monotonically non-increasing under unforced relaxation and strictly finite under bounded inputs (0B GC).
    /// </summary>
    public readonly float ComputeLyapunovDiscomfort()
    {
        var safeSliders = new BotSomaticSliders
        {
            Flow = SanitizeFinite(Sliders.Flow, 0.7f),
            Safety = SanitizeFinite(Sliders.Safety, 0.8f),
            Novelty = SanitizeFinite(Sliders.Novelty, 0.5f),
            Energy = SanitizeFinite(Sliders.Energy, 0.7f),
            Openness = SanitizeFinite(Sliders.Openness, 0.5f)
        };

        float sliderDiscomfort = safeSliders.ComputeDiscomfort();
        float hunger = ClampFinite01(Hunger01);
        float fatigue = ClampFinite01(Fatigue01);
        float fear = ClampFinite01(Fear01);
        float empathy = ClampFinite01(EmpathyDistress01);
        float pain = ClampFinite01(Pain01);
        float discomfort = ClampFinite01(Discomfort01);
        float dopDelta = Math.Clamp(MathF.Abs(ClampFinite01(DopamineLevel01) - TonicDopamineSetpoint), 0.0f, 1.0f);
        float load = ClampFinite01(AllostaticLoad.TotalLoad01);
        float trauma = Math.Clamp(MathF.Max(0.0f, SanitizeFinite(ChronicTraumaPenalty, 0.0f)) / 100.0f, 0.0f, 1.0f);
        float pk = ClampFinite01(PharmacokineticLoad);
        float hazard = Math.Clamp(MathF.Max(0.0f, SanitizeFinite(PoissonBreakHazardRate, 0.0f)), 0.0f, 1.0f);

        return sliderDiscomfort
            + 0.50f * (hunger * hunger + fatigue * fatigue + fear * fear + empathy * empathy + pain * pain + discomfort * discomfort)
            + 0.50f * (dopDelta * dopDelta + load * load + trauma * trauma + pk * pk + hazard * hazard);
    }

    /// <summary>
    /// Advances the somatic manifold over <paramref name="dtSeconds"/>.
    /// Under zero external stressors (unforced relaxation), drives, dopamine, allostatic loads,
    /// and somatic sliders relax monotonically toward equilibrium so <see cref="ComputeLyapunovDiscomfort"/>
    /// satisfies Delta V &lt;= 0 (0B GC).
    /// </summary>
    public void StepSomaticManifold(
        float dtSeconds,
        float externalMoodPoints = 0.0f,
        float sensoryThreat01 = 0.0f,
        float sensoryPain01 = 0.0f,
        float sensoryDiscomfort01 = 0.0f,
        float phasicDopamineGain = 0.0f,
        bool isSleeping = false)
    {
        float dt = float.IsFinite(dtSeconds) ? Math.Clamp(dtSeconds, 0.0f, 1.0f) : 0.0f;

        // Sanitize all existing state against NaN/Inf propagation
        Mood01 = ClampFinite01(Mood01, MoodConstants.BaselineMood);
        TargetMood01 = ClampFinite01(TargetMood01, MoodConstants.BaselineMood);
        DopamineLevel01 = ClampFinite01(DopamineLevel01, TonicDopamineSetpoint);
        Hunger01 = ClampFinite01(Hunger01);
        Fatigue01 = ClampFinite01(Fatigue01);
        Fear01 = ClampFinite01(Fear01);
        EmpathyDistress01 = ClampFinite01(EmpathyDistress01);
        Pain01 = ClampFinite01(Pain01);
        Discomfort01 = ClampFinite01(Discomfort01);
        CuriosityDrive01 = ClampFinite01(CuriosityDrive01);
        RitualNeed01 = ClampFinite01(RitualNeed01);
        ChronicTraumaPenalty = Math.Clamp(SanitizeFinite(ChronicTraumaPenalty, 0.0f), 0.0f, 200.0f);
        PharmacokineticLoad = ClampFinite01(PharmacokineticLoad);
        PharmacokineticMoveMultiplier = Math.Clamp(SanitizeFinite(PharmacokineticMoveMultiplier, 1.0f), 0.1f, 3.0f);
        PoissonBreakHazardRate = Math.Clamp(SanitizeFinite(PoissonBreakHazardRate, 0.0f), 0.0f, 10.0f);
        SpatialComfortOffset = Math.Clamp(SanitizeFinite(SpatialComfortOffset, 0.0f), -60.0f, 60.0f);

        float safeThreat = ClampFinite01(sensoryThreat01);
        float safePain = ClampFinite01(sensoryPain01);
        float safeDiscomfort = ClampFinite01(sensoryDiscomfort01);
        float safePhasic = Math.Clamp(SanitizeFinite(phasicDopamineGain, 0.0f), 0.0f, 1.0f);
        float safeExtMood = Math.Clamp(SanitizeFinite(externalMoodPoints, 0.0f), -200.0f, 200.0f);

        if (isSleeping) Flags |= FlagSleeping;
        else Flags &= unchecked((ushort)~FlagSleeping);

        // Relax or drive affective variables toward homeostatic targets
        Fear01 = MoveToward(Fear01, safeThreat, dt * 1.5f);
        Pain01 = MoveToward(Pain01, safePain, dt * 2.0f);
        Discomfort01 = MoveToward(Discomfort01, safeDiscomfort, dt * 0.8f);
        EmpathyDistress01 = MoveToward(EmpathyDistress01, 0.0f, dt * 0.6f);
        Hunger01 = MoveToward(Hunger01, 0.0f, dt * 0.25f);
        Fatigue01 = MoveToward(Fatigue01, 0.0f, dt * (isSleeping ? 0.85f : 0.25f));
        ChronicTraumaPenalty = MoveToward(ChronicTraumaPenalty, 0.0f, dt * 0.25f);
        PharmacokineticLoad = MoveToward(PharmacokineticLoad, 0.0f, dt * 0.20f);
        PoissonBreakHazardRate = MoveToward(PoissonBreakHazardRate, 0.0f, dt * 0.25f);

        AllostaticLoad.CircadianLoad01 = MoveToward(ClampFinite01(AllostaticLoad.CircadianLoad01), 0.0f, dt * 0.25f);
        AllostaticLoad.MetabolicLoad01 = MoveToward(ClampFinite01(AllostaticLoad.MetabolicLoad01), Hunger01, dt * 0.50f);
        AllostaticLoad.FatigueLoad01 = MoveToward(ClampFinite01(AllostaticLoad.FatigueLoad01), Fatigue01, dt * 0.50f);
        AllostaticLoad.NociceptiveLoad01 = MoveToward(ClampFinite01(AllostaticLoad.NociceptiveLoad01), MathF.Max(Fear01, Pain01), dt * 0.75f);
        AllostaticLoad.PharmacokineticLoad01 = MoveToward(ClampFinite01(AllostaticLoad.PharmacokineticLoad01), PharmacokineticLoad, dt * 0.50f);
        AllostaticLoad.CognitiveLoad01 = MoveToward(ClampFinite01(AllostaticLoad.CognitiveLoad01), Discomfort01, dt * 0.50f);

        float decayedDopamine = MoveToward(DopamineLevel01, TonicDopamineSetpoint, 0.12f * dt);
        float nextDopamine = Math.Clamp(decayedDopamine + safePhasic, 0.0f, 1.0f);
        LastDopamineDelta = nextDopamine - DopamineLevel01;
        DopamineLevel01 = nextDopamine;

        // Relax somatic sliders toward target setpoints (+0.7, +0.8, +0.5, +0.7, +0.5)
        float safetyTarget = Math.Clamp(0.8f - 1.6f * MathF.Max(Fear01, Pain01), -1.0f, 1.0f);
        float energyTarget = Math.Clamp(0.7f - 1.4f * Fatigue01, -1.0f, 1.0f);
        Sliders.Flow = MoveToward(Math.Clamp(SanitizeFinite(Sliders.Flow, 0.7f), -1.0f, 1.0f), 0.7f, dt * 0.6f);
        Sliders.Safety = MoveToward(Math.Clamp(SanitizeFinite(Sliders.Safety, 0.8f), -1.0f, 1.0f), safetyTarget, dt * 0.8f);
        Sliders.Novelty = MoveToward(Math.Clamp(SanitizeFinite(Sliders.Novelty, 0.5f), -1.0f, 1.0f), 0.5f, dt * 0.5f);
        Sliders.Energy = MoveToward(Math.Clamp(SanitizeFinite(Sliders.Energy, 0.7f), -1.0f, 1.0f), energyTarget, dt * 0.6f);
        Sliders.Openness = MoveToward(Math.Clamp(SanitizeFinite(Sliders.Openness, 0.5f), -1.0f, 1.0f), 0.5f, dt * 0.5f);

        UpdateMoodAndSenate(dt, safeExtMood, isSleeping);
    }

    /// <summary>
    /// Couples constituent Cluster 5 state (<see cref="BrainBubbleState"/>, <see cref="BotSomaticSliders"/>,
    /// <see cref="AllostaticLoadVector"/>, <see cref="SpatialComfortProfile"/>, chronic trauma penalty,
    /// and <see cref="PawnAlchemicalState"/>) into this unified manifold and projects mood/senate back (0B GC).
    /// </summary>
    public void StepSomaticManifold(
        ref BrainBubbleState brain,
        in BotSomaticSliders sliders,
        in AllostaticLoadVector load,
        in SpatialComfortProfile spatialProfile,
        float chronicTraumaPenalty,
        in PawnAlchemicalState alchemical,
        float externalMoodPoints = 0.0f,
        float dtSeconds = 1.0f / 60.0f,
        bool isSleeping = false)
    {
        float dt = float.IsFinite(dtSeconds) ? Math.Clamp(dtSeconds, 0.0f, 1.0f) : 0.0f;

        ProjectFromBrainBubble(in brain);
        Sliders = sliders;
        AllostaticLoad = load;

        Species = spatialProfile.Species;
        SpatialComfortOffset = Math.Clamp(SanitizeFinite(spatialProfile.ContinuousMoodOffset, 0.0f), -60.0f, 60.0f);
        PoissonBreakHazardRate = Math.Clamp(SanitizeFinite(spatialProfile.PoissonBreakHazardRate, 0.0f), 0.0f, 10.0f);
        if (spatialProfile.IsConfined) Flags |= FlagConfined;
        else Flags &= unchecked((ushort)~FlagConfined);
        if (spatialProfile.IsDeprivedOfSky) Flags |= FlagDeprivedOfSky;
        else Flags &= unchecked((ushort)~FlagDeprivedOfSky);

        ChronicTraumaPenalty = Math.Clamp(SanitizeFinite(chronicTraumaPenalty, 0.0f), 0.0f, 200.0f);

        AlchemicalPharmacokineticsEngine.EvaluateIntoSomatic(in alchemical, ref this);
        if (isSleeping) Flags |= FlagSleeping;
        else Flags &= unchecked((ushort)~FlagSleeping);

        float safeExtMood = Math.Clamp(SanitizeFinite(externalMoodPoints, 0.0f), -200.0f, 200.0f);
        UpdateMoodAndSenate(dt, safeExtMood, isSleeping);

        brain.Mood01 = Mood01;
        brain.InnerSenate = InnerSenate;
    }

    public void ProjectFromBrainBubble(in BrainBubbleState brain)
    {
        Hunger01 = ClampFinite01(brain.Hunger01);
        Fatigue01 = ClampFinite01(brain.Fatigue01);
        Fear01 = ClampFinite01(brain.Fear01);
        EmpathyDistress01 = ClampFinite01(brain.EmpathyDistress01);
        CuriosityDrive01 = ClampFinite01(brain.CuriosityDrive01);
        Discomfort01 = ClampFinite01(brain.Discomfort01);
        Pain01 = ClampFinite01(brain.Pain01);
        RitualNeed01 = ClampFinite01(brain.RitualNeed01);
        DopamineLevel01 = ClampFinite01(brain.DopamineLevel01, TonicDopamineSetpoint);
        LastDopamineDelta = SanitizeFinite(brain.LastDopamineDelta, 0.0f);
        Mood01 = ClampFinite01(brain.Mood01, MoodConstants.BaselineMood);
        DominantWant = brain.DominantWant;
        InnerSenate = brain.InnerSenate;
    }

    public readonly void SyncToBrainBubble(ref BrainBubbleState brain)
    {
        brain.Hunger01 = ClampFinite01(Hunger01);
        brain.Fatigue01 = ClampFinite01(Fatigue01);
        brain.Fear01 = ClampFinite01(Fear01);
        brain.EmpathyDistress01 = ClampFinite01(EmpathyDistress01);
        brain.CuriosityDrive01 = ClampFinite01(CuriosityDrive01);
        brain.Discomfort01 = ClampFinite01(Discomfort01);
        brain.Pain01 = ClampFinite01(Pain01);
        brain.RitualNeed01 = ClampFinite01(RitualNeed01);
        brain.DopamineLevel01 = ClampFinite01(DopamineLevel01, TonicDopamineSetpoint);
        brain.LastDopamineDelta = SanitizeFinite(LastDopamineDelta, 0.0f);
        brain.Mood01 = ClampFinite01(Mood01, MoodConstants.BaselineMood);
        brain.DominantWant = DominantWant;
        brain.InnerSenate = InnerSenate;
    }

    private void UpdateMoodAndSenate(float dt, float externalMoodPoints, bool isSleeping)
    {
        float hungerMood = ContinuousMoodModel.EvaluateHungerMoodOffset(1.0f - Hunger01);
        float restMood = ContinuousMoodModel.EvaluateRestMoodOffset(1.0f - Fatigue01);
        float comfortMood = ContinuousMoodModel.EvaluateComfortMoodOffset(1.0f - Discomfort01);
        float painMood = -(Pain01 * 25.0f);
        float dopamineJoy = (DopamineLevel01 - TonicDopamineSetpoint) * 30.0f;
        float nonNeedOffsets = SpatialComfortOffset - ChronicTraumaPenalty - (Fear01 * 20.0f) - (PharmacokineticLoad * 25.0f) + externalMoodPoints;

        TargetMood01 = ContinuousMoodModel.CalculateTargetMood(
            hungerOffset: hungerMood,
            restOffset: restMood,
            joyOffset: dopamineJoy,
            comfortOffset: comfortMood,
            beautyOffset: 0.0f,
            roomSizeOffset: 0.0f,
            painOffset: painMood,
            thermalOffset: 0.0f,
            memoryMoodSum: nonNeedOffsets,
            traitMoodOffset: 0.0f,
            baselineMood: MoodConstants.BaselineMood);

        long elapsedRimTicks = dt > 0.0f ? Math.Max(1L, (long)MathF.Round(dt * 60.0f)) : 0L;
        Mood01 = ContinuousMoodModel.StepMoodTowardTarget(Mood01, TargetMood01, elapsedRimTicks, isSleeping);

        InnerSenate.MetabolicSatiety = 1.0f - Hunger01;
        InnerSenate.CognitiveStability = Math.Clamp(Mood01, 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float MoveToward(float current, float target, float maxDelta)
    {
        if (MathF.Abs(target - current) <= maxDelta) return target;
        return current + MathF.Sign(target - current) * maxDelta;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ClampFinite01(float value, float fallback = 0.0f)
    {
        return float.IsFinite(value) ? Math.Clamp(value, 0.0f, 1.0f) : fallback;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SanitizeFinite(float value, float fallback)
    {
        return float.IsFinite(value) ? value : fallback;
    }
}
