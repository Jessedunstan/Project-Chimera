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

        int sporeForestAir = 0, sunkenSeaAir = 0, sunkenSeaWater = 0;
        for (int y = -64; y <= 79; y++)
        for (int z = -16; z < 32; z++)
        for (int x = -16; x < 32; x++)
        {
            var voxel = world.GetVoxel(x, y, z);
            var s = caverns.SampleVoxel(x, y + CavernRegionCarver.DefaultCavernDepthOffset, z);
            if (!CavernRegionCarver.IsCavernChamber(in s)) continue;
            if (s.CavernBiome == DfCavernBiomeType.SporeForest && voxel.IsAir) sporeForestAir++;
            if (s.CavernBiome == DfCavernBiomeType.SunkenSea && voxel.IsAir) sunkenSeaAir++;
            if (s.CavernBiome == DfCavernBiomeType.SunkenSea && voxel.IsFluid && voxel.Material == MaterialId.LiquidWater) sunkenSeaWater++;
        }

        Assert.True(sporeForestAir > 100, $"Cavern Layer 1 (Spore Forest) must be carved into the world (found {sporeForestAir}).");
        Assert.True(sunkenSeaAir > 100, $"Cavern Layer 2 (Sunken Sea) air chambers must be carved into the world (found {sunkenSeaAir}).");
        Assert.True(sunkenSeaWater > 100, $"Cavern Layer 2 (Sunken Sea) water basins must be populated as LiquidWater fluid voxels (found {sunkenSeaWater}).");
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
            // Open: air, or sea water up to sea level (the generator fills basins below sea level with water).
            Voxel above = world.GetVoxel(x, surfaceY + 1, z);
            bool seaWater = above.IsFluid && above.Material == MaterialId.LiquidWater && surfaceY + 1 <= surface.SeaLevelY;
            Assert.True(above.IsAir || seaWater, "Sky above the surface must remain open.");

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

    [Fact]
    public void SubterraneanHydrologyCoupler_MiningSunkenSeaWall_TriggersPressurizedFloodPropagation()
    {
        var world = new VoxelWorld();
        var hydro = new Chimera.Core.Macro.Hydrology.DfSubterraneanHydrologyEngine(16, 16, 16);
        int ox = 0, oy = -32, oz = 0;

        // Build a sealed Sunken Sea water reservoir column at x = 4, z = 4, world Y = -28..-22 (depth 7)
        // separated from an adjacent dry cavern tunnel at x = 5..9, world Y = -28 by a retaining wall at (5, -28, 4).
        for (int z = 3; z <= 5; z++)
        for (int x = 3; x <= 10; x++)
        for (int y = -29; y <= -21; y++)
        {
            world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        // Carve vertical reservoir column and fill with 7/7 Sunken Sea water
        for (int y = -28; y <= -22; y++)
        {
            world.SetVoxel(4, y, 4, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7));
        }

        // Carve dry subterranean tunnel at x = 6..9, world Y = -28, with solid retaining wall at (5, -28, 4)
        for (int x = 6; x <= 9; x++)
        {
            world.SetVoxel(x, -28, 4, Voxel.Air);
        }

        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(hydro, world, ox, oy, oz);

        // Before mining the retaining wall at (5, -28, 4), no water enters the tunnel
        hydro.Step(1);
        SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydro, world, ox, oy, oz);
        Assert.True(world.GetVoxel(6, -28, 4).IsAir);

        // Mine the retaining wall at (5, -28, 4) -> breaches Sunken Sea reservoir
        Assert.True(world.MineVoxel(5, -28, 4, out _));
        bool breached = SubterraneanHydrologyCoupler.NotifyVoxelMined(hydro, 5, -28, 4, ox, oy, oz);
        Assert.True(breached, "Mining wall adjacent to Sunken Sea water must report a fluid breach.");

        // Step hydrology -> pressurized 0-7 water floods through breach (5, -28, 4) and into tunnel (6, -28, 4)
        for (ulong tick = 2; tick <= 8; tick++)
        {
            hydro.Step(tick);
        }
        int changed = SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydro, world, ox, oy, oz);
        Assert.True(changed > 0);
        Assert.True(world.GetVoxel(5, -28, 4).IsFluid, "Breach cell must flood with LiquidWater.");
        Assert.True(world.GetVoxel(6, -28, 4).IsFluid, "Adjacent cavern tunnel cell must flood with LiquidWater.");
    }

    [Fact]
    public void SubterraneanHydrologyCoupler_RightClickPlaceOrSeal_DisplacesFluidAndHaltsFloodInflow()
    {
        var world = new VoxelWorld();
        var hydro = new Chimera.Core.Macro.Hydrology.DfSubterraneanHydrologyEngine(16, 16, 16);
        int ox = 0, oy = -32, oz = 0;

        for (int z = 3; z <= 5; z++)
        for (int x = 3; x <= 10; x++)
        for (int y = -29; y <= -21; y++)
        {
            world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        for (int y = -28; y <= -22; y++)
        {
            world.SetVoxel(4, y, 4, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7));
        }

        // Open breach at (5, -28, 4) and dry tunnel at x = 6..9
        for (int x = 5; x <= 9; x++)
        {
            world.SetVoxel(x, -28, 4, Voxel.Air);
        }

        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(hydro, world, ox, oy, oz);
        hydro.Step(1);
        SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydro, world, ox, oy, oz);
        Assert.True(world.GetVoxel(5, -28, 4).IsFluid);

        // Raycast skips permeable fluid and hits the floor beneath (5, -29, 4), placing at (5, -28, 4)
        Assert.True(VoxelRaycast.Cast(world, new Vector3(5.5f, -27.2f, 4.5f), -Vector3.UnitY, 5f, out var hit));
        Assert.Equal((5, -28, 4), hit.PlacementVoxel);
        Assert.Equal(VoxelPlacementRules.PlacementVerdict.Valid, VoxelPlacementRules.ValidateTarget(world, in hit));

        // Player right-clicks to place a solid Granite block into the flooded breach cell (5, -28, 4)
        Assert.True(world.PlaceOrSealVoxel(5, -28, 4, MaterialId.RockGranite, out bool displacedFluid));
        Assert.True(displacedFluid, "Placing stone into a flooded breach must report displaced fluid.");
        Assert.True(SubterraneanHydrologyCoupler.NotifySolidVoxelPlaced(hydro, 5, -28, 4, ox, oy, oz));

        // Drain any initial splash at x = 6..9 and verify that subsequent hydrology steps cannot flow past the sealed dam
        for (int x = 6; x <= 9; x++)
        {
            hydro.GetCell(x - ox, -28 - oy, 4 - oz).WaterDepth = 0;
            world.SetVoxel(x, -28, 4, Voxel.Air);
        }

        for (ulong tick = 2; tick <= 10; tick++)
        {
            hydro.Step(tick);
        }
        SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydro, world, ox, oy, oz);

        Assert.True(world.GetVoxel(5, -28, 4).IsSolid);
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(5, -28, 4).Material);
        Assert.True(world.GetVoxel(6, -28, 4).IsAir, "Sealed granite dam must completely halt Sunken Sea flood inflow.");
    }

    [Fact]
    public void SubterraneanHydrologyCoupler_SynchronizeToVoxelWorld_ZeroSteadyStateHeapAllocation()
    {
        var world = new VoxelWorld();
        var hydro = new Chimera.Core.Macro.Hydrology.DfSubterraneanHydrologyEngine(8, 8, 8);
        world.GetOrCreateChunk(new ChunkCoord(0, -2, 0));
        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(hydro, world, 0, -32, 0);
        SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydro, world, 0, -32, 0); // warm-up

        long before = GC.GetAllocatedBytesForCurrentThread();
        SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydro, world, 0, -32, 0);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void SubterraneanHydrologyCoupler_HydrothermalObsidianAndNetherCapIce_SolidifyInVoxelWorld()
    {
        var world = new VoxelWorld();
        var hydro = new Chimera.Core.Macro.Hydrology.DfSubterraneanHydrologyEngine(8, 8, 8);
        int ox = 0, oy = -32, oz = 0;

        // Place solid bedrock floor at y = -31 so fluids at y = -30 do not fall during StepGravity
        for (int x = 0; x < 8; x++)
        {
            for (int z = 0; z < 8; z++)
            {
                world.SetVoxel(x, -31, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        // 1. Water + Magma adjacent at (2, -30, 2) and (3, -30, 2) -> Hydrothermal RockObsidian
        world.SetVoxel(2, -30, 2, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7));
        world.SetVoxel(3, -30, 2, Voxel.CreateFluid(MaterialId.LiquidMagma, fluidDepth: 7));

        // 2. Water adjacent to Nether-Cap chilled cell at (5, -30, 5) and (6, -30, 5) -> SolidIce at 273 K
        world.SetVoxel(5, -30, 5, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7));
        world.SetVoxel(6, -30, 5, Voxel.CreateSolid(MaterialId.WoodOak));

        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(hydro, world, ox, oy, oz);
        hydro.SetNetherCapChilled(6 - ox, -30 - oy, 5 - oz, isNetherCap: true);

        hydro.Step(1);
        int changed = SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydro, world, ox, oy, oz);
        Assert.True(changed >= 2);

        Voxel obsidian = world.GetVoxel(2, -30, 2);
        Assert.True(obsidian.IsSolid);
        Assert.Equal(MaterialId.RockObsidian, obsidian.Material);

        Voxel ice = world.GetVoxel(5, -30, 5);
        Assert.True(ice.IsSolid);
        Assert.Equal(MaterialId.SolidIce, ice.Material);
        Assert.Equal((ushort)273, ice.TemperatureK);

        // Out-of-bounds NotifyVoxelMined returns false safely
        Assert.False(SubterraneanHydrologyCoupler.NotifyVoxelMined(hydro, 999, 999, 999, ox, oy, oz));
    }

    [Fact]
    public async System.Threading.Tasks.Task VoxelWorld_GenerateSingleChunk_MatchesCarveRegion_AndConcurrentAccessIsThreadSafe()
    {
        var surface = new GeologicalStratigraphyGenerator(Seed);
        var caverns = new DfCavernStratigraphyGenerator(Seed);

        var regionWorld = new VoxelWorld();
        regionWorld.GenerateRegion(surface, new ChunkCoord(0, 0, 0), new ChunkCoord(0, 0, 0));
        CavernRegionCarver.CarveRegion(regionWorld, caverns, new ChunkCoord(0, -1, 0), new ChunkCoord(0, 0, 0));

        var streamedWorld = new VoxelWorld();
        var streamedNeg = streamedWorld.GenerateSingleChunk(surface, caverns, new ChunkCoord(0, -1, 0));
        var streamedZero = streamedWorld.GenerateSingleChunk(surface, caverns, new ChunkCoord(0, 0, 0));

        Assert.True(regionWorld.TryGetChunk(new ChunkCoord(0, -1, 0), out var regNeg));
        Assert.True(regionWorld.TryGetChunk(new ChunkCoord(0, 0, 0), out var regZero));
        Assert.True(regNeg!.AsSpan().SequenceEqual(streamedNeg.AsSpan()), "Streamed negative-Y chunk must match CarveRegion.");
        Assert.True(regZero!.AsSpan().SequenceEqual(streamedZero.AsSpan()), "Streamed Y=0 chunk must include carved Spore Forest ceiling.");

        // Concurrent reader + writer stress test: 1000 chunk load/unload cycles vs 5000 GetVoxel raycast reads
        Exception? threadEx = null;
        var readerTask = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                for (int i = 0; i < 5000; i++)
                {
                    _ = streamedWorld.GetVoxel(i & 31, (i & 15) - 8, i & 31);
                }
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });

        for (int i = 0; i < 200; i++)
        {
            var coord = new ChunkCoord(2 + (i & 3), -1, 2);
            streamedWorld.GenerateSingleChunk(surface, caverns, coord);
            streamedWorld.UnloadChunk(coord);
        }

        await readerTask;
        Assert.Null(threadEx);
    }
}
