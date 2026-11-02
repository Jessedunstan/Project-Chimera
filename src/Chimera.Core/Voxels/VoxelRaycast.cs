using System;
using System.Numerics;

namespace Chimera.Core.Voxels;

/// <summary>
/// Result data for a voxel raycast intersection.
/// </summary>
public readonly record struct VoxelRaycastHit(
    bool HasHit,
    int VoxelX,
    int VoxelY,
    int VoxelZ,
    int PlaceX,
    int PlaceY,
    int PlaceZ,
    Vector3 Normal,
    float Distance,
    Voxel Voxel)
{
    public static readonly VoxelRaycastHit None = default;

    /// <summary>
    /// Placement voxel coordinates (adjacent face neighbor where a newly placed voxel should be positioned).
    /// </summary>
    public (int X, int Y, int Z) PlacementVoxel => (PlaceX, PlaceY, PlaceZ);
}

/// <summary>
/// Fast 3D Amanatides & Woo digital differential analyzer (DDA) raycaster.
/// Traverses discrete voxel grids in O(N) integer steps with zero steady-state heap allocations.
/// </summary>
public static class VoxelRaycast
{
    private const float Epsilon = 1e-6f;

    /// <summary>
    /// Casts a ray through the voxel volume, returning the first solid (or fluid if <paramref name="hitFluids"/> is true) voxel hit within <paramref name="maxDistance"/>.
    /// </summary>
    public static bool Cast(
        IVoxelVolume volume,
        Vector3 origin,
        Vector3 direction,
        float maxDistance,
        out VoxelRaycastHit hit,
        bool hitFluids = false)
    {
        ArgumentNullException.ThrowIfNull(volume);

        if (maxDistance <= 0f || direction.LengthSquared() < Epsilon)
        {
            hit = VoxelRaycastHit.None;
            return false;
        }

        Vector3 dir = Vector3.Normalize(direction);

        // Current voxel integer coordinate (using floor division for negative values)
        int x = (int)MathF.Floor(origin.X);
        int y = (int)MathF.Floor(origin.Y);
        int z = (int)MathF.Floor(origin.Z);

        // If the origin is already inside a target voxel
        Voxel startVoxel = volume.GetVoxel(x, y, z);
        bool startHit = hitFluids ? !startVoxel.IsAir : startVoxel.IsSolid;
        if (startHit)
        {
            hit = new VoxelRaycastHit(
                HasHit: true,
                VoxelX: x, VoxelY: y, VoxelZ: z,
                PlaceX: x, PlaceY: y, PlaceZ: z,
                Normal: -dir,
                Distance: 0f,
                Voxel: startVoxel);
            return true;
        }

        // Ray direction step signs (+1, -1, or 0)
        int stepX = dir.X > Epsilon ? 1 : (dir.X < -Epsilon ? -1 : 0);
        int stepY = dir.Y > Epsilon ? 1 : (dir.Y < -Epsilon ? -1 : 0);
        int stepZ = dir.Z > Epsilon ? 1 : (dir.Z < -Epsilon ? -1 : 0);

        // Distance along ray to cross one voxel unit
        float tDeltaX = stepX != 0 ? MathF.Abs(1.0f / dir.X) : float.PositiveInfinity;
        float tDeltaY = stepY != 0 ? MathF.Abs(1.0f / dir.Y) : float.PositiveInfinity;
        float tDeltaZ = stepZ != 0 ? MathF.Abs(1.0f / dir.Z) : float.PositiveInfinity;

        // Distance to next voxel boundary
        float tMaxX = stepX > 0 ? ((x + 1) - origin.X) / dir.X : (stepX < 0 ? (origin.X - x) / -dir.X : float.PositiveInfinity);
        float tMaxY = stepY > 0 ? ((y + 1) - origin.Y) / dir.Y : (stepY < 0 ? (origin.Y - y) / -dir.Y : float.PositiveInfinity);
        float tMaxZ = stepZ > 0 ? ((z + 1) - origin.Z) / dir.Z : (stepZ < 0 ? (origin.Z - z) / -dir.Z : float.PositiveInfinity);

        int prevX = x;
        int prevY = y;
        int prevZ = z;
        Vector3 hitNormal = Vector3.Zero;
        float currentDist = 0f;

        while (currentDist <= maxDistance)
        {
            prevX = x;
            prevY = y;
            prevZ = z;

            if (tMaxX < tMaxY)
            {
                if (tMaxX < tMaxZ)
                {
                    currentDist = tMaxX;
                    x += stepX;
                    tMaxX += tDeltaX;
                    hitNormal = new Vector3(-stepX, 0f, 0f);
                }
                else
                {
                    currentDist = tMaxZ;
                    z += stepZ;
                    tMaxZ += tDeltaZ;
                    hitNormal = new Vector3(0f, 0f, -stepZ);
                }
            }
            else
            {
                if (tMaxY < tMaxZ)
                {
                    currentDist = tMaxY;
                    y += stepY;
                    tMaxY += tDeltaY;
                    hitNormal = new Vector3(0f, -stepY, 0f);
                }
                else
                {
                    currentDist = tMaxZ;
                    z += stepZ;
                    tMaxZ += tDeltaZ;
                    hitNormal = new Vector3(0f, 0f, -stepZ);
                }
            }

            if (currentDist > maxDistance)
            {
                break;
            }

            Voxel sampled = volume.GetVoxel(x, y, z);
            bool isHit = hitFluids ? !sampled.IsAir : sampled.IsSolid;
            if (isHit)
            {
                hit = new VoxelRaycastHit(
                    HasHit: true,
                    VoxelX: x, VoxelY: y, VoxelZ: z,
                    PlaceX: prevX, PlaceY: prevY, PlaceZ: prevZ,
                    Normal: hitNormal,
                    Distance: currentDist,
                    Voxel: sampled);
                return true;
            }
        }

        hit = VoxelRaycastHit.None;
        return false;
    }
}
