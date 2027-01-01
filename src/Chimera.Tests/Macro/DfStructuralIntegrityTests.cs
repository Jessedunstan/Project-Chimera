using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfStructuralIntegrityTests
{
    [Fact]
    public void CalculateMaxUnsupportedSpan_CalculatesExpectedSpansAcrossMaterials()
    {
        // 1. Sandstone
        float sandstoneSpan = StonewrightIntegrityCheck.CalculateMaxUnsupportedSpan(MaterialId.RockSandstone);
        Assert.True(sandstoneSpan >= 4.0f && sandstoneSpan <= 10.0f, $"Sandstone span was {sandstoneSpan}");

        // 2. Granite (high bending fracture)
        float graniteSpan = StonewrightIntegrityCheck.CalculateMaxUnsupportedSpan(MaterialId.RockGranite);
        Assert.True(graniteSpan > sandstoneSpan, $"Granite ({graniteSpan}) should exceed Sandstone ({sandstoneSpan})");

        // 3. Adamantine (legendary strength)
        float adamantineSpan = StonewrightIntegrityCheck.CalculateMaxUnsupportedSpan(MaterialId.MetalAdamantine);
        Assert.True(adamantineSpan > 40.0f, $"Adamantine ({adamantineSpan}) should support massive spans");

        // 4. Soil (weak sediment)
        float soilSpan = StonewrightIntegrityCheck.CalculateMaxUnsupportedSpan(MaterialId.SoilLoam);
        Assert.True(soilSpan < 3.0f, $"Soil ({soilSpan}) should have minimal cantilever span");
    }

    [Fact]
    public void CheckStructuralIntegrity_GroundedBlock_ReturnsTrueWithZeroDistance()
    {
        var world = new VoxelWorld();

        // Floor at Y = 0 (bedrock level)
        world.SetVoxel(2, 0, 2, new Voxel(MaterialId.RockGranite));
        world.SetVoxel(2, 1, 2, new Voxel(MaterialId.RockSandstone));

        bool supported = StonewrightIntegrityCheck.CheckStructuralIntegrity(
            world, 2, 1, 2, out int distanceToPillar, out float maxAllowedSpan);

        Assert.True(supported);
        Assert.Equal(0, distanceToPillar);
        Assert.True(maxAllowedSpan > 0.0f);
    }

    [Fact]
    public void CheckStructuralIntegrity_ShortCantileverBeam_IsSupported()
    {
        var world = new VoxelWorld();

        // Pillar wall at X = 0 from bedrock (Y=0) up to Y=4
        for (int y = 0; y <= 4; y++)
        {
            world.SetVoxel(0, y, 0, new Voxel(MaterialId.RockGranite));
        }

        // Cantilever beam extending 2 blocks: X = 1 and X = 2 at Y = 4
        world.SetVoxel(1, 4, 0, new Voxel(MaterialId.RockSandstone));
        world.SetVoxel(2, 4, 0, new Voxel(MaterialId.RockSandstone));

        bool supported = StonewrightIntegrityCheck.CheckStructuralIntegrity(
            world, 2, 4, 0, out int distanceToPillar, out float maxAllowedSpan);

        Assert.True(supported);
        Assert.Equal(2, distanceToPillar);
        Assert.True(distanceToPillar <= maxAllowedSpan);
    }

    [Fact]
    public void CheckStructuralIntegrity_ExcessiveCantileverBeam_IsUnsupported()
    {
        var world = new VoxelWorld();

        // Pillar wall at X = 0 from Y=0 to Y=4
        for (int y = 0; y <= 4; y++)
        {
            world.SetVoxel(0, y, 0, new Voxel(MaterialId.RockGranite));
        }

        // Long beam extending 15 blocks out at Y = 4 (Sandstone max span is ~6.8m)
        for (int x = 1; x <= 15; x++)
        {
            world.SetVoxel(x, 4, 0, new Voxel(MaterialId.RockSandstone));
        }

        bool supported = StonewrightIntegrityCheck.CheckStructuralIntegrity(
            world, 15, 4, 0, out int distanceToPillar, out float maxAllowedSpan);

        // Distance 15 > maxSpan (~6.8) -> unsupported!
        Assert.False(supported);
        Assert.True(distanceToPillar > maxAllowedSpan);
    }

    [Fact]
    public void EnforceNoFloatingBlocks_FloatingBlockInMidAir_CollapsesToFloor()
    {
        var world = new VoxelWorld();

        // Solid floor at Y = 0
        world.SetVoxel(5, 0, 5, new Voxel(MaterialId.RockGranite));

        // Floating Sandstone block in mid-air at Y = 8 (air between Y=1 and Y=7)
        world.SetVoxel(5, 8, 5, new Voxel(MaterialId.RockSandstone));

        Span<DfCaveInEvent> events = stackalloc DfCaveInEvent[16];
        int count = StonewrightIntegrityCheck.ScanAndExecuteCaveIns(world, 5, 8, 5, events, scanRadius: 4, scanHeight: 10);

        Assert.True(count > 0, "Cave-in should be triggered for floating block");
        Assert.True(world.GetVoxel(5, 8, 5).IsAir, "Original floating block position should now be air");
        Assert.False(world.GetVoxel(5, 1, 5).IsAir, "Debris should land on floor above bedrock at Y=1");
        Assert.Equal(MaterialId.RockSandstone, world.GetVoxel(5, 1, 5).Material);

        var caveIn = events[0];
        Assert.True(caveIn.TriggeredCollapse);
        Assert.Equal(1, caveIn.ImpactY);
        Assert.Equal(7.0f, caveIn.FallDistanceMeters);
        Assert.True(caveIn.KineticEnergyJoules > 1000.0f);
    }

    [Fact]
    public void MinePillar_TriggersRoofCaveIn()
    {
        var world = new VoxelWorld();

        // Floor at Y = 0
        for (int x = -6; x <= 6; x++)
        {
            world.SetVoxel(x, 0, 0, new Voxel(MaterialId.RockGranite));
        }

        // Perimeter walls at X = -6 and X = 6 up to Y = 4
        for (int y = 0; y <= 4; y++)
        {
            world.SetVoxel(-6, y, 0, new Voxel(MaterialId.RockGranite));
            world.SetVoxel(6, y, 0, new Voxel(MaterialId.RockGranite));
        }

        // Center pillar at X = 0 from Y = 1 to Y = 3
        world.SetVoxel(0, 1, 0, new Voxel(MaterialId.RockGranite));
        world.SetVoxel(0, 2, 0, new Voxel(MaterialId.RockGranite));
        world.SetVoxel(0, 3, 0, new Voxel(MaterialId.RockGranite));

        // Ceiling at Y = 4 from X = -5 to X = 5 (span without pillar would be 6 blocks, right at edge of sandstone span)
        for (int x = -5; x <= 5; x++)
        {
            world.SetVoxel(x, 4, 0, new Voxel(MaterialId.SoilLoam)); // Soil has span < 3m, relies heavily on center pillar!
        }

        // Mine the center pillar block at (0, 2, 0)
        bool mined = world.MineVoxel(0, 2, 0, out var minedMat);
        Assert.True(mined);
        Assert.Equal(MaterialId.RockGranite, minedMat);

        Span<DfCaveInEvent> events = stackalloc DfCaveInEvent[32];
        int count = StonewrightIntegrityCheck.ScanAndExecuteCaveIns(world, 0, 2, 0, events, scanRadius: 6, scanHeight: 6);

        // Ceiling blocks that were dependent on the center pillar should collapse!
        Assert.True(count > 0, "Removing center pillar should trigger cave-in of unsupported soil roof");
        Assert.True(events[0].TriggeredCollapse);
    }

    [Fact]
    public void MultiBlockColumn_CollapsesAndStacksNeatly()
    {
        var world = new VoxelWorld();

        // Solid floor at Y = 0
        world.SetVoxel(3, 0, 3, new Voxel(MaterialId.RockGranite));

        // Floating column of 3 blocks at Y = 6, 7, 8
        world.SetVoxel(3, 6, 3, new Voxel(MaterialId.RockSandstone));
        world.SetVoxel(3, 7, 3, new Voxel(MaterialId.RockLimestone));
        world.SetVoxel(3, 8, 3, new Voxel(MaterialId.RockGranite));

        Span<DfCaveInEvent> events = stackalloc DfCaveInEvent[16];
        int count = StonewrightIntegrityCheck.ScanAndExecuteCaveIns(world, 3, 6, 3, events, scanRadius: 3, scanHeight: 8);

        Assert.Equal(3, count);

        // Verify airborne positions are cleared
        Assert.True(world.GetVoxel(3, 6, 3).IsAir);
        Assert.True(world.GetVoxel(3, 7, 3).IsAir);
        Assert.True(world.GetVoxel(3, 8, 3).IsAir);

        // Verify neat stacking at floor: Y=1, Y=2, Y=3
        Assert.Equal(MaterialId.RockSandstone, world.GetVoxel(3, 1, 3).Material);
        Assert.Equal(MaterialId.RockLimestone, world.GetVoxel(3, 2, 3).Material);
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(3, 3, 3).Material);
    }

    [Fact]
    public void ScanAndExecuteCaveIns_StableWorld_ProducesZeroEvents()
    {
        var world = new VoxelWorld();

        // Solid flat ground at Y = 0
        for (int x = -3; x <= 3; x++)
        {
            for (int z = -3; z <= 3; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));
            }
        }

        Span<DfCaveInEvent> events = stackalloc DfCaveInEvent[16];
        int count = StonewrightIntegrityCheck.ScanAndExecuteCaveIns(world, 0, 0, 0, events, scanRadius: 3, scanHeight: 4);

        Assert.Equal(0, count);
    }

    [Fact]
    public void SoilMaterials_HaveZeroCantileverSpan_AndCollapseAtDistOneIncludingBoxBorders()
    {
        MaterialId[] soils =
        {
            MaterialId.SoilLoam,
            MaterialId.SoilSand,
            MaterialId.SoilClay,
            MaterialId.SoilSilt,
            MaterialId.SoilPeat,
            MaterialId.SoilHumus,
            MaterialId.SoilWhiteSand
        };

        foreach (MaterialId soil in soils)
        {
            Assert.Equal(0.0f, StonewrightIntegrityCheck.CalculateMaxUnsupportedSpan(soil));
            var tensor = MaterialRegistry.GetProperties(soil).ToDfMaterialTensor();
            Assert.Equal(0.0f, StonewrightIntegrityCheck.CalculateMaxUnsupportedSpan(in tensor));
        }

        var world = new VoxelWorld();
        // Grounded granite pillar at X = 0 (Y = 0..4) and outside-border grounded pillar at X = 4 (Y = 0..4)
        for (int y = 0; y <= 4; y++)
        {
            world.SetVoxel(0, y, 0, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(4, y, 0, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        // Unsupported soil at dist=1 from pillar (1, 4, 0) AND at scan-box border (3, 4, 0) next to outside pillar (4, 4, 0)
        world.SetVoxel(1, 4, 0, Voxel.CreateSolid(MaterialId.SoilLoam));
        world.SetVoxel(3, 4, 0, Voxel.CreateSolid(MaterialId.SoilClay));
        // Floor at Y = 0
        for (int x = 0; x <= 4; x++)
        {
            world.SetVoxel(x, 0, 0, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        Span<DfCaveInEvent> events = stackalloc DfCaveInEvent[16];
        // Scan centered at X = 2 with radius = 1 covers X in [1..3], so X = 3 is on the scan-box border!
        int count = StonewrightIntegrityCheck.ScanAndExecuteCaveIns(world, 2, 2, 0, events, scanRadius: 1, scanHeight: 4);

        Assert.Equal(2, count);
        Assert.True(world.GetVoxel(1, 4, 0).IsAir);
        Assert.True(world.GetVoxel(3, 4, 0).IsAir);
        Assert.Equal(MaterialId.SoilLoam, world.GetVoxel(1, 1, 0).Material);
        Assert.Equal(MaterialId.SoilClay, world.GetVoxel(3, 1, 0).Material);
    }
}
