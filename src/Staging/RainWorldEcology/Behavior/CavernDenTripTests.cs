using System;
using System.Numerics;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Staging.RainWorldEcology.Behavior;

public sealed class CavernDenTripTests
{
    private const int CycleSeconds = 400; // the shortest cycle that EnvironmentalHazardCycle accepts

    private static readonly CavernDenSettings Settings = CavernDenSettings.FromBank(new ContinuousParameterBank());

    private static EnvironmentalHazardCycle CycleAtPhase(RainHazardPhase phase)
    {
        var cycle = new EnvironmentalHazardCycle(CycleSeconds);
        ulong tick = 0;
        while (cycle.CurrentPhase != phase && tick < 2000)
        {
            cycle.StepSimulationTick(++tick);
        }
        Assert.Equal(phase, cycle.CurrentPhase);
        return cycle;
    }

    [Fact]
    public void DenDecision_FollowsTheHazardCycle_ToDenAtDenAndHomeAgain()
    {
        var home = new Vector3(0.5f, 1.0f, 0.5f);
        var den = new Vector3(12.5f, 1.0f, 0.5f);
        var trip = new CavernDenTrip(home, den);

        var clear = new EnvironmentalHazardCycle(CycleSeconds);
        Assert.False(trip.Step(1, clear, home, in Settings));
        Assert.Equal(DenTripPhase.Roaming, trip.Phase);

        var tremor = CycleAtPhase(RainHazardPhase.PrecycleTremor);
        Assert.True(trip.Step(2, tremor, home, in Settings));
        Assert.Equal(DenTripPhase.ToDen, trip.Phase);
        Assert.Equal(RealizedBehaviorState.ShelterSeeking, trip.Behavior);
        Assert.True(trip.DesiredVelocity.X > 0.0f, "The creature must move toward the den (+X).");
        Assert.True(trip.LastHazardUrgency >= Settings.MinimumUrgency);

        Assert.True(trip.Step(3, tremor, den, in Settings));
        Assert.Equal(DenTripPhase.AtDen, trip.Phase);
        Assert.Equal(RealizedBehaviorState.InShelter, trip.Behavior);

        var downpour = CycleAtPhase(RainHazardPhase.LethalDownpour);
        Assert.True(trip.Step(4, downpour, den, in Settings));
        Assert.Equal(DenTripPhase.AtDen, trip.Phase);

        downpour.ResetCycle(CycleSeconds);
        Assert.True(trip.Step(5, downpour, den, in Settings));
        Assert.Equal(DenTripPhase.ReturningHome, trip.Phase);
        Assert.True(trip.DesiredVelocity.X < 0.0f, "The creature must walk back toward home (-X).");

        Assert.False(trip.Step(6, downpour, home, in Settings));
        Assert.Equal(DenTripPhase.Roaming, trip.Phase);
    }

    [Fact]
    public void DenTrip_WithNoDen_DoesNotControlTheCreature_UntilADenIsAssigned()
    {
        var home = new Vector3(0.5f, 1.0f, 0.5f);
        var trip = new CavernDenTrip(home);
        var tremor = CycleAtPhase(RainHazardPhase.PrecycleTremor);

        Assert.False(trip.HasDen);
        Assert.False(trip.Step(1, tremor, home, in Settings));
        Assert.Equal(DenTripPhase.Roaming, trip.Phase);

        trip.AssignDen(new Vector3(-6.5f, 1.0f, 0.5f));
        Assert.True(trip.Step(2, tremor, home, in Settings));
        Assert.Equal(DenTripPhase.ToDen, trip.Phase);
        Assert.True(trip.DesiredVelocity.X < 0.0f, "The creature must move toward the assigned den (-X).");
    }

    [Fact]
    public void DenTrip_MovesABodyOverRealVoxels_ToTheDenAndStaysThere()
    {
        var world = new VoxelWorld();
        for (int x = -2; x <= 24; x++)
        {
            for (int z = -2; z <= 3; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));
            }
        }
        // One step of one block on the way: the collider steps up by itself
        for (int x = 10; x <= 24; x++)
        {
            for (int z = -2; z <= 3; z++)
            {
                world.SetVoxel(x, 1, z, new Voxel(MaterialId.RockGranite));
            }
        }

        var body = new KinematicBodyState { Position = new Vector3(1.5f, 1.0f, 0.5f), HalfExtents = new Vector3(0.35f, 0.30f, 0.35f) };
        var den = new Vector3(18.5f, 2.0f, 0.5f);
        var trip = new CavernDenTrip(body.Position, den);
        var cycle = CycleAtPhase(RainHazardPhase.WaterAccumulation);

        for (ulong t = 1; t <= 600 && trip.Phase != DenTripPhase.AtDen; t++)
        {
            Assert.True(trip.Step(t, cycle, body.Position, in Settings, world));
            var input = trip.ToKinematicInput();
            AabbVoxelCollider.Step(world, ref body, in input);
        }

        Assert.Equal(DenTripPhase.AtDen, trip.Phase);
        Assert.InRange(MathF.Abs(body.Position.X - den.X), 0.0f, Settings.ArrivalRadiusM);

        Vector3 atDen = body.Position;
        for (ulong t = 601; t <= 720; t++)
        {
            trip.Step(t, cycle, body.Position, in Settings, world);
            var input = trip.ToKinematicInput();
            AabbVoxelCollider.Step(world, ref body, in input);
        }
        Assert.Equal(DenTripPhase.AtDen, trip.Phase);
        Assert.True(Vector3.Distance(atDen, body.Position) < Settings.ArrivalRadiusM, "The creature must stay at the den while the hazard is dangerous.");
    }

    [Fact]
    public void DenTrip_SwimsUpOntoTheBank_WhenThePathLeavesWater()
    {
        // A pool of water, one block deep, then a bank one block higher than the water. A floating body is not
        // grounded, so the collider cannot step it up: the trip must climb (swim up) to the higher path step.
        var world = new VoxelWorld();
        for (int x = -2; x <= 20; x++)
        {
            for (int z = -2; z <= 3; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));
                world.SetVoxel(x, 1, z, x < 8 ? Voxel.CreateFluid(MaterialId.LiquidWater) : new Voxel(MaterialId.RockGranite));
                if (x >= 8) world.SetVoxel(x, 2, z, new Voxel(MaterialId.RockGranite));
            }
        }

        var body = new KinematicBodyState { Position = new Vector3(1.5f, 1.6f, 0.5f), HalfExtents = new Vector3(0.35f, 0.30f, 0.35f) };
        var den = new Vector3(14.5f, 3.0f, 0.5f);
        var trip = new CavernDenTrip(body.Position, den);
        var pathfinder = new Chimera.Core.Navigation.VoxelPathfinder();
        var cycle = CycleAtPhase(RainHazardPhase.WaterAccumulation);

        for (ulong t = 1; t <= 900 && trip.Phase != DenTripPhase.AtDen; t++)
        {
            trip.Step(t, cycle, body.Position, in Settings, world, pathfinder);
            var input = trip.ToKinematicInput();
            AabbVoxelCollider.Step(world, ref body, in input);
        }

        Assert.Equal(DenTripPhase.AtDen, trip.Phase);
        Assert.True(body.Position.Y >= 2.9f, $"The creature must stand on the bank, but its feet are at {body.Position.Y:F2}.");
    }

    [Fact]
    public void WalkHome_Stops_AndAdoptsThePresentPlace_WhenHomeCannotBeReached()
    {
        // Home is inside a sealed rock box: no voxel path leads there, and the straight line ends at the wall.
        var world = new VoxelWorld();
        for (int x = -4; x <= 16; x++)
            for (int z = -4; z <= 4; z++)
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));
        for (int x = 9; x <= 11; x++)
            for (int y = 1; y <= 3; y++)
                for (int z = -1; z <= 1; z++)
                    if (x != 10 || z != 0 || y == 3) world.SetVoxel(x, y, z, new Voxel(MaterialId.RockGranite));

        var settings = new CavernDenSettings(Settings.MoveSpeedMs, Settings.ArrivalRadiusM, Settings.MinimumUrgency, Settings.RepathTicks, homeReturnTimeoutTicks: 240);
        var home = new Vector3(10.5f, 1.0f, 0.5f);
        var den = new Vector3(0.5f, 1.0f, 0.5f);
        var trip = new CavernDenTrip(home, den);
        var pathfinder = new Chimera.Core.Navigation.VoxelPathfinder();
        var body = new KinematicBodyState { Position = den, HalfExtents = new Vector3(0.35f, 0.30f, 0.35f) };

        trip.Step(1, CycleAtPhase(RainHazardPhase.WaterAccumulation), body.Position, in settings, world, pathfinder);
        Assert.Equal(DenTripPhase.AtDen, trip.Phase);

        var clear = new EnvironmentalHazardCycle(CycleSeconds);
        ulong t = 2;
        for (; t < 2 + 600 && trip.Phase != DenTripPhase.Roaming; t++)
        {
            trip.Step(t, clear, body.Position, in settings, world, pathfinder);
            var input = trip.ToKinematicInput();
            AabbVoxelCollider.Step(world, ref body, in input);
        }

        Assert.Equal(DenTripPhase.Roaming, trip.Phase);
        Assert.False(trip.OwnsMovement, "After the timeout the normal behaviour of the creature must control it again.");
        Assert.InRange((long)t, 200L, 260L); // the timeout ends the walk, not an arrival
        Assert.True(Vector3.Distance(trip.HomePosition, home) > 1.0f, "The unreachable home is replaced by the present place.");
        Assert.True(Vector3.Distance(trip.HomePosition, body.Position) < 0.5f);
    }

    [Fact]
    public void ClearedDen_IsNotUsed_InTheNextHazard()
    {
        // The den of the last hazard is cleared before a new search. When the new search finds nothing,
        // the trip must not go to the old den.
        var trip = new CavernDenTrip(new Vector3(0.5f, 1.0f, 0.5f), new Vector3(12.5f, 1.0f, 0.5f));
        trip.ClearDen();
        Assert.False(trip.HasDen);
        var cycle = CycleAtPhase(RainHazardPhase.WaterAccumulation);
        Assert.False(trip.Step(1, cycle, new Vector3(0.5f, 1.0f, 0.5f), in Settings));
        Assert.Equal(DenTripPhase.Roaming, trip.Phase);
    }

    [Fact]
    public void FloatingBody_BesideAHigherPathStep_AsksForAJumpOnThatTick()
    {
        // Water one block deep (y = 1) and a bank one block higher (solid y = 1..2 from x = 8). The body floats in the
        // water cell beside the bank. The next path step is the bank, so the trip must ask for a climb (jump) now:
        // a floating body is not grounded, and the collider cannot step it up.
        var world = new VoxelWorld();
        for (int x = -2; x <= 20; x++)
        {
            for (int z = -2; z <= 3; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));
                world.SetVoxel(x, 1, z, x < 8 ? Voxel.CreateFluid(MaterialId.LiquidWater) : new Voxel(MaterialId.RockGranite));
                if (x >= 8) world.SetVoxel(x, 2, z, new Voxel(MaterialId.RockGranite));
            }
        }

        var floating = new Vector3(7.5f, 1.6f, 0.5f);
        var trip = new CavernDenTrip(new Vector3(1.5f, 1.6f, 0.5f), new Vector3(14.5f, 3.0f, 0.5f));
        Assert.True(trip.Step(1, CycleAtPhase(RainHazardPhase.WaterAccumulation), floating, in Settings, world, new Chimera.Core.Navigation.VoxelPathfinder()));

        Assert.True(trip.ToKinematicInput().Jump, "The trip must ask for a climb on the tick when the next path step is the higher bank.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShelterDen_TheLizardRestsOnTheShelterFloor_OnlyWhenTheTripTargetsTheCellCentre(bool useCellCentre)
    {
        // The real shelter of the game (VoxelShelterBuilder) on flat granite, and its den position as the game makes it:
        // (originX + 2, originY + 1, originZ + 2), a block corner between furniture blocks.
        const int ox = 0, oy = 10, oz = 0;
        var world = new VoxelWorld();
        for (int x = -12; x <= 12; x++)
            for (int z = -12; z <= 12; z++)
                world.SetVoxel(x, oy, z, new Voxel(MaterialId.RockGranite));
        VoxelShelterBuilder.ConstructShelter(world, ox, oy, oz);
        var denCorner = new Vector3(ox + 2, oy + 1, oz + 2);
        var den = useCellCentre ? CavernDenTrip.CellCentreOf(denCorner) : denCorner;

        var body = new KinematicBodyState { Position = new Vector3(ox + 2.5f, oy + 1.0f, oz + 3.5f), HalfExtents = new Vector3(0.35f, 0.30f, 0.35f) };
        var trip = new CavernDenTrip(body.Position, den);
        var pathfinder = new Chimera.Core.Navigation.VoxelPathfinder();
        var cycle = CycleAtPhase(RainHazardPhase.WaterAccumulation);
        for (ulong t = 1; t <= 600 && trip.Phase != DenTripPhase.AtDen; t++)
        {
            trip.Step(t, cycle, body.Position, in Settings, world, pathfinder);
            var input = trip.ToKinematicInput();
            AabbVoxelCollider.Step(world, ref body, in input);
        }
        for (ulong t = 601; t <= 660; t++) // settle at the den
        {
            trip.Step(t, cycle, body.Position, in Settings, world, pathfinder);
            var input = trip.ToKinematicInput();
            AabbVoxelCollider.Step(world, ref body, in input);
        }

        var under = world.GetVoxel((int)MathF.Floor(body.Position.X), (int)MathF.Floor(body.Position.Y) - 1, (int)MathF.Floor(body.Position.Z));
        if (useCellCentre)
        {
            Assert.Equal(DenTripPhase.AtDen, trip.Phase);
            Assert.True(under.IsSolid, $"With the cell centre the lizard must stand on the shelter floor; it is at {body.Position} with {under.Material} under it.");
        }
        else
        {
            Assert.False(under.IsSolid && MathF.Abs(body.Position.Y - (oy + 1)) < 0.01f, $"Expected the corner target to fail as in proof run 12; the lizard is at {body.Position}.");
        }
    }

    [Fact]
    public void WalkHome_Timeout_InWater_EndsTheTrip_ButKeepsTheOldHome()
    {
        // The creature waits in a pool of water (y = 1) when the walk home times out: water is not a home.
        var world = new VoxelWorld();
        for (int x = -4; x <= 16; x++)
            for (int z = -4; z <= 4; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));
                world.SetVoxel(x, 1, z, Voxel.CreateFluid(MaterialId.LiquidWater));
            }
        var settings = new CavernDenSettings(Settings.MoveSpeedMs, Settings.ArrivalRadiusM, Settings.MinimumUrgency, Settings.RepathTicks, homeReturnTimeoutTicks: 60);
        var home = new Vector3(40.5f, 1.0f, 0.5f); // outside the world: no path
        var inWater = new Vector3(0.5f, 1.6f, 0.5f);
        var trip = new CavernDenTrip(home, inWater);
        trip.Step(1, CycleAtPhase(RainHazardPhase.WaterAccumulation), inWater, in settings, world);
        Assert.Equal(DenTripPhase.AtDen, trip.Phase);

        var clear = new EnvironmentalHazardCycle(CycleSeconds);
        for (ulong t = 2; t < 200 && trip.Phase != DenTripPhase.Roaming; t++)
        {
            trip.Step(t, clear, inWater, in settings, world); // the creature does not move (it is held in the water)
        }

        Assert.Equal(DenTripPhase.Roaming, trip.Phase);
        Assert.Equal(home, trip.HomePosition);
    }

    [Fact]
    public void DenTrip_Step_DoesNotAllocate()
    {
        var trip = new CavernDenTrip(new Vector3(0.5f, 1.0f, 0.5f), new Vector3(30.5f, 1.0f, 0.5f));
        var cycle = CycleAtPhase(RainHazardPhase.PrecycleTremor);
        var position = new Vector3(0.5f, 1.0f, 0.5f);

        for (ulong t = 1; t <= 120; t++)
        {
            trip.Step(t, cycle, position, in Settings);
            position += trip.DesiredVelocity * (1.0f / 60.0f);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 121; t <= 1320; t++)
        {
            trip.Step(t, cycle, position, in Settings);
            position += trip.DesiredVelocity * (1.0f / 60.0f);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void DenTrip_FullWeatherHazardCycleEnd_ReturnsLizardHomeToRoaming()
    {
        var world = new VoxelWorld();
        for (int x = -4; x <= 20; x++)
            for (int z = -4; z <= 4; z++)
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));

        var storm = StormWaterSettings.FromBank(new ContinuousParameterBank());
        var cycle = new EnvironmentalHazardCycle(CycleSeconds);
        var pathfinder = new Chimera.Core.Navigation.VoxelPathfinder();
        var home = new Vector3(1.5f, 1.0f, 0.5f);
        var den = new Vector3(12.5f, 1.0f, 0.5f);
        var pos = home;
        var trip = new CavernDenTrip(home, den);

        bool reachedDen = false;
        bool returnedToClear = false;
        ulong microTick = 0;

        for (int sec = 1; sec <= 1200; sec++)
        {
            var prev = cycle.CurrentPhase;
            cycle.StepWeatherTick((ulong)sec, cloudWater01: 0.5f, in storm);
            for (int f = 0; f < 60; f++)
            {
                microTick++;
                if (trip.Step(microTick, cycle, pos, in Settings, world, pathfinder))
                    pos += new Vector3(trip.DesiredVelocity.X, 0.0f, trip.DesiredVelocity.Z) * (1.0f / 60.0f);
                if (trip.Phase == DenTripPhase.AtDen) reachedDen = true;
            }
            if (prev == RainHazardPhase.LethalDownpour && cycle.CurrentPhase == RainHazardPhase.Clear)
            {
                returnedToClear = true;
                for (int afterSec = 1; afterSec <= 20; afterSec++)
                {
                    cycle.StepWeatherTick((ulong)(sec + afterSec), cloudWater01: 0.5f, in storm);
                    for (int f = 0; f < 60; f++)
                    {
                        microTick++;
                        if (trip.Step(microTick, cycle, pos, in Settings, world, pathfinder))
                            pos += new Vector3(trip.DesiredVelocity.X, 0.0f, trip.DesiredVelocity.Z) * (1.0f / 60.0f);
                    }
                }
                break;
            }
        }

        Assert.True(reachedDen, "Lizard must reach its den during the hazard.");
        Assert.True(returnedToClear, "Hazard must end naturally back to Clear.");
        Assert.Equal(DenTripPhase.Roaming, trip.Phase);
        Assert.InRange(Vector3.Distance(pos, home), 0.0f, Settings.ArrivalRadiusM + 0.1f);
    }
}
