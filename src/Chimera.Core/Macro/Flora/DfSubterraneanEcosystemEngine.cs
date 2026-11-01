using System;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Flora;

/// <summary>
/// Deterministic subterranean flora and spore ecosystem engine based on Dwarf Fortress cavern biology.
/// Simulates dark fungal crop growth on mud silt, giant spore trees, cavern spore inoculation,
/// and Nether-Cap perpetual 10,000 Urist thermal chilling. Zero heap allocations.
/// </summary>
public sealed class DfSubterraneanEcosystemEngine
{
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }

    private readonly DfSubterraneanFloraCell[] _cells;

    public bool CavernsInoculated { get; private set; }
    public int TotalFungalCrops { get; private set; }
    public int TotalSporeTrees { get; private set; }
    public int TotalMatureFlora { get; private set; }

    public DfSubterraneanEcosystemEngine(int sizeX, int sizeY, int sizeZ)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        _cells = new DfSubterraneanFloraCell[sizeX * sizeY * sizeZ];
        CavernsInoculated = false;
    }

    public int GetIndex(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

    public bool InBounds(int x, int y, int z) =>
        x >= 0 && x < SizeX && y >= 0 && y < SizeY && z >= 0 && z < SizeZ;

    public ref DfSubterraneanFloraCell GetCell(int x, int y, int z)
    {
        return ref _cells[GetIndex(x, y, z)];
    }

    public void InoculateCaverns()
    {
        CavernsInoculated = true;
    }

    public bool PlantFlora(int x, int y, int z, DfSubterraneanFloraType type)
    {
        if (!InBounds(x, y, z)) return false;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell = new DfSubterraneanFloraCell(type);
        return true;
    }

    /// <summary>
    /// Evaluates discrete tick growth step across all subterranean flora.
    /// </summary>
    public void StepGrowth(
        DfSubterraneanHydrologyEngine hydrologyEngine,
        float growthMultiplier = 1.0f,
        float dtSeconds = 0.016667f)
    {
        int crops = 0;
        int trees = 0;
        int mature = 0;

        float effectiveMultiplier = Math.Clamp(growthMultiplier, 0.1f, 3.0f);

        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];
                    if (cell.FloraType == DfSubterraneanFloraType.None) continue;

                    if (cell.IsTree) trees++;
                    else crops++;

                    if (cell.IsMature)
                    {
                        mature++;
                        continue;
                    }

                    // Growth condition: requires floor mud silt (MudSiltLevel >= 1) in subterranean hydrology
                    bool hasMud = false;
                    if (hydrologyEngine.InBounds(x, y, z))
                    {
                        hasMud = hydrologyEngine.GetCell(x, y, z).MudSiltLevel >= 1;
                    }

                    if (hasMud || CavernsInoculated)
                    {
                        cell.GrowthProgress = MathF.Min(1.0f, cell.GrowthProgress + (cell.GrowthRate * effectiveMultiplier * dtSeconds));
                        if (cell.GrowthProgress >= 0.999f)
                        {
                            cell.GrowthProgress = 1.0f;
                            cell.IsMature = true;
                            mature++;
                        }
                    }
                }
            }
        }

        TotalFungalCrops = crops;
        TotalSporeTrees = trees;
        TotalMatureFlora = mature;
    }

    /// <summary>
    /// Evaluates discrete tick growth step across all subterranean flora using VoxelWorld floor mud silt.
    /// Underground fungal crops (Plump Helmets, Pig Tails) require floor MudSiltLevel >= LightDust or native Soil.
    /// Zero heap allocations.
    /// </summary>
    public void StepGrowth(
        VoxelWorld voxelWorld,
        int offsetX = 0,
        int offsetY = 0,
        int offsetZ = 0,
        float growthMultiplier = 1.0f,
        float dtSeconds = 0.016667f)
    {
        int crops = 0;
        int trees = 0;
        int mature = 0;

        float effectiveMultiplier = Math.Clamp(growthMultiplier, 0.1f, 3.0f);

        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];
                    if (cell.FloraType == DfSubterraneanFloraType.None) continue;

                    if (cell.IsTree) trees++;
                    else crops++;

                    if (cell.IsMature)
                    {
                        mature++;
                        continue;
                    }

                    // Growth condition: check floor voxel directly beneath flora (wy - 1) or flora voxel itself
                    int wx = x + offsetX;
                    int wy = y + offsetY;
                    int wz = z + offsetZ;

                    bool hasMud = false;
                    Voxel floorVoxel = voxelWorld.GetVoxel(wx, wy - 1, wz);
                    if (!floorVoxel.IsAir)
                    {
                        hasMud = floorVoxel.CustomData.MudSilt >= MudSiltDepth.LightDust ||
                                 MaterialRegistry.GetProperties(floorVoxel.Material).Category == MaterialCategory.Soil;
                    }

                    if (!hasMud)
                    {
                        Voxel cellVoxel = voxelWorld.GetVoxel(wx, wy, wz);
                        hasMud = cellVoxel.CustomData.MudSilt >= MudSiltDepth.LightDust;
                    }

                    if (hasMud || CavernsInoculated)
                    {
                        cell.GrowthProgress = MathF.Min(1.0f, cell.GrowthProgress + (cell.GrowthRate * effectiveMultiplier * dtSeconds));
                        if (cell.GrowthProgress >= 0.999f)
                        {
                            cell.GrowthProgress = 1.0f;
                            cell.IsMature = true;
                            mature++;
                        }
                    }
                }
            }
        }

        TotalFungalCrops = crops;
        TotalSporeTrees = trees;
        TotalMatureFlora = mature;
    }

    /// <summary>
    /// Applies Nether-Cap perpetual 10,000 Urist chilling physics to adjacent cells in the thermal engine.
    /// </summary>
    public void StepNetherCapThermodynamics(DfThermodynamicsEngine thermoEngine, float chillFactor = 1.0f)
    {
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    ref var cell = ref _cells[GetIndex(x, y, z)];
                    if (!cell.IsNetherCapChilled || !cell.IsMature) continue;

                    // Nether-Cap tile itself remains strictly clamped at 10,000 Urist (0 C)
                    if (thermoEngine.InBounds(x, y, z))
                    {
                        thermoEngine.GetCell(x, y, z).TemperatureUrist = 10000.0f;
                    }

                    // Chills adjacent cells
                    ChillAdjacent(thermoEngine, x + 1, y, z, chillFactor);
                    ChillAdjacent(thermoEngine, x - 1, y, z, chillFactor);
                    ChillAdjacent(thermoEngine, x, y + 1, z, chillFactor);
                    ChillAdjacent(thermoEngine, x, y - 1, z, chillFactor);
                    ChillAdjacent(thermoEngine, x, y, z + 1, chillFactor);
                    ChillAdjacent(thermoEngine, x, y, z - 1, chillFactor);
                }
            }
        }
    }

    private static void ChillAdjacent(DfThermodynamicsEngine thermo, int x, int y, int z, float factor)
    {
        if (!thermo.InBounds(x, y, z)) return;
        ref var target = ref thermo.GetCell(x, y, z);
        if (target.TemperatureUrist > 10000.0f)
        {
            float delta = (target.TemperatureUrist - 10000.0f) * 0.1f * Math.Clamp(factor, 0.1f, 3.0f);
            target.TemperatureUrist -= delta;
        }
    }
}
