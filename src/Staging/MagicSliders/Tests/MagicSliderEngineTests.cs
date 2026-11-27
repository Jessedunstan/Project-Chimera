using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Staging.ProceduralMagicSliders;
using Xunit;

namespace Chimera.Staging.MagicSliders.Tests;

public class MagicSliderEngineTests
{
    [Fact]
    public void ContinuousMagicSliderEngine_SteadyStateEvaluation_MustHaveZeroByteGcAllocation()
    {
        var tensor = SpellTensorDescriptor.CreateDefaultWaterJet();
        float dt = 1.0f / 60.0f;

        // Warm up JIT and tier-1 compilation
        for (int i = 0; i < 100; i++)
        {
            _ = ContinuousMagicSliderEngine.EvaluateTick(in tensor, 293.15f, 0.70f, dt);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 10_000; i++)
        {
            var telemetry = ContinuousMagicSliderEngine.EvaluateTick(in tensor, 293.15f, 0.70f, dt);
            Assert.True(telemetry.KineticThrustNewtons > 0f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long diff = afterAlloc - beforeAlloc;

        Assert.Equal(0, diff);
    }

    [Fact]
    public void ContinuousMagicSliderEngine_DestructionOverpressure_MustHaveZeroByteGcAllocation()
    {
        var shockwave = SpellTensorDescriptor.CreateDefaultRadialConcussiveShockwave();
        float dt = 1.0f / 60.0f;

        // Warm up JIT
        for (int i = 0; i < 100; i++)
        {
            _ = ContinuousMagicSliderEngine.EvaluateTick(in shockwave, 293.15f, 0.70f, dt);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 10_000; i++)
        {
            var telemetry = ContinuousMagicSliderEngine.EvaluateTick(in shockwave, 293.15f, 0.70f, dt);
            Assert.True(telemetry.DestructiveOverpressureKpa > 0f);
            Assert.True(telemetry.CraterExcavationRadiusM > 0f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long diff = afterAlloc - beforeAlloc;

        Assert.Equal(0, diff);
    }

    [Fact]
    public void ContinuousMagicSliderEngine_ThermodynamicPhases_EvaluateCorrectlyFromKelvinTemperature()
    {
        // 1. Cryo Ice Lance (< 273.15 K)
        var cryo = SpellTensorDescriptor.CreateDefaultCryoCrystallineLance();
        var cryoTel = ContinuousMagicSliderEngine.EvaluateTick(in cryo, 293.15f, 0.5f, 1f / 60f);
        Assert.Equal(ThermodynamicPhaseState.CrystallineSolid, cryoTel.PhaseState);
        Assert.True(cryoTel.EffectiveSurfaceFriction <= 0.05f);

        // 2. Ambient Water (295 K)
        var water = SpellTensorDescriptor.CreateDefaultWaterJet();
        var waterTel = ContinuousMagicSliderEngine.EvaluateTick(in water, 293.15f, 0.5f, 1f / 60f);
        Assert.Equal(ThermodynamicPhaseState.SubcooledLiquid, waterTel.PhaseState);

        // 3. Superheated Steam (480 K)
        var steam = SpellTensorDescriptor.CreateDefaultScaldingSteamSurge();
        var steamTel = ContinuousMagicSliderEngine.EvaluateTick(in steam, 293.15f, 0.5f, 1f / 60f);
        Assert.Equal(ThermodynamicPhaseState.SuperheatedVapor, steamTel.PhaseState);
        Assert.True(steamTel.ThermalExpansionRatio > 100.0f);

        // 4. Molten Basalt Magma (1450 K)
        var magma = SpellTensorDescriptor.CreateDefaultMagmaBlast();
        var magmaTel = ContinuousMagicSliderEngine.EvaluateTick(in magma, 293.15f, 0.5f, 1f / 60f);
        Assert.Equal(ThermodynamicPhaseState.MoltenSilicate, magmaTel.PhaseState);
    }

    [Fact]
    public void ContinuousMagicSliderEngine_KineticThrustAndEnergy_MatchClassicalFluidDynamics()
    {
        var tensor = new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Water,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            MassFlowRateKgPerSec = 20.0f, // 20 kg/s
            MuzzleVelocityMps = 30.0f,     // 30 m/s
            TemperatureKelvin = 295.0f,
            AreaOfEffectRadiusM = 1.0f
        };

        var telemetry = ContinuousMagicSliderEngine.EvaluateTick(in tensor, 293.15f, 0.5f, 1f / 60f);

        // Thrust F = m_dot * v = 20 * 30 = 600 N
        Assert.Equal(600.0f, telemetry.KineticThrustNewtons);

        // Kinetic Power P = 0.5 * m_dot * v^2 = 0.5 * 20 * 900 = 9000 W
        Assert.Equal(9000.0f, telemetry.KineticEnergyJoulesPerSec);
    }

    [Fact]
    public void SpellMasteryTracker_EnforcesThresholds_ClampingNoviceValues()
    {
        var novice = SpellcraftingMasteryRecord.CreateNovice();
        var archmage = SpellcraftingMasteryRecord.CreateArchmage();

        var overpoweredSpell = new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Water,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            MassFlowRateKgPerSec = 90.0f,
            MuzzleVelocityMps = 60.0f,
            AreaOfEffectRadiusM = 15.0f,
            TemperatureKelvin = 160.0f // Deep subzero
        };

        // Novice should clamp AoE, temperature, and velocity
        var clampedNovice = novice.EnforceMasteryLimits(in overpoweredSpell);
        Assert.True(clampedNovice.AreaOfEffectRadiusM <= 2.5f);
        Assert.True(clampedNovice.TemperatureKelvin >= 270.0f);
        Assert.True(clampedNovice.MuzzleVelocityMps <= 20.0f);

        // Archmage retains full power
        var clampedArchmage = archmage.EnforceMasteryLimits(in overpoweredSpell);
        Assert.Equal(overpoweredSpell.AreaOfEffectRadiusM, clampedArchmage.AreaOfEffectRadiusM);
        Assert.Equal(overpoweredSpell.TemperatureKelvin, clampedArchmage.TemperatureKelvin);
        Assert.Equal(overpoweredSpell.MuzzleVelocityMps, clampedArchmage.MuzzleVelocityMps);
    }

    [Fact]
    public void ContinuousMagicSliderEngine_AmbientExtraction_PenalizesAridEnvironments()
    {
        var tensor = new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Water,
            SourceDiscipline = MagicSourceDiscipline.AmbientExtraction,
            MassFlowRateKgPerSec = 10.0f,
            MuzzleVelocityMps = 10.0f,
            TemperatureKelvin = 295.0f
        };

        // Humid Cavern (80% humidity)
        var humidTel = ContinuousMagicSliderEngine.EvaluateTick(in tensor, 293.15f, 0.80f, 1f / 60f);
        Assert.Equal(1, humidTel.EnvironmentalExtractionSuccess);
        Assert.True(humidTel.TotalMassManifestedKg > 0.1f);

        // Arid Desert (5% humidity)
        var aridTel = ContinuousMagicSliderEngine.EvaluateTick(in tensor, 293.15f, 0.05f, 1f / 60f);
        Assert.Equal(0, aridTel.EnvironmentalExtractionSuccess);
        Assert.True(aridTel.TotalMassManifestedKg < humidTel.TotalMassManifestedKg);
    }

    [Fact]
    public void ContinuousMagicSliderEngine_VoxelBrittleness_ModulatesGraniteYieldStrength()
    {
        var tensor = new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Granite,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            MassFlowRateKgPerSec = 10.0f,
            MuzzleVelocityMps = 5.0f,
            TemperatureKelvin = 295.0f,
            BrittlenessModifier = 0.0416667f // 4.8 MPa * ~0.0417 = ~200 kPa
        };

        var tel = ContinuousMagicSliderEngine.EvaluateTick(in tensor, 293.15f, 0.5f, 1f / 60f);

        // Yield strength should drop from 4,800 kPa down to ~200 kPa
        Assert.InRange(tel.EffectiveYieldStrengthKpa, 190.0f, 210.0f);
    }

    [Fact]
    public void DynamicArcaneVoxelImpactEngine_CryoLance_FreezesWaterToGlacialIce()
    {
        var world = new VoxelWorld();
        int x = 10, y = 20, z = 30;
        world.SetVoxel(x, y, z, Voxel.CreateFluid(MaterialId.LiquidWater, 280, 7));

        var cryoTensor = SpellTensorDescriptor.CreateDefaultCryoCrystallineLance(); // 180K
        var result = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(world, x, y, z, x, y + 1, z, in cryoTensor);

        Assert.True(result.DidMutateVoxel);
        Assert.Equal(MaterialId.SolidIce, result.NewMaterial);
        Assert.Equal(ArcaneVoxelImpactEffect.FreezeWaterToIce, result.Effect);
        Assert.True(world.GetVoxel(x, y, z).Material == MaterialId.SolidIce);
    }

    [Fact]
    public void DynamicArcaneVoxelImpactEngine_CryoLance_QuenchesMagmaToObsidian()
    {
        var world = new VoxelWorld();
        int x = 15, y = 25, z = 35;
        world.SetVoxel(x, y, z, Voxel.CreateFluid(MaterialId.LiquidMagma, 1400, 7));

        var cryoTensor = SpellTensorDescriptor.CreateDefaultCryoCrystallineLance(); // 180K
        var result = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(world, x, y, z, x, y + 1, z, in cryoTensor);

        Assert.True(result.DidMutateVoxel);
        Assert.Equal(MaterialId.RockObsidian, result.NewMaterial);
        Assert.Equal(ArcaneVoxelImpactEffect.QuenchMagmaToObsidian, result.Effect);
        Assert.True(world.GetVoxel(x, y, z).Material == MaterialId.RockObsidian);
    }

    [Fact]
    public void DynamicArcaneVoxelImpactEngine_ThermalHydroJet_MeltsIceAndScoursSoil()
    {
        var world = new VoxelWorld();
        int x1 = 20, y1 = 20, z1 = 20;
        int x2 = 25, y2 = 25, z2 = 25;
        world.SetVoxel(x1, y1, z1, Voxel.CreateSolid(MaterialId.SolidIce, 250));
        world.SetVoxel(x2, y2, z2, Voxel.CreateSolid(MaterialId.SoilSilt, 295));

        var steamTensor = SpellTensorDescriptor.CreateDefaultScaldingSteamSurge(); // 480K

        // 1. Melts Ice to Water
        var resultMelt = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(world, x1, y1, z1, x1, y1 + 1, z1, in steamTensor);
        Assert.True(resultMelt.DidMutateVoxel);
        Assert.Equal(MaterialId.LiquidWater, resultMelt.NewMaterial);
        Assert.Equal(ArcaneVoxelImpactEffect.MeltIceToWater, resultMelt.Effect);

        // 2. Scours Soil to Air
        var resultScour = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(world, x2, y2, z2, x2, y2 + 1, z2, in steamTensor);
        Assert.True(resultScour.DidMutateVoxel);
        Assert.Equal(MaterialId.None, resultScour.NewMaterial);
        Assert.Equal(ArcaneVoxelImpactEffect.ScourSoil, resultScour.Effect);
        Assert.True(world.GetVoxel(x2, y2, z2).IsAir);
    }

    [Fact]
    public void DynamicArcaneVoxelImpactEngine_TerraManifestation_CreatesGraniteBarrier()
    {
        var world = new VoxelWorld();
        int hitX = 30, hitY = 30, hitZ = 30;
        int placeX = 30, placeY = 31, placeZ = 30;
        world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateSolid(MaterialId.RockBasalt, 295));
        world.SetVoxel(placeX, placeY, placeZ, Voxel.Air);

        var earthTensor = new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Granite,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            MassFlowRateKgPerSec = 20.0f,
            MuzzleVelocityMps = 10.0f,
            TemperatureKelvin = 295.0f
        };

        var result = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(world, hitX, hitY, hitZ, placeX, placeY, placeZ, in earthTensor);
        Assert.True(result.DidMutateVoxel);
        Assert.Equal(MaterialId.RockGranite, result.NewMaterial);
        Assert.Equal(ArcaneVoxelImpactEffect.ManifestStoneBarrier, result.Effect);
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(placeX, placeY, placeZ).Material);
    }

    [Fact]
    public void DynamicArcaneVoxelImpactEngine_RadialShockwave_PulverizesSolidGeometryIntoCraters()
    {
        var world = new VoxelWorld();
        int cx = 50, cy = 50, cz = 50;

        // Populate 10x10x10 block of solid granite
        for (int dz = -5; dz <= 5; dz++)
        for (int dy = -5; dy <= 5; dy++)
        for (int dx = -5; dx <= 5; dx++)
        {
            world.SetVoxel(cx + dx, cy + dy, cz + dz, Voxel.CreateSolid(MaterialId.RockGranite, 295));
        }

        // Cast 18.0 MPa shockwave with 4m radius (Baseline Granite Yield is 4.8 MPa)
        var shockwave = SpellTensorDescriptor.CreateDefaultRadialConcussiveShockwave();
        shockwave.AreaOfEffectRadiusM = 4.0f;

        var result = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(world, cx, cy, cz, cx, cy + 1, cz, in shockwave);

        Assert.True(result.DidMutateVoxel);
        Assert.Equal(ArcaneVoxelImpactEffect.RadialShockwaveExcavation, result.Effect);
        Assert.True(result.VoxelsMutatedCount > 10, $"Expected > 10 voxels destroyed, got {result.VoxelsMutatedCount}");

        // Center should now be excavated Air
        Assert.True(world.GetVoxel(cx, cy, cz).IsAir);
        Assert.True(world.GetVoxel(cx + 1, cy, cz).IsAir);
        Assert.True(world.GetVoxel(cx, cy + 1, cz).IsAir);
    }

    [Fact]
    public void DynamicArcaneVoxelImpactEngine_CelestialMeteorShower_BombardsTerrainCarvingMultipleCraters()
    {
        var world = new VoxelWorld();
        int cx = 100, cy = 40, cz = 100;

        // Populate terrain surface from Y=35 to Y=40 with SoilSilt and Sandstone
        for (int dz = -15; dz <= 15; dz++)
        for (int dy = -5; dy <= 0; dy++)
        for (int dx = -15; dx <= 15; dx++)
        {
            world.SetVoxel(cx + dx, cy + dy, cz + dz, Voxel.CreateSolid(MaterialId.SoilSilt, 295));
        }

        var meteorShower = SpellTensorDescriptor.CreateDefaultCelestialMeteorShower();
        meteorShower.CascadeCount = 5;
        meteorShower.AreaOfEffectRadiusM = 10.0f;

        var result = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(world, cx, cy, cz, cx, cy + 1, cz, in meteorShower);

        Assert.True(result.DidMutateVoxel);
        Assert.Equal(ArcaneVoxelImpactEffect.CelestialMeteorCrater, result.Effect);
        Assert.True(result.VoxelsMutatedCount > 20, $"Expected > 20 voxels mutated, got {result.VoxelsMutatedCount}");
    }

    [Fact]
    public void DynamicArcaneVoxelImpactEngine_VoidSingularity_AnnihilatesGeometryIntoVacuum()
    {
        var world = new VoxelWorld();
        int cx = 70, cy = 70, cz = 70;

        // Populate sphere of basalt
        for (int dz = -3; dz <= 3; dz++)
        for (int dy = -3; dy <= 3; dy++)
        for (int dx = -3; dx <= 3; dx++)
        {
            world.SetVoxel(cx + dx, cy + dy, cz + dz, Voxel.CreateSolid(MaterialId.RockBasalt, 350));
        }

        var voidSingularity = SpellTensorDescriptor.CreateDefaultVoidSingularity();
        voidSingularity.AreaOfEffectRadiusM = 3.0f;

        var result = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(world, cx, cy, cz, cx, cy + 1, cz, in voidSingularity);

        Assert.True(result.DidMutateVoxel);
        Assert.Equal(ArcaneVoxelImpactEffect.VoidSingularityImplosion, result.Effect);
        Assert.True(world.GetVoxel(cx, cy, cz).IsAir);
    }

    [Fact]
    public void ProceduralSpellTensorEngine_ThermodynamicPower_MatchesClassicalThermodynamics()
    {
        var tensor = SpellTensorDescriptor.CreateDefaultWaterJet();
        // Skill 1.0 (Master, penalty -> 1.0)
        var masterTel = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in tensor, casterSkillRank01: 1.0f);
        Assert.Equal(1.0f, masterTel.EntropyPenaltyFactor, 0.01f);
        Assert.True(masterTel.ThermodynamicPowerWatts > 0f);
        Assert.True(masterTel.InstantaneousManaPerSec > 0f);
        Assert.Equal(ArcaneDestabilizationKind.None, masterTel.Hazard);

        // Skill 0.1 (Novice, penalty higher)
        var noviceTel = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in tensor, casterSkillRank01: 0.1f);
        Assert.True(noviceTel.EntropyPenaltyFactor > 2.5f);
        Assert.True(noviceTel.ThermodynamicPowerWatts > masterTel.ThermodynamicPowerWatts);
        Assert.True(noviceTel.InstantaneousManaPerSec > masterTel.InstantaneousManaPerSec);
    }

    [Fact]
    public void ProceduralSpellTensorEngine_DestabilizationHazards_DetectThermalAndKineticViolations()
    {
        // 1. Extreme temperature for novice triggers ThermalLeakage
        var extremeHeatTensor = new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Magma,
            TemperatureKelvin = 3000.0f, // 3000K
            MassFlowRateKgPerSec = 5.0f,
            MuzzleVelocityMps = 10.0f
        };
        var thermalHazard = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in extremeHeatTensor, casterSkillRank01: 0.1f);
        Assert.Equal(ArcaneDestabilizationKind.ThermalLeakage, thermalHazard.Hazard);
        Assert.True(thermalHazard.HazardSeverity > 0f);

        // 2. Extreme muzzle velocity triggers CavitationRecoil
        var hypersonicTensor = new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Water,
            TemperatureKelvin = 295.0f,
            MassFlowRateKgPerSec = 5.0f,
            MuzzleVelocityMps = 120.0f // Extreme velocity
        };
        var recoilHazard = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in hypersonicTensor, casterSkillRank01: 0.1f);
        Assert.Equal(ArcaneDestabilizationKind.CavitationRecoil, recoilHazard.Hazard);
        Assert.True(recoilHazard.HazardSeverity > 0f);

        // 3. Extreme destructive overpressure triggers AcousticResonance
        var overpressureTensor = new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Force,
            TemperatureKelvin = 295.0f,
            MassFlowRateKgPerSec = 5.0f,
            MuzzleVelocityMps = 10.0f,
            DestructiveYieldOverpressureKpa = 50_000.0f // 50 MPa
        };
        var acousticHazard = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in overpressureTensor, casterSkillRank01: 0.1f);
        Assert.Equal(ArcaneDestabilizationKind.AcousticResonance, acousticHazard.Hazard);
        Assert.True(acousticHazard.HazardSeverity > 0f);
    }

    [Fact]
    public void ProceduralSpellTensorEngine_SteadyStatePowerEvaluation_HasZeroByteGcAllocation()
    {
        var tensor = SpellTensorDescriptor.CreateDefaultWaterJet();

        // Warm up JIT
        for (int i = 0; i < 100; i++)
        {
            _ = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in tensor, 0.75f);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 10_000; i++)
        {
            var telemetry = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in tensor, 0.75f);
            Assert.True(telemetry.ThermodynamicPowerWatts > 0f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, afterAlloc - beforeAlloc);
    }

    [Fact]
    public void ProceduralSpellTensorEngine_GenerateProceduralSpellName_SynthesizesAuthenticDfNames()
    {
        var cryoLance = SpellTensorDescriptor.CreateDefaultCryoCrystallineLance();
        string cryoName = ProceduralSpellTensorEngine.GenerateProceduralSpellName(in cryoLance);
        Assert.Contains("Frigid", cryoName);
        Assert.Contains("Lance", cryoName);

        var shockwave = SpellTensorDescriptor.CreateDefaultRadialConcussiveShockwave();
        string shockName = ProceduralSpellTensorEngine.GenerateProceduralSpellName(in shockwave);
        Assert.Contains("Detonation", shockName);
        Assert.Contains("Cataclysmic Pulverization", shockName);

        // Test mid-tier overpressure (e.g. 6000 kPa Granite Scouring)
        var scouringTensor = shockwave;
        scouringTensor.DestructiveYieldOverpressureKpa = 6000.0f;
        string scouringName = ProceduralSpellTensorEngine.GenerateProceduralSpellName(in scouringTensor);
        Assert.Contains("Granite Scouring", scouringName);
    }
}
