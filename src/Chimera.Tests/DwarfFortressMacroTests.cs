using System;
using System.Numerics;
using Xunit;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Sliders;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Macro.Minecarts;

namespace Chimera.Tests;

public sealed class DwarfFortressMacroTests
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

        engine.AddWater(2, 4, 2, 7);
        Assert.Equal(7, engine.GetCell(2, 4, 2).WaterDepth);

        for (ulong i = 0; i < 4; i++)
        {
            engine.Step(i);
        }

        Assert.Equal(0, engine.GetCell(2, 4, 2).WaterDepth);
        Assert.Equal(7, engine.GetCell(2, 0, 2).WaterDepth);
    }

    // -------------------------------------------------------------
    // 3. TISSUE LAYERS, WOUND PENETRATION & SEVERING
    // -------------------------------------------------------------
    [Fact]
    public void Anatomy_LayeredStrike_CutsThroughSkinAndFatAndHitsMuscle()
    {
        var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 1, parentPartId: 0);
        var iron = DfMaterialManifest.Get(DfMaterialManifest.MatIron);

        var outcome = DfAnatomicalDamageEvaluator.EvaluateStrike(
            ref limb,
            weaponMaterial: iron,
            weaponMassKg: 0.6f,
            velocityMs: 6.0f,
            contactAreaMm2: 25.0f,
            isEdged: true
        );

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
        Assert.True(outcome.BleedRateAddedMlPerTick >= 5.0f);
    }

    [Fact]
    public void Anatomy_BluntWarhammer_ShattersBoneWithoutAmputation()
    {
        var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 3, parentPartId: 0);
        var platinum = DfMaterialManifest.Get(DfMaterialManifest.MatPlatinum);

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
    // 4. MECHANISMS, MACHINE NETWORKS & SCREW PUMPS
    // -------------------------------------------------------------
    [Fact]
    public void Mechanisms_WaterwheelPowersPumpsAndMillstones()
    {
        var grid = new DfMechanicalPowerGrid();

        grid.TryAddComponent(new DfMachineComponent(1, DfMachineComponentType.Waterwheel, 0, 0, 0));
        grid.TryAddComponent(new DfMachineComponent(2, DfMachineComponentType.GearAssembly, 1, 0, 0));
        grid.TryAddComponent(new DfMachineComponent(3, DfMachineComponentType.HorizontalAxle, 2, 0, 0));
        grid.TryAddComponent(new DfMachineComponent(4, DfMachineComponentType.HorizontalAxle, 3, 0, 0));
        grid.TryAddComponent(new DfMachineComponent(5, DfMachineComponentType.ScrewPump, 4, 0, 0));
        grid.TryAddComponent(new DfMachineComponent(6, DfMachineComponentType.Millstone, 5, 0, 0));

        grid.EvaluatePowerGrid();

        Assert.Equal(100, grid.TotalPowerGenerated);
        Assert.Equal(27, grid.TotalPowerLoad);
        Assert.True(grid.IsGridOperational);
    }

    [Fact]
    public void Mechanisms_OverloadStallsGridAndClutchDisengages()
    {
        var grid = new DfMechanicalPowerGrid();

        grid.TryAddComponent(new DfMachineComponent(1, DfMachineComponentType.Windmill, 0, 10, 0));
        grid.TryAddComponent(new DfMachineComponent(2, DfMachineComponentType.GearAssembly, 0, 9, 0));

        for (ushort i = 3; i <= 6; i++)
        {
            grid.TryAddComponent(new DfMachineComponent(i, DfMachineComponentType.ScrewPump, i, 5, 0));
        }

        grid.EvaluatePowerGrid();
        Assert.False(grid.IsGridOperational);

        Assert.True(grid.TrySetGearClutch(2, isDisengaged: true));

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

        hydro.AddWater(2, 1, 2, 7);
        Assert.Equal(7, hydro.GetCell(2, 1, 2).WaterDepth);
        Assert.Equal(0, hydro.GetCell(3, 2, 2).WaterDepth);

        int pumped = grid.StepScrewPumps(hydro);

        Assert.Equal(7, pumped);
        Assert.Equal(0, hydro.GetCell(2, 1, 2).WaterDepth);
        Assert.Equal(7, hydro.GetCell(3, 2, 2).WaterDepth);
    }

    // -------------------------------------------------------------
    // 6. MINECARTS & KINEMATICS ENGINE
    // -------------------------------------------------------------
    [Fact]
    public void Minecarts_SlopeGravity_AcceleratesAndBrakesAtFrictionStop()
    {
        var engine = new DfMinecartKinematicsEngine();
        var cart = new DfMinecart(1, 10, 50.0f, 150.0f, Vector3.Zero, Vector3.Zero);

        // Step 60 ticks down a slope down East
        for (int i = 0; i < 60; i++)
        {
            engine.StepCart(ref cart, DfTrackType.SlopeDownEast);
        }

        Assert.True(cart.Velocity.X > 5.0f, "Minecart should accelerate down East-facing slope");
        Assert.False(cart.IsDerailed);

        float peakSpeed = cart.Speed;

        // Apply friction stop highest for 60 ticks
        for (int i = 0; i < 60; i++)
        {
            engine.StepCart(ref cart, DfTrackType.FrictionStopHighest);
        }

        Assert.True(cart.Speed < peakSpeed * 0.10f, "High-friction stop should arrest minecart momentum");
    }

    [Fact]
    public void Minecarts_ExcessiveSpeed_DerailsOnSharpTurn()
    {
        var engine = new DfMinecartKinematicsEngine();
        // High-velocity minecart travelling North at 25 m/s (critical is 18 m/s)
        var cart = new DfMinecart(2, 10, 50.0f, 0.0f, Vector3.Zero, new Vector3(0, 0, -25.0f));

        engine.StepCart(ref cart, DfTrackType.TurnNorthEast);

        Assert.True(cart.IsDerailed, "Minecart exceeding 18 m/s must jump track on 90-degree curve");
        Assert.Equal(1, engine.TotalDerailments);
        Assert.True(cart.Velocity.Y > 0.0f, "Derailed cart should experience upward kinetic lift");
    }

    [Fact]
    public void MaterialRegistry_AllDwarfFortressMaterials_AreRegisteredAndConformToPhysicalLaws()
    {
        // 1. Flux stones required for Pig Iron & Steel smelting
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.RockLimestone, out var limestone));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.RockChalk, out var chalk));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.RockDolomite, out var dolomite));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.RockMarble, out var marble));
        Assert.True(limestone.SolidDensity > 2000f && chalk.SolidDensity > 2000f);

        // 2. Hydrocarbon coal fuels
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.RockBituminousCoal, out var bitCoal));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.RockLignite, out var lignite));
        Assert.True(bitCoal.MeltingPointK < 1000f && lignite.MeltingPointK < 1000f, "Coals pyrolyze at lower temperatures");

        // 3. Strategic base & precious metal ores
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.OreHematite, out var hematite));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.OreCassiterite, out var cassiterite));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.OreGalena, out var galena));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.OreSphalerite, out var sphalerite));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.OreNativeGold, out var gold));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.MineralSlag, out var slag));

        // 4. Underworld bedrock & divine wafer
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.RockSlade, out var slade));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.MetalAdamantine, out var adamantine));
        Assert.True(slade.ImpactYield > 10000000f, "Slade must be practically indestructible");
        Assert.True(adamantine.SolidDensity < 500f, "Adamantine is miraculously lightweight");

        // 5. Gems
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.GemDiamond, out var diamond));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.GemRuby, out var ruby));
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.GemSapphire, out var sapphire));
        Assert.True(diamond.ImpactFracture >= ruby.ImpactFracture);
    }

    [Fact]
    public void Smelting_WithLimestoneFlux_SeparatesCleanMoltenPigIronAndSlag()
    {
        var furnace = new BlastFurnaceState
        {
            FuelMassKg = 50.0f,
            OreMassKg = 20.0f,
            FluxMassKg = 6.0f,
            OreType = MaterialId.OreHematite,
            FluxType = MaterialId.RockLimestone,
            TemperatureKelvin = 1500.0f
        };

        // Run 600 ticks (10 seconds of simulated smelting)
        for (int i = 0; i < 600; i++)
        {
            SmeltingThermodynamicsEngine.StepTick(ref furnace, 1.0f / 60.0f);
        }

        Assert.True(furnace.MoltenMetalMassKg > 0.0f, "Molten metal must be produced");
        Assert.True(furnace.MoltenSlagMassKg > 0.0f, "Glassy slag must form from flux");
        Assert.Equal(MaterialId.MetalPigIron, furnace.ResultingMetalType);

        // Tap slag first (higher notch)
        float slagTapped = SmeltingThermodynamicsEngine.TapSlag(ref furnace);
        Assert.True(slagTapped > 0.0f);
        Assert.Equal(0.0f, furnace.MoltenSlagMassKg);

        // Tap metal second
        var (metal, metalMass) = SmeltingThermodynamicsEngine.TapMetal(ref furnace);
        Assert.Equal(MaterialId.MetalPigIron, metal);
        Assert.True(metalMass > 0.0f);
    }

    [Fact]
    public void Smelting_DecarburizationWithBellows_ProducesCrucibleSteel()
    {
        var furnace = new BlastFurnaceState
        {
            FuelMassKg = 100.0f,
            OreMassKg = 0.0f, // Already reduced into pig iron
            MoltenMetalMassKg = 15.0f,
            CarbonPercentage = 4.2f,
            ResultingMetalType = MaterialId.MetalPigIron,
            TemperatureKelvin = 1650.0f
        };

        // Pump bellows intensely for 1,200 ticks (20 seconds) to aerate oxygen and burn excess carbon
        for (int i = 0; i < 1200; i++)
        {
            if (i % 60 == 0)
            {
                SmeltingThermodynamicsEngine.PumpBellows(ref furnace, 1.0f);
            }
            SmeltingThermodynamicsEngine.StepTick(ref furnace, 1.0f / 60.0f);
        }

        Assert.True(furnace.CarbonPercentage < 2.0f, $"Carbon percentage ({furnace.CarbonPercentage}) must decrease through aeration");
        Assert.Equal(MaterialId.MetalSteel, furnace.ResultingMetalType);

        var (metal, mass) = SmeltingThermodynamicsEngine.TapMetal(ref furnace);
        Assert.Equal(MaterialId.MetalSteel, metal);
        Assert.True(mass >= 14.0f);
    }

    [Fact]
    public void Forging_ColdStriking_FailsPlasticDeformation_DueToHighYield()
    {
        var ingot = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 3.5f, initialTempK: 293.15f);
        var hammer = new StrikerGeometry(massKg: 2.0f, velocityMs: 12.0f, contactAreaMm2: 400.0f, sharpnessRatio: 0.05f, strikerMaterial: MaterialId.MetalSteel);

        bool deformed = DwarvenAnvilForgingEngine.StrikeHammer(ref ingot, in hammer, WorkpieceShape.PickaxeHeadBlank);
        Assert.False(deformed, "Cold steel must resist plastic deformation on the anvil");
        Assert.Equal(0.0f, ingot.PlasticDeformationProgress);
        Assert.Equal(WorkpieceShape.RawIngot, ingot.Shape);
    }

    [Fact]
    public void Forging_AusteniticHotStriking_PlasticallyShapesIntoPickaxeBlank()
    {
        var ingot = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 3.5f, initialTempK: 1350.0f);
        var hammer = new StrikerGeometry(massKg: 2.0f, velocityMs: 12.0f, contactAreaMm2: 400.0f, sharpnessRatio: 0.05f, strikerMaterial: MaterialId.MetalSteel);

        Assert.True(ingot.IsMalleable, "Hot steel above 1,150K must be in austenitic plastic state");

        // Strike 8 times with smith hammer
        for (int i = 0; i < 8; i++)
        {
            bool struck = DwarvenAnvilForgingEngine.StrikeHammer(ref ingot, in hammer, WorkpieceShape.PickaxeHeadBlank);
            Assert.True(struck);
        }

        Assert.True(ingot.PlasticDeformationProgress >= 1.0f);
        Assert.Equal(WorkpieceShape.PickaxeHeadBlank, ingot.Shape);
    }

    [Fact]
    public void Forging_WaterQuenching_TransformsMartensite_IncreasesHardnessAndYield()
    {
        var blank = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 3.5f, initialTempK: 1250.0f);
        blank.Shape = WorkpieceShape.PickaxeHeadBlank;

        float steamKg = DwarvenAnvilForgingEngine.QuenchInWater(ref blank, 293.15f);

        Assert.True(steamKg > 0.0f, "Hot metal entering water must flash vaporize steam");
        Assert.Equal(1, blank.IsQuenched);
        Assert.True(blank.HardnessRockwellC >= 60.0f, "High-carbon steel must convert to hard martensite (>= 60 HRC)");
        Assert.Equal(293.15f, blank.TemperatureKelvin);
    }

    [Fact]
    public void Forging_GrindstoneSharpening_ConservesMass_ReducesContactArea_IncreasesSharpness()
    {
        var blank = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 3.5f, initialTempK: 293.15f);
        blank.Shape = WorkpieceShape.PickaxeHeadBlank;
        blank.ContactAreaMm2 = 50.0f;
        blank.SharpnessRatio = 0.20f;

        float initialMass = blank.MassKg;

        // Sharpen for 300 ticks (5 seconds on grindstone)
        for (int i = 0; i < 300; i++)
        {
            DwarvenAnvilForgingEngine.SharpenOnGrindstone(ref blank, 1.0f / 60.0f);
        }

        Assert.True(blank.ContactAreaMm2 <= 14.0f, "Contact area must reduce to sharp chisel profile");
        Assert.True(blank.SharpnessRatio >= 1.80f, "Pickaxe sharpness ratio must increase");
        Assert.Equal(WorkpieceShape.FinishedDwarvenPickaxe, blank.Shape);
        Assert.True(blank.MassKg < initialMass && blank.MassKg > initialMass - 0.1f, "Micro mass loss conserved");
    }
}
