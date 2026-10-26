using System.Numerics;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Physics;

/// <summary>
/// Immutable axis-aligned bounding box in world (voxel) space. 1 unit = 1 voxel = 1 m.
/// Pure value type: zero heap allocation, no engine dependencies.
/// </summary>
public readonly struct Aabb
{
    public readonly Vector3 Min;
    public readonly Vector3 Max;

    public Aabb(Vector3 min, Vector3 max)
    {
        Min = min;
        Max = max;
    }

    public Vector3 Center => (Min + Max) * 0.5f;
    public Vector3 Size => Max - Min;
    public Vector3 HalfExtents => (Max - Min) * 0.5f;

    /// <summary>Creates a box from its geometric center and half extents.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Aabb FromCenterExtents(Vector3 center, Vector3 halfExtents)
        => new(center - halfExtents, center + halfExtents);

    /// <summary>
    /// Creates a box from a feet-center position (bottom face center) and half extents.
    /// Height = 2 * halfExtents.Y.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Aabb FromFeetCenter(Vector3 feet, Vector3 halfExtents)
        => new(
            new Vector3(feet.X - halfExtents.X, feet.Y, feet.Z - halfExtents.Z),
            new Vector3(feet.X + halfExtents.X, feet.Y + 2f * halfExtents.Y, feet.Z + halfExtents.Z));

    /// <summary>Returns a copy offset by <paramref name="offset"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Aabb Translate(Vector3 offset) => new(Min + offset, Max + offset);

    /// <summary>
    /// Strict overlap test: boxes that merely touch on a face do NOT intersect.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Intersects(in Aabb other)
        => Min.X < other.Max.X && Max.X > other.Min.X
        && Min.Y < other.Max.Y && Max.Y > other.Min.Y
        && Min.Z < other.Max.Z && Max.Z > other.Min.Z;

    /// <summary>Returns true if the point lies inside or on the boundary of the box.</summary>
    public bool Contains(Vector3 point)
        => point.X >= Min.X && point.X <= Max.X
        && point.Y >= Min.Y && point.Y <= Max.Y
        && point.Z >= Min.Z && point.Z <= Max.Z;

    public override string ToString() => $"Aabb(Min={Min}, Max={Max})";
}
