using System;
using Xunit;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Tests;

public class BlueprintCatalogTests
{
    [Fact]
    public void BlueprintCatalog_ContainsAllCanonicalStructures()
    {
        var all = BlueprintCatalog.AllBlueprints;
        Assert.NotNull(all);
        Assert.True(all.Count >= 7, $"Expected at least 7 blueprints, found {all.Count}");

        string[] requiredIds =
        {
            "dwarven_vaulted_dining_hall",
            "subterranean_silt_farm",
            "glass_hydroponics_dome",
            "siphon_aqueduct",
            "geothermal_caldera_forge",
            "dwarven_barbican_gate",
            "dwarven_bunker_shelter"
        };

        foreach (var id in requiredIds)
        {
            var bp = BlueprintCatalog.Get(id);
            Assert.NotNull(bp);
            Assert.False(string.IsNullOrWhiteSpace(bp.DisplayName));
            Assert.False(string.IsNullOrWhiteSpace(bp.Description));
            Assert.True(bp.SizeX > 0 && bp.SizeY > 0 && bp.SizeZ > 0);
            Assert.True(bp.Voxels.Count > 0, $"Blueprint {id} must have discrete voxels");
        }
    }

    [Fact]
    public void BlueprintCatalog_Rotations_PreserveVolumeAndTransformBounds()
    {
        var dining = BlueprintCatalog.Get("dwarven_vaulted_dining_hall")!;

        var (d0x, d0y, d0z) = dining.GetRotatedDimensions(0);
        Assert.Equal(dining.SizeX, d0x);
        Assert.Equal(dining.SizeZ, d0z);

        var (d90x, d90y, d90z) = dining.GetRotatedDimensions(1);
        Assert.Equal(dining.SizeZ, d90x);
        Assert.Equal(dining.SizeX, d90z);

        var (d180x, d180y, d180z) = dining.GetRotatedDimensions(2);
        Assert.Equal(dining.SizeX, d180x);
        Assert.Equal(dining.SizeZ, d180z);

        var (d270x, d270y, d270z) = dining.GetRotatedDimensions(3);
        Assert.Equal(dining.SizeZ, d270x);
        Assert.Equal(dining.SizeX, d270z);
    }

    [Fact]
    public void BlueprintCatalog_StampToWorld_CorrectlyModifiesVoxels()
    {
        var world = new VoxelWorld();
        var bunker = BlueprintCatalog.Get("dwarven_bunker_shelter")!;

        int count = bunker.StampToWorld(world, 10, 20, 30, rotationSteps: 0);
        Assert.True(count > 0);

        // Foundation at (10, 20, 30) must be limestone
        var floorVoxel = world.GetVoxel(10, 20, 30);
        Assert.Equal(MaterialId.RockLimestone, floorVoxel.Material);

        // Corner wall at (10, 21, 30) must be granite
        var wallVoxel = world.GetVoxel(10, 21, 30);
        Assert.Equal(MaterialId.RockGranite, wallVoxel.Material);
    }
}
