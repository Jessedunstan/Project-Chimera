using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class GroundVibrationPhysicsTests
{
    private static VoxelWorld CreateFloorWorld(MaterialId floorMaterial)
    {
        var world = new VoxelWorld();
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(floorMaterial));
            }
        }
        return world;
    }

    [Fact]
    public void LandingImpulse_ExceedsSteadyWalkAndUsesLandingFrequency()
    {
        var world = CreateFloorWorld(MaterialId.RockGranite);
        var footPos = new Vector3(0.5f, 1.0f, 0.5f);

        bool landed = GroundVibrationPhysicsEngine.TryEvaluateFootstepImpulse(
            world, footPos, new Vector3(0f, -6.0f, 0f), 75.0f,
            wasGrounded: false, isGrounded: true, entityId: 1UL, tickIndex: 18UL,
            out var landPulse);

        bool stepped = GroundVibrationPhysicsEngine.TryEvaluateFootstepImpulse(
            world, footPos, new Vector3(3.0f, 0f, 0f), 75.0f,
            wasGrounded: true, isGrounded: true, entityId: 1UL, tickIndex: 18UL,
            out var stepPulse);

        Assert.True(landed);
        Assert.True(stepped);
        Assert.Equal(35.0f, landPulse.FrequencyHz);
        Assert.Equal(28.0f, stepPulse.FrequencyHz);
        Assert.True(landPulse.AmplitudePa > stepPulse.AmplitudePa);
    }

    [Fact]
    public void RockSubstrate_TransmitsStrongerPulseThanSoil()
    {
        var rockWorld = CreateFloorWorld(MaterialId.RockGranite);
        var soilWorld = CreateFloorWorld(MaterialId.SoilSilt);
        var footPos = new Vector3(0.5f, 1.0f, 0.5f);
        var vel = new Vector3(2.5f, 0f, 0f);

        Assert.True(GroundVibrationPhysicsEngine.TryEvaluateFootstepImpulse(
            rockWorld, footPos, vel, 75.0f, true, true, 1UL, 18UL, out var rockPulse));
        Assert.True(GroundVibrationPhysicsEngine.TryEvaluateFootstepImpulse(
            soilWorld, footPos, vel, 75.0f, true, true, 1UL, 18UL, out var soilPulse));

        Assert.True(rockPulse.AmplitudePa > soilPulse.AmplitudePa);
    }

    [Fact]
    public void TryEvaluateFootstepImpulse_SteadyStateLoop_ZeroGcAllocations()
    {
        var world = CreateFloorWorld(MaterialId.RockGranite);
        var footPos = new Vector3(0.5f, 1.0f, 0.5f);
        var vel = new Vector3(3.0f, 0f, 0f);

        // Warmup
        GroundVibrationPhysicsEngine.TryEvaluateFootstepImpulse(
            world, footPos, vel, 75.0f, true, true, 1UL, 18UL, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong tick = 0; tick < 1000; tick++)
        {
            GroundVibrationPhysicsEngine.TryEvaluateFootstepImpulse(
                world, footPos, vel, 75.0f, true, true, 1UL, tick, out _);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}
