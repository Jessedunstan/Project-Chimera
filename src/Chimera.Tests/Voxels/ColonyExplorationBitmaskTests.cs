using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

public class ColonyExplorationBitmaskTests
{
    [Fact]
    public void ColonyExploration_PureCSharp_HasZeroGodotReferences()
    {
        var asm = typeof(ColonyExplorationBitmask).Assembly;
        var refs = asm.GetReferencedAssemblies();
        foreach (var r in refs)
        {
            Assert.DoesNotContain("Godot", r.Name, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ColonyExploration_InitialState_AllColumnsUndiscovered()
    {
        var bitmask = new ColonyExplorationBitmask(centerWorldX: 0, centerWorldZ: 0, width: 64, height: 64);

        Assert.Equal(64, bitmask.Width);
        Assert.Equal(64, bitmask.Height);
        Assert.Equal(4096, bitmask.TotalColumns);
        Assert.Equal(0, bitmask.DiscoveredColumnCount);
        Assert.Equal(0, bitmask.ActiveColumnCount);
        Assert.Equal(0.0f, bitmask.ExploredPercentage);

        // Center column must be Undiscovered
        Assert.Equal(ColumnDiscoveryState.Undiscovered, bitmask.GetState(0, 0));
        Assert.False(bitmask.IsDiscovered(0, 0));
        Assert.False(bitmask.IsActive(0, 0));
    }

    [Fact]
    public void ColonyExploration_RevealVisionCircle_RevealsColumnsAndMarksActive()
    {
        var bitmask = new ColonyExplorationBitmask(centerWorldX: 0, centerWorldZ: 0, width: 64, height: 64);

        // Reveal a 4m radius circle at (0, 0)
        bitmask.RevealVisionCircle(0, 0, radiusMeters: 4, markActive: true);

        Assert.True(bitmask.DiscoveredColumnCount > 0);
        Assert.True(bitmask.ActiveColumnCount > 0);
        Assert.Equal(ColumnDiscoveryState.ActiveLineOfSight, bitmask.GetState(0, 0));
        Assert.True(bitmask.IsDiscovered(0, 0));
        Assert.True(bitmask.IsActive(0, 0));

        // Column at distance 3m should be active
        Assert.Equal(ColumnDiscoveryState.ActiveLineOfSight, bitmask.GetState(2, 2));

        // Column far away (25m) should remain undiscovered
        Assert.Equal(ColumnDiscoveryState.Undiscovered, bitmask.GetState(25, 25));
        Assert.False(bitmask.IsDiscovered(25, 25));
    }

    [Fact]
    public void ColonyExploration_DemoteActiveToExplored_TransitionsActiveToExploredFog_WithZeroGCAllocations()
    {
        var bitmask = new ColonyExplorationBitmask(centerWorldX: 0, centerWorldZ: 0, width: 64, height: 64);
        bitmask.RevealVisionCircle(0, 0, radiusMeters: 8, markActive: true);

        int activeBefore = bitmask.ActiveColumnCount;
        int discoveredBefore = bitmask.DiscoveredColumnCount;
        Assert.True(activeBefore > 0);

        // Demote active line-of-sight to explored memory
        bitmask.DemoteActiveToExplored();

        Assert.Equal(0, bitmask.ActiveColumnCount);
        Assert.Equal(discoveredBefore, bitmask.DiscoveredColumnCount);
        Assert.Equal(ColumnDiscoveryState.ExploredFog, bitmask.GetState(0, 0));
        Assert.True(bitmask.IsDiscovered(0, 0));
        Assert.False(bitmask.IsActive(0, 0));

        // Steady-State 0-Byte GC Allocation Verification across 500 demotions
        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            bitmask.RevealVisionCircle(0, 0, radiusMeters: 6, markActive: true);
            bitmask.DemoteActiveToExplored();
        }
        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - beforeAlloc;

        Assert.Equal(0L, allocDelta);
    }

    [Fact]
    public void ColonyExploration_BatchReveal_WithVisionCircles_ZeroGCAllocationsSteadyState()
    {
        var bitmask = new ColonyExplorationBitmask(centerWorldX: 0, centerWorldZ: 0, width: 128, height: 128);

        var circles = new UnitVisionCircle[]
        {
            new UnitVisionCircle(centerWorldX: 0, centerWorldZ: 0, radiusMeters: 16, unitKind: 0),   // Hero
            new UnitVisionCircle(centerWorldX: 12, centerWorldZ: -8, radiusMeters: 12, unitKind: 1), // Colonist
            new UnitVisionCircle(centerWorldX: -10, centerWorldZ: 10, radiusMeters: 8, unitKind: 2)  // Torch
        };

        // Warm-up pass
        bitmask.RevealVisionCircles(circles.AsSpan(), demotePreviousActive: true);
        Assert.True(bitmask.DiscoveredColumnCount > 0);

        // Steady-State 0-byte GC loop
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 0; tick < 300; tick++)
        {
            bitmask.RevealVisionCircles(circles.AsSpan(), demotePreviousActive: true);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void ColonyExploration_OutOfBounds_DoesNotThrow_AndReturnsUndiscovered()
    {
        var bitmask = new ColonyExplorationBitmask(centerWorldX: 0, centerWorldZ: 0, width: 32, height: 32);

        // Out of bounds coordinates
        Assert.Equal(ColumnDiscoveryState.Undiscovered, bitmask.GetState(999, 999));
        Assert.Equal(ColumnDiscoveryState.Undiscovered, bitmask.GetState(-999, -999));
        Assert.False(bitmask.SetState(999, 999, ColumnDiscoveryState.ActiveLineOfSight));

        // Circle partially out of bounds should clip gracefully without throwing
        bitmask.RevealVisionCircle(centerWorldX: 15, centerWorldZ: 15, radiusMeters: 10, markActive: true);
        Assert.True(bitmask.DiscoveredColumnCount > 0);
    }

    [Fact]
    public void ColonyExploration_RevealAll_And_Reset_FunctionsCorrectly()
    {
        var bitmask = new ColonyExplorationBitmask(centerWorldX: 0, centerWorldZ: 0, width: 32, height: 32);

        bitmask.RevealAll();
        Assert.Equal(1024, bitmask.DiscoveredColumnCount);
        Assert.Equal(100.0f, bitmask.ExploredPercentage);
        Assert.Equal(ColumnDiscoveryState.ActiveLineOfSight, bitmask.GetState(0, 0));

        bitmask.Reset();
        Assert.Equal(0, bitmask.DiscoveredColumnCount);
        Assert.Equal(0.0f, bitmask.ExploredPercentage);
        Assert.Equal(ColumnDiscoveryState.Undiscovered, bitmask.GetState(0, 0));
    }

    [Fact]
    public void MiniMapSampler_WithColonyExplorationBitmask_AppliesStaticFogAndExploredMemory()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(1337);
        var bitmask = new ColonyExplorationBitmask(centerWorldX: 0, centerWorldZ: 0, width: 64, height: 64);
        const int resolution = 32;
        byte[] buffer = new byte[resolution * resolution * 4];

        // 1. Initial completely shrouded world -> 0% explored
        MiniMapElevationSampler.SampleMultiBiomeFogOfWarBuffer(
            stratigraphy,
            cavernGen: null,
            fogOfWar: null,
            colonyExploration: bitmask,
            centerWorldX: 0,
            centerWorldY: 70,
            centerWorldZ: 0,
            radiusMeters: 32,
            resolution: resolution,
            enforceFogOfWar: true,
            destinationRgba: buffer.AsSpan(),
            out bool isSubterranean,
            out float exploredPctInitial);

        Assert.False(isSubterranean);
        Assert.Equal(0.0f, exploredPctInitial, 1);

        // Center pixel should be static fog color (either shroud R=13 or chunk grid line R=20)
        int centerPixelIndex = ((resolution / 2) * resolution + (resolution / 2)) * 4;
        byte centerR = buffer[centerPixelIndex + 0];
        Assert.True(centerR == 13 || centerR == 20, $"Expected static fog color (13 or 20), got {centerR}");

        // 2. Reveal circle around center -> center becomes revealed
        bitmask.RevealVisionCircle(0, 0, radiusMeters: 16, markActive: true);

        MiniMapElevationSampler.SampleMultiBiomeFogOfWarBuffer(
            stratigraphy,
            cavernGen: null,
            fogOfWar: null,
            colonyExploration: bitmask,
            centerWorldX: 0,
            centerWorldY: 70,
            centerWorldZ: 0,
            radiusMeters: 32,
            resolution: resolution,
            enforceFogOfWar: true,
            destinationRgba: buffer.AsSpan(),
            out _,
            out float exploredPctRevealed);

        Assert.True(exploredPctRevealed > 0.0f, $"Expected > 0% explored after circle reveal, got {exploredPctRevealed}%");

        // Center pixel should now show genuine biome elevation colors (not dark static fog shroud)
        Assert.True(buffer[centerPixelIndex + 0] > 13 || buffer[centerPixelIndex + 1] > 18 || buffer[centerPixelIndex + 2] > 27);
    }
}
