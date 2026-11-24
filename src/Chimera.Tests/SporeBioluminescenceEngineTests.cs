using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Flora;
using Xunit;

namespace Chimera.Tests;

public class SporeBioluminescenceEngineTests
{
    [Fact]
    public void StructPacking_SporeEmitterNode_MustBeBlittableAndExpectedSize()
    {
        int emitterSize = Marshal.SizeOf<SporeEmitterNode>();
        int sampleSize = Marshal.SizeOf<CavernLightGradientSample>();

        // Assert 4-byte packed memory invariants
        Assert.Equal(56, emitterSize);
        Assert.Equal(32, sampleSize);
    }

    [Fact]
    public void ZeroAllocation_Across1000Ticks_MustHaveZeroGcDelta()
    {
        Span<SporeEmitterNode> emitters = stackalloc SporeEmitterNode[4];
        emitters[0] = SporeBioluminescenceEngine.CreateEmitter(1, new Vector3(0, 0, 0), DfSubterraneanFloraType.PlumpHelmet);
        emitters[1] = SporeBioluminescenceEngine.CreateEmitter(2, new Vector3(2, 0, 0), DfSubterraneanFloraType.TowerCap);
        emitters[2] = SporeBioluminescenceEngine.CreateEmitter(3, new Vector3(0, 0, 2), DfSubterraneanFloraType.CaveWheat);
        emitters[3] = SporeBioluminescenceEngine.CreateEmitter(4, new Vector3(2, 0, 2), DfSubterraneanFloraType.NetherCap);

        var queryPos = new Vector3(1.0f, 0.5f, 1.0f);

        // Warm up JIT
        for (int i = 0; i < 10; i++)
        {
            for (int e = 0; e < emitters.Length; e++)
            {
                SporeBioluminescenceEngine.StepEmitterMicroTick(ref emitters[e], (ulong)i, 0.85f);
            }
            _ = SporeBioluminescenceEngine.SampleCavernLightingGradient(emitters, in queryPos);
        }

        // Measure steady-state heap allocations
        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 1000; tick++)
        {
            ulong tickIndex = (ulong)tick;
            for (int e = 0; e < emitters.Length; e++)
            {
                SporeBioluminescenceEngine.StepEmitterMicroTick(ref emitters[e], tickIndex, 0.88f);
            }
            var sample = SporeBioluminescenceEngine.SampleCavernLightingGradient(emitters, in queryPos);
            Assert.True(sample.TotalIlluminanceLux > 0.0f);
        }

        long afterBytes = GC.GetAllocatedBytesForCurrentThread();
        long delta = afterBytes - beforeBytes;

        Assert.Equal(0L, delta);
    }

    [Fact]
    public void HumidityThreshold_Below40Percent_MustSuppressLuminescence()
    {
        var emitter = SporeBioluminescenceEngine.CreateEmitter(1, Vector3.Zero, DfSubterraneanFloraType.PlumpHelmet, growthStage: 2, humidityRatio: 0.35f);
        SporeBioluminescenceEngine.StepEmitterMicroTick(ref emitter, 100, 0.35f);

        var queryPos = new Vector3(0.5f, 0, 0);
        float luxAt35Percent = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, in queryPos);

        Assert.Equal(0, emitter.IsActive);
        Assert.Equal(0.0f, luxAt35Percent);

        // Scale humidity above threshold (85% RH)
        SporeBioluminescenceEngine.StepEmitterMicroTick(ref emitter, 101, 0.85f);
        float luxAt85Percent = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, in queryPos);

        Assert.Equal(1, emitter.IsActive);
        Assert.True(luxAt85Percent > 1.0f);
    }

    [Fact]
    public void DistanceFalloff_BeerLambertDecay_MustBeMonotonicallyDecreasing()
    {
        var emitter = SporeBioluminescenceEngine.CreateEmitter(10, Vector3.Zero, DfSubterraneanFloraType.TowerCap, growthStage: 2, humidityRatio: 0.90f);

        float lux05 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, new Vector3(0.5f, 0, 0));
        float lux10 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, new Vector3(1.0f, 0, 0));
        float lux25 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, new Vector3(2.5f, 0, 0));
        float lux50 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, new Vector3(5.0f, 0, 0));
        float luxOutside = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, new Vector3(15.0f, 0, 0));

        Assert.True(lux05 > lux10);
        Assert.True(lux10 > lux25);
        Assert.True(lux25 > lux50);
        Assert.Equal(0.0f, luxOutside);
    }

    [Fact]
    public void SpeciesChromaticity_PlumpHelmetAndTowerCap_EmitAuthenticSpectra()
    {
        var plump = SporeBioluminescenceEngine.CreateEmitter(1, Vector3.Zero, DfSubterraneanFloraType.PlumpHelmet);
        var tower = SporeBioluminescenceEngine.CreateEmitter(2, Vector3.Zero, DfSubterraneanFloraType.TowerCap);
        var nether = SporeBioluminescenceEngine.CreateEmitter(3, Vector3.Zero, DfSubterraneanFloraType.NetherCap);

        // Plump Helmet: Deep teal-cyan (Blue > Red, Green > Red)
        Assert.True(plump.LightColorRgb.Z > plump.LightColorRgb.X);
        Assert.True(plump.LightColorRgb.Y > plump.LightColorRgb.X);

        // Tower Cap: Pale spectral ghost-green (Green dominates)
        Assert.True(tower.LightColorRgb.Y > tower.LightColorRgb.X);
        Assert.True(tower.LightColorRgb.Y > tower.LightColorRgb.Z);

        // Nether Cap: Radiant azure-blue (Blue dominates)
        Assert.True(nether.LightColorRgb.Z > nether.LightColorRgb.X);
        Assert.True(nether.LightColorRgb.Z > nether.LightColorRgb.Y);
    }

    [Fact]
    public void CompositeCavernGradient_MultipleEmitters_AccumulatesAccurately()
    {
        Span<SporeEmitterNode> emitters = stackalloc SporeEmitterNode[2];
        emitters[0] = SporeBioluminescenceEngine.CreateEmitter(1, new Vector3(0, 0, 0), DfSubterraneanFloraType.PlumpHelmet, growthStage: 2, humidityRatio: 0.90f);
        emitters[1] = SporeBioluminescenceEngine.CreateEmitter(2, new Vector3(4, 0, 0), DfSubterraneanFloraType.CaveWheat, growthStage: 2, humidityRatio: 0.90f);

        var queryPos = new Vector3(2, 0, 0);

        float lux0 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitters[0], in queryPos);
        float lux1 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitters[1], in queryPos);

        var sample = SporeBioluminescenceEngine.SampleCavernLightingGradient(emitters, in queryPos);

        Assert.True(lux0 > 0.0f);
        Assert.True(lux1 > 0.0f);
        Assert.Equal(lux0 + lux1, sample.TotalIlluminanceLux, 4);
        Assert.True(sample.SporeCloudAerosolDensity > 0.0f);
    }
}
