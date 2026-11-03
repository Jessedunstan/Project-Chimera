using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class GeologicalCavernTests
{
    [Fact]
    public void GeologicalStratigraphy_SinglePassCaverns_PreservesSolidMountainRoof()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(1337UL);

        // Verify across a wide grid that the mountain roof (top 8 meters below surface) remains 100% solid
        for (int x = -32; x <= 32; x += 8)
        {
            for (int z = -32; z <= 32; z += 8)
            {
                int surfaceY = stratigraphy.GetSurfaceElevation(x, z);

                // Check top 8 meters (surfaceY down to surfaceY - 7)
                for (int y = surfaceY; y >= surfaceY - 7; y--)
                {
                    var sample = stratigraphy.SampleVoxel(x, y, z);
                    Assert.True(sample.IsSolid, $"Expected solid mountain roof at ({x}, {y}, {z}), surface is {surfaceY}, got {sample.LayerType}");
                    Assert.False(sample.IsAir, $"Roof at ({x}, {y}, {z}) should never be air");
                }
            }
        }
    }

    [Fact]
    public void GeologicalStratigraphy_DeepSubterraneanZones_CarvesCaverns()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(1337UL);

        // Across deep subterranean layers (Y: 10 to 50), at least some air cavern voxels should exist
        int cavernVoxelCount = 0;
        int totalSampled = 0;

        for (int x = -48; x <= 48; x += 4)
        {
            for (int z = -48; z <= 48; z += 4)
            {
                int surfaceY = stratigraphy.GetSurfaceElevation(x, z);
                for (int y = 12; y <= 48; y += 4)
                {
                    if (surfaceY - y >= 8)
                    {
                        totalSampled++;
                        var sample = stratigraphy.SampleVoxel(x, y, z);
                        if (sample.IsAir)
                        {
                            cavernVoxelCount++;
                        }
                    }
                }
            }
        }

        Assert.True(totalSampled > 0);
        Assert.True(cavernVoxelCount > 0, "Expected subterranean cavern air pockets in deep stratigraphy");
    }
}
