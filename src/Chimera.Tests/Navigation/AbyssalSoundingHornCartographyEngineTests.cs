using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Navigation;

public sealed class AbyssalSoundingHornCartographyEngineTests
{
    private static VoxelWorld CreateSubmergedGraniteSeafloorWorld(
        int seaLevelY = 56,
        int seafloorY = 40,
        int horizontalRadius = 24)
    {
        var world = new VoxelWorld();
        Voxel granite = Voxel.CreateSolid(MaterialId.RockGranite);
        Voxel water = Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7);

        for (int x = -horizontalRadius; x <= horizontalRadius; x++)
        {
            for (int z = -horizontalRadius; z <= horizontalRadius; z++)
            {
                world.SetVoxel(x, seafloorY, z, granite);
                for (int y = seafloorY + 1; y <= seaLevelY; y++)
                {
                    world.SetVoxel(x, y, z, water);
                }
            }
        }

        return world;
    }

    [Fact]
    public void EmitSonarPing_SubmergedGraniteSeafloor_DetectsEchoesHydrostaticSpeedAndBathymetryGrid()
    {
        const int seaLevelY = 56;
        const int seafloorY = 40;
        VoxelWorld ocean = CreateSubmergedGraniteSeafloorWorld(seaLevelY: seaLevelY, seafloorY: seafloorY, horizontalRadius: 24);

        var engine = new AbyssalSoundingHornCartographyEngine(seaLevelY: seaLevelY);
        var emitterPos = new Vector3(0.5f, 50.5f, 0.5f);
        var forwardDir = new Vector3(0.0f, 0.0f, -1.0f);
        engine.Reset(emitterPos, seaLevelY: seaLevelY);

        engine.EmitSonarPing(emitterPos, forwardDir, microTickIndex: 1UL, oceanVolume: ocean);

        AbyssalSoundingHornSnapshotFrame shallowFrame = engine.LatestFrame;
        Assert.Equal((byte)1, shallowFrame.IsEmitterSubmerged);
        Assert.True(shallowFrame.ActiveEchoCount > 0, "Expected sonar echoes from submerged granite seafloor");
        Assert.True(shallowFrame.SubmergedRayCount > 0, "Expected submerged acoustic rays");
        Assert.Equal(MaterialId.RockGranite, shallowFrame.NearestMaterialId);
        Assert.True(shallowFrame.ValidBathymetryCellCount > 0, "Expected 32x32 bathymetric grid cells to populate");

        Span<SoundingHornPingEcho> echoes = new SoundingHornPingEcho[engine.EchoCapacity];
        int echoCount = engine.CopyEchoesTo(echoes);
        Assert.True(echoCount > 0);

        bool sawGraniteEcho = false;
        for (int i = 0; i < echoCount; i++)
        {
            ref readonly SoundingHornPingEcho echo = ref echoes[i];
            Assert.Equal((byte)1, echo.Valid);
            Assert.Equal((byte)1, echo.IsSubmergedContact);
            Assert.Equal(MaterialId.RockGranite, echo.HitMaterialId);
            Assert.True(echo.RangeMeters > 0.0f && float.IsFinite(echo.RangeMeters));
            Assert.True(echo.SoundSpeedMps > 1400.0f && float.IsFinite(echo.SoundSpeedMps));
            Assert.True(echo.AcousticReflectivity01 > 0.0f);
            sawGraniteEcho = true;
        }
        Assert.True(sawGraniteEcho);

        // Verify 32x32 bathymetric depth grid populated with seafloor depth (~15.5m below seaLevelY=56)
        Span<float> depthGrid = new float[AbyssalSoundingHornCartographyEngine.BathymetryCellCount];
        int copiedCells = engine.CopyBathymetricDepthGridTo(depthGrid);
        Assert.Equal(AbyssalSoundingHornCartographyEngine.BathymetryCellCount, copiedCells);

        int populatedCells = 0;
        for (int i = 0; i < copiedCells; i++)
        {
            Assert.True(float.IsFinite(depthGrid[i]));
            if (depthGrid[i] > 1.0f)
            {
                populatedCells++;
                Assert.InRange(depthGrid[i], 14.0f, 17.0f);
            }
        }
        Assert.True(populatedCells > 0, "Expected non-zero bathymetric depth entries in 32x32 grid");

        // Verify hydrostatic sound speed strictly increases with depth (both static UNESCO curve and live emitter)
        float shallowSoundSpeed = AbyssalSoundingHornCartographyEngine.ComputeHydrostaticSoundSpeedMps(
            Voxel.StandardRoomTemperatureK,
            depthMeters: 5.0f);
        float abyssalSoundSpeed = AbyssalSoundingHornCartographyEngine.ComputeHydrostaticSoundSpeedMps(
            Voxel.StandardRoomTemperatureK,
            depthMeters: 500.0f);
        Assert.True(abyssalSoundSpeed > shallowSoundSpeed,
            $"Hydrostatic sound speed should increase with depth: shallow={shallowSoundSpeed}, abyssal={abyssalSoundSpeed}");

        var deeperEmitterPos = new Vector3(0.5f, 42.5f, 0.5f);
        engine.EmitSonarPing(deeperEmitterPos, forwardDir, microTickIndex: 2UL, oceanVolume: ocean);
        AbyssalSoundingHornSnapshotFrame deepFrame = engine.LatestFrame;

        Assert.Equal((byte)1, deepFrame.IsEmitterSubmerged);
        Assert.True(deepFrame.SubmersionDepthMeters > shallowFrame.SubmersionDepthMeters);
        Assert.True(deepFrame.HydrostaticPressureKpa > shallowFrame.HydrostaticPressureKpa);
        Assert.True(deepFrame.LocalSoundSpeedMps > shallowFrame.LocalSoundSpeedMps,
            $"Live emitter LocalSoundSpeedMps should increase with depth: shallow={shallowFrame.LocalSoundSpeedMps}, deep={deepFrame.LocalSoundSpeedMps}");
    }

    [Fact]
    public void TickAndEmitSonarPing_1000Ticks_ZeroSteadyStateGC_AndZeroNaNs()
    {
        const int seaLevelY = 56;
        VoxelWorld ocean = CreateSubmergedGraniteSeafloorWorld(seaLevelY: seaLevelY, seafloorY: 40, horizontalRadius: 24);

        var engine = new AbyssalSoundingHornCartographyEngine(seaLevelY: seaLevelY);
        engine.SetAutoPing(enabled: true, intervalTicks: 60UL);

        var emitterPos = new Vector3(0.5f, 50.5f, 0.5f);
        var forwardDir = new Vector3(0.0f, 0.0f, -1.0f);
        engine.Reset(emitterPos, seaLevelY: seaLevelY);

        var echoScratch = new SoundingHornPingEcho[engine.EchoCapacity];
        var depthScratch = new float[AbyssalSoundingHornCartographyEngine.BathymetryCellCount];

        // Warm up JIT & internal buffers (both Tick auto-ping and explicit EmitSonarPing paths)
        for (ulong t = 1; t <= 65; t++)
        {
            engine.Tick(t, emitterPos, forwardDir, ocean);
            if (t == 10)
            {
                engine.EmitSonarPing(emitterPos, forwardDir, t, ocean);
            }
            _ = engine.CopyEchoesTo(echoScratch);
            _ = engine.CopyBathymetricDepthGridTo(depthScratch);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 66; t <= 1065; t++)
        {
            engine.Tick(t, emitterPos, forwardDir, ocean);
            if (t % 25 == 0)
            {
                engine.EmitSonarPing(emitterPos, forwardDir, t, ocean);
            }

            AbyssalSoundingHornSnapshotFrame frame = engine.LatestFrame;
            Assert.True(float.IsFinite(frame.LocalSoundSpeedMps));
            Assert.True(float.IsFinite(frame.HydrostaticPressureKpa));
            Assert.True(float.IsFinite(frame.SubmersionDepthMeters));
            Assert.True(float.IsFinite(frame.MinDetectedRangeMeters));
            Assert.True(float.IsFinite(frame.MaxDetectedRangeMeters));
            Assert.True(float.IsFinite(frame.MeanBathymetricDepthMeters));
            Assert.True(float.IsFinite(frame.MeanReflectivity01));
            Assert.True(float.IsFinite(frame.PeakEchoStrength01));
            Assert.True(float.IsFinite(frame.NearestContactPos.X) &&
                        float.IsFinite(frame.NearestContactPos.Y) &&
                        float.IsFinite(frame.NearestContactPos.Z));
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);

        int finalEchoCount = engine.CopyEchoesTo(echoScratch);
        Assert.True(finalEchoCount > 0);
        for (int i = 0; i < finalEchoCount; i++)
        {
            Assert.True(float.IsFinite(echoScratch[i].RangeMeters));
            Assert.True(float.IsFinite(echoScratch[i].SoundSpeedMps));
            Assert.True(float.IsFinite(echoScratch[i].EchoStrength01));
            Assert.True(float.IsFinite(echoScratch[i].AcousticImpedanceRayl));
        }

        int gridCount = engine.CopyBathymetricDepthGridTo(depthScratch);
        for (int i = 0; i < gridCount; i++)
        {
            Assert.True(float.IsFinite(depthScratch[i]));
        }
    }
}
