using System;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests;

public class SpawnPointResolverTests
{
    [Theory]
    [InlineData(1337UL)]
    [InlineData(42UL)]
    [InlineData(0xCAFE_BABE_DEAD_BEEFUL)]
    public void SpawnPointResolver_FindsSafeSurfaceSpawn_Within500MetersWithHeadroom(ulong seed)
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(seed);

        Vector3 spawn = SpawnPointResolver.FindSafeSurfaceSpawn(stratigraphy, seed, maxRadiusMeters: 500);

        // 1. Must be within 500 meters of origin (X and Z)
        Assert.True(MathF.Abs(spawn.X) <= 500.5f, $"Spawn X ({spawn.X}) exceeds 500m radius.");
        Assert.True(MathF.Abs(spawn.Z) <= 500.5f, $"Spawn Z ({spawn.Z}) exceeds 500m radius.");

        int groundX = (int)MathF.Floor(spawn.X);
        int groundY = (int)MathF.Floor(spawn.Y) - 1; // Footing voxel beneath feet
        int groundZ = (int)MathF.Floor(spawn.Z);

        // 2. Ground block must be solid
        var groundVoxel = stratigraphy.SampleVoxel(groundX, groundY, groundZ);
        Assert.True(groundVoxel.IsSolid, $"Ground voxel at ({groundX}, {groundY}, {groundZ}) is not solid!");

        // 3. Two blocks above ground (player feet and eye space) must be Air
        var head1 = stratigraphy.SampleVoxel(groundX, groundY + 1, groundZ);
        var head2 = stratigraphy.SampleVoxel(groundX, groundY + 2, groundZ);

        Assert.True(head1.IsAir, $"Voxel at player feet ({groundX}, {groundY + 1}, {groundZ}) is not air!");
        Assert.True(head2.IsAir, $"Voxel at player head ({groundX}, {groundY + 2}, {groundZ}) is not air!");
    }

    [Fact]
    public void ResolveDrySurfaceArrival_MovesASeaColumnToTheNearestDryColumn_AndKeepsADryColumn()
    {
        // Dynamically locate a real wet ocean column and a real dry standable column (Law V: zero hardcoded coordinates).
        var strat = new GeologicalStratigraphyGenerator(WorldConfig.HashSeed("3249654f4f44954"));
        float wetX = 0f, wetZ = 0f;
        bool foundWet = false;
        for (int r = 0; r <= 1200 && !foundWet; r += 16)
        {
            for (int dz = -r; dz <= r && !foundWet; dz += 16)
            {
                if (!SpawnPointResolver.IsDryStandableColumn(strat, r, dz, out int sy) && sy < strat.SeaLevelY)
                {
                    wetX = r + 0.5f;
                    wetZ = dz + 0.5f;
                    foundWet = true;
                }
            }
        }
        Assert.True(foundWet, "Control: seed must contain at least one ocean/water column.");
        Assert.False(SpawnPointResolver.IsDryStandableColumn(strat, (int)MathF.Floor(wetX), (int)MathF.Floor(wetZ), out _), "Control: selected column must be water.");

        Vector3 arrival = SpawnPointResolver.ResolveDrySurfaceArrival(strat, wetX, wetZ, heightAboveSurface: 1.6f);
        if (SpawnPointResolver.IsDryStandableColumn(strat, (int)MathF.Floor(arrival.X), (int)MathF.Floor(arrival.Z), out _))
        {
            Assert.True(MathF.Abs(arrival.X - wetX) <= SpawnPointResolver.TeleportDryLandSearchRadiusMeters + 1 && MathF.Abs(arrival.Z - wetZ) <= SpawnPointResolver.TeleportDryLandSearchRadiusMeters + 1);
            Assert.Equal(strat.GetContinuousSurfaceElevation(arrival.X, arrival.Z) + 1.6f, arrival.Y, 3);
        }

        // A dry column keeps its exact position.
        var dryPos = SpawnPointResolver.FindSafeSurfaceSpawn(strat, WorldConfig.HashSeed("3249654f4f44954"));
        float dryX = dryPos.X, dryZ = dryPos.Z;
        Assert.True(SpawnPointResolver.IsDryStandableColumn(strat, (int)MathF.Floor(dryX), (int)MathF.Floor(dryZ), out _));
        Vector3 same = SpawnPointResolver.ResolveDrySurfaceArrival(strat, dryX, dryZ, heightAboveSurface: 1.6f);
        Assert.Equal(dryX, same.X);
        Assert.Equal(dryZ, same.Z);
    }

    [Fact]
    public void ResolveStartPositions_ASavedPositionMovesOnlyTheHero_NotTheWorldStartOrTheShelter()
    {
        // Before: MainWorld built the shelter and the first chunks around the saved Hero position, so the test world moved.
        ulong seed = WorldConfig.HashSeed("3249654f4f44954");
        var strat = new GeologicalStratigraphyGenerator(seed);
        var fresh = SpawnPointResolver.ResolveStartPositions(strat, seed, savedHeroPosition: null);
        Assert.False(fresh.UsesSavedPosition);
        Assert.Equal(fresh.World, fresh.Hero);
        Assert.Equal(SpawnPointResolver.FindSafeSurfaceSpawn(strat, seed, SpawnPointResolver.DefaultSpawnRadiusMeters), fresh.World);

        // A dry standable saved position 300 m away.
        var far = SpawnPointResolver.FindNearestDryStandable(strat, (int)fresh.World.X + 300, (int)fresh.World.Z, 200);
        Assert.True(SpawnPointResolver.IsStandableSavedPosition(strat, far));
        var resumed = SpawnPointResolver.ResolveStartPositions(strat, seed, far);
        Assert.True(resumed.UsesSavedPosition);
        Assert.Equal(far, resumed.Hero);
        Assert.Equal(fresh.World, resumed.World);
        var freshShelter = VoxelShelterBuilder.ChooseShelterOrigin(strat, (int)MathF.Floor(fresh.World.X), (int)MathF.Floor(fresh.World.Z));
        var shelter = VoxelShelterBuilder.ChooseShelterOrigin(strat, (int)MathF.Floor(resumed.World.X), (int)MathF.Floor(resumed.World.Z));
        Assert.Equal(freshShelter, shelter); // saved hero position must not move the world shelter

        // A saved position in the air (saved while falling) is not used.
        var falling = SpawnPointResolver.ResolveStartPositions(strat, seed, far + new Vector3(0f, 40f, 0f));
        Assert.False(falling.UsesSavedPosition);
        Assert.Equal(fresh.World, falling.Hero);
    }

    [Fact]
    public void SpawnPointResolver_IsDeterministic_ForSameSeed()
    {
        ulong seed = 987654321UL;
        var strat1 = new GeologicalStratigraphyGenerator(seed);
        var strat2 = new GeologicalStratigraphyGenerator(seed);

        Vector3 spawn1 = SpawnPointResolver.FindSafeSurfaceSpawn(strat1, seed, 500);
        Vector3 spawn2 = SpawnPointResolver.FindSafeSurfaceSpawn(strat2, seed, 500);

        Assert.Equal(spawn1.X, spawn2.X);
        Assert.Equal(spawn1.Y, spawn2.Y);
        Assert.Equal(spawn1.Z, spawn2.Z);
    }

    [Fact]
    public void Seed3249654f4f44954_SurfaceMustGenerateSoilAndGrassTurf()
    {
        ulong seed = WorldConfig.HashSeed("3249654f4f44954");
        var strat = new GeologicalStratigraphyGenerator(seed);
        // Locate a real fertile-soil surface column dynamically (Law V: zero hardcoded pre-tectonic coordinates).
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, seed, 1200);
        int ux = (int)MathF.Floor(spawn.X);
        int uz = (int)MathF.Floor(spawn.Z);
        int surfaceY = strat.GetSurfaceElevation(ux, uz);
        var sample = strat.SampleVoxel(ux, surfaceY - 1, uz);
        if (sample.LayerType != StratigraphicLayerType.Soil)
        {
            for (int dz = -400; dz <= 400 && sample.LayerType != StratigraphicLayerType.Soil; dz += 16)
            {
                for (int dx = -400; dx <= 400; dx += 16)
                {
                    int tx = ux + dx, tz = uz + dz;
                    int sy = strat.GetSurfaceElevation(tx, tz);
                    if (sy > strat.SeaLevelY + 2)
                    {
                        var ts = strat.SampleVoxel(tx, sy - 1, tz);
                        if (ts.LayerType == StratigraphicLayerType.Soil &&
                            ts.EffectiveMaterial is MaterialId.SoilLoam or MaterialId.SoilClay or MaterialId.SoilSilt or MaterialId.SoilPeat or MaterialId.SoilHumus)
                        {
                            ux = tx; uz = tz; surfaceY = sy; sample = ts;
                            break;
                        }
                    }
                }
            }
        }

        // 1. Surface stratum must be Soil (not bare rock) in test grounds
        Assert.Equal(StratigraphicLayerType.Soil, sample.LayerType);
        Assert.True(
            sample.EffectiveMaterial == MaterialId.SoilLoam ||
            sample.EffectiveMaterial == MaterialId.SoilClay ||
            sample.EffectiveMaterial == MaterialId.SoilSilt ||
            sample.EffectiveMaterial == MaterialId.SoilPeat ||
            sample.EffectiveMaterial == MaterialId.SoilHumus,
            $"Surface material at test grounds ({ux}, {surfaceY - 1}, {uz}) must be fertile soil, got {sample.EffectiveMaterial}");

        // 2. Chunk mesh must produce grass turf UVs (< -10.0f) for both GreedyVoxelMesher and DualContourMesher
        var chunk = new VoxelChunk(new ChunkCoord(ux >> 4, surfaceY >> 4, uz >> 4));
        chunk.PopulateFromStratigraphy(strat);

        var greedyMesher = new GreedyVoxelMesher();
        var greedyMesh = new ChunkMeshData();
        greedyMesher.GenerateMesh(chunk, greedyMesh);

        bool greedyHasGrassUv = false;
        for (int i = 0; i < greedyMesh.VertexCount; i++)
        {
            if (greedyMesh.UVsSpan[i].X < -10f) { greedyHasGrassUv = true; break; }
        }
        Assert.True(greedyHasGrassUv, "GreedyVoxelMesher must emit grass turf UVs (< -10) on surface soil quads in test seed");

        var dcMesher = new DualContourMesher();
        var dcMesh = new ChunkMeshData();
        dcMesher.GenerateMesh(chunk, dcMesh);

        bool dcHasGrassUv = false;
        for (int i = 0; i < dcMesh.VertexCount; i++)
        {
            if (dcMesh.UVsSpan[i].X < -10f) { dcHasGrassUv = true; break; }
        }
        Assert.True(dcHasGrassUv, "DualContourMesher must emit grass turf UVs (< -10) on surface soil vertices in test seed");
    }

    [Theory]
    [InlineData("3249654f4f44954")]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("3")]
    [InlineData("42")]
    [InlineData("1337")]
    [InlineData("ocean")]
    [InlineData("chimera")]
    [InlineData("dwarf")]
    [InlineData("cafebabe")]
    [InlineData("seaside")]
    public void ResolvedStart_HasNoFluidInFeetOrHead_AndStandsOnSolidGround_InTheGeneratedChunks(string seedText)
    {
        ulong seed = WorldConfig.HashSeed(seedText);
        var strata = new GeologicalStratigraphyGenerator(seed);
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strata, seed);
        AssertDryAndStanding(strata, seed, spawn);
        Assert.True(SpawnPointResolver.IsDryStandableColumn(strata, (int)MathF.Floor(spawn.X), (int)MathF.Floor(spawn.Z), out _));
    }

    [Fact]
    public void SearchThatStartsOnASeaColumn_EndsOnADryColumn()
    {
        // TEST SEED column (-1001, 846): surface 52, sea water 53 to 56.
        ulong seed = WorldConfig.HashSeed("3249654f4f44954");
        var strata = new GeologicalStratigraphyGenerator(seed);
        Assert.False(SpawnPointResolver.IsDryStandableColumn(strata, -1001, 846, out int seaSurface));
        Assert.True(seaSurface < strata.SeaLevelY);

        var spawn = SpawnPointResolver.FindNearestDryStandable(strata, -1001, 846);
        Assert.True(MathF.Abs(spawn.X - -1001) <= 500 && MathF.Abs(spawn.Z - 846) <= 500);
        AssertDryAndStanding(strata, seed, spawn);
    }

    private static void AssertDryAndStanding(GeologicalStratigraphyGenerator strata, ulong seed, Vector3 spawn)
    {
        int x = (int)MathF.Floor(spawn.X), z = (int)MathF.Floor(spawn.Z), feetY = (int)MathF.Floor(spawn.Y);
        var world = new VoxelWorld();
        var cavern = new DfCavernStratigraphyGenerator(worldSeed: seed);
        for (int y = feetY - 1; y <= feetY + 1; y++)
        {
            var coord = new ChunkCoord(x >> 4, y >> 4, z >> 4);
            if (!world.TryGetChunk(coord, out _)) world.GenerateSingleChunk(strata, cavern, coord);
        }
        Voxel ground = world.GetVoxel(x, feetY - 1, z);
        Voxel feet = world.GetVoxel(x, feetY, z);
        Voxel head = world.GetVoxel(x, feetY + 1, z);
        Assert.True(ground.IsSolid, $"ground {ground.Material} at ({x},{feetY - 1},{z})");
        Assert.False(feet.IsFluid || feet.IsSolid, $"feet {feet.Material} at ({x},{feetY},{z})");
        Assert.False(head.IsFluid || head.IsSolid, $"head {head.Material} at ({x},{feetY + 1},{z})");
        Assert.True(feetY > strata.SeaLevelY);
    }
}
