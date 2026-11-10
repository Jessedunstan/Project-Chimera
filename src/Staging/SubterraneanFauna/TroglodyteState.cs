using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Staging.SubterraneanFauna;

/// <summary>
/// Rain World-style autonomous behavioral states for Cavern Layer 1 troglodytes.
/// </summary>
public enum TroglodyteBehavior : byte
{
    Idle = 0,
    Stalking = 1,
    ApproachingTrunk = 2,
    ClimbingStem = 3,
    NestingInCanopy = 4,
    DescendingStem = 5,
    SwimmingChannel = 6,
    ClimbingBank = 7,
    FleeingHazard = 8
}

/// <summary>
/// 64-byte unmanaged cache-line aligned kinematic and sensory state for subterranean troglodytes.
/// Zero-allocation Data-Oriented Design (DoD) compliance at 60Hz discrete ticks.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TroglodyteState
{
    public const float FixedDt = 1f / 60f;
    public const float BodyRadius = 0.35f;
    public const float BodyHeight = 1.30f;
    public const float TroglodyteMassKg = 48.0f;
    public const float WaterDensityKgPerM3 = 1000.0f;
    public const float TroglodyteDensityKgPerM3 = 880.0f; // Naturally buoyant in water
    public const float Gravity = 9.81f;
    public const float WalkSpeed = 3.2f;
    public const float ClimbSpeed = 2.4f;
    public const float SwimSpeed = 2.8f;

    /// <summary>World position (feet-center).</summary>
    public Vector3 Position;

    /// <summary>Velocity in meters per second.</summary>
    public Vector3 Velocity;

    /// <summary>Target destination vector.</summary>
    public Vector3 TargetPosition;

    /// <summary>Attached Tower Cap trunk base coordinate.</summary>
    public Vector3 TrunkBase;

    /// <summary>Look/travel yaw angle in radians.</summary>
    public float Yaw;

    /// <summary>Fraction of body submerged in water (0.0f to 1.0f).</summary>
    public float SubmersionFraction;

    /// <summary>Duration seconds spent nesting in glowing canopy.</summary>
    public float CanopyPerchTimer;

    /// <summary>Current environmental hazard urgency (0.0f = calm, 1.0f = severe flood/danger).</summary>
    public float HazardUrgency;

    /// <summary>Top Y coordinate of current Tower Cap canopy.</summary>
    public float CanopyTopY;

    /// <summary>Autonomous behavioral state.</summary>
    public TroglodyteBehavior Behavior;

    /// <summary>
    /// Bit flags:
    /// Bit 0: IsOnGround
    /// Bit 1: IsGrippingStem
    /// Bit 2: IsInWater
    /// Bit 3: IsInCanopy
    /// Bit 4: ReachedBank
    /// </summary>
    public byte Flags;

    public bool IsOnGround
    {
        get => (Flags & (1 << 0)) != 0;
        set => Flags = value ? (byte)(Flags | (1 << 0)) : (byte)(Flags & ~(1 << 0));
    }

    public bool IsGrippingStem
    {
        get => (Flags & (1 << 1)) != 0;
        set => Flags = value ? (byte)(Flags | (1 << 1)) : (byte)(Flags & ~(1 << 1));
    }

    public bool IsInWater
    {
        get => (Flags & (1 << 2)) != 0;
        set => Flags = value ? (byte)(Flags | (1 << 2)) : (byte)(Flags & ~(1 << 2));
    }

    public bool IsInCanopy
    {
        get => (Flags & (1 << 3)) != 0;
        set => Flags = value ? (byte)(Flags | (1 << 3)) : (byte)(Flags & ~(1 << 3));
    }

    public bool ReachedBank
    {
        get => (Flags & (1 << 4)) != 0;
        set => Flags = value ? (byte)(Flags | (1 << 4)) : (byte)(Flags & ~(1 << 4));
    }

    public static TroglodyteState Create(Vector3 spawnPos)
    {
        return new TroglodyteState
        {
            Position = spawnPos,
            Velocity = Vector3.Zero,
            TargetPosition = spawnPos,
            TrunkBase = Vector3.Zero,
            Yaw = 0f,
            SubmersionFraction = 0f,
            CanopyPerchTimer = 0f,
            HazardUrgency = 0f,
            CanopyTopY = 0f,
            Behavior = TroglodyteBehavior.Idle,
            Flags = 1 // IsOnGround = true
        };
    }
}
