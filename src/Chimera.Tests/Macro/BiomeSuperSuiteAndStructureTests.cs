using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structures;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class BiomeSuperSuiteAndStructureTests
{
    private const ulong TestSeed = 1337UL;

    [Fact]
    public void BiomeRegistry_ContainsAll24Biomes_WithValidMaterials()
    {
        BiomeId[] allBiomes = Enum.GetValues<BiomeId>();
        Assert.True(allBiomes.Length >= 24, $"Expected >= 24 biomes, got {allBiomes.Length}");

        foreach (BiomeId id in allBiomes)
        {
            if (id == BiomeId.None) continue;

            ref readonly var def = ref BiomeRegistry.Get(id);
            Assert.Equal(id, def.Id);
            Assert.False(string.IsNullOrWhiteSpace(def.Name), $"Biome {id} missing name.");
            Assert.NotEqual(MaterialId.None, def.DominantRockMaterial);
        }
    }

    [Fact]
    public void ContinuousBiomeBlender_ZeroAllocations_AndDeterministic()
    {
        // Pre-warm static class constructors
        ContinuousBiomeBlender.SampleClimate(TestSeed, 0, 0);
        ContinuousBiomeBlender.GetBiomeAt(TestSeed, 0, 0);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        var climateA = ContinuousBiomeBlender.SampleClimate(TestSeed, 120, -340);
        var climateB = ContinuousBiomeBlender.SampleClimate(TestSeed, 120, -340);
        var biome = ContinuousBiomeBlender.GetBiomeAt(TestSeed, 120, -340);

        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

        Assert.Equal(0, allocDelta);
        Assert.Equal(climateA.Temperature, climateB.Temperature);
        Assert.Equal(climateA.Moisture, climateB.Moisture);
        Assert.Equal(climateA.Continentalness, climateB.Continentalness);
        Assert.Equal(climateA.Erosion, climateB.Erosion);
        Assert.Equal(climateA.Weirdness, climateB.Weirdness);
        Assert.NotEqual(BiomeId.None, biome);
    }

    [Fact]
    public void PandoraFloatingIslands_AltitudeEnvelope_RestrictedToSkyElevations()
    {
        // Must never form floating islands below Y=125 or above Y=215
        bool belowSky = ContinuousBiomeBlender.IsFloatingIslandCell(TestSeed, 100, 100, 100, out _, out _);
        bool aboveSky = ContinuousBiomeBlender.IsFloatingIslandCell(TestSeed, 100, 230, 100, out _, out _);

        Assert.False(belowSky, "Floating islands must not spawn below sky altitude Y=125.");
        Assert.False(aboveSky, "Floating islands must not spawn above stratosphere Y=215.");
    }

    [Fact]
    public void ProceduralStructure_GiantRedwoodTree_GeneratesHollowCoreAndClimbingVines()
    {
        var world = new VoxelWorld();
        int originX = 50;
        int originZ = 50;
        int surfaceY = 60;
        int treeHeight = 80;

        ProceduralStructurePlacer.GenerateGiantRedwoodTree(world, originX, surfaceY, originZ, treeHeight);

        // 1. Trunk top height reached
        var topBlock = world.GetVoxel(originX, surfaceY + treeHeight - 1, originZ);
        Assert.False(topBlock.IsAir, "Tree must reach specified height.");

        // 2. Trunk outer bark is WoodRedwood
        var outerBark = world.GetVoxel(originX + 3, surfaceY + 10, originZ);
        Assert.Equal(MaterialId.WoodRedwood, outerBark.Material);

        // 3. Hollow core contains climbing FloraVine
        bool foundVines = false;
        for (int y = surfaceY; y < surfaceY + 20; y++)
        {
            var center = world.GetVoxel(originX, y, originZ);
            var inner1 = world.GetVoxel(originX + 1, y, originZ);
            if (center.Material == MaterialId.FloraVine || inner1.Material == MaterialId.FloraVine)
            {
                foundVines = true;
                break;
            }
        }
        Assert.True(foundVines, "Giant Redwood hollow core must contain climbing vines for avatar ascent.");

        // 4. Canopy contains foliage leaves
        bool foundLeaves = false;
        for (int dx = -10; dx <= 10; dx++)
        {
            for (int dy = 35; dy <= treeHeight + 5; dy++)
            {
                if (world.GetVoxel(originX + dx, surfaceY + dy, originZ).Material == MaterialId.FloraLeaves)
                {
                    foundLeaves = true;
                    break;
                }
            }
            if (foundLeaves) break;
        }
        Assert.True(foundLeaves, "Giant Redwood must possess volumetric canopy leaves (FloraLeaves).");
    }

    [Fact]
    public void ProceduralStructure_TroglodyteBurrow_EnforcesInvertedUBendSiphonAirTrap()
    {
        var world = new VoxelWorld();
        int cx = 20;
        int cy = -5;
        int cz = 20;

        ProceduralStructurePlacer.GenerateTroglodyteSiphonBurrow(world, cx, cy, cz);

        // Siphon trap: entrance level (cy) is air, dips down to cy-2 (trap bottom), then rises to cy (living room)
        var entrance = world.GetVoxel(cx, cy, cz);
        var trapBottom = world.GetVoxel(cx, cy - 2, cz + 2);
        var livingRoom = world.GetVoxel(cx, cy + 1, cz + 7);

        Assert.True(entrance.IsAir, "Burrow entrance must be excavated.");
        Assert.True(trapBottom.IsAir, "Inverted U-bend siphon low-point must be excavated.");
        Assert.True(livingRoom.IsAir, "Elevated living dome must be open air.");

        // Living room floor has Plump Helmets
        var cropA = world.GetVoxel(cx - 1, cy, cz + 8);
        var cropB = world.GetVoxel(cx + 1, cy, cz + 8);
        Assert.Equal(MaterialId.FloraPlumpHelmet, cropA.Material);
        Assert.Equal(MaterialId.FloraPlumpHelmet, cropB.Material);
    }

    [Fact]
    public void ProceduralStructure_DwarvenFortress_GeneratesGraniteWallsAndForgeHearth()
    {
        var world = new VoxelWorld();
        int cx = 0;
        int surfaceY = 64;
        int cz = 0;

        ProceduralStructurePlacer.GenerateDwarvenFortress(world, cx, surfaceY, cz);

        // Outer granite battlements
        var wall = world.GetVoxel(cx + 6, surfaceY + 2, cz);
        Assert.Equal(MaterialId.RockGranite, wall.Material);

        // Center forge hearth (Obsidian + Magma + Chimney + Iron Anvil)
        var hearth = world.GetVoxel(cx, surfaceY + 1, cz);
        var magma = world.GetVoxel(cx, surfaceY + 2, cz);
        var anvil = world.GetVoxel(cx + 2, surfaceY + 1, cz);

        Assert.Equal(MaterialId.RockObsidian, hearth.Material);
        Assert.Equal(MaterialId.LiquidMagma, magma.Material);
        Assert.Equal(MaterialId.MetalIron, anvil.Material);
    }
}
