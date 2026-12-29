using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class SingingQuartzResonatorEngineTests
{
    private static void PopulateStrata5x5x5(VoxelWorld world, Vector3 center, MaterialId material, ushort tempK = 290)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        Voxel voxel = Voxel.CreateSolid(material, tempK);
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, voxel);
                }
            }
        }
    }

    [Fact]
    public void PingResonator_DrivesStrainVoltageAndCharge_ThenDecaysViaQFactorDamping()
    {
        var engine = new SingingQuartzResonatorEngine();
        uint id = engine.RegisterResonator(new Vector3(12.5f, 70.5f, 12.5f), naturalFrequencyHz: 6.0f);
        Assert.NotEqual(0u, id);

        // Input guards
        Assert.False(engine.PingResonator(0u, 50_000.0f));
        Assert.False(engine.PingResonator(id, 0.0f));
        Assert.False(engine.PingResonator(id, -100.0f));
        Assert.False(engine.PingResonator(id, float.NaN));
        Assert.False(engine.SetNaturalFrequency(id, float.NaN));

        // Initial resting state is zero
        Assert.True(engine.TryGetResonator(id, out SingingQuartzResonatorNode restNode));
        Assert.Equal(0.0f, restNode.MechanicalStrain);
        Assert.Equal(0.0f, restNode.OutputVoltageV);
        Assert.Equal(0.0f, restNode.StoredChargeUc);
        Assert.Equal(0.0f, restNode.StoredEnergyJ);

        // Inject mechanical stress impulse
        Assert.True(engine.PingResonator(id, 120_000.0f));

        float peakStrain = 0.0f;
        float peakVoltageV = 0.0f;
        float peakChargeUc = 0.0f;
        float peakEnergyJ = 0.0f;

        for (ulong t = 1; t <= 12; t++)
        {
            engine.Step(t);
            Assert.True(engine.TryGetResonator(id, out SingingQuartzResonatorNode n));
            if (n.MechanicalStrain > peakStrain) peakStrain = n.MechanicalStrain;
            if (n.OutputVoltageV > peakVoltageV) peakVoltageV = n.OutputVoltageV;
            if (n.StoredChargeUc > peakChargeUc) peakChargeUc = n.StoredChargeUc;
            if (n.StoredEnergyJ > peakEnergyJ) peakEnergyJ = n.StoredEnergyJ;
        }

        Assert.True(peakStrain > 0.0f, $"Expected non-zero mechanical strain after ping, got {peakStrain}.");
        Assert.True(peakVoltageV > SingingQuartzResonatorEngine.RectifierDiodeDropV,
            $"Expected output voltage above diode drop, got {peakVoltageV} V.");
        Assert.True(peakChargeUc > 0.0f, $"Expected positive capacitor charge, got {peakChargeUc} uC.");
        Assert.True(peakEnergyJ > 0.0f, $"Expected positive stored energy, got {peakEnergyJ} J.");

        // Let damped oscillator decay freely for 360 ticks (6 seconds)
        float lateMaxVoltage = 0.0f;
        float lateMaxStrain = 0.0f;
        for (ulong t = 13; t <= 372; t++)
        {
            engine.Step(t);
            if (t >= 340)
            {
                Assert.True(engine.TryGetResonator(id, out SingingQuartzResonatorNode late));
                if (late.OutputVoltageV > lateMaxVoltage) lateMaxVoltage = late.OutputVoltageV;
                if (late.MechanicalStrain > lateMaxStrain) lateMaxStrain = late.MechanicalStrain;
            }
        }

        Assert.True(engine.TryGetResonator(id, out SingingQuartzResonatorNode decayed));
        Assert.True(lateMaxVoltage < peakVoltageV * 0.25f,
            $"Expected Q-damped voltage envelope to decay significantly (peak={peakVoltageV} V, lateMax={lateMaxVoltage} V).");
        Assert.True(lateMaxStrain < peakStrain * 0.25f,
            $"Expected Q-damped strain envelope to decay significantly (peak={peakStrain}, lateMax={lateMaxStrain}).");
        Assert.True(decayed.StoredEnergyJ < peakEnergyJ,
            $"Expected capacitor dielectric leakage to reduce stored energy (peak={peakEnergyJ} J, late={decayed.StoredEnergyJ} J).");
    }

    [Fact]
    public void VoxelWorldCrystalStrata_BoostsQFactorCouplingAndVoltage_ComparedToVoidAndSoil()
    {
        var engine = new SingingQuartzResonatorEngine();
        var world = new VoxelWorld();

        Vector3 crystalPos = new(20.5f, 70.5f, 20.5f);
        Vector3 soilPos = new(60.5f, 70.5f, 60.5f);
        Vector3 voidPos = new(100.5f, 70.5f, 100.5f);

        PopulateStrata5x5x5(world, crystalPos, MaterialId.GemCrystal);
        world.SetVoxel(20, 70, 21, Voxel.CreateSolid(MaterialId.RockQuartzite, 290));
        world.SetVoxel(20, 70, 19, Voxel.CreateSolid(MaterialId.GemAmethyst, 290));
        PopulateStrata5x5x5(world, soilPos, MaterialId.SoilLoam);

        uint crystalId = engine.RegisterResonator(crystalPos, naturalFrequencyHz: 6.0f);
        uint soilId = engine.RegisterResonator(soilPos, naturalFrequencyHz: 6.0f);
        uint voidId = engine.RegisterResonator(voidPos, naturalFrequencyHz: 6.0f);

        // Step once to sample strata before excitation
        SingingQuartzResonatorSnapshotFrame snap = engine.Step(1UL, world);
        Assert.Equal(3, snap.ActiveResonatorCount);
        Assert.Equal(3 * 125, snap.CoupledVoxelsSampled);

        Assert.True(engine.TryGetResonator(crystalId, out SingingQuartzResonatorNode crystalNode));
        Assert.True(engine.TryGetResonator(soilId, out SingingQuartzResonatorNode soilNode));
        Assert.True(engine.TryGetResonator(voidId, out SingingQuartzResonatorNode voidNode));

        Assert.Equal(125, crystalNode.NearbyCrystalVoxelCount);
        Assert.Equal(0, soilNode.NearbyCrystalVoxelCount);
        Assert.Equal(0, voidNode.NearbyCrystalVoxelCount);

        Assert.True(crystalNode.QualityFactorQ > SingingQuartzResonatorEngine.BaselineQualityFactorQ * 4.0f,
            $"Expected crystal strata to strongly boost Q-factor, got {crystalNode.QualityFactorQ}.");
        Assert.Equal(SingingQuartzResonatorEngine.BaselineQualityFactorQ, soilNode.QualityFactorQ, precision: 3);
        Assert.Equal(SingingQuartzResonatorEngine.BaselineQualityFactorQ, voidNode.QualityFactorQ, precision: 3);

        Assert.True(crystalNode.PiezoCouplingCoeff > SingingQuartzResonatorEngine.QuartzBaselineD11PcPerN * 3.0f,
            $"Expected crystal strata to boost d_eff coupling, got {crystalNode.PiezoCouplingCoeff}.");
        Assert.Equal(SingingQuartzResonatorEngine.QuartzBaselineD11PcPerN, soilNode.PiezoCouplingCoeff, precision: 3);
        Assert.Equal(SingingQuartzResonatorEngine.QuartzBaselineD11PcPerN, voidNode.PiezoCouplingCoeff, precision: 3);

        // Identical impulse yields dramatically higher piezoelectric voltage & stored energy in crystal strata
        Assert.True(engine.PingResonator(crystalId, 90_000.0f));
        Assert.True(engine.PingResonator(soilId, 90_000.0f));

        float crystalPeakV = 0.0f;
        float soilPeakV = 0.0f;
        for (ulong t = 2; t <= 16; t++)
        {
            engine.Step(t, world);
            engine.TryGetResonator(crystalId, out SingingQuartzResonatorNode c);
            engine.TryGetResonator(soilId, out SingingQuartzResonatorNode s);
            if (c.OutputVoltageV > crystalPeakV) crystalPeakV = c.OutputVoltageV;
            if (s.OutputVoltageV > soilPeakV) soilPeakV = s.OutputVoltageV;
        }

        Assert.True(crystalPeakV > soilPeakV * 3.0f,
            $"Expected crystal resonator peak voltage ({crystalPeakV} V) >> soil resonator ({soilPeakV} V).");
    }

    [Fact]
    public void EarthPulseLoomCoupling_ExcitesResonatorsAndEvaluatesResonanceMatching()
    {
        var world = new VoxelWorld();
        var seismic = new EarthPulseLoomEngine(
            gridSize: EarthPulseLoomEngine.GridSize32,
            cellSizeMeters: EarthPulseLoomEngine.DefaultCellSizeMeters,
            gridOriginWorld: Vector3.Zero);
        var piezo = new SingingQuartzResonatorEngine();

        Vector3 epicenter = new(8.0f, 70.0f, 8.0f);
        Vector3 distantPos = new(230.0f, 70.0f, 230.0f);
        PopulateStrata5x5x5(world, epicenter, MaterialId.GemCrystal);

        uint lowFreqId = piezo.RegisterResonator(epicenter, naturalFrequencyHz: 2.0f);
        uint midFreqId = piezo.RegisterResonator(epicenter, naturalFrequencyHz: 10.0f);
        uint farId = piezo.RegisterResonator(distantPos, naturalFrequencyHz: 6.0f);

        // Inject crustal seismic wave energy at epicenter without any PingResonator calls
        seismic.InjectCrustalImpulse(epicenter, energyJoules: 2.5e9f, tick: 1UL);

        float lowMaxVoltage = 0.0f;
        float midMaxVoltage = 0.0f;
        float lowMaxCoupling = 0.0f;
        float midMaxMatch = 0.0f;
        float lowMaxMatch = 0.0f;
        bool observedMatchDivergence = false;

        for (ulong t = 1; t <= 45; t++)
        {
            seismic.Tick(t, world, enableCaveInCoupling: false);
            piezo.Step(t, world, seismic);

            Assert.True(piezo.TryGetResonator(lowFreqId, out SingingQuartzResonatorNode lowNode));
            Assert.True(piezo.TryGetResonator(midFreqId, out SingingQuartzResonatorNode midNode));
            Assert.True(piezo.TryGetResonator(farId, out SingingQuartzResonatorNode farNode));

            if (t == 1)
            {
                // Far resonator beyond wave front is unexcited on tick 1
                Assert.Equal(0.0f, farNode.SeismicCoupling01);
                Assert.Equal(0.0f, farNode.OutputVoltageV);
            }

            if (lowNode.OutputVoltageV > lowMaxVoltage) lowMaxVoltage = lowNode.OutputVoltageV;
            if (midNode.OutputVoltageV > midMaxVoltage) midMaxVoltage = midNode.OutputVoltageV;
            if (lowNode.SeismicCoupling01 > lowMaxCoupling) lowMaxCoupling = lowNode.SeismicCoupling01;
            if (midNode.ResonanceMatch01 > midMaxMatch) midMaxMatch = midNode.ResonanceMatch01;
            if (lowNode.ResonanceMatch01 > lowMaxMatch) lowMaxMatch = lowNode.ResonanceMatch01;

            if (lowNode.ResonanceMatch01 > 0.0f &&
                midNode.ResonanceMatch01 > 0.0f &&
                MathF.Abs(lowNode.ResonanceMatch01 - midNode.ResonanceMatch01) > 0.01f)
            {
                observedMatchDivergence = true;
            }
        }

        Assert.True(lowMaxCoupling > 0.05f, $"Expected positive seismic coupling, got {lowMaxCoupling}.");
        Assert.True(lowMaxVoltage > 1.0f && midMaxVoltage > 1.0f,
            $"Expected seismic waves to induce multi-volt piezo output (low={lowMaxVoltage} V, mid={midMaxVoltage} V).");
        Assert.True(midMaxMatch > 0.0f && lowMaxMatch > 0.0f);
        Assert.True(observedMatchDivergence, "Expected Lorentzian resonance matching to differentiate 2 Hz vs 10 Hz resonators.");

        // PingAtPosition radial attenuation test
        piezo.ResetOscillationState();
        int hit = piezo.PingAtPosition(epicenter, 60_000.0f, radiusMeters: 20.0f);
        Assert.Equal(2, hit); // Only the 2 resonators at epicenter are within 20 m
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldSeismicAndSnapshotReadback_ZeroHeapAllocationAndZeroNaNs()
    {
        var world = new VoxelWorld();
        var seismic = new EarthPulseLoomEngine(
            gridSize: EarthPulseLoomEngine.GridSize32,
            cellSizeMeters: EarthPulseLoomEngine.DefaultCellSizeMeters,
            gridOriginWorld: Vector3.Zero);
        var piezo = new SingingQuartzResonatorEngine();

        Vector3 crystalPos = new(12.5f, 70.5f, 12.5f);
        Vector3 basaltPos = new(44.5f, 70.5f, 44.5f);
        PopulateStrata5x5x5(world, crystalPos, MaterialId.GemCrystal);
        PopulateStrata5x5x5(world, basaltPos, MaterialId.RockBasalt);

        uint id1 = piezo.RegisterResonator(crystalPos, naturalFrequencyHz: 6.0f);
        uint id2 = piezo.RegisterResonator(basaltPos, naturalFrequencyHz: 11.0f);

        Span<SingingQuartzResonatorNode> copyBuffer = stackalloc SingingQuartzResonatorNode[SingingQuartzResonatorEngine.MaxResonators];

        // Warm-up ticks across seismic + voxel + snapshot readback paths
        seismic.InjectCrustalImpulse(crystalPos, 1.5e9f, 1UL);
        for (ulong t = 1; t <= 60; t++)
        {
            seismic.Tick(t, world, enableCaveInCoupling: false);
            _ = piezo.Step(t, world, seismic);
            _ = piezo.TryGetResonator(id1, out _);
            _ = piezo.TryGetResonator(id2, out _);
            _ = piezo.SnapshotBuffer.Current;
            _ = piezo.CopyNodesTo(copyBuffer);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            if ((t % 120UL) == 0UL)
            {
                seismic.InjectCrustalImpulse(crystalPos, 1.5e9f, t);
            }

            seismic.Tick(t, world, enableCaveInCoupling: false);
            SingingQuartzResonatorSnapshotFrame snap = piezo.Step(t, world, seismic);

            SingingQuartzResonatorSnapshotBuffer doubleBuf = piezo.SnapshotBuffer.Current;
            Assert.True(doubleBuf.Initialized);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(doubleBuf.Summary.MicroTickIndex == t);
            Assert.True(doubleBuf.NodeCount == 2);

            Assert.True(float.IsFinite(snap.TotalOutputVoltageV));
            Assert.True(float.IsFinite(snap.PeakOutputVoltageV));
            Assert.True(float.IsFinite(snap.TotalStoredEnergyJ));
            Assert.True(float.IsFinite(snap.MeanQualityFactorQ));
            Assert.True(float.IsFinite(snap.PeakMechanicalStressPa));
            Assert.True(float.IsFinite(snap.MeanResonanceMatch01));

            int copied = piezo.CopyNodesTo(copyBuffer);
            Assert.True(copied == 2);

            for (int i = 0; i < copied; i++)
            {
                ref readonly SingingQuartzResonatorNode n = ref copyBuffer[i];
                Assert.True(float.IsFinite(n.QualityFactorQ));
                Assert.True(float.IsFinite(n.PiezoCouplingCoeff));
                Assert.True(float.IsFinite(n.LatticeDisplacementM));
                Assert.True(float.IsFinite(n.LatticeVelocityMps));
                Assert.True(float.IsFinite(n.MechanicalStrain));
                Assert.True(float.IsFinite(n.MechanicalStressPa));
                Assert.True(float.IsFinite(n.OutputVoltageV));
                Assert.True(float.IsFinite(n.StoredChargeUc));
                Assert.True(float.IsFinite(n.StoredEnergyJ));
                Assert.True(float.IsFinite(n.SeismicCoupling01));
                Assert.True(float.IsFinite(n.ResonanceMatch01));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
