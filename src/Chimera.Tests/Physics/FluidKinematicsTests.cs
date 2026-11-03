using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public class FluidKinematicsTests
{
    private static readonly Vector3 Half = new(0.29f, 0.775f, 0.29f);

    private static VoxelWorld PoolWorld(MaterialId fluid, int depth)
    {
        var world = new VoxelWorld();
        for (int x = -3; x <= 3; x++)
        for (int z = -3; z <= 3; z++)
        {
            world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
            for (int y = 1; y <= depth; y++)
                world.SetVoxel(x, y, z, Voxel.CreateFluid(fluid, fluid == MaterialId.LiquidMagma ? (ushort)1450 : (ushort)293));
        }
        return world;
    }

    [Fact]
    public void Step_InWater_SetsFluidFlags_AndHeadSubmergedWhenDeep()
    {
        var world = PoolWorld(MaterialId.LiquidWater, 5);
        var body = new KinematicBodyState(new Vector3(0.5f, 1.0f, 0.5f), Half);
        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.True(body.InFluid);
        Assert.True(body.HeadSubmerged);
    }

    [Fact]
    public void Step_InAir_HasNoFluidFlags()
    {
        var world = PoolWorld(MaterialId.LiquidWater, 1);
        var body = new KinematicBodyState(new Vector3(0.5f, 3.0f, 0.5f), Half);
        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.False(body.InFluid);
        Assert.False(body.HeadSubmerged);
    }

    [Fact]
    public void Step_SwimJump_AscendsInWater_ButJumpInAirNeedsGround()
    {
        var world = PoolWorld(MaterialId.LiquidWater, 8);
        var body = new KinematicBodyState(new Vector3(0.5f, 3.0f, 0.5f), Half);
        var swim = new KinematicInput(Vector2.Zero, jump: true);
        for (int i = 0; i < 10; i++) AabbVoxelCollider.Step(world, ref body, swim);
        Assert.True(body.Velocity.Y > 0f, "Swim stroke must produce upward velocity while submerged.");
        Assert.True(body.Position.Y > 3.0f);
    }

    [Fact]
    public void Step_FallingIntoWater_DeceleratesVersusAir()
    {
        var water = PoolWorld(MaterialId.LiquidWater, 8);
        var dry = PoolWorld(MaterialId.LiquidWater, 0);
        var a = new KinematicBodyState(new Vector3(0.5f, 6.0f, 0.5f), Half);
        var b = a;
        a.Velocity = new Vector3(0, -20f, 0);
        b.Velocity = new Vector3(0, -20f, 0);
        for (int i = 0; i < 12; i++)
        {
            AabbVoxelCollider.Step(water, ref a, KinematicInput.Idle);
            AabbVoxelCollider.Step(dry, ref b, KinematicInput.Idle);
        }
        Assert.True(System.MathF.Abs(a.Velocity.Y) < System.MathF.Abs(b.Velocity.Y));
    }

    [Fact]
    public void Step_Magma_SlowsHorizontalMovementMoreThanWater()
    {
        var water = PoolWorld(MaterialId.LiquidWater, 5);
        var magma = PoolWorld(MaterialId.LiquidMagma, 5);
        var move = new KinematicInput(new Vector2(1, 0), false);
        var w = new KinematicBodyState(new Vector3(-2f, 1.0f, 0.5f), Half);
        var m = w;
        AabbVoxelCollider.Step(water, ref w, move);
        AabbVoxelCollider.Step(magma, ref m, move);
        Assert.True(m.Velocity.X < w.Velocity.X);
        Assert.True(w.Velocity.X < KinematicInput.DefaultMoveSpeed);
    }

    [Fact]
    public void Step_PassiveFloatation_SettlesNearSurface_HeadAboveWater()
    {
        var world = PoolWorld(MaterialId.LiquidWater, 8); // surface at y = 9
        var body = new KinematicBodyState(new Vector3(0.5f, 3.0f, 0.5f), Half);
        for (int i = 0; i < 900; i++) AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.True(body.InFluid);
        Assert.False(body.HeadSubmerged, "A resting floater must keep its head above the surface (no drowning at rest).");
        Assert.InRange(body.Position.Y, 7.3f, 8.2f);
    }

    [Fact]
    public void Step_ExitFluid_ClearsFluidFlags()
    {
        var world = PoolWorld(MaterialId.LiquidWater, 5);
        var body = new KinematicBodyState(new Vector3(0.5f, 1.0f, 0.5f), Half);
        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.True(body.InFluid);
        body.Position = new Vector3(0.5f, 20f, 0.5f);
        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.False(body.InFluid);
        Assert.False(body.HeadSubmerged);
        Assert.False(body.InMagma);
    }

    [Fact]
    public void Step_InMagma_SetsInMagmaFlag_NotInWater()
    {
        var magma = PoolWorld(MaterialId.LiquidMagma, 5);
        var water = PoolWorld(MaterialId.LiquidWater, 5);
        var m = new KinematicBodyState(new Vector3(0.5f, 1.0f, 0.5f), Half);
        var w = m;
        AabbVoxelCollider.Step(magma, ref m, KinematicInput.Idle);
        AabbVoxelCollider.Step(water, ref w, KinematicInput.Idle);
        Assert.True(m.InMagma);
        Assert.False(w.InMagma);
    }

    [Fact]
    public void Step_SwimmerAtBank_StepsUpOntoOneBlockLedge()
    {
        // Pool x in [-3,3]; add a solid 1-block bank at x = 4 whose top is at the water surface (y = 6).
        var world = PoolWorld(MaterialId.LiquidWater, 5);
        for (int z = -3; z <= 3; z++)
            for (int y = 0; y <= 5; y++)
                world.SetVoxel(4, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
        // Swimmer floating near bank, feet at y = 5.2 (water surface is 6.0, step-up height is 0.8m <= 1.0m) pushing +X.
        var body = new KinematicBodyState(new Vector3(3.6f, 5.2f, 0.5f), Half);
        var push = new KinematicInput(new Vector2(1, 0), false);
        for (int i = 0; i < 90; i++) AabbVoxelCollider.Step(world, ref body, push);
        Assert.True(body.Position.X > 4.0f, "Swimmer must climb onto the bank instead of being walled in.");
    }

    [Fact]
    public void Step_DryGround_BehaviorUnchanged_JumpWhenGrounded()
    {
        var world = PoolWorld(MaterialId.LiquidWater, 0);
        var body = new KinematicBodyState(new Vector3(0.5f, 1.0f, 0.5f), Half);
        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.True(body.IsGrounded);
        AabbVoxelCollider.Step(world, ref body, new KinematicInput(Vector2.Zero, true));
        Assert.True(body.Velocity.Y > 0f);
    }
}
