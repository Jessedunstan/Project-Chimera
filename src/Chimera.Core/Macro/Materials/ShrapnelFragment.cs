using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Unmanaged secondary shrapnel fragment generated when high-kinetic projectiles or falling boulders
/// shatter against solid rock matrices (tau >= ShearFracture).
/// Carries a fraction of residual kinetic energy, high-velocity ejection vector, acute jagged sharpness,
/// ballistic drag coefficient, and sectional density. Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct ShrapnelFragment : IEquatable<ShrapnelFragment>
{
    /// <summary>Origin or current 3D position in world coordinates (meters).</summary>
    public Vector3 Position { get; }

    /// <summary>3D velocity vector in meters per second (m/s).</summary>
    public Vector3 Velocity { get; }

    /// <summary>Mass of this individual shrapnel fragment in kilograms (kg).</summary>
    public float MassKg { get; }

    /// <summary>Contact area of the jagged fragment tip/edge in square millimeters (mm²).</summary>
    public float ContactAreaMm2 { get; }

    /// <summary>
    /// Acute razor sharpness ratio (1.2 to 2.2 for jagged fractured stone/metal splinters).
    /// </summary>
    public float SharpnessRatio { get; }

    /// <summary>Aerodynamic drag coefficient Cd (typically 0.70 to 0.95 for tumbling shards).</summary>
    public float BallisticDragCoefficient { get; }

    /// <summary>Sectional density in kg/m²: SD = MassKg / ContactAreaM2.</summary>
    public float SectionalDensity { get; }

    /// <summary>Material identifier code of the shattered parent rock or projectile.</summary>
    public ushort SourceMaterialId { get; }

    /// <summary>Scalar velocity magnitude in meters per second (m/s).</summary>
    public float Speed => Velocity.Length();

    /// <summary>Linear momentum in kg·m/s (N·s): p = m * v.</summary>
    public float Momentum => MassKg * Speed;

    /// <summary>Kinetic energy carried by this fragment in Joules (J): E_k = 0.5 * m * v².</summary>
    public float KineticEnergyJoules => 0.5f * MassKg * Velocity.LengthSquared();

    public ShrapnelFragment(
        Vector3 position,
        Vector3 velocity,
        float massKg,
        float contactAreaMm2,
        float sharpnessRatio,
        float ballisticDragCoefficient = 0.85f,
        float sectionalDensity = 0.0f,
        ushort sourceMaterialId = 0)
    {
        Position = position;
        Velocity = velocity;
        MassKg = MathF.Max(0.0001f, massKg);
        ContactAreaMm2 = MathF.Max(0.01f, contactAreaMm2);
        SharpnessRatio = MathF.Max(0.001f, sharpnessRatio);
        BallisticDragCoefficient = MathF.Max(0.01f, ballisticDragCoefficient);
        SectionalDensity = sectionalDensity > 0.0f
            ? sectionalDensity
            : MassKg / MathF.Max(1e-10f, ContactAreaMm2 * 1e-6f);
        SourceMaterialId = sourceMaterialId;
    }

    /// <summary>
    /// Converts this secondary shrapnel fragment into a continuous <see cref="StrikerGeometry"/>
    /// for unified anatomical wound penetration evaluation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public StrikerGeometry ToStrikerGeometry()
    {
        return new StrikerGeometry(
            massKg: MassKg,
            velocityMs: Speed,
            contactAreaMm2: ContactAreaMm2,
            sharpnessRatio: SharpnessRatio,
            strikerMaterial: MaterialId.None,
            ballisticDragCoefficient: BallisticDragCoefficient,
            sectionalDensity: SectionalDensity
        );
    }

    /// <summary>
    /// Steps this shrapnel fragment by 1 discrete micro-tick (dt seconds), applying gravity and ballistic drag deceleration.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ShrapnelFragment Step(float dt = 1.0f / 60.0f, float gravity = 9.81f, float airDensity = 1.225f)
    {
        float speed = Speed;
        Vector3 dragAccel = Vector3.Zero;
        if (speed > 1e-4f && SectionalDensity > 1e-4f)
        {
            float dragMag = 0.5f * airDensity * (speed * speed) * (BallisticDragCoefficient / SectionalDensity);
            dragAccel = -Vector3.Normalize(Velocity) * dragMag;
        }

        Vector3 totalAccel = dragAccel - new Vector3(0, gravity, 0);
        Vector3 newVelocity = Velocity + totalAccel * dt;
        Vector3 newPosition = Position + newVelocity * dt;

        return new ShrapnelFragment(
            newPosition,
            newVelocity,
            MassKg,
            ContactAreaMm2,
            SharpnessRatio,
            BallisticDragCoefficient,
            SectionalDensity,
            SourceMaterialId
        );
    }

    public bool Equals(ShrapnelFragment other) =>
        Position.Equals(other.Position) &&
        Velocity.Equals(other.Velocity) &&
        MathF.Abs(MassKg - other.MassKg) < 1e-4f &&
        MathF.Abs(ContactAreaMm2 - other.ContactAreaMm2) < 1e-4f &&
        MathF.Abs(SharpnessRatio - other.SharpnessRatio) < 1e-4f &&
        MathF.Abs(BallisticDragCoefficient - other.BallisticDragCoefficient) < 1e-4f &&
        MathF.Abs(SectionalDensity - other.SectionalDensity) < 1e-4f &&
        SourceMaterialId == other.SourceMaterialId;

    public override bool Equals(object? obj) => obj is ShrapnelFragment other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Position, Velocity, MassKg, ContactAreaMm2, SharpnessRatio, SourceMaterialId);

    public static bool operator ==(ShrapnelFragment left, ShrapnelFragment right) => left.Equals(right);
    public static bool operator !=(ShrapnelFragment left, ShrapnelFragment right) => !left.Equals(right);
}
