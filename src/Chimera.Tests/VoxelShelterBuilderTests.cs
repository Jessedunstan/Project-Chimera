using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class VoxelShelterBuilderTests
{
    [Fact]
    public void FloorCentreFeet_IsAStandPositionWithHeadRoom_InsideTheMainRoom()
    {
        // Before: respawn and the /test spawn, radiance, shock and wind targets used the shelter origin, a wall corner.
        var world = new VoxelWorld();
        const int ox = 10, oy = 20, oz = 10;
        VoxelShelterBuilder.ConstructShelter(world, ox, oy, oz);
        Assert.True(world.GetVoxel(ox, oy + 1, oz).IsSolid, "Control: the shelter origin is a wall corner.");

        var feet = VoxelShelterBuilder.FloorCentreFeet(ox, oy, oz);
        int x = (int)MathF.Floor(feet.X), z = (int)MathF.Floor(feet.Z);
        Assert.True(Chimera.Core.Navigation.VoxelPathfinder.IsValidStandPosition(world, x, (int)feet.Y - 1, z), $"No stand position at {feet}.");
        Assert.True(world.GetVoxel(x, oy + 3, z).IsAir, "The third cell of head room must be free.");
        var hero = new System.Numerics.Vector3(0.29f, 0.775f, 0.29f); // the Hero body (CameraController.PlayerWidth, PlayerHeight)
        Assert.False(Chimera.Core.Physics.AabbVoxelCollider.Overlaps(world, Chimera.Core.Physics.Aabb.FromFeetCenter(feet, hero)), $"The Hero body at {feet} is inside a voxel.");
    }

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

        // 11. Multi-Level Vertical Mine Shaft & Headframe Cable Hoist (Scenario 33)
        int shaftX = ox + 2;
        int shaftZ = oz - 3;
        // Central column must be Air descending down to bottom
        Assert.True(world.GetVoxel(shaftX, oy, shaftZ).IsAir, "Shaft portal at surface must be Air!");
        Assert.True(world.GetVoxel(shaftX, oy - 1, shaftZ).IsAir, "Shaft interior must be Air!");
        // Guide timber on west face
        Assert.Equal(MaterialId.WoodOak, world.GetVoxel(shaftX - 1, oy - 1, shaftZ).Material);
        // Headframe sheave pulley atop crown
        Assert.Equal(MaterialId.MetalIron, world.GetVoxel(shaftX, oy + 4, shaftZ).Material);
        // Surface winch spool
        Assert.Equal(MaterialId.MetalBronze, world.GetVoxel(shaftX - 1, oy + 1, shaftZ).Material);

        // 12. Geothermal Steam Vent & Turbine (Scenario 40)
        int ventX = ox + 5;
        int ventZ = oz - 4;
        Assert.True(world.GetVoxel(ventX, oy, ventZ).IsAir, "Steam vent throat must be open Air!");
        Assert.Equal(MaterialId.RockBasalt, world.GetVoxel(ventX - 1, oy, ventZ).Material);
        Assert.Equal(MaterialId.RockBasalt, world.GetVoxel(ventX + 1, oy, ventZ).Material);
        Assert.Equal(MaterialId.LiquidMagma, world.GetVoxel(ventX, oy - 1, ventZ).Material);
        Assert.Equal(MaterialId.MetalBronze, world.GetVoxel(ventX + 1, oy + 1, ventZ).Material);
        Assert.Equal(MaterialId.MetalSteel, world.GetVoxel(ventX, oy + 1, ventZ - 1).Material);

        // 13. Hydrostatic Sluice Dam & Pressure Flume (Scenario 01)
        int damX = ox - 5;
        int damZ = oz + 4;
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(damX, oy, damZ).Material);
        Assert.Equal(MaterialId.MetalBronze, world.GetVoxel(damX, oy + 1, damZ).Material);
        Assert.Equal(MaterialId.MetalSteel, world.GetVoxel(damX, oy + 2, damZ).Material);
        Assert.Equal(MaterialId.LiquidWater, world.GetVoxel(damX + 1, oy + 1, damZ).Material);
        Assert.Equal(MaterialId.WoodOak, world.GetVoxel(damX - 1, oy, damZ).Material);

        // 14. Alluvial Silt Floodplain Agriculture & Riparian Terrace (Scenario 35)
        int farmX = ox - 8;
        int farmZ = oz + 4;
        var siltVoxel = world.GetVoxel(farmX - 1, oy, farmZ - 1);
        Assert.Equal(MaterialId.SoilSilt, siltVoxel.Material);
        Assert.Equal(MudSiltDepth.ArableSporeSoil, siltVoxel.CustomData.MudSilt);
        Assert.Equal(MaterialId.FloraPlumpHelmet, world.GetVoxel(farmX - 1, oy + 1, farmZ - 1).Material);
        Assert.Equal(MaterialId.FloraCaveWheat, world.GetVoxel(farmX - 1, oy + 1, farmZ + 1).Material);
        Assert.Equal(MaterialId.LiquidWater, world.GetVoxel(farmX - 1, oy + 1, farmZ).Material);

        // 15. Physical Overshot Waterwheel & Workshop Axle Line (Scenario 39)
        int wheelX = ox - 7;
        int wheelZ = oz + 4;
        Assert.Equal(MaterialId.MetalBronze, world.GetVoxel(wheelX, oy + 2, wheelZ).Material); // Bronze Hub
        Assert.Equal(MaterialId.WoodOak, world.GetVoxel(wheelX, oy + 3, wheelZ).Material); // Crown paddle
        Assert.Equal(MaterialId.MetalIron, world.GetVoxel(wheelX, oy + 1, wheelZ - 1).Material); // Pillow block
        Assert.Equal(MaterialId.WoodOak, world.GetVoxel(wheelX, oy + 2, wheelZ - 3).Material); // Horizontal drive shaft
        Assert.Equal(MaterialId.MetalBronze, world.GetVoxel(wheelX, oy + 2, wheelZ - 4).Material); // Gearbox
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(wheelX, oy + 2, wheelZ - 5).Material); // Millstone runner
    }
}
