using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Continuous physical geometry and kinetic characteristics of an impacting striker.
/// Replaces discrete tool/weapon enums (e.g. IronPickaxe, SteelSword, Warhammer) with a unified,
/// continuous physical continuum. Blittable unmanaged struct with zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct StrikerGeometry : IEquatable<StrikerGeometry>
{
    /// <summary>Total mass of the striking head / tool / projectile in kilograms (kg).</summary>
    public float MassKg { get; }

    /// <summary>Impact or swing velocity at moment of contact in meters per second (m/s).</summary>
    public float VelocityMs { get; }

    /// <summary>Effective contact area at the leading tip / cutting edge in square millimeters (mm²).</summary>
    public float ContactAreaMm2 { get; }

    /// <summary>
    /// Dimensionless sharpness ratio (1.0 = standard razor edge, 0.85 = pickaxe chisel tip,
    /// 0.01 - 0.05 = blunt hammer face, >= 2.0 = obsidian / adamantine microscopic edge).
    /// </summary>
    public float SharpnessRatio { get; }

    /// <summary>Linear momentum at impact in kg·m/s (N·s): p = m * v.</summary>
    public float Momentum => MassKg * VelocityMs;

    /// <summary>Kinetic energy at impact in Joules (J): E_k = 0.5 * m * v².</summary>
    public float KineticEnergyJoules => 0.5f * MassKg * VelocityMs * VelocityMs;

    /// <summary>Contact area converted to square meters (m²).</summary>
    public float ContactAreaM2 => ContactAreaMm2 * 1e-6f;

    public StrikerGeometry(
        float massKg,
        float velocityMs,
        float contactAreaMm2,
        float sharpnessRatio)
    {
        MassKg = MathF.Max(0.001f, massKg);
        VelocityMs = MathF.Max(0.01f, velocityMs);
        ContactAreaMm2 = MathF.Max(0.01f, contactAreaMm2);
        SharpnessRatio = MathF.Max(0.001f, sharpnessRatio);
    }

    /// <summary>
    /// Returns a new <see cref="StrikerGeometry"/> scaled by continuous multiplier parameters (e.g. from SliderId).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public StrikerGeometry WithSliders(float massMultiplier = 1.0f, float velocityMultiplier = 1.0f, float sharpnessMultiplier = 1.0f)
    {
        return new StrikerGeometry(
            MassKg * MathF.Max(0.05f, massMultiplier),
            VelocityMs * MathF.Max(0.05f, velocityMultiplier),
            ContactAreaMm2,
            SharpnessRatio * MathF.Max(0.01f, sharpnessMultiplier)
        );
    }

    // --- Continuous Preset Archetype Generators (Continuous Continuum) ---

    /// <summary>Continuous pickaxe profile: dense chisel tip focusing high kinetic momentum into small area.</summary>
    public static StrikerGeometry CreatePickaxe(
        float massKg = 1.8f,
        float velocityMs = 14.0f,
        float tipAreaMm2 = 2.0f,
        float sharpnessRatio = 0.85f) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio);

    /// <summary>Precision chisel profile: very small contact area with high acute sharpness.</summary>
    public static StrikerGeometry CreateChisel(
        float massKg = 0.75f,
        float velocityMs = 10.0f,
        float tipAreaMm2 = 1.0f,
        float sharpnessRatio = 0.95f) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio);

    /// <summary>Continuous sword profile: elongated shearing edge with balanced mass and velocity.</summary>
    public static StrikerGeometry CreateSword(
        float massKg = 1.25f,
        float velocityMs = 16.0f,
        float edgeAreaMm2 = 15.0f,
        float sharpnessRatio = 1.0f) =>
        new(massKg, velocityMs, edgeAreaMm2, sharpnessRatio);

    /// <summary>Continuous battleaxe profile: heavy shearing wedge with high momentum.</summary>
    public static StrikerGeometry CreateBattleaxe(
        float massKg = 2.5f,
        float velocityMs = 15.0f,
        float edgeAreaMm2 = 20.0f,
        float sharpnessRatio = 0.90f) =>
        new(massKg, velocityMs, edgeAreaMm2, sharpnessRatio);

    /// <summary>Continuous spear profile: acute thrusting point with high linear velocity.</summary>
    public static StrikerGeometry CreateSpear(
        float massKg = 1.1f,
        float velocityMs = 22.0f,
        float tipAreaMm2 = 4.0f,
        float sharpnessRatio = 1.10f) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio);

    /// <summary>Continuous warhammer profile: heavy blunt mass with wide contact face and low sharpness.</summary>
    public static StrikerGeometry CreateWarhammer(
        float massKg = 4.0f,
        float velocityMs = 12.0f,
        float contactAreaMm2 = 350.0f,
        float sharpnessRatio = 0.02f) =>
        new(massKg, velocityMs, contactAreaMm2, sharpnessRatio);

    /// <summary>Natural beast claw profile: sharp keratin tip with rapid biological velocity.</summary>
    public static StrikerGeometry CreateNaturalClaw(
        float massKg = 0.40f,
        float velocityMs = 18.0f,
        float tipAreaMm2 = 1.5f,
        float sharpnessRatio = 0.95f) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio);

    /// <summary>Natural beast bite/mandible profile: concentrated crushing and shearing force.</summary>
    public static StrikerGeometry CreateNaturalBite(
        float massKg = 1.80f,
        float velocityMs = 13.0f,
        float contactAreaMm2 = 10.0f,
        float sharpnessRatio = 0.75f) =>
        new(massKg, velocityMs, contactAreaMm2, sharpnessRatio);

    /// <summary>Falling boulder / cave-in rock profile: massive blunt kinetic impact.</summary>
    public static StrikerGeometry CreateFallingBoulder(
        float massKg = 85.0f,
        float velocityMs = 9.8f,
        float contactAreaMm2 = 2500.0f,
        float sharpnessRatio = 0.01f) =>
        new(massKg, velocityMs, contactAreaMm2, sharpnessRatio);

    /// <summary>Ballistic projectile profile (arrow, bolt, sling stone).</summary>
    public static StrikerGeometry CreateBallisticProjectile(
        float massKg = 0.08f,
        float velocityMs = 60.0f,
        float tipAreaMm2 = 3.0f,
        float sharpnessRatio = 1.20f) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio);

    public bool Equals(StrikerGeometry other) =>
        MathF.Abs(MassKg - other.MassKg) < 1e-4f &&
        MathF.Abs(VelocityMs - other.VelocityMs) < 1e-4f &&
        MathF.Abs(ContactAreaMm2 - other.ContactAreaMm2) < 1e-4f &&
        MathF.Abs(SharpnessRatio - other.SharpnessRatio) < 1e-4f;

    public override bool Equals(object? obj) => obj is StrikerGeometry other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(MassKg, VelocityMs, ContactAreaMm2, SharpnessRatio);

    public static bool operator ==(StrikerGeometry left, StrikerGeometry right) => left.Equals(right);
    public static bool operator !=(StrikerGeometry left, StrikerGeometry right) => !left.Equals(right);
}
