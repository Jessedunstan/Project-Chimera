using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// The shelter dam reservoir and the irrigation canal must get their intended water depths (7, and 4/3/2).
/// Before the fix the depth went into the glow argument of Voxel.CreateFluid, so every cell had depth 7 and a glow.
/// </summary>
public class ShelterCanalDepthTests
{
    private const int OriginX = 0, OriginY = 60, OriginZ = 0;

    private static Voxel WaterAt(VoxelWorld world, int x) => world.GetVoxel(x, OriginY + 1, OriginZ + 4);

    [Fact]
    public void BuiltShelter_ReservoirAndCanal_HaveTheirIntendedDepths_AndNoGlow()
    {
        var world = new VoxelWorld();
        VoxelShelterBuilder.ConstructShelter(world, OriginX, OriginY, OriginZ);

        // Reservoir upstream of the sluice dam (damX = originX - 5, cells damX + 1 .. damX + 3).
        for (int x = OriginX - 4; x <= OriginX - 2; x++)
        {
            Voxel v = WaterAt(world, x);
            Assert.Equal(MaterialId.LiquidWater, v.Material);
            Assert.Equal(7, v.CustomData.StrainQuantum);
            Assert.Equal(0, v.Bioluminescence);
        }

        // Irrigation canal (farmX = originX - 8, cells farmX, farmX - 1, farmX - 2).
        int[] canalDepths = { 4, 3, 2 };
        for (int i = 0; i < canalDepths.Length; i++)
        {
            Voxel v = WaterAt(world, OriginX - 8 - i);
            Assert.Equal(MaterialId.LiquidWater, v.Material);
            Assert.Equal(canalDepths[i], v.CustomData.StrainQuantum);
            Assert.Equal(0, v.Bioluminescence);
        }
    }

    [Fact]
    public void SteamVent_MagmaBed_IsFullAndEmissive_WithNoBioluminescenceGlow()
    {
        var world = new VoxelWorld();
        VoxelShelterBuilder.ConstructGeothermalSteamVent(world, OriginX, OriginY, OriginZ);

        // Before the fix the depth 7 went into the glow argument. Magma glows by its material, not by bioluminescence.
        Voxel magma = world.GetVoxel(OriginX, OriginY - 1, OriginZ);
        Assert.Equal(MaterialId.LiquidMagma, magma.Material);
        Assert.Equal(7, magma.CustomData.StrainQuantum);
        Assert.Equal(0, magma.Bioluminescence);
        Assert.True(magma.IsEmissive);
    }
}
