using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Interiors;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class ProceduralInteriorsCoreTests
{
    [Fact]
    public unsafe void InteriorRoomNode_StructLayout_IsExpectedSizeAndBlittable()
    {
        Assert.Equal(32, sizeof(InteriorRoomNode));
        Assert.Equal(32, Marshal.SizeOf<InteriorRoomNode>());
    }

    [Fact]
    public unsafe void GranularFootprintRecord_StructLayout_IsExpectedSizeAndBlittable()
    {
        Assert.Equal(36, sizeof(GranularFootprintRecord));
        Assert.Equal(36, Marshal.SizeOf<GranularFootprintRecord>());
    }

    [Fact]
    public void CantileverCalculation_UnderDFPhysics_ReturnsSaneSpan()
    {
        // 5 MPa tensile yield, 2m ceiling thickness, 2650 kg/m3 density
        int span = ProceduralInteriorGrammarEngine.ComputeMaxCantileverSpan(
            tensileYieldKPa: 5000.0f,
            ceilingThicknessMeters: 2.0f,
            densityKgM3: 2650.0f);

        // Theoretical: sqrt(8 * 5e6 * 2 / (2650 * 9.81)) = sqrt(80e6 / 25996.5) = sqrt(3077.3) ~= 55.4 -> clamped to 32
        Assert.True(span >= 3 && span <= 32);
    }

    [Fact]
    public void PartitionInteriorVolume_DeterministicReplay_ProducesExactMatches()
    {
        Span<InteriorRoomNode> roomsA = stackalloc InteriorRoomNode[16];
        Span<InteriorFurnitureDescriptor> furnA = stackalloc InteriorFurnitureDescriptor[32];

        Span<InteriorRoomNode> roomsB = stackalloc InteriorRoomNode[16];
        Span<InteriorFurnitureDescriptor> furnB = stackalloc InteriorFurnitureDescriptor[32];

        ulong seed = 987654321UL;

        int countA = ProceduralInteriorGrammarEngine.PartitionInteriorVolume(
            seed,
            minX: 0, minY: 10, minZ: 0,
            maxX: 40, maxY: 16, maxZ: 40,
            tensileYieldKPa: 5000.0f,
            ceilingThicknessMeters: 2.0f,
            roomsA, furnA, out int furnCountA);

        int countB = ProceduralInteriorGrammarEngine.PartitionInteriorVolume(
            seed,
            minX: 0, minY: 10, minZ: 0,
            maxX: 40, maxY: 16, maxZ: 40,
            tensileYieldKPa: 5000.0f,
            ceilingThicknessMeters: 2.0f,
            roomsB, furnB, out int furnCountB);

        Assert.Equal(countA, countB);
        Assert.Equal(furnCountA, furnCountB);
        Assert.True(countA > 1);

        for (int i = 0; i < countA; i++)
        {
            Assert.Equal(roomsA[i].RoomId, roomsB[i].RoomId);
            Assert.Equal(roomsA[i].MinX, roomsB[i].MinX);
            Assert.Equal(roomsA[i].MaxX, roomsB[i].MaxX);
            Assert.Equal(roomsA[i].MinZ, roomsB[i].MinZ);
            Assert.Equal(roomsA[i].MaxZ, roomsB[i].MaxZ);
            Assert.Equal(roomsA[i].ZoneTag, roomsB[i].ZoneTag);
            Assert.Equal(roomsA[i].PillarCount, roomsB[i].PillarCount);
        }

        for (int i = 0; i < furnCountA; i++)
        {
            Assert.Equal(furnA[i].PositionX, furnB[i].PositionX);
            Assert.Equal(furnA[i].PositionZ, furnB[i].PositionZ);
            Assert.Equal(furnA[i].FurnitureTypeId, furnB[i].FurnitureTypeId);
        }
    }

    [Fact]
    public void PartitionInteriorVolume_AssignsPillars_WhenRoomExceedsCantileverSpan()
    {
        Span<InteriorRoomNode> rooms = stackalloc InteriorRoomNode[16];
        Span<InteriorFurnitureDescriptor> furn = stackalloc InteriorFurnitureDescriptor[32];

        // Low tensile yield rock (e.g. brittle sandstone = 50 kPa) results in small cantilever span (~3-5 voxels)
        int count = ProceduralInteriorGrammarEngine.PartitionInteriorVolume(
            1337UL,
            minX: 0, minY: 0, minZ: 0,
            maxX: 30, maxY: 6, maxZ: 30,
            tensileYieldKPa: 50.0f,
            ceilingThicknessMeters: 1.0f,
            rooms, furn, out _);

        Assert.True(count > 0);
        // At least one large room must have received structural pillars
        bool hasPillars = false;
        for (int i = 0; i < count; i++)
        {
            if (rooms[i].PillarCount > 0)
            {
                hasPillars = true;
                break;
            }
        }
        Assert.True(hasPillars, "Brittle rock spans must generate structural pillars under DF physics");
    }

    [Fact]
    public void GranularDisplacement_PreservesTotalMass_NetVolumeChangeIsZero()
    {
        const int width = 32;
        const int depth = 32;
        float[] heightmap = new float[width * depth];

        // Heavy dwarven miner (120kg) with boots (0.15m contact radius) on 0.1m micro-voxel soil
        var footprint = new GranularFootprintRecord
        {
            CenterX = 1.6f,
            CenterY = 0.0f,
            CenterZ = 1.6f,
            ContactRadius = 0.25f,
            SubstrateMaterialId = 1
        };

        bool displaced = GranularDisplacementPipeline.ApplyFootstepDisplacement(
            ref footprint,
            heightmap,
            gridWidth: width,
            gridDepth: depth,
            voxelSizeMeters: 0.1f,
            soilYieldStrengthKPa: GranularDisplacementPipeline.SandCohesionKPa,
            actorMassKg: 120.0f,
            verticalAccelMs2: 2.0f);

        Assert.True(displaced);
        Assert.True(footprint.DepressionDepth > 0f);
        Assert.True(footprint.RimHeight > 0f);

        // Sum net height deltas across the entire grid
        float netHeightSum = 0f;
        for (int i = 0; i < heightmap.Length; i++)
        {
            netHeightSum += heightmap[i];
        }

        // Net sum must be effectively 0 (conservation of mass)
        Assert.True(MathF.Abs(netHeightSum) < 0.001f, $"Net volume delta {netHeightSum} must be zero");
    }

    [Fact]
    public void GranularDisplacement_DoesNotDisplace_WhenStressBelowYield()
    {
        const int width = 16;
        const int depth = 16;
        float[] heightmap = new float[width * depth];

        var footprint = new GranularFootprintRecord
        {
            CenterX = 8.0f,
            CenterY = 0.0f,
            CenterZ = 8.0f,
            ContactRadius = 1.0f,
            SubstrateMaterialId = 1
        };

        // Light mass on high-strength clay -> no plastic deformation
        bool displaced = GranularDisplacementPipeline.ApplyFootstepDisplacement(
            ref footprint,
            heightmap,
            gridWidth: width,
            gridDepth: depth,
            voxelSizeMeters: 0.5f,
            soilYieldStrengthKPa: 500.0f, // 500 kPa bedrock/hard clay
            actorMassKg: 10.0f,
            verticalAccelMs2: 0f);

        Assert.False(displaced);
        Assert.Equal(0f, footprint.DepressionDepth);
    }

    [Fact]
    public void SteadyStateExecution_TicksWithoutHeapAllocations()
    {
        const int width = 32;
        const int depth = 32;
        float[] heightmap = new float[width * depth];

        Span<InteriorRoomNode> roomBuffer = stackalloc InteriorRoomNode[16];
        Span<InteriorFurnitureDescriptor> furnBuffer = stackalloc InteriorFurnitureDescriptor[32];

        // Warm up JIT
        var footprint = new GranularFootprintRecord
        {
            CenterX = 1.6f,
            CenterY = 0.0f,
            CenterZ = 1.6f,
            ContactRadius = 0.25f
        };
        GranularDisplacementPipeline.ApplyFootstepDisplacement(
            ref footprint, heightmap, width, depth, 0.1f, 1.0f, 100.0f, 0f);
        ProceduralInteriorGrammarEngine.PartitionInteriorVolume(
            1UL, 0, 0, 0, 20, 6, 20, 5000f, 1.5f, roomBuffer, furnBuffer, out _);

        long memBefore = GC.GetAllocatedBytesForCurrentThread();

        // 100 iterations of footprint displacement & grammar evaluation
        for (int iter = 0; iter < 100; iter++)
        {
            footprint.CenterX = 1.0f + (iter % 10) * 0.1f;
            footprint.CenterZ = 1.0f + (iter % 10) * 0.1f;
            GranularDisplacementPipeline.ApplyFootstepDisplacement(
                ref footprint, heightmap, width, depth, 0.1f, 1.0f, 100.0f, 0f);

            ProceduralInteriorGrammarEngine.PartitionInteriorVolume(
                (ulong)(1000 + iter), 0, 0, 0, 20, 6, 20, 5000f, 1.5f, roomBuffer, furnBuffer, out _);
        }

        long memAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = memAfter - memBefore;

        Assert.Equal(0L, delta);
    }

    [Fact]
    public void MiningSafetyEvaluator_SafeSpan_ReturnsZeroHazard()
    {
        // 5 MPa limestone rock, 2m ceiling thickness, 2650 kg/m3 density
        // Spans of 2m on each side -> projected span = 5m (well under ~32m max)
        CantileverMiningSafetyEvaluator.EvaluateVoxelRemovalSafety(
            targetX: 10, targetY: 5, targetZ: 10,
            rockTensileYieldKPa: 5000.0f,
            rockDensityKgM3: 2650.0f,
            ceilingThicknessMeters: 2.0f,
            spanDistanceWest: 2, spanDistanceEast: 2,
            spanDistanceNorth: 2, spanDistanceSouth: 2,
            out var assessment);

        Assert.Equal(MiningStructuralHazardSeverity.Safe, assessment.HazardSeverity);
        Assert.True(assessment.StressRatio < 0.75f);
        Assert.Equal(0f, assessment.DustParticleTrickleRate);
        Assert.Equal(0f, assessment.AcousticGroanAmplitude);
    }

    [Fact]
    public void MiningSafetyEvaluator_CriticalOverSpan_CalculatesTelegraphMetrics()
    {
        // Brittle shale rock (50 kPa tensile yield) -> max span is ~3-4 meters
        // Projected span = 3 + 3 + 1 = 7 meters (>> 3.8m limit)
        CantileverMiningSafetyEvaluator.EvaluateVoxelRemovalSafety(
            targetX: 20, targetY: 4, targetZ: 20,
            rockTensileYieldKPa: 50.0f,
            rockDensityKgM3: 2500.0f,
            ceilingThicknessMeters: 1.0f,
            spanDistanceWest: 3, spanDistanceEast: 3,
            spanDistanceNorth: 2, spanDistanceSouth: 2,
            out var assessment);

        Assert.True(assessment.HazardSeverity >= MiningStructuralHazardSeverity.CriticalWarning);
        Assert.True(assessment.StressRatio > 1.0f);
        Assert.True(assessment.DustParticleTrickleRate > 0.5f);
        Assert.True(assessment.AcousticGroanAmplitude > 0.5f);
        Assert.True(assessment.AcousticGroanFrequencyHz >= 40.0f && assessment.AcousticGroanFrequencyHz <= 70.0f);

        // Verify DestabilizedRegion calculation
        Assert.Equal(20 - 3, assessment.DestabilizedRegion.MinX);
        Assert.Equal(20 + 3, assessment.DestabilizedRegion.MaxX);
        Assert.Equal(5, assessment.DestabilizedRegion.CeilingY);
        Assert.True(assessment.DestabilizedRegion.VoxelCount > 0);
        Assert.True(assessment.DestabilizedRegion.EstimatedVoxelMassKg > 0);
    }

    [Fact]
    public void DwarvenMiningAI_LegendaryMiner_RefusesSuicideDigging()
    {
        CantileverMiningSafetyEvaluator.EvaluateVoxelRemovalSafety(
            targetX: 5, targetY: 4, targetZ: 5,
            rockTensileYieldKPa: 50.0f,
            rockDensityKgM3: 2500.0f,
            ceilingThicknessMeters: 1.0f,
            spanDistanceWest: 4, spanDistanceEast: 4,
            spanDistanceNorth: 4, spanDistanceSouth: 4,
            out var assessment);

        // Legendary Miner (Skill = 18)
        var decision = CantileverMiningSafetyEvaluator.EvaluateDwarvenDecision(assessment, minerSkillLevel: 18, seed: 1337UL);
        Assert.Equal(DwarvenExcavationDecision.ConstructSupportPillar, decision);
    }

    [Fact]
    public void DwarvenMiningAI_NoviceMiner_CanMisjudgeAndTriggerCollapse()
    {
        CantileverMiningSafetyEvaluator.EvaluateVoxelRemovalSafety(
            targetX: 5, targetY: 4, targetZ: 5,
            rockTensileYieldKPa: 50.0f,
            rockDensityKgM3: 2500.0f,
            ceilingThicknessMeters: 1.0f,
            spanDistanceWest: 4, spanDistanceEast: 4,
            spanDistanceNorth: 4, spanDistanceSouth: 4,
            out var assessment);

        // Inexperienced Miner (Skill = 1) across different rolls
        bool proceededAtLeastOnce = false;
        bool haltedOrFledAtLeastOnce = false;

        for (ulong s = 0; s < 50; s++)
        {
            var decision = CantileverMiningSafetyEvaluator.EvaluateDwarvenDecision(assessment, minerSkillLevel: 1, seed: s);
            if (decision == DwarvenExcavationDecision.Proceed)
                proceededAtLeastOnce = true;
            else
                haltedOrFledAtLeastOnce = true;
        }

        Assert.True(proceededAtLeastOnce, "Inexperienced miners must occasionally risk tragic collapse (DF authenticity)");
        Assert.True(haltedOrFledAtLeastOnce, "Inexperienced miners must also have self-preservation");
    }

    [Fact]
    public void MiningSafetyEvaluator_SteadyStateExecution_ZeroAllocations()
    {
        // Warm up JIT
        CantileverMiningSafetyEvaluator.EvaluateVoxelRemovalSafety(
            10, 5, 10, 5000f, 2650f, 2.0f, 2, 2, 2, 2, out var dummy);
        CantileverMiningSafetyEvaluator.EvaluateDwarvenDecision(dummy, 10, 1UL);

        long memBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            CantileverMiningSafetyEvaluator.EvaluateVoxelRemovalSafety(
                10 + i, 5, 10 + i, 5000f, 2650f, 2.0f, 2, 2, 2, 2, out var result);
            CantileverMiningSafetyEvaluator.EvaluateDwarvenDecision(result, 15, (ulong)i);
        }

        long memAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, memAfter - memBefore);
    }

    [Fact]
    public unsafe void ChunkPortal_StructLayout_IsExpectedSizeAndBlittable()
    {
        Assert.Equal(44, sizeof(ChunkPortal));
        Assert.Equal(44, Marshal.SizeOf<ChunkPortal>());
    }

    [Fact]
    public void ChunkPortalGraph_FindsMultiLevelSubterraneanRoute()
    {
        var graph = new SubterraneanChunkPortalGraph();

        // Portal 1: Surface (0,0,0) down vertical shaft to Mid-level (0,-1,0)
        graph.RegisterPortal(
            portalId: 101,
            source: new ChunkCoord(0, 0, 0),
            adjacent: new ChunkCoord(0, -1, 0),
            localX: 8, localY: 0, localZ: 8,
            flags: PortalTraversabilityFlags.Walkable | PortalTraversabilityFlags.VerticalShaftOrLadder,
            passageWidth: 2,
            internalCost: 16);

        // Portal 2: Mid-level (0,-1,0) horizontal tunnel into Deep Forge (1,-1,0)
        graph.RegisterPortal(
            portalId: 102,
            source: new ChunkCoord(0, -1, 0),
            adjacent: new ChunkCoord(1, -1, 0),
            localX: 15, localY: 4, localZ: 8,
            flags: PortalTraversabilityFlags.Walkable,
            passageWidth: 3,
            internalCost: 14);

        Span<int> route = stackalloc int[8];
        int hops = graph.FindCoarsePath(
            startChunk: new ChunkCoord(0, 0, 0),
            targetChunk: new ChunkCoord(1, -1, 0),
            requiredCaps: PortalTraversabilityFlags.Walkable,
            route);

        Assert.Equal(2, hops);
        Assert.Equal(101, route[0]);
        Assert.Equal(102, route[1]);
    }

    [Fact]
    public void ChunkPortalGraph_RespectsTraversalCapabilities()
    {
        var graph = new SubterraneanChunkPortalGraph();

        // Vertical ladder portal requiring ladder capability
        graph.RegisterPortal(
            portalId: 201,
            source: new ChunkCoord(0, 0, 0),
            adjacent: new ChunkCoord(0, 2, 0),
            localX: 4, localY: 15, localZ: 4,
            flags: PortalTraversabilityFlags.VerticalShaftOrLadder,
            passageWidth: 1,
            internalCost: 32);

        Span<int> route = stackalloc int[8];

        // Entity requiring MinecartTrack cannot use ladder shaft
        int hops = graph.FindCoarsePath(
            startChunk: new ChunkCoord(0, 0, 0),
            targetChunk: new ChunkCoord(0, 2, 0),
            requiredCaps: PortalTraversabilityFlags.MinecartTrack,
            route);

        Assert.Equal(0, hops);
    }

    [Fact]
    public void ChunkPortalGraph_ZeroHeapAllocations()
    {
        var graph = new SubterraneanChunkPortalGraph();
        graph.RegisterPortal(1, new ChunkCoord(0, 0, 0), new ChunkCoord(1, 0, 0), 15, 0, 8, PortalTraversabilityFlags.Walkable, 2, 16);
        graph.RegisterPortal(2, new ChunkCoord(1, 0, 0), new ChunkCoord(2, 0, 0), 15, 0, 8, PortalTraversabilityFlags.Walkable, 2, 16);

        Span<int> route = stackalloc int[8];
        graph.FindCoarsePath(new ChunkCoord(0, 0, 0), new ChunkCoord(2, 0, 0), PortalTraversabilityFlags.Walkable, route);

        long memBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            graph.FindCoarsePath(new ChunkCoord(0, 0, 0), new ChunkCoord(2, 0, 0), PortalTraversabilityFlags.Walkable, route);
        }

        long memAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, memAfter - memBefore);
    }
}
