using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class VoxelShelterBuilderTests
{
    [Fact]
    public void VoxelShelterBuilder_ConstructsHollowShelter_WithGraniteWallsAndWoodRoof()
    {
        var world = new VoxelWorld();

        int ox = 10, oy = 20, oz = 10;
        VoxelShelterBuilder.ConstructShelter(world, ox, oy, oz);

        // 1. Foundation floor must be Limestone
        for (int dz = 0; dz < 5; dz++)
        {
            for (int dx = 0; dx < 5; dx++)
            {
                var v = world.GetVoxel(ox + dx, oy, oz + dz);
                Assert.True(v.IsSolid);
                Assert.Equal(MaterialId.RockLimestone, v.Material);
            }
        }

        // 2. Interior center must be hollow Air
        for (int dy = 1; dy <= 3; dy++)
        {
            var interiorVoxel = world.GetVoxel(ox + 2, oy + dy, oz + 2);
            Assert.True(interiorVoxel.IsAir, $"Interior at ({ox + 2}, {oy + dy}, {oz + 2}) should be Air!");
        }

        // 3. Perimeter walls must be Granite
        var wallVoxel = world.GetVoxel(ox, oy + 2, oz + 2);
        Assert.True(wallVoxel.IsSolid);
        Assert.Equal(MaterialId.RockGranite, wallVoxel.Material);

        // 4. Doorway must be open Air
        var doorVoxel1 = world.GetVoxel(ox + 2, oy + 1, oz + 4);
        var doorVoxel2 = world.GetVoxel(ox + 2, oy + 2, oz + 4);
        Assert.True(doorVoxel1.IsAir, "Doorway bottom should be open Air!");
        Assert.True(doorVoxel2.IsAir, "Doorway top should be open Air!");

        // 5. Roof must be Oak Wood
        for (int dz = 0; dz < 5; dz++)
        {
            for (int dx = 0; dx < 5; dx++)
            {
                var roofVoxel = world.GetVoxel(ox + dx, oy + 4, oz + dz);
                Assert.True(roofVoxel.IsSolid);
                Assert.Equal(MaterialId.WoodOak, roofVoxel.Material);
            }
        }

        // 6. Physical In-World Crafting Stations (Law IV, VIII, IX)
        var anvilVoxel = world.GetVoxel(ox + 1, oy + 1, oz + 1);
        Assert.True(anvilVoxel.IsSolid);
        Assert.Equal(MaterialId.MetalIron, anvilVoxel.Material);

        var grindstoneVoxel = world.GetVoxel(ox + 3, oy + 1, oz + 1);
        Assert.True(grindstoneVoxel.IsSolid);
        Assert.Equal(MaterialId.RockSandstone, grindstoneVoxel.Material);

        // 7. Physical In-World Bronze Runic Alembic Workstation (Priority H)
        var alembicVoxel = world.GetVoxel(ox + 1, oy + 1, oz + 3);
        Assert.True(alembicVoxel.IsSolid);
        Assert.Equal(MaterialId.MetalBronze, alembicVoxel.Material);

        var crateVoxel = world.GetVoxel(ox - 1, oy + 1, oz + 1);
        Assert.True(crateVoxel.IsSolid);
        Assert.Equal(MaterialId.WoodOak, crateVoxel.Material);

        // 8. Physical In-World Forge Hearth & Quench Trough (Law IV, VIII, IX)
        var hearthVoxel = world.GetVoxel(ox + 3, oy + 1, oz + 3);
        Assert.True(hearthVoxel.IsSolid);
        Assert.Equal(MaterialId.RockBasalt, hearthVoxel.Material);

        var troughVoxel = world.GetVoxel(ox + 3, oy + 1, oz + 2);
        Assert.True(troughVoxel.IsSolid);
        Assert.Equal(MaterialId.MetalBronze, troughVoxel.Material);

        // 9. Physical In-World Blast Furnace Crucible & Sand Ingot Mold Bed (Law IV, VIII, IX)
        var moldVoxel = world.GetVoxel(ox + 1, oy + 1, oz + 2);
        Assert.True(moldVoxel.IsSolid);
        Assert.Equal(MaterialId.SoilSand, moldVoxel.Material);

        var crucibleVoxel = world.GetVoxel(ox + 2, oy + 1, oz);
        Assert.True(crucibleVoxel.IsSolid);
        Assert.Equal(MaterialId.RockObsidian, crucibleVoxel.Material);

        // 10. Physical In-World Runic Alembic Station & Cavern Flora Beds (Priority H)
        var retortVoxel = world.GetVoxel(ox - 3, oy + 1, oz + 1);
        Assert.True(retortVoxel.IsSolid);
        Assert.Equal(MaterialId.MetalCopper, retortVoxel.Material);

        var condenserVoxel = world.GetVoxel(ox - 2, oy + 1, oz + 1);
        Assert.True(condenserVoxel.IsSolid);
        Assert.Equal(MaterialId.RockGranite, condenserVoxel.Material);

        var vatVoxel = world.GetVoxel(ox - 1, oy + 1, oz + 1);
        Assert.True(vatVoxel.IsSolid);
        Assert.Equal(MaterialId.WoodOak, vatVoxel.Material);

        var runicHearthVoxel = world.GetVoxel(ox - 3, oy + 1, oz + 2);
        Assert.True(runicHearthVoxel.IsSolid);
        Assert.Equal(MaterialId.RockObsidian, runicHearthVoxel.Material);

        var plumpHelmetVoxel = world.GetVoxel(ox - 2, oy + 1, oz + 2);
        Assert.True(plumpHelmetVoxel.IsSolid);
        Assert.Equal(MaterialId.FloraPlumpHelmet, plumpHelmetVoxel.Material);

        var caveWheatVoxel = world.GetVoxel(ox - 1, oy + 1, oz + 2);
        Assert.True(caveWheatVoxel.IsSolid);
        Assert.Equal(MaterialId.FloraCaveWheat, caveWheatVoxel.Material);
    }
}
