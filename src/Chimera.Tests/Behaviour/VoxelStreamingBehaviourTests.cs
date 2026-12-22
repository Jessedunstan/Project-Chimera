using System.Collections.Generic;
using System.Linq;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Behaviour;

/// <summary>
/// Runtime tests for terrain streaming. They replace two source-text checks of ContractsAndArchitectureTests:
/// "VoxelWorld.cs contains DirtyOrderComparison = CompareXZY" and "VoxelChunkStreamer.cs contains for (int cy = -6; cy &lt;= 14; cy++)".
/// </summary>
public sealed class VoxelStreamingBehaviourTests
{
    /// <summary>A mesher that only records the order in which the world asks for chunk meshes.</summary>
    private sealed class OrderRecordingMesher : IVoxelMesher
    {
        public List<ChunkCoord> Order { get; } = new();

        public void GenerateMesh(VoxelChunk chunk, ChunkMeshData outputMesh, IVoxelVolume? volume = null) => Order.Add(chunk.Coord);
    }

    [Fact]
    public void RemeshDirty_MeshesWholeVerticalColumnsBottomToTop_SortedByXThenZThenY()
    {
        // A world-wide horizontal slice order (Y first) shows floating terrain islands while the remesh is in progress.
        // The world must mesh one full column (X, Z) from the bottom to the top before it starts the next column.
        var world = new VoxelWorld();
        var created = new[]
        {
            new ChunkCoord(1, 0, 0), new ChunkCoord(0, 2, 0), new ChunkCoord(0, 0, 1), new ChunkCoord(0, 1, 0),
            new ChunkCoord(0, 0, 0), new ChunkCoord(1, -1, 0), new ChunkCoord(0, 0, -1),
        };
        foreach (ChunkCoord c in created)
        {
            world.GetOrCreateChunk(c);
            world.MarkChunkDirty(c);
        }

        var mesher = new OrderRecordingMesher();
        int meshed = world.RemeshDirty(mesher, new List<ChunkMeshData>(), null, null);

        var expected = new[]
        {
            new ChunkCoord(0, 0, -1),
            new ChunkCoord(0, 0, 0), new ChunkCoord(0, 1, 0), new ChunkCoord(0, 2, 0),
            new ChunkCoord(0, 0, 1),
            new ChunkCoord(1, -1, 0), new ChunkCoord(1, 0, 0),
        };
        Assert.Equal(expected.Length, meshed);
        Assert.Equal(expected, mesher.Order);
    }

    [Fact]
    public void Streamer_LoadsEveryColumnFromBedrockChunkMinus6ToSkyChunk14_AndNoHigherOrLower()
    {
        // Each loaded column must reach from the subterranean bedrock (chunk Y -6, -96 m) to the sky (chunk Y 14, 224 m):
        // a missing lower chunk leaves a distant mountain with no foundation.
        var streamer = new VoxelChunkStreamer(new WorldConfig(WorldConfig.HashSeed("3249654f4f44954"), renderDistanceChunks: 3));

        // A focus band wider than the world column, so that only the streamer's own vertical range limits the load.
        streamer.UpdateCenter(playerChunkX: 0, playerChunkY: 3, playerChunkZ: 0, minChunkY: -100, maxChunkY: 100);

        var columns = new Dictionary<(int X, int Z), SortedSet<int>>();
        while (streamer.TryGetNextChunkToLoad(out ChunkCoord next))
        {
            if (!columns.TryGetValue((next.X, next.Z), out SortedSet<int>? ys))
            {
                ys = new SortedSet<int>();
                columns[(next.X, next.Z)] = ys;
            }
            ys.Add(next.Y);
            streamer.MarkChunkLoaded(next);
        }

        var fullColumn = Enumerable.Range(-12, 53).ToArray(); // chunk Y -12 to 40 (-192m..655m for deep trenches & 500m+ mega-trees)
        Assert.Contains((0, 0), columns.Keys);
        Assert.Contains((3, 0), columns.Keys);   // a column at the render distance
        Assert.DoesNotContain((3, 3), columns.Keys); // outside the render disc
        foreach (KeyValuePair<(int X, int Z), SortedSet<int>> column in columns)
        {
            Assert.True(fullColumn.SequenceEqual(column.Value),
                $"column {column.Key} loads chunk Y [{string.Join(", ", column.Value)}], expected -12 to 40");
        }
    }
}
