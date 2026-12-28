using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// 16x16x16 Voxel Chunk representing a discrete volume in the 3D world.
/// Stores contiguous unmanaged <see cref="Voxel"/> structs with zero per-voxel allocation overhead.
/// </summary>
public sealed class VoxelChunk : IVoxelVolume
{
    public const int SizeX = 16;
    public const int SizeY = 16;
    public const int SizeZ = 16;
    public const int TotalVoxels = SizeX * SizeY * SizeZ; // 4096

    private readonly Voxel[] _voxels;
    private int _nonAirCount;
    private int _fluidCount;

    public ChunkCoord Coord { get; private set; }
    public bool IsDirty { get; set; } = true;

    /// <summary>
    /// True if the chunk contains zero solid/non-air voxels (can skip meshing & rendering).
    /// </summary>
    public bool IsEmpty => _nonAirCount == 0;

    /// <summary>
    /// True if all 4096 voxels are solid non-air.
    /// </summary>
    public bool IsFullySolid => _nonAirCount == TotalVoxels;

    public int NonAirCount => _nonAirCount;

    /// <summary>
    /// True if the chunk contains one or more fluid voxels (water, magma, silt slurry).
    /// </summary>
    public bool HasFluids => _fluidCount > 0;

    public int FluidCount => _fluidCount;

    /// <summary>
    /// True for a chunk that a structure or flora stamp created before the chunk's own terrain was generated (the roots
    /// and crown of a giant redwood beside or above the chunk that stamped it; see <see cref="VoxelWorld.BeginStructureStamp"/>).
    /// It holds only the stamped voxels. When the terrain generates, <see cref="VoxelWorld.InsertGeneratedChunk"/> keeps
    /// them only where the terrain is open. Do not judge the world state from it.
    /// </summary>
    public bool IsAwaitingTerrain { get; internal set; }

    public VoxelChunk(ChunkCoord coord)
    {
        Coord = coord;
        _voxels = new Voxel[TotalVoxels];
        Array.Fill(_voxels, Voxel.Air);
        _nonAirCount = 0;
        _fluidCount = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetIndex(int x, int y, int z)
    {
        return (y * SizeZ + z) * SizeX + x;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsInBounds(int x, int y, int z)
    {
        return (uint)x < SizeX && (uint)y < SizeY && (uint)z < SizeZ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel GetVoxel(int x, int y, int z)
    {
        if (!IsInBounds(x, y, z))
        {
            return Voxel.Air;
        }

        return _voxels[GetIndex(x, y, z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool SetVoxel(int x, int y, int z, in Voxel voxel)
    {
        if (!IsInBounds(x, y, z))
        {
            return false;
        }

        int index = GetIndex(x, y, z);
        ref Voxel current = ref _voxels[index];

        if (current == voxel)
        {
            return false;
        }

        bool wasAir = current.IsAir;
        bool isAir = voxel.IsAir;

        if (wasAir && !isAir)
        {
            _nonAirCount++;
        }
        else if (!wasAir && isAir)
        {
            _nonAirCount--;
        }

        bool wasFluid = current.IsFluid;
        bool isFluid = voxel.IsFluid;

        if (wasFluid && !isFluid)
        {
            _fluidCount--;
        }
        else if (!wasFluid && isFluid)
        {
            _fluidCount++;
        }

        current = voxel;
        IsDirty = true;
        return true;
    }

    /// <summary>
    /// Fills the entire chunk with voxels sampled directly from the Dwarf Fortress 4-tier geological generator.
    /// Zero heap allocations during sampling.
    /// </summary>
    public void PopulateFromStratigraphy(GeologicalStratigraphyGenerator stratigraphy)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);

        int originX = Coord.X * SizeX;
        int originY = Coord.Y * SizeY;
        int originZ = Coord.Z * SizeZ;
        int seaLevelY = stratigraphy.SeaLevelY;

        _nonAirCount = 0;
        _fluidCount = 0;

        const int yIndexStride = SizeX * SizeZ;
        for (int z = 0; z < SizeZ; z++)
        {
            int worldZ = originZ + z;
            for (int x = 0; x < SizeX; x++)
            {
                int worldX = originX + x;
                var col = stratigraphy.PrepareColumnContext(worldX, worldZ, originY, SizeY);
                int index = (z * SizeX) + x;

                // Fast path: entire vertical column is open sky above terrain and sea level
                if (originY > col.SurfaceY && originY > seaLevelY)
                {
                    for (int y = 0; y < SizeY; y++, index += yIndexStride)
                    {
                        _voxels[index] = Voxel.Air;
                    }
                    continue;
                }

                // Fast path: entire vertical column is open ocean above terrain and at/below sea level
                if (originY > col.SurfaceY && (originY + SizeY - 1) <= seaLevelY)
                {
                    Voxel seaWater = Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: Voxel.StandardRoomTemperatureK, bioluminescence: 0, fluidDepth: 7);
                    for (int y = 0; y < SizeY; y++, index += yIndexStride)
                    {
                        _voxels[index] = seaWater;
                        _nonAirCount++;
                        _fluidCount++;
                    }
                    continue;
                }

                for (int y = 0; y < SizeY; y++, index += yIndexStride)
                {
                    int worldY = originY + y;
                    StratumSample sample = stratigraphy.SampleVoxelInColumn(in col, worldY);
                    // Sea and lake water above the surface up to sea level has the Air layer and the LiquidWater
                    // material, so test it before the Air test. The far terrain draws the same water.
                    if (sample.EffectiveMaterial == MaterialId.LiquidWater)
                    {
                        _voxels[index] = Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: Voxel.StandardRoomTemperatureK, bioluminescence: 0, fluidDepth: 7);
                        _nonAirCount++;
                        _fluidCount++;
                        continue;
                    }

                    if (sample.LayerType == StratigraphicLayerType.Air || sample.EffectiveMaterial == MaterialId.None)
                    {
                        _voxels[index] = Voxel.Air;
                    }
                    else
                    {
                        // Natural surface & crustal strata stay at room temperature (293 K) so material albedos remain true;
                        // deep plutonic magma core glows at 1350 K.
                        ushort tempK = sample.LayerType == StratigraphicLayerType.PlutonicCore
                            ? (ushort)1350
                            : Voxel.StandardRoomTemperatureK;

                        // Vein bioluminescent / metallic glow indicator
                        byte bioluminescence = 0;
                        if (sample.IsVein)
                        {
                            if (sample.VeinMaterial == MaterialId.OreNativeGold || sample.VeinMaterial == MaterialId.OreNativeSilver)
                            {
                                bioluminescence = 60; // Glimmer
                            }
                            else if (sample.VeinMaterial == MaterialId.RockObsidian)
                            {
                                bioluminescence = 40;
                            }
                        }

                        VoxelSliderVector sliders = default;
                        if (sample.LayerType == StratigraphicLayerType.Soil)
                        {
                            bool isTop = (worldY == col.SurfaceY - 1) ||
                                         (sample.EffectiveMaterial == MaterialId.SoilLoam && (worldY + 1) > col.SurfaceY && (worldY + 1) > seaLevelY);
                            float turf = isTop ? 0.85f : 0.0f;
                            float moisture = 0.35f;
                            float gravel = MaterialRegistry.GetSoilGravelFraction(sample.EffectiveMaterial);
                            sliders = new VoxelSliderVector(moisture, turf, gravel);
                        }

                        _voxels[index] = Voxel.CreateSolid(sample.EffectiveMaterial, tempK, bioluminescence, sliders);
                        _nonAirCount++;
                    }
                }
            }
        }

        IsDirty = true;
    }

    /// <summary>
    /// Fills the entire chunk with voxels sampled directly from the 3-tier subterranean cavern generator.
    /// Exposes Layer 1 (Spore Forest), Layer 2 (Sunken Sea), and Layer 3 (Adamantine Abyss).
    /// Zero heap allocations during sampling.
    /// </summary>
    public void PopulateFromCavernStratigraphy(Chimera.Core.Macro.Geology.DfCavernStratigraphyGenerator cavernGen)
    {
        ArgumentNullException.ThrowIfNull(cavernGen);

        int originX = Coord.X * SizeX;
        int originY = Coord.Y * SizeY;
        int originZ = Coord.Z * SizeZ;

        _nonAirCount = 0;
        _fluidCount = 0;

        for (int y = 0; y < SizeY; y++)
        {
            int worldY = originY + y;
            for (int z = 0; z < SizeZ; z++)
            {
                int worldZ = originZ + z;
                for (int x = 0; x < SizeX; x++)
                {
                    int worldX = originX + x;
                    int index = GetIndex(x, y, z);

                    var sample = cavernGen.SampleVoxel(worldX, worldY, worldZ);
                    if ((sample.IsCavernVoid && !sample.IsMagma && sample.EffectiveMaterialCode != Chimera.Core.Macro.Materials.DfMaterialManifest.MatWater) ||
                        sample.EffectiveMaterialCode == Chimera.Core.Macro.Materials.DfMaterialManifest.MatNone)
                    {
                        // Preserve vegetation or spores already planted by the floor immediately below
                        if (_voxels[index].IsAir)
                        {
                            _voxels[index] = Voxel.Air;
                        }
                    }
                    else
                    {
                        // Map DF material code to MaterialId
                        MaterialId matId = sample.EffectiveMaterialCode switch
                        {
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatLimestone => MaterialId.RockLimestone,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatDolomite => MaterialId.RockDolomite,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatChalk => MaterialId.RockChalk,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatMarble => MaterialId.RockMarble,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatSandstone => MaterialId.RockSandstone,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatQuartzite => MaterialId.RockQuartzite,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatSlate => MaterialId.RockSlate,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatGranite => MaterialId.RockGranite,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatGabbro => MaterialId.RockGabbro,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatBasalt => MaterialId.RockBasalt,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatObsidian => MaterialId.RockObsidian,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatHematite => MaterialId.OreHematite,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatMagnetite => MaterialId.OreMagnetite,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatMalachite => MaterialId.OreMalachite,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatCassiterite => MaterialId.OreCassiterite,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatNativeGold => MaterialId.OreNativeGold,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatNativePlatinum => MaterialId.OreNativePlatinum,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatKimberlite => MaterialId.OreKimberlite,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatBituminousCoal => MaterialId.RockBituminousCoal,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatLignite => MaterialId.RockLignite,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatDiamond => MaterialId.GemDiamond,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatRuby => MaterialId.GemRuby,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatSapphire => MaterialId.GemSapphire,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatWater => MaterialId.LiquidWater,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatMagma => MaterialId.LiquidMagma,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatWoodOak => MaterialId.WoodOak,
                            Chimera.Core.Macro.Materials.DfMaterialManifest.MatAdamantine => MaterialId.MetalAdamantine,
                            _ => MaterialId.RockLimestone
                        };

                        // Geothermal depth gradient
                        ushort tempK = (ushort)Math.Clamp(293 + Math.Max(0, 100 - worldY) * 2, 250, 1600);
                        if (sample.IsMagma)
                        {
                            tempK = 1450;
                        }

                        byte biolum = 0;
                        if (sample.IsAdamantineSpire)
                        {
                            biolum = 120; // Cyan ethereal adamantine radiance
                        }
                        else if (sample.IsMagma)
                        {
                            biolum = 200; // Bright thermal magma emission
                        }
                        else if (sample.IsVein)
                        {
                            biolum = 40;
                        }

                        var voxel = (matId == MaterialId.LiquidWater || matId == MaterialId.LiquidMagma || sample.IsMagma)
                            ? Voxel.CreateFluid(matId, tempK, biolum)
                            : Voxel.CreateSolid(matId, tempK, biolum);

                        // Check if this solid voxel is a subterranean cavern floor (cavern void immediately above)
                        var aboveSample = cavernGen.SampleVoxel(worldX, worldY + 1, worldZ);
                        if (aboveSample.IsCavernVoid &&
                            (aboveSample.Layer == Chimera.Core.Macro.Geology.DfStratumLayerType.Cavern1 ||
                             aboveSample.Layer == Chimera.Core.Macro.Geology.DfStratumLayerType.Cavern2 ||
                             aboveSample.Layer == Chimera.Core.Macro.Geology.DfStratumLayerType.Cavern3))
                        {
                            // Subterranean cavern floor coated in mud silt
                            var siltDepth = aboveSample.Layer switch
                            {
                                Chimera.Core.Macro.Geology.DfStratumLayerType.Cavern1 => MudSiltDepth.ArableSporeSoil,
                                Chimera.Core.Macro.Geology.DfStratumLayerType.Cavern2 => MudSiltDepth.MoistSilt,
                                _ => MudSiltDepth.LightDust
                            };
                            voxel = voxel.WithMudSilt(siltDepth);

                            // In Cavern 1 Spore Forest, natural wild plump helmet spore crops sprout on fertile silt
                            if (aboveSample.Layer == Chimera.Core.Macro.Geology.DfStratumLayerType.Cavern1 && y + 1 < SizeY)
                            {
                                uint hash = (uint)((worldX * 73856093) ^ (worldZ * 83492791) ^ (worldY * 19349663));
                                if ((hash % 100) < 6) // 6% chance per floor cell
                                {
                                    int aboveIdx = GetIndex(x, y + 1, z);
                                    if (_voxels[aboveIdx].IsAir)
                                    {
                                        _voxels[aboveIdx] = Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, tempK, bioluminescence: 80);
                                        _nonAirCount++;
                                    }
                                }
                            }
                        }

                        _voxels[index] = voxel;
                        _nonAirCount++;
                        if (voxel.IsFluid)
                        {
                            _fluidCount++;
                        }
                    }
                }
            }
        }

        IsDirty = true;
    }

    /// <summary>
    /// Direct read-only span access over the contiguous voxel memory.
    /// </summary>
    public ReadOnlySpan<Voxel> AsSpan() => _voxels.AsSpan();

    /// <summary>
    /// Clears the entire chunk back to Air.
    /// </summary>
    public void Clear()
    {
        Array.Fill(_voxels, Voxel.Air);
        _nonAirCount = 0;
        _fluidCount = 0;
        IsDirty = true;
    }

    /// <summary>
    /// Resets this chunk with a new coordinate and clears voxels back to Air for pool recycling.
    /// </summary>
    public void Reset(ChunkCoord newCoord)
    {
        Coord = newCoord;
        IsAwaitingTerrain = false;
        Clear();
    }
}
