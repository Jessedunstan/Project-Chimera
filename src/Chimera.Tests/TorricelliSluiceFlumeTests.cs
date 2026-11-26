// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: TorricelliSluiceFlumeTests.cs
// Purpose: Unit tests and zero-allocation verification for TorricelliSluiceFlumeEngine.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class TorricelliSluiceFlumeTests
{
    [Fact]
    public void TorricelliStructs_MustBeUnmanagedAndPack4Compliant()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<FlumeChuteSegmentState>());
        Assert.Equal(28, Marshal.SizeOf<FlumeChuteSegmentState>());

        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<TorricelliFlumeEngineState>());
        Assert.Equal(60, Marshal.SizeOf<TorricelliFlumeEngineState>());
    }

    [Theory]
    [InlineData(1.0f, 4.42868f)]
    [InlineData(2.0f, 6.26312f)]
    [InlineData(4.5f, 9.39467f)]
    public void TorricelliEffluxVelocity_MatchesAnalyticalHeadValues(float deltaH, float expectedVelocity)
    {
        float velocity = TorricelliSluiceFlumeEngine.CalculateTorricelliEffluxVelocity(deltaH);
        Assert.InRange(velocity, expectedVelocity - 0.05f, expectedVelocity + 0.05f);
    }

    [Fact]
    public void TorricelliEffluxVelocity_ZeroHead_YieldsZeroVelocity()
    {
        Assert.Equal(0.0f, TorricelliSluiceFlumeEngine.CalculateTorricelliEffluxVelocity(0.0f));
        Assert.Equal(0.0f, TorricelliSluiceFlumeEngine.CalculateTorricelliEffluxVelocity(-2.5f));
    }

    [Fact]
    public void VolumetricDischarge_ScalesLinearlyWithAperture()
    {
        float deltaH = 3.0f;
        float qClosed = TorricelliSluiceFlumeEngine.CalculateVolumetricDischarge(0.0f, 1.0f, 1.5f, deltaH);
        float qHalf = TorricelliSluiceFlumeEngine.CalculateVolumetricDischarge(0.5f, 1.0f, 1.5f, deltaH);
        float qFull = TorricelliSluiceFlumeEngine.CalculateVolumetricDischarge(1.0f, 1.0f, 1.5f, deltaH);

        Assert.Equal(0.0f, qClosed);
        Assert.True(qHalf > 0.0f, "Half open gate must discharge water.");
        Assert.InRange(qFull, qHalf * 1.95f, qHalf * 2.05f);
    }

    [Fact]
    public void ManningVelocity_ComputesOpenChannelSpeed()
    {
        float velocity = TorricelliSluiceFlumeEngine.CalculateManningVelocity(
            depthMeters: 0.3f,
            widthMeters: 1.0f,
            bedSlope: 0.02f,
            manningRoughness: 0.012f);

        Assert.True(velocity > 1.0f, $"Manning velocity ({velocity} m/s) on timber chute must be substantial.");
        Assert.Equal(0.0f, TorricelliSluiceFlumeEngine.CalculateManningVelocity(0.0f));
    }

    [Fact]
    public void StepFlumeHydraulics_OpenGate_DischargesAndCascadesWater()
    {
        var flume = TorricelliSluiceFlumeEngine.CreateDefault(new Vector3(-5, 10, 4));
        flume.ReservoirHeadMeters = 3.0f;
        flume.ApertureFraction = 1.0f;

        Span<FlumeChuteSegmentState> segments = stackalloc FlumeChuteSegmentState[3];
        segments[0].Position = new Vector3(-6, 10, 4);
        segments[1].Position = new Vector3(-7, 10, 4);
        segments[2].Position = new Vector3(-8, 10, 4);

        // Step for 1 second (60 ticks)
        for (int tick = 0; tick < 60; tick++)
        {
            TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref flume, segments, 1.0f / 60.0f);
        }

        Assert.Equal(1, flume.IsBladeLifted);
        Assert.True(flume.JetEffluxVelocity > 5.0f, "Efflux velocity must be > 5.0 m/s under 3m head.");
        Assert.True(flume.VolumetricDischargeRateM3S > 1.0f, "Discharge rate must be > 1.0 m^3/s.");
        Assert.True(flume.TotalVolumeDischargedM3 > 0.5f, "Total volume discharged must accumulate.");
        Assert.True(flume.ReservoirHeadMeters < 3.0f, "Reservoir head must draw down as water is discharged.");

        // Segments must be active and delivering
        Assert.Equal(1, segments[0].IsActive);
        Assert.True(segments[0].WaterDepthMeters > 0.1f);
        Assert.Equal(1, segments[2].IsAlluvialDelivery);
    }

    [Fact]
    public void ApplyFlumeVoxelUpdates_UpdatesGateBladeAndChuteVoxels()
    {
        var world = new VoxelWorld();
        int damX = 20, surfaceY = 10, damZ = 20;
        int farmX = 17, farmZ = 20;

        // Initially place dam blade and flume floors
        world.SetVoxel(damX, surfaceY + 1, damZ, Voxel.CreateSolid(MaterialId.MetalBronze));
        world.SetVoxel(damX - 1, surfaceY + 1, damZ, Voxel.Air);
        world.SetVoxel(damX - 2, surfaceY + 1, damZ, Voxel.Air);
        world.SetVoxel(damX - 3, surfaceY + 1, damZ, Voxel.Air);

        // Silt beds
        world.SetVoxel(farmX, surfaceY, farmZ - 1, Voxel.CreateSolid(MaterialId.SoilSilt));
        world.SetVoxel(farmX, surfaceY, farmZ + 1, Voxel.CreateSolid(MaterialId.SoilSilt));

        var flume = TorricelliSluiceFlumeEngine.CreateDefault(new Vector3(damX, surfaceY + 1, damZ));
        flume.ApertureFraction = 1.0f;
        flume.ReservoirHeadMeters = 3.0f;

        Span<FlumeChuteSegmentState> segments = stackalloc FlumeChuteSegmentState[3];
        for (int i = 0; i < 30; i++)
        {
            TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref flume, segments, 1.0f / 60.0f);
        }

        // Apply voxel updates
        TorricelliSluiceFlumeEngine.ApplyFlumeVoxelUpdates(in flume, segments, world, damX, surfaceY, damZ, farmX, farmZ);

        // Sluice gate blade must be lifted (fluid water passing through)
        var bladeVoxel = world.GetVoxel(damX, surfaceY + 1, damZ);
        Assert.True(bladeVoxel.IsFluid, "Lifted gate blade cell must contain flowing water.");
        Assert.Equal(MaterialId.LiquidWater, bladeVoxel.Material);

        // Chute voxels must contain flowing water
        var chuteVoxel = world.GetVoxel(damX - 1, surfaceY + 1, damZ);
        Assert.True(chuteVoxel.IsFluid, "Active flume chute cell must contain flowing water.");

        // Silt bed must be irrigated with ArableSporeSoil
        var siltVoxel = world.GetVoxel(farmX, surfaceY, farmZ - 1);
        Assert.Equal(MudSiltDepth.ArableSporeSoil, siltVoxel.CustomData.MudSilt);
    }

    [Fact]
    public void TorricelliFlumeEngine_ZeroSteadyStateHeapAllocation_Across1000Ticks()
    {
        var flume = TorricelliSluiceFlumeEngine.CreateDefault(new Vector3(-5, 10, 4));
        flume.ApertureFraction = 1.0f;

        Span<FlumeChuteSegmentState> segments = stackalloc FlumeChuteSegmentState[3];

        // Warmup
        for (int i = 0; i < 50; i++)
        {
            TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref flume, segments, 1.0f / 60.0f);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 1000; tick++)
        {
            TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref flume, segments, 1.0f / 60.0f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, afterAlloc - beforeAlloc);
    }
}
