using System;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Staging.MagicSliders;

namespace Chimera.Staging.ProceduralMagicSliders;

/// <summary>
/// Destabilization hazards that manifest when a caster exceeds their skill stability threshold.
/// </summary>
public enum ArcaneDestabilizationKind : byte
{
    None = 0,
    ThermalLeakage = 1,   // Burns or freezes caster's extremities
    CavitationRecoil = 2, // Kinetic blowback knocks caster backward
    AcousticResonance = 3 // Helmholtz infrasound alerts cavern fauna or induces roof tremors
}

/// <summary>
/// Telemetry record for thermodynamic power calculation and destabilization risk.
/// Blittable struct with 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ProceduralSpellPowerTelemetry
{
    public float ThermodynamicPowerWatts; // P = m_dot * (0.5*v^2 + c_p*|delta_T| + g*|delta_h|) * Phi_entropy
    public float InstantaneousManaPerSec;
    public float EntropyPenaltyFactor;   // Phi_entropy based on caster skill rank
    public ArcaneDestabilizationKind Hazard;
    public float HazardSeverity;         // 0.0 to 1.0
}

/// <summary>
/// Continuous 7-Slider Procedural Magic Tensor Engine for Project Chimera.
/// Follows Law I (Pure C# simulation, 0-byte GC delta) and Law XI (Dwarf Fortress Physical Authenticity).
/// </summary>
public static class ProceduralSpellTensorEngine
{
    public const float StandardGravity = 9.81f;
    public const float WaterSpecificHeat = 4184.0f; // J/(kg*K)
    public const float MagmaSpecificHeat = 1250.0f; // J/(kg*K)

    /// <summary>
    /// Computes instantaneous thermodynamic mana power draw according to classical physics:
    /// P = m_dot * (0.5 * v^2 + c_p * |delta_T| + g * |delta_h|) * Phi_entropy
    /// </summary>
    public static ProceduralSpellPowerTelemetry CalculateThermodynamicPower(
        in SpellTensorDescriptor tensor,
        float casterSkillRank01,
        float ambientTempK = 293.15f,
        float verticalElevationDeltaM = 0.0f)
    {
        var result = new ProceduralSpellPowerTelemetry();

        // 1. Skill entropy penalty factor (novice has high entropy penalty, master approaches 1.0)
        float clampedSkill = Math.Clamp(casterSkillRank01, 0.01f, 1.0f);
        float phiEntropy = 1.0f + (1.0f - clampedSkill) * 2.5f;
        result.EntropyPenaltyFactor = phiEntropy;

        // 2. Specific heat capacity based on substance
        float cp = tensor.SubstanceCore switch
        {
            MagicSubstanceCore.Magma => MagmaSpecificHeat,
            MagicSubstanceCore.Granite => 790.0f,
            MagicSubstanceCore.Steam => 2080.0f,
            MagicSubstanceCore.Plasma => 5200.0f,
            _ => WaterSpecificHeat
        };

        // 3. Classical Thermodynamic Enthalpy & Kinetic Energy
        float mDot = Math.Max(0.1f, tensor.MassFlowRateKgPerSec);
        float v = tensor.MuzzleVelocityMps;
        float kineticComponent = 0.5f * v * v;

        float deltaT = MathF.Abs(tensor.TemperatureKelvin - ambientTempK);
        float thermalComponent = cp * deltaT;

        float potentialComponent = StandardGravity * MathF.Abs(verticalElevationDeltaM);

        float rawPowerWatts = mDot * (kineticComponent + thermalComponent + potentialComponent);
        float totalPowerWatts = rawPowerWatts * phiEntropy;

        result.ThermodynamicPowerWatts = totalPowerWatts;
        // 1 Mana per 10,000 Watts of thermodynamic energy
        result.InstantaneousManaPerSec = totalPowerWatts / 10_000.0f;

        // 4. Arcane Destabilization Hazard Evaluation
        // If spell parameters exceed the caster's skill threshold by > 30%, destabilization triggers
        float allowableTemp = 350.0f + clampedSkill * 2500.0f;
        float allowableVelocity = 15.0f + clampedSkill * 50.0f;
        float allowableOverpressure = 1000.0f + clampedSkill * 25000.0f;

        if (tensor.TemperatureKelvin > allowableTemp * 1.25f)
        {
            result.Hazard = ArcaneDestabilizationKind.ThermalLeakage;
            result.HazardSeverity = Math.Clamp((tensor.TemperatureKelvin - allowableTemp) / 1000.0f, 0.1f, 1.0f);
        }
        else if (tensor.MuzzleVelocityMps > allowableVelocity * 1.30f)
        {
            result.Hazard = ArcaneDestabilizationKind.CavitationRecoil;
            result.HazardSeverity = Math.Clamp((tensor.MuzzleVelocityMps - allowableVelocity) / 30.0f, 0.1f, 1.0f);
        }
        else if (tensor.DestructiveYieldOverpressureKpa > allowableOverpressure * 1.20f)
        {
            result.Hazard = ArcaneDestabilizationKind.AcousticResonance;
            result.HazardSeverity = Math.Clamp((tensor.DestructiveYieldOverpressureKpa - allowableOverpressure) / 10000.0f, 0.1f, 1.0f);
        }
        else
        {
            result.Hazard = ArcaneDestabilizationKind.None;
            result.HazardSeverity = 0.0f;
        }

        return result;
    }

    /// <summary>
    /// Procedurally synthesizes authentic Dwarf Fortress-grade spell names from continuous tensor parameters.
    /// E.g. "The Frigid Deluge of Granite Scouring", "The Incandescent Bolide of Cavern Devastation".
    /// </summary>
    public static string GenerateProceduralSpellName(in SpellTensorDescriptor tensor)
    {
        string thermalPrefix = tensor.TemperatureKelvin switch
        {
            < 220.0f => "Absolute Frigid",
            < 273.15f => "Glacial Cryo",
            < 330.0f => "Temperate",
            < 500.0f => "Scalding",
            < 1200.0f => "Blazing",
            _ => "White-Hot Incandescent"
        };

        string shapeNoun = tensor.VectorShape switch
        {
            MagicVectorShape.CollimatedBeam => "Lance",
            MagicVectorShape.BallisticOrb => "Bolide",
            MagicVectorShape.ConicalWave => "Torrent",
            MagicVectorShape.RadialShockwave => "Detonation",
            MagicVectorShape.CelestialCascade => "Meteor Shower",
            MagicVectorShape.VortexSingularity => "Singularity",
            _ => "Wave"
        };

        string substanceDesc = tensor.SubstanceCore switch
        {
            MagicSubstanceCore.Water => "Hydromancy",
            MagicSubstanceCore.Magma => "Basalt Magma",
            MagicSubstanceCore.Granite => "Earthen Stone",
            MagicSubstanceCore.Steam => "Vapor Surge",
            MagicSubstanceCore.Lightning => "Plasma Arc",
            MagicSubstanceCore.Void => "Vacuum Void",
            MagicSubstanceCore.Force => "Concussive Shock",
            _ => "Arcane"
        };

        string effectSuffix = tensor.DestructiveYieldOverpressureKpa switch
        {
            >= 15000.0f => "of Cataclysmic Pulverization",
            >= 4800.0f => "of Granite Scouring",
            >= 1200.0f => "of Structural Fracture",
            _ => "of Subterranean Shaping"
        };

        return $"{thermalPrefix} {substanceDesc} {shapeNoun} {effectSuffix}";
    }
}
