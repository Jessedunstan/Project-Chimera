using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// Non-destructively carves the Dwarf Fortress 3-tier cavern system (<see cref="DfCavernStratigraphyGenerator"/>)
/// into an already-generated surface world, beneath the surface terrain.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="DfCavernStratigraphyGenerator"/> places its caverns at absolute elevations (Cavern 1 Spore Forest: 75..95,
/// Cavern 2 Sunken Sea: 45..70, Cavern 3 Adamantine Abyss: 16..40) relative to its OWN surface model, which does not
/// match <see cref="GeologicalStratigraphyGenerator"/> (surface 16..220). Sampling it 1:1 would intersect the surface
/// terrain or overwrite it with a mismatched second surface. This carver instead samples the cavern generator at
/// <c>worldY + cavernDepthOffset</c>, translating the cavern bands below the surface mantle:
/// with the default offset of 84, Cavern 1 maps to world Y -9..11, Cavern 2 to -39..-14 and Cavern 3 to -68..-44.
/// The surface generator's minimum elevation (16) guarantees a solid roof of at least 4 voxels above Cavern 1.
/// </para>
/// <para>
/// Rules per voxel: cavern chamber voids are carved to Air; voxels at or below <c>deepCrustMaxWorldY</c> are re-filled
/// with the cavern generator's deep strata at a natural geothermal temperature (replacing the surface generator's
/// incandescent 1350 K plutonic core band, which would otherwise make cavern walls glow white-hot); everything else
/// (surface soil, sedimentary/metamorphic strata) is preserved untouched. Floors directly beneath chambers receive
/// biome mud silt, and Spore Forest floors deterministically sprout wild Plump Helmets (6%).
/// </para>
/// <para>Zero heap allocations per chunk (one 17-byte stackalloc column cache); fully deterministic.</para>
/// </remarks>
public static class CavernRegionCarver
{
    /// <summary>World Y = cavern-generator Y - offset. 84 places Cavern 1 (Spore Forest) at world Y -9..11.</summary>
    public const int DefaultCavernDepthOffset = 84;

    /// <summary>Voxels at or below this world Y are re-filled with deep cavern strata (replaces the hot plutonic band).</summary>
    public const int DefaultDeepCrustMaxWorldY = 5;

    /// <summary>Upper bound of cavern-safe geothermal temperature; stays inside the palette's natural albedo band (270..320 K).</summary>
    public const ushort MaxDeepCrustTemperatureK = 318;

    private const byte NoChamber = 0;

    /// <summary>
    /// Carves every chunk in the inclusive box [<paramref name="minChunk"/>, <paramref name="maxChunk"/>], creating absent
    /// chunks (e.g. negative-Y deep crust). Resident face-neighbors outside the box are marked dirty. Returns the number of
    /// voxels that were changed from solid to cavern Air.
    /// </summary>
    public static int CarveRegion(
        VoxelWorld world,
        DfCavernStratigraphyGenerator cavernGen,
        ChunkCoord minChunk,
        ChunkCoord maxChunk,
        int cavernDepthOffset = DefaultCavernDepthOffset,
        int deepCrustMaxWorldY = DefaultDeepCrustMaxWorldY)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(cavernGen);

        if (minChunk.X > maxChunk.X || minChunk.Y > maxChunk.Y || minChunk.Z > maxChunk.Z)
        {
            throw new ArgumentException("minChunk must be component-wise <= maxChunk.", nameof(minChunk));
        }

        int carved = 0;
        for (int cy = minChunk.Y; cy <= maxChunk.Y; cy++)
        {
            for (int cz = minChunk.Z; cz <= maxChunk.Z; cz++)
            {
                for (int cx = minChunk.X; cx <= maxChunk.X; cx++)
                {
                    var coord = new ChunkCoord(cx, cy, cz);
                    carved += CarveChunk(world.GetOrCreateChunk(coord), cavernGen, cavernDepthOffset, deepCrustMaxWorldY);

                    if (cx == minChunk.X) MarkDirtyIfPresent(world, coord.Step(-1, 0, 0));
                    if (cx == maxChunk.X) MarkDirtyIfPresent(world, coord.Step(1, 0, 0));
                    if (cy == minChunk.Y) MarkDirtyIfPresent(world, coord.Step(0, -1, 0));
                    if (cy == maxChunk.Y) MarkDirtyIfPresent(world, coord.Step(0, 1, 0));
                    if (cz == minChunk.Z) MarkDirtyIfPresent(world, coord.Step(0, 0, -1));
                    if (cz == maxChunk.Z) MarkDirtyIfPresent(world, coord.Step(0, 0, 1));
                }
            }
        }

        return carved;
    }

    /// <summary>
    /// Carves a single chunk in place. Idempotent and deterministic. Returns the number of solid voxels carved to Air.
    /// </summary>
    public static int CarveChunk(VoxelChunk chunk, DfCavernStratigraphyGenerator cavernGen, int cavernDepthOffset, int deepCrustMaxWorldY)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(cavernGen);

        int originX = chunk.Coord.X * VoxelChunk.SizeX;
        int originY = chunk.Coord.Y * VoxelChunk.SizeY;
        int originZ = chunk.Coord.Z * VoxelChunk.SizeZ;

        // Per-column chamber cache: index y in [0..SizeY] (SizeY = cell just above the chunk, for top-floor silt).
        Span<byte> chamberLayer = stackalloc byte[VoxelChunk.SizeY + 1];
        int carved = 0;

        for (int z = 0; z < VoxelChunk.SizeZ; z++)
        {
            int worldZ = originZ + z;
            for (int x = 0; x < VoxelChunk.SizeX; x++)
            {
                int worldX = originX + x;

                // Pass 1: carve chambers / refill deep crust, caching chamber layers for the floor pass.
                for (int y = 0; y <= VoxelChunk.SizeY; y++)
                {
                    int worldY = originY + y;
                    DfStratumSample sample = cavernGen.SampleVoxel(worldX, worldY + cavernDepthOffset, worldZ);
                    bool isChamber = IsCavernChamber(in sample);
                    chamberLayer[y] = isChamber ? (byte)sample.Layer : NoChamber;

                    if (y == VoxelChunk.SizeY)
                    {
                        break; // Look-ahead cell only.
                    }

                    if (isChamber)
                    {
                        var cur = chunk.GetVoxel(x, y, z);
                        if (!cur.IsAir && cur.Material != MaterialId.FloraPlumpHelmet)
                        {
                            carved++;
                        }

                        chunk.SetVoxel(x, y, z, Voxel.Air);
                    }
                    else if (worldY <= deepCrustMaxWorldY)
                    {
                        chunk.SetVoxel(x, y, z, CreateDeepCrustVoxel(in sample, worldY));
                    }
                }

                // Pass 2: chamber floors (solid with a chamber directly above) get biome silt + Spore Forest crops.
                for (int y = 0; y < VoxelChunk.SizeY; y++)
                {
                    byte above = chamberLayer[y + 1];
                    if (above == NoChamber || chamberLayer[y] != NoChamber)
                    {
                        continue;
                    }

                    Voxel floor = chunk.GetVoxel(x, y, z);
                    if (floor.IsAir || floor.Material == MaterialId.FloraPlumpHelmet)
                    {
                        continue;
                    }

                    var layer = (DfStratumLayerType)above;
                    MudSiltDepth silt = layer switch
                    {
                        DfStratumLayerType.Cavern1 => MudSiltDepth.ArableSporeSoil,
                        DfStratumLayerType.Cavern2 => MudSiltDepth.MoistSilt,
                        _ => MudSiltDepth.LightDust
                    };
                    chunk.SetVoxel(x, y, z, floor.WithMudSilt(silt));

                    if (layer == DfStratumLayerType.Cavern1 && y + 1 < VoxelChunk.SizeY)
                    {
                        int worldY = originY + y;
                        uint hash = (uint)((worldX * 73856093) ^ (worldZ * 83492791) ^ (worldY * 19349663));
                        if ((hash % 100) < 6 && chunk.GetVoxel(x, y + 1, z).IsAir)
                        {
                            chunk.SetVoxel(x, y + 1, z, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, floor.TemperatureK, bioluminescence: 80));
                        }
                    }
                }
            }
        }

        chunk.IsDirty = true;
        return carved;
    }

    /// <summary>True for open chamber voids of Caverns 1-3 (including hollow adamantine spire cores).</summary>
    public static bool IsCavernChamber(in DfStratumSample sample)
    {
        return sample.IsCavernVoid &&
               (sample.Layer == DfStratumLayerType.Cavern1 ||
                sample.Layer == DfStratumLayerType.Cavern2 ||
                sample.Layer == DfStratumLayerType.Cavern3);
    }

    /// <summary>Natural geothermal gradient below the surface mantle, clamped inside the palette's natural albedo band.</summary>
    public static ushort DeepCrustTemperatureK(int worldY)
    {
        int depth = Math.Max(0, 6 - worldY);
        return (ushort)Math.Min(MaxDeepCrustTemperatureK, 296 + depth / 4);
    }

    private static Voxel CreateDeepCrustVoxel(in DfStratumSample sample, int worldY)
    {
        // Above the cavern generator's own surface (Air layer) or any non-solid sample -> fall back to granite crust.
        MaterialId material = (sample.Layer == DfStratumLayerType.Air || sample.IsCavernVoid || sample.IsMagma)
            ? MaterialId.RockGranite
            : MapDfMaterial(sample.EffectiveMaterialCode);

        byte bioluminescence = sample.IsAdamantineSpire ? (byte)120 : (sample.IsVein ? (byte)40 : (byte)0);
        return Voxel.CreateSolid(material, DeepCrustTemperatureK(worldY), bioluminescence);
    }

    /// <summary>Maps a <see cref="DfMaterialManifest"/> code to the voxel <see cref="MaterialId"/> (rock fallback: granite).</summary>
    public static MaterialId MapDfMaterial(ushort dfCode) => dfCode switch
    {
        DfMaterialManifest.MatLimestone => MaterialId.RockLimestone,
        DfMaterialManifest.MatDolomite => MaterialId.RockDolomite,
        DfMaterialManifest.MatChalk => MaterialId.RockChalk,
        DfMaterialManifest.MatMarble => MaterialId.RockMarble,
        DfMaterialManifest.MatSandstone => MaterialId.RockSandstone,
        DfMaterialManifest.MatQuartzite => MaterialId.RockQuartzite,
        DfMaterialManifest.MatSlate => MaterialId.RockSlate,
        DfMaterialManifest.MatGranite => MaterialId.RockGranite,
        DfMaterialManifest.MatGabbro => MaterialId.RockGabbro,
        DfMaterialManifest.MatBasalt => MaterialId.RockBasalt,
        DfMaterialManifest.MatObsidian => MaterialId.RockObsidian,
        DfMaterialManifest.MatHematite => MaterialId.OreHematite,
        DfMaterialManifest.MatMagnetite => MaterialId.OreMagnetite,
        DfMaterialManifest.MatMalachite => MaterialId.OreMalachite,
        DfMaterialManifest.MatCassiterite => MaterialId.OreCassiterite,
        DfMaterialManifest.MatNativeGold => MaterialId.OreNativeGold,
        DfMaterialManifest.MatNativePlatinum => MaterialId.OreNativePlatinum,
        DfMaterialManifest.MatKimberlite => MaterialId.OreKimberlite,
        DfMaterialManifest.MatBituminousCoal => MaterialId.RockBituminousCoal,
        DfMaterialManifest.MatLignite => MaterialId.RockLignite,
        DfMaterialManifest.MatDiamond => MaterialId.GemDiamond,
        DfMaterialManifest.MatRuby => MaterialId.GemRuby,
        DfMaterialManifest.MatSapphire => MaterialId.GemSapphire,
        DfMaterialManifest.MatAdamantine => MaterialId.MetalAdamantine,
        _ => MaterialId.RockGranite
    };

    private static void MarkDirtyIfPresent(VoxelWorld world, ChunkCoord coord)
    {
        if (world.TryGetChunk(coord, out VoxelChunk? neighbor))
        {
            neighbor.IsDirty = true;
        }
    }
}
