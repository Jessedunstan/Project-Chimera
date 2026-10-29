using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

public class VoxelCustomDataTests
{
    [Fact]
    public void VoxelCustomData_DoD_MemoryLayout_GuaranteesStrictSizes()
    {
        // Zero-allocation DoD requirement: 1 byte for VoxelCustomData, 8 bytes for Voxel
        Assert.Equal(1, Unsafe.SizeOf<VoxelCustomData>());
        Assert.Equal(8, Unsafe.SizeOf<Voxel>());
    }

    [Fact]
    public void VoxelCustomData_BitPacking_MaintainsExactStrainAndSiltIndependence()
    {
        // Exhaustive test across all 64 strain values (0..63) and all 4 mud silt depth levels (0..3)
        for (byte silt = 0; silt <= 3; silt++)
        {
            for (byte strain = 0; strain <= 63; strain++)
            {
                var customData = new VoxelCustomData(strain, (MudSiltDepth)silt);

                Assert.Equal(strain, customData.StrainQuantum);
                Assert.Equal((MudSiltDepth)silt, customData.MudSilt);
                Assert.Equal(silt, customData.MudSiltLevel);

                // Expected raw byte layout: (silt << 6) | strain
                byte expectedRaw = (byte)((silt << 6) | strain);
                Assert.Equal(expectedRaw, customData.RawValue);
                Assert.Equal(expectedRaw, (byte)customData);

                // Test mutating strain preserves mud silt
                byte newStrain = (byte)((strain + 17) % 64);
                var mutatedStrain = customData.WithStrainQuantum(newStrain);
                Assert.Equal(newStrain, mutatedStrain.StrainQuantum);
                Assert.Equal(silt, mutatedStrain.MudSiltLevel);
                Assert.Equal((MudSiltDepth)silt, mutatedStrain.MudSilt);

                // Test mutating silt preserves strain
                byte newSilt = (byte)((silt + 1) % 4);
                var mutatedSilt = customData.WithMudSiltLevel(newSilt);
                Assert.Equal(strain, mutatedSilt.StrainQuantum);
                Assert.Equal(newSilt, mutatedSilt.MudSiltLevel);
                Assert.Equal((MudSiltDepth)newSilt, mutatedSilt.MudSilt);
            }
        }
    }

    [Fact]
    public void Voxel_WithHelpers_PreserveVoxelPropertiesAndBitfields()
    {
        var voxel = Voxel.CreateSolid(MaterialId.RockGranite, 350, 10);
        Assert.Equal(MaterialId.RockGranite, voxel.Material);
        Assert.Equal(350, voxel.TemperatureK);
        Assert.Equal(10, voxel.Bioluminescence);
        Assert.Equal(0, voxel.CustomData.StrainQuantum);
        Assert.Equal(MudSiltDepth.CleanBedrock, voxel.CustomData.MudSilt);

        // Apply mud silt level 2 (MoistSilt)
        var siltVoxel = voxel.WithMudSilt(MudSiltDepth.MoistSilt);
        Assert.Equal(MudSiltDepth.MoistSilt, siltVoxel.CustomData.MudSilt);
        Assert.Equal(2, siltVoxel.CustomData.MudSiltLevel);
        Assert.Equal(0, siltVoxel.CustomData.StrainQuantum);

        // Apply strain quantum 42
        var strainedVoxel = siltVoxel.WithStrainQuantum(42);
        Assert.Equal(42, strainedVoxel.CustomData.StrainQuantum);
        Assert.Equal(MudSiltDepth.MoistSilt, strainedVoxel.CustomData.MudSilt);
        Assert.Equal(2, strainedVoxel.CustomData.MudSiltLevel);

        // Normalized strain check: 42 / 63 = 0.666667
        Assert.InRange(strainedVoxel.CustomData.StrainNormalized, 0.66f, 0.67f);
    }

    [Fact]
    public void VoxelWorld_SubFractureStrike_PreservesPreExistingMudSilt()
    {
        var world = new VoxelWorld();
        const int wx = 12, wy = 4, wz = 8;

        // 1. Place a solid clay voxel with pre-existing MudSiltDepth.MoistSilt (Level 2)
        world.PlaceVoxel(wx, wy, wz, MaterialId.SoilClay);
        world.SetVoxelMudSilt(wx, wy, wz, MudSiltDepth.MoistSilt);

        var preStrikeVoxel = world.GetVoxel(wx, wy, wz);
        Assert.Equal(MudSiltDepth.MoistSilt, preStrikeVoxel.CustomData.MudSilt);
        Assert.Equal(2, preStrikeVoxel.CustomData.MudSiltLevel);
        Assert.Equal(0, preStrikeVoxel.CustomData.StrainQuantum);

        // 2. Strike the voxel in the sub-fracture plastic deformation regime
        var subFractureTool = new StrikerGeometry(
            massKg: 0.40f,
            velocityMs: 1.6f,
            contactAreaMm2: 100.0f,
            sharpnessRatio: 0.01f,
            strikerMaterial: MaterialId.MetalIron
        );

        bool mined = world.MineVoxelWithStriker(wx, wy, wz, in subFractureTool, out _, out var outcome);
        Assert.False(mined);
        Assert.Equal(DfStrikeResultType.PlasticDeformation, outcome.StrikeType);
        Assert.True(outcome.ResidualStrain6Bit > 0);

        // 3. Verify: Strain accumulated in bits 0..5, while Mud Silt in bits 6..7 is completely preserved!
        var postStrikeVoxel = world.GetVoxel(wx, wy, wz);
        Assert.Equal(outcome.ResidualStrain6Bit, postStrikeVoxel.CustomData.StrainQuantum);
        Assert.Equal(MudSiltDepth.MoistSilt, postStrikeVoxel.CustomData.MudSilt);
        Assert.Equal(2, postStrikeVoxel.CustomData.MudSiltLevel);
    }

    [Fact]
    public void DfSubterraneanHydrology_SynchronizeMudSilt_PreservesPreExistingPlasticStrain()
    {
        var world = new VoxelWorld();
        var hydro = new DfSubterraneanHydrologyEngine(5, 5, 5);

        // Floor voxel at (2, 1, 2)
        const int wx = 2, wy = 1, wz = 2;
        world.PlaceVoxel(wx, wy, wz, MaterialId.RockGranite);

        // Pre-crack the rock: Set prior strain to 45 (out of 63)
        world.SetVoxelStrainQuantum(wx, wy, wz, 45);
        var initialVoxel = world.GetVoxel(wx, wy, wz);
        Assert.Equal(45, initialVoxel.CustomData.StrainQuantum);
        Assert.Equal(MudSiltDepth.CleanBedrock, initialVoxel.CustomData.MudSilt);

        // Set up hydrology: solid floor at y=1, water at y=2 that drains, leaving dampness/mud
        hydro.SetSolid(2, 1, 2, true);
        hydro.AddWater(2, 2, 2, 3);

        // Run step to let water simulate
        hydro.Step(1);

        // Drain the water at (2, 2, 2) to trigger mud silt deposition on the floor
        ref var cellAbove = ref hydro.GetCell(2, 2, 2);
        cellAbove.WaterDepth = 0;
        cellAbove.IsDamp = true;

        hydro.Step(2);
        Assert.True(cellAbove.MudSiltLevel > 0, "Drained water above solid floor must deposit mud silt");

        // Synchronize mud silt to VoxelWorld
        int synced = hydro.SynchronizeMudSiltToVoxelWorld(world);
        Assert.True(synced > 0);

        // Verify the floor voxel: Mud silt is updated, but pre-existing micro-fissure strain remains strictly 45!
        var syncedVoxel = world.GetVoxel(wx, wy, wz);
        Assert.Equal(cellAbove.MudSiltLevel, syncedVoxel.CustomData.MudSiltLevel);
        Assert.Equal(45, syncedVoxel.CustomData.StrainQuantum);
    }
}
