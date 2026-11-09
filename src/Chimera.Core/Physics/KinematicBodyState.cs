using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Core.Physics;

/// <summary>
/// Per-tick collision results written by <see cref="AabbVoxelCollider.Step"/>.
/// </summary>
[Flags]
public enum KinematicCollisionFlags : byte
{
    None = 0,
    /// <summary>Downward Y motion was stopped by a solid voxel this tick (standing on ground).</summary>
    Grounded = 1 << 0,
    /// <summary>Upward Y motion was stopped by a solid voxel this tick.</summary>
    Ceiling = 1 << 1,
    /// <summary>X motion was stopped by a solid voxel this tick.</summary>
    WallX = 1 << 2,
    /// <summary>Z motion was stopped by a solid voxel this tick.</summary>
    WallZ = 1 << 3,
    /// <summary>An automatic 1-voxel step-up was performed this tick.</summary>
    SteppedUp = 1 << 4,
    /// <summary>Body overlaps at least one fluid voxel (water or magma) this tick.</summary>
    InFluid = 1 << 5,
    /// <summary>The eye/head sample point is inside a fluid voxel this tick (drowning / scalding / underwater tint).</summary>
    HeadSubmerged = 1 << 6,
    /// <summary>The densest fluid touched is magma (presentation: incandescent overlay; Core: burn damage hook).</summary>
    InMagma = 1 << 7,
}

/// <summary>
/// Unmanaged kinematic body state for heroes / creatures colliding against the voxel grid.
/// <see cref="Position"/> is the FEET-CENTER (bottom-face center) of the AABB.
/// Body height is <c>2 * HalfExtents.Y</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct KinematicBodyState
{
    /// <summary>Feet-center position in voxel/world units (1 unit = 1 m).</summary>
    public Vector3 Position;

    /// <summary>Velocity in units per second.</summary>
    public Vector3 Velocity;

    /// <summary>Half extents of the AABB (X/Z = horizontal half width, Y = half height).</summary>
    public Vector3 HalfExtents;

    /// <summary>Collision flags produced by the most recent tick.</summary>
    public KinematicCollisionFlags Flags;

    public KinematicBodyState(Vector3 feetPosition, Vector3 halfExtents)
    {
        Position = feetPosition;
        Velocity = Vector3.Zero;
        HalfExtents = halfExtents;
        Flags = KinematicCollisionFlags.None;
    }

    public readonly bool IsGrounded => (Flags & KinematicCollisionFlags.Grounded) != 0;
    public readonly bool HitCeiling => (Flags & KinematicCollisionFlags.Ceiling) != 0;
    public readonly bool HitWallX => (Flags & KinematicCollisionFlags.WallX) != 0;
    public readonly bool HitWallZ => (Flags & KinematicCollisionFlags.WallZ) != 0;
    public readonly bool SteppedUp => (Flags & KinematicCollisionFlags.SteppedUp) != 0;
    public readonly bool InFluid => (Flags & KinematicCollisionFlags.InFluid) != 0;
    public readonly bool HeadSubmerged => (Flags & KinematicCollisionFlags.HeadSubmerged) != 0;
    public readonly bool InMagma => (Flags & KinematicCollisionFlags.InMagma) != 0;

    /// <summary>Total body height (2 * HalfExtents.Y).</summary>
    public readonly float Height => 2f * HalfExtents.Y;

    /// <summary>World-space AABB of the body at its current position.</summary>
    public readonly Aabb Bounds => Aabb.FromFeetCenter(Position, HalfExtents);
}

/// <summary>
/// Immutable per-tick movement intent for <see cref="AabbVoxelCollider.Step"/>.
/// </summary>
public readonly struct KinematicInput
{
    public const float DefaultMoveSpeed = 4.3f;          // m/s (Minecraft walk ≈ 4.317)
    public const float DefaultJumpVelocity = 9.0f;       // m/s → apex ≈ 1.27 m at default gravity
    public const float DefaultGravity = 32.0f;           // m/s² (snappy game gravity)
    public const float DefaultTerminalVelocity = 78.4f;  // m/s

    /// <summary>Desired horizontal direction: X → world X, Y → world Z. Normalized if length &gt; 1.</summary>
    public readonly Vector2 MoveDirection;
    /// <summary>Jump requested this tick (only applied when grounded on the previous tick).</summary>
    public readonly bool Jump;
    /// <summary>Dive / descend requested this tick (submerges/swims downward in fluid, or crouches on land).</summary>
    public readonly bool Dive;
    /// <summary>Horizontal speed in m/s.</summary>
    public readonly float MoveSpeed;
    /// <summary>Instantaneous upward velocity applied on jump, m/s.</summary>
    public readonly float JumpVelocity;
    /// <summary>Gravity magnitude, m/s² (positive = downward).</summary>
    public readonly float Gravity;
    /// <summary>Maximum vertical speed magnitude, m/s.</summary>
    public readonly float TerminalVelocity;

    public KinematicInput(
        Vector2 moveDirection,
        bool jump,
        bool dive = false,
        float moveSpeed = DefaultMoveSpeed,
        float jumpVelocity = DefaultJumpVelocity,
        float gravity = DefaultGravity,
        float terminalVelocity = DefaultTerminalVelocity)
    {
        MoveDirection = moveDirection;
        Jump = jump;
        Dive = dive;
        MoveSpeed = moveSpeed;
        JumpVelocity = jumpVelocity;
        Gravity = gravity;
        TerminalVelocity = terminalVelocity;
    }

    /// <summary>No movement, no jump, default physics parameters.</summary>
    public static KinematicInput Idle => new(Vector2.Zero, false, false);
}
