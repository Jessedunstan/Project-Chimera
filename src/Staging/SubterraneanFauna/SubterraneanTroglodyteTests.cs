using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Staging.SubterraneanFauna;

public class SubterraneanTroglodyteTests
{
    private sealed class MockVoxelVolume : IVoxelVolume
    {
        private readonly Voxel[,,] _voxels = new Voxel[32, 32, 32];

        public Voxel GetVoxel(int x, int y, int z)
        {
            if (x < 0 || x >= 32 || y < 0 || y >= 32 || z < 0 || z >= 32)
                return Voxel.Air;
            return _voxels[x, y, z];
        }

        public void SetVoxel(int x, int y, int z, Voxel voxel)
        {
            if (x >= 0 && x < 32 && y >= 0 && y < 32 && z >= 0 && z < 32)
                _voxels[x, y, z] = voxel;
        }
    }

    [Fact]
    public void Troglodyte_ClimbsTowerCap_AndNestsInCanopy()
    {
        var world = new MockVoxelVolume();

        // Floor at Y=1
        for (int x = 0; x < 32; x++)
        {
            for (int z = 0; z < 32; z++)
            {
                world.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.RockLimestone, 293));
            }
        }

        // Tower Cap at (16, Y, 16): trunk Y=2..6, Spore Cap at Y=7..8
        for (int y = 2; y <= 6; y++)
        {
            world.SetVoxel(16, y, 16, Voxel.CreateSolid(MaterialId.WoodTowerCap, 293, bioluminescence: 35));
        }
        world.SetVoxel(16, 7, 16, Voxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 220));
        world.SetVoxel(15, 7, 16, Voxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 220));
        world.SetVoxel(17, 7, 16, Voxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 220));
        world.SetVoxel(16, 7, 15, Voxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 220));
        world.SetVoxel(16, 7, 17, Voxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 220));

        // Place troglodyte at base of trunk
        var state = TroglodyteState.Create(new Vector3(16.6f, 2.0f, 16.0f));
        state.TrunkBase = new Vector3(16.5f, 2.0f, 16.5f);
        state.CanopyTopY = 7.5f;
        state.Behavior = TroglodyteBehavior.ApproachingTrunk;

        // Step simulation for 3 seconds (180 ticks)
        for (ulong tick = 0; tick < 180; tick++)
        {
            TroglodyteKinematics.StepTick(ref state, world, floodWaterLevelY: 0f, tick);
        }

        // Verify troglodyte successfully climbed trunk and nested in canopy!
        Assert.True(state.Position.Y >= 6.5f, $"Expected elevation >= 6.5m, got {state.Position.Y}");
        Assert.Equal(TroglodyteBehavior.NestingInCanopy, state.Behavior);
        Assert.True(state.IsInCanopy);
        Assert.True(state.CanopyPerchTimer > 0f);
    }

    [Fact]
    public void Troglodyte_SwimsBuoyantWater_AndClimbsBank()
    {
        var world = new MockVoxelVolume();

        // Solid floor at Y=0
        for (int x = 0; x < 32; x++)
        {
            for (int z = 0; z < 32; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        // Water channel: X = 10..15, Y = 1, Z = 0..31
        for (int x = 10; x <= 15; x++)
        {
            for (int z = 0; z < 32; z++)
            {
                world.SetVoxel(x, 1, z, Voxel.CreateFluid(MaterialId.LiquidWater, 285));
            }
        }

        // Solid banks at X <= 9 and X >= 16 at Y = 1
        for (int x = 0; x <= 9; x++)
        {
            for (int z = 0; z < 32; z++)
            {
                world.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.SoilLoam, 293));
            }
        }
        for (int x = 16; x < 32; x++)
        {
            for (int z = 0; z < 32; z++)
            {
                world.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.SoilLoam, 293));
            }
        }

        // Place troglodyte in middle of water channel
        var state = TroglodyteState.Create(new Vector3(14.8f, 1.0f, 16.0f));
        state.Behavior = TroglodyteBehavior.SwimmingChannel;

        // Step simulation for 120 ticks (2 seconds)
        for (ulong tick = 0; tick < 120; tick++)
        {
            TroglodyteKinematics.StepTick(ref state, world, floodWaterLevelY: 0f, tick);
        }

        // Verify troglodyte swam towards the nearest bank and climbed out
        Assert.True(state.ReachedBank, "Troglodyte should have reached and climbed the bank!");
        Assert.Equal(TroglodyteBehavior.Idle, state.Behavior);
        Assert.False(state.IsInWater);
    }

    [Fact]
    public void Troglodyte_HazardSensing_EvacuatesToCanopy()
    {
        var world = new MockVoxelVolume();

        // Floor at Y=1
        for (int x = 0; x < 32; x++)
        {
            for (int z = 0; z < 32; z++)
            {
                world.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.RockLimestone, 293));
            }
        }

        // Tower Cap at (16, Y, 16): trunk Y=2..6, Spore Cap at Y=7
        for (int y = 2; y <= 6; y++)
        {
            world.SetVoxel(16, y, 16, Voxel.CreateSolid(MaterialId.WoodTowerCap, 293, bioluminescence: 35));
        }
        world.SetVoxel(16, 7, 16, Voxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 220));

        // Place troglodyte at (16.6, 2.0, 16.0)
        var state = TroglodyteState.Create(new Vector3(16.6f, 2.0f, 16.0f));
        state.TrunkBase = new Vector3(16.5f, 2.0f, 16.5f);
        state.CanopyTopY = 7.5f;
        state.Behavior = TroglodyteBehavior.Idle;

        float maxUrgencySeen = 0f;

        // Trigger subterranean flood surge at Y = 3.5m (water rising over troglodyte)
        for (ulong tick = 0; tick < 200; tick++)
        {
            TroglodyteKinematics.StepTick(ref state, world, floodWaterLevelY: 3.5f, tick);
            if (state.HazardUrgency > maxUrgencySeen)
                maxUrgencySeen = state.HazardUrgency;
        }

        // Verify hazard urgency spiked and troglodyte sought refuge in Tower Cap canopy!
        Assert.True(maxUrgencySeen > 0.4f, $"Expected peak hazard urgency > 0.4, got {maxUrgencySeen}");
        Assert.True(state.Position.Y >= 6.5f, $"Expected elevation in canopy >= 6.5m, got {state.Position.Y}");
        Assert.Equal(TroglodyteBehavior.NestingInCanopy, state.Behavior);
    }

    [Fact]
    public void Troglodyte_RisingVoxelWater_TriggersHazardEscape()
    {
        var world = new MockVoxelVolume();

        // Floor at Y=1
        for (int x = 0; x < 32; x++)
        {
            for (int z = 0; z < 32; z++)
            {
                world.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.RockLimestone, 293));
            }
        }

        // Tower Cap at (16, Y, 16): trunk Y=2..6, Spore Cap at Y=7
        for (int y = 2; y <= 6; y++)
        {
            world.SetVoxel(16, y, 16, Voxel.CreateSolid(MaterialId.WoodTowerCap, 293, bioluminescence: 35));
        }
        world.SetVoxel(16, 7, 16, Voxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 220));

        // Place troglodyte at (16.6, 2.0, 16.0)
        var state = TroglodyteState.Create(new Vector3(16.6f, 2.0f, 16.0f));
        state.TrunkBase = new Vector3(16.5f, 2.0f, 16.5f);
        state.CanopyTopY = 7.5f;
        state.Behavior = TroglodyteBehavior.Idle;

        // Flood floor with real voxel fluid (Y=2 filled with water)
        for (int x = 14; x <= 18; x++)
        {
            for (int z = 14; z <= 18; z++)
            {
                world.SetVoxel(x, 2, z, Voxel.CreateFluid(MaterialId.LiquidWater, 285));
            }
        }

        float maxUrgencySeen = 0f;

        // Step simulation for 260 ticks with floodWaterLevelY = 0 (relying strictly on real voxel water sensing)
        for (ulong tick = 0; tick < 260; tick++)
        {
            TroglodyteKinematics.StepTick(ref state, world, floodWaterLevelY: 0f, tick);
            if (state.HazardUrgency > maxUrgencySeen)
                maxUrgencySeen = state.HazardUrgency;
        }

        // Verify troglodyte senses real voxel water, urgency spikes, and creature escapes up trunk to canopy
        Assert.True(maxUrgencySeen > 0.4f, $"Expected peak hazard urgency > 0.4 from voxel water, got {maxUrgencySeen}");
        Assert.True(state.Position.Y >= 6.5f, $"Expected elevation in canopy >= 6.5m, got {state.Position.Y}");
        Assert.Equal(TroglodyteBehavior.NestingInCanopy, state.Behavior);
    }

    [Fact]
    public void Troglodyte_ZeroGcAllocation_Across1000Ticks()
    {
        var world = new MockVoxelVolume();

        // Floor at Y=1
        for (int x = 0; x < 32; x++)
        {
            for (int z = 0; z < 32; z++)
            {
                world.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.RockLimestone, 293));
            }
        }
        for (int y = 2; y <= 6; y++)
        {
            world.SetVoxel(16, y, 16, Voxel.CreateSolid(MaterialId.WoodTowerCap, 293));
        }
        world.SetVoxel(16, 7, 16, Voxel.CreateSolid(MaterialId.FloraSporeCap, 293));

        var state = TroglodyteState.Create(new Vector3(16.5f, 2.0f, 16.5f));
        state.TrunkBase = new Vector3(16.5f, 2.0f, 16.5f);
        state.CanopyTopY = 7.5f;
        state.Behavior = TroglodyteBehavior.ClimbingStem;

        // Warm up JIT
        for (ulong i = 0; i < 50; i++)
        {
            TroglodyteKinematics.StepTick(ref state, world, floodWaterLevelY: 0f, i);
        }

        // Measure steady-state GC allocation
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong i = 0; i < 1000; i++)
        {
            TroglodyteKinematics.StepTick(ref state, world, floodWaterLevelY: 0f, i);
        }

        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = bytesAfter - bytesBefore;

        Assert.Equal(0, delta);
    }
}
