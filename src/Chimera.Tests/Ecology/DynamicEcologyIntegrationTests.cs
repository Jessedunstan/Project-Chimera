using System;
using System.Numerics;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.Hazards;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Ecology.Territory;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Ecology;

public sealed class DynamicEcologyIntegrationTests
{
    [Fact]
    public void DynamicCreatureStateMachine_And_SliderDrivenCreatureAI_StepWithZeroSteadyStateAlloc()
    {
        var voxelWorld = new VoxelWorld();
        var pathfinder = new VoxelPathfinder();
        var hazard = new DiluvianRainHazardEngine();
        var refuge = new ShelterDenRefugeController();
        refuge.RegisterDen(1, new Vector3(0, 65, 0), capacity: 4);

        var matrix = new UnmanagedRelationshipMatrix();
        matrix.SetRelationship(2, 1, RelationshipType.Eats, 0.9f, 0.05f, 0.85f);
        matrix.SetRelationship(1, 2, RelationshipType.Afraid, 0.9f, 0.90f, 0.05f);

        var territory = new TerritoryGrid(32, 32, 32);

        var sms = new[]
        {
            new DynamicCreatureStateMachine(1, 1, 15f, new Vector3(4, 65, 4)),
            new DynamicCreatureStateMachine(2, 2, 70f, new Vector3(8, 65, 4)),
        };

        var ais = new[]
        {
            new SliderDrivenCreatureAI(10, 1, new Vector3(4, 65, 10), 4, 0.8f) { BaseFear = 0.7f },
            new SliderDrivenCreatureAI(11, 2, new Vector3(8, 65, 10), 5, 1.4f) { BaseAggression = 0.85f },
        };

        // Warmup
        for (ulong t = 1; t <= 10; t++)
        {
            refuge.StepDoors(false);
            for (int i = 0; i < sms.Length; i++)
                sms[i].StepMicroTick(t, hazard, refuge, matrix, territory, voxelWorld, pathfinder, sms.AsSpan());
            for (int i = 0; i < ais.Length; i++)
                ais[i].StepMicroTick(t, voxelWorld, pathfinder, ais.AsSpan());
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 11; t <= 130; t++)
        {
            refuge.StepDoors(false);
            for (int i = 0; i < sms.Length; i++)
                sms[i].StepMicroTick(t, hazard, refuge, matrix, territory, voxelWorld, pathfinder, sms.AsSpan());
            for (int i = 0; i < ais.Length; i++)
                ais[i].StepMicroTick(t, voxelWorld, pathfinder, ais.AsSpan());
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
        Assert.NotEqual(RealizedBehaviorState.Dead, sms[0].State);
        Assert.NotEqual(RealizedBehaviorState.Dead, ais[0].State);
    }
}
