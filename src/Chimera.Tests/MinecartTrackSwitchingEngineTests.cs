using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Minecarts;
using Xunit;

namespace Chimera.Tests;

public class MinecartTrackSwitchingEngineTests
{
    [Fact]
    public void StructPacking_MinecartTrackSwitchState_MustBeBlittableAndExpectedSize()
    {
        int size = Marshal.SizeOf<MinecartTrackSwitchState>();
        Assert.Equal(28, size);
    }

    [Fact]
    public void ZeroAllocation_Across1000Ticks_MustHaveZeroGcDelta()
    {
        var switchState = MinecartTrackSwitchingEngine.CreateSwitch(10, 1, 10, TrackSwitchDirection.TurnoutDivergent, BrakeRailKind.FrictionBrakeLight);
        var cart = new DfMinecart
        {
            Position = new Vector3(10, 1, 10),
            Velocity = new Vector3(0, 0, 5.0f),
            EmptyMassKg = 250.0f,
            CargoMassKg = 100.0f
        };

        // Warm up JIT
        for (int i = 0; i < 5; i++)
        {
            MinecartTrackSwitchingEngine.RouteCartThroughSwitch(in switchState, ref cart);
            MinecartTrackSwitchingEngine.ApplyBrakeRailRetardation(ref switchState, ref cart);
        }

        GC.WaitForPendingFinalizers();
        GC.Collect();

        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            cart.Velocity = new Vector3(0, 0, 8.0f);
            MinecartTrackSwitchingEngine.RouteCartThroughSwitch(in switchState, ref cart);
            MinecartTrackSwitchingEngine.ApplyBrakeRailRetardation(ref switchState, ref cart);
        }

        long afterBytes = GC.GetAllocatedBytesForCurrentThread();
        long delta = afterBytes - beforeBytes;

        Assert.Equal(0L, delta);
    }

    [Fact]
    public void ToggleSwitch_AlternatesDirectionsAccurately()
    {
        var sw = MinecartTrackSwitchingEngine.CreateSwitch(5, 1, 5, TrackSwitchDirection.Straight);
        Assert.Equal(TrackSwitchDirection.Straight, sw.CurrentDirection);

        MinecartTrackSwitchingEngine.ToggleSwitch(ref sw);
        Assert.Equal(TrackSwitchDirection.TurnoutDivergent, sw.CurrentDirection);

        MinecartTrackSwitchingEngine.ToggleSwitch(ref sw);
        Assert.Equal(TrackSwitchDirection.Straight, sw.CurrentDirection);
    }

    [Fact]
    public void RouteCartThroughSwitch_ConservesSpeedMagnitude()
    {
        var sw = MinecartTrackSwitchingEngine.CreateSwitch(0, 0, 0, TrackSwitchDirection.TurnoutDivergent);
        var cart = new DfMinecart
        {
            Velocity = new Vector3(0, 0, 6.0f), // Moving south at 6 m/s
            EmptyMassKg = 200.0f
        };

        float initialSpeed = cart.Speed;
        MinecartTrackSwitchingEngine.RouteCartThroughSwitch(in sw, ref cart);
        float divertedSpeed = cart.Speed;

        Assert.Equal(initialSpeed, divertedSpeed, 3);
        Assert.True(MathF.Abs(cart.Velocity.X) > 5.0f);
        Assert.Equal(0.0f, cart.Velocity.Z, 3);
    }

    [Fact]
    public void BrakeRailRetardation_ConvertsKineticEnergyToHeat()
    {
        var brakeSwitch = MinecartTrackSwitchingEngine.CreateSwitch(0, 0, 0, TrackSwitchDirection.Straight, BrakeRailKind.FrictionBrakeHeavy);
        var cart = new DfMinecart
        {
            Velocity = new Vector3(10.0f, 0, 0),
            EmptyMassKg = 300.0f
        };

        float initialTemp = brakeSwitch.BrakeShoeTemperatureK;
        float dissipated = MinecartTrackSwitchingEngine.ApplyBrakeRailRetardation(ref brakeSwitch, ref cart, 0.5f);

        Assert.True(dissipated > 100.0f);
        Assert.True(cart.Speed < 10.0f);
        Assert.True(brakeSwitch.BrakeShoeTemperatureK > initialTemp);
        Assert.Equal(dissipated, brakeSwitch.KineticEnergyDissipatedJoules, 2);
    }
}
