using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.Psychology;

/// <summary>
/// Unmanaged spatial scan result capturing the physical voxel enclosure geometry surrounding an entity.
/// Evaluates vertical headroom, cardinal wall clearances, room span, floor area, and enclosure score.
/// Pure C#, 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct EnclosureVoxelScan
{
    public float HeadroomY;             // Clearance in voxels to overhead solid ceiling (999.0f if open sky)
    public float ClearanceNorth;        // Clearance towards +Z (voxels)
    public float ClearanceSouth;        // Clearance towards -Z (voxels)
    public float ClearanceEast;         // Clearance towards +X (voxels)
    public float ClearanceWest;         // Clearance towards -X (voxels)
    public int SpanX;                   // Total horizontal span along X: ClearanceEast + ClearanceWest + 1
    public int SpanZ;                   // Total horizontal span along Z: ClearanceNorth + ClearanceSouth + 1
    public int HorizontalArea;          // SpanX * SpanZ floor area
    public bool HasOverheadSolid;       // True if solid block directly overhead within scan limit
    public bool HasSkyAccess;           // True if no solid blocks found directly overhead
    public bool IsCrampedQuarters;      // True if SpanX < 3 || SpanZ < 3 (or area < 9 voxels)
    public bool IsTightCrawlway;        // True if HeadroomY <= 1.0f
    public float EnclosureScore01;      // [0.0, 1.0] 0.0 = vast cavern/sky, 1.0 = tight confinement
}

/// <summary>
/// High-performance, zero-allocation spatial enclosure analyzer.
/// Performs directional ray-marches through voxel space to calculate physical enclosure geometry,
/// room boundary dimensions, and headroom clearances for psychological evaluation.
/// </summary>
public static class SpatialEnclosureCalculator
{
    public const int DefaultMaxHorizontalScan = 16;
    public const int DefaultMaxSkyScan = 64;

    /// <summary>
    /// Evaluates the physical enclosure metrics around a world voxel coordinate.
    /// Pure C#, zero heap allocations in inner loop.
    /// </summary>
    /// <param name="world">Queryable voxel volume.</param>
    /// <param name="footX">Entity base foot X coordinate.</param>
    /// <param name="footY">Entity base foot Y coordinate (floor level).</param>
    /// <param name="footZ">Entity base foot Z coordinate.</param>
    /// <param name="maxHorizontalScan">Max radius in voxels to search for walls.</param>
    /// <param name="maxSkyScan">Max height in voxels to search for ceilings/sky.</param>
    /// <returns>Computed unmanaged <see cref="EnclosureVoxelScan"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static EnclosureVoxelScan ScanEnclosure(
        IVoxelVolume world,
        int footX,
        int footY,
        int footZ,
        int maxHorizontalScan = DefaultMaxHorizontalScan,
        int maxSkyScan = DefaultMaxSkyScan)
    {
        var scan = new EnclosureVoxelScan();

        // 1. Scan Vertical Headroom
        // Pawn feet are in air block at footY; pawn torso/head occupies footY + 1.
        // If footY + 1 is already solid, entity is compressed into 1-block crawlway (HeadroomY = 0.0f).
        int headY = footY + 1;
        bool foundCeiling = false;

        if (world.GetVoxel(footX, headY, footZ).IsSolid)
        {
            scan.HeadroomY = 0.0f;
            scan.HasOverheadSolid = true;
            scan.HasSkyAccess = false;
            foundCeiling = true;
        }
        else
        {
            for (int dy = 1; dy <= maxSkyScan; dy++)
            {
                int checkY = headY + dy;
                Voxel v = world.GetVoxel(footX, checkY, footZ);
                if (v.IsSolid)
                {
                    scan.HeadroomY = dy - 1; // voxels of open air between head and ceiling
                    scan.HasOverheadSolid = true;
                    scan.HasSkyAccess = false;
                    foundCeiling = true;
                    break;
                }
            }
        }

        if (!foundCeiling)
        {
            scan.HeadroomY = 999.0f;
            scan.HasOverheadSolid = false;
            scan.HasSkyAccess = true;
        }

        // 2. Cardinal Horizontal Clearances (measured across body height footY and headY)
        scan.ClearanceEast = RaymarchHorizontal(world, footX, footY, headY, footZ, 1, 0, maxHorizontalScan);
        scan.ClearanceWest = RaymarchHorizontal(world, footX, footY, headY, footZ, -1, 0, maxHorizontalScan);
        scan.ClearanceNorth = RaymarchHorizontal(world, footX, footY, headY, footZ, 0, 1, maxHorizontalScan);
        scan.ClearanceSouth = RaymarchHorizontal(world, footX, footY, headY, footZ, 0, -1, maxHorizontalScan);

        scan.SpanX = (int)scan.ClearanceEast + (int)scan.ClearanceWest + 1;
        scan.SpanZ = (int)scan.ClearanceNorth + (int)scan.ClearanceSouth + 1;
        scan.HorizontalArea = scan.SpanX * scan.SpanZ;

        scan.IsCrampedQuarters = scan.SpanX < 3 || scan.SpanZ < 3 || scan.HorizontalArea < 9;
        scan.IsTightCrawlway = scan.HeadroomY <= 1.0f;

        float normalizedHeadroom = Math.Clamp(scan.HeadroomY / 8.0f, 0.0f, 1.0f);
        float normalizedArea = Math.Clamp(scan.HorizontalArea / 36.0f, 0.0f, 1.0f);
        float spatialFreedom = 0.6f * normalizedHeadroom + 0.4f * normalizedArea;
        scan.EnclosureScore01 = Math.Clamp(1.0f - spatialFreedom, 0.0f, 1.0f);

        return scan;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float RaymarchHorizontal(
        IVoxelVolume world,
        int footX,
        int footY,
        int headY,
        int footZ,
        int stepX,
        int stepZ,
        int maxDist)
    {
        for (int d = 1; d <= maxDist; d++)
        {
            int cx = footX + (stepX * d);
            int cz = footZ + (stepZ * d);
            if (world.GetVoxel(cx, footY, cz).IsSolid || world.GetVoxel(cx, headY, cz).IsSolid)
            {
                return d - 1;
            }
        }
        return maxDist;
    }
}
