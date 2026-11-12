using System;

namespace Chimera.Core.Voxels;

/// <summary>
/// Unmanaged 16-byte record defining a detected geological landmark chunk for predictive pre-caching.
/// Conforms to Law I (Pure C# Core, zero heap allocation) and Law V (Zero hardcoding).
/// </summary>
public readonly struct LandmarkChunkEntry : IEquatable<LandmarkChunkEntry>
{
    public readonly int ChunkX;
    public readonly int ChunkZ;
    public readonly int CenterY;
    public readonly float VerticalRelief;
    public readonly byte FormationType; // 0=Unknown, 1=Lake, 2=Canyon, 3=Spire, 4=Aquifer, 5=Cave

    public LandmarkChunkEntry(int chunkX, int chunkZ, int centerY, float verticalRelief, byte formationType = 0)
    {
        ChunkX = chunkX;
        ChunkZ = chunkZ;
        CenterY = centerY;
        VerticalRelief = verticalRelief;
        FormationType = formationType;
    }

    public ChunkCoord ToChunkCoord() => new(ChunkX, CenterY, ChunkZ);

    public bool Equals(LandmarkChunkEntry other) =>
        ChunkX == other.ChunkX && ChunkZ == other.ChunkZ && CenterY == other.CenterY && FormationType == other.FormationType;

    public override bool Equals(object? obj) => obj is LandmarkChunkEntry other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(ChunkX, ChunkZ, CenterY, FormationType);

    public static bool operator ==(LandmarkChunkEntry left, LandmarkChunkEntry right) => left.Equals(right);
    public static bool operator !=(LandmarkChunkEntry left, LandmarkChunkEntry right) => !left.Equals(right);
}
