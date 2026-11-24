using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Ecology;

/// <summary>
/// Continuous verification for Cavern Layer 2 Sunken Sea Aquatic Predator AI (Giant Axolotl / Cave Olm).
/// Enforces Law I (0-byte steady-state GC alloc, pure C#, 60Hz discrete tick determinism)
/// and Law XI (DF authentic swimming biology & lateral-line pressure sensing).
/// </summary>
public sealed class SunkenSeaAquaticPredatorTests
{
    private sealed class MockFluidWorld : IVoxelVolume
    {
        public Voxel GetVoxel(int x, int y, int z)
        {
            if (y <= 56)
            {
                return Voxel.CreateFluid(MaterialId.LiquidWater, 285, 7);
            }
            return Voxel.Air;
        }

        public void SetVoxel(int x, int y, int z, Voxel voxel) { }
    }

    [Fact]
    public void SunkenSeaAquaticPredator_LateralLineSensing_TransitionsFromCruisingToStalkingAndLunge()
    {
        var world = new MockFluidWorld();
        var kinematics = new AquaticCreatureKinematicsEngine();
        var predator = SunkenSeaAquaticPredator.Create(entityId: 901, spawnPos: new Vector3(0, 52.0f, 0));

        Assert.Equal(SunkenSeaPredatorState.CruisingSubmerged, predator.State);
        Assert.Equal(0, predator.HasTarget);

        // 1. Prey far away (40m) or out of water -> remains cruising
        predator.StepSimulation(world, kinematics, preyPosition: new Vector3(40.0f, 52.0f, 0), isPreyInWater: true, microTickIndex: 1);
        Assert.Equal(SunkenSeaPredatorState.CruisingSubmerged, predator.State);
        Assert.Equal(0, predator.HasTarget);

        // 2. Prey enters lateral line sensing range (18m, in water) -> transitions to stalking
        predator.StepSimulation(world, kinematics, preyPosition: new Vector3(18.0f, 52.0f, 0), isPreyInWater: true, microTickIndex: 2);
        Assert.Equal(SunkenSeaPredatorState.LateralLineStalking, predator.State);
        Assert.Equal(1, predator.HasTarget);

        // 3. Prey enters close strike radius (2.0m from current head position) -> transitions to predatory lunge
        predator.StepSimulation(world, kinematics, preyPosition: predator.Position + new Vector3(2.0f, 0, 0), isPreyInWater: true, microTickIndex: 3);
        Assert.Equal(SunkenSeaPredatorState.PredatoryLunge, predator.State);
        Assert.Equal(1, predator.HasTarget);
    }

    [Fact]
    public void SunkenSeaAquaticPredator_SegmentedChunks_MaintainDistanceConstraints()
    {
        var world = new MockFluidWorld();
        var kinematics = new AquaticCreatureKinematicsEngine();
        var predator = SunkenSeaAquaticPredator.Create(entityId: 902, spawnPos: new Vector3(10.0f, 50.0f, 10.0f));

        float expectedSegmentDistance = predator.BodyLengthMeters / 4.0f;

        // Step simulation for 120 ticks (2 seconds)
        for (ulong tick = 1; tick <= 120; tick++)
        {
            predator.StepSimulation(world, kinematics, preyPosition: new Vector3(12.0f, 50.0f, 12.0f), isPreyInWater: true, microTickIndex: tick);
        }

        float dist01 = Vector3.Distance(predator.Chunk0.Position, predator.Chunk1.Position);
        float dist12 = Vector3.Distance(predator.Chunk1.Position, predator.Chunk2.Position);
        float dist23 = Vector3.Distance(predator.Chunk2.Position, predator.Chunk3.Position);

        Assert.InRange(dist01, expectedSegmentDistance * 0.85f, expectedSegmentDistance * 1.15f);
        Assert.InRange(dist12, expectedSegmentDistance * 0.85f, expectedSegmentDistance * 1.15f);
        Assert.InRange(dist23, expectedSegmentDistance * 0.85f, expectedSegmentDistance * 1.15f);
    }

    [Fact]
    public void SunkenSeaAquaticPredator_SteadyStateTickLoop_AllocatesZeroBytes()
    {
        var world = new MockFluidWorld();
        var kinematics = new AquaticCreatureKinematicsEngine();
        var predator = SunkenSeaAquaticPredator.Create(entityId: 903, spawnPos: new Vector3(0, 50.0f, 0));

        // Warmup JIT
        for (ulong tick = 1; tick <= 50; tick++)
        {
            predator.StepSimulation(world, kinematics, preyPosition: new Vector3(10.0f, 50.0f, 0), isPreyInWater: true, microTickIndex: tick);
        }

        // Measure steady-state allocation across 1,000 discrete micro-ticks
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong tick = 51; tick <= 1050; tick++)
        {
            predator.StepSimulation(world, kinematics, preyPosition: new Vector3(10.0f, 50.0f, 0), isPreyInWater: true, microTickIndex: tick);
        }

        long bytesAllocated = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        Assert.Equal(0L, bytesAllocated);
    }
}
