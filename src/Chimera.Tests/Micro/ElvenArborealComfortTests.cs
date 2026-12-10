using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structures;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Races;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class ElvenArborealComfortTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;
    private const int OriginX = 40;
    private const int SurfaceY = 64;
    private const int OriginZ = 40;
    private const int TreeHeight = 80;

    // An elf in the hollow trunk beside the vine, 20 voxels above the ground.
    private const int ShaftX = OriginX + 1;
    private const int ShaftY = SurfaceY + 20;
    private const int ShaftZ = OriginZ;

    private static ElvenPhenotype DefaultElf(Action<ContinuousParameterBank>? configure = null)
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.ElvenTraitVariation, 0.0f);
        configure?.Invoke(bank);
        return ElvenPhenotype.FromParameterBank(bank, TestSeed);
    }

    private static VoxelWorld BuildRedwood()
    {
        var world = new VoxelWorld();
        ProceduralStructurePlacer.GenerateGiantRedwoodTree(world, OriginX, SurfaceY, OriginZ, TreeHeight);
        return world;
    }

    /// <summary>The same trunk shape, but every voxel is granite: a stone chimney.</summary>
    private static VoxelWorld BuildStoneCopy(VoxelWorld redwood)
    {
        var stone = new VoxelWorld();
        for (int y = SurfaceY - 8; y <= SurfaceY + TreeHeight + 8; y++)
        {
            for (int dz = -14; dz <= 14; dz++)
            {
                for (int dx = -14; dx <= 14; dx++)
                {
                    if (redwood.GetVoxel(OriginX + dx, y, OriginZ + dz).IsSolid)
                    {
                        stone.SetVoxel(OriginX + dx, y, OriginZ + dz, Voxel.CreateSolid(MaterialId.RockGranite));
                    }
                }
            }
        }
        return stone;
    }

    private static SpatialComfortProfile RunStockPsychology(VoxelWorld world, int ticks)
    {
        SpatialComfortProfile profile = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Elf);
        for (int tick = 0; tick < ticks; tick++)
        {
            EnclosureVoxelScan scan = SpatialEnclosureCalculator.ScanEnclosure(world, ShaftX, ShaftY, ShaftZ);
            SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref profile);
        }
        return profile;
    }

    [Fact]
    public void ElfInsideLivingTrunk_IsAtHome_WhereStockPsychologyCallsItConfinement()
    {
        VoxelWorld world = BuildRedwood();
        Assert.True(world.GetVoxel(ShaftX, ShaftY, ShaftZ).IsAir, "The test position must be the hollow beside the vine.");
        Assert.Equal(MaterialId.FloraVine, world.GetVoxel(OriginX, ShaftY, OriginZ).Material);

        // Stock rule: an elf in the narrow hollow under a wooden sky is confined and unhappy.
        SpatialComfortProfile stock = RunStockPsychology(world, ticks: 2000);
        Assert.NotEqual(SpatialPsychologyState.Content, stock.State);
        Assert.True(stock.ContinuousMoodOffset < 0.0f);
        Assert.True(stock.PoissonBreakHazardRate > 0.0f);
        Assert.True(stock.IsConfined || stock.IsDeprivedOfSky);

        // Arboreal rule: the solid matter around the elf is alive, so the elf is at home.
        ElvenPhenotype elf = DefaultElf();
        ElvenArborealComfortReading reading = ElvenArborealComfort.Evaluate(world, new Vector3(ShaftX + 0.5f, ShaftY, ShaftZ + 0.5f), in elf);
        Assert.True(reading.IsAtHome);
        Assert.Equal(1.0f, reading.LivingEnclosure01);
        Assert.False(reading.HasDeadRoof);
        Assert.True(reading.Comfort01 > 0.75f, $"Comfort inside the trunk was {reading.Comfort01}.");

        Assert.True(ElvenArborealComfort.ApplyToProfile(in reading, ref stock));
        Assert.Equal(SpatialPsychologyState.Content, stock.State);
        Assert.False(stock.IsConfined);
        Assert.False(stock.IsDeprivedOfSky);
        Assert.Equal(0L, stock.UndergroundTicks);
        Assert.Equal(0.0f, stock.PoissonBreakHazardRate);
        Assert.Equal(0.0f, stock.AcuteClaustrophobiaSeverity);
        Assert.True(stock.ContinuousMoodOffset > 0.0f);
    }

    [Fact]
    public void ElfInsideStoneChimneyOfTheSameShape_IsNotAtHome_AndStockRulesStay()
    {
        VoxelWorld stone = BuildStoneCopy(BuildRedwood());
        SpatialComfortProfile stock = RunStockPsychology(stone, ticks: 2000);
        SpatialComfortProfile untouched = stock;

        ElvenPhenotype elf = DefaultElf();
        ElvenArborealComfortReading reading = ElvenArborealComfort.Evaluate(stone, new Vector3(ShaftX + 0.5f, ShaftY, ShaftZ + 0.5f), in elf);

        Assert.False(reading.IsAtHome);
        Assert.Equal(0.0f, reading.LivingEnclosure01);
        Assert.Equal(0.0f, reading.Comfort01);
        Assert.False(ElvenArborealComfort.ApplyToProfile(in reading, ref stock));
        Assert.Equal(untouched.State, stock.State);
        Assert.Equal(untouched.ContinuousMoodOffset, stock.ContinuousMoodOffset);
        Assert.Equal(untouched.PoissonBreakHazardRate, stock.PoissonBreakHazardRate);
    }

    [Fact]
    public void Comfort_RespondsToLivingCanopy_AndToSkyAccessThroughTheSkyNeedSlider()
    {
        VoxelWorld world = BuildRedwood();
        var inTrunk = new Vector3(ShaftX + 0.5f, ShaftY, ShaftZ + 0.5f);

        // Open ground far from any tree: full sky, no living matter.
        var openGround = new VoxelWorld();
        for (int dz = -8; dz <= 8; dz++)
        {
            for (int dx = -8; dx <= 8; dx++)
            {
                openGround.SetVoxel(dx, 9, dz, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        var onGround = new Vector3(0.5f, 10.0f, 0.5f);

        ElvenPhenotype canopyLover = DefaultElf(b => { b.SetSliderValue(SliderId.ElvenCanopyAffinity, 1.0f); b.SetSliderValue(SliderId.ElvenSkyNeed, 0.1f); });
        ElvenPhenotype skyLover = DefaultElf(b => { b.SetSliderValue(SliderId.ElvenCanopyAffinity, 0.1f); b.SetSliderValue(SliderId.ElvenSkyNeed, 1.0f); });

        ElvenArborealComfortReading open = ElvenArborealComfort.Evaluate(openGround, onGround, in skyLover);
        Assert.Equal(1.0f, open.SkyAccess01);
        Assert.Equal(0.0f, open.LivingEnclosure01);
        Assert.False(open.IsAtHome);

        // The sky lover is happier in the open than in the trunk. The canopy lover is the reverse.
        float skyLoverOpen = open.Comfort01;
        float skyLoverTrunk = ElvenArborealComfort.Evaluate(world, inTrunk, in skyLover).Comfort01;
        float canopyLoverOpen = ElvenArborealComfort.Evaluate(openGround, onGround, in canopyLover).Comfort01;
        float canopyLoverTrunk = ElvenArborealComfort.Evaluate(world, inTrunk, in canopyLover).Comfort01;
        Assert.True(skyLoverOpen > skyLoverTrunk, $"sky lover: open {skyLoverOpen}, trunk {skyLoverTrunk}");
        Assert.True(canopyLoverTrunk > canopyLoverOpen, $"canopy lover: trunk {canopyLoverTrunk}, open {canopyLoverOpen}");

        // Under the leaves of a canopy tier the light is dappled: sky access lies between 0 and 1.
        int tierY = SurfaceY + (int)(TreeHeight * 0.5f);
        var underLeaves = new Vector3(OriginX + 6 + 0.5f, tierY - 5, OriginZ + 2 + 0.5f);
        ElvenPhenotype elf = DefaultElf();
        ElvenArborealComfortReading dappled = ElvenArborealComfort.Evaluate(world, underLeaves, in elf);
        Assert.True(dappled.CanopyDensity01 > 0.0f);
        Assert.InRange(dappled.SkyAccess01, 0.05f, 0.95f);
        Assert.True(dappled.IsAtHome);

        // Strip the leaves near the elf: the canopy density falls, and the comfort of a canopy lover falls with it.
        float before = ElvenArborealComfort.Evaluate(world, underLeaves, in canopyLover).Comfort01;
        for (int y = tierY - 8; y <= tierY + 8; y++)
        {
            for (int dz = -4; dz <= 14; dz++)
            {
                for (int dx = -4; dx <= 14; dx++)
                {
                    Voxel v = world.GetVoxel(OriginX + dx, y, OriginZ + dz);
                    if (v.Material == MaterialId.FloraLeaves || v.Material == MaterialId.WoodRedwood)
                    {
                        world.SetVoxel(OriginX + dx, y, OriginZ + dz, Voxel.Air);
                    }
                }
            }
        }
        ElvenArborealComfortReading stripped = ElvenArborealComfort.Evaluate(world, underLeaves, in canopyLover);
        Assert.Equal(0.0f, stripped.CanopyDensity01);
        Assert.True(stripped.Comfort01 < before, $"before {before}, stripped {stripped.Comfort01}");
    }

    [Fact]
    public void Evaluate_ZeroSteadyStateAllocation_AndReadingIsBlittable()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElvenArborealComfortReading>());

        VoxelWorld world = BuildRedwood();
        ElvenPhenotype elf = DefaultElf();
        var position = new Vector3(ShaftX + 0.5f, ShaftY, ShaftZ + 0.5f);
        SpatialComfortProfile profile = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Elf);
        float sink = 0.0f;
        for (int i = 0; i < 50; i++)
        {
            ElvenArborealComfortReading warm = ElvenArborealComfort.Evaluate(world, position, in elf);
            ElvenArborealComfort.ApplyToProfile(in warm, ref profile);
            sink += warm.Comfort01;
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            ElvenArborealComfortReading reading = ElvenArborealComfort.Evaluate(world, position + new Vector3(0, i % 5, 0), in elf);
            ElvenArborealComfort.ApplyToProfile(in reading, ref profile);
            sink += reading.Comfort01;
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(sink > 0.0f);
        Assert.Equal(0L, after - before);
    }
}
