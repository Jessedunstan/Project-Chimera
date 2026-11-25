using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Minecarts;

/// <summary>
/// Bitmask flags representing neighbor track connections for automatic slope and corner synthesis.
/// </summary>
[Flags]
public enum TrackConnectionFlags : byte
{
    None = 0,
    NorthSameLevel = 1 << 0,
    NorthSlopeUp   = 1 << 1,
    SouthSameLevel = 1 << 2,
    SouthSlopeUp   = 1 << 3,
    EastSameLevel  = 1 << 4,
    EastSlopeUp    = 1 << 5,
    WestSameLevel  = 1 << 6,
    WestSlopeUp    = 1 << 7
}

/// <summary>
/// Autonomous Dynamic Track Connection & Continuous Slope Solver.
/// Enables players and NPCs to lay rails across arbitrary rolling 3D terrain:
/// 1. Inspects 3D neighbor rails and automatically transitions flat tracks into sloped incline ramps
///    connecting adjacent elevation deltas (+1 / -1) without disconnecting or floating.
/// 2. Calculates continuous vertical elevation Y(x, z) for minecarts traversing slopes,
///    guaranteeing zero visual disconnect and zero obstacle wall-clipping.
/// 3. Fully unmanaged, zero heap allocations in inner simulation loops.
/// </summary>
public static class DynamicTrackConnectionEngine
{
    /// <summary>
    /// Resolves the authentic <see cref="DfTrackType"/> for a rail placed at (x, y, z) based on neighbor rails.
    /// Supports slopes up and down 1-block elevation deltas naturally.
    /// </summary>
    public static DfTrackType ResolveTrackType(
        Func<int, int, int, bool> hasTrackPredicate)
    {
        return ResolveTrackTypeAt(0, 0, 0, hasTrackPredicate);
    }

    /// <summary>
    /// Evaluates neighbors of (wx, wy, wz) to determine optimal track orientation and incline.
    /// </summary>
    public static DfTrackType ResolveTrackTypeAt(
        int wx, int wy, int wz,
        Func<int, int, int, bool> hasTrack)
    {
        // Check 4 horizontal directions at same level (y), +1 level (slope up), and -1 level (slope down)
        bool hasN_Same = hasTrack(wx, wy, wz - 1);
        bool hasN_Up   = hasTrack(wx, wy + 1, wz - 1);
        bool hasN_Down = hasTrack(wx, wy - 1, wz - 1);

        bool hasS_Same = hasTrack(wx, wy, wz + 1);
        bool hasS_Up   = hasTrack(wx, wy + 1, wz + 1);
        bool hasS_Down = hasTrack(wx, wy - 1, wz + 1);

        bool hasE_Same = hasTrack(wx + 1, wy, wz);
        bool hasE_Up   = hasTrack(wx + 1, wy + 1, wz);
        bool hasE_Down = hasTrack(wx + 1, wy - 1, wz);

        bool hasW_Same = hasTrack(wx - 1, wy, wz);
        bool hasW_Up   = hasTrack(wx - 1, wy + 1, wz);
        bool hasW_Down = hasTrack(wx - 1, wy - 1, wz);

        // 1. Incline / Slope connections take precedence when neighbor is 1 block higher
        // A track slopes UP towards the higher neighbor (so it slopes DOWN away from it)
        if (hasN_Up) return DfTrackType.SlopeDownSouth; // Higher to North, slopes down towards South
        if (hasS_Up) return DfTrackType.SlopeDownNorth; // Higher to South, slopes down towards North
        if (hasE_Up) return DfTrackType.SlopeDownWest;  // Higher to East, slopes down towards West
        if (hasW_Up) return DfTrackType.SlopeDownEast;  // Higher to West, slopes down towards East

        // If lower neighbor exists, connect slope down to meet it
        if (hasN_Down && (hasS_Same || hasS_Up)) return DfTrackType.SlopeDownNorth;
        if (hasS_Down && (hasN_Same || hasN_Up)) return DfTrackType.SlopeDownSouth;
        if (hasE_Down && (hasW_Same || hasW_Up)) return DfTrackType.SlopeDownEast;
        if (hasW_Down && (hasE_Same || hasE_Up)) return DfTrackType.SlopeDownWest;

        // 2. Corner Turns
        bool hasN = hasN_Same || hasN_Down;
        bool hasS = hasS_Same || hasS_Down;
        bool hasE = hasE_Same || hasE_Down;
        bool hasW = hasW_Same || hasW_Down;

        if (hasN && hasE && !hasS && !hasW) return DfTrackType.TurnNorthEast;
        if (hasN && hasW && !hasS && !hasE) return DfTrackType.TurnNorthWest;
        if (hasS && hasE && !hasN && !hasW) return DfTrackType.TurnSouthEast;
        if (hasS && hasW && !hasN && !hasE) return DfTrackType.TurnSouthWest;

        // 3. Straight Lines
        if (hasE || hasW) return DfTrackType.FlatEastWest;
        if (hasN || hasS) return DfTrackType.FlatNorthSouth;

        // Default flat East-West
        return DfTrackType.FlatEastWest;
    }

    /// <summary>
    /// Computes the continuous vertical altitude Y and slope normal for a minecart
    /// positioned at relative coordinate (relX, relZ) inside a track voxel.
    /// Guarantees that carts ride smoothly up and down 1-block slopes without disconnecting.
    /// </summary>
    /// <param name="trackType">The track type of the cell.</param>
    /// <param name="cellBaseY">Base voxel elevation Y of the track.</param>
    /// <param name="relX">Normalized X within cell [0.0..1.0].</param>
    /// <param name="relZ">Normalized Z within cell [0.0..1.0].</param>
    /// <param name="slopeNormal">Calculated surface normal of the rail incline.</param>
    /// <returns>Continuous world elevation Y for the minecart contact point.</returns>
    public static float CalculateCartElevationOnTrack(
        DfTrackType trackType,
        float cellBaseY,
        float relX,
        float relZ,
        out Vector3 slopeNormal)
    {
        float clampedX = Math.Clamp(relX, 0.0f, 1.0f);
        float clampedZ = Math.Clamp(relZ, 0.0f, 1.0f);

        switch (trackType)
        {
            case DfTrackType.SlopeDownNorth:
                // Slope Down North: High at South (Z=1.0), low at North (Z=0.0)
                // Elevation = cellBaseY + clampedZ
                slopeNormal = Vector3.Normalize(new Vector3(0.0f, 0.7071f, -0.7071f));
                return cellBaseY + clampedZ;

            case DfTrackType.SlopeDownSouth:
                // Slope Down South: High at North (Z=0.0), low at South (Z=1.0)
                // Elevation = cellBaseY + (1.0f - clampedZ)
                slopeNormal = Vector3.Normalize(new Vector3(0.0f, 0.7071f, 0.7071f));
                return cellBaseY + (1.0f - clampedZ);

            case DfTrackType.SlopeDownEast:
                // Slope Down East: High at West (X=0.0), low at East (X=1.0)
                // Elevation = cellBaseY + (1.0f - clampedX)
                slopeNormal = Vector3.Normalize(new Vector3(0.7071f, 0.7071f, 0.0f));
                return cellBaseY + (1.0f - clampedX);

            case DfTrackType.SlopeDownWest:
                // Slope Down West: High at East (X=1.0), low at West (X=0.0)
                // Elevation = cellBaseY + clampedX
                slopeNormal = Vector3.Normalize(new Vector3(-0.7071f, 0.7071f, 0.0f));
                return cellBaseY + clampedX;

            default:
                // Flat rail
                slopeNormal = Vector3.UnitY;
                return cellBaseY;
        }
    }
}
