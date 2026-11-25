using System;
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
}
