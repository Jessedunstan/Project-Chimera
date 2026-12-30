using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class RunicLeylineAccumulatorEngineTests
{
    private static void PopulateNeighborhood(VoxelWorld world, Vector3 pos, MaterialId material, ushort tempK)
    {
        int cx = (int)MathF.Floor(pos.X);
        int cy = (int)MathF.Floor(pos.Y);
        int cz = (int)MathF.Floor(pos.Z);
        Voxel v = Voxel.CreateSolid(material, tempK);

        for (int dy = -2; dy <= 0; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, v);
                }
            }
        }
    }

    [Fact]
    public void AnalyticalPhysicsScaling_AndInvalidInputGuards_AreDeterministicAndSafe()
    {
        // 1. Earth-vein seepage scales monotonically with depth, conductivity, strain, moisture, and pylon rig gain
        float baseSeep = RunicLeylineAccumulatorEngine.ComputeEarthVeinSeepageRate(
            depthElevationMeters: 0.0f,
            veinConductivity: 1.0f,
            crustalStrainEnergy: 0.0f,
            moisture01: 0.0f,
            RunicLeylineReservoirRig.EarthVeinPylon);

        float deepSeep = RunicLeylineAccumulatorEngine.ComputeEarthVeinSeepageRate(
            depthElevationMeters: -60.0f,
            veinConductivity: 1.0f,
            crustalStrainEnergy: 0.0f,
            moisture01: 0.0f,
            RunicLeylineReservoirRig.EarthVeinPylon);

        float conductiveSeep = RunicLeylineAccumulatorEngine.ComputeEarthVeinSeepageRate(
            depthElevationMeters: 0.0f,
            veinConductivity: 2.5f,
            crustalStrainEnergy: 0.0f,
            moisture01: 0.0f,
            RunicLeylineReservoirRig.EarthVeinPylon);

        float strainedMoistSeep = RunicLeylineAccumulatorEngine.ComputeEarthVeinSeepageRate(
            depthElevationMeters: 0.0f,
            veinConductivity: 1.0f,
            crustalStrainEnergy: 3.0f,
            moisture01: 0.8f,
            RunicLeylineReservoirRig.EarthVeinPylon);

        float bellSeep = RunicLeylineAccumulatorEngine.ComputeEarthVeinSeepageRate(
            depthElevationMeters: 0.0f,
            veinConductivity: 1.0f,
            crustalStrainEnergy: 0.0f,
            moisture01: 0.0f,
            RunicLeylineReservoirRig.SurgeDischargeBell);

        Assert.True(deepSeep > baseSeep);
        Assert.True(conductiveSeep > baseSeep);
        Assert.True(strainedMoistSeep > baseSeep);
        Assert.True(baseSeep > bellSeep);

        // NaN / Inf fallbacks on seepage rate
        float nanSeep = RunicLeylineAccumulatorEngine.ComputeEarthVeinSeepageRate(
            float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.NaN, RunicLeylineReservoirRig.EarthVeinPylon);
        Assert.True(float.IsFinite(nanSeep) && nanSeep > 0.0f);
        Assert.Equal(baseSeep, nanSeep, precision: 4);

        // 2. Crystal saturation curve matches analytical tanh saturation and guards negative/NaN/zero capacity
        float halfCap = RunicLeylineAccumulatorEngine.ComputeCrystalSaturationCurve(60.0f, 120.0f);
        float expectedHalf = MathF.Tanh(1.65f * 0.5f) / MathF.Tanh(1.65f);
        Assert.Equal(expectedHalf, halfCap, precision: 5);
        Assert.Equal(1.0f, RunicLeylineAccumulatorEngine.ComputeCrystalSaturationCurve(120.0f, 120.0f), precision: 5);
        Assert.Equal(0.0f, RunicLeylineAccumulatorEngine.ComputeCrystalSaturationCurve(-10.0f, 120.0f));
        Assert.Equal(0.0f, RunicLeylineAccumulatorEngine.ComputeCrystalSaturationCurve(float.NaN, 120.0f));
        Assert.Equal(0.0f, RunicLeylineAccumulatorEngine.ComputeCrystalSaturationCurve(50.0f, 0.0f));
        Assert.Equal(0.0f, RunicLeylineAccumulatorEngine.ComputeCrystalSaturationCurve(50.0f, float.NaN));

        // 3. Crystal leak loss scales quadratically with fill and rises with temperature & moisture
        float lowLeak = RunicLeylineAccumulatorEngine.ComputeCrystalLeakLossRate(30.0f, 120.0f, 288.15f, 0.0f);
        float highLeak = RunicLeylineAccumulatorEngine.ComputeCrystalLeakLossRate(90.0f, 120.0f, 288.15f, 0.0f);
        float hotWetLeak = RunicLeylineAccumulatorEngine.ComputeCrystalLeakLossRate(90.0f, 120.0f, 420.0f, 0.9f);
        Assert.True(highLeak > lowLeak * 4.0f);
        Assert.True(hotWetLeak > highLeak);
        Assert.Equal(0.0f, RunicLeylineAccumulatorEngine.ComputeCrystalLeakLossRate(-5.0f, 120.0f, 300.0f, 0.5f));
        Assert.Equal(0.0f, RunicLeylineAccumulatorEngine.ComputeCrystalLeakLossRate(float.NaN, 120.0f, float.NaN, float.NaN));

        // 4. Surge discharge and overflow thresholds & NaN guards
        RunicLeylineAccumulatorEngine.ComputeSurgeDischargeAndOverflow(
            20.0f, 120.0f, 0.85f, 0.0f, false, RunicLeylineReservoirRig.EarthVeinPylon,
            out float quietDischarge, out float quietOverflow);
        Assert.Equal(0.0f, quietDischarge);
        Assert.Equal(0.0f, quietOverflow);

        RunicLeylineAccumulatorEngine.ComputeSurgeDischargeAndOverflow(
            108.0f, 120.0f, 0.85f, 0.75f, false, RunicLeylineReservoirRig.SurgeDischargeBell,
            out float bellDischarge, out float bellOverflow);
        RunicLeylineAccumulatorEngine.ComputeSurgeDischargeAndOverflow(
            108.0f, 120.0f, 0.85f, 0.75f, false, RunicLeylineReservoirRig.EarthVeinPylon,
            out float pylonDischarge, out _);
        Assert.True(bellDischarge > pylonDischarge && pylonDischarge > 0.0f);
        Assert.Equal(0.0f, bellOverflow);

        RunicLeylineAccumulatorEngine.ComputeSurgeDischargeAndOverflow(
            145.0f, 120.0f, 0.85f, 0.80f, false, RunicLeylineReservoirRig.SurgeDischargeBell,
            out float overDischarge, out float overVent);
        Assert.True(overDischarge > 0.0f);
        Assert.True(overVent > 6.5f);

        RunicLeylineAccumulatorEngine.ComputeSurgeDischargeAndOverflow(
            float.NaN, float.NegativeInfinity, float.NaN, float.NaN, true, RunicLeylineReservoirRig.EarthVeinPylon,
            out float nanDischarge, out float nanOverflow);
        Assert.Equal(0.0f, nanDischarge);
        Assert.Equal(0.0f, nanOverflow);

        // 5. Engine registration, invalid-input guards & capacity limit
        var engine = new RunicLeylineAccumulatorEngine();
        engine.SetGlobalSeepageScale(float.NaN);
        Assert.Equal(1.0f, engine.GlobalSeepageScale);
        engine.SetGlobalSeepageScale(-3.0f);
        Assert.Equal(0.0f, engine.GlobalSeepageScale);
        engine.SetGlobalSeepageScale(12.0f);
        Assert.Equal(4.0f, engine.GlobalSeepageScale);
        engine.SetGlobalSeepageScale(1.0f);

        uint id = engine.RegisterAccumulator(
            new Vector3(5.0f, -12.0f, 8.0f),
            veinDirection: Vector3.Zero,
            maxCapacityAether: float.NaN,
            surgeTriggerRatio: 5.0f,
            rigMode: RunicLeylineReservoirRig.SurgeDischargeBell);

        Assert.NotEqual(0u, id);
        Assert.True(engine.TryGetNode(id, out RunicLeylineAccumulatorNode node));
        Assert.Equal(Vector3.UnitX, node.VeinDirection);
        Assert.Equal(RunicLeylineAccumulatorEngine.DefaultMaxCapacityAether, node.MaxCapacityAether);
        Assert.Equal(0.98f, node.SurgeTriggerRatio, precision: 5);

        Assert.False(engine.TryGetNode(0u, out _));
        Assert.False(engine.TryTriggerDischarge(0u));
        Assert.False(engine.TrySetSurgeTriggerRatio(id, float.NaN));
        Assert.False(engine.TrySetSurgeTriggerRatio(999u, 0.7f));
        Assert.False(engine.TrySetRigMode(999u, RunicLeylineReservoirRig.EarthVeinPylon));
        Assert.True(engine.TrySetSurgeTriggerRatio(id, 0.10f));
        Assert.True(engine.TryGetNode(id, out RunicLeylineAccumulatorNode clampedNode));
        Assert.Equal(0.35f, clampedNode.SurgeTriggerRatio, precision: 5);

        for (int i = 1; i < RunicLeylineAccumulatorEngine.MaxNodes; i++)
        {
            Assert.NotEqual(0u, engine.RegisterAccumulator(new Vector3(i * 4.0f, 0.0f, 0.0f), Vector3.UnitZ));
        }
        Assert.Equal(RunicLeylineAccumulatorEngine.MaxNodes, engine.NodeCount);
        Assert.Equal(0u, engine.RegisterAccumulator(new Vector3(99.0f, 0.0f, 0.0f), Vector3.UnitX));
    }

    [Fact]
    public void Step_AccumulatesAether_RingsAutomaticAndManualSurges_AndVentsOverflow()
    {
        var engine = new RunicLeylineAccumulatorEngine();
        uint bellId = engine.RegisterAccumulator(
            new Vector3(10.0f, -40.0f, 10.0f),
            Vector3.UnitX,
            maxCapacityAether: 25.0f,
            surgeTriggerRatio: 0.70f,
            rigMode: RunicLeylineReservoirRig.SurgeDischargeBell);

        uint manualId = engine.RegisterAccumulator(
            new Vector3(30.0f, -20.0f, 10.0f),
            Vector3.UnitZ,
            maxCapacityAether: 60.0f,
            surgeTriggerRatio: 0.95f,
            rigMode: RunicLeylineReservoirRig.EarthVeinPylon);

        // Initial ticks charge up both reservoirs
        for (ulong t = 1; t <= 45; t++)
        {
            engine.Step(t, voxelWorld: null);
        }

        Assert.True(engine.TryGetNode(bellId, out RunicLeylineAccumulatorNode chargingBell));
        Assert.True(engine.TryGetNode(manualId, out RunicLeylineAccumulatorNode chargingManual));
        Assert.True(chargingBell.StoredAether > 5.0f);
        Assert.True(chargingManual.StoredAether > 5.0f);
        Assert.Equal(RunicLeylineAccumulatorStatus.EarthVeinSeeping, chargingManual.Status);

        // Trigger manual discharge on manualId before it hits 0.95 trigger
        Assert.True(engine.TryTriggerDischarge(manualId));
        engine.Step(46UL, voxelWorld: null);
        Assert.True(engine.TryGetNode(manualId, out RunicLeylineAccumulatorNode manualDischarging));
        Assert.Equal(RunicLeylineAccumulatorStatus.SurgeDischarging, manualDischarging.Status);
        Assert.True(manualDischarging.SurgeDischargeRate > 0.0f);

        // Continue stepping until bellId crosses 0.70 trigger and discharges automatically
        bool observedBellAutoSurge = false;
        for (ulong t = 47; t <= 240; t++)
        {
            engine.Step(t, voxelWorld: null);
            if (engine.TryGetNode(bellId, out RunicLeylineAccumulatorNode b) && b.IsDischarging)
            {
                observedBellAutoSurge = true;
            }
        }
        Assert.True(observedBellAutoSurge, "Expected bell accumulator to enter SurgeDischarging automatically.");

        // Force overflow venting with high seepage scale and clamped 0.98 trigger on small crystal
        var overflowEngine = new RunicLeylineAccumulatorEngine();
        overflowEngine.SetGlobalSeepageScale(4.0f);
        uint overId = overflowEngine.RegisterAccumulator(
            new Vector3(0.0f, -120.0f, 0.0f),
            Vector3.UnitX,
            maxCapacityAether: 20.0f,
            surgeTriggerRatio: 0.98f,
            rigMode: RunicLeylineReservoirRig.EarthVeinPylon);

        bool observedOverflow = false;
        for (ulong t = 1; t <= 120; t++)
        {
            overflowEngine.Step(t, voxelWorld: null);
            if (overflowEngine.TryGetNode(overId, out RunicLeylineAccumulatorNode ov) && ov.IsOverflowVenting)
            {
                observedOverflow = true;
                Assert.True(ov.ManaOverflowVentRate > 0.0f);
                Assert.True(overflowEngine.LatestFrame.OverflowVentingCount >= 1);
                break;
            }
        }
        Assert.True(observedOverflow, "Expected high-seepage reservoir to exceed OverflowHeadroomRatio and vent.");

        var buffer = new RunicLeylineAccumulatorSnapshotBuffer();
        overflowEngine.CaptureSnapshot(buffer);
        Assert.Equal(1, buffer.NodeCount);
        Assert.Equal(overflowEngine.LatestFrame.MicroTickIndex, buffer.Frame.MicroTickIndex);
        Assert.Equal(overId, buffer.Nodes[0].NodeId);
    }

    [Fact]
    public void VoxelWorldUnifiedFieldAndCausalFluxBus_CoupleConductivityStrainThermalAndFluxPulses()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new RunicLeylineAccumulatorEngine();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);
        engine.SetGlobalSeepageScale(3.5f);

        Vector3 gemPos = new(10.5f, 10.5f, 10.5f);
        Vector3 sandPos = new(40.5f, 10.5f, 10.5f);

        // GemDiamond vein neighborhood (2.65 conductivity) vs RockSandstone (0.95 conductivity)
        PopulateNeighborhood(world, gemPos, MaterialId.GemDiamond, 310);
        PopulateNeighborhood(world, sandPos, MaterialId.RockSandstone, 288);

        // Seed moisture, elastic stress, and crustal wave amplitude at gemPos
        unifiedField.SetCell(10, 10, 10, new UnifiedCellState
        {
            TemperatureKelvin = 310.0f,
            WaterMassKg = 140.0f,
            ElasticStressPa = 120_000.0f,
            MaterialIdRaw = (ushort)MaterialId.GemDiamond,
            Flags = (ushort)(UnifiedCellFlags.Active | UnifiedCellFlags.Solid)
        });
        unifiedField.SetCrustalCell(10, 10, new CrustalProjectionCell
        {
            WaveAmplitude = 2.4f,
            ShearStressPa = 80_000.0f
        });

        uint gemId = engine.RegisterAccumulator(
            gemPos,
            Vector3.UnitX,
            maxCapacityAether: 22.0f,
            surgeTriggerRatio: 0.70f,
            rigMode: RunicLeylineReservoirRig.SurgeDischargeBell);

        uint sandId = engine.RegisterAccumulator(
            sandPos,
            Vector3.UnitX,
            maxCapacityAether: 120.0f,
            surgeTriggerRatio: 0.90f,
            rigMode: RunicLeylineReservoirRig.EarthVeinPylon);

        // Inject external SeismicStrain and Thermal flux at gemPos
        for (ulong t = 1; t <= 180; t++)
        {
            if (t <= 40 && (t % 5UL) == 1UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    gemPos,
                    magnitude: 4.5f,
                    radiusMeters: 6.0f,
                    emittedTick: t,
                    kind: CausalFluxKind.SeismicStrain,
                    sourcePillarId: 1));
                fluxBus.Emit(CausalFluxQuantum.Create(
                    gemPos,
                    magnitude: 3.0f,
                    radiusMeters: 6.0f,
                    emittedTick: t,
                    kind: CausalFluxKind.Thermal,
                    sourcePillarId: 1));
            }

            engine.Step(t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetNode(gemId, out RunicLeylineAccumulatorNode gemNode));
        Assert.True(engine.TryGetNode(sandId, out RunicLeylineAccumulatorNode sandNode));

        Assert.True(gemNode.CoupledVoxelsSampled >= 27);
        Assert.True(sandNode.CoupledVoxelsSampled >= 27);
        Assert.True(gemNode.VeinConductivity > sandNode.VeinConductivity * 2.0f,
            $"Expected GemDiamond conductivity ({gemNode.VeinConductivity}) > 2x RockSandstone ({sandNode.VeinConductivity}).");
        Assert.True(gemNode.EarthVeinSeepageRate > sandNode.EarthVeinSeepageRate * 2.0f);
        Assert.True(gemNode.TotalDischargedAether > 0.0f);
        Assert.True(gemNode.VeinTapsActivated > 0, "Expected subterranean vein strain taps in VoxelWorld.");

        // Verify VoxelWorld strain quantum was actually written along VeinDirection
        int tappedStrainSum = 0;
        for (int step = 1; step <= 3; step++)
        {
            for (int dy = -2; dy <= -1; dy++)
            {
                tappedStrainSum += world.GetVoxel(10 + step, 10 + dy, 10).CustomData.StrainQuantum;
            }
        }
        Assert.True(tappedStrainSum > 0, "Expected RunicLeylineAccumulatorEngine to mutate Voxel.CustomData.StrainQuantum.");

        // Verify UnifiedPotentialField received crystal thermal enthalpy and piezo-harmonic stress
        Assert.True(unifiedField.TryGetCell(10, 10, 10, out UnifiedCellState postThermalCell));
        Assert.True(postThermalCell.ThermalEnthalpyJ > 0.0f, "Expected crystal heating to add ThermalEnthalpyJ.");
        Assert.True(unifiedField.TryGetCell(10, 9, 10, out UnifiedCellState postStressCell));
        Assert.True(postStressCell.ElasticStressPa > 0.0f, "Expected surge/overflow to add ElasticStressPa.");

        // Verify CausalFluxBus received seismic/shockwave emissions from gemNode
        float postSeismic = fluxBus.Sample(gemPos + (Vector3.UnitX * 1.5f), CausalFluxKind.SeismicStrain, 180UL);
        float postShock = fluxBus.Sample(gemPos, CausalFluxKind.KineticShockwave, 180UL);
        Assert.True(postSeismic > 0.0f || postShock > 0.0f,
            "Expected surging/overflowing accumulator to emit SeismicStrain or KineticShockwave on CausalFluxBus.");
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytesAndProducesFiniteTelemetry()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new RunicLeylineAccumulatorEngine();
        var snapshotBuffer = new RunicLeylineAccumulatorSnapshotBuffer();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(8.5f, -32.0f, 8.5f);
        Vector3 p2 = new(24.5f, 12.0f, 16.5f);
        Vector3 p3 = new(40.5f, -96.0f, 24.5f);
        Vector3 p4 = new(56.5f, 4.0f, 8.5f);

        PopulateNeighborhood(world, p1, MaterialId.GemRuby, 320);
        PopulateNeighborhood(world, p2, MaterialId.OreMagnetite, 295);
        PopulateNeighborhood(world, p3, MaterialId.RockGranite, 285);
        PopulateNeighborhood(world, p4, MaterialId.RockSandstone, 290);

        uint id1 = engine.RegisterAccumulator(p1, new Vector3(1.0f, 0.0f, 0.0f), 25.0f, 0.65f, RunicLeylineReservoirRig.SurgeDischargeBell);
        uint id2 = engine.RegisterAccumulator(p2, new Vector3(0.0f, 0.0f, 1.0f), 120.0f, 0.85f, RunicLeylineReservoirRig.EarthVeinPylon);
        uint id3 = engine.RegisterAccumulator(p3, new Vector3(-1.0f, 0.0f, 0.0f), 30.0f, 0.98f, RunicLeylineReservoirRig.SurgeDischargeBell);
        uint id4 = engine.RegisterAccumulator(p4, new Vector3(0.0f, 0.0f, -1.0f), 60.0f, 0.50f, RunicLeylineReservoirRig.EarthVeinPylon);

        // Materialize UnifiedPotentialField chunks around node coordinates and tap targets during warmup
        Vector3[] positions = [p1, p2, p3, p4];
        for (int idx = 0; idx < positions.Length; idx++)
        {
            int cx = (int)MathF.Floor(positions[idx].X);
            int cy = (int)MathF.Floor(positions[idx].Y);
            int cz = (int)MathF.Floor(positions[idx].Z);
            unifiedField.AddThermalEnthalpy(cx, cy, cz, 1.0f);
            unifiedField.AddElasticStress(cx, cy - 1, cz, 1.0f);
        }

        for (ulong t = 1; t <= 60; t++)
        {
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x5EED1234U;
        for (ulong t = 61; t <= 1060; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;
            if ((t % 37UL) == 0UL)
            {
                float scale = (rng & 3U) switch
                {
                    0U => 0.0f,
                    1U => 1.0f,
                    2U => 3.5f,
                    _ => 4.0f
                };
                engine.SetGlobalSeepageScale(scale);
            }

            if ((t % 53UL) == 0UL)
            {
                uint targetId = (rng & 1U) == 0U ? id2 : id4;
                engine.TryTriggerDischarge(targetId);
            }

            if ((t % 29UL) == 0UL)
            {
                float mag = 1.0f + ((rng >> 8) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 8.0f, t, CausalFluxKind.SeismicStrain, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(p3, mag * 2.0f, 8.0f, t, CausalFluxKind.Thermal, 2));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);

            ref readonly RunicLeylineAccumulatorSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(float.IsFinite(frame.TotalStoredAether));
            Assert.True(float.IsFinite(frame.TotalSeepageRate));
            Assert.True(float.IsFinite(frame.TotalSurgeDischargeRate));
            Assert.True(float.IsFinite(frame.TotalManaOverflowVentRate));
            Assert.True(float.IsFinite(frame.TotalDischargedAether));
            Assert.True(float.IsFinite(frame.MeanCrystalSaturation01));
            Assert.True(float.IsFinite(frame.MeanCrystalCoreTempK));
            Assert.True(snapshotBuffer.NodeCount == 4);

            for (int n = 0; n < snapshotBuffer.NodeCount; n++)
            {
                ref readonly RunicLeylineAccumulatorNode node = ref snapshotBuffer.Nodes[n];
                Assert.True(float.IsFinite(node.StoredAether) && node.StoredAether >= 0.0f);
                Assert.True(node.CrystalSaturation01 >= 0.0f && node.CrystalSaturation01 <= 1.0f);
                Assert.True(node.BellResonance01 >= 0.0f && node.BellResonance01 <= 1.0f);
                Assert.True(node.CrystalCoreTempK >= RunicLeylineAccumulatorEngine.MinTempK && node.CrystalCoreTempK <= RunicLeylineAccumulatorEngine.MaxTempK);
                Assert.True(float.IsFinite(node.SurgeDischargeRate));
                Assert.True(float.IsFinite(node.ManaOverflowVentRate));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(engine.TryGetNode(id1, out _));
        Assert.True(engine.TryGetNode(id3, out _));
    }
}
