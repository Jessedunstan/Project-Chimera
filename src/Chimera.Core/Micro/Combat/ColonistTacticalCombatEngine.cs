using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Micro.Combat;

/// <summary>
/// Tactical combat stance of a colony pawn when encountering cavern hostiles.
/// </summary>
public enum CombatStance : byte
{
    PassiveWandering = 0,
    AlertGuarded = 1,
    DefensiveShieldBrace = 2,
    MeleeCounterStrike = 3,
    TacticalDisengagement = 4
}

/// <summary>
/// Tactical strike outcome between a colonist and cavern hostile.
/// Blittable unmanaged struct. Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct TacticalCombatStrikeOutcome
{
    public bool IsDeflected { get; }
    public bool IsPenetrated { get; }
    public bool BoneFractured { get; }
    public float AppliedShearStressKpa { get; }
    public float DefenseYieldKpa { get; }
    public float KineticEnergyJoules { get; }
    public float DamageAbsorbedByArmor { get; }
    public float HealthDamageDealt { get; }
    public float BleedRateAdded { get; }

    public TacticalCombatStrikeOutcome(
        bool isDeflected,
        bool isPenetrated,
        bool boneFractured,
        float appliedShearStressKpa,
        float defenseYieldKpa,
        float kineticEnergyJoules,
        float damageAbsorbedByArmor,
        float healthDamageDealt,
        float bleedRateAdded)
    {
        IsDeflected = isDeflected;
        IsPenetrated = isPenetrated;
        BoneFractured = boneFractured;
        AppliedShearStressKpa = appliedShearStressKpa;
        DefenseYieldKpa = defenseYieldKpa;
        KineticEnergyJoules = kineticEnergyJoules;
        DamageAbsorbedByArmor = damageAbsorbedByArmor;
        HealthDamageDealt = healthDamageDealt;
        BleedRateAdded = bleedRateAdded;
    }
}

/// <summary>
/// Pure C# Phase 9 Shift 11 Tactical Combat Engine.
/// Resolves colonist threat reactions, active melee counter-strikes, and authentic
/// armor deflection against cavern troglodytes according to Dwarf Fortress yield tensors.
/// Zero heap allocations in 60Hz discrete tick loops.
/// </summary>
public static class ColonistTacticalCombatEngine
{
    public const float MeleeEngagementDistanceMeters = 3.2f;
    public const float ShieldBlockArcRadians = 1.85f; // ~106 degrees frontal blocking arc

    // Standard Bronze / Iron Cuirass Armor Properties
    public const float BronzeCuirassShearYieldKpa = 45000.0f; // 45 MPa
    public const float BronzeCuirassFractureKpa = 110000.0f; // 110 MPa
    public const float RoundShieldShearYieldKpa = 65000.0f;   // 65 MPa with bronze boss

    // Troglodyte Natural Weaponry & Hide Properties
    public const float TroglodyteClawMassKg = 1.4f;
    public const float TroglodyteClawVelocityMps = 8.5f;
    public const float TroglodyteClawSharpness = 0.68f;
    public const float TroglodyteClawContactAreaMm2 = 24.0f;

    public const float TroglodyteScaledHideYieldKpa = 1200.0f; // 1.2 MPa
    public const float TroglodyteScaledHideFractureKpa = 3400.0f;

    /// <summary>
    /// Evaluates proximity and heading to determine colonist tactical combat reaction.
    /// </summary>
    public static CombatStance EvaluateStance(
        Vector3 colonistPos,
        Vector3 troglodytePos,
        bool hasEquippedWeapon,
        bool hasEquippedShield,
        float colonistHealthFraction)
    {
        float distSq = Vector3.DistanceSquared(colonistPos, troglodytePos);
        if (distSq > MeleeEngagementDistanceMeters * MeleeEngagementDistanceMeters)
        {
            return distSq <= 8.0f * 8.0f ? CombatStance.AlertGuarded : CombatStance.PassiveWandering;
        }

        // Within melee strike reach
        if (colonistHealthFraction < 0.25f && !hasEquippedShield)
        {
            return CombatStance.TacticalDisengagement;
        }

        if (hasEquippedShield)
        {
            return CombatStance.DefensiveShieldBrace;
        }

        return hasEquippedWeapon ? CombatStance.MeleeCounterStrike : CombatStance.DefensiveShieldBrace;
    }

    /// <summary>
    /// Evaluates incoming Troglodyte claw strike against Colonist armor and defense.
    /// Demonstrates authentic Dwarf Fortress armor deflection: if claw shear stress < armor yield,
    /// the strike deflects with zero skin penetration and zero bleeding!
    /// </summary>
    public static TacticalCombatStrikeOutcome ResolveTroglodyteClawStrike(
        bool isWearingArmor,
        bool isBracingWithShield,
        float strikingAngleRelativeYaw)
    {
        float dt = 0.01666667f; // 60Hz discrete contact duration
        float momentum = TroglodyteClawMassKg * TroglodyteClawVelocityMps; // 11.9 kg*m/s
        float kineticEnergy = 0.5f * TroglodyteClawMassKg * TroglodyteClawVelocityMps * TroglodyteClawVelocityMps; // 50.57 Joules
        float areaM2 = TroglodyteClawContactAreaMm2 * 1e-6f;

        // Shear Stress equation: tau = (momentum * sharpness) / (area * dt)
        float appliedShearKpa = ((momentum * TroglodyteClawSharpness) / dt / areaM2) / 1000.0f; // ~19,400 kPa

        // 1. Check Shield Block (if within frontal arc)
        if (isBracingWithShield && MathF.Abs(strikingAngleRelativeYaw) <= (ShieldBlockArcRadians * 0.5f))
        {
            if (appliedShearKpa < RoundShieldShearYieldKpa)
            {
                // Shield blocks cleanly with zero damage to colonist
                return new TacticalCombatStrikeOutcome(
                    isDeflected: true,
                    isPenetrated: false,
                    boneFractured: false,
                    appliedShearStressKpa: appliedShearKpa,
                    defenseYieldKpa: RoundShieldShearYieldKpa,
                    kineticEnergyJoules: kineticEnergy,
                    damageAbsorbedByArmor: kineticEnergy,
                    healthDamageDealt: 0.0f,
                    bleedRateAdded: 0.0f);
            }
        }

        // 2. Check Cuirass / Torso Armor Deflection
        if (isWearingArmor)
        {
            if (appliedShearKpa < BronzeCuirassShearYieldKpa)
            {
                // Deflected by Bronze Plate! Residual blunt force causes minor stamina jarring only
                float bluntResidualEnergy = kineticEnergy * 0.08f;
                return new TacticalCombatStrikeOutcome(
                    isDeflected: true,
                    isPenetrated: false,
                    boneFractured: false,
                    appliedShearStressKpa: appliedShearKpa,
                    defenseYieldKpa: BronzeCuirassShearYieldKpa,
                    kineticEnergyJoules: kineticEnergy,
                    damageAbsorbedByArmor: kineticEnergy - bluntResidualEnergy,
                    healthDamageDealt: bluntResidualEnergy * 0.05f,
                    bleedRateAdded: 0.0f);
            }
        }

        // 3. Unarmored Flesh Penetration
        float skinYieldKpa = 320.0f; // Standard mammalian dermal layer yield
        float damage = kineticEnergy * 0.45f;
        float bleed = 1.8f;
        bool boneBroken = kineticEnergy > 45.0f;

        return new TacticalCombatStrikeOutcome(
            isDeflected: false,
            isPenetrated: true,
            boneFractured: boneBroken,
            appliedShearStressKpa: appliedShearKpa,
            defenseYieldKpa: skinYieldKpa,
            kineticEnergyJoules: kineticEnergy,
            damageAbsorbedByArmor: 0.0f,
            healthDamageDealt: damage,
            bleedRateAdded: bleed);
    }

    /// <summary>
    /// Evaluates Colonist melee weapon counter-strike against Troglodyte scaled anatomy.
    /// </summary>
    public static TacticalCombatStrikeOutcome ResolveColonistMeleeStrike(
        float weaponMassKg,
        float weaponVelocityMps,
        float weaponSharpness,
        float contactAreaMm2)
    {
        float dt = 0.01666667f;
        float momentum = weaponMassKg * weaponVelocityMps;
        float kineticEnergy = 0.5f * weaponMassKg * weaponVelocityMps * weaponVelocityMps;
        float areaM2 = MathF.Max(1.0f, contactAreaMm2) * 1e-6f;

        float appliedShearKpa = ((momentum * weaponSharpness) / dt / areaM2) / 1000.0f;

        if (appliedShearKpa < TroglodyteScaledHideYieldKpa)
        {
            // Glancing blow deflected by thick reptilian scales
            return new TacticalCombatStrikeOutcome(
                isDeflected: true,
                isPenetrated: false,
                boneFractured: false,
                appliedShearStressKpa: appliedShearKpa,
                defenseYieldKpa: TroglodyteScaledHideYieldKpa,
                kineticEnergyJoules: kineticEnergy,
                damageAbsorbedByArmor: kineticEnergy,
                healthDamageDealt: 1.0f,
                bleedRateAdded: 0.0f);
        }

        // Fractures scales and cuts through cavern muscle
        bool severBone = appliedShearKpa >= TroglodyteScaledHideFractureKpa && kineticEnergy >= 80.0f;
        float damageDealt = kineticEnergy * 0.65f;
        float bleedAdded = severBone ? 6.5f : 2.5f;

        return new TacticalCombatStrikeOutcome(
            isDeflected: false,
            isPenetrated: true,
            boneFractured: severBone,
            appliedShearStressKpa: appliedShearKpa,
            defenseYieldKpa: TroglodyteScaledHideYieldKpa,
            kineticEnergyJoules: kineticEnergy,
            damageAbsorbedByArmor: 0.0f,
            healthDamageDealt: damageDealt,
            bleedRateAdded: bleedAdded);
    }
}
