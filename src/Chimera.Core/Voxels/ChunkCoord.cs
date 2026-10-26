using System;
using System.Numerics;

namespace Chimera.Core.Voxels;

/// <summary>
/// Immutable 3D chunk coordinates.
/// </summary>
public readonly record struct ChunkCoord(int X, int Y, int Z)
{
    public Vector3 ToWorldOrigin(int chunkSize = 16)
    {
        return new Vector3(X * chunkSize, Y * chunkSize, Z * chunkSize);
    }

    public ChunkCoord Step(int dx, int dy, int dz) => new(X + dx, Y + dy, Z + dz);

    public int ManhattanDistance(ChunkCoord other)
    {
        return Math.Abs(X - other.X) + Math.Abs(Y - other.Y) + Math.Abs(Z - other.Z);
    }

    public override string ToString() => $"Chunk({X}, {Y}, {Z})";
}
