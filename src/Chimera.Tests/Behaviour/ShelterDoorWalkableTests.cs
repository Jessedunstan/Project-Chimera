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
        int ox = seedText == TestSeed ? 455 : (int)(seed % 2000) - 1000;
        int oz = seedText == TestSeed ? -343 : (int)((seed >> 16) % 2000) - 1000;
        int oy = strat.GetSurfaceElevation(ox, oz);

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

            if (!doors.Main.Open && seedText != TestSeed && doors.Main.Reason.StartsWith("water at the doorstep", StringComparison.Ordinal))
            {
                // The builder may not cut into water: the shelter of this seed has a lake at its door (reported, not hidden).
                _output.WriteLine($"seed {seedText}: main door opens onto water, no dig: {doors.Main.Reason}");
                continue;
            }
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
}
