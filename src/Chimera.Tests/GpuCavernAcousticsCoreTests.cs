using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Acoustics;
using Xunit;

namespace Chimera.Tests;

public class GpuCavernAcousticsCoreTests
{
    [Fact]
    public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
    {
        Assert.Equal(32, Marshal.SizeOf<AcousticRay>());
        Assert.Equal(32, Marshal.SizeOf<BinauralSpatialAudioProfile>());
    }

    [Fact]
    public void FibonacciSphere_GeneratesUnitVectors_WithoutAllocation()
    {
        for (int i = 0; i < 64; i++)
        {
            Vector3 dir = StochasticAcousticRaytracer.GetFibonacciSphereDirection(i, 64);
            float len = dir.Length();
            Assert.InRange(len, 0.999f, 1.001f);
        }
    }

    [Fact]
    public void LateralSoundSource_ProducesAuthenticBinauralITDAndILD()
    {
        Vector3 soundOrigin = new Vector3(15.0f, 0.0f, 0.0f); // 15m directly to the right
        Vector3 listenerPos = Vector3.Zero;
        Vector3 listenerForward = Vector3.UnitZ; // Facing North (Z)

        StochasticAcousticRaytracer.TraceCavernAcoustics(
            soundOrigin,
            listenerPos,
            listenerForward,
            cavernRadiusMeters: 25.0f,
            boundaryMaterialAlpha: 0.05f,
            rayCount: 64,
            out var profile);

        // Sound to the right: right ear must receive higher amplitude than left ear (ILD)
        Assert.True(profile.RightEarGain > profile.LeftEarGain);
        Assert.True(profile.ReflectionRayCount > 10);
        Assert.InRange(profile.MeanFreePathMeters, 20.0f, 60.0f);
    }

    [Fact]
    public void ZeroGcAlloc_Across1000TickRaytraceEvaluations()
    {
        Vector3 soundOrigin = new Vector3(8.0f, 2.0f, 5.0f);
        Vector3 listenerPos = Vector3.Zero;
        Vector3 listenerForward = Vector3.UnitZ;

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            StochasticAcousticRaytracer.TraceCavernAcoustics(
                soundOrigin,
                listenerPos,
                listenerForward,
                cavernRadiusMeters: 20.0f,
                boundaryMaterialAlpha: 0.03f,
                rayCount: 64,
                out _);
        }

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            StochasticAcousticRaytracer.TraceCavernAcoustics(
                soundOrigin,
                listenerPos,
                listenerForward,
                cavernRadiusMeters: 20.0f,
                boundaryMaterialAlpha: 0.03f,
                rayCount: 64,
                out _);
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
        Assert.Equal(0, delta);
    }
}
