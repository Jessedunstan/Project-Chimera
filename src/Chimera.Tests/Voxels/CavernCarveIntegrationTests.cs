using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

/// <summary>
/// Phase 8.5 — Subterranean Caverns &amp; Base Building integration tests for <see cref="CavernRegionCarver"/>
/// (caverns carved beneath the real surface world across chunk Y -4..4) and <see cref="VoxelPlacementRules"/>.
/// </summary>
public class CavernCarveIntegrationTests
{
    private const ulong Seed = 1337UL;

    // Mirrors MainWorld.GenerateInitialWorld on a reduced 3x3 footprint.
    private static VoxelWorld BuildCavernWorld(out GeologicalStratigraphyGenerator surface, out DfCavernStratigraphyGenerator caverns)
    {
        var world = new VoxelWorld();
        surface = new GeologicalStratigraphyGenerator(Seed);
        caverns = new DfCavernStratigraphyGenerator(Seed);
        world.GenerateRegion(surface, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 6, 1));
        CavernRegionCarver.CarveRegion(world, caverns, new ChunkCoord(-1, -4, -1), new ChunkCoord(1, 4, 1));
        return world;
    }

    [Fact]
    public void CarveRegion_ExposesSporeForestAndSunkenSea_BeneathSurface()
    {
        var world = BuildCavernWorld(out _, out var caverns);

        int sporeForestAir = 0, sunkenSeaAir = 0;
        for (int y = -64; y <= 79; y++)
        for (int z = -16; z < 32; z++)
        for (int x = -16; x < 32; x++)
        {
            if (!world.GetVoxel(x, y, z).IsAir) continue;
            var s = caverns.SampleVoxel(x, y + CavernRegionCarver.DefaultCavernDepthOffset, z);
            if (!CavernRegionCarver.IsCavernChamber(in s)) continue;
            if (s.CavernBiome == DfCavernBiomeType.SporeForest) sporeForestAir++;
            if (s.CavernBiome == DfCavernBiomeType.SunkenSea) sunkenSeaAir++;
        }

        Assert.True(sporeForestAir > 100, $"Cavern Layer 1 (Spore Forest) must be carved into the world (found {sporeForestAir}).");
        Assert.True(sunkenSeaAir > 100, $"Cavern Layer 2 (Sunken Sea) must be carved into the world (found {sunkenSeaAir}).");
    }

    [Fact]
    public void CarveRegion_PreservesSurfaceTerrain_AndKeepsSolidRoofAboveCaverns()
    {
        var world = BuildCavernWorld(out var surface, out _);

        for (int z = -16; z < 32; z += 3)
        for (int x = -16; x < 32; x += 3)
        {
            int surfaceY = surface.GetSurfaceElevation(x, z);
            if (surfaceY >= 7 * VoxelChunk.SizeY - 1) continue; // Peak above the generated chunk band (Y 0..6).
            Assert.False(world.GetVoxel(x, surfaceY, z).IsAir, $"Surface voxel at ({x},{surfaceY},{z}) must survive carving.");
            Assert.True(world.GetVoxel(x, surfaceY + 1, z).IsAir, "Sky above the surface must remain open.");

            // No carved chamber may exist above world Y 11 (top of the translated Spore Forest band): solid roof >= 4 voxels.
            for (int y = 12; y < surfaceY; y++)
            {
                var original = surface.SampleVoxel(x, y, z);
                if (original.EffectiveMaterial != MaterialId.None)
                {
                    Assert.False(world.GetVoxel(x, y, z).IsAir, $"Roof voxel ({x},{y},{z}) must not be carved.");
                }
            }
        }
    }

    [Fact]
    public void GreedyMesher_EmitsDownwardCeilingQuads_ForCarvedHollowChambers()
    {
        var world = BuildCavernWorld(out _, out _);
        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(new GreedyVoxelMesher(), meshes);

        // Find an interior ceiling cell: Air with solid directly above, both inside the same chunk (local y 0..14).
        (ChunkCoord coord, int lx, int ly, int lz)? ceiling = null;
        foreach (var kv in world.Chunks)
        {
            if (kv.Key.Y >= 0) continue; // deep cavern chunks only
            var chunk = kv.Value;
            for (int y = 0; y < VoxelChunk.SizeY - 1 && ceiling == null; y++)
            for (int z = 0; z < VoxelChunk.SizeZ && ceiling == null; z++)
            for (int x = 0; x < VoxelChunk.SizeX && ceiling == null; x++)
            {
                if (chunk.GetVoxel(x, y, z).IsAir && chunk.GetVoxel(x, y + 1, z).IsSolid)
                {
                    ceiling = (kv.Key, x, y, z);
                }
            }
            if (ceiling != null) break;
        }

        Assert.NotNull(ceiling);
        var (cc, cx, cy, cz) = ceiling!.Value;
        ChunkMeshData mesh = meshes.Find(m => m.Coord.Equals(cc))!;
        Assert.NotNull(mesh);

        bool covered = false;
        var verts = mesh.VerticesSpan;
        var normals = mesh.NormalsSpan;
        for (int q = 0; q + 3 < verts.Length && !covered; q += 4)
        {
            if (normals[q] != -Vector3.UnitY) continue;
            float minX = MathF.Min(MathF.Min(verts[q].X, verts[q + 1].X), MathF.Min(verts[q + 2].X, verts[q + 3].X));
            float maxX = MathF.Max(MathF.Max(verts[q].X, verts[q + 1].X), MathF.Max(verts[q + 2].X, verts[q + 3].X));
            float minZ = MathF.Min(MathF.Min(verts[q].Z, verts[q + 1].Z), MathF.Min(verts[q + 2].Z, verts[q + 3].Z));
            float maxZ = MathF.Max(MathF.Max(verts[q].Z, verts[q + 1].Z), MathF.Max(verts[q + 2].Z, verts[q + 3].Z));
            covered = MathF.Abs(verts[q].Y - (cy + 1)) < 1e-4f &&
                      cx + 0.5f > minX && cx + 0.5f < maxX &&
                      cz + 0.5f > minZ && cz + 0.5f < maxZ;
        }

        Assert.True(covered, $"Ceiling above air cell {cc} local ({cx},{cy},{cz}) must be covered by a -Y greedy quad at y={cy + 1}.");
    }

    [Fact]
    public void CarveRegion_DeepCrust_UsesNaturalTemperatures_NoIncandescentWalls()
    {
        var world = BuildCavernWorld(out _, out _);

        for (int y = -64; y <= CavernRegionCarver.DefaultDeepCrustMaxWorldY; y++)
        for (int z = -16; z < 32; z += 2)
        for (int x = -16; x < 32; x += 2)
        {
            var v = world.GetVoxel(x, y, z);
            if (v.IsAir) continue;
            Assert.True(v.TemperatureK <= CavernRegionCarver.MaxDeepCrustTemperatureK,
                $"Deep crust voxel ({x},{y},{z}) at {v.TemperatureK} K would render as glowing magma rock.");
        }
    }

    [Fact]
    public void CarveRegion_SporeForestFloors_GetSiltAndWildPlumpHelmets()
    {
        var world = BuildCavernWorld(out _, out _);
        bool silt = false, helmet = false;
        foreach (var chunk in world.Chunks.Values)
        {
            foreach (var v in chunk.AsSpan())
            {
                if (!v.IsAir && v.CustomData.MudSilt == MudSiltDepth.ArableSporeSoil) silt = true;
                if (v.Material == MaterialId.FloraPlumpHelmet) helmet = true;
            }
        }

        Assert.True(silt, "Spore Forest floors must carry arable spore soil silt.");
        Assert.True(helmet, "Spore Forest floors must sprout wild Plump Helmets.");
    }

    [Fact]
    public void CarveRegion_IsDeterministic_AndIdempotent()
    {
        var a = BuildCavernWorld(out _, out var caverns);
        var b = BuildCavernWorld(out _, out _);

        // Re-carving an already carved world changes nothing.
        int recarved = CavernRegionCarver.CarveRegion(a, caverns, new ChunkCoord(-1, -4, -1), new ChunkCoord(1, 4, 1));
        Assert.Equal(0, recarved);

        foreach (var kv in a.Chunks)
        {
            Assert.True(b.TryGetChunk(kv.Key, out var other));
            Assert.True(kv.Value.AsSpan().SequenceEqual(other!.AsSpan()), $"Chunk {kv.Key} differs between identical seeds.");
        }
    }

    [Fact]
    public void CarveChunk_ZeroSteadyStateHeapAllocation()
    {
        var caverns = new DfCavernStratigraphyGenerator(Seed);
        var chunk = new VoxelChunk(new ChunkCoord(0, -1, 0));
        CavernRegionCarver.CarveChunk(chunk, caverns, CavernRegionCarver.DefaultCavernDepthOffset, CavernRegionCarver.DefaultDeepCrustMaxWorldY); // warm-up / JIT

        long before = GC.GetAllocatedBytesForCurrentThread();
        CavernRegionCarver.CarveChunk(chunk, caverns, CavernRegionCarver.DefaultCavernDepthOffset, CavernRegionCarver.DefaultDeepCrustMaxWorldY);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void PlacementRules_AcceptAdjacentAir_RejectOccupiedAndInsideSolid()
    {
        var world = new VoxelWorld();
        world.PlaceVoxel(5, 5, 5, MaterialId.RockGranite);

        Assert.True(VoxelRaycast.Cast(world, new Vector3(5.5f, 5.5f, 2.0f), Vector3.UnitZ, 10f, out var hit));
        Assert.Equal(VoxelPlacementRules.PlacementVerdict.Valid, VoxelPlacementRules.ValidateTarget(world, in hit));

        // Placement cell becomes occupied -> rejected (no silent overwrite).
        world.PlaceVoxel(5, 5, 4, MaterialId.RockLimestone);
        Assert.Equal(VoxelPlacementRules.PlacementVerdict.Occupied, VoxelPlacementRules.ValidateTarget(world, in hit));

        // Ray starting inside solid rock -> Place == Hit -> rejected.
        Assert.True(VoxelRaycast.Cast(world, new Vector3(5.5f, 5.5f, 5.5f), Vector3.UnitZ, 10f, out var inside));
        Assert.Equal(VoxelPlacementRules.PlacementVerdict.OriginInsideSolid, VoxelPlacementRules.ValidateTarget(world, in inside));

        Assert.Equal(VoxelPlacementRules.PlacementVerdict.NoHit, VoxelPlacementRules.ValidateTarget(world, VoxelRaycastHit.None));
    }

    [Fact]
    public void PlacementRules_CellOverlapsBody_BlocksEntombingHero_ButAllowsFlushPlacement()
    {
        // Hero feet at (8.5, 10, 8.5), 0.58 wide, 1.55 tall.
        var min = new Vector3(8.21f, 10f, 8.21f);
        var max = new Vector3(8.79f, 11.55f, 8.79f);

        Assert.True(VoxelPlacementRules.CellOverlapsBody(8, 10, 8, min, max));  // feet cell
        Assert.True(VoxelPlacementRules.CellOverlapsBody(8, 11, 8, min, max));  // head cell
        Assert.False(VoxelPlacementRules.CellOverlapsBody(8, 9, 8, min, max));  // directly below feet (flush) -> allowed
        Assert.False(VoxelPlacementRules.CellOverlapsBody(9, 10, 8, min, max)); // adjacent wall -> allowed
    }
}
