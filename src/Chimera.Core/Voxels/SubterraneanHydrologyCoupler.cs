using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Simulation;

namespace Chimera.Core.Voxels;

/// <summary>
/// Unmanaged 32-byte Recipe 1 Universal Hydrostatic &amp; Darcy Velocity Tensor.
/// Replaces boolean air-pocket exclusion boxes with continuous hydrostatic equilibrium
/// (P = rho * g * h) and Darcy porous flux (q = -(k/mu) * (gradP - rho * g)).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DarcyFluxTensor
{
    public readonly Vector3 FluxVelocityMps;     // 12 bytes
    public readonly float HydrostaticPressurePa; // 4 bytes
    public readonly float AirBackPressurePa;     // 4 bytes
    public readonly float NetDrivingHeadPa;      // 4 bytes
    public readonly float PermeabilityM2;        // 4 bytes
    public readonly float DynamicViscosityPaS;   // 4 bytes

    public DarcyFluxTensor(
        Vector3 fluxVelocityMps,
        float hydrostaticPressurePa,
        float airBackPressurePa,
        float netDrivingHeadPa,
        float permeabilityM2,
        float dynamicViscosityPaS)
    {
        FluxVelocityMps = fluxVelocityMps;
        HydrostaticPressurePa = hydrostaticPressurePa;
        AirBackPressurePa = airBackPressurePa;
        NetDrivingHeadPa = netDrivingHeadPa;
        PermeabilityM2 = permeabilityM2;
        DynamicViscosityPaS = dynamicViscosityPaS;
    }

    public bool IsBackPressureBalanced => NetDrivingHeadPa <= 1e-3f && HydrostaticPressurePa > 0f;
}

/// <summary>
/// Unmanaged 16-byte Recipe 1 Darcy velocity &amp; hydrostatic back-pressure equilibrium sample.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 16)]
public readonly struct DarcyFluxSample
{
    public readonly Vector3 VelocityMps;             // q = -(k / mu) * (grad P - rho * g)
    public readonly float BackPressureEquilibrium01; // 1.0 = unvented air pocket fully equilibrated (zero ingress)

    public DarcyFluxSample(Vector3 velocityMps, float backPressureEquilibrium01)
    {
        VelocityMps = velocityMps;
        BackPressureEquilibrium01 = backPressureEquilibrium01;
    }
}

/// <summary>
/// Bi-directional zero-allocation coupler between <see cref="VoxelWorld"/> and <see cref="DfSubterraneanHydrologyEngine"/>.
/// Synchronizes Sunken Sea (Cavern 2) water basins, subterranean magma pools, interactive voxel mining breaches,
/// right-click fort construction (breach sealing), hydrothermal obsidian formation, and pressurized 0-7 flood propagation.
/// </summary>
public static class SubterraneanHydrologyCoupler
{
    /// <summary>
    /// Recipe 1 Universal Hydrostatic &amp; Darcy Velocity Field:
    /// q = -(k / mu) * (grad P - rho * g) with natural hydrostatic back-pressure equilibrium in unvented
    /// solid-roofed air pockets (zero hardcoded exclusion boxes, 0-byte steady-state GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static DarcyFluxSample EvaluateDarcyFlux(
        DfSubterraneanHydrologyEngine hydrology,
        int hx,
        int hy,
        int hz,
        float permeabilityK = 1.0e-5f,
        float dynamicViscosityPaS = 1.0e-3f)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        if (!hydrology.InBounds(hx, hy, hz))
        {
            return default;
        }

        ref readonly var center = ref hydrology.GetCell(hx, hy, hz);
        if (center.IsSolid)
        {
            return default;
        }

        const float WaterDensity = 1000.0f;
        const float Gravity = 9.81f;
        float rhoG = WaterDensity * Gravity;

        // Evaluate continuous hydrostatic pressure P = rho * g * (pressureHead + depth/7) at 6 neighbors
        float pPosX = SampleHydrostaticPressurePa(hydrology, hx + 1, hy, hz, rhoG);
        float pNegX = SampleHydrostaticPressurePa(hydrology, hx - 1, hy, hz, rhoG);
        float pPosY = SampleHydrostaticPressurePa(hydrology, hx, hy + 1, hz, rhoG);
        float pNegY = SampleHydrostaticPressurePa(hydrology, hx, hy - 1, hz, rhoG);
        float pPosZ = SampleHydrostaticPressurePa(hydrology, hx, hy, hz + 1, rhoG);
        float pNegZ = SampleHydrostaticPressurePa(hydrology, hx, hy, hz - 1, rhoG);

        // Unvented solid-roofed air pocket detection purely via local fluid/roof hydrostatic equilibrium
        bool solidRoofAbove = !hydrology.InBounds(hx, hy + 1, hz) || hydrology.GetCell(hx, hy + 1, hz).IsSolid;
        float backPressureEq = 0.0f;
        if (solidRoofAbove && !center.HasFluid)
        {
            // Trapped air compresses to P_air = P_hydrostatic, smoothly driving net ingress flux -> 0
            bool ventedSide =
                (hydrology.InBounds(hx + 1, hy + 1, hz) && !hydrology.GetCell(hx + 1, hy + 1, hz).IsSolid && !hydrology.GetCell(hx + 1, hy + 1, hz).HasFluid) ||
                (hydrology.InBounds(hx - 1, hy + 1, hz) && !hydrology.GetCell(hx - 1, hy + 1, hz).IsSolid && !hydrology.GetCell(hx - 1, hy + 1, hz).HasFluid) ||
                (hydrology.InBounds(hx, hy + 1, hz + 1) && !hydrology.GetCell(hx, hy + 1, hz + 1).IsSolid && !hydrology.GetCell(hx, hy + 1, hz + 1).HasFluid) ||
                (hydrology.InBounds(hx, hy + 1, hz - 1) && !hydrology.GetCell(hx, hy + 1, hz - 1).IsSolid && !hydrology.GetCell(hx, hy + 1, hz - 1).HasFluid);
            backPressureEq = ventedSide ? 0.0f : 1.0f;
        }

        float gradX = (pPosX - pNegX) * 0.5f;
        float gradY = (pPosY - pNegY) * 0.5f;
        float gradZ = (pPosZ - pNegZ) * 0.5f;

        // Darcy's Law: q = -(k / mu) * (grad P - rho * g), attenuated continuously by (1 - backPressureEq)
        float mobility = (permeabilityK / MathF.Max(1e-6f, dynamicViscosityPaS)) * (1.0f - backPressureEq);
        Vector3 flux = new(
            -mobility * gradX,
            -mobility * (gradY + (center.HasFluid ? rhoG : 0.0f)),
            -mobility * gradZ);

        return new DarcyFluxSample(flux, backPressureEq);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SampleHydrostaticPressurePa(DfSubterraneanHydrologyEngine hydrology, int x, int y, int z, float rhoG)
    {
        if (!hydrology.InBounds(x, y, z)) return 0.0f;
        ref readonly var c = ref hydrology.GetCell(x, y, z);
        if (c.IsSolid) return 0.0f;
        float depthFrac = MathF.Max(c.WaterDepth, c.MagmaDepth) * (1.0f / 7.0f);
        return rhoG * (c.PressureHead + depthFrac);
    }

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

    /// <summary>
    /// Evaluates immediate pressurized fluid inflow and hydrostatic head breach anywhere in <see cref="VoxelWorld"/>
    /// when a solid block at (<paramref name="minedX"/>, <paramref name="minedY"/>, <paramref name="minedZ"/>) is excavated.
    /// Operates across infinite streamed chunks (even outside the fixed cavern hydrology box) with zero heap allocations.
    /// </summary>
    public static bool PropagateLocalVoxelBreach(
        VoxelWorld world,
        int minedX,
        int minedY,
        int minedZ,
        out float maxHeadPressureKPa)
    {
        ArgumentNullException.ThrowIfNull(world);
        maxHeadPressureKPa = 0f;

        ReadOnlySpan<int> dx = [0, 1, -1, 0, 0];
        ReadOnlySpan<int> dy = [1, 0, 0, 0, 0];
        ReadOnlySpan<int> dz = [0, 0, 0, 1, -1];

        MaterialId inflowMat = MaterialId.None;
        byte maxNeighborDepth = 0;
        int maxHeadMeters = 0;

        for (int i = 0; i < 5; i++)
        {
            int nx = minedX + dx[i];
            int ny = minedY + dy[i];
            int nz = minedZ + dz[i];

            Voxel nVoxel = world.GetVoxel(nx, ny, nz);
            if (!nVoxel.IsFluid)
            {
                continue;
            }

            inflowMat = nVoxel.Material;
            byte depth = (byte)Math.Clamp((int)nVoxel.CustomData.StrainQuantum, 1, 7);
            if (depth > maxNeighborDepth)
            {
                maxNeighborDepth = depth;
            }

            int head = 1;
            for (int h = 1; h <= 32; h++)
            {
                if (world.GetVoxel(nx, ny + h, nz).IsFluid)
                {
                    head++;
                }
                else
                {
                    break;
                }
            }

            if (head > maxHeadMeters)
            {
                maxHeadMeters = head;
            }
        }

        if (inflowMat == MaterialId.None)
        {
            return false;
        }

        float regDensity = MaterialRegistry.GetProperties(inflowMat).SolidDensity;
        float rho = regDensity > 0.0f ? regDensity : 1000.0f;
        maxHeadPressureKPa = VoxelWorld.CalculateHydrostaticHeadPressureKPa(maxHeadMeters, rho);

        byte inflowDepth = (maxHeadMeters >= 2 || world.GetVoxel(minedX, minedY + 1, minedZ).IsFluid)
            ? (byte)7
            : (byte)Math.Max(1, maxNeighborDepth - 1);

        ushort tempK = inflowMat == MaterialId.LiquidMagma ? (ushort)1450 : Voxel.StandardRoomTemperatureK;
        byte bio = inflowMat == MaterialId.LiquidMagma ? (byte)200 : (byte)0;

        world.SetVoxel(minedX, minedY, minedZ, Voxel.CreateFluid(inflowMat, tempK, bio, inflowDepth));

        // Gravitational waterfall chute cascade into open air below the breach
        for (int fall = 1; fall <= 16; fall++)
        {
            int fy = minedY - fall;
            Voxel below = world.GetVoxel(minedX, fy, minedZ);
            if (below.IsAir)
            {
                world.SetVoxel(minedX, fy, minedZ, Voxel.CreateFluid(inflowMat, tempK, bio, Math.Max((byte)3, inflowDepth)));
            }
            else
            {
                break;
            }
        }

        // Evaluate lateral hydrostatic blowout on adjacent weak retaining walls under high head pressure
        if (maxHeadPressureKPa > 0f)
        {
            for (int i = 1; i < 5; i++)
            {
                int wx = minedX + dx[i];
                int wz = minedZ + dz[i];
                if (world.EvaluateHydrostaticBreach(wx, minedY, wz, maxHeadPressureKPa, out _, out _))
                {
                    world.SetVoxel(wx, minedY, wz, Voxel.CreateFluid(inflowMat, tempK, bio, Math.Max((byte)4, inflowDepth)));
                }
            }
        }

        return true;
    }

    private static bool HasFluidAt(DfSubterraneanHydrologyEngine hydrology, int x, int y, int z)
    {
        return hydrology.InBounds(x, y, z) && hydrology.GetCell(x, y, z).HasFluid;
    }

    /// <summary>
    /// Returns true if any 6-connected neighbor of (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>)
    /// contains <see cref="MaterialId.LiquidWater"/> in <paramref name="world"/>. Zero heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool HasAdjacentWaterVoxel(VoxelWorld world, int worldX, int worldY, int worldZ)
    {
        ArgumentNullException.ThrowIfNull(world);
        return IsWater(world.GetVoxel(worldX + 1, worldY, worldZ)) ||
               IsWater(world.GetVoxel(worldX - 1, worldY, worldZ)) ||
               IsWater(world.GetVoxel(worldX, worldY + 1, worldZ)) ||
               IsWater(world.GetVoxel(worldX, worldY - 1, worldZ)) ||
               IsWater(world.GetVoxel(worldX, worldY, worldZ + 1)) ||
               IsWater(world.GetVoxel(worldX, worldY, worldZ - 1));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsWater(in Voxel voxel) => voxel.IsFluid && voxel.Material == MaterialId.LiquidWater;

    /// <summary>
    /// Populates a <see cref="DfPressurizedHydrologyEngine"/> volume from <see cref="VoxelWorld"/> anchored at
    /// (<paramref name="offsetX"/>, <paramref name="offsetY"/>, <paramref name="offsetZ"/>).
    /// Preserves authoritative <see cref="MaterialId"/> shear yields for hydrostatic dam blowout evaluation.
    /// Zero heap allocations.
    /// </summary>
    public static void PopulateFromVoxelWorld(
        DfPressurizedHydrologyEngine hydrology,
        VoxelWorld world,
        int offsetX,
        int offsetY,
        int offsetZ)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        ArgumentNullException.ThrowIfNull(world);

        hydrology.ResetGrid();

        int sizeX = hydrology.SizeX;
        int sizeY = hydrology.SizeY;
        int sizeZ = hydrology.SizeZ;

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
                    ChunkCoord coord = VoxelWorld.WorldToChunk(wx, wy, wz, out int lx, out int ly, out int lz);
                    if (coord != cachedCoord)
                    {
                        cachedCoord = coord;
                        world.TryGetChunk(coord, out cachedChunk);
                    }

                    Voxel voxel = cachedChunk != null ? cachedChunk.GetVoxel(lx, ly, lz) : Voxel.Air;
                    if (voxel.IsFluid)
                    {
                        if (voxel.Material == MaterialId.LiquidMagma)
                        {
                            // Keep magma pockets sealed from pressurized water intrusion (handled by DfSubterraneanHydrologyEngine).
                            hydrology.SetSolid(x, y, z, MaterialId.RockBasalt);
                        }
                        else
                        {
                            byte depth = (byte)Math.Clamp((int)voxel.CustomData.StrainQuantum, 1, 7);
                            hydrology.AddWater(x, y, z, depth);
                        }
                    }
                    else if (voxel.IsSolid)
                    {
                        hydrology.SetSolid(x, y, z, voxel.Material);
                        hydrology.GetCell(x, y, z).MudSilt = voxel.CustomData.MudSiltLevel;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Notifies <see cref="DfPressurizedHydrologyEngine"/> that a solid voxel at world coordinate
    /// (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>) was excavated.
    /// Returns true if at least one face-adjacent cell contains pressurized water and outputs its peak head pressure (kPa).
    /// Zero heap allocations.
    /// </summary>
    public static bool NotifyVoxelMined(
        DfPressurizedHydrologyEngine hydrology,
        int worldX,
        int worldY,
        int worldZ,
        int offsetX,
        int offsetY,
        int offsetZ,
        out float maxAdjacentPressureKPa)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        maxAdjacentPressureKPa = 0f;

        int hx = worldX - offsetX;
        int hy = worldY - offsetY;
        int hz = worldZ - offsetZ;

        if (!hydrology.InBounds(hx, hy, hz))
        {
            return false;
        }

        hydrology.SetAir(hx, hy, hz);

        bool hasAdjacentWater = false;
        AccumulateNeighborWaterPressure(hydrology, hx + 1, hy, hz, ref hasAdjacentWater, ref maxAdjacentPressureKPa);
        AccumulateNeighborWaterPressure(hydrology, hx - 1, hy, hz, ref hasAdjacentWater, ref maxAdjacentPressureKPa);
        AccumulateNeighborWaterPressure(hydrology, hx, hy + 1, hz, ref hasAdjacentWater, ref maxAdjacentPressureKPa);
        AccumulateNeighborWaterPressure(hydrology, hx, hy - 1, hz, ref hasAdjacentWater, ref maxAdjacentPressureKPa);
        AccumulateNeighborWaterPressure(hydrology, hx, hy, hz + 1, ref hasAdjacentWater, ref maxAdjacentPressureKPa);
        AccumulateNeighborWaterPressure(hydrology, hx, hy, hz - 1, ref hasAdjacentWater, ref maxAdjacentPressureKPa);
        return hasAdjacentWater;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AccumulateNeighborWaterPressure(
        DfPressurizedHydrologyEngine hydrology,
        int x,
        int y,
        int z,
        ref bool hasWater,
        ref float maxPressureKPa)
    {
        if (!hydrology.InBounds(x, y, z)) return;
        ref readonly var cell = ref hydrology.GetCell(x, y, z);
        if (!cell.IsSolid && cell.WaterDepth > 0)
        {
            hasWater = true;
            float p = cell.PressureHeadKPa > 0f
                ? cell.PressureHeadKPa
                : VoxelWorld.CalculateHydrostaticHeadPressureKPa(cell.WaterDepth / 7.0f);
            if (p > maxPressureKPa) maxPressureKPa = p;
        }
    }

    /// <summary>
    /// Notifies <see cref="DfPressurizedHydrologyEngine"/> that a solid block was constructed at world coordinate
    /// (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>), sealing breaches.
    /// Zero heap allocations.
    /// </summary>
    public static bool NotifySolidVoxelPlaced(
        DfPressurizedHydrologyEngine hydrology,
        int worldX,
        int worldY,
        int worldZ,
        int offsetX,
        int offsetY,
        int offsetZ,
        MaterialId material)
    {
        ArgumentNullException.ThrowIfNull(hydrology);

        int hx = worldX - offsetX;
        int hy = worldY - offsetY;
        int hz = worldZ - offsetZ;

        if (!hydrology.InBounds(hx, hy, hz))
        {
            return false;
        }

        bool displacedWater = hydrology.GetCell(hx, hy, hz).HasFluid;
        hydrology.SetSolid(hx, hy, hz, material);
        return displacedWater;
    }

    /// <summary>
    /// Synchronizes pressurized water flow, hydrostatic shear wall blowouts, and silt scour/deposition
    /// from <see cref="DfPressurizedHydrologyEngine"/> back into <see cref="VoxelWorld"/>.
    /// Zero heap allocations. Returns the number of mutated voxels in <paramref name="world"/>.
    /// </summary>
    public static int SynchronizeToVoxelWorld(
        DfPressurizedHydrologyEngine hydrology,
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
                    ref readonly DfPressurizedFluidCell cell = ref hydrology.GetCell(x, y, z);

                    ChunkCoord coord = VoxelWorld.WorldToChunk(wx, wy, wz, out int lx, out int ly, out int lz);
                    if (coord != cachedCoord)
                    {
                        cachedCoord = coord;
                        world.TryGetChunk(coord, out cachedChunk);
                    }
                    if (cachedChunk == null)
                    {
                        continue;
                    }

                    Voxel current = cachedChunk.GetVoxel(lx, ly, lz);
                    if (current.IsFluid && current.Material == MaterialId.LiquidMagma)
                    {
                        continue;
                    }

                    if (!cell.IsSolid)
                    {
                        if (cell.WaterDepth > 0)
                        {
                            byte targetFluidVol = (cell.IsCapillaryFilm && cell.WaterDepth == 1)
                                ? (byte)16
                                : (byte)Math.Clamp(cell.WaterDepth * 36, 1, 255);
                            if (!current.IsFluid ||
                                current.Material != MaterialId.LiquidWater ||
                                current.CustomData.StrainQuantum != cell.WaterDepth ||
                                current.FluidVolume != targetFluidVol)
                            {
                                Voxel fluidVoxel = Voxel.CreateFluid(MaterialId.LiquidWater, Voxel.StandardRoomTemperatureK, bioluminescence: 0, fluidDepth: cell.WaterDepth)
                                    .WithFluidVolume(targetFluidVol);
                                if (world.SetVoxel(wx, wy, wz, fluidVoxel))
                                {
                                    changed++;
                                }
                            }
                        }
                        else if ((current.IsFluid && current.Material == MaterialId.LiquidWater) || (cell.IsBreached && current.IsSolid))
                        {
                            if (world.SetVoxel(wx, wy, wz, Voxel.Air))
                            {
                                changed++;
                            }
                        }
                    }
                    else if (current.IsSolid)
                    {
                        Voxel updated = current;
                        if (cell.MudSilt <= 3 && updated.CustomData.MudSiltLevel != cell.MudSilt)
                        {
                            updated = updated.WithMudSiltLevel(cell.MudSilt);
                        }
                        if (cell.IsWetSoil && updated.Sliders.MoistureByte < 255)
                        {
                            updated = updated.WithMoisture(1.0f);
                        }
                        if (!updated.Equals(current) && world.SetVoxel(wx, wy, wz, updated))
                        {
                            changed++;
                        }
                    }
                }
            }
        }

        return changed;
    }

    /// <summary>
    /// Recipe 1: Evaluates continuous hydrostatic pressure (P = rho * g * h) and Darcy flux velocity
    /// q = -(k / mu) * (gradP - rho * g) with smooth air-pocket back-pressure equilibrium.
    /// Zero boolean exclusion boxes, zero steady-state GC allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static DarcyFluxTensor EvaluateDarcyFluxTensor(
        in Vector3 pressureGradientPaPerM,
        float fluidDensityKgM3 = 1000.0f,
        float permeabilityM2 = 1e-9f,
        float dynamicViscosityPaS = 0.001f,
        float fluidColumnHeadMeters = 4.0f,
        float airPocketBackPressurePa = 0.0f)
    {
        const float gravity = 9.81f;
        float safeRho = MathF.Max(1.0f, fluidDensityKgM3);
        float safeK = MathF.Max(0.0f, permeabilityM2);
        float safeMu = MathF.Max(1e-6f, dynamicViscosityPaS);
        float safeHead = MathF.Max(0.0f, fluidColumnHeadMeters);
        float safeAirBackP = MathF.Max(0.0f, airPocketBackPressurePa);

        float hydroP = safeRho * gravity * safeHead;
        float netDrivingP = MathF.Max(0.0f, hydroP - safeAirBackP);

        // Smooth equilibrium attenuation factor [0..1] when trapped air matches hydrostatic head
        float equilibriumScale = hydroP > 1e-3f ? Math.Clamp(netDrivingP / hydroP, 0.0f, 1.0f) : 1.0f;

        // Gravity body-force vector rho * g (pointing -Y)
        var rhoG = new Vector3(0.0f, -safeRho * gravity, 0.0f);
        float mobility = safeK / safeMu;
        Vector3 rawFlux = -mobility * (pressureGradientPaPerM - rhoG);
        Vector3 effectiveFlux = rawFlux * equilibriumScale;

        return new DarcyFluxTensor(
            effectiveFlux,
            hydroP,
            safeAirBackP,
            netDrivingP,
            safeK,
            safeMu);
    }

    /// <summary>
    /// Evaluates natural air-pocket back-pressure equilibrium at (x, y, z) inside <see cref="VoxelWorld"/>
    /// by checking whether an unvented solid roof seals the overhead column (Law XI Siphon Invariant).
    /// Returns full hydrostatic back-pressure when sealed overhead, or 0 Pa when vented to open air.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateVoxelAirBackPressureEquilibriumPa(
        VoxelWorld world,
        int x,
        int y,
        int z,
        float hydrostaticPressurePa,
        int maxCeilingScan = 8)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (hydrostaticPressurePa <= 0.0f) return 0.0f;

        // Scan upward for an impermeable solid roof cap; if an open vent shaft exists, air escapes (0 Pa)
        int scanLimit = Math.Clamp(maxCeilingScan, 1, 32);
        for (int dy = 1; dy <= scanLimit; dy++)
        {
            Voxel above = world.GetVoxel(x, y + dy, z);
            if (above.IsSolid)
            {
                // Verify lateral seal at roof level so trapped air cannot vent sideways
                bool sealedSides =
                    world.GetVoxel(x + 1, y + dy - 1, z).IsSolid &&
                    world.GetVoxel(x - 1, y + dy - 1, z).IsSolid &&
                    world.GetVoxel(x, y + dy - 1, z + 1).IsSolid &&
                    world.GetVoxel(x, y + dy - 1, z - 1).IsSolid;
                return sealedSides ? hydrostaticPressurePa : hydrostaticPressurePa * 0.25f;
            }
        }

        return 0.0f;
    }

    /// <summary>
    /// Synchronizes a <see cref="DarcyFluxTensor"/> into <see cref="UnifiedPotentialField"/> at
    /// (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>), updating cached
    /// porous permeability (<see cref="UnifiedCellState.PermeabilityM2"/>), piezometric head, and
    /// CFL-clamped conservative Darcy mass advection across 6-connected neighbors (0B steady-state GC).
    /// </summary>
    public static bool SyncDarcyFluxToUnifiedField(
        UnifiedPotentialField field,
        int worldX,
        int worldY,
        int worldZ,
        in DarcyFluxTensor tensor,
        float dtSeconds = SimulationConstants.FixedMicroDeltaTime,
        float fluidDensityKgM3 = 1000.0f)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (!float.IsFinite(tensor.FluxVelocityMps.X) ||
            !float.IsFinite(tensor.FluxVelocityMps.Y) ||
            !float.IsFinite(tensor.FluxVelocityMps.Z) ||
            !float.IsFinite(tensor.HydrostaticPressurePa) ||
            !float.IsFinite(tensor.PermeabilityM2) ||
            !float.IsFinite(dtSeconds))
        {
            return false;
        }

        if (!field.TryGetCell(worldX, worldY, worldZ, out UnifiedCellState cell))
        {
            cell = UnifiedCellState.CreateDefault();
        }

        float safeRho = MathF.Max(1.0f, fluidDensityKgM3);
        if (tensor.PermeabilityM2 > 0.0f)
        {
            cell.PermeabilityM2 = tensor.PermeabilityM2;
        }

        float pressureHeadM = MathF.Max(0.0f, tensor.HydrostaticPressurePa / (safeRho * 9.81f));
        float massHeadM = cell.WaterMassKg / safeRho;
        cell.HydrostaticHeadMeters = !tensor.IsBackPressureBalanced
            ? MathF.Max(massHeadM, pressureHeadM)
            : massHeadM;

        if (!field.SetCell(worldX, worldY, worldZ, in cell))
        {
            return false;
        }

        if (tensor.IsBackPressureBalanced || dtSeconds <= 0.0f || cell.IsSolid || cell.WaterMassKg <= 1e-4f)
        {
            return true;
        }

        float fx = safeRho * tensor.FluxVelocityMps.X * dtSeconds;
        float fy = safeRho * tensor.FluxVelocityMps.Y * dtSeconds;
        float fz = safeRho * tensor.FluxVelocityMps.Z * dtSeconds;
        float totalAbsFlux = MathF.Abs(fx) + MathF.Abs(fy) + MathF.Abs(fz);
        if (totalAbsFlux <= 1e-6f)
        {
            return true;
        }

        float maxOutflowKg = cell.WaterMassKg * UnifiedPotentialField.MaxFaceCourant3D;
        float scale = MathF.Min(1.0f, maxOutflowKg / totalAbsFlux);
        AdvectDarcyAxisFlux(field, worldX, worldY, worldZ, 1, 0, 0, fx * scale);
        AdvectDarcyAxisFlux(field, worldX, worldY, worldZ, 0, 1, 0, fy * scale);
        AdvectDarcyAxisFlux(field, worldX, worldY, worldZ, 0, 0, 1, fz * scale);
        return true;
    }

    /// <summary>
    /// Evaluates <see cref="EvaluateDarcyFlux"/> across an entire <see cref="DfSubterraneanHydrologyEngine"/>
    /// region and synchronizes permeability, hydrostatic head, and Darcy porous advection into
    /// <see cref="UnifiedPotentialField"/> with zero heap allocations.
    /// </summary>
    public static int SyncDarcyFluxToUnifiedField(
        DfSubterraneanHydrologyEngine hydrology,
        UnifiedPotentialField field,
        int offsetX = 0,
        int offsetY = 0,
        int offsetZ = 0,
        float permeabilityK = 1.0e-5f,
        float dynamicViscosityPaS = 1.0e-3f,
        float dtSeconds = SimulationConstants.FixedMicroDeltaTime)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        ArgumentNullException.ThrowIfNull(field);

        int synced = 0;
        const float waterDensity = 1000.0f;
        const float rhoG = waterDensity * 9.81f;

        for (int y = 0; y < hydrology.SizeY; y++)
        {
            int wy = offsetY + y;
            for (int z = 0; z < hydrology.SizeZ; z++)
            {
                int wz = offsetZ + z;
                for (int x = 0; x < hydrology.SizeX; x++)
                {
                    ref readonly DfHydrologyCell cell = ref hydrology.GetCell(x, y, z);
                    if (cell.IsSolid || (!cell.HasFluid && cell.PressureHead == 0))
                    {
                        continue;
                    }

                    DarcyFluxSample sample = EvaluateDarcyFlux(hydrology, x, y, z, permeabilityK, dynamicViscosityPaS);
                    float depthFrac = MathF.Max(cell.WaterDepth, cell.MagmaDepth) * (1.0f / 7.0f);
                    float headMeters = MathF.Max(0.0f, cell.PressureHead - y) + depthFrac;
                    float hydroPa = rhoG * headMeters;
                    float airBackPa = hydroPa * Math.Clamp(sample.BackPressureEquilibrium01, 0.0f, 1.0f);
                    float netHeadPa = MathF.Max(0.0f, hydroPa - airBackPa);

                    var tensor = new DarcyFluxTensor(
                        sample.VelocityMps,
                        hydroPa,
                        airBackPa,
                        netHeadPa,
                        MathF.Max(0.0f, permeabilityK),
                        MathF.Max(1e-6f, dynamicViscosityPaS));

                    if (SyncDarcyFluxToUnifiedField(field, offsetX + x, wy, wz, in tensor, dtSeconds, waterDensity))
                    {
                        synced++;
                    }
                }
            }
        }

        return synced;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AdvectDarcyAxisFlux(
        UnifiedPotentialField field,
        int worldX,
        int worldY,
        int worldZ,
        int axisX,
        int axisY,
        int axisZ,
        float signedFluxKg)
    {
        float magKg = MathF.Abs(signedFluxKg);
        if (magKg <= 1e-6f) return;

        int sign = signedFluxKg > 0.0f ? 1 : -1;
        int nx = worldX + axisX * sign;
        int ny = worldY + axisY * sign;
        int nz = worldZ + axisZ * sign;

        if (field.TryGetCell(nx, ny, nz, out UnifiedCellState neighbor) && neighbor.IsSolid)
        {
            return;
        }

        field.AccumulateFluidFlux(worldX, worldY, worldZ, -magKg);
        field.AccumulateFluidFlux(nx, ny, nz, magKg);
    }
}
