using System;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// Bi-directional zero-allocation coupler between <see cref="VoxelWorld"/> and <see cref="DfSubterraneanHydrologyEngine"/>.
/// Synchronizes Sunken Sea (Cavern 2) water basins, subterranean magma pools, interactive voxel mining breaches,
/// right-click fort construction (breach sealing), hydrothermal obsidian formation, and pressurized 0-7 flood propagation.
/// </summary>
public static class SubterraneanHydrologyCoupler
{
    /// <summary>
    /// Populates a <see cref="DfSubterraneanHydrologyEngine"/> volume from the corresponding region of <see cref="VoxelWorld"/>
    /// anchored at world coordinate (<paramref name="offsetX"/>, <paramref name="offsetY"/>, <paramref name="offsetZ"/>).
    /// Zero heap allocations.
    /// </summary>
    public static void PopulateFromVoxelWorld(
        DfSubterraneanHydrologyEngine hydrology,
        VoxelWorld world,
        int offsetX,
        int offsetY,
        int offsetZ)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        ArgumentNullException.ThrowIfNull(world);

        int sizeX = hydrology.SizeX;
        int sizeY = hydrology.SizeY;
        int sizeZ = hydrology.SizeZ;

        for (int y = 0; y < sizeY; y++)
        {
            int wy = offsetY + y;
            for (int z = 0; z < sizeZ; z++)
            {
                int wz = offsetZ + z;
                for (int x = 0; x < sizeX; x++)
                {
                    int wx = offsetX + x;
                    Voxel voxel = world.GetVoxel(wx, wy, wz);
                    ref DfHydrologyCell cell = ref hydrology.GetCell(x, y, z);

                    if (voxel.IsFluid)
                    {
                        cell.IsSolid = false;
                        byte depth = (byte)Math.Clamp((int)voxel.CustomData.StrainQuantum, 1, 7);
                        if (voxel.Material == MaterialId.LiquidMagma)
                        {
                            cell.MagmaDepth = depth;
                            cell.WaterDepth = 0;
                        }
                        else
                        {
                            cell.WaterDepth = depth;
                            cell.MagmaDepth = 0;
                            cell.IsDamp = true;
                        }
                    }
                    else if (voxel.IsSolid)
                    {
                        cell.IsSolid = true;
                        cell.WaterDepth = 0;
                        cell.MagmaDepth = 0;
                        cell.PressureHead = 0;
                    }
                    else
                    {
                        cell.IsSolid = false;
                        cell.WaterDepth = 0;
                        cell.MagmaDepth = 0;
                        cell.PressureHead = 0;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Notifies the hydrology engine that a solid voxel at world coordinate (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>)
    /// was excavated, opening the cell for adjacent pressurized fluid inflow (e.g. breaching a Sunken Sea basin wall).
    /// Returns true if at least one face-adjacent cell in the hydrology volume contains pressurized or standing fluid.
    /// </summary>
    public static bool NotifyVoxelMined(
        DfSubterraneanHydrologyEngine hydrology,
        int worldX,
        int worldY,
        int worldZ,
        int offsetX,
        int offsetY,
        int offsetZ)
    {
        ArgumentNullException.ThrowIfNull(hydrology);

        int hx = worldX - offsetX;
        int hy = worldY - offsetY;
        int hz = worldZ - offsetZ;

        if (!hydrology.InBounds(hx, hy, hz))
        {
            return false;
        }

        hydrology.SetSolid(hx, hy, hz, isSolid: false);

        return HasFluidAt(hydrology, hx + 1, hy, hz) ||
               HasFluidAt(hydrology, hx - 1, hy, hz) ||
               HasFluidAt(hydrology, hx, hy + 1, hz) ||
               HasFluidAt(hydrology, hx, hy - 1, hz) ||
               HasFluidAt(hydrology, hx, hy, hz + 1) ||
               HasFluidAt(hydrology, hx, hy, hz - 1);
    }

    /// <summary>
    /// Notifies the hydrology engine that a solid block was constructed at world coordinate
    /// (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>), sealing any fluid in that cell
    /// and blocking further flow across the breach. Returns true if the placed block displaced or sealed active fluid.
    /// </summary>
    public static bool NotifySolidVoxelPlaced(
        DfSubterraneanHydrologyEngine hydrology,
        int worldX,
        int worldY,
        int worldZ,
        int offsetX,
        int offsetY,
        int offsetZ)
    {
        ArgumentNullException.ThrowIfNull(hydrology);

        int hx = worldX - offsetX;
        int hy = worldY - offsetY;
        int hz = worldZ - offsetZ;

        if (!hydrology.InBounds(hx, hy, hz))
        {
            return false;
        }

        bool displacedFluid = hydrology.GetCell(hx, hy, hz).HasFluid;
        bool sealedNeighbor = HasFluidAt(hydrology, hx + 1, hy, hz) ||
                              HasFluidAt(hydrology, hx - 1, hy, hz) ||
                              HasFluidAt(hydrology, hx, hy + 1, hz) ||
                              HasFluidAt(hydrology, hx, hy - 1, hz) ||
                              HasFluidAt(hydrology, hx, hy, hz + 1) ||
                              HasFluidAt(hydrology, hx, hy, hz - 1);

        hydrology.SetSolid(hx, hy, hz, isSolid: true);
        return displacedFluid || sealedNeighbor;
    }

    /// <summary>
    /// Synchronizes fluid changes (newly flooded cells, drained cells, hydrothermal obsidian, ice dams, and mud silt)
    /// from <see cref="DfSubterraneanHydrologyEngine"/> back into <see cref="VoxelWorld"/>.
    /// Only mutates voxels whose fluid/solid state actually changed, preventing redundant chunk dirtying.
    /// Zero heap allocations. Returns the number of voxels updated in <paramref name="world"/>.
    /// </summary>
    public static int SynchronizeToVoxelWorld(
        DfSubterraneanHydrologyEngine hydrology,
        VoxelWorld world,
        int offsetX,
        int offsetY,
        int offsetZ)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        ArgumentNullException.ThrowIfNull(world);

        int sizeX = hydrology.SizeX;
        int sizeY = hydrology.SizeY;
        int sizeZ = hydrology.SizeZ;
        int changed = 0;

        ChunkCoord cachedCoord = new(int.MinValue, int.MinValue, int.MinValue);
        VoxelChunk? cachedChunk = null;

        for (int y = 0; y < sizeY; y++)
        {
            int wy = offsetY + y;
            for (int z = 0; z < sizeZ; z++)
            {
                int wz = offsetZ + z;
                for (int x = 0; x < sizeX; x++)
                {
                    int wx = offsetX + x;
                    ref readonly DfHydrologyCell cell = ref hydrology.GetCell(x, y, z);

                    ChunkCoord coord = VoxelWorld.WorldToChunk(wx, wy, wz, out int lx, out int ly, out int lz);
                    if (coord != cachedCoord)
                    {
                        cachedCoord = coord;
                        world.TryGetChunk(coord, out cachedChunk);
                    }
                    Voxel current = cachedChunk != null ? cachedChunk.GetVoxel(lx, ly, lz) : Voxel.Air;

                    if (cell.IsSolid)
                    {
                        // Hydrothermal reaction (water + magma -> obsidian) or Nether-Cap freezing solidified a former fluid/air cell.
                        if (!current.IsSolid)
                        {
                            MaterialId solidMat = cell.SteamPressure > 0 ? MaterialId.RockObsidian : MaterialId.SolidIce;
                            ushort tempK = cell.SteamPressure > 0 ? CavernRegionCarver.DeepCrustTemperatureK(wy) : (ushort)273;
                            if (world.SetVoxel(wx, wy, wz, Voxel.CreateSolid(solidMat, tempK)))
                            {
                                changed++;
                            }
                        }
                    }
                    else if (cell.MagmaDepth > 0)
                    {
                        if (!current.IsFluid || current.Material != MaterialId.LiquidMagma || current.CustomData.StrainQuantum != cell.MagmaDepth)
                        {
                            if (world.SetVoxel(wx, wy, wz, Voxel.CreateFluid(MaterialId.LiquidMagma, temperatureK: 1450, bioluminescence: 200, fluidDepth: cell.MagmaDepth)))
                            {
                                changed++;
                            }
                        }
                    }
                    else if (cell.WaterDepth > 0)
                    {
                        if (!current.IsFluid || current.Material != MaterialId.LiquidWater || current.CustomData.StrainQuantum != cell.WaterDepth)
                        {
                            if (world.SetVoxel(wx, wy, wz, Voxel.CreateFluid(MaterialId.LiquidWater, CavernRegionCarver.DeepCrustTemperatureK(wy), bioluminescence: 0, fluidDepth: cell.WaterDepth)))
                            {
                                changed++;
                            }
                        }
                    }
                    else
                    {
                        // Cell has 0 fluid and is not solid -> if it was previously fluid in VoxelWorld, drain it to Air.
                        if (current.IsFluid)
                        {
                            if (world.SetVoxel(wx, wy, wz, Voxel.Air))
                            {
                                changed++;
                            }
                        }

                        // If mud silt was deposited on the solid floor directly below (y - 1), update its silt patina.
                        if (cell.MudSiltLevel > 0 && y > 0)
                        {
                            Voxel floor = world.GetVoxel(wx, wy - 1, wz);
                            if (floor.IsSolid && floor.CustomData.MudSiltLevel < cell.MudSiltLevel)
                            {
                                world.SetVoxel(wx, wy - 1, wz, floor.WithMudSiltLevel(cell.MudSiltLevel));
                                changed++;
                            }
                        }
                    }
                }
            }
        }

        return changed;
    }

    private static bool HasFluidAt(DfSubterraneanHydrologyEngine hydrology, int x, int y, int z)
    {
        return hydrology.InBounds(x, y, z) && hydrology.GetCell(x, y, z).HasFluid;
    }
}
