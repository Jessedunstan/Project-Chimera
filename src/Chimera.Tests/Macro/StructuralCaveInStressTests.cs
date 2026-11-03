namespace Chimera.Tests.Macro;

using System;
using System.Diagnostics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

/// <summary>
/// Executable verification suite for `chimera-structural-guard`.
/// Stress-tests <see cref="DfStructuralIntegrityScanner"/> against pillar knockouts,
/// cantilever beam overhang limits, zero floating blocks, &lt;2ms scan latency, and 0-byte GC allocation.
/// </summary>
public class StructuralCaveInStressTests
{
    [Fact]
    public void StructuralGuard_PillarKnockout_CollapsesUnsupportedRoof_LeavesZeroFloatingBlocks()
    {
        var world = new VoxelWorld();
        var granite = Voxel.CreateSolid(MaterialId.RockGranite);

        // 1. Build a solid bedrock floor at Y = 0..1 across X: 4..12, Z: 4..12
        for (int x = 4; x <= 12; x++)
        {
            for (int z = 4; z <= 12; z++)
            {
                world.SetVoxel(x, 0, z, granite);
                world.SetVoxel(x, 1, z, granite);
            }
        }

        // 2. Build a single central support pillar at (8, 2..5, 8)
        for (int y = 2; y <= 5; y++)
        {
            world.SetVoxel(8, y, 8, granite);
        }

        // 3. Build a 3x3 roof cap at Y = 6 supported solely by the central pillar
        for (int x = 7; x <= 9; x++)
        {
            for (int z = 7; z <= 9; z++)
            {
                world.SetVoxel(x, 6, z, granite);
            }
        }

        // Verify roof center is initially grounded through the pillar
        Assert.True(DfStructuralIntegrityScanner.IsColumnGrounded(world, 8, 6, 8));

        // 4. Knock out the pillar at Y = 2..5 (simulating player mining out the support column)
        for (int y = 2; y <= 5; y++)
        {
            world.SetVoxel(8, y, 8, Voxel.Air);
        }

        Span<DfCaveInEvent> events = stackalloc DfCaveInEvent[64];
        int collapsedCount = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(
            world,
            originX: 8,
            originY: 4,
            originZ: 8,
            eventsBuffer: events,
            scanRadius: 4,
            scanHeight: 6);

        // All 9 blocks of the 3x3 floating roof cap must have collapsed!
        Assert.Equal(9, collapsedCount);

        for (int x = 7; x <= 9; x++)
        {
            for (int z = 7; z <= 9; z++)
            {
                // Original roof elevation Y = 6 must now be completely clear (zero floating blocks)
                Assert.True(world.GetVoxel(x, 6, z).IsAir, $"Floating block left behind at ({x}, 6, {z})!");

                // Debris must have landed on top of the Y = 1 floor (at Y = 2)
                Assert.Equal(MaterialId.RockGranite, world.GetVoxel(x, 2, z).Material);
            }
        }

        // Verify positive kinetic energy on every emitted cave-in event
        for (int i = 0; i < collapsedCount; i++)
        {
            Assert.True(events[i].TriggeredCollapse);
            Assert.True(events[i].KineticEnergyJoules > 0f);
            Assert.Equal(2, events[i].ImpactY);
        }
    }

    [Fact]
    public void StructuralGuard_CantileverSpan_ScalesMonotonicallyWithMaterialBendingStrength()
    {
        float soilSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(MaterialId.SoilLoam);
        float limestoneSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(MaterialId.RockLimestone);
        float graniteSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(MaterialId.RockGranite);
        float steelSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(MaterialId.MetalSteel);

        Assert.True(soilSpan > 0f && float.IsFinite(soilSpan));
        Assert.True(limestoneSpan > soilSpan, $"Expected Limestone span ({limestoneSpan:F2}m) > Loam span ({soilSpan:F2}m)");
        Assert.True(graniteSpan >= limestoneSpan, $"Expected Granite span ({graniteSpan:F2}m) >= Limestone span ({limestoneSpan:F2}m)");
        Assert.True(steelSpan > graniteSpan, $"Expected Steel span ({steelSpan:F2}m) > Granite span ({graniteSpan:F2}m)");
    }

    [Fact]
    public void StructuralGuard_ScanAndExecuteCaveIns_ZeroSteadyStateAllocations_AndUnder2MsLatency()
    {
        var world = new VoxelWorld();
        var granite = Voxel.CreateSolid(MaterialId.RockGranite);

        // Populate a grounded cavern chamber
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                world.SetVoxel(x, 0, z, granite);
                world.SetVoxel(x, 1, z, granite);
            }
        }

        Span<DfCaveInEvent> events = stackalloc DfCaveInEvent[32];

        // Warm-up ThreadLocal<StructuralScanBuffers>
        for (int i = 0; i < 10; i++)
        {
            _ = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(world, 8, 2, 8, events, scanRadius: 5, scanHeight: 8);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long startTicks = Stopwatch.GetTimestamp();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        const int iterations = 50;
        for (int i = 0; i < iterations; i++)
        {
            _ = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(world, 8, 2, 8, events, scanRadius: 5, scanHeight: 8);
        }

        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        long elapsedTicks = Stopwatch.GetTimestamp() - startTicks;
        double avgMs = (elapsedTicks * 1000.0 / Stopwatch.Frequency) / iterations;

        Assert.Equal(0, allocDelta);
        Assert.True(avgMs < 2.0, $"Expected structural scan < 2.0 ms, actual: {avgMs:F3} ms");
    }
}
