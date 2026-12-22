using System;
using System.Numerics;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Macro.Geology;
using Chimera.Core.MathEngine;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.MacroGeometry;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Ecology;

/// <summary>
/// The den search from the White Lizard home of the integration proof run, (463, 58, -341), on the real generated
/// terrain of the TEST SEED, with the real shelter (VoxelShelterBuilder) where the game builds it.
/// </summary>
public sealed class DenAtTheTestSeedHomeTests
{
    private static readonly ulong Seed = WorldConfig.HashSeed("3249654f4f44954");
    private readonly ITestOutputHelper _output;
    public DenAtTheTestSeedHomeTests(ITestOutputHelper output) => _output = output;

    private static (VoxelWorld world, GeologicalStratigraphyGenerator strat, Vector3 spawn) Generate()
    {
        var strat = new GeologicalStratigraphyGenerator(Seed);
        var caverns = new DfCavernStratigraphyGenerator(worldSeed: Seed);
        var macro = new MacroGeometryVolumeGenerator(Seed);
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, Seed, SpawnPointResolver.DefaultSpawnRadiusMeters);
        int scx = ((int)MathF.Floor(spawn.X)) >> 4;
        int scy = ((int)MathF.Floor(spawn.Y)) >> 4;
        int scz = ((int)MathF.Floor(spawn.Z)) >> 4;
        var world = new VoxelWorld();
        for (int cx = scx - 2; cx <= scx + 2; cx++)
            for (int cy = scy - 2; cy <= scy + 1; cy++)
                for (int cz = scz - 2; cz <= scz + 2; cz++)
                    world.GenerateSingleChunk(strat, caverns, new ChunkCoord(cx, cy, cz), macro, null, -256, -256);
        return (world, strat, spawn);
    }

    [Fact]
    public void AtTheTestSeedSpawn_TheWhiteLizardHasNoDen_TheShelterDoorIsBuried()
    {
        var (world, strat, spawn) = Generate();
        var settings = NaturalDenSettings.FromBank(new ContinuousParameterBank());
        var (sx, sy, sz) = VoxelShelterBuilder.ChooseShelterOrigin(strat, (int)MathF.Floor(spawn.X), (int)MathF.Floor(spawn.Z));
        var home = new Vector3(sx + 8.0f, strat.GetSurfaceElevation(sx + 8, sz + 2) + 1.0f, sz + 2.0f);
        var finder = new NaturalDenFinder();

        bool terrainOnly = finder.TryFindDen(world, home, in settings, out Vector3 den1);
        _output.WriteLine($"Terrain only: found {terrainOnly} {den1}, {finder.LastVisitedCells} cells, started {finder.LastSearchStarted}, surface at home {strat.GetSurfaceElevation(sx + 8, sz + 2)}.");

        VoxelShelterBuilder.ConstructShelter(world, sx, sy, sz);
        bool withShelter = finder.TryFindDen(world, home, in settings, out Vector3 den2);
        _output.WriteLine($"With the shelter at ({sx}, {sy}, {sz}): found {withShelter} {den2}, {finder.LastVisitedCells} cells.");

        var shelterDen = new Vector3(sx + 2, sy + 1, sz + 2);
        var from = ZeroAllocPathfinderSteering.ResolveFootBlock(world, home);
        var to = ZeroAllocPathfinderSteering.ResolveFootBlock(world, shelterDen);
        var path = new VoxelPathfinder().FindPath(world, from, to);
        _output.WriteLine($"Path from {from} to the shelter den foot {to} (den {shelterDen}): {path.Success}.");
        for (int z = sz - 1; z <= sz + 7; z++)
        {
            var row = new System.Text.StringBuilder($"z {z}: ");
            for (int x = sx - 1; x <= sx + 5; x++)
            {
                int top = sy + 6;
                while (top > sy - 8 && !world.GetVoxel(x, top, z).IsSolid) top--;
                row.Append($"{top - sy,3}{(VoxelPathfinder.IsValidStandPosition(world, x, top, z) ? "s" : "-")} ");
            }
            _output.WriteLine(row.ToString());
        }

        // The rejection reasons of the standable cells within the radius around the home.
        int standable = 0, fluid = 0, noRoof = 0, builtRoof = 0, fewSides = 0;
        int hx = (int)from.X, hy = (int)from.Y, hz = (int)from.Z, r = settings.SearchRadius;
        for (int x = hx - r; x <= hx + r; x++)
            for (int z = hz - r; z <= hz + r; z++)
                for (int y = hy - r; y <= hy + r; y++)
                {
                    if (!VoxelPathfinder.IsValidStandPosition(world, x, y, z)) continue;
                    standable++;
                    if (world.GetVoxel(x, y, z).IsFluid || world.GetVoxel(x, y + 1, z).IsFluid || world.GetVoxel(x, y + 2, z).IsFluid) { fluid++; continue; }
                    bool roofed = false, built = false;
                    for (int k = 3; k <= settings.MaxRoofHeight + 1; k++)
                    {
                        var roof = world.GetVoxel(x, y + k, z);
                        if (!roof.IsSolid) continue;
                        roofed = true; built = roof.IsArchitectural; break;
                    }
                    if (!roofed) { noRoof++; continue; }
                    if (built) { builtRoof++; continue; }
                    if (!NaturalDenFinder.IsDenCell(world, x, y, z, in settings)) fewSides++;
                }
        int doorX = sx + 2, doorZ = sz + VoxelShelterBuilder.ShelterLength; // the cell outside the south doorway
        _output.WriteLine($"Outside the door ({doorX}, {doorZ}): y+1 {world.GetVoxel(doorX, sy + 1, doorZ).Material} solid {world.GetVoxel(doorX, sy + 1, doorZ).IsSolid}, y+2 {world.GetVoxel(doorX, sy + 2, doorZ).Material} solid {world.GetVoxel(doorX, sy + 2, doorZ).IsSolid}, y+3 solid {world.GetVoxel(doorX, sy + 3, doorZ).IsSolid}");
        foreach (int radius in new[] { 24, 32, 40, 48 })
        {
            var wide = new NaturalDenSettings(radius, settings.MaxRoofHeight, settings.MinEnclosedSides, 16384);
            bool ok = finder.TryFindDen(world, home, in wide, out Vector3 d);
            _output.WriteLine($"Radius {radius}: found {ok} {d} ({(ok ? Vector3.Distance(home, d) : 0):F1} m), {finder.LastVisitedCells} cells.");
        }
        _output.WriteLine($"Standable cells in the cube: {standable}; fluid {fluid}, no roof {noRoof}, built roof {builtRoof}, roofed but too few sides {fewSides}; settings radius {r}, roof {settings.MaxRoofHeight}, sides {settings.MinEnclosedSides}.");

        // The evidence of the integration proof failure (22:19): the walking search covers the whole reachable area (it is
        // not cut by the cell limit), the area is open ground, and the shelter's south doorway opens into natural rock.
        Assert.True(finder.LastSearchStarted);
        Assert.False(terrainOnly, "If a natural den is found here now, the proof can pass: update this test.");
        // Fixed (telemetry, VoxelShelterBuilder.DigDoorApproach): a stair cut outside the south doorway. The cell outside
        // the doorway is now free and the lizard home reaches the shelter den foot on foot.
        Assert.False(world.GetVoxel(doorX, sy + 1, doorZ).IsSolid, "The cell outside the shelter doorway must be free after the approach cut.");
        Assert.True(path.Success, "The shelter den foot must be reachable on foot from the lizard home.");
    }
}
