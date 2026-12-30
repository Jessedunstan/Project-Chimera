using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class ObsidianPrismGateEngineTests
{
    private static void SeedShadowMistCell(
        UnifiedPotentialField field,
        int wx,
        int wy,
        int wz,
        float steamKg,
        float mycelialCharge01,
        float carbonKg,
        float elasticStressPa = 0.0f,
        float seismicWaveVelocity = 0.0f)
    {
        field.SetCell(wx, wy, wz, new UnifiedCellState
        {
            TemperatureKelvin = UnifiedCellState.DefaultTemperatureKelvin,
            SteamMassKg = steamKg,
            MycelialCharge01 = mycelialCharge01,
            NutrientCarbonMassKg = carbonKg,
            ElasticStressPa = elasticStressPa,
            SeismicWaveVelocity = seismicWaveVelocity,
            Flags = (ushort)UnifiedCellFlags.Active
        });
    }

    [Fact]
    public void AnalyticalPrismPhysics_AndRegistrationGuards_AreDeterministicAndClamped()
    {
        // 1. Runic harmonic classification across refractive index bands
        Assert.Equal(PrismRuneHarmonic.ObsidianLow, ObsidianPrismGateEngine.ClassifyRuneBand(1.42f));
        Assert.Equal(PrismRuneHarmonic.ShadowUmbra, ObsidianPrismGateEngine.ClassifyRuneBand(1.65f));
        Assert.Equal(PrismRuneHarmonic.AetherRefract, ObsidianPrismGateEngine.ClassifyRuneBand(1.82f));
        Assert.Equal(PrismRuneHarmonic.CrystallineWard, ObsidianPrismGateEngine.ClassifyRuneBand(2.10f));

        // 2. 20s prism phase cycle at 60 Hz (1200 ticks) and negative offset wrapping
        ulong quarterTicks = (ulong)(ObsidianPrismGateEngine.PrismCycleSeconds * 0.25f * 60.0f);
        float p0 = ObsidianPrismGateEngine.ComputePrismPhase(0UL, 0.0f);
        float p1 = ObsidianPrismGateEngine.ComputePrismPhase(quarterTicks, 0.0f);
        float p2 = ObsidianPrismGateEngine.ComputePrismPhase(quarterTicks * 2UL, 0.0f);
        float pFull = ObsidianPrismGateEngine.ComputePrismPhase(quarterTicks * 4UL, 0.0f);

        Assert.InRange(p0, 0.0f, MathF.Tau);
        Assert.True(p1 > p0 && p2 > p1);
        Assert.True(pFull < 0.01f || MathF.Abs(pFull - MathF.Tau) < 0.01f);

        float wrappedNeg = ObsidianPrismGateEngine.ComputePrismPhase(0UL, -0.6f);
        Assert.InRange(wrappedNeg, MathF.Tau - 0.61f, MathF.Tau - 0.59f);

        // 3. Facet refraction efficiency peaks at DefaultRefractionIndex (1.78) and guards NaN
        float peakEff = ObsidianPrismGateEngine.ComputeFacetRefractionEfficiency(ObsidianPrismGateEngine.DefaultRefractionIndex);
        float lowEff = ObsidianPrismGateEngine.ComputeFacetRefractionEfficiency(ObsidianPrismGateEngine.MinRefractionIndex);
        float highEff = ObsidianPrismGateEngine.ComputeFacetRefractionEfficiency(ObsidianPrismGateEngine.MaxRefractionIndex);
        Assert.True(peakEff > 0.99f);
        Assert.True(peakEff > lowEff && peakEff > highEff);
        Assert.Equal(0.5f, ObsidianPrismGateEngine.ComputeFacetRefractionEfficiency(float.NaN));

        // 4. Beer-Lambert shadow-mist attenuation decreases with mist density and improves with higher refraction gain
        Assert.Equal(1.0f, ObsidianPrismGateEngine.ComputeShadowMistAttenuation(0.0f, 0.8f));
        Assert.Equal(1.0f, ObsidianPrismGateEngine.ComputeShadowMistAttenuation(float.NaN, 0.8f));
        float lightMist = ObsidianPrismGateEngine.ComputeShadowMistAttenuation(0.4f, 0.9f);
        float denseMist = ObsidianPrismGateEngine.ComputeShadowMistAttenuation(2.0f, 0.9f);
        float denseMistLowGain = ObsidianPrismGateEngine.ComputeShadowMistAttenuation(2.0f, 0.2f);
        Assert.True(lightMist > denseMist);
        Assert.True(denseMist > denseMistLowGain);
        Assert.True(denseMistLowGain >= 0.10f);

        // 5. Basalt/obsidian grounding hierarchy
        float extrusive = ObsidianPrismGateEngine.ComputeCategoryBasaltResonance(MaterialCategory.IgneousExtrusiveRock);
        float gem = ObsidianPrismGateEngine.ComputeCategoryBasaltResonance(MaterialCategory.Gem);
        float intrusive = ObsidianPrismGateEngine.ComputeCategoryBasaltResonance(MaterialCategory.IgneousIntrusiveRock);
        float soil = ObsidianPrismGateEngine.ComputeCategoryBasaltResonance(MaterialCategory.Soil);
        float unknown = ObsidianPrismGateEngine.ComputeCategoryBasaltResonance(MaterialCategory.Unknown);
        Assert.True(extrusive > gem && gem > intrusive && intrusive > soil && soil > unknown);

        // 6. Registration clamping, NaN rejection, MaxGates cap, and Reset()
        var engine = new ObsidianPrismGateEngine();
        engine.SetPhaseOffset(float.NaN);
        Assert.Equal(0.0f, engine.GlobalPrismPhaseOffsetRad);
        engine.SetPhaseOffset(-0.5f);
        Assert.InRange(engine.GlobalPrismPhaseOffsetRad, MathF.Tau - 0.51f, MathF.Tau - 0.49f);

        Assert.Equal(0u, engine.RegisterGate(new Vector3(float.NaN, 5.0f, 5.0f)));

        uint g1 = engine.RegisterGate(
            new Vector3(8.5f, 6.0f, 8.5f),
            facingYawRad: 0.25f,
            apertureWidthMeters: 99.0f,
            apertureHeightMeters: 0.1f,
            runeSealThreshold01: 1.5f,
            initialCharge01: 2.0f,
            wardRadiusMeters: 100.0f);
        Assert.NotEqual(0u, g1);
        Assert.True(engine.TryGetGate(g1, out ObsidianPrismGateNode node1));
        Assert.Equal(ObsidianPrismGateEngine.MaxApertureMeters, node1.ApertureWidthMeters);
        Assert.Equal(ObsidianPrismGateEngine.MinApertureMeters, node1.ApertureHeightMeters);
        Assert.Equal(ObsidianPrismGateEngine.MaxRuneSealThreshold01, node1.RuneSealThreshold01);
        Assert.Equal(1.0f, node1.RuneSealCharge01);
        Assert.Equal(ObsidianPrismGateEngine.MaxWardRadiusMeters, node1.WardRadiusMeters);

        Assert.True(engine.TryAttunePrismFacet(g1, 2.15f));
        Assert.True(engine.TryGetGate(g1, out node1));
        Assert.Equal(PrismRuneHarmonic.CrystallineWard, node1.RuneBand);
        Assert.False(engine.TryAttunePrismFacet(g1, float.PositiveInfinity));
        Assert.False(engine.TrySetRuneSealThreshold(g1, float.NaN));
        Assert.False(engine.TryPulseBarrier(999u, 0.2f));

        for (int i = 1; i < ObsidianPrismGateEngine.MaxGates; i++)
        {
            uint extraId = engine.RegisterGate(new Vector3(10.0f + i * 2.0f, 6.0f, 10.0f));
            Assert.NotEqual(0u, extraId);
        }
        Assert.Equal(ObsidianPrismGateEngine.MaxGates, engine.GateCount);
        Assert.Equal(0u, engine.RegisterGate(new Vector3(50.0f, 6.0f, 50.0f)));

        engine.Reset();
        Assert.Equal(0, engine.GateCount);
        Assert.Equal(0, engine.BeamCount);
        Assert.Equal(0.0f, engine.GlobalPrismPhaseOffsetRad);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.GateCount);
    }

    [Fact]
    public void FacetedRefraction_RuneSealHysteresis_AndShadowMistAttenuation_RespondToEnvironment()
    {
        // Basalt/obsidian grounded gate vs ungrounded gate
        var worldGrounded = new VoxelWorld();
        worldGrounded.SetVoxel(8, 5, 8, Voxel.CreateSolid(MaterialId.RockObsidian, 288));
        var worldUngrounded = new VoxelWorld();

        var engGrounded = new ObsidianPrismGateEngine();
        var engUngrounded = new ObsidianPrismGateEngine();

        uint gGround = engGrounded.RegisterGate(new Vector3(8.5f, 6.0f, 8.5f), initialCharge01: 0.70f);
        uint gAir = engUngrounded.RegisterGate(new Vector3(8.5f, 6.0f, 8.5f), initialCharge01: 0.70f);

        for (ulong t = 1; t <= 15; t++)
        {
            engGrounded.Step(t, worldGrounded);
            engUngrounded.Step(t, worldUngrounded);
        }

        Assert.True(engGrounded.TryGetGate(gGround, out ObsidianPrismGateNode groundedNode));
        Assert.True(engUngrounded.TryGetGate(gAir, out ObsidianPrismGateNode airNode));
        Assert.Equal((byte)1, groundedNode.HasBasaltGrounding);
        Assert.Equal((byte)0, airNode.HasBasaltGrounding);
        Assert.True(groundedNode.PrismRefractionGain01 > airNode.PrismRefractionGain01);

        // Rune-seal threshold lock with hysteresis band [0.55 * threshold, threshold]
        var worldHyst = new VoxelWorld();
        worldHyst.SetVoxel(12, 5, 12, Voxel.CreateSolid(MaterialId.RockObsidian, 288));
        var fieldHyst = new UnifiedPotentialField();
        var engineHyst = new ObsidianPrismGateEngine();

        const float threshold = 0.60f;
        uint idHyst = engineHyst.RegisterGate(
            new Vector3(12.5f, 6.0f, 12.5f),
            runeSealThreshold01: threshold,
            initialCharge01: 0.56f);

        // Below threshold initially -> unlocked
        Assert.True(engineHyst.TryGetGate(idHyst, out ObsidianPrismGateNode beforeLock));
        Assert.Equal((byte)0, beforeLock.IsRuneSealLocked);
        Assert.Equal((byte)0, beforeLock.IsBarrierEngaged);

        // Step on obsidian until charge crosses threshold (0.60) and locks
        bool lockedOnCharge = false;
        ulong tick = 1;
        for (; tick <= 240; tick++)
        {
            engineHyst.Step(tick, worldHyst, fieldHyst);
            engineHyst.TryGetGate(idHyst, out ObsidianPrismGateNode state);
            if (state.IsRuneSealLocked != 0)
            {
                lockedOnCharge = true;
                break;
            }
        }
        Assert.True(lockedOnCharge, "Expected rune seal to lock once charge crossed RuneSealThreshold01.");

        // Inject heavy shadow mist around the aperture ring so charge drains below threshold (0.60)
        // Verify hysteresis keeps the seal locked while charge remains >= 0.55 * threshold (0.33),
        // then unlocks and transitions to MistSaturated once charge falls below 0.33.
        for (int ox = -2; ox <= 2; ox++)
        {
            for (int oz = -2; oz <= 2; oz++)
            {
                for (int oy = 6; oy <= 9; oy++)
                {
                    SeedShadowMistCell(fieldHyst, 12 + ox, oy, 12 + oz, steamKg: 8.0f, mycelialCharge01: 0.95f, carbonKg: 6.0f);
                }
            }
        }

        bool observedHysteresisHold = false;
        bool observedHysteresisRelease = false;
        for (int step = 0; step < 1200; step++)
        {
            tick++;
            engineHyst.Step(tick, worldHyst, fieldHyst);
            engineHyst.TryGetGate(idHyst, out ObsidianPrismGateNode mistState);

            Assert.True(mistState.ShadowMistDensityKg > 0.5f);
            Assert.True(mistState.ShadowMistAttenuation01 < 0.65f);

            if (mistState.RuneSealCharge01 < threshold &&
                mistState.RuneSealCharge01 >= threshold * 0.55f &&
                mistState.IsRuneSealLocked != 0)
            {
                observedHysteresisHold = true;
            }

            if (mistState.RuneSealCharge01 < threshold * 0.55f && mistState.IsRuneSealLocked == 0)
            {
                observedHysteresisRelease = true;
                Assert.Equal((byte)0, mistState.IsBarrierEngaged);
                if (mistState.ShadowMistAttenuation01 < 0.35f)
                {
                    Assert.Equal(ObsidianGateSealState.MistSaturated, mistState.SealState);
                    break;
                }
            }
        }

        Assert.True(observedHysteresisHold, "Expected rune seal to remain locked inside hysteresis band.");
        Assert.True(observedHysteresisRelease, "Expected rune seal to release once charge fell below 0.55 * threshold.");
    }

    [Fact]
    public void InterGateBeams_RespectVoxelRaycastOcclusion_AndEngageLightBarrierWard()
    {
        Vector3 posA = new(6.5f, 6.0f, 8.5f);
        Vector3 posB = new(16.5f, 6.0f, 8.5f);
        Vector3 posFar = new(60.5f, 6.0f, 8.5f);

        // Unobstructed setup
        var clearWorld = new VoxelWorld();
        clearWorld.SetVoxel(6, 5, 8, Voxel.CreateSolid(MaterialId.RockObsidian, 288));
        clearWorld.SetVoxel(16, 5, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 288));

        var clearEngine = new ObsidianPrismGateEngine();
        uint clearA = clearEngine.RegisterGate(posA, initialCharge01: 0.90f, wardRadiusMeters: 14.0f);
        uint clearB = clearEngine.RegisterGate(posB, initialCharge01: 0.90f, wardRadiusMeters: 14.0f);
        clearEngine.RegisterGate(posFar, initialCharge01: 0.90f, wardRadiusMeters: 14.0f);

        for (ulong t = 1; t <= 20; t++)
        {
            clearEngine.Step(t, clearWorld);
        }

        Assert.Equal(1, clearEngine.BeamCount);
        ObsidianPrismRefractionBeam clearBeam = clearEngine.Beams[0];
        Assert.Equal(clearA, clearBeam.SourceGateId);
        Assert.Equal(clearB, clearBeam.TargetGateId);
        Assert.Equal((byte)0, clearBeam.IsTerrainOccluded);
        Assert.False(clearBeam.HasTerrainOcclusion);
        Assert.True(clearBeam.RefractionClarity01 > 0.5f);
        Assert.True(clearBeam.BarrierFlux > 2.0f);

        Assert.True(clearEngine.TryGetGate(clearA, out ObsidianPrismGateNode clearNodeA));
        Assert.Equal(1, clearNodeA.CoupledArcCount);
        Assert.True(clearNodeA.IsWardBarrierActive);
        Assert.Equal(ObsidianGateSealState.WardBarrierActive, clearNodeA.SealState);
        Assert.True(clearNodeA.LightBarrierIntegrity01 > 0.70f);

        // Transparent solid voxel along chord should NOT trigger terrain occlusion
        var glassWorld = new VoxelWorld();
        glassWorld.SetVoxel(6, 5, 8, Voxel.CreateSolid(MaterialId.RockObsidian, 288));
        glassWorld.SetVoxel(16, 5, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 288));
        glassWorld.SetVoxel(11, 8, 8, new Voxel(MaterialId.MineralSlag, 288, 0, VoxelFlags.Solid | VoxelFlags.Transparent, 0, 0));

        var glassEngine = new ObsidianPrismGateEngine();
        glassEngine.RegisterGate(posA, initialCharge01: 0.90f, wardRadiusMeters: 14.0f);
        glassEngine.RegisterGate(posB, initialCharge01: 0.90f, wardRadiusMeters: 14.0f);
        for (ulong t = 1; t <= 20; t++)
        {
            glassEngine.Step(t, glassWorld);
        }
        Assert.Equal(1, glassEngine.BeamCount);
        Assert.False(glassEngine.Beams[0].HasTerrainOcclusion);

        // Solid opaque granite wall at X=11 across chord height (Y ~ 8.5m) triggers VoxelRaycast occlusion
        var occludedWorld = new VoxelWorld();
        occludedWorld.SetVoxel(6, 5, 8, Voxel.CreateSolid(MaterialId.RockObsidian, 288));
        occludedWorld.SetVoxel(16, 5, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 288));
        for (int y = 6; y <= 11; y++)
        {
            for (int z = 7; z <= 10; z++)
            {
                occludedWorld.SetVoxel(11, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 286));
            }
        }

        var occludedEngine = new ObsidianPrismGateEngine();
        occludedEngine.RegisterGate(posA, initialCharge01: 0.90f, wardRadiusMeters: 14.0f);
        occludedEngine.RegisterGate(posB, initialCharge01: 0.90f, wardRadiusMeters: 14.0f);
        for (ulong t = 1; t <= 20; t++)
        {
            occludedEngine.Step(t, occludedWorld);
        }

        Assert.Equal(1, occludedEngine.BeamCount);
        ObsidianPrismRefractionBeam occludedBeam = occludedEngine.Beams[0];
        Assert.Equal((byte)1, occludedBeam.IsTerrainOccluded);
        Assert.True(occludedBeam.HasTerrainOcclusion);
        Assert.True(occludedBeam.RefractionClarity01 < clearBeam.RefractionClarity01 * 0.60f);
        Assert.True(occludedBeam.BarrierFlux < clearBeam.BarrierFlux * 0.60f);
    }

    [Fact]
    public void CoupledPotentialFieldAndFluxBus_PurifyShadowMist_DeterIntrusion_AndEmitCounterWard()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new ObsidianPrismGateEngine();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 gatePos = new(10.5f, 6.0f, 10.5f);
        world.SetVoxel(10, 5, 10, Voxel.CreateSolid(MaterialId.RockObsidian, 288));
        uint gateId = engine.RegisterGate(gatePos, initialCharge01: 0.92f, wardRadiusMeters: 14.0f);

        // Seed ward ring (radius ~4 voxels around (10, 7, 10)) with mycelial carbon mist & seismic intrusion stress
        for (int ox = -5; ox <= 5; ox++)
        {
            for (int oz = -5; oz <= 5; oz++)
            {
                for (int oy = 6; oy <= 8; oy++)
                {
                    if (Math.Abs(ox) >= 3 || Math.Abs(oz) >= 3)
                    {
                        SeedShadowMistCell(
                            unifiedField,
                            10 + ox,
                            oy,
                            10 + oz,
                            steamKg: 0.25f,
                            mycelialCharge01: 0.72f,
                            carbonKg: 1.40f,
                            elasticStressPa: 45.0f,
                            seismicWaveVelocity: 0.25f);
                    }
                }
            }
        }

        Assert.True(unifiedField.TryGetCell(14, 7, 10, out UnifiedCellState cellBefore));
        float initialCarbon = cellBefore.NutrientCarbonMassKg;

        for (ulong t = 1; t <= 45; t++)
        {
            if ((t % 10UL) == 1UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(gatePos, 3.5f, 12.0f, t, CausalFluxKind.KineticShockwave, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(gatePos, 2.8f, 12.0f, t, CausalFluxKind.SeismicStrain, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(gatePos, 2.2f, 12.0f, t, CausalFluxKind.StructuralCaveIn, 3));
            }

            engine.Step(t, world, unifiedField, fluxBus);
            unifiedField.StepTick(t, world, fluxBus);
        }

        Assert.True(engine.TryGetGate(gateId, out ObsidianPrismGateNode gate));
        Assert.True(gate.TotalMistClearedKg > 0.0f);
        Assert.True(gate.TotalDeterrenceImpulseNs > 0.0f);
        Assert.True(gate.IntrusionThreatFlux > 0.35f);
        Assert.Equal(ObsidianGateSealState.IntrusionDeterring, gate.SealState);
        Assert.True(gate.IsDeterringIntrusion);
        Assert.True(engine.LatestFrame.IntrusionDeterringCount >= 1);
        Assert.True(engine.LatestFrame.TotalMistClearedKg > 0.0f);
        Assert.True(engine.LatestFrame.TotalDeterrenceImpulseNs > 0.0f);

        // Verify counter-ward BioElectricSomatic pulse was emitted onto CausalFluxBus
        float counterWardFlux = fluxBus.Sample(
            gatePos + new Vector3(0.0f, gate.ApertureHeightMeters * 0.5f, 0.0f),
            CausalFluxKind.BioElectricSomatic,
            45UL);
        Assert.True(counterWardFlux > 0.0f);

        // Verify UnifiedPotentialField carbon/trophic flux was drained in the ward ring
        Assert.True(unifiedField.TryGetCell(14, 7, 10, out UnifiedCellState cellAfter));
        Assert.True(cellAfter.NutrientCarbonMassKg < initialCarbon);
    }

    [Fact]
    public void SnapshotBuffer_PublishesDoubleBufferedSnapshots_WithoutTearingOrMutation()
    {
        var world = new VoxelWorld();
        world.SetVoxel(8, 5, 8, Voxel.CreateSolid(MaterialId.RockObsidian, 288));
        world.SetVoxel(14, 5, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 288));

        var engine = new ObsidianPrismGateEngine();
        uint id1 = engine.RegisterGate(new Vector3(8.5f, 6.0f, 8.5f), initialCharge01: 0.90f);
        uint id2 = engine.RegisterGate(new Vector3(14.5f, 6.0f, 8.5f), initialCharge01: 0.85f);

        ObsidianPrismGateSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.False(initial.Initialized);

        engine.Step(1UL, world);
        ObsidianPrismGateSnapshot snap1 = engine.SnapshotBuffer.Current;
        Assert.True(snap1.Initialized);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);
        Assert.Equal(2, snap1.GateCount);
        Assert.Equal(id1, snap1.Gates[0].GateId);
        Assert.Equal(id2, snap1.Gates[1].GateId);
        Assert.Equal(engine.BeamCount, snap1.BeamCount);

        engine.Step(2UL, world);
        ObsidianPrismGateSnapshot snap2 = engine.SnapshotBuffer.Current;
        Assert.False(ReferenceEquals(snap1, snap2), "Expected DoubleBufferedSnapshot to swap to alternate back buffer.");
        Assert.Equal(2UL, snap2.Frame.MicroTickIndex);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);

        engine.Step(3UL, world);
        ObsidianPrismGateSnapshot snap3 = engine.SnapshotBuffer.Current;
        Assert.True(ReferenceEquals(snap1, snap3), "Expected DoubleBufferedSnapshot to ping-pong back to recycled buffer.");
        Assert.Equal(3UL, snap3.Frame.MicroTickIndex);

        var customSnapshot = new ObsidianPrismGateSnapshot();
        engine.CaptureSnapshot(customSnapshot);
        Assert.True(customSnapshot.Initialized);
        Assert.Equal(3UL, customSnapshot.Frame.MicroTickIndex);
        Assert.Equal(2, customSnapshot.GateCount);
        Assert.Equal(engine.BeamCount, customSnapshot.BeamCount);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new ObsidianPrismGateEngine();
        var manualSnapshot = new ObsidianPrismGateSnapshot();

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(14.5f, 6.0f, 6.5f);
        Vector3 p3 = new(6.5f, 6.0f, 14.5f);
        Vector3 p4 = new(24.5f, 6.0f, 24.5f);

        // Basalt/obsidian foundations + granite occlusion wall between p2 and p4
        world.SetVoxel(6, 5, 6, Voxel.CreateSolid(MaterialId.RockObsidian, 288));
        world.SetVoxel(14, 5, 6, Voxel.CreateSolid(MaterialId.RockBasalt, 288));
        world.SetVoxel(6, 5, 14, Voxel.CreateSolid(MaterialId.RockGranite, 288));
        world.SetVoxel(24, 5, 24, Voxel.CreateSolid(MaterialId.RockObsidian, 288));

        for (int z = 10; z <= 18; z++)
        {
            for (int y = 5; y <= 10; y++)
            {
                world.SetVoxel(19, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 286));
            }
        }

        uint id1 = engine.RegisterGate(p1, 0.0f, 2.6f, 3.2f, 0.56f, 0.90f, 14.0f, PrismRuneHarmonic.AetherRefract);
        uint id2 = engine.RegisterGate(p2, 0.5f, 2.8f, 3.4f, 0.52f, 0.86f, 14.0f, PrismRuneHarmonic.CrystallineWard);
        uint id3 = engine.RegisterGate(p3, 1.1f, 2.4f, 3.0f, 0.60f, 0.82f, 14.0f, PrismRuneHarmonic.ShadowUmbra);
        uint id4 = engine.RegisterGate(p4, 2.2f, 3.0f, 3.6f, 0.58f, 0.78f, 18.0f, PrismRuneHarmonic.ObsidianLow);

        // Pre-materialize UnifiedPotentialField chunks covering all aperture & ward-ring sampling volumes
        for (int cy = 0; cy <= 2; cy++)
        {
            for (int cx = -2; cx <= 4; cx++)
            {
                for (int cz = -2; cz <= 4; cz++)
                {
                    unifiedField.EnsureChunkSlot(cx, cy, cz);
                }
            }
        }

        SeedShadowMistCell(unifiedField, 6, 7, 6, 0.6f, 0.5f, 0.9f, 25.0f, 0.12f);
        SeedShadowMistCell(unifiedField, 14, 7, 6, 0.8f, 0.7f, 1.1f, 35.0f, 0.18f);
        SeedShadowMistCell(unifiedField, 6, 7, 14, 0.4f, 0.6f, 0.7f, 20.0f, 0.10f);
        SeedShadowMistCell(unifiedField, 24, 7, 24, 1.0f, 0.8f, 1.2f, 40.0f, 0.22f);

        // Warmup ticks prior to zero-allocation measurement
        for (ulong t = 1; t <= 60; t++)
        {
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, fluxBus);
            engine.CaptureSnapshot(manualSnapshot);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x9E3779B9U;
        for (ulong t = 61; t <= 1060; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 41UL) == 0UL)
            {
                float offset = ((rng & 7U) * 0.45f) - 1.4f;
                engine.SetPhaseOffset(offset);
            }

            if ((t % 67UL) == 0UL)
            {
                float refrac = 1.42f + ((rng & 7U) * 0.10f);
                engine.TryAttunePrismFacet(id2, refrac);
                engine.TryPulseBarrier(id1, 0.12f);
                engine.TryPulseBarrier(id3, 0.10f);
                engine.TrySetRuneSealThreshold(id4, 0.48f + ((rng & 3U) * 0.05f));
            }

            if ((t % 113UL) == 0UL)
            {
                engine.TrySetRuneSealLock(id3, (rng & 1U) == 0U);
            }

            if ((t % 29UL) == 0UL)
            {
                float mag = 5.0f + ((rng >> 8) & 15U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 10.0f, t, CausalFluxKind.KineticShockwave, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p3, mag * 0.70f, 10.0f, t, CausalFluxKind.SeismicStrain, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(p4, mag * 0.55f, 12.0f, t, CausalFluxKind.StructuralCaveIn, 3));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, fluxBus);
            engine.CaptureSnapshot(manualSnapshot);
            ObsidianPrismGateSnapshot published = engine.SnapshotBuffer.Current;

            ref readonly ObsidianPrismGateSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActiveGateCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.GateCount == 4);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(float.IsFinite(frame.MeanPrismRefractionGain01) && frame.MeanPrismRefractionGain01 >= 0.0f && frame.MeanPrismRefractionGain01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanRuneSealCharge01) && frame.MeanRuneSealCharge01 >= 0.0f && frame.MeanRuneSealCharge01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanShadowMistAttenuation01) && frame.MeanShadowMistAttenuation01 >= 0.0f && frame.MeanShadowMistAttenuation01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanLightBarrierIntegrity01) && frame.MeanLightBarrierIntegrity01 >= 0.0f && frame.MeanLightBarrierIntegrity01 <= 1.0f);
            Assert.True(float.IsFinite(frame.TotalDeterrenceImpulseNs) && frame.TotalDeterrenceImpulseNs >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalMistClearedKg) && frame.TotalMistClearedKg >= 0.0f);
            Assert.True(float.IsFinite(frame.GlobalPrismPhaseRad));

            for (int i = 0; i < published.GateCount; i++)
            {
                ref readonly ObsidianPrismGateNode gate = ref published.Gates[i];
                Assert.True(float.IsFinite(gate.PrismRefractionGain01) && gate.PrismRefractionGain01 >= 0.0f && gate.PrismRefractionGain01 <= 1.0f);
                Assert.True(float.IsFinite(gate.RuneSealCharge01) && gate.RuneSealCharge01 >= 0.0f && gate.RuneSealCharge01 <= 1.0f);
                Assert.True(float.IsFinite(gate.ShadowMistAttenuation01) && gate.ShadowMistAttenuation01 >= 0.0f && gate.ShadowMistAttenuation01 <= 1.0f);
                Assert.True(float.IsFinite(gate.LightBarrierIntegrity01) && gate.LightBarrierIntegrity01 >= 0.0f && gate.LightBarrierIntegrity01 <= 1.0f);
                Assert.True(float.IsFinite(gate.TotalDeterrenceImpulseNs) && gate.TotalDeterrenceImpulseNs >= 0.0f);
                Assert.True(float.IsFinite(gate.TotalMistClearedKg) && gate.TotalMistClearedKg >= 0.0f);
            }

            for (int b = 0; b < published.BeamCount; b++)
            {
                ref readonly ObsidianPrismRefractionBeam beam = ref published.Beams[b];
                Assert.True(float.IsFinite(beam.RefractionClarity01) && beam.RefractionClarity01 >= 0.0f && beam.RefractionClarity01 <= 1.0f);
                Assert.True(float.IsFinite(beam.BarrierFlux) && beam.BarrierFlux >= 0.0f);
                Assert.True(float.IsFinite(beam.BeamLengthMeters) && beam.BeamLengthMeters >= 0.0f);
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(engine.TryGetGate(id1, out _));
        Assert.True(engine.TryGetGate(id4, out _));
    }
}
