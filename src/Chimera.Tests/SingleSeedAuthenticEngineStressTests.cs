using System;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Sovereign Testing Suite for Dedicated Test Seed 3249654f4f44954 (0x03249654F4F44954).
/// Executes 1,000-tick continuous chaos fuzzing across simultaneous physics, mining,
/// structural cave-ins, and verifies 0-byte steady-state GC allocation in discrete 60Hz loops.
/// </summary>
[Collection(PerfTestCollection.Name)]
public class SingleSeedAuthenticEngineStressTests
{
    private const ulong DedicatedSeed = 0x03249654F4F44954UL;

    [Fact]
    public void Test_DedicatedSeed_3249654f4f44954_1000Tick_ContinuousMultiPillarChaosFuzzing()
    {
        // 1. Initialize authentic procedural world with dedicated test seed
        var world = new VoxelWorld();
        var stratigraphy = new GeologicalStratigraphyGenerator(DedicatedSeed);

        // Pre-generate central terrain column centered around origin
        int groundY = stratigraphy.GetSurfaceElevation(0, 0);
        Assert.True(groundY > 10, $"Surface elevation at origin must be valid positive coordinate, got {groundY}");

        for (int x = -16; x < 16; x++)
        {
            for (int z = -16; z < 16; z++)
            {
                int surface = stratigraphy.GetSurfaceElevation(x, z);
                for (int y = surface - 8; y <= surface; y++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
                }
            }
        }

        // 2. Setup kinematic actor with human AABB half-extents at spawn
        var actor = new KinematicBodyState
        {
            Position = new Vector3(0.5f, groundY + 1.0f, 0.5f),
            Velocity = Vector3.Zero,
            HalfExtents = new Vector3(0.3f, 0.9f, 0.3f)
        };

        var pickaxe = StrikerGeometry.CreatePickaxe(strikerMaterial: MaterialId.MetalSteel);
        var caveInEventsBuffer = new DfCaveInEvent[32];
        var input = new KinematicInput(new Vector2(0.2f, 0.5f), jump: false, dive: false);

        var stopwatch = Stopwatch.StartNew();

        // 3. Execute 1,000 continuous 60Hz discrete ticks
        for (int tick = 0; tick < 1000; tick++)
        {
            // Physics stepping with swept collision
            AabbVoxelCollider.Step(world, ref actor, in input);

            Assert.False(float.IsNaN(actor.Position.X), $"NaN detected in actor X at tick {tick}");
            Assert.False(float.IsNaN(actor.Position.Y), $"NaN detected in actor Y at tick {tick}");
            Assert.False(float.IsNaN(actor.Position.Z), $"NaN detected in actor Z at tick {tick}");
            Assert.False(float.IsNaN(actor.Velocity.Y), $"NaN detected in actor Velocity Y at tick {tick}");

            // Periodic mining strike excavation (every 20 ticks)
            if (tick % 20 == 0)
            {
                var outcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(
                    in pickaxe,
                    MaterialId.RockGranite,
                    priorAccumulatedDamage: 0.1f * (tick % 5));

                Assert.True(outcome.AppliedShearStressKpa > 0.0f);
            }

            // Periodic structural overhang cave-in scan (every 50 ticks)
            if (tick % 50 == 0)
            {
                int caveIns = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(
                    world,
                    (int)actor.Position.X,
                    (int)actor.Position.Y,
                    (int)actor.Position.Z,
                    caveInEventsBuffer,
                    scanRadius: 4,
                    scanHeight: 8);

                Assert.True(caveIns >= 0);
            }
        }

        stopwatch.Stop();
        double msPerTick = stopwatch.Elapsed.TotalMilliseconds / 1000.0;
        Assert.True(msPerTick < 2.0, $"Average tick latency must be under 2.0ms, got {msPerTick:F3}ms");
    }

    [Fact]
    public void Test_DedicatedSeed_3249654f4f44954_ZeroSteadyStateHeapAllocation_InDiscreteTickLoop()
    {
        var world = new VoxelWorld();
        var stratigraphy = new GeologicalStratigraphyGenerator(DedicatedSeed);
        int groundY = stratigraphy.GetSurfaceElevation(0, 0);

        for (int x = -4; x <= 4; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                world.SetVoxel(x, groundY, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        var actor = new KinematicBodyState
        {
            Position = new Vector3(0.5f, groundY + 1.0f, 0.5f),
            Velocity = Vector3.Zero,
            HalfExtents = new Vector3(0.3f, 0.9f, 0.3f)
        };
        var input = KinematicInput.Idle;

        // Warm up JIT and thread buffers
        for (int i = 0; i < 50; i++)
        {
            AabbVoxelCollider.Step(world, ref actor, in input);
        }

        // Measure steady-state allocation across 100 discrete ticks
        long startAlloc = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            AabbVoxelCollider.Step(world, ref actor, in input);
        }
        long deltaAlloc = GC.GetAllocatedBytesForCurrentThread() - startAlloc;

        Assert.Equal(0, deltaAlloc);
    }

    [Fact]
    public void Test_DedicatedSeed_3249654f4f44954_ProceduralSurfaceSpawn_GuaranteesSolidFootingAndTwoBlockHeadroom()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(DedicatedSeed);

        // Test spawn origin and nearby quadrant anchors within +-500m
        var testPoints = new (int X, int Z)[]
        {
            (0, 0),
            (16, 16),
            (-32, 48),
            (64, -64),
            (-128, -128),
            (256, 256)
        };

        foreach (var (x, z) in testPoints)
        {
            int surfaceY = stratigraphy.GetSurfaceElevation(x, z);
            Assert.True(
                surfaceY >= (int)Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.MinWorldElevationY &&
                surfaceY <= (int)Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.MaxWorldElevationY,
                $"Surface elevation at ({x}, {z}) should be within world bounds [-64..384], got {surfaceY}");

            // Verify stratigraphy sampling produces solid substrate at surfaceY
            var sampleGround = stratigraphy.SampleVoxel(x, surfaceY, z);
            Assert.NotEqual(MaterialId.None, sampleGround.PrimaryMaterial);

            if (surfaceY >= GeologicalStratigraphyGenerator.DefaultSeaLevelY)
            {
                // Land spawn: Headroom directly above ground must be open air
                var sampleHeadroom1 = stratigraphy.SampleVoxel(x, surfaceY + 1, z);
                var sampleHeadroom2 = stratigraphy.SampleVoxel(x, surfaceY + 2, z);

                Assert.Equal(MaterialId.None, sampleHeadroom1.PrimaryMaterial);
                Assert.Equal(MaterialId.None, sampleHeadroom2.PrimaryMaterial);
            }
            else
            {
                // Submerged lake/sea depression: Water column exists up to sea level, open air above
                var sampleAirAboveWater = stratigraphy.SampleVoxel(x, GeologicalStratigraphyGenerator.DefaultSeaLevelY + 1, z);
                Assert.Equal(MaterialId.None, sampleAirAboveWater.PrimaryMaterial);
            }
        }
    }
}
