using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Water in the hydrology engine must come to rest. Before the fix, lateral flow used the depths from the start of the
/// step and gave half of each difference to every lower neighbour, so shelter water sloshed for ever. The voxel sync then
/// changed about 10 voxels at each 10 Hz step and the idle game remeshed chunks without end.
/// </summary>
public class HydrologyComesToRestTests
{
    // The water depths of the TEST SEED shelter canal row after 100 steps (from the idle game reproduction).
    private static readonly byte[] SloshingRow = { 6, 4, 6, 1, 5, 2, 6, 1, 6, 3 };

    private static DfSubterraneanHydrologyEngine CreateCanal()
    {
        var hydrology = new DfSubterraneanHydrologyEngine(SloshingRow.Length, 3, 3);
        for (int x = 0; x < SloshingRow.Length; x++)
        {
            for (int z = 0; z < 3; z++) hydrology.SetSolid(x, 0, z, isSolid: true); // canal floor
            hydrology.SetSolid(x, 1, 0, isSolid: true); // canal walls
            hydrology.SetSolid(x, 1, 2, isSolid: true);
            hydrology.GetCell(x, 1, 1).WaterDepth = SloshingRow[x];
        }
        return hydrology;
    }

    private static int TotalWater(DfSubterraneanHydrologyEngine hydrology)
    {
        int total = 0;
        for (int y = 0; y < hydrology.SizeY; y++)
            for (int z = 0; z < hydrology.SizeZ; z++)
                for (int x = 0; x < hydrology.SizeX; x++)
                    total += hydrology.GetCell(x, y, z).WaterDepth;
        return total;
    }

    [Fact]
    public void ShelterCanalWater_ComesToRest_AndKeepsItsVolume()
    {
        var hydrology = CreateCanal();
        int volume = TotalWater(hydrology);

        ulong tick = 0;
        for (int i = 0; i < 100; i++) hydrology.Step(tick += 6);

        var rest = new byte[SloshingRow.Length];
        for (int x = 0; x < rest.Length; x++) rest[x] = hydrology.GetCell(x, 1, 1).WaterDepth;
        for (int i = 0; i < 100; i++) hydrology.Step(tick += 6);

        for (int x = 0; x < rest.Length; x++)
        {
            Assert.Equal(rest[x], hydrology.GetCell(x, 1, 1).WaterDepth);
            if (x > 0) Assert.InRange(rest[x] - rest[x - 1], -1, 1);
        }
        Assert.Equal(volume, TotalWater(hydrology));
    }

    [Fact]
    public void RealShelterLayout_WaterComesToRest_AndTheSyncStops()
    {
        var world = new VoxelWorld();
        const int originX = 0, originY = 60, originZ = 0;
        for (int x = -24; x < 24; x++)
            for (int z = -24; z < 24; z++)
                for (int y = originY - 8; y < originY; y++)
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 293)); // flat ground under the shelter
        VoxelShelterBuilder.ConstructShelter(world, originX, originY, originZ);

        const int ox = -24, oy = originY - 8, oz = -24;
        var hydrology = new DfSubterraneanHydrologyEngine(48, 24, 48);
        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(hydrology, world, ox, oy, oz);
        Assert.True(TotalWater(hydrology) > 0, "The shelter must put water into the hydrology box.");

        ulong tick = 0;
        for (int i = 0; i < 200; i++)
        {
            hydrology.Step(tick += 6);
            SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydrology, world, ox, oy, oz);
        }
        for (int i = 0; i < 60; i++)
        {
            hydrology.Step(tick += 6);
            Assert.Equal(0, SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydrology, world, ox, oy, oz));
        }
    }

    [Fact]
    public void WaterAtRest_DoesNotChangeVoxels_AtTheNextSync()
    {
        var world = new VoxelWorld();
        var hydrology = CreateCanal();
        ulong tick = 0;
        for (int i = 0; i < 100; i++)
        {
            hydrology.Step(tick += 6);
            SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydrology, world, 0, 0, 0);
        }

        for (int i = 0; i < 60; i++)
        {
            hydrology.Step(tick += 6);
            Assert.Equal(0, SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydrology, world, 0, 0, 0));
        }
    }
}
