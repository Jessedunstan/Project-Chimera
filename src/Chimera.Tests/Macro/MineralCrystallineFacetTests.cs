using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public class MineralCrystallineFacetTests
{
    [Fact]
    public void MineralProperties_GemOpalAndLapis_AreProperlyRegisteredInCore()
    {
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.GemOpal, out var opalProps));
        Assert.Equal(MaterialCategory.Gem, opalProps.Category);
        Assert.Equal(2100f, opalProps.SolidDensity);

        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.GemLapisLazuli, out var lapisProps));
        Assert.Equal(MaterialCategory.Gem, lapisProps.Category);
        Assert.Equal(2800f, lapisProps.SolidDensity);
    }

    [Fact]
    public void VoxelColorPalette_HasAuthenticGemColors()
    {
        var opalColor = VoxelColorPalette.GetBaseColor(MaterialId.GemOpal);
        Assert.True(opalColor.X > 0.85f && opalColor.Y > 0.85f && opalColor.Z > 0.85f);

        var lapisColor = VoxelColorPalette.GetBaseColor(MaterialId.GemLapisLazuli);
        Assert.True(lapisColor.Z > 0.65f && lapisColor.X < 0.25f);

        var diamondColor = VoxelColorPalette.GetBaseColor(MaterialId.GemDiamond);
        Assert.True(diamondColor.X > 0.90f && diamondColor.Y > 0.90f && diamondColor.Z > 0.90f);
    }
}
