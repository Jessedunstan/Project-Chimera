using System;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// Unit tests for DwarvenForgeStation: verifying physical in-world coordinate anchors,
/// austenitic heating, hammer shaping, water quenching, grindstone honing, and 0-byte GC alloc.
/// </summary>
public sealed class DwarvenForgeStationTests
{
    [Fact]
    public void DwarvenForgeStation_CreateDefault_SetsCorrectVoxelAnchorsAndTemperatures()
    {
        var station = DwarvenForgeStation.CreateDefault(10, 20, 30);

        Assert.Equal(11, station.AnvilX);
        Assert.Equal(21, station.AnvilY);
        Assert.Equal(31, station.AnvilZ);

        Assert.Equal(13, station.HearthX);
        Assert.Equal(21, station.HearthY);
        Assert.Equal(33, station.HearthZ);

        Assert.Equal(13, station.TroughX);
        Assert.Equal(21, station.TroughY);
        Assert.Equal(32, station.TroughZ);

        Assert.Equal(13, station.GrindstoneX);
        Assert.Equal(21, station.GrindstoneY);
        Assert.Equal(31, station.GrindstoneZ);

        Assert.Equal(1420.0f, station.HearthTemperatureKelvin);
        Assert.Equal((byte)0, station.HasActiveWorkpiece);
    }

    [Fact]
    public void DwarvenForgeStation_TargetingHelpers_CorrectlyIdentifyWorkstations()
    {
        var station = DwarvenForgeStation.CreateDefault(0, 0, 0);

        Assert.True(station.IsTargetingAnvil(1, 1, 1));
        Assert.False(station.IsTargetingAnvil(3, 1, 3));

        Assert.True(station.IsTargetingHearth(3, 1, 3));
        Assert.False(station.IsTargetingHearth(1, 1, 1));

        Assert.True(station.IsTargetingTrough(3, 1, 2));
        Assert.False(station.IsTargetingTrough(3, 1, 3));

        Assert.True(station.IsTargetingGrindstone(3, 1, 1));
        Assert.False(station.IsTargetingGrindstone(3, 1, 2));
    }

    [Fact]
    public void DwarvenForgeStation_FullLifecycle_IngotToQuenchedSharpenedPickaxe()
    {
        var station = DwarvenForgeStation.CreateDefault(10, 20, 30);
        var hammer = StrikerGeometry.CreateWarhammer();

        // 1. Place raw steel ingot
        Assert.True(station.TryPlaceIngot(MaterialId.MetalSteel, massKg: 3.5f, initialTempK: 293.15f));
        Assert.Equal((byte)1, station.HasActiveWorkpiece);
        Assert.Equal(WorkpieceShape.RawIngot, station.ActiveWorkpiece.Shape);

        // 2. Cannot strike cold ingot into shape
        bool struckCold = station.StrikeWorkpiece(in hammer, WorkpieceShape.PickaxeHeadBlank, out bool shapedCold);
        Assert.False(struckCold, "Cold metal must resist plastic deformation");
        Assert.False(shapedCold);

        // 3. Heat workpiece in forge hearth (step thermal heating until austenitic malleability > 1150K)
        for (int i = 0; i < 12; i++)
        {
            station.HeatWorkpiece(dt: 1.0f);
        }
        Assert.True(station.ActiveWorkpiece.IsMalleable, $"Workpiece at {station.ActiveWorkpiece.TemperatureKelvin}K should be malleable");

        // 4. Strike with hammer repeatedly to shape
        int strikes = 0;
        bool shaped = false;
        while (!shaped && strikes < 15)
        {
            station.StrikeWorkpiece(in hammer, WorkpieceShape.PickaxeHeadBlank, out shaped);
            strikes++;
        }
        Assert.True(shaped, "Workpiece must shape into PickaxeHeadBlank under hammer strikes");
        Assert.Equal(WorkpieceShape.PickaxeHeadBlank, station.ActiveWorkpiece.Shape);

        // 5. Quench in water trough
        float steamVaporized = station.QuenchWorkpiece();
        Assert.True(steamVaporized > 0.05f, $"Quenching hot metal should vaporize steam, got {steamVaporized}kg");
        Assert.Equal((byte)1, station.ActiveWorkpiece.IsQuenched);
        Assert.True(station.ActiveWorkpiece.HardnessRockwellC >= 60.0f, "Quenched steel must reach >= 60 HRC");

        // 6. Hone on grindstone
        bool finished = false;
        for (int i = 0; i < 10; i++)
        {
            station.HoneWorkpiece(dt: 1.0f, out finished);
            if (finished) break;
        }
        Assert.True(finished, "Honing on grindstone must finish tool edge");
        Assert.Equal((byte)1, station.ActiveWorkpiece.IsSharpened);
        Assert.Equal(WorkpieceShape.FinishedDwarvenPickaxe, station.ActiveWorkpiece.Shape);

        // 7. Retrieve finished pickaxe
        Assert.True(station.TryTakeWorkpiece(out var finishedWorkpiece));
        Assert.Equal((byte)0, station.HasActiveWorkpiece);
        Assert.Equal(WorkpieceShape.FinishedDwarvenPickaxe, finishedWorkpiece.Shape);
    }

    [Fact]
    public void DwarvenForgeStation_SteadyStateSimulation_AllocatesZeroBytes()
    {
        var station = DwarvenForgeStation.CreateDefault(0, 0, 0);
        station.TryPlaceIngot(MaterialId.MetalSteel, 3.2f, 1300.0f);
        var hammer = StrikerGeometry.CreateWarhammer();

        // Warm up JIT
        for (int i = 0; i < 20; i++)
        {
            station.StepSimulation(1.0f / 60.0f);
            station.HeatWorkpiece(1.0f / 60.0f);
            station.StrikeWorkpiece(in hammer, WorkpieceShape.PickaxeHeadBlank, out _);
            station.HoneWorkpiece(1.0f / 60.0f, out _);
        }

        // Measure steady-state allocation across 1,000 discrete micro-ticks
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            station.StepSimulation(1.0f / 60.0f);
            station.HeatWorkpiece(1.0f / 60.0f);
            station.StrikeWorkpiece(in hammer, WorkpieceShape.PickaxeHeadBlank, out _);
            station.HoneWorkpiece(1.0f / 60.0f, out _);
        }

        long bytesAllocated = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        Assert.Equal(0L, bytesAllocated);
    }
}
