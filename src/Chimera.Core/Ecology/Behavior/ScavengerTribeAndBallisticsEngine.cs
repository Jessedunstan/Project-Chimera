using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Voxels;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Ecology.Sliders;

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
    public float TribalKarmaScore { get; set; } = 0.0f; // Range: -100 to +100
    public float MuscleThrowMultiplier { get; set; } = 1.0f;

    public ReadOnlySpan<ScavengerTool> Inventory => _inventory.AsSpan();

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

        float speed = BaseThrowSpeedMps * Math.Clamp(MuscleThrowMultiplier, 0.5f, 2.5f);
        initialVelocity = Vector3.Normalize(targetDirection) * speed;
        projectileMassKg = spear.MassKg;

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
