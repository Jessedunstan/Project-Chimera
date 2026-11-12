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

    /// <summary>Material composition of the striker tool head.</summary>
    public MaterialId StrikerMaterial { get; }

    /// <summary>
    /// Dimensionless aerodynamic drag coefficient Cd (e.g. 0.47 for spheres/boulders, 0.20-0.25 for arrows/bolts).
    /// </summary>
    public float BallisticDragCoefficient { get; }

    /// <summary>
    /// Sectional density in kg/m²: SD = MassKg / CrossSectionalAreaM2.
    /// Dictates resistance to aerodynamic velocity decay: a_drag = 0.5 * rho * v² * (Cd / SD).
    /// </summary>
    public float SectionalDensity { get; }

    /// <summary>Linear momentum at impact in kg·m/s (N·s): p = m * v.</summary>
    public float Momentum => MassKg * VelocityMs;

    /// <summary>Kinetic energy at impact in Joules (J): E_k = 0.5 * m * v².</summary>
    public float KineticEnergyJoules => 0.5f * MassKg * VelocityMs * VelocityMs;

    /// <summary>Contact area converted to square meters (m²).</summary>
    public float ContactAreaM2 => ContactAreaMm2 * 1e-6f;

    /// <summary>Effective striker tip radius in meters: R_tip = sqrt(A / pi).</summary>
    public float TipRadiusM => MathF.Sqrt(ContactAreaM2 / MathF.PI);

    /// <summary>Effective striker tip radius in millimeters: R_tip = sqrt(A_mm2 / pi).</summary>
    public float TipRadiusMm => MathF.Sqrt(ContactAreaMm2 / MathF.PI);

    public StrikerGeometry(
        float massKg,
        float velocityMs,
        float contactAreaMm2,
        float sharpnessRatio,
        MaterialId strikerMaterial = MaterialId.MetalIron,
        float ballisticDragCoefficient = 0.47f,
        float sectionalDensity = 0.0f)
    {
        MassKg = Math.Clamp(massKg, 0.001f, 100000.0f);
        VelocityMs = Math.Clamp(velocityMs, 0.01f, 10000.0f);
        ContactAreaMm2 = Math.Clamp(contactAreaMm2, 0.01f, 1000000.0f);
        SharpnessRatio = Math.Clamp(sharpnessRatio, 0.001f, 50.0f);
        StrikerMaterial = strikerMaterial;
        BallisticDragCoefficient = MathF.Max(0.01f, ballisticDragCoefficient);
        SectionalDensity = sectionalDensity > 0.0f
            ? sectionalDensity
            : MassKg / MathF.Max(1e-10f, ContactAreaMm2 * 1e-6f);
    }

    /// <summary>
    /// Computes aerodynamic drag deceleration magnitude (m/s²) in air (density rho = 1.225 kg/m³):
    /// a_drag = 0.5 * rho * v² * (Cd / SD).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float CalculateDragDeceleration(float airDensityKgM3 = 1.225f)
    {
        float speed = VelocityMs;
        if (speed <= 1e-4f || SectionalDensity <= 1e-4f) return 0.0f;
        return 0.5f * airDensityKgM3 * (speed * speed) * (BallisticDragCoefficient / SectionalDensity);
    }

    /// <summary>
    /// Returns a new <see cref="StrikerGeometry"/> with updated sharpness ratio.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public StrikerGeometry WithSharpness(float newSharpnessRatio) =>
        new(MassKg, VelocityMs, ContactAreaMm2, MathF.Max(0.001f, newSharpnessRatio), StrikerMaterial, BallisticDragCoefficient, SectionalDensity);

    /// <summary>
    /// Returns a new <see cref="StrikerGeometry"/> with updated mass and recalculated sectional density.
    /// Used for tool head mass erosion during honing, or mass restoration during forge metallurgy.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public StrikerGeometry WithMass(float newMassKg)
    {
        float validMass = MathF.Max(0.01f, newMassKg);
        float areaM2 = MathF.Max(1e-9f, ContactAreaMm2 * 1e-6f);
        float newSectionalDensity = validMass / areaM2;
        return new(validMass, VelocityMs, ContactAreaMm2, SharpnessRatio, StrikerMaterial, BallisticDragCoefficient, newSectionalDensity);
    }

    /// <summary>
    /// Returns a new <see cref="StrikerGeometry"/> dulled by <paramref name="deltaSharpness"/> (Newton's third law fatigue).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public StrikerGeometry WithDulling(float deltaSharpness) =>
        new(MassKg, VelocityMs, ContactAreaMm2, MathF.Max(0.001f, SharpnessRatio - deltaSharpness), StrikerMaterial, BallisticDragCoefficient, SectionalDensity);

    /// <summary>
    /// Returns a new <see cref="StrikerGeometry"/> scaled by continuous multiplier parameters (e.g. from SliderId).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public StrikerGeometry WithSliders(
        float massMultiplier = 1.0f,
        float velocityMultiplier = 1.0f,
        float sharpnessMultiplier = 1.0f,
        float dragMultiplier = 1.0f)
    {
        return new StrikerGeometry(
            MassKg * MathF.Max(0.05f, massMultiplier),
            VelocityMs * MathF.Max(0.05f, velocityMultiplier),
            ContactAreaMm2,
            SharpnessRatio * MathF.Max(0.01f, sharpnessMultiplier),
            StrikerMaterial,
            BallisticDragCoefficient * MathF.Max(0.01f, dragMultiplier),
            SectionalDensity * MathF.Max(0.05f, massMultiplier)
        );
    }

    // --- Continuous Preset Archetype Generators (Continuous Continuum) ---

    /// <summary>Continuous pickaxe profile: dense chisel tip focusing high kinetic momentum into small area.</summary>
    public static StrikerGeometry CreatePickaxe(
        float massKg = 1.8f,
        float velocityMs = 14.0f,
        float tipAreaMm2 = 2.0f,
        float sharpnessRatio = 0.85f,
        MaterialId strikerMaterial = MaterialId.MetalIron) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio, strikerMaterial);

    /// <summary>Precision chisel profile: very small contact area with high acute sharpness.</summary>
    public static StrikerGeometry CreateChisel(
        float massKg = 0.75f,
        float velocityMs = 10.0f,
        float tipAreaMm2 = 1.0f,
        float sharpnessRatio = 0.95f,
        MaterialId strikerMaterial = MaterialId.MetalSteel) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio, strikerMaterial);

    /// <summary>Continuous sword profile: elongated shearing edge with balanced mass and velocity.</summary>
    public static StrikerGeometry CreateSword(
        float massKg = 1.25f,
        float velocityMs = 16.0f,
        float edgeAreaMm2 = 15.0f,
        float sharpnessRatio = 1.0f,
        MaterialId strikerMaterial = MaterialId.MetalIron) =>
        new(massKg, velocityMs, edgeAreaMm2, sharpnessRatio, strikerMaterial);

    /// <summary>Continuous battleaxe profile: heavy shearing wedge with high momentum.</summary>
    public static StrikerGeometry CreateBattleaxe(
        float massKg = 2.5f,
        float velocityMs = 15.0f,
        float edgeAreaMm2 = 20.0f,
        float sharpnessRatio = 0.90f,
        MaterialId strikerMaterial = MaterialId.MetalBronze) =>
        new(massKg, velocityMs, edgeAreaMm2, sharpnessRatio, strikerMaterial);

    /// <summary>Continuous spear profile: acute thrusting point with high linear velocity.</summary>
    public static StrikerGeometry CreateSpear(
        float massKg = 1.1f,
        float velocityMs = 22.0f,
        float tipAreaMm2 = 4.0f,
        float sharpnessRatio = 1.10f,
        MaterialId strikerMaterial = MaterialId.MetalIron) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio, strikerMaterial);

    /// <summary>Continuous warhammer profile: heavy blunt mass with wide contact face and low sharpness.</summary>
    public static StrikerGeometry CreateWarhammer(
        float massKg = 4.0f,
        float velocityMs = 12.0f,
        float contactAreaMm2 = 350.0f,
        float sharpnessRatio = 0.02f,
        MaterialId strikerMaterial = MaterialId.MetalCopper) =>
        new(massKg, velocityMs, contactAreaMm2, sharpnessRatio, strikerMaterial);

    /// <summary>Natural beast claw profile: sharp keratin tip with rapid biological velocity.</summary>
    public static StrikerGeometry CreateNaturalClaw(
        float massKg = 0.40f,
        float velocityMs = 18.0f,
        float tipAreaMm2 = 1.5f,
        float sharpnessRatio = 0.95f) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio, MaterialId.Bone);

    /// <summary>Natural beast bite/mandible profile: concentrated crushing and shearing force.</summary>
    public static StrikerGeometry CreateNaturalBite(
        float massKg = 1.80f,
        float velocityMs = 13.0f,
        float contactAreaMm2 = 10.0f,
        float sharpnessRatio = 0.75f) =>
        new(massKg, velocityMs, contactAreaMm2, sharpnessRatio, MaterialId.Bone);

    /// <summary>Bare humanoid fist profile: blunt flesh and knuckle impact.</summary>
    public static StrikerGeometry CreateBareFists(
        float massKg = 0.50f,
        float velocityMs = 6.0f,
        float contactAreaMm2 = 150.0f,
        float sharpnessRatio = 0.05f) =>
        new(massKg, velocityMs, contactAreaMm2, sharpnessRatio, MaterialId.Bone);

    /// <summary>Falling boulder / cave-in rock profile: massive blunt kinetic impact.</summary>
    public static StrikerGeometry CreateFallingBoulder(
        float massKg = 85.0f,
        float velocityMs = 9.8f,
        float contactAreaMm2 = 2500.0f,
        float sharpnessRatio = 0.01f,
        MaterialId stoneMaterial = MaterialId.RockGranite,
        float ballisticDragCoefficient = 0.47f,
        float sectionalDensity = 680.0f) =>
        new(massKg, velocityMs, contactAreaMm2, sharpnessRatio, stoneMaterial, ballisticDragCoefficient, sectionalDensity);

    /// <summary>Heavy catapult siege boulder profile: massive parabolic lob rock designed to shatter fortifications.</summary>
    public static StrikerGeometry CreateCatapultBoulder(
        float massKg = 40.0f,
        float velocityMs = 28.0f,
        float contactAreaMm2 = 1500.0f,
        float sharpnessRatio = 0.02f,
        MaterialId stoneMaterial = MaterialId.RockGranite,
        float ballisticDragCoefficient = 0.47f,
        float sectionalDensity = 550.0f) =>
        new(massKg, velocityMs, contactAreaMm2, sharpnessRatio, stoneMaterial, ballisticDragCoefficient, sectionalDensity);

    /// <summary>Heavy ballista siege bolt / spear profile: flat-trajectory high-velocity piercing projectile.</summary>
    public static StrikerGeometry CreateBallistaBolt(
        float massKg = 12.0f,
        float velocityMs = 55.0f,
        float tipAreaMm2 = 15.0f,
        float sharpnessRatio = 1.15f,
        MaterialId tipMaterial = MaterialId.MetalSteel,
        float ballisticDragCoefficient = 0.20f,
        float sectionalDensity = 4200.0f) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio, tipMaterial, ballisticDragCoefficient, sectionalDensity);

    /// <summary>Hand bow arrow profile: high-speed slender aerodynamic piercing shaft.</summary>
    public static StrikerGeometry CreateArrow(
        float massKg = 0.045f,
        float velocityMs = 65.0f,
        float tipAreaMm2 = 2.5f,
        float sharpnessRatio = 1.25f,
        MaterialId tipMaterial = MaterialId.MetalIron,
        float ballisticDragCoefficient = 0.22f,
        float sectionalDensity = 850.0f) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio, tipMaterial, ballisticDragCoefficient, sectionalDensity);

    /// <summary>Ballistic projectile profile (arrow, bolt, sling stone).</summary>
    public static StrikerGeometry CreateBallisticProjectile(
        float massKg = 0.08f,
        float velocityMs = 60.0f,
        float tipAreaMm2 = 3.0f,
        float sharpnessRatio = 1.20f,
        MaterialId tipMaterial = MaterialId.MetalIron,
        float ballisticDragCoefficient = 0.25f,
        float sectionalDensity = 1100.0f) =>
        new(massKg, velocityMs, tipAreaMm2, sharpnessRatio, tipMaterial, ballisticDragCoefficient, sectionalDensity);

    public bool Equals(StrikerGeometry other) =>
        MathF.Abs(MassKg - other.MassKg) < 1e-4f &&
        MathF.Abs(VelocityMs - other.VelocityMs) < 1e-4f &&
        MathF.Abs(ContactAreaMm2 - other.ContactAreaMm2) < 1e-4f &&
        MathF.Abs(SharpnessRatio - other.SharpnessRatio) < 1e-4f &&
        MathF.Abs(BallisticDragCoefficient - other.BallisticDragCoefficient) < 1e-4f &&
        MathF.Abs(SectionalDensity - other.SectionalDensity) < 1e-4f &&
        StrikerMaterial == other.StrikerMaterial;

    public override bool Equals(object? obj) => obj is StrikerGeometry other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(MassKg, VelocityMs, ContactAreaMm2, SharpnessRatio, BallisticDragCoefficient, SectionalDensity, StrikerMaterial);

    public static bool operator ==(StrikerGeometry left, StrikerGeometry right) => left.Equals(right);
    public static bool operator !=(StrikerGeometry left, StrikerGeometry right) => !left.Equals(right);
}
