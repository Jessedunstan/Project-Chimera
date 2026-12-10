using System;
using System.Numerics;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Ecology;

public sealed class NaturalDenFinderTests
{
    private readonly ITestOutputHelper _output;

    public NaturalDenFinderTests(ITestOutputHelper output) => _output = output;

    private static readonly NaturalDenSettings Settings = NaturalDenSettings.FromBank(new ContinuousParameterBank());

    private static void Solid(VoxelWorld world, int x, int y, int z) => world.SetVoxel(x, y, z, new Voxel(MaterialId.RockGranite));

    /// <summary>
    /// A granite floor at y = 0. A sealed rock pocket at x = 4 (closest, no path), an open alcove den at x = 8,
    /// and a second open alcove den at x = 14.
    /// </summary>
    private static VoxelWorld CaveWorld()
    {
        var world = new VoxelWorld();
        for (int x = -6; x <= 20; x++)
        {
            for (int z = -6; z <= 6; z++) Solid(world, x, 0, z);
        }

        // Sealed pocket: walls y = 1..3 around (4, z = 0) and a 3 x 3 lid at y = 4
        for (int x = 3; x <= 5; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                Solid(world, x, 4, z);
                if (x == 4 && z == 0) continue;
                for (int y = 1; y <= 3; y++) Solid(world, x, y, z);
            }
        }

        AddAlcove(world, 8);
        AddAlcove(world, 14);
        return world;
    }

    /// <summary>An alcove open to -Z and +Z: rock walls at x - 1 and x + 1 (y = 1..2) and a rock roof at y = 3.</summary>
    private static void AddAlcove(VoxelWorld world, int x)
    {
        for (int y = 1; y <= 2; y++)
        {
            Solid(world, x - 1, y, 0);
            Solid(world, x + 1, y, 0);
        }
        for (int dx = -1; dx <= 1; dx++) Solid(world, x + dx, 3, 0);
    }

    [Fact]
    public void ThreeLizards_ClaimThreeDifferentCells_AndTheirBodiesDoNotOverlap()
    {
        // A granite floor and a rock tunnel along +X (x = 6..12, z = 0): walls at z = -1 and z = +1, a roof at y = 3.
        var world = new VoxelWorld();
        for (int x = -4; x <= 16; x++)
        {
            for (int z = -4; z <= 4; z++) Solid(world, x, 0, z);
        }
        for (int x = 6; x <= 12; x++)
        {
            for (int y = 1; y <= 2; y++)
            {
                Solid(world, x, y, -1);
                Solid(world, x, y, 1);
            }
            for (int z = -1; z <= 1; z++) Solid(world, x, 3, z);
        }

        var finder = new NaturalDenFinder();
        var homes = new[] { new Vector3(0.5f, 1.0f, 0.5f), new Vector3(0.5f, 1.0f, 2.5f), new Vector3(0.5f, 1.0f, -2.5f) };
        var dens = new Vector3[3];
        for (int i = 0; i < 3; i++) // the fixed search order (by entity id); each den is claimed when it is assigned
        {
            Assert.True(finder.TryFindDen(world, homes[i], in Settings, dens.AsSpan(0, i), out dens[i]));
        }

        var half = new Vector3(0.35f, 0.30f, 0.35f); // the lizard body
        for (int a = 0; a < 3; a++)
        {
            Assert.True(NaturalDenFinder.IsDenCell(world, (int)MathF.Floor(dens[a].X), (int)dens[a].Y - 1, (int)MathF.Floor(dens[a].Z), in Settings));
            for (int b = a + 1; b < 3; b++)
            {
                Assert.NotEqual(dens[a], dens[b]);
                bool overlap = MathF.Abs(dens[a].X - dens[b].X) < 2 * half.X
                    && MathF.Abs(dens[a].Y - dens[b].Y) < 2 * half.Y
                    && MathF.Abs(dens[a].Z - dens[b].Z) < 2 * half.Z;
                Assert.False(overlap, $"The bodies at the dens {dens[a]} and {dens[b]} overlap.");
            }
        }

        // Released claims: with no claims, the second lizard gets the first lizard's cell again.
        Assert.True(finder.TryFindDen(world, homes[1], in Settings, out Vector3 unclaimed));
        Assert.Equal(dens[0], unclaimed);
    }

    [Fact]
    public void RejectsADenCell_WhoseBodyOrHeadCellHoldsWater()
    {
        var world = new VoxelWorld();
        for (int x = -6; x <= 20; x++)
        {
            for (int z = -6; z <= 6; z++) Solid(world, x, 0, z);
        }
        AddAlcove(world, 8);
        Assert.True(NaturalDenFinder.IsDenCell(world, 8, 0, 0, in Settings));

        world.SetVoxel(8, 1, 0, Voxel.CreateFluid(MaterialId.LiquidWater)); // flooded body cell
        Assert.False(NaturalDenFinder.IsDenCell(world, 8, 0, 0, in Settings));

        world.SetVoxel(8, 1, 0, Voxel.Air);
        world.SetVoxel(8, 2, 0, Voxel.CreateFluid(MaterialId.LiquidWater)); // flooded head cell
        Assert.False(NaturalDenFinder.IsDenCell(world, 8, 0, 0, in Settings));
    }

    [Fact]
    public void FindsTheNearestReachableCaveCell_AndSkipsTheSealedPocket()
    {
        var world = CaveWorld();
        Assert.True(NaturalDenFinder.IsDenCell(world, 4, 0, 0, in Settings), "The sealed pocket is a den cell by its shape.");

        var finder = new NaturalDenFinder();
        Assert.True(finder.TryFindDen(world, new Vector3(0.5f, 1.0f, 0.5f), in Settings, out Vector3 den));

        // The sealed pocket at x = 4 is nearer but has no path; the alcove at x = 8 is nearer than the one at x = 14
        Assert.Equal(new Vector3(8.5f, 1.0f, 0.5f), den);
    }

    [Fact]
    public void RejectsOpenSkyCells_AndArchitecturalRoofs()
    {
        var world = CaveWorld();
        Assert.False(NaturalDenFinder.IsDenCell(world, 0, 0, 0, in Settings), "Open sky is not a den.");

        // A built roof (architectural) over a cell between two rock walls is not a natural den
        for (int y = 1; y <= 2; y++)
        {
            Solid(world, -4, y, 4);
            Solid(world, -2, y, 4);
        }
        world.SetVoxel(-3, 3, 4, Voxel.CreateArchitectural(MaterialId.WoodOak));
        Assert.False(NaturalDenFinder.IsDenCell(world, -3, 0, 4, in Settings));
    }

    [Theory]
    [InlineData(true)]  // a player-built voxel (a quench result in MainWorld.Input.Placement)
    [InlineData(false)] // an architectural voxel (Hero placement through VoxelWorld.PlaceOrSealVoxel)
    public void RejectsARoofOfBlocksThatThePlayerPlaced(bool playerBuilt)
    {
        var world = CaveWorld();
        for (int y = 1; y <= 2; y++)
        {
            Solid(world, -4, y, 4);
            Solid(world, -2, y, 4);
        }
        var placed = playerBuilt ? Voxel.CreateSolid(MaterialId.RockGranite, 293).WithPlayerBuilt() : Voxel.CreateArchitectural(MaterialId.RockGranite);
        world.SetVoxel(-3, 3, 4, Voxel.CreateSolid(MaterialId.RockGranite, 293));
        Assert.True(NaturalDenFinder.IsDenCell(world, -3, 0, 4, in Settings), "Control: with a natural roof the cell is a den.");
        world.SetVoxel(-3, 3, 4, placed);
        Assert.False(NaturalDenFinder.IsDenCell(world, -3, 0, 4, in Settings));
    }

    [Theory]
    [InlineData(MaterialId.SoilLoam)]
    [InlineData(MaterialId.FloraPlumpHelmet)]
    public void RejectsARoofOfSoilOrFloraThatThePlayerPlaced_ThroughTheHeroPlacementPath(MaterialId material)
    {
        // Hero placement: the simulation worker calls VoxelWorld.PlaceOrSealVoxel(..., playerBuilt: true).
        var world = CaveWorld();
        for (int y = 1; y <= 2; y++)
        {
            Solid(world, -4, y, 4);
            Solid(world, -2, y, 4);
        }
        world.SetVoxel(-3, 3, 4, Voxel.CreateSolid(material, 293));
        Assert.True(NaturalDenFinder.IsDenCell(world, -3, 0, 4, in Settings), $"Control: with a natural {material} roof the cell is a den.");
        world.SetVoxel(-3, 3, 4, Voxel.Air);
        Assert.True(world.PlaceOrSealVoxel(-3, 3, 4, material, out _, playerBuilt: true));
        Assert.False(NaturalDenFinder.IsDenCell(world, -3, 0, 4, in Settings), $"A placed {material} roof is not a natural den.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RejectsADen_WhoseEnclosingSidesThePlayerPlaced(bool playerBuilt)
    {
        var world = CaveWorld();
        world.SetVoxel(-3, 3, 4, Voxel.CreateSolid(MaterialId.RockGranite, 293)); // a natural roof
        for (int y = 1; y <= 2; y++)
        {
            Solid(world, -4, y, 4);
            Solid(world, -2, y, 4);
        }
        Assert.True(NaturalDenFinder.IsDenCell(world, -3, 0, 4, in Settings), "Control: with natural sides the cell is a den.");
        var placed = playerBuilt ? Voxel.CreateSolid(MaterialId.RockGranite, 293).WithPlayerBuilt() : Voxel.CreateArchitectural(MaterialId.RockGranite);
        world.SetVoxel(-4, 1, 4, placed);
        world.SetVoxel(-2, 1, 4, placed);
        Assert.False(NaturalDenFinder.IsDenCell(world, -3, 0, 4, in Settings));
    }

    [Fact]
    public void ReturnsFalse_WhenNoDenCanBeReached()
    {
        var world = new VoxelWorld();
        for (int x = -6; x <= 6; x++)
        {
            for (int z = -6; z <= 6; z++) Solid(world, x, 0, z);
        }

        var finder = new NaturalDenFinder();
        Assert.False(finder.TryFindDen(world, new Vector3(0.5f, 1.0f, 0.5f), in Settings, out _));
    }

    [Fact]
    public void FindsAFarReachableDen_BehindManyNearSealedPockets_AndReportsTheCost()
    {
        // 40 sealed rock pockets near the creature (den cells by shape, but with no path) and one open alcove far away.
        // A search that path-tests only the nearest candidates misses the far den; the walking search finds it.
        var world = new VoxelWorld();
        for (int x = -30; x <= 30; x++)
        {
            for (int z = -30; z <= 30; z++) Solid(world, x, 0, z);
        }
        for (int i = 0; i < 40; i++)
        {
            int px = -12 + ((i % 8) * 3);
            int pz = -12 + ((i / 8) * 3);
            if (px == 0 && pz == 0) continue;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    Solid(world, px + dx, 4, pz + dz);
                    if (dx == 0 && dz == 0) continue;
                    for (int y = 1; y <= 3; y++) Solid(world, px + dx, y, pz + dz);
                }
            }
        }
        AddAlcove(world, 25);

        var finder = new NaturalDenFinder();
        var settings = new NaturalDenSettings(searchRadius: 30, maxRoofHeight: 6, minEnclosedSides: 2, maxCells: 8192);
        var start = new Vector3(0.5f, 1.0f, 0.5f);
        Assert.True(finder.TryFindDen(world, start, in settings, out Vector3 den));
        Assert.Equal(new Vector3(25.5f, 1.0f, 0.5f), den);

        long before = GC.GetAllocatedBytesForCurrentThread();
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        finder.TryFindDen(world, start, in settings, out _);
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        _output.WriteLine($"One den search: {finder.LastVisitedCells} cells visited in {ms:F3} ms, {allocated} bytes allocated.");
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void ALargeSearch_SpreadOverTicks_FindsTheSameDen_AndEachTickStaysInItsCellBudget()
    {
        var world = new VoxelWorld();
        for (int x = -30; x <= 30; x++)
            for (int z = -30; z <= 30; z++) Solid(world, x, 0, z);
        AddAlcove(world, 25);
        var settings = new NaturalDenSettings(searchRadius: 30, maxRoofHeight: 6, minEnclosedSides: 2, maxCells: 8192, startRetryTicks: 300, cellsPerTick: 128);
        var start = new Vector3(0.5f, 1.0f, 0.5f);
        var finder = new NaturalDenFinder();
        Assert.True(finder.TryFindDen(world, start, in settings, out Vector3 oneCallDen));
        int oneCallCells = finder.LastVisitedCells;

        Assert.True(finder.BeginSearch(world, start, in settings));
        int ticks = 0;
        double maxTickMs = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        NaturalDenSearchStatus status;
        Vector3 den;
        do
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            status = finder.ContinueSearch(world, in settings, ReadOnlySpan<Vector3>.Empty, settings.CellsPerTick, out den);
            maxTickMs = Math.Max(maxTickMs, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            ticks++;
        }
        while (status == NaturalDenSearchStatus.InProgress && ticks < 1000);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        _output.WriteLine($"One call: {oneCallCells} cells. Over ticks: {ticks} ticks of at most {settings.CellsPerTick} cells, largest tick {maxTickMs:F3} ms, {allocated} bytes allocated.");
        Assert.Equal(NaturalDenSearchStatus.Found, status);
        Assert.Equal(oneCallDen, den);
        Assert.True(ticks > 1, "This search must need more than one tick at 128 cells per tick.");
        Assert.False(finder.IsSearching);
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void ASearchFromTheAir_DoesNotStart_AndSaysSo_SoTheCallerCanTryAgain()
    {
        // The creature is in the air 30 cells above the floor (a jump or a fall): no standable cell under it in reach.
        var world = CaveWorld();
        var finder = new NaturalDenFinder();
        Assert.False(finder.TryFindDen(world, new Vector3(0.5f, 31.0f, 0.5f), in Settings, out _));
        Assert.False(finder.LastSearchStarted, "A search from the air must say that it did not start.");

        // On a later tick the creature stands on the floor: the search starts and finds the den.
        Assert.True(finder.TryFindDen(world, new Vector3(0.5f, 1.0f, 0.5f), in Settings, out Vector3 den));
        Assert.True(finder.LastSearchStarted);
        Assert.Equal(new Vector3(8.5f, 1.0f, 0.5f), den);
    }

    [Fact]
    public void TryFindDen_DoesNotAllocate_AfterTheFirstSearch()
    {
        var world = CaveWorld();
        var finder = new NaturalDenFinder();
        var settings = new NaturalDenSettings(searchRadius: 10, maxRoofHeight: 6, minEnclosedSides: 2);
        var start = new Vector3(0.5f, 1.0f, 0.5f);
        finder.TryFindDen(world, start, in settings, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool found = finder.TryFindDen(world, start, in settings, out Vector3 den);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(found);
        Assert.Equal(new Vector3(8.5f, 1.0f, 0.5f), den);
        Assert.Equal(0L, allocated);
    }
}
