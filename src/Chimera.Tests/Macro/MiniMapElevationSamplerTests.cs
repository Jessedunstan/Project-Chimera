using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public class MiniMapElevationSamplerTests
{
    [Fact]
    public void MiniMapSampler_EvaluatesElevationColorsCorrectly()
    {
        // Water
        var deepWater = MiniMapElevationSampler.EvaluateElevationColor(40);
        Assert.True(deepWater.B > deepWater.R && deepWater.B > deepWater.G);

        // Shore Sand
        var shore = MiniMapElevationSampler.EvaluateElevationColor(57);
        Assert.True(shore.R > 180 && shore.G > 160);

        // Lowland Grass
        var grass = MiniMapElevationSampler.EvaluateElevationColor(75);
        Assert.True(grass.G > grass.R && grass.G > grass.B);

        // Alpine Snow
        var snow = MiniMapElevationSampler.EvaluateElevationColor(150);
        Assert.True(snow.R > 200 && snow.G > 200 && snow.B > 200);
    }

    [Fact]
    public void MiniMapSampler_FillsDestinationRgbaBuffer_WithCircularAlphaMask()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(1337);
        const int resolution = 32;
        byte[] buffer = new byte[resolution * resolution * 4];

        MiniMapElevationSampler.SampleRgbaBuffer(stratigraphy, 0, 0, 64, resolution, buffer.AsSpan());

        // Center pixel should be solid within the circle
        int centerPixelIndex = ((resolution / 2) * resolution + (resolution / 2)) * 4;
        byte centerAlpha = buffer[centerPixelIndex + 3];
        Assert.True(centerAlpha > 200, $"Center pixel alpha should be high, was: {centerAlpha}");

        // Corner pixel (0, 0) is outside the inscribed circle -> alpha must be 0
        int cornerPixelIndex = 0;
        Assert.Equal(0, buffer[cornerPixelIndex + 3]);

        // Corner pixel (resolution - 1, resolution - 1) -> alpha must be 0
        int farCornerPixelIndex = ((resolution - 1) * resolution + (resolution - 1)) * 4;
        Assert.Equal(0, buffer[farCornerPixelIndex + 3]);
    }

    [Fact]
    public void MiniMapSampler_ThrowsOnSmallBuffer()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(1337);
        byte[] tooSmall = new byte[100];

        Assert.Throws<ArgumentException>(() =>
        {
            MiniMapElevationSampler.SampleRgbaBuffer(stratigraphy, 0, 0, 64, 32, tooSmall.AsSpan());
        });
    }

    [Fact]
    public void MiniMapSampler_IsDeterministicForSameSeedAndCenter()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(42);
        const int resolution = 16;
        byte[] buffer1 = new byte[resolution * resolution * 4];
        byte[] buffer2 = new byte[resolution * resolution * 4];

        MiniMapElevationSampler.SampleRgbaBuffer(stratigraphy, 100, 200, 64, resolution, buffer1.AsSpan());
        MiniMapElevationSampler.SampleRgbaBuffer(stratigraphy, 100, 200, 64, resolution, buffer2.AsSpan());

        Assert.Equal(buffer1, buffer2);
    }

    [Fact]
    public void MiniMapSampler_MultiBiomeFogOfWar_SwitchesToSubterraneanSonar_AndTracksExploration()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(1337);
        var cavernGen = new DfCavernStratigraphyGenerator(1337);
        var voxelWorld = new VoxelWorld();
        var fogOfWar = new SubterraneanFogOfWarEngine(voxelWorld);

        const int resolution = 32;
        byte[] buffer = new byte[resolution * resolution * 4];

        // 1. Completely unexplored world with FogOfWar enforced -> 0% explored
        MiniMapElevationSampler.SampleMultiBiomeFogOfWarBuffer(
            stratigraphy,
            cavernGen,
            fogOfWar,
            centerWorldX: 0,
            centerWorldY: 0, // Subterranean Cavern 1 depth
            centerWorldZ: 0,
            radiusMeters: 32,
            resolution: resolution,
            enforceFogOfWar: true,
            destinationRgba: buffer.AsSpan(),
            out bool isSubterranean,
            out float exploredPctUnrevealed);

        Assert.True(isSubterranean);
        Assert.Equal(0.0f, exploredPctUnrevealed, 1);

        // 2. Reveal center voxel at (0, 0, 0) -> center chunk becomes discovered
        fogOfWar.SetDiscoveryState(0, 0, 0, DiscoveryState.ActiveLineOfSight);

        MiniMapElevationSampler.SampleMultiBiomeFogOfWarBuffer(
            stratigraphy,
            cavernGen,
            fogOfWar,
            centerWorldX: 0,
            centerWorldY: 0,
            centerWorldZ: 0,
            radiusMeters: 32,
            resolution: resolution,
            enforceFogOfWar: true,
            destinationRgba: buffer.AsSpan(),
            out bool isSubterraneanAfter,
            out float exploredPctRevealed);

        Assert.True(isSubterraneanAfter);
        Assert.True(exploredPctRevealed > 0.0f, $"Expected > 0% explored after chunk discovery, got {exploredPctRevealed}%");
    }
}
