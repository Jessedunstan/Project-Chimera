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
    float BleedRateAddedMlPerTick,
    bool VictimDied);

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

    public AnatomicalCombatSettings(float naturalWeaponMassFraction, float naturalStrikeSpeedMs, float clottingSeconds, float humanoidBloodVolumeMl, float respawnDelaySeconds)
    {
        RespawnDelaySeconds = respawnDelaySeconds;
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
            bank.GetSliderValue(SliderId.CombatHumanoidBodyMass) * bank.GetSliderValue(SliderId.CombatBloodVolumePerBodyMass),
            bank.GetSliderValue(SliderId.CombatHeroRespawnDelay));
    }
}

/// <summary>
/// The layered tissue state (skin, fat, muscle, bone) of each body part of one humanoid. Wounds stay in it.
/// </summary>
public sealed class HumanoidCombatAnatomy
{
    private readonly DfBodyPartAnatomy[] _parts = new DfBodyPartAnatomy[PawnBodyPartRegistry.TotalParts];

    public HumanoidCombatAnatomy() => Reset();

    /// <summary>Gives each body part its full tissue layers and closes all wounds.</summary>
    public void Reset()
    {
        ActiveBleedMlPerTick = 0.0f;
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

    /// <summary>Sum of the bleed rates of all open wounds, ml for each 60 Hz tick. Clotting makes it fall.</summary>
    public float ActiveBleedMlPerTick { get; internal set; }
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
    /// health set (part damage, amputation). The wound adds its bleed rate to the open wounds of the victim.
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

        anatomy.ActiveBleedMlPerTick += MathF.Max(0.0f, wound.BleedRateAddedMlPerTick);

        return new AnatomicalStrikeReport(zone, wound.PenetratedLayerIndex, wound.BoneFractured, severed, destroyed, damage, wound.BleedRateAddedMlPerTick, health.IsDead);
    }

    /// <summary>
    /// One 60 Hz tick of bleeding: the open wounds take blood from the victim, and clotting lowers the bleed rate
    /// (exponential decay with the clotting time constant). Call it one time for each tick.
    /// </summary>
    public static void StepBleeding(HumanoidCombatAnatomy anatomy, in AnatomicalCombatSettings settings, ref PawnHealthSet health)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        float rate = anatomy.ActiveBleedMlPerTick;
        if (rate <= 0.0f) return;

        float bloodVolumeMl = MathF.Max(settings.HumanoidBloodVolumeMl, float.Epsilon);
        health.BloodLoss = Math.Clamp(health.BloodLoss + (rate / bloodVolumeMl), 0.0f, 1.0f);

        rate *= MathF.Exp(-1.0f / MathF.Max(settings.ClottingSeconds * TicksPerSecond, 1.0f));
        anatomy.ActiveBleedMlPerTick = rate < ClosedWoundMlPerTick ? 0.0f : rate;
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
}
