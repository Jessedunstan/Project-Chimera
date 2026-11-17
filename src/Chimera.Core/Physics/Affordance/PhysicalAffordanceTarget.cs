using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Physics.Affordance;

/// <summary>
/// Categorical taxonomy of physical affordances recognized by actors without pre-canned animations.
/// Derived from empirical causal mechanics (hinges, pivots, surfaces, projectiles).
/// </summary>
public enum AffordanceCategory : byte
{
    None = 0,
    HingedBarrier = 1,       // Doors, hatches, portcullises, trapdoors, window shutters
    PivotLever = 2,          // Levers, hydraulic pump arms, sluice valves, capstan windlasses
    SupportFooting = 3,      // Climbable ledges, stepping stones, grip rungs
    PortableProjectile = 4   // Loose rocks, throwing stones, physical tools, movable boulders
}

/// <summary>
/// Bitmask flags representing dynamic mechanical state of an affordance target.
/// </summary>
[Flags]
public enum AffordanceStateFlags : byte
{
    None = 0,
    IsLatched = 1 << 0,          // Mechanical latch engaged; requires initial unlatch torque/force
    IsGrasped = 1 << 1,          // An actor currently holds the grasp anchor
    IsBlocked = 1 << 2,          // External obstruction preventing rotation or motion
    IsInertialMoving = 1 << 3,   // Currently coasting with non-zero angular or linear velocity
    IsDiscovered = 1 << 4        // Categorized into the actor's cognitive concept cluster
}

/// <summary>
/// Unmanaged 80-byte physical affordance target record.
/// Pure C#, Pack = 4, 0 steady-state heap allocations (Law I, Law V, Law VIII, Law IX).
/// Encapsulates hinge axes, leverage arms, grasp anchors, inertia tensors, and swing limits.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PhysicalAffordanceTarget : IEquatable<PhysicalAffordanceTarget>
{
    public uint TargetId;                           // 4 bytes: Unique identifier
    public AffordanceCategory Category;             // 1 byte: Primary physical affordance category
    public AffordanceStateFlags StateFlags;          // 1 byte: Dynamic state flags
    public ushort MaterialCode;                     // 2 bytes: Underlying MaterialId (e.g. WoodOak, MetalIron)

    public Vector3 HingeAnchor;                     // 12 bytes: World coordinate of pivot/hinge anchor
    public Vector3 HingeAxis;                       // 12 bytes: Normalized axis of rotation (e.g. UnitY for door)
    public float LeverageArmLength;                 // 4 bytes: Distance from hinge to free edge/handle (r in meters)

    public Vector3 GraspAnchor;                     // 12 bytes: Current world coordinate of optimal grasp point
    public float CurrentAngleRad;                   // 4 bytes: Current rotation angle (theta in radians)
    public float MinAngleRad;                       // 4 bytes: Closed limit (e.g. 0.0 rad)
    public float MaxAngleRad;                       // 4 bytes: Fully open limit (e.g. 1.5708 rad / 90 degrees)

    public float AngularInertia;                    // 4 bytes: I = (1/3) * m * r^2 in kg*m^2
    public float AngularVelocityRadPerSec;          // 4 bytes: Current angular velocity (omega in rad/s)
    public float FrictionResistanceTorque;          // 4 bytes: Coulomb friction torque opposing motion (N*m)
    public float LatchBreakTorque;                  // 4 bytes: Torque threshold required to overcome latch (N*m)
    public float Restitution;                       // 4 bytes: Restitution bounce factor (0.0 = inelastic stop)

    public bool IsLatched => (StateFlags & AffordanceStateFlags.IsLatched) != 0;
    public bool IsGrasped => (StateFlags & AffordanceStateFlags.IsGrasped) != 0;
    public bool IsBlocked => (StateFlags & AffordanceStateFlags.IsBlocked) != 0;
    public bool IsInertialMoving => (StateFlags & AffordanceStateFlags.IsInertialMoving) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PhysicalAffordanceTarget(
        uint targetId,
        AffordanceCategory category,
        MaterialId material,
        Vector3 hingeAnchor,
        Vector3 hingeAxis,
        float leverageArmLength,
        float minAngleRad = 0.0f,
        float maxAngleRad = 1.5708f,
        float doorMassKg = 35.0f,
        float frictionTorque = 4.5f,
        float latchBreakTorque = 12.0f)
    {
        TargetId = targetId;
        Category = category;
        StateFlags = latchBreakTorque > 0.0f ? AffordanceStateFlags.IsLatched : AffordanceStateFlags.None;
        MaterialCode = (ushort)material;

        HingeAnchor = hingeAnchor;
        HingeAxis = Vector3.Normalize(hingeAxis);
        LeverageArmLength = MathF.Max(0.1f, leverageArmLength);

        CurrentAngleRad = minAngleRad;
        MinAngleRad = minAngleRad;
        MaxAngleRad = MathF.Max(minAngleRad, maxAngleRad);

        // Solid rectangular slab pivoting at one edge: I = (1/3) * m * w^2
        AngularInertia = MathF.Max(0.5f, (1.0f / 3.0f) * doorMassKg * (leverageArmLength * leverageArmLength));
        AngularVelocityRadPerSec = 0.0f;
        FrictionResistanceTorque = frictionTorque;
        LatchBreakTorque = latchBreakTorque;
        Restitution = 0.0f;

        // Initialize grasp anchor at edge opposite hinge
        GraspAnchor = ComputeGraspPosition(HingeAnchor, HingeAxis, LeverageArmLength, CurrentAngleRad, 1.0f);
    }

    /// <summary>
    /// Computes the world grasp point along the affordance target given current swing angle and relative height.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeGraspPosition(Vector3 anchor, Vector3 axis, float armLength, float angleRad, float heightOffset)
    {
        // Reference perpendicular vector in horizontal plane
        Vector3 tangentRef = MathF.Abs(axis.Y) > 0.8f ? Vector3.UnitX : Vector3.UnitY;
        Vector3 radVector = Vector3.Normalize(Vector3.Cross(axis, tangentRef));

        // Rotate radial vector around hinge axis by angleRad (Rodrigues' rotation formula)
        Vector3 rotatedRad = (radVector * MathF.Cos(angleRad)) +
                             (Vector3.Cross(axis, radVector) * MathF.Sin(angleRad)) +
                             (axis * (Vector3.Dot(axis, radVector) * (1.0f - MathF.Cos(angleRad))));

        return anchor + (rotatedRad * armLength) + (axis * heightOffset);
    }

    /// <summary>
    /// Calculates the mechanical advantage (0.0 to 1.0) of a contact point along the affordance target.
    /// Grabbing opposite the hinge yields MA = 1.0; pushing directly near the hinge yields MA &lt; 0.15.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float CalculateMechanicalAdvantage(Vector3 contactPoint)
    {
        Vector3 toContact = contactPoint - HingeAnchor;
        // Project onto plane perpendicular to hinge axis
        Vector3 perp = toContact - (HingeAxis * Vector3.Dot(toContact, HingeAxis));
        float contactRadius = perp.Length();
        return Math.Clamp(contactRadius / LeverageArmLength, 0.05f, 1.0f);
    }

    /// <summary>
    /// Evaluates torque tau = r x F projected along the hinge axis.
    /// Returns signed torque in N*m (positive = opens toward MaxAngle; negative = closes toward MinAngle).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float ComputeAppliedTorque(Vector3 contactPoint, Vector3 appliedForce)
    {
        Vector3 r = contactPoint - HingeAnchor;
        Vector3 torqueVector = Vector3.Cross(r, appliedForce);
        return Vector3.Dot(torqueVector, HingeAxis);
    }

    public readonly bool Equals(PhysicalAffordanceTarget other) =>
        TargetId == other.TargetId &&
        Category == other.Category &&
        StateFlags == other.StateFlags &&
        HingeAnchor.Equals(other.HingeAnchor) &&
        HingeAxis.Equals(other.HingeAxis) &&
        CurrentAngleRad.Equals(other.CurrentAngleRad);

    public override readonly bool Equals(object? obj) => obj is PhysicalAffordanceTarget other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(TargetId, Category, HingeAnchor, CurrentAngleRad);
}
