using System;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;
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
}
