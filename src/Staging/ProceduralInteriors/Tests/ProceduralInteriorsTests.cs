using System;
using System.Runtime.InteropServices;
using Xunit;

namespace Chimera.Staging.ProceduralInteriors.Tests;

public sealed class ProceduralInteriorsTests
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
}
