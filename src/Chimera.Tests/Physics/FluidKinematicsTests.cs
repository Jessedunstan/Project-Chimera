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
    public void Step_SwimDive_DescendsInWater_WhenHoldingDive()
    {
        var world = PoolWorld(MaterialId.LiquidWater, 8);
        // Start floating near surface (y = 7.0f in depth 8 pool)
        var body = new KinematicBodyState(new Vector3(0.5f, 7.0f, 0.5f), Half);
        var dive = new KinematicInput(Vector2.Zero, jump: false, dive: true);
        for (int i = 0; i < 20; i++) AabbVoxelCollider.Step(world, ref body, dive);
        Assert.True(body.Velocity.Y < 0f, "Dive stroke must produce downward velocity while submerged.");
        Assert.True(body.Position.Y < 7.0f, "Body must descend deeper into water when holding dive.");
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

    [Fact]
    public void FluidSubmersionState_InitializesWithFullBreath()
    {
        var state = FluidSubmersionState.CreateDefault(15f);
        Assert.Equal(15f, state.BreathRemainingSeconds);
        Assert.Equal(15f, state.MaxBreathSeconds);
        Assert.Equal(1f, state.BreathFraction);
        Assert.False(state.IsSubmerged);
        Assert.False(state.IsDrowning);
        Assert.Equal(0f, state.DrowningDamageAccumulator);
        Assert.Equal(0f, state.BurnDamageAccumulator);
    }

    [Fact]
    public void FluidSubmersionState_WhenHeadSubmerged_DepletesBreathAndDrowns()
    {
        var state = FluidSubmersionState.CreateDefault(2f);
        var body = new KinematicBodyState(Vector3.Zero, Half)
        {
            Flags = KinematicCollisionFlags.InFluid | KinematicCollisionFlags.HeadSubmerged
        };

        // Step for 1 second (60 ticks @ 1/60s)
        for (int i = 0; i < 60; i++)
        {
            state.Step(in body);
        }

        Assert.True(state.IsSubmerged);
        Assert.InRange(state.BreathRemainingSeconds, 0.95f, 1.05f);
        Assert.False(state.IsDrowning);
        Assert.Equal(0f, state.DrowningDamageAccumulator);

        // Step for another 1.5 seconds (90 ticks) -> breath exhausts after 1s, drowns for 0.5s
        for (int i = 0; i < 90; i++)
        {
            state.Step(in body);
        }

        Assert.Equal(0f, state.BreathRemainingSeconds);
        Assert.True(state.IsDrowning);
        Assert.True(state.DrowningDamageAccumulator > 0f, "Drowning must accumulate damage once breath reaches 0.");
        // At 10 HP/s for ~0.5s, should be around 5 HP
        Assert.InRange(state.DrowningDamageAccumulator, 4.5f, 5.5f);

        float drained = state.DrainDrowningDamage();
        Assert.InRange(drained, 4.5f, 5.5f);
        Assert.Equal(0f, state.DrowningDamageAccumulator);
    }

    [Fact]
    public void FluidSubmersionState_WhenResurfacing_RapidlyRecoversBreath()
    {
        var state = FluidSubmersionState.CreateDefault(10f);
        state.BreathRemainingSeconds = 2f;
        var surfaceBody = new KinematicBodyState(Vector3.Zero, Half)
        {
            Flags = KinematicCollisionFlags.InFluid // Touching fluid, but head is NOT submerged
        };

        // Step for 1 second in open air
        for (int i = 0; i < 60; i++)
        {
            state.Step(in surfaceBody);
        }

        Assert.False(state.IsSubmerged);
        Assert.False(state.IsDrowning);
        // Recovers at 3.0s per second -> 2.0 + 3.0 = 5.0s
        Assert.InRange(state.BreathRemainingSeconds, 4.9f, 5.1f);
    }

    [Fact]
    public void FluidSubmersionState_BreathRecovery_ClampsAtMaxBreath()
    {
        var state = FluidSubmersionState.CreateDefault(10f);
        state.BreathRemainingSeconds = 9.5f;
        var dryBody = new KinematicBodyState(Vector3.Zero, Half);

        // Step for 2 seconds in open air (should clamp at 10.0f)
        for (int i = 0; i < 120; i++)
        {
            state.Step(in dryBody);
        }

        Assert.Equal(10f, state.BreathRemainingSeconds);
        Assert.Equal(1f, state.BreathFraction);
    }

    [Fact]
    public void FluidSubmersionState_WhenInMagma_AccumulatesThermalBurnDamage()
    {
        var state = FluidSubmersionState.CreateDefault(15f);
        var magmaBody = new KinematicBodyState(Vector3.Zero, Half)
        {
            Flags = KinematicCollisionFlags.InFluid | KinematicCollisionFlags.InMagma
        };

        for (int i = 0; i < 60; i++)
        {
            state.Step(in magmaBody);
        }

        Assert.True(state.IsInMagma);
        Assert.True(state.BurnDamageAccumulator > 0f, "Magma contact must deal thermal damage.");
        // At 40 HP/s for 1s:
        Assert.InRange(state.BurnDamageAccumulator, 39f, 41f);

        float drained = state.DrainBurnDamage();
        Assert.InRange(drained, 39f, 41f);
        Assert.Equal(0f, state.BurnDamageAccumulator);
    }

    [Fact]
    public void FluidSubmersionState_MagmaHeadSubmersion_IncreasesBurnDamageRate()
    {
        var wading = FluidSubmersionState.CreateDefault(15f);
        var submerged = FluidSubmersionState.CreateDefault(15f);

        var wadingBody = new KinematicBodyState(Vector3.Zero, Half)
        {
            Flags = KinematicCollisionFlags.InFluid | KinematicCollisionFlags.InMagma
        };
        var submergedBody = new KinematicBodyState(Vector3.Zero, Half)
        {
            Flags = KinematicCollisionFlags.InFluid | KinematicCollisionFlags.InMagma | KinematicCollisionFlags.HeadSubmerged
        };

        for (int i = 0; i < 60; i++)
        {
            wading.Step(in wadingBody);
            submerged.Step(in submergedBody);
        }

        // Submerged should be 1.5x of wading rate (60 HP/s vs 40 HP/s)
        Assert.InRange(wading.BurnDamageAccumulator, 39f, 41f);
        Assert.InRange(submerged.BurnDamageAccumulator, 59f, 61f);
        Assert.True(submerged.BurnDamageAccumulator > wading.BurnDamageAccumulator * 1.45f);
    }

    [Fact]
    public void FluidSubmersionState_Step_ZeroSteadyStateHeapAllocation()
    {
        var state = FluidSubmersionState.CreateDefault(15f);
        var body = new KinematicBodyState(Vector3.Zero, Half)
        {
            Flags = KinematicCollisionFlags.InFluid | KinematicCollisionFlags.HeadSubmerged
        };

        // Warm up JIT
        for (int i = 0; i < 100; i++)
        {
            state.Step(in body);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            state.Step(in body);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}
