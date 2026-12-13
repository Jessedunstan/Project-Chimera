using System;
using System.Numerics;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology.Possession;

/// <summary>
/// The surface that a clinging body holds. <see cref="Normal"/> is the outward normal of the held voxel face, a world
/// axis: (0, -1, 0) under a ceiling, (±1, 0, 0) or (0, 0, ±1) on a wall. It is zero when the body holds nothing: then the
/// body walks on the floor or falls with the collider step. <see cref="FrameX"/> and <see cref="FrameZ"/> are the surface
/// directions of the player's world X and Z move input. They turn with the body at each corner (floor to wall: "into
/// the wall" becomes "up"; wall to ceiling: "up" becomes "on along the ceiling"), so one held key carries the body round
/// a corner and on. <see cref="Forward"/> is the last move direction on the surface (the body model faces it).
/// </summary>
public struct SurfaceGrip
{
    public Vector3 Normal;
    public Vector3 FrameX;
    public Vector3 FrameZ;
    public Vector3 Forward;

    public readonly bool IsHolding => Normal != Vector3.Zero;

    /// <summary>No hold: the move input goes to world X and Z.</summary>
    public static SurfaceGrip None => new() { FrameX = Vector3.UnitX, FrameZ = Vector3.UnitZ, Forward = Vector3.UnitZ };
}

/// <summary>The result of one <see cref="SurfaceCling.Step"/>.</summary>
public enum ClingOutcome : byte
{
    /// <summary>The body holds a wall or a ceiling.</summary>
    Holding = 0,
    /// <summary>The body came round a corner onto a floor: the collider step walks it from the next tick.</summary>
    OnFloor = 1,
    /// <summary>The body let go (no solid face in reach, or a fluid): the collider step lets it fall from the next tick.</summary>
    Released = 2,
}

/// <summary>
/// Wall and ceiling walking of a possessed body (spider legs, gecko toe pads). The body box moves only with the swept
/// voxel moves of <see cref="AabbVoxelCollider.MoveAlongAxis"/>: no teleport, no move into rock. A hold needs a solid
/// voxel face within the grip reach of the box (Law IX): air and fluid voxels give no hold, and a body in a fluid lets go.
/// While the body holds, the adhesion carries its weight (<see cref="CanCling"/>), so no gravity acts on it; when it lets
/// go, the collider step with gravity takes over. Inside corner: the face that stops the move becomes the held face.
/// Outside corner: when the held face ends under the body, the body goes round the edge onto the next face.
/// Static and allocation free; deterministic (the same inputs give the same path).
/// </summary>
public static class SurfaceCling
{
    private const float Dt = AabbVoxelCollider.Dt;

    /// <summary>
    /// The toe pads carry the weight: adhesion stress x footprint area (the box base, 4 x half width x half depth) is at
    /// least m x g. The weight grows with body size cubed and the footprint with size squared, so a large body cannot cling.
    /// <paramref name="extraGripAreaM2"/> is the grip of extra limbs (folded wings, <see cref="WingProfile.GripAreaM2"/>).
    /// </summary>
    public static bool CanCling(float massKg, Vector3 halfExtents, float gravity, float adhesionPascals, float extraGripAreaM2 = 0.0f) =>
        GripForce(halfExtents, adhesionPascals, extraGripAreaM2) >= massKg * gravity;

    /// <summary>The adhesion force of the toe pads (the box footprint) plus extra limbs: stress x area, N.</summary>
    public static float GripForce(Vector3 halfExtents, float adhesionPascals, float extraGripAreaM2 = 0.0f) =>
        adhesionPascals * ((4.0f * halfExtents.X * halfExtents.Z) + extraGripAreaM2);

    /// <summary>
    /// Takes hold of the voxel face whose outward normal is <paramref name="normal"/> (a world axis, not the floor): a solid
    /// voxel face must be within <paramref name="reach"/> of the box toward -normal, and the body must not be in a fluid.
    /// The box moves onto the face (a swept move of at most the reach) and the input frame turns onto the new surface.
    /// </summary>
    public static bool TryGrab(IVoxelVolume world, ref KinematicBodyState body, ref SurfaceGrip grip, Vector3 normal, float reach)
    {
        if (normal.Y > 0.0f || InFluid(world, in body)) return false; // a floor is walked with the collider step
        Vector3 p = body.Position;
        if (!Press(world, ref p, body.HalfExtents, normal, reach)) return false;
        body.Position = p;
        Hold(ref body, ref grip, normal);
        return true;
    }

    /// <summary>
    /// Outside corner: the floor (or the held face) ended under the body after it moved by <paramref name="move"/>. The body
    /// goes round the edge (the reach past it, then back to the face) and holds the face that faces the main move
    /// direction. False when no solid face is there in reach: then the body is unchanged.
    /// </summary>
    public static bool TryGrabOverEdge(IVoxelVolume world, ref KinematicBodyState body, ref SurfaceGrip grip, Vector3 move, float reach)
    {
        if (InFluid(world, in body)) return false;
        Vector3 from = grip.IsHolding ? grip.Normal : Vector3.UnitY;
        int axis = MainAxis(move, Axis(from));
        if (axis < 0) return false;
        Vector3 to = MathF.Sign(Component(move, axis)) * Unit(axis);
        Vector3 p = body.Position;
        if (!RoundEdge(world, ref p, body.HalfExtents, from, to, MathF.Abs(Component(move, axis)), reach)) return false;
        body.Position = p;
        if (to.Y > 0.0f) Land(ref body, ref grip);
        else Hold(ref body, ref grip, to);
        return true;
    }

    /// <summary>True when a solid floor is within <paramref name="depth"/> under the box.</summary>
    public static bool FloorWithin(IVoxelVolume world, in KinematicBodyState body, float depth)
    {
        Vector3 p = body.Position;
        return AabbVoxelCollider.MoveAlongAxis(world, ref p, body.HalfExtents, 1, -depth);
    }

    /// <summary>Lets go: the body holds nothing, keeps no velocity, and falls with the collider step from the next tick.</summary>
    public static ClingOutcome Release(ref KinematicBodyState body, ref SurfaceGrip grip)
    {
        grip = SurfaceGrip.None;
        body.Velocity = Vector3.Zero;
        body.Flags = KinematicCollisionFlags.None;
        return ClingOutcome.Released;
    }

    /// <summary>
    /// One 60 Hz tick on the held surface: the hold check, then the move of <paramref name="input"/> (world X/Z keys, mapped
    /// through the grip frame) at <paramref name="speed"/> m/s along the surface, round an inside or an outside corner.
    /// </summary>
    public static ClingOutcome Step(IVoxelVolume world, ref KinematicBodyState body, ref SurfaceGrip grip, Vector2 input, float speed, float reach)
    {
        Vector3 n = grip.Normal;
        Vector3 h = body.HalfExtents;
        Vector3 p = body.Position;
        if (!grip.IsHolding || InFluid(world, in body) || !Press(world, ref p, h, n, reach)) return Release(ref body, ref grip);

        float lengthSq = input.LengthSquared();
        if (lengthSq > 1.0f) input /= MathF.Sqrt(lengthSq);
        Vector3 m = ((input.X * grip.FrameX) + (input.Y * grip.FrameZ)) * (speed * Dt);
        if (m.LengthSquared() > 0.0f)
        {
            grip.Forward = Vector3.Normalize(m);
            int normalAxis = Axis(n);
            for (int axis = 0; axis < 3; axis++)
            {
                float d = Component(m, axis);
                if (axis == normalAxis || d == 0.0f) continue;
                if (!AabbVoxelCollider.MoveAlongAxis(world, ref p, h, axis, d)) continue;
                // Inside corner: the face that stopped the move is the next surface (its normal points back at the body).
                body.Position = p;
                Vector3 next = -MathF.Sign(d) * Unit(axis);
                if (next.Y > 0.0f)
                {
                    Land(ref body, ref grip);
                    return ClingOutcome.OnFloor;
                }
                Hold(ref body, ref grip, next);
                return ClingOutcome.Holding;
            }

            Vector3 held = p;
            if (!Press(world, ref held, h, n, reach))
            {
                body.Position = p;
                if (!TryGrabOverEdge(world, ref body, ref grip, m, reach)) return Release(ref body, ref grip);
                return grip.IsHolding ? ClingOutcome.Holding : ClingOutcome.OnFloor;
            }
            p = held;
        }
        body.Position = p;
        body.Velocity = m / Dt;
        body.Flags = ContactFlag(n);
        return ClingOutcome.Holding;
    }

    /// <summary>
    /// The rotation of a body model whose feet point at the held face and whose head points along <see cref="SurfaceGrip.Forward"/>,
    /// as Euler angles in the Y, X, Z order of a Godot node (local +Y = up, local +Z = forward).
    /// </summary>
    public static Vector3 ModelEulerYxz(in SurfaceGrip grip)
    {
        Vector3 up = grip.Normal;
        Vector3 forward = grip.Forward - (Vector3.Dot(grip.Forward, up) * up);
        if (forward.LengthSquared() < 1e-6f) forward = grip.FrameZ;
        forward = Vector3.Normalize(forward);
        Vector3 right = Vector3.Cross(up, forward);
        // Basis rows: m[r][c] = component r of basis column c (X = right, Y = up, Z = forward).
        float m12 = forward.Y;
        if (m12 >= 1.0f - 1e-6f) return new Vector3(-MathF.PI * 0.5f, -MathF.Atan2(up.X, right.X), 0.0f);
        if (m12 <= -1.0f + 1e-6f) return new Vector3(MathF.PI * 0.5f, MathF.Atan2(up.X, right.X), 0.0f);
        return new Vector3(MathF.Asin(-m12), MathF.Atan2(forward.X, forward.Z), MathF.Atan2(right.Y, up.Y));
    }

    /// <summary>The body box keeps its world axes; the model stands on the held face: the box centre less the half size along the normal.</summary>
    public static Vector3 ModelFeet(Vector3 feet, Vector3 halfExtents, Vector3 normal)
    {
        Vector3 centre = feet + new Vector3(0.0f, halfExtents.Y, 0.0f);
        return centre - (normal * Vector3.Abs(normal) * halfExtents);
    }

    private static void Hold(ref KinematicBodyState body, ref SurfaceGrip grip, Vector3 normal)
    {
        Turn(ref grip, normal);
        grip.Normal = normal;
        body.Velocity = Vector3.Zero;
        body.Flags = ContactFlag(normal);
    }

    private static void Land(ref KinematicBodyState body, ref SurfaceGrip grip)
    {
        grip = SurfaceGrip.None;
        body.Velocity = Vector3.Zero;
        body.Flags = KinematicCollisionFlags.Grounded;
    }

    /// <summary>
    /// Turns the input frame from the held surface (the floor when none) onto the surface with normal <paramref name="to"/>:
    /// a quarter turn about from x to. Opposite or equal normals keep the frame (it already lies in the new plane).
    /// </summary>
    private static void Turn(ref SurfaceGrip grip, Vector3 to)
    {
        Vector3 from = grip.IsHolding ? grip.Normal : Vector3.UnitY;
        Vector3 axis = Vector3.Cross(from, to);
        if (axis.LengthSquared() < 0.5f) return;
        grip.FrameX = QuarterTurn(grip.FrameX, axis);
        grip.FrameZ = QuarterTurn(grip.FrameZ, axis);
        grip.Forward = QuarterTurn(grip.Forward, axis);
    }

    /// <summary>Rotation by 90 degrees about the unit axis a: v' = (a.v) a + a x v.</summary>
    private static Vector3 QuarterTurn(Vector3 v, Vector3 a) => (Vector3.Dot(a, v) * a) + Vector3.Cross(a, v);

    /// <summary>Moves the box onto the face toward -normal when one is within reach. False (box unchanged) when none is.</summary>
    private static bool Press(IVoxelVolume world, ref Vector3 p, Vector3 h, Vector3 normal, float reach)
    {
        int axis = Axis(normal);
        Vector3 q = p;
        if (!AabbVoxelCollider.MoveAlongAxis(world, ref q, h, axis, -Component(normal, axis) * reach)) return false;
        p = q;
        return true;
    }

    /// <summary>
    /// The swept way round an outside edge: on past the edge by the reach (toward the old face side), then back toward the
    /// new face (normal <paramref name="to"/>) by the overshoot of up to two ticks plus the reach. True when the new face stops the box.
    /// </summary>
    private static bool RoundEdge(IVoxelVolume world, ref Vector3 p, Vector3 h, Vector3 from, Vector3 to, float along, float reach)
    {
        Vector3 q = p;
        int fromAxis = Axis(from), toAxis = Axis(to);
        AabbVoxelCollider.MoveAlongAxis(world, ref q, h, fromAxis, -Component(from, fromAxis) * reach);
        if (!AabbVoxelCollider.MoveAlongAxis(world, ref q, h, toAxis, -Component(to, toAxis) * ((2.0f * along) + reach))) return false;
        p = q;
        return true;
    }

    private static bool InFluid(IVoxelVolume world, in KinematicBodyState body)
    {
        AabbVoxelCollider.SampleFluid(world, body.Position, body.HalfExtents, out float submerged, out _, out _, out _);
        return submerged > 0.0f;
    }

    private static KinematicCollisionFlags ContactFlag(Vector3 n) =>
        n.Y > 0.0f ? KinematicCollisionFlags.Grounded :
        n.Y < 0.0f ? KinematicCollisionFlags.Ceiling :
        n.X != 0.0f ? KinematicCollisionFlags.WallX : KinematicCollisionFlags.WallZ;

    /// <summary>The axis with the largest move, other than <paramref name="skip"/>; -1 when there is no move.</summary>
    private static int MainAxis(Vector3 move, int skip)
    {
        int best = -1;
        float bestAbs = 0.0f;
        for (int axis = 0; axis < 3; axis++)
        {
            float a = MathF.Abs(Component(move, axis));
            if (axis == skip || a <= bestAbs) continue;
            best = axis;
            bestAbs = a;
        }
        return best;
    }

    private static int Axis(Vector3 n) => n.X != 0.0f ? 0 : n.Y != 0.0f ? 1 : 2;

    private static float Component(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;

    private static Vector3 Unit(int axis) => axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
}
