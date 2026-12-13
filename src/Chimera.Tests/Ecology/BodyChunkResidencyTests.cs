using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Ecology;

/// <summary>
/// The wait rule of <see cref="BodyChunkResidency"/>: a body whose collision chunk is not loaded does not step and does
/// not fall; it goes on when the chunk is loaded again. Before the rule an unloaded chunk read as air and the body fell.
/// </summary>
public class BodyChunkResidencyTests
{
    private const int LizardSlot = 1;
    private static readonly ChunkCoord Ground = new(0, 0, 0);
    private static readonly Vector3 Feet = new(8.5f, 4f, 8.5f);

    /// <summary>
    /// The chunk (0, 0, 0) loads (as the streamer loads it, with its terrain): rock at y 0..3, the floor top is y = 4.
    /// </summary>
    private static void BuildFloor(VoxelWorld world)
    {
        world.GetOrCreateChunk(Ground);
        var rock = Voxel.CreateSolid(MaterialId.RockLimestone);
        for (int x = 0; x < VoxelChunk.SizeX; x++)
            for (int z = 0; z < VoxelChunk.SizeZ; z++)
                for (int y = 0; y < 4; y++)
                    world.SetVoxel(x, y, z, rock);
    }

    private static (CreaturePossession P, CreatureAgent[] Agents, KinematicBodyState Body) PossessOn(VoxelWorld world)
    {
        var agents = new[]
        {
            new CreatureAgent { EntityId = 102, SpeciesId = (ushort)CreatureSpeciesId.GreenLizard, Trophic = TrophicLevel.PrimaryConsumer, Position = new Vector3(5000f, 1f, 5000f), BodySizeSlider = 0.6f, BaseMassKg = 12f, Hunger = 0.4f, IsAlive = true },
            new CreatureAgent { EntityId = 110, SpeciesId = (ushort)CreatureSpeciesId.WhiteLizard, Trophic = TrophicLevel.ApexPredator, Position = Feet, BodySizeSlider = 0.72f, BaseMassKg = 22f, Hunger = 0.4f, IsAlive = true },
        };
        var p = new CreaturePossession(CreaturePossessionSettings.Default);
        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(0.72f, 0f, -0.5f, 0.5f, 77UL), Vector3.One);
        var body = new KinematicBodyState(Feet, p.Profile.HalfExtents);
        for (int t = 0; t < 30; t++) p.Step(world, ref body, agents, default); // settle on the floor
        return (p, agents, body);
    }

    [Fact]
    public void PossessedBody_OverAnUnloadedChunk_DoesNotFall_AndWalksAgainWhenTheChunkLoads()
    {
        var world = new VoxelWorld { StreamsChunks = true };
        BuildFloor(world);
        var (p, agents, body) = PossessOn(world);
        Assert.True(body.IsGrounded);
        KinematicBodyState before = body;
        float hungerBefore = agents[LizardSlot].Hunger;

        Assert.True(world.UnloadChunk(Ground));
        var walkEast = new PossessionIntent(Vector2.UnitX, false, false, false);
        for (int t = 0; t < 120; t++) p.Step(world, ref body, agents, in walkEast);

        // The old code stepped the body into the air of the unloaded chunk: it fell 2 s at the game gravity.
        Assert.Equal(before.Position, body.Position);
        Assert.Equal(before.Velocity, body.Velocity);
        Assert.Equal(hungerBefore, agents[LizardSlot].Hunger);

        BuildFloor(world); // the chunk loads again
        for (int t = 0; t < 60; t++) p.Step(world, ref body, agents, in walkEast);
        Assert.True(body.IsGrounded);
        Assert.True(body.Position.X > before.Position.X + 1f, $"walks on: x {before.Position.X:F2} -> {body.Position.X:F2}");
        Assert.Equal(before.Position.Y, body.Position.Y, 2);
    }

    [Fact]
    public void PointFootedAgent_OverAnUnloadedChunk_DoesNotFall_AndStandsWhenTheChunkLoads()
    {
        var world = new VoxelWorld { StreamsChunks = true };
        BuildFloor(world);
        Vector3 feet = Feet;
        float vy = 0f;
        Assert.True(AgentGravityGrounding.Step(world, ref feet, ref vy));

        world.UnloadChunk(Ground);
        for (int t = 0; t < 120; t++) Assert.False(AgentGravityGrounding.Step(world, ref feet, ref vy));
        Assert.Equal(Feet, feet); // the old code: free fall, 0.5 x 9.81 x 2^2 = 19.6 m
        Assert.Equal(0f, vy);

        BuildFloor(world);
        Assert.True(AgentGravityGrounding.Step(world, ref feet, ref vy));
        Assert.Equal(Feet, feet);
    }

    [Fact]
    public void MustWait_ChecksTheChunksUnderTheBoxAndTheMargin_AndAStampedChunkIsNotResident()
    {
        var world = new VoxelWorld { StreamsChunks = true };
        BuildFloor(world);
        var body = new KinematicBodyState(Feet, new Vector3(0.25f, 0.2f, 0.25f));
        Assert.False(BodyChunkResidency.MustWait(world, in body));

        // Near the east chunk edge the margin reaches chunk (1, 0, 0), which is not loaded.
        var nearEdge = body with { Position = new Vector3(15.2f, 4f, 8.5f) };
        Assert.True(BodyChunkResidency.MustWait(world, in nearEdge));

        // A chunk that only a structure stamp created holds no terrain: it is not resident.
        using (world.BeginStructureStamp()) world.SetVoxel(16, 4, 8, Voxel.CreateSolid(MaterialId.RockLimestone));
        Assert.True(world.TryGetChunk(new ChunkCoord(1, 0, 0), out _));
        Assert.True(BodyChunkResidency.MustWait(world, in nearEdge));
        world.UnloadChunk(new ChunkCoord(1, 0, 0));
        world.GetOrCreateChunk(new ChunkCoord(1, 0, 0)); // the chunk loads with its terrain
        Assert.False(BodyChunkResidency.MustWait(world, in nearEdge));
    }

    [Fact]
    public void AWriteIntoAnUnloadedChunkOfAStreamedWorld_MakesAChunkWithoutTerrain_TheBodyStillWaits()
    {
        // In the game a writer (a structure, a store, a fluid) can write into a chunk that the streamer unloaded. The old
        // code made a nearly empty chunk there that counted as loaded: a body on it fell through the holes.
        var world = new VoxelWorld { StreamsChunks = true };
        BuildFloor(world);
        var body = new KinematicBodyState(Feet, new Vector3(0.25f, 0.2f, 0.25f));
        world.UnloadChunk(Ground);
        world.SetVoxel(2, 3, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        Assert.True(world.TryGetChunk(Ground, out VoxelChunk? written));
        Assert.True(written.IsAwaitingTerrain);
        Assert.True(BodyChunkResidency.MustWait(world, in body));

        var sparse = new VoxelWorld(); // a test world without streaming: a write makes an ordinary chunk
        sparse.SetVoxel(2, 3, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        Assert.True(sparse.TryGetChunk(Ground, out VoxelChunk? plain));
        Assert.False(plain.IsAwaitingTerrain);
    }

    [Fact]
    public void MustWait_AWorldWithoutStreaming_NeverWaits_AndTheRuleAllocatesNothing()
    {
        var world = new VoxelWorld { StreamsChunks = true };
        BuildFloor(world);
        var body = new KinematicBodyState(Feet, new Vector3(0.25f, 0.2f, 0.25f));
        Assert.False(BodyChunkResidency.MustWait(new AirVolume(), in body));
        Assert.False(BodyChunkResidency.MustWait(new VoxelWorld(), in body)); // a test world without streaming: missing chunks are air

        bool wait = false;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) wait |= BodyChunkResidency.MustWait(world, in body);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.False(wait);
    }

    [Fact]
    public void MissingChunks_NamesTheChunksTheBodyWaitsFor()
    {
        var world = new VoxelWorld { StreamsChunks = true };
        BuildFloor(world);
        var nearEdge = new Vector3(15.2f, 4f, 8.5f); // the margin reaches chunk (1, 0, 0)
        Span<ChunkCoord> missing = stackalloc ChunkCoord[4];
        Assert.Equal(1, BodyChunkResidency.MissingChunks(world, nearEdge, new Vector3(0.25f, 0.2f, 0.25f), missing));
        Assert.Equal(new ChunkCoord(1, 0, 0), missing[0]);
        Assert.Equal(0, BodyChunkResidency.MissingChunks(world, Feet, new Vector3(0.25f, 0.2f, 0.25f), missing));
        Assert.Equal(0, BodyChunkResidency.MissingChunks(new VoxelWorld(), nearEdge, Vector3.Zero, missing)); // no streaming
    }

    private sealed class AirVolume : IVoxelVolume
    {
        public Voxel GetVoxel(int x, int y, int z) => Voxel.Air;
    }
}
