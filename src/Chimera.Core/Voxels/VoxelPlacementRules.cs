using System;
using System.Numerics;

namespace Chimera.Core.Voxels;

/// <summary>
/// Pure, allocation-free validation rules for interactive right-click block placement (fort construction / breach sealing).
/// Shared by presentation (instant HUD feedback) and the authoritative simulation worker (final gate).
/// </summary>
public static class VoxelPlacementRules
{
    /// <summary>Outcome of a placement validation.</summary>
    public enum PlacementVerdict : byte
    {
        Valid = 0,
        NoHit = 1,
        /// <summary>Ray origin was inside a solid voxel, so there is no adjacent air face to build on.</summary>
        OriginInsideSolid = 2,
        /// <summary>Placement cell is not a face neighbor of the hit voxel (corrupt / degenerate hit).</summary>
        NotFaceAdjacent = 3,
        /// <summary>Placement cell is already occupied.</summary>
        Occupied = 4,
        /// <summary>Placement cell overlaps a kinematic body (would entomb the hero).</summary>
        BlockedByBody = 5
    }

    /// <summary>
    /// Validates the raycast hit's <see cref="VoxelRaycastHit.PlacementVoxel"/> against the volume:
    /// it must be a face neighbor of the hit voxel and currently Air or permeable fluid (for breach sealing).
    /// </summary>
    public static PlacementVerdict ValidateTarget(IVoxelVolume volume, in VoxelRaycastHit hit)
    {
        ArgumentNullException.ThrowIfNull(volume);

        if (!hit.HasHit)
        {
            return PlacementVerdict.NoHit;
        }

        int dx = hit.PlaceX - hit.VoxelX;
        int dy = hit.PlaceY - hit.VoxelY;
        int dz = hit.PlaceZ - hit.VoxelZ;
        int manhattan = Math.Abs(dx) + Math.Abs(dy) + Math.Abs(dz);

        if (manhattan == 0)
        {
            return PlacementVerdict.OriginInsideSolid;
        }

        if (manhattan != 1)
        {
            return PlacementVerdict.NotFaceAdjacent;
        }

        return volume.GetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ).IsSolid
            ? PlacementVerdict.Occupied
            : PlacementVerdict.Valid;
    }

    /// <summary>
    /// True if the unit voxel cell at (x, y, z) strictly overlaps the axis-aligned box [<paramref name="bodyMin"/>, <paramref name="bodyMax"/>].
    /// Touching faces do not count as overlap, so a block can be placed directly under the hero's feet or flush against them.
    /// </summary>
    public static bool CellOverlapsBody(int x, int y, int z, Vector3 bodyMin, Vector3 bodyMax)
    {
        return x < bodyMax.X && x + 1 > bodyMin.X &&
               y < bodyMax.Y && y + 1 > bodyMin.Y &&
               z < bodyMax.Z && z + 1 > bodyMin.Z;
    }
}
