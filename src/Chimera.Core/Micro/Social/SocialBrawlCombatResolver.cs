using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Micro.Social;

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
    public DfWoundOutcome WoundSeverity { get; }
    public float DeliveredImpulseNs { get; }
    public float PenetrationDepthMm { get; }
    public bool CausedBruising { get; }
    public bool FracturedBone { get; }
    public bool KnockedDown { get; }

    public BrawlStrikeOutcome(
        DfWoundOutcome woundSeverity,
        float deliveredImpulseNs,
        float penetrationDepthMm,
        bool causedBruising,
        bool fracturedBone,
        bool knockedDown)
    {
        WoundSeverity = woundSeverity;
        DeliveredImpulseNs = deliveredImpulseNs;
        PenetrationDepthMm = penetrationDepthMm;
        CausedBruising = causedBruising;
        FracturedBone = fracturedBone;
        KnockedDown = knockedDown;
    }
}

/// <summary>
/// High-performance physical combat resolver for informal social brawls.
/// Evaluates kinetic blunt trauma against Dwarf Fortress muscle, fat, and bone tissue layers
/// without weapons. Zero heap allocations.
/// </summary>
public static class SocialBrawlCombatResolver
{
    /// <summary>
    /// Resolves an unarmed brawl strike into defender anatomical layers. Zero heap allocations.
    /// </summary>
    public static BrawlStrikeOutcome ResolveBrawlStrike(
        in BrawlStrikeAttempt strike,
        float defenderMassKg,
        float targetPartBoneThicknessMm,
        float targetPartMuscleThicknessMm)
    {
        // 1. Calculate punch/kick strike speed (m/s) based on strike type & prowess
        float strikeSpeedMs = strike.StrikeType switch
        {
            BrawlStrikeType.JabPunch => 9.5f * strike.AttackerPhysicalProwess,
            BrawlStrikeType.HeavyHook => 12.0f * strike.AttackerPhysicalProwess,
            BrawlStrikeType.RecklessKick => 14.0f * strike.AttackerPhysicalProwess,
            BrawlStrikeType.Headbutt => 7.0f * strike.AttackerPhysicalProwess,
            BrawlStrikeType.WildGrapple => 5.0f * strike.AttackerPhysicalProwess,
            _ => 8.0f
        };

        if (strike.HasBrawlerTrait)
        {
            strikeSpeedMs *= 1.25f; // Experienced brawler punches 25% faster
        }

        // Effective striker mass (arm/fist ~4% of total body mass; leg ~12%)
        float limbFraction = strike.StrikeType == BrawlStrikeType.RecklessKick ? 0.12f : 0.045f;
        float strikerMassKg = strike.AttackerMassKg * limbFraction;

        // Kinetic impulse (N*s) = m * v
        float rawImpulse = strikerMassKg * strikeSpeedMs;

        // Blunt contact area (knuckles ~12 cm^2; boot ~45 cm^2)
        float contactAreaCm2 = strike.StrikeType == BrawlStrikeType.RecklessKick ? 45.0f : 12.0f;
        float bluntStressKPa = (rawImpulse * 1000.0f) / contactAreaCm2;

        // Tissue deformation: muscle layer absorbs energy first
        float muscleResistance = Math.Max(1.0f, targetPartMuscleThicknessMm * 15.0f); // kPa resistance
        bool bruised = bluntStressKPa > 80.0f;
        float remainingStress = Math.Max(0.0f, bluntStressKPa - muscleResistance);

        // Bone fracture threshold (~450 kPa for human/dwarf cortical bone)
        float boneResistance = Math.Max(2.0f, targetPartBoneThicknessMm * 65.0f);
        bool boneFracture = remainingStress > boneResistance;

        // Knockdown chance evaluated against defender inertia
        float knockdownRatio = rawImpulse / Math.Max(30.0f, defenderMassKg * 0.35f);
        bool knockedDown = knockdownRatio >= 0.85f || (boneFracture && strike.StrikeType == BrawlStrikeType.HeavyHook);

        int penetratedLayer = boneFracture ? 3 : (bruised ? 2 : 0);
        float bleedRate = bruised ? 0.05f : 0f;
        float pain = boneFracture ? 35.0f : (bruised ? 12.0f : 2.0f);
        var severity = new DfWoundOutcome(penetratedLayer, severedLimb: false, boneFracture, bleedRate, pain, remainingMomentum: 0f);

        float penetrationDepth = Math.Clamp(bluntStressKPa / 50.0f, 0.5f, targetPartMuscleThicknessMm + targetPartBoneThicknessMm);

        return new BrawlStrikeOutcome(
            severity,
            rawImpulse,
            penetrationDepth,
            bruised,
            boneFracture,
            knockedDown);
    }
}
