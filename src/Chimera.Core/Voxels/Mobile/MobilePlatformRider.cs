using System;
using System.Numerics;
using Chimera.Core.Physics;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>Contact of a body with a mobile platform, in world space.</summary>
public readonly struct MobilePlatformContact
{
    /// <summary>True when the body stands on the deck (local downward motion was stopped by a platform voxel).</summary>
    public readonly bool OnDeck;
    /// <summary>True when a platform wall or ceiling stopped the body.</summary>
    public readonly bool Blocked;
    /// <summary>World normal of the deck (when <see cref="OnDeck"/>) or of the last blocking face.</summary>
    public readonly Vector3 NormalWorld;
    /// <summary>World position of the body feet after the tick.</summary>
    public readonly Vector3 PointWorld;

    public MobilePlatformContact(bool onDeck, bool blocked, Vector3 normalWorld, Vector3 pointWorld)
    {
        OnDeck = onDeck;
        Blocked = blocked;
        NormalWorld = normalWorld;
        PointWorld = pointWorld;
    }
}

/// <summary>
/// Ride state of one body on one moving platform (a crab deck, a sailing island). Any number of bodies can ride one
/// platform; each keeps its own state.
/// </summary>
public struct MobilePlatformRide
{
    /// <summary>True while the body is inside the platform hand-over zone and steps against the platform.</summary>
    public bool OnDeck;
    /// <summary>Set on deck contact; cleared when the body lands on other ground or in water.</summary>
    public bool Carried;
    /// <summary>True after the body left the platform in the air; <see cref="LeaveVelocity"/> holds the carry.</summary>
    public bool Left;
    /// <summary>Platform point velocity at the moment the body left it (horizontal), m/s.</summary>
    public Vector3 LeaveVelocity;
}

/// <summary>
/// Collision of a world body (hero, pawn, crate) with a moving <see cref="MobileVoxelPlatform"/>.
/// <para>
/// The body box goes into the platform frame with the pose at the start of the tick. The one project collider,
/// <see cref="AabbVoxelCollider.Step"/>, then sweeps it against the local voxels (the platform is an
/// <see cref="IVoxelVolume"/>). The result goes back to the world with the new pose. So a body on the deck moves
/// with the deck (linear + angular × r) and does not slide off a walking crab or a turning ship. A body that is not
/// on the deck gets the platform point velocity subtracted, so the platform does not drag it; a moving wall pushes it.
/// </para>
/// <para>
/// Limits: the body box is axis-aligned in the platform frame. Gravity acts along the local down axis with the
/// component g·cos(tilt); the slope part of gravity on a tilted deck is not applied (deck friction holds the body).
/// </para>
/// </summary>
public static class MobilePlatformRider
{
    /// <summary>
    /// Hand-over rule between the world collider and the platform collider: true when the world feet point is inside
    /// the platform grid bounds, expanded by <paramref name="margin"/> on each side (in the platform frame). Inside,
    /// step the body with <see cref="Step"/>; outside, step it against the world.
    /// </summary>
    public static bool IsNearPlatform(MobileVoxelPlatform platform, Vector3 worldFeet, float margin)
    {
        ArgumentNullException.ThrowIfNull(platform);
        Vector3 p = platform.WorldToLocal(worldFeet);
        return p.X >= -margin && p.X <= platform.SizeX + margin
            && p.Y >= -margin && p.Y <= platform.SizeY + margin
            && p.Z >= -margin && p.Z <= platform.SizeZ + margin;
    }

    /// <summary>
    /// Hand-over of one body between the world and a moving platform, one 60 Hz tick. Near the platform the body steps
    /// against the platform (<see cref="Step(MobileVoxelPlatform, ref KinematicBodyState, in KinematicInput, float, ref bool)"/>)
    /// and the method returns true. Else it returns false and the caller steps the body against the world. A body that
    /// jumped or stepped off in the air keeps the platform velocity of the moment it left (the world step sets only the
    /// walk), until it lands on other ground or in water.
    /// </summary>
    public static bool TryStepOnPlatform(
        MobileVoxelPlatform platform, IVoxelVolume world, ref KinematicBodyState body, in KinematicInput intent, ref MobilePlatformRide ride)
    {
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(world);
        if (!IsNearPlatform(platform, body.Position, AabbVoxelCollider.StepHeight))
        {
            ride.OnDeck = false;
            if (!ride.Carried) return false;
            if (body.IsGrounded || body.InFluid)
            {
                ride.Carried = false; // landed on the world (ground or water)
                ride.Left = false;
                return false;
            }
            if (!ride.Left)
            {
                Vector3 pv = platform.PointVelocity(body.Position);
                ride.LeaveVelocity = new Vector3(pv.X, 0f, pv.Z);
                ride.Left = true;
            }
            Vector3 moved = body.Position + (ride.LeaveVelocity * AabbVoxelCollider.Dt);
            if (!AabbVoxelCollider.Overlaps(world, Aabb.FromFeetCenter(moved, body.HalfExtents))) body.Position = moved;
            return false;
        }

        ride.OnDeck = true;
        ride.Left = false;
        Step(platform, ref body, in intent, intent.Gravity, ref ride.Carried);
        return true;
    }

    /// <summary>
    /// Steps <paramref name="body"/> (world feet position and world velocity) one 60 Hz tick against the platform.
    /// Call it after the platform has moved this tick. <paramref name="worldInput"/> gives the walk direction in the
    /// world frame (X → world X, Y → world Z). <paramref name="gravityMs2"/> must be at least 9.81 m/s².
    /// </summary>
    public static MobilePlatformContact Step(
        MobileVoxelPlatform platform, ref KinematicBodyState body, in KinematicInput worldInput, float gravityMs2)
    {
        bool carried = body.IsGrounded;
        return Step(platform, ref body, in worldInput, gravityMs2, ref carried);
    }

    /// <summary>
    /// As <see cref="Step(MobileVoxelPlatform, ref KinematicBodyState, in KinematicInput, float)"/>, with a
    /// "carried by this platform" flag. The step sets the flag on deck contact. While it is set, an airborne rider
    /// (a jump on the deck) keeps the platform frame and lands where it jumped. The caller clears the flag when the
    /// rider touches other ground.
    /// </summary>
    public static MobilePlatformContact Step(
        MobileVoxelPlatform platform, ref KinematicBodyState body, in KinematicInput worldInput, float gravityMs2, ref bool carried)
    {
        ArgumentNullException.ThrowIfNull(platform);

        bool wasOnDeck = carried || body.IsGrounded;
        Vector3 worldFeet = body.Position;
        Vector3 pointVelocity = platform.PointVelocity(worldFeet);

        // Walk velocity in the world, then relative to the platform material under the body.
        Vector2 dir = worldInput.MoveDirection;
        float dirLen = dir.Length();
        if (dirLen > 1f) dir /= dirLen;
        Vector3 walk = new(dir.X * worldInput.MoveSpeed, 0f, dir.Y * worldInput.MoveSpeed);
        Vector3 relative = wasOnDeck
            ? walk + new Vector3(0f, body.Velocity.Y - pointVelocity.Y, 0f)
            : walk + new Vector3(0f, body.Velocity.Y, 0f) - pointVelocity;

        Quaternion inversePrev = Quaternion.Conjugate(platform.PreviousOrientation);
        Vector3 localRelative = Vector3.Transform(relative, inversePrev);
        Vector2 localWalk = new(localRelative.X, localRelative.Z);
        float localSpeed = localWalk.Length();
        Vector2 localDir = localSpeed > 1e-6f ? localWalk / localSpeed : Vector2.Zero;

        Vector3 localUp = Vector3.Transform(Vector3.UnitY, inversePrev);
        float localGravity = gravityMs2 * MathF.Max(0f, localUp.Y);

        var localInput = new KinematicInput(
            localDir, worldInput.Jump, worldInput.Dive, localSpeed, worldInput.JumpVelocity, localGravity, worldInput.TerminalVelocity);
        var local = new KinematicBodyState(platform.PreviousWorldToLocal(worldFeet), body.HalfExtents)
        {
            Velocity = new Vector3(0f, localRelative.Y, 0f),
            Flags = body.Flags,
        };

        AabbVoxelCollider.Step(platform, ref local, in localInput);

        Vector3 newFeet = platform.LocalToWorld(local.Position);
        body.Position = newFeet;
        body.Velocity = platform.LocalDirectionToWorld(local.Velocity) + platform.PointVelocity(newFeet);
        body.Flags = local.Flags;

        bool onDeck = local.IsGrounded;
        if (onDeck) carried = true;
        bool blocked = local.HitWallX || local.HitWallZ || local.HitCeiling;
        Vector3 normalLocal = Vector3.Zero;
        if (onDeck) normalLocal = Vector3.UnitY;
        else if (local.HitCeiling) normalLocal = -Vector3.UnitY;
        else if (local.HitWallX) normalLocal = new Vector3(localDir.X > 0f ? -1f : 1f, 0f, 0f);
        else if (local.HitWallZ) normalLocal = new Vector3(0f, 0f, localDir.Y > 0f ? -1f : 1f);

        return new MobilePlatformContact(onDeck, blocked, platform.LocalDirectionToWorld(normalLocal), newFeet);
    }
}
