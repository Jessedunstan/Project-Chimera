using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Unmanaged memory struct encapsulating the complete set of 6 Dwarf Fortress mechanical stress deformation tensors,
/// thermal properties, and edge sharpness. Zero garbage collection allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfMaterialTensor : IEquatable<DfMaterialTensor>
{
    public ushort MaterialCode { get; }
    public byte Category { get; }
    public byte Flags { get; } // Bit flags: 0x1 = MagmaSafe, 0x2 = Flammable, 0x4 = Flux, 0x8 = Metal

    // Physical Constants
    public float SolidDensity { get; } // kg / m^3
    public float SpecificHeat { get; } // J / (kg * K)
    public float MeltingPointK { get; } // Kelvin
    public float BoilingPointK { get; } // Kelvin
    public float IgnitePointK { get; } // Kelvin
    public float HeatDamagePointK { get; } // Kelvin
    public float ColdDamagePointK { get; } // Kelvin

    // 1. Impact Stress Tensor (kPa)
    public float ImpactYield { get; }
    public float ImpactFracture { get; }
    public float ImpactStrainAtYield { get; } // Raw DF strain token

    // 2. Compressive Stress Tensor (kPa)
    public float CompressiveYield { get; }
    public float CompressiveFracture { get; }
    public float CompressiveStrainAtYield { get; }

    // 3. Tensile Stress Tensor (kPa)
    public float TensileYield { get; }
    public float TensileFracture { get; }
    public float TensileStrainAtYield { get; }

    // 4. Torsion Stress Tensor (kPa)
    public float TorsionYield { get; }
    public float TorsionFracture { get; }
    public float TorsionStrainAtYield { get; }

    // 5. Shear Stress Tensor (kPa)
    public float ShearYield { get; }
    public float ShearFracture { get; }
    public float ShearStrainAtYield { get; }

    // 6. Bending Stress Tensor (kPa)
    public float BendingYield { get; }
    public float BendingFracture { get; }
    public float BendingStrainAtYield { get; }

    // Max Edge Sharpness Coefficient (Baseline 10,000)
    public float MaxEdge { get; }

    public DfMaterialTensor(
        ushort materialCode,
        byte category,
        byte flags,
        float solidDensity,
        float specificHeat,
        float meltingPointK,
        float boilingPointK,
        float ignitePointK,
        float heatDamagePointK,
        float coldDamagePointK,
        float impactYield,
        float impactFracture,
        float impactStrainAtYield,
        float compressiveYield,
        float compressiveFracture,
        float compressiveStrainAtYield,
        float tensileYield,
        float tensileFracture,
        float tensileStrainAtYield,
        float torsionYield,
        float torsionFracture,
        float torsionStrainAtYield,
        float shearYield,
        float shearFracture,
        float shearStrainAtYield,
        float bendingYield,
        float bendingFracture,
        float bendingStrainAtYield,
        float maxEdge = 10000.0f)
    {
        MaterialCode = materialCode;
        Category = category;
        Flags = flags;

        SolidDensity = MathF.Max(0.01f, solidDensity);
        SpecificHeat = MathF.Max(1.0f, specificHeat);
        MeltingPointK = MathF.Max(0.0f, meltingPointK);
        BoilingPointK = MathF.Max(MeltingPointK, boilingPointK);
        IgnitePointK = MathF.Max(0.0f, ignitePointK);
        HeatDamagePointK = MathF.Max(0.0f, heatDamagePointK);
        ColdDamagePointK = MathF.Max(0.0f, coldDamagePointK);

        ImpactYield = MathF.Max(1.0f, impactYield);
        ImpactFracture = MathF.Max(ImpactYield, impactFracture);
        ImpactStrainAtYield = MathF.Max(1.0f, impactStrainAtYield);

        CompressiveYield = MathF.Max(1.0f, compressiveYield);
        CompressiveFracture = MathF.Max(CompressiveYield, compressiveFracture);
        CompressiveStrainAtYield = MathF.Max(1.0f, compressiveStrainAtYield);

        TensileYield = MathF.Max(1.0f, tensileYield);
        TensileFracture = MathF.Max(TensileYield, tensileFracture);
        TensileStrainAtYield = MathF.Max(1.0f, tensileStrainAtYield);

        TorsionYield = MathF.Max(1.0f, torsionYield);
        TorsionFracture = MathF.Max(TorsionYield, torsionFracture);
        TorsionStrainAtYield = MathF.Max(1.0f, torsionStrainAtYield);

        ShearYield = MathF.Max(1.0f, shearYield);
        ShearFracture = MathF.Max(ShearYield, shearFracture);
        ShearStrainAtYield = MathF.Max(1.0f, shearStrainAtYield);

        BendingYield = MathF.Max(1.0f, bendingYield);
        BendingFracture = MathF.Max(BendingYield, bendingFracture);
        BendingStrainAtYield = MathF.Max(1.0f, bendingStrainAtYield);

        MaxEdge = MathF.Max(1.0f, maxEdge);
    }

    public bool IsMagmaSafe => (Flags & 0x1) != 0;
    public bool IsFlammable => (Flags & 0x2) != 0;
    public bool IsFlux => (Flags & 0x4) != 0;
    public bool IsMetal => (Flags & 0x8) != 0;

    /// <summary>
    /// Material indentation hardness in kPa, directly measuring yield resistance to plastic indentation/crushing.
    /// </summary>
    public float Hardness => ImpactYield;

    /// <summary>
    /// Longitudinal acoustic speed in meters per second: c = sqrt(E / rho).
    /// </summary>
    public float AcousticSpeedMs => SolidDensity > 0.01f && TensileYoungsModulusPa > 0.01f
        ? MathF.Sqrt(TensileYoungsModulusPa / SolidDensity)
        : 3000.0f;

    /// <summary>
    /// Computes Young's Modulus in Pascals (Pa): E = (Yield / StrainAtYield) * 10^8
    /// </summary>
    public float TensileYoungsModulusPa => TensileStrainAtYield > 0.001f
        ? (TensileYield / TensileStrainAtYield) * 1e8f
        : 0.0f;

    /// <summary>
    /// Computes Shear Modulus in Pascals (Pa): G = (ShearYield / ShearStrainAtYield) * 10^8
    /// </summary>
    public float ShearModulusPa => ShearStrainAtYield > 0.001f
        ? (ShearYield / ShearStrainAtYield) * 1e8f
        : 0.0f;

    /// <summary>
    /// Computes Poisson's Ratio: nu = E / (2 * G) - 1
    /// </summary>
    public float PoissonsRatio
    {
        get
        {
            float g = ShearModulusPa;
            if (g <= 1e-4f) return 0.25f;
            float ratio = (TensileYoungsModulusPa / (2.0f * g)) - 1.0f;
            return Math.Clamp(ratio, 0.05f, 0.49f);
        }
    }

    /// <summary>
    /// Computes Bulk Modulus in Pascals (Pa): K = E / (3 * (1 - 2 * nu))
    /// </summary>
    public float BulkModulusPa
    {
        get
        {
            float nu = PoissonsRatio;
            float denominator = 3.0f * (1.0f - (2.0f * nu));
            if (denominator <= 1e-4f) return TensileYoungsModulusPa;
            return TensileYoungsModulusPa / denominator;
        }
    }

    /// <summary>
    /// Converts Degrees Urist to Kelvin: T_K = ((T_U - 10000) / 1.8) + 273.15
    /// </summary>
    public static float UristToKelvin(float degreesUrist)
    {
        return ((degreesUrist - 10000.0f) / 1.8f) + 273.15f;
    }

    /// <summary>
    /// Converts Kelvin to Degrees Urist: T_U = 10000 + (T_K - 273.15) * 1.8
    /// </summary>
    public static float KelvinToUrist(float kelvin)
    {
        return 10000.0f + ((kelvin - 273.15f) * 1.8f);
    }

    public bool Equals(DfMaterialTensor other) => MaterialCode == other.MaterialCode;
    public override bool Equals(object? obj) => obj is DfMaterialTensor other && Equals(other);
    public override int GetHashCode() => MaterialCode;
    public static bool operator ==(DfMaterialTensor left, DfMaterialTensor right) => left.Equals(right);
    public static bool operator !=(DfMaterialTensor left, DfMaterialTensor right) => !left.Equals(right);
}

