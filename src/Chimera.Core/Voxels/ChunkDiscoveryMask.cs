using System;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Voxels;

/// <summary>
/// 3D Voxel Discovery & Line-of-Sight visibility states for Fog of War.
/// </summary>
public enum DiscoveryState : byte
{
    /// <summary>Undiscovered: pitch-black cutaway stone, hidden from player exploration.</summary>
    Undiscovered = 0,
    /// <summary>Explored: terrain is revealed but currently out of active sight line.</summary>
    ExploredFog = 1,
    /// <summary>Active: illuminated within current player/pawn active vision radius.</summary>
    ActiveLineOfSight = 2
}

/// <summary>
/// High-performance 1 KB 3D voxel discovery bitmask for a 16x16x16 chunk.
/// Stores 2 bits per voxel (0 = Undiscovered, 1 = ExploredFog, 2 = ActiveLineOfSight).
/// Pure C# unmanaged struct with zero heap allocations.
/// Enables 3D Subterranean Fog of War, anti-cheat Z-slice cavern occlusion, and greedy meshing culling.
/// </summary>
public unsafe struct ChunkDiscoveryMask
{
    public const int ChunkSize = 16;
    public const int TotalVoxels = ChunkSize * ChunkSize * ChunkSize; // 4096
    public const int BufferSizeBytes = TotalVoxels / 4; // 1024 bytes (2 bits per voxel)

    private fixed byte _mask[BufferSizeBytes];
    private ushort _discoveredCount;

    public int DiscoveredVoxelCount => _discoveredCount;
    public bool IsEntirelyUndiscovered => _discoveredCount == 0;
    public bool IsFullyExplored => _discoveredCount == TotalVoxels;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetIndex(int lx, int ly, int lz) => (ly << 8) | (lz << 4) | lx;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public DiscoveryState GetState(int lx, int ly, int lz)
    {
        if ((uint)lx >= ChunkSize || (uint)ly >= ChunkSize || (uint)lz >= ChunkSize)
        {
            return DiscoveryState.Undiscovered;
        }

        int index = GetIndex(lx, ly, lz);
        int byteIdx = index >> 2;
        int bitOffset = (index & 3) << 1;
        fixed (byte* p = _mask)
        {
            return (DiscoveryState)((p[byteIdx] >> bitOffset) & 3);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool SetState(int lx, int ly, int lz, DiscoveryState state)
    {
        if ((uint)lx >= ChunkSize || (uint)ly >= ChunkSize || (uint)lz >= ChunkSize)
        {
            return false;
        }

        int index = GetIndex(lx, ly, lz);
        int byteIdx = index >> 2;
        int bitOffset = (index & 3) << 1;

        fixed (byte* p = _mask)
        {
            byte prev = (byte)((p[byteIdx] >> bitOffset) & 3);
            byte next = (byte)state;
            if (prev == next) return false;

            if (prev == 0 && next > 0) _discoveredCount++;
            else if (prev > 0 && next == 0) _discoveredCount--;

            p[byteIdx] = (byte)((p[byteIdx] & ~(3 << bitOffset)) | (next << bitOffset));
            return true;
        }
    }

    public void RevealAll()
    {
        fixed (byte* p = _mask)
        {
            new Span<byte>(p, BufferSizeBytes).Fill(0xAA); // 2 in all 2-bit slots
        }
        _discoveredCount = TotalVoxels;
    }

    public void Reset()
    {
        fixed (byte* p = _mask)
        {
            new Span<byte>(p, BufferSizeBytes).Clear();
        }
        _discoveredCount = 0;
    }
}
