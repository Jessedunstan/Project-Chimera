using System;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.HollowEarthRadial;

public sealed class HollowSphereErosionTests
{
    [Fact]
    public void HollowEarthErosion_CarvesSoilToClayToBedrock_AndProtectsSlade_WithZeroNaN()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 28.0f,
            outerRadius: 40.0f,
            reliefAmplitude: 0.0f,
            reliefFrequency: 2.0f,
            soilLayerThickness: 3.0f,
            bedrockLayerThickness: 3.0f,
            cavernThreshold: 0.0f,
            manaSeaOuterRadius: 40.0f);

        var world = new VoxelWorld();
        // Build a radial column along -Y (outward gravity = -Y) from y = -28 down to y = -39:
        // y = -28..-29: Air (cavity) with water spring
        // y = -30..-31: SoilLoam (topsoil)
        // y = -32:      SoilClay (dense clay aquitard)
        // y = -33..-34: Voxel.Air (subterranean cave!)
        // y = -35:      RockGranite (dense bedrock cave floor)
        // y = -36..-39: RockSlade (impermeable outer shell bedrock)
        for (int x = -6; x <= 6; x++)
        {
            for (int z = -6; z <= 6; z++)
            {
                world.SetVoxel(x, -28, z, Voxel.Air);
                world.SetVoxel(x, -29, z, Voxel.Air);
                world.SetVoxel(x, -30, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                world.SetVoxel(x, -31, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                world.SetVoxel(x, -32, z, Voxel.CreateSolid(MaterialId.SoilClay));
                world.SetVoxel(x, -33, z, Voxel.Air);
                world.SetVoxel(x, -34, z, Voxel.Air);
                world.SetVoxel(x, -35, z, Voxel.CreateSolid(MaterialId.RockGranite));
                for (int y = -39; y <= -36; y++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockSlade));
                }
            }
        }

        var fluidSim = new RadialFluidSimulator(
            sphereCenter: Vector3.Zero,
            originX: -8,
            originY: -40,
            originZ: -8,
            sizeX: 17,
            sizeY: 17,
            sizeZ: 17,
            gravitySign: 1.0f);
        fluidSim.SyncFromVoxelWorld(world);

        // Seed pressurized radial springs above the topsoil at (0, -29, 0) and neighbors
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                fluidSim.AddWater(dx, -29, dz, depth: 7);
            }
        }

        var workspace = new HollowSphereErosionWorkspace();
        Vector3 protectedOrigin = new(500.0f, 500.0f, 500.0f);

        for (ulong tick = 1; tick <= 360; tick++)
        {
            if (tick % 4 == 0)
            {
                fluidSim.AddWater(0, -29, 0, depth: 6);
            }

            fluidSim.Step(tick);
            HollowErosionStepReceipt receipt = HollowSphereErosion.StepHollowEarthErosion(
                world,
                fluidSim,
                in config,
                workspace,
                tick,
                protectedOrigin,
                dtSeconds: 1.0f / 60.0f,
                particleRadiusMeters: 0.0001f,
                maxReachesPerTick: 8);

            AssertFiniteReceipt(in receipt, in workspace.RepresentativeSample);
        }

        Assert.True(workspace.TotalTopsoilCarved > 0, "Expected radial slurry erosion to carve topsoil.");
        Assert.True(workspace.TotalClayExposed > 0, "Expected stripping topsoil to expose/form clay.");
        Assert.True(workspace.TotalClayCarved > 0, "Expected sustained radial flow to carve through clay.");
        Assert.True(workspace.TotalCaveBreakthroughs > 0, "Expected water to break through clay into the subterranean cave.");
        Assert.True(workspace.TotalBedrockContacts > 0, "Expected water plunging into cave to contact dense bedrock.");

        // Impermeable RockSlade outer shell must remain intact
        Assert.Equal(MaterialId.RockSlade, world.GetVoxel(0, -36, 0).Material);
        Assert.Equal(MaterialId.RockSlade, world.GetVoxel(0, -39, 0).Material);
    }

    [Fact]
    public void OverworldErosion_CarvesSoilThroughClayIntoCaveAndStopsAtBedrock_WithZeroNaN()
    {
        var world = new VoxelWorld();

        // Overworld planar -Y column around (8, y, 8):
        // y = 21:       Air (surface stream origin)
        // y = 20..19:   SoilLoam (topsoil)
        // y = 18:       SoilClay (cohesive clay layer)
        // y = 17..16:   Air (subterranean cave)
        // y = 15:       RockGranite (dense bedrock cave floor)
        // y = 14:       RockSlade (impermeable bedrock)
        for (int x = 2; x <= 14; x++)
        {
            for (int z = 2; z <= 14; z++)
            {
                world.SetVoxel(x, 21, z, Voxel.Air);
                world.SetVoxel(x, 20, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                world.SetVoxel(x, 19, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                world.SetVoxel(x, 18, z, Voxel.CreateSolid(MaterialId.SoilClay));
                world.SetVoxel(x, 17, z, Voxel.Air);
                world.SetVoxel(x, 16, z, Voxel.Air);
                world.SetVoxel(x, 15, z, Voxel.CreateSolid(MaterialId.RockGranite));
                world.SetVoxel(x, 14, z, Voxel.CreateSolid(MaterialId.RockSlade));
            }
        }

        var workspace = new HollowSphereErosionWorkspace();
        bool claySeenMidRun = false;

        for (ulong tick = 1; tick <= 420; tick++)
        {
            HollowErosionStepReceipt receipt = HollowSphereErosion.StepOverworldWaterColumn(
                world,
                startX: 8,
                startY: 21,
                startZ: 8,
                fluidVolumeM3: 1.25f,
                flowVelocityMps: 2.85f,
                workspace,
                tick);

            AssertFiniteReceipt(in receipt, in workspace.RepresentativeSample);

            if (world.GetVoxel(8, 20, 8).IsAir && world.GetVoxel(8, 19, 8).Material == MaterialId.SoilClay)
            {
                claySeenMidRun = true;
            }
        }

        Assert.True(workspace.TotalTopsoilCarved > 0, "Expected Overworld stream to carve topsoil.");
        Assert.True(claySeenMidRun || workspace.TotalClayExposed > 0, "Expected illuvial/exposed clay layer between topsoil and deeper rock.");
        Assert.True(workspace.TotalClayCarved > 0, "Expected Overworld stream to carve through clay.");
        Assert.True(workspace.TotalCaveBreakthroughs > 0, "Expected Overworld stream to break through into subterranean cave.");
        Assert.True(workspace.TotalBedrockContacts > 0, "Expected Overworld stream to contact bedrock at cave floor.");
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(8, 15, 8).Material);
        Assert.Equal(MaterialId.RockSlade, world.GetVoxel(8, 14, 8).Material);
    }

    [Fact]
    public void OverworldErosion_WithFluvialHydrologyEngine_UpdatesSlurryTelemetryAndBedWithoutNaN()
    {
        var world = new VoxelWorld();
        var fluvial = new FluvialHydrologyEngine(16, 8, 16);

        const int originX = 0;
        const int originY = 10;
        const int originZ = 0;

        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                world.SetVoxel(x, 15, z, Voxel.Air);
                world.SetVoxel(x, 14, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                world.SetVoxel(x, 13, z, Voxel.CreateSolid(MaterialId.SoilClay));
                world.SetVoxel(x, 12, z, Voxel.CreateSolid(MaterialId.RockBasalt));
                world.SetVoxel(x, 11, z, Voxel.CreateSolid(MaterialId.RockSlade));

                fluvial.SetVoxel(x, 4, z, new FluvialVoxelState(
                    (ushort)MaterialId.SoilLoam, fluidDepth: 0, isSolid: true, isRiverbed: true));
                fluvial.SetVoxel(x, 5, z, new FluvialVoxelState(
                    (ushort)MaterialId.LiquidWater, fluidDepth: 220, suspendedSilt: 12, isSolid: false, isWater: true, vx: 2.6f, vz: 0.4f));
            }
        }

        var workspace = new HollowSphereErosionWorkspace();
        Vector3 noProtect = new(500.0f, 500.0f, 500.0f);

        for (ulong tick = 1; tick <= 240; tick++)
        {
            fluvial.StepSimulationTick(tick);
            HollowErosionStepReceipt receipt = HollowSphereErosion.StepOverworldErosion(
                world,
                fluvial,
                originX,
                originY,
                originZ,
                workspace,
                tick,
                noProtect,
                maxReachesPerTick: 8);

            AssertFiniteReceipt(in receipt, in workspace.RepresentativeSample);
        }

        Assert.True(workspace.CumulativeTelemetry.TotalErodedMassKg > 0.0f);
        Assert.True(workspace.TotalTopsoilCarved > 0);
        Assert.True(workspace.TotalClayExposed > 0);
    }

    [Fact]
    public void HollowSphereErosion_ExtremeAndNonFiniteInputs_RemainFiniteWithoutNaNOrInfinity()
    {
        var world = new VoxelWorld();
        for (int x = 0; x < 8; x++)
        {
            for (int z = 0; z < 8; z++)
            {
                world.SetVoxel(x, 8, z, Voxel.Air);
                world.SetVoxel(x, 7, z, Voxel.CreateSolid(MaterialId.SoilSand));
                world.SetVoxel(x, 6, z, Voxel.CreateSolid(MaterialId.SoilClay));
                world.SetVoxel(x, 5, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        var workspace = new HollowSphereErosionWorkspace();
        var config = HollowSphereConfig.Default;

        Vector3 degGrav = HollowSphereErosion.ResolveGravityDirection(
            config.SphereCenter,
            config.SphereCenter,
            ErosionGravityMode.RadialHollowEarth,
            float.NaN);
        Assert.True(float.IsFinite(degGrav.X) && float.IsFinite(degGrav.Y) && float.IsFinite(degGrav.Z));
        Assert.InRange(degGrav.LengthSquared(), 0.99f, 1.01f);

        HollowErosionStepReceipt rNaN = HollowSphereErosion.StepOverworldWaterColumn(
            world, 4, 8, 4,
            fluidVolumeM3: float.NaN,
            flowVelocityMps: float.PositiveInfinity,
            workspace,
            microTickIndex: 1,
            dtSeconds: float.NaN,
            particleRadiusMeters: float.NegativeInfinity);
        AssertFiniteReceipt(in rNaN, in workspace.RepresentativeSample);

        HollowErosionStepReceipt rExtreme = HollowSphereErosion.StepOverworldWaterColumn(
            world, 4, 8, 4,
            fluidVolumeM3: 1e6f,
            flowVelocityMps: 1e6f,
            workspace,
            microTickIndex: 2,
            dtSeconds: 10.0f,
            particleRadiusMeters: 0.0f);
        AssertFiniteReceipt(in rExtreme, in workspace.RepresentativeSample);
    }

    [Fact]
    public void HollowSphereErosion_SteadyState1000Ticks_AllocatesZeroBytesInHollowEarthAndOverworld()
    {
        // 1. Hollow Earth steady-state 1,000-tick 0-byte GC verification
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 28.0f,
            outerRadius: 40.0f,
            reliefAmplitude: 0.0f,
            reliefFrequency: 2.0f,
            soilLayerThickness: 3.0f,
            bedrockLayerThickness: 3.0f,
            cavernThreshold: 0.0f,
            manaSeaOuterRadius: 40.0f);

        var hollowWorld = new VoxelWorld();
        for (int x = -8; x <= 8; x++)
        {
            for (int z = -8; z <= 8; z++)
            {
                for (int y = -39; y <= -27; y++)
                {
                    Voxel v = y >= -29
                        ? Voxel.Air
                        : (y >= -31
                            ? Voxel.CreateSolid(MaterialId.SoilLoam)
                            : (y == -32
                                ? Voxel.CreateSolid(MaterialId.SoilClay)
                                : Voxel.CreateSolid(MaterialId.RockSlade)));
                    hollowWorld.SetVoxel(x, y, z, in v);
                }
            }
        }

        var fluidSim = new RadialFluidSimulator(Vector3.Zero, -8, -40, -8, 17, 17, 17, gravitySign: 1.0f);
        fluidSim.SyncFromVoxelWorld(hollowWorld);
        fluidSim.AddWater(0, -29, 0, depth: 7);
        fluidSim.AddWater(1, -29, 0, depth: 6);
        fluidSim.AddWater(-1, -29, 0, depth: 6);

        var hollowWorkspace = new HollowSphereErosionWorkspace();
        Vector3 noProtect = new(500.0f, 500.0f, 500.0f);

        // Warmup 32 ticks to settle JIT and caches
        for (ulong t = 1; t <= 32; t++)
        {
            fluidSim.Step(t);
            HollowSphereErosion.StepHollowEarthErosion(
                hollowWorld, fluidSim, in config, hollowWorkspace, t, noProtect, maxReachesPerTick: 6);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long hollowAllocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 33; t <= 1032; t++)
        {
            if ((t & 7UL) == 0)
            {
                fluidSim.AddWater(0, -29, 0, depth: 5);
            }
            fluidSim.Step(t);
            HollowSphereErosion.StepHollowEarthErosion(
                hollowWorld, fluidSim, in config, hollowWorkspace, t, noProtect, maxReachesPerTick: 6);
        }
        long hollowAllocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, hollowAllocAfter - hollowAllocBefore);

        // 2. Overworld steady-state 1,000-tick 0-byte GC verification
        var overworld = new VoxelWorld();
        var fluvial = new FluvialHydrologyEngine(16, 8, 16);
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                for (int y = 8; y <= 16; y++)
                {
                    Voxel v = y >= 15
                        ? Voxel.Air
                        : (y >= 13
                            ? Voxel.CreateSolid(MaterialId.SoilLoam)
                            : (y == 12
                                ? Voxel.CreateSolid(MaterialId.SoilClay)
                                : Voxel.CreateSolid(MaterialId.RockSlade)));
                    overworld.SetVoxel(x, y, z, in v);
                }

                fluvial.SetVoxel(x, 6, z, new FluvialVoxelState(
                    (ushort)MaterialId.SoilLoam, fluidDepth: 0, isSolid: true, isRiverbed: true));
                fluvial.SetVoxel(x, 7, z, new FluvialVoxelState(
                    (ushort)MaterialId.LiquidWater, fluidDepth: 200, suspendedSilt: 10, isSolid: false, isWater: true, vx: 2.3f, vz: 0.2f));
            }
        }

        var overworldWorkspace = new HollowSphereErosionWorkspace();
        for (ulong t = 1; t <= 32; t++)
        {
            fluvial.StepSimulationTick(t);
            HollowSphereErosion.StepOverworldErosion(
                overworld, fluvial, 0, 8, 0, overworldWorkspace, t, noProtect, maxReachesPerTick: 6);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long overworldAllocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 33; t <= 1032; t++)
        {
            fluvial.StepSimulationTick(t);
            HollowSphereErosion.StepOverworldErosion(
                overworld, fluvial, 0, 8, 0, overworldWorkspace, t, noProtect, maxReachesPerTick: 6);
        }
        long overworldAllocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, overworldAllocAfter - overworldAllocBefore);
    }

    private static void AssertFiniteReceipt(in HollowErosionStepReceipt receipt, in SlurryCellState sample)
    {
        Assert.True(float.IsFinite(receipt.TotalErodedMassKg));
        Assert.True(float.IsFinite(receipt.TotalDepositedMassKg));
        Assert.True(float.IsFinite(receipt.MeanViscosityPaS) && receipt.MeanViscosityPaS > 0.0f);
        Assert.True(float.IsFinite(receipt.PeakSuspensionRatio) && receipt.PeakSuspensionRatio >= 0.0f);
        Assert.True(float.IsFinite(receipt.Telemetry.TotalErodedMassKg));
        Assert.True(float.IsFinite(receipt.Telemetry.TotalDepositedMassKg));
        Assert.True(float.IsFinite(receipt.Telemetry.MeanViscosityPaS));
        Assert.True(float.IsFinite(receipt.Telemetry.PeakSuspensionRatio));
        Assert.True(float.IsFinite(sample.FluidVolumeMeters3));
        Assert.True(float.IsFinite(sample.SuspendedSiltMassKg));
        Assert.True(float.IsFinite(sample.BedrockElevationMeters));
        Assert.True(float.IsFinite(sample.FlowVelocityMps));
        Assert.True(float.IsFinite(sample.DynamicViscosityPaS));
    }
}
