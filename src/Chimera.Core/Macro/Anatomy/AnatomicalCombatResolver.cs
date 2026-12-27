using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Social;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Anatomy;

/// <summary>Result of one physical strike on a humanoid body.</summary>
public readonly record struct AnatomicalStrikeReport(
    PawnBodyPartIndex Part,
    int DeepestLayer,           // -1 = deflected, 0 = skin, 1 = fat, 2 = muscle, 3 = bone
    bool BoneFractured,
    bool Severed,
    bool PartDestroyed,
    float DamageApplied,
    float BleedRateAddedMlPerTick,
    bool VictimDied,
    PawnBodyPartIndex OrganHit = PawnBodyPartIndex.Count, // Count = no organ
    float OrganDamageApplied = 0.0f);

/// <summary>
/// Continuous slider-driven parameters governing visceral intimidation from severe anatomical wounds and severings.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct VisceralIntimidationSettings
{
    public float WitnessRadiusM { get; }
    public float SeverityWeight { get; }
    public float SeverMassExponent { get; }
    public float MoraleScale { get; }
    public float FearScale { get; }

    public VisceralIntimidationSettings(
        float witnessRadiusM,
        float severityWeight,
        float severMassExponent,
        float moraleScale,
        float fearScale)
    {
        WitnessRadiusM = witnessRadiusM;
        SeverityWeight = severityWeight;
        SeverMassExponent = severMassExponent;
        MoraleScale = moraleScale;
        FearScale = fearScale;
    }

    public static VisceralIntimidationSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static VisceralIntimidationSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        float talkDist = bank.GetSliderValue(SliderId.VoiceColonistTalkDistance);
        float neuroticism = bank.GetSliderValue(SliderId.SocialNeuroticismEvaluator);
        float ironWill = bank.GetSliderValue(SliderId.SocialIronWillEvaluator);
        float minorBreak = bank.GetSliderValue(SliderId.SocialMoodBreakMinorThreshold);
        float jointCoupling = bank.GetSliderValue(SliderId.CombatJointMassCoupling);

        return new VisceralIntimidationSettings(
            witnessRadiusM: Math.Clamp(talkDist * 3.0f, 3.0f, 64.0f),
            severityWeight: Math.Clamp(1.0f + neuroticism - ironWill, 0.1f, 3.0f),
            severMassExponent: Math.Clamp(1.0f - (0.5f * jointCoupling), 0.25f, 1.0f),
            moraleScale: Math.Clamp(minorBreak, 0.05f, 1.0f),
            fearScale: Math.Clamp(1.0f - (ironWill * 0.75f), 0.1f, 1.0f));
    }
}

/// <summary>
/// Unmanaged 0-GC event capturing the psychological shock emitted by an anatomical wound or severed limb.
/// </summary>
public readonly record struct VisceralIntimidationEvent(
    ulong StrikerEntityId,
    ulong VictimEntityId,
    PawnBodyPartIndex StruckPart,
    Vector3 WorldPosition,
    float SeveredLimbMassKg,
    float LimbVisibility01,
    float WoundSeverity01,
    float IntimidationIntensity01,
    float RadiusMeters,
    float MaxMoraleDelta,
    float MaxFearDelta,
    bool IsSevered,
    bool VictimDied)
{
    public bool HasIntimidation => IntimidationIntensity01 > 0.0f;
}

/// <summary>Combat parameters from the slider bank (no fixed values in the resolver).</summary>
public readonly struct AnatomicalCombatSettings
{
    /// <summary>Fraction of the body mass of an animal that is behind a strike of its natural weapon.</summary>
    public float NaturalWeaponMassFraction { get; }
    /// <summary>Speed of a natural weapon at contact, m/s.</summary>
    public float NaturalStrikeSpeedMs { get; }
    /// <summary>Clotting time constant, s. The bleed rate of a wound falls to 37% in this time.</summary>
    public float ClottingSeconds { get; }
    /// <summary>Blood volume of a humanoid victim, ml (body mass x blood volume for each kilogram).</summary>
    public float HumanoidBloodVolumeMl { get; }
    /// <summary>Time between the death of the Hero and the respawn, s.</summary>
    public float RespawnDelaySeconds { get; }
    /// <summary>Thickness of each tissue layer (skin, fat, muscle, bone) as a fraction of the radius of the body part.</summary>
    public float SkinThicknessFraction { get; }
    public float FatThicknessFraction { get; }
    public float MuscleThicknessFraction { get; }
    public float BoneThicknessFraction { get; }
    /// <summary>Time for a closed wound to heal from zero to full part health, s.</summary>
    public float WoundHealSeconds { get; }
    /// <summary>Time for the body to make again the full blood volume, s.</summary>
    public float BloodRecoverySeconds { get; }
    /// <summary>Blood flow of the heart, ml/s. All open wounds together cannot bleed faster than this flow.</summary>
    public float CardiacOutputMlPerSecond { get; }
    /// <summary>Body mass of a humanoid victim, kg.</summary>
    public float HumanoidBodyMassKg { get; }
    /// <summary>Fraction of the effective mass behind a joint that takes part in an impact on the part beyond the joint.</summary>
    public float JointMassCoupling { get; }
    /// <summary>Woven cloth rolls (bandages) in the backpack of a new Hero.</summary>
    public int HeroStartBandages { get; }
    /// <summary>Spread of the striker speed from strike to strike, as a fraction of the speed (uniform, +/-).</summary>
    public float StrikeSpeedSpread { get; }
    /// <summary>Largest angle between the strike and the normal of the part surface, degrees (uniform from 0).</summary>
    public float MaxGlancingAngleDeg { get; }
    /// <summary>Heart output in a fight as a multiple of the resting output (raised heart rate).</summary>
    public float ExertionCardiacFactor { get; }
    /// <summary>Time after the last strike for which the victim is still in the fight (raised heart output), s.</summary>
    public float ExertionSeconds { get; }
    /// <summary>Gap between the back of the body and a wall that still pins the body (it cannot move away), m.</summary>
    public float PinnedWallGapM { get; }
    /// <summary>Slider-derived parameters for visceral anatomical intimidation.</summary>
    public VisceralIntimidationSettings Visceral { get; }

    public AnatomicalCombatSettings(
        float naturalWeaponMassFraction, float naturalStrikeSpeedMs, float clottingSeconds, float humanoidBloodVolumeMl, float respawnDelaySeconds,
        float skinThicknessFraction, float fatThicknessFraction, float muscleThicknessFraction, float boneThicknessFraction,
        float woundHealSeconds, float bloodRecoverySeconds, float cardiacOutputMlPerSecond,
        float humanoidBodyMassKg, float jointMassCoupling, int heroStartBandages,
        float strikeSpeedSpread, float maxGlancingAngleDeg, float exertionCardiacFactor, float exertionSeconds, float pinnedWallGapM)
        : this(
            naturalWeaponMassFraction, naturalStrikeSpeedMs, clottingSeconds, humanoidBloodVolumeMl, respawnDelaySeconds,
            skinThicknessFraction, fatThicknessFraction, muscleThicknessFraction, boneThicknessFraction,
            woundHealSeconds, bloodRecoverySeconds, cardiacOutputMlPerSecond,
            humanoidBodyMassKg, jointMassCoupling, heroStartBandages,
            strikeSpeedSpread, maxGlancingAngleDeg, exertionCardiacFactor, exertionSeconds, pinnedWallGapM,
            VisceralIntimidationSettings.Default)
    {
    }

    public AnatomicalCombatSettings(
        float naturalWeaponMassFraction, float naturalStrikeSpeedMs, float clottingSeconds, float humanoidBloodVolumeMl, float respawnDelaySeconds,
        float skinThicknessFraction, float fatThicknessFraction, float muscleThicknessFraction, float boneThicknessFraction,
        float woundHealSeconds, float bloodRecoverySeconds, float cardiacOutputMlPerSecond,
        float humanoidBodyMassKg, float jointMassCoupling, int heroStartBandages,
        float strikeSpeedSpread, float maxGlancingAngleDeg, float exertionCardiacFactor, float exertionSeconds, float pinnedWallGapM,
        in VisceralIntimidationSettings visceral)
    {
        PinnedWallGapM = pinnedWallGapM;
        Visceral = visceral;
        StrikeSpeedSpread = strikeSpeedSpread;
        MaxGlancingAngleDeg = maxGlancingAngleDeg;
        ExertionCardiacFactor = exertionCardiacFactor;
        ExertionSeconds = exertionSeconds;
        HeroStartBandages = heroStartBandages;
        HumanoidBodyMassKg = humanoidBodyMassKg;
        JointMassCoupling = jointMassCoupling;
        CardiacOutputMlPerSecond = cardiacOutputMlPerSecond;
        RespawnDelaySeconds = respawnDelaySeconds;
        NaturalWeaponMassFraction = naturalWeaponMassFraction;
        NaturalStrikeSpeedMs = naturalStrikeSpeedMs;
        ClottingSeconds = clottingSeconds;
        HumanoidBloodVolumeMl = humanoidBloodVolumeMl;
        SkinThicknessFraction = skinThicknessFraction;
        FatThicknessFraction = fatThicknessFraction;
        MuscleThicknessFraction = muscleThicknessFraction;
        BoneThicknessFraction = boneThicknessFraction;
        WoundHealSeconds = woundHealSeconds;
        BloodRecoverySeconds = bloodRecoverySeconds;
    }

    /// <summary>The settings of the default slider bank.</summary>
    public static AnatomicalCombatSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static AnatomicalCombatSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new AnatomicalCombatSettings(
            bank.GetSliderValue(SliderId.CombatNaturalWeaponMassFraction),
            bank.GetSliderValue(SliderId.CombatNaturalStrikeSpeed),
            bank.GetSliderValue(SliderId.CombatClottingTime),
            bank.GetSliderValue(SliderId.CombatHumanoidBodyMass) * bank.GetSliderValue(SliderId.CombatBloodVolumePerBodyMass),
            bank.GetSliderValue(SliderId.CombatHeroRespawnDelay),
            bank.GetSliderValue(SliderId.CombatSkinThicknessFraction),
            bank.GetSliderValue(SliderId.CombatFatThicknessFraction),
            bank.GetSliderValue(SliderId.CombatMuscleThicknessFraction),
            bank.GetSliderValue(SliderId.CombatBoneThicknessFraction),
            bank.GetSliderValue(SliderId.CombatWoundHealTime),
            bank.GetSliderValue(SliderId.CombatBloodRecoveryTime),
            bank.GetSliderValue(SliderId.CombatCardiacOutput),
            bank.GetSliderValue(SliderId.CombatHumanoidBodyMass),
            bank.GetSliderValue(SliderId.CombatJointMassCoupling),
            (int)bank.GetSliderValue(SliderId.CombatHeroStartBandages),
            bank.GetSliderValue(SliderId.CombatStrikeSpeedSpread),
            bank.GetSliderValue(SliderId.CombatMaxGlancingAngle),
            bank.GetSliderValue(SliderId.CombatExertionCardiacFactor),
            bank.GetSliderValue(SliderId.CombatExertionSeconds),
            bank.GetSliderValue(SliderId.CombatPinnedWallGap),
            VisceralIntimidationSettings.FromBank(bank));
    }
}

/// <summary>
/// The layered tissue state (skin, fat, muscle, bone) of each body part of one humanoid. Wounds stay in it.
/// The thickness of each layer is a slider fraction of the radius of the part, so a large part has thick layers.
/// </summary>
public sealed class HumanoidCombatAnatomy
{
    private readonly DfBodyPartAnatomy[] _parts = new DfBodyPartAnatomy[PawnBodyPartRegistry.TotalParts];
    private readonly AnatomicalCombatSettings _settings;

    public HumanoidCombatAnatomy() : this(AnatomicalCombatSettings.Default) { }

    public HumanoidCombatAnatomy(in AnatomicalCombatSettings settings)
    {
        _settings = settings;
        Reset();
    }

    /// <summary>
    /// Radius of a body part, mm: half of the smaller of its width (X) and depth (Z). A strike from the front or
    /// from the side must go through this distance to reach the centre of the part.
    /// </summary>
    public static float PartRadiusMm(PawnBodyPartIndex part)
    {
        ref readonly BodyPartInfo info = ref PawnBodyPartRegistry.GetPart(part);
        return MathF.Min(info.LocalBoxSize.X, info.LocalBoxSize.Z) * 0.5f * 1000.0f; // m to mm
    }

    /// <summary>Gives each body part its full tissue layers and closes all wounds.</summary>
    public void Reset()
    {
        TicksSinceLastStrike = int.MaxValue;
        for (int i = 0; i < _parts.Length; i++)
        {
            var index = (PawnBodyPartIndex)i;
            sbyte parent = PawnBodyPartRegistry.GetPart(index).ParentIndex;
            byte parentId = parent < 0 ? (byte)i : (byte)parent;
            float radiusMm = PartRadiusMm(index);
            _parts[i] = index is PawnBodyPartIndex.LeftEar or PawnBodyPartIndex.RightEar or PawnBodyPartIndex.Nose
                ? DfBodyPartAnatomy.CreateEarOrCartilageAppendage((byte)i, parentId)
                : DfBodyPartAnatomy.CreateHumanoidPart(
                    (byte)i,
                    parentId,
                    skinMm: radiusMm * _settings.SkinThicknessFraction,
                    fatMm: radiusMm * _settings.FatThicknessFraction,
                    muscleMm: radiusMm * _settings.MuscleThicknessFraction,
                    boneMm: radiusMm * _settings.BoneThicknessFraction);
        }
    }

    public ref DfBodyPartAnatomy GetPart(PawnBodyPartIndex part) => ref _parts[(int)part];

    /// <summary>60 Hz ticks since the last strike on this body. A fresh body has not been struck (it rests).</summary>
    public int TicksSinceLastStrike { get; internal set; } = int.MaxValue;

    /// <summary>Sum of the bleed rates of all open wounds, ml for each 60 Hz tick. Clotting makes it fall.</summary>
    public float ActiveBleedMlPerTick
    {
        get
        {
            float sum = 0.0f;
            for (int i = 0; i < _parts.Length; i++) sum += _parts[i].CurrentBleedRateMlPerTick;
            return sum;
        }
    }
}

/// <summary>The condition of one body part, for the wound list of the player.</summary>
public enum HumanoidPartCondition : byte
{
    Intact = 0,
    Healing = 1,   // a closed wound: the part health comes back
    Bleeding = 2,  // an open wound
    Destroyed = 3, // no health; the part does not grow back
    Severed = 4    // cut off the body (or a child of a part that was cut off)
}

/// <summary>
/// Connects <see cref="DfAnatomicalDamageEvaluator"/> (tissue layer physics) to <see cref="PawnHealthSet"/>
/// (body part health, pain, blood). A strike hits one external body part; the chance of each part is its
/// frontal area. Wounds bleed over time (<see cref="StepBleeding"/>). Zero heap allocations.
/// </summary>
public static class AnatomicalCombatResolver
{
    private const float TicksPerSecond = 60.0f; // fixed 60 Hz simulation rate (Law I)
    private const float ClosedWoundMlPerTick = 1e-4f; // below this rate the wound is closed (numeric floor)

    // Frontal area (m^2) of each part that an attacker can reach from outside; 0 for a part inside its parent.
    private static readonly float[] ExternalFrontalArea = BuildExternalFrontalAreas();

    // Radius (mm) of each part, from its box size.
    private static readonly float[] PartRadiusMm = BuildPartRadii();

    // Fraction of the body mass in each part: its box volume over the volume of the body. The body volume is the sum
    // of the boxes of the parts whose centre is outside their parent box (the organs are inside the trunk: no double count).
    private static readonly float[] PartMassFraction = BuildPartMassFractions();

    /// <summary>
    /// Share of the body mass in each body segment, for the parts that are on the outside of the body (the torso and
    /// the parts whose centre is outside the box of their parent). Source: Dempster, via D. A. Winter, Biomechanics
    /// and Motor Control of Human Movement, 4th ed. (2009), Table 4.1: trunk 0.497; head and neck 0.081; upper arm
    /// 0.028 + forearm 0.016 = 0.044 (the arm box); hand 0.006; thigh 0.100 + leg 0.0465 + foot 0.0145 = 0.161 (the leg
    /// box holds the foot). The shares sum to 1. The head group (head, neck, ears, nose) shares 0.081 by box volume.
    /// </summary>
    private static float SegmentMassShare(PawnBodyPartIndex segment) => segment switch
    {
        PawnBodyPartIndex.Torso => 0.497f,
        PawnBodyPartIndex.Head => 0.081f,
        PawnBodyPartIndex.LeftArm or PawnBodyPartIndex.RightArm => 0.044f,
        PawnBodyPartIndex.LeftHand or PawnBodyPartIndex.RightHand => 0.006f,
        PawnBodyPartIndex.LeftLeg or PawnBodyPartIndex.RightLeg => 0.161f,
        _ => 0.0f,
    };

    /// <summary>The body segment of a part: the head group, or the nearest outside part (an organ: its torso or head).</summary>
    private static PawnBodyPartIndex SegmentOf(PawnBodyPartIndex part)
    {
        for (int p = (int)part; p >= 0; p = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)p).ParentIndex)
        {
            var index = (PawnBodyPartIndex)p;
            if (index is PawnBodyPartIndex.Neck or PawnBodyPartIndex.Head) return PawnBodyPartIndex.Head;
            if (SegmentMassShare(index) > 0.0f) return index;
        }
        return PawnBodyPartIndex.Torso;
    }

    private static bool IsOutsidePart(int i)
    {
        ref readonly BodyPartInfo part = ref PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i);
        if (part.ParentIndex < 0) return true;
        ref readonly BodyPartInfo parent = ref PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)part.ParentIndex);
        var offset = System.Numerics.Vector3.Abs(part.LocalBoxCenter - parent.LocalBoxCenter);
        var limit = parent.LocalBoxSize * 0.5f;
        return offset.X > limit.X || offset.Y > limit.Y || offset.Z > limit.Z;
    }

    private static float BoxVolume(int i)
    {
        var size = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).LocalBoxSize;
        return size.X * size.Y * size.Z;
    }

    // The volume of the outside parts of each segment (the boxes that hold the segment mass), m3.
    private static float SegmentVolume(PawnBodyPartIndex segment)
    {
        float volume = 0.0f;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            if (IsOutsidePart(i) && SegmentOf((PawnBodyPartIndex)i) == segment) volume += BoxVolume(i);
        }
        return volume;
    }

    // Mass fraction of each part: the segment share, split by box volume. An inner part (an organ, the foot in the leg
    // box) has the tissue density of its segment, so its fraction is the segment share times its volume share.
    private static float[] BuildPartMassFractions()
    {
        var fractions = new float[PawnBodyPartRegistry.TotalParts];
        for (int i = 0; i < fractions.Length; i++)
        {
            PawnBodyPartIndex segment = SegmentOf((PawnBodyPartIndex)i);
            fractions[i] = SegmentMassShare(segment) * BoxVolume(i) / MathF.Max(SegmentVolume(segment), float.Epsilon);
        }
        return fractions;
    }

    /// <summary>The share of the box volume of a part that is tissue (a head or a torso is not a solid box), 0 to 1.</summary>
    public static float PartFillFactor(PawnBodyPartIndex part, in AnatomicalCombatSettings settings, float tissueDensityKgM3)
    {
        PawnBodyPartIndex segment = SegmentOf(part);
        return SegmentMassShare(segment) * settings.HumanoidBodyMassKg / (tissueDensityKgM3 * MathF.Max(SegmentVolume(segment), float.Epsilon));
    }

    /// <summary>Mass of one body part alone, kg (its segment share of the body mass, by box volume).</summary>
    public static float PartMassKg(PawnBodyPartIndex part, in AnatomicalCombatSettings settings) =>
        PartMassFraction[(int)part] * settings.HumanoidBodyMassKg;

    /// <summary>
    /// Effective mass (kg) of a body part in an impact: the mass of the part plus a share of the mass behind it. Each
    /// joint on the way to the torso passes the slider fraction CombatJointMassCoupling of the mass behind it. For the
    /// torso, the mass behind it is the rest of the attached body: the parts that are still on the body (health above
    /// 0), without the parts of the struck chain (they are counted once, on the way down). Thus a torso hit meets much
    /// more mass than a hand hit, and with a coupling of 1 the effective mass is the attached body mass, never more.
    /// </summary>
    public static float EffectivePartMassKg(PawnBodyPartIndex part, in AnatomicalCombatSettings settings, in PawnHealthSet health)
    {
        float coupling = Math.Clamp(settings.JointMassCoupling, 0.0f, 1.0f);
        float bodyMass = settings.HumanoidBodyMassKg;

        // The chain of outside parts from the struck part up to the torso (not the torso). It has at most a few joints.
        // An inner part (inside the box of its parent) is part of its parent's mass, so it is not a link of the chain.
        Span<int> chain = stackalloc int[PawnBodyPartRegistry.TotalParts];
        int depth = 0;
        float chainMass = 0.0f;
        for (int p = (int)part; p > 0 && depth < chain.Length; p = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)p).ParentIndex)
        {
            if (!IsOutsidePart(p)) continue;
            chain[depth++] = p;
            chainMass += PartMassFraction[p] * bodyMass;
        }

        // The outside parts hold all the body mass (their shares sum to 1); a lost part (health 0) is not on the body.
        float attachedMass = 0.0f;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            if (IsOutsidePart(i) && health.GetPartEfficiency((PawnBodyPartIndex)i) > 0.0f) attachedMass += PartMassFraction[i] * bodyMass;
        }

        float torsoMass = PartMassFraction[(int)PawnBodyPartIndex.Torso] * bodyMass;
        float rest = MathF.Max(0.0f, attachedMass - torsoMass - chainMass);
        float behind = torsoMass + (coupling * rest); // effective mass at the torso
        for (int i = depth - 1; i >= 0; i--)
        {
            behind = (PartMassFraction[chain[i]] * bodyMass) + (coupling * behind);
        }
        return behind;
    }

    /// <summary>
    /// The striker as it acts on the tissue. A struck part is not fixed in space: the impact pushes it away. The energy
    /// that can deform the tissue in a collision of two bodies is 1/2 mu v^2, with the reduced mass
    /// mu = m_striker m_part / (m_striker + m_part). A victim that is pinned (against a wall) cannot move: then the
    /// full striker mass acts. The velocity, contact area and sharpness do not change.
    /// </summary>
    public static StrikerGeometry EffectiveStrikerOnPart(in StrikerGeometry striker, PawnBodyPartIndex part, in AnatomicalCombatSettings settings, in PawnHealthSet health, bool victimPinned)
    {
        if (victimPinned) return striker;
        float partMass = EffectivePartMassKg(part, in settings, in health);
        float reducedMass = striker.MassKg * partMass / MathF.Max(striker.MassKg + partMass, float.Epsilon);
        return new StrikerGeometry(reducedMass, striker.VelocityMs, striker.ContactAreaMm2, striker.SharpnessRatio, striker.StrikerMaterial);
    }

    private static float[] BuildPartRadii()
    {
        var radii = new float[PawnBodyPartRegistry.TotalParts];
        for (int i = 0; i < radii.Length; i++) radii[i] = HumanoidCombatAnatomy.PartRadiusMm((PawnBodyPartIndex)i);
        return radii;
    }

    // True for an appendage: the centre of the part is outside the box of its parent (arm, leg, hand, neck, head,
    // ear, nose), or the part is on the outside of an appendage (foot, jaw, eye). The trunk (torso, ribcage,
    // pelvis, clavicles) and the organs inside a part cannot be severed.
    private static readonly bool[] Severable = BuildSeverableParts();

    private static bool[] BuildSeverableParts()
    {
        var severable = new bool[PawnBodyPartRegistry.TotalParts];
        for (int i = 0; i < severable.Length; i++)
        {
            ref readonly BodyPartInfo part = ref PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i);
            if (part.ParentIndex < 0) continue;
            ref readonly BodyPartInfo parent = ref PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)part.ParentIndex);
            var offset = System.Numerics.Vector3.Abs(part.LocalBoxCenter - parent.LocalBoxCenter);
            var limit = parent.LocalBoxSize * 0.5f;
            bool centreOutsideParent = offset.X > limit.X || offset.Y > limit.Y || offset.Z > limit.Z;
            bool onTheOutsideOfAnAppendage = severable[part.ParentIndex] && ExternalFrontalArea[i] > 0.0f; // a parent has a lower index
            severable[i] = centreOutsideParent || onTheOutsideOfAnAppendage;
        }
        return severable;
    }

    /// <summary>True when a strike can cut the part off the body (an appendage, not the trunk or an organ).</summary>
    public static bool IsSeverablePart(PawnBodyPartIndex part) => Severable[(int)part];

    private static float[] BuildExternalFrontalAreas()
    {
        var areas = new float[PawnBodyPartRegistry.TotalParts];
        for (int i = 0; i < areas.Length; i++)
        {
            ref readonly BodyPartInfo part = ref PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i);
            bool enclosed = false;
            if (part.ParentIndex >= 0)
            {
                ref readonly BodyPartInfo parent = ref PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)part.ParentIndex);
                var offset = System.Numerics.Vector3.Abs(part.LocalBoxCenter - parent.LocalBoxCenter) + (part.LocalBoxSize * 0.5f);
                var limit = parent.LocalBoxSize * 0.5f;
                enclosed = offset.X <= limit.X && offset.Y <= limit.Y && offset.Z <= limit.Z;
            }
            areas[i] = enclosed ? 0.0f : part.LocalBoxSize.X * part.LocalBoxSize.Y;
        }
        return areas;
    }

    /// <summary>True when a strike from outside can reach the part (it is not inside its parent part).</summary>
    public static bool IsExternalPart(PawnBodyPartIndex part) => ExternalFrontalArea[(int)part] > 0.0f;

    /// <summary>
    /// SplitMix64: value number <paramref name="index"/> of the generator that starts at the seed, as a uniform value
    /// in [0, 1). Value 1 selects the body part; values 2 and 3 give the speed and the angle of the strike.
    /// </summary>
    private static float SeedUnit(ulong strikeSeed, ulong index)
    {
        ulong z = strikeSeed + (0x9E3779B97F4A7C15UL * index);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 40) / (float)(1UL << 24);
    }

    /// <summary>
    /// The striker of one strike, with its deterministic spread: the speed varies by +/- the slider fraction, and the
    /// strike meets the part surface at an angle from 0 to the slider angle. Only the normal part of the velocity
    /// deforms tissue, so the normal energy is E cos^2(angle).
    /// </summary>
    public static StrikerGeometry StrikerWithSpread(in StrikerGeometry striker, ulong strikeSeed, in AnatomicalCombatSettings settings)
    {
        float speedFactor = 1.0f + (settings.StrikeSpeedSpread * ((2.0f * SeedUnit(strikeSeed, 2)) - 1.0f));
        float angle = settings.MaxGlancingAngleDeg * (MathF.PI / 180.0f) * SeedUnit(strikeSeed, 3);
        float normalSpeed = striker.VelocityMs * MathF.Max(speedFactor, 0.0f) * MathF.Cos(angle);
        return new StrikerGeometry(striker.MassKg, normalSpeed, striker.ContactAreaMm2, striker.SharpnessRatio, striker.StrikerMaterial);
    }

    /// <summary>
    /// Selects the body part that a strike hits. Deterministic for a seed. The chance of a part is its frontal
    /// area. A destroyed part cannot be hit.
    /// </summary>
    public static PawnBodyPartIndex SelectStrikeZone(ulong strikeSeed, in PawnHealthSet health)
    {
        float total = 0.0f;
        for (int i = 0; i < ExternalFrontalArea.Length; i++)
        {
            if (health.GetPartEfficiency((PawnBodyPartIndex)i) > 0.0f) total += ExternalFrontalArea[i];
        }
        if (total <= 0.0f) return PawnBodyPartIndex.Torso;

        float pick = SeedUnit(strikeSeed, 1) * total;

        var last = PawnBodyPartIndex.Torso;
        for (int i = 0; i < ExternalFrontalArea.Length; i++)
        {
            if (ExternalFrontalArea[i] <= 0.0f || health.GetPartEfficiency((PawnBodyPartIndex)i) <= 0.0f) continue;
            last = (PawnBodyPartIndex)i;
            pick -= ExternalFrontalArea[i];
            if (pick < 0.0f) return last;
        }
        return last;
    }

    /// <summary>The natural weapon (claw, fang, horn, tail) of a beast as a striker.</summary>
    public static StrikerGeometry CreateNaturalWeaponStriker(in DfBeastDescriptor beast, in AnatomicalCombatSettings settings) =>
        new(
            massKg: beast.MassKg * settings.NaturalWeaponMassFraction,
            velocityMs: settings.NaturalStrikeSpeedMs,
            contactAreaMm2: beast.StrikerContactAreaMm2,
            sharpnessRatio: beast.NaturalSharpnessRatio,
            strikerMaterial: MaterialId.Bone);

    /// <summary>
    /// A necromantic thrall (a reanimated limb or body part) as a striker: the full mass of the thrall moves at the
    /// natural strike speed, with its own contact area and sharpness.
    /// </summary>
    public static StrikerGeometry CreateThrallStriker(in Chimera.Core.Macro.History.DfReanimatedThrall thrall, in AnatomicalCombatSettings settings) =>
        new(
            massKg: thrall.MassKg,
            velocityMs: settings.NaturalStrikeSpeedMs,
            contactAreaMm2: thrall.NaturalContactAreaMm2,
            sharpnessRatio: thrall.StrikeSharpnessRatio,
            strikerMaterial: MaterialId.Bone);

    /// <summary>Builds an unarmed striker geometry for a social brawl punch, kick, headbutt, or grapple.</summary>
    public static StrikerGeometry CreateBrawlStriker(in BrawlStrikeAttempt strike)
    {
        float strikeSpeedMs = strike.StrikeType switch
        {
            BrawlStrikeType.JabPunch => 9.5f * strike.AttackerPhysicalProwess,
            BrawlStrikeType.HeavyHook => 12.0f * strike.AttackerPhysicalProwess,
            BrawlStrikeType.RecklessKick => 14.0f * strike.AttackerPhysicalProwess,
            BrawlStrikeType.Headbutt => 7.0f * strike.AttackerPhysicalProwess,
            BrawlStrikeType.WildGrapple => 5.0f * strike.AttackerPhysicalProwess,
            _ => 8.0f * strike.AttackerPhysicalProwess
        };
        if (strike.HasBrawlerTrait) strikeSpeedMs *= 1.25f;
        if (strike.HasBloodlustTrait) strikeSpeedMs *= 1.15f;

        float limbFraction = strike.StrikeType == BrawlStrikeType.RecklessKick ? 0.12f : 0.045f;
        float contactAreaMm2 = strike.StrikeType == BrawlStrikeType.RecklessKick ? 4500.0f : 1200.0f;
        float sharpnessRatio = strike.HasBloodlustTrait ? 0.06f : 0.04f;
        return new StrikerGeometry(
            massKg: strike.AttackerMassKg * limbFraction,
            velocityMs: strikeSpeedMs,
            contactAreaMm2: contactAreaMm2,
            sharpnessRatio: sharpnessRatio,
            strikerMaterial: MaterialId.Bone);
    }

    /// <summary>
    /// Routes a social brawl strike through <see cref="ResolveStrike"/> (anatomical tissue layers, part damage,
    /// bleeding, and amputation) instead of fixed damage.
    /// </summary>
    public static AnatomicalStrikeReport ResolveSocialBrawlStrike(
        in BrawlStrikeAttempt strike,
        ulong strikeSeed,
        in AnatomicalCombatSettings settings,
        HumanoidCombatAnatomy defenderAnatomy,
        ref PawnHealthSet defenderHealth,
        bool victimPinned = false)
    {
        StrikerGeometry striker = CreateBrawlStriker(in strike);
        return ResolveStrike(in striker, strikeSeed, in settings, defenderAnatomy, ref defenderHealth, victimPinned);
    }

    /// <summary>Maps an anatomical body part to its <c>HumanoidVoxelRigNode</c> limb id (1..7), or 0 if not mapped.</summary>
    public static byte RigLimbIdFor(PawnBodyPartIndex part) => part switch
    {
        PawnBodyPartIndex.Neck or PawnBodyPartIndex.Head => 1,
        PawnBodyPartIndex.LeftClavicle or PawnBodyPartIndex.LeftArm or PawnBodyPartIndex.LeftHand => 2,
        PawnBodyPartIndex.RightClavicle or PawnBodyPartIndex.RightArm or PawnBodyPartIndex.RightHand => 3,
        PawnBodyPartIndex.LeftLeg or PawnBodyPartIndex.LeftFoot => 4,
        PawnBodyPartIndex.RightLeg or PawnBodyPartIndex.RightFoot => 5,
        PawnBodyPartIndex.LeftEar => 6,
        PawnBodyPartIndex.RightEar => 7,
        _ => 0
    };

    /// <summary>
    /// Emits a <see cref="SeveredLimbRenderEvent"/> when a strike amputates a rig-visible appendage.
    /// Zero heap allocations.
    /// </summary>
    public static bool TryCreateSeveredLimbEvent(
        ulong victimEntityId,
        in AnatomicalStrikeReport report,
        Vector3 victimPosition,
        Vector3 strikerPosition,
        float strikeSpeedMs,
        Vector4 limbColor,
        out SeveredLimbRenderEvent limbEvent)
    {
        limbEvent = default;
        if (!report.Severed) return false;
        byte rigPartId = RigLimbIdFor(report.Part);
        if (rigPartId == 0) return false;

        Vector3 away = victimPosition - strikerPosition;
        away = away.LengthSquared() > float.Epsilon ? Vector3.Normalize(away) : Vector3.UnitZ;
        Vector3 dimensions = PawnBodyPartRegistry.GetPart(report.Part).LocalBoxSize;
        float limbLengthM = MathF.Max(0.1f, dimensions.Y);
        Vector3 spinAxis = Vector3.Cross(Vector3.UnitY, away);
        float spinRate = strikeSpeedMs / limbLengthM;

        limbEvent = new SeveredLimbRenderEvent(
            VictimEntityId: victimEntityId,
            PartId: rigPartId,
            WorldPosition: victimPosition,
            LinearVelocity: away * strikeSpeedMs,
            AngularVelocity: spinAxis * spinRate,
            Dimensions: dimensions,
            BaseColor: limbColor);
        return true;
    }

    /// <summary>
    /// Resolves one strike: selects the body part, runs the tissue layer physics, and applies the wound to the
    /// health set (part damage, amputation). The wound adds its bleed rate to the open wounds of the victim.
    /// </summary>
    /// <summary>
    /// True when a solid voxel is right behind the victim at chest height, in the direction of the strike. Then the
    /// body cannot move away and the strike delivers its full energy. The probe is half the torso depth plus the slider
    /// gap CombatPinnedWallGap behind the body centre. Water, air and other fluids do not pin a body.
    /// </summary>
    public static bool IsPinnedAgainstVoxels(IVoxelVolume world, Vector3 victimFeet, Vector3 strikerPosition, in AnatomicalCombatSettings settings)
    {
        ArgumentNullException.ThrowIfNull(world);
        Vector3 away = victimFeet - strikerPosition;
        away.Y = 0.0f;
        if (away.LengthSquared() <= float.Epsilon) return false;
        away = Vector3.Normalize(away);
        ref readonly BodyPartInfo torso = ref PawnBodyPartRegistry.GetPart(PawnBodyPartIndex.Torso);
        float distance = (torso.LocalBoxSize.Z * 0.5f) + MathF.Max(0.0f, settings.PinnedWallGapM);
        Vector3 behind = victimFeet + (away * distance) + new Vector3(0.0f, torso.LocalBoxCenter.Y, 0.0f);
        return world.GetVoxel((int)MathF.Floor(behind.X), (int)MathF.Floor(behind.Y), (int)MathF.Floor(behind.Z)).IsSolid;
    }

    public static AnatomicalStrikeReport ResolveStrike(
        in StrikerGeometry striker,
        ulong strikeSeed,
        in AnatomicalCombatSettings settings,
        HumanoidCombatAnatomy anatomy,
        ref PawnHealthSet health,
        bool victimPinned = false)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        PawnBodyPartIndex zone = SelectStrikeZone(strikeSeed, in health);
        ref DfBodyPartAnatomy tissue = ref anatomy.GetPart(zone);
        StrikerGeometry spread = StrikerWithSpread(in striker, strikeSeed, in settings);
        StrikerGeometry onPart = EffectiveStrikerOnPart(in spread, zone, in settings, in health, victimPinned);
        anatomy.TicksSinceLastStrike = 0; // the victim is in the fight: its heart output rises
        DfWoundOutcome wound = DfAnatomicalDamageEvaluator.EvaluateStrike(ref tissue, in onPart);

        // Part damage: the depth of the cut as a fraction of the radius of the part. A cut through the full
        // tissue wall of a thick part (torso, skull, thigh) is a smaller fraction of the part than the same cut in a hand.
        ref readonly BodyPartInfo info = ref PawnBodyPartRegistry.GetPart(zone);
        float cutDepthMm = 0.0f;
        for (int layer = 0; layer <= wound.PenetratedLayerIndex && layer < tissue.LayerCount; layer++)
        {
            cutDepthMm += tissue.GetLayer(layer).ThicknessMm;
        }
        float depthFraction = Math.Clamp(cutDepthMm / MathF.Max(PartRadiusMm[(int)zone], float.Epsilon), 0.0f, 1.0f);
        float damage = info.MaxHp * depthFraction;

        // The trunk cannot leave the body: there, a cut through the bone is a broken bone and a deep wound.
        bool severed = wound.SeveredLimb && Severable[(int)zone];
        if (wound.SeveredLimb && !severed) tissue.IsAmputated = false;

        bool destroyed;
        if (severed)
        {
            health.AmputatePart(zone);
            destroyed = true;
        }
        else
        {
            destroyed = health.InflictDamage(zone, damage);
        }
        if (destroyed) CloseWoundsBelow(anatomy, zone); // the stump wound carries the bleed of the lost parts

        // Organs: when the contact patch went through the bone layer of the wall (momentum is left), the rest of the
        // strike goes on along its path into the part and hits the first organ whose box the path crosses.
        PawnBodyPartIndex organ = PawnBodyPartIndex.Count;
        float organDamage = 0.0f;
        if (!severed && !health.IsDead && wound.PenetratedLayerIndex >= tissue.LayerCount - 1 && wound.RemainingMomentum > 0.0f && onPart.MassKg > 0.0f)
        {
            organ = OrganOnStrikePath(zone, strikeSeed, in health);
            if (organ != PawnBodyPartIndex.Count)
            {
                organDamage = StrikeOrgan(organ, in onPart, wound.RemainingMomentum / onPart.MassKg, anatomy, in settings, ref health);
            }
        }

        return new AnatomicalStrikeReport(zone, wound.PenetratedLayerIndex, wound.BoneFractured, severed, destroyed, damage, wound.BleedRateAddedMlPerTick, health.IsDead, organ, organDamage);
    }

    /// <summary>
    /// A severed or destroyed part takes its child parts with it. Their open wounds have no blood supply any more:
    /// their bleed rate goes to 0. The wound of the part itself (the stump) carries the bleed.
    /// </summary>
    private static void CloseWoundsBelow(HumanoidCombatAnatomy anatomy, PawnBodyPartIndex lost)
    {
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            for (int p = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).ParentIndex; p >= 0; p = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)p).ParentIndex)
            {
                if (p == (int)lost)
                {
                    anatomy.GetPart((PawnBodyPartIndex)i).CurrentBleedRateMlPerTick = 0.0f;
                    break;
                }
            }
        }
    }

    /// <summary>True for an organ that a strike can reach through the wall: brain, heart, lungs and gut (stomach).</summary>
    public static bool IsOrgan(PawnBodyPartIndex part) => part is PawnBodyPartIndex.Brain or PawnBodyPartIndex.Heart
        or PawnBodyPartIndex.LeftLung or PawnBodyPartIndex.RightLung or PawnBodyPartIndex.Stomach;

    private static bool IsInside(PawnBodyPartIndex organ, PawnBodyPartIndex zone)
    {
        for (int p = PawnBodyPartRegistry.GetPart(organ).ParentIndex; p >= 0; p = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)p).ParentIndex)
        {
            if (p == (int)zone) return true;
        }
        return false;
    }

    /// <summary>
    /// The organ on the path of a strike that went through the wall of a part. The path enters the front face of the
    /// part box at a point from the strike seed (SplitMix64 values 4 and 5: across and up) and goes straight in. The
    /// first organ (nearest to the front) whose box holds that point in its front view is hit. Count = no organ.
    /// </summary>
    public static PawnBodyPartIndex OrganOnStrikePath(PawnBodyPartIndex zone, ulong strikeSeed, in PawnHealthSet health)
    {
        ref readonly BodyPartInfo part = ref PawnBodyPartRegistry.GetPart(zone);
        float x = part.LocalBoxCenter.X + (part.LocalBoxSize.X * (SeedUnit(strikeSeed, 4) - 0.5f));
        float y = part.LocalBoxCenter.Y + (part.LocalBoxSize.Y * (SeedUnit(strikeSeed, 5) - 0.5f));
        var hit = PawnBodyPartIndex.Count;
        float hitFront = float.MinValue;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            var organ = (PawnBodyPartIndex)i;
            if (!IsOrgan(organ) || !IsInside(organ, zone) || health.GetPartEfficiency(organ) <= 0.0f) continue;
            ref readonly BodyPartInfo box = ref PawnBodyPartRegistry.GetPart(organ);
            if (MathF.Abs(x - box.LocalBoxCenter.X) > box.LocalBoxSize.X * 0.5f || MathF.Abs(y - box.LocalBoxCenter.Y) > box.LocalBoxSize.Y * 0.5f) continue;
            float front = box.LocalBoxCenter.Z + (box.LocalBoxSize.Z * 0.5f); // the body faces +Z (the eyes are at +Z)
            if (front > hitFront)
            {
                hit = organ;
                hitFront = front;
            }
        }
        return hit;
    }

    /// <summary>
    /// The rest of a strike in an organ: the same tissue physics and damage rule as a part (cut depth over the organ
    /// radius). Physiology comes from the health set: the brain sets consciousness (destroyed = dead), the lungs set
    /// breathing (less oxygen to the brain), and pain rises with the damage. A cut heart bleeds at the full heart output.
    /// </summary>
    private static float StrikeOrgan(PawnBodyPartIndex organ, in StrikerGeometry striker, float residualSpeedMs, HumanoidCombatAnatomy anatomy,
        in AnatomicalCombatSettings settings, ref PawnHealthSet health)
    {
        ref DfBodyPartAnatomy organTissue = ref anatomy.GetPart(organ);
        var rest = new StrikerGeometry(striker.MassKg, residualSpeedMs, striker.ContactAreaMm2, striker.SharpnessRatio, striker.StrikerMaterial);
        DfWoundOutcome wound = DfAnatomicalDamageEvaluator.EvaluateStrike(ref organTissue, in rest);
        organTissue.IsAmputated = false; // an organ stays in the body
        if (wound.PenetratedLayerIndex < 0) return 0.0f;

        float cutDepthMm = 0.0f;
        for (int layer = 0; layer <= wound.PenetratedLayerIndex && layer < organTissue.LayerCount; layer++)
        {
            cutDepthMm += organTissue.GetLayer(layer).ThicknessMm;
        }
        float damage = PawnBodyPartRegistry.GetPart(organ).MaxHp * Math.Clamp(cutDepthMm / MathF.Max(PartRadiusMm[(int)organ], float.Epsilon), 0.0f, 1.0f);
        if (organ == PawnBodyPartIndex.Heart)
        {
            // The heart pumps its blood out through the cut: the bleed is the share of the heart output that the depth
            // of the cut opens (a nick in the wall leaks, a cut through the wall lets the full output out).
            float depthFraction = Math.Clamp(cutDepthMm / MathF.Max(PartRadiusMm[(int)organ], float.Epsilon), 0.0f, 1.0f);
            organTissue.CurrentBleedRateMlPerTick = depthFraction * HeartOutputMlPerSecond(anatomy, in settings) / TicksPerSecond;
        }
        health.InflictDamage(organ, damage);
        return damage;
    }

    /// <summary>
    /// The heart output that limits the blood loss, ml/s: the resting output (slider CombatCardiacOutput), times the
    /// exertion factor while the victim is in a fight (struck within the last CombatExertionSeconds).
    /// </summary>
    public static float HeartOutputMlPerSecond(HumanoidCombatAnatomy anatomy, in AnatomicalCombatSettings settings)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        bool inFight = anatomy.TicksSinceLastStrike < settings.ExertionSeconds * TicksPerSecond;
        return settings.CardiacOutputMlPerSecond * (inFight ? MathF.Max(settings.ExertionCardiacFactor, 1.0f) : 1.0f);
    }

    /// <summary>
    /// One 60 Hz tick of bleeding: the open wounds take blood from the victim, and clotting lowers the bleed rate
    /// (exponential decay with the clotting time constant). The blood that all wounds lose in one tick is not more
    /// than the flow of the heart (HeartOutputMlPerSecond): a wound bleeds only the blood that the heart pumps to it.
    /// Call it one time for each tick.
    /// </summary>
    public static void StepBleeding(HumanoidCombatAnatomy anatomy, in AnatomicalCombatSettings settings, ref PawnHealthSet health)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        if (anatomy.TicksSinceLastStrike < int.MaxValue) anatomy.TicksSinceLastStrike++;
        float rate = anatomy.ActiveBleedMlPerTick;
        if (rate <= 0.0f) return;

        float bloodVolumeMl = MathF.Max(settings.HumanoidBloodVolumeMl, float.Epsilon);
        float lossMl = MathF.Min(rate, HeartOutputMlPerSecond(anatomy, in settings) / TicksPerSecond);
        health.BloodLoss = Math.Clamp(health.BloodLoss + (lossMl / bloodVolumeMl), 0.0f, 1.0f);

        // Each wound clots by itself: a wound is closed when its own rate is below the numeric floor.
        float clotting = MathF.Exp(-1.0f / MathF.Max(settings.ClottingSeconds * TicksPerSecond, 1.0f));
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            ref DfBodyPartAnatomy part = ref anatomy.GetPart((PawnBodyPartIndex)i);
            float partRate = part.CurrentBleedRateMlPerTick * clotting;
            part.CurrentBleedRateMlPerTick = partRate < ClosedWoundMlPerTick ? 0.0f : partRate;
        }
    }

    /// <summary>The item that a bandage uses: one roll of woven cloth (1.2 kg, from the item registry).</summary>
    public const SimItemArchetypeId BandageItem = SimItemArchetypeId.WovenClothRoll;

    /// <summary>
    /// Takes one bandage item (a woven cloth roll) out of a container. Returns false, and changes nothing, when the
    /// container has no such item.
    /// </summary>
    public static bool TryTakeBandageItem(SimItemContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        for (int i = 0; i < container.Capacity; i++)
        {
            if (container.IsSlotOccupied(i) && container.GetSlot(i).Archetype == BandageItem)
            {
                return container.TryExtractItem(i, out _);
            }
        }
        return false;
    }

    /// <summary>The number of bandage items in a container.</summary>
    public static int CountBandageItems(SimItemContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        int count = 0;
        for (int i = 0; i < container.Capacity; i++)
        {
            if (container.IsSlotOccupied(i) && container.GetSlot(i).Archetype == BandageItem) count++;
        }
        return count;
    }

    /// <summary>
    /// The bleed rate of the wounds that a bandage can close, ml for each tick: all open wounds except the organ
    /// wounds. An organ bleeds inside the body, and a cloth roll cannot reach it.
    /// </summary>
    public static float BandageableBleedMlPerTick(HumanoidCombatAnatomy anatomy)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        float rate = 0.0f;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            if (!IsOrgan((PawnBodyPartIndex)i)) rate += anatomy.GetPart((PawnBodyPartIndex)i).CurrentBleedRateMlPerTick;
        }
        return rate;
    }

    /// <summary>
    /// A bandage on all open outside wounds: their bleeding stops at once. An organ wound (internal bleeding) stays
    /// open. Returns the bleed rate that stopped, ml for each tick.
    /// </summary>
    public static float ApplyBandage(HumanoidCombatAnatomy anatomy)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        float stopped = 0.0f;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            if (IsOrgan((PawnBodyPartIndex)i)) continue;
            ref DfBodyPartAnatomy part = ref anatomy.GetPart((PawnBodyPartIndex)i);
            stopped += part.CurrentBleedRateMlPerTick;
            part.CurrentBleedRateMlPerTick = 0.0f;
        }
        return stopped;
    }

    /// <summary>
    /// One 60 Hz tick of healing for a living victim. A closed wound heals: the part health comes back at the rate
    /// of the slider CombatWoundHealTime, and the tissue damage and pain of the part fall with it. A part with an
    /// open wound does not heal. A part with no health (severed or destroyed) does not grow back. When no wound is
    /// open, the body makes new blood at the rate of the slider CombatBloodRecoveryTime. Pain falls at the heal rate.
    /// </summary>
    public static unsafe void StepHealing(HumanoidCombatAnatomy anatomy, in AnatomicalCombatSettings settings, ref PawnHealthSet health)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        if (health.IsDead) return;

        float healFractionPerTick = 1.0f / MathF.Max(settings.WoundHealSeconds * TicksPerSecond, 1.0f);
        bool anyOpenWound = false;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            ref DfBodyPartAnatomy tissue = ref anatomy.GetPart((PawnBodyPartIndex)i);
            if (tissue.CurrentBleedRateMlPerTick > 0.0f)
            {
                anyOpenWound = true;
                continue;
            }

            float hp = health.PartHealth[i];
            float maxHp = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).MaxHp;
            if (hp <= 0.0f || hp >= maxHp || maxHp <= 0.0f) continue;

            float oldDamage = 1.0f - (hp / maxHp);
            float newHp = MathF.Min(maxHp, hp + (maxHp * healFractionPerTick));
            health.PartHealth[i] = newHp;
            float remaining = (1.0f - (newHp / maxHp)) / oldDamage; // oldDamage > 0 here
            tissue.AccumulatedDamage *= remaining;
            tissue.PainLevel *= remaining;
        }

        health.Pain = MathF.Max(0.0f, health.Pain - healFractionPerTick);
        if (!anyOpenWound)
        {
            health.BloodLoss = MathF.Max(0.0f, health.BloodLoss - (1.0f / MathF.Max(settings.BloodRecoverySeconds * TicksPerSecond, 1.0f)));
        }
    }

    /// <summary>Full heal (a debug command): full health, full tissue layers, no open wound, no blood loss.</summary>
    public static void HealFully(HumanoidCombatAnatomy anatomy, ref PawnHealthSet health)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        health = PawnHealthSet.CreateFresh();
        anatomy.Reset();
    }

    /// <summary>The condition of one body part: severed, destroyed, bleeding, healing or intact.</summary>
    public static HumanoidPartCondition GetPartCondition(HumanoidCombatAnatomy anatomy, in PawnHealthSet health, PawnBodyPartIndex part)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        float efficiency = health.GetPartEfficiency(part);
        if (efficiency <= 0.0f)
        {
            // A part is severed when it or a parent part was cut off.
            for (int p = (int)part; p >= 0; p = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)p).ParentIndex)
            {
                if (anatomy.GetPart((PawnBodyPartIndex)p).IsAmputated) return HumanoidPartCondition.Severed;
            }
            return HumanoidPartCondition.Destroyed;
        }
        if (anatomy.GetPart(part).CurrentBleedRateMlPerTick > 0.0f) return HumanoidPartCondition.Bleeding;
        return efficiency < 1.0f ? HumanoidPartCondition.Healing : HumanoidPartCondition.Intact;
    }

    /// <summary>
    /// Counts the ticks that the victim is dead. Returns true on the tick that the respawn is due: the victim
    /// then has full health, full tissue layers and no open wound. Call it one time for each 60 Hz tick.
    /// </summary>
    public static bool StepRespawn(in AnatomicalCombatSettings settings, HumanoidCombatAnatomy anatomy, ref PawnHealthSet health, ref int ticksDead)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        if (!health.IsDead)
        {
            ticksDead = 0;
            return false;
        }

        ticksDead++;
        if (ticksDead < settings.RespawnDelaySeconds * TicksPerSecond) return false;

        ticksDead = 0;
        health = PawnHealthSet.CreateFresh();
        anatomy.Reset();
        return true;
    }

    /// <summary>
    /// Evaluates continuous visceral intimidation produced by an anatomical strike from live <see cref="DfBodyPartAnatomy"/>
    /// tissue trauma, vascular hemorrhage, bone fracture, limb severing mass, and visual exposure.
    /// Zero heap allocations and zero hardcoded part-ID branches.
    /// </summary>
    public static VisceralIntimidationEvent EvaluateVisceralIntimidation(
        ulong strikerEntityId,
        ulong victimEntityId,
        in AnatomicalStrikeReport report,
        in DfBodyPartAnatomy struckPartAnatomy,
        Vector3 strikeWorldPosition,
        in AnatomicalCombatSettings settings)
    {
        if ((uint)report.Part >= PawnBodyPartRegistry.TotalParts)
        {
            return default;
        }

        bool isSevered = report.Severed || struckPartAnatomy.IsAmputated;
        if (report.DeepestLayer < 0 && report.DamageApplied <= 0.0f && !isSevered && !report.VictimDied)
        {
            return new VisceralIntimidationEvent(
                strikerEntityId,
                victimEntityId,
                report.Part,
                strikeWorldPosition,
                SeveredLimbMassKg: 0.0f,
                LimbVisibility01: 0.0f,
                WoundSeverity01: 0.0f,
                IntimidationIntensity01: 0.0f,
                RadiusMeters: settings.Visceral.WitnessRadiusM,
                MaxMoraleDelta: settings.Visceral.MoraleScale,
                MaxFearDelta: settings.Visceral.FearScale,
                IsSevered: false,
                VictimDied: false);
        }

        float partMassKg = PartMassKg(report.Part, in settings);
        float bodyMassKg = MathF.Max(settings.HumanoidBodyMassKg, float.Epsilon);
        float massFraction = Math.Clamp(partMassKg / bodyMassKg, 0.0f, 1.0f);
        float severedLimbMassKg = isSevered ? partMassKg : 0.0f;

        float maxExternalArea = MathF.Max(ExternalFrontalArea[(int)PawnBodyPartIndex.Torso], float.Epsilon);
        float areaRatio = Math.Clamp(ExternalFrontalArea[(int)report.Part] / maxExternalArea, 0.0f, 1.0f);
        float rigVisibility = RigLimbIdFor(report.Part) != 0 ? 1.0f : 0.5f;
        float limbVisibility01 = Math.Clamp(MathF.Sqrt(areaRatio) * rigVisibility, 0.0f, 1.0f);
        if (isSevered && limbVisibility01 <= 0.0f)
        {
            limbVisibility01 = Math.Clamp(MathF.Pow(massFraction, settings.Visceral.SeverMassExponent), 0.0f, 1.0f);
        }

        float maxHp = MathF.Max(PawnBodyPartRegistry.GetPart(report.Part).MaxHp, float.Epsilon);
        float damageRatio = Math.Clamp(report.DamageApplied / maxHp, 0.0f, 1.0f);
        float layerRatio = report.DeepestLayer >= 0
            ? Math.Clamp((report.DeepestLayer + 1.0f) / MathF.Max(struckPartAnatomy.LayerCount, 1), 0.0f, 1.0f)
            : 0.0f;
        float cardiacPerTick = MathF.Max(settings.CardiacOutputMlPerSecond / TicksPerSecond, float.Epsilon);
        float bleedRatio = Math.Clamp(
            MathF.Max(struckPartAnatomy.CurrentBleedRateMlPerTick, report.BleedRateAddedMlPerTick) / cardiacPerTick,
            0.0f,
            1.0f);
        float painRatio = Math.Clamp(
            struckPartAnatomy.PainLevel / MathF.Max(struckPartAnatomy.TotalThicknessMm * 3.0f, 1.0f),
            0.0f,
            1.0f);
        float organRatio = report.OrganHit != PawnBodyPartIndex.Count
            ? Math.Clamp(report.OrganDamageApplied / MathF.Max(PawnBodyPartRegistry.GetPart(report.OrganHit).MaxHp, float.Epsilon), 0.0f, 1.0f)
            : 0.0f;
        float fractureTerm = report.BoneFractured ? 1.0f : 0.0f;

        float rawSeverity = (0.28f * damageRatio)
                          + (0.20f * layerRatio)
                          + (0.18f * bleedRatio)
                          + (0.12f * painRatio)
                          + (0.12f * fractureTerm)
                          + (0.10f * organRatio);
        float woundSeverity01 = Math.Clamp(rawSeverity * settings.Visceral.SeverityWeight, 0.0f, 1.0f);

        float severMassTerm = isSevered
            ? Math.Clamp(MathF.Pow(massFraction, settings.Visceral.SeverMassExponent), 0.0f, 1.0f)
            : 0.0f;
        float deathTerm = report.VictimDied ? 1.0f : 0.0f;

        float intimidationIntensity01 = Math.Clamp(
            (woundSeverity01 * (0.35f + (0.65f * limbVisibility01)))
            + (0.40f * severMassTerm * limbVisibility01)
            + (0.25f * deathTerm),
            0.0f,
            1.0f);

        return new VisceralIntimidationEvent(
            strikerEntityId,
            victimEntityId,
            report.Part,
            strikeWorldPosition,
            severedLimbMassKg,
            limbVisibility01,
            woundSeverity01,
            intimidationIntensity01,
            settings.Visceral.WitnessRadiusM,
            settings.Visceral.MoraleScale,
            settings.Visceral.FearScale,
            isSevered,
            report.VictimDied);
    }

    /// <summary>
    /// Computes continuous spatial and psychological attenuation for a single witness observing a
    /// <see cref="VisceralIntimidationEvent"/>. Zero heap allocations.
    /// </summary>
    public static bool EvaluateWitnessVisceralDelta(
        in VisceralIntimidationEvent intimidation,
        Vector3 witnessPosition,
        bool hasLineOfSight,
        float witnessAggression01,
        float witnessFearResistance01,
        out float fearDelta,
        out float moraleDelta,
        out float intimidationPressure01)
    {
        fearDelta = 0.0f;
        moraleDelta = 0.0f;
        intimidationPressure01 = 0.0f;

        if (!intimidation.HasIntimidation || !hasLineOfSight || intimidation.RadiusMeters <= float.Epsilon)
        {
            return false;
        }

        float dist = Vector3.Distance(intimidation.WorldPosition, witnessPosition);
        if (dist >= intimidation.RadiusMeters)
        {
            return false;
        }

        float proximity = 1.0f - Math.Clamp(dist / intimidation.RadiusMeters, 0.0f, 1.0f);
        float spatialFalloff = proximity * proximity;
        float resistance = Math.Clamp(witnessFearResistance01, 0.0f, 1.0f);
        float aggression = Math.Clamp(witnessAggression01, 0.0f, 1.0f);
        float sensitivity = Math.Clamp(1.0f - (0.65f * resistance), 0.15f, 1.25f);

        intimidationPressure01 = Math.Clamp(intimidation.IntimidationIntensity01 * spatialFalloff * sensitivity, 0.0f, 1.0f);
        fearDelta = intimidation.MaxFearDelta * intimidationPressure01;
        moraleDelta = -intimidation.MaxMoraleDelta * intimidationPressure01 * (1.0f - (0.45f * aggression));
        return intimidationPressure01 > 0.0f;
    }
}
