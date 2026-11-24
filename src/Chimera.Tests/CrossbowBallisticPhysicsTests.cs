using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class CrossbowBallisticPhysicsTests
{
    [Fact]
    public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
    {
        Assert.Equal(64, Marshal.SizeOf<CrossbowBoltState>());
        Assert.Equal(32, Marshal.SizeOf<DwarvenCrossbowDeviceState>());
    }

    [Fact]
    public void StepSimulation_GuaranteesZeroGcAlloc_Across1000Ticks()
    {
        var bolt = new CrossbowBoltState(
            boltId: 1,
            position: new Vector3(0, 100, 0),
            velocity: new Vector3(75.0f, 0.0f, 0.0f)
        );

        // Warm up JIT
        for (int i = 0; i < 20; i++)
        {
            CrossbowBallisticEngine.StepBoltSimulation(ref bolt, null, 1.0f / 60.0f, out _, out _);
        }

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            CrossbowBallisticEngine.StepBoltSimulation(ref bolt, null, 1.0f / 60.0f, out _, out _);
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
        Assert.Equal(0, delta);
    }

    [Fact]
    public void CrossbowDevice_CocksLoadsAndFiresBolts()
    {
        var crossbow = CrossbowBallisticEngine.CreateCrossbow(new Vector3(0, 2, 0), initialBolts: 10);
        Assert.True(crossbow.CanFire);
        Assert.Equal(10, crossbow.LoadedBoltsCount);

        bool fired = CrossbowBallisticEngine.TryFire(ref crossbow, new Vector3(1, 0, 0), nextBoltId: 101, out var bolt);
        Assert.True(fired);
        Assert.Equal(9, crossbow.LoadedBoltsCount);
        Assert.False(crossbow.CanFire); // Needs reload
        Assert.True(crossbow.ReloadCooldownTimer > 0.0f);
        Assert.True(bolt.IsInFlight);
        Assert.Equal(CrossbowBallisticEngine.DefaultBoltMuzzleVelocity, bolt.Speed, tolerance: 0.1f);
    }

    [Fact]
    public void BallisticFlight_ExhibitsGravitationalDropAndAerodynamicDrag()
    {
        var bolt = new CrossbowBoltState(
            boltId: 1,
            position: new Vector3(0, 50, 0),
            velocity: new Vector3(78.0f, 0.0f, 0.0f) // Horizontal launch
        );

        float initialSpeed = bolt.Speed;

        // Step 60 ticks (1 second of flight)
        for (int i = 0; i < 60; i++)
        {
            CrossbowBallisticEngine.StepBoltSimulation(ref bolt, null, 1.0f / 60.0f, out _, out _);
        }

        // 1. Gravity must have pulled the bolt downward: y < 50
        Assert.True(bolt.Position.Y < 46.0f); // ~4.9m vertical drop under g = 9.81 m/s²

        // 2. Aerodynamic drag must have reduced the horizontal speed
        Assert.True(bolt.Velocity.X < initialSpeed);
        Assert.True(bolt.FlightTimeSeconds >= 0.99f);
        Assert.True(bolt.KineticEnergyJoules > 0.0f);
    }

    [Fact]
    public void SweptVoxelCollision_EmbedsBoltIntoSolidWall()
    {
        // Setup small mock voxel volume with a solid granite wall at x = 10
        var world = new VoxelWorld();
        world.SetVoxel(10, 2, 0, Voxel.CreateSolid(MaterialId.RockGranite));

        var bolt = new CrossbowBoltState(
            boltId: 5,
            position: new Vector3(8.0f, 2.5f, 0.5f),
            velocity: new Vector3(70.0f, 0.0f, 0.0f) // Direct heading into wall
        );

        // Step simulation: 70 m/s * 0.05s = 3.5m displacement, crossing into x = 10
        CrossbowBallisticEngine.StepBoltSimulation(ref bolt, world, 0.05f, out bool impactOccurred, out var hit);

        Assert.True(impactOccurred);
        Assert.True(hit.HasHit);
        Assert.True(bolt.IsEmbedded);
        Assert.False(bolt.IsInFlight);
        Assert.Equal(0.0f, bolt.Speed);
        Assert.True(bolt.PenetrationDepthMm > 0);
        Assert.Equal(new Vector3(-1, 0, 0), bolt.EmbeddedNormal);
    }

    [Fact]
    public void ToStrikerGeometry_YieldsValidKineticStrikerProfile()
    {
        var bolt = new CrossbowBoltState(
            boltId: 2,
            position: Vector3.Zero,
            velocity: new Vector3(0, 0, 60.0f),
            massKg: 0.050f,
            tipMaterial: MaterialId.MetalSteel
        );

        var striker = bolt.ToStrikerGeometry();
        Assert.Equal(0.050f, striker.MassKg);
        Assert.Equal(60.0f, striker.VelocityMs, tolerance: 0.1f);
        Assert.Equal(MaterialId.MetalSteel, striker.StrikerMaterial);
        Assert.True(striker.KineticEnergyJoules > 80.0f);
    }
}
