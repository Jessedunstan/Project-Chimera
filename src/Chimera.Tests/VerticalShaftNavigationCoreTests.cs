using System;
using System.Runtime.InteropServices;
using Chimera.Core.Navigation;
using Xunit;

namespace Chimera.Tests;

public class VerticalShaftNavigationCoreTests
{
    [Fact]
    public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
    {
        Assert.Equal(28, Marshal.SizeOf<VerticalShaftDescriptor>());
        Assert.Equal(20, Marshal.SizeOf<VerticalTransitResult>());
        Assert.Equal(48, Marshal.SizeOf<VerticalTransitPlan>());
    }

    [Fact]
    public void GravityChute_DownwardsTraversable_FreefallKinematicsVerified()
    {
        // 40m vertical shaft drop with 2m water cushion at the bottom
        var chute = VerticalShaftDescriptor.Create(
            shaftId: 101,
            bottomY: 0,
            topY: 40,
            centerX: 10,
            centerZ: 10,
            width: 2,
            modality: VerticalShaftModality.GravityChuteWaterBrake,
            atmosphere: ShaftAtmosphereState.ClearAir,
            waterCushionDepth: 2);

        VerticalShaftTransitEngine.EvaluateTransit(
            in chute,
            VerticalTransitDirection.Descending,
            actorMassKg: 80.0f,
            out var result);

        Assert.True(result.Traversable);
        Assert.False(result.HasInjuryRisk);

        // Theoretical freefall time: sqrt(2 * 40 / 9.81) ~ 2.856s (+ 0.8s water splash = ~3.656s)
        Assert.InRange(result.DurationSeconds, 3.5f, 3.8f);
        Assert.InRange(result.TerminalVelocityMps, 27.0f, 29.0f);
    }

    [Fact]
    public void GravityChute_InsufficientWaterCushion_FlagsBluntInjuryRisk()
    {
        // 40m vertical shaft with zero water cushion at the base
        var deathPit = VerticalShaftDescriptor.Create(
            shaftId: 102,
            bottomY: 0,
            topY: 40,
            centerX: 10,
            centerZ: 10,
            width: 1,
            modality: VerticalShaftModality.GravityChuteWaterBrake,
            atmosphere: ShaftAtmosphereState.ClearAir,
            waterCushionDepth: 0);

        VerticalShaftTransitEngine.EvaluateTransit(
            in deathPit,
            VerticalTransitDirection.Descending,
            actorMassKg: 80.0f,
            out var result);

        Assert.True(result.Traversable);
        Assert.True(result.HasInjuryRisk);
        Assert.True(result.ImpactForceNewtons > 50000.0f);
    }

    [Fact]
    public void GravityChute_UpwardsTraversable_IsStrictlyZero()
    {
        var chute = VerticalShaftDescriptor.Create(
            shaftId: 103,
            bottomY: 0,
            topY: 30,
            centerX: 5,
            centerZ: 5,
            width: 2,
            modality: VerticalShaftModality.GravityChuteWaterBrake,
            waterCushionDepth: 2);

        VerticalShaftTransitEngine.EvaluateTransit(
            in chute,
            VerticalTransitDirection.Ascending,
            actorMassKg: 80.0f,
            out var result);

        // Cannot fall upwards!
        Assert.False(result.Traversable);
        Assert.True(float.IsPositiveInfinity(result.DurationSeconds));
    }

    [Fact]
    public void LadderAndSpiralStairs_BidirectionalTraversal_WithMetabolicEnergyWork()
    {
        var ladder = VerticalShaftDescriptor.Create(
            shaftId: 201,
            bottomY: 0,
            topY: 20,
            centerX: 0,
            centerZ: 0,
            width: 1,
            modality: VerticalShaftModality.Ladder);

        VerticalShaftTransitEngine.EvaluateTransit(in ladder, VerticalTransitDirection.Ascending, 80.0f, out var upResult);
        VerticalShaftTransitEngine.EvaluateTransit(in ladder, VerticalTransitDirection.Descending, 80.0f, out var downResult);

        Assert.True(upResult.Traversable);
        Assert.True(downResult.Traversable);

        // Ascending takes longer and burns significantly more Joules than descending
        Assert.True(upResult.DurationSeconds > downResult.DurationSeconds);
        Assert.True(upResult.EnergyCostJoules > downResult.EnergyCostJoules * 3.0f);
    }

    [Fact]
    public void MultiLevelRouter_GreedyVerticalMultiHop_ConnectsSurfaceToDeepCavern()
    {
        var router = new MultiLevelShaftPortalRouter();

        // Shaft 1: Surface (Y=64) down to Subterranean Bunker (Y=32) via Spiral Stairs
        router.RegisterShaft(VerticalShaftDescriptor.Create(
            shaftId: 1, bottomY: 32, topY: 64, centerX: 0, centerZ: 0, width: 2,
            modality: VerticalShaftModality.SpiralStaircase));

        // Shaft 2: Bunker (Y=32) down to Cavern Layer 1 (Y=0) via Gravity Chute with Water Brake
        router.RegisterShaft(VerticalShaftDescriptor.Create(
            shaftId: 2, bottomY: 0, topY: 32, centerX: 4, centerZ: 0, width: 2,
            modality: VerticalShaftModality.GravityChuteWaterBrake, waterCushionDepth: 2));

        // Shaft 3: Cavern Layer 1 (Y=0) down to Deep Cavern 2 (Y=-64) via Ladder
        router.RegisterShaft(VerticalShaftDescriptor.Create(
            shaftId: 3, bottomY: -64, topY: 0, centerX: 8, centerZ: 0, width: 1,
            modality: VerticalShaftModality.Ladder));

        // Shaft 4: Deep Cavern 2 (Y=-64) down to Magma Sea (Y=-128) via Mechanical Hoist
        router.RegisterShaft(VerticalShaftDescriptor.Create(
            shaftId: 4, bottomY: -128, topY: -64, centerX: 12, centerZ: 0, width: 3,
            modality: VerticalShaftModality.MechanicalHoist, hoistSpeed: 4.0f));

        // Evaluate descent from Surface Y=64 to Magma Sea Y=-128 (192 meters total descent!)
        router.FindOptimalVerticalRoute(64, -128, 80.0f, out var plan);

        Assert.Equal(1, plan.IsValid);
        Assert.Equal(4, plan.HopCount);
        Assert.True(plan.TotalDurationSeconds > 0.0f);
        unsafe
        {
            Assert.Equal(1, plan.ShaftIds[0]);
            Assert.Equal(2, plan.ShaftIds[1]);
            Assert.Equal(3, plan.ShaftIds[2]);
            Assert.Equal(4, plan.ShaftIds[3]);
        }
    }

    [Fact]
    public void MultiLevelRouter_ZeroGcAlloc_Across1000TickResolutions()
    {
        var router = new MultiLevelShaftPortalRouter();

        router.RegisterShaft(VerticalShaftDescriptor.Create(1, 0, 32, 0, 0, 2, VerticalShaftModality.SpiralStaircase));
        router.RegisterShaft(VerticalShaftDescriptor.Create(2, 32, 64, 0, 0, 1, VerticalShaftModality.Ladder));
        router.RegisterShaft(VerticalShaftDescriptor.Create(3, 0, 64, 4, 4, 2, VerticalShaftModality.GravityChuteWaterBrake, waterCushionDepth: 2));

        // Warm up JIT
        for (int i = 0; i < 20; i++)
        {
            router.FindOptimalVerticalRoute(64, 0, 80.0f, out _);
            router.FindOptimalVerticalRoute(0, 64, 80.0f, out _);
        }

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            router.FindOptimalVerticalRoute(64, 0, 80.0f, out _);
            router.FindOptimalVerticalRoute(0, 64, 80.0f, out _);
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
        Assert.Equal(0, delta);
    }
}
