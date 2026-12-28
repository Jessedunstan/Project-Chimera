using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class ThermoacousticCryocoolerEngineTests
{
    private static void PopulateNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId fillMaterial,
        ushort fillTempK,
        float moisture01 = 0.25f)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        var sliders = new VoxelSliderVector(
            moisture01: moisture01,
            floraGrowth01: 0.0f,
            aggregateGravel01: 0.0f,
            strain01: 0.0f,
            siltLevel03: 0);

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
    public void AnalyticalHeliumAcousticsAndRottThermodynamics_VerifyScalingAndInvalidInputGuards()
    {
        const float p0 = 2.6e6f;
        const float t0 = 293.15f;

        // Ideal gas density: rho = P / (R_He * T)
        float rho0 = ThermoacousticCryocoolerEngine.ComputeGasDensityKgM3(p0, t0);
        float expectedRho0 = p0 / (2077.1f * t0);
        Assert.InRange(MathF.Abs(rho0 - expectedRho0), 0.0f, 1e-4f);

        float rhoDoubleP = ThermoacousticCryocoolerEngine.ComputeGasDensityKgM3(p0 * 2.0f, t0);
        Assert.InRange(MathF.Abs(rhoDoubleP - (rho0 * 2.0f)), 0.0f, 1e-3f);

        float rhoCold = ThermoacousticCryocoolerEngine.ComputeGasDensityKgM3(p0, 146.575f);
        Assert.True(rhoCold > rho0 * 1.9f);

        // Speed of sound in monatomic helium: c = sqrt(gamma * R_He * T)
        float c0 = ThermoacousticCryocoolerEngine.ComputeSpeedOfSoundMps(t0);
        float expectedC0 = MathF.Sqrt(1.6667f * 2077.1f * t0);
        Assert.InRange(MathF.Abs(c0 - expectedC0), 0.0f, 1e-2f);

        float cQuadTemp = ThermoacousticCryocoolerEngine.ComputeSpeedOfSoundMps(880.0f);
        Assert.True(cQuadTemp > c0 * 1.7f);

        // Acoustic impedance: Z = rho * c / A
        const float area = 0.0045f;
        float z0 = ThermoacousticCryocoolerEngine.ComputeAcousticImpedance(rho0, c0, area);
        Assert.InRange(MathF.Abs(z0 - ((rho0 * c0) / area)), 0.0f, 1.0f);

        float zHalfArea = ThermoacousticCryocoolerEngine.ComputeAcousticImpedance(rho0, c0, area * 0.5f);
        Assert.InRange(MathF.Abs(zHalfArea - (z0 * 2.0f)), 0.0f, 2.0f);

        // Viscous & thermal penetration depths: delta_kappa > delta_nu because Pr_He = 0.67 < 1,
        // and both scale as 1 / sqrt(f)
        ThermoacousticCryocoolerEngine.ComputePenetrationDepthsMeters(
            60.0f, rho0, t0, out float deltaNu60, out float deltaKappa60);
        ThermoacousticCryocoolerEngine.ComputePenetrationDepthsMeters(
            240.0f, rho0, t0, out float deltaNu240, out float deltaKappa240);

        Assert.True(deltaNu60 > 0.0f && deltaKappa60 > deltaNu60);
        Assert.InRange(MathF.Abs((deltaNu60 / deltaNu240) - 2.0f), 0.0f, 1e-3f);
        Assert.InRange(MathF.Abs((deltaKappa60 / deltaKappa240) - 2.0f), 0.0f, 1e-3f);

        // Rott cooling power: traveling-wave Stirling outperforms standing-wave stack at same p1, u1
        float qStirling = ThermoacousticCryocoolerEngine.ComputeRottCoolingPowerWatts(
            180_000.0f, 18.0f, area, 0.14f, 120.0f, 310.0f, ThermoacousticWaveMode.TravelingWaveStirling);
        float qStanding = ThermoacousticCryocoolerEngine.ComputeRottCoolingPowerWatts(
            180_000.0f, 18.0f, area, 1.02f, 120.0f, 310.0f, ThermoacousticWaveMode.StandingWave);
        float qHighLift = ThermoacousticCryocoolerEngine.ComputeRottCoolingPowerWatts(
            180_000.0f, 18.0f, area, 0.14f, 40.0f, 360.0f, ThermoacousticWaveMode.TravelingWaveStirling);

        Assert.True(qStirling > qStanding && qStanding > 0.0f);
        Assert.True(qStirling > qHighLift);
        Assert.Equal(0.0f, ThermoacousticCryocoolerEngine.ComputeRottCoolingPowerWatts(
            0.0f, 18.0f, area, 0.14f, 120.0f, 310.0f, ThermoacousticWaveMode.TravelingWaveStirling));

        // Pulse-tube losses: thermal loss grows with deltaT and shrinks with tube length; viscous loss grows with u1^2
        ThermoacousticCryocoolerEngine.ComputePulseTubeLossesWatts(
            180_000.0f, 18.0f, 60.0f, 1.15f, area, rho0, 70.0f, 310.0f,
            out float thermalLossShort, out float viscousLossLowU);
        ThermoacousticCryocoolerEngine.ComputePulseTubeLossesWatts(
            180_000.0f, 30.0f, 60.0f, 2.30f, area, rho0, 70.0f, 310.0f,
            out float thermalLossLong, out float viscousLossHighU);

        Assert.True(thermalLossShort > thermalLossLong && thermalLossLong > 0.0f);
        Assert.True(viscousLossHighU > viscousLossLowU && viscousLossLowU > 0.0f);

        // Non-finite input guards return finite bounded outputs
        Assert.True(float.IsFinite(ThermoacousticCryocoolerEngine.ComputeGasDensityKgM3(float.NaN, float.PositiveInfinity)));
        Assert.True(float.IsFinite(ThermoacousticCryocoolerEngine.ComputeSpeedOfSoundMps(float.NaN)));
        Assert.True(float.IsFinite(ThermoacousticCryocoolerEngine.ComputeAcousticImpedance(float.NaN, float.NegativeInfinity, float.NaN)));
        ThermoacousticCryocoolerEngine.ComputePenetrationDepthsMeters(float.NaN, float.NaN, float.NaN, out float safeNu, out float safeKappa);
        Assert.True(float.IsFinite(safeNu) && safeNu > 0.0f);
        Assert.True(float.IsFinite(safeKappa) && safeKappa > 0.0f);
        Assert.Equal(0.0f, ThermoacousticCryocoolerEngine.ComputeRottCoolingPowerWatts(
            float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, ThermoacousticWaveMode.TravelingWaveStirling));
        ThermoacousticCryocoolerEngine.ComputePulseTubeLossesWatts(
            float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN,
            out float safeThermalLoss, out float safeViscousLoss);
        Assert.True(float.IsFinite(safeThermalLoss) && float.IsFinite(safeViscousLoss));
    }

    [Fact]
    public void RegistrationSettersAndWaveModes_CoolToCryoLock_AndEnforceMaxNodes()
    {
        var engine = new ThermoacousticCryocoolerEngine();

        uint stirlingId = engine.RegisterCryocooler(
            new Vector3(10.5f, 32.5f, 10.5f),
            axisDirection: Vector3.UnitY,
            targetDriveWatts: 900.0f,
            operatingFrequencyHz: 60.0f,
            waveMode: ThermoacousticWaveMode.TravelingWaveStirling);

        uint standingId = engine.RegisterCryocooler(
            new Vector3(30.5f, 32.5f, 10.5f),
            axisDirection: Vector3.UnitX,
            targetDriveWatts: 900.0f,
            operatingFrequencyHz: 60.0f,
            waveMode: ThermoacousticWaveMode.StandingWave);

        Assert.Equal(1u, stirlingId);
        Assert.Equal(2u, standingId);
        Assert.Equal(2, engine.NodeCount);

        // Invalid node ID guards
        Assert.False(engine.SetNodeDriveWatts(9999u, 500.0f));
        Assert.False(engine.SetNodeFrequencyHz(9999u, 75.0f));
        Assert.False(engine.SetWaveMode(9999u, ThermoacousticWaveMode.StandingWave));
        Assert.False(engine.RecoverNode(9999u));
        Assert.False(engine.TryGetNode(9999u, out _));

        // Drive & frequency updates + wave-mode switch round-trip
        Assert.True(engine.SetNodeFrequencyHz(stirlingId, 58.0f));
        Assert.True(engine.SetNodeFrequencyHz(stirlingId, 60.0f));
        Assert.True(engine.SetWaveMode(standingId, ThermoacousticWaveMode.TravelingWaveStirling));
        Assert.True(engine.SetWaveMode(standingId, ThermoacousticWaveMode.StandingWave));
        Assert.True(engine.SetNodeDriveWatts(stirlingId, 1000.0f));

        for (ulong t = 1; t <= 1080; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetNode(stirlingId, out ThermoacousticCryocoolerNode stirlingNode));
        Assert.True(engine.TryGetNode(standingId, out ThermoacousticCryocoolerNode standingNode));

        Assert.True(stirlingNode.IsCryoLocked,
            $"Expected TravelingWaveStirling node to reach CryoLock (<= {ThermoacousticCryocoolerEngine.CryoLockTempK} K), got {stirlingNode.ColdHeadTempK} K.");
        Assert.Equal(ThermoacousticCryocoolerStatus.CryoLock, stirlingNode.Status);
        Assert.True(stirlingNode.ColdHeadTempK >= ThermoacousticCryocoolerEngine.MinCryoTempK);
        Assert.True(stirlingNode.ColdHeadTempK < standingNode.ColdHeadTempK,
            $"Expected Stirling ({stirlingNode.ColdHeadTempK} K) to cool deeper than StandingWave ({standingNode.ColdHeadTempK} K).");
        Assert.True(stirlingNode.PressureAmplitudePa > 0.0f && stirlingNode.VelocityAmplitudeMps > 0.0f);
        Assert.True(stirlingNode.AcousticSplDb > 100.0f);
        Assert.True(stirlingNode.CarnotEfficiencyRatio > 0.0f);

        // Snapshot readback matches LatestSnapshot
        ThermoacousticCryocoolerSnapshotFrame readSnap = engine.ReadSnapshot();
        Assert.True(engine.TryGetSnapshot(out ThermoacousticCryocoolerSnapshotFrame trySnap));
        Assert.Equal(1080UL, readSnap.MicroTickIndex);
        Assert.Equal(readSnap.MicroTickIndex, trySnap.MicroTickIndex);
        Assert.Equal(engine.LatestSnapshot.CryoLockCount, readSnap.CryoLockCount);
        Assert.True(readSnap.CryoLockCount >= 1);

        // Turning drive to zero sets Offline
        Assert.True(engine.SetNodeDriveWatts(stirlingId, 0.0f));
        engine.Step(1081);
        Assert.True(engine.TryGetNode(stirlingId, out ThermoacousticCryocoolerNode offlineNode));
        Assert.Equal(ThermoacousticCryocoolerStatus.Offline, offlineNode.Status);
        Assert.Equal(0.0f, offlineNode.NetCoolingWatts);

        // MaxNodes capacity enforcement
        for (int i = engine.NodeCount; i < ThermoacousticCryocoolerEngine.MaxNodes; i++)
        {
            uint extraId = engine.RegisterCryocooler(new Vector3(i * 4.0f, 32.0f, 0.0f));
            Assert.NotEqual(0u, extraId);
        }

        Assert.Equal(ThermoacousticCryocoolerEngine.MaxNodes, engine.NodeCount);
        Assert.Equal(0u, engine.RegisterCryocooler(new Vector3(500.0f, 32.0f, 0.0f)));

        engine.Reset();
        Assert.Equal(0, engine.NodeCount);
    }

    [Fact]
    public void OverheatAndSeismicStallFaults_TriggerCleanly_AndRecoverNodeRestoresResonance()
    {
        var engine = new ThermoacousticCryocoolerEngine();
        var fluxBus = new CausalFluxBus();
        var unifiedField = new UnifiedPotentialField();
        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        Vector3 hotPos = new(16.5f, 32.5f, 16.5f);
        Vector3 stallPos = new(64.5f, 32.5f, 16.5f);

        uint hotId = engine.RegisterCryocooler(
            hotPos,
            targetDriveWatts: 1800.0f,
            operatingFrequencyHz: 60.0f,
            waveMode: ThermoacousticWaveMode.TravelingWaveStirling);

        // Detune frequency far from resonance so seismic strain drives gain below stall threshold
        uint stallId = engine.RegisterCryocooler(
            stallPos,
            targetDriveWatts: 750.0f,
            operatingFrequencyHz: 190.0f,
            waveMode: ThermoacousticWaveMode.StandingWave);

        bool sawOverheat = false;
        bool sawStall = false;
        ulong tick = 0;

        for (ulong t = 1; t <= 1200; t++)
        {
            tick = t;
            fluxBus.Emit(CausalFluxQuantum.Create(hotPos, 40.0f, 8.0f, t, CausalFluxKind.Thermal, sourcePillarId: 90));
            fluxBus.Emit(CausalFluxQuantum.Create(stallPos, 16.0f, 8.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 91));

            engine.Step(t, null, fluxBus, unifiedField);

            if (!sawOverheat && engine.TryGetNode(hotId, out ThermoacousticCryocoolerNode hn) && hn.IsOverheated)
            {
                sawOverheat = true;
            }

            if (!sawStall && engine.TryGetNode(stallId, out ThermoacousticCryocoolerNode sn) && sn.Status == ThermoacousticCryocoolerStatus.Stalled)
            {
                sawStall = true;
            }

            if (sawOverheat && sawStall)
            {
                break;
            }
        }

        Assert.True(sawOverheat, "Expected extreme drive + thermal flux to trip PulseTubeOverheat.");
        Assert.True(sawStall, "Expected detuned frequency + high SeismicStrain flux to trip Stalled.");

        // Step a tick after faults to verify enthalpy dump & zero cooling output
        engine.Step(tick + 1, null, fluxBus, unifiedField);
        Assert.True(engine.TryGetNode(hotId, out ThermoacousticCryocoolerNode overheatedNode));
        Assert.Equal(ThermoacousticCryocoolerStatus.PulseTubeOverheat, overheatedNode.Status);
        Assert.Equal(0.0f, overheatedNode.RottCoolingPowerWatts);
        Assert.Equal(0.0f, overheatedNode.NetCoolingWatts);
        Assert.True(fluxBus.Sample(stallPos, CausalFluxKind.KineticShockwave, tick + 1) >= 0.0f);

        // RecoverNode restores nominal temperature and Resonating state
        fluxBus.Clear();
        Assert.True(engine.SetNodeFrequencyHz(stallId, 60.0f));
        Assert.True(engine.RecoverNode(hotId));
        Assert.True(engine.RecoverNode(stallId));

        engine.Step(tick + 2, null, fluxBus, unifiedField);
        Assert.True(engine.TryGetNode(hotId, out ThermoacousticCryocoolerNode recoveredHot));
        Assert.True(engine.TryGetNode(stallId, out ThermoacousticCryocoolerNode recoveredStall));
        Assert.Equal(ThermoacousticCryocoolerStatus.Resonating, recoveredHot.Status);
        Assert.Equal(ThermoacousticCryocoolerStatus.Resonating, recoveredStall.Status);
        Assert.True(recoveredHot.RottCoolingPowerWatts > 0.0f);
    }

    [Fact]
    public void MultiPillarCoupling_VoxelWorldUnifiedFieldAndCausalFluxBus_FreezeWaterAndPropagateFlux()
    {
        var engine = new ThermoacousticCryocoolerEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 waterPos = new(16.5f, 40.5f, 16.5f);
        Vector3 fluxedGranitePos = new(48.5f, 40.5f, 16.5f);
        Vector3 controlGranitePos = new(88.5f, 40.5f, 16.5f);

        PopulateNeighborhood(world, waterPos, MaterialId.LiquidWater, fillTempK: 282, moisture01: 1.0f);
        PopulateNeighborhood(world, fluxedGranitePos, MaterialId.RockGranite, fillTempK: 293, moisture01: 0.2f);
        PopulateNeighborhood(world, controlGranitePos, MaterialId.RockGranite, fillTempK: 293, moisture01: 0.2f);

        uint waterCooler = engine.RegisterCryocooler(waterPos, targetDriveWatts: 1000.0f, operatingFrequencyHz: 60.0f);
        uint fluxedCooler = engine.RegisterCryocooler(fluxedGranitePos, targetDriveWatts: 450.0f, operatingFrequencyHz: 60.0f);
        uint controlCooler = engine.RegisterCryocooler(controlGranitePos, targetDriveWatts: 450.0f, operatingFrequencyHz: 60.0f);

        int totalFrozen = 0;

        for (ulong t = 1; t <= 480; t++)
        {
            if (t % 8 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(fluxedGranitePos, 0.5f, 7.0f, t, CausalFluxKind.Thermal, sourcePillarId: 77));
                fluxBus.Emit(CausalFluxQuantum.Create(fluxedGranitePos, 0.5f, 7.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 77));
            }

            ThermoacousticCryocoolerSnapshotFrame snap = engine.Step(t, world, fluxBus, unifiedField);
            unifiedField.StepTick(t, null, fluxBus);
            totalFrozen += snap.VoxelsFrozenCount;
        }

        Assert.True(totalFrozen > 0, "Expected cryocooler enthalpy extraction to freeze LiquidWater into SolidIce.");

        int iceCells = 0;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (unifiedField.TryGetCell(16 + dx, 40 + dy, 16 + dz, out UnifiedCellState uCell) &&
                        (MaterialId)uCell.MaterialIdRaw == MaterialId.SolidIce)
                    {
                        iceCells++;
                    }
                }
            }
        }
        Assert.True(iceCells > 0, "Expected UnifiedPotentialField neighborhood around water cooler to contain SolidIce.");

        // Verify CausalFluxBus emissions from active water cryocooler
        float emittedThermal = fluxBus.Sample(waterPos, CausalFluxKind.Thermal, 480UL);
        float emittedWave = fluxBus.Sample(waterPos, CausalFluxKind.KineticShockwave, 480UL);
        Assert.True(emittedThermal > 0.0f, "Expected active cryocooler to emit CausalFluxKind.Thermal.");
        Assert.True(emittedWave > 0.0f, "Expected active cryocooler acoustic pressure to emit CausalFluxKind.KineticShockwave.");

        // Verify CausalFluxBus sampling warms/detunes fluxed cooler relative to identical unfluxed control
        Assert.True(engine.TryGetNode(waterCooler, out ThermoacousticCryocoolerNode waterNode));
        Assert.True(engine.TryGetNode(fluxedCooler, out ThermoacousticCryocoolerNode fluxedNode));
        Assert.True(engine.TryGetNode(controlCooler, out ThermoacousticCryocoolerNode controlNode));

        Assert.True(waterNode.ColdHeadTempK < 270.0f);
        Assert.True(fluxedNode.HotHeatExchangerTempK > controlNode.HotHeatExchangerTempK,
            $"Expected Thermal flux at fluxed node ({fluxedNode.HotHeatExchangerTempK} K) > control ({controlNode.HotHeatExchangerTempK} K).");
        Assert.True(fluxedNode.ColdHeadTempK > controlNode.ColdHeadTempK,
            $"Expected Thermal + SeismicStrain flux to elevate cold head ({fluxedNode.ColdHeadTempK} K) above control ({controlNode.ColdHeadTempK} K).");
        Assert.True(engine.LatestSnapshot.CoupledVoxelsStepped >= 81);
    }

    [Fact]
    public void DirectVoxelWorldCouplingWithoutUnifiedField_FreezesWaterConservatively()
    {
        var engine = new ThermoacousticCryocoolerEngine();
        var world = new VoxelWorld();
        Vector3 pos = new(24.5f, 36.5f, 24.5f);
        PopulateNeighborhood(world, pos, MaterialId.LiquidWater, fillTempK: 276, moisture01: 1.0f);

        engine.RegisterCryocooler(pos, targetDriveWatts: 1100.0f, operatingFrequencyHz: 60.0f);

        int frozen = 0;
        for (ulong t = 1; t <= 420; t++)
        {
            frozen += engine.Step(t, world, fluxBus: null, unifiedField: null).VoxelsFrozenCount;
        }

        Assert.True(frozen > 0, "Expected direct VoxelWorld coupling to commit SolidIce phase transitions.");
        int worldIce = 0;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (world.GetVoxel(24 + dx, 36 + dy, 24 + dz).Material == MaterialId.SolidIce)
                    {
                        worldIce++;
                    }
                }
            }
        }
        Assert.True(worldIce > 0);
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldUnifiedFieldFluxBusAndDoubleBufferedSnapshot_ZeroHeapAllocation()
    {
        var engine = new ThermoacousticCryocoolerEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(8.5f, 24.5f, 8.5f);
        Vector3 p2 = new(24.5f, 24.5f, 8.5f);
        Vector3 p3 = new(40.5f, 24.5f, 24.5f);

        PopulateNeighborhood(world, p1, MaterialId.LiquidWater, fillTempK: 285, moisture01: 1.0f);
        PopulateNeighborhood(world, p2, MaterialId.RockGranite, fillTempK: 292, moisture01: 0.25f);
        PopulateNeighborhood(world, p3, MaterialId.None, fillTempK: 290, moisture01: 0.40f);

        uint id1 = engine.RegisterCryocooler(p1, targetDriveWatts: 950.0f, waveMode: ThermoacousticWaveMode.TravelingWaveStirling);
        uint id2 = engine.RegisterCryocooler(p2, targetDriveWatts: 800.0f, waveMode: ThermoacousticWaveMode.StandingWave);
        uint id3 = engine.RegisterCryocooler(p3, targetDriveWatts: 700.0f, waveMode: ThermoacousticWaveMode.TravelingWaveStirling);

        Span<ThermoacousticCryocoolerNode> scratch = stackalloc ThermoacousticCryocoolerNode[ThermoacousticCryocoolerEngine.MaxNodes];

        // Warmup ticks to populate chunks, JIT paths, and double-buffered snapshots
        for (ulong t = 1; t <= 120; t++)
        {
            if (t % 10 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 1.5f, 5.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 14));
            }

            _ = engine.Step(t, world, fluxBus, unifiedField);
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
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 1.5f, 5.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 14));
            }

            ThermoacousticCryocoolerSnapshotFrame snap = engine.Step(t, world, fluxBus, unifiedField);
            unifiedField.StepTick(t, world, fluxBus);
            float sampledFlux = fluxBus.Sample(p1, CausalFluxKind.Thermal, t);

            ThermoacousticCryocoolerSnapshotFrame readback = engine.ReadSnapshot();
            Assert.True(engine.TryGetSnapshot(out ThermoacousticCryocoolerSnapshotFrame tryFrame));
            ThermoacousticCryocoolerSnapshotBuffer doubleBuf = engine.SnapshotBuffer.Current;

            Assert.True(doubleBuf.Initialized);
            Assert.True(doubleBuf.NodeCount == 3);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(readback.MicroTickIndex == t);
            Assert.True(tryFrame.MicroTickIndex == t);
            Assert.True(snap.ActiveNodeCount == 3);
            Assert.True(float.IsFinite(sampledFlux));
            Assert.True(float.IsFinite(snap.MeanColdHeadTempK));
            Assert.True(float.IsFinite(snap.MinColdHeadTempK));
            Assert.True(float.IsFinite(snap.MeanHotHxTempK));
            Assert.True(float.IsFinite(snap.TotalRottCoolingKw));
            Assert.True(float.IsFinite(snap.TotalLossesKw));
            Assert.True(float.IsFinite(snap.MeanAcousticImpedance));
            Assert.True(float.IsFinite(snap.MeanPressureAmplitudeKpa));

            int copied = engine.CopyNodesTo(scratch);
            Assert.True(copied == 3);

            for (int i = 0; i < copied; i++)
            {
                ref readonly ThermoacousticCryocoolerNode n = ref scratch[i];
                Assert.True(float.IsFinite(n.ColdHeadTempK));
                Assert.True(float.IsFinite(n.HotHeatExchangerTempK));
                Assert.True(float.IsFinite(n.RottCoolingPowerWatts));
                Assert.True(float.IsFinite(n.NetCoolingWatts));
                Assert.True(float.IsFinite(n.AcousticImpedance));
                Assert.True(float.IsFinite(n.LinearPistonDispMm));
            }

            Assert.True(engine.TryGetNode(id2, out ThermoacousticCryocoolerNode n2));
            Assert.True(engine.TryGetNode(id3, out ThermoacousticCryocoolerNode n3));
            Assert.True(float.IsFinite(n2.StandingWavePhaseRad));
            Assert.True(float.IsFinite(n3.CarnotEfficiencyRatio));
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
