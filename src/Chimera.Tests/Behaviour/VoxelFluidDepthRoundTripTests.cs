using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Behaviour;

/// <summary>
/// Found by the shelter farm canal test: Voxel.CreateFluid rounded the fluid volume, but FluidDepth1To7 takes the ceiling.
/// The depths 2, 4 and 6 then read back one level too deep (2 became 3), and the canal lost its downstream slope.
/// </summary>
public sealed class VoxelFluidDepthRoundTripTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void CreateFluid_WithADepth_ReadsBackTheSameDepth(byte depth)
    {
        Voxel water = Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: depth);

        Assert.Equal(depth, water.FluidDepth1To7);
    }
}
