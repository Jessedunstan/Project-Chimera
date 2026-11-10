using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.RainWorldEcology.Hazards;

/// <summary>
/// Execution phases of emergency subterranean U-bend diving bell burrow excavation.
/// </summary>
public enum UBendBurrowPhase : byte
{
    Unexcavated = 0,
    DiggingEntranceShaft = 1,      // Excavating downward (Y -> Y - 2)
    CarvingHorizontalCrawlway = 2, // Excavating horizontal siphon (Z or X offset)
    VaultingAirPocketDome = 3,     // Excavating upward dome (Y -> Y + 1) with solid roof
    OccupyingAirPocket = 4         // Inside dry unvented air pocket safe from rising flood
}

/// <summary>
/// Unmanaged 48-byte struct tracking the 3D geometry and seal integrity of an inverted U-bend burrow.
/// Zero-allocation Data-Oriented Design (DoD) compliance.
/// Implements authentic Pascal diving-bell fluid mechanics:
/// Water filling the lower crawlway seals trapped atmospheric air in the vaulted upper chamber.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct InvertedUBendBurrow
{
    public Vector3 EntrancePos;
    public Vector3 SiphonLowPos;
    public Vector3 AirPocketDomePos;
    public UBendBurrowPhase Phase;
    public byte ExcavationProgressTicks; // Progress toward next excavation step
    public bool IsAirPocketSealed;        // True if roof & walls are airtight solid voxels
    public bool IsWaterSealedAtSiphon;    // True if water covers low siphon, trapping the air pocket

    public static InvertedUBendBurrow None => new()
    {
        EntrancePos = Vector3.Zero,
        SiphonLowPos = Vector3.Zero,
        AirPocketDomePos = Vector3.Zero,
        Phase = UBendBurrowPhase.Unexcavated,
        ExcavationProgressTicks = 0,
        IsAirPocketSealed = false,
        IsWaterSealedAtSiphon = false
    };

    /// <summary>
    /// Initializes a proposed U-bend burrow layout anchored at surface footing <paramref name="surfacePos"/>.
    /// Direction moves away from canyon center into the solid bedrock bank.
    /// </summary>
    public static InvertedUBendBurrow CreatePlan(Vector3 surfacePos, Vector3 inwardDirection)
    {
        int sx = (int)MathF.Round(surfacePos.X);
        int sy = (int)MathF.Round(surfacePos.Y);
        int sz = (int)MathF.Round(surfacePos.Z);

        int dx = Math.Sign(inwardDirection.X);
        int dz = Math.Sign(inwardDirection.Z);
        if (dx == 0 && dz == 0) dz = 1;

        return new InvertedUBendBurrow
        {
            EntrancePos = new Vector3(sx, sy, sz),
            SiphonLowPos = new Vector3(sx + dx, sy - 2, sz + dz),
            AirPocketDomePos = new Vector3(sx + (dx * 2), sy - 1, sz + (dz * 2)),
            Phase = UBendBurrowPhase.DiggingEntranceShaft,
            ExcavationProgressTicks = 0,
            IsAirPocketSealed = false,
            IsWaterSealedAtSiphon = false
        };
    }

    /// <summary>
    /// Advances one discrete excavation tick.
    /// Returns true if excavation modified the voxel world (remesh required).
    /// </summary>
    public bool StepExcavation(VoxelWorld world)
    {
        if (Phase == UBendBurrowPhase.OccupyingAirPocket || Phase == UBendBurrowPhase.Unexcavated)
        {
            return false;
        }

        ExcavationProgressTicks++;
        // Fast excavation during emergency catastrophe (every 3 ticks excavates 1 block)
        if (ExcavationProgressTicks < 3)
        {
            return false;
        }
        ExcavationProgressTicks = 0;

        int sx = (int)MathF.Round(EntrancePos.X);
        int sy = (int)MathF.Round(EntrancePos.Y);
        int sz = (int)MathF.Round(EntrancePos.Z);

        int lx = (int)MathF.Round(SiphonLowPos.X);
        int ly = (int)MathF.Round(SiphonLowPos.Y);
        int lz = (int)MathF.Round(SiphonLowPos.Z);

        int px = (int)MathF.Round(AirPocketDomePos.X);
        int py = (int)MathF.Round(AirPocketDomePos.Y);
        int pz = (int)MathF.Round(AirPocketDomePos.Z);

        switch (Phase)
        {
            case UBendBurrowPhase.DiggingEntranceShaft:
                // Carve vertical entrance shaft down 2 blocks
                world.SetVoxel(sx, sy, sz, Voxel.Air);
                world.SetVoxel(sx, sy - 1, sz, Voxel.Air);
                world.SetVoxel(sx, sy - 2, sz, Voxel.Air);
                Phase = UBendBurrowPhase.CarvingHorizontalCrawlway;
                return true;

            case UBendBurrowPhase.CarvingHorizontalCrawlway:
                // Carve horizontal siphon connecting shaft to chamber
                world.SetVoxel(lx, ly, lz, Voxel.Air);
                Phase = UBendBurrowPhase.VaultingAirPocketDome;
                return true;

            case UBendBurrowPhase.VaultingAirPocketDome:
                // Carve upward vaulted chamber (py = sy - 1)
                // Ensuring solid roof at py + 1 (which is sy, under unbroken bedrock)
                world.SetVoxel(px, py, pz, Voxel.Air);
                world.SetVoxel(px, py - 1, pz, Voxel.Air); // Chamber floor

                // Verify solid airtight roof above dome
                var roof = world.GetVoxel(px, py + 1, pz);
                IsAirPocketSealed = roof.IsSolid;
                Phase = UBendBurrowPhase.OccupyingAirPocket;
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Evaluates whether the air pocket remains dry and safe under hydrostatic flood pressure.
    /// In an inverted U-bend, external water submerging the entrance seals the low crawlway,
    /// trapping an unvented bubble of air in the higher vaulted dome.
    /// </summary>
    public bool EvaluateAirPocketSafety(VoxelWorld world, float externalFloodWaterY)
    {
        if (Phase != UBendBurrowPhase.OccupyingAirPocket)
        {
            return false;
        }

        int lx = (int)MathF.Round(SiphonLowPos.X);
        int ly = (int)MathF.Round(SiphonLowPos.Y);
        int lz = (int)MathF.Round(SiphonLowPos.Z);

        int px = (int)MathF.Round(AirPocketDomePos.X);
        int py = (int)MathF.Round(AirPocketDomePos.Y);
        int pz = (int)MathF.Round(AirPocketDomePos.Z);

        // Check if siphon low has fluid (water has sealed the entry crawlway)
        var siphonVoxel = world.GetVoxel(lx, ly, lz);
        IsWaterSealedAtSiphon = siphonVoxel.IsFluid || externalFloodWaterY >= ly;

        // Check roof solid seal
        var roof = world.GetVoxel(px, py + 1, pz);
        IsAirPocketSealed = roof.IsSolid;

        // The pocket is SAFE if the roof is sealed, regardless of how high external water rises!
        return IsAirPocketSealed;
    }
}
