using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.RimWorldPsychology.Social;

/// <summary>
/// Types of unarmed strikes thrown during informal colonist social brawls.
/// </summary>
public enum BrawlStrikeType : byte
{
    JabPunch = 0,
    HeavyHook = 1,
    RecklessKick = 2,
    Headbutt = 3,
    WildGrapple = 4
}

/// <summary>
/// Unmanaged strike attempt specifying the attacker physical traits, target part, and punch momentum.
/// Blittable, zero GC allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct BrawlStrikeAttempt
{
    public ulong AttackerId { get; }
    public ulong DefenderId { get; }
    public byte TargetPartId { get; }
    public BrawlStrikeType StrikeType { get; }
    public float AttackerMassKg { get; }
    public float AttackerPhysicalProwess { get; } // [0.0, 1.5]
    public bool HasBrawlerTrait { get; }
    public bool HasBloodlustTrait { get; }

    public BrawlStrikeAttempt(
        ulong attackerId,
        ulong defenderId,
        byte targetPartId,
        BrawlStrikeType strikeType,
        float attackerMassKg,
        float attackerPhysicalProwess,
        bool hasBrawlerTrait,
        bool hasBloodlustTrait)
    {
        AttackerId = attackerId;
        DefenderId = defenderId;
        TargetPartId = targetPartId;
        StrikeType = strikeType;
        AttackerMassKg = Math.Max(20.0f, attackerMassKg);
        AttackerPhysicalProwess = Math.Clamp(attackerPhysicalProwess, 0.1f, 2.0f);
        HasBrawlerTrait = hasBrawlerTrait;
        HasBloodlustTrait = hasBloodlustTrait;
    }
}

/// <summary>
/// Unmanaged outcome of an unarmed social brawl strike into physical anatomical tissue layers.
/// Blittable, 0 GC pressure.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct BrawlStrikeOutcome
{
    public BrawlStrikeType StrikeType { get; }
    public float AppliedBluntEnergyJoules { get; }
    public float AppliedShearStressKpa { get; }
    public float BruiseDamageDealt { get; }
    public float PainInflicted { get; }           // [0.0, 1.0]
    public bool BoneFractured { get; }
    public bool SuperficialLaceration { get; }
    public bool KnockoutOccurred { get; }

    public BrawlStrikeOutcome(
        BrawlStrikeType strikeType,
        float appliedBluntEnergyJoules,
        float appliedShearStressKpa,
        float bruiseDamageDealt,
        float painInflicted,
        bool boneFractured,
        bool superficialLaceration,
        bool knockoutOccurred)
    {
        StrikeType = strikeType;
        AppliedBluntEnergyJoules = appliedBluntEnergyJoules;
        AppliedShearStressKpa = appliedShearStressKpa;
        BruiseDamageDealt = bruiseDamageDealt;
        PainInflicted = Math.Clamp(painInflicted, 0.0f, 1.0f);
        BoneFractured = boneFractured;
        SuperficialLaceration = superficialLaceration;
        KnockoutOccurred = knockoutOccurred;
    }
}

/// <summary>
/// High-performance physical brawl combat resolver.
/// Bridges RimWorld's social fight insults directly into Project Chimera's
/// unmanaged DfBodyPartAnatomy concentric tissue layers (Skin, Fat, Muscle, Bone)
/// via the UniversalKineticStriker physical equations. Zero GC allocations.
/// </summary>
public static class SocialBrawlCombatResolver
{
    /// <summary>
    /// Resolves an unarmed brawl punch or kick directly against a target anatomical part.
    /// Operates with zero heap allocations.
    /// </summary>
    public static BrawlStrikeOutcome ResolveBrawlStrike(
        in BrawlStrikeAttempt attempt,
        ref DfBodyPartAnatomy targetPart)
    {
        // 1. Determine effective striker geometry (fist / foot)
        float limbMass = attempt.StrikeType switch
        {
            BrawlStrikeType.JabPunch => 3.0f,
            BrawlStrikeType.HeavyHook => 4.8f,
            BrawlStrikeType.RecklessKick => 8.5f,
            BrawlStrikeType.Headbutt => 5.5f,
            _ => 3.5f
        };

        // Striking velocity (m/s)
        float baseVelocity = attempt.StrikeType switch
        {
            BrawlStrikeType.JabPunch => 7.5f,
            BrawlStrikeType.HeavyHook => 6.0f,
            BrawlStrikeType.RecklessKick => 5.5f,
            BrawlStrikeType.Headbutt => 4.0f,
            _ => 4.5f
        };

        baseVelocity *= attempt.AttackerPhysicalProwess;
        if (attempt.HasBrawlerTrait) baseVelocity *= 1.25f;
        if (attempt.HasBloodlustTrait) baseVelocity *= 1.15f;

        // Contact area (mm^2) - blunt knuckles or flat boot sole
        float contactAreaMm2 = attempt.StrikeType switch
        {
            BrawlStrikeType.JabPunch => 1800.0f,
            BrawlStrikeType.HeavyHook => 2400.0f,
            BrawlStrikeType.RecklessKick => 4500.0f,
            BrawlStrikeType.Headbutt => 3200.0f,
            _ => 2000.0f
        };

        // Pure blunt strike: sharpness is minimal (0.02)
        const float bluntSharpness = 0.02f;
        var striker = new StrikerGeometry(limbMass, baseVelocity, contactAreaMm2, bluntSharpness);

        float energyJoules = striker.KineticEnergyJoules;
        float momentum = striker.Momentum;

        // 2. Compute blunt deceleration shear stress: tau = (momentum * sharpness) / (area * dt)
        float dt = UniversalKineticStrikerEngine.DefaultImpactDurationSeconds;
        float areaM2 = MathF.Max(1e-10f, contactAreaMm2 * 1e-6f);
        float shearStressKpa = (momentum * bluntSharpness) / (areaM2 * dt * 1000.0f);

        // 3. Delegate to UniversalKineticStrikerEngine for authentic Dwarf Fortress anatomical wound evaluation
        var wound = UniversalKineticStrikerEngine.EvaluateAnatomicalStrike(
            ref targetPart,
            in striker,
            tissueToughnessModifier: 1.0f,
            strikerDensityKgM3: 1100.0f, // Human flesh/fist density
            dt: dt);

        float damageDealt = energyJoules * 0.12f;
        targetPart.AccumulatedDamage += damageDealt;

        // Knockout check if cumulative pain exceeds 0.80
        bool knockout = targetPart.PainLevel >= 0.80f;

        return new BrawlStrikeOutcome(
            attempt.StrikeType,
            appliedBluntEnergyJoules: energyJoules,
            appliedShearStressKpa: shearStressKpa,
            bruiseDamageDealt: damageDealt,
            painInflicted: wound.PainInflicted,
            boneFractured: wound.BoneFractured,
            superficialLaceration: wound.BleedRateAddedMlPerTick > 0.0f,
            knockoutOccurred: knockout);
    }
}
