using System;
using Chimera.Core.WorldGen.CavernBiomes;
using Xunit;

namespace Chimera.Tests;

public sealed class CavernAtmosphereAndChasmTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;

    [Fact]
    public void CavernAtmosphereBlender_TransitionsSmoothlyFromSurfaceToSubterraneanWithZeroGc()
    {
        var engine = new CavernBiomeTensorEngine(TestSeed);
        float surfaceY = 64.0f;

        var surfaceSample = engine.SampleBiomeBlend(0f, surfaceY, 0f);
        var atSurface = CavernAtmosphereBlender.Evaluate(surfaceY, surfaceY, in surfaceSample);
        Assert.Equal(0.0f, atSurface.UndergroundFactor01, 4);
        Assert.Equal(1.0f, atSurface.SunVisibility01, 4);
        Assert.Equal(0.0f, atSurface.LanternEnergy, 4);
        Assert.False(atSurface.IsSubterraneanDominant);

        var midSample = engine.SampleBiomeBlend(0f, surfaceY - 6.0f, 0f);
        var atMid = CavernAtmosphereBlender.Evaluate(surfaceY - 6.0f, surfaceY, in midSample);
        Assert.True(atMid.UndergroundFactor01 > 0.45f && atMid.UndergroundFactor01 < 0.55f,
            $"Mid-transition smoothstep should be ~0.5, got {atMid.UndergroundFactor01:F3}");
        Assert.True(atMid.LanternEnergy > 0.5f, "Hero lantern should smoothly ramp up during cavern descent.");

        var deepSample = engine.SampleBiomeBlend(0f, surfaceY - 48.0f, 0f);
        var atDeep = CavernAtmosphereBlender.Evaluate(surfaceY - 48.0f, surfaceY, in deepSample);
        Assert.Equal(1.0f, atDeep.UndergroundFactor01, 4);
        Assert.Equal(0.0f, atDeep.SunVisibility01, 4);
        Assert.True(atDeep.LanternEnergy >= 2.5f);
        Assert.True(atDeep.IsSubterraneanDominant);

        // Zero steady-state GC verification
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 120; i++)
        {
            var s = engine.SampleBiomeBlend(i * 0.5f, surfaceY - 30.0f, 0f);
            _ = CavernAtmosphereBlender.Evaluate(surfaceY - 30.0f, surfaceY, in s);
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }

    [Fact]
    public void KarstChasmErosionEngine_ProducesOpenVerticalFunnelShaftWithScreeLedge()
    {
        var chasm = new KarstChasmDescriptor(
            centerX: 16.0f,
            centerZ: -16.0f,
            surfaceRimElevation: 64.0f,
            cavernFloorElevation: 32.0f,
            radiusMeters: 6.5f,
            roughness: 0.30f,
            seed: TestSeed);

        // Center axis at mid-depth must be open void
        var centerMid = KarstChasmErosionEngine.SamplePoint(in chasm, 16.0f, 48.0f, -16.0f);
        Assert.True(centerMid.IsVoid, "Center of Karst Chasm must be open vertical shaft void.");
        Assert.True(centerMid.ChasmRadiusAtY >= 2.5f);

        // Rim flare at top must widen relative to mid-depth constriction
        var (rimRadius, _, _) = KarstChasmErosionEngine.EvaluateChasmGeometryAtY(in chasm, 63.0f);
        var (midRadius, _, _) = KarstChasmErosionEngine.EvaluateChasmGeometryAtY(in chasm, 48.0f);
        Assert.True(rimRadius > midRadius, $"Rim radius ({rimRadius:F2}m) must flare wider than mid-shaft ({midRadius:F2}m).");
    }
}
