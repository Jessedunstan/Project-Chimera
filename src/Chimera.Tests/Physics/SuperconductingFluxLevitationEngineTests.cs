using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class SuperconductingFluxLevitationEngineTests
{
    private static void PopulateNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId fillMaterial,
        ushort fillTempK)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        Voxel fill = fillMaterial is MaterialId.LiquidWater or MaterialId.LiquidMagma
            ? Voxel.CreateFluid(fillMaterial, fillTempK, fluidDepth: 7)
            : Voxel.CreateSolid(fillMaterial, fillTempK);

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
    public void ComputeCriticalFieldTesla_FollowsParabolicMeissnerCurve_AndGuardsInvalidInputs()
    {
        const float tc = 93.0f;
        const float hc0 = 14.0f;

        float hcAtZero = SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(0.0f, tc, hc0);
        float hcAtQuarter = SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(tc * 0.25f, tc, hc0);
        float hcAtHalf = SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(tc * 0.5f, tc, hc0);
        float hcAtNinetyPct = SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(tc * 0.9f, tc, hc0);
        float hcAtTc = SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(tc, tc, hc0);
        float hcAboveTc = SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(tc + 15.0f, tc, hc0);

        Assert.Equal(hc0, hcAtZero, precision: 4);
        Assert.Equal(hc0 * (1.0f - 0.0625f), hcAtQuarter, precision: 3);
        Assert.Equal(hc0 * 0.75f, hcAtHalf, precision: 3);
        Assert.Equal(hc0 * (1.0f - 0.81f), hcAtNinetyPct, precision: 3);
        Assert.Equal(0.0f, hcAtTc);
        Assert.Equal(0.0f, hcAboveTc);
        Assert.True(hcAtZero > hcAtQuarter && hcAtQuarter > hcAtHalf && hcAtHalf > hcAtNinetyPct && hcAtNinetyPct > 0.0f);

        // Guard invalid / non-finite parameters
        Assert.Equal(0.0f, SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(float.NaN, tc, hc0));
        Assert.Equal(0.0f, SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(40.0f, float.PositiveInfinity, hc0));
        Assert.Equal(0.0f, SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(40.0f, tc, float.NegativeInfinity));
        Assert.Equal(0.0f, SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(40.0f, 0.0f, hc0));
        Assert.Equal(0.0f, SuperconductingFluxLevitationEngine.ComputeCriticalFieldTesla(40.0f, tc, -5.0f));
    }

    [Fact]
    public void FluxPinningSpringDamper_SupportsMeissnerLockedAndPinnedBearing_WithLoadMassSagAndSpinDrag()
    {
        var engine = new SuperconductingFluxLevitationEngine();

        uint lightId = engine.RegisterPad(
            new Vector3(10.5f, 64.5f, 10.5f),
            loadMassKg: 8.0f,
            targetGapMeters: 0.50f,
            appliedFieldTesla: 3.8f,
            initialStatorTempK: 72.0f,
            rotorSpinRadPerSec: 0.0f);

        uint heavyId = engine.RegisterPad(
            new Vector3(20.5f, 64.5f, 10.5f),
            loadMassKg: 90.0f,
            targetGapMeters: 0.50f,
            appliedFieldTesla: 3.8f,
            initialStatorTempK: 72.0f,
            rotorSpinRadPerSec: 35.0f);

        uint driftId = engine.RegisterPad(
            new Vector3(30.5f, 64.5f, 10.5f),
            loadMassKg: 40.0f,
            targetGapMeters: 0.50f,
            appliedFieldTesla: 5.35f, // > 0.85 * H_c(T) (~5.6-5.8 T at 71-72 K) -> CriticalDrift
            initialStatorTempK: 72.0f,
            rotorSpinRadPerSec: 35.0f);

        // NaN/invalid setter guards
        Assert.False(engine.SetLoadMass(lightId, float.NaN));
        Assert.False(engine.SetTargetGap(lightId, float.PositiveInfinity));
        Assert.False(engine.SetAppliedField(lightId, float.NegativeInfinity));
        Assert.False(engine.SetRotorSpin(lightId, float.NaN));
        Assert.False(engine.SetLoadMass(99999u, 10.0f));
        engine.SetGlobalFieldScale(float.NaN);
        Assert.Equal(1.0f, engine.GlobalFieldScale);

        for (ulong t = 1; t <= 240; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetNode(lightId, out SuperconductingLevitationNode light));
        Assert.True(engine.TryGetNode(heavyId, out SuperconductingLevitationNode heavy));
        Assert.True(engine.TryGetNode(driftId, out SuperconductingLevitationNode drift));

        Assert.Equal(SuperconductingLevitationStatus.MeissnerLocked, light.Status);
        Assert.Equal(SuperconductingLevitationStatus.PinnedBearing, heavy.Status);
        Assert.Equal(SuperconductingLevitationStatus.CriticalDrift, drift.Status);
        Assert.True(light.IsSuperconducting);
        Assert.True(heavy.IsSuperconducting);
        Assert.True(light.MeissnerMargin01 > 0.15f);

        // Spring-damper equilibrates heavy load with measurable sag below light pad while staying levitated
        Assert.True(light.LevitationGapMeters > 0.40f && light.LevitationGapMeters < 0.65f);
        Assert.True(heavy.LevitationGapMeters > 0.05f && heavy.LevitationGapMeters < light.LevitationGapMeters,
            $"Expected heavy load sag ({heavy.LevitationGapMeters} m) < light pad gap ({light.LevitationGapMeters} m).");

        // Levitation force matches static weight near equilibrium
        Assert.InRange(heavy.LevitationForceN, heavy.LoadMassKg * 9.81f * 0.85f, heavy.LoadMassKg * 9.81f * 1.15f);
        Assert.True(heavy.PinningStiffnessNPerM > 1000.0f);

        // CriticalDrift incurs far higher magnetic spin drag than stable PinnedBearing
        Assert.True(drift.MagneticDragN > heavy.MagneticDragN);
        Assert.True(heavy.RotorSpinRadPerSec > drift.RotorSpinRadPerSec,
            $"Expected PinnedBearing rotor ({heavy.RotorSpinRadPerSec} rad/s) to preserve spin better than CriticalDrift ({drift.RotorSpinRadPerSec} rad/s).");

        // Increasing load mass dynamically increases sag on subsequent steps
        float prevGap = light.LevitationGapMeters;
        Assert.True(engine.SetLoadMass(lightId, 110.0f));
        for (ulong t = 241; t <= 360; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetNode(lightId, out SuperconductingLevitationNode loaded));
        Assert.Equal(SuperconductingLevitationStatus.PinnedBearing, loaded.Status);
        Assert.True(loaded.LevitationGapMeters > 0.05f && loaded.LevitationGapMeters < prevGap,
            $"Expected gap sag after loading to 110 kg ({loaded.LevitationGapMeters} m < {prevGap} m).");

        // De-energizing drops pad to Offline and collapses levitation
        Assert.True(engine.SetEnergized(lightId, false));
        for (ulong t = 361; t <= 420; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetNode(lightId, out SuperconductingLevitationNode offline));
        Assert.Equal(SuperconductingLevitationStatus.Offline, offline.Status);
        Assert.Equal(0.0f, offline.LevitationForceN);
        Assert.True(offline.LevitationGapMeters < 0.05f);
    }

    [Fact]
    public void TriggerQuench_CausesThermalRunawayHeatSpikeAndCollapse_AndRecoverNodeRestoresMeissnerState()
    {
        var engine = new SuperconductingFluxLevitationEngine();
        var fluxBus = new CausalFluxBus();
        var unifiedField = new UnifiedPotentialField();
        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        Vector3 padPos = new(12.5f, 64.5f, 12.5f);
        uint padId = engine.RegisterPad(
            padPos,
            loadMassKg: 60.0f,
            targetGapMeters: 0.48f,
            appliedFieldTesla: 4.2f, // Safely below H_c(70 K) = 6.07 T so pad starts in PinnedBearing
            initialStatorTempK: 70.0f,
            rotorSpinRadPerSec: 40.0f);

        for (ulong t = 1; t <= 60; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetNode(padId, out SuperconductingLevitationNode preQuench));
        Assert.Equal(SuperconductingLevitationStatus.PinnedBearing, preQuench.Status);
        Assert.True(preQuench.LevitationGapMeters > 0.25f);
        Assert.Equal(0.0f, preQuench.QuenchHeatSpikeKj);

        // Trigger quench thermal runaway
        Assert.True(engine.TriggerQuench(padId, externalHeatSpikeKj: 220.0f));
        Assert.True(engine.TryGetNode(padId, out SuperconductingLevitationNode immediateQuench));
        Assert.Equal(SuperconductingLevitationStatus.Quenched, immediateQuench.Status);
        Assert.Equal(0.0f, immediateQuench.CriticalFieldHcT);
        Assert.True(immediateQuench.StatorTempK >= immediateQuench.CriticalTempTcK + 22.0f);

        for (ulong t = 61; t <= 180; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetNode(padId, out SuperconductingLevitationNode postQuench));
        Assert.Equal(SuperconductingLevitationStatus.Quenched, postQuench.Status);
        Assert.False(postQuench.IsSuperconducting);
        Assert.True(postQuench.QuenchHeatSpikeKj > 200.0f,
            $"Expected stored magnetic + external spike > 200 kJ, got {postQuench.QuenchHeatSpikeKj} kJ.");
        Assert.Equal(0.0f, postQuench.LevitationForceN);
        Assert.True(postQuench.LevitationGapMeters < 0.05f);
        Assert.True(postQuench.RotorSpinRadPerSec < preQuench.RotorSpinRadPerSec * 0.5f,
            "Expected strong eddy braking during quench.");

        // TriggerQuench emitted Thermal into CausalFluxBus and deposited enthalpy in UnifiedPotentialField
        float emittedThermal = fluxBus.Sample(padPos, CausalFluxKind.Thermal, 180UL);
        Assert.True(emittedThermal > 0.0f, "Expected quenched pad to emit Thermal flux.");

        Assert.True(unifiedField.TryGetCell(12, 64, 12, out UnifiedCellState uCell));
        Assert.True(uCell.ThermalEnthalpyJ > 1000.0f,
            $"Expected UnifiedPotentialField cell enthalpy spike from quench, got {uCell.ThermalEnthalpyJ} J.");

        // Vent residual quench thermal cloud before cryo-recharge so stator stabilizes cleanly
        fluxBus.Clear();

        // RecoverNode cryo-recharges pad back into superconducting PinnedBearing
        Assert.True(engine.RecoverNode(padId));
        Assert.True(engine.TryGetNode(padId, out SuperconductingLevitationNode recoveredImmediate));
        Assert.Equal(SuperconductingLevitationStatus.PinnedBearing, recoveredImmediate.Status);
        Assert.Equal(0.0f, recoveredImmediate.QuenchHeatSpikeKj);
        Assert.True(recoveredImmediate.CriticalFieldHcT > 0.0f);
        Assert.True(recoveredImmediate.StatorTempK < recoveredImmediate.CriticalTempTcK);

        for (ulong t = 181; t <= 260; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetNode(padId, out SuperconductingLevitationNode stabilized));
        Assert.Equal(SuperconductingLevitationStatus.PinnedBearing, stabilized.Status);
        Assert.True(stabilized.LevitationGapMeters > 0.25f);
        Assert.True(stabilized.LevitationForceN > 400.0f);

        // Exceeding critical field H_c(T) naturally triggers a Step-detected quench transition and emits KineticShockwave
        Assert.True(engine.SetAppliedField(padId, 9.5f));
        engine.Step(261);
        Assert.True(engine.TryGetNode(padId, out SuperconductingLevitationNode fieldQuenched));
        Assert.Equal(SuperconductingLevitationStatus.Quenched, fieldQuenched.Status);
        float emittedShock = fluxBus.Sample(padPos, CausalFluxKind.KineticShockwave, 261UL);
        Assert.True(emittedShock > 0.0f, "Expected natural H_c(T) quench transition in Step to emit KineticShockwave flux.");
    }

    [Fact]
    public void VoxelWorldCryoBrineUnifiedFieldAndCausalFluxBus_CoupleThermallyMagneticallyAndSeismically()
    {
        var engine = new SuperconductingFluxLevitationEngine();
        var world = new VoxelWorld();
        var cryoPipes = new CryogenicBrinePipeEngine();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 cryoPadPos = new(10.5f, 64.5f, 10.5f);
        Vector3 uncooledPadPos = new(42.5f, 64.5f, 10.5f);
        Vector3 magmaPadPos = new(74.5f, 64.5f, 10.5f);

        // Cryo pad sits in magnetite ore + ice; uncooled control sits in granite; magma pad sits in magma
        PopulateNeighborhood(world, cryoPadPos, MaterialId.OreMagnetite, 265);
        world.SetVoxel(11, 64, 10, Voxel.CreateSolid(MaterialId.SolidIce, 255));
        PopulateNeighborhood(world, uncooledPadPos, MaterialId.RockGranite, 295);
        PopulateNeighborhood(world, magmaPadPos, MaterialId.LiquidMagma, 1320);

        // Register a CryogenicBrinePipeEngine chiller loop within 18m coupling range of cryoPadPos
        uint chillerId = cryoPipes.RegisterPipeNode(new Vector3(12.5f, 64.5f, 10.5f), isChillerNode: true, initialTempK: 252.0f);
        uint returnId = cryoPipes.RegisterPipeNode(new Vector3(14.5f, 64.5f, 10.5f), isChillerNode: false, initialTempK: 255.0f);
        Assert.True(cryoPipes.LinkPipeNodes(chillerId, returnId));
        Assert.True(cryoPipes.LinkPipeNodes(returnId, chillerId));
        cryoPipes.SetChillerTargetTempK(245.0f);

        uint cryoPadId = engine.RegisterPad(cryoPadPos, loadMassKg: 45.0f, targetGapMeters: 0.45f, appliedFieldTesla: 4.0f, initialStatorTempK: 76.0f);
        uint uncooledPadId = engine.RegisterPad(uncooledPadPos, loadMassKg: 45.0f, targetGapMeters: 0.45f, appliedFieldTesla: 4.0f, initialStatorTempK: 76.0f);
        uint magmaPadId = engine.RegisterPad(magmaPadPos, loadMassKg: 45.0f, targetGapMeters: 0.45f, appliedFieldTesla: 4.0f, initialStatorTempK: 76.0f);

        SuperconductingLevitationSnapshotFrame lastSnap = default;
        for (ulong t = 1; t <= 120; t++)
        {
            cryoPipes.Step(t, world, fluxBus, unifiedField);
            lastSnap = engine.Step(t, world, cryoPipes, fluxBus, unifiedField);

            // Emit strong seismic strain wave at uncooledPadPos on ticks 80..95
            if (t >= 80 && t <= 95)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    uncooledPadPos,
                    magnitude: 1.4f,
                    radiusMeters: 6.0f,
                    emittedTick: t,
                    kind: CausalFluxKind.SeismicStrain,
                    sourcePillarId: 5));
            }
        }

        Assert.True(lastSnap.CoupledVoxelsStepped >= 3 * 27);
        Assert.True(lastSnap.CryoPipeNodesCoupled >= 2, $"Expected CryoPipeNodesCoupled >= 2, got {lastSnap.CryoPipeNodesCoupled}");

        Assert.True(engine.TryGetNode(cryoPadId, out SuperconductingLevitationNode cryoPad));
        Assert.True(engine.TryGetNode(uncooledPadId, out SuperconductingLevitationNode uncooledPad));
        Assert.True(engine.TryGetNode(magmaPadId, out SuperconductingLevitationNode magmaPad));

        // Cryo brine pipe coupling delivers stronger cooling and keeps stator cooler than uncooled & magma pads
        Assert.True(cryoPad.CoolingPowerKw > uncooledPad.CoolingPowerKw,
            $"Expected cryo pipe sink to boost cooling ({cryoPad.CoolingPowerKw} kW > {uncooledPad.CoolingPowerKw} kW).");
        Assert.True(cryoPad.StatorTempK < uncooledPad.StatorTempK);
        Assert.True(magmaPad.StatorTempK > uncooledPad.StatorTempK);
        Assert.True(magmaPad.AmbientTempK > 1000.0f);

        // Magnetite neighborhood boosts pinning stiffness vs granite/seismic-perturbed control
        Assert.True(cryoPad.PinningStiffnessNPerM > uncooledPad.PinningStiffnessNPerM);

        // Verify seismic strain flux perturbed uncooledPad into CriticalDrift or heated it above baseline
        float sampledSeismic = fluxBus.Sample(uncooledPadPos, CausalFluxKind.SeismicStrain, 95UL);
        Assert.True(sampledSeismic >= 0.75f);
        Assert.True(uncooledPad.Status == SuperconductingLevitationStatus.CriticalDrift || uncooledPad.StatorTempK > 78.0f);

        // UnifiedPotentialField cells around pads were seeded from VoxelWorld and updated with thermal enthalpy
        Assert.True(unifiedField.TryGetCell(10, 64, 10, out UnifiedCellState cryoCell));
        Assert.Equal((ushort)MaterialId.OreMagnetite, cryoCell.MaterialIdRaw);
        Assert.True(unifiedField.TryGetCell(74, 64, 10, out UnifiedCellState magmaCell));
        Assert.Equal((ushort)MaterialId.LiquidMagma, magmaCell.MaterialIdRaw);
    }

    [Fact]
    public void SteadyState1000Ticks_WithCoupledEnginesAndDoubleBufferedSnapshot_AllocatesZeroBytesAndProducesFiniteTelemetry()
    {
        var engine = new SuperconductingFluxLevitationEngine();
        var world = new VoxelWorld();
        var cryoPipes = new CryogenicBrinePipeEngine();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 pad1Pos = new(10.5f, 64.5f, 10.5f);
        Vector3 pad2Pos = new(22.5f, 64.5f, 10.5f);
        PopulateNeighborhood(world, pad1Pos, MaterialId.OreMagnetite, 270);
        PopulateNeighborhood(world, pad2Pos, MaterialId.RockGranite, 293);

        uint p1 = cryoPipes.RegisterPipeNode(new Vector3(11.5f, 64.5f, 10.5f), isChillerNode: true, initialTempK: 252.0f);
        uint p2 = cryoPipes.RegisterPipeNode(new Vector3(14.5f, 64.5f, 10.5f), isChillerNode: false, initialTempK: 256.0f);
        cryoPipes.LinkPipeNodes(p1, p2);
        cryoPipes.LinkPipeNodes(p2, p1);

        uint id1 = engine.RegisterPad(pad1Pos, loadMassKg: 12.0f, targetGapMeters: 0.45f, appliedFieldTesla: 3.8f, initialStatorTempK: 72.0f, rotorSpinRadPerSec: 0.0f);
        uint id2 = engine.RegisterPad(pad2Pos, loadMassKg: 85.0f, targetGapMeters: 0.40f, appliedFieldTesla: 5.2f, initialStatorTempK: 74.0f, rotorSpinRadPerSec: 25.0f);

        Span<SuperconductingLevitationNode> copyBuf = stackalloc SuperconductingLevitationNode[SuperconductingFluxLevitationEngine.MaxNodes];

        // Warmup 60 ticks so JIT, VoxelWorld chunks, and UnifiedPotentialField chunks are materialized
        for (ulong t = 1; t <= 60; t++)
        {
            _ = cryoPipes.Step(t, world, fluxBus, unifiedField);
            unifiedField.StepTick(t, world, fluxBus);
            _ = engine.Step(t, world, cryoPipes, fluxBus, unifiedField);
            _ = engine.TryGetNode(id1, out _);
            _ = engine.TryGetSnapshot(out _);
            _ = engine.ReadSnapshot();
            _ = engine.SnapshotBuffer.Current;
            _ = engine.CopyNodesTo(copyBuf);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            if ((t % 150UL) == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(pad1Pos, 1.5f, 8.0f, t, CausalFluxKind.Thermal, 3));
                fluxBus.Emit(CausalFluxQuantum.Create(pad2Pos, 0.9f, 8.0f, t, CausalFluxKind.SeismicStrain, 4));
            }

            if (t == 400UL)
            {
                engine.TriggerQuench(id2, 160.0f);
            }
            else if (t == 500UL)
            {
                engine.RecoverNode(id2);
            }

            _ = cryoPipes.Step(t, world, fluxBus, unifiedField);
            unifiedField.StepTick(t, world, fluxBus);
            SuperconductingLevitationSnapshotFrame snap = engine.Step(t, world, cryoPipes, fluxBus, unifiedField);

            Assert.True(engine.TryGetSnapshot(out SuperconductingLevitationSnapshotFrame readback));
            SuperconductingLevitationSnapshotFrame directRead = engine.ReadSnapshot();
            SuperconductingLevitationSnapshotBuffer dblBuf = engine.SnapshotBuffer.Current;

            Assert.True(dblBuf.Initialized);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(readback.MicroTickIndex == t);
            Assert.True(directRead.MicroTickIndex == t);
            Assert.True(dblBuf.NodeCount == 2);

            Assert.True(float.IsFinite(snap.MeanStatorTempK));
            Assert.True(float.IsFinite(snap.MinStatorTempK));
            Assert.True(float.IsFinite(snap.MaxStatorTempK));
            Assert.True(float.IsFinite(snap.MeanLevitationGapM));
            Assert.True(float.IsFinite(snap.TotalLoadMassKg));
            Assert.True(float.IsFinite(snap.TotalLevitationForceN));
            Assert.True(float.IsFinite(snap.TotalMagneticDragN));
            Assert.True(float.IsFinite(snap.MeanCriticalFieldHcT));
            Assert.True(float.IsFinite(snap.TotalQuenchHeatSpikeKj));
            Assert.True(float.IsFinite(snap.TotalCoolingPowerKw));

            int copied = engine.CopyNodesTo(copyBuf);
            Assert.True(copied == 2);
            for (int i = 0; i < copied; i++)
            {
                ref readonly SuperconductingLevitationNode n = ref copyBuf[i];
                Assert.True(float.IsFinite(n.CriticalFieldHcT));
                Assert.True(float.IsFinite(n.StatorTempK));
                Assert.True(float.IsFinite(n.LevitationGapMeters));
                Assert.True(float.IsFinite(n.VerticalVelocityMps));
                Assert.True(float.IsFinite(n.RotorSpinRadPerSec));
                Assert.True(float.IsFinite(n.PinningStiffnessNPerM));
                Assert.True(float.IsFinite(n.MagneticDragN));
                Assert.True(float.IsFinite(n.LevitationForceN));
                Assert.True(float.IsFinite(n.QuenchHeatSpikeKj));
                Assert.True(float.IsFinite(n.CoolingPowerKw));
                Assert.True(float.IsFinite(n.AmbientTempK));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
