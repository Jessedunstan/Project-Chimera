using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests;

public class CavernReverbCoreTests
{
    [Fact]
    public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
    {
        Assert.Equal(28, Marshal.SizeOf<CavernAcousticSampleRecord>());
        Assert.Equal(24, Marshal.SizeOf<CavernReverbParameters>());
    }

    [Fact]
    public void SabineReverberation_GraniteVault_ProducesLongCathedralDecay()
    {
        // 4,000 m^3 vaulted granite hall with 1,600 m^2 boundary area, alpha = 0.02
        var sample = CavernAcousticSampleRecord.Create(
            volume: 4000.0f,
            surfaceArea: 1600.0f,
            meanAlpha: 0.02f,
            meanWallDist: 10.0f,
            dominantMaterial: MaterialId.RockGranite,
            faceCount: 6,
            hasWater: false,
            tempK: 288.15f);

        CavernReverbImpulseEngine.ComputeReverb(in sample, out var reverb);

        Assert.Equal(1, reverb.IsValid);
        Assert.Equal(0, reverb.IsEyringModelUsed); // Alpha < 0.20 uses Sabine
        Assert.True(reverb.ReverberationTimeRt60Sec >= 8.0f); // Long echoing cathedral reverb
        Assert.True(reverb.WetMixRatio > 0.5f); // High wet mix
        Assert.True(reverb.EarlyReflectionDelayMs > 40.0f); // Audible early reflections
    }

    [Fact]
    public void EyringReverberation_FungalSporeCavern_DampensAcoustics()
    {
        // Damp fungal cavern with high absorption alpha = 0.35
        var sample = CavernAcousticSampleRecord.Create(
            volume: 1200.0f,
            surfaceArea: 800.0f,
            meanAlpha: 0.35f,
            meanWallDist: 4.5f,
            dominantMaterial: MaterialId.FloraPlumpHelmet,
            faceCount: 6,
            hasWater: true,
            tempK: 285.0f);

        CavernReverbImpulseEngine.ComputeReverb(in sample, out var reverb);

        Assert.Equal(1, reverb.IsValid);
        Assert.Equal(1, reverb.IsEyringModelUsed); // Alpha >= 0.20 uses Eyring-Norris
        Assert.True(reverb.ReverberationTimeRt60Sec < 1.0f); // Fast decay, deadened acoustics
        Assert.True(reverb.LowPassCutoffHz < 15000.0f); // HF absorption damping
    }

    [Fact]
    public void ZeroGcAlloc_Across1000TickReverbEvaluations()
    {
        var sample = CavernAcousticSampleRecord.Create(
            volume: 2500.0f,
            surfaceArea: 1200.0f,
            meanAlpha: 0.05f,
            meanWallDist: 8.0f,
            dominantMaterial: MaterialId.RockSandstone,
            faceCount: 6);

        // Warm up JIT
        for (int i = 0; i < 20; i++)
        {
            CavernReverbImpulseEngine.ComputeReverb(in sample, out _);
        }

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            CavernReverbImpulseEngine.ComputeReverb(in sample, out _);
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
        Assert.Equal(0, delta);
    }
}
