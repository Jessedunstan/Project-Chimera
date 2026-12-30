using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class AmberFumeAlembicEngineTests
{
    private static void SeedMagmaHearth(VoxelWorld world, int bx, int by, int bz)
    {
        world.SetVoxel(bx, by - 1, bz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1380));
        world.SetVoxel(bx + 1, by - 1, bz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1360));
        world.SetVoxel(bx - 1, by - 1, bz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1360));
        world.SetVoxel(bx, by - 1, bz + 1, Voxel.CreateFluid(MaterialId.LiquidMagma, 1360));
        world.SetVoxel(bx, by - 1, bz - 1, Voxel.CreateFluid(MaterialId.LiquidMagma, 1360));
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
        var engine = new AmberFumeAlembicEngine();

        // Non-finite positions rejected
        Assert.Equal(0u, engine.RegisterAlembic(new Vector3(float.NaN, 6.0f, 6.0f)));
        Assert.Equal(0u, engine.RegisterAlembic(new Vector3(6.0f, float.PositiveInfinity, 6.0f)));
        Assert.Equal(0u, engine.RegisterAlembic(new Vector3(6.0f, 6.0f, float.NegativeInfinity)));

        // Out-of-range parameters clamped and non-finite fallbacks applied
        uint a1 = engine.RegisterAlembic(
            new Vector3(8.5f, 6.0f, 8.5f),
            facingYawRad: float.NaN,
            condenserCoilFlow01: 4.5f,
            resinKind: AmberResinChargeKind.RunicGoldleafBalm,
            initialRetortTempK: 9999.0f,
            initialResinKg: 999.0f,
            initialSporeHerbKg: 999.0f,
            mode: AmberAlembicMode.SerpentineCondensing);

        Assert.NotEqual(0u, a1);
        Assert.True(engine.TryGetAlembic(a1, out AmberFumeAlembicNode n1));
        Assert.Equal(0.0f, n1.FacingYawRad);
        Assert.Equal(1.0f, n1.CondenserCoilFlow01);
        Assert.Equal(AmberFumeAlembicEngine.MaxRetortTempK, n1.RetortTempK);
        Assert.Equal(AmberFumeAlembicEngine.MaxResinChargeKg, n1.AmberResinChargeKg);
        Assert.Equal(AmberFumeAlembicEngine.MaxSporeHerbChargeKg, n1.SporeHerbChargeKg);
        Assert.Equal(AmberAlembicOperationalState.BoilingAmberFume, n1.OperationalState);
        Assert.True(n1.IsBoilingResin);

        // Missing ID and invalid input guards
        Assert.False(engine.TryGetAlembic(0u, out _));
        Assert.False(engine.TryGetAlembic(999u, out _));
        Assert.False(engine.LoadAmberResinCharge(999u, AmberResinChargeKind.PineAmberSap, 10.0f));
        Assert.False(engine.SetCondenserCoilFlow(999u, 0.5f));
        Assert.False(engine.SetCondenserCoilFlow(a1, float.NaN));
        Assert.False(engine.VentPressureSeal(999u, 0.5f));
        Assert.False(engine.VentPressureSeal(a1, float.PositiveInfinity));
        Assert.Equal(0, engine.CollectTincturePhials(999u));
        Assert.False(engine.ScourVerdigrisCoil(999u));
        Assert.False(engine.SetAlembicMode(999u, AmberAlembicMode.Dormant));

        // Condenser coil flow clamping
        Assert.True(engine.SetCondenserCoilFlow(a1, -0.4f));
        Assert.True(engine.TryGetAlembic(a1, out n1));
        Assert.Equal(0.0f, n1.CondenserCoilFlow01);

        // Loading resin wakes Dormant alembic and respects clamping & None reset
        Assert.True(engine.SetAlembicMode(a1, AmberAlembicMode.Dormant));
        Assert.True(engine.LoadAmberResinCharge(a1, AmberResinChargeKind.None, 20.0f, 0.0f));
        Assert.True(engine.TryGetAlembic(a1, out n1));
        Assert.Equal(0.0f, n1.AmberResinChargeKg);
        Assert.Equal(AmberAlembicMode.Dormant, n1.Mode);

        Assert.True(engine.LoadAmberResinCharge(a1, AmberResinChargeKind.GlowCapSporeResin, 15.0f, 4.0f));
        Assert.True(engine.TryGetAlembic(a1, out n1));
        Assert.Equal(AmberAlembicMode.SerpentineCondensing, n1.Mode);
        Assert.Equal(AmberResinChargeKind.GlowCapSporeResin, n1.ResinKind);
        Assert.Equal(15.0f, n1.AmberResinChargeKg, 2);

        // VentPressureSeal enforces minimum 0.2f lift and switches to SealPurging
        Assert.True(engine.VentPressureSeal(a1, 0.05f));
        Assert.True(engine.TryGetAlembic(a1, out n1));
        Assert.Equal(0.2f, n1.PressureSealLift01, 3);
        Assert.Equal(AmberAlembicMode.SealPurging, n1.Mode);

        // MaxAlembics cap (16)
        for (int i = 1; i < AmberFumeAlembicEngine.MaxAlembics; i++)
        {
            uint extraId = engine.RegisterAlembic(new Vector3(10.0f + i * 2.0f, 6.0f, 8.5f));
            Assert.NotEqual(0u, extraId);
        }
        Assert.Equal(AmberFumeAlembicEngine.MaxAlembics, engine.AlembicCount);
        Assert.Equal(0u, engine.RegisterAlembic(new Vector3(50.0f, 6.0f, 8.5f)));

        // Reset clears all state and resets ID sequence and snapshot buffer
        engine.Reset();
        Assert.Equal(0, engine.AlembicCount);
        Assert.Equal(0, engine.VaporPlumeCount);
        Assert.False(engine.TryGetAlembic(a1, out _));
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.AlembicCount);
        uint postResetId = engine.RegisterAlembic(new Vector3(8.5f, 6.0f, 8.5f));
        Assert.Equal(1u, postResetId);
    }

    [Fact]
    public void BoilingRetort_SerpentineCondensation_SealVenting_AndPhialCollection_WorkEndToEnd()
    {
        var world = new VoxelWorld();
        SeedMagmaHearth(world, 8, 6, 8);
        SeedMagmaHearth(world, 20, 6, 8);

        var engine = new AmberFumeAlembicEngine();

        // Alembic 1: well-cooled serpentine condenser collecting aromatic spore-tincture phials
        uint condenserId = engine.RegisterAlembic(
            new Vector3(8.5f, 6.0f, 8.5f),
            condenserCoilFlow01: 0.95f,
            resinKind: AmberResinChargeKind.RunicGoldleafBalm,
            initialRetortTempK: 495.0f,
            initialResinKg: 35.0f,
            initialSporeHerbKg: 14.0f,
            mode: AmberAlembicMode.SporeSteeping);

        // Alembic 2: low coolant flow, high pressure seal popping & vapor venting
        uint highPressureId = engine.RegisterAlembic(
            new Vector3(20.5f, 6.0f, 8.5f),
            condenserCoilFlow01: 0.08f,
            resinKind: AmberResinChargeKind.DeepMyceliumPitch,
            initialRetortTempK: 525.0f,
            initialResinKg: 35.0f,
            initialSporeHerbKg: 8.0f,
            mode: AmberAlembicMode.SerpentineCondensing);

        // Run ~12 seconds (720 ticks) so at least one 500 mL phial fills on condenserId
        // and highPressureId exceeds ReliefPopPressureKPa to pop its weighted pressure seal
        for (ulong t = 1; t <= 720; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetAlembic(condenserId, out AmberFumeAlembicNode condenser));
        Assert.True(condenser.IsBoilingResin);
        Assert.True(condenser.IsCondensingTincture);
        Assert.True(condenser.VaporCondensationRateKgPerSec > 0.01f);
        Assert.True(condenser.DripRateMlPerSec > 10.0f);
        Assert.True(condenser.AmberResinChargeKg < 35.0f);
        Assert.True(condenser.SporeHerbChargeKg < 14.0f);
        Assert.True(condenser.RetortTempC > 100.0f);
        Assert.True(condenser.CoilTempK < condenser.RetortTempK);
        Assert.True(condenser.CoilTempC < condenser.RetortTempC);
        Assert.True(condenser.TincturePotency01 > 0.5f);
        Assert.True(condenser.FilledTincturePhials >= 1 || condenser.CollectedTinctureMl >= 50.0f);
        Assert.InRange(condenser.PhialFillFraction01, 0.0f, 1.0f);

        int collected = engine.CollectTincturePhials(condenserId);
        Assert.True(collected >= 1);
        Assert.True(engine.TryGetAlembic(condenserId, out AmberFumeAlembicNode afterCollect));
        Assert.Equal(0, afterCollect.FilledTincturePhials);

        // Partial harvest test: >= 50 mL with 0 full phials yields 1 phial and resets CollectedTinctureMl
        if (afterCollect.CollectedTinctureMl < 50.0f)
        {
            for (ulong t = 721; t <= 900; t++)
            {
                engine.Step(t, world);
            }
        }
        Assert.True(engine.TryGetAlembic(condenserId, out AmberFumeAlembicNode partialState));
        if (partialState.FilledTincturePhials == 0 && partialState.CollectedTinctureMl >= 50.0f)
        {
            int partialPhial = engine.CollectTincturePhials(condenserId);
            Assert.Equal(1, partialPhial);
            Assert.True(engine.TryGetAlembic(condenserId, out AmberFumeAlembicNode cleared));
            Assert.Equal(0.0f, cleared.CollectedTinctureMl);
        }

        // High pressure seal pops and emits relief vapor plumes
        Assert.True(engine.TryGetAlembic(highPressureId, out AmberFumeAlembicNode pressurized));
        Assert.True(pressurized.VaporHeadPressureKPa >= AmberFumeAlembicEngine.ReliefPopPressureKPa * 0.9f);
        Assert.True(pressurized.TotalVentedVaporKg > 0.0f);
        Assert.True(pressurized.CavernAromaStrength01 > 0.0f);
        Assert.True(engine.VaporPlumeCount >= 1);

        // Manual seal purging reduces vapor head pressure on hot alembic
        float preVentPressureKPa = pressurized.VaporHeadPressureKPa;
        Assert.True(engine.VentPressureSeal(highPressureId, 1.0f));
        for (ulong t = 901; t <= 960; t++)
        {
            engine.Step(t, world);
        }
        Assert.True(engine.TryGetAlembic(highPressureId, out AmberFumeAlembicNode vented));
        Assert.True(vented.VaporHeadPressureKPa < preVentPressureKPa);

        // Moderate-temperature alembic transitions from SealPurging back to SerpentineCondensing once relieved
        world.SetVoxel(32, 5, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
        uint purgeId = engine.RegisterAlembic(
            new Vector3(32.5f, 6.0f, 8.5f),
            condenserCoilFlow01: 0.85f,
            resinKind: AmberResinChargeKind.PineAmberSap,
            initialRetortTempK: 455.0f,
            initialResinKg: 10.0f,
            initialSporeHerbKg: 4.0f,
            mode: AmberAlembicMode.SerpentineCondensing);
        Assert.True(engine.VentPressureSeal(purgeId, 1.0f));
        for (ulong t = 961; t <= 1140; t++)
        {
            engine.Step(t, world);
        }
        Assert.True(engine.TryGetAlembic(purgeId, out AmberFumeAlembicNode purged));
        Assert.Equal(AmberAlembicMode.SerpentineCondensing, purged.Mode);
        Assert.True(purged.VaporHeadPressureKPa < AmberFumeAlembicEngine.ReliefPopPressureKPa);
    }

    [Fact]
    public void HearthOverheatRelief_VerdigrisScouring_AndFloodedChokedTransitions_BehavePhysically()
    {
        var world = new VoxelWorld();
        SeedMagmaHearth(world, 8, 6, 8);
        SeedMagmaHearth(world, 20, 6, 8);

        var engine = new AmberFumeAlembicEngine();

        // 1. Hearth overheating relief when retort exceeds scorch band
        uint overheatId = engine.RegisterAlembic(
            new Vector3(8.5f, 6.0f, 8.5f),
            condenserCoilFlow01: 0.75f,
            resinKind: AmberResinChargeKind.GlowCapSporeResin,
            initialRetortTempK: 640.0f,
            initialResinKg: 25.0f,
            initialSporeHerbKg: 10.0f,
            mode: AmberAlembicMode.SerpentineCondensing);

        for (ulong t = 1; t <= 25; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetAlembic(overheatId, out AmberFumeAlembicNode overheated));
        Assert.True(overheated.HearthOverheatRelief01 >= 0.45f);
        Assert.True(overheated.ReliefVentFluxWatts > 100.0f);
        Assert.Equal(AmberAlembicOperationalState.HearthOverheatRelief, overheated.OperationalState);
        Assert.True(overheated.CavernVaporBuoyancyMps > 0.5f);
        Assert.True(overheated.TincturePotency01 < 0.86f);

        // 2. Verdigris fouling accumulates over prolonged condensing and scouring restores yield
        uint verdigrisId = engine.RegisterAlembic(
            new Vector3(20.5f, 6.0f, 8.5f),
            condenserCoilFlow01: 0.85f,
            resinKind: AmberResinChargeKind.PineAmberSap,
            initialRetortTempK: 470.0f,
            initialResinKg: 38.0f,
            initialSporeHerbKg: 12.0f,
            mode: AmberAlembicMode.SerpentineCondensing);

        engine.Step(26UL, world);
        Assert.True(engine.TryGetAlembic(verdigrisId, out AmberFumeAlembicNode initialClean));
        float initialVerdigris = initialClean.CoilVerdigris01;

        for (ulong t = 27; t <= 1200; t++)
        {
            if (t % 200 == 0)
            {
                engine.LoadAmberResinCharge(verdigrisId, AmberResinChargeKind.PineAmberSap, 10.0f, 2.0f);
            }
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetAlembic(verdigrisId, out AmberFumeAlembicNode fouled));
        Assert.True(fouled.CoilVerdigris01 > initialVerdigris);
        float fouledCondensationRate = fouled.VaporCondensationRateKgPerSec;

        Assert.True(engine.ScourVerdigrisCoil(verdigrisId));
        engine.Step(1201UL, world);
        Assert.True(engine.TryGetAlembic(verdigrisId, out AmberFumeAlembicNode scoured));
        Assert.True(scoured.CoilVerdigris01 < fouled.CoilVerdigris01);
        Assert.True(scoured.VaporCondensationRateKgPerSec > fouledCondensationRate);

        // 3. Chimney blockage & FloodedChoked transitions
        uint floodId = engine.RegisterAlembic(
            new Vector3(32.5f, 6.0f, 8.5f),
            condenserCoilFlow01: 0.80f,
            resinKind: AmberResinChargeKind.ViperMossTallow,
            initialRetortTempK: 465.0f,
            initialResinKg: 25.0f,
            initialSporeHerbKg: 8.0f,
            mode: AmberAlembicMode.SerpentineCondensing);

        // Overhead blockage (>= 2 solid voxels at y+2..y+4) clears IsVentClear without flooding
        world.SetVoxel(32, 8, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
        world.SetVoxel(32, 9, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
        engine.Step(1202UL, world);
        Assert.True(engine.TryGetAlembic(floodId, out AmberFumeAlembicNode chokedVent));
        Assert.Equal((byte)0, chokedVent.IsVentClear);
        Assert.NotEqual(AmberAlembicOperationalState.FloodedChoked, chokedVent.OperationalState);

        // Deep water below (fluidDepth >= 4) forces FloodedChoked, zero buoyancy, zero condensation
        world.SetVoxel(32, 5, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 5));
        engine.Step(1203UL, world);
        Assert.True(engine.TryGetAlembic(floodId, out AmberFumeAlembicNode flooded));
        Assert.Equal((byte)1, flooded.HasCoolantWaterNearby);
        Assert.Equal(AmberAlembicOperationalState.FloodedChoked, flooded.OperationalState);
        Assert.Equal(0.0f, flooded.CavernVaporBuoyancyMps);
        Assert.Equal(0.0f, flooded.VaporCondensationRateKgPerSec);
        Assert.Equal(0.0f, flooded.DripRateMlPerSec);
        Assert.True(flooded.RetortTempK < chokedVent.RetortTempK);

        // Shallow adjacent water (fluidDepth: 2) acts as coolant without flooding
        world.SetVoxel(32, 5, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
        world.SetVoxel(33, 6, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 288, fluidDepth: 2));
        world.SetVoxel(31, 6, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 288, fluidDepth: 2));
        world.SetVoxel(32, 6, 9, Voxel.CreateFluid(MaterialId.LiquidWater, 288, fluidDepth: 2));
        world.SetVoxel(32, 6, 7, Voxel.CreateFluid(MaterialId.LiquidWater, 288, fluidDepth: 2));
        engine.Step(1204UL, world);
        Assert.True(engine.TryGetAlembic(floodId, out AmberFumeAlembicNode cooled));
        Assert.Equal((byte)1, cooled.HasCoolantWaterNearby);
        Assert.NotEqual(AmberAlembicOperationalState.FloodedChoked, cooled.OperationalState);
    }

    [Fact]
    public void Coupling_WithVoxelWorld_UnifiedField_DfThermodynamics_AndCausalFluxBus_PropagatesBidirectionally()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var dfThermo = new DfThermodynamicsEngine(16, 12, 16);
        var fluxBus = new CausalFluxBus();
        var engine = new AmberFumeAlembicEngine();

        Vector3 alembicPos = new(8.5f, 6.0f, 8.5f);
        Vector3 gridAnchor = new(8.0f, 4.0f, 8.0f);

        SeedMagmaHearth(world, 8, 6, 8);
        // Surround with cavern spore flora & shallow coolant water for multi-channel voxel coupling
        world.SetVoxel(9, 6, 8, Voxel.CreateSolid(MaterialId.FloraSporeCap, 295));
        world.SetVoxel(7, 6, 8, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 295));
        world.SetVoxel(8, 6, 9, Voxel.CreateFluid(MaterialId.LiquidWater, 288, fluidDepth: 2));
        world.SetVoxel(8, 6, 7, Voxel.CreateFluid(MaterialId.LiquidWater, 288, fluidDepth: 2));

        SeedUnifiedCell(unifiedField, 8, 5, 8, tempK: 920.0f, enthalpyJ: 450_000.0f);
        SeedUnifiedCell(unifiedField, 8, 7, 8, tempK: 293.15f, enthalpyJ: 0.0f);
        SeedUnifiedCell(unifiedField, 8, 8, 8, tempK: 293.15f, enthalpyJ: 0.0f);

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachDfThermodynamics(dfThermo, gridAnchor);
        Assert.Equal(gridAnchor, engine.ThermoGridAnchorWorld);

        uint id = engine.RegisterAlembic(
            alembicPos,
            condenserCoilFlow01: 0.80f,
            resinKind: AmberResinChargeKind.GlowCapSporeResin,
            initialRetortTempK: 520.0f,
            initialResinKg: 30.0f,
            initialSporeHerbKg: 6.0f,
            mode: AmberAlembicMode.HearthReliefDraft);

        // External Thermal & BioElectricSomatic flux boosts
        fluxBus.Emit(CausalFluxQuantum.Create(alembicPos, 5.0f, 12.0f, 1UL, CausalFluxKind.Thermal, 99));
        fluxBus.Emit(CausalFluxQuantum.Create(alembicPos, 4.0f, 12.0f, 1UL, CausalFluxKind.BioElectricSomatic, 99));

        for (ulong t = 1; t <= 40; t++)
        {
            engine.UpdateSimulation(t, 0.016f, world, unifiedField, dfThermo, fluxBus);
        }

        Assert.True(engine.TryGetAlembic(id, out AmberFumeAlembicNode coupled));
        Assert.Equal((byte)1, coupled.HasHearthHeatBelow);
        Assert.Equal((byte)1, coupled.HasCoolantWaterNearby);
        Assert.Equal((byte)1, coupled.HasSporeFloraNearby);
        Assert.True(coupled.CoupledVoxelsCount >= 8);

        // UnifiedPotentialField received enthalpy & steam at (8,8,8) and trophic biomass at (8,7,8)
        Assert.True(unifiedField.TryGetCell(8, 8, 8, out UnifiedCellState ventCell));
        Assert.True(ventCell.ThermalEnthalpyJ > 0.0f);
        Assert.True(ventCell.SteamMassKg >= 0.0f);

        Assert.True(unifiedField.TryGetCell(8, 7, 8, out UnifiedCellState aromaCell));
        Assert.True(aromaCell.NutrientCarbonMassKg > 0.0f || aromaCell.AccumulatedTrophicFluxKg > 0.0f);

        // DfThermodynamicsEngine updated cell at anchor-mapped coordinates above ambient Urist
        int lx = (int)MathF.Floor(alembicPos.X - gridAnchor.X) + (dfThermo.SizeX / 2);
        int ly = (int)MathF.Floor(alembicPos.Y - gridAnchor.Y) + 2;
        int lz = (int)MathF.Floor(alembicPos.Z - gridAnchor.Z) + (dfThermo.SizeZ / 2);
        Assert.True(dfThermo.InBounds(lx, ly, lz));
        float ambientUrist = UnifiedCellState.KelvinToUrist(AmberFumeAlembicEngine.AmbientCavernTempK);
        Assert.True(dfThermo.GetCell(lx, ly, lz).TemperatureUrist > ambientUrist);

        // CausalFluxBus received Thermal and BioElectricSomatic emissions from alembic
        Assert.True(fluxBus.Sample(alembicPos + new Vector3(0.0f, 2.3f, 0.0f), CausalFluxKind.Thermal, 40UL) > 0.0f);
        Assert.True(fluxBus.Sample(alembicPos + new Vector3(0.0f, 1.8f, 0.0f), CausalFluxKind.BioElectricSomatic, 40UL) > 0.0f);

        // High HydrologyPressure flux (> 10.0f) induces FloodedChoked state
        fluxBus.Emit(CausalFluxQuantum.Create(alembicPos, 24.0f, 12.0f, 41UL, CausalFluxKind.HydrologyPressure, 98));
        engine.Step(41UL, world, unifiedField, dfThermo, fluxBus);
        Assert.True(engine.TryGetAlembic(id, out AmberFumeAlembicNode hydroChoked));
        Assert.Equal(AmberAlembicOperationalState.FloodedChoked, hydroChoked.OperationalState);
    }

    [Fact]
    public void DoubleBufferedSnapshot_PublishesLockFreePingPongBuffers_WithoutMutation()
    {
        var world = new VoxelWorld();
        SeedMagmaHearth(world, 8, 6, 8);
        SeedMagmaHearth(world, 18, 6, 8);

        var engine = new AmberFumeAlembicEngine();
        uint a1 = engine.RegisterAlembic(new Vector3(8.5f, 6.0f, 8.5f), initialRetortTempK: 490.0f);
        uint a2 = engine.RegisterAlembic(new Vector3(18.5f, 6.0f, 8.5f), initialRetortTempK: 525.0f, condenserCoilFlow01: 0.25f);

        AmberFumeAlembicSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.False(initial.Initialized);

        engine.Step(1UL, world);
        AmberFumeAlembicSnapshot snap1 = engine.SnapshotBuffer.Current;
        Assert.True(snap1.Initialized);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);
        Assert.Equal(2, snap1.AlembicCount);
        Assert.Equal(a1, snap1.Alembics[0].AlembicId);
        Assert.Equal(a2, snap1.Alembics[1].AlembicId);
        Assert.Equal(engine.VaporPlumeCount, snap1.VaporPlumeCount);

        engine.Step(2UL, world);
        AmberFumeAlembicSnapshot snap2 = engine.SnapshotBuffer.Current;
        Assert.False(ReferenceEquals(snap1, snap2));
        Assert.Equal(2UL, snap2.Frame.MicroTickIndex);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);

        engine.Step(3UL, world);
        AmberFumeAlembicSnapshot snap3 = engine.SnapshotBuffer.Current;
        Assert.True(ReferenceEquals(snap1, snap3));
        Assert.Equal(3UL, snap3.Frame.MicroTickIndex);

        var manualSnapshot = new AmberFumeAlembicSnapshot();
        engine.CaptureSnapshot(manualSnapshot);
        Assert.True(manualSnapshot.Initialized);
        Assert.Equal(3UL, manualSnapshot.Frame.MicroTickIndex);
        Assert.Equal(2, manualSnapshot.AlembicCount);
        Assert.Equal(engine.VaporPlumeCount, manualSnapshot.VaporPlumeCount);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var dfThermo = new DfThermodynamicsEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new AmberFumeAlembicEngine();
        var manualSnapshot = new AmberFumeAlembicSnapshot();

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(14.5f, 6.0f, 6.5f);
        Vector3 p3 = new(6.5f, 6.0f, 14.5f);
        Vector3 p4 = new(14.5f, 6.0f, 14.5f);

        SeedMagmaHearth(world, 6, 6, 6);
        SeedMagmaHearth(world, 14, 6, 6);
        world.SetVoxel(6, 5, 14, Voxel.CreateSolid(MaterialId.RockBasalt, 310));
        SeedMagmaHearth(world, 14, 6, 14);

        // Pre-populate VoxelWorld chunks around all alembics so Step() never lazily allocates a chunk
        for (int z = 4; z <= 16; z++)
        {
            for (int x = 4; x <= 16; x++)
            {
                if (!world.GetVoxel(x, 6, z).IsSolid && !world.GetVoxel(x, 6, z).IsFluid && ((x + z) & 3) == 0)
                {
                    world.SetVoxel(x, 6, z, Voxel.CreateSolid(MaterialId.FloraSporeCap, 295));
                }
            }
        }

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

        SeedUnifiedCell(unifiedField, 6, 5, 6, 860.0f, 380_000.0f);
        SeedUnifiedCell(unifiedField, 14, 5, 6, 780.0f, 310_000.0f);
        SeedUnifiedCell(unifiedField, 14, 5, 14, 910.0f, 420_000.0f);

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachDfThermodynamics(dfThermo, new Vector3(10.0f, 4.0f, 10.0f));

        uint id1 = engine.RegisterAlembic(p1, 0.0f, 0.85f, AmberResinChargeKind.GlowCapSporeResin, 470.0f, 24.0f, 10.0f, AmberAlembicMode.SerpentineCondensing);
        uint id2 = engine.RegisterAlembic(p2, 0.8f, 0.65f, AmberResinChargeKind.RunicGoldleafBalm, 510.0f, 28.0f, 12.0f, AmberAlembicMode.SporeSteeping);
        uint id3 = engine.RegisterAlembic(p3, 1.6f, 0.45f, AmberResinChargeKind.PineAmberSap, 430.0f, 20.0f, 6.0f, AmberAlembicMode.SimmeringRetort);
        uint id4 = engine.RegisterAlembic(p4, 2.4f, 0.25f, AmberResinChargeKind.DeepMyceliumPitch, 555.0f, 32.0f, 9.0f, AmberAlembicMode.HearthReliefDraft);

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

                float flow = -0.1f + (((rng >> 4) & 31U) * 0.04f);
                engine.SetCondenserCoilFlow(targetId, flow);

                AmberAlembicMode mode = (AmberAlembicMode)((rng >> 9) % 6U);
                engine.SetAlembicMode(targetId, mode);
            }

            if ((t % 23UL) == 0UL)
            {
                uint chargeTarget = ((rng >> 2) & 1U) == 0U ? id1 : id3;
                AmberResinChargeKind kind = (AmberResinChargeKind)(1U + ((rng >> 6) % 5U));
                float resinMass = 2.0f + (((rng >> 11) & 15U) * 0.9f);
                float sporeMass = 1.0f + (((rng >> 15) & 7U) * 0.5f);
                engine.LoadAmberResinCharge(chargeTarget, kind, resinMass, sporeMass);
            }

            if ((t % 37UL) == 0UL)
            {
                uint ventTarget = ((rng >> 3) & 1U) == 0U ? id2 : id4;
                float ventIntensity = 0.25f + (((rng >> 14) & 15U) * 0.05f);
                engine.VentPressureSeal(ventTarget, ventIntensity);
            }

            if ((t % 47UL) == 0UL)
            {
                engine.CollectTincturePhials(id1);
                engine.CollectTincturePhials(id2);
                engine.ScourVerdigrisCoil(id4);
            }

            if ((t % 19UL) == 0UL)
            {
                float mag = 1.5f + ((rng >> 18) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 14.0f, t, CausalFluxKind.Thermal, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, mag * 0.6f, 12.0f, t, CausalFluxKind.BioElectricSomatic, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(p3, mag * 0.4f, 10.0f, t, CausalFluxKind.HydrologyPressure, 3));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, dfThermo, fluxBus);
            dfThermo.Step(t);
            engine.CaptureSnapshot(manualSnapshot);
            AmberFumeAlembicSnapshot published = engine.SnapshotBuffer.Current;

            ref readonly AmberFumeAlembicSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActiveAlembicCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.AlembicCount == 4);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(float.IsFinite(frame.MeanRetortTempK) && frame.MeanRetortTempK >= AmberFumeAlembicEngine.AmbientCavernTempK && frame.MeanRetortTempK <= AmberFumeAlembicEngine.MaxRetortTempK);
            Assert.True(float.IsFinite(frame.PeakRetortTempK) && frame.PeakRetortTempK >= AmberFumeAlembicEngine.AmbientCavernTempK && frame.PeakRetortTempK <= AmberFumeAlembicEngine.MaxRetortTempK);
            Assert.True(float.IsFinite(frame.MeanVaporPressureKPa) && frame.MeanVaporPressureKPa >= AmberFumeAlembicEngine.AtmosphericPressureKPa && frame.MeanVaporPressureKPa <= AmberFumeAlembicEngine.MaxSealPressureKPa);
            Assert.True(float.IsFinite(frame.TotalCollectedTinctureMl) && frame.TotalCollectedTinctureMl >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalVentedVaporKg) && frame.TotalVentedVaporKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalHearthReliefWatts) && frame.TotalHearthReliefWatts >= 0.0f);

            for (int i = 0; i < published.AlembicCount; i++)
            {
                ref readonly AmberFumeAlembicNode node = ref published.Alembics[i];
                Assert.True(float.IsFinite(node.RetortTempK) && node.RetortTempK >= AmberFumeAlembicEngine.AmbientCavernTempK && node.RetortTempK <= AmberFumeAlembicEngine.MaxRetortTempK);
                Assert.True(float.IsFinite(node.RetortTargetTempK) && node.RetortTargetTempK >= AmberFumeAlembicEngine.AmbientCavernTempK && node.RetortTargetTempK <= AmberFumeAlembicEngine.MaxRetortTempK);
                Assert.True(float.IsFinite(node.HearthDraftTempK) && node.HearthDraftTempK >= AmberFumeAlembicEngine.AmbientCavernTempK);
                Assert.True(float.IsFinite(node.NetHeatFluxWatts));
                Assert.True(float.IsFinite(node.AmberResinChargeKg) && node.AmberResinChargeKg >= 0.0f);
                Assert.True(float.IsFinite(node.ResinBoilFraction01) && node.ResinBoilFraction01 >= 0.0f && node.ResinBoilFraction01 <= 1.0f);
                Assert.True(float.IsFinite(node.VaporHeadPressureKPa) && node.VaporHeadPressureKPa >= AmberFumeAlembicEngine.AtmosphericPressureKPa && node.VaporHeadPressureKPa <= AmberFumeAlembicEngine.MaxSealPressureKPa);
                Assert.True(float.IsFinite(node.CondenserCoilFlow01) && node.CondenserCoilFlow01 >= 0.0f && node.CondenserCoilFlow01 <= 1.0f);
                Assert.True(float.IsFinite(node.CoilTempK) && node.CoilTempK >= AmberFumeAlembicEngine.AmbientCavernTempK - 6.5f && node.CoilTempK <= AmberFumeAlembicEngine.MaxRetortTempK);
                Assert.True(float.IsFinite(node.CoilVerdigris01) && node.CoilVerdigris01 >= 0.0f && node.CoilVerdigris01 <= 1.0f);
                Assert.True(float.IsFinite(node.VaporCondensationRateKgPerSec) && node.VaporCondensationRateKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.CondenserHeatRejectionWatts) && node.CondenserHeatRejectionWatts >= 0.0f);
                Assert.True(float.IsFinite(node.PressureSealIntegrity01) && node.PressureSealIntegrity01 >= 0.0f && node.PressureSealIntegrity01 <= 1.0f);
                Assert.True(float.IsFinite(node.PressureSealLift01) && node.PressureSealLift01 >= 0.0f && node.PressureSealLift01 <= 1.0f);
                Assert.True(float.IsFinite(node.HearthOverheatRelief01) && node.HearthOverheatRelief01 >= 0.0f && node.HearthOverheatRelief01 <= 1.0f);
                Assert.True(float.IsFinite(node.ReliefVentFluxWatts) && node.ReliefVentFluxWatts >= 0.0f);
                Assert.True(float.IsFinite(node.TotalVentedVaporKg) && node.TotalVentedVaporKg >= 0.0f);
                Assert.True(float.IsFinite(node.SporeHerbChargeKg) && node.SporeHerbChargeKg >= 0.0f);
                Assert.True(float.IsFinite(node.DripRateMlPerSec) && node.DripRateMlPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.CollectedTinctureMl) && node.CollectedTinctureMl >= 0.0f);
                Assert.True(float.IsFinite(node.TincturePotency01) && node.TincturePotency01 >= 0.0f && node.TincturePotency01 <= 1.0f);
                Assert.True(float.IsFinite(node.CavernAromaStrength01) && node.CavernAromaStrength01 >= 0.0f && node.CavernAromaStrength01 <= 1.0f);
                Assert.True(float.IsFinite(node.CavernVaporBuoyancyMps) && node.CavernVaporBuoyancyMps >= 0.0f);
            }

            for (int p = 0; p < published.VaporPlumeCount; p++)
            {
                ref readonly AmberVaporPlumeNode plume = ref published.VaporPlumes[p];
                Assert.True(float.IsFinite(plume.Origin.X) && float.IsFinite(plume.Origin.Y) && float.IsFinite(plume.Origin.Z));
                Assert.True(float.IsFinite(plume.PlumeApex.X) && float.IsFinite(plume.PlumeApex.Y) && float.IsFinite(plume.PlumeApex.Z));
                Assert.True(float.IsFinite(plume.VaporTempK) && plume.VaporTempK >= AmberFumeAlembicEngine.AmbientCavernTempK);
                Assert.True(float.IsFinite(plume.BuoyancyVelocityMps) && plume.BuoyancyVelocityMps >= 0.0f);
                Assert.True(float.IsFinite(plume.AmberFumeDensity01) && plume.AmberFumeDensity01 >= 0.0f && plume.AmberFumeDensity01 <= 1.0f);
                Assert.True(float.IsFinite(plume.SporeAroma01) && plume.SporeAroma01 >= 0.0f && plume.SporeAroma01 <= 1.0f);
                Assert.True(float.IsFinite(plume.RadiusMeters) && plume.RadiusMeters > 0.0f);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(before, after);
        Assert.True(engine.TryGetAlembic(id1, out _));
        Assert.True(engine.TryGetAlembic(id4, out _));
    }
}
