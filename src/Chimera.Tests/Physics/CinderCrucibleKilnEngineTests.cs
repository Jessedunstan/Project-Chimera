using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class CinderCrucibleKilnEngineTests
{
    private static void SeedMagmaHearth(VoxelWorld world, int bx, int by, int bz)
    {
        world.SetVoxel(bx, by - 1, bz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1380));
        world.SetVoxel(bx + 1, by - 1, bz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1360));
        world.SetVoxel(bx - 1, by - 1, bz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1360));
        world.SetVoxel(bx, by - 1, bz + 1, Voxel.CreateFluid(MaterialId.LiquidMagma, 1360));
        world.SetVoxel(bx, by - 1, bz - 1, Voxel.CreateFluid(MaterialId.LiquidMagma, 1360));
    }

    private static void SeedUnifiedThermalCell(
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
        var engine = new CinderCrucibleKilnEngine();

        // Non-finite positions rejected
        Assert.Equal(0u, engine.RegisterKiln(new Vector3(float.NaN, 6.0f, 6.0f)));
        Assert.Equal(0u, engine.RegisterKiln(new Vector3(6.0f, float.PositiveInfinity, 6.0f)));
        Assert.Equal(0u, engine.RegisterKiln(new Vector3(6.0f, 6.0f, float.NegativeInfinity)));

        // Out-of-range parameters clamped and non-finite fallbacks applied
        uint k1 = engine.RegisterKiln(
            new Vector3(8.5f, 6.0f, 8.5f),
            facingYawRad: float.NaN,
            tuyereShutterOpen01: 4.5f,
            chargeKind: CupelChargeKind.RunicBronzeOre,
            initialFirebrickTempK: 9999.0f,
            initialFuelKg: 999.0f,
            mode: CinderKilnMode.CupelSmelting,
            glazeBatchCount: 99);

        Assert.NotEqual(0u, k1);
        Assert.True(engine.TryGetKiln(k1, out CinderCrucibleKilnNode n1));
        Assert.Equal(0.0f, n1.FacingYawRad);
        Assert.Equal(1.0f, n1.TuyereShutterOpen01);
        Assert.Equal(CinderCrucibleKilnEngine.MaxFirebrickTempK, n1.FirebrickTempK);
        Assert.Equal(CinderCrucibleKilnEngine.MaxFuelChargeKg, n1.FuelChargeKg);
        Assert.Equal(24, n1.GlazeBatchCount);
        Assert.Equal(CinderKilnOperationalState.RefractorySoaking, n1.OperationalState);
        Assert.True(n1.IsIncandescent);

        // Missing ID guards
        Assert.False(engine.TryGetKiln(0u, out _));
        Assert.False(engine.TryGetKiln(999u, out _));
        Assert.False(engine.SetTuyereShutter(999u, 0.5f));
        Assert.False(engine.SetTuyereShutter(k1, float.NaN));
        Assert.False(engine.SetKilnMode(999u, CinderKilnMode.Dormant));
        Assert.False(engine.LoadCupelCharge(999u, CupelChargeKind.SlagIronBloom, 10.0f));
        Assert.False(engine.LoadGlazeBatch(999u, 4));
        Assert.False(engine.TriggerWaterQuench(999u, 10.0f));
        Assert.False(engine.SkimSlagAndTapCupel(999u));
        Assert.False(engine.PurgeAshFlue(999u));

        // Mutators on valid kiln
        Assert.True(engine.SetTuyereShutter(k1, -0.5f));
        Assert.True(engine.TryGetKiln(k1, out n1));
        Assert.Equal(0.0f, n1.TuyereShutterOpen01);

        Assert.True(engine.SetKilnMode(k1, CinderKilnMode.Dormant));
        Assert.True(engine.LoadCupelCharge(k1, CupelChargeKind.CinnabarSilicaGlaze, 20.0f, 5.0f));
        Assert.True(engine.TryGetKiln(k1, out n1));
        Assert.Equal(CinderKilnMode.GlazeVitrifying, n1.Mode);
        Assert.Equal(CupelChargeKind.CinnabarSilicaGlaze, n1.ChargeKind);
        Assert.Equal(34.0f, n1.CupelChargeMassKg, 2);

        // Loading CupelChargeKind.None zeroes cupel charge mass
        Assert.True(engine.LoadCupelCharge(k1, CupelChargeKind.None, 20.0f, 0.0f));
        Assert.True(engine.TryGetKiln(k1, out n1));
        Assert.Equal(0.0f, n1.CupelChargeMassKg);

        // LoadGlazeBatch switches from PreheatingBrick to GlazeVitrifying and clamps batch count
        Assert.True(engine.SetKilnMode(k1, CinderKilnMode.PreheatingBrick));
        Assert.True(engine.LoadGlazeBatch(k1, 6));
        Assert.True(engine.TryGetKiln(k1, out n1));
        Assert.Equal(CinderKilnMode.GlazeVitrifying, n1.Mode);
        Assert.Equal(24, n1.GlazeBatchCount);

        // Skim fails before molten pool forms
        Assert.False(engine.SkimSlagAndTapCupel(k1));

        // PurgeAshFlue sets AshFluePurging mode
        Assert.True(engine.PurgeAshFlue(k1));
        Assert.True(engine.TryGetKiln(k1, out n1));
        Assert.Equal(CinderKilnMode.AshFluePurging, n1.Mode);

        // Fill up to MaxKilns and reject overflow
        for (int i = 1; i < CinderCrucibleKilnEngine.MaxKilns; i++)
        {
            uint extraId = engine.RegisterKiln(new Vector3(12.0f + i * 2.0f, 6.0f, 8.0f));
            Assert.NotEqual(0u, extraId);
        }
        Assert.Equal(CinderCrucibleKilnEngine.MaxKilns, engine.KilnCount);
        Assert.Equal(0u, engine.RegisterKiln(new Vector3(99.0f, 6.0f, 8.0f)));

        // Reset clears state, frame, and snapshots
        engine.Step(1UL);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        engine.Reset();
        Assert.Equal(0, engine.KilnCount);
        Assert.Equal(0, engine.FluePlumeCount);
        Assert.False(engine.TryGetKiln(k1, out _));
        Assert.Equal(0, engine.LatestFrame.ActiveKilnCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.KilnCount);
    }

    [Fact]
    public void RefractoryInertia_AndTuyereDraftShutter_ControlCombustionAndAshClogging()
    {
        var engine = new CinderCrucibleKilnEngine();
        uint wideOpenId = engine.RegisterKiln(
            new Vector3(6.5f, 6.0f, 6.5f),
            tuyereShutterOpen01: 0.95f,
            chargeKind: CupelChargeKind.RunicBronzeOre,
            initialFirebrickTempK: 760.0f,
            initialFuelKg: 50.0f,
            mode: CinderKilnMode.CupelSmelting);

        uint chokedId = engine.RegisterKiln(
            new Vector3(18.5f, 6.0f, 6.5f),
            tuyereShutterOpen01: 0.08f,
            chargeKind: CupelChargeKind.RunicBronzeOre,
            initialFirebrickTempK: 760.0f,
            initialFuelKg: 50.0f,
            mode: CinderKilnMode.CupelSmelting);

        uint dormantId = engine.RegisterKiln(
            new Vector3(30.5f, 6.0f, 6.5f),
            tuyereShutterOpen01: 0.95f,
            chargeKind: CupelChargeKind.RunicBronzeOre,
            initialFirebrickTempK: 760.0f,
            initialFuelKg: 50.0f,
            mode: CinderKilnMode.Dormant);

        engine.Step(1UL);
        Assert.True(engine.TryGetKiln(wideOpenId, out CinderCrucibleKilnNode open1));
        Assert.True(engine.TryGetKiln(chokedId, out CinderCrucibleKilnNode choked1));
        Assert.True(engine.TryGetKiln(dormantId, out CinderCrucibleKilnNode dormant1));

        // Refractory thermal inertia prevents instantaneous jumps on tick 1
        Assert.InRange(open1.FirebrickTempK, 740.0f, 820.0f);
        Assert.True(open1.TuyereDraftVelocityMps > choked1.TuyereDraftVelocityMps);
        Assert.True(open1.FuelBurnRateKgPerSec > choked1.FuelBurnRateKgPerSec);
        Assert.Equal(0.0f, dormant1.TuyereDraftVelocityMps);
        Assert.Equal(0.0f, dormant1.FuelBurnRateKgPerSec);

        // Run 240 ticks (4 seconds) to observe diverging firebrick temperatures & ash buildup
        for (ulong t = 2; t <= 240; t++)
        {
            engine.UpdateSimulation(t, 1.0f / 60.0f);
        }

        Assert.True(engine.TryGetKiln(wideOpenId, out CinderCrucibleKilnNode open2));
        Assert.True(engine.TryGetKiln(chokedId, out CinderCrucibleKilnNode choked2));
        Assert.True(engine.TryGetKiln(dormantId, out CinderCrucibleKilnNode dormant2));

        Assert.True(open2.FirebrickTempK > choked2.FirebrickTempK);
        Assert.True(choked2.FirebrickTempK > dormant2.FirebrickTempK);
        Assert.True(open2.FuelChargeKg < 50.0f);
        Assert.Equal(50.0f, dormant2.FuelChargeKg);
        Assert.True(open2.AshFlueHeatRejectionWatts > 250.0f);
        Assert.True(engine.FluePlumeCount >= 1);

        // PurgeAshFlue clears clog and reverts to CupelSmelting once clear
        Assert.True(engine.SetTuyereShutter(chokedId, 0.70f));
        float clogBeforePurge = choked2.FlueAshClog01;
        Assert.True(engine.PurgeAshFlue(chokedId));
        for (ulong t = 241; t <= 270; t++)
        {
            engine.Step(t);
        }
        Assert.True(engine.TryGetKiln(chokedId, out CinderCrucibleKilnNode purged));
        Assert.True(purged.FlueAshClog01 <= clogBeforePurge);
        Assert.Equal(CinderKilnMode.CupelSmelting, purged.Mode);
    }

    [Fact]
    public void MoltenSlagCupelSeparation_AndCeramicGlazeVitrification_ProduceExpectedYields()
    {
        var world = new VoxelWorld();
        SeedMagmaHearth(world, 10, 6, 10);
        // Adjacent natural SoilClay voxel should vitrify into MineralSlag once glaze reaches 1.0
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                world.SetVoxel(10 + dx, 6, 10 + dz, Voxel.CreateSolid(MaterialId.SoilClay, 320));
            }
        }

        var engine = new CinderCrucibleKilnEngine();
        uint cupelId = engine.RegisterKiln(
            new Vector3(10.5f, 6.0f, 10.5f),
            tuyereShutterOpen01: 0.72f,
            chargeKind: CupelChargeKind.RunicBronzeOre,
            initialFirebrickTempK: 1240.0f,
            initialFuelKg: 60.0f,
            mode: CinderKilnMode.CupelSmelting,
            glazeBatchCount: 0);

        uint glazeId = engine.RegisterKiln(
            new Vector3(24.5f, 6.0f, 10.5f),
            tuyereShutterOpen01: 0.65f,
            chargeKind: CupelChargeKind.CinnabarSilicaGlaze,
            initialFirebrickTempK: 1260.0f,
            initialFuelKg: 60.0f,
            mode: CinderKilnMode.GlazeVitrifying,
            glazeBatchCount: 6);
        SeedMagmaHearth(world, 24, 6, 10);

        bool sawCupelSeparating = false;
        bool sawClayVitrifiedToSlag = false;
        for (ulong t = 1; t <= 720; t++)
        {
            engine.Step(t, world);
            if (engine.TryGetKiln(cupelId, out CinderCrucibleKilnNode ck) &&
                ck.OperationalState == CinderKilnOperationalState.CupelSeparating)
            {
                sawCupelSeparating = true;
            }
        }

        Assert.True(sawCupelSeparating);
        Assert.True(engine.TryGetKiln(cupelId, out CinderCrucibleKilnNode meltedCupel));
        Assert.True(meltedCupel.MoltenPoolFraction01 >= 0.35f);
        Assert.True(meltedCupel.SlagTapFraction01 >= 0.15f);

        // Tap cupel and skim slag
        float chargeBeforeTap = meltedCupel.CupelChargeMassKg;
        Assert.True(engine.SkimSlagAndTapCupel(cupelId));
        Assert.True(engine.TryGetKiln(cupelId, out CinderCrucibleKilnNode tappedCupel));
        Assert.True(tappedCupel.RefinedMetalYieldKg > 0.0f);
        Assert.True(tappedCupel.SlagSkimMassKg > 0.0f);
        Assert.True(tappedCupel.CupelChargeMassKg < chargeBeforeTap);
        Assert.True(tappedCupel.CupelTiltingAngleRad > 0.50f);

        // Glaze vitrification completed vessels and preserved luster
        Assert.True(engine.TryGetKiln(glazeId, out CinderCrucibleKilnNode vitrifiedGlaze));
        Assert.Equal(6, vitrifiedGlaze.VitrifiedVesselCount);
        Assert.Equal(0, vitrifiedGlaze.GlazeBatchCount);
        Assert.True(vitrifiedGlaze.GlazeVitrification01 >= 0.999f);
        Assert.True(vitrifiedGlaze.GlazeLuster01 >= 0.65f);
        Assert.Equal(CinderKilnOperationalState.GlazeVitrified, vitrifiedGlaze.OperationalState);

        // Check if adjacent clay vitrified around glaze kiln (once glaze kiln hit 0.99+ and ticked % 30)
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                world.SetVoxel(24 + dx, 6, 10 + dz, Voxel.CreateSolid(MaterialId.SoilClay, 320));
            }
        }
        for (ulong t = 721; t <= 810; t++)
        {
            engine.Step(t, world);
        }
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                if (world.GetVoxel(24 + dx, 6, 10 + dz).Material == MaterialId.MineralSlag)
                {
                    sawClayVitrifiedToSlag = true;
                }
            }
        }
        Assert.True(sawClayVitrifiedToSlag);
    }

    [Fact]
    public void WaterQuenchSteamBursts_OverfireSlagLock_AndFloodedChoked_StatesBehaveCorrectly()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new CinderCrucibleKilnEngine();

        // 1. Water-quench steam burst and plume generation
        uint quenchId = engine.RegisterKiln(
            new Vector3(8.5f, 6.0f, 8.5f),
            tuyereShutterOpen01: 0.70f,
            chargeKind: CupelChargeKind.RunicBronzeOre,
            initialFirebrickTempK: 1180.0f,
            initialFuelKg: 40.0f,
            mode: CinderKilnMode.CupelSmelting);

        Assert.True(engine.TriggerWaterQuench(quenchId, 16.0f));
        engine.Step(1UL, world, unifiedField, null, fluxBus);

        Assert.True(engine.TryGetKiln(quenchId, out CinderCrucibleKilnNode bursting));
        Assert.True(bursting.IsQuenchBursting);
        Assert.Equal(CinderKilnOperationalState.SteamQuenchBurst, bursting.OperationalState);
        Assert.True(bursting.SteamBurstIntensity01 > 0.08f);
        Assert.True(bursting.SteamBurstMassKg > 0.0f);
        Assert.True(bursting.SteamPressureKPa > 101.325f);
        Assert.True(bursting.TotalSteamQuenchedKg > 0.0f);
        Assert.True(bursting.FirebrickTempK < 1180.0f);
        Assert.True(engine.FluePlumeCount >= 1);
        Assert.Equal((byte)1, engine.FluePlumes[0].IsQuenchBurst);

        // Drain stored quench water over subsequent ticks and confirm decay + mode return
        for (ulong t = 2; t <= 240; t++)
        {
            engine.Step(t, world, unifiedField, null, fluxBus);
        }
        Assert.True(engine.TryGetKiln(quenchId, out CinderCrucibleKilnNode postBurst));
        Assert.False(postBurst.IsQuenchBursting);
        Assert.Equal(0.0f, postBurst.QuenchWaterStoredKg);
        Assert.Equal(CinderKilnMode.CupelSmelting, postBurst.Mode);

        // 2. Overfired slag lock & glaze luster penalty
        uint overfireId = engine.RegisterKiln(
            new Vector3(20.5f, 6.0f, 8.5f),
            tuyereShutterOpen01: 0.90f,
            chargeKind: CupelChargeKind.ObsidianFrit,
            initialFirebrickTempK: CinderCrucibleKilnEngine.OverfireSlagThresholdK + 120.0f,
            initialFuelKg: 70.0f,
            mode: CinderKilnMode.GlazeVitrifying,
            glazeBatchCount: 4);

        engine.Step(241UL, world);
        Assert.True(engine.TryGetKiln(overfireId, out CinderCrucibleKilnNode overfired));
        Assert.Equal(CinderKilnOperationalState.OverfiredSlagLock, overfired.OperationalState);
        Assert.True(overfired.GlazeLuster01 < overfired.GlazeVitrification01);

        // 3. Flooded / choked transitions via VoxelWorld deep fluid and chimney blockage
        uint floodId = engine.RegisterKiln(
            new Vector3(32.5f, 6.0f, 8.5f),
            tuyereShutterOpen01: 0.85f,
            chargeKind: CupelChargeKind.SlagIronBloom,
            initialFirebrickTempK: 960.0f,
            initialFuelKg: 35.0f,
            mode: CinderKilnMode.CupelSmelting);

        // Solid chimney blockage above (2+ solid voxels at y+2..y+4) reduces draft without flooding
        world.SetVoxel(32, 8, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
        world.SetVoxel(32, 9, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
        engine.Step(242UL, world);
        Assert.True(engine.TryGetKiln(floodId, out CinderCrucibleKilnNode chokedChimney));
        Assert.Equal((byte)0, chokedChimney.IsFlueClear);
        Assert.Equal((byte)0, chokedChimney.HasWaterContact);

        // Deep water below (fluidDepth >= 4) forces FloodedChoked & zero draft
        world.SetVoxel(32, 5, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 6));
        engine.Step(243UL, world);
        Assert.True(engine.TryGetKiln(floodId, out CinderCrucibleKilnNode flooded));
        Assert.Equal((byte)1, flooded.HasWaterContact);
        Assert.Equal(CinderKilnOperationalState.FloodedChoked, flooded.OperationalState);
        Assert.Equal(0.0f, flooded.TuyereDraftVelocityMps);
        Assert.Equal(0.0f, flooded.FuelBurnRateKgPerSec);
        Assert.True(flooded.FirebrickTempK < chokedChimney.FirebrickTempK);

        // Thin puddle (fluidDepth <= 2) on hot kiln flash-boils into quench water
        world.SetVoxel(32, 5, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
        world.SetVoxel(33, 5, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 2));
        world.SetVoxel(31, 5, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 2));
        world.SetVoxel(32, 5, 9, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 2));
        world.SetVoxel(32, 5, 7, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 2));
        for (ulong t = 244; t <= 260; t++)
        {
            engine.Step(t, world);
        }
        Assert.True(engine.TryGetKiln(floodId, out CinderCrucibleKilnNode flashBoiled));
        Assert.True(flashBoiled.TotalSteamQuenchedKg > 0.0f);
    }

    [Fact]
    public void Coupling_WithVoxelWorld_UnifiedField_DfThermodynamics_AndCausalFluxBus_PropagatesBidirectionally()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var dfThermo = new DfThermodynamicsEngine(16, 12, 16);
        var fluxBus = new CausalFluxBus();
        var engine = new CinderCrucibleKilnEngine();

        Vector3 kilnPos = new(8.5f, 6.0f, 8.5f);
        Vector3 gridAnchor = new(8.0f, 4.0f, 8.0f);

        SeedMagmaHearth(world, 8, 6, 8);
        SeedUnifiedThermalCell(unifiedField, 8, 5, 8, tempK: 1300.0f, enthalpyJ: 900_000.0f);
        SeedUnifiedThermalCell(unifiedField, 8, 8, 8, tempK: 293.15f, enthalpyJ: 0.0f);
        SeedUnifiedThermalCell(unifiedField, 8, 7, 8, tempK: 293.15f, enthalpyJ: 0.0f);

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachDfThermodynamics(dfThermo, gridAnchor);

        uint id = engine.RegisterKiln(
            kilnPos,
            tuyereShutterOpen01: 0.85f,
            chargeKind: CupelChargeKind.RunicBronzeOre,
            initialFirebrickTempK: 1120.0f,
            initialFuelKg: 55.0f,
            mode: CinderKilnMode.CupelSmelting);

        // External thermal flux boost & quench trigger to test emission of Thermal, HydrologyPressure, and KineticShockwave
        fluxBus.Emit(CausalFluxQuantum.Create(kilnPos, 5.0f, 12.0f, 1UL, CausalFluxKind.Thermal, 99));
        Assert.True(engine.TriggerWaterQuench(id, 12.0f));

        for (ulong t = 1; t <= 40; t++)
        {
            engine.Step(t, world, unifiedField, dfThermo, fluxBus);
        }

        Assert.True(engine.TryGetKiln(id, out CinderCrucibleKilnNode coupled));
        Assert.Equal((byte)1, coupled.HasMagmaHearthBelow);
        Assert.True(coupled.CoupledVoxelsCount >= 8);

        // UnifiedPotentialField received flue enthalpy at (8,8,8) and steam/elastic stress at (8,7,8)
        Assert.True(unifiedField.TryGetCell(8, 8, 8, out UnifiedCellState flueCell));
        Assert.True(flueCell.ThermalEnthalpyJ > 0.0f);

        Assert.True(unifiedField.TryGetCell(8, 7, 8, out UnifiedCellState steamCell));
        Assert.True(steamCell.SteamMassKg > 0.0f);
        Assert.True(steamCell.ElasticStressPa > 0.0f);

        // DfThermodynamicsEngine updated cell at anchor-mapped coordinates above ambient Urist
        int lx = (int)MathF.Floor(kilnPos.X - gridAnchor.X) + (dfThermo.SizeX / 2);
        int ly = (int)MathF.Floor(kilnPos.Y - gridAnchor.Y) + 2;
        int lz = (int)MathF.Floor(kilnPos.Z - gridAnchor.Z) + (dfThermo.SizeZ / 2);
        Assert.True(dfThermo.InBounds(lx, ly, lz));
        float ambientUrist = UnifiedCellState.KelvinToUrist(CinderCrucibleKilnEngine.AmbientCavernTempK);
        Assert.True(dfThermo.GetCell(lx, ly, lz).TemperatureUrist > ambientUrist);

        // CausalFluxBus received Thermal, HydrologyPressure, and KineticShockwave emissions from kiln
        Assert.True(fluxBus.Sample(kilnPos + new Vector3(0.0f, 2.8f, 0.0f), CausalFluxKind.Thermal, 40UL) > 0.0f);
        Assert.True(fluxBus.Sample(kilnPos + new Vector3(0.0f, 1.8f, 0.0f), CausalFluxKind.HydrologyPressure, 40UL) > 0.0f);
        Assert.True(fluxBus.Sample(kilnPos + new Vector3(0.0f, 1.6f, 0.0f), CausalFluxKind.KineticShockwave, 40UL) > 0.0f);

        // High HydrologyPressure flux (> 8.5f) induces FloodedChoked state
        fluxBus.Emit(CausalFluxQuantum.Create(kilnPos, 24.0f, 12.0f, 41UL, CausalFluxKind.HydrologyPressure, 98));
        engine.Step(41UL, world, unifiedField, dfThermo, fluxBus);
        Assert.True(engine.TryGetKiln(id, out CinderCrucibleKilnNode hydroChoked));
        Assert.Equal((byte)1, hydroChoked.HasWaterContact);
        Assert.Equal(CinderKilnOperationalState.FloodedChoked, hydroChoked.OperationalState);
    }

    [Fact]
    public void DoubleBufferedSnapshot_PublishesLockFreePingPongBuffers_WithoutMutation()
    {
        var world = new VoxelWorld();
        SeedMagmaHearth(world, 8, 6, 8);
        SeedMagmaHearth(world, 18, 6, 8);

        var engine = new CinderCrucibleKilnEngine();
        uint k1 = engine.RegisterKiln(new Vector3(8.5f, 6.0f, 8.5f), initialFirebrickTempK: 1100.0f);
        uint k2 = engine.RegisterKiln(new Vector3(18.5f, 6.0f, 8.5f), initialFirebrickTempK: 920.0f);

        CinderCrucibleKilnSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.False(initial.Initialized);

        engine.Step(1UL, world);
        CinderCrucibleKilnSnapshot snap1 = engine.SnapshotBuffer.Current;
        Assert.True(snap1.Initialized);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);
        Assert.Equal(2, snap1.KilnCount);
        Assert.Equal(k1, snap1.Kilns[0].KilnId);
        Assert.Equal(k2, snap1.Kilns[1].KilnId);
        Assert.Equal(engine.FluePlumeCount, snap1.FluePlumeCount);

        engine.Step(2UL, world);
        CinderCrucibleKilnSnapshot snap2 = engine.SnapshotBuffer.Current;
        Assert.False(ReferenceEquals(snap1, snap2));
        Assert.Equal(2UL, snap2.Frame.MicroTickIndex);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);

        engine.Step(3UL, world);
        CinderCrucibleKilnSnapshot snap3 = engine.SnapshotBuffer.Current;
        Assert.True(ReferenceEquals(snap1, snap3));
        Assert.Equal(3UL, snap3.Frame.MicroTickIndex);

        var manualSnapshot = new CinderCrucibleKilnSnapshot();
        engine.CaptureSnapshot(manualSnapshot);
        Assert.True(manualSnapshot.Initialized);
        Assert.Equal(3UL, manualSnapshot.Frame.MicroTickIndex);
        Assert.Equal(2, manualSnapshot.KilnCount);
        Assert.Equal(engine.FluePlumeCount, manualSnapshot.FluePlumeCount);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var dfThermo = new DfThermodynamicsEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new CinderCrucibleKilnEngine();
        var manualSnapshot = new CinderCrucibleKilnSnapshot();

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(14.5f, 6.0f, 6.5f);
        Vector3 p3 = new(6.5f, 6.0f, 14.5f);
        Vector3 p4 = new(14.5f, 6.0f, 14.5f);

        SeedMagmaHearth(world, 6, 6, 6);
        SeedMagmaHearth(world, 14, 6, 6);
        world.SetVoxel(6, 5, 14, Voxel.CreateSolid(MaterialId.RockBasalt, 310));
        SeedMagmaHearth(world, 14, 6, 14);

        // Pre-populate VoxelWorld chunks around all kilns so Step() never lazily allocates a chunk
        for (int z = 4; z <= 16; z++)
        {
            for (int x = 4; x <= 16; x++)
            {
                if (!world.GetVoxel(x, 6, z).IsSolid && !world.GetVoxel(x, 6, z).IsFluid && ((x + z) & 3) == 0)
                {
                    world.SetVoxel(x, 6, z, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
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

        SeedUnifiedThermalCell(unifiedField, 6, 5, 6, 1280.0f, 750_000.0f);
        SeedUnifiedThermalCell(unifiedField, 14, 5, 6, 1100.0f, 520_000.0f);
        SeedUnifiedThermalCell(unifiedField, 14, 5, 14, 1340.0f, 880_000.0f);

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachDfThermodynamics(dfThermo, new Vector3(10.0f, 4.0f, 10.0f));

        uint id1 = engine.RegisterKiln(p1, 0.0f, 0.80f, CupelChargeKind.RunicBronzeOre, 1150.0f, 65.0f, CinderKilnMode.CupelSmelting, 4);
        uint id2 = engine.RegisterKiln(p2, 0.8f, 0.65f, CupelChargeKind.CinnabarSilicaGlaze, 1220.0f, 55.0f, CinderKilnMode.GlazeVitrifying, 8);
        uint id3 = engine.RegisterKiln(p3, 1.6f, 0.45f, CupelChargeKind.SlagIronBloom, 860.0f, 45.0f, CinderKilnMode.PreheatingBrick, 2);
        uint id4 = engine.RegisterKiln(p4, 2.4f, 0.90f, CupelChargeKind.AdamantFluxClay, 1360.0f, 75.0f, CinderKilnMode.CupelSmelting, 6);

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

            if ((t % 13UL) == 0UL)
            {
                uint targetId = (rng & 3U) switch
                {
                    0U => id1,
                    1U => id2,
                    2U => id3,
                    _ => id4
                };

                float shutter = -0.1f + (((rng >> 4) & 31U) * 0.04f);
                engine.SetTuyereShutter(targetId, shutter);

                CinderKilnMode mode = (CinderKilnMode)((rng >> 9) % 6U);
                engine.SetKilnMode(targetId, mode);
            }

            if ((t % 23UL) == 0UL)
            {
                uint chargeTarget = ((rng >> 2) & 1U) == 0U ? id1 : id4;
                CupelChargeKind kind = (CupelChargeKind)(1U + ((rng >> 6) % 5U));
                float mass = 4.0f + (((rng >> 11) & 15U) * 1.5f);
                engine.LoadCupelCharge(chargeTarget, kind, mass, 6.0f);
                engine.LoadGlazeBatch(id2, 2);
            }

            if ((t % 31UL) == 0UL)
            {
                uint quenchTarget = ((rng >> 3) & 1U) == 0U ? id2 : id3;
                float waterKg = 4.0f + (((rng >> 14) & 15U) * 1.25f);
                engine.TriggerWaterQuench(quenchTarget, waterKg);
            }

            if ((t % 41UL) == 0UL)
            {
                engine.SkimSlagAndTapCupel(id1);
                engine.SkimSlagAndTapCupel(id4);
                engine.PurgeAshFlue(id3);
            }

            if ((t % 19UL) == 0UL)
            {
                float mag = 1.5f + ((rng >> 18) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 14.0f, t, CausalFluxKind.Thermal, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p3, mag * 0.5f, 10.0f, t, CausalFluxKind.HydrologyPressure, 2));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, dfThermo, fluxBus);
            dfThermo.Step(t);
            engine.CaptureSnapshot(manualSnapshot);
            CinderCrucibleKilnSnapshot published = engine.SnapshotBuffer.Current;

            ref readonly CinderCrucibleKilnSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActiveKilnCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.KilnCount == 4);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(float.IsFinite(frame.MeanFirebrickTempK) && frame.MeanFirebrickTempK >= CinderCrucibleKilnEngine.AmbientCavernTempK && frame.MeanFirebrickTempK <= CinderCrucibleKilnEngine.MaxFirebrickTempK);
            Assert.True(float.IsFinite(frame.PeakFirebrickTempK) && frame.PeakFirebrickTempK >= CinderCrucibleKilnEngine.AmbientCavernTempK && frame.PeakFirebrickTempK <= CinderCrucibleKilnEngine.MaxFirebrickTempK);
            Assert.True(float.IsFinite(frame.TotalMoltenMetalYieldKg) && frame.TotalMoltenMetalYieldKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalSlagSkimmedKg) && frame.TotalSlagSkimmedKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalSteamBurstMassKg) && frame.TotalSteamBurstMassKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalFlueHeatRejectionWatts) && frame.TotalFlueHeatRejectionWatts >= 0.0f);

            for (int i = 0; i < published.KilnCount; i++)
            {
                ref readonly CinderCrucibleKilnNode kiln = ref published.Kilns[i];
                Assert.True(float.IsFinite(kiln.FirebrickTempK) && kiln.FirebrickTempK >= CinderCrucibleKilnEngine.AmbientCavernTempK && kiln.FirebrickTempK <= CinderCrucibleKilnEngine.MaxFirebrickTempK);
                Assert.True(float.IsFinite(kiln.FirebrickTargetTempK) && kiln.FirebrickTargetTempK >= CinderCrucibleKilnEngine.AmbientCavernTempK && kiln.FirebrickTargetTempK <= CinderCrucibleKilnEngine.MaxFirebrickTempK);
                Assert.True(float.IsFinite(kiln.HearthMagmaDraftTempK) && kiln.HearthMagmaDraftTempK >= CinderCrucibleKilnEngine.AmbientCavernTempK);
                Assert.True(float.IsFinite(kiln.HeatFluxWatts));
                Assert.True(float.IsFinite(kiln.TuyereShutterOpen01) && kiln.TuyereShutterOpen01 >= 0.0f && kiln.TuyereShutterOpen01 <= 1.0f);
                Assert.True(float.IsFinite(kiln.TuyereDraftVelocityMps) && kiln.TuyereDraftVelocityMps >= 0.0f);
                Assert.True(float.IsFinite(kiln.FuelChargeKg) && kiln.FuelChargeKg >= 0.0f);
                Assert.True(float.IsFinite(kiln.FuelBurnRateKgPerSec) && kiln.FuelBurnRateKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(kiln.FlueAshClog01) && kiln.FlueAshClog01 >= 0.0f && kiln.FlueAshClog01 <= 1.0f);
                Assert.True(float.IsFinite(kiln.CupelChargeMassKg) && kiln.CupelChargeMassKg >= 0.0f);
                Assert.True(float.IsFinite(kiln.MoltenPoolFraction01) && kiln.MoltenPoolFraction01 >= 0.0f && kiln.MoltenPoolFraction01 <= 1.0f);
                Assert.True(float.IsFinite(kiln.SlagTapFraction01) && kiln.SlagTapFraction01 >= 0.0f && kiln.SlagTapFraction01 <= 1.0f);
                Assert.True(float.IsFinite(kiln.RefinedMetalYieldKg) && kiln.RefinedMetalYieldKg >= 0.0f);
                Assert.True(float.IsFinite(kiln.SlagSkimMassKg) && kiln.SlagSkimMassKg >= 0.0f);
                Assert.True(float.IsFinite(kiln.CupelTiltingAngleRad) && kiln.CupelTiltingAngleRad >= 0.0f);
                Assert.True(float.IsFinite(kiln.GlazeVitrification01) && kiln.GlazeVitrification01 >= 0.0f && kiln.GlazeVitrification01 <= 1.0f);
                Assert.True(float.IsFinite(kiln.GlazeLuster01) && kiln.GlazeLuster01 >= 0.0f && kiln.GlazeLuster01 <= 1.0f);
                Assert.True(float.IsFinite(kiln.QuenchWaterStoredKg) && kiln.QuenchWaterStoredKg >= 0.0f);
                Assert.True(float.IsFinite(kiln.SteamBurstIntensity01) && kiln.SteamBurstIntensity01 >= 0.0f && kiln.SteamBurstIntensity01 <= 1.0f);
                Assert.True(float.IsFinite(kiln.SteamBurstMassKg) && kiln.SteamBurstMassKg >= 0.0f);
                Assert.True(float.IsFinite(kiln.SteamPressureKPa) && kiln.SteamPressureKPa >= 0.0f);
                Assert.True(float.IsFinite(kiln.QuenchShockCooldownSec) && kiln.QuenchShockCooldownSec >= 0.0f);
                Assert.True(float.IsFinite(kiln.TotalSteamQuenchedKg) && kiln.TotalSteamQuenchedKg >= 0.0f);
                Assert.True(float.IsFinite(kiln.AshFlueHeatRejectionWatts) && kiln.AshFlueHeatRejectionWatts >= 0.0f);
            }

            for (int p = 0; p < published.FluePlumeCount; p++)
            {
                ref readonly CinderFluePlumeNode plume = ref published.FluePlumes[p];
                Assert.True(float.IsFinite(plume.Origin.X) && float.IsFinite(plume.Origin.Y) && float.IsFinite(plume.Origin.Z));
                Assert.True(float.IsFinite(plume.PlumeApex.X) && float.IsFinite(plume.PlumeApex.Y) && float.IsFinite(plume.PlumeApex.Z));
                Assert.True(float.IsFinite(plume.FlueTempK) && plume.FlueTempK >= CinderCrucibleKilnEngine.AmbientCavernTempK);
                Assert.True(float.IsFinite(plume.SteamDensity01) && plume.SteamDensity01 >= 0.0f && plume.SteamDensity01 <= 1.0f);
                Assert.True(float.IsFinite(plume.AshDensity01) && plume.AshDensity01 >= 0.0f && plume.AshDensity01 <= 1.0f);
                Assert.True(float.IsFinite(plume.UpdraftVelocityMps) && plume.UpdraftVelocityMps >= 0.0f);
                Assert.True(float.IsFinite(plume.RadiusMeters) && plume.RadiusMeters > 0.0f);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(before, after);
        Assert.True(engine.TryGetKiln(id1, out _));
        Assert.True(engine.TryGetKiln(id4, out _));
    }
}
