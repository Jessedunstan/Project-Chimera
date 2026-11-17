using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class DwarfAssociativeMemoryTests
{
    [Fact]
    public void RecordExperience_ShiftsValenceAndAltersPerceivedCost()
    {
        var memory = DwarfAssociativeMemory.CreateNeutral();
        Assert.Equal(0, memory.AssociationCount);

        uint graniteHash = (uint)MaterialId.RockGranite;
        uint mudHash = (uint)MaterialId.SoilSilt;

        // Baseline perceived cost modifier must be 1.0 (neutral)
        Assert.Equal(1.0f, memory.GetPerceivedTileCostModifier(graniteHash));
        Assert.Equal(1.0f, memory.GetPerceivedTileCostModifier(mudHash));

        // Dwarf experiences severe exhaustion/trauma in mud (negative homeostatic delta)
        memory.RecordExperience(mudHash, homeostaticDelta: -1.0f, learningRate: 0.5f);
        Assert.Equal(1, memory.AssociationCount);

        // Aversive valence must increase perceived cost (> 1.0x)
        float mudCostMod = memory.GetPerceivedTileCostModifier(mudHash);
        Assert.True(mudCostMod > 1.5f, $"Expected aversive cost modifier > 1.5x, got {mudCostMod}x");

        // Dwarf experiences comfort/affinity on granite (positive homeostatic delta)
        memory.RecordExperience(graniteHash, homeostaticDelta: +1.0f, learningRate: 0.5f);
        Assert.Equal(2, memory.AssociationCount);

        // Attractive valence must discount perceived cost (< 1.0x)
        float graniteCostMod = memory.GetPerceivedTileCostModifier(graniteHash);
        Assert.True(graniteCostMod < 1.0f, $"Expected attractive cost modifier < 1.0x, got {graniteCostMod}x");
    }

    [Fact]
    public void Pathfinder_DynamicallyRoutesAroundLearnedAversiveTiles()
    {
        var world = new VoxelWorld();

        // 1. Two parallel paths from X=0 to X=10:
        // Lane A: Z=0 is Sandstone
        // Lane B: Z=1 is Limestone
        for (int x = 0; x <= 10; x++)
        {
            world.PlaceVoxel(x, 0, 0, MaterialId.RockSandstone);
            world.PlaceVoxel(x, 0, 1, MaterialId.RockLimestone);
        }

        var pathfinder = new VoxelPathfinder();

        // Neutral dwarf pathfinding: with identical friction, Lane A (Z=0) is direct
        var neutralResult = pathfinder.FindPath(world, new Vector3(0, 0, 0), new Vector3(10, 0, 0));
        Assert.True(neutralResult.Success);
        Assert.Equal(0.0f, neutralResult[5].Z);

        // Dwarf with learned traumatic aversion to Sandstone
        var traumatizedDwarfMemory = DwarfAssociativeMemory.CreateNeutral();
        traumatizedDwarfMemory.RecordExperience((uint)MaterialId.RockSandstone, homeostaticDelta: -1.0f, learningRate: 0.9f);

        var aversiveResult = pathfinder.FindPath(world, new Vector3(0, 0, 0), new Vector3(10, 0, 0), in traumatizedDwarfMemory);
        Assert.True(aversiveResult.Success);

        // Traumatized dwarf should dynamically divert onto Lane B (Z=1 Limestone) to avoid Sandstone
        bool divertedToLimestone = false;
        for (int i = 0; i < aversiveResult.WaypointCount; i++)
        {
            if (MathF.Round(aversiveResult[i].Z) == 1) divertedToLimestone = true;
        }

        Assert.True(divertedToLimestone, "Dwarf with learned Sandstone aversion should dynamically divert to Limestone lane.");
    }
}
