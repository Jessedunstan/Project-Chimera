using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class WyrmfireBellowsForgeEngineTests
{
    private static void PopulateForgeEnvironment(
        VoxelWorld world,
        Vector3 pos,
        Vector3 draftDir,
        MaterialId floorMaterial,
        bool includeWaterTrough,
        bool blockTuyere = false)
    {
        int cx = (int)MathF.Floor(pos.X);
        int cy = (int)MathF.Floor(pos.Y);
        int cz = (int)MathF.Floor(pos.Z);

        // Open air chamber around hearth with solid floor beneath
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dy == -1)
                    {
                        world.SetVoxel(cx + dx, cy + dy, cz + dz, Voxel.CreateSolid(floorMaterial, 293));
                    }
                    else
                    {
                        world.SetVoxel(cx + dx, cy + dy, cz + dz, Voxel.Air);
                    }
                }
            }
        }

        if (includeWaterTrough)
        {
            int qx = cx + (int)MathF.Round(draftDir.Z);
            int qz = cz - (int)MathF.Round(draftDir.X);
            world.SetVoxel(qx, cy, qz, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 7));
        }

        if (blockTuyere)
        {
            int fx = cx + (int)MathF.Round(draftDir.X);
            int fz = cz + (int)MathF.Round(draftDir.Z);
            world.SetVoxel(fx, cy, fz, Voxel.CreateSolid(MaterialId.RockBasalt, 293));
        }
    }

    [Fact]
    public void AnalyticalPhysicsScaling_AndInvalidInputGuards_AreDeterministicAndSafe()
    {
        // 1. Twin opposing bellows airflow & phase compression
        WyrmfireBellowsForgeEngine.ComputeTwinBellowsAirflow(
            bellowsDrive01: 1.0f,
            strokePhaseRad: 0.0f,
            strokeFreqHz: 1.0f,
            cavernOxygen01: 0.9f,
            WyrmfireForgeRig.TwinLeatherBellows,
            out float leftZero,
            out float rightZero,
            out float flowLeather);

        Assert.Equal(leftZero, rightZero, precision: 5);

        WyrmfireBellowsForgeEngine.ComputeTwinBellowsAirflow(
            bellowsDrive01: 1.0f,
            strokePhaseRad: MathF.PI * 0.5f,
            strokeFreqHz: 1.0f,
            cavernOxygen01: 0.9f,
            WyrmfireForgeRig.TwinLeatherBellows,
            out float leftPeak,
            out float rightTrough,
            out _);

        Assert.True(leftPeak > rightTrough);
        Assert.Equal(0.0f, rightTrough, precision: 5);

        WyrmfireBellowsForgeEngine.ComputeTwinBellowsAirflow(
            bellowsDrive01: 1.0f,
            strokePhaseRad: 0.0f,
            strokeFreqHz: 1.0f,
            cavernOxygen01: 0.9f,
            WyrmfireForgeRig.RunicWyrmHearth,
            out _,
            out _,
            out float flowWyrmHearth);

        WyrmfireBellowsForgeEngine.ComputeTwinBellowsAirflow(
            bellowsDrive01: 1.5f,
            strokePhaseRad: 0.0f,
            strokeFreqHz: 1.0f,
            cavernOxygen01: 0.9f,
            WyrmfireForgeRig.TwinLeatherBellows,
            out _,
            out _,
            out float flowHighDrive);

        Assert.True(flowWyrmHearth > flowLeather);
        Assert.True(flowHighDrive > flowLeather);

        // NaN / Inf guards on bellows airflow
        WyrmfireBellowsForgeEngine.ComputeTwinBellowsAirflow(
            float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.NaN,
            WyrmfireForgeRig.TwinLeatherBellows,
            out float nanLeft, out float nanRight, out float nanFlow);
        Assert.Equal(0.0f, nanLeft);
        Assert.Equal(0.0f, nanRight);
        Assert.Equal(0.0f, nanFlow);

        // 2. Hearth combustion target temperature scaling & fuel/oxygen thresholds
        float noFuelK = WyrmfireBellowsForgeEngine.ComputeHearthCombustionTargetTempK(
            0.0f, 1.0f, 0.9f, WyrmfireForgeRig.TwinLeatherBellows);
        Assert.Equal(WyrmfireBellowsForgeEngine.AmbientCavernTempK, noFuelK);

        float nanFuelK = WyrmfireBellowsForgeEngine.ComputeHearthCombustionTargetTempK(
            float.NaN, 1.0f, 0.9f, WyrmfireForgeRig.TwinLeatherBellows);
        Assert.Equal(WyrmfireBellowsForgeEngine.AmbientCavernTempK, nanFuelK);

        float hypoxicK = WyrmfireBellowsForgeEngine.ComputeHearthCombustionTargetTempK(
            10.0f, 1.0f, 0.04f, WyrmfireForgeRig.TwinLeatherBellows);
        Assert.Equal(WyrmfireBellowsForgeEngine.AmbientCavernTempK + 85.0f, hypoxicK, precision: 3);

        float baseBurnK = WyrmfireBellowsForgeEngine.ComputeHearthCombustionTargetTempK(
            10.0f, 0.5f, 0.85f, WyrmfireForgeRig.TwinLeatherBellows);
        float highBlastK = WyrmfireBellowsForgeEngine.ComputeHearthCombustionTargetTempK(
            10.0f, 1.4f, 0.85f, WyrmfireForgeRig.TwinLeatherBellows);
        float wyrmRigK = WyrmfireBellowsForgeEngine.ComputeHearthCombustionTargetTempK(
            10.0f, 0.5f, 0.85f, WyrmfireForgeRig.RunicWyrmHearth);

        Assert.True(highBlastK > baseBurnK);
        Assert.True(wyrmRigK > baseBurnK);
        Assert.InRange(highBlastK, WyrmfireBellowsForgeEngine.AmbientCavernTempK, WyrmfireBellowsForgeEngine.WyrmfirePeakTempK);

        // 3. Tuyere back-pressure scaling & NaN guards
        float cleanPressure = WyrmfireBellowsForgeEngine.ComputeTuyereBackPressure01(
            0.5f, 0.0f, 0.9f, 0.0f, 1200.0f);
        float slagChokedPressure = WyrmfireBellowsForgeEngine.ComputeTuyereBackPressure01(
            0.5f, 6.0f, 0.9f, 0.0f, 1200.0f);
        float obstructedPressure = WyrmfireBellowsForgeEngine.ComputeTuyereBackPressure01(
            0.5f, 0.0f, 0.9f, 0.8f, 1200.0f);
        float overblowHotPressure = WyrmfireBellowsForgeEngine.ComputeTuyereBackPressure01(
            1.6f, 6.0f, 0.9f, 0.8f, 2200.0f);

        Assert.True(slagChokedPressure > cleanPressure);
        Assert.True(obstructedPressure > cleanPressure);
        Assert.True(overblowHotPressure > slagChokedPressure);
        Assert.InRange(overblowHotPressure, 0.0f, 1.5f);

        float nanPressure = WyrmfireBellowsForgeEngine.ComputeTuyereBackPressure01(
            float.NaN, float.PositiveInfinity, float.NaN, float.NegativeInfinity, float.NaN);
        Assert.True(float.IsFinite(nanPressure) && nanPressure >= 0.0f);

        // 4. Engine registration, invalid-input guards, and MaxNodes capacity limit
        var engine = new WyrmfireBellowsForgeEngine();
        engine.SetGlobalBellowsDrive(float.NaN);
        Assert.Equal(WyrmfireBellowsForgeEngine.DefaultBellowsDrive01, engine.GlobalBellowsDrive01);
        engine.SetGlobalBellowsDrive(-4.0f);
        Assert.Equal(0.0f, engine.GlobalBellowsDrive01);
        engine.SetGlobalBellowsDrive(9.0f);
        Assert.Equal(WyrmfireBellowsForgeEngine.MaxBellowsDrive01, engine.GlobalBellowsDrive01);
        engine.SetGlobalBellowsDrive(WyrmfireBellowsForgeEngine.DefaultBellowsDrive01);

        uint id = engine.RegisterForge(
            new Vector3(float.NaN, 8.0f, 4.0f),
            draftDirection: Vector3.Zero,
            initialFuelKg: float.NaN,
            initialMithrilOreKg: -10.0f,
            bellowsDrive01: 8.0f,
            rigMode: WyrmfireForgeRig.RunicWyrmHearth,
            initialEmberTempK: 5000.0f);

        Assert.NotEqual(0u, id);
        Assert.True(engine.TryGetNode(id, out WyrmfireBellowsForgeNode sanitized));
        Assert.Equal(0.0f, sanitized.Position.X);
        Assert.Equal(Vector3.UnitX, sanitized.DraftDirection);
        Assert.Equal(WyrmfireBellowsForgeEngine.DefaultFuelMassKg, sanitized.FuelMassKg);
        Assert.Equal(0.0f, sanitized.MithrilOreMassKg);
        Assert.Equal(WyrmfireBellowsForgeEngine.MaxBellowsDrive01, sanitized.BellowsDrive01);
        Assert.Equal(WyrmfireBellowsForgeEngine.MaxTempK, sanitized.EmberBedTempK);

        Assert.False(engine.TryGetNode(0u, out _));
        Assert.False(engine.TrySetBellowsDrive(0u, 1.0f));
        Assert.False(engine.TrySetBellowsDrive(id, float.NaN));
        Assert.False(engine.TryChargeForge(999u, 5.0f, 5.0f));
        Assert.False(engine.TryTapCrucible(999u));
        Assert.False(engine.TryQuenchSlag(999u));
        Assert.False(engine.TryTriggerTuyereFlareBack(999u));

        for (int i = 1; i < WyrmfireBellowsForgeEngine.MaxNodes; i++)
        {
            Assert.NotEqual(0u, engine.RegisterForge(new Vector3(i * 6.0f, 8.0f, 0.0f), Vector3.UnitZ));
        }
        Assert.Equal(WyrmfireBellowsForgeEngine.MaxNodes, engine.NodeCount);
        Assert.Equal(0u, engine.RegisterForge(new Vector3(120.0f, 8.0f, 0.0f), Vector3.UnitX));
    }

    [Fact]
    public void Step_SmeltsMithril_QuenchesSlagIntoWaterTrough_AndCouplesVoxelWorldDfThermoAndFluxBus()
    {
        var world = new VoxelWorld();
        var dfThermo = new DfThermodynamicsEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new WyrmfireBellowsForgeEngine();

        engine.AttachFluxBus(fluxBus);
        engine.AttachDfThermodynamics(dfThermo);

        Vector3 openPos = new(10.5f, 8.5f, 10.5f);
        Vector3 chokedPos = new(18.5f, 8.5f, 18.5f);

        PopulateForgeEnvironment(world, openPos, Vector3.UnitX, MaterialId.RockBasalt, includeWaterTrough: true, blockTuyere: false);
        PopulateForgeEnvironment(world, chokedPos, Vector3.UnitX, MaterialId.RockBasalt, includeWaterTrough: false, blockTuyere: true);
        // Flood back-draft neighborhood around chokedPos to depress CavernOxygen01
        world.SetVoxel(17, 8, 18, Voxel.CreateFluid(MaterialId.LiquidWater, 288, fluidDepth: 7));
        world.SetVoxel(18, 9, 18, Voxel.CreateFluid(MaterialId.LiquidWater, 288, fluidDepth: 7));

        dfThermo.SetCell(10, 8, 10, DfMaterialManifest.MatBasalt, UnifiedCellState.DefaultUristTemperature);
        dfThermo.SetCell(10, 8, 9, DfMaterialManifest.MatWater, UnifiedCellState.DefaultUristTemperature);
        float initialHearthUrist = dfThermo.GetCell(10, 8, 10).TemperatureUrist;
        float initialQuenchUrist = dfThermo.GetCell(10, 8, 9).TemperatureUrist;
        byte initialTroughVolume = world.GetVoxel(10, 8, 9).FluidVolume;

        uint openId = engine.RegisterForge(
            openPos,
            Vector3.UnitX,
            initialFuelKg: 140.0f,
            initialMithrilOreKg: 10.0f,
            bellowsDrive01: 2.0f,
            rigMode: WyrmfireForgeRig.RunicWyrmHearth,
            initialEmberTempK: 2150.0f);

        uint chokedId = engine.RegisterForge(
            chokedPos,
            Vector3.UnitX,
            initialFuelKg: 60.0f,
            initialMithrilOreKg: 8.0f,
            bellowsDrive01: 1.0f,
            rigMode: WyrmfireForgeRig.TwinLeatherBellows,
            initialEmberTempK: 1400.0f);

        ulong lastTick = 0UL;
        bool reachedMoltenYield = false;
        for (ulong t = 1; t <= 7200; t++)
        {
            lastTick = t;
            engine.Step(t, world, dfThermo, fluxBus);

            if (engine.TryGetNode(openId, out WyrmfireBellowsForgeNode probe) &&
                probe.CrucibleTempK >= WyrmfireBellowsForgeEngine.MithrilMeltingPointK + 20.0f &&
                probe.MoltenMithrilKg >= 1.5f &&
                probe.MoltenSlagKg >= 0.4f)
            {
                reachedMoltenYield = true;
                break;
            }
        }

        Assert.True(reachedMoltenYield, "Expected wyrmfire hearth to reach mithril melting point and smelt molten mithril + slag.");

        Assert.True(engine.TryGetNode(openId, out WyrmfireBellowsForgeNode openNode));
        Assert.True(engine.TryGetNode(chokedId, out WyrmfireBellowsForgeNode chokedNode));

        Assert.True(openNode.IsMolten);
        Assert.True(openNode.IsReadyToTap);
        Assert.True(openNode.SmeltProgress01 > 0.0f);
        Assert.True(openNode.CoupledVoxelsSampled >= 27);
        Assert.True(openNode.CoupledDfCellsSampled >= 1);
        Assert.True(openNode.CavernOxygen01 > chokedNode.CavernOxygen01 + 0.15f);
        Assert.True(openNode.BellowsAirflowM3S > chokedNode.BellowsAirflowM3S);

        // Verify hearth thermal coupling to DfThermodynamicsEngine and VoxelWorld floor
        Assert.True(dfThermo.GetCell(10, 8, 10).TemperatureUrist > initialHearthUrist);
        Assert.True(world.GetVoxel(10, 7, 10).TemperatureK > 293);

        // Tap crucible -> harvests molten mithril and automatically queues slag quenching into water trough
        Assert.True(engine.TryTapCrucible(openId));

        bool observedQuenching = false;
        float postTapMoltenMithrilKg = -1.0f;
        for (ulong q = 1; q <= 120; q++)
        {
            lastTick++;
            engine.Step(lastTick, world, dfThermo, fluxBus);
            if (engine.TryGetNode(openId, out WyrmfireBellowsForgeNode qNode))
            {
                if (q == 1)
                {
                    postTapMoltenMithrilKg = qNode.MoltenMithrilKg;
                }
                if (qNode.IsQuenchingSlag)
                {
                    observedQuenching = true;
                    Assert.True(qNode.QuenchSteamRateKgPerSec > 0.05f);
                }
            }
        }

        Assert.Equal(0.0f, postTapMoltenMithrilKg);
        Assert.True(observedQuenching, "Expected tapping crucible with molten slag to initiate SlagQuenching.");
        Assert.True(engine.TryGetNode(openId, out WyrmfireBellowsForgeNode postQuench));
        Assert.True(postQuench.TotalTappedMithrilKg >= 1.5f);
        Assert.True(postQuench.TotalQuenchedSlagKg > 0.2f);

        // Verify water trough at (10, 8, 9) lost water volume / heated up and DfThermo quench cell warmed
        Voxel postTrough = world.GetVoxel(10, 8, 9);
        Assert.True(
            postTrough.FluidVolume < initialTroughVolume || postTrough.Material == MaterialId.MineralSlag || postTrough.IsAir,
            "Expected slag quenching to boil water trough volume or deposit MineralSlag.");
        Assert.True(dfThermo.GetCell(10, 8, 9).TemperatureUrist > initialQuenchUrist);

        float emittedThermal = fluxBus.Sample(openPos, CausalFluxKind.Thermal, lastTick);
        Assert.True(emittedThermal > 0.0f, "Expected forge combustion and slag quench steam to emit Thermal flux.");
    }

    [Fact]
    public void InteractiveControls_ChargeTapQuenchAndFlareBack_MutateStateAndEmitFluxAndStrain()
    {
        var world = new VoxelWorld();
        var dfThermo = new DfThermodynamicsEngine(16, 16, 16);
        var fluxBus = new CausalFluxBus();
        var engine = new WyrmfireBellowsForgeEngine();

        engine.AttachFluxBus(fluxBus);
        engine.AttachDfThermodynamics(dfThermo);

        Vector3 forgePos = new(6.5f, 6.5f, 6.5f);
        PopulateForgeEnvironment(world, forgePos, Vector3.UnitX, MaterialId.RockGranite, includeWaterTrough: true, blockTuyere: true);
        dfThermo.SetCell(6, 6, 6, DfMaterialManifest.MatGranite, UnifiedCellState.DefaultUristTemperature);

        // Start cold with low fuel and zero ore
        uint id1 = engine.RegisterForge(
            forgePos,
            Vector3.UnitX,
            initialFuelKg: 0.0f,
            initialMithrilOreKg: 0.0f,
            bellowsDrive01: 0.8f,
            rigMode: WyrmfireForgeRig.TwinLeatherBellows,
            initialEmberTempK: 320.0f);

        uint id2 = engine.RegisterForge(
            new Vector3(12.5f, 6.5f, 6.5f),
            Vector3.UnitZ,
            initialFuelKg: 2.0f,
            initialMithrilOreKg: 1.0f);

        engine.Step(1UL, world, dfThermo, fluxBus);
        Assert.True(engine.TryGetNode(id1, out WyrmfireBellowsForgeNode coldNode));
        Assert.Equal(WyrmfireForgeStatus.Drafting, coldNode.Status);

        // Charge forge 1 and verify ignition boost; ChargeAllForges updates both
        Assert.True(engine.TryChargeForge(id1, addFuelKg: 25.0f, addMithrilOreKg: 8.0f));
        Assert.True(engine.TryGetNode(id1, out WyrmfireBellowsForgeNode chargedNode));
        Assert.Equal(25.0f, chargedNode.FuelMassKg, precision: 3);
        Assert.Equal(8.0f, chargedNode.MithrilOreMassKg, precision: 3);
        Assert.True(chargedNode.EmberBedTempK >= WyrmfireBellowsForgeEngine.IgnitionTempK + 80.0f);
        Assert.Equal(2, engine.ChargeAllForges(5.0f, 2.0f));

        // Bellows drive override per node
        Assert.True(engine.TrySetBellowsDrive(id1, 1.75f));
        Assert.True(engine.TryGetNode(id1, out WyrmfireBellowsForgeNode drivenNode));
        Assert.Equal(1.75f, drivenNode.BellowsDrive01, precision: 4);

        // Trigger manual tuyere flare-back and verify VoxelWorld strain, DfThermo spike, and Thermal + KineticShockwave flux
        float preFlareUrist = dfThermo.GetCell(6, 6, 6).TemperatureUrist;
        byte preStrain = world.GetVoxel(7, 6, 6).CustomData.StrainQuantum;

        Assert.True(engine.TryTriggerTuyereFlareBack(id1));
        engine.Step(2UL, world, dfThermo, fluxBus);

        Assert.True(engine.TryGetNode(id1, out WyrmfireBellowsForgeNode flaredNode));
        Assert.Equal(WyrmfireForgeStatus.TuyereFlareBack, flaredNode.Status);
        Assert.True(flaredNode.IsFlaringBack);
        Assert.Equal(1u, flaredNode.FlareBackCount);
        Assert.True(flaredNode.FlareBackIntensity01 > 0.9f);
        Assert.True(world.GetVoxel(7, 6, 6).CustomData.StrainQuantum > preStrain);
        Assert.True(dfThermo.GetCell(6, 6, 6).TemperatureUrist >= preFlareUrist + 600.0f);

        Vector3 tuyereMouth = forgePos + (Vector3.UnitX * 1.1f);
        Assert.True(fluxBus.Sample(tuyereMouth, CausalFluxKind.Thermal, 2UL) > 0.0f);
        Assert.True(fluxBus.Sample(tuyereMouth, CausalFluxKind.KineticShockwave, 2UL) > 0.0f);

        // Verify DoubleBufferedSnapshot & explicit CaptureSnapshot parity
        var buffer = new WyrmfireBellowsForgeSnapshotBuffer();
        engine.CaptureSnapshot(buffer);
        Assert.True(buffer.Initialized);
        Assert.Equal(2, buffer.NodeCount);
        Assert.Equal(2UL, buffer.Frame.MicroTickIndex);
        Assert.Equal(1u, buffer.Frame.TotalFlareBackCount);
        Assert.Equal(1, engine.SnapshotBuffer.Current.Frame.FlareBackCount);

        // Batch helpers return 0 when no crucible is molten / no slag is queued
        Assert.Equal(0, engine.TapAllReadyCrucibles());
        Assert.Equal(0, engine.QuenchAllSlag());
        Assert.True(engine.TryQuenchSlag(id1));
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytesAndProducesFiniteTelemetry()
    {
        var world = new VoxelWorld();
        var dfThermo = new DfThermodynamicsEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new WyrmfireBellowsForgeEngine();
        var snapshotBuffer = new WyrmfireBellowsForgeSnapshotBuffer();

        engine.AttachFluxBus(fluxBus);
        engine.AttachDfThermodynamics(dfThermo);

        Vector3 p1 = new(4.5f, 6.5f, 4.5f);
        Vector3 p2 = new(12.5f, 6.5f, 4.5f);
        Vector3 p3 = new(4.5f, 6.5f, 12.5f);
        Vector3 p4 = new(12.5f, 6.5f, 12.5f);

        PopulateForgeEnvironment(world, p1, Vector3.UnitX, MaterialId.RockBasalt, includeWaterTrough: true, blockTuyere: false);
        PopulateForgeEnvironment(world, p2, Vector3.UnitZ, MaterialId.RockGranite, includeWaterTrough: true, blockTuyere: true);
        PopulateForgeEnvironment(world, p3, -Vector3.UnitX, MaterialId.RockBasalt, includeWaterTrough: false, blockTuyere: false);
        PopulateForgeEnvironment(world, p4, -Vector3.UnitZ, MaterialId.RockSandstone, includeWaterTrough: true, blockTuyere: false);

        dfThermo.InitializeGeothermalGradient();

        uint id1 = engine.RegisterForge(p1, Vector3.UnitX, 120.0f, 30.0f, 1.5f, WyrmfireForgeRig.RunicWyrmHearth, 2000.0f);
        uint id2 = engine.RegisterForge(p2, Vector3.UnitZ, 120.0f, 30.0f, 1.8f, WyrmfireForgeRig.TwinLeatherBellows, 1900.0f);
        uint id3 = engine.RegisterForge(p3, -Vector3.UnitX, 90.0f, 20.0f, 1.0f, WyrmfireForgeRig.RunicWyrmHearth, 1800.0f);
        uint id4 = engine.RegisterForge(p4, -Vector3.UnitZ, 60.0f, 15.0f, 0.7f, WyrmfireForgeRig.TwinLeatherBellows, 1200.0f);

        // Warmup ticks to ensure all chunks/pools are materialized before zero-GC measurement
        for (ulong t = 1; t <= 120; t++)
        {
            dfThermo.Step(t);
            engine.Step(t, world, dfThermo, fluxBus);
            engine.CaptureSnapshot(snapshotBuffer);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x9F1E4B27U;
        for (ulong t = 121; t <= 1120; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 41UL) == 0UL)
            {
                float drive = (rng & 3U) switch
                {
                    0U => 0.0f,
                    1U => 0.8f,
                    2U => 1.5f,
                    _ => 2.0f
                };
                engine.SetGlobalBellowsDrive(drive);
            }

            if ((t % 67UL) == 0UL)
            {
                uint target = (rng & 1U) == 0U ? id1 : id3;
                engine.TryChargeForge(target, 15.0f, 6.0f);
                engine.TryTapCrucible(id1);
                engine.TryQuenchSlag(id2);
            }

            if ((t % 113UL) == 0UL)
            {
                engine.TryTriggerTuyereFlareBack(id2);
            }

            if ((t % 29UL) == 0UL)
            {
                float mag = 1.0f + ((rng >> 8) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 6.0f, t, CausalFluxKind.Thermal, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p4, mag * 0.5f, 6.0f, t, CausalFluxKind.HydrologyPressure, 3));
            }

            dfThermo.Step(t);
            WyrmfireBellowsForgeSnapshotFrame frame = engine.Step(t, world, dfThermo, fluxBus);
            engine.CaptureSnapshot(snapshotBuffer);

            Assert.True(frame.ActiveNodeCount == 4);
            Assert.True(float.IsFinite(frame.TotalAirflowM3S) && frame.TotalAirflowM3S >= 0.0f);
            Assert.True(float.IsFinite(frame.MeanCavernOxygen01) && frame.MeanCavernOxygen01 >= 0.0f && frame.MeanCavernOxygen01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanEmberBedTempK));
            Assert.True(float.IsFinite(frame.MeanCrucibleTempK));
            Assert.True(float.IsFinite(frame.TotalFuelMassKg) && frame.TotalFuelMassKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalMithrilOreKg) && frame.TotalMithrilOreKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalMoltenMithrilKg) && frame.TotalMoltenMithrilKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalSlagMassKg) && frame.TotalSlagMassKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalTappedMithrilKg) && frame.TotalTappedMithrilKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalQuenchedSlagKg) && frame.TotalQuenchedSlagKg >= 0.0f);
            Assert.True(snapshotBuffer.NodeCount == 4);

            for (int n = 0; n < snapshotBuffer.NodeCount; n++)
            {
                ref readonly WyrmfireBellowsForgeNode node = ref snapshotBuffer.Nodes[n];
                Assert.True(float.IsFinite(node.LeftBellowsCompression01) && node.LeftBellowsCompression01 >= 0.0f && node.LeftBellowsCompression01 <= 1.0f);
                Assert.True(float.IsFinite(node.RightBellowsCompression01) && node.RightBellowsCompression01 >= 0.0f && node.RightBellowsCompression01 <= 1.0f);
                Assert.True(float.IsFinite(node.BellowsAirflowM3S) && node.BellowsAirflowM3S >= 0.0f);
                Assert.True(float.IsFinite(node.TuyereBackPressure01) && node.TuyereBackPressure01 >= 0.0f && node.TuyereBackPressure01 <= 1.5f);
                Assert.True(float.IsFinite(node.EmberBedTempK) &&
                            node.EmberBedTempK >= WyrmfireBellowsForgeEngine.MinTempK &&
                            node.EmberBedTempK <= WyrmfireBellowsForgeEngine.MaxTempK);
                Assert.True(float.IsFinite(node.CrucibleTempK) &&
                            node.CrucibleTempK >= WyrmfireBellowsForgeEngine.MinTempK &&
                            node.CrucibleTempK <= WyrmfireBellowsForgeEngine.MaxTempK);
                Assert.True(float.IsFinite(node.HeatOutputKw) && node.HeatOutputKw >= 0.0f);
                Assert.True(float.IsFinite(node.QuenchSteamRateKgPerSec) && node.QuenchSteamRateKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.FlareBackIntensity01) &&
                            node.FlareBackIntensity01 >= 0.0f &&
                            node.FlareBackIntensity01 <= 1.0f);
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(engine.TryGetNode(id1, out _));
        Assert.True(engine.TryGetNode(id4, out _));
    }
}
