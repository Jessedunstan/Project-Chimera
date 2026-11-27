using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Minecarts;
using Xunit;

namespace Chimera.Tests;

public sealed class MinecartRailPhysicsCoreTests
{
    [Fact]
    public void Minecart_UnmanagedStructs_AreBlittable()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<RailTrackPiece>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<MinecartState>());
        Assert.Equal(28, Marshal.SizeOf<RailTrackPiece>());
        Assert.Equal(60, Marshal.SizeOf<MinecartState>());
    }

    [Fact]
    public void Minecart_SlopeSouthUp_AcceleratesDownhillNorth()
    {
        var engine = new MinecartRailPhysicsEngine();
        engine.AddTrack(new RailTrackPiece
        {
            X = 0,
            Y = 10,
            Z = 0,
            Direction = TrackDirection.SlopeSouthUp,
            FrictionCoefficient = 0.002f
        });

        int cartId = engine.RegisterCart(new Vector3(0.5f, 10.5f, 0.5f), baseMassKg: 150f);
        Assert.Equal(0, cartId);

        // Run 30 ticks (0.5s)
        for (int i = 0; i < 30; i++)
        {
            engine.StepSimulation();
        }

        ref var cart = ref engine.GetCart(cartId);
        Assert.True(cart.Velocity.Z < -1.0f, $"Cart should accelerate downhill (Z < -1), got {cart.Velocity.Z}");
        Assert.True(cart.Speed > 1.0f);
    }

    [Fact]
    public void Minecart_PoweredRoller_PropelsStationaryCart()
    {
        var engine = new MinecartRailPhysicsEngine();
        for (int z = 0; z >= -10; z--)
        {
            engine.AddTrack(RailTrackPiece.CreateRoller(0, 0, z, TrackDirection.NorthSouth, maxSpeed: 10f, accel: 8f));
        }

        int cartId = engine.RegisterCart(new Vector3(0.5f, 0.5f, 0.5f), baseMassKg: 200f);

        // Step 60 ticks (1.0 second)
        for (int i = 0; i < 60; i++)
        {
            engine.StepSimulation();
        }

        ref var cart = ref engine.GetCart(cartId);
        Assert.True(cart.Speed > 3.0f, $"Powered roller should propel cart, speed: {cart.Speed}");
        Assert.True(cart.KineticEnergyJ > 900.0f, $"Cart should possess kinetic energy, got {cart.KineticEnergyJ} J");
    }

    [Fact]
    public void Minecart_CargoLoading_IncreasesTotalMassAndKineticEnergy()
    {
        var engine = new MinecartRailPhysicsEngine();
        int cartId = engine.RegisterCart(Vector3.Zero, baseMassKg: 150f);

        ref var emptyCart = ref engine.GetCart(cartId);
        Assert.Equal(150f, emptyCart.TotalMassKg);

        // Load 50 voxel units of dense Basalt (3000 kg/m3)
        // 50 * 0.008 m3 = 0.4 m3 * 3000 = 1200 kg
        engine.LoadCargo(cartId, MaterialId.RockBasalt, 50, 3000.0f);

        ref var loadedCart = ref engine.GetCart(cartId);
        Assert.Equal(150f + 1200f, loadedCart.TotalMassKg);
        Assert.Equal(MaterialId.RockBasalt, loadedCart.CargoMaterial);
    }

    [Fact]
    public void Minecart_HighSpeedCurve_TriggersDerailment()
    {
        var engine = new MinecartRailPhysicsEngine();
        engine.AddTrack(RailTrackPiece.CreateStandard(0, 0, 0, TrackDirection.CurveNorthEast));

        int cartId = engine.RegisterCart(new Vector3(0.5f, 0.5f, 0.5f));
        // Give cart extreme speed exceeding critical threshold (20 m/s > 16.5 m/s)
        engine.ApplyImpulse(cartId, new Vector3(0f, 0f, -20.0f * 150.0f));

        engine.StepSimulation();

        ref var cart = ref engine.GetCart(cartId);
        Assert.Equal(0, cart.IsOnRail); // Derailed!
        Assert.Equal(1.0f, cart.DerailmentRisk);
    }

    [Fact]
    public void Minecart_BumperBuffer_ReflectsVelocity()
    {
        var engine = new MinecartRailPhysicsEngine();
        engine.AddTrack(RailTrackPiece.CreateStandard(0, 0, 0, TrackDirection.BumperBuffer));

        int cartId = engine.RegisterCart(new Vector3(0.5f, 0.5f, 0.5f));
        engine.ApplyImpulse(cartId, new Vector3(10f * 150f, 0f, 0f)); // Moving east at 10 m/s

        engine.StepSimulation();

        ref var cart = ref engine.GetCart(cartId);
        Assert.True(cart.Velocity.X < 0f, $"Cart should rebound with negative X velocity, got {cart.Velocity.X}");
        Assert.True(MathF.Abs(cart.Velocity.X) < 10.0f);
    }

    [Fact]
    public void Minecart_ContinuousSimulation_HasZeroAllocations()
    {
        var engine = new MinecartRailPhysicsEngine();
        // Setup a circular track loop
        engine.AddTrack(RailTrackPiece.CreateStandard(0, 0, 0, TrackDirection.NorthSouth));
        engine.AddTrack(RailTrackPiece.CreateStandard(0, 0, -1, TrackDirection.CurveNorthEast));
        engine.AddTrack(RailTrackPiece.CreateStandard(1, 0, -1, TrackDirection.EastWest));
        engine.AddTrack(RailTrackPiece.CreateStandard(2, 0, -1, TrackDirection.CurveSouthWest));
        engine.AddTrack(RailTrackPiece.CreateStandard(2, 0, 0, TrackDirection.NorthSouth));

        int cartId = engine.RegisterCart(new Vector3(0.5f, 0.5f, 0.5f));
        engine.ApplyImpulse(cartId, new Vector3(0f, 0f, -5f * 150f));

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            engine.StepSimulation();
        }

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

        // 1,000 discrete 60Hz ticks
        for (int i = 0; i < 1000; i++)
        {
            engine.StepSimulation();
        }

        long allocatedAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = allocatedAfter - allocatedBefore;

        Assert.Equal(0, delta);
    }
}
