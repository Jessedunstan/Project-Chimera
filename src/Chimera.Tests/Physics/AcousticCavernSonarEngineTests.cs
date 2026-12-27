using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class AcousticCavernSonarEngineTests
{
    private static void FillBox(VoxelWorld world, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, Voxel voxel)
    {
        for (int y = minY; y <= maxY; y++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    world.SetVoxel(x, y, z, voxel);
                }
            }
        }
    }

    [Fact]
    public void AirborneCavernSweep_ComputesTimeOfFlightCavernVolumeAndOreCrystalAnomalies()
    {
        var world = new VoxelWorld();
        var fog = new SubterraneanFogOfWarEngine(world, maxRayRadius: 12);
        var engine = new AcousticCavernSonarEngine();

        // Carve an enclosed subterranean cavern [10..30, 50..62, 10..30] inside solid basalt
        FillBox(world, 6, 46, 6, 34, 66, 34, Voxel.CreateSolid(MaterialId.RockBasalt, 290));
        FillBox(world, 11, 51, 11, 29, 61, 29, Voxel.Air);

        // Embed an iron-ore vein, crystal cluster, and subterranean water pocket on cavern walls
        FillBox(world, 10, 54, 18, 10, 58, 22, Voxel.CreateSolid(MaterialId.OreHematite, 290));
        FillBox(world, 29, 54, 18, 29, 58, 22, Voxel.CreateSolid(MaterialId.GemCrystal, 290));
        FillBox(world, 18, 54, 29, 22, 58, 29, Voxel.CreateFluid(MaterialId.LiquidWater, 290, 255));

        Vector3 center = new(20.5f, 56.5f, 20.5f);
        uint id = engine.RegisterNode(center, pingFrequencyHz: 18000.0f, maxRangeMeters: 40.0f, autoPingEnabled: false);
        Assert.NotEqual(0u, id);

        // Input guards
        Assert.False(engine.PingNode(0u, 25.0f));
        Assert.False(engine.PingNode(id, 0.0f));
        Assert.False(engine.PingNode(id, float.NaN));
        Assert.False(engine.SetPingFrequency(id, float.NaN));
        Assert.False(engine.SetMaxRange(id, float.PositiveInfinity));
        Assert.False(engine.SetAimDirection(id, Vector3.Zero));

        Assert.True(engine.PingNode(id, 30.0f));
        AcousticSonarSnapshotFrame frame = engine.Step(1UL, world, fog);

        Assert.Equal(1, frame.ActiveNodeCount);
        Assert.Equal(1UL, frame.TotalPingsEmitted);
        Assert.True(engine.TryGetNode(id, out AcousticSonarNode node));

        // All 26 rays hit the enclosed cavern walls
        Assert.Equal(AcousticCavernSonarEngine.RaysPerPing, node.LastRayHitCount);
        Assert.True(node.NearestWallDistanceM >= 4.0f && node.NearestWallDistanceM <= 7.0f,
            $"Expected nearest cavern wall ~5.5 m away, got {node.NearestWallDistanceM:F2} m.");
        Assert.True(node.MeanEchoTimeOfFlightMs > 20.0f && node.MeanEchoTimeOfFlightMs < 150.0f,
            $"Expected airborne echo ToF in [20..150] ms, got {node.MeanEchoTimeOfFlightMs:F2} ms.");
        Assert.True(node.EstimatedCavernVolumeM3 > 500.0f,
            $"Expected enclosed cavern volume > 500 m^3, got {node.EstimatedCavernVolumeM3:F1} m^3.");
        Assert.True(node.OreHitCount >= 1 && node.OreAnomalyScore01 > 0.0f,
            $"Expected ore vein echo anomaly, got hits={node.OreHitCount}, score={node.OreAnomalyScore01:F3}.");
        Assert.True(node.CrystalHitCount >= 1 && node.CrystalAnomalyScore01 > 0.0f,
            $"Expected crystal echo anomaly, got hits={node.CrystalHitCount}, score={node.CrystalAnomalyScore01:F3}.");
        Assert.True(node.FluidHitCount >= 1 && node.FluidPocketScore01 > 0.0f,
            $"Expected fluid pocket echo anomaly, got hits={node.FluidHitCount}, score={node.FluidPocketScore01:F3}.");
        Assert.True(frame.FogCellsRevealed > 0, "Expected sonar echoes to reveal undiscovered voxels in FogOfWar.");
    }

    [Fact]
    public void MaterialAcousticReflection_DistinguishesCrystalOreRockFluidAndSoil()
    {
        float airZ = AcousticCavernSonarEngine.AirImpedanceRayl;
        float rockZ = AcousticCavernSonarEngine.BaselineRockImpedanceRayl;

        AcousticCavernSonarEngine.ComputeMaterialAcousticReflection(
            MaterialId.GemCrystal, isFluidVoxel: false, airZ, out float zCrystal, out float reflCrystal, out AcousticEchoCategory catCrystal);
        AcousticCavernSonarEngine.ComputeMaterialAcousticReflection(
            MaterialId.OreHematite, isFluidVoxel: false, airZ, out float zOre, out float reflOre, out AcousticEchoCategory catOre);
        AcousticCavernSonarEngine.ComputeMaterialAcousticReflection(
            MaterialId.SoilLoam, isFluidVoxel: false, airZ, out float zSoil, out float reflSoil, out AcousticEchoCategory catSoil);
        AcousticCavernSonarEngine.ComputeMaterialAcousticReflection(
            MaterialId.LiquidWater, isFluidVoxel: true, rockZ, out float zWater, out float reflWater, out AcousticEchoCategory catWater);
        AcousticCavernSonarEngine.ComputeMaterialAcousticReflection(
            MaterialId.None, isFluidVoxel: false, rockZ, out float zVoid, out float reflVoid, out AcousticEchoCategory catVoid);

        Assert.Equal(AcousticEchoCategory.CrystalStrata, catCrystal);
        Assert.Equal(AcousticEchoCategory.OreVein, catOre);
        Assert.Equal(AcousticEchoCategory.SoilOrOrganic, catSoil);
        Assert.Equal(AcousticEchoCategory.FluidPocket, catWater);
        Assert.Equal(AcousticEchoCategory.VoidCavity, catVoid);

        Assert.True(zCrystal > zSoil);
        Assert.True(zOre > zSoil);
        Assert.True(reflCrystal > reflSoil);
        Assert.True(reflWater > 0.5f && zWater > 1.0e6f);
        Assert.True(reflVoid > 0.90f && zVoid < 1000.0f);
    }

    [Fact]
    public void RockbornePWaveTransducer_DetectsHiddenVoidPocketAndOreVeinThroughSolidGranite()
    {
        var world = new VoxelWorld();
        var engine = new AcousticCavernSonarEngine();

        // Solid granite block [0..36, 40..64, 0..36]
        FillBox(world, 0, 40, 0, 36, 64, 36, Voxel.CreateSolid(MaterialId.RockGranite, 290));

        // Hidden sealed air pocket along +X and hidden gold/hematite ore pod along -Z
        FillBox(world, 24, 50, 16, 28, 54, 20, Voxel.Air);
        FillBox(world, 16, 50, 8, 20, 54, 12, Voxel.CreateSolid(MaterialId.OreNativeGold, 290));

        Vector3 embeddedSensor = new(18.5f, 52.5f, 18.5f);
        uint id = engine.RegisterNode(embeddedSensor, pingFrequencyHz: 12000.0f, maxRangeMeters: 24.0f, autoPingEnabled: false);
        Assert.True(engine.PingNode(id, 40.0f));

        engine.Step(1UL, world);
        Assert.True(engine.TryGetNode(id, out AcousticSonarNode node));

        Assert.True(node.VoidRayCount >= 1, $"Expected rockborne P-wave to detect hidden void pocket, got VoidRayCount={node.VoidRayCount}.");
        Assert.True(node.OreHitCount >= 1, $"Expected rockborne P-wave to detect hidden ore pod, got OreHitCount={node.OreHitCount}.");
        Assert.True(node.MeanEchoTimeOfFlightMs > 0.5f && node.MeanEchoTimeOfFlightMs < 20.0f,
            $"Expected fast rockborne P-wave ToF, got {node.MeanEchoTimeOfFlightMs:F2} ms.");
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldFogOfWarAndSnapshotReadback_ZeroHeapAllocationAndZeroNaNs()
    {
        var world = new VoxelWorld();
        var fog = new SubterraneanFogOfWarEngine(world, maxRayRadius: 12);
        var engine = new AcousticCavernSonarEngine();

        FillBox(world, 8, 48, 8, 28, 60, 28, Voxel.CreateSolid(MaterialId.RockGranite, 290));
        FillBox(world, 12, 51, 12, 24, 57, 24, Voxel.Air);
        FillBox(world, 11, 53, 16, 11, 55, 20, Voxel.CreateSolid(MaterialId.OreMagnetite, 290));
        FillBox(world, 25, 53, 16, 25, 55, 20, Voxel.CreateSolid(MaterialId.GemAmethyst, 290));

        uint id = engine.RegisterNode(new Vector3(18.5f, 54.5f, 18.5f), 18000.0f, 36.0f, autoPingEnabled: true);
        Span<AcousticSonarNode> nodeCopy = stackalloc AcousticSonarNode[AcousticCavernSonarEngine.MaxSonarNodes];
        Span<AcousticSonarEchoPoint> echoCopy = stackalloc AcousticSonarEchoPoint[AcousticCavernSonarEngine.MaxEchoRingCapacity];

        // Warm-up through initial auto-ping + FogOfWar chunk mask allocation
        for (ulong t = 1; t <= 120; t++)
        {
            _ = engine.Step(t, world, fog);
            _ = engine.TryGetNode(id, out _);
            _ = engine.SnapshotBuffer.Current;
            _ = engine.CopyNodesTo(nodeCopy);
            _ = engine.CopyEchoPointsTo(echoCopy);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121; t <= 1120; t++)
        {
            if ((t % 180UL) == 0UL)
            {
                engine.PingNode(id, 35.0f);
            }

            AcousticSonarSnapshotFrame snap = engine.Step(t, world, fog);
            AcousticSonarSnapshotBuffer buf = engine.SnapshotBuffer.Current;
            Assert.True(buf.Initialized);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(buf.Summary.MicroTickIndex == t);
            Assert.True(buf.NodeCount == 1);
            Assert.True(buf.EchoCount > 0);

            Assert.True(float.IsFinite(snap.EstimatedMappedVoidM3));
            Assert.True(float.IsFinite(snap.MeanEchoTimeOfFlightMs));
            Assert.True(float.IsFinite(snap.MeanImpedanceMRayl));
            Assert.True(float.IsFinite(snap.PeakOreAnomalyScore01));
            Assert.True(float.IsFinite(snap.NearestObstacleDistanceM));

            int copiedNodes = engine.CopyNodesTo(nodeCopy);
            int copiedEchoes = engine.CopyEchoPointsTo(echoCopy);
            Assert.True(copiedNodes == 1);
            Assert.True(copiedEchoes > 0);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
