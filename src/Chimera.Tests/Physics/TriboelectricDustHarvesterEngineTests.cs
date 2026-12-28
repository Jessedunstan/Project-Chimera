using System;
using System.Numerics;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class TriboelectricDustHarvesterEngineTests
{
    private static void PopulateNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId fillMaterial,
        ushort fillTempK,
        float moisture01 = 0.15f,
        byte siltLevel03 = 0)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        var sliders = new VoxelSliderVector(
            moisture01: moisture01,
            floraGrowth01: 0.0f,
            aggregateGravel01: 0.0f,
            strain01: 0.0f,
            siltLevel03: siltLevel03);

        Voxel fill = fillMaterial switch
        {
            MaterialId.None => Voxel.Air,
            MaterialId.LiquidWater or MaterialId.LiquidMagma =>
                new Voxel(fillMaterial, fillTempK, 0, VoxelFlags.Fluid | VoxelFlags.Transparent, 0, 200, sliders),
            _ => Voxel.CreateSolid(fillMaterial, fillTempK, sliders: sliders)
        };

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, fill);
                }
            }
        }
    }

    [Fact]
    public void TriboelectricCurrentAndPaschenBreakdown_FollowAnalyticalScaling_AndGuardInvalidInputs()
    {
        // Tribo-series current: I_tribo ~ m_dot_dust * v_wind * affinity * (1 - 0.9 * cake^2)
        float baseCurrent = TriboelectricDustHarvesterEngine.ComputeTriboelectricCurrentMicroAmps(
            dustMassFluxKgPerSec: 1.0e-4f,
            windSpeedMps: 10.0f,
            triboSeriesAffinity: 1.2f,
            dustCake01: 0.0f);

        float doubleWindCurrent = TriboelectricDustHarvesterEngine.ComputeTriboelectricCurrentMicroAmps(
            dustMassFluxKgPerSec: 1.0e-4f,
            windSpeedMps: 20.0f,
            triboSeriesAffinity: 1.2f,
            dustCake01: 0.0f);

        float cloggedCurrent = TriboelectricDustHarvesterEngine.ComputeTriboelectricCurrentMicroAmps(
            dustMassFluxKgPerSec: 1.0e-4f,
            windSpeedMps: 10.0f,
            triboSeriesAffinity: 1.2f,
            dustCake01: 1.0f);

        Assert.True(baseCurrent > 0.0f);
        Assert.Equal(baseCurrent * 2.0f, doubleWindCurrent, precision: 2);
        Assert.Equal(baseCurrent * 0.10f, cloggedCurrent, precision: 2);

        // Zero/negative/non-finite inputs clamp cleanly to 0
        Assert.Equal(0.0f, TriboelectricDustHarvesterEngine.ComputeTriboelectricCurrentMicroAmps(0.0f, 10.0f, 1.0f, 0.0f));
        Assert.Equal(0.0f, TriboelectricDustHarvesterEngine.ComputeTriboelectricCurrentMicroAmps(1.0e-4f, -5.0f, 1.0f, 0.0f));
        Assert.Equal(0.0f, TriboelectricDustHarvesterEngine.ComputeTriboelectricCurrentMicroAmps(float.NaN, 10.0f, 1.0f, 0.0f));

        // Paschen's Law breakdown voltage V_b(p * d) at 1 atm scales with spark gap and attenuates with humidity
        float vb2mmDry = TriboelectricDustHarvesterEngine.ComputePaschenBreakdownVoltage(101325.0f, 0.002f, moisture01: 0.0f);
        float vb6mmDry = TriboelectricDustHarvesterEngine.ComputePaschenBreakdownVoltage(101325.0f, 0.006f, moisture01: 0.0f);
        float vb15mmDry = TriboelectricDustHarvesterEngine.ComputePaschenBreakdownVoltage(101325.0f, 0.015f, moisture01: 0.0f);
        float vb6mmHumid = TriboelectricDustHarvesterEngine.ComputePaschenBreakdownVoltage(101325.0f, 0.006f, moisture01: 0.80f);

        Assert.True(vb2mmDry >= 327.0f && vb2mmDry < vb6mmDry && vb6mmDry < vb15mmDry);
        Assert.True(vb6mmHumid < vb6mmDry);

        // Lower atmospheric pressure lowers breakdown voltage on the right-hand Paschen branch
        float vbHighAlt = TriboelectricDustHarvesterEngine.ComputePaschenBreakdownVoltage(45000.0f, 0.006f, moisture01: 0.0f);
        Assert.True(vbHighAlt < vb6mmDry);

        // Non-finite inputs remain finite and >= 327 V Paschen minimum
        float vbNaN = TriboelectricDustHarvesterEngine.ComputePaschenBreakdownVoltage(float.NaN, float.PositiveInfinity, float.NegativeInfinity);
        Assert.True(float.IsFinite(vbNaN) && vbNaN >= 327.0f);
    }

    [Fact]
    public void HvCapacitorBuildupAutonomousPaschenArc_ManualTriggerArcDischarge_AndMoistureGrounding()
    {
        var engine = new TriboelectricDustHarvesterEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        // Harvester A: small capacitance (0.05 uF) + narrow 4 mm gap -> autonomous Paschen arc discharge
        Vector3 posA = new(12.5f, 20.5f, 12.5f);
        PopulateNeighborhood(world, posA, MaterialId.RockQuartzite, fillTempK: 295, moisture01: 0.08f, siltLevel03: 1);
        uint idA = engine.RegisterHarvester(posA, gapDistanceM: 0.004f, capacitanceUf: 0.05f, triboSeriesAffinity: 1.5f);

        // Harvester B: large capacitance (10.0 uF) + wide 20 mm gap -> steady HV buildup for manual TriggerArcDischarge
        Vector3 posB = new(28.5f, 20.5f, 12.5f);
        PopulateNeighborhood(world, posB, MaterialId.RockSandstone, fillTempK: 295, moisture01: 0.08f, siltLevel03: 0);
        uint idB = engine.RegisterHarvester(posB, gapDistanceM: 0.020f, capacitanceUf: 10.0f, triboSeriesAffinity: 1.4f);

        // Harvester C: submerged in LiquidWater -> Grounded
        Vector3 posC = new(44.5f, 20.5f, 12.5f);
        PopulateNeighborhood(world, posC, MaterialId.LiquidWater, fillTempK: 290, moisture01: 1.0f);
        uint idC = engine.RegisterHarvester(posC, gapDistanceM: 0.006f, capacitanceUf: 0.25f);

        engine.SetGlobalWindVelocity(new Vector3(24.0f, 0.0f, 0.0f));
        engine.SetAmbientDustLoadMgM3(160.0f);

        bool sawAutonomousArc = false;
        for (ulong t = 1; t <= 180; t++)
        {
            engine.Step(t, world, null, unifiedField, fluxBus);
            if (engine.TryGetHarvester(idA, out TriboelectricHarvesterNode nA) && nA.ArcDischargeCount > 0)
            {
                sawAutonomousArc = true;
            }
        }

        Assert.True(sawAutonomousArc, "Expected small-capacitance harvester A to build up to Paschen V_b and arc autonomously.");
        Assert.True(engine.TryGetHarvester(idA, out TriboelectricHarvesterNode finalA));
        Assert.True(finalA.TotalDischargedEnergyJoules > 0.0f);

        // Harvester B should be Charging with high voltage below 20mm Paschen breakdown (~60+ kV)
        Assert.True(engine.TryGetHarvester(idB, out TriboelectricHarvesterNode preManualB));
        Assert.Equal(TriboelectricHarvesterStatus.Charging, preManualB.Status);
        Assert.True(preManualB.CapacitorBankVoltageV > 1000.0f);
        Assert.True(preManualB.StoredEnergyJoules > 1.0f);
        Assert.Equal(0u, preManualB.ArcDischargeCount);

        // Manual TriggerArcDischarge discharges B down to ~8% quench fraction and emits flux + thermal/stress impulse
        float preVoltageB = preManualB.CapacitorBankVoltageV;
        Assert.True(engine.TriggerArcDischarge(idB));
        Assert.False(engine.TriggerArcDischarge(99999u));

        Assert.True(engine.TryGetHarvester(idB, out TriboelectricHarvesterNode postManualB));
        Assert.Equal(TriboelectricHarvesterStatus.ArcDischarge, postManualB.Status);
        Assert.True(postManualB.IsArcing);
        Assert.Equal(1u, postManualB.ArcDischargeCount);
        Assert.InRange(postManualB.CapacitorBankVoltageV, preVoltageB * 0.07f, preVoltageB * 0.09f);
        Assert.True(postManualB.LastArcPulseEnergyJoules > 0.0f);

        // Submerged harvester C stays Grounded with 0 V
        Assert.True(engine.TryGetHarvester(idC, out TriboelectricHarvesterNode nodeC));
        Assert.True(nodeC.IsGrounded);
        Assert.Equal(TriboelectricHarvesterStatus.Grounded, nodeC.Status);
        Assert.Equal(0.0f, nodeC.CapacitorBankVoltageV);
    }

    [Fact]
    public void DustCakeClogging_TransitionsToDustClogged_AndShakeCleanNodeRestoresCharging()
    {
        var engine = new TriboelectricDustHarvesterEngine();
        var world = new VoxelWorld();
        var fluxBus = new CausalFluxBus();
        engine.AttachFluxBus(fluxBus);

        Vector3 posManual = new(16.5f, 32.5f, 16.5f);
        Vector3 posAuto = new(32.5f, 32.5f, 16.5f);

        // Moisture 0.35 maximizes dust adhesion without triggering wetness dust suppression (> 0.35) or grounding (>= 0.78)
        PopulateNeighborhood(world, posManual, MaterialId.SoilSilt, fillTempK: 294, moisture01: 0.35f, siltLevel03: 3);
        PopulateNeighborhood(world, posAuto, MaterialId.SoilSilt, fillTempK: 294, moisture01: 0.35f, siltLevel03: 3);

        uint manualId = engine.RegisterHarvester(
            posManual,
            gapDistanceM: 0.030f,
            capacitanceUf: 20.0f,
            triboSeriesAffinity: 1.4f,
            autoShakeCleanEnabled: false);

        uint autoId = engine.RegisterHarvester(
            posAuto,
            gapDistanceM: 0.030f,
            capacitanceUf: 20.0f,
            triboSeriesAffinity: 1.4f,
            autoShakeCleanEnabled: true);

        engine.SetGlobalWindVelocity(new Vector3(60.0f, 0.0f, 0.0f));
        engine.SetAmbientDustLoadMgM3(480.0f);

        bool reachedClogged = false;
        ulong cloggedTick = 0;

        for (ulong t = 1; t <= 3600; t++)
        {
            engine.Step(t, world, null, null, fluxBus);
            if (engine.TryGetHarvester(manualId, out TriboelectricHarvesterNode n) && n.IsDustClogged)
            {
                reachedClogged = true;
                cloggedTick = t;
                break;
            }
        }

        Assert.True(reachedClogged, "Expected manual harvester without auto-shake to enter DustClogged state.");
        Assert.True(engine.TryGetHarvester(manualId, out TriboelectricHarvesterNode cloggedNode));
        Assert.Equal(TriboelectricHarvesterStatus.DustClogged, cloggedNode.Status);
        Assert.True(cloggedNode.DustCake01 >= TriboelectricDustHarvesterEngine.DustClogThreshold01);
        Assert.Equal(2, engine.LatestSnapshot.CloggedNodeCount);

        // Drop wind into the non-saturated regime (8 m/s) to observe dust-cake current shielding directly
        engine.SetGlobalWindVelocity(new Vector3(8.0f, 0.0f, 0.0f));
        engine.SetAmbientDustLoadMgM3(120.0f);
        engine.Step(cloggedTick + 1, world, null, null, fluxBus);
        Assert.True(engine.TryGetHarvester(manualId, out TriboelectricHarvesterNode cloggedLowWind));
        float cloggedCurrentUa = cloggedLowWind.TriboCurrentMicroAmps;

        // Manual ShakeCleanNode sheds accumulated dust cake and exits DustClogged
        Assert.True(engine.ShakeCleanNode(manualId));
        Assert.False(engine.ShakeCleanNode(99999u));

        Assert.True(engine.TryGetHarvester(manualId, out TriboelectricHarvesterNode cleanedNode));
        Assert.False(cleanedNode.IsDustClogged);
        Assert.Equal(0.0f, cleanedNode.DustCakeLoadKg);
        Assert.Equal(0.0f, cleanedNode.DustCake01);
        Assert.Equal(1u, cleanedNode.ShakeCleanCount);

        // Stepping once after shake-clean restores unshielded triboelectric charging current (> 2x clogged current)
        engine.Step(cloggedTick + 2, world, null, null, fluxBus);
        Assert.True(engine.TryGetHarvester(manualId, out TriboelectricHarvesterNode resumedNode));
        Assert.Equal(TriboelectricHarvesterStatus.Charging, resumedNode.Status);
        Assert.Equal(1, engine.LatestSnapshot.CloggedNodeCount);
        Assert.True(resumedNode.TriboCurrentMicroAmps > cloggedCurrentUa * 2.0f,
            $"Expected post-clean current ({resumedNode.TriboCurrentMicroAmps} uA) > 2x clogged current ({cloggedCurrentUa} uA).");

        // Restore high dust flux until auto-shake node hits AutoShakeTrigger01 and cleans itself automatically
        engine.SetGlobalWindVelocity(new Vector3(60.0f, 0.0f, 0.0f));
        engine.SetAmbientDustLoadMgM3(480.0f);
        bool autoShook = false;
        for (ulong t = cloggedTick + 3; t <= cloggedTick + 1200; t++)
        {
            engine.Step(t, world, null, null, fluxBus);
            if (engine.TryGetHarvester(autoId, out TriboelectricHarvesterNode autoNode) && autoNode.ShakeCleanCount > 0)
            {
                autoShook = true;
                break;
            }
        }

        Assert.True(autoShook, "Expected autoShakeCleanEnabled harvester to self-clean via ExecuteShakeClean.");
    }

    [Fact]
    public void MultiPillarCoupling_VoxelWorldAtmosphericWeatherUnifiedFieldAndCausalFluxBus_EmitAndSample()
    {
        var engine = new TriboelectricDustHarvesterEngine();
        var world = new VoxelWorld();
        var weather = new AtmosphericWeatherEngine(16, 8, 16);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 posA = new(16.5f, 40.5f, 16.5f);
        Vector3 posB = new(64.5f, 40.5f, 16.5f);

        // Populate silica/quartz strata around A (boosts tribo affinity) and standard limestone around B
        PopulateNeighborhood(world, posA, MaterialId.RockQuartzite, fillTempK: 294, moisture01: 0.12f, siltLevel03: 1);
        PopulateNeighborhood(world, posB, MaterialId.RockLimestone, fillTempK: 294, moisture01: 0.12f, siltLevel03: 0);

        // Configure AtmosphericWeatherEngine pressure gradient + wind at posA's weather cell
        weather.InitializeAtmosphere(296.0f, 1005.0f, 0.22f);
        weather.InjectLowPressureFront(centerX: 9, centerZ: 9, pressureDropHPa: 18.0f, moistureBoost: 0.0f);
        for (int s = 0; s < 30; s++)
        {
            weather.StepSimulation();
        }

        engine.SetGlobalWindVelocity(new Vector3(14.0f, 0.0f, 0.0f));
        engine.SetAmbientDustLoadMgM3(140.0f);

        uint idA = engine.RegisterHarvester(posA, gapDistanceM: 0.004f, capacitanceUf: 0.08f);
        uint idB = engine.RegisterHarvester(posB, gapDistanceM: 0.018f, capacitanceUf: 8.0f);

        // Phase 1: Step weather + harvester + unifiedField so A hits Paschen arc and writes to UnifiedPotentialField & CausalFluxBus
        for (ulong t = 1; t <= 120; t++)
        {
            weather.StepSimulationTick(t);
            engine.Step(t, world, weather, unifiedField, fluxBus);
            unifiedField.StepTick(t, world, fluxBus);
        }

        Assert.True(engine.TryGetHarvester(idA, out TriboelectricHarvesterNode nodeA));
        Assert.True(nodeA.ArcDischargeCount >= 1u, "Expected harvester A to arc discharge during Phase 1.");
        Assert.True(nodeA.TriboSeriesAffinity > TriboelectricDustHarvesterEngine.DefaultTriboSeriesAffinity,
            "Expected silica-rich RockQuartzite strata to raise TriboSeriesAffinity.");
        Assert.True(engine.LatestSnapshot.CoupledVoxelsSampled >= 54);

        // CausalFluxBus Emit verification: KineticShockwave + BioElectricSomatic emitted by arc discharge at posA
        float shockAtA = fluxBus.Sample(posA, CausalFluxKind.KineticShockwave, 120UL);
        float bioAtA = fluxBus.Sample(posA, CausalFluxKind.BioElectricSomatic, 120UL);
        Assert.True(shockAtA > 0.0f, "Expected arc discharge to emit KineticShockwave flux.");
        Assert.True(bioAtA > 0.0f, "Expected arc discharge to emit BioElectricSomatic flux.");

        // UnifiedPotentialField coupling verification: arc discharge injected thermal enthalpy / temperature rise at posA
        int ax = (int)MathF.Floor(posA.X);
        int ay = (int)MathF.Floor(posA.Y);
        int az = (int)MathF.Floor(posA.Z);
        Assert.True(unifiedField.TryGetCell(ax, ay, az, out UnifiedCellState cellA));
        Assert.True(cellA.ThermalEnthalpyJ > 0.0f || cellA.TemperatureKelvin > UnifiedCellState.DefaultTemperatureKelvin,
            "Expected arc discharge to deposit thermal enthalpy into UnifiedPotentialField.");

        // Phase 2: CausalFluxBus Sample verification at posB (Thermal convective updraft + HydrologyPressure moisture)
        Assert.True(engine.TryGetHarvester(idB, out TriboelectricHarvesterNode baseB));
        float baseTempB = baseB.AmbientTempK;
        float baseMoistB = baseB.AmbientMoisture01;

        for (ulong t = 121; t <= 150; t++)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(posB, 1.5f, 8.0f, t, CausalFluxKind.Thermal, sourcePillarId: 77));
            fluxBus.Emit(CausalFluxQuantum.Create(posB, 1.0f, 8.0f, t, CausalFluxKind.HydrologyPressure, sourcePillarId: 77));
            engine.Step(t, world, weather, unifiedField, fluxBus);
        }

        Assert.True(engine.TryGetHarvester(idB, out TriboelectricHarvesterNode fluxedB));
        Assert.True(fluxedB.AmbientTempK > baseTempB + 15.0f,
            $"Expected Thermal flux to raise AmbientTempK from {baseTempB} K, got {fluxedB.AmbientTempK} K.");
        Assert.True(fluxedB.LocalWindVelocityMps.Y > 1.0f,
            $"Expected Thermal flux convective updraft to raise vertical wind velocity, got {fluxedB.LocalWindVelocityMps.Y} m/s.");
        Assert.True(fluxedB.AmbientMoisture01 > baseMoistB + 0.15f,
            $"Expected HydrologyPressure flux to raise AmbientMoisture01 from {baseMoistB}, got {fluxedB.AmbientMoisture01}.");
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldWeatherUnifiedFieldFluxBusAndDoubleBufferedSnapshot_ZeroHeapAllocation()
    {
        var engine = new TriboelectricDustHarvesterEngine();
        var world = new VoxelWorld();
        var weather = new AtmosphericWeatherEngine(16, 8, 16);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(8.5f, 24.5f, 8.5f);
        Vector3 p2 = new(24.5f, 24.5f, 8.5f);
        Vector3 p3 = new(40.5f, 24.5f, 24.5f);

        PopulateNeighborhood(world, p1, MaterialId.RockSandstone, fillTempK: 294, moisture01: 0.12f, siltLevel03: 1);
        PopulateNeighborhood(world, p2, MaterialId.SoilSand, fillTempK: 295, moisture01: 0.15f, siltLevel03: 2);
        PopulateNeighborhood(world, p3, MaterialId.RockQuartzite, fillTempK: 293, moisture01: 0.10f, siltLevel03: 0);

        engine.SetGlobalWindVelocity(new Vector3(18.0f, 0.0f, 2.0f));
        engine.SetAmbientDustLoadMgM3(110.0f);

        uint h1 = engine.RegisterHarvester(p1, gapDistanceM: 0.005f, capacitanceUf: 0.15f);
        uint h2 = engine.RegisterHarvester(p2, gapDistanceM: 0.008f, capacitanceUf: 0.40f);
        uint h3 = engine.RegisterHarvester(p3, gapDistanceM: 0.012f, capacitanceUf: 1.20f);

        Span<TriboelectricHarvesterNode> nodeScratch = stackalloc TriboelectricHarvesterNode[TriboelectricDustHarvesterEngine.MaxNodes];

        // Warmup ticks to populate chunks, JIT paths, and snapshot buffers
        for (ulong t = 1; t <= 120; t++)
        {
            if (t % 12 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 0.8f, 6.0f, t, CausalFluxKind.Thermal, sourcePillarId: 15));
            }

            weather.StepSimulationTick(t);
            _ = engine.Step(t, world, weather, unifiedField, fluxBus);
            unifiedField.StepTick(t, world, fluxBus);
            _ = fluxBus.Sample(p1, CausalFluxKind.BioElectricSomatic, t);
            _ = engine.TryGetHarvester(h1, out _);
            _ = engine.SnapshotBuffer.Current;
            _ = engine.CopyNodesTo(nodeScratch);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121; t <= 1120; t++)
        {
            if (t % 12 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 0.8f, 6.0f, t, CausalFluxKind.Thermal, sourcePillarId: 15));
            }

            weather.StepSimulationTick(t);
            TriboelectricHarvesterSnapshotFrame snap = engine.Step(t, world, weather, unifiedField, fluxBus);
            unifiedField.StepTick(t, world, fluxBus);
            float sampledBio = fluxBus.Sample(p1, CausalFluxKind.BioElectricSomatic, t);

            TriboelectricHarvesterSnapshotBuffer doubleBuf = engine.SnapshotBuffer.Current;
            TriboelectricHarvesterSnapshotFrame latest = engine.LatestSnapshot;

            Assert.True(doubleBuf.Initialized);
            Assert.True(doubleBuf.NodeCount == 3);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(latest.MicroTickIndex == t);
            Assert.True(doubleBuf.Summary.MicroTickIndex == t);
            Assert.True(snap.ActiveNodeCount == 3);
            Assert.True(float.IsFinite(sampledBio));
            Assert.True(float.IsFinite(snap.MeanWindSpeedMps));
            Assert.True(float.IsFinite(snap.MeanTriboCurrentMicroAmps));
            Assert.True(float.IsFinite(snap.PeakCapacitorVoltageV));
            Assert.True(float.IsFinite(snap.MeanPaschenBreakdownV));
            Assert.True(float.IsFinite(snap.TotalStoredEnergyJoules));
            Assert.True(float.IsFinite(snap.TotalDischargedEnergyJoules));
            Assert.True(float.IsFinite(snap.MeanDustCake01));

            int copied = engine.CopyNodesTo(nodeScratch);
            Assert.True(copied == 3);

            for (int i = 0; i < copied; i++)
            {
                ref readonly TriboelectricHarvesterNode n = ref nodeScratch[i];
                Assert.True(float.IsFinite(n.CapacitorBankVoltageV));
                Assert.True(float.IsFinite(n.PaschenBreakdownVoltageV));
                Assert.True(float.IsFinite(n.TriboCurrentMicroAmps));
                Assert.True(float.IsFinite(n.StoredEnergyJoules));
                Assert.True(float.IsFinite(n.DustCake01));
                Assert.True(float.IsFinite(n.AmbientTempK));
            }

            Assert.True(engine.TryGetHarvester(h2, out TriboelectricHarvesterNode n2));
            Assert.True(engine.TryGetHarvester(h3, out TriboelectricHarvesterNode n3));
            Assert.True(float.IsFinite(n2.CapacitorCharge01));
            Assert.True(float.IsFinite(n3.LeakageCurrentMicroAmps));
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
