using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Macro.Geology;
using Chimera.Core.MathEngine;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.MacroGeometry;
using Chimera.Staging.RainWorldEcology.Hazards;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Staging.RainWorldEcology.Behavior;

/// <summary>
/// The Red Lizard den trip of the cavern ecology proof on the real terrain of the TEST SEED with the real shelter:
/// it roams after its prey, the hazard starts, it finds a den and walks there on the real voxels.
/// Before the collider fix it was buried 2 m down in silt and never left (462.5, 57.0, -337.5).
/// </summary>
public sealed class RedLizardDenTripAtTheTestSeedHomeTests
{
    private static readonly ulong Seed = WorldConfig.HashSeed("3249654f4f44954");
    private readonly ITestOutputHelper _output;
    public RedLizardDenTripAtTheTestSeedHomeTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void TheRedLizardRoams_ThenReachesItsDenDuringTheHazard()
    {
        var strat = new GeologicalStratigraphyGenerator(Seed);
        var caverns = new DfCavernStratigraphyGenerator(worldSeed: Seed);
        var macro = new MacroGeometryVolumeGenerator(Seed);
        var world = new VoxelWorld();
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, Seed, SpawnPointResolver.DefaultSpawnRadiusMeters);
        int bx = (int)MathF.Floor(spawn.X), bz = (int)MathF.Floor(spawn.Z);
        var (ox, oy, oz) = VoxelShelterBuilder.ChooseShelterOrigin(strat, bx, bz);
        int minCx = (Math.Min(bx, ox) >> 4) - 1;
        int maxCx = (Math.Max(bx + 16, ox + 16) >> 4) + 1;
        int minCy = Math.Max(0, (oy >> 4) - 1);
        int maxCy = (oy >> 4) + 2;
        int minCz = (Math.Min(bz, oz) >> 4) - 1;
        int maxCz = (Math.Max(bz + 16, oz + 16) >> 4) + 1;
        for (int cx = minCx; cx <= maxCx; cx++)
            for (int cy = minCy; cy <= maxCy; cy++)
                for (int cz = minCz; cz <= maxCz; cz++)
                    world.GenerateSingleChunk(strat, caverns, new ChunkCoord(cx, cy, cz), macro, null, -256, -256);
        VoxelShelterBuilder.ConstructShelter(world, ox, oy, oz);

        // Roaming: the prey chase of MainWorld.Colonists.cs, from the start places of MainWorld.Startup.Creatures.
        var home = new Vector3(bx + 16, strat.GetSurfaceElevation(bx + 16, bz + 16) + 1, bz + 16);
        var prey = new Vector3(bx + 12, strat.GetSurfaceElevation(bx + 12, bz + 6) + 1, bz + 6);
        var lizard = CavernLizardEcologyEngine.CreateLizard(101, CavernLizardKind.RedApex, home, 0.0f);
        var body = new KinematicBodyState { Position = home, HalfExtents = new Vector3(0.35f, 0.30f, 0.35f) };
        for (int tick = 1; tick <= 600; tick++)
        {
            CavernLizardEcologyEngine.StepLizardMicroTick(ref lizard, in prey, hasValidPreyTarget: true, isNearVerticalWall: false, 1.0f / 60.0f);
            body.Velocity = (lizard.Position - body.Position) * 60.0f;
            var horizontal = new Vector2(body.Velocity.X, body.Velocity.Z);
            var roam = new KinematicInput(horizontal, jump: false, moveSpeed: horizontal.Length(), gravity: KinematicInput.DefaultGravity);
            AabbVoxelCollider.Step(world, ref body, in roam, strat, bodyDryMassKg: 38.0f);
            lizard.Position = body.Position;
        }

        // The hazard: the den search of MainWorld.Ecology (a natural den, else the shelter den at the main room centre).
        var cycle = new EnvironmentalHazardCycle(400);
        ulong hazardTick = 0;
        while (!CavernDenTrip.IsHazardDangerous(cycle)) cycle.StepSimulationTick(++hazardTick);
        var denSettings = NaturalDenSettings.FromBank(new ContinuousParameterBank());
        bool natural = new NaturalDenFinder().TryFindDen(world, body.Position, in denSettings, out Vector3 den);
        if (!natural) den = CavernDenTrip.CellCentreOf(new Vector3(ox + 2, oy + 1, oz + 2));
        _output.WriteLine($"Red Lizard at {body.Position} after the chase; den {den} (natural {natural}).");

        var trip = new CavernDenTrip(home);
        trip.AssignDen(den);
        var settings = CavernDenSettings.FromBank(new ContinuousParameterBank());
        var pathfinder = new VoxelPathfinder();
        for (ulong tick = 1; tick <= 1200 && trip.Phase != DenTripPhase.AtDen; tick++)
        {
            trip.Step(tick, cycle, body.Position, in settings, world, pathfinder);
            var input = trip.ToKinematicInput();
            AabbVoxelCollider.Step(world, ref body, in input, strat, bodyDryMassKg: 38.0f);
        }
        Assert.True(trip.Phase == DenTripPhase.AtDen, $"The Red Lizard must reach its den {den} in 20 s; it is at {body.Position}, phase {trip.Phase}, path {trip.HasPath}.");
    }
}
