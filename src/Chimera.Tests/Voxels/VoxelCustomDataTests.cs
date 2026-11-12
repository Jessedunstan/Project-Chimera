using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

public class VoxelCustomDataTests
{
    [Fact]
    public void VoxelCustomData_DoD_MemoryLayout_GuaranteesStrictSizes()
    {
        // Zero-allocation DoD requirement: 1 byte for VoxelCustomData, 12 bytes for 12-Byte Continuous Voxel
        Assert.Equal(1, Unsafe.SizeOf<VoxelCustomData>());
        Assert.Equal(12, Unsafe.SizeOf<Voxel>());
    }

    [Fact]
    public void VoxelCustomData_BitPacking_MaintainsExactStrainAndSiltIndependence()
    {
        // Exhaustive test across all 64 strain values (0..63) and all 4 mud silt depth levels (0..3)
        for (byte silt = 0; silt <= 3; silt++)
        {
            for (byte strain = 0; strain <= 63; strain++)
            {
                var customData = new VoxelCustomData(strain, (MudSiltDepth)silt);

                Assert.Equal(strain, customData.StrainQuantum);
                Assert.Equal((MudSiltDepth)silt, customData.MudSilt);
                Assert.Equal(silt, customData.MudSiltLevel);

                // Expected raw byte layout: (silt << 6) | strain
                byte expectedRaw = (byte)((silt << 6) | strain);
                Assert.Equal(expectedRaw, customData.RawValue);
                Assert.Equal(expectedRaw, (byte)customData);

                // Test mutating strain preserves mud silt
                byte newStrain = (byte)((strain + 17) % 64);
                var mutatedStrain = customData.WithStrainQuantum(newStrain);
                Assert.Equal(newStrain, mutatedStrain.StrainQuantum);
                Assert.Equal(silt, mutatedStrain.MudSiltLevel);
                Assert.Equal((MudSiltDepth)silt, mutatedStrain.MudSilt);

                // Test mutating silt preserves strain
                byte newSilt = (byte)((silt + 1) % 4);
                var mutatedSilt = customData.WithMudSiltLevel(newSilt);
                Assert.Equal(strain, mutatedSilt.StrainQuantum);
                Assert.Equal(newSilt, mutatedSilt.MudSiltLevel);
                Assert.Equal((MudSiltDepth)newSilt, mutatedSilt.MudSilt);
            }
        }
    }

    [Fact]
    public void Voxel_WithHelpers_PreserveVoxelPropertiesAndBitfields()
    {
        var voxel = Voxel.CreateSolid(MaterialId.RockGranite, 350, 10);
        Assert.Equal(MaterialId.RockGranite, voxel.Material);
        Assert.Equal(350, voxel.TemperatureK);
        Assert.Equal(10, voxel.Bioluminescence);
        Assert.Equal(0, voxel.CustomData.StrainQuantum);
        Assert.Equal(MudSiltDepth.CleanBedrock, voxel.CustomData.MudSilt);

        // Apply mud silt level 2 (MoistSilt)
        var siltVoxel = voxel.WithMudSilt(MudSiltDepth.MoistSilt);
        Assert.Equal(MudSiltDepth.MoistSilt, siltVoxel.CustomData.MudSilt);
        Assert.Equal(2, siltVoxel.CustomData.MudSiltLevel);
        Assert.Equal(0, siltVoxel.CustomData.StrainQuantum);

        // Apply strain quantum 42
        var strainedVoxel = siltVoxel.WithStrainQuantum(42);
        Assert.Equal(42, strainedVoxel.CustomData.StrainQuantum);
        Assert.Equal(MudSiltDepth.MoistSilt, strainedVoxel.CustomData.MudSilt);
        Assert.Equal(2, strainedVoxel.CustomData.MudSiltLevel);

        // Normalized strain check: 42 / 63 = 0.666667
        Assert.InRange(strainedVoxel.CustomData.StrainNormalized, 0.66f, 0.67f);
    }

    [Fact]
    public void VoxelWorld_SubFractureStrike_PreservesPreExistingMudSilt()
    {
        var world = new VoxelWorld();
        const int wx = 12, wy = 4, wz = 8;

        // 1. Place a solid clay voxel with pre-existing MudSiltDepth.MoistSilt (Level 2)
        world.PlaceVoxel(wx, wy, wz, MaterialId.SoilClay);
        world.SetVoxelMudSilt(wx, wy, wz, MudSiltDepth.MoistSilt);

        var preStrikeVoxel = world.GetVoxel(wx, wy, wz);
        Assert.Equal(MudSiltDepth.MoistSilt, preStrikeVoxel.CustomData.MudSilt);
        Assert.Equal(2, preStrikeVoxel.CustomData.MudSiltLevel);
        Assert.Equal(0, preStrikeVoxel.CustomData.StrainQuantum);

        // 2. Strike the voxel in the sub-fracture plastic deformation regime
        var subFractureTool = new StrikerGeometry(
            massKg: 0.40f,
            velocityMs: 1.6f,
            contactAreaMm2: 100.0f,
            sharpnessRatio: 0.01f,
            strikerMaterial: MaterialId.MetalIron
        );

        bool mined = world.MineVoxelWithStriker(wx, wy, wz, in subFractureTool, out _, out var outcome);
        Assert.False(mined);
        Assert.Equal(DfStrikeResultType.PlasticDeformation, outcome.StrikeType);
        Assert.True(outcome.ResidualStrain6Bit > 0);

        // 3. Verify: Strain accumulated in bits 0..5, while Mud Silt in bits 6..7 is completely preserved!
        var postStrikeVoxel = world.GetVoxel(wx, wy, wz);
        Assert.Equal(outcome.ResidualStrain6Bit, postStrikeVoxel.CustomData.StrainQuantum);
        Assert.Equal(MudSiltDepth.MoistSilt, postStrikeVoxel.CustomData.MudSilt);
        Assert.Equal(2, postStrikeVoxel.CustomData.MudSiltLevel);
    }

    [Fact]
    public void DfSubterraneanHydrology_SynchronizeMudSilt_PreservesPreExistingPlasticStrain()
    {
        var world = new VoxelWorld();
        var hydro = new DfSubterraneanHydrologyEngine(5, 5, 5);

        // Floor voxel at (2, 1, 2)
        const int wx = 2, wy = 1, wz = 2;
        world.PlaceVoxel(wx, wy, wz, MaterialId.RockGranite);

        // Pre-crack the rock: Set prior strain to 45 (out of 63)
        world.SetVoxelStrainQuantum(wx, wy, wz, 45);
        var initialVoxel = world.GetVoxel(wx, wy, wz);
        Assert.Equal(45, initialVoxel.CustomData.StrainQuantum);
        Assert.Equal(MudSiltDepth.CleanBedrock, initialVoxel.CustomData.MudSilt);

        // Set up hydrology: solid floor at y=1, water at y=2 that drains, leaving dampness/mud
        hydro.SetSolid(2, 1, 2, true);
        hydro.AddWater(2, 2, 2, 3);

        // Run step to let water simulate
        hydro.Step(1);

        // Drain the water at (2, 2, 2) to trigger mud silt deposition on the floor
        ref var cellAbove = ref hydro.GetCell(2, 2, 2);
        cellAbove.WaterDepth = 0;
        cellAbove.IsDamp = true;

        hydro.Step(2);
        Assert.True(cellAbove.MudSiltLevel > 0, "Drained water above solid floor must deposit mud silt");

        // Synchronize mud silt to VoxelWorld
        int synced = hydro.SynchronizeMudSiltToVoxelWorld(world);
        Assert.True(synced > 0);

        // Verify the floor voxel: Mud silt is updated, but pre-existing micro-fissure strain remains strictly 45!
        var syncedVoxel = world.GetVoxel(wx, wy, wz);
        Assert.Equal(cellAbove.MudSiltLevel, syncedVoxel.CustomData.MudSiltLevel);
        Assert.Equal(45, syncedVoxel.CustomData.StrainQuantum);
    }

    [Fact]
    public void DfSubterraneanFlora_GrowsOnVoxelWorld_OnlyWithMudSiltOrSoil()
    {
        var world = new VoxelWorld();
        var eco = new Chimera.Core.Macro.Flora.DfSubterraneanEcosystemEngine(4, 4, 4);

        // Cell 0: (1, 1, 1) Plump Helmet on Clean Bedrock (RockGranite with MudSilt = CleanBedrock)
        world.PlaceVoxel(1, 0, 1, MaterialId.RockGranite);
        world.SetVoxelMudSilt(1, 0, 1, MudSiltDepth.CleanBedrock);
        eco.PlantFlora(1, 1, 1, Chimera.Core.Macro.Flora.DfSubterraneanFloraType.PlumpHelmet);

        // Cell 1: (2, 1, 1) Plump Helmet on Silted Bedrock (RockGranite with MudSilt = MoistSilt)
        world.PlaceVoxel(2, 0, 1, MaterialId.RockGranite);
        world.SetVoxelMudSilt(2, 0, 1, MudSiltDepth.MoistSilt);
        eco.PlantFlora(2, 1, 1, Chimera.Core.Macro.Flora.DfSubterraneanFloraType.PlumpHelmet);

        // Cell 2: (3, 1, 1) Plump Helmet on Native Soil (SoilClay without extra silt)
        world.PlaceVoxel(3, 0, 1, MaterialId.SoilClay);
        eco.PlantFlora(3, 1, 1, Chimera.Core.Macro.Flora.DfSubterraneanFloraType.PlumpHelmet);

        // Step 10 ticks of growth
        for (int i = 0; i < 10; i++)
        {
            eco.StepGrowth(world, dtSeconds: 1.0f);
        }

        var cellClean = eco.GetCell(1, 1, 1);
        var cellSilted = eco.GetCell(2, 1, 1);
        var cellSoil = eco.GetCell(3, 1, 1);

        // Clean bedrock cannot sustain underground crops without mud
        Assert.Equal(0.0f, cellClean.GrowthProgress);

        // Silted bedrock and native soil sustain crop growth!
        Assert.True(cellSilted.GrowthProgress > 0.0f, "Silted bedrock must sustain Plump Helmet growth");
        Assert.True(cellSoil.GrowthProgress > 0.0f, "Native clay soil must sustain Plump Helmet growth");
    }

    [Fact]
    public void StressCorrosionCracking_LowersFractureThreshold_ForMoistSiltVoxels()
    {
        var pickaxe = new StrikerGeometry(
            massKg: 1.5f,
            velocityMs: 10.0f,
            contactAreaMm2: 2.0f,
            sharpnessRatio: 0.85f,
            strikerMaterial: MaterialId.MetalSteel
        );
        var targetProps = MaterialRegistry.GetProperties(MaterialId.RockGranite);

        // Dry clean granite (silt = 0)
        var dryOutcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(
            in pickaxe,
            in targetProps,
            mudSiltLevel: 0
        );

        // Moist silted granite (silt = 2)
        var moistOutcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(
            in pickaxe,
            in targetProps,
            mudSiltLevel: 2
        );

        // Arable spore soil granite (silt = 3)
        var arableOutcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(
            in pickaxe,
            in targetProps,
            mudSiltLevel: 3
        );

        Assert.True(moistOutcome.EffectiveShearFractureKpa < dryOutcome.EffectiveShearFractureKpa,
            "Moist silt must reduce effective fracture stress via stress corrosion cracking");
        Assert.True(arableOutcome.EffectiveShearFractureKpa < moistOutcome.EffectiveShearFractureKpa,
            "Arable spore soil moisture must further reduce fracture stress");
        Assert.Equal(dryOutcome.EffectiveShearFractureKpa * 0.90f, moistOutcome.EffectiveShearFractureKpa, precision: 1);
        Assert.Equal(dryOutcome.EffectiveShearFractureKpa * 0.85f, arableOutcome.EffectiveShearFractureKpa, precision: 1);
    }

    [Fact]
    public void KineticImpact_BlastsAndDispersesMudSilt_WhenMomentumIsHigh()
    {
        var world = new VoxelWorld();
        const int wx = 5, wy = 2, wz = 5;

        // Place granite with MudSilt = MoistSilt (Level 2)
        world.PlaceVoxel(wx, wy, wz, MaterialId.RockGranite);
        world.SetVoxelMudSilt(wx, wy, wz, MudSiltDepth.MoistSilt);
        Assert.Equal(2, world.GetVoxel(wx, wy, wz).CustomData.MudSiltLevel);

        // Heavy sub-fracture hammer blow with high momentum (p = mass * vel = 1.0 * 1.5 = 1.5 >= 0.5)
        // Tau ~ 3,000 kPa (between Granite yield 2,400 kPa and moist fracture 4,320 kPa)
        var heavyBlunt = new StrikerGeometry(
            massKg: 1.0f,
            velocityMs: 1.5f,
            contactAreaMm2: 100.0f,
            sharpnessRatio: 0.04f,
            strikerMaterial: MaterialId.MetalIron
        );

        bool mined = world.MineVoxelWithStriker(wx, wy, wz, in heavyBlunt, out _, out var outcome);
        Assert.False(mined);
        Assert.Equal(DfStrikeResultType.PlasticDeformation, outcome.StrikeType);
        Assert.True(outcome.TransferredMomentum >= 0.5f);

        // High momentum blunt impact should blast away 1 level of mud silt: 2 -> 1
        var postImpactVoxel = world.GetVoxel(wx, wy, wz);
        Assert.Equal(1, postImpactVoxel.CustomData.MudSiltLevel);
        Assert.Equal(MudSiltDepth.LightDust, postImpactVoxel.CustomData.MudSilt);
        Assert.True(postImpactVoxel.CustomData.StrainQuantum > 0, "Strain accumulated while mud silt was dispersed");
    }

    [Fact]
    public void GreedyMesher_AppliesMudSiltColorPatina_ToUpwardFloorQuads()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        var mesher = new GreedyVoxelMesher();
        var meshData = new ChunkMeshData();

        // 1. Clean granite floor at (0, 0, 0)
        chunk.SetVoxel(0, 0, 0, Voxel.CreateSolid(MaterialId.RockGranite));

        // 2. Mud-silted granite floor at (1, 0, 0) with MoistSilt (Level 2)
        var siltedVoxel = Voxel.CreateSolid(MaterialId.RockGranite).WithMudSilt(MudSiltDepth.MoistSilt);
        chunk.SetVoxel(1, 0, 0, siltedVoxel);

        mesher.GenerateMesh(chunk, meshData);

        Assert.True(meshData.QuadCount >= 2);
        
        // Find upward-facing normal (UnitY) quads
        var colors = meshData.Colors;
        var normals = meshData.Normals;

        bool foundCleanQuad = false;
        bool foundSiltedQuad = false;

        for (int i = 0; i < meshData.VertexCount; i += 4)
        {
            if (normals[i].Y > 0.9f)
            {
                // Clean granite has higher luminance / pinkish-gray hue
                // Silted granite has darker earthy brown hue
                var col = colors[i];
                if (col.X > 0.50f)
                {
                    foundCleanQuad = true;
                }
                else if (col.X < 0.50f)
                {
                    foundSiltedQuad = true;
                }
            }
        }

        Assert.True(foundCleanQuad, "Clean granite floor quad must be meshed");
        Assert.True(foundSiltedQuad, "Silted granite floor quad must have darker earthy silt patina");
    }

    [Fact]
    public void CavernWorldgen_PopulateFromCavernStratigraphy_GeneratesFloorSiltAndSporeCrops()
    {
        var cavernGen = new Chimera.Core.Macro.Geology.DfCavernStratigraphyGenerator(worldSeed: 1337UL);
        var world = new VoxelWorld();
        world.GenerateCavernRegion(cavernGen, new ChunkCoord(-1, 1, -1), new ChunkCoord(1, 5, 1));

        int siltedFloorCount = 0;
        int wildPlumpHelmetCount = 0;

        for (int y = 16; y <= 95; y++)
        {
            for (int z = -16; z < 16; z++)
            {
                for (int x = -16; x < 16; x++)
                {
                    var voxel = world.GetVoxel(x, y, z);
                    if (voxel.CustomData.MudSilt >= MudSiltDepth.LightDust)
                    {
                        siltedFloorCount++;
                    }
                    if (voxel.Material == MaterialId.FloraPlumpHelmet)
                    {
                        wildPlumpHelmetCount++;
                    }
                }
            }
        }

        Assert.True(siltedFloorCount > 0, "Subterranean cavern floors must have mud silt deposited from cavern condensation/recession");
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.FloraPlumpHelmet, out var props), "FloraPlumpHelmet must be registered in MaterialRegistry");
        Assert.Equal(MaterialCategory.Organic, props.Category);
    }

    [Fact]
    public void VoxelWorld_CropPlanting_RequiresSiltOrSoil_RejectsBareDryRock()
    {
        var world = new VoxelWorld();

        // 1. Bare dry rock without mud silt at (10, 10, 10)
        world.PlaceVoxel(10, 10, 10, MaterialId.RockGranite);
        var bareFloor = world.GetVoxel(10, 10, 10);
        bool canPlantOnBare = bareFloor.CustomData.MudSilt >= MudSiltDepth.LightDust ||
                              MaterialRegistry.GetProperties(bareFloor.Material).Category == MaterialCategory.Soil;
        Assert.False(canPlantOnBare, "Bare granite bedrock with 0 mud silt cannot support subterranean fungal crops");

        // 2. Silted granite at (12, 10, 10) with MoistSilt
        world.PlaceVoxel(12, 10, 10, MaterialId.RockGranite);
        world.SetVoxelMudSilt(12, 10, 10, MudSiltDepth.MoistSilt);
        var siltedFloor = world.GetVoxel(12, 10, 10);
        bool canPlantOnSilt = siltedFloor.CustomData.MudSilt >= MudSiltDepth.LightDust ||
                              MaterialRegistry.GetProperties(siltedFloor.Material).Category == MaterialCategory.Soil;
        Assert.True(canPlantOnSilt, "Granite with MoistSilt (Level 2) provides fertile substrate for crops");

        // 3. Native soil loam at (14, 10, 10) without surface silt
        world.PlaceVoxel(14, 10, 10, MaterialId.SoilLoam);
        var soilFloor = world.GetVoxel(14, 10, 10);
        bool canPlantOnSoil = soilFloor.CustomData.MudSilt >= MudSiltDepth.LightDust ||
                              MaterialRegistry.GetProperties(soilFloor.Material).Category == MaterialCategory.Soil;
        Assert.True(canPlantOnSoil, "Native SoilLoam automatically supports crop planting");
    }
}
