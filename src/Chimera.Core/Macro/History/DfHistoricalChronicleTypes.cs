using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Chimera.Core.Macro.History;

public enum DfHistoricalEventType : byte
{
    None = 0,
    CivilizationFounded = 1,
    SiteFounded = 2,
    WarDeclared = 3,
    BattleFought = 4,
    ArtifactCreated = 5,
    MegabeastSlain = 6,
    MonarchCrowned = 7,
    VeinDiscovered = 8,
    NecromancerTowerRaised = 9,
    SecretsOfLifeAndDeathWritten = 10
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct DfFixedString64 : IEquatable<DfFixedString64>
{
    private fixed byte _buffer[64];

    public DfFixedString64(ReadOnlySpan<char> text)
    {
        fixed (byte* ptr = _buffer)
        {
            for (int i = 0; i < 64; i++) ptr[i] = 0;
            if (text.IsEmpty) return;

            int byteCount = Encoding.UTF8.GetBytes(text, new Span<byte>(ptr, 63));
            ptr[byteCount] = 0;
        }
    }

    public override string ToString()
    {
        fixed (byte* ptr = _buffer)
        {
            int len = 0;
            while (len < 63 && ptr[len] != 0) len++;
            return Encoding.UTF8.GetString(ptr, len);
        }
    }

    public readonly int CopyTo(Span<char> destination)
    {
        fixed (byte* ptr = _buffer)
        {
            int len = 0;
            while (len < 63 && ptr[len] != 0) len++;
            return Encoding.UTF8.GetChars(new ReadOnlySpan<byte>(ptr, len), destination);
        }
    }

    public bool Equals(DfFixedString64 other)
    {
        fixed (byte* p1 = _buffer)
        {
            byte* p2 = other._buffer;
            for (int i = 0; i < 64; i++)
            {
                if (p1[i] != p2[i]) return false;
            }
        }
        return true;
    }

    public override bool Equals(object? obj) => obj is DfFixedString64 other && Equals(other);
    public override int GetHashCode()
    {
        fixed (byte* ptr = _buffer)
        {
            int hash = 17;
            for (int i = 0; i < 64; i += 4)
            {
                hash = (hash * 31) + System.Runtime.CompilerServices.Unsafe.ReadUnaligned<int>(ptr + i);
            }
            return hash;
        }
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct DfHistoricalChronicleEntry
{
    public ulong EventId;
    public ulong MicroTick;
    public DfHistoricalEventType EventType;
    public ushort EntityId1;
    public ushort EntityId2;
    public byte Flags;
    public DfFixedString64 Description;

    public DfHistoricalChronicleEntry(
        ulong eventId,
        ulong microTick,
        DfHistoricalEventType eventType,
        ushort entity1,
        ushort entity2,
        string description)
    {
        EventId = eventId;
        MicroTick = microTick;
        EventType = eventType;
        EntityId1 = entity1;
        EntityId2 = entity2;
        Flags = 0;
        Description = new DfFixedString64(description.AsSpan());
    }

    public DfHistoricalChronicleEntry(
        ulong eventId,
        ulong microTick,
        DfHistoricalEventType eventType,
        ushort entity1,
        ushort entity2,
        ReadOnlySpan<char> description)
    {
        EventId = eventId;
        MicroTick = microTick;
        EventType = eventType;
        EntityId1 = entity1;
        EntityId2 = entity2;
        Flags = 0;
        Description = new DfFixedString64(description);
    }
}

