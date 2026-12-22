using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>Voxel ruins of fallen realms: the plan from the history, the placement rules and the chunk generation path.</summary>
public sealed class HistoricalRuinPlanTests
{
    private const ulong Seed = 0x03249654F4F44954UL;
    private static readonly ChronicleTerrainQuery Flat = new((x, z) => 60, seaLevelY: 56);
    private static readonly HistoricalRuinSettings Settings = HistoricalRuinSettings.Default;

    private static HistoricalRuinSite Site(byte species, int peak, int fallYear, CivilizationFallCause cause = CivilizationFallCause.Famine, int x = 100, int z = -40) =>
        new(lineageId: species, polityId: 7, speciesId: species, cause, (ushort)fallYear, peak, new FixedString64("The Test Hold"), x, 60, z);

    private static HistoricalRuinPlan Build(in HistoricalRuinSite site, int currentYear = 2000, in ChronicleTerrainQuery terrain = default, int bx = 0, int bz = 0)
    {
        var plan = new HistoricalRuinPlan(16384);
        plan.Build(site, currentYear, Seed, terrain.SurfaceElevation == null ? Flat : terrain, Settings, bx, bz);
        return plan;
    }

    private static int Count(HistoricalRuinPlan plan, RuinVoxelKind kind)
    {
        int n = 0;
        foreach (var v in plan.Voxels) if (v.Kind == kind) n++;
        return n;
    }

    [Fact]
    public void Plan_IsDeterministic_ForSeedAndSite()
    {
        var a = Build(Site(1, 9000, 1700));
        var b = Build(Site(1, 9000, 1700));
        Assert.Equal(a.Voxels.Length, b.Voxels.Length);
        for (int i = 0; i < a.Voxels.Length; i++)
        {
            Assert.Equal(a.Voxels[i].X, b.Voxels[i].X);
            Assert.Equal(a.Voxels[i].Y, b.Voxels[i].Y);
            Assert.Equal(a.Voxels[i].Z, b.Voxels[i].Z);
            Assert.Equal(a.Voxels[i].Material, b.Voxels[i].Material);
        }
    }

    [Fact]
    public void Size_GrowsWithPeakPopulation()
    {
        int small = Build(Site(1, 1000, 1900)).HalfSize;
        int medium = Build(Site(1, 5000, 1900)).HalfSize;
        int large = Build(Site(1, 19000, 1900)).HalfSize;
        Assert.True(small < medium && medium < large, $"half sizes {small}, {medium}, {large}");
        Assert.InRange(large, Settings.MinHalfSize, Settings.MaxHalfSize);
    }

    [Fact]
    public void Age_LowersTheWalls_Monotonically_AndYoungRuinHasDoorway()
    {
        int last = int.MaxValue;
        for (int fall = 1999; fall >= 1; fall -= 100)
        {
            var plan = Build(Site(1, 8000, fall));
            Assert.True(plan.StandingHeight <= last, $"Fall year {fall}: wall {plan.StandingHeight} is higher than a younger ruin ({last}).");
            last = plan.StandingHeight;
        }
        Assert.Equal(0, last); // a ruin from year 1 is foundations and rubble only

        var young = Build(Site(1, 8000, 1990));
        Assert.Equal(Settings.OriginalWallHeight, young.StandingHeight);
        int perimeterColumns = 8 * young.HalfSize;
        Assert.Equal((perimeterColumns * young.StandingHeight) - 2, Count(young, RuinVoxelKind.Wall)); // the doorway removes 2 wall voxels
    }

    [Fact]
    public void RemovedWallVolume_EqualsRubble_Exactly()
    {
        foreach (int fall in new[] { 1, 700, 1500, 1990 })
        {
            foreach (byte species in new byte[] { 1, 2, 3, 4 })
            {
                var plan = Build(Site(species, 12000, fall, CivilizationFallCause.War), bx: 50, bz: 0);
                Assert.False(plan.Truncated);
                Assert.Equal(plan.RemovedWallVoxels, plan.RubbleVoxels);
                Assert.Equal(plan.RubbleVoxels, Count(plan, RuinVoxelKind.Rubble));
            }
        }
    }

    [Fact]
    public void Material_ByPeople_AndTimberRots()
    {
        Assert.Equal(MaterialId.RockGranite, Build(Site(1, 8000, 1990)).Voxels[1].Material);
        Assert.Equal(MaterialId.RockBasalt, Build(Site(4, 8000, 1990)).Voxels[1].Material);

        var youngElf = Build(Site(2, 8000, 1990));
        Assert.Contains(youngElf.Voxels.ToArray(), v => v.Material == MaterialId.WoodRedwood && v.Kind == RuinVoxelKind.Wall);
        var oldElf = Build(Site(2, 8000, 1000));
        Assert.Equal(0, Count(oldElf, RuinVoxelKind.Wall));
        Assert.All(oldElf.Voxels.ToArray(), v => Assert.Equal(MaterialId.SoilHumus, v.Material)); // a ring of rotted wood

        var youngHuman = Build(Site(3, 8000, 1990));
        Assert.Contains(youngHuman.Voxels.ToArray(), v => v.Material == MaterialId.WoodOak);
        Assert.Contains(youngHuman.Voxels.ToArray(), v => v.Material == MaterialId.RockLimestone);
        Assert.DoesNotContain(Build(Site(3, 8000, 1500)).Voxels.ToArray(), v => v.Material == MaterialId.WoodOak);
    }

    [Fact]
    public void WarRuin_IsBreached_OnTheSideTowardTheEnemy()
    {
        var site = Site(1, 8000, 1990, CivilizationFallCause.War);
        var plan = Build(site, bx: 200, bz: 10); // enemy to the east (+x)
        int eastWall = 0, westWall = 0;
        foreach (var v in plan.Voxels)
        {
            if (v.Kind != RuinVoxelKind.Wall) continue;
            if (v.X == site.X + plan.HalfSize && Math.Abs(v.Z - site.Z) <= 1) eastWall++;
            if (v.X == site.X - plan.HalfSize && Math.Abs(v.Z - site.Z) <= 1) westWall++;
        }
        Assert.Equal(0, eastWall);
        Assert.True(westWall > 0);
    }

    [Fact]
    public void Walls_FollowTheGround()
    {
        var slope = new ChronicleTerrainQuery((x, z) => 60 + (x / 3), seaLevelY: 56);
        var plan = Build(Site(1, 8000, 1990), terrain: slope);
        foreach (var v in plan.Voxels)
        {
            if (v.Kind == RuinVoxelKind.Foundation) Assert.Equal(60 + (v.X / 3), v.Y);
        }
    }

    [Fact]
    public void PlacementRules_SkipWaterBoundsAndKeepOutZones()
    {
        ReadOnlySpan<RuinKeepOutZone> zones = stackalloc RuinKeepOutZone[] { new(0, 0, 20) };
        var water = new ChronicleTerrainQuery((x, z) => 40, seaLevelY: 56);
        Assert.Equal(RuinSkipReason.UnderWater, HistoricalRuinPlan.CheckSite(Site(1, 8000, 1500, x: 300, z: 300), water, zones, Settings, 500));
        Assert.Equal(RuinSkipReason.OutsideWorldBounds, HistoricalRuinPlan.CheckSite(Site(1, 8000, 1500, x: 495, z: 0), Flat, zones, Settings, 500));
        Assert.Equal(RuinSkipReason.NearKeepOutZone, HistoricalRuinPlan.CheckSite(Site(1, 8000, 1500, x: 40, z: 30), Flat, zones, Settings, 500));
        Assert.Equal(RuinSkipReason.None, HistoricalRuinPlan.CheckSite(Site(1, 8000, 1500, x: 300, z: 300), Flat, zones, Settings, 500));
    }

    [Fact]
    public void ShoreSite_WithDryCentre_HasWetColumns()
    {
        var shore = new ChronicleTerrainQuery((x, z) => x < 104 ? 60 : 40, seaLevelY: 56); // sea east of x = 104
        var site = Site(1, 8000, 1990);
        Assert.Equal(RuinSkipReason.None, HistoricalRuinPlan.CheckSite(site, shore, default, Settings, 500));
        Assert.True(Build(site, terrain: shore).WetColumns > 0);
        Assert.Equal(0, Build(site).WetColumns);
    }

    [Fact]
    public void Registry_DetectsOverlap_AndGivesFootprints()
    {
        var registry = new HistoricalRuinRegistry(2, 4096);
        var a = registry.NextFreePlan()!;
        a.Build(Site(1, 8000, 1990, x: 100, z: -40), 2000, Seed, Flat, Settings);
        registry.CommitPlan();
        Assert.Equal(new RuinKeepOutZone(100, -40, a.HalfSize + 1), registry.GetPlacedRuinFootprint(0));

        var b = registry.NextFreePlan()!;
        b.Build(Site(1, 8000, 1990, x: 110, z: -40), 2000, Seed, Flat, Settings);
        Assert.True(registry.OverlapsPlacedRuin(b));
        b.Build(Site(1, 8000, 1990, x: 200, z: -40), 2000, Seed, Flat, Settings);
        Assert.False(registry.OverlapsPlacedRuin(b));
    }

    [Fact]
    public void Apply_ReplacesTerrainOnlyForTheFoundation_AndSurvivesChunkGeneration()
    {
        var strat = new GeologicalStratigraphyGenerator(Seed);
        var caverns = new DfCavernStratigraphyGenerator(Seed);
        var terrain = new ChronicleTerrainQuery(strat.GetSurfaceElevation, strat.SeaLevelY);
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, Seed);
        var site = Site(1, 8000, 1990, x: (int)MathF.Floor(spawn.X), z: (int)MathF.Floor(spawn.Z));
        var world = new VoxelWorld();
        var registry = new HistoricalRuinRegistry(1, 4096);
        var plan = registry.NextFreePlan()!;
        plan.Build(site, 2000, Seed, terrain, Settings);
        registry.CommitPlan();
        registry.AttachTo(world);

        // Generate after the registration, in any order: every ruin voxel that went into air or seats the wall is there.
        for (int cx = FloorDiv(plan.MinX, 16); cx <= FloorDiv(plan.MaxX, 16); cx++)
        for (int cz = FloorDiv(plan.MinZ, 16); cz <= FloorDiv(plan.MaxZ, 16); cz++)
        for (int cy = FloorDiv(plan.MinY, 16); cy <= FloorDiv(plan.MaxY, 16); cy++)
            world.GenerateSingleChunk(strat, caverns, new ChunkCoord(cx, cy, cz), null, null);

        int foundation = 0, walls = 0;
        foreach (var v in plan.Voxels)
        {
            var got = world.GetVoxel(v.X, v.Y, v.Z);
            if (v.Kind == RuinVoxelKind.Foundation) { Assert.Equal(v.Material, got.Material); foundation++; }
            else if (got.Material == v.Material) walls++;
        }
        Assert.True(foundation > 0 && walls > foundation, $"foundation {foundation}, wall and rubble {walls}");

        // Unload and generate one chunk again: the ruin comes back with it.
        var c = new ChunkCoord(FloorDiv(plan.MinX, 16), FloorDiv(plan.MinY, 16), FloorDiv(plan.MinZ, 16));
        world.UnloadChunk(c);
        world.GenerateSingleChunk(strat, caverns, c, null, null);
        var first = plan.Voxels[0];
        Assert.Equal(first.Material, world.GetVoxel(first.X, first.Y, first.Z).Material);
    }

    [Fact]
    public void Apply_DoesNotReplaceSolidTerrain_WithWallsOrRubble()
    {
        var world = new VoxelWorld();
        var registry = new HistoricalRuinRegistry(1, 4096);
        var plan = registry.NextFreePlan()!;
        plan.Build(Site(1, 8000, 1990, x: 8, z: 8), 2000, Seed, Flat, Settings);
        registry.CommitPlan();
        // Fill the chunks with sandstone: only foundation voxels may replace it.
        for (int x = plan.MinX - 1; x <= plan.MaxX + 1; x++)
        for (int z = plan.MinZ - 1; z <= plan.MaxZ + 1; z++)
        for (int y = plan.MinY; y <= plan.MaxY; y++)
            world.SetVoxel(x, y, z, new Voxel(MaterialId.RockSandstone));
        registry.ApplyToExistingChunks(world);
        foreach (var v in plan.Voxels)
        {
            var expected = v.Kind == RuinVoxelKind.Foundation ? v.Material : MaterialId.RockSandstone;
            Assert.Equal(expected, world.GetVoxel(v.X, v.Y, v.Z).Material);
        }
    }

    [Fact]
    public void BuildAndApply_SteadyState_HasZeroHeapAllocation()
    {
        var world = new VoxelWorld();
        var registry = new HistoricalRuinRegistry(1, 4096);
        var plan = registry.NextFreePlan()!;
        var site = Site(3, 9000, 1800, CivilizationFallCause.War);
        plan.Build(site, 2000, Seed, Flat, Settings, 10, 0);
        registry.CommitPlan();
        registry.AttachTo(world);
        var coord = new ChunkCoord(FloorDiv(site.X, 16), FloorDiv(60, 16), FloorDiv(site.Z, 16));
        world.SetVoxel(site.X, 200, site.Z, new Voxel(MaterialId.RockGranite)); // make sure chunks exist
        HistoricalRuinRegistry.ApplyToChunk(world, coord);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            plan.Build(site, 2000, Seed, Flat, Settings, 10, 0);
            HistoricalRuinRegistry.ApplyToChunk(world, coord);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : ((a - b + 1) / b);
}
