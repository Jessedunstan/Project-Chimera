using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class SylvanAmberResonatorEngineTests
{
    private static void SeedShadowSporeCell(
        UnifiedPotentialField field,
        int wx,
        int wy,
        int wz,
        float carbonKg,
        float mycelialCharge01,
        float moisture01 = 0.55f,
        float elasticStressPa = 0.0f)
    {
        field.SetCell(wx, wy, wz, new UnifiedCellState
        {
            TemperatureKelvin = UnifiedCellState.DefaultTemperatureKelvin,
            NutrientCarbonMassKg = carbonKg,
            MycelialCharge01 = mycelialCharge01,
            SubstrateMoisture01 = moisture01,
            ElasticStressPa = elasticStressPa,
            Flags = (ushort)UnifiedCellFlags.Active
        });
    }

    [Fact]
    public void AnalyticalHeartwoodPhysics_AndInvalidInputGuards_AreDeterministicAndSafe()
    {
        // 1. Harmonic band classification across register thresholds
        Assert.Equal(HeartwoodForkHarmonic.RootBass, SylvanAmberResonatorEngine.ClassifyHarmonicBand(110.0f));
        Assert.Equal(HeartwoodForkHarmonic.AmberAlto, SylvanAmberResonatorEngine.ClassifyHarmonicBand(174.0f));
        Assert.Equal(HeartwoodForkHarmonic.CanopyTenor, SylvanAmberResonatorEngine.ClassifyHarmonicBand(285.0f));
        Assert.Equal(HeartwoodForkHarmonic.SylvanChime, SylvanAmberResonatorEngine.ClassifyHarmonicBand(432.0f));

        // 2. Heartwood phase progression over 24s cycle (1440 ticks at 60 Hz)
        ulong quarterTicks = (ulong)(SylvanAmberResonatorEngine.HeartwoodCycleSeconds * 0.25f * 60.0f);
        float p0 = SylvanAmberResonatorEngine.ComputeHeartwoodPhase(0UL, 0.0f);
        float p1 = SylvanAmberResonatorEngine.ComputeHeartwoodPhase(quarterTicks, 0.0f);
        float p2 = SylvanAmberResonatorEngine.ComputeHeartwoodPhase(quarterTicks * 2UL, 0.0f);
        float pFull = SylvanAmberResonatorEngine.ComputeHeartwoodPhase(quarterTicks * 4UL, 0.0f);

        Assert.InRange(p0, 0.0f, MathF.Tau);
        Assert.True(p1 > p0 && p2 > p1);
        Assert.True(pFull < 0.01f || MathF.Abs(pFull - MathF.Tau) < 0.01f);

        float shifted = SylvanAmberResonatorEngine.ComputeHeartwoodPhase(0UL, -0.5f);
        Assert.InRange(shifted, MathF.Tau - 0.51f, MathF.Tau - 0.49f);

        // 3. Harmonic consonance peaks at unison / fourth / fifth / octave and rejects invalid inputs
        float unison = SylvanAmberResonatorEngine.ComputeHarmonicConsonance(174.0f, 174.0f);
        float fifth = SylvanAmberResonatorEngine.ComputeHarmonicConsonance(174.0f, 261.0f);
        float octave = SylvanAmberResonatorEngine.ComputeHarmonicConsonance(174.0f, 348.0f);
        float tritone = SylvanAmberResonatorEngine.ComputeHarmonicConsonance(174.0f, 246.0f);

        Assert.True(unison > 0.99f);
        Assert.True(fifth > 0.95f);
        Assert.True(octave > 0.95f);
        Assert.True(unison > tritone && fifth > tritone);
        Assert.Equal(0.0f, SylvanAmberResonatorEngine.ComputeHarmonicConsonance(float.NaN, 174.0f));
        Assert.Equal(0.0f, SylvanAmberResonatorEngine.ComputeHarmonicConsonance(174.0f, float.PositiveInfinity));
        Assert.Equal(0.0f, SylvanAmberResonatorEngine.ComputeHarmonicConsonance(0.5f, 174.0f));

        // 4. Material category grounding hierarchy
        float organicGround = SylvanAmberResonatorEngine.ComputeCategoryGroundingFactor(MaterialCategory.Organic);
        float soilGround = SylvanAmberResonatorEngine.ComputeCategoryGroundingFactor(MaterialCategory.Soil);
        float rockGround = SylvanAmberResonatorEngine.ComputeCategoryGroundingFactor(MaterialCategory.IgneousIntrusiveRock);
        float unknownGround = SylvanAmberResonatorEngine.ComputeCategoryGroundingFactor(MaterialCategory.Unknown);
        Assert.True(organicGround > soilGround);
        Assert.True(soilGround > rockGround);
        Assert.True(rockGround > unknownGround);

        // 5. Registration clamping, invalid input guards, capacity cap, and Reset()
        var engine = new SylvanAmberResonatorEngine();
        engine.SetPhaseOffset(float.NaN);
        Assert.Equal(0.0f, engine.GlobalHeartwoodPhaseOffsetRad);
        engine.SetPhaseOffset(-0.75f);
        Assert.InRange(engine.GlobalHeartwoodPhaseOffsetRad, MathF.Tau - 0.76f, MathF.Tau - 0.74f);
        engine.SetPhaseOffset(0.0f);

        Assert.Equal(0u, engine.RegisterResonator(new Vector3(float.NaN, 4.0f, 4.0f)));
        uint id = engine.RegisterResonator(
            new Vector3(8.5f, 6.0f, 8.5f),
            initialSapReserve01: 4.0f,
            tuningForkFrequencyHz: 9999.0f,
            wardRadiusMeters: 200.0f,
            harmonicBand: HeartwoodForkHarmonic.SylvanChime);

        Assert.NotEqual(0u, id);
        Assert.True(engine.TryGetResonator(id, out SylvanAmberResonatorNode clamped));
        Assert.Equal(1.0f, clamped.AmberSapReserve01);
        Assert.Equal(SylvanAmberResonatorEngine.MaxTuningForkFrequencyHz, clamped.TuningForkFrequencyHz);
        Assert.Equal(SylvanAmberResonatorEngine.MaxWardRadiusMeters, clamped.WardRadiusMeters);

        Assert.False(engine.TryGetResonator(0u, out _));
        Assert.False(engine.TryTuneFork(0u, 220.0f));
        Assert.False(engine.TryTuneFork(id, float.NaN));
        Assert.False(engine.TryInfuseAmberSap(0u));
        Assert.False(engine.TryInfuseAmberSap(id, float.PositiveInfinity));
        Assert.False(engine.TryStrikeTuningFork(0u));
        Assert.False(engine.TryStrikeTuningFork(id, float.NaN));

        // Depleted node rejects fork strike
        uint depletedId = engine.RegisterResonator(new Vector3(12.5f, 6.0f, 8.5f), initialSapReserve01: 0.01f);
        Assert.NotEqual(0u, depletedId);
        Assert.False(engine.TryStrikeTuningFork(depletedId, 0.3f));

        for (int i = 2; i < SylvanAmberResonatorEngine.MaxResonators; i++)
        {
            Assert.NotEqual(0u, engine.RegisterResonator(new Vector3(i * 4.0f, 6.0f, 20.0f)));
        }
        Assert.Equal(SylvanAmberResonatorEngine.MaxResonators, engine.NodeCount);
        Assert.Equal(0u, engine.RegisterResonator(new Vector3(80.0f, 6.0f, 20.0f)));

        engine.Reset();
        Assert.Equal(0, engine.NodeCount);
        Assert.Equal(0, engine.WardArcCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.NodeCount);
    }

    [Fact]
    public void AmberSapDecay_HeartwoodTuningForks_AndRootVeinWardCoupling_RespectVoxelOcclusion()
    {
        var world = new VoxelWorld();
        var engine = new SylvanAmberResonatorEngine();

        // Grounding pads beneath pillars A, B, and C
        Vector3 posA = new(6.5f, 6.0f, 8.5f);
        Vector3 posB = new(14.5f, 6.0f, 8.5f);
        Vector3 posC = new(22.5f, 6.0f, 8.5f);

        world.SetVoxel(6, 5, 8, Voxel.CreateSolid(MaterialId.WoodOak, 290));
        world.SetVoxel(14, 5, 8, Voxel.CreateSolid(MaterialId.SoilLoam, 290));
        world.SetVoxel(22, 5, 8, Voxel.CreateSolid(MaterialId.WoodPine, 290));

        // Thick granite wall between B (x=14.5) and C (x=22.5) at x=18..19 to trigger VoxelRaycast occlusion
        for (int x = 18; x <= 19; x++)
        {
            for (int y = 4; y <= 10; y++)
            {
                for (int z = 5; z <= 12; z++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 286));
                }
            }
        }

        // A and B tuned to consonant fifth (174 Hz and 261 Hz); C tuned to 174 Hz behind granite wall
        uint idA = engine.RegisterResonator(posA, initialSapReserve01: 0.80f, tuningForkFrequencyHz: 174.0f, wardRadiusMeters: 12.0f, HeartwoodForkHarmonic.AmberAlto);
        uint idB = engine.RegisterResonator(posB, initialSapReserve01: 0.80f, tuningForkFrequencyHz: 261.0f, wardRadiusMeters: 12.0f, HeartwoodForkHarmonic.CanopyTenor);
        uint idC = engine.RegisterResonator(posC, initialSapReserve01: 0.80f, tuningForkFrequencyHz: 174.0f, wardRadiusMeters: 12.0f, HeartwoodForkHarmonic.AmberAlto);

        // Low-sap resonator D to verify SapDepleted transition under decay
        uint idD = engine.RegisterResonator(new Vector3(40.5f, 6.0f, 40.5f), initialSapReserve01: 0.01f, tuningForkFrequencyHz: 174.0f, wardRadiusMeters: 8.0f);

        Assert.True(engine.TryGetResonator(idA, out SylvanAmberResonatorNode preA));
        float initialSapA = preA.AmberSapReserve01;

        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetResonator(idA, out SylvanAmberResonatorNode postA));
        Assert.True(engine.TryGetResonator(idB, out SylvanAmberResonatorNode postB));
        Assert.True(engine.TryGetResonator(idC, out SylvanAmberResonatorNode postC));
        Assert.True(engine.TryGetResonator(idD, out SylvanAmberResonatorNode postD));

        // Amber-sap harmonic decay verified
        Assert.True(postA.AmberSapReserve01 < initialSapA, "Expected amber-sap reserve to decay over 120 ticks.");
        Assert.Equal(SylvanResonatorStatus.SapDepleted, postD.Status);

        // Grounding and ward coupling verified
        Assert.Equal(1, postA.HasHeartwoodGrounding);
        Assert.Equal(1, postB.HasHeartwoodGrounding);
        Assert.True(postA.IsWardCoupled);
        Assert.True(postA.CoupledNeighborCount >= 1);
        Assert.True(postA.RootVeinCoupling01 >= SylvanAmberResonatorEngine.CouplingThreshold01);
        Assert.True(engine.WardArcCount >= 2);

        // Inspect arcs: A<->B clear vs B<->C stone-occluded
        bool foundClearArc = false;
        bool foundBlockedArc = false;
        float clearCoupling = 0.0f;
        float blockedCoupling = float.MaxValue;

        for (int i = 0; i < engine.WardArcCount; i++)
        {
            ref readonly SylvanAmberRootVeinArc arc = ref engine.WardArcs[i];
            Assert.Equal(1, arc.IsActive);
            bool isAB = (arc.SourceNodeId == idA && arc.TargetNodeId == idB) ||
                        (arc.SourceNodeId == idB && arc.TargetNodeId == idA);
            bool isBC = (arc.SourceNodeId == idB && arc.TargetNodeId == idC) ||
                        (arc.SourceNodeId == idC && arc.TargetNodeId == idB);

            if (isAB)
            {
                foundClearArc = true;
                Assert.False(arc.HasStoneAttenuation);
                Assert.Equal(0, arc.IsSubterraneanBlocked);
                clearCoupling = arc.CouplingStrength01;
            }
            else if (isBC)
            {
                foundBlockedArc = true;
                Assert.True(arc.HasStoneAttenuation);
                Assert.Equal(1, arc.IsSubterraneanBlocked);
                blockedCoupling = arc.CouplingStrength01;
            }
        }

        Assert.True(foundClearArc, "Expected clear root-vein ward arc between pillars A and B.");
        Assert.True(foundBlockedArc, "Expected stone-occluded root-vein ward arc between pillars B and C.");
        Assert.True(clearCoupling > blockedCoupling, "Expected clear root-vein arc coupling to exceed granite-occluded arc coupling.");
        Assert.True(postA.RootVeinCoupling01 > postC.RootVeinCoupling01);

        // Tuning fork re-tuning, harmonic band classification, fork strike, and sap infusion
        Assert.True(engine.TryTuneFork(idA, 396.0f));
        Assert.True(engine.TryGetResonator(idA, out SylvanAmberResonatorNode retunedA));
        Assert.Equal(396.0f, retunedA.TuningForkFrequencyHz, precision: 3);
        Assert.Equal(HeartwoodForkHarmonic.SylvanChime, retunedA.HarmonicBand);

        float preStrikeAmp = retunedA.HarmonicAmplitude01;
        Assert.True(engine.TryStrikeTuningFork(idA, 0.35f));
        Assert.True(engine.TryGetResonator(idA, out SylvanAmberResonatorNode struckA));
        Assert.True(struckA.HarmonicAmplitude01 >= preStrikeAmp);

        float preInfuseSap = struckA.AmberSapReserve01;
        Assert.True(engine.TryInfuseAmberSap(idA, 0.50f));
        Assert.True(engine.TryGetResonator(idA, out SylvanAmberResonatorNode infusedA));
        Assert.True(infusedA.AmberSapReserve01 > preInfuseSap);
    }

    [Fact]
    public void Step_BoostsSubterraneanFloraVitality_PacifiesSpores_AndDampsAcousticTremors()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new SylvanAmberResonatorEngine();

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        // Resonator 1: Subterranean Flora Vitality focus (organic soil + subterranean flora voxels + moisture + crop slots)
        Vector3 floraPos = new(8.5f, 6.0f, 8.5f);
        world.SetVoxel(8, 5, 8, Voxel.CreateSolid(MaterialId.SoilLoam, 290));
        world.SetVoxel(10, 6, 8, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 290));
        world.SetVoxel(8, 6, 10, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus, 290));
        world.SetVoxel(6, 6, 8, Voxel.CreateSolid(MaterialId.FloraCaveWheat, 290));

        // Ward radius 12m -> sampling ring radius = round(12 * 0.35) = 4m at wy = 5..6
        for (int ox = -4; ox <= 4; ox += 4)
        {
            for (int oz = -4; oz <= 4; oz += 4)
            {
                if (ox == 0 && oz == 0) continue;
                for (int wy = 5; wy <= 6; wy++)
                {
                    SeedShadowSporeCell(unifiedField, 8 + ox, wy, 8 + oz, carbonKg: 0.0f, mycelialCharge01: 0.0f, moisture01: 0.75f);
                    unifiedField.EnsureCropSlot(8 + ox, wy, 8 + oz);
                    unifiedField.SetCropSlot(8 + ox, wy, 8 + oz, new SparseCropSlot
                    {
                        WorldX = 8 + ox,
                        WorldY = wy,
                        WorldZ = 8 + oz,
                        BiomassKg = 0.5f,
                        GrowthProgress01 = 0.20f,
                        Moisture01 = 0.45f,
                        MycelialCharge01 = 0.10f
                    });
                }
            }
        }

        uint floraId = engine.RegisterResonator(floraPos, initialSapReserve01: 0.95f, tuningForkFrequencyHz: 174.0f, wardRadiusMeters: 12.0f);

        // Resonator 2: Cavern Spore Pacification focus (dense shadow-spore carbon & mycelial charge on 5m sampling ring)
        Vector3 sporePos = new(36.5f, 6.0f, 8.5f);
        world.SetVoxel(36, 5, 8, Voxel.CreateSolid(MaterialId.SoilLoam, 288));
        for (int dx = -5; dx <= 5; dx += 5)
        {
            for (int dz = -5; dz <= 5; dz += 5)
            {
                if (dx == 0 && dz == 0) continue;
                for (int wy = 5; wy <= 6; wy++)
                {
                    SeedShadowSporeCell(
                        unifiedField,
                        36 + dx,
                        wy,
                        8 + dz,
                        carbonKg: 1.8f,
                        mycelialCharge01: 0.90f,
                        moisture01: 0.0f);
                }
            }
        }

        uint sporeId = engine.RegisterResonator(sporePos, initialSapReserve01: 0.95f, tuningForkFrequencyHz: 216.0f, wardRadiusMeters: 14.0f);

        // Resonator 3: Acoustic Tremor Damping focus (CausalFluxBus seismic/shockwave + UnifiedPotentialField elastic stress + crustal shear)
        Vector3 tremorPos = new(8.5f, 6.0f, 36.5f);
        world.SetVoxel(8, 5, 36, Voxel.CreateSolid(MaterialId.WoodOak, 288));
        for (int dx = -5; dx <= 5; dx += 5)
        {
            for (int dz = -5; dz <= 5; dz += 5)
            {
                if (dx == 0 && dz == 0) continue;
                for (int wy = 5; wy <= 6; wy++)
                {
                    SeedShadowSporeCell(unifiedField, 8 + dx, wy, 36 + dz, carbonKg: 0.0f, mycelialCharge01: 0.0f, moisture01: 0.0f, elasticStressPa: 450.0f);
                }
            }
        }

        uint tremorId = engine.RegisterResonator(tremorPos, initialSapReserve01: 0.95f, tuningForkFrequencyHz: 128.0f, wardRadiusMeters: 14.0f, HeartwoodForkHarmonic.RootBass);

        for (ulong t = 1; t <= 60; t++)
        {
            if ((t % 6UL) == 1UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(tremorPos, 48.0f, 10.0f, t, CausalFluxKind.SeismicStrain, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(tremorPos, 32.0f, 10.0f, t, CausalFluxKind.KineticShockwave, 2));
            }

            engine.Step(t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetResonator(floraId, out SylvanAmberResonatorNode floraNode));
        Assert.True(engine.TryGetResonator(sporeId, out SylvanAmberResonatorNode sporeNode));
        Assert.True(engine.TryGetResonator(tremorId, out SylvanAmberResonatorNode tremorNode));

        // 1. Flora vitality boost, UnifiedPotentialField trophic nourishment, and SparseCropSlot growth
        Assert.True(floraNode.FloraVitalityBoost01 > 0.0f, "Expected subterranean flora vitality boost > 0.");
        Assert.True(floraNode.CoupledVoxelsSampled > 0, "Expected flora resonator to sample surrounding voxels.");
        Assert.True(engine.LatestFrame.MeanFloraVitalityBoost01 > 0.0f);
        Assert.True(engine.LatestFrame.CoupledVoxelsStepped > 0);
        Assert.True(unifiedField.TryGetCell(12, 6, 8, out UnifiedCellState postFloraCell));
        Assert.True(postFloraCell.AccumulatedTrophicFluxKg > 0.0f,
            "Expected flora resonator to apply positive trophic vitality flux in UnifiedPotentialField.");
        Assert.True(unifiedField.TryGetCropSlot(12, 6, 8, out SparseCropSlot postFloraCrop));
        Assert.True(postFloraCrop.GrowthProgress01 > 0.20f,
            "Expected flora resonator to boost subterranean SparseCropSlot growth progress.");

        // 2. Spore pacification & UnifiedPotentialField trophic flux
        Assert.True(sporeNode.LocalSporePressureKg > 0.1f, "Expected spore resonator to sense local spore pressure.");
        Assert.True(sporeNode.SporePacificationRateKgPerSec > 0.0f);
        Assert.True(sporeNode.TotalSporesPacifiedKg > 0.05f);
        Assert.Equal(SylvanResonatorStatus.SporePacifying, sporeNode.Status);
        Assert.True(sporeNode.IsPacifyingSpores);
        Assert.True(engine.LatestFrame.SporePacifyingCount >= 1);
        Assert.True(engine.LatestFrame.TotalSporesPacifiedKg > 0.05f);

        Assert.True(unifiedField.TryGetCell(41, 6, 8, out UnifiedCellState postSporeCell));
        Assert.True(postSporeCell.AccumulatedTrophicFluxKg < 0.0f,
            "Expected spore pacification to apply negative trophic flux in UnifiedPotentialField.");

        // 3. Acoustic tremor damping & CausalFluxBus / UnifiedPotentialField coupling
        Assert.True(tremorNode.AcousticTremorDampedPa > 0.0f);
        Assert.True(tremorNode.TotalTremorDampedImpulse > 0.1f);
        Assert.Equal(SylvanResonatorStatus.TremorDamping, tremorNode.Status);
        Assert.True(tremorNode.IsDampingTremors);
        Assert.True(engine.LatestFrame.TremorDampingCount >= 1);
        Assert.True(engine.LatestFrame.TotalTremorDampedImpulse > 0.1f);
        Assert.True(unifiedField.TryGetCell(13, 6, 36, out UnifiedCellState postTremorCell));
        Assert.True(postTremorCell.AccumulatedStressImpulseNs < 0.0f,
            "Expected tremor damping to apply counter-phase negative stress impulse in UnifiedPotentialField.");

        // 4. BioElectricSomatic ward emission into CausalFluxBus
        float somaticWard = fluxBus.Sample(floraPos, CausalFluxKind.BioElectricSomatic, 60UL);
        Assert.True(somaticWard > 0.0f, "Expected SylvanAmberResonatorEngine to emit BioElectricSomatic ward flux.");
    }

    [Fact]
    public void SnapshotBuffer_PublishesDoubleBufferedSnapshots_WithoutTearingOrMutation()
    {
        var world = new VoxelWorld();
        var engine = new SylvanAmberResonatorEngine();

        uint id1 = engine.RegisterResonator(new Vector3(8.5f, 6.0f, 8.5f), initialSapReserve01: 0.90f);
        uint id2 = engine.RegisterResonator(new Vector3(14.5f, 6.0f, 8.5f), initialSapReserve01: 0.85f);

        SylvanAmberResonatorSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.False(initial.Initialized);

        engine.Step(1UL, world);
        SylvanAmberResonatorSnapshot snap1 = engine.SnapshotBuffer.Current;
        Assert.True(snap1.Initialized);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);
        Assert.Equal(2, snap1.NodeCount);
        Assert.Equal(id1, snap1.Nodes[0].NodeId);
        Assert.Equal(id2, snap1.Nodes[1].NodeId);
        Assert.Equal(engine.WardArcCount, snap1.WardArcCount);

        engine.Step(2UL, world);
        SylvanAmberResonatorSnapshot snap2 = engine.SnapshotBuffer.Current;
        Assert.False(ReferenceEquals(snap1, snap2), "Expected DoubleBufferedSnapshot to swap to alternate back buffer.");
        Assert.Equal(2UL, snap2.Frame.MicroTickIndex);
        // Reader holding snap1 still sees untorn tick 1 frame
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);

        engine.Step(3UL, world);
        SylvanAmberResonatorSnapshot snap3 = engine.SnapshotBuffer.Current;
        Assert.True(ReferenceEquals(snap1, snap3), "Expected DoubleBufferedSnapshot to ping-pong back to recycled buffer.");
        Assert.Equal(3UL, snap3.Frame.MicroTickIndex);

        var customSnapshot = new SylvanAmberResonatorSnapshot();
        engine.CaptureSnapshot(customSnapshot);
        Assert.True(customSnapshot.Initialized);
        Assert.Equal(3UL, customSnapshot.Frame.MicroTickIndex);
        Assert.Equal(2, customSnapshot.NodeCount);
        Assert.Equal(engine.WardArcCount, customSnapshot.WardArcCount);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new SylvanAmberResonatorEngine();
        var manualSnapshot = new SylvanAmberResonatorSnapshot();

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(14.5f, 6.0f, 6.5f);
        Vector3 p3 = new(6.5f, 6.0f, 14.5f);
        Vector3 p4 = new(24.5f, 6.0f, 24.5f);

        // Grounding voxels, subterranean flora, and granite occlusion wall between p2 and p4
        world.SetVoxel(6, 5, 6, Voxel.CreateSolid(MaterialId.WoodOak, 290));
        world.SetVoxel(14, 5, 6, Voxel.CreateSolid(MaterialId.SoilLoam, 290));
        world.SetVoxel(6, 5, 14, Voxel.CreateSolid(MaterialId.WoodPine, 290));
        world.SetVoxel(24, 5, 24, Voxel.CreateSolid(MaterialId.SoilHumus, 290));
        world.SetVoxel(8, 6, 6, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 290));
        world.SetVoxel(6, 6, 16, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus, 290));

        for (int z = 10; z <= 18; z++)
        {
            for (int y = 4; y <= 9; y++)
            {
                world.SetVoxel(19, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 286));
            }
        }

        uint id1 = engine.RegisterResonator(p1, 0.90f, 174.0f, 14.0f, HeartwoodForkHarmonic.AmberAlto);
        uint id2 = engine.RegisterResonator(p2, 0.85f, 261.0f, 14.0f, HeartwoodForkHarmonic.CanopyTenor);
        uint id3 = engine.RegisterResonator(p3, 0.88f, 130.0f, 14.0f, HeartwoodForkHarmonic.RootBass);
        uint id4 = engine.RegisterResonator(p4, 0.80f, 396.0f, 16.0f, HeartwoodForkHarmonic.SylvanChime);

        // Pre-materialize UnifiedPotentialField chunks covering all resonator sampling volumes (-1..3 in X/Z, 0..1 in Y)
        for (int cy = 0; cy <= 1; cy++)
        {
            for (int cx = -1; cx <= 3; cx++)
            {
                for (int cz = -1; cz <= 3; cz++)
                {
                    unifiedField.EnsureChunkSlot(cx, cy, cz);
                }
            }
        }

        SeedShadowSporeCell(unifiedField, 6, 6, 6, 0.8f, 0.7f, 0.6f, 20.0f);
        SeedShadowSporeCell(unifiedField, 14, 6, 6, 0.9f, 0.8f, 0.6f, 30.0f);
        SeedShadowSporeCell(unifiedField, 6, 6, 14, 0.6f, 0.5f, 0.7f, 40.0f);
        SeedShadowSporeCell(unifiedField, 24, 6, 24, 1.1f, 0.85f, 0.5f, 15.0f);

        // Warmup ticks to ensure all chunks/caches are materialized prior to 0-GC measurement
        for (ulong t = 1; t <= 60; t++)
        {
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(manualSnapshot);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x5A17A4B3U;
        for (ulong t = 61; t <= 1060; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 47UL) == 0UL)
            {
                float offset = ((rng & 7U) * 0.5f) - 1.5f;
                engine.SetPhaseOffset(offset);
            }

            if ((t % 73UL) == 0UL)
            {
                float freq = 110.0f + ((rng & 7U) * 45.0f);
                engine.TryTuneFork(id2, freq);
                engine.TryStrikeTuningFork(id1, 0.25f);
                engine.TryInfuseAmberSap(id3, 0.05f);
                engine.TryInfuseAmberSap(id4, 0.05f);
            }

            if ((t % 29UL) == 0UL)
            {
                float mag = 8.0f + ((rng >> 8) & 15U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 10.0f, t, CausalFluxKind.SeismicStrain, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p3, mag * 0.75f, 10.0f, t, CausalFluxKind.KineticShockwave, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(p4, mag * 0.40f, 8.0f, t, CausalFluxKind.Thermal, 3));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(manualSnapshot);
            SylvanAmberResonatorSnapshot published = engine.SnapshotBuffer.Current;

            ref readonly SylvanAmberResonatorSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActiveResonatorCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.NodeCount == 4);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(float.IsFinite(frame.MeanAmberSapReserve01) && frame.MeanAmberSapReserve01 >= 0.0f && frame.MeanAmberSapReserve01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanHarmonicAmplitude01) && frame.MeanHarmonicAmplitude01 >= 0.0f && frame.MeanHarmonicAmplitude01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanRootVeinCoupling01) && frame.MeanRootVeinCoupling01 >= 0.0f && frame.MeanRootVeinCoupling01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanFloraVitalityBoost01) && frame.MeanFloraVitalityBoost01 >= 0.0f && frame.MeanFloraVitalityBoost01 <= 1.0f);
            Assert.True(float.IsFinite(frame.TotalSporesPacifiedKg) && frame.TotalSporesPacifiedKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalTremorDampedImpulse) && frame.TotalTremorDampedImpulse >= 0.0f);
            Assert.True(float.IsFinite(frame.GlobalHeartwoodPhaseRad));

            for (int i = 0; i < published.NodeCount; i++)
            {
                ref readonly SylvanAmberResonatorNode node = ref published.Nodes[i];
                Assert.True(float.IsFinite(node.AmberSapReserve01) && node.AmberSapReserve01 >= 0.0f && node.AmberSapReserve01 <= 1.0f);
                Assert.True(float.IsFinite(node.HarmonicAmplitude01) && node.HarmonicAmplitude01 >= 0.0f && node.HarmonicAmplitude01 <= 1.0f);
                Assert.True(float.IsFinite(node.RootVeinCoupling01) && node.RootVeinCoupling01 >= 0.0f && node.RootVeinCoupling01 <= 1.0f);
                Assert.True(float.IsFinite(node.FloraVitalityBoost01) && node.FloraVitalityBoost01 >= 0.0f && node.FloraVitalityBoost01 <= 1.0f);
                Assert.True(float.IsFinite(node.TotalSporesPacifiedKg) && node.TotalSporesPacifiedKg >= 0.0f);
                Assert.True(float.IsFinite(node.TotalTremorDampedImpulse) && node.TotalTremorDampedImpulse >= 0.0f);
            }

            for (int a = 0; a < published.WardArcCount; a++)
            {
                ref readonly SylvanAmberRootVeinArc arc = ref published.WardArcs[a];
                Assert.True(float.IsFinite(arc.CouplingStrength01) && arc.CouplingStrength01 >= 0.0f && arc.CouplingStrength01 <= 1.0f);
                Assert.True(float.IsFinite(arc.WardFlux) && arc.WardFlux >= 0.0f);
                Assert.True(float.IsFinite(arc.ArcLengthMeters) && arc.ArcLengthMeters >= 0.0f);
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(engine.TryGetResonator(id1, out _));
        Assert.True(engine.TryGetResonator(id4, out _));
    }
}
