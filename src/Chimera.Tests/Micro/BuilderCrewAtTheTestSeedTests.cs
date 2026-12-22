using System;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.MacroGeometry;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Micro;

/// <summary>
/// The builder crew and water at the stockpile. Found by the scaffold proof run of the merged build: on the TEST SEED
/// the stockpile landmark (shelter + (18, 0, -4)) is at the bottom of a pond 2 blocks deep. The builders mustered
/// under water; the pathfinder walks on the top of a fluid, so no builder found a path back, and all 7 stayed
/// "returning" after their first trip (site 14/336).
/// </summary>
public sealed class BuilderCrewAtTheTestSeedTests
{
    private static readonly ulong Seed = WorldConfig.HashSeed("3249654f4f44954");
    private const int FloorY = 10;
    private readonly ITestOutputHelper _output;
    public BuilderCrewAtTheTestSeedTests(ITestOutputHelper output) => _output = output;

    private static bool InFluid(VoxelWorld world, Vector3 feet)
    {
        int x = (int)MathF.Floor(feet.X), y = (int)MathF.Floor(feet.Y), z = (int)MathF.Floor(feet.Z);
        return world.GetVoxel(x, y, z).IsFluid || world.GetVoxel(x, y + 1, z).IsFluid;
    }

    // A granite floor at FloorY; for x < 6 a pond: the floor is 2 blocks lower and water fills it to the floor level.
    private static VoxelWorld CreatePondWorld()
    {
        var world = new VoxelWorld();
        for (int x = -10; x <= 20; x++)
        {
            for (int z = -10; z <= 20; z++)
            {
                if (x >= 6)
                {
                    world.SetVoxel(x, FloorY, z, Voxel.CreateSolid(MaterialId.RockGranite));
                    continue;
                }
                world.SetVoxel(x, FloorY - 2, z, Voxel.CreateSolid(MaterialId.RockGranite));
                world.SetVoxel(x, FloorY - 1, z, Voxel.CreateFluid(MaterialId.LiquidWater));
                world.SetVoxel(x, FloorY, z, Voxel.CreateFluid(MaterialId.LiquidWater));
            }
        }
        return world;
    }

    [Fact]
    public void Muster_BesideAPond_NoBuilderStandsInWater()
    {
        var world = CreatePondWorld();
        var crew = new BlueprintBuilderCrew(BlueprintBuilderCrew.MaxBuilders, 301, 80f, new Vector3(0.8f, 0.5f, 0.2f));
        crew.Muster(world, new Vector3(6.5f, FloorY + 1, 6.5f)); // the first dry column: the ring reaches into the pond

        for (int b = 0; b < crew.BuilderCount; b++)
        {
            Assert.False(InFluid(world, crew.GetPosition(b)), $"Builder {b} musters in the pond at {crew.GetPosition(b)}.");
        }
    }

    [Fact]
    public void DryStockpileFeet_LandmarkInAPond_IsTheNearestDryGroundCell()
    {
        var world = CreatePondWorld();
        Func<int, int, int> surface = (x, _) => x >= 6 ? FloorY : FloorY - 2;

        Assert.True(BlueprintBuilderCrew.TryFindDryStockpileFeet(world, 2, 3, 8, surface, out var feet));
        Assert.Equal(new Vector3(6.5f, FloorY + 1, 3.5f), feet);

        // On dry ground the landmark itself is the stockpile cell; with no dry ground in range there is no cell.
        Assert.True(BlueprintBuilderCrew.TryFindDryStockpileFeet(world, 9, 3, 8, surface, out feet));
        Assert.Equal(new Vector3(9.5f, FloorY + 1, 3.5f), feet);
        Assert.False(BlueprintBuilderCrew.TryFindDryStockpileFeet(world, -5, 3, 3, surface, out _));
    }

    [Fact]
    public void TestSeed_TheStockpileLandmarkIsUnderWater_TheCrewBuildsTheBarbicanGateAndComesHome()
    {
        // The real terrain, the real shelter where MainWorld.Startup.cs builds it, and the site of the proof run.
        var strat = new GeologicalStratigraphyGenerator(Seed);
        var caverns = new DfCavernStratigraphyGenerator(worldSeed: Seed);
        var macro = new MacroGeometryVolumeGenerator(Seed);
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, Seed, SpawnPointResolver.DefaultSpawnRadiusMeters);
        var (sx, sy, sz) = VoxelShelterBuilder.ChooseShelterOrigin(strat, (int)MathF.Floor(spawn.X), (int)MathF.Floor(spawn.Z));
        int scx = sx >> 4, scy = sy >> 4, scz = sz >> 4;
        var world = new VoxelWorld();
        for (int cx = scx - 2; cx <= scx + 3; cx++)
            for (int cy = scy - 2; cy <= scy + 2; cy++)
                for (int cz = scz - 2; cz <= scz + 3; cz++)
                    world.GenerateSingleChunk(strat, caverns, new ChunkCoord(cx, cy, cz), macro, null, -256, -256);
        VoxelShelterBuilder.ConstructShelter(world, sx, sy, sz);

        // Find a nearby underwater/shore cell (or fallback dry cell) to verify TryFindDryStockpileFeet
        int px = sx + 18, pz = sz - 4, py = strat.GetSurfaceElevation(px, pz);
        for (int dz = -24; dz <= 24; dz += 4)
        {
            for (int dx = -24; dx <= 24; dx += 4)
            {
                int cy = strat.GetSurfaceElevation(sx + dx, sz + dz);
                if (world.GetVoxel(sx + dx, cy + 1, sz + dz).IsFluid)
                {
                    px = sx + dx; pz = sz + dz; py = cy;
                    break;
                }
            }
        }
        Assert.True(BlueprintBuilderCrew.TryFindDryStockpileFeet(world, px, pz, BuilderCrewSettings.Default.StockpileDrySearchRadiusVoxels, strat.GetSurfaceElevation, out var feet));
        Assert.False(InFluid(world, feet));
        _output.WriteLine($"landmark ({px}, {py + 1}, {pz}) -> stockpile feet {feet}");

        var stockpile = new ConstructionMaterialStockpile { Position = feet };
        var layout = BlueprintLayout.Resolve(BlueprintCatalog.Get("dwarven_barbican_gate")!);
        stockpile.DepositBillOfMaterials(layout, copies: 2); // the bill has no plinth voxels: a second copy covers them
        stockpile.Deposit(BlueprintBuilderCrew.ScaffoldMaterial, 40);
        // Place site adjacent to stockpile feet on the same flat plateau
        int siteX = (int)MathF.Floor(feet.X) + 8, siteZ = (int)MathF.Floor(feet.Z) + 8;
        int siteY = strat.GetSurfaceElevation(siteX, siteZ) + 1;
        foreach (var (ox, oz) in new[] { (8, 0), (-8, 0), (0, 8), (0, -8), (8, 8), (-8, 8) })
        {
            int cx = (int)MathF.Floor(feet.X) + ox;
            int cz = (int)MathF.Floor(feet.Z) + oz;
            int cy = strat.GetSurfaceElevation(cx, cz);
            if (cy > strat.SeaLevelY && Math.Abs(cy - ((int)MathF.Floor(feet.Y) - 1)) <= 1)
            {
                siteX = cx; siteZ = cz; siteY = cy + 1;
                break;
            }
        }
        var site = BlueprintConstructionSite.Create(world, layout, siteX, siteY, siteZ);
        var ledger = new ColonyConstructionLedger();
        Assert.True(ledger.TryAddSite(site));
        var crew = new BlueprintBuilderCrew(BlueprintBuilderCrew.MaxBuilders, 301, 80f, new Vector3(0.8f, 0.5f, 0.2f));
        crew.Muster(world, stockpile.Position);
        var musters = new Vector3[crew.BuilderCount];
        for (int b = 0; b < crew.BuilderCount; b++)
        {
            musters[b] = crew.GetPosition(b);
            Assert.False(InFluid(world, musters[b]), $"Builder {b} musters in water.");
        }
        var carry = new BuilderCarryRenderState[BlueprintBuilderCrew.MaxBuilders];
        bool AllHome()
        {
            crew.ProjectCarryStates(carry);
            for (int b = 0; b < crew.BuilderCount; b++)
            {
                var p = crew.GetPosition(b);
                float dx = p.X - musters[b].X, dz = p.Z - musters[b].Z;
                if (crew.GetActivity(b) != BuilderActivity.Idle || carry[b].CarriedUnits != 0 || (dx * dx) + (dz * dz) > 1.5f * 1.5f) return false;
            }
            return true;
        }

        var modified = new BlueprintBuildStep[64];
        ulong tick = 0;
        bool home = false;
        while (tick < 60UL * 60 * 15 && !home)
        {
            crew.StepMicroTick(++tick, world, ledger, stockpile, modified);
            home = site.IsComplete && crew.ScaffoldVoxelsUp == 0 && AllHome();
        }

        _output.WriteLine($"tick {tick}: site {site.CompletedSteps}/{site.TotalSteps}, trips {crew.TripsCompleted} ({crew.TripsAbandoned} abandoned), " +
                          $"scaffold placed {crew.ScaffoldUnitsPlaced} returned {crew.ScaffoldUnitsReturned}, returning {crew.CountActivity(BuilderActivity.ReturningToStockpile)}, path requests {crew.PathRequests}");
        Assert.True(site.IsComplete, $"Site {site.CompletedSteps}/{site.TotalSteps}: {crew.CountActivity(BuilderActivity.ReturningToStockpile)} builders cannot get back to the stockpile.");
        Assert.True(home, $"The crew is not idle at home: {crew.CountActivity(BuilderActivity.ReturningToStockpile)} returning, scaffold up {crew.ScaffoldVoxelsUp}.");
        Assert.Equal(crew.ScaffoldUnitsPlaced, crew.ScaffoldUnitsReturned);
    }
}
