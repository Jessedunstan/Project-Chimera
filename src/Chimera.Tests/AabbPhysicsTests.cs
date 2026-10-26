namespace Chimera.Tests;

using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

public class AabbPhysicsTests
{
    private sealed class FlatWorld : IVoxelVolume
    {
        private readonly int _floorY;
        private readonly (int x, int y, int z)[] _extraBlocks;

        public FlatWorld(int floorY = 0, params (int x, int y, int z)[] extraBlocks)
        {
            _floorY = floorY;
            _extraBlocks = extraBlocks ?? Array.Empty<(int, int, int)>();
        }

        public Voxel GetVoxel(int x, int y, int z)
        {
            if (y <= _floorY)
            {
                return Voxel.CreateSolid(MaterialId.RockLimestone);
            }

            foreach (var b in _extraBlocks)
            {
                if (b.x == x && b.y == y && b.z == z)
                {
                    return Voxel.CreateSolid(MaterialId.RockLimestone);
                }
            }

            return Voxel.Air;
        }
    }

    [Fact]
    public void AabbCollider_FallsAndLandsGroundedOnFloor()
    {
        // Floor at y=0, body spawns at y=5. Top surface of floor is y=1.
        var world = new FlatWorld(floorY: 0);
        var halfExtents = new Vector3(0.3f, 0.9f, 0.3f); // 0.6m wide, 1.8m tall
        var body = new KinematicBodyState(new Vector3(5f, 5f, 5f), halfExtents);

        Assert.False(body.IsGrounded);

        // Step 60 ticks (1 second)
        for (int i = 0; i < 60; i++)
        {
            AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        }

        Assert.True(body.IsGrounded);
        Assert.Equal(1.0f, body.Position.Y, 3);
        Assert.Equal(0.0f, body.Velocity.Y, 3);
    }

    [Fact]
    public void AabbCollider_CannotPassThroughSolidWall()
    {
        // 2-block high wall at x=5, y=1 and y=2
        var world = new FlatWorld(floorY: 0, (5, 1, 0), (5, 2, 0));
        var halfExtents = new Vector3(0.3f, 0.9f, 0.3f);
        var body = new KinematicBodyState(new Vector3(4f, 1f, 0f), halfExtents);

        // Walk right (+X) into wall
        var input = new KinematicInput(new Vector2(1f, 0f), false);

        for (int i = 0; i < 60; i++)
        {
            AabbVoxelCollider.Step(world, ref body, input);
        }

        // Body min.X must be < 5.0f, max.X must not penetrate into wall at [5, 6)
        Aabb aabb = body.Bounds;
        Assert.True(aabb.Max.X <= 5.001f);
        Assert.True(body.HitWallX);
    }

    [Fact]
    public void AabbCollider_StepsUp1BlockLedge_WhenGrounded()
    {
        // 1-block ledge at x=3, y=1, z=0 (with headroom free above at y=2, y=3)
        var world = new FlatWorld(floorY: 0, (3, 1, 0));
        var halfExtents = new Vector3(0.3f, 0.9f, 0.3f);
        // Start grounded on floor at x=2, y=1
        var body = new KinematicBodyState(new Vector3(2f, 1f, 0f), halfExtents);

        // Step once to establish grounded state
        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.True(body.IsGrounded);

        // Move +X toward ledge
        var input = new KinematicInput(new Vector2(1f, 0f), false);
        for (int i = 0; i < 30; i++)
        {
            AabbVoxelCollider.Step(world, ref body, input);
        }

        // Should have stepped up on top of the ledge (feet at y=2)
        Assert.True(body.Position.Y >= 2.0f);
        Assert.True(body.Position.X > 2.5f);
    }

    [Fact]
    public void AabbCollider_DoesNotStepUp2BlockWall()
    {
        // 2-block tall wall at x=3, y=1 and y=2
        var world = new FlatWorld(floorY: 0, (3, 1, 0), (3, 2, 0));
        var halfExtents = new Vector3(0.3f, 0.9f, 0.3f);
        var body = new KinematicBodyState(new Vector3(2f, 1f, 0f), halfExtents);

        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.True(body.IsGrounded);

        var input = new KinematicInput(new Vector2(1f, 0f), false);
        for (int i = 0; i < 60; i++)
        {
            AabbVoxelCollider.Step(world, ref body, input);
        }

        // Must stay blocked at y=1, cannot step 2-high wall
        Assert.Equal(1.0f, body.Position.Y, 3);
        Assert.True(body.Bounds.Max.X <= 3.001f);
    }

    [Fact]
    public void AabbCollider_JumpBlockedByCeiling_ZeroesUpwardVelocity()
    {
        // Low ceiling at y=3
        var world = new FlatWorld(floorY: 0, (0, 3, 0));
        var halfExtents = new Vector3(0.3f, 0.9f, 0.3f); // Height = 1.8m. Feet at y=1 means head reaches y=2.8m
        var body = new KinematicBodyState(new Vector3(0f, 1f, 0f), halfExtents);

        // Ground body
        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.True(body.IsGrounded);

        // Jump
        var jumpInput = new KinematicInput(Vector2.Zero, jump: true);
        AabbVoxelCollider.Step(world, ref body, jumpInput);

        // Within 1-2 ticks, head hits y=3
        for (int i = 0; i < 10; i++)
        {
            AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
            if (body.HitCeiling)
            {
                break;
            }
        }

        Assert.True(body.HitCeiling);
        Assert.True(body.Velocity.Y <= 0.0f);
    }

    [Fact]
    public void AabbCollider_HighVelocityFall_DoesNotTunnelFloor()
    {
        var world = new FlatWorld(floorY: 0);
        var halfExtents = new Vector3(0.3f, 0.9f, 0.3f);
        // Start at y=3m. In 1 tick with -200 m/s velocity, unconstrained motion would plunge to -0.33m
        var body = new KinematicBodyState(new Vector3(0f, 3f, 0f), halfExtents);
        body.Velocity = new Vector3(0f, -200f, 0f);

        AabbVoxelCollider.Step(world, ref body, new KinematicInput(Vector2.Zero, false, terminalVelocity: 300f));

        // Must land cleanly on floor top surface at y=1, not tunnel through
        Assert.Equal(1.0f, body.Position.Y, 3);
        Assert.True(body.IsGrounded);
    }

    [Fact]
    public void AabbCollider_Simulation_IsDeterministic()
    {
        var world = new FlatWorld(floorY: 0, (2, 1, 0));
        var halfExtents = new Vector3(0.3f, 0.9f, 0.3f);

        var body1 = new KinematicBodyState(new Vector3(0f, 5f, 0f), halfExtents);
        var body2 = new KinematicBodyState(new Vector3(0f, 5f, 0f), halfExtents);

        var input = new KinematicInput(new Vector2(1f, 0.5f), jump: true);

        for (int i = 0; i < 600; i++)
        {
            AabbVoxelCollider.Step(world, ref body1, input);
            AabbVoxelCollider.Step(world, ref body2, input);
        }

        Assert.Equal(body1.Position.X, body2.Position.X);
        Assert.Equal(body1.Position.Y, body2.Position.Y);
        Assert.Equal(body1.Position.Z, body2.Position.Z);
        Assert.Equal(body1.Velocity.X, body2.Velocity.X);
        Assert.Equal(body1.Velocity.Y, body2.Velocity.Y);
        Assert.Equal(body1.Velocity.Z, body2.Velocity.Z);
    }
}
