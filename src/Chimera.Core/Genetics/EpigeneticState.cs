using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Genetics;

/// <summary>
/// Unmanaged 32-byte epigenetic profile modeling real-time environmental methylation,
/// histone acetylation, and chronic cellular stress in subterranean organisms.
/// Modulates gene expression and phenotypic plasticity without altering the base DNA sequence.
/// Strictly unmanaged struct, Pack = 4, 0 GC allocation (Law I &amp; Law V).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct EpigeneticState : IEquatable<EpigeneticState>
{
    // Gene Regulation Masks (8 bytes)
    public uint MethylationMask;          // Bitmask of methylated (silenced / repressed) loci
    public uint HistoneAcetylationMask;   // Bitmask of acetylated (euchromatic / highly expressed) loci

    // Environmental Stress Exposures (20 bytes = 5 floats)
    public float RadiationDoseGray;       // Ionizing gamma/neutron exposure dose in Gray (0 to 100 Gy)
    public float SporeToxicityLevel;      // Atmospheric fungal spore burden (0.0 to 1.0)
    public float ThermalStressDeltaK;     // Deviation from optimal comfort temperature in Kelvin (-50K to +80K)
    public float HydrostaticPressureAtm;  // Ambient lithostatic/hydrostatic pressure (1.0 to 30.0 atm)
    public float ChronicStressIndex;      // Accumulated wear / glucocorticoid analogue (0.0 to 1.0)

    // Epigenetic Status Flags (4 bytes)
    public uint EnvironmentalFlags;       // Status flags: hypoxia, starvation, heavy metal exposure, mutagenic plume

    // Total size: 8 + 20 + 4 = 32 bytes.

    public const uint FlagHypoxia            = 1 << 0;
    public const uint FlagStarvation         = 1 << 1;
    public const uint FlagHeavyMetalToxicity = 1 << 2;
    public const uint FlagMutagenicPlume     = 1 << 3;

    public static EpigeneticState CreateDefault()
    {
        return new EpigeneticState
        {
            MethylationMask = 0xAAAAAAAA,        // Basal interspersed methylation pattern
            HistoneAcetylationMask = 0x55555555, // Basal euchromatin activation
            RadiationDoseGray = 0.0f,
            SporeToxicityLevel = 0.0f,
            ThermalStressDeltaK = 0.0f,
            HydrostaticPressureAtm = 1.0f,
            ChronicStressIndex = 0.0f,
            EnvironmentalFlags = 0
        };
    }

    /// <summary>
    /// Applies environmental exposure per tick or time step, updating methylation and stress levels.
    /// </summary>
    public void StepExposure(
        float ambientRadiationGrayPerSec,
        float ambientSporeDensity,
        float ambientTempDeltaK,
        float ambientPressureAtm,
        float dtSeconds)
    {
        // 1. Accumulate ionizing radiation dose
        RadiationDoseGray = Math.Clamp(RadiationDoseGray + ambientRadiationGrayPerSec * dtSeconds, 0.0f, 100.0f);

        // 2. Modulate spore exposure
        SporeToxicityLevel = Math.Clamp(SporeToxicityLevel + (ambientSporeDensity - SporeToxicityLevel * 0.1f) * dtSeconds, 0.0f, 1.0f);

        // 3. Temperature and pressure tracking
        ThermalStressDeltaK = ambientTempDeltaK;
        HydrostaticPressureAtm = ambientPressureAtm;

        // 4. Evaluate chronic stress accumulation: stress builds when conditions are hostile
        float instantStress = 0.0f;
        if (RadiationDoseGray > 10.0f) instantStress += (RadiationDoseGray - 10.0f) * 0.02f;
        if (SporeToxicityLevel > 0.4f) instantStress += (SporeToxicityLevel - 0.4f) * 0.5f;
        if (MathF.Abs(ambientTempDeltaK) > 25.0f) instantStress += (MathF.Abs(ambientTempDeltaK) - 25.0f) * 0.015f;
        if (ambientPressureAtm > 8.0f) instantStress += (ambientPressureAtm - 8.0f) * 0.04f;

        ChronicStressIndex = Math.Clamp(ChronicStressIndex + (instantStress - 0.01f) * dtSeconds * 0.1f, 0.0f, 1.0f);

        // 5. Epigenetic remodeling under chronic stress: demethylation of stress-response genes and silencing of growth loci
        if (ChronicStressIndex > 0.65f)
        {
            // Acetylate atavistic and stress survival pathways (bits 16..31)
            HistoneAcetylationMask |= 0xFFFF0000;
            // Methylate somatic growth and reproduction pathways (bits 0..7)
            MethylationMask |= 0x000000FF;
        }
        else if (ChronicStressIndex < 0.20f)
        {
            // Restore basal balance during peaceful, low-stress periods
            HistoneAcetylationMask = (HistoneAcetylationMask & 0x0000FFFF) | 0x55550000;
            MethylationMask = (MethylationMask & 0xFFFFFF00) | 0x00000022;
        }
    }

    public readonly bool Equals(EpigeneticState other)
    {
        return MethylationMask == other.MethylationMask &&
               HistoneAcetylationMask == other.HistoneAcetylationMask &&
               MathF.Abs(RadiationDoseGray - other.RadiationDoseGray) < 0.001f &&
               MathF.Abs(SporeToxicityLevel - other.SporeToxicityLevel) < 0.001f &&
               MathF.Abs(ThermalStressDeltaK - other.ThermalStressDeltaK) < 0.001f &&
               MathF.Abs(HydrostaticPressureAtm - other.HydrostaticPressureAtm) < 0.001f &&
               MathF.Abs(ChronicStressIndex - other.ChronicStressIndex) < 0.001f &&
               EnvironmentalFlags == other.EnvironmentalFlags;
    }

    public override readonly bool Equals(object? obj) => obj is EpigeneticState other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(MethylationMask, HistoneAcetylationMask, RadiationDoseGray, ChronicStressIndex);
}
