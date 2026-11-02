using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Hydrology;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfCavernBiomeAndHydrologyTests
{
    [Fact]
    public void CavernBiome_ElevationMapping_ThreeCanonicalBiomes()
    {
        var generator = new DfCavernStratigraphyGenerator(worldSeed: 1337UL);

        // Layer 1: Spore Forest (75 to 95)
        var biome1 = generator.GetCavernBiomeAtElevation(85);
        Assert.Equal(DfCavernBiomeType.SporeForest, biome1);
        var desc1 = DfCavernBiomeDescriptor.GetDescriptor(biome1);
        Assert.Equal(10020.0f, desc1.AmbientTemperatureUrist);
        Assert.True(desc1.HumidityFactor > 0.8f);

        // Layer 2: Sunken Sea (45 to 70)
        var biome2 = generator.GetCavernBiomeAtElevation(55);
        Assert.Equal(DfCavernBiomeType.SunkenSea, biome2);
        var desc2 = DfCavernBiomeDescriptor.GetDescriptor(biome2);
        Assert.Equal(10005.0f, desc2.AmbientTemperatureUrist);
        Assert.True(desc2.FluidFrequency > 0.5f);

        // Layer 3: Adamantine Abyss (16 to 40)
        var biome3 = generator.GetCavernBiomeAtElevation(25);
        Assert.Equal(DfCavernBiomeType.AdamantineAbyss, biome3);
        var desc3 = DfCavernBiomeDescriptor.GetDescriptor(biome3);
        Assert.Equal(10250.0f, desc3.AmbientTemperatureUrist);
        Assert.Equal(14, desc3.DominantSporeFloraMaterial); // Adamantine
    }

    [Fact]
    public void CavernStratigraphy_HollowCavernVoids_AssignsCorrectBiomes()
    {
        var generator = new DfCavernStratigraphyGenerator(worldSeed: 42UL);

        // Scan cavern layers to find hollow voids and assert correct biome metadata
        bool foundBiome1 = false;
        bool foundBiome2 = false;
        bool foundBiome3 = false;

        for (int x = 0; x < 64; x += 4)
        {
            for (int z = 0; z < 64; z += 4)
            {
                var s1 = generator.SampleVoxel(x, 85, z);
                if (s1.IsCavernVoid && s1.CavernBiome == DfCavernBiomeType.SporeForest)
                {
                    foundBiome1 = true;
                }

                var s2 = generator.SampleVoxel(x, 62, z);
                if (s2.IsCavernVoid && s2.CavernBiome == DfCavernBiomeType.SunkenSea)
                {
                    foundBiome2 = true;
                }

                var s3 = generator.SampleVoxel(x, 25, z);
                if (s3.IsCavernVoid && s3.CavernBiome == DfCavernBiomeType.AdamantineAbyss)
                {
                    foundBiome3 = true;
                }
            }
        }

        Assert.True(foundBiome1, "Should generate hollow SporeForest void in Cavern 1");
        Assert.True(foundBiome2, "Should generate hollow SunkenSea void in Cavern 2");
        Assert.True(foundBiome3, "Should generate hollow AdamantineAbyss void in Cavern 3");
    }

    [Fact]
    public void HydrostaticPressure_UTubeSiphon_PushesWaterUpwardAgainstGravity()
    {
        // 8x10x8 cellular grid
        var engine = new DfSubterraneanHydrologyEngine(8, 10, 8);

        // Bedrock floor at y=0 so water does not fall below y=1
        for (int x = 0; x < 8; x++)
        {
            for (int z = 0; z < 8; z++)
            {
                engine.SetSolid(x, 0, z, true);
            }
        }

        // Shaft walls around Column A (x=2, z=2) from y=1 to y=6
        for (int y = 1; y <= 6; y++)
        {
            engine.SetSolid(1, y, 2, true); // West wall
            engine.SetSolid(2, y, 1, true); // North wall
            engine.SetSolid(2, y, 3, true); // South wall
            if (y > 1)
            {
                engine.SetSolid(3, y, 2, true); // East wall above duct
            }
        }

        // Shaft walls around connecting duct and Column B (x=4, z=2)
        engine.SetSolid(3, 1, 1, true);
        engine.SetSolid(3, 1, 3, true);
        engine.SetSolid(3, 2, 2, true); // Ceiling over connecting duct

        engine.SetSolid(4, 1, 1, true);
        engine.SetSolid(4, 2, 1, true);
        engine.SetSolid(4, 1, 3, true);
        engine.SetSolid(4, 2, 3, true);
        engine.SetSolid(5, 1, 2, true);
        engine.SetSolid(5, 2, 2, true);

        // Column A at x=2, z=2 from y=1 to y=6 (deep vertical pipe reservoir)
        for (int y = 1; y <= 6; y++)
        {
            engine.AddWater(2, y, 2, depth: 7);
        }

        // Connecting duct at y=1
        engine.AddWater(3, 1, 2, depth: 7);
        engine.AddWater(4, 1, 2, depth: 7);

        // Column B at x=4, z=2: y=1 has water, y=2 is empty open shaft
        Assert.Equal(0, engine.GetCell(4, 2, 2).WaterDepth);

        // Step simulation tick
        engine.Step(1);

        // Due to hydrostatic pressure from Column A (pressure head = 6),
        // water in duct must push UPWARD into (4, 2, 2) against gravity!
        var cellB1 = engine.GetCell(4, 1, 2);
        var cellB2 = engine.GetCell(4, 2, 2);
        var cellA1 = engine.GetCell(2, 1, 2);
        var cellMid = engine.GetCell(3, 1, 2);

        Assert.True(cellB2.WaterDepth > 0, $"B2 water: {cellB2.WaterDepth}, B1 water: {cellB1.WaterDepth}, B1 head: {cellB1.PressureHead}, Mid water: {cellMid.WaterDepth}, Mid head: {cellMid.PressureHead}, A1 water: {cellA1.WaterDepth}, A1 head: {cellA1.PressureHead}, Siphons: {engine.TotalSiphonTransfers}");
        Assert.True(engine.TotalSiphonTransfers > 0, "Siphon transfer counter should record upward pressure flow");
    }

    [Fact]
    public void NetherCap_PerpetualFreezing_CreatesIceDam()
    {
        var engine = new DfSubterraneanHydrologyEngine(8, 6, 8);

        // Bedrock floor at y=0 so water rests stably on floor at y=1
        for (int x = 0; x < 8; x++)
        {
            for (int z = 0; z < 8; z++)
            {
                engine.SetSolid(x, 0, z, true);
            }
        }

        // Place water stream at (3, 1, 3) on the solid floor
        engine.AddWater(3, 1, 3, depth: 7);
        Assert.Equal(7, engine.GetCell(3, 1, 3).WaterDepth);
        Assert.False(engine.GetCell(3, 1, 3).IsSolid);

        // Plant Nether-Cap spore tree trunk at (4, 1, 3) with perpetual 10,000 Urist freezing chill
        engine.SetNetherCapChilled(4, 1, 3, isNetherCap: true);

        // Advance simulation tick
        engine.Step(1);

        // Water directly adjacent to Nether-Cap should freeze into solid ice dam!
        var frozenWaterCell = engine.GetCell(3, 1, 3);
        Assert.True(frozenWaterCell.IsSolid, "Water adjacent to Nether-Cap must freeze solid");
        Assert.Equal(0, frozenWaterCell.WaterDepth);
        Assert.True(engine.TotalIceFormations > 0, "TotalIceFormations counter must record ice dam creation");
    }

    [Fact]
    public void ArchimedesScrewPump_LiftsFluidToElevatedCistern()
    {
        var engine = new DfSubterraneanHydrologyEngine(6, 6, 6);

        // Lower reservoir at (2, 2, 2) with 7 depth
        engine.AddWater(2, 2, 2, depth: 7);

        // Elevated cistern intake at (2, 3, 3) initially empty
        Assert.Equal(0, engine.GetCell(2, 3, 3).WaterDepth);

        // Screw pump lifts 5 units of fluid by +1 z-level
        bool pumped = engine.StepArchimedesScrewPump(2, 2, 2, 2, 3, 3, maxTransfer: 5);

        Assert.True(pumped);
        Assert.Equal(2, engine.GetCell(2, 2, 2).WaterDepth);
        Assert.Equal(5, engine.GetCell(2, 3, 3).WaterDepth);
    }

    [Fact]
    public void VoxelWorld_GenerateCavernRegion_MeshesHollowInteriorCavernsAndCeilings()
    {
        var world = new Chimera.Core.Voxels.VoxelWorld();
        var cavernGen = new DfCavernStratigraphyGenerator(worldSeed: 1337UL);
        var mesher = new Chimera.Core.Voxels.GreedyVoxelMesher();

        // Generate chunk range Y: -4 to Y: 4
        var min = new Chimera.Core.Voxels.ChunkCoord(-1, -4, -1);
        var max = new Chimera.Core.Voxels.ChunkCoord(1, 4, 1);
        int chunksGenerated = world.GenerateCavernRegion(cavernGen, min, max);

        Assert.Equal(3 * 9 * 3, chunksGenerated);

        var meshes = new System.Collections.Generic.List<Chimera.Core.Voxels.ChunkMeshData>();
        int remeshed = world.RemeshDirty(mesher, meshes);

        Assert.True(remeshed > 0);
        Assert.True(meshes.Count > 0);

        int totalQuads = 0;
        foreach (var mesh in meshes)
        {
            totalQuads += mesh.QuadCount;
        }

        // Interior cavern voids and ceilings must produce visible greedy quads
        Assert.True(totalQuads > 0, "Cavern void chambers and ceilings must generate boundary faces and quads!");
    }

    [Fact]
    public void VoxelRaycast_PlacementVoxel_ReturnsAdjacentAirVoxelCoordinates()
    {
        var world = new Chimera.Core.Voxels.VoxelWorld();
        // Place a solid block at (5, 5, 5)
        world.PlaceVoxel(5, 5, 5, Chimera.Core.Macro.Materials.MaterialId.RockLimestone);

        // Cast ray from (5, 5, 2) in +Z direction toward (5, 5, 5)
        var origin = new System.Numerics.Vector3(5.5f, 5.5f, 2.0f);
        var dir = new System.Numerics.Vector3(0f, 0f, 1f);

        bool hit = Chimera.Core.Voxels.VoxelRaycast.Cast(world, origin, dir, maxDistance: 10.0f, out var result);

        Assert.True(hit);
        Assert.Equal((5, 5, 5), (result.VoxelX, result.VoxelY, result.VoxelZ));
        Assert.Equal((5, 5, 4), result.PlacementVoxel); // Face neighbor immediately in front of hit voxel
        Assert.Equal(new System.Numerics.Vector3(0f, 0f, -1f), result.Normal);
    }

    [Fact]
    public void VoxelWorld_CavernGeneration_DepositsMudSiltAndGrowsPlumpHelmetMushrooms()
    {
        var world = new Chimera.Core.Voxels.VoxelWorld();
        var cavernGen = new DfCavernStratigraphyGenerator(worldSeed: 1337UL);

        // Chunks in Y: 4 covers world Y: 64 to 79, intersecting Cavern 1 (75..95) and Cavern 2 (45..70)
        var min = new Chimera.Core.Voxels.ChunkCoord(-1, 2, -1);
        var max = new Chimera.Core.Voxels.ChunkCoord(1, 5, 1);
        world.GenerateCavernRegion(cavernGen, min, max);

        bool foundMudSilt = false;
        bool foundPlumpHelmet = false;

        for (int cy = 2; cy <= 5; cy++)
        {
            for (int cx = -1; cx <= 1; cx++)
            {
                for (int cz = -1; cz <= 1; cz++)
                {
                    if (!world.TryGetChunk(new Chimera.Core.Voxels.ChunkCoord(cx, cy, cz), out var chunk) || chunk == null)
                        continue;

                    for (int y = 0; y < 16; y++)
                    {
                        for (int z = 0; z < 16; z++)
                        {
                            for (int x = 0; x < 16; x++)
                            {
                                var v = chunk.GetVoxel(x, y, z);
                                if (!v.IsAir && v.CustomData.MudSilt != Chimera.Core.Voxels.MudSiltDepth.CleanBedrock)
                                {
                                    foundMudSilt = true;
                                }
                                if (v.Material == Chimera.Core.Macro.Materials.MaterialId.FloraPlumpHelmet)
                                {
                                    foundPlumpHelmet = true;
                                }
                            }
                        }
                    }
                }
            }
        }

        Assert.True(foundMudSilt, "Cavern floors must be naturally coated with subterranean mud silt.");
        Assert.True(foundPlumpHelmet, "Cavern 1 Spore Forest floors must sprout wild Plump Helmet mushroom crops.");
    }

    [Fact]
    public void AtmosphericWeather_PresentationSnapshot_ProjectsWeatherTypeAndAccumulation()
    {
        var cycle = new Chimera.Core.Ecology.Cycle.EnvironmentalHazardCycle(cycleDurationSeconds: 600);
        var weather = new Chimera.Core.Macro.Atmosphere.DfAtmosphericWeatherEngine(16, 16);

        ref var cell = ref weather.GetCell(8, 8);
        cell.Precipitation = Chimera.Core.Macro.Atmosphere.DfPrecipitationType.BloodRain;
        cell.PrecipitationIntensity = 0.85f;
        cell.SurfaceAccumulationMm = 12.5f;
        cell.EvilTaint = 0.90f;

        var env = Chimera.Core.Ecology.Agents.CreatureRenderProjector.ProjectEnvironment(cycle, weather, 8, 8);

        Assert.Equal((byte)Chimera.Core.Macro.Atmosphere.DfPrecipitationType.BloodRain, env.PrecipitationType);
        Assert.True(env.RainIntensity >= 0.80f);
        Assert.Equal(12.5f, env.SurfaceAccumulationMm);
        Assert.Equal(0.90f, env.EvilTaint);
    }

    [Fact]
    public void Voxel_CreateFluid_SetsFluidAndTransparentFlagsWithoutSolid()
    {
        var water = Chimera.Core.Voxels.Voxel.CreateFluid(Chimera.Core.Macro.Materials.MaterialId.LiquidWater);
        Assert.True(water.IsFluid);
        Assert.True(water.IsTransparent);
        Assert.False(water.IsSolid, "Fluids must not be flagged solid so swept AABB physics allows swimming.");
        Assert.False(water.IsAir);

        var magma = Chimera.Core.Voxels.Voxel.CreateFluid(Chimera.Core.Macro.Materials.MaterialId.LiquidMagma, temperatureK: 1450, bioluminescence: 200);
        Assert.True(magma.IsFluid);
        Assert.True(magma.IsEmissive);
        Assert.False(magma.IsSolid);
    }

    [Fact]
    public void VoxelWorld_CavernGeneration_GeneratesSunkenSeaWaterAndMagmaFlows()
    {
        var world = new Chimera.Core.Voxels.VoxelWorld();
        var cavernGen = new DfCavernStratigraphyGenerator(worldSeed: 1337UL);

        // Chunks from Y: 0 to Y: 4 cover world Y: 0 to 79 (Magma Sea at 0..15, Cavern 2 at 45..70)
        var min = new Chimera.Core.Voxels.ChunkCoord(-1, 0, -1);
        var max = new Chimera.Core.Voxels.ChunkCoord(1, 4, 1);
        world.GenerateCavernRegion(cavernGen, min, max);

        bool foundWater = false;
        bool foundMagma = false;

        for (int cy = 0; cy <= 4; cy++)
        {
            for (int cx = -1; cx <= 1; cx++)
            {
                for (int cz = -1; cz <= 1; cz++)
                {
                    if (!world.TryGetChunk(new Chimera.Core.Voxels.ChunkCoord(cx, cy, cz), out var chunk) || chunk == null)
                        continue;

                    for (int y = 0; y < 16; y++)
                    {
                        for (int z = 0; z < 16; z++)
                        {
                            for (int x = 0; x < 16; x++)
                            {
                                var v = chunk.GetVoxel(x, y, z);
                                if (v.Material == Chimera.Core.Macro.Materials.MaterialId.LiquidWater)
                                {
                                    foundWater = true;
                                }
                                if (v.Material == Chimera.Core.Macro.Materials.MaterialId.LiquidMagma)
                                {
                                    foundMagma = true;
                                }
                            }
                        }
                    }
                }
            }
        }

        Assert.True(foundWater, "Cavern 2 Sunken Sea must generate subterranean water fluid basins.");
        Assert.True(foundMagma, "Deep subterranean base (y <= 15) must generate molten magma reservoirs.");
    }

    [Fact]
    public void GreedyVoxelMesher_DualSurfaceMeshing_SeparatesFluidAndSolidQuads()
    {
        var chunk = new Chimera.Core.Voxels.VoxelChunk(new Chimera.Core.Voxels.ChunkCoord(0, 0, 0));
        // Place solid rock at (2, 2, 2)
        chunk.SetVoxel(2, 2, 2, Chimera.Core.Voxels.Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.RockLimestone));
        // Place fluid water at (5, 5, 5)
        chunk.SetVoxel(5, 5, 5, Chimera.Core.Voxels.Voxel.CreateFluid(Chimera.Core.Macro.Materials.MaterialId.LiquidWater));

        var mesher = new Chimera.Core.Voxels.GreedyVoxelMesher();
        var meshData = new Chimera.Core.Voxels.ChunkMeshData();
        mesher.GenerateMesh(chunk, meshData);

        // Solid rock must produce 6 solid quads
        Assert.Equal(6, meshData.QuadCount);
        // Fluid water must produce 6 fluid quads into the dedicated fluid buffer
        Assert.Equal(6, meshData.FluidQuadCount);
        Assert.Equal(24, meshData.FluidVertexCount);
        Assert.Equal(36, meshData.FluidIndexCount);
    }
}
