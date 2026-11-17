using System;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.ProceduralInteriors;

public sealed class ProceduralInteriorGrammarEngine
{
    public const int MaxSupportedRooms = 64;
    public const int MaxSupportedFurniture = 256;
    public const float DefaultStoneTensileYieldKPa = 5000.0f; // 5 MPa limestone/granite
    public const float DefaultStoneDensityKgM3 = 2650.0f;
    public const float Gravity = 9.81f;

    /// <summary>
    /// Computes the maximum un-pillared ceiling span before cantilever shear/bending failure occurs under DF physics.
    /// Span_max = sqrt((8 * sigma_yield * ceiling_thickness) / (density * gravity))
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ComputeMaxCantileverSpan(float tensileYieldKPa, float ceilingThicknessMeters, float densityKgM3)
    {
        if (tensileYieldKPa <= 0f || densityKgM3 <= 0f || ceilingThicknessMeters <= 0f)
            return 3;

        float yieldPa = tensileYieldKPa * 1000.0f;
        float load = densityKgM3 * Gravity;
        float spanMeters = MathF.Sqrt((8.0f * yieldPa * ceilingThicknessMeters) / load);
        int spanVoxels = (int)MathF.Floor(spanMeters);
        return Math.Clamp(spanVoxels, 3, 32);
    }

    /// <summary>
    /// Partitions an interior volume into rooms using constraint satisfaction and architectural grammar.
    /// Allocates ZERO heap memory; writes directly into provided spans.
    /// </summary>
    public static int PartitionInteriorVolume(
        ulong seed,
        int minX, int minY, int minZ,
        int maxX, int maxY, int maxZ,
        float tensileYieldKPa,
        float ceilingThicknessMeters,
        Span<InteriorRoomNode> outRooms,
        Span<InteriorFurnitureDescriptor> outFurniture,
        out int totalFurnitureCount)
    {
        totalFurnitureCount = 0;
        if (outRooms.Length < 1)
            return 0;

        int width = maxX - minX + 1;
        int height = maxY - minY + 1;
        int depth = maxZ - minZ + 1;

        if (width < 6 || height < 3 || depth < 6)
        {
            // Single room
            int maxSpan = ComputeMaxCantileverSpan(tensileYieldKPa, ceilingThicknessMeters, DefaultStoneDensityKgM3);
            outRooms[0] = new InteriorRoomNode
            {
                RoomId = 1,
                MinX = minX,
                MinY = minY,
                MinZ = minZ,
                MaxX = maxX,
                MaxY = maxY,
                MaxZ = maxZ,
                ZoneTag = InteriorRoomZoneTag.ThroneHall,
                StructuralIntegrityPercent = 100,
                DoorwayMask = DoorwayFaceMask.NegativeZ,
                PillarCount = (byte)((width > maxSpan || depth > maxSpan) ? 1 : 0)
            };
            totalFurnitureCount = PopulateRoomFurniture(ref outRooms[0], outFurniture);
            return 1;
        }

        int roomCount = 0;
        outRooms[0] = new InteriorRoomNode
        {
            RoomId = 1,
            MinX = minX,
            MinY = minY,
            MinZ = minZ,
            MaxX = maxX,
            MaxY = maxY,
            MaxZ = maxZ,
            ZoneTag = InteriorRoomZoneTag.Unassigned,
            StructuralIntegrityPercent = 100,
            DoorwayMask = DoorwayFaceMask.None,
            PillarCount = 0
        };
        roomCount = 1;

        // Deterministic PRNG using 64-bit Lehmer/SplitMix
        ulong rngState = seed != 0 ? seed : 0xDEADBEEFCAFE;

        // Recursive partition loop
        int maxRoomsToGenerate = Math.Min(outRooms.Length, MaxSupportedRooms);
        bool subdivided = true;
        while (subdivided && roomCount < maxRoomsToGenerate)
        {
            subdivided = false;
            int currentCount = roomCount;
            for (int i = 0; i < currentCount && roomCount < maxRoomsToGenerate; i++)
            {
                ref var current = ref outRooms[i];
                if (current.ZoneTag != InteriorRoomZoneTag.Unassigned)
                    continue;

                int rw = current.WidthX;
                int rd = current.DepthZ;

                // Stop subdividing if room dimensions are small
                if (rw <= 8 && rd <= 8)
                {
                    current.ZoneTag = AssignZoneTag(rw, rd, i);
                    continue;
                }

                // Partition along longest horizontal axis
                bool splitAlongX = rw >= rd;
                if (splitAlongX && rw >= 10)
                {
                    rngState = rngState * 6364136223846793005UL + 1442695040888963407UL;
                    float splitFactor = 0.4f + ((rngState >> 32) % 200) / 1000.0f; // 0.4 .. 0.6
                    int splitX = current.MinX + (int)(rw * splitFactor);

                    // Form two child rooms
                    int originalMaxX = current.MaxX;
                    current.MaxX = splitX - 1; // 1 voxel for partition wall
                    current.DoorwayMask |= DoorwayFaceMask.PositiveX;

                    outRooms[roomCount] = new InteriorRoomNode
                    {
                        RoomId = roomCount + 1,
                        MinX = splitX + 1,
                        MinY = current.MinY,
                        MinZ = current.MinZ,
                        MaxX = originalMaxX,
                        MaxY = current.MaxY,
                        MaxZ = current.MaxZ,
                        ZoneTag = InteriorRoomZoneTag.Unassigned,
                        StructuralIntegrityPercent = 100,
                        DoorwayMask = DoorwayFaceMask.NegativeX,
                        PillarCount = 0
                    };
                    roomCount++;
                    subdivided = true;
                }
                else if (!splitAlongX && rd >= 10)
                {
                    rngState = rngState * 6364136223846793005UL + 1442695040888963407UL;
                    float splitFactor = 0.4f + ((rngState >> 32) % 200) / 1000.0f;
                    int splitZ = current.MinZ + (int)(rd * splitFactor);

                    int originalMaxZ = current.MaxZ;
                    current.MaxZ = splitZ - 1;
                    current.DoorwayMask |= DoorwayFaceMask.PositiveZ;

                    outRooms[roomCount] = new InteriorRoomNode
                    {
                        RoomId = roomCount + 1,
                        MinX = current.MinX,
                        MinY = current.MinY,
                        MinZ = splitZ + 1,
                        MaxX = current.MaxX,
                        MaxY = current.MaxY,
                        MaxZ = originalMaxZ,
                        ZoneTag = InteriorRoomZoneTag.Unassigned,
                        StructuralIntegrityPercent = 100,
                        DoorwayMask = DoorwayFaceMask.NegativeZ,
                        PillarCount = 0
                    };
                    roomCount++;
                    subdivided = true;
                }
                else
                {
                    current.ZoneTag = AssignZoneTag(rw, rd, i);
                }
            }
        }

        // Finalize all remaining rooms and calculate pillar constraints
        int maxCantilever = ComputeMaxCantileverSpan(tensileYieldKPa, ceilingThicknessMeters, DefaultStoneDensityKgM3);
        int writtenFurniture = 0;

        for (int i = 0; i < roomCount; i++)
        {
            ref var room = ref outRooms[i];
            if (room.ZoneTag == InteriorRoomZoneTag.Unassigned)
            {
                room.ZoneTag = AssignZoneTag(room.WidthX, room.DepthZ, i);
            }

            // Cantilever pillar evaluation
            if (room.WidthX > maxCantilever || room.DepthZ > maxCantilever)
            {
                int pillarsX = Math.Max(1, room.WidthX / maxCantilever);
                int pillarsZ = Math.Max(1, room.DepthZ / maxCantilever);
                room.PillarCount = (byte)Math.Min(255, pillarsX * pillarsZ);
            }
            else
            {
                room.PillarCount = 0;
            }

            // Populate furniture if buffer space allows
            if (writtenFurniture < outFurniture.Length)
            {
                int added = PopulateRoomFurniture(ref room, outFurniture.Slice(writtenFurniture));
                writtenFurniture += added;
            }
        }

        totalFurnitureCount = writtenFurniture;
        return roomCount;
    }

    private static InteriorRoomZoneTag AssignZoneTag(int width, int depth, int roomIndex)
    {
        int area = width * depth;
        if (roomIndex == 0)
            return InteriorRoomZoneTag.ThroneHall; // Primary entrance/great hall
        if (width <= 4 || depth <= 4)
            return InteriorRoomZoneTag.Corridor;
        if (area > 80)
            return InteriorRoomZoneTag.Smithy;
        if (area > 40)
            return InteriorRoomZoneTag.Granary;
        if (roomIndex % 2 == 0)
            return InteriorRoomZoneTag.Dormitory;

        return InteriorRoomZoneTag.Vault;
    }

    private static int PopulateRoomFurniture(ref InteriorRoomNode room, Span<InteriorFurnitureDescriptor> outFurniture)
    {
        if (outFurniture.Length < 1)
            return 0;

        int count = 0;
        int centerX = (room.MinX + room.MaxX) / 2;
        int centerY = room.MinY; // Floor level
        int centerZ = (room.MinZ + room.MaxZ) / 2;

        switch (room.ZoneTag)
        {
            case InteriorRoomZoneTag.Smithy:
                if (count < outFurniture.Length)
                {
                    outFurniture[count++] = new InteriorFurnitureDescriptor
                    {
                        PositionX = centerX,
                        PositionY = centerY,
                        PositionZ = centerZ,
                        FurnitureTypeId = 1, // Anvil
                        OrientationQuarterTurns = 0,
                        MaterialCategory = 2 // Metal
                    };
                }
                break;

            case InteriorRoomZoneTag.ThroneHall:
                if (count < outFurniture.Length)
                {
                    outFurniture[count++] = new InteriorFurnitureDescriptor
                    {
                        PositionX = centerX,
                        PositionY = centerY,
                        PositionZ = centerZ,
                        FurnitureTypeId = 2, // Stone Table
                        OrientationQuarterTurns = 0,
                        MaterialCategory = 0 // Stone
                    };
                }
                break;

            case InteriorRoomZoneTag.Dormitory:
                if (count < outFurniture.Length)
                {
                    outFurniture[count++] = new InteriorFurnitureDescriptor
                    {
                        PositionX = room.MinX + 1,
                        PositionY = centerY,
                        PositionZ = room.MinZ + 1,
                        FurnitureTypeId = 3, // Bunk Bed
                        OrientationQuarterTurns = 1,
                        MaterialCategory = 1 // Timber
                    };
                }
                break;

            case InteriorRoomZoneTag.Vault:
                if (count < outFurniture.Length)
                {
                    outFurniture[count++] = new InteriorFurnitureDescriptor
                    {
                        PositionX = centerX,
                        PositionY = centerY,
                        PositionZ = centerZ,
                        FurnitureTypeId = 4, // Storage Chest
                        OrientationQuarterTurns = 0,
                        MaterialCategory = 0 // Stone
                    };
                }
                break;
        }

        return count;
    }
}
