using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfMinecartKinematicsTests
{
    [Fact]
    public void Bounds_MatchesDimensionsAndFeetPosition()
    {
        var cart = new DfMinecart(
            cartId: 1,
            materialCode: 1,
            emptyMassKg: 200.0f,
            cargoMassKg: 300.0f,
            position: new Vector3(10.0f, 5.0f, 10.0f),
            velocity: Vector3.Zero);

        Aabb bounds = cart.Bounds;

        Assert.Equal(10.0f - 0.45f, bounds.Min.X, precision: 3);
        Assert.Equal(5.0f, bounds.Min.Y, precision: 3);
        Assert.Equal(10.0f - 0.45f, bounds.Min.Z, precision: 3);
        Assert.Equal(10.0f + 0.45f, bounds.Max.X, precision: 3);
        Assert.Equal(5.0f + 0.8f, bounds.Max.Y, precision: 3);
        Assert.Equal(10.0f + 0.45f, bounds.Max.Z, precision: 3);
    }

    [Fact]
    public void StepCart_GravityDownSlope_AcceleratesCart()
    {
        var engine = new DfMinecartKinematicsEngine();
        var cart = new DfMinecart(1, 1, 100f, 0f, new Vector3(0, 5, 0), Vector3.Zero);

        // Step 60 ticks on SlopeDownEast
        for (int i = 0; i < 60; i++)
        {
            engine.StepCart(ref cart, DfTrackType.SlopeDownEast);
        }

        Assert.True(cart.Velocity.X > 5.0f, $"Expected cart to accelerate East down slope, but Vx = {cart.Velocity.X}");
        Assert.True(cart.Position.X > 0.0f);
    }

    [Fact]
    public void StepCart_FrictionStop_DeceleratesCart()
    {
        var engine = new DfMinecartKinematicsEngine();
        var cart = new DfMinecart(1, 1, 100f, 0f, Vector3.Zero, new Vector3(10.0f, 0, 0));

        // Step on FrictionStopHighest
        for (int i = 0; i < 60; i++)
        {
            engine.StepCart(ref cart, DfTrackType.FrictionStopHighest);
        }

        Assert.True(cart.Speed < 2.0f, $"Expected cart to decelerate significantly, but speed = {cart.Speed}");
    }

    [Fact]
    public void StepCart_CurvedTrack_DerailsAtExcessiveSpeed()
    {
        var engine = new DfMinecartKinematicsEngine();
        // Speed = 20.0 m/s > CriticalDerailmentSpeed (18.0 m/s)
        var cart = new DfMinecart(1, 1, 150f, 0f, Vector3.Zero, new Vector3(0, 0, -20.0f));

        engine.StepCart(ref cart, DfTrackType.TurnNorthEast);

        Assert.True(cart.IsDerailed);
        Assert.Equal(1, engine.TotalDerailments);
        Assert.True(cart.Velocity.Y > 0.0f, "Derailed cart should jump vertically off track");
    }

    [Fact]
    public void EvaluateEntityCollisions_StrikesPawn_AppliesMomentumTransferAndRagdollLoft()
    {
        var engine = new DfMinecartKinematicsEngine();
        // 500kg loaded iron cart moving East at 10 m/s
        var cart = new DfMinecart(1, 1, 200f, 300f, new Vector3(5.0f, 1.0f, 5.0f), new Vector3(10.0f, 0, 0));

        // 70kg dwarf standing directly on track at (5.2, 1.0, 5.0)
        Span<KinematicBodyState> entities = stackalloc KinematicBodyState[1];
        entities[0] = new KinematicBodyState(new Vector3(5.2f, 1.0f, 5.0f), new Vector3(0.3f, 0.9f, 0.3f));
        ReadOnlySpan<float> masses = stackalloc float[] { 70.0f };

        Span<DfMinecartCollisionEvent> collisions = stackalloc DfMinecartCollisionEvent[4];

        engine.EvaluateEntityCollisions(ref cart, entities, masses, collisions, out int count);

        Assert.Equal(1, count);
        Assert.Equal(1, engine.TotalKineticCollisions);
        Assert.True(entities[0].Velocity.X > 5.0f, $"Pawn should be launched forward: Vx = {entities[0].Velocity.X}");
        Assert.True(entities[0].Velocity.Y > 1.0f, $"Pawn should experience vertical ragdoll loft: Vy = {entities[0].Velocity.Y}");
        Assert.True(cart.Velocity.X < 10.0f, $"Cart should lose forward momentum: Vx = {cart.Velocity.X}");
        Assert.True(collisions[0].ShearStressKPa > 100.0f, $"Impact should produce high crush shear stress: {collisions[0].ShearStressKPa} kPa");
    }

    [Fact]
    public void EvaluateEntityCollisions_HeavyBeast_DerailsMinecart()
    {
        var engine = new DfMinecartKinematicsEngine();
        // 300kg cart moving at 12 m/s
        var cart = new DfMinecart(1, 1, 200f, 100f, new Vector3(5.0f, 1.0f, 5.0f), new Vector3(12.0f, 0, 0));

        // 800kg Forgotten Beast on track
        Span<KinematicBodyState> entities = stackalloc KinematicBodyState[1];
        entities[0] = new KinematicBodyState(new Vector3(5.3f, 1.0f, 5.0f), new Vector3(0.8f, 1.2f, 0.8f));
        ReadOnlySpan<float> masses = stackalloc float[] { 800.0f };

        Span<DfMinecartCollisionEvent> collisions = stackalloc DfMinecartCollisionEvent[4];

        engine.EvaluateEntityCollisions(ref cart, entities, masses, collisions, out int count);

        Assert.Equal(1, count);
        Assert.True(collisions[0].CausedDerailment);
        Assert.True(cart.IsDerailed);
        Assert.Equal(1, engine.TotalDerailments);
    }

    [Fact]
    public void EvaluateVoxelCollisions_WallCrash_ReboundsAndDumpsCargo()
    {
        var engine = new DfMinecartKinematicsEngine();
        var world = new VoxelWorld();

        // Place solid stone wall at x = 6, y = 1, z = 5
        world.SetVoxel(6, 1, 5, Voxel.CreateSolid(MaterialId.RockGranite));

        // Cart at (5.7, 1.0, 5.0) moving East at 8 m/s with payload
        var cart = new DfMinecart(1, 1, 200f, 400f, new Vector3(5.7f, 1.0f, 5.0f), new Vector3(8.0f, 0, 0));
        cart.HasPayload = true;

        engine.EvaluateVoxelCollisions(ref cart, world, out DfMinecartCollisionEvent wallEvent, out bool hitWall);

        Assert.True(hitWall);
        Assert.True(wallEvent.CausedPayloadEjection);
        Assert.False(cart.HasPayload, "Cart should have ejected payload upon high-speed wall crash");
        Assert.True(cart.Velocity.X <= 0.0f, "Cart should rebound backwards from wall");
        Assert.Equal(1, engine.TotalKineticCollisions);
    }
}
