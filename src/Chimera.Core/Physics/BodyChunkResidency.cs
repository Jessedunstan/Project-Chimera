using System;
using System.Numerics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// The one wait rule for every simulated body (the idle Hero, the creature bodies, the point-footed agents): a body does
/// not step and does not fall while a chunk that its collision can touch in this tick is not resident. An unloaded chunk
/// reads as air (<see cref="VoxelWorld.GetVoxel"/>), so without the rule a body far from the chunk streaming centre falls
/// through its own ground. The chunks checked: those under the body box grown by <see cref="MarginVoxels"/> on each side
/// (the floor under the feet, a step up, and one tick of movement). A chunk is resident when it is in the world and its
/// terrain is generated (not a chunk that only a structure stamp created, <see cref="VoxelChunk.IsAwaitingTerrain"/>).
/// Only a streamed world (<see cref="VoxelWorld.StreamsChunks"/>) unloads chunks; in every other <see cref="IVoxelVolume"/>
/// a missing chunk is air and the body never waits.
/// The caller keeps the whole body state (position and velocity) while it waits, so the body goes on unchanged when the
/// chunk loads again. Zero heap allocation.
/// </summary>
public static class BodyChunkResidency
{
    /// <summary>Voxels around the box that must be resident: the floor under the feet and one tick of movement (below 60 m/s).</summary>
    public const float MarginVoxels = 1.0f;

    /// <summary>True when the body must wait: a chunk under its collision box (with the margin) is not resident.</summary>
    public static bool MustWait(IVoxelVolume world, in KinematicBodyState body) => MustWait(world, body.Position, body.HalfExtents);

    /// <summary>
    /// True when the body with feet centre <paramref name="feet"/> and half extents <paramref name="halfExtents"/> must
    /// wait. A point-footed agent passes zero half extents.
    /// </summary>
    public static bool MustWait(IVoxelVolume world, Vector3 feet, Vector3 halfExtents)
    {
        if (world is not VoxelWorld { StreamsChunks: true } streamed) return false;
        int cx0 = ChunkOf(feet.X - halfExtents.X - MarginVoxels), cx1 = ChunkOf(feet.X + halfExtents.X + MarginVoxels);
        int cy0 = ChunkOf(feet.Y - MarginVoxels), cy1 = ChunkOf(feet.Y + (2.0f * halfExtents.Y) + MarginVoxels);
        int cz0 = ChunkOf(feet.Z - halfExtents.Z - MarginVoxels), cz1 = ChunkOf(feet.Z + halfExtents.Z + MarginVoxels);
        for (int cy = cy0; cy <= cy1; cy++)
        {
            for (int cz = cz0; cz <= cz1; cz++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    if (!IsResident(streamed, new ChunkCoord(cx, cy, cz))) return true;
                }
            }
        }
        return false;
    }

    /// <summary>True when the chunk is in the world with its generated terrain.</summary>
    public static bool IsResident(VoxelWorld world, ChunkCoord coord)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryGetChunk(coord, out VoxelChunk? chunk) && !chunk.IsAwaitingTerrain;
    }

    private static int ChunkOf(float worldCoordinate) => (int)MathF.Floor(worldCoordinate) >> 4; // 16 voxels per chunk (VoxelChunk.SizeX/Y/Z)
}
