using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class BasaltSlagGranulatorEngineTests
{
    private static void SeedMagmaHearth(VoxelWorld world, int bx, int by, int bz)
    {
        world.SetVoxel(bx, by - 1, bz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1460));
        world.SetVoxel(bx + 1, by - 1, bz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1440));
        world.SetVoxel(bx - 1, by - 1, bz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1440));
        world.SetVoxel(bx, by - 1, bz + 1, Voxel.CreateFluid(MaterialId.LiquidMagma, 1440));
        world.SetVoxel(bx, by - 1, bz - 1, Voxel.CreateFluid(MaterialId.LiquidMagma, 1440));
    }

    private static void SeedUnifiedCell(
        UnifiedPotentialField field,
        int wx,
        int wy,
        int wz,
        float tempK,
        float enthalpyJ,
        float waterMassKg = 0.0f)
    {
        field.SetCell(wx, wy, wz, new UnifiedCellState
        {
            TemperatureKelvin = tempK,
            ThermalEnthalpyJ = enthalpyJ,
            WaterMassKg = waterMassKg,
            Flags = (ushort)UnifiedCellFlags.Active
        });
    }

    [Fact]
    public void RegistrationBounds_Mutators_AndReset_AreDeterministicAndClamped()
    {
        var engine = new BasaltSlagGranulatorEngine();

        // Non-finite positions rejected
        Assert.Equal(0u, engine.RegisterGranulator(new Vector3(float.NaN, 6.0f, 6.0f)));
        Assert.Equal(0u, engine.RegisterGranulator(new Vector3(6.0f, float.PositiveInfinity, 6.0f)));
        Assert.Equal(0u, engine.RegisterGranulator(new Vector3(6.0f, 6.0f, float.NegativeInfinity)));

        // Out-of-range and non-finite parameters clamped / defaulted
        uint g1 = engine.RegisterGranulator(
            new Vector3(8.5f, 6.0f, 8.5f),
            facingYawRad: float.NaN,
            feedKind: SlagFeedKind.ObsidianFritSlag,
            initialSlagChargeKg: 999.0f,
            initialSlagTempK: 9999.0f,
            quenchJetFlow01: 3.5f,
            sieveDrumSpeed01: -1.5f,
            mode: BasaltGranulatorMode.QuenchGranulating);

        Assert.NotEqual(0u, g1);
        Assert.True(engine.TryGetGranulator(g1, out BasaltSlagGranulatorNode n1));
        Assert.Equal(0.0f, n1.FacingYawRad);
        Assert.Equal(BasaltSlagGranulatorEngine.MaxSlagChargeKg, n1.SlagChargeMassKg);
        Assert.Equal(BasaltSlagGranulatorEngine.MaxSlagTempK, n1.SlagTempK);
        Assert.Equal(1.0f, n1.QuenchJetFlow01);
        Assert.Equal(0.0f, n1.SieveDrumTargetSpeed01);
        Assert.Equal(BasaltGranulatorState.QuenchShattering, n1.OperationalState);

        // Registering with SlagFeedKind.None clears initial charge and aperture
        uint gNone = engine.RegisterGranulator(
            new Vector3(12.5f, 6.0f, 8.5f),
            facingYawRad: 0.5f,
            feedKind: SlagFeedKind.None,
            initialSlagChargeKg: 50.0f,
            initialSlagTempK: 1200.0f);
        Assert.NotEqual(0u, gNone);
        Assert.True(engine.TryGetGranulator(gNone, out BasaltSlagGranulatorNode nNone));
        Assert.Equal(0.0f, nNone.SlagChargeMassKg);
        Assert.Equal(0.0f, nNone.SlagJetAperture01);
        Assert.Equal(BasaltGranulatorState.SluiceWarming, nNone.OperationalState);

        // Missing ID and invalid input guards
        Assert.False(engine.TryGetGranulator(0u, out _));
        Assert.False(engine.TryGetGranulator(999u, out _));
        Assert.False(engine.LoadMoltenSlagCharge(999u, SlagFeedKind.BasaltMagmaSlag, 20.0f));
        Assert.False(engine.SetQuenchJetFlow(999u, 0.5f));
        Assert.False(engine.SetQuenchJetFlow(g1, float.NaN));
        Assert.False(engine.SetSieveDrumSpeed(999u, 0.5f));
        Assert.False(engine.SetSieveDrumSpeed(g1, float.PositiveInfinity));
        Assert.False(engine.SetGranulatorMode(999u, BasaltGranulatorMode.Dormant));
        Assert.False(engine.EmptyMortarHopper(999u));
        Assert.False(engine.EmptyMortarHopper(g1));
        Assert.False(engine.FlushQuenchTrough(999u));

        // Quench jet and sieve drum speed clamping
        Assert.True(engine.SetQuenchJetFlow(g1, -0.4f));
        Assert.True(engine.SetSieveDrumSpeed(g1, 2.5f));
        Assert.True(engine.TryGetGranulator(g1, out n1));
        Assert.Equal(0.0f, n1.QuenchJetFlow01);
        Assert.Equal(1.0f, n1.SieveDrumTargetSpeed01);

        // LoadMoltenSlagCharge wakes Dormant granulator and resets when None
        Assert.True(engine.SetGranulatorMode(g1, BasaltGranulatorMode.Dormant));
        Assert.True(engine.LoadMoltenSlagCharge(g1, SlagFeedKind.None, 40.0f));
        Assert.True(engine.TryGetGranulator(g1, out n1));
        Assert.Equal(0.0f, n1.SlagChargeMassKg);
        Assert.Equal(0.0f, n1.SlagJetAperture01);
        Assert.Equal(BasaltGranulatorMode.Dormant, n1.Mode);

        Assert.True(engine.LoadMoltenSlagCharge(g1, SlagFeedKind.PumiceFrothSlag, 25.0f, 1500.0f));
        Assert.True(engine.TryGetGranulator(g1, out n1));
        Assert.Equal(BasaltGranulatorMode.QuenchGranulating, n1.Mode);
        Assert.Equal(SlagFeedKind.PumiceFrothSlag, n1.FeedKind);
        Assert.Equal(25.0f, n1.SlagChargeMassKg, 2);
        Assert.True(n1.SlagJetAperture01 >= 0.72f);

        // FlushQuenchTrough adds water, clears clog, cools trough, and enters TroughFlushing
        float waterBeforeFlush = n1.QuenchWaterMassKg;
        Assert.True(engine.FlushQuenchTrough(g1));
        Assert.True(engine.TryGetGranulator(g1, out n1));
        Assert.Equal(BasaltGranulatorMode.TroughFlushing, n1.Mode);
        Assert.Equal(0.0f, n1.TroughSlagClog01, 4);
        Assert.True(n1.QuenchWaterMassKg >= waterBeforeFlush);
        Assert.True(n1.QuenchWaterTempK <= BasaltSlagGranulatorEngine.AmbientCavernTempK + 28.0f);

        // MaxGranulators cap (16)
        for (int i = 2; i < BasaltSlagGranulatorEngine.MaxGranulators; i++)
        {
            uint extraId = engine.RegisterGranulator(new Vector3(16.0f + (i * 2.0f), 6.0f, 8.5f));
            Assert.NotEqual(0u, extraId);
        }
        Assert.Equal(BasaltSlagGranulatorEngine.MaxGranulators, engine.GranulatorCount);
        Assert.Equal(0u, engine.RegisterGranulator(new Vector3(60.0f, 6.0f, 8.5f)));

        // Reset clears all state, resets ID sequence, and publishes empty snapshot
        engine.Reset();
        Assert.Equal(0, engine.GranulatorCount);
        Assert.Equal(0, engine.SteamPlumeCount);
        Assert.False(engine.TryGetGranulator(g1, out _));
        Assert.Equal(0, engine.SnapshotBuffer.Current.GranulatorCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.SteamPlumeCount);

        uint afterResetId = engine.RegisterGranulator(new Vector3(8.5f, 6.0f, 8.5f));
        Assert.Equal(1u, afterResetId);
    }

    [Fact]
    public void MoltenSlagSluice_QuenchShattering_SieveDrumGrit_AndHopperEmptying_OperateDeterministically()
    {
        var world = new VoxelWorld();
        SeedMagmaHearth(world, 8, 6, 8);

        var engine = new BasaltSlagGranulatorEngine();
        uint id = engine.RegisterGranulator(
            new Vector3(8.5f, 6.0f, 8.5f),
            facingYawRad: 0.0f,
            feedKind: SlagFeedKind.BasaltMagmaSlag,
            initialSlagChargeKg: 80.0f,
            initialSlagTempK: 1520.0f,
            quenchJetFlow01: 0.85f,
            sieveDrumSpeed01: 0.78f,
            mode: BasaltGranulatorMode.QuenchGranulating);

        float initialAngle = 0.0f;
        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t, world);
            if (t == 1)
            {
                Assert.True(engine.TryGetGranulator(id, out BasaltSlagGranulatorNode first));
                initialAngle = first.SieveDrumAngleRad;
            }
        }

        Assert.True(engine.TryGetGranulator(id, out BasaltSlagGranulatorNode node));
        Assert.True(node.SlagSluiceJetFlowKgPerSec > 0.1f);
        Assert.True(node.SlagJetGlow01 > 0.2f);
        Assert.True(node.ThermalShockRate01 > 0.12f);
        Assert.True(node.IsQuenchShattering);
        Assert.True(node.SieveDrumAngularVelRadPerSec > 1.0f);
        Assert.NotEqual(initialAngle, node.SieveDrumAngleRad);
        Assert.True(node.VolcanicGlassGritKg > 0.2f);
        Assert.True(node.TotalVolcanicGlassGritYieldKg > 0.2f);
        Assert.True(node.MortarSandHopperKg > 0.2f);
        Assert.True(node.HopperFillFraction01 > 0.0f);
        Assert.Equal(node.SlagTempK - 273.15f, node.SlagTempC, 3);
        Assert.Equal(node.QuenchWaterTempK - 273.15f, node.QuenchWaterTempC, 3);

        // Non-depositing empty immediately moves hopper mass into TotalMortarSandDepositedKg
        float beforeEmptyMass = node.MortarSandHopperKg;
        Assert.True(engine.EmptyMortarHopper(id, depositToVoxelWorld: false));
        Assert.True(engine.TryGetGranulator(id, out node));
        Assert.Equal(0.0f, node.MortarSandHopperKg);
        Assert.Equal(0.0f, node.HopperFillFraction01);
        Assert.Equal(beforeEmptyMass, node.TotalMortarSandDepositedKg, 3);

        // Accumulate again, then trigger VoxelWorld discharge dump at directional offset (+2, 0, +1)
        for (ulong t = 121; t <= 160; t++)
        {
            engine.Step(t, world);
        }
        Assert.True(engine.TryGetGranulator(id, out node));
        float pendingDumpMass = node.MortarSandHopperKg;
        Assert.True(pendingDumpMass > 0.2f);

        Assert.True(engine.EmptyMortarHopper(id, depositToVoxelWorld: true));
        Assert.True(engine.TryGetGranulator(id, out node));
        Assert.Equal((byte)1, node.IsHopperDumpPending);
        Assert.Equal(BasaltGranulatorMode.HopperDumping, node.Mode);

        engine.Step(161UL, world);
        Assert.True(engine.TryGetGranulator(id, out node));
        Assert.Equal((byte)0, node.IsHopperDumpPending);
        Assert.Equal(BasaltGranulatorMode.QuenchGranulating, node.Mode);
        Assert.Equal(0.0f, node.MortarSandHopperKg);
        Assert.True(node.TotalMortarSandDepositedKg >= beforeEmptyMass + pendingDumpMass - 0.01f);

        Voxel depositedSand = world.GetVoxel(8 + 2, 6, 8 + 1);
        Assert.True(depositedSand.IsSolid);
        Assert.Equal(MaterialId.SoilSand, depositedSand.Material);
    }

    [Fact]
    public void SteamPlumeBoilOff_AndFailureStates_SlagChoked_TroughDry_HopperFull_RecoverDeterministically()
    {
        // A. Steam-plume boil-off & SteamSurging
        var steamWorld = new VoxelWorld();
        SeedMagmaHearth(steamWorld, 8, 6, 8);
        var steamEngine = new BasaltSlagGranulatorEngine();
        uint steamId = steamEngine.RegisterGranulator(
            new Vector3(8.5f, 6.0f, 8.5f),
            feedKind: SlagFeedKind.ObsidianFritSlag,
            initialSlagChargeKg: 140.0f,
            initialSlagTempK: 1740.0f,
            quenchJetFlow01: 0.42f,
            sieveDrumSpeed01: 0.55f);

        for (ulong t = 1; t <= 120; t++)
        {
            steamEngine.Step(t, steamWorld);
        }

        Assert.True(steamEngine.TryGetGranulator(steamId, out BasaltSlagGranulatorNode steamNode));
        Assert.True(steamNode.QuenchWaterTempK >= BasaltSlagGranulatorEngine.WaterBoilingTempK - 5.0f);
        Assert.True(steamNode.SteamBoilOffRateKgPerSec > 0.01f);
        Assert.True(steamNode.TotalSteamBoiledKg > 0.05f);
        Assert.True(steamNode.SteamPlumeIntensity01 > 0.15f);
        Assert.True(steamNode.IsSteamSurging);
        Assert.Equal(BasaltGranulatorState.SteamSurging, steamNode.OperationalState);
        Assert.True(steamNode.SteamPressureKPa > 101.325f);
        Assert.True(steamNode.HeatRejectedWatts > 1000.0f);
        Assert.True(steamEngine.SteamPlumeCount >= 1);
        BasaltSteamPlumeNode plume = steamEngine.SteamPlumes[0];
        Assert.Equal(steamId, plume.GranulatorId);
        Assert.Equal((byte)1, plume.IsActive);
        Assert.Equal((byte)1, plume.IsSteamSurge);
        Assert.True(plume.PlumeApex.Y > plume.Origin.Y);

        // B. SlagChoked when quench jet is starved, then FlushQuenchTrough recovery
        var chokeEngine = new BasaltSlagGranulatorEngine();
        uint chokeId = chokeEngine.RegisterGranulator(
            new Vector3(8.5f, 6.0f, 8.5f),
            feedKind: SlagFeedKind.BasaltMagmaSlag,
            initialSlagChargeKg: 150.0f,
            initialSlagTempK: 1550.0f,
            quenchJetFlow01: 0.0f,
            sieveDrumSpeed01: 0.50f);

        for (ulong t = 1; t <= 2400; t++)
        {
            if ((t % 60UL) == 0UL)
            {
                chokeEngine.LoadMoltenSlagCharge(chokeId, SlagFeedKind.BasaltMagmaSlag, 30.0f, 1550.0f);
            }
            chokeEngine.Step(t);
            if (chokeEngine.TryGetGranulator(chokeId, out BasaltSlagGranulatorNode cur) &&
                cur.OperationalState == BasaltGranulatorState.SlagChoked)
            {
                break;
            }
        }

        Assert.True(chokeEngine.TryGetGranulator(chokeId, out BasaltSlagGranulatorNode choked));
        Assert.Equal(BasaltGranulatorState.SlagChoked, choked.OperationalState);
        Assert.True(choked.TroughSlagClog01 >= 0.78f);

        Assert.True(chokeEngine.FlushQuenchTrough(chokeId));
        Assert.True(chokeEngine.SetQuenchJetFlow(chokeId, 0.85f));
        for (ulong t = 2401; t <= 2460; t++)
        {
            chokeEngine.Step(t);
        }

        Assert.True(chokeEngine.TryGetGranulator(chokeId, out BasaltSlagGranulatorNode recovered));
        Assert.True(recovered.TroughSlagClog01 <= 0.02f);
        Assert.Equal(BasaltGranulatorMode.QuenchGranulating, recovered.Mode);
        Assert.NotEqual(BasaltGranulatorState.SlagChoked, recovered.OperationalState);

        // C. TroughDry when high-heat slag boils quench trough below 1.5 kg water
        var dryEngine = new BasaltSlagGranulatorEngine();
        uint dryId = dryEngine.RegisterGranulator(
            new Vector3(8.5f, 6.0f, 8.5f),
            feedKind: SlagFeedKind.BasaltMagmaSlag,
            initialSlagChargeKg: 160.0f,
            initialSlagTempK: 1780.0f,
            quenchJetFlow01: 0.09f,
            sieveDrumSpeed01: 0.40f);

        bool sawTroughDry = false;
        for (ulong t = 1; t <= 1200; t++)
        {
            if ((t % 40UL) == 0UL)
            {
                dryEngine.LoadMoltenSlagCharge(dryId, SlagFeedKind.BasaltMagmaSlag, 60.0f, 1780.0f);
            }
            dryEngine.Step(t);
            if (dryEngine.TryGetGranulator(dryId, out BasaltSlagGranulatorNode cur) &&
                cur.OperationalState == BasaltGranulatorState.TroughDry)
            {
                sawTroughDry = true;
                break;
            }
        }
        Assert.True(sawTroughDry);
        Assert.True(dryEngine.FlushQuenchTrough(dryId));
        Assert.True(dryEngine.SetQuenchJetFlow(dryId, 0.80f));
        dryEngine.Step(1201UL);
        Assert.True(dryEngine.TryGetGranulator(dryId, out BasaltSlagGranulatorNode rehydrated));
        Assert.NotEqual(BasaltGranulatorState.TroughDry, rehydrated.OperationalState);

        // D. HopperFull observed between 88% and 92% capacity prior to auto-dump
        var hopperEngine = new BasaltSlagGranulatorEngine();
        uint hopperId = hopperEngine.RegisterGranulator(
            new Vector3(8.5f, 6.0f, 8.5f),
            feedKind: SlagFeedKind.PumiceFrothSlag,
            initialSlagChargeKg: 160.0f,
            initialSlagTempK: 1480.0f,
            quenchJetFlow01: 0.85f,
            sieveDrumSpeed01: 1.0f);

        bool sawHopperFull = false;
        bool sawAutoDump = false;
        for (ulong t = 1; t <= 3600; t++)
        {
            if ((t % 35UL) == 0UL)
            {
                hopperEngine.LoadMoltenSlagCharge(hopperId, SlagFeedKind.PumiceFrothSlag, 70.0f, 1480.0f);
            }
            hopperEngine.Step(t);
            Assert.True(hopperEngine.TryGetGranulator(hopperId, out BasaltSlagGranulatorNode cur));
            if (cur.OperationalState == BasaltGranulatorState.HopperFull)
            {
                sawHopperFull = true;
            }
            if (sawHopperFull && cur.TotalMortarSandDepositedKg > 50.0f)
            {
                sawAutoDump = true;
                break;
            }
        }
        Assert.True(sawHopperFull);
        Assert.True(sawAutoDump);
    }

    [Fact]
    public void Coupling_WithVoxelWorld_UnifiedField_DfThermodynamics_AndCausalFluxBus_PropagatesBidirectionally()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var dfThermo = new DfThermodynamicsEngine(16, 12, 16);
        var fluxBus = new CausalFluxBus();
        var engine = new BasaltSlagGranulatorEngine();

        Vector3 granulatorPos = new(8.5f, 6.0f, 8.5f);
        Vector3 gridAnchor = new(8.0f, 4.0f, 8.0f);

        // Surround below with magma hearth & shallow quench water
        SeedMagmaHearth(world, 8, 6, 8);
        world.SetVoxel(9, 5, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 3));
        world.SetVoxel(7, 5, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 3));
        world.SetVoxel(8, 5, 9, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 3));
        world.SetVoxel(8, 5, 7, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 3));

        SeedUnifiedCell(unifiedField, 8, 5, 8, tempK: 1320.0f, enthalpyJ: 520_000.0f, waterMassKg: 180.0f);
        SeedUnifiedCell(unifiedField, 8, 6, 8, tempK: 293.15f, enthalpyJ: 0.0f);
        SeedUnifiedCell(unifiedField, 8, 7, 8, tempK: 293.15f, enthalpyJ: 0.0f);
        SeedUnifiedCell(unifiedField, 8, 8, 8, tempK: 293.15f, enthalpyJ: 0.0f);

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachDfThermodynamics(dfThermo, gridAnchor);
        Assert.Equal(gridAnchor, engine.ThermoGridAnchorWorld);

        uint id = engine.RegisterGranulator(
            granulatorPos,
            feedKind: SlagFeedKind.BasaltMagmaSlag,
            initialSlagChargeKg: 95.0f,
            initialSlagTempK: 1680.0f,
            quenchJetFlow01: 0.65f,
            sieveDrumSpeed01: 0.85f);

        // External Thermal & HydrologyPressure flux boosts
        fluxBus.Emit(CausalFluxQuantum.Create(granulatorPos, 6.0f, 14.0f, 1UL, CausalFluxKind.Thermal, 99));
        fluxBus.Emit(CausalFluxQuantum.Create(granulatorPos, 4.5f, 14.0f, 1UL, CausalFluxKind.HydrologyPressure, 99));

        for (ulong t = 1; t <= 80; t++)
        {
            engine.UpdateSimulation(t, 0.016f, world, unifiedField, dfThermo, fluxBus);
        }

        Assert.True(engine.TryGetGranulator(id, out BasaltSlagGranulatorNode coupled));
        Assert.Equal((byte)1, coupled.HasMagmaSluiceFeed);
        Assert.Equal((byte)1, coupled.HasWaterTroughFeed);
        Assert.True(coupled.CoupledVoxelsCount >= 4);

        // UnifiedPotentialField received steam/silt at (8,7,8), enthalpy at (8,8,8), elastic stress at (8,6,8)
        Assert.True(unifiedField.TryGetCell(8, 7, 8, out UnifiedCellState plumeCell));
        Assert.True(plumeCell.SiltMassKg > 0.0f || plumeCell.SteamMassKg > 0.0f);

        Assert.True(unifiedField.TryGetCell(8, 8, 8, out UnifiedCellState heatCell));
        Assert.True(heatCell.ThermalEnthalpyJ > 0.0f);

        Assert.True(unifiedField.TryGetCell(8, 6, 8, out UnifiedCellState stressCell));
        Assert.True(stressCell.ElasticStressPa > 0.0f);

        // DfThermodynamicsEngine updated cell at anchor-mapped coordinates above ambient Urist
        int lx = (int)MathF.Floor(granulatorPos.X - gridAnchor.X) + (dfThermo.SizeX / 2);
        int ly = (int)MathF.Floor(granulatorPos.Y - gridAnchor.Y) + 1;
        int lz = (int)MathF.Floor(granulatorPos.Z - gridAnchor.Z) + (dfThermo.SizeZ / 2);
        Assert.True(dfThermo.InBounds(lx, ly, lz));
        float ambientUrist = UnifiedCellState.KelvinToUrist(BasaltSlagGranulatorEngine.AmbientCavernTempK);
        Assert.True(dfThermo.GetCell(lx, ly, lz).TemperatureUrist > ambientUrist);

        // CausalFluxBus received Thermal, HydrologyPressure, and KineticShockwave emissions
        Assert.True(fluxBus.Sample(granulatorPos + new Vector3(0.0f, 2.1f, 0.0f), CausalFluxKind.Thermal, 80UL) > 0.0f);
        Assert.True(fluxBus.Sample(granulatorPos + new Vector3(0.0f, 1.8f, 0.0f), CausalFluxKind.HydrologyPressure, 80UL) > 0.0f);
        Assert.True(fluxBus.Sample(granulatorPos + new Vector3(0.0f, 0.8f, 0.0f), CausalFluxKind.KineticShockwave, 80UL) > 0.0f);
    }

    [Fact]
    public void DoubleBufferedSnapshot_PublishesLockFreePingPongBuffers_WithoutMutation()
    {
        var world = new VoxelWorld();
        SeedMagmaHearth(world, 8, 6, 8);
        SeedMagmaHearth(world, 18, 6, 8);

        var engine = new BasaltSlagGranulatorEngine();
        uint g1 = engine.RegisterGranulator(new Vector3(8.5f, 6.0f, 8.5f), initialSlagTempK: 1580.0f);
        uint g2 = engine.RegisterGranulator(new Vector3(18.5f, 6.0f, 8.5f), initialSlagTempK: 1640.0f, quenchJetFlow01: 0.45f);

        BasaltSlagGranulatorSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.False(initial.Initialized);

        engine.Step(1UL, world);
        BasaltSlagGranulatorSnapshot snap1 = engine.SnapshotBuffer.Current;
        Assert.True(snap1.Initialized);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);
        Assert.Equal(2, snap1.GranulatorCount);
        Assert.Equal(g1, snap1.Granulators[0].GranulatorId);
        Assert.Equal(g2, snap1.Granulators[1].GranulatorId);
        Assert.Equal(engine.SteamPlumeCount, snap1.SteamPlumeCount);

        engine.Step(2UL, world);
        BasaltSlagGranulatorSnapshot snap2 = engine.SnapshotBuffer.Current;
        Assert.False(ReferenceEquals(snap1, snap2));
        Assert.Equal(2UL, snap2.Frame.MicroTickIndex);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);

        engine.Step(3UL, world);
        BasaltSlagGranulatorSnapshot snap3 = engine.SnapshotBuffer.Current;
        Assert.True(ReferenceEquals(snap1, snap3));
        Assert.Equal(3UL, snap3.Frame.MicroTickIndex);

        var manualSnapshot = new BasaltSlagGranulatorSnapshot();
        engine.CaptureSnapshot(manualSnapshot);
        Assert.True(manualSnapshot.Initialized);
        Assert.Equal(3UL, manualSnapshot.Frame.MicroTickIndex);
        Assert.Equal(2, manualSnapshot.GranulatorCount);
        Assert.Equal(engine.SteamPlumeCount, manualSnapshot.SteamPlumeCount);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var dfThermo = new DfThermodynamicsEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new BasaltSlagGranulatorEngine();
        var manualSnapshot = new BasaltSlagGranulatorSnapshot();

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(14.5f, 6.0f, 6.5f);
        Vector3 p3 = new(6.5f, 6.0f, 14.5f);
        Vector3 p4 = new(14.5f, 6.0f, 14.5f);

        // Pre-populate VoxelWorld subfloor chunks so Step() never lazily allocates a chunk on voxel deposits
        for (int z = 2; z <= 20; z++)
        {
            for (int x = 2; x <= 20; x++)
            {
                world.SetVoxel(x, 4, z, Voxel.CreateSolid(MaterialId.RockBasalt, 295));
            }
        }

        SeedMagmaHearth(world, 6, 6, 6);
        SeedMagmaHearth(world, 14, 6, 6);
        world.SetVoxel(6, 5, 14, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 3));
        SeedMagmaHearth(world, 14, 6, 14);

        // Pre-materialize UnifiedPotentialField chunks covering all sampling, accumulation, and flux regions
        for (int cy = 0; cy <= 2; cy++)
        {
            for (int cx = -1; cx <= 2; cx++)
            {
                for (int cz = -1; cz <= 2; cz++)
                {
                    unifiedField.EnsureChunkSlot(cx, cy, cz);
                }
            }
        }

        SeedUnifiedCell(unifiedField, 6, 5, 6, 1340.0f, 480_000.0f);
        SeedUnifiedCell(unifiedField, 14, 5, 6, 1280.0f, 410_000.0f);
        SeedUnifiedCell(unifiedField, 6, 5, 14, 295.0f, 10_000.0f, waterMassKg: 210.0f);
        SeedUnifiedCell(unifiedField, 14, 5, 14, 1410.0f, 520_000.0f);

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachDfThermodynamics(dfThermo, new Vector3(10.0f, 4.0f, 10.0f));

        uint id1 = engine.RegisterGranulator(p1, 0.0f, SlagFeedKind.BasaltMagmaSlag, 80.0f, 1560.0f, 0.80f, 0.72f, BasaltGranulatorMode.QuenchGranulating);
        uint id2 = engine.RegisterGranulator(p2, 0.8f, SlagFeedKind.ObsidianFritSlag, 90.0f, 1620.0f, 0.55f, 0.85f, BasaltGranulatorMode.SiftingGrit);
        uint id3 = engine.RegisterGranulator(p3, 1.6f, SlagFeedKind.PumiceFrothSlag, 70.0f, 1440.0f, 0.65f, 0.60f, BasaltGranulatorMode.SlagSluicing);
        uint id4 = engine.RegisterGranulator(p4, 2.4f, SlagFeedKind.IronBloomSlag, 110.0f, 1700.0f, 0.35f, 0.90f, BasaltGranulatorMode.QuenchGranulating);

        // Warmup 20 ticks prior to zero-allocation measurement
        for (ulong t = 1; t <= 20; t++)
        {
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, dfThermo, fluxBus);
            dfThermo.Step(t);
            engine.CaptureSnapshot(manualSnapshot);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long before = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x9E3779B9U;
        for (ulong t = 21; t <= 1020; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 11UL) == 0UL)
            {
                uint targetId = (rng & 3U) switch
                {
                    0U => id1,
                    1U => id2,
                    2U => id3,
                    _ => id4
                };

                float jetFlow = -0.1f + (((rng >> 4) & 31U) * 0.04f);
                engine.SetQuenchJetFlow(targetId, jetFlow);

                float drumSpeed = ((rng >> 9) & 15U) * 0.08f;
                engine.SetSieveDrumSpeed(targetId, drumSpeed);

                BasaltGranulatorMode mode = (BasaltGranulatorMode)((rng >> 13) % 6U);
                engine.SetGranulatorMode(targetId, mode);
            }

            if ((t % 23UL) == 0UL)
            {
                uint chargeTarget = ((rng >> 2) & 1U) == 0U ? id1 : id3;
                SlagFeedKind kind = (SlagFeedKind)(1U + ((rng >> 6) % 4U));
                float slagMass = 8.0f + (((rng >> 11) & 15U) * 2.5f);
                float slagTempK = 1380.0f + (((rng >> 15) & 15U) * 24.0f);
                engine.LoadMoltenSlagCharge(chargeTarget, kind, slagMass, slagTempK);
            }

            if ((t % 41UL) == 0UL)
            {
                engine.EmptyMortarHopper(id1, depositToVoxelWorld: (rng & 1U) == 0U);
                engine.EmptyMortarHopper(id3, depositToVoxelWorld: true);
            }

            if ((t % 53UL) == 0UL)
            {
                uint flushTarget = ((rng >> 3) & 1U) == 0U ? id2 : id4;
                engine.FlushQuenchTrough(flushTarget);
            }

            if ((t % 19UL) == 0UL)
            {
                float mag = 1.5f + ((rng >> 18) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 14.0f, t, CausalFluxKind.Thermal, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, mag * 0.7f, 12.0f, t, CausalFluxKind.HydrologyPressure, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(p4, mag * 0.5f, 10.0f, t, CausalFluxKind.KineticShockwave, 4));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, dfThermo, fluxBus);
            dfThermo.Step(t);
            engine.CaptureSnapshot(manualSnapshot);
            BasaltSlagGranulatorSnapshot published = engine.SnapshotBuffer.Current;

            ref readonly BasaltSlagGranulatorSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActiveGranulatorCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.GranulatorCount == 4);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(float.IsFinite(frame.MeanSlagTempK) && frame.MeanSlagTempK >= BasaltSlagGranulatorEngine.AmbientCavernTempK && frame.MeanSlagTempK <= BasaltSlagGranulatorEngine.MaxSlagTempK);
            Assert.True(float.IsFinite(frame.MeanQuenchWaterTempK) && frame.MeanQuenchWaterTempK >= BasaltSlagGranulatorEngine.AmbientCavernTempK && frame.MeanQuenchWaterTempK <= BasaltSlagGranulatorEngine.WaterBoilingTempK);
            Assert.True(float.IsFinite(frame.TotalVolcanicGlassGritKg) && frame.TotalVolcanicGlassGritKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalMortarSandDepositedKg) && frame.TotalMortarSandDepositedKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalSteamBoiledKg) && frame.TotalSteamBoiledKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalHeatRejectedWatts) && frame.TotalHeatRejectedWatts >= 0.0f);

            for (int i = 0; i < published.GranulatorCount; i++)
            {
                ref readonly BasaltSlagGranulatorNode node = ref published.Granulators[i];
                Assert.True(float.IsFinite(node.SlagChargeMassKg) && node.SlagChargeMassKg >= 0.0f && node.SlagChargeMassKg <= BasaltSlagGranulatorEngine.MaxSlagChargeKg);
                Assert.True(float.IsFinite(node.SlagTempK) && node.SlagTempK >= BasaltSlagGranulatorEngine.AmbientCavernTempK && node.SlagTempK <= BasaltSlagGranulatorEngine.MaxSlagTempK);
                Assert.True(float.IsFinite(node.SlagSluiceJetFlowKgPerSec) && node.SlagSluiceJetFlowKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.SlagJetAperture01) && node.SlagJetAperture01 >= 0.0f && node.SlagJetAperture01 <= 1.0f);
                Assert.True(float.IsFinite(node.SlagJetGlow01) && node.SlagJetGlow01 >= 0.0f && node.SlagJetGlow01 <= 1.0f);
                Assert.True(float.IsFinite(node.QuenchJetFlow01) && node.QuenchJetFlow01 >= 0.0f && node.QuenchJetFlow01 <= 1.0f);
                Assert.True(float.IsFinite(node.QuenchWaterTempK) && node.QuenchWaterTempK >= BasaltSlagGranulatorEngine.AmbientCavernTempK && node.QuenchWaterTempK <= BasaltSlagGranulatorEngine.WaterBoilingTempK);
                Assert.True(float.IsFinite(node.QuenchWaterMassKg) && node.QuenchWaterMassKg >= 0.0f && node.QuenchWaterMassKg <= BasaltSlagGranulatorEngine.MaxQuenchWaterKg);
                Assert.True(float.IsFinite(node.ThermalShockRate01) && node.ThermalShockRate01 >= 0.0f && node.ThermalShockRate01 <= 1.0f);
                Assert.True(float.IsFinite(node.ShatteredFritBufferKg) && node.ShatteredFritBufferKg >= 0.0f && node.ShatteredFritBufferKg <= BasaltSlagGranulatorEngine.MaxShatteredFritKg);
                Assert.True(float.IsFinite(node.TroughSlagClog01) && node.TroughSlagClog01 >= 0.0f && node.TroughSlagClog01 <= 1.0f);
                Assert.True(float.IsFinite(node.SieveDrumTargetSpeed01) && node.SieveDrumTargetSpeed01 >= 0.0f && node.SieveDrumTargetSpeed01 <= 1.0f);
                Assert.True(float.IsFinite(node.SieveDrumAngularVelRadPerSec) && node.SieveDrumAngularVelRadPerSec >= 0.0f && node.SieveDrumAngularVelRadPerSec <= BasaltSlagGranulatorEngine.MaxDrumAngularVelRadPerSec + 0.01f);
                Assert.True(float.IsFinite(node.SieveDrumAngleRad) && node.SieveDrumAngleRad >= 0.0f && node.SieveDrumAngleRad <= MathF.Tau);
                Assert.True(float.IsFinite(node.VolcanicGlassGritKg) && node.VolcanicGlassGritKg >= 0.0f && node.VolcanicGlassGritKg <= BasaltSlagGranulatorEngine.MaxGritBinKg);
                Assert.True(float.IsFinite(node.TotalVolcanicGlassGritYieldKg) && node.TotalVolcanicGlassGritYieldKg >= 0.0f);
                Assert.True(float.IsFinite(node.MortarSandHopperKg) && node.MortarSandHopperKg >= 0.0f && node.MortarSandHopperKg <= BasaltSlagGranulatorEngine.MaxHopperCapacityKg);
                Assert.True(float.IsFinite(node.TotalMortarSandDepositedKg) && node.TotalMortarSandDepositedKg >= 0.0f);
                Assert.True(float.IsFinite(node.HopperFillFraction01) && node.HopperFillFraction01 >= 0.0f && node.HopperFillFraction01 <= 1.0f);
                Assert.True(float.IsFinite(node.SteamBoilOffRateKgPerSec) && node.SteamBoilOffRateKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.SteamPlumeIntensity01) && node.SteamPlumeIntensity01 >= 0.0f && node.SteamPlumeIntensity01 <= 1.0f);
                Assert.True(float.IsFinite(node.SteamPressureKPa) && node.SteamPressureKPa >= 101.325f);
                Assert.True(float.IsFinite(node.TotalSteamBoiledKg) && node.TotalSteamBoiledKg >= 0.0f);
                Assert.True(float.IsFinite(node.HeatRejectedWatts) && node.HeatRejectedWatts >= 0.0f);
            }

            for (int p = 0; p < published.SteamPlumeCount; p++)
            {
                ref readonly BasaltSteamPlumeNode plume = ref published.SteamPlumes[p];
                Assert.True(float.IsFinite(plume.Origin.X) && float.IsFinite(plume.Origin.Y) && float.IsFinite(plume.Origin.Z));
                Assert.True(float.IsFinite(plume.PlumeApex.X) && float.IsFinite(plume.PlumeApex.Y) && float.IsFinite(plume.PlumeApex.Z));
                Assert.True(float.IsFinite(plume.PlumeTempK) && plume.PlumeTempK >= BasaltSlagGranulatorEngine.AmbientCavernTempK);
                Assert.True(float.IsFinite(plume.SteamDensity01) && plume.SteamDensity01 >= 0.0f && plume.SteamDensity01 <= 1.0f);
                Assert.True(float.IsFinite(plume.PumiceDustDensity01) && plume.PumiceDustDensity01 >= 0.0f && plume.PumiceDustDensity01 <= 1.0f);
                Assert.True(float.IsFinite(plume.UpdraftVelocityMps) && plume.UpdraftVelocityMps >= 0.0f);
                Assert.True(float.IsFinite(plume.RadiusMeters) && plume.RadiusMeters > 0.0f);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(before, after);
        Assert.True(engine.TryGetGranulator(id1, out _));
        Assert.True(engine.TryGetGranulator(id4, out _));
    }
}
