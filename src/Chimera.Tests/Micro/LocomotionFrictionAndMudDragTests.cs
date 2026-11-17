using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Kinematics;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class LocomotionFrictionAndMudDragTests
{
    [Fact]
    public void StepMicroTick_AttenuatesSpeedInMudSiltAndWater()
    {
        var dryWorld = new VoxelWorld();
        var muddyWorld = new VoxelWorld();

        // 1. Dry stone floor (0 moisture, 0 silt)
        for (int x = -2; x <= 10; x++)
        {
            dryWorld.PlaceVoxel(x, 0, 0, MaterialId.RockGranite);
        }

        // 2. Wet silt floor (255 moisture, Level 3 Silt) + ankle-deep water
        for (int x = -2; x <= 10; x++)
        {
            var siltVoxel = new Voxel(
                MaterialId.SoilSilt,
                Voxel.StandardRoomTemperatureK,
                0,
                VoxelFlags.Solid,
                0,
                0,
                new VoxelSliderVector(moisture: 255, floraTurfGrowth: 0, aggregateGravel: 0, strainAndSilt: 0xC0)); // 0xC0 = Level 3 silt
            muddyWorld.SetVoxel(x, 0, 0, siltVoxel);

            // Ankle-deep water puddle (Volume = 64)
            var puddleVoxel = new Voxel(
                MaterialId.LiquidWater,
                Voxel.StandardRoomTemperatureK,
                0,
                VoxelFlags.Fluid | VoxelFlags.Transparent,
                0,
                fluidVolume: 64,
                default);
            muddyWorld.SetVoxel(x, 1, 0, puddleVoxel);
        }

        var pathfinder = new VoxelPathfinder();
        var locomotion = new UnifiedHumanoidLocomotionEngine();
        var health = PawnHealthSet.CreateFresh();

        Vector3 start = new Vector3(0.5f, 1.0f, 0.5f);
        Vector3 goal = new Vector3(8.5f, 1.0f, 0.5f);

        // Advance 10 ticks in dry world
        locomotion.RequestPath(pathfinder, dryWorld, start, goal, 1);
        Vector3 posDry = start;
        Vector3 velDry = Vector3.Zero;
        for (ulong t = 1; t <= 10; t++)
        {
            locomotion.StepMicroTick(t, dryWorld, in health, ref posDry, ref velDry, out _, out _);
        }

        // Advance 10 ticks in muddy world
        locomotion.CancelPath();
        locomotion.RequestPath(pathfinder, muddyWorld, start, goal, 1);
        Vector3 posMud = start;
        Vector3 velMud = Vector3.Zero;
        for (ulong t = 1; t <= 10; t++)
        {
            locomotion.StepMicroTick(t, muddyWorld, in health, ref posMud, ref velMud, out _, out _);
        }

        // Muddy traversal must suffer substantial drag deceleration
        Assert.True(posDry.X > posMud.X, $"Dry position ({posDry.X}) must exceed Mud position ({posMud.X})");
        Assert.True(velDry.X > velMud.X, $"Dry velocity ({velDry.X}) must exceed Mud velocity ({velMud.X})");
    }

    [Fact]
    public void Pathfinder_PrefersDryGraniteOverMudSiltDetour()
    {
        var world = new VoxelWorld();

        // Direct path through mud silt
        for (int x = 0; x <= 10; x++)
        {
            var siltVoxel = new Voxel(
                MaterialId.SoilSilt,
                Voxel.StandardRoomTemperatureK,
                0,
                VoxelFlags.Solid,
                0,
                0,
                new VoxelSliderVector(moisture: 255, floraTurfGrowth: 0, aggregateGravel: 0, strainAndSilt: 0xC0));
            world.SetVoxel(x, 0, 0, siltVoxel);
        }

        // Clean granite bypass alongside
        for (int x = 0; x <= 10; x++)
        {
            world.PlaceVoxel(x, 0, 1, MaterialId.RockGranite);
        }

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, new Vector3(0, 0, 0), new Vector3(10, 0, 0));

        Assert.True(result.Success);
        // The pathfinder will naturally step into Z=1 (granite) to minimize terrain cost
        bool usedGraniteLane = false;
        for (int i = 0; i < result.WaypointCount; i++)
        {
            if (MathF.Round(result[i].Z) == 1) usedGraniteLane = true;
        }

        Assert.True(usedGraniteLane, "Pathfinder should choose low-friction dry granite over high-drag mud silt.");
    }
}
