using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

/// <summary>
/// Verifies full integration between <see cref="AabbVoxelCollider"/> and <see cref="VoxelWorld"/> (sparse chunk grid).
/// Ensures 60Hz discrete kinematics, swept AABB anti-tunneling, 1-block auto-step-up, WASD walking,
/// discrete gravity/jump arcs, and creature presentation snapshot publication.
/// </summary>
public sealed class AabbVoxelWorldIntegrationTests
{
    private static VoxelWorld CreateTestVoxelWorldWithFloor(int floorY = 0)
    {
        var world = new VoxelWorld();
        // Create an 8x8 floor area
        for (int x = -4; x <= 4; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                world.PlaceVoxel(x, floorY, z, MaterialId.RockLimestone);
            }
        }
        return world;
    }

    [Fact]
    public void HeroKinematics_FallsAndLandsGrounded_OnVoxelWorld()
    {
        // Floor at y=0, top surface of voxel is y=1. Spawning at y=5.
        var world = CreateTestVoxelWorldWithFloor(floorY: 0);
        var halfExtents = new Vector3(0.35f, 0.9f, 0.35f);
        var body = new KinematicBodyState(new Vector3(0f, 5f, 0f), halfExtents);

        Assert.False(body.IsGrounded);

        // Step 60 micro-ticks (1 second) at 60 Hz
        for (int i = 0; i < 60; i++)
        {
            AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        }

        Assert.True(body.IsGrounded);
        Assert.Equal(1.0f, body.Position.Y, 3);
        Assert.Equal(0.0f, body.Velocity.Y, 3);
    }

    [Fact]
    public void HeroKinematics_WASDWalking_CollidesWithTwoBlockWall_OnVoxelWorld()
    {
        var world = CreateTestVoxelWorldWithFloor(floorY: 0);
        // Build 2-block high obstacle wall at x=2, y=1 and y=2
        world.PlaceVoxel(2, 1, 0, MaterialId.RockBasalt);
        world.PlaceVoxel(2, 2, 0, MaterialId.RockBasalt);

        var halfExtents = new Vector3(0.35f, 0.9f, 0.35f);
        var body = new KinematicBodyState(new Vector3(0f, 1f, 0f), halfExtents);

        // Ground the body
        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.True(body.IsGrounded);

        // WASD Move +X directly toward wall
        var input = new KinematicInput(moveDirection: new Vector2(1f, 0f), jump: false, moveSpeed: 5.0f);
        for (int i = 0; i < 60; i++)
        {
            AabbVoxelCollider.Step(world, ref body, in input);
        }

        // Hero must be blocked at x < 2.0 (box max X <= 2.001)
        Assert.True(body.Bounds.Max.X <= 2.001f);
        Assert.True(body.HitWallX);
    }

    [Fact]
    public void HeroKinematics_AutoStepsUp_OneBlockLedge_OnVoxelWorld()
    {
        var world = CreateTestVoxelWorldWithFloor(floorY: 0);
        // 1-block ledge at x=2, y=1 across z=[-1, 1]. y=2 and y=3 are air (clear headroom)
        for (int z = -2; z <= 2; z++)
        {
            world.PlaceVoxel(2, 1, z, MaterialId.RockDiorite);
            world.PlaceVoxel(3, 1, z, MaterialId.RockDiorite);
        }
        // Step top surface at x=2 is at y=2

        var halfExtents = new Vector3(0.35f, 0.9f, 0.35f);
        var body = new KinematicBodyState(new Vector3(1.0f, 1.0f, 0f), halfExtents);

        // Ground body
        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.True(body.IsGrounded);

        // Walk +X onto ledge
        var input = new KinematicInput(moveDirection: new Vector2(1f, 0f), jump: false, moveSpeed: 4.0f);

        bool steppedUp = false;
        for (int i = 0; i < 40; i++)
        {
            AabbVoxelCollider.Step(world, ref body, in input);
            if ((body.Flags & KinematicCollisionFlags.SteppedUp) != 0)
            {
                steppedUp = true;
            }
        }

        Assert.True(steppedUp, "Hero must trigger SteppedUp flag when encountering 1-block ledge with headroom.");
        Assert.True(body.Position.Y >= 2.0f - 0.05f, "Hero feet must have ascended to top of step (y=2.0).");
        Assert.True(body.Position.X > 1.5f, "Hero must have moved forward onto step.");
    }

    [Fact]
    public void HeroKinematics_JumpsAndFallsBackDown_OnVoxelWorld()
    {
        var world = CreateTestVoxelWorldWithFloor(floorY: 0);
        var halfExtents = new Vector3(0.35f, 0.9f, 0.35f);
        var body = new KinematicBodyState(new Vector3(0f, 1f, 0f), halfExtents);

        // Establish grounded state
        AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle);
        Assert.True(body.IsGrounded);

        // Jump tick
        var jumpInput = new KinematicInput(
            moveDirection: Vector2.Zero,
            jump: true,
            moveSpeed: 5.0f,
            jumpVelocity: 7.0f,
            gravity: 28.0f
        );
        AabbVoxelCollider.Step(world, ref body, in jumpInput);

        Assert.False(body.IsGrounded);
        Assert.True(body.Velocity.Y > 0f);

        float maxHeight = body.Position.Y;

        // Step until landing
        var fallInput = new KinematicInput(
            moveDirection: Vector2.Zero,
            jump: false,
            moveSpeed: 5.0f,
            jumpVelocity: 7.0f,
            gravity: 28.0f
        );

        for (int i = 0; i < 60; i++)
        {
            AabbVoxelCollider.Step(world, ref body, in fallInput);
            if (body.Position.Y > maxHeight)
            {
                maxHeight = body.Position.Y;
            }
        }

        Assert.True(maxHeight > 1.5f, $"Hero must have reached apex higher than floor. Apex: {maxHeight}");
        Assert.True(body.IsGrounded, "Hero must land back on floor.");
        Assert.Equal(1.0f, body.Position.Y, 2);
    }

    [Fact]
    public void RealizedCreatures_RenderProjector_ProducesSnapshotPawns_ForPresentation()
    {
        var agents = new CreatureAgent[]
        {
            new CreatureAgent
            {
                EntityId = 101,
                SpeciesId = 1,
                Trophic = TrophicLevel.ApexPredator,
                Position = new Vector3(10f, 5f, 10f),
                HeadingRadians = 1.57f,
                BodySizeSlider = 1.5f,
                BaseMassKg = 80.0f,
                BioluminescenceSlider = 0.7f,
                BaseColorRgb = new Vector3(0.9f, 0.1f, 0.1f),
                Mood = 0.5f,
                Fear = 0.0f,
                Aggression = 0.9f,
                IsPawn = false,
                IsAlive = true
            },
            new CreatureAgent
            {
                EntityId = 201,
                SpeciesId = 10,
                Trophic = TrophicLevel.SecondaryConsumer,
                Position = new Vector3(4f, 1f, 4f),
                HeadingRadians = 0f,
                BodySizeSlider = 1.0f,
                BaseMassKg = 70.0f,
                BioluminescenceSlider = 0.0f,
                BaseColorRgb = new Vector3(0.2f, 0.4f, 0.8f),
                Mood = 0.85f,
                IsPawn = true,
                IsAlive = true
            }
        };

        var output = new PawnRenderState[2];
        CreatureRenderProjector.Project(agents, output, out int written);

        Assert.Equal(2, written);

        // Verify Apex Predator projection
        Assert.Equal(101UL, output[0].EntityId);
        Assert.False(output[0].IsHumanoid);
        Assert.Equal(1.5f, output[0].Scale.X, 2);
        Assert.Equal(0.7f, output[0].BioluminescenceIntensity, 2);
        Assert.Equal(0.9f, output[0].BaseColor.X, 2);

        // Verify Colonist Humanoid projection
        Assert.Equal(201UL, output[1].EntityId);
        Assert.True(output[1].IsHumanoid);
        Assert.Equal(1.0f, output[1].Scale.X, 2);
        Assert.Equal(0.2f, output[1].BaseColor.X, 2);

        // Verify publishing to DoubleBufferedSnapshot
        var snapshot = new WorldRenderSnapshot(
            microTickIndex: 60,
            simulationTickIndex: 1,
            dirtyMeshes: null,
            pawns: output
        );

        var buffer = new DoubleBufferedSnapshot<WorldRenderSnapshot>(snapshot);
        var readSnapshot = buffer.Current;

        Assert.NotNull(readSnapshot);
        Assert.Equal(60UL, readSnapshot.MicroTickIndex);
        Assert.Equal(2, readSnapshot.Pawns.Count);
        Assert.Equal(101UL, readSnapshot.Pawns[0].EntityId);
        Assert.Equal(201UL, readSnapshot.Pawns[1].EntityId);
    }
}
