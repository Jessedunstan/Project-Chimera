using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Voxels;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Ecology.Sliders;
using Chimera.Core.Genetics;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Core.Ecology.Behavior;

/// <summary>
/// Unmanaged tool or weapon carried by a Scavenger.
/// </summary>
public struct ScavengerTool
{
    public bool IsPresent;
    public bool IsSpear;
    public bool IsExplosive;
    public bool IsPearl;
    public float MassKg;
    public float SharpnessRatio;
    public float ContactAreaMm2;

    public static ScavengerTool CreateSpear(float massKg = 1.2f) => new()
    {
        IsPresent = true,
        IsSpear = true,
        IsExplosive = false,
        IsPearl = false,
        MassKg = massKg,
        SharpnessRatio = 1.8f,
        ContactAreaMm2 = 3.5f
    };

    public static ScavengerTool CreatePearl(float massKg = 0.4f) => new()
    {
        IsPresent = true,
        IsSpear = false,
        IsExplosive = false,
        IsPearl = true,
        MassKg = massKg,
        SharpnessRatio = 0.2f,
        ContactAreaMm2 = 25.0f
    };

    public static ScavengerTool CreateExplosiveBomb(float massKg = 0.8f) => new()
    {
        IsPresent = true,
        IsSpear = false,
        IsExplosive = true,
        IsPearl = false,
        MassKg = massKg,
        SharpnessRatio = 0.5f,
        ContactAreaMm2 = 18.0f
    };
}

/// <summary>
/// 3D Scavenger Micro-Tribe, Muscle Ballistics and Karma Social Engine.
/// Direct 3D adaptation of Rain World's Scavengers:
/// - Unmanaged 3-slot tool inventory (Spears, Pearls, Explosives).
/// - Muscle-driven 3D ballistic spear throw trajectory with kinetic shear impact.
/// - Dynamic tribal karma web (-100 to +100) modulating trade, toll-booth passage, and kill squads.
/// Discrete 60Hz micro-ticks with ZERO steady-state heap allocations.
/// </summary>
public sealed class ScavengerTribeAndBallisticsEngine
{
    public const int MaxInventorySlots = 3;
    public const float BaseThrowSpeedMps = 24.0f;

    private readonly ScavengerTool[] _inventory = new ScavengerTool[MaxInventorySlots];
    public CreatureEcologyVitality Vitality = CreatureEcologyVitality.Create(0x5CA7Eu, TrophicLevel.PrimaryConsumer, isNocturnal: false);
    public CreatureSomaticState Somatic = CreatureSomaticState.Create(0x5CA7Eu, isNocturnal: false, isCarnivore: false);
    public float TribalKarmaScore { get; set; } = 0.0f; // Range: -100 to +100
    public float MuscleThrowMultiplier { get; set; } = 1.0f;
    public float BodyMassKg { get; set; } = 42.0f;
    public float TotalConsumedBiomassKg => Somatic.TotalConsumedBiomassKg;

    public ReadOnlySpan<ScavengerTool> Inventory => _inventory.AsSpan();

    public void ApplyGenome(in MultiSpeciesGenome genome)
    {
        Somatic.ApplyGenome(in genome);
        Vitality.BodyScale = Somatic.SizeScale;
        Vitality.MetabolicRate = Somatic.MetabolismScale;
    }

    public void ApplyGenome(in DwarfGenome genome)
    {
        Somatic.ApplyGenome(in genome);
        Vitality.BodyScale = Somatic.SizeScale;
        Vitality.MetabolicRate = Somatic.MetabolismScale;
    }

    public float DrainConsumedBiomassDeltaKg() => Somatic.DrainBiomassDeltaKg();

    public ScavengerTribeAndBallisticsEngine(float initialKarma = 0.0f)
    {
        TribalKarmaScore = Math.Clamp(initialKarma, -100.0f, 100.0f);
        // Default spawn: 1 spear and 1 pearl
        _inventory[0] = ScavengerTool.CreateSpear();
        _inventory[1] = ScavengerTool.CreatePearl();
        _inventory[2] = default;
    }

    /// <summary>
    /// Computes social stance of tribe toward an individual or species.
    /// </summary>
    public ScavengerSocialStance EvaluateStance()
    {
        if (TribalKarmaScore < -30.0f) return ScavengerSocialStance.KillOnSight;
        if (TribalKarmaScore <= 20.0f) return ScavengerSocialStance.WaryDefensive;
        if (TribalKarmaScore <= 70.0f) return ScavengerSocialStance.TollAllowedAndTrade;
        return ScavengerSocialStance.ChieftainEscort;
    }

    /// <summary>
    /// Processes a pearl or gift donation, increasing karma.
    /// </summary>
    public void ReceiveGift(ScavengerTool gift)
    {
        if (gift.IsPearl)
        {
            TribalKarmaScore = Math.Clamp(TribalKarmaScore + 25.0f, -100.0f, 100.0f);
        }
        else if (gift.IsSpear)
        {
            TribalKarmaScore = Math.Clamp(TribalKarmaScore + 10.0f, -100.0f, 100.0f);
        }

        // Store into first open slot
        for (int i = 0; i < MaxInventorySlots; i++)
        {
            if (!_inventory[i].IsPresent)
            {
                _inventory[i] = gift;
                break;
            }
        }
    }

    /// <summary>
    /// Registers aggressive offense (harming scavenger, theft, toll breach).
    /// </summary>
    public void RegisterTransgression(bool isLethalHarm)
    {
        float penalty = isLethalHarm ? 60.0f : 30.0f;
        TribalKarmaScore = Math.Clamp(TribalKarmaScore - penalty, -100.0f, 100.0f);
    }

    /// <summary>
    /// Steps discrete 60Hz diurnal somatic homeostasis, roosting/sleeping, and real foraging biomass consumption.
    /// </summary>
    public void StepSimulation(
        ulong microTickIndex,
        float daylight01 = 1.0f,
        bool isExerting = false,
        bool hasThreat = false,
        FoodWebEcosystem? foodWeb = null,
        float availableForageBiomassKg = 2.5f)
    {
        float dt = 1.0f / 60.0f;
        Somatic.StepSomatic(microTickIndex, dt, daylight01, isExerting, hasTarget: false, threatLevel01: hasThreat ? 0.75f : 0.0f);
        Vitality.Step(dt, daylight01, isExerting);

        if (Somatic.BehaviorMode == CreatureBehaviorMode.Foraging &&
            Somatic.Hunger01 > 0.30f &&
            (microTickIndex % 60UL) == 0UL)
        {
            float requestedKg = MathF.Min(availableForageBiomassKg, 1.5f * Somatic.SizeScale);
            if (requestedKg > 0.0f)
            {
                TryForageOrConsume(requestedKg, foodWeb, preyOrFloraSpeciesId: null, microTickIndex);
            }
        }

        Vitality.Hunger01 = Somatic.Hunger01;
        Vitality.Stamina01 = Somatic.Stamina01;
        Vitality.RestEnergy01 = 1.0f - Somatic.Fatigue01;
        Vitality.Fear01 = Somatic.Fear01;
    }

    /// <summary>
    /// Consumes foraged flora or prey biomass (updating FoodWebEcosystem if supplied) to restore Hunger01 & Stamina01.
    /// </summary>
    public float TryForageOrConsume(
        float requestedKg,
        FoodWebEcosystem? foodWeb = null,
        string? preyOrFloraSpeciesId = null,
        ulong microTickIndex = 0)
    {
        float bodyMass = MathF.Max(10.0f, BodyMassKg * Somatic.SizeScale);
        float consumed = Somatic.ConsumePreyBiomass(requestedKg, bodyMass, foodWeb, "Scavenger", preyOrFloraSpeciesId, TrophicLevel.PrimaryProducer, microTickIndex);
        if (consumed > 0.0f)
        {
            Vitality.ConsumeMeal(Math.Clamp(consumed / MathF.Max(1.0f, bodyMass * 0.20f), 0.05f, 1.0f), microTickIndex);
            Vitality.Hunger01 = Somatic.Hunger01;
            Vitality.Stamina01 = Somatic.Stamina01;
        }
        return consumed;
    }

    /// <summary>
    /// Gradually decays karma toward neutral baseline over time.
    /// </summary>
    public void StepKarmaDecay(float dtSeconds, float halfLifeHours = 1.0f)
    {
        float decayRate = 0.693147f / (halfLifeHours * 3600.0f);
        TribalKarmaScore *= MathF.Exp(-decayRate * dtSeconds);
    }

    /// <summary>
    /// Throws a carried spear along aim vector with muscle-driven launch velocity.
    /// Returns true if spear was thrown; outputs kinetic impulse and impact shear stress.
    /// </summary>
    public bool TryThrowSpear(
        Vector3 origin,
        Vector3 targetDirection,
        out Vector3 initialVelocity,
        out float projectileMassKg,
        out float estimatedImpactShearMpa)
    {
        initialVelocity = Vector3.Zero;
        projectileMassKg = 0.0f;
        estimatedImpactShearMpa = 0.0f;

        int spearIndex = -1;
        for (int i = 0; i < MaxInventorySlots; i++)
        {
            if (_inventory[i].IsPresent && _inventory[i].IsSpear)
            {
                spearIndex = i;
                break;
            }
        }

        if (spearIndex < 0 || targetDirection.LengthSquared() < 0.001f)
            return false;

        var spear = _inventory[spearIndex];
        _inventory[spearIndex] = default; // Item consumed

        float somaticMul = Somatic.SpeedScale * (0.75f + 0.25f * Somatic.Stamina01);
        float speed = BaseThrowSpeedMps * Math.Clamp(MuscleThrowMultiplier, 0.5f, 2.5f) * Math.Clamp(somaticMul, 0.5f, 1.8f);
        initialVelocity = Vector3.Normalize(targetDirection) * speed;
        projectileMassKg = spear.MassKg;
        Somatic.Stamina01 = Math.Clamp(Somatic.Stamina01 - 0.08f, 0.0f, 1.0f);
        Somatic.Fatigue01 = Math.Clamp(Somatic.Fatigue01 + 0.03f, 0.0f, 1.0f);
        Vitality.Stamina01 = Somatic.Stamina01;

        // Estimated impact shear stress: tau = (m * v * sharpness) / (A * dt) in MPa
        float momentum = projectileMassKg * speed;
        float contactDt = 0.001f;
        estimatedImpactShearMpa = (momentum * spear.SharpnessRatio) / (spear.ContactAreaMm2 * contactDt * 1e3f);

        return true;
    }
}

public enum ScavengerSocialStance : byte
{
    KillOnSight = 0,
    WaryDefensive = 1,
    TollAllowedAndTrade = 2,
    ChieftainEscort = 3
}
