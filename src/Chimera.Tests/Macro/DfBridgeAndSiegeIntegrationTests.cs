using System;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Engineering;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Siege;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfBridgeAndSiegeIntegrationTests
{
    [Fact]
    public void DfBridgeEngine_StepBridgeWorld_ActuatesVoxelSpanAndAtomSmashesBeasts()
    {
        var world = new VoxelWorld();
        var chunk = world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));
        for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
                chunk.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.RockBasalt));

        var bridge = new DfBridgeComponent(1, DfBridgeType.Raising, new Vector3(4, 5, 4), widthX: 3, lengthZ: 3, transitionTicks: 4, material: MaterialId.MetalIron);
        Span<DfBeastInstance> beasts = stackalloc DfBeastInstance[1];
        beasts[0] = DfBeastSimulationEngine.SpawnBeast(901, 42u, new Vector3(5.5f, 5.0f, 5.5f), cavernLayer: 1, threatMultiplier: 0.5f);

        // Raise bridge -> horizontal span becomes Air, vertical gate becomes solid Architectural Iron
        for (int t = 0; t < 5; t++)
            DfBridgeEngine.StepBridgeWorld(ref bridge, world, signalActive: true, speedSliderVal: 0.5f, beasts: beasts);

        Assert.Equal(DfBridgeState.Raised, bridge.State);
        Assert.False(world.GetVoxel(5, 5, 5).IsSolid);
        Assert.True(world.GetVoxel(5, 6, 4).IsSolid);
        Assert.True(world.GetVoxel(5, 6, 4).IsArchitectural);

        // Lower bridge -> restores walkable floor AND executes Atom-Smasher crush on beast
        float preIntegrity = beasts[0].StructuralIntegrity01;
        for (int t = 0; t < 5; t++)
            DfBridgeEngine.StepBridgeWorld(ref bridge, world, signalActive: false, speedSliderVal: 0.5f, beasts: beasts);

        Assert.Equal(DfBridgeState.Lowered, bridge.State);
        Assert.True(bridge.AtomSmashCrushExecuted);
        Assert.True(world.GetVoxel(5, 5, 5).IsSolid);
        Assert.True(beasts[0].StructuralIntegrity01 < preIntegrity);
    }

    [Fact]
    public void DfSiegeBallisticsEngine_StepWorld_StopsOnVoxelWall_PiercesBeasts_AndCratersRock()
    {
        var world = new VoxelWorld();
        var chunk = world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));
        // Build a 1m thick granite wall at X = 12
        for (int y = 1; y <= 8; y++)
            for (int z = 0; z < 16; z++)
                chunk.SetVoxel(12, y, z, Voxel.CreateSolid(MaterialId.RockGranite));

        // 1. High-speed ballista bolt must NOT tunnel through 1m wall at X=12
        var ballista = new DfSiegeEngineState(2, DfSiegeEngineType.Ballista, new Vector3(2, 4, 8), new Vector3(1, 0, 0), (ushort)MaterialId.MetalSteel, 12.0f, 1);
        DfSiegeBallisticsEngine.Windup(ref ballista);
        Assert.True(DfSiegeBallisticsEngine.Fire(ref ballista, out var bolt, 101, tensionSliderVal: 0.8f));

        Span<DfSiegeProjectile> projs = stackalloc DfSiegeProjectile[2];
        projs[0] = bolt;
        // 2. Catapult boulder aimed at wall
        projs[1] = new DfSiegeProjectile(102, DfSiegeEngineType.Catapult, (ushort)MaterialId.RockGranite, 45.0f, new Vector3(10.5f, 4.5f, 4.5f), new Vector3(32.0f, 0f, 0f));

        Span<DfBeastInstance> beasts = stackalloc DfBeastInstance[1];
        beasts[0] = DfBeastSimulationEngine.SpawnBeast(901, 11u, new Vector3(7.0f, 3.8f, 8.0f), cavernLayer: 1);

        int totalImpacts = 0;
        int totalBeastHits = 0;
        for (int t = 0; t < 30; t++)
        {
            DfSiegeBallisticsEngine.StepWorld(projs, world, beasts, out int imp, out int bhits);
            totalImpacts += imp;
            totalBeastHits += bhits;
        }

        Assert.True(totalBeastHits >= 1, "Swept ballista bolt must hit beast along trajectory.");
        Assert.True(totalImpacts >= 2, "Swept projectiles must hit real VoxelWorld wall without tunneling.");
        Assert.False(projs[0].IsActive);
        Assert.False(projs[1].IsActive);
        Assert.False(world.GetVoxel(12, 4, 4).IsSolid, "High-energy catapult boulder must crater granite wall voxel.");
    }

    [Fact]
    public void DfBridgeAndSiegeEngines_ZeroSteadyStateGcAllocations()
    {
        var world = new VoxelWorld();
        world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));
        var bridge = new DfBridgeComponent(1, DfBridgeType.Retracting, new Vector3(2, 4, 2), 2, 2, 40, MaterialId.WoodOak);
        Span<DfSiegeProjectile> projs = stackalloc DfSiegeProjectile[4];
        Span<DfBeastInstance> beasts = stackalloc DfBeastInstance[2];

        for (int w = 0; w < 64; w++)
        {
            DfBridgeEngine.StepBridgeWorld(ref bridge, world, false, 0.5f, beasts);
            DfSiegeBallisticsEngine.StepWorld(projs, world, beasts, out _, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 600; t++)
        {
            DfBridgeEngine.StepBridgeWorld(ref bridge, world, false, 0.5f, beasts);
            DfSiegeBallisticsEngine.StepWorld(projs, world, beasts, out _, out _);
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }
}
