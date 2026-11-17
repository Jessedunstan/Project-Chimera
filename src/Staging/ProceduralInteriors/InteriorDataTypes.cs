using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.ProceduralInteriors;

public enum InteriorRoomZoneTag : byte
{
    Unassigned = 0,
    ThroneHall = 1,
    Dormitory = 2,
    Smithy = 3,
    Granary = 4,
    Vault = 5,
    Corridor = 6
}

[Flags]
public enum DoorwayFaceMask : byte
{
    None = 0,
    NegativeX = 1 << 0,
    PositiveX = 1 << 1,
    NegativeY = 1 << 2,
    PositiveY = 1 << 3,
    NegativeZ = 1 << 4,
    PositiveZ = 1 << 5
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct InteriorRoomNode
{
    public int RoomId;
    public int MinX;
    public int MinY;
    public int MinZ;
    public int MaxX;
    public int MaxY;
    public int MaxZ;
    public InteriorRoomZoneTag ZoneTag;
    public byte StructuralIntegrityPercent; // 0..100
    public DoorwayFaceMask DoorwayMask;
    public byte PillarCount;

    public readonly int WidthX => MaxX - MinX + 1;
    public readonly int HeightY => MaxY - MinY + 1;
    public readonly int DepthZ => MaxZ - MinZ + 1;
    public readonly int Volume => WidthX * HeightY * DepthZ;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct InteriorFurnitureDescriptor
{
    public int PositionX;
    public int PositionY;
    public int PositionZ;
    public ushort FurnitureTypeId; // 1: Anvil, 2: StoneTable, 3: BunkBed, 4: StorageChest
    public byte OrientationQuarterTurns; // 0..3 (0, 90, 180, 270 deg)
    public byte MaterialCategory; // 0: Stone, 1: Timber, 2: Metal
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GranularFootprintRecord
{
    public ulong MicroTick;
    public float CenterX;
    public float CenterY;
    public float CenterZ;
    public float ContactRadius;
    public float DepressionDepth;
    public float RimHeight;
    public ushort SubstrateMaterialId;
    public ushort DisplacedVoxelCount;
}
