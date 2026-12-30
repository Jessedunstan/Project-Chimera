using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class AstralTideChronometerEngineTests
{
    [Fact]
    public void AnalyticalPhysicsScaling_AndInvalidInputGuards_AreDeterministicAndSafe()
    {
        // 1. Pendulum natural frequency omega0 = sqrt(g / L)
        float expectedOmega = MathF.Sqrt(AstralTideChronometerEngine.GravityMs2 / 1.25f);
        float actualOmega = AstralTideChronometerEngine.ComputePendulumNaturalFrequency(1.25f);
        Assert.Equal(expectedOmega, actualOmega, precision: 5);

        float shortOmega = AstralTideChronometerEngine.ComputePendulumNaturalFrequency(0.45f);
        float longOmega = AstralTideChronometerEngine.ComputePendulumNaturalFrequency(4.00f);
        Assert.True(shortOmega > actualOmega);
        Assert.True(longOmega < actualOmega);

        float nanOmega = AstralTideChronometerEngine.ComputePendulumNaturalFrequency(float.NaN);
        Assert.Equal(expectedOmega, nanOmega, precision: 5);

        float minClampedOmega = AstralTideChronometerEngine.ComputePendulumNaturalFrequency(-10.0f);
        Assert.Equal(shortOmega, minClampedOmega, precision: 5);

        // 2. Celestial tide potential: (0.68 * lunar + 0.32 * solar), tempoScale clamps [0.1, 8.0]
        ulong quarterLunarTick = (ulong)(AstralTideChronometerEngine.LunarPeriodSeconds * 0.25f * 60.0f);
        float pot = AstralTideChronometerEngine.ComputeCelestialTidePotential(
            quarterLunarTick,
            tempoScale: 1.0f,
            out float lunar,
            out float solar,
            out float phaseRad);
        Assert.Equal(1.0f, lunar, precision: 3);
        Assert.Equal(MathF.Sin(MathF.PI * 0.25f), solar, precision: 3);
        Assert.Equal((0.68f * lunar) + (0.32f * solar), pot, precision: 5);
        Assert.InRange(phaseRad, 1.50f, 1.65f);

        float nanTempoPot = AstralTideChronometerEngine.ComputeCelestialTidePotential(
            quarterLunarTick, float.NaN, out _, out _, out _);
        Assert.Equal(pot, nanTempoPot, precision: 5);

        // 3. Harmonic resonance peaks near target swing envelope ~0.35 rad and scales with spring tension
        float peakRes = AstralTideChronometerEngine.ComputeHarmonicResonance(0.35f, 0.0f, 2.8f, 1.0f);
        float offRes = AstralTideChronometerEngine.ComputeHarmonicResonance(1.10f, 0.0f, 2.8f, 1.0f);
        float slackSpringRes = AstralTideChronometerEngine.ComputeHarmonicResonance(0.35f, 0.0f, 2.8f, 0.1f);
        Assert.Equal(1.0f, peakRes, precision: 4);
        Assert.True(peakRes > offRes);
        Assert.True(peakRes > slackSpringRes);
        Assert.Equal(0.0f, AstralTideChronometerEngine.ComputeHarmonicResonance(float.NaN, 0.0f, 2.8f, 1.0f));
        Assert.Equal(0.0f, AstralTideChronometerEngine.ComputeHarmonicResonance(0.35f, float.PositiveInfinity, 2.8f, 1.0f));

        // 4. Sluice aperture thresholds & NaN guards
        float closedAp = AstralTideChronometerEngine.ComputeSluiceAperture(1.0f, 0.5f, 2.0f, out SluiceGateState closedState);
        Assert.Equal(SluiceGateState.Closed, closedState);
        Assert.Equal(0.0f, closedAp);

        float throttledAp = AstralTideChronometerEngine.ComputeSluiceAperture(1.5f, 1.0f, 2.0f, out SluiceGateState throttledState);
        Assert.Equal(SluiceGateState.Throttled, throttledState);
        Assert.InRange(throttledAp, 0.01f, 0.719f);

        float openAp = AstralTideChronometerEngine.ComputeSluiceAperture(2.2f, 1.0f, 2.0f, out SluiceGateState openState);
        Assert.Equal(SluiceGateState.Open, openState);
        Assert.Equal(1.0f, openAp, precision: 5);

        float nanAp = AstralTideChronometerEngine.ComputeSluiceAperture(float.NaN, 1.0f, 2.0f, out SluiceGateState nanState);
        Assert.Equal(SluiceGateState.Closed, nanState);
        Assert.Equal(0.0f, nanAp);

        // 5. Engine registration, mutation, and capacity guards
        var engine = new AstralTideChronometerEngine();
        engine.SetGlobalAstralTempoScale(float.NaN);
        Assert.Equal(1.0f, engine.GlobalAstralTempoScale);
        engine.SetGlobalAstralTempoScale(-5.0f);
        Assert.Equal(0.1f, engine.GlobalAstralTempoScale);
        engine.SetGlobalAstralTempoScale(50.0f);
        Assert.Equal(8.0f, engine.GlobalAstralTempoScale);
        engine.SetGlobalAstralTempoScale(1.0f);

        Assert.Equal(0u, engine.RegisterChronometer(new Vector3(float.NaN, 0.0f, 0.0f)));
        uint id = engine.RegisterChronometer(
            new Vector3(4.0f, 10.0f, 4.0f),
            pendulumLengthMeters: float.NaN,
            springTension01: -3.0f,
            sluiceThresholdMeters: 25.0f);

        Assert.NotEqual(0u, id);
        Assert.True(engine.TryGetNode(id, out AstralTideChronometerNode sanitized));
        Assert.Equal(AstralTideChronometerEngine.DefaultPendulumLengthMeters, sanitized.PendulumLengthMeters);
        Assert.Equal(0.05f, sanitized.SpringTension01, precision: 5);
        Assert.Equal(8.0f, sanitized.SluiceThresholdMeters, precision: 5);

        Assert.False(engine.TryGetNode(0u, out _));
        Assert.False(engine.TryTunePendulum(0u, 1.0f));
        Assert.False(engine.TryTunePendulum(id, float.NaN));
        Assert.False(engine.TryWindEscapement(0u, 0.2f));
        Assert.False(engine.TryWindEscapement(id, float.PositiveInfinity));
        Assert.False(engine.TrySetSluiceThreshold(0u, 2.0f));
        Assert.False(engine.TrySetSluiceThreshold(id, float.NaN));

        for (int i = 1; i < AstralTideChronometerEngine.MaxNodes; i++)
        {
            Assert.NotEqual(0u, engine.RegisterChronometer(new Vector3(i * 3.0f, 10.0f, 0.0f)));
        }
        Assert.Equal(AstralTideChronometerEngine.MaxNodes, engine.NodeCount);
        Assert.Equal(0u, engine.RegisterChronometer(new Vector3(99.0f, 10.0f, 0.0f)));
    }

    [Fact]
    public void PendulumZeroCrossings_SpringUnwindAndWind_AndSeismicEscapementDrift()
    {
        var fluxBus = new CausalFluxBus();
        var engine = new AstralTideChronometerEngine();
        engine.AttachFluxBus(fluxBus);
        engine.SetGlobalAstralTempoScale(4.0f);

        Vector3 pos = new(12.5f, 16.5f, 12.5f);
        uint id = engine.RegisterChronometer(pos, pendulumLengthMeters: 0.65f, springTension01: 0.85f, sluiceThresholdMeters: 4.0f);

        for (ulong t = 1; t <= 240; t++)
        {
            engine.Step(t, voxelWorld: null, fluxBus);
        }

        Assert.True(engine.TryGetNode(id, out AstralTideChronometerNode afterSwing));
        Assert.True(afterSwing.CumulativeTideCycles > 1.0f, "Expected pendulum zero-crossings to advance CumulativeTideCycles.");
        Assert.True(afterSwing.SpringTension01 < 0.85f, "Expected spring tension to unwind across zero-crossings.");

        // Inject strong seismic strain on CausalFluxBus to force EscapementDrift alert
        for (ulong t = 241; t <= 420; t++)
        {
            if ((t % 5UL) == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    pos,
                    magnitude: 20.0f,
                    radiusMeters: 8.0f,
                    emittedTick: t,
                    kind: CausalFluxKind.SeismicStrain,
                    sourcePillarId: 5));
            }
            engine.Step(t, voxelWorld: null, fluxBus);
        }

        Assert.True(engine.TryGetNode(id, out AstralTideChronometerNode drifted));
        Assert.Equal(AstralTideChronometerStatus.EscapementDrift, drifted.Status);
        Assert.True(MathF.Abs(drifted.EscapementDriftSec) >= AstralTideChronometerEngine.DriftAlertSeconds);
        Assert.Equal(1, engine.LatestFrame.EscapementDriftCount);

        // Winding and tuning the pendulum reduces escapement drift and restores spring tension
        float driftBeforeWind = MathF.Abs(drifted.EscapementDriftSec);
        Assert.True(engine.TryWindEscapement(id, 0.35f));
        Assert.True(engine.TryTunePendulum(id, 1.25f));
        Assert.True(engine.TryGetNode(id, out AstralTideChronometerNode recovered));
        Assert.True(recovered.SpringTension01 > drifted.SpringTension01);
        Assert.True(MathF.Abs(recovered.EscapementDriftSec) < driftBeforeWind * 0.1f);
    }

    [Fact]
    public void VoxelWorldHydrologyUnifiedFieldAndCausalFluxBus_CoupleFluidHeadSluiceAndFlux()
    {
        var world = new VoxelWorld();
        var hydro = new DfPressurizedHydrologyEngine(24, 16, 24);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new AstralTideChronometerEngine();

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        Vector3 floodedPos = new(8.5f, 8.5f, 8.5f);
        Vector3 dryPos = new(18.5f, 8.5f, 18.5f);

        // Flood VoxelWorld neighborhood around floodedPos
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -2; dy <= 1; dy++)
                {
                    world.SetVoxel(8 + dx, 8 + dy, 8 + dz, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 7));
                }
            }
        }

        // Open hydro cavern and pressurize cell (8, 8, 8)
        for (int z = 5; z <= 20; z++)
        {
            for (int y = 5; y <= 11; y++)
            {
                for (int x = 5; x <= 20; x++)
                {
                    hydro.SetAir(x, y, z);
                }
            }
        }
        hydro.AddWater(8, 8, 8, 7);
        ref DfPressurizedFluidCell hCell = ref hydro.GetCell(8, 8, 8);
        hCell.PressureHeadKPa = 42.0f;

        // Seed UnifiedPotentialField hydrostatic head at floodedPos
        unifiedField.SetCell(8, 8, 8, new UnifiedCellState
        {
            TemperatureKelvin = 290.0f,
            WaterMassKg = 900.0f,
            HydrostaticHeadMeters = 3.2f,
            MaterialIdRaw = (ushort)MaterialId.LiquidWater,
            Flags = (ushort)(UnifiedCellFlags.Active | UnifiedCellFlags.Fluid | UnifiedCellFlags.Saturated)
        });

        uint floodedId = engine.RegisterChronometer(floodedPos, pendulumLengthMeters: 1.25f, springTension01: 0.90f, sluiceThresholdMeters: 2.0f);
        uint dryId = engine.RegisterChronometer(dryPos, pendulumLengthMeters: 1.25f, springTension01: 0.90f, sluiceThresholdMeters: 5.5f);

        for (ulong t = 1; t <= 60; t++)
        {
            if (t == 10)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    floodedPos,
                    magnitude: 8.0f,
                    radiusMeters: 4.0f,
                    emittedTick: t,
                    kind: CausalFluxKind.HydrologyPressure,
                    sourcePillarId: 3));
            }

            engine.Step(t, world, fluxBus, hydro, 0, 0, 0, unifiedField);
        }

        Assert.True(engine.TryGetNode(floodedId, out AstralTideChronometerNode flooded));
        Assert.True(engine.TryGetNode(dryId, out AstralTideChronometerNode dry));

        Assert.True(flooded.CoupledVoxelsSampled >= 36);
        Assert.True(flooded.MeasuredFluidHeadMeters > 3.0f,
            $"Expected flooded chronometer measured head > 3.0 m, got {flooded.MeasuredFluidHeadMeters} m.");
        Assert.True(flooded.MeasuredFluidHeadMeters > dry.MeasuredFluidHeadMeters + 2.5f);
        Assert.Equal(SluiceGateState.Open, flooded.SluiceState);
        Assert.True(flooded.SluiceAperture01 >= 0.72f);
        Assert.True(flooded.IsFloodSurgeAlert);
        Assert.True(engine.LatestFrame.FloodSurgeCount >= 1);

        // Verify UnifiedPotentialField accumulated fluid relief flux when sluice opened
        Assert.True(unifiedField.TryGetCell(8, 8, 8, out UnifiedCellState postFieldCell));
        Assert.True(postFieldCell.AccumulatedFluidFluxKg > 0.0f,
            "Expected open sluice at flooded chronometer to accumulate fluid relief flux in UnifiedPotentialField.");

        // Verify CausalFluxBus received HydrologyPressure pulse emitted on t % 20 == 0 (tick 60)
        float emittedHydro = fluxBus.Sample(floodedPos, CausalFluxKind.HydrologyPressure, 60UL);
        Assert.True(emittedHydro > 0.0f, "Expected FloodSurge chronometer to emit HydrologyPressure onto CausalFluxBus.");

        var buffer = new AstralTideChronometerSnapshotBuffer();
        engine.CaptureSnapshot(buffer);
        Assert.Equal(2, buffer.NodeCount);
        Assert.Equal(60UL, buffer.Frame.MicroTickIndex);
        Assert.Equal(floodedId, buffer.Nodes[0].NodeId);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytesAndProducesFiniteTelemetry()
    {
        var world = new VoxelWorld();
        var hydro = new DfPressurizedHydrologyEngine(24, 16, 24);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new AstralTideChronometerEngine();
        var snapshotBuffer = new AstralTideChronometerSnapshotBuffer();

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        Vector3 p1 = new(6.5f, 6.5f, 6.5f);
        Vector3 p2 = new(14.5f, 8.5f, 10.5f);
        Vector3 p3 = new(18.5f, 10.5f, 16.5f);

        for (int z = 4; z <= 19; z++)
        {
            for (int y = 4; y <= 11; y++)
            {
                for (int x = 4; x <= 19; x++)
                {
                    hydro.SetAir(x, y, z);
                    if (x <= 10)
                    {
                        hydro.AddWater(x, y, z, 5);
                        world.SetVoxel(x, y, z, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 5));
                    }
                    else
                    {
                        world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockBasalt, 292));
                    }
                }
            }
        }

        uint id1 = engine.RegisterChronometer(p1, 0.55f, 0.90f, 1.8f);
        uint id2 = engine.RegisterChronometer(p2, 1.40f, 0.65f, 2.5f);
        uint id3 = engine.RegisterChronometer(p3, 3.20f, 0.40f, 4.0f);

        // Materialize UnifiedPotentialField chunks during warmup
        unifiedField.AccumulateFluidFlux(6, 6, 6, 0.1f);
        unifiedField.AccumulateFluidFlux(14, 8, 10, 0.1f);
        unifiedField.AccumulateFluidFlux(18, 10, 16, 0.1f);

        for (ulong t = 1; t <= 60; t++)
        {
            hydro.Step(t);
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, fluxBus, hydro, 0, 0, 0, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0xA574A1U;
        for (ulong t = 61; t <= 1060; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 41UL) == 0UL)
            {
                float tempo = (rng & 3U) switch
                {
                    0U => 0.1f,
                    1U => 1.0f,
                    2U => 4.0f,
                    _ => 8.0f
                };
                engine.SetGlobalAstralTempoScale(tempo);
            }

            if ((t % 67UL) == 0UL)
            {
                engine.TryWindEscapement(id2, 0.25f);
                engine.TryTunePendulum(id3, 0.8f + ((rng & 7U) * 0.35f));
            }

            if ((t % 31UL) == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 5.0f, 6.0f, t, CausalFluxKind.HydrologyPressure, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 4.0f, 6.0f, t, CausalFluxKind.SeismicStrain, 1));
            }

            hydro.Step(t);
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, fluxBus, hydro, 0, 0, 0, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);

            ref readonly AstralTideChronometerSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(float.IsFinite(frame.MeanPredictedTideHeadMeters));
            Assert.True(float.IsFinite(frame.MeanMeasuredFluidHeadMeters));
            Assert.True(float.IsFinite(frame.MeanHarmonicResonance01));
            Assert.True(float.IsFinite(frame.MeanEscapementDriftSec));
            Assert.True(float.IsFinite(frame.GlobalAstralPhaseRad));
            Assert.True(float.IsFinite(frame.TotalTideCycles));
            Assert.True(snapshotBuffer.NodeCount == 3);

            for (int n = 0; n < snapshotBuffer.NodeCount; n++)
            {
                ref readonly AstralTideChronometerNode node = ref snapshotBuffer.Nodes[n];
                Assert.True(float.IsFinite(node.PendulumAngleRad));
                Assert.True(float.IsFinite(node.PendulumAngularVelRadPerSec));
                Assert.True(node.SpringTension01 >= 0.0f && node.SpringTension01 <= 1.0f);
                Assert.True(node.HarmonicResonance01 >= 0.0f && node.HarmonicResonance01 <= 1.0f);
                Assert.True(node.SluiceAperture01 >= 0.0f && node.SluiceAperture01 <= 1.0f);
                Assert.True(float.IsFinite(node.PredictedTideHeadMeters));
                Assert.True(float.IsFinite(node.MeasuredFluidHeadMeters));
                Assert.True(float.IsFinite(node.EscapementDriftSec));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(engine.TryGetNode(id1, out _));
    }
}
