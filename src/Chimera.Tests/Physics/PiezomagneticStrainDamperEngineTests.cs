using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class PiezomagneticStrainDamperEngineTests
{
    private static void BuildGroundedPillar(VoxelWorld world, int x, int yTop, int z, MaterialId material, ushort tempK = 293)
    {
        for (int y = 0; y <= yTop; y++)
        {
            world.SetVoxel(x, y, z, Voxel.CreateSolid(material, tempK));
        }
    }

    private static void PopulateNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId fillMaterial,
        ushort fillTempK)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        Voxel fill = fillMaterial == MaterialId.None
            ? Voxel.Air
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
    public void ComputeVillariFluxDensityTesla_MatchesTanhSaturationLaw_AndGuardsNonFiniteInputs()
    {
        const float dStar = PiezomagneticStrainDamperEngine.NominalVillariCoeffTeslaPerPa;
        const float mu = PiezomagneticStrainDamperEngine.NominalPermeabilityHPerM;
        const float bSat = PiezomagneticStrainDamperEngine.TerfenolSaturationTesla;

        // Zero stress & zero bias field => B = 0, not saturated
        float bZero = PiezomagneticStrainDamperEngine.ComputeVillariFluxDensityTesla(0.0f, 0.0f, dStar, mu, out bool satZero);
        Assert.Equal(0.0f, bZero);
        Assert.False(satZero);

        // Linear regime matches B_sat * tanh((d* * sigma + mu * H) / B_sat)
        const float stress = 2.0e7f;
        const float field = 28000.0f;
        float linear = (dStar * stress) + (mu * field);
        float expected = bSat * MathF.Tanh(linear / bSat);

        float bPos = PiezomagneticStrainDamperEngine.ComputeVillariFluxDensityTesla(stress, field, dStar, mu, out bool satPos);
        Assert.InRange(MathF.Abs(bPos - expected), 0.0f, 1e-5f);
        Assert.False(satPos);

        // Odd symmetry: B(-sigma, -H) == -B(sigma, H)
        float bNeg = PiezomagneticStrainDamperEngine.ComputeVillariFluxDensityTesla(-stress, -field, dStar, mu, out bool satNeg);
        Assert.InRange(MathF.Abs(bNeg + bPos), 0.0f, 1e-5f);
        Assert.False(satNeg);

        // High stress drives asymptotic saturation bounded strictly within [-B_sat, B_sat]
        float bHigh = PiezomagneticStrainDamperEngine.ComputeVillariFluxDensityTesla(2.5e8f, 120000.0f, dStar, mu, out bool satHigh);
        Assert.True(satHigh);
        Assert.InRange(bHigh, 0.96f * bSat, bSat);

        float bHigher = PiezomagneticStrainDamperEngine.ComputeVillariFluxDensityTesla(5.0e8f, 120000.0f, dStar, mu, out bool satHigher);
        Assert.True(satHigher);
        Assert.True(bHigher >= bHigh && bHigher <= bSat);

        // Non-finite inputs fail safe to 0 and non-saturated
        Assert.Equal(0.0f, PiezomagneticStrainDamperEngine.ComputeVillariFluxDensityTesla(float.NaN, field, dStar, mu, out bool satNaN));
        Assert.False(satNaN);
        Assert.Equal(0.0f, PiezomagneticStrainDamperEngine.ComputeVillariFluxDensityTesla(stress, float.PositiveInfinity, dStar, mu, out bool satInf));
        Assert.False(satInf);
        Assert.Equal(0.0f, PiezomagneticStrainDamperEngine.ComputeVillariFluxDensityTesla(stress, field, float.NaN, mu, out _));
        Assert.Equal(0.0f, PiezomagneticStrainDamperEngine.ComputeVillariFluxDensityTesla(stress, field, dStar, float.NegativeInfinity, out _));
    }

    [Fact]
    public void RegistrationSettersAndShuntDamping_AttenuateSeismicPulsesFasterThanOpenCircuit()
    {
        var engine = new PiezomagneticStrainDamperEngine();

        uint closedId = engine.RegisterDamper(
            new Vector3(12.5f, 20.5f, 12.5f),
            shuntResistanceOhms: 1.8f,
            coilInductanceHenries: 0.035f,
            biasFieldAmpPerMeter: 32000.0f,
            isShuntClosed: true);

        uint openId = engine.RegisterDamper(
            new Vector3(36.5f, 20.5f, 12.5f),
            shuntResistanceOhms: 1.8f,
            coilInductanceHenries: 0.035f,
            biasFieldAmpPerMeter: 32000.0f,
            isShuntClosed: false);

        Assert.Equal(1u, closedId);
        Assert.Equal(2u, openId);
        Assert.Equal(2, engine.NodeCount);

        // Setter validation and invalid ID/NaN guards
        Assert.False(engine.SetShuntResistance(closedId, float.NaN));
        Assert.False(engine.SetCoilInductance(closedId, float.PositiveInfinity));
        Assert.False(engine.SetBiasField(closedId, float.NegativeInfinity));
        Assert.False(engine.ApplySeismicPulse(closedId, float.NaN));
        Assert.False(engine.SetShuntResistance(9999u, 2.0f));
        Assert.False(engine.SetShuntClosed(9999u, false));
        Assert.False(engine.ResetNode(9999u));
        Assert.False(engine.TryGetNode(9999u, out _));

        Assert.True(engine.SetShuntResistance(closedId, 2.2f));
        Assert.True(engine.SetCoilInductance(closedId, 0.042f));
        Assert.True(engine.SetBiasField(closedId, 30000.0f));
        Assert.True(engine.SetShuntClosed(openId, true));
        Assert.True(engine.SetShuntClosed(openId, false));

        // Inject identical seismic pulse across both dampers
        Assert.Equal(2, engine.ApplySeismicPulseAll(3.5e7f));

        bool sawEddyOrDamping = false;
        float closedPeakShuntPower = 0.0f;
        float openPeakShuntPower = 0.0f;
        float closedVelSum = 0.0f;
        float openVelSum = 0.0f;

        for (ulong t = 1; t <= 120; t++)
        {
            if (t % 20 == 0)
            {
                engine.ApplySeismicPulseAll(2.2e7f);
            }

            engine.Step(t, voxelVolume: null, enableStructuralScan: false);

            Assert.True(engine.TryGetNode(closedId, out PiezomagneticDamperNode cNode));
            Assert.True(engine.TryGetNode(openId, out PiezomagneticDamperNode oNode));

            if (cNode.Status == PiezomagneticDamperStatus.EddyShunting || cNode.Status == PiezomagneticDamperStatus.Damping)
            {
                sawEddyOrDamping = true;
            }

            if (cNode.ShuntDissipatedPowerW > closedPeakShuntPower) closedPeakShuntPower = cNode.ShuntDissipatedPowerW;
            if (oNode.ShuntDissipatedPowerW > openPeakShuntPower) openPeakShuntPower = oNode.ShuntDissipatedPowerW;
            closedVelSum += MathF.Abs(cNode.PillarVelocityMps);
            openVelSum += MathF.Abs(oNode.PillarVelocityMps);
        }

        Assert.True(sawEddyOrDamping, "Expected seismic pulse to drive closed-shunt damper into Damping or EddyShunting.");
        Assert.True(closedPeakShuntPower > 1.0f, $"Expected closed RL shunt to dissipate > 1 W, got {closedPeakShuntPower} W.");
        Assert.True(closedPeakShuntPower > openPeakShuntPower * 10.0f,
            $"Expected closed shunt dissipation ({closedPeakShuntPower} W) >> open-circuit ({openPeakShuntPower} W).");
        Assert.True(closedVelSum < openVelSum,
            $"Expected closed RL shunt velocity integral ({closedVelSum}) < open-circuit ({openVelSum}).");

        Assert.True(engine.TryGetNode(closedId, out PiezomagneticDamperNode finalClosed));
        Assert.True(engine.TryGetNode(openId, out PiezomagneticDamperNode finalOpen));
        Assert.True(finalClosed.VibrationAttenuation01 > finalOpen.VibrationAttenuation01);

        // Snapshot ReadSnapshot / TryGetSnapshot consistency
        PiezomagneticDamperSnapshotFrame readSnap = engine.ReadSnapshot();
        Assert.True(engine.TryGetSnapshot(out PiezomagneticDamperSnapshotFrame trySnap));
        Assert.Equal(120UL, readSnap.MicroTickIndex);
        Assert.Equal(readSnap.MicroTickIndex, trySnap.MicroTickIndex);
        Assert.Equal(2, readSnap.ActiveNodeCount);

        // MaxNodes capacity enforcement
        for (int i = engine.NodeCount; i < PiezomagneticStrainDamperEngine.MaxNodes; i++)
        {
            uint extraId = engine.RegisterDamper(new Vector3(i * 4.0f, 20.0f, 0.0f));
            Assert.NotEqual(0u, extraId);
        }

        Assert.Equal(PiezomagneticStrainDamperEngine.MaxNodes, engine.NodeCount);
        Assert.Equal(0u, engine.RegisterDamper(new Vector3(500.0f, 20.0f, 0.0f)));

        engine.Reset();
        Assert.Equal(0, engine.NodeCount);
    }

    [Fact]
    public void SaturationAndThermalOverheatHysteresis_DerateVillariCoeff_AndResetRestoresStandby()
    {
        var engine = new PiezomagneticStrainDamperEngine();

        // High bias field + massive stress impulse drives magnetic flux into Villari saturation
        uint satId = engine.RegisterDamper(
            new Vector3(16.5f, 20.5f, 16.5f),
            biasFieldAmpPerMeter: 145000.0f,
            isShuntClosed: true);

        // Elevated initial core temperature above OverheatTempK tests overheat derating & hysteresis
        uint hotId = engine.RegisterDamper(
            new Vector3(48.5f, 20.5f, 16.5f),
            initialTempK: PiezomagneticStrainDamperEngine.OverheatTempK + 8.0f,
            isShuntClosed: true);

        engine.ApplySeismicPulse(satId, 9.0e7f);
        engine.Step(1, voxelVolume: null, enableStructuralScan: false);

        Assert.True(engine.TryGetNode(satId, out PiezomagneticDamperNode satNode));
        Assert.True(engine.TryGetNode(hotId, out PiezomagneticDamperNode hotNode));

        Assert.Equal(PiezomagneticDamperStatus.Saturated, satNode.Status);
        Assert.True(satNode.SaturationRatio01 >= 0.90f);

        Assert.Equal(PiezomagneticDamperStatus.Overheated, hotNode.Status);
        Assert.True(hotNode.VillariCoeffTeslaPerPa < PiezomagneticStrainDamperEngine.NominalVillariCoeffTeslaPerPa * 0.4f,
            $"Expected overheated Villari d* ({hotNode.VillariCoeffTeslaPerPa}) to be severely derated.");

        // ResetNode restores nominal standby state and full Villari coupling
        Assert.True(engine.ResetNode(hotId));
        engine.Step(2, voxelVolume: null, enableStructuralScan: false);
        Assert.True(engine.TryGetNode(hotId, out PiezomagneticDamperNode recoveredHot));
        Assert.Equal(PiezomagneticDamperStatus.Standby, recoveredHot.Status);
        Assert.InRange(recoveredHot.CoreTempK, 280.0f, 310.0f);
        Assert.Equal(PiezomagneticStrainDamperEngine.NominalVillariCoeffTeslaPerPa, recoveredHot.VillariCoeffTeslaPerPa);
    }

    [Fact]
    public void MultiPillarCoupling_VoxelWorldStructuralScannerUnifiedFieldAndCausalFluxBus_CouplesBidirectionally()
    {
        var engine = new PiezomagneticStrainDamperEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        // Grounded magnetite pillar (ferrous ore boosts Villari coupling)
        Vector3 magnetitePillarPos = new(16.5f, 12.5f, 16.5f);
        BuildGroundedPillar(world, 16, 12, 16, MaterialId.OreMagnetite);
        PopulateNeighborhood(world, magnetitePillarPos, MaterialId.OreMagnetite, 293);

        // Ungrounded floating granite block over air void (ungrounded triggers overburden stress + high span ratio)
        Vector3 floatingPos = new(48.5f, 28.5f, 16.5f);
        PopulateNeighborhood(world, floatingPos, MaterialId.RockGranite, 293);

        // Grounded granite control pillar with zero external flux
        Vector3 controlPos = new(88.5f, 12.5f, 16.5f);
        BuildGroundedPillar(world, 88, 12, 16, MaterialId.RockGranite);
        PopulateNeighborhood(world, controlPos, MaterialId.RockGranite, 293);

        // Pre-seed seismic wave velocity & elastic stress in UnifiedPotentialField at magnetite pillar
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    UnifiedCellState stressed = UnifiedCellState.CreateDefault();
                    stressed.MaterialIdRaw = (ushort)MaterialId.OreMagnetite;
                    stressed.Flags = (ushort)(UnifiedCellFlags.Active | UnifiedCellFlags.Solid | UnifiedCellFlags.InitializedFromVoxel);
                    stressed.SeismicWaveVelocity = 4.5f;
                    stressed.ElasticStressPa = 5.0e6f;
                    unifiedField.SetCell(16 + dx, 12 + dy, 16 + dz, in stressed);
                }
            }
        }

        uint magId = engine.RegisterDamper(magnetitePillarPos, shuntResistanceOhms: 1.5f, isShuntClosed: true);
        uint floatId = engine.RegisterDamper(floatingPos, shuntResistanceOhms: 1.5f, isShuntClosed: true);
        uint ctrlId = engine.RegisterDamper(controlPos, shuntResistanceOhms: 1.5f, isShuntClosed: true);

        for (ulong t = 1; t <= 120; t++)
        {
            // Inject non-saturating SeismicStrain + KineticShockwave on CausalFluxBus at magnetite pillar
            if (t % 10 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(magnetitePillarPos, 1.2f, 8.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 55));
                fluxBus.Emit(CausalFluxQuantum.Create(magnetitePillarPos, 0.8f, 8.0f, t, CausalFluxKind.KineticShockwave, sourcePillarId: 55));
            }

            if (t == 10 || t == 40 || t == 80 || t == 118)
            {
                engine.ApplySeismicPulse(magId, 1.5e7f);
            }

            engine.Step(t, world, enableStructuralScan: true, unifiedField, fluxBus);
            unifiedField.StepTick(t, null, fluxBus);
        }

        Assert.True(engine.TryGetNode(magId, out PiezomagneticDamperNode magNode));
        Assert.True(engine.TryGetNode(floatId, out PiezomagneticDamperNode floatNode));
        Assert.True(engine.TryGetNode(ctrlId, out PiezomagneticDamperNode ctrlNode));

        // Grounded vs ungrounded structural integrity classification
        Assert.Equal((byte)1, magNode.IsPillarGrounded);
        Assert.Equal((byte)0, floatNode.IsPillarGrounded);
        Assert.True(floatNode.StructuralSpanRatio > magNode.StructuralSpanRatio,
            $"Expected ungrounded span ratio ({floatNode.StructuralSpanRatio}) > grounded ({magNode.StructuralSpanRatio}).");

        // Ferrous OreMagnetite boosts Villari coupling coefficient above granite control
        Assert.True(magNode.VillariCoeffTeslaPerPa > ctrlNode.VillariCoeffTeslaPerPa,
            $"Expected magnetite ferrous boost d* ({magNode.VillariCoeffTeslaPerPa}) > granite control ({ctrlNode.VillariCoeffTeslaPerPa}).");

        // UnifiedPotentialField elastic stress & seismic wave velocity attenuated around magnetite pillar
        Assert.True(unifiedField.TryGetCell(16, 12, 16, out UnifiedCellState postCell));
        Assert.True(postCell.SeismicWaveVelocity < 4.5f,
            $"Expected damper to attenuate UnifiedPotentialField SeismicWaveVelocity below 4.5, got {postCell.SeismicWaveVelocity}.");
        Assert.True(postCell.ElasticStressPa < 5.0e6f,
            $"Expected damper to attenuate UnifiedPotentialField ElasticStressPa below 5.0e6, got {postCell.ElasticStressPa}.");

        // CausalFluxBus sampling drove higher shunt power & core temperature than unfluxed control
        Assert.True(magNode.ShuntDissipatedPowerW > ctrlNode.ShuntDissipatedPowerW);
        Assert.True(magNode.CoreTempK > ctrlNode.CoreTempK);
        Assert.True(engine.LatestSnapshot.CoupledVoxelsStepped >= 81);
        Assert.Equal(2, engine.LatestSnapshot.GroundedPillarCount);

        // CausalFluxBus Thermal/SeismicStrain emissions from excited damper
        float emittedThermal = fluxBus.Sample(magnetitePillarPos, CausalFluxKind.Thermal, 120UL);
        float emittedStrain = fluxBus.Sample(magnetitePillarPos, CausalFluxKind.SeismicStrain, 120UL);
        Assert.True(emittedThermal > 0.0f || emittedStrain > 0.0f,
            "Expected excited damper to emit Thermal/SeismicStrain feedback onto CausalFluxBus.");
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldStructuralScanUnifiedFieldFluxBusAndDoubleBufferedSnapshot_ZeroHeapAllocation()
    {
        var engine = new PiezomagneticStrainDamperEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(8.5f, 10.5f, 8.5f);
        Vector3 p2 = new(24.5f, 10.5f, 8.5f);
        Vector3 p3 = new(40.5f, 26.5f, 24.5f);

        BuildGroundedPillar(world, 8, 10, 8, MaterialId.OreMagnetite);
        PopulateNeighborhood(world, p1, MaterialId.OreMagnetite, 293);

        BuildGroundedPillar(world, 24, 10, 8, MaterialId.RockGranite);
        PopulateNeighborhood(world, p2, MaterialId.RockGranite, 293);

        // Ungrounded node over air void exercises BFS path in DfStructuralIntegrityScanner during steady-state
        PopulateNeighborhood(world, p3, MaterialId.RockBasalt, 293);

        uint id1 = engine.RegisterDamper(p1, shuntResistanceOhms: 2.0f, isShuntClosed: true);
        uint id2 = engine.RegisterDamper(p2, shuntResistanceOhms: 2.8f, isShuntClosed: true);
        uint id3 = engine.RegisterDamper(p3, shuntResistanceOhms: 1.6f, isShuntClosed: true);

        Span<PiezomagneticDamperNode> scratch = stackalloc PiezomagneticDamperNode[PiezomagneticStrainDamperEngine.MaxNodes];

        // Warmup >= 120 ticks to initialize chunks, ThreadLocal DfStructuralIntegrityScanner buffers, JIT, and snapshots
        for (ulong t = 1; t <= 120; t++)
        {
            if (t % 10 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 2.5f, 6.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 14));
                engine.ApplySeismicPulse(id2, 8.0e6f);
            }

            _ = engine.Step(t, world, enableStructuralScan: true, unifiedField, fluxBus);
            unifiedField.StepTick(t, world, fluxBus);
            _ = fluxBus.Sample(p1, CausalFluxKind.Thermal, t);
            _ = engine.ReadSnapshot();
            _ = engine.TryGetSnapshot(out _);
            _ = engine.TryGetNode(id1, out _);
            _ = engine.SnapshotBuffer.Current;
            _ = engine.CopyNodesTo(scratch);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121; t <= 1120; t++)
        {
            if (t % 10 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 2.5f, 6.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 14));
                engine.ApplySeismicPulse(id2, 8.0e6f);
            }

            PiezomagneticDamperSnapshotFrame snap = engine.Step(t, world, enableStructuralScan: true, unifiedField, fluxBus);
            unifiedField.StepTick(t, world, fluxBus);
            float sampledFlux = fluxBus.Sample(p1, CausalFluxKind.Thermal, t);

            PiezomagneticDamperSnapshotFrame readback = engine.ReadSnapshot();
            Assert.True(engine.TryGetSnapshot(out PiezomagneticDamperSnapshotFrame tryFrame));
            PiezomagneticDamperSnapshotBuffer doubleBuf = engine.SnapshotBuffer.Current;

            Assert.True(doubleBuf.Initialized);
            Assert.True(doubleBuf.NodeCount == 3);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(readback.MicroTickIndex == t);
            Assert.True(tryFrame.MicroTickIndex == t);
            Assert.True(snap.ActiveNodeCount == 3);
            Assert.True(float.IsFinite(sampledFlux));
            Assert.True(float.IsFinite(snap.MeanFluxDensityTesla));
            Assert.True(float.IsFinite(snap.PeakFluxDensityTesla));
            Assert.True(float.IsFinite(snap.PeakAxialStressPa));
            Assert.True(float.IsFinite(snap.TotalShuntPowerW));
            Assert.True(float.IsFinite(snap.TotalEddyHysteresisPowerW));
            Assert.True(float.IsFinite(snap.MeanAttenuation01));
            Assert.True(float.IsFinite(snap.MeanCoreTempK));
            Assert.True(float.IsFinite(snap.MaxCoreTempK));

            int copied = engine.CopyNodesTo(scratch);
            Assert.True(copied == 3);

            for (int i = 0; i < copied; i++)
            {
                ref readonly PiezomagneticDamperNode n = ref scratch[i];
                Assert.True(float.IsFinite(n.MagneticFluxDensityTesla));
                Assert.True(float.IsFinite(n.InducedEmfVolts));
                Assert.True(float.IsFinite(n.ShuntCurrentAmps));
                Assert.True(float.IsFinite(n.ShuntDissipatedPowerW));
                Assert.True(float.IsFinite(n.EddyHysteresisPowerW));
                Assert.True(float.IsFinite(n.CoreTempK));
                Assert.True(float.IsFinite(n.VibrationAttenuation01));
            }

            Assert.True(engine.TryGetNode(id2, out PiezomagneticDamperNode n2));
            Assert.True(engine.TryGetNode(id3, out PiezomagneticDamperNode n3));
            Assert.True(float.IsFinite(n2.StructuralSpanRatio));
            Assert.True(float.IsFinite(n3.PillarDisplacementM));
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
