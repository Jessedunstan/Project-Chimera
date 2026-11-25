using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.MagicSliders;

/// <summary>
/// Unmanaged record tracking experiential mastery across arcane disciplines.
/// Follows Project Chimera's experiential wear and progression model (0-byte GC alloc).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SpellcraftingMasteryRecord
{
    public float HydromancyMastery;     // 0.0 to 1.0 (Water / Ice / Vapor)
    public float PyromancyMastery;       // 0.0 to 1.0 (Thermal / Magma / Combustion)
    public float GeomancyMastery;        // 0.0 to 1.0 (Granite / Silt / Fracture Tensors)
    public float AeromancyMastery;       // 0.0 to 1.0 (Kinetic Velocity / Acoustic Dampening)
    public ulong TotalTicksChanneled;    // Lifetime 60Hz ticks channeled
    public uint TotalSpellsCast;

    public static SpellcraftingMasteryRecord CreateNovice()
    {
        return new SpellcraftingMasteryRecord
        {
            HydromancyMastery = 0.05f,
            PyromancyMastery = 0.05f,
            GeomancyMastery = 0.05f,
            AeromancyMastery = 0.05f,
            TotalTicksChanneled = 0,
            TotalSpellsCast = 0
        };
    }

    public static SpellcraftingMasteryRecord CreateArchmage()
    {
        return new SpellcraftingMasteryRecord
        {
            HydromancyMastery = 1.00f,
            PyromancyMastery = 1.00f,
            GeomancyMastery = 1.00f,
            AeromancyMastery = 1.00f,
            TotalTicksChanneled = 1_000_000,
            TotalSpellsCast = 50_000
        };
    }

    /// <summary>
    /// Accumulates channeling experience per microtick without allocating.
    /// </summary>
    public void RecordChanneledTick(MagicSubstanceCore substance, float massFlow)
    {
        TotalTicksChanneled++;
        float gain = 0.000005f * MathF.Max(1.0f, massFlow * 0.1f);

        switch (substance)
        {
            case MagicSubstanceCore.Water:
            case MagicSubstanceCore.Steam:
                HydromancyMastery = Math.Clamp(HydromancyMastery + gain, 0f, 1f);
                break;
            case MagicSubstanceCore.Magma:
                PyromancyMastery = Math.Clamp(PyromancyMastery + gain, 0f, 1f);
                break;
            case MagicSubstanceCore.Granite:
                GeomancyMastery = Math.Clamp(GeomancyMastery + gain, 0f, 1f);
                break;
            case MagicSubstanceCore.Lightning:
            case MagicSubstanceCore.Void:
                AeromancyMastery = Math.Clamp(AeromancyMastery + gain, 0f, 1f);
                break;
        }
    }

    /// <summary>
    /// Gets the governing mastery level for a specific substance.
    /// </summary>
    public readonly float GetMasteryForSubstance(MagicSubstanceCore substance) => substance switch
    {
        MagicSubstanceCore.Water or MagicSubstanceCore.Steam => HydromancyMastery,
        MagicSubstanceCore.Magma => PyromancyMastery,
        MagicSubstanceCore.Granite => GeomancyMastery,
        _ => AeromancyMastery
    };

    /// <summary>
    /// Evaluates allowable thresholds based on mastery level.
    /// Novice (0.0): AoE max 1.5m, Temperature 280K..320K, Muzzle Velocity 1..15 m/s.
    /// Archmage (1.0): AoE max 16.0m, Temperature 150K..2000K, Muzzle Velocity 1..65 m/s.
    /// </summary>
    public readonly void GetAllowableThresholds(
        MagicSubstanceCore substance,
        out float minTempK,
        out float maxTempK,
        out float maxAoeRadiusM,
        out float maxVelocityMps,
        out float maxMassFlowKg)
    {
        float m = GetMasteryForSubstance(substance);

        // Continuous interpolation of unlocked bounds
        minTempK = 280.0f - m * (280.0f - 150.0f);     // 280K down to 150K
        maxTempK = 320.0f + m * (2000.0f - 320.0f);    // 320K up to 2000K
        maxAoeRadiusM = 1.5f + m * (16.0f - 1.5f);     // 1.5m up to 16.0m
        maxVelocityMps = 15.0f + m * (65.0f - 15.0f);  // 15 m/s up to 65 m/s
        maxMassFlowKg = 5.0f + m * (100.0f - 5.0f);    // 5 kg/s up to 100 kg/s
    }

    /// <summary>
    /// Clamps an incoming spell tensor descriptor to the actor's current mastery capabilities.
    /// </summary>
    public readonly SpellTensorDescriptor EnforceMasteryLimits(in SpellTensorDescriptor input)
    {
        GetAllowableThresholds(
            input.SubstanceCore,
            out float minTemp,
            out float maxTemp,
            out float maxAoe,
            out float maxVel,
            out float maxFlow);

        var clamped = input;
        clamped.TemperatureKelvin = Math.Clamp(input.TemperatureKelvin, minTemp, maxTemp);
        clamped.AreaOfEffectRadiusM = Math.Clamp(input.AreaOfEffectRadiusM, 0.5f, maxAoe);
        clamped.MuzzleVelocityMps = Math.Clamp(input.MuzzleVelocityMps, 1.0f, maxVel);
        clamped.MassFlowRateKgPerSec = Math.Clamp(input.MassFlowRateKgPerSec, 0.1f, maxFlow);

        return clamped;
    }
}
