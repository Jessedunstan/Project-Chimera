using System;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;

namespace Chimera.Core.Macro.Anatomy;

/// <summary>Result of one physical strike on a humanoid body.</summary>
public readonly record struct AnatomicalStrikeReport(
    PawnBodyPartIndex Part,
    int DeepestLayer,           // -1 = deflected, 0 = skin, 1 = fat, 2 = muscle, 3 = bone
    bool BoneFractured,
    bool Severed,
    bool PartDestroyed,
    float DamageApplied,
    float BloodLossAdded,
    bool VictimDied);

/// <summary>Combat parameters from the slider bank (no fixed values in the resolver).</summary>
public readonly struct AnatomicalCombatSettings
{
    /// <summary>Fraction of the body mass of an animal that is behind a strike of its natural weapon.</summary>
    public float NaturalWeaponMassFraction { get; }
    /// <summary>Speed of a natural weapon at contact, m/s.</summary>
    public float NaturalStrikeSpeedMs { get; }
    /// <summary>Time until a wound clots, s. A wound bleeds at its rate for this time.</summary>
    public float ClottingSeconds { get; }
    /// <summary>Blood volume of a humanoid victim, ml (body mass x blood volume for each kilogram).</summary>
    public float HumanoidBloodVolumeMl { get; }

    public AnatomicalCombatSettings(float naturalWeaponMassFraction, float naturalStrikeSpeedMs, float clottingSeconds, float humanoidBloodVolumeMl)
    {
        NaturalWeaponMassFraction = naturalWeaponMassFraction;
        NaturalStrikeSpeedMs = naturalStrikeSpeedMs;
        ClottingSeconds = clottingSeconds;
        HumanoidBloodVolumeMl = humanoidBloodVolumeMl;
    }

    public static AnatomicalCombatSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new AnatomicalCombatSettings(
            bank.GetSliderValue(SliderId.CombatNaturalWeaponMassFraction),
            bank.GetSliderValue(SliderId.CombatNaturalStrikeSpeed),
            bank.GetSliderValue(SliderId.CombatClottingTime),
            bank.GetSliderValue(SliderId.CombatHumanoidBodyMass) * bank.GetSliderValue(SliderId.CombatBloodVolumePerBodyMass));
    }
}

/// <summary>
/// The layered tissue state (skin, fat, muscle, bone) of each body part of one humanoid. Wounds stay in it.
/// </summary>
public sealed class HumanoidCombatAnatomy
{
    private readonly DfBodyPartAnatomy[] _parts = new DfBodyPartAnatomy[PawnBodyPartRegistry.TotalParts];

    public HumanoidCombatAnatomy()
    {
        for (int i = 0; i < _parts.Length; i++)
        {
            var index = (PawnBodyPartIndex)i;
            sbyte parent = PawnBodyPartRegistry.GetPart(index).ParentIndex;
            byte parentId = parent < 0 ? (byte)i : (byte)parent;
            _parts[i] = index is PawnBodyPartIndex.LeftEar or PawnBodyPartIndex.RightEar or PawnBodyPartIndex.Nose
                ? DfBodyPartAnatomy.CreateEarOrCartilageAppendage((byte)i, parentId)
                : DfBodyPartAnatomy.CreateStandardHumanoidLimb((byte)i, parentId);
        }
    }

    public ref DfBodyPartAnatomy GetPart(PawnBodyPartIndex part) => ref _parts[(int)part];
}

/// <summary>
/// Connects <see cref="DfAnatomicalDamageEvaluator"/> (tissue layer physics) to <see cref="PawnHealthSet"/>
/// (body part health, pain, blood). A strike hits one external body part; the chance of each part is its
/// frontal area. Zero heap allocations.
/// </summary>
public static class AnatomicalCombatResolver
{
    private const float TicksPerSecond = 60.0f; // fixed 60 Hz simulation rate (Law I)

    // Frontal area (m^2) of each part that an attacker can reach from outside; 0 for a part inside its parent.
    private static readonly float[] ExternalFrontalArea = BuildExternalFrontalAreas();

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

        // SplitMix64 finaliser: one uniform value in [0, 1) from the seed.
        ulong z = strikeSeed + 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        float pick = (z >> 40) / (float)(1UL << 24) * total;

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
    /// Resolves one strike: selects the body part, runs the tissue layer physics, and applies the wound to the
    /// health set (part damage, amputation, blood loss until the wound clots).
    /// </summary>
    public static AnatomicalStrikeReport ResolveStrike(
        in StrikerGeometry striker,
        ulong strikeSeed,
        in AnatomicalCombatSettings settings,
        HumanoidCombatAnatomy anatomy,
        ref PawnHealthSet health)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        PawnBodyPartIndex zone = SelectStrikeZone(strikeSeed, in health);
        ref DfBodyPartAnatomy tissue = ref anatomy.GetPart(zone);
        DfWoundOutcome wound = DfAnatomicalDamageEvaluator.EvaluateStrike(ref tissue, in striker);

        // Part damage: the fraction of the tissue layers that the strike went through.
        ref readonly BodyPartInfo info = ref PawnBodyPartRegistry.GetPart(zone);
        float depthFraction = (wound.PenetratedLayerIndex + 1) / (float)Math.Max(1, (int)tissue.LayerCount);
        float damage = info.MaxHp * depthFraction;

        bool destroyed;
        if (wound.SeveredLimb)
        {
            health.AmputatePart(zone);
            destroyed = true;
        }
        else
        {
            destroyed = health.InflictDamage(zone, damage);
        }

        // Blood: the wound bleeds at its rate until it clots.
        float bloodVolumeMl = MathF.Max(settings.HumanoidBloodVolumeMl, float.Epsilon);
        float bloodLoss = wound.BleedRateAddedMlPerTick * settings.ClottingSeconds * TicksPerSecond / bloodVolumeMl;
        health.BloodLoss = Math.Clamp(health.BloodLoss + bloodLoss, 0.0f, 1.0f);

        return new AnatomicalStrikeReport(zone, wound.PenetratedLayerIndex, wound.BoneFractured, wound.SeveredLimb, destroyed, damage, bloodLoss, health.IsDead);
    }
}
