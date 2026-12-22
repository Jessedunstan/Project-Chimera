using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.MacroGeometry;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Behaviour;

/// <summary>
/// The shelter doors on real generated terrain. Found by Ecology (DenAtTheTestSeedHomeTests): at the TEST SEED start
/// the terrain south of the shelter is 3-4 blocks above the floor, so the south doorway opened into rock.
/// </summary>
public sealed class ShelterDoorWalkableTests
{
    private const string TestSeed = "3249654f4f44954";
    private readonly ITestOutputHelper _output;
    public ShelterDoorWalkableTests(ITestOutputHelper output) => _output = output;

    /// <summary>The real terrain around the origin, then the real shelter. TEST SEED: the shelter cell of MainWorld.Startup.cs.</summary>
    private static (VoxelWorld World, int Ox, int Oy, int Oz, VoxelShelterBuilder.ShelterDoorReport Doors) BuildOnRealTerrain(string seedText)
    {
        ulong seed = WorldConfig.HashSeed(seedText);
        var strat = new GeologicalStratigraphyGenerator(seed);
        var caverns = new DfCavernStratigraphyGenerator(worldSeed: seed);
        var macro = new MacroGeometryVolumeGenerator(seed);
        // The real start flow (MainWorld.Startup.cs): the start position, then the shelter site chosen near it.
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, seed, SpawnPointResolver.DefaultSpawnRadiusMeters);
        var (ox, oy, oz) = VoxelShelterBuilder.ChooseShelterOrigin(strat, (int)MathF.Floor(spawn.X), (int)MathF.Floor(spawn.Z));

        var world = new VoxelWorld();
        for (int cx = (ox >> 4) - 2; cx <= (ox >> 4) + 2; cx++)
            for (int cy = (oy >> 4) - 1; cy <= (oy >> 4) + 1; cy++)
                for (int cz = (oz >> 4) - 1; cz <= (oz >> 4) + 2; cz++)
                    world.GenerateSingleChunk(strat, caverns, new ChunkCoord(cx, cy, cz), macro, null, -256, -256);
        var doors = VoxelShelterBuilder.ConstructShelter(world, ox, oy, oz);
        return (world, ox, oy, oz, doors);
    }

    private static bool NextToWater(VoxelWorld w, int x, int y, int z) =>
        w.GetVoxel(x + 1, y, z).IsFluid || w.GetVoxel(x - 1, y, z).IsFluid || w.GetVoxel(x, y + 1, z).IsFluid ||
        w.GetVoxel(x, y - 1, z).IsFluid || w.GetVoxel(x, y, z + 1).IsFluid || w.GetVoxel(x, y, z - 1).IsFluid;

    [Fact]
    public void TheMainShelterDoor_HasAWalkablePathToOpenGround_ForTheTestSeedAnd10OtherSeeds()
    {
        foreach (string seedText in ShelterWaterworksBehaviourTests.Seeds)
        {
            var (world, ox, oy, oz, doors) = BuildOnRealTerrain(seedText);
            _output.WriteLine($"seed {seedText} at ({ox}, {oy}, {oz}): main {doors.Main.Open} ({doors.Main.Reason}, {doors.Main.DugCells.Count} cells dug), " +
                              $"brewery {doors.Brewery.Open} ({doors.Brewery.Reason}, {doors.Brewery.DugCells.Count} cells dug)");

            // The shelter site is chosen so that the main door opens (RainWorldRefuge: the default site's cut was longer than 12 cells).
            Assert.True(doors.Main.Open, $"seed {seedText}: the main door stays closed: {doors.Main.Reason}");
            var outside = doors.Main.OutsideFoot;
            Assert.True(VoxelPathfinder.IsValidStandPosition(world, outside.X, outside.Y, outside.Z),
                $"seed {seedText}: the first open cell outside the door {outside} has no floor or no 2 cells of head room");

            Vector3 from = ZeroAllocPathfinderSteering.ResolveFootBlock(world, new Vector3(outside.X, outside.Y + 1, outside.Z));
            Vector3 to = ZeroAllocPathfinderSteering.ResolveFootBlock(world, new Vector3(ox + 2, oy + 1, oz + 2));
            Assert.True(new VoxelPathfinder().FindPath(world, from, to).Success,
                $"seed {seedText}: no walkable path from outside the main door {from} to the shelter floor centre {to}");

            foreach (var c in doors.Main.DugCells.Concat(doors.Brewery.DugCells))
            {
                Assert.False(NextToWater(world, c.X, c.Y, c.Z), $"seed {seedText}: the dug cell {c} is next to water: the cut could drain the canal or the dam");
            }
        }
    }

    [Fact]
    public void TheBreweryWingFloorCentre_IsReachableOnFoot_ThroughTheInsideDoorway_ForTheTestSeedAnd10OtherSeeds()
    {
        // Before the inside doorway: the south brewery doorway was CLOSED on 4 of 11 seeds (the dam footprint, a drop), and even
        // where it was open, the wall above it stopped the step up onto the bed inside: no seed reached the wing floor.
        var failures = new List<string>();
        foreach (string seedText in ShelterWaterworksBehaviourTests.Seeds)
        {
            var (world, ox, oy, oz, doors) = BuildOnRealTerrain(seedText);
            var pathfinder = new VoxelPathfinder();
            Vector3 wing = ZeroAllocPathfinderSteering.ResolveFootBlock(world, new Vector3(ox - 2, oy + 1, oz + 2));
            Vector3 room = ZeroAllocPathfinderSteering.ResolveFootBlock(world, new Vector3(ox + 2, oy + 1, oz + 2));
            if (!pathfinder.FindPath(world, room, wing).Success)
            {
                failures.Add($"seed {seedText}: no path from the main room floor centre {room} to the brewery wing floor centre {wing}");
            }
            if (doors.Main.Open)
            {
                var outside = doors.Main.OutsideFoot;
                Vector3 from = ZeroAllocPathfinderSteering.ResolveFootBlock(world, new Vector3(outside.X, outside.Y + 1, outside.Z));
                if (!pathfinder.FindPath(world, from, wing).Success)
                {
                    failures.Add($"seed {seedText}: no path from outside the main door {from} to the brewery wing floor centre {wing}");
                }
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Fact]
    public void TheBreweryDoor_IsOpenWithAPath_OrClosedForANamedReason()
    {
        // The brewery doorway (originX - 2) opens toward the dam footprint (damX .. damX + 4): the dig may not cut it.
        foreach (string seedText in ShelterWaterworksBehaviourTests.Seeds)
        {
            var (world, ox, oy, oz, doors) = BuildOnRealTerrain(seedText);
            if (!doors.Brewery.Open)
            {
                Assert.False(string.IsNullOrEmpty(doors.Brewery.Reason));
                continue;
            }
            var outside = doors.Brewery.OutsideFoot;
            Vector3 from = ZeroAllocPathfinderSteering.ResolveFootBlock(world, new Vector3(outside.X, outside.Y + 1, outside.Z));
            // The doorway cell, not the wing centre: the wing's own flora bed fills the cells inside the door (a separate finding).
            Vector3 to = ZeroAllocPathfinderSteering.ResolveFootBlock(world, new Vector3(ox - 2, oy + 1, oz + 4));
            Assert.True(new VoxelPathfinder().FindPath(world, from, to).Success, $"seed {seedText}: the brewery door reports open, but no path reaches the doorway");
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void DoorFacingTwoOrThreeMeterDrop_BuildsWalkableStoneRamp_AndReportsOpen(int dropMeters)
    {
        var world = new VoxelWorld();
        const int ox = 32;
        const int oy = 20;
        const int oz = 32;

        // Solid terrain shelf under the shelter, dropping by 2m or 3m immediately south of the south wall.
        for (int x = ox - 12; x <= ox + 12; x++)
        {
            for (int z = oz - 6; z <= oz + 16; z++)
            {
                int topY = z <= oz + VoxelShelterBuilder.ShelterLength - 1 ? oy : oy - dropMeters;
                for (int y = oy - 6; y <= topY; y++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam));
                }
            }
        }

        // Test DigDoorApproach directly (e.g. brewery-style door outside waterworks bounds) AND full ConstructShelter main door.
        var noOverlapWaterworks = new VoxelShelterBuilder.ShelterWaterworksLayout(
            SurfaceY: oy, SluiceGateX: ox - 30, SluiceGateZ: oz + 30,
            DamX: ox - 30, DamZ: oz + 30, FarmX: ox - 30, FarmZ: oz + 30,
            WaterwheelX: ox - 30, WaterwheelZ: oz + 30);

        // Place a shelter floor & doorway cell at (ox - 2, oy, oz + 4) with 2 free cells above.
        world.SetVoxel(ox - 2, oy, oz + 4, Voxel.CreateArchitectural(Chimera.Core.Macro.Materials.MaterialId.RockLimestone));
        world.SetVoxel(ox - 2, oy + 1, oz + 4, Voxel.Air);
        world.SetVoxel(ox - 2, oy + 2, oz + 4, Voxel.Air);

        var approach = VoxelShelterBuilder.DigDoorApproach(world, ox - 2, oy, oz + 4, noOverlapWaterworks);
        Assert.True(approach.Open, $"Drop of {dropMeters}m should build a ramp and open: {approach.Reason}");
        Assert.Equal(oy - dropMeters, approach.OutsideFoot.Y);

        // Verify the first ramp step outside the door is real architectural Limestone.
        Voxel step1 = world.GetVoxel(ox - 2, oy - 1, oz + 5);
        Assert.True(step1.IsSolid && step1.IsArchitectural);
        Assert.Equal(Chimera.Core.Macro.Materials.MaterialId.RockLimestone, step1.Material);

        // Verify bidirectional walkability via VoxelPathfinder (down to OutsideFoot and back up to the doorway).
        var pathfinder = new VoxelPathfinder();
        var doorFoot = new Vector3(ox - 2, oy, oz + 4);
        var outsideFoot = new Vector3(approach.OutsideFoot.X, approach.OutsideFoot.Y, approach.OutsideFoot.Z);
        Assert.True(pathfinder.FindPath(world, doorFoot, outsideFoot).Success, $"No path down {dropMeters}m ramp.");
        Assert.True(pathfinder.FindPath(world, outsideFoot, doorFoot).Success, $"No path back up {dropMeters}m ramp.");
    }

    [Fact]
    public void DoorFacingDeepCliffWaterOrWaterworks_DoesNotBuildRamp_AndReportsClosed()
    {
        // 1. Deep 6m cliff (> 3 steps / max support depth)
        var cliffWorld = new VoxelWorld();
        for (int z = 0; z <= 20; z++)
        {
            int topY = z <= 10 ? 20 : 14;
            for (int y = 10; y <= topY; y++)
                cliffWorld.SetVoxel(10, y, z, Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam));
        }
        var farWaterworks = new VoxelShelterBuilder.ShelterWaterworksLayout(20, -50, -50, -50, -50, -50, -50, -50, -50);
        var cliffResult = VoxelShelterBuilder.DigDoorApproach(cliffWorld, 10, 20, 10, farWaterworks);
        Assert.False(cliffResult.Open);
        Assert.True(cliffWorld.GetVoxel(10, 19, 11).IsAir, "Failed ramp must leave zero blocks behind.");

        // 2. Drop into water
        var waterWorld = new VoxelWorld();
        for (int z = 0; z <= 20; z++)
        {
            int topY = z <= 10 ? 20 : 18;
            for (int y = 14; y <= topY; y++)
                waterWorld.SetVoxel(10, y, z, Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam));
        }
        waterWorld.SetVoxel(10, 19, 11, Voxel.CreateFluid(Chimera.Core.Macro.Materials.MaterialId.LiquidWater, 293, fluidDepth: 7));
        var waterResult = VoxelShelterBuilder.DigDoorApproach(waterWorld, 10, 20, 10, farWaterworks);
        Assert.False(waterResult.Open);
        Assert.True(waterWorld.GetVoxel(10, 19, 11).IsFluid);

        // 3. Drop overlapping waterworks footprint
        var wwWorld = new VoxelWorld();
        for (int z = 0; z <= 20; z++)
        {
            int topY = z <= 10 ? 20 : 18;
            for (int y = 14; y <= topY; y++)
                wwWorld.SetVoxel(10, y, z, Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam));
        }
        var overlappingWaterworks = new VoxelShelterBuilder.ShelterWaterworksLayout(20, 10, 11, -50, -50, -50, -50, -50, -50);
        var wwResult = VoxelShelterBuilder.DigDoorApproach(wwWorld, 10, 20, 10, overlappingWaterworks);
        Assert.False(wwResult.Open);
        Assert.True(wwWorld.GetVoxel(10, 19, 11).IsAir);
    }
}
