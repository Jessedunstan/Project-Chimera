using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class AetherKilnRetortEngineTests
{
    private static VoxelWorld BuildKilnHearthWorld(
        Vector3 kilnPos,
        bool includeMagmaHearth = false,
        bool floodChamber = false)
    {
        var world = new VoxelWorld();
        int bx = (int)MathF.Floor(kilnPos.X);
        int by = (int)MathF.Floor(kilnPos.Y);
        int bz = (int)MathF.Floor(kilnPos.Z);

        var brick = Voxel.CreateSolid(MaterialId.SoilClay, 310);
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                world.SetVoxel(bx + dx, by - 1, bz + dz, brick);
            }
        }

        if (includeMagmaHearth)
        {
            world.SetVoxel(
                bx + 1,
                by - 1,
                bz,
                new Voxel(MaterialId.LiquidMagma, 1340, 0, VoxelFlags.Fluid | VoxelFlags.Emissive, 0, 220));
        }

        if (floodChamber)
        {
            var floodWater = Voxel.CreateFluid(MaterialId.LiquidWater, 290, 0, 6);
            world.SetVoxel(bx, by, bz, floodWater);
        }

        return world;
    }

    [Fact]
    public void RegisterKilnAndInitialSnapshot_PopulatesDefaultsRejectsInvalidInputsAndResetsCleanly()
    {
        var engine = new AetherKilnRetortEngine();

        Assert.Equal(0, engine.KilnCount);
        Assert.Equal(0, engine.EventCount);
        Assert.False(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.KilnCount);

        // Invalid NaN/Infinity positions must be rejected
        Assert.Equal(0u, engine.RegisterKiln(new Vector3(float.NaN, 10.0f, 10.0f)));
        Assert.Equal(0u, engine.RegisterKiln(new Vector3(10.0f, float.PositiveInfinity, 10.0f)));

        Vector3 pos = new(12.5f, 20.0f, 12.5f);
        uint id = engine.RegisterKiln(
            pos,
            facingYawRad: 0.75f,
            quartzCharge: AetherKilnQuartzCharge.AetherQuartz,
            crucibleChargeMassKg: 34.0f,
            baseBurnerHeatWatts: 46000.0f,
            initialDomeTempK: 1510.0f,
            initialCrucibleTempK: 1470.0f,
            bellowsCycleHz: 1.15f,
            chimneyHeightMeters: 5.2f,
            draftDiscipline: AetherKilnDraftDiscipline.TwinBellowsSteady);

        Assert.True(id != 0u);
        Assert.Equal(1, engine.KilnCount);
        Assert.True(engine.TryGetKiln(id, out AetherKilnRetortNode node));
        Assert.Equal(id, node.KilnId);
        Assert.Equal(pos, node.Position);
        Assert.Equal(34.0f, node.CrucibleChargeMassKg, precision: 3);
        Assert.Equal(1510.0f, node.DomeTempK, precision: 2);
        Assert.Equal(1470.0f, node.CrucibleTempK, precision: 2);
        Assert.Equal(MathF.PI, node.RightBellowsPhaseRad - node.LeftBellowsPhaseRad, precision: 4);
        Assert.Equal((byte)1, node.IsActive);
        Assert.True(node.IsCrucibleMolten);

        // NaN mutators must fail cleanly without corrupting node state
        Assert.False(engine.SetBellowsRate(id, float.NaN));
        Assert.False(engine.PumpRunicBellows(id, float.PositiveInfinity));
        Assert.False(engine.StokeKilnBurner(id, float.NegativeInfinity));
        Assert.False(engine.TriggerAnnealShockWave(id, float.NaN));
        Assert.False(engine.TryGetKiln(9999u, out _));

        // Capture snapshot into caller buffer & verify initial snapshot parity
        var snap = new AetherKilnRetortSnapshot();
        engine.Step(1UL);
        engine.CaptureSnapshot(snap);
        AetherKilnRetortSnapshot published = engine.SnapshotBuffer.Current;
        Assert.True(published.Initialized);
        Assert.Equal(1, published.KilnCount);
        Assert.Equal(1UL, published.Frame.MicroTickIndex);
        Assert.Equal(published.Frame.ActiveKilnCount, snap.Frame.ActiveKilnCount);
        Assert.Equal(id, published.Kilns[0].KilnId);

        // Capacity limit: MaxKilns = 16
        for (int i = 1; i < AetherKilnRetortEngine.MaxKilns; i++)
        {
            uint extraId = engine.RegisterKiln(new Vector3(20.0f + (i * 4.0f), 20.0f, 12.5f));
            Assert.True(extraId != 0u);
        }
        Assert.Equal(AetherKilnRetortEngine.MaxKilns, engine.KilnCount);
        Assert.Equal(0u, engine.RegisterKiln(new Vector3(120.0f, 20.0f, 12.5f)));

        // Reset clears all kilns and publishes empty snapshot
        engine.Reset();
        Assert.Equal(0, engine.KilnCount);
        Assert.Equal(0, engine.EventCount);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.KilnCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.Frame.ActiveKilnCount);
    }

    [Fact]
    public void TwinRunicBellowsStokingAndHeroPump_RaisesDraftPressureDomeAndCrucibleTemp()
    {
        var engine = new AetherKilnRetortEngine();
        Vector3 bankedPos = new(10.5f, 20.0f, 10.5f);
        Vector3 stokedPos = new(24.5f, 20.0f, 10.5f);

        uint bankedId = engine.RegisterKiln(
            bankedPos,
            quartzCharge: AetherKilnQuartzCharge.RawSilicaSand,
            baseBurnerHeatWatts: 18000.0f,
            initialDomeTempK: 920.0f,
            initialCrucibleTempK: 860.0f,
            bellowsCycleHz: 0.70f,
            draftDiscipline: AetherKilnDraftDiscipline.BankedEmbers);

        uint stokedId = engine.RegisterKiln(
            stokedPos,
            quartzCharge: AetherKilnQuartzCharge.RawSilicaSand,
            baseBurnerHeatWatts: 85000.0f,
            initialDomeTempK: 920.0f,
            initialCrucibleTempK: 860.0f,
            bellowsCycleHz: 1.50f,
            draftDiscipline: AetherKilnDraftDiscipline.ForcedGaleDraft);

        var world = BuildKilnHearthWorld(bankedPos);
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                world.SetVoxel(24 + dx, 19, 10 + dz, Voxel.CreateSolid(MaterialId.SoilClay, 310));
            }
        }

        Assert.True(engine.PumpRunicBellows(stokedId, 0.95f));

        bool sawBellowsEvent = false;
        bool sawHeroPumpEvent = false;
        bool sawConvectionSurge = false;
        Span<AetherKilnRetortEvent> eventScratch = stackalloc AetherKilnRetortEvent[AetherKilnRetortEngine.MaxEvents];

        for (ulong t = 1; t <= 420; t++)
        {
            if ((t % 30UL) == 0UL)
            {
                engine.PumpRunicBellows(stokedId, 0.90f);
            }
            engine.StepHeroProximityInteraction(stokedPos + new Vector3(1.2f, 0.0f, 0.0f), pumpContactActive: true, t);
            engine.Step(t, world);

            // Twin bellows remain 180 degrees out of phase
            ref readonly AetherKilnRetortNode sNode = ref engine.Kilns[1];
            float phaseDiff = MathF.Abs(((sNode.RightBellowsPhaseRad - sNode.LeftBellowsPhaseRad + MathF.Tau) % MathF.Tau) - MathF.PI);
            Assert.True(phaseDiff < 1e-3f);

            int drained = engine.DrainEvents(eventScratch);
            for (int i = 0; i < drained; i++)
            {
                switch (eventScratch[i].Kind)
                {
                    case AetherKilnRetortEventKind.BellowsStroke: sawBellowsEvent = true; break;
                    case AetherKilnRetortEventKind.HeroBellowsPump: sawHeroPumpEvent = true; break;
                    case AetherKilnRetortEventKind.ChimneyConvectionSurge: sawConvectionSurge = true; break;
                }
            }
        }

        Assert.True(engine.TryGetKiln(bankedId, out AetherKilnRetortNode banked));
        Assert.True(engine.TryGetKiln(stokedId, out AetherKilnRetortNode stoked));

        Assert.True(stoked.DraftAirflowKgPerSec > banked.DraftAirflowKgPerSec * 2.0f);
        Assert.True(stoked.FluePressureKPa > AetherKilnRetortEngine.AtmosphericPressureKPa);
        Assert.True(stoked.FluePressureKPa > banked.FluePressureKPa);
        Assert.True(stoked.CombustionHeatWatts > banked.CombustionHeatWatts * 3.0f);
        Assert.True(stoked.DomeTempK > 920.0f);
        Assert.True(stoked.CrucibleTempK > 860.0f);
        Assert.True(stoked.DomeTempK > banked.DomeTempK);
        Assert.True(stoked.CrucibleTempK > banked.CrucibleTempK);
        Assert.True(stoked.IsConvecting);
        Assert.True(stoked.ChimneyDraftVelocityMps > banked.ChimneyDraftVelocityMps);
        Assert.True(stoked.UpdraftConvectionWatts > banked.UpdraftConvectionWatts);
        Assert.True(sawBellowsEvent);
        Assert.True(sawHeroPumpEvent);
        Assert.True(sawConvectionSurge);

        int activePlumes = 0;
        for (int p = 0; p < engine.Plumes.Length; p++)
        {
            if (engine.Plumes[p].IsActive != 0 && engine.Plumes[p].SourceKilnId == stokedId)
            {
                activePlumes++;
            }
        }
        Assert.True(activePlumes >= 1);
    }

    [Fact]
    public void QuartzChargeLiquefactionAndSlagTapping_MeltsChargeLowersViscosityAndSolidifiesBeads()
    {
        var engine = new AetherKilnRetortEngine();
        Vector3 pos = new(14.5f, 20.0f, 14.5f);
        var world = BuildKilnHearthWorld(pos, includeMagmaHearth: true);

        uint id = engine.RegisterKiln(
            pos,
            quartzCharge: AetherKilnQuartzCharge.ObsidianFrit,
            crucibleChargeMassKg: 12.0f,
            baseBurnerHeatWatts: 110000.0f,
            initialDomeTempK: 1740.0f,
            initialCrucibleTempK: 1120.0f,
            bellowsCycleHz: 1.65f,
            draftDiscipline: AetherKilnDraftDiscipline.ForcedGaleDraft);

        Assert.True(engine.TryGetKiln(id, out AetherKilnRetortNode initial));
        Assert.False(initial.IsCrucibleMolten);
        float initialViscosity = initial.CrucibleViscosityPaS;

        bool sawLiquefiedEvent = false;
        bool sawMoltenState = false;
        Span<AetherKilnRetortEvent> eventScratch = stackalloc AetherKilnRetortEvent[AetherKilnRetortEngine.MaxEvents];

        for (ulong t = 1; t <= 4200; t++)
        {
            engine.Step(t, world);
            int drained = engine.DrainEvents(eventScratch);
            for (int i = 0; i < drained; i++)
            {
                if (eventScratch[i].Kind == AetherKilnRetortEventKind.CrucibleLiquefied)
                {
                    sawLiquefiedEvent = true;
                }
            }
            if (engine.Kilns[0].IsCrucibleMolten && engine.Kilns[0].CompletedBatchesCount >= 1u)
            {
                sawMoltenState = true;
                break;
            }
        }

        ref readonly AetherKilnRetortNode molten = ref engine.Kilns[0];
        Assert.True(sawMoltenState, "Expected quartz charge to liquefy and complete at least one glass batch.");
        Assert.True(sawLiquefiedEvent, "Expected CrucibleLiquefied event upon crossing molten threshold.");
        Assert.True(molten.CrucibleMeltFraction01 >= 0.50f);
        Assert.True(molten.CrucibleViscosityPaS < initialViscosity * 0.25f);
        Assert.True(molten.RetortVaporPressureKPa > AetherKilnRetortEngine.AtmosphericPressureKPa);
        Assert.True(molten.RetortDistillateYieldKg > 0.0f);
        Assert.True(molten.SlagPoolMassKg + molten.TotalSlagTappedKg > initial.SlagPoolMassKg);

        // Trigger slag tap & verify vitrified slag stream nodes + solidification
        float preTapSlagKg = molten.TotalSlagTappedKg;
        Assert.True(engine.TriggerSlagTap(id, tapDurationSec: 2.2f));
        bool sawTapOpen = false;
        bool sawTapSolidified = false;
        bool sawActiveSlagStream = false;
        bool sawSolidifiedBead = false;

        for (ulong t = 4201; t <= 4560; t++)
        {
            engine.Step(t, world);
            int drained = engine.DrainEvents(eventScratch);
            for (int i = 0; i < drained; i++)
            {
                if (eventScratch[i].Kind == AetherKilnRetortEventKind.SlagTapOpened) sawTapOpen = true;
                if (eventScratch[i].Kind == AetherKilnRetortEventKind.SlagTapSolidified) sawTapSolidified = true;
            }

            for (int s = 0; s < engine.SlagStreams.Length; s++)
            {
                ref readonly AetherKilnSlagStreamNode sn = ref engine.SlagStreams[s];
                if (sn.IsActive != 0 && sn.SourceKilnId == id)
                {
                    sawActiveSlagStream = true;
                    if (sn.IsSolidifiedBead != 0 && sn.Vitrification01 > 0.0f)
                    {
                        sawSolidifiedBead = true;
                    }
                }
            }
        }

        ref readonly AetherKilnRetortNode tapped = ref engine.Kilns[0];
        Assert.True(tapped.TotalSlagTappedKg > preTapSlagKg + 0.5f);
        Assert.True(tapped.VitrifiedGlazeMassKg > 0.4f);
        Assert.True(sawActiveSlagStream);
        Assert.True(sawSolidifiedBead);
        Assert.True(sawTapSolidified || sawTapOpen);

        // Emptying crucible charge clears mass and molten state
        Assert.True(engine.LoadQuartzCharge(id, AetherKilnQuartzCharge.Empty));
        engine.Step(4561, world);
        Assert.Equal(0.0f, engine.Kilns[0].CrucibleChargeMassKg);
        Assert.Equal(0.0f, engine.Kilns[0].CrucibleMeltFraction01);
        Assert.False(engine.Kilns[0].IsCrucibleMolten);
    }

    [Fact]
    public void ThermalShockAnnealWaveAndFloodChoke_EmitsExpandingWaveAndQuenchesDome()
    {
        var engine = new AetherKilnRetortEngine();
        Vector3 pos = new(10.5f, 20.0f, 10.5f);
        var dryWorld = BuildKilnHearthWorld(pos);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        uint id = engine.RegisterKiln(
            pos,
            quartzCharge: AetherKilnQuartzCharge.StarlightCrystal,
            baseBurnerHeatWatts: 42000.0f,
            initialDomeTempK: 1580.0f,
            initialCrucibleTempK: 1520.0f);

        float preAnnealCrucibleK = engine.Kilns[0].CrucibleTempK;
        Assert.True(engine.TriggerAnnealShockWave(id, 0.92f));

        engine.Step(1UL, dryWorld, unifiedField: unifiedField, fluxBus: fluxBus);

        ref readonly AetherKilnRetortNode afterWave = ref engine.Kilns[0];
        Assert.Equal(1u, afterWave.AnnealWaveCount);
        Assert.True(afterWave.AnnealTempGradientK > 100.0f);
        Assert.True(afterWave.AnnealStressRelief01 > 0.10f && afterWave.AnnealStressRelief01 < 1.0f);
        Assert.True(afterWave.CrucibleTempK < preAnnealCrucibleK);
        Assert.Equal(AetherKilnRetortState.AnnealShockWave, afterWave.OperationalState);

        // Find active anneal wave and verify expansion + amplitude decay over 20 ticks
        int waveIdx = -1;
        for (int w = 0; w < engine.AnnealWaves.Length; w++)
        {
            if (engine.AnnealWaves[w].IsActive != 0 && engine.AnnealWaves[w].SourceKilnId == id)
            {
                waveIdx = w;
                break;
            }
        }
        Assert.True(waveIdx >= 0, "Expected active AetherKilnAnnealWaveNode after trigger.");
        float radiusT1 = engine.AnnealWaves[waveIdx].RadiusMeters;
        float ampT1 = engine.AnnealWaves[waveIdx].Amplitude01;

        bool sawAnnealEvent = false;
        Span<AetherKilnRetortEvent> events = stackalloc AetherKilnRetortEvent[AetherKilnRetortEngine.MaxEvents];
        int drained = engine.DrainEvents(events);
        for (int i = 0; i < drained; i++)
        {
            if (events[i].Kind == AetherKilnRetortEventKind.ThermalShockAnneal) sawAnnealEvent = true;
        }
        Assert.True(sawAnnealEvent);

        bool sawAnnealSteamPlume = false;
        for (int p = 0; p < engine.Plumes.Length; p++)
        {
            if (engine.Plumes[p].IsActive != 0 && engine.Plumes[p].IsAnnealSteamBurst != 0)
            {
                sawAnnealSteamPlume = true;
                break;
            }
        }
        Assert.True(sawAnnealSteamPlume, "Expected anneal steam burst plume.");

        float shockwaveFlux = fluxBus.Sample(pos + new Vector3(0.0f, 1.15f, 0.0f), CausalFluxKind.KineticShockwave, 1UL);
        Assert.True(shockwaveFlux > 0.5f);

        for (ulong t = 2; t <= 22; t++)
        {
            engine.Step(t, dryWorld, unifiedField: unifiedField, fluxBus: fluxBus);
        }

        Assert.True(engine.AnnealWaves[waveIdx].IsActive != 0);
        Assert.True(engine.AnnealWaves[waveIdx].RadiusMeters > radiusT1 + 1.0f);
        Assert.True(engine.AnnealWaves[waveIdx].Amplitude01 < ampT1);

        // Flooding chamber chokes kiln cleanly
        var floodedWorld = BuildKilnHearthWorld(pos, floodChamber: true);
        engine.Step(23UL, floodedWorld, unifiedField: unifiedField, fluxBus: fluxBus);
        Assert.Equal((byte)1, engine.Kilns[0].IsFloodedChoked);
        Assert.Equal(AetherKilnRetortState.WaterChoked, engine.Kilns[0].OperationalState);
    }

    [Fact]
    public void ResolveHeroCollision_SupportsHearthPlinthStepUpDomePushOutAndFarBypass()
    {
        var engine = new AetherKilnRetortEngine();
        Vector3 kilnPos = new(16.0f, 20.0f, 16.0f);
        uint id = engine.RegisterKiln(kilnPos);
        Assert.True(id != 0u);

        // 1. Hero stepping onto low refractory hearth plinth lip (0.36m above kiln base, radius between 0.72 and 1.52)
        Vector3 plinthHeroPos = kilnPos + new Vector3(1.05f, 0.30f, 0.0f);
        Vector3 plinthHeroVel = new(0.0f, -1.2f, 0.0f);
        bool plinthGrounded = false;
        bool plinthHit = engine.ResolveHeroCollision(ref plinthHeroPos, ref plinthHeroVel, ref plinthGrounded);

        Assert.True(plinthHit);
        Assert.True(plinthGrounded);
        Assert.Equal(kilnPos.Y + 0.36f, plinthHeroPos.Y, precision: 3);
        Assert.Equal(0.0f, plinthHeroVel.Y, precision: 4);

        // 2. Hero colliding horizontally with solid kiln dome body
        Vector3 bodyHeroPos = kilnPos + new Vector3(0.65f, 1.10f, 0.0f);
        Vector3 bodyHeroVel = new(-3.5f, 0.0f, 1.0f);
        bool bodyGrounded = true;
        bool bodyHit = engine.ResolveHeroCollision(ref bodyHeroPos, ref bodyHeroVel, ref bodyGrounded);

        Assert.True(bodyHit);
        Assert.True(bodyHeroPos.X > kilnPos.X + 0.90f);
        Assert.True(bodyHeroVel.X >= 0.0f);
        Assert.Equal(1.0f, bodyHeroVel.Z, precision: 4);

        // 3. Hero far away does not collide
        Vector3 farPos = kilnPos + new Vector3(6.0f, 0.5f, 6.0f);
        Vector3 farVel = new(-1.0f, 0.0f, 0.0f);
        bool farGrounded = true;
        bool farHit = engine.ResolveHeroCollision(ref farPos, ref farVel, ref farGrounded);

        Assert.False(farHit);
        Assert.Equal(kilnPos + new Vector3(6.0f, 0.5f, 6.0f), farPos);
        Assert.Equal(new Vector3(-1.0f, 0.0f, 0.0f), farVel);
    }

    [Fact]
    public void SubsystemsCouplingAndDoubleBufferedSnapshot_PropagateHeatAndMaintainParity()
    {
        var engine = new AetherKilnRetortEngine();
        Vector3 pos = new(12.5f, 20.0f, 12.5f);
        var world = BuildKilnHearthWorld(pos, includeMagmaHearth: true);

        var dfThermo = new DfThermodynamicsEngine(24, 24, 24);
        dfThermo.InitializeGeothermalGradient();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachDfThermodynamics(dfThermo, gridAnchorWorld: pos);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        uint id = engine.RegisterKiln(
            pos,
            quartzCharge: AetherKilnQuartzCharge.RunicGlaze,
            baseBurnerHeatWatts: 64000.0f,
            initialDomeTempK: 1620.0f,
            initialCrucibleTempK: 1490.0f,
            draftDiscipline: AetherKilnDraftDiscipline.SlagTapPurge);
        Assert.True(id != 0u);

        int lx = dfThermo.SizeX / 2;
        int ly = 1;
        int lz = dfThermo.SizeZ / 2;
        float initialDfTempUrist = dfThermo.GetCell(lx, ly, lz).TemperatureUrist;

        // Inbound thermal flux from adjacent forge
        fluxBus.Emit(CausalFluxQuantum.Create(pos + new Vector3(2.0f, 0.0f, 0.0f), 7.5f, 14.0f, 1UL, CausalFluxKind.Thermal, sourcePillarId: 11));

        float sampledThermal = 0.0f;
        for (ulong t = 1; t <= 160; t++)
        {
            engine.Step(t, world, dfThermo, fluxBus, unifiedField);
            dfThermo.Step(t);
            sampledThermal = MathF.Max(sampledThermal, fluxBus.Sample(pos + new Vector3(0.0f, 2.6f, 0.0f), CausalFluxKind.Thermal, t));
        }

        ref readonly AetherKilnRetortNode coupled = ref engine.Kilns[0];
        Assert.Equal((byte)1, coupled.IsAnchoredInBrickOrStone);
        Assert.Equal((byte)1, coupled.HasMagmaHearthBelow);
        Assert.True(coupled.CoupledVoxelsCount >= 18);

        float finalDfTempUrist = dfThermo.GetCell(lx, ly, lz).TemperatureUrist;
        Assert.True(finalDfTempUrist > initialDfTempUrist + 15.0f);
        Assert.True(sampledThermal > 0.2f);

        Assert.True(unifiedField.TryGetCell(12, 21, 12, out UnifiedCellState uCell));
        Assert.True(uCell.ThermalEnthalpyJ > 0.0f);

        // SnapshotBuffer.Current parity with LatestFrame & CaptureSnapshot
        AetherKilnRetortSnapshot published = engine.SnapshotBuffer.Current;
        var scratch = new AetherKilnRetortSnapshot();
        engine.CaptureSnapshot(scratch);

        Assert.True(published.Initialized);
        Assert.Equal(160UL, published.Frame.MicroTickIndex);
        Assert.Equal(engine.LatestFrame.ActiveKilnCount, published.Frame.ActiveKilnCount);
        Assert.Equal(engine.LatestFrame.TotalSlagTappedKg, published.Frame.TotalSlagTappedKg);
        Assert.Equal(engine.LatestFrame.TotalDistillateYieldKg, published.Frame.TotalDistillateYieldKg);
        Assert.Equal(engine.LatestFrame.MeanDomeTempK, published.Frame.MeanDomeTempK);
        Assert.Equal(engine.LatestFrame.PeakCrucibleTempK, published.Frame.PeakCrucibleTempK);
        Assert.Equal(published.Frame.TotalSlagTappedKg, scratch.Frame.TotalSlagTappedKg);
        Assert.Equal(published.KilnCount, scratch.KilnCount);
        Assert.Equal(coupled.DomeTempK, published.Kilns[0].DomeTempK);
    }

    [Fact]
    public void ChaosFuzzing1000Ticks_SnapshotParityAndZeroHeapAllocation()
    {
        var engine = new AetherKilnRetortEngine();
        Vector3 k1Pos = new(10.5f, 20.0f, 10.5f);
        Vector3 k2Pos = new(16.5f, 20.0f, 16.5f);
        var world = BuildKilnHearthWorld(k1Pos, includeMagmaHearth: true);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                world.SetVoxel(16 + dx, 19, 16 + dz, Voxel.CreateSolid(MaterialId.RockGranite, 310));
            }
        }

        var dfThermo = new DfThermodynamicsEngine(24, 24, 24);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachDfThermodynamics(dfThermo, k1Pos);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        uint k1 = engine.RegisterKiln(
            k1Pos,
            quartzCharge: AetherKilnQuartzCharge.AetherQuartz,
            baseBurnerHeatWatts: 72000.0f,
            initialDomeTempK: 1550.0f,
            initialCrucibleTempK: 1440.0f,
            draftDiscipline: AetherKilnDraftDiscipline.TwinBellowsSteady);

        uint k2 = engine.RegisterKiln(
            k2Pos,
            quartzCharge: AetherKilnQuartzCharge.ObsidianFrit,
            baseBurnerHeatWatts: 88000.0f,
            initialDomeTempK: 1620.0f,
            initialCrucibleTempK: 1380.0f,
            draftDiscipline: AetherKilnDraftDiscipline.ForcedGaleDraft);

        Assert.True(k1 != 0u && k2 != 0u);

        var snapshotScratch = new AetherKilnRetortSnapshot();
        Span<AetherKilnRetortEvent> eventScratch = stackalloc AetherKilnRetortEvent[AetherKilnRetortEngine.MaxEvents];

        Vector3 heroPos = k1Pos + new Vector3(1.1f, 0.4f, 0.0f);
        Vector3 heroVel = new(-0.2f, -0.4f, 0.1f);
        bool heroGrounded = false;

        // Warmup ticks to initialize all internal buffers and potential field cells
        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t, world, dfThermo, fluxBus, unifiedField);
            dfThermo.Step(t);
            _ = engine.DrainEvents(eventScratch);
            engine.CaptureSnapshot(snapshotScratch);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        long allocStep = 0L;
        long allocDf = 0L;
        long allocAssert = 0L;

        uint rng = 0xA37E4911u;
        for (ulong t = 121; t <= 1120; t++)
        {
            rng = (rng * 1664525u) + 1013904223u;

            if ((t % 37UL) == 0UL)
            {
                engine.SetDraftDiscipline(k1, (AetherKilnDraftDiscipline)(rng % 5u));
                engine.SetBellowsRate(k1, 0.25f + (((rng >> 4) & 255u) / 100.0f));
                engine.StokeKilnBurner(k2, 12000.0f + ((rng >> 8) & 65535u));
                engine.PumpRunicBellows(k1, 0.35f + (((rng >> 12) & 127u) / 200.0f));
            }
            if ((t % 89UL) == 0UL)
            {
                engine.TriggerSlagTap(k2, 2.0f);
                engine.TriggerAnnealShockWave(k1, 0.85f);
            }
            if ((t % 175UL) == 0UL)
            {
                AetherKilnQuartzCharge nextCharge = (AetherKilnQuartzCharge)(1u + ((rng >> 16) % 5u));
                engine.LoadQuartzCharge(k1, nextCharge, 18.0f + (rng & 15u), 1250.0f + ((rng >> 6) & 255u));
            }

            heroPos = k1Pos + new Vector3(0.8f + ((rng & 15u) * 0.05f), 0.35f, 0.1f);
            heroVel = new Vector3(-0.3f, -0.2f, 0.0f);
            engine.StepHeroProximityInteraction(heroPos, pumpContactActive: (t & 1UL) == 0UL, t);
            _ = engine.ResolveHeroCollision(ref heroPos, ref heroVel, ref heroGrounded);

            long b0 = GC.GetAllocatedBytesForCurrentThread();
            engine.Step(t, world, dfThermo, fluxBus, unifiedField);
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            dfThermo.Step(t);
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            _ = engine.DrainEvents(eventScratch);

            AetherKilnRetortSnapshot published = engine.SnapshotBuffer.Current;
            ref readonly AetherKilnRetortSnapshotFrame latest = ref engine.LatestFrame;

            Assert.True(published.Initialized);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(latest.MicroTickIndex == published.Frame.MicroTickIndex);
            Assert.True(latest.ActiveKilnCount == published.Frame.ActiveKilnCount);
            Assert.True(latest.TotalBatchesCompleted == published.Frame.TotalBatchesCompleted);
            Assert.True(latest.TotalAnnealWaves == published.Frame.TotalAnnealWaves);
            Assert.True(latest.MeanDomeTempK == published.Frame.MeanDomeTempK);
            Assert.True(latest.PeakCrucibleTempK == published.Frame.PeakCrucibleTempK);
            Assert.True(latest.TotalSlagTappedKg == published.Frame.TotalSlagTappedKg);
            Assert.True(latest.TotalDistillateYieldKg == published.Frame.TotalDistillateYieldKg);
            Assert.True(latest.CoupledVoxelsStepped == published.Frame.CoupledVoxelsStepped);
            Assert.True(published.KilnCount == 2);

            for (int i = 0; i < published.KilnCount; i++)
            {
                ref readonly AetherKilnRetortNode kn = ref published.Kilns[i];
                Assert.True(float.IsFinite(kn.DomeTempK));
                Assert.True(float.IsFinite(kn.CrucibleTempK));
                Assert.True(float.IsFinite(kn.CrucibleMeltFraction01));
                Assert.True(float.IsFinite(kn.CrucibleViscosityPaS));
                Assert.True(float.IsFinite(kn.DraftAirflowKgPerSec));
                Assert.True(float.IsFinite(kn.FluePressureKPa));
                Assert.True(float.IsFinite(kn.ChimneyDraftVelocityMps));
                Assert.True(float.IsFinite(kn.UpdraftConvectionWatts));
                Assert.True(float.IsFinite(kn.SlagPoolMassKg));
                Assert.True(float.IsFinite(kn.TotalSlagTappedKg));
                Assert.True(float.IsFinite(kn.AnnealWaveIntensity01));
                Assert.True(float.IsFinite(kn.AnnealTempGradientK));
                Assert.True(kn.CrucibleMeltFraction01 >= 0.0f && kn.CrucibleMeltFraction01 <= 1.0f);
            }

            for (int p = 0; p < published.PlumeCount; p++)
            {
                ref readonly AetherKilnConvectionPlumeNode pn = ref published.Plumes[p];
                Assert.True(float.IsFinite(pn.UpdraftVelocityMps));
                Assert.True(float.IsFinite(pn.PlumeTempK));
            }

            for (int s = 0; s < published.SlagStreamCount; s++)
            {
                ref readonly AetherKilnSlagStreamNode sn = ref published.SlagStreams[s];
                Assert.True(float.IsFinite(sn.Position.X) && float.IsFinite(sn.Position.Y) && float.IsFinite(sn.Position.Z));
                Assert.True(float.IsFinite(sn.TempK));
                Assert.True(float.IsFinite(sn.Vitrification01));
            }

            for (int w = 0; w < published.AnnealWaveCount; w++)
            {
                ref readonly AetherKilnAnnealWaveNode wn = ref published.AnnealWaves[w];
                Assert.True(float.IsFinite(wn.RadiusMeters));
                Assert.True(float.IsFinite(wn.Amplitude01));
            }

            engine.CaptureSnapshot(snapshotScratch);
            Assert.True(published.Frame.TotalSlagTappedKg == snapshotScratch.Frame.TotalSlagTappedKg);
            long b3 = GC.GetAllocatedBytesForCurrentThread();

            allocStep += (b1 - b0);
            allocDf += (b2 - b1);
            allocAssert += (b3 - b2);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = allocAfter - allocBefore;
        Assert.True(delta == 0L, $"AetherKilnRetort 1,000-tick GC delta={delta} (engine.Step={allocStep}, dfThermo={allocDf}, assert={allocAssert}).");
    }
}
