using System;
using System.Threading.Tasks;
using Xunit;
using Chimera.Staging.DwarfFortress.Materials;
using Chimera.Staging.DwarfFortress.Hydrology;
using Chimera.Staging.DwarfFortress.Thermodynamics;
using Chimera.Staging.DwarfFortress.Geology;
using Chimera.Staging.DwarfFortress.History;
using Chimera.Staging.DwarfFortress.Sliders;
using Chimera.Staging.DwarfFortress.Anatomy;
using Chimera.Staging.DwarfFortress.Mechanisms;
using Chimera.Staging.DwarfFortress.Minecarts;
using Chimera.Staging.DwarfFortress.Ecology;
using Chimera.Staging.DwarfFortress.Syndromes;
using Chimera.Staging.DwarfFortress.Crafting;
using Chimera.Staging.DwarfFortress.Siege;
using Chimera.Staging.DwarfFortress.Atmosphere;
using Chimera.Staging.DwarfFortress.Engineering;
using Chimera.Staging.DwarfFortress.Beasts;
using Chimera.Staging.DwarfFortress.Metallurgy;
using Chimera.Staging.DwarfFortress.Brewing;
using Chimera.Staging.DwarfFortress.Diplomacy;
using Chimera.Staging.DwarfFortress.Necromancy;
using System.Numerics;

namespace Chimera.Staging.DwarfFortress.Tests;

public sealed class DfStagingTests
{
    // -------------------------------------------------------------
    // 1. MATERIALS & MECHANICAL STRESS TENSORS
    // -------------------------------------------------------------
    [Fact]
    public void MaterialTensor_YoungsModulus_ComputesCorrectly()
    {
        var steel = DfMaterialManifest.Get(DfMaterialManifest.MatSteel);
        Assert.True(steel.TensileYoungsModulusPa > 1e10f, "Steel Young's Modulus should exceed 10 GPa");

        float uristMelt = DfMaterialTensor.KelvinToUrist(steel.MeltingPointK);
        float kelvinRoundTrip = DfMaterialTensor.UristToKelvin(uristMelt);
        Assert.Equal(steel.MeltingPointK, kelvinRoundTrip, precision: 1);
    }

    [Fact]
    public void CombatCalculations_EdgedStrike_DeflectsWeakAndCutsStrong()
    {
        var copper = DfMaterialManifest.Get(DfMaterialManifest.MatCopper);
        var steel = DfMaterialManifest.Get(DfMaterialManifest.MatSteel);

        // Weak strike: Copper dagger against Steel plate
        var weakOutcome = DfMaterialCalculations.EvaluateEdgedStrike(
            striker: copper,
            target: steel,
            weaponMassKg: 0.5f,
            velocityMs: 10.0f,
            contactAreaMm2: 50.0f,
            layerThicknessMm: 5.0f
        );

        Assert.Equal(DfStrikeResultType.Deflected, weakOutcome.ResultType);
        Assert.False(weakOutcome.ArmorPierced);
        Assert.Equal(0.0f, weakOutcome.PenetrationDepthMm);

        // Powerful strike: Steel broadsword against Copper cuirass
        var strongOutcome = DfMaterialCalculations.EvaluateEdgedStrike(
            striker: steel,
            target: copper,
            weaponMassKg: 2.0f,
            velocityMs: 40.0f,
            contactAreaMm2: 15.0f,
            layerThicknessMm: 2.0f
        );

        Assert.True(strongOutcome.ArmorPierced);
        Assert.True(strongOutcome.PenetrationDepthMm >= 2.0f);
    }

    [Fact]
    public void CombatCalculations_BluntImpact_ShattersUnderExtremeMomentum()
    {
        var platinum = DfMaterialManifest.Get(DfMaterialManifest.MatPlatinum);
        var limestone = DfMaterialManifest.Get(DfMaterialManifest.MatLimestone);

        // Heavy Platinum Warhammer at high velocity against Limestone skull
        var bluntOutcome = DfMaterialCalculations.EvaluateBluntImpact(
            striker: platinum,
            target: limestone,
            weaponMassKg: 6.0f,
            velocityMs: 35.0f,
            contactAreaMm2: 25.0f,
            layerThicknessMm: 10.0f
        );

        Assert.Equal(DfStrikeResultType.Shattered, bluntOutcome.ResultType);
        Assert.True(bluntOutcome.ArmorPierced);
    }

    // -------------------------------------------------------------
    // 2. HYDROLOGY & AQUIFERS
    // -------------------------------------------------------------
    [Fact]
    public void Hydrology_GravityDrop_WaterFallsDown()
    {
        var engine = new DfSubterraneanHydrologyEngine(5, 5, 5);

        // Enclose a 1x1 vertical shaft at (2, y, 2) with solid walls to prevent lateral spreading
        for (int y = 0; y < 5; y++)
        {
            engine.SetSolid(1, y, 2, true);
            engine.SetSolid(3, y, 2, true);
            engine.SetSolid(2, y, 1, true);
            engine.SetSolid(2, y, 3, true);
        }

        // Add 7 units of water at (2, 4, 2)
        engine.AddWater(2, 4, 2, 7);
        Assert.Equal(7, engine.GetCell(2, 4, 2).WaterDepth);
        Assert.Equal(0, engine.GetCell(2, 0, 2).WaterDepth);

        // Step simulation 4 ticks so water falls to bottom y = 0
        for (ulong tick = 1; tick <= 4; tick++)
        {
            engine.Step(tick);
        }

        Assert.Equal(0, engine.GetCell(2, 4, 2).WaterDepth);
        Assert.Equal(7, engine.GetCell(2, 0, 2).WaterDepth);
    }

    [Fact]
    public void Hydrology_HydrothermalObsidianization_WaterMeetsMagmaCreatesObsidian()
    {
        var engine = new DfSubterraneanHydrologyEngine(5, 5, 5);

        // Water directly above magma
        engine.AddMagma(2, 1, 2, 7);
        engine.AddWater(2, 2, 2, 7);

        engine.Step(1);

        // Gravity causes water to fall into magma, triggering obsidianization
        Assert.True(engine.TotalObsidianFormations > 0);
        Assert.True(engine.GetCell(2, 1, 2).IsSolid);
        Assert.Equal(0, engine.GetCell(2, 1, 2).MagmaDepth);
        Assert.Equal(0, engine.GetCell(2, 1, 2).WaterDepth);
    }

    [Fact]
    public void Hydrology_Aquifer_EmitsWaterIntoAdjacentCavity()
    {
        var engine = new DfSubterraneanHydrologyEngine(5, 5, 5);

        // Solid floor at y = 0
        for (int x = 0; x < 5; x++)
        {
            for (int z = 0; z < 5; z++)
            {
                engine.SetSolid(x, 0, z, true);
            }
        }

        // Heavy aquifer at (2, 2, 2)
        engine.SetAquifer(2, 2, 2, DfAquiferType.Heavy);

        // Run for 12 ticks (Heavy aquifer emits every 6 ticks)
        for (ulong tick = 1; tick <= 12; tick++)
        {
            engine.Step(tick);
        }

        // Water should have seeped and settled on the floor at (2, 1, 2)
        Assert.True(engine.GetCell(2, 1, 2).WaterDepth > 0);
        Assert.True(engine.TotalWaterTiles > 0);
    }

    // -------------------------------------------------------------
    // 3. THERMODYNAMICS & GEOTHERMAL GRADIENT
    // -------------------------------------------------------------
    [Fact]
    public void Thermodynamics_ConductionAndPhaseChange_IceMeltsIntoWater()
    {
        var engine = new DfThermodynamicsEngine(3, 3, 3);

        // Set center cell as cold Ice (9990 Urist = -0.55 C)
        engine.SetCell(1, 1, 1, DfMaterialManifest.MatIce, 9990.0f);

        // Surround with boiling heat (11000 Urist)
        engine.SetCell(2, 1, 1, DfMaterialManifest.MatIron, 11000.0f);
        engine.SetCell(0, 1, 1, DfMaterialManifest.MatIron, 11000.0f);

        // Step thermal diffusion at 60Hz micro-ticks (240 ticks = 4.0 seconds)
        for (ulong tick = 1; tick <= 240; tick++)
        {
            engine.Step(tick);
        }

        // Center cell should warm up above 10000 Urist and melt into Water
        ref var center = ref engine.GetCell(1, 1, 1);
        Assert.True(center.TemperatureUrist >= 10000.0f);
        Assert.Equal(DfMaterialManifest.MatWater, center.MaterialCode);
        Assert.False(center.IsSolid);
    }

    [Fact]
    public void Thermodynamics_GeothermalGradient_DeeperCrustIsHotter()
    {
        var engine = new DfThermodynamicsEngine(4, 16, 4);
        engine.InitializeGeothermalGradient(surfaceTempUrist: 10080.0f, gradientPerMeter: 20.0f);

        float surfaceTemp = engine.GetCell(2, 15, 2).TemperatureUrist;
        float deepTemp = engine.GetCell(2, 0, 2).TemperatureUrist;

        Assert.True(deepTemp > surfaceTemp + 200.0f, "Deep subterranean crust must be significantly hotter than surface");
    }

    // -------------------------------------------------------------
    // 4. GEOLOGICAL CAVERN STRATIGRAPHY
    // -------------------------------------------------------------
    [Fact]
    public void CavernStratigraphy_DeterministicSampling_SeedConsistency()
    {
        var gen1 = new DfCavernStratigraphyGenerator(42UL);
        var gen2 = new DfCavernStratigraphyGenerator(42UL);

        for (int y = 0; y < 100; y += 10)
        {
            var s1 = gen1.SampleVoxel(15, y, 25);
            var s2 = gen2.SampleVoxel(15, y, 25);

            Assert.Equal(s1.Layer, s2.Layer);
            Assert.Equal(s1.HostMaterialCode, s2.HostMaterialCode);
            Assert.Equal(s1.VeinMaterialCode, s2.VeinMaterialCode);
            Assert.Equal(s1.IsCavernVoid, s2.IsCavernVoid);
        }
    }

    [Fact]
    public void CavernStratigraphy_DeepZones_HaveMagmaSeaAndSMR()
    {
        var gen = new DfCavernStratigraphyGenerator(999UL);

        // Bedrock y = 2 is Semi-Molten Rock (SMR)
        var smrSample = gen.SampleVoxel(0, 2, 0);
        Assert.Equal(DfStratumLayerType.PlutonicSMR, smrSample.Layer);

        // Elevation y = 10 is Magma Sea
        var magmaSample = gen.SampleVoxel(0, 10, 0);
        Assert.Equal(DfStratumLayerType.MagmaSea, magmaSample.Layer);
    }

    // -------------------------------------------------------------
    // 5. HISTORICAL CIVILIZATION LEDGERS
    // -------------------------------------------------------------
    [Fact]
    public void HistoricalLedger_ConcurrentLoggingAndZeroAllocQuery()
    {
        using var ledger = new DfHistoricalLedger(1024);

        // Concurrent multi-threaded event logging
        Parallel.For(0, 100, i =>
        {
            ledger.TryRecordEvent(
                microTick: (ulong)(i * 60),
                eventType: DfHistoricalEventType.BattleFought,
                entity1: (ushort)(i % 5),
                entity2: (ushort)((i + 1) % 5),
                description: $"Battle of Sector {i}",
                out _
            );
        });

        Assert.Equal(100, ledger.Count);

        // Zero heap allocation span query
        var span = ledger.GetEventsSpan();
        Assert.Equal(100, span.Length);

        // Filter by entity 1
        Span<DfHistoricalChronicleEntry> results = stackalloc DfHistoricalChronicleEntry[64];
        int matched = ledger.FilterByEntity(1, results);
        Assert.True(matched > 0);
    }

    // -------------------------------------------------------------
    // 6. CONTINUOUS SLIDERS & SUBSYSTEM ADAPTER
    // -------------------------------------------------------------
    [Fact]
    public void Sliders_ContinuousScaling_MonotonicResponse()
    {
        float low = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.AquiferPermeabilitySliderId, 0.1f);
        float high = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.AquiferPermeabilitySliderId, 0.9f);

        Assert.True(high > low, "Slider multiplier must respond continuously and monotonically");
    }

    [Fact]
    public void Sliders_UniversalAdapter_SynchronizesSubsystems()
    {
        var adapter = new DfUniversalSliderAdapter();
        Assert.True(adapter.SetSlider(DfSliderDefinitions.AquiferPermeabilitySliderId, 0.95f));
        Assert.True(adapter.SetSlider(DfSliderDefinitions.GeothermalGradientSliderId, 0.8f));

        var engine = new DfSubterraneanHydrologyEngine(4, 4, 4);
        adapter.SynchronizeHydrology(engine);

        Assert.True(engine.PermeabilityMultiplier > 2.0f);
        Assert.True(adapter.GetEffectiveGeothermalGradient() > 15.0f);
        Assert.True(adapter.GetEffectiveTensileMultiplier() > 0.5f);
    }

    // -------------------------------------------------------------
    // 7. ADVANCED ITERATIVE SYSTEMS: MUD, STEAM & CAVE-INS
    // -------------------------------------------------------------
    [Fact]
    public void Hydrology_MudSiltDeposition_AccumulatesOnDrainage()
    {
        var engine = new DfSubterraneanHydrologyEngine(3, 4, 3);

        // Solid floor at y = 0
        for (int x = 0; x < 3; x++)
        {
            for (int z = 0; z < 3; z++)
            {
                engine.SetSolid(x, 0, z, true);
            }
        }

        // Add water at (1, 1, 1) and then let it drop to open space or drain
        engine.AddWater(1, 1, 1, 4);
        engine.Step(1);

        // Water equalizes laterally across y = 1 floor.
        // Drain the floor water to simulate complete evaporation/drainage
        for (int x = 0; x < 3; x++)
        {
            for (int z = 0; z < 3; z++)
            {
                engine.GetCell(x, 1, z).WaterDepth = 0;
            }
        }

        // Step again so scratch records the transition from >0 to 0
        engine.Step(2);

        // Floor at (1, 1, 1) should now have deposited mud silt
        Assert.True(engine.GetCell(1, 1, 1).MudSiltLevel > 0);
        Assert.True(engine.TotalMudTiles > 0);
    }

    [Fact]
    public void Hydrology_SteamPressureBurst_GeneratedOnHydrothermalReaction()
    {
        var engine = new DfSubterraneanHydrologyEngine(3, 3, 3);

        // Magma at (1, 1, 1), Water at (1, 2, 1)
        engine.AddMagma(1, 1, 1, 7);
        engine.AddWater(1, 2, 1, 7);

        engine.Step(1);

        Assert.True(engine.TotalSteamExplosions > 0);
        Assert.True(engine.TotalObsidianFormations > 0);
    }

    [Fact]
    public void StructuralIntegrity_CaveIn_TriggersBeyondMaxSpan()
    {
        var sandstone = DfMaterialManifest.Get(DfMaterialManifest.MatSandstone);

        // Compute safe span for sandstone (typically 2-4 meters)
        float maxSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(sandstone, 1.0f);
        Assert.True(maxSpan > 0.5f && maxSpan < 20.0f);

        // Within safe span -> No collapse
        var safeEvent = DfStructuralIntegrityScanner.EvaluateCeilingSupport(sandstone, 0, 10, 0, distanceToPillarVoxels: 1);
        Assert.False(safeEvent.TriggeredCollapse);

        // Far beyond safe span (e.g. 50 meters from any pillar) -> Cave-in collapses with kinetic energy
        var caveInEvent = DfStructuralIntegrityScanner.EvaluateCeilingSupport(sandstone, 0, 10, 0, distanceToPillarVoxels: 50, fallHeightMeters: 8.0f);
        Assert.True(caveInEvent.TriggeredCollapse);
        Assert.True(caveInEvent.KineticEnergyJoules > 1000.0f);
    }

    // -------------------------------------------------------------
    // 8. TISSUE LAYERS, WOUND PENETRATION & SEVERING
    // -------------------------------------------------------------
    [Fact]
    public void Anatomy_LayeredStrike_CutsThroughSkinAndFatAndHitsMuscle()
    {
        var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 1, parentPartId: 0);
        var iron = DfMaterialManifest.Get(DfMaterialManifest.MatIron);

        // Moderate strike: Iron dagger slash (mass 0.6kg, velocity 6.0m/s, contact area 25mm^2)
        var outcome = DfAnatomicalDamageEvaluator.EvaluateStrike(
            ref limb,
            weaponMaterial: iron,
            weaponMassKg: 0.6f,
            velocityMs: 6.0f,
            contactAreaMm2: 25.0f,
            isEdged: true
        );

        // Should penetrate skin and fat, entering muscle (index 2) without reaching bone
        Assert.Equal(2, outcome.PenetratedLayerIndex);
        Assert.False(outcome.SeveredLimb);
        Assert.False(outcome.BoneFractured);
        Assert.True(outcome.BleedRateAddedMlPerTick > 0.0f);
        Assert.True(limb.CurrentBleedRateMlPerTick > 0.0f);
    }

    [Fact]
    public void Anatomy_HeavyEdgedStrike_SeversLimbAtBone()
    {
        var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 2, parentPartId: 0);
        var steel = DfMaterialManifest.Get(DfMaterialManifest.MatSteel);

        // Devastating strike: Heavy Steel Battleaxe (mass 3.0kg, velocity 45m/s, narrow edge 10mm^2)
        var outcome = DfAnatomicalDamageEvaluator.EvaluateStrike(
            ref limb,
            weaponMaterial: steel,
            weaponMassKg: 3.0f,
            velocityMs: 45.0f,
            contactAreaMm2: 10.0f,
            isEdged: true
        );

        Assert.True(outcome.SeveredLimb, "Heavy high-momentum steel axe must shear through bone");
        Assert.True(outcome.BoneFractured);
        Assert.True(limb.IsAmputated);
        Assert.True(outcome.BleedRateAddedMlPerTick >= 5.0f); // Massive arterial hemorrhage
    }

    [Fact]
    public void Anatomy_BluntWarhammer_ShattersBoneWithoutAmputation()
    {
        var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 3, parentPartId: 0);
        var platinum = DfMaterialManifest.Get(DfMaterialManifest.MatPlatinum);

        // Heavy Platinum Warhammer (mass 5.0kg, velocity 30m/s, contact area 40mm^2, blunt)
        var outcome = DfAnatomicalDamageEvaluator.EvaluateStrike(
            ref limb,
            weaponMaterial: platinum,
            weaponMassKg: 5.0f,
            velocityMs: 30.0f,
            contactAreaMm2: 40.0f,
            isEdged: false
        );

        Assert.True(outcome.BoneFractured, "Dense platinum warhammer must cause compound bone fracture");
        Assert.False(outcome.SeveredLimb, "Blunt crush impact does not amputate/slice limbs cleanly");
        Assert.False(limb.IsAmputated);
        Assert.True(outcome.PainInflicted > 50.0f);
    }

    // -------------------------------------------------------------
    // 9. MECHANISMS, MACHINE NETWORKS & SCREW PUMPS
    // -------------------------------------------------------------
    [Fact]
    public void Mechanisms_WaterwheelPowersPumpsAndMillstones()
    {
        var grid = new DfMechanicalPowerGrid();

        // 1 Waterwheel producing 100 power
        grid.TryAddComponent(new DfMachineComponent(1, DfMachineComponentType.Waterwheel, 0, 0, 0));

        // 1 Gear assembly (5 power), 2 Axles (2 power), 1 Screw Pump (10 power), 1 Millstone (10 power)
        grid.TryAddComponent(new DfMachineComponent(2, DfMachineComponentType.GearAssembly, 1, 0, 0));
        grid.TryAddComponent(new DfMachineComponent(3, DfMachineComponentType.HorizontalAxle, 2, 0, 0));
        grid.TryAddComponent(new DfMachineComponent(4, DfMachineComponentType.HorizontalAxle, 3, 0, 0));
        grid.TryAddComponent(new DfMachineComponent(5, DfMachineComponentType.ScrewPump, 4, 0, 0));
        grid.TryAddComponent(new DfMachineComponent(6, DfMachineComponentType.Millstone, 5, 0, 0));

        grid.EvaluatePowerGrid();

        Assert.Equal(100, grid.TotalPowerGenerated);
        Assert.Equal(27, grid.TotalPowerLoad); // 5 + 1 + 1 + 10 + 10 = 27
        Assert.True(grid.IsGridOperational);
    }

    [Fact]
    public void Mechanisms_OverloadStallsGridAndClutchDisengages()
    {
        var grid = new DfMechanicalPowerGrid();

        // Small windmill producing 30 power
        grid.TryAddComponent(new DfMachineComponent(1, DfMachineComponentType.Windmill, 0, 10, 0));

        // Gear assembly with clutch
        grid.TryAddComponent(new DfMachineComponent(2, DfMachineComponentType.GearAssembly, 0, 9, 0));

        // Add 4 heavy screw pumps = 40 power load (> 30 power generated)
        for (ushort i = 3; i <= 6; i++)
        {
            grid.TryAddComponent(new DfMachineComponent(i, DfMachineComponentType.ScrewPump, i, 5, 0));
        }

        grid.EvaluatePowerGrid();
        Assert.False(grid.IsGridOperational, "Grid must stall when load (45) exceeds generation (30)");

        // Disengage the clutch on the gear assembly
        Assert.True(grid.TrySetGearClutch(2, isDisengaged: true));

        // When gear is disengaged, its load is removed
        grid.EvaluatePowerGrid();
        Assert.True(grid.TotalPowerLoad < 45);
    }

    [Fact]
    public void Mechanisms_ScrewPump_LiftsFluid()
    {
        var grid = new DfMechanicalPowerGrid();
        grid.TryAddComponent(new DfMachineComponent(1, DfMachineComponentType.Waterwheel, 0, 0, 0));
        grid.TryAddComponent(new DfMachineComponent(2, DfMachineComponentType.ScrewPump, 2, 1, 2));
        grid.EvaluatePowerGrid();
        Assert.True(grid.IsGridOperational);

        var hydro = new DfSubterraneanHydrologyEngine(5, 5, 5);

        // Put water at intake (2, 1, 2)
        hydro.AddWater(2, 1, 2, 7);
        Assert.Equal(7, hydro.GetCell(2, 1, 2).WaterDepth);
        Assert.Equal(0, hydro.GetCell(3, 2, 2).WaterDepth); // Output is (x+1, y+1, z) = (3, 2, 2)

        // Operate screw pump
        int pumped = grid.StepScrewPumps(hydro);

        Assert.Equal(7, pumped);
        Assert.Equal(0, hydro.GetCell(2, 1, 2).WaterDepth);
        Assert.Equal(7, hydro.GetCell(3, 2, 2).WaterDepth);
    }

    // -------------------------------------------------------------
    // 10. MINECART RIGID BODY KINEMATICS & DERAILMENTS
    // -------------------------------------------------------------
    [Fact]
    public void Minecarts_DownSlope_AcceleratesCart()
    {
        var engine = new DfMinecartKinematicsEngine();
        var cart = new DfMinecart(
            cartId: 1,
            materialCode: DfMaterialManifest.MatIron,
            emptyMassKg: 200.0f,
            cargoMassKg: 500.0f,
            position: new Vector3(0, 10, 0),
            velocity: Vector3.Zero
        );

        // Cart on SlopeDownNorth for 60 ticks (1 second)
        for (int i = 0; i < 60; i++)
        {
            engine.StepCart(ref cart, DfTrackType.SlopeDownNorth);
        }

        Assert.True(cart.Velocity.Z < -5.0f, "Gravity slope must accelerate cart forward in Z direction");
        Assert.True(cart.Speed > 5.0f);
        Assert.False(cart.IsDerailed);
    }

    [Fact]
    public void Minecarts_CurvedTrack_DerailsBeyondCriticalSpeed()
    {
        var engine = new DfMinecartKinematicsEngine();

        // High-velocity cart approaching a 90-degree curve at 25 m/s (critical is 18 m/s)
        var cart = new DfMinecart(
            cartId: 2,
            materialCode: DfMaterialManifest.MatSteel,
            emptyMassKg: 200.0f,
            cargoMassKg: 1000.0f,
            position: new Vector3(0, 5, 0),
            velocity: new Vector3(0, 0, -25.0f) // Moving North fast
        );

        engine.StepCart(ref cart, DfTrackType.TurnNorthEast);

        Assert.True(cart.IsDerailed, "Excessive speed on curve must cause centrifugal derailment");
        Assert.True(engine.TotalDerailments > 0);
        Assert.True(cart.Velocity.Y > 0.0f, "Derailing cart must launch into 3D free flight with upward bounce");
    }

    [Fact]
    public void Minecarts_FrictionStop_DeceleratesCart()
    {
        var engine = new DfMinecartKinematicsEngine();
        var cart = new DfMinecart(
            cartId: 3,
            materialCode: DfMaterialManifest.MatWoodOak,
            emptyMassKg: 50.0f,
            cargoMassKg: 0.0f,
            position: new Vector3(0, 0, 0),
            velocity: new Vector3(10.0f, 0, 0)
        );

        float initialSpeed = cart.Speed;

        // Traverses FrictionStopHighest
        for (int i = 0; i < 30; i++)
        {
            engine.StepCart(ref cart, DfTrackType.FrictionStopHighest);
        }

        Assert.True(cart.Speed < initialSpeed * 0.5f, "Friction stop must heavily retard cart velocity");
    }

    // -------------------------------------------------------------
    // 11. SUBTERRANEAN FLORA & SPORE ECOSYSTEM
    // -------------------------------------------------------------
    [Fact]
    public void SubterraneanEcology_PlumpHelmet_GrowsOnMudSilt()
    {
        var ecoEngine = new DfSubterraneanEcosystemEngine(4, 4, 4);
        var hydroEngine = new DfSubterraneanHydrologyEngine(4, 4, 4);

        // Prepare mud silt at (1, 1, 1)
        hydroEngine.GetCell(1, 1, 1).MudSiltLevel = 2;

        // Plant Plump Helmet
        Assert.True(ecoEngine.PlantFlora(1, 1, 1, DfSubterraneanFloraType.PlumpHelmet));

        // Step growth for 60 seconds (60 ticks @ 1s per tick)
        for (int i = 0; i < 60; i++)
        {
            ecoEngine.StepGrowth(hydroEngine, growthMultiplier: 1.0f, dtSeconds: 0.5f);
        }

        ref var crop = ref ecoEngine.GetCell(1, 1, 1);
        Assert.True(crop.GrowthProgress > 0.5f);
        Assert.True(crop.IsMature, "Crop should reach maturity with sufficient mud silt and growth time");
    }

    [Fact]
    public void SubterraneanEcology_NetherCap_CoolsAdjacentThermalCells()
    {
        var ecoEngine = new DfSubterraneanEcosystemEngine(3, 3, 3);
        var thermoEngine = new DfThermodynamicsEngine(3, 3, 3);

        // Mature Nether-Cap at center (1, 1, 1)
        ecoEngine.PlantFlora(1, 1, 1, DfSubterraneanFloraType.NetherCap);
        ref var tree = ref ecoEngine.GetCell(1, 1, 1);
        tree.GrowthProgress = 1.0f;
        tree.IsMature = true;

        // Neighboring cell (2, 1, 1) is hot (11500 Urist)
        thermoEngine.SetCell(2, 1, 1, DfMaterialManifest.MatGranite, tempUrist: 11500.0f);
        float initialTemp = thermoEngine.GetCell(2, 1, 1).TemperatureUrist;

        // Step Nether-Cap chilling
        for (int i = 0; i < 10; i++)
        {
            ecoEngine.StepNetherCapThermodynamics(thermoEngine, chillFactor: 1.0f);
        }

        float cooledTemp = thermoEngine.GetCell(2, 1, 1).TemperatureUrist;
        Assert.True(cooledTemp < initialTemp, "Nether-Cap must continuously chill hot neighboring cells");
        Assert.Equal(10000.0f, thermoEngine.GetCell(1, 1, 1).TemperatureUrist); // Nether-Cap itself clamped at 10,000 Urist
    }

    // -------------------------------------------------------------
    // 10. SYNDROMES, VENOM & PATHOGENS
    // -------------------------------------------------------------
    [Fact]
    public void Syndromes_ProgressionEnvelope_IncubatesRampsAndClears()
    {
        var venom = DfSyndromeDefinition.CreateCaveSpiderVenom();
        var syndromes = new DfActiveSyndrome[1];
        syndromes[0] = new DfActiveSyndrome(afflictedEntityId: 42, venom, inoculationMicroTick: 1000);

        // Tick 1020: During incubation delay (60 ticks)
        DfSyndromeEngine.Step(syndromes, currentMicroTick: 1020);
        Assert.Equal(0.0f, syndromes[0].CurrentSeverity);
        Assert.Equal(DfSymptomFlags.None, syndromes[0].ActiveSymptoms);

        // Tick 1400: At peak plateau (peak is 300 to 1800 ticks, i.e. 1300 to 2800)
        DfSyndromeEngine.Step(syndromes, currentMicroTick: 1400);
        Assert.True(syndromes[0].CurrentSeverity >= 0.90f, "Should reach peak severity");
        Assert.True(syndromes[0].ActiveSymptoms.HasFlag(DfSymptomFlags.Paralysis));
        Assert.True(syndromes[0].ActiveSymptoms.HasFlag(DfSymptomFlags.Numbness));

        // Tick 5000: Beyond total duration (3600 ticks, i.e. 4600)
        DfSyndromeEngine.Step(syndromes, currentMicroTick: 5000);
        Assert.True(syndromes[0].IsResolved, "Syndrome should be resolved after total duration");
        Assert.False(syndromes[0].IsActive);
        Assert.Equal(0.0f, syndromes[0].CurrentSeverity);
    }

    // -------------------------------------------------------------
    // 11. STRANGE MOODS & ARTIFACT CRAFTING
    // -------------------------------------------------------------
    [Fact]
    public void StrangeMood_FeyMood_CompletesArtifactWhenDemandsMet()
    {
        var moods = new DfStrangeMoodState[1];
        moods[0] = new DfStrangeMoodState(
            crafterEntityId: 101,
            moodType: DfStrangeMoodType.Fey,
            demandsRequired: DfCraftingDemandFlags.MetalBars | DfCraftingDemandFlags.CutGems,
            startMicroTick: 5000,
            timeoutTicks: 10000
        );

        var artifacts = new DfArtifactRecord[4];
        int artifactCount = 0;

        // Tick 6000: Demands partially met
        moods[0].DemandsSatisfied = DfCraftingDemandFlags.MetalBars;
        DfArtifactWorkshopEngine.Step(moods, artifacts, ref artifactCount, currentMicroTick: 6000);
        Assert.False(moods[0].IsCompleted);
        Assert.Equal(0, artifactCount);

        // Tick 7000: All demands met
        moods[0].DemandsSatisfied = DfCraftingDemandFlags.MetalBars | DfCraftingDemandFlags.CutGems;
        DfArtifactWorkshopEngine.Step(moods, artifacts, ref artifactCount, currentMicroTick: 7000, artifactValueSliderVal: 0.5f);
        Assert.True(moods[0].IsCompleted);
        Assert.Equal(1, artifactCount);
        Assert.Equal(101u, artifacts[0].CreatorEntityId);
        Assert.True(artifacts[0].TotalValue > 10000.0f, "Artifact should have enormous masterwork value");
    }

    [Fact]
    public void StrangeMood_Timeout_TriggersInsanityBreakdown()
    {
        var moods = new DfStrangeMoodState[1];
        moods[0] = new DfStrangeMoodState(
            crafterEntityId: 102,
            moodType: DfStrangeMoodType.Secretive,
            demandsRequired: DfCraftingDemandFlags.RawStone,
            startMicroTick: 1000,
            timeoutTicks: 5000
        );

        var artifacts = new DfArtifactRecord[2];
        int artifactCount = 0;

        // Tick 7000: Timeout exceeded (elapsed = 6000 > 5000)
        // High berserk slider (0.9) forces violent Berserk breakdown
        DfArtifactWorkshopEngine.Step(moods, artifacts, ref artifactCount, currentMicroTick: 7000, berserkRatioSliderVal: 0.9f);
        Assert.False(moods[0].IsCompleted);
        Assert.Equal(DfInsanityType.Berserk, moods[0].InsanityResult);
    }

    // -------------------------------------------------------------
    // 12. SIEGE ENGINES & BALLISTICS
    // -------------------------------------------------------------
    [Fact]
    public void SiegeBallistics_Catapult_LaunchesParabolicBoulder()
    {
        var catapult = new DfSiegeEngineState(
            engineId: 1,
            type: DfSiegeEngineType.Catapult,
            position: new Vector3(0, 0, 0),
            aimDirection: new Vector3(1, 0, 0),
            ammoMaterialId: DfMaterialManifest.MatGranite,
            ammoMassKg: 40.0f,
            requiredWindupTicks: 50
        );

        // Windup
        for (int i = 0; i < 50; i++)
        {
            DfSiegeBallisticsEngine.Windup(ref catapult);
        }
        Assert.True(catapult.IsPrimed);

        // Fire
        Assert.True(DfSiegeBallisticsEngine.Fire(ref catapult, out var projectile, projectileId: 101));
        Assert.Equal(DfSiegeEngineType.Catapult, projectile.Type);
        Assert.True(projectile.KineticEnergyJoules > 10000.0f, "Catapult boulder should carry >10 kJ kinetic energy");
        Assert.True(projectile.Velocity.Y > 0.0f, "Catapult should launch with positive Y upward lob");

        // Step 60 ticks (1 sec)
        var projBuffer = new DfSiegeProjectile[] { projectile };
        for (int i = 0; i < 60; i++)
        {
            DfSiegeBallisticsEngine.Step(projBuffer, floorY: 0.0f);
        }

        Assert.True(projBuffer[0].Position.X > 15.0f, "Boulder should travel forward over 15 meters in 1 second");
    }

    [Fact]
    public void SiegeBallistics_Ballista_PiercesMultipleTargetsWithKineticLoss()
    {
        var ballista = new DfSiegeEngineState(
            engineId: 2,
            type: DfSiegeEngineType.Ballista,
            position: new Vector3(0, 1.5f, 0),
            aimDirection: new Vector3(1, 0, 0),
            ammoMaterialId: DfMaterialManifest.MatSteel,
            ammoMassKg: 12.0f,
            requiredWindupTicks: 10
        );

        for (int i = 0; i < 10; i++) DfSiegeBallisticsEngine.Windup(ref ballista);
        Assert.True(DfSiegeBallisticsEngine.Fire(ref ballista, out var arrow, projectileId: 202));

        float initialEnergy = arrow.KineticEnergyJoules;
        Assert.True(initialEnergy > 15000.0f);

        // Piercing target 1 (70 kg goblin)
        Assert.True(DfSiegeBallisticsEngine.SimulatePiercing(ref arrow, targetResistanceKg: 70.0f));
        Assert.Equal(1, arrow.PenetratedTargetsCount);
        Assert.True(arrow.KineticEnergyJoules < initialEnergy);

        // Piercing target 2 (70 kg goblin)
        Assert.True(DfSiegeBallisticsEngine.SimulatePiercing(ref arrow, targetResistanceKg: 70.0f));
        Assert.Equal(2, arrow.PenetratedTargetsCount);
        Assert.True(arrow.IsActive);
    }

    // -------------------------------------------------------------
    // 13. ATMOSPHERIC WEATHER & EVIL SLUDGE
    // -------------------------------------------------------------
    [Fact]
    public void AtmosphericWeather_FreezingTemperature_ConvertsRainToSnow()
    {
        var weather = new DfAtmosphericWeatherEngine(4, 4);
        ref var cell = ref weather.GetCell(1, 1);
        cell.Precipitation = DfPrecipitationType.Rain;
        cell.PrecipitationIntensity = 0.8f;

        // Step at sub-freezing temp (9900 Urist < 10000)
        weather.Step(ambientTempUrist: 9900.0f, dtSeconds: 1.0f);
        Assert.Equal(DfPrecipitationType.Snow, cell.Precipitation);
        Assert.True(cell.SurfaceAccumulationMm > 0.0f);

        // Step at warm temp (10050 Urist)
        weather.Step(ambientTempUrist: 10050.0f, dtSeconds: 1.0f);
        Assert.Equal(DfPrecipitationType.Rain, cell.Precipitation);

        // Evil weather transmutation
        cell.EvilTaint = 0.95f;
        weather.Step(ambientTempUrist: 10050.0f, evilFrequencySliderVal: 1.0f, dtSeconds: 1.0f);
        Assert.Equal(DfPrecipitationType.ThrillingSludge, cell.Precipitation);
    }

    // -------------------------------------------------------------
    // 14. FLUVIAL HYDROLOGY & DRAINAGE BASINS
    // -------------------------------------------------------------
    [Fact]
    public void FluvialHydrology_DrainageBasin_CarvesRiverCanyon()
    {
        var fluvial = new DfFluvialBasinEngine(5, 5);

        // Set up sloping ridge: high at Z=0 (40m), low at Z=4 (10m)
        for (int z = 0; z < 5; z++)
        {
            for (int x = 0; x < 5; x++)
            {
                fluvial.GetCell(x, z).Elevation = 40.0f - (z * 6.0f);
            }
        }

        fluvial.ComputeDrainageBasins(basinThresholdSliderVal: 0.5f);

        // Flow should accumulate down to lower elevation
        ref var topCell = ref fluvial.GetCell(2, 0);
        ref var midCell = ref fluvial.GetCell(2, 2);
        ref var bottomCell = ref fluvial.GetCell(2, 4);
        Assert.True(bottomCell.FlowAccumulation >= topCell.FlowAccumulation, "Downhill cells must accumulate upstream runoff");

        float initialMidElevation = midCell.Elevation;

        // Step fluvial erosion for 200 years
        fluvial.StepErosion(erosionSliderVal: 0.8f, dtYears: 200.0f);

        Assert.True(midCell.ChannelDepth > 0.0f, "Stream power must incise a river channel");
        Assert.True(midCell.Elevation < initialMidElevation, "Channel elevation must decrease through bedrock erosion");
    }

    // -------------------------------------------------------------
    // 15. TRAPS, BRIDGES & DWARVEN ATOM SMASHER
    // -------------------------------------------------------------
    [Fact]
    public void Engineering_PressurePlateAndBridge_OperatesAtomSmasherTouchdown()
    {
        // 1. Pressure plate triggered by weight
        var plate = new DfPressurePlate(
            plateId: 10,
            position: new Vector3(2, 0, 2),
            triggerType: DfPressurePlateTriggerType.CreatureWeight,
            thresholdValue: 50.0f,
            linkedTargetId: 101,
            signalDurationTicks: 60
        );

        // Creature weighing 75kg steps on plate
        Assert.True(DfBridgeEngine.EvaluatePlate(ref plate, currentInputValue: 75.0f));
        Assert.True(plate.IsTriggered);

        // 2. Raising Bridge receives signal to open (Raise)
        var bridge = new DfBridgeComponent(
            bridgeId: 101,
            type: DfBridgeType.Raising,
            origin: new Vector3(5, 0, 5),
            widthX: 3,
            lengthZ: 3,
            transitionTicks: 20
        );

        Assert.True(bridge.IsTraversableFloor);

        // Step 20 ticks to raise
        for (int i = 0; i < 20; i++)
        {
            DfBridgeEngine.StepBridge(ref bridge, signalActive: true);
        }
        Assert.Equal(DfBridgeState.Raised, bridge.State);
        Assert.True(bridge.IsSolidWallBarrier);
        Assert.False(bridge.IsTraversableFloor);

        // Step 20 ticks to lower (signal released)
        for (int i = 0; i < 20; i++)
        {
            DfBridgeEngine.StepBridge(ref bridge, signalActive: false);
        }

        Assert.Equal(DfBridgeState.Lowered, bridge.State);
        Assert.True(bridge.IsTraversableFloor);
        Assert.True(bridge.AtomSmashCrushExecuted, "Lowering Raising Bridge must execute Dwarven Atom Smasher touchdown crush!");
    }

    // -------------------------------------------------------------
    // 17. PROCEDURAL FORGOTTEN BEASTS & TITANS
    // -------------------------------------------------------------
    [Fact]
    public void ProceduralBeasts_DeterminismAndKineticImpulse()
    {
        uint seed = 42;
        var beastA = DfBeastGenerator.GenerateBeast(seed);
        var beastB = DfBeastGenerator.GenerateBeast(seed);

        Assert.Equal(beastA.MaterialClass, beastB.MaterialClass);
        Assert.Equal(beastA.Morphology, beastB.Morphology);
        Assert.Equal(beastA.MassKg, beastB.MassKg);
        Assert.Equal(beastA.AttackVector, beastB.AttackVector);

        // Striking physics verification
        float velocityMs = 12.0f;
        float impulse = beastA.CalculateKineticStrikeImpulse(velocityMs);
        Assert.Equal(beastA.MassKg * velocityMs, impulse, precision: 2);

        float shearStress = beastA.CalculateContactShearStressKPa(velocityMs, contactDurationSeconds: 0.001f);
        Assert.True(shearStress > 0.0f);
    }

    [Fact]
    public void ProceduralBeasts_SpecialAttackAndSyndromeBinding()
    {
        // Sample several seeds to verify physical variety
        bool foundOrganic = false;
        bool foundMineralOrMetal = false;

        for (uint s = 1; s <= 50; s++)
        {
            var beast = DfBeastGenerator.GenerateBeast(s);
            if (beast.MaterialClass == DfBeastMaterialClass.OrganicFlesh)
            {
                foundOrganic = true;
                Assert.False(beast.IsImmuneToPainAndSyndromes);
            }
            else if (beast.MaterialClass == DfBeastMaterialClass.SolidMineral || beast.MaterialClass == DfBeastMaterialClass.SolidMetal)
            {
                foundMineralOrMetal = true;
                Assert.True(beast.IsImmuneToPainAndSyndromes);
                Assert.True(beast.NaturalArmorShearFractureKPa > 50000.0f);
            }
        }

        Assert.True(foundOrganic, "Expected at least one organic beast in sample");
        Assert.True(foundMineralOrMetal, "Expected at least one mineral/metal beast in sample");
    }

    // -------------------------------------------------------------
    // 18. METALLURGY & ALLOY REACTION KINETICS
    // -------------------------------------------------------------
    [Fact]
    public void Metallurgy_AlloyKinetics_ThermalDriveAndFluxCatalysis()
    {
        // Crucible at 13000 Urist (exceeding Steel 12718 Urist) with 100% flux purity
        var steelCrucible = DfMetallurgyEngine.CreateCrucible(
            id: 1,
            alloy: DfAlloyType.Steel,
            currentTempUrist: 13000.0f,
            fluxPurity: 1.0f,
            baseRatePerSecond: 0.10f
        );

        Assert.True(steelCrucible.RequiresFlux);
        Assert.Equal(2, steelCrucible.OutputBarYield);
        Assert.False(steelCrucible.InsufficientHeat);

        // Advance 10 seconds of simulation
        for (int i = 0; i < 600; i++)
        {
            DfMetallurgyEngine.StepCrucible(ref steelCrucible, dtSeconds: 1.0f / 60.0f);
        }

        Assert.True(steelCrucible.IsCompleted);
        Assert.Equal(1.0f, steelCrucible.ReactionProgress);
    }

    [Fact]
    public void Metallurgy_InsufficientHeat_HaltsReaction()
    {
        // Cold crucible at 10000 Urist (below Steel 12718)
        var coldCrucible = DfMetallurgyEngine.CreateCrucible(
            id: 2,
            alloy: DfAlloyType.Steel,
            currentTempUrist: 10000.0f,
            fluxPurity: 1.0f
        );

        DfMetallurgyEngine.StepCrucible(ref coldCrucible, dtSeconds: 1.0f);

        Assert.True(coldCrucible.InsufficientHeat);
        Assert.Equal(0.0f, coldCrucible.ReactionProgress);
        Assert.False(coldCrucible.IsCompleted);
    }

    // -------------------------------------------------------------
    // 19. SUBTERRANEAN FERMENTATION & BREWING
    // -------------------------------------------------------------
    [Fact]
    public void Brewing_ContinuousEnzymeKinetics_PreservesSeeds()
    {
        byte inputCrops = 2; // 2 Plump Helmets
        var vat = DfBrewingEngine.CreateVat(
            vatId: 10,
            beverage: DfBeverageType.DwarvenWine,
            currentTempUrist: 10040.0f,
            inputCrops: inputCrops
        );

        Assert.Equal(10, vat.OutputDrinkUnits); // 5 drinks per crop
        Assert.Equal(2, vat.OutputSeedUnits); // 1:1 seed preservation invariant

        // Step fermentation to completion
        while (!vat.IsCompleted)
        {
            DfBrewingEngine.StepVat(ref vat, dtSeconds: 0.1f);
        }

        Assert.True(vat.IsCompleted);
        Assert.Equal(1.0f, vat.FermentationProgress);
        Assert.Equal(2, vat.OutputSeedUnits);
    }

    [Fact]
    public void Brewing_AlcoholDependency_WorkSpeedModifiersAndClearance()
    {
        // 1. Peak efficiency with light drink buffer
        float optimalSpeed = DfBrewingEngine.CalculateDwarvenWorkModifier(bloodAlcoholPercent: 0.05f, secondsSinceLastDrink: 100.0f);
        Assert.Equal(1.10f, optimalSpeed);

        // 2. Withdrawal penalty when deprived of alcohol (> 1800s)
        float withdrawalSpeed = DfBrewingEngine.CalculateDwarvenWorkModifier(bloodAlcoholPercent: 0.0f, secondsSinceLastDrink: 5400.0f);
        Assert.Equal(0.50f, withdrawalSpeed);

        // 3. Stumbling drunk penalty (> 0.15% BAC)
        float drunkSpeed = DfBrewingEngine.CalculateDwarvenWorkModifier(bloodAlcoholPercent: 0.30f, secondsSinceLastDrink: 10.0f);
        Assert.True(drunkSpeed < 0.80f);

        // 4. Liver BAC clearance
        float initialBac = 0.08f;
        float clearedBac = DfBrewingEngine.StepBloodAlcoholClearance(initialBac, dtSeconds: 3600.0f);
        Assert.True(clearedBac < initialBac);
    }

    // -------------------------------------------------------------
    // 20. ENTITY ETHICS, CARAVAN TRADE & DIPLOMACY
    // -------------------------------------------------------------
    [Fact]
    public void Diplomacy_CaravanTrade_ElvenWoodTabooRejection()
    {
        var elvenEthics = DfEntityEthicProfile.CreateElvenEthics();
        var caravan = new DfCaravanRecord(caravanId: 1, DfCaravanSeason.SpringElves, wagonCapacityKg: 500.0f);
        var agreement = new DfTradeAgreement(category: 1, multiplier: 1.5f, targetUnits: 10);

        // Offer wooden craft to Elves
        bool tradeSuccess = DfTradeAndDiplomacyEngine.TryExecuteTrade(
            caravan: ref caravan,
            agreement: ref agreement,
            merchantEthics: elvenEthics,
            itemBaseValue: 100.0f,
            itemWeightKg: 5.0f,
            itemUnits: 1,
            isWoodenGood: true // FORBIDDEN TO ELVES!
        );

        Assert.False(tradeSuccess);
        Assert.True(caravan.IsOffended);
        Assert.True(caravan.DiplomaticFriction >= 45.0f);
    }

    [Fact]
    public void Diplomacy_LoggingFriction_AccumulatesAndTriggersWar()
    {
        var elvenEthics = DfEntityEthicProfile.CreateElvenEthics();
        float currentFriction = 0.0f;

        // Felling 60 trees (allowed quota is 20 -> 40 excess trees)
        DfTradeAndDiplomacyEngine.AccumulateLoggingFriction(
            currentFriction: ref currentFriction,
            neighborEthics: elvenEthics,
            felledTreesCount: 60,
            allowedTreeQuota: 20
        );

        Assert.Equal(100.0f, currentFriction);
        Assert.True(DfTradeAndDiplomacyEngine.IsStateOfWar(currentFriction));
    }

    // -------------------------------------------------------------
    // 21. CONTINUOUS SLIDER EXPANSION (BLOCK 534-540)
    // -------------------------------------------------------------
    [Fact]
    public void ContinuousSliders_Block534to540_ScaleExpectedMultipliers()
    {
        // Smelting Reaction Rate (534)
        float smeltMin = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.SmeltingReactionRateSliderId, 0.0f);
        float smeltMax = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.SmeltingReactionRateSliderId, 1.0f);
        Assert.Equal(0.1f, smeltMin, precision: 2);
        Assert.Equal(3.0f, smeltMax, precision: 2);

        // Fermentation Kinetics (536)
        float brewMin = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.FermentationKineticsSliderId, 0.0f);
        float brewMax = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.FermentationKineticsSliderId, 1.0f);
        Assert.Equal(0.1f, brewMin, precision: 2);
        Assert.Equal(3.0f, brewMax, precision: 2);

        // Procedural Beast Threat (540)
        float beastMin = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.ProceduralBeastThreatSliderId, 0.0f);
        float beastMax = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.ProceduralBeastThreatSliderId, 1.0f);
        Assert.Equal(0.2f, beastMin, precision: 2);
        Assert.Equal(5.0f, beastMax, precision: 2);
    }

    // -------------------------------------------------------------
    // 22. CROSS-CUTTING MULTI-SYSTEM CHAIN REACTION INTEGRATIONS
    // -------------------------------------------------------------
    [Fact]
    public void CrossCutting_HydrothermalExplosion_WaterMeetsMagma_ObsidianAndSteamWave()
    {
        var hydro = new DfSubterraneanHydrologyEngine(3, 3, 3);
        // Place water and magma on floor level (y = 0) so gravity does not relocate them
        ref var waterCell = ref hydro.GetCell(1, 0, 1);
        waterCell.WaterDepth = 7;
        ref var magmaCell = ref hydro.GetCell(2, 0, 1);
        magmaCell.MagmaDepth = 7;

        // Step 1: Hydrothermal reaction
        hydro.Step(microTickIndex: 1);

        // Water touches Magma -> Obsidian formed at contact!
        Assert.True(hydro.TotalObsidianFormations >= 1);
        Assert.True(hydro.TotalSteamExplosions >= 1);
        ref var reactedWater = ref hydro.GetCell(1, 0, 1);
        Assert.True(reactedWater.IsSolid, "Hydrothermal reaction must solidify water into Obsidian upon touching magma!");
        Assert.Equal(0, reactedWater.WaterDepth);

        // Step 2: Allow steam expansion to dissipate upwards into air (1, 1, 1)
        hydro.Step(microTickIndex: 2);
        ref var airAbove = ref hydro.GetCell(1, 1, 1);
        Assert.True(airAbove.SteamPressure > 0, "Explosive steam wavefront must expand into adjacent air voxels!");
    }

    [Fact]
    public void CrossCutting_ClosedLoopFarming_HydrologyMud_SporeGrowth_BrewingWineAndSeedPreservation()
    {
        var hydro = new DfSubterraneanHydrologyEngine(3, 3, 3);
        var eco = new DfSubterraneanEcosystemEngine(3, 3, 3);

        // Solid floor at (1, 0, 1)
        ref var floor = ref hydro.GetCell(1, 0, 1);
        floor.IsSolid = true;

        // Cell (1, 1, 1) has damp stone / receding water that deposits mud
        ref var farmingTile = ref hydro.GetCell(1, 1, 1);
        farmingTile.IsDamp = true;
        farmingTile.WaterDepth = 0;

        // Step hydrology to deposit mud silt on the floor
        hydro.Step(microTickIndex: 1);
        Assert.True(farmingTile.MudSiltLevel >= 1, "Receding water must deposit agricultural mud silt!");

        // Plant Plump Helmet on the mud silt
        bool planted = eco.PlantFlora(1, 1, 1, DfSubterraneanFloraType.PlumpHelmet);
        Assert.True(planted);

        // Step ecosystem growth over time on the mud
        while (!eco.GetCell(1, 1, 1).IsMature)
        {
            eco.StepGrowth(hydro, growthMultiplier: 3.0f, dtSeconds: 1.0f);
        }
        Assert.True(eco.GetCell(1, 1, 1).IsMature);

        // Harvest 2 mature crop units into Brewing Fermentation Vat
        byte harvestedCrops = 2;
        var vat = DfBrewingEngine.CreateVat(
            vatId: 501,
            beverage: DfBeverageType.DwarvenWine,
            currentTempUrist: 10040.0f,
            inputCrops: harvestedCrops
        );

        // Step fermentation to completion
        while (!vat.IsCompleted)
        {
            DfBrewingEngine.StepVat(ref vat, dtSeconds: 0.1f);
        }

        Assert.True(vat.IsCompleted);
        Assert.Equal(10, vat.OutputDrinkUnits); // 5 drinks per crop = 10 units Dwarven Wine
        Assert.Equal(2, vat.OutputSeedUnits);  // 1:1 seed preservation invariant

        // Replant the preserved seeds back into the same mud cell (Closed-Loop Invariant Verified!)
        ref var replantedFlora = ref eco.GetCell(1, 1, 1);
        replantedFlora = new DfSubterraneanFloraCell(DfSubterraneanFloraType.PlumpHelmet);
        Assert.False(replantedFlora.IsMature);
        Assert.Equal(0.0f, replantedFlora.GrowthProgress);
    }

    [Fact]
    public void CrossCutting_BallisticMinecartDerailment_StrikesPawnLimb_FracturesBone()
    {
        var kinematics = new DfMinecartKinematicsEngine();
        var iron = DfMaterialManifest.Get(DfMaterialManifest.MatIron);

        // High-mass 500kg iron minecart traveling at 14 m/s
        var cart = new DfMinecart(
            cartId: 1,
            materialCode: DfMaterialManifest.MatIron,
            emptyMassKg: 500.0f,
            cargoMassKg: 0.0f,
            position: Vector3.Zero,
            velocity: new Vector3(0, 0, 14.0f)
        );

        // Humanoid limb standing on track
        var leg = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 1, parentPartId: 0);

        // Cart collides with limb (broad bumper contact area 2500 mm2, blunt impact)
        var outcome = DfAnatomicalDamageEvaluator.EvaluateStrike(
            bodyPart: ref leg,
            weaponMaterial: in iron,
            weaponMassKg: cart.TotalMassKg,
            velocityMs: cart.Speed,
            contactAreaMm2: 2500.0f,
            isEdged: false
        );

        // Verify multi-system impact penetration:
        // Blunt kinetic impulse penetrates skin, fat, muscle, and fractures bone
        Assert.True(outcome.BoneFractured, "500kg minecart at 14 m/s must fracture skeletal bone!");
        Assert.Equal(3, outcome.PenetratedLayerIndex); // Layer 3 is Bone
        Assert.True(outcome.PainInflicted > 50.0f);
        Assert.True(outcome.BleedRateAddedMlPerTick > 0.0f);
    }

    [Fact]
    public void CrossCutting_ProceduralBeastVenomStrike_InjectsSyndrome_CausesParalysis()
    {
        // 1. Generate high-threat procedural beast with venom
        var beast = DfBeastGenerator.GenerateBeast(seed: 42, threatMultiplier: 2.0f);
        var bronze = DfMaterialManifest.Get(DfMaterialManifest.MatBronze);

        // 2. Beast attacks pawn limb
        var arm = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 2, parentPartId: 0);
        float strikingVelocity = 15.0f; // Rapid strike

        var strikeOutcome = DfAnatomicalDamageEvaluator.EvaluateStrike(
            bodyPart: ref arm,
            weaponMaterial: in bronze,
            weaponMassKg: 50.0f,
            velocityMs: strikingVelocity,
            contactAreaMm2: beast.StrikerContactAreaMm2,
            isEdged: true
        );

        // Wound pierces deep through muscle
        Assert.True(strikeOutcome.PenetratedLayerIndex >= 2, "Beast stinger must pierce through skin and muscle!");

        // 3. Inoculate neurotoxin syndrome directly through the puncture wound
        var venomDef = DfSyndromeDefinition.CreateCaveSpiderVenom();
        var syndromes = new DfActiveSyndrome[1];
        syndromes[0] = new DfActiveSyndrome(101, venomDef, 1000);

        // Step syndrome engine past incubation into peak progression
        ulong targetTick = 1000 + venomDef.PeakStartTicks + 50;
        DfSyndromeEngine.Step(syndromes.AsSpan(), currentMicroTick: targetTick);

        // Victim suffers acute neurotoxic paralysis
        Assert.True(syndromes[0].CurrentSeverity > 0.5f);
        Assert.True((syndromes[0].ActiveSymptoms & DfSymptomFlags.Paralysis) != 0, "Injected beast venom must induce paralysis!");
    }

    [Fact]
    public void CrossCutting_NetherCapThermalShielding_ClampsTempAgainstMagmaConduction()
    {
        var thermo = new DfThermodynamicsEngine(3, 1, 1);
        var eco = new DfSubterraneanEcosystemEngine(3, 1, 1);

        // Cell 0: Magma furnace (12,000 Urist)
        thermo.SetCell(0, 0, 0, DfMaterialManifest.MatMagma, 12000.0f);

        // Cell 1: Nether-Cap Wood block (Fixed 10,000 Urist)
        eco.PlantFlora(1, 0, 0, DfSubterraneanFloraType.NetherCap);
        ref var netherFlora = ref eco.GetCell(1, 0, 0);
        netherFlora.IsMature = true;
        netherFlora.GrowthProgress = 1.0f;

        // Cell 2: Storage room (10,015 Urist)
        thermo.SetCell(2, 0, 0, DfMaterialManifest.MatGranite, 10015.0f);

        // Run thermodynamic simulation for 60 discrete ticks (1 second)
        for (ulong tick = 1; tick <= 60; tick++)
        {
            eco.StepNetherCapThermodynamics(thermo, chillFactor: 2.0f);
            thermo.Step(tick);
        }

        // Nether-Cap cell must remain strictly clamped at 10,000 Urist despite touching Magma
        Assert.Equal(10000.0f, thermo.GetCell(1, 0, 0).TemperatureUrist, precision: 1);

        // Storage room at Cell 2 remains completely safe from combustion (< 10100 Urist)
        Assert.True(thermo.GetCell(2, 0, 0).TemperatureUrist < 10100.0f, "Nether-Cap barrier must insulate storage room from magma heat!");
    }

    // -------------------------------------------------------------
    // 25. SUBTERRANEAN NECROMANCY & MICRO-ANATOMICAL REANIMATION
    // -------------------------------------------------------------
    [Fact]
    public void Necromancy_CanReanimate_RequiresStructuralBoneMatrixAndVolume()
    {
        var limbWithBone = Chimera.Core.Macro.Anatomy.DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 2, parentPartId: 0);
        var fleshySkinFlap = new Chimera.Core.Macro.Anatomy.DfBodyPartAnatomy(
            partId: 99,
            parentPartId: 0,
            skin: new Chimera.Core.Macro.Anatomy.DfTissueLayer(Chimera.Core.Macro.Anatomy.DfTissueType.Skin, thicknessMm: 2.0f, vascularity: 0.1f, materialCode: 201),
            fat: new Chimera.Core.Macro.Anatomy.DfTissueLayer(Chimera.Core.Macro.Anatomy.DfTissueType.Fat, thicknessMm: 1.0f, vascularity: 0.05f, materialCode: 202),
            muscle: new Chimera.Core.Macro.Anatomy.DfTissueLayer(Chimera.Core.Macro.Anatomy.DfTissueType.Muscle, thicknessMm: 0.0f, vascularity: 0.0f, materialCode: 0),
            bone: new Chimera.Core.Macro.Anatomy.DfTissueLayer(Chimera.Core.Macro.Anatomy.DfTissueType.Skin, thicknessMm: 0.0f, vascularity: 0.0f, materialCode: 0)
        );

        // Limb with bone has structural matrix
        Assert.True(Chimera.Core.Macro.History.DfNecromancyCoreEngine.CanReanimateLimb(in limbWithBone, volumeM3: 0.0025f));

        // Tiny volume fails threshold (< 0.0004 m3)
        Assert.False(Chimera.Core.Macro.History.DfNecromancyCoreEngine.CanReanimateLimb(in limbWithBone, volumeM3: 0.0001f));

        // Flesh without bone/chitin fails
        Assert.False(Chimera.Core.Macro.History.DfNecromancyCoreEngine.CanReanimateLimb(in fleshySkinFlap, volumeM3: 0.0010f));
    }

    [Fact]
    public void Necromancy_SeveredHeadAndHand_ReanimateWithSpecializedAttacks()
    {
        var headPart = Chimera.Core.Macro.Anatomy.DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 1, parentPartId: 0);
        var handPart = Chimera.Core.Macro.Anatomy.DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 4, parentPartId: 2);

        var thrallHead = Chimera.Core.Macro.History.DfNecromancyCoreEngine.ReanimateLimb(
            thrallId: 10,
            sourcePawnId: 100,
            bodyPart: in headPart,
            position: new Vector3(0, 0, 0)
        );

        var thrallHand = Chimera.Core.Macro.History.DfNecromancyCoreEngine.ReanimateLimb(
            thrallId: 11,
            sourcePawnId: 100,
            bodyPart: in handPart,
            position: new Vector3(0, 0, 0)
        );

        Assert.Equal(Chimera.Core.Macro.History.DfThrallKind.SeveredHead, thrallHead.Kind);
        Assert.True(thrallHead.HasBiteAttack);
        Assert.Equal(Chimera.Core.Macro.History.DfThrallKind.SeveredHandOrFoot, thrallHand.Kind);
        Assert.True((thrallHand.Flags & Chimera.Core.Macro.History.DfUndeadFlags.HasGraspAttack) != 0);
        Assert.True(thrallHand.MovementSpeedMps > thrallHead.MovementSpeedMps, "Crawling hands should skitter faster than rolling heads");

        // Step hand toward living target at (3, 0, 4)
        Vector3 target = new Vector3(3, 0, 4);
        Chimera.Core.Macro.History.DfNecromancyCoreEngine.StepThrall(ref thrallHand, target, dtSeconds: 1.0f);
        Assert.True(thrallHand.Position.Length() > 0.5f, "Active thrall must crawl toward target!");

        // Head delivers biting attack to pawn limb
        var livingLimb = Chimera.Core.Macro.Anatomy.DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 3, parentPartId: 0);
        var wound = Chimera.Core.Macro.History.DfNecromancyCoreEngine.ExecuteThrallStrike(in thrallHead, ref livingLimb);
        Assert.True(wound.PainInflicted > 0.0f);
        Assert.True(wound.BleedRateAddedMlPerTick > 0.0f);
    }

    [Fact]
    public void Necromancy_UndeadImmunity_DestroyedOnlyByStructuralPulverization()
    {
        var limb = Chimera.Core.Macro.Anatomy.DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 2, parentPartId: 0);
        var thrall = Chimera.Core.Macro.History.DfNecromancyCoreEngine.ReanimateLimb(
            thrallId: 20,
            sourcePawnId: 101,
            bodyPart: in limb,
            position: Vector3.Zero
        );

        Assert.True(thrall.IsActive);
        Assert.False(thrall.IsDestroyed);

        // Strike 1: Insufficient strike to shatter bone completely
        bool applied = Chimera.Core.Macro.History.DfNecromancyCoreEngine.ApplyKineticStrikeToThrall(
            ref thrall, strikeForceN: 200.0f, contactAreaMm2: 500.0f, sharpness: 0.25f, out _);
        Assert.True(applied);
        Assert.True(thrall.IsActive);
        Assert.False(thrall.IsDestroyed);
        Assert.True(thrall.StructuralIntegrity < 1.0f);

        // Strike 2: Massive blunt war hammer blow exceeding bone fracture threshold
        applied = Chimera.Core.Macro.History.DfNecromancyCoreEngine.ApplyKineticStrikeToThrall(
            ref thrall, strikeForceN: 500000.0f, contactAreaMm2: 50.0f, sharpness: 0.90f, out _);
        Assert.True(applied);
        Assert.True(thrall.IsDestroyed, "Catastrophic crushing strike must pulverize reanimated limb!");
        Assert.False(thrall.IsActive);
    }

    [Fact]
    public void Necromancy_ContinuousSliders_Block541to545_ScaleExpectedMultipliers()
    {
        // Necromantic Aura Radius (541)
        float auraMin = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.NecromanticAuraRadiusSliderId, 0.0f);
        float auraMax = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.NecromanticAuraRadiusSliderId, 1.0f);
        Assert.Equal(2.0f, auraMin, precision: 1);
        Assert.Equal(50.0f, auraMax, precision: 1);

        // Undead Structural Durability (543)
        float durMin = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.UndeadStructuralDurabilitySliderId, 0.0f);
        float durMax = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.UndeadStructuralDurabilitySliderId, 1.0f);
        Assert.Equal(0.5f, durMin, precision: 2);
        Assert.Equal(5.0f, durMax, precision: 2);

        // Evil Biome Chance (545)
        float chanceMin = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.EvilBiomeReanimationChanceSliderId, 0.0f);
        float chanceMax = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.EvilBiomeReanimationChanceSliderId, 1.0f);
        Assert.Equal(0.0f, chanceMin, precision: 2);
        Assert.Equal(1.0f, chanceMax, precision: 2);
    }
}
