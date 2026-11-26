using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;

namespace Chimera.Staging.MagicSliders;

/// <summary>
/// Unmanaged evaluation output containing instantaneous physical telemetry of the active spell.
/// 0-byte GC alloc, deterministic 60Hz calculation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SpellEvaluationTelemetry
{
    public float KineticThrustNewtons;      // Instantaneous force F = m_dot * v
    public float KineticEnergyJoulesPerSec;  // Power P = 0.5 * m_dot * v^2
    public float SpecificEnthalpyJoulesPerKg; // Thermal energy content
    public float ThermalExpansionRatio;     // Steam expansion up to 1600x
    public ThermodynamicPhaseState PhaseState;
    public byte VoxelsAffectedInRadius;
    public byte QuenchedObsidianFormed;
    public byte EnvironmentalExtractionSuccess;
    public float EffectiveYieldStrengthKpa; // Resultant rock yield strength in AoE
    public float EffectiveSurfaceFriction;   // Resultant ground slipperiness in AoE
    public float EffectiveGravityAccelMps2;  // Resultant gravity vector magnitude
    public float TotalMassManifestedKg;
    public float DestructiveOverpressureKpa; // Total kinetic & thermodynamic blast overpressure
    public float CraterExcavationRadiusM;    // Excavated crater radius if overpressure exceeds yield
}

/// <summary>
/// Continuous Physics-Coupled Slider Spellcrafting Engine.
/// Pure C# Model-View Isolation (Law I), Discrete 60Hz deterministic physics math,
/// zero steady-state heap allocations (0-byte GC delta).
/// </summary>
public static class ContinuousMagicSliderEngine
{
    public const float StandardGravity = 9.81f; // m/s^2
    public const float WaterSpecificHeat = 4184.0f; // J/(kg*K)
    public const float LatentHeatVaporization = 2_260_000.0f; // J/kg
    public const float LatentHeatFusion = 334_000.0f; // J/kg
    public const float MagmaSpecificHeat = 1250.0f; // J/(kg*K)
    public const float BaselineGraniteYieldKpa = 4800.0f; // 4.8 MPa unconfined compressive/shear yield

    /// <summary>
    /// Evaluates the physical phase state of the substance from continuous Kelvin temperature.
    /// </summary>
    public static ThermodynamicPhaseState EvaluatePhaseState(MagicSubstanceCore substance, float tempK)
    {
        if (substance == MagicSubstanceCore.Magma)
        {
            return tempK >= 1050.0f ? ThermodynamicPhaseState.MoltenSilicate : ThermodynamicPhaseState.CrystallineSolid;
        }

        if (substance == MagicSubstanceCore.Steam || substance == MagicSubstanceCore.Plasma)
        {
            return ThermodynamicPhaseState.SuperheatedVapor;
        }

        if (substance == MagicSubstanceCore.Force)
        {
            return ThermodynamicPhaseState.SubcooledLiquid;
        }

        if (tempK < 273.15f)
        {
            return ThermodynamicPhaseState.CrystallineSolid;
        }
        else if (tempK <= 373.15f)
        {
            return ThermodynamicPhaseState.SubcooledLiquid;
        }
        else if (tempK < 1100.0f)
        {
            return ThermodynamicPhaseState.SuperheatedVapor;
        }
        else
        {
            return ThermodynamicPhaseState.MoltenSilicate;
        }
    }

    /// <summary>
    /// Deterministically computes instantaneous spell physics across a discrete 60Hz tick (dt = 1/60s).
    /// </summary>
    public static SpellEvaluationTelemetry EvaluateTick(
        in SpellTensorDescriptor tensor,
        float ambientTemperatureK,
        float ambientRelativeHumidity,
        float deltaSeconds)
    {
        var telemetry = new SpellEvaluationTelemetry();

        // 1. Source discipline mass evaluation
        float effectiveMassFlow = tensor.MassFlowRateKgPerSec;
        telemetry.EnvironmentalExtractionSuccess = 1;

        if (tensor.SourceDiscipline == MagicSourceDiscipline.AmbientExtraction)
        {
            // Ambient extraction draws from environment; humidity and local temp gate mass flow
            if (tensor.SubstanceCore == MagicSubstanceCore.Water)
            {
                float extractionEfficiency = Math.Clamp(ambientRelativeHumidity, 0.05f, 1.0f);
                effectiveMassFlow *= extractionEfficiency;
                if (ambientRelativeHumidity < 0.15f)
                {
                    telemetry.EnvironmentalExtractionSuccess = 0; // Arid desert penalty
                }
            }
        }

        float tickMassKg = effectiveMassFlow * deltaSeconds;
        telemetry.TotalMassManifestedKg = tickMassKg;

        // 2. Vector Dynamics & Kinetic Energy
        // Thrust F = m_dot * v (Newtons)
        telemetry.KineticThrustNewtons = effectiveMassFlow * tensor.MuzzleVelocityMps;
        // Kinetic Power = 0.5 * m_dot * v^2 (Watts / Joules per sec)
        telemetry.KineticEnergyJoulesPerSec = 0.5f * effectiveMassFlow * tensor.MuzzleVelocityMps * tensor.MuzzleVelocityMps;

        // 3. Thermodynamic Enthalpy & Phase Determination
        telemetry.PhaseState = EvaluatePhaseState(tensor.SubstanceCore, tensor.TemperatureKelvin);

        float refTempK = 273.15f;
        float deltaT = tensor.TemperatureKelvin - refTempK;

        if (telemetry.PhaseState == ThermodynamicPhaseState.SuperheatedVapor)
        {
            telemetry.SpecificEnthalpyJoulesPerKg = (WaterSpecificHeat * 100.0f) + LatentHeatVaporization + (2000.0f * MathF.Max(0f, tensor.TemperatureKelvin - 373.15f));
            telemetry.ThermalExpansionRatio = Math.Min(1600.0f, 1.0f + ((tensor.TemperatureKelvin - 373.15f) / 100.0f) * 1600.0f);
        }
        else if (telemetry.PhaseState == ThermodynamicPhaseState.CrystallineSolid)
        {
            telemetry.SpecificEnthalpyJoulesPerKg = -LatentHeatFusion + (2100.0f * deltaT);
            telemetry.ThermalExpansionRatio = 1.09f; // Ice expands ~9% on crystallization
        }
        else if (telemetry.PhaseState == ThermodynamicPhaseState.MoltenSilicate)
        {
            telemetry.SpecificEnthalpyJoulesPerKg = MagmaSpecificHeat * tensor.TemperatureKelvin + 400_000.0f; // Fusion of basalt
            telemetry.ThermalExpansionRatio = 1.15f;
        }
        else
        {
            telemetry.SpecificEnthalpyJoulesPerKg = WaterSpecificHeat * MathF.Max(0f, deltaT);
            telemetry.ThermalExpansionRatio = 1.0f;
        }

        // 4. Physical Invariant Voxel Slider Coupling
        telemetry.EffectiveSurfaceFriction = Math.Clamp(tensor.FrictionModifier, 0.0f, 1.0f);
        telemetry.EffectiveYieldStrengthKpa = BaselineGraniteYieldKpa * Math.Clamp(tensor.BrittlenessModifier, 0.01f, 5.0f);
        telemetry.EffectiveGravityAccelMps2 = StandardGravity * tensor.GravityTensorFactor;

        // Blast overpressure: Maximum of explicit slider overpressure or derived kinetic/thermal shock
        float derivedOverpressure = (telemetry.KineticEnergyJoulesPerSec * 0.005f) + (telemetry.ThermalExpansionRatio * 40.0f);
        telemetry.DestructiveOverpressureKpa = MathF.Max(tensor.DestructiveYieldOverpressureKpa, derivedOverpressure);

        // Crater excavation radius if overpressure shatters material yield strength
        if (telemetry.DestructiveOverpressureKpa > telemetry.EffectiveYieldStrengthKpa)
        {
            float overpressureRatio = telemetry.DestructiveOverpressureKpa / MathF.Max(100.0f, telemetry.EffectiveYieldStrengthKpa);
            telemetry.CraterExcavationRadiusM = MathF.Min(tensor.AreaOfEffectRadiusM, MathF.Sqrt(overpressureRatio) * 1.8f);
        }
        else
        {
            telemetry.CraterExcavationRadiusM = 0.0f;
        }

        // Approximate affected spherical volume in voxels: V = (4/3) * PI * r^3
        float r = tensor.AreaOfEffectRadiusM;
        float volumeM3 = (4.0f / 3.0f) * MathF.PI * r * r * r;
        telemetry.VoxelsAffectedInRadius = (byte)Math.Clamp((int)MathF.Ceiling(volumeM3), 1, 255);

        // 5. Obsidian Quenching Trigger: If molten magma strikes water/cryo or vice-versa
        if (tensor.SubstanceCore == MagicSubstanceCore.Water && tensor.TemperatureKelvin < 300.0f && ambientTemperatureK > 1200.0f)
        {
            telemetry.QuenchedObsidianFormed = 1; // Instant vitrification into conchoidal obsidian
        }
        else if (tensor.SubstanceCore == MagicSubstanceCore.Magma && ambientTemperatureK < 300.0f)
        {
            telemetry.QuenchedObsidianFormed = 1;
        }
        else
        {
            telemetry.QuenchedObsidianFormed = 0;
        }

        return telemetry;
    }

    /// <summary>
    /// Calculates deterministic mana and stamina costs as a function of continuous tensor parameters.
    /// Higher velocity, extreme temperatures, and broad AoE scale mana consumption continuously.
    /// </summary>
    public static void CalculateResourceCosts(
        in SpellTensorDescriptor tensor,
        out float manaCost,
        out float staminaCost)
    {
        // Base kinetic cost: scales with kinetic power
        float kineticFactor = 0.5f * tensor.MassFlowRateKgPerSec * (tensor.MuzzleVelocityMps * tensor.MuzzleVelocityMps) * 0.0005f;

        // Thermal deviation cost: distance from ambient equilibrium (293 K)
        float thermalDelta = MathF.Abs(tensor.TemperatureKelvin - 293.15f);
        float thermalFactor = thermalDelta * 0.025f;

        // AoE scaling: cubic volume
        float aoeFactor = MathF.Pow(tensor.AreaOfEffectRadiusM, 1.8f) * 0.5f;

        // Overpressure & Cascade scaling
        float overpressureFactor = tensor.DestructiveYieldOverpressureKpa * 0.0008f;
        float cascadeFactor = MathF.Max(0, tensor.CascadeCount - 1) * 2.5f;

        // Source multiplier: Conjuration costs full mana; Ambient Extraction trades mana for stamina
        float sourceManaMult = tensor.SourceDiscipline switch
        {
            MagicSourceDiscipline.PlanarConjuration => 1.25f,
            MagicSourceDiscipline.SubstrateTransmutation => 0.85f,
            MagicSourceDiscipline.AmbientExtraction => 0.35f,
            _ => 1.0f
        };

        float sourceStaminaMult = tensor.SourceDiscipline switch
        {
            MagicSourceDiscipline.AmbientExtraction => 1.8f, // Physical harvesting effort
            _ => 0.5f
        };

        manaCost = (5.0f + kineticFactor + thermalFactor + aoeFactor + overpressureFactor + cascadeFactor) * sourceManaMult;
        staminaCost = (2.0f + tensor.MassFlowRateKgPerSec * 0.1f + cascadeFactor * 0.5f) * sourceStaminaMult;
    }
}
