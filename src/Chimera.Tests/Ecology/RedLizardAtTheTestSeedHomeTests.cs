using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.MacroGeometry;
using Xunit;

namespace Chimera.Tests.Ecology;

/// <summary>
/// The Red Lizard of the cavern ecology proof on the real generated terrain of the TEST SEED, with the real shelter.
/// In every proof run it stayed at (462.5, 57.0, -337.5) with "path yes" and drowned in the downpour: its body was
/// buried 2 m down in silt before the hazard started.
/// </summary>
public sealed class RedLizardAtTheTestSeedHomeTests
{
    private static readonly ulong Seed = WorldConfig.HashSeed("3249654f4f44954");

    /// <summary>The TEST SEED terrain around the start, with the shelter where the game builds it.</summary>
    private static (VoxelWorld world, GeologicalStratigraphyGenerator strat, int baseX, int baseZ) GenerateTestSeedHome()
    {
        var strat = new GeologicalStratigraphyGenerator(Seed);
        var caverns = new DfCavernStratigraphyGenerator(worldSeed: Seed);
        var macro = new MacroGeometryVolumeGenerator(Seed);
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, Seed, SpawnPointResolver.DefaultSpawnRadiusMeters);
        int baseX = (int)MathF.Floor(spawn.X), baseZ = (int)MathF.Floor(spawn.Z);
        int scx = baseX >> 4, scy = (int)MathF.Floor(spawn.Y) >> 4, scz = baseZ >> 4;
        var world = new VoxelWorld();
        for (int cx = scx - 2; cx <= scx + 2; cx++)
            for (int cy = scy - 2; cy <= scy + 1; cy++)
                for (int cz = scz - 2; cz <= scz + 2; cz++)
                    world.GenerateSingleChunk(strat, caverns, new ChunkCoord(cx, cy, cz), macro, null, -256, -256);
        var (ox, oy, oz) = VoxelShelterBuilder.ChooseShelterOrigin(strat, baseX, baseZ);
        VoxelShelterBuilder.ConstructShelter(world, ox, oy, oz);
        return (world, strat, baseX, baseZ);
    }

    [Fact]
    public void TheRedLizardChasesItsPrey_OverTheSiltSlope_AndDoesNotSinkIntoTheGround()
    {
        var (world, strat, bx, bz) = GenerateTestSeedHome();
        // The start places of MainWorld.Startup.Creatures: the Red Lizard (agent 0) and its prey, the Green Lizard (agent 1).
        var start = new Vector3(bx + 16, strat.GetSurfaceElevation(bx + 16, bz + 16) + 1, bz + 16);
        var prey = new Vector3(bx + 12, strat.GetSurfaceElevation(bx + 12, bz + 6) + 1, bz + 6);
        var lizard = CavernLizardEcologyEngine.CreateLizard(101, CavernLizardKind.RedApex, start, 0.0f);
        var body = new KinematicBodyState { Position = start, HalfExtents = new Vector3(0.35f, 0.30f, 0.35f) };

        for (int tick = 1; tick <= 600; tick++)
        {
            // The roaming step of the Red Lizard in MainWorld.Colonists.cs.
            CavernLizardEcologyEngine.StepLizardMicroTick(ref lizard, in prey, hasValidPreyTarget: true, isNearVerticalWall: false, 1.0f / 60.0f);
            body.Velocity = (lizard.Position - body.Position) * 60.0f;
            var horizontal = new Vector2(body.Velocity.X, body.Velocity.Z);
            var input = new KinematicInput(horizontal, jump: false, moveSpeed: horizontal.Length(), gravity: KinematicInput.DefaultGravity);
            AabbVoxelCollider.Step(world, ref body, in input, strat, bodyDryMassKg: 38.0f);
            lizard.Position = body.Position;
        }
        // Before: the slope walk held the feet inside the top silt voxel, a step in the slope stopped the walk, and the fall
        // speed of the chase carried the feet through that voxel. The body was then held at (462.35, 57, -337.65) in the silt.
        Assert.False(AabbVoxelCollider.Overlaps(world, Aabb.FromFeetCenter(body.Position, body.HalfExtents)), $"The Red Lizard is in the ground at {body.Position}.");
        Assert.True(Vector3.Distance(body.Position, prey) < 1.5f, $"The Red Lizard must reach its prey at {prey}; it is at {body.Position}.");
    }
}
