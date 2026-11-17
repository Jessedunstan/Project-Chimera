using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Staging.HypergraphGenetics;

/// <summary>
/// Unmanaged 64-byte pleiotropic stiffness tensor governing continuous multi-trait coupling.
/// Represents a symmetric 4x4 coupling matrix for the 4 core trait dimensions:
/// Dim 0: Primary Locomotion / Mechanical Leverage (e.g. Climbing Grip / Stride / Quadrupedal Sprag)
/// Dim 1: Structural Mass / Bone Density / Keratin Armor
/// Dim 2: Metabolic Rate / Thermal Engine / Caloric Drain
/// Dim 3: Sensory Acuity / Ocular Photoreception / Echo-seismic Sensitivity
///
/// Plus an 8-float secondary coupling vector for cross-system pleiotropic hooks (e.g. Lung Capacity vs Bone Density).
/// Strictly unmanaged struct, zero heap allocations, pure C# (Law I & Law V).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PleiotropicCouplingTensor : IEquatable<PleiotropicCouplingTensor>
{
    // Symmetric 4x4 matrix packed as 10 upper-triangular float elements (40 bytes):
    // [0,0], [0,1], [0,2], [0,3]
    //        [1,1], [1,2], [1,3]
    //               [2,2], [2,3]
    //                      [3,3]
    public float C00; public float C01; public float C02; public float C03;
    public float C11; public float C12; public float C13;
    public float C22; public float C23;
    public float C33;

    // Cross-system specific couplings (24 bytes = 6 floats -> Total = 64 bytes):
    public float GripToBoneDensity;       // Troglodyte: climbing grip requires skeletal anchorage
    public float BoneDensityToLungVolume; // Troglodyte / Dwarf: heavy bone compresses thoracic cavity
    public float KeratinArmorToAgility;   // Lizard: thick osteoderms dampen axial flexion
    public float OcularToEcholocation;    // Troglodyte / Lizard: optical atrophy amplifies acoustic pit sensitivity
    public float StatureToMetabolism;     // Human / Elf: vertical leverage increases metabolic base
    public float NervousSpeedToEndurance; // Elf: twitch speed trade-off with caloric endurance

    public static PleiotropicCouplingTensor CreateForSpecies(SpeciesArchetype species)
    {
        var t = new PleiotropicCouplingTensor();
        switch (species)
        {
            case SpeciesArchetype.Dwarf:
                // Dwarf: High bone density, low stature, high thermal tolerance, heavy thoracic armor
                t.C00 = 1.0f;  t.C01 = 0.70f; t.C02 = 0.20f; t.C03 = -0.10f;
                t.C11 = 1.20f; t.C12 = 0.35f; t.C13 = -0.40f;
                t.C22 = 0.90f; t.C23 = 0.15f;
                t.C33 = 0.80f;
                t.GripToBoneDensity = 0.50f;
                t.BoneDensityToLungVolume = -0.30f;
                t.KeratinArmorToAgility = -0.20f;
                t.OcularToEcholocation = -0.50f;
                t.StatureToMetabolism = 0.30f;
                t.NervousSpeedToEndurance = -0.20f;
                break;

            case SpeciesArchetype.Troglodyte:
                // Troglodyte: Prehensile climbing grip rigidly coupled to bone density and thoracic lung capacity.
                // Complete trade-off: eyesight atrophies in favor of acoustic / vibratory pit organ sensitivity.
                t.C00 = 1.40f; t.C01 = 0.85f; t.C02 = 0.50f; t.C03 = -0.80f;
                t.C11 = 1.10f; t.C12 = 0.40f; t.C13 = -0.60f;
                t.C22 = 1.00f; t.C23 = 0.30f;
                t.C33 = 1.50f;
                t.GripToBoneDensity = 0.90f;
                t.BoneDensityToLungVolume = 0.65f; // Troglodytes evolve barrel chests to power climbing
                t.KeratinArmorToAgility = -0.40f;
                t.OcularToEcholocation = -0.95f;  // Atrophy of eyes directly feeds echo-seismic acoustic sensitivity
                t.StatureToMetabolism = 0.45f;
                t.NervousSpeedToEndurance = -0.35f;
                break;

            case SpeciesArchetype.SubterraneanLizard:
                // Subterranean Lizard: Heavy osteoderm armor trade-off with climbing agility; ectothermic thermal coupling
                t.C00 = 1.20f; t.C01 = -0.60f; t.C02 = 0.75f; t.C03 = 0.30f;
                t.C11 = 1.50f; t.C12 = -0.50f; t.C13 = -0.30f;
                t.C22 = 1.30f; t.C23 = 0.20f;
                t.C33 = 1.00f;
                t.GripToBoneDensity = 0.40f;
                t.BoneDensityToLungVolume = -0.20f;
                t.KeratinArmorToAgility = -0.85f;  // Heavy scutes severely penalize sprint burst
                t.OcularToEcholocation = -0.70f;
                t.StatureToMetabolism = 0.60f;
                t.NervousSpeedToEndurance = 0.50f;
                break;

            case SpeciesArchetype.Human:
                // Human: Plastic generalist; balanced coupling across all axes
                t.C00 = 0.80f; t.C01 = 0.40f; t.C02 = 0.30f; t.C03 = 0.10f;
                t.C11 = 0.80f; t.C12 = 0.25f; t.C13 = 0.05f;
                t.C22 = 0.80f; t.C23 = 0.20f;
                t.C33 = 0.80f;
                t.GripToBoneDensity = 0.30f;
                t.BoneDensityToLungVolume = -0.15f;
                t.KeratinArmorToAgility = -0.10f;
                t.OcularToEcholocation = -0.20f;
                t.StatureToMetabolism = 0.50f;
                t.NervousSpeedToEndurance = -0.40f;
                break;

            case SpeciesArchetype.Elf:
                // Elf: High neurological speed and thermal efficiency, light osteology, extreme optical acuity
                t.C00 = 0.90f; t.C01 = -0.30f; t.C02 = -0.40f; t.C03 = 0.80f;
                t.C11 = 0.60f; t.C12 = -0.20f; t.C13 = 0.50f;
                t.C22 = 0.70f; t.C23 = 0.40f;
                t.C33 = 1.30f;
                t.GripToBoneDensity = 0.20f;
                t.BoneDensityToLungVolume = 0.10f;
                t.KeratinArmorToAgility = -0.10f;
                t.OcularToEcholocation = -0.15f;
                t.StatureToMetabolism = 0.25f;
                t.NervousSpeedToEndurance = -0.75f; // Fast twitch burst heavily drains long-term caloric stamina
                break;
        }
        return t;
    }

    public static PleiotropicCouplingTensor Mutate(in PleiotropicCouplingTensor parent, float driftRate, ulong rngSeed)
    {
        var t = parent;
        var rng = new Random((int)(rngSeed & 0x7FFFFFFF));

        // Jitter coupling matrix elements
        t.C00 = Math.Clamp(t.C00 + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, 0.1f, 2.5f);
        t.C01 = Math.Clamp(t.C01 + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);
        t.C02 = Math.Clamp(t.C02 + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);
        t.C03 = Math.Clamp(t.C03 + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);

        t.C11 = Math.Clamp(t.C11 + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, 0.1f, 2.5f);
        t.C12 = Math.Clamp(t.C12 + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);
        t.C13 = Math.Clamp(t.C13 + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);

        t.C22 = Math.Clamp(t.C22 + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, 0.1f, 2.5f);
        t.C23 = Math.Clamp(t.C23 + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);

        t.C33 = Math.Clamp(t.C33 + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, 0.1f, 2.5f);

        // Jitter secondary cross-system couplings
        t.GripToBoneDensity = Math.Clamp(t.GripToBoneDensity + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);
        t.BoneDensityToLungVolume = Math.Clamp(t.BoneDensityToLungVolume + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);
        t.KeratinArmorToAgility = Math.Clamp(t.KeratinArmorToAgility + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);
        t.OcularToEcholocation = Math.Clamp(t.OcularToEcholocation + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);
        t.StatureToMetabolism = Math.Clamp(t.StatureToMetabolism + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);
        t.NervousSpeedToEndurance = Math.Clamp(t.NervousSpeedToEndurance + ((float)rng.NextDouble() * 2.0f - 1.0f) * driftRate, -1.5f, 1.5f);

        return t;
    }

    /// <summary>
    /// Evaluates dynamic pleiotropic pull forces across 4 trait dimensions given deviations from baseline.
    /// F_i = sum_j C_ij * delta_j
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void EvaluateCouplingPulls(
        float d0, float d1, float d2, float d3,
        out float pull0, out float pull1, out float pull2, out float pull3)
    {
        // Matrix multiplication with symmetric 4x4 tensor:
        pull0 = C00 * d0 + C01 * d1 + C02 * d2 + C03 * d3;
        pull1 = C01 * d0 + C11 * d1 + C12 * d2 + C13 * d3;
        pull2 = C02 * d0 + C12 * d1 + C22 * d2 + C23 * d3;
        pull3 = C03 * d0 + C13 * d1 + C23 * d2 + C33 * d3;
    }

    /// <summary>
    /// Returns the normalized overall pleiotropic rigidity metric K in [0.0, 1.0].
    /// High K signifies rigid morphological canalization; low K signifies plastic phenotypic flexibility.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float GetRigidityScalar()
    {
        float trace = C00 + C11 + C22 + C33;
        return Math.Clamp(trace / 8.0f, 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Equals(PleiotropicCouplingTensor other)
    {
        return C00.Equals(other.C00) && C01.Equals(other.C01) && C02.Equals(other.C02) && C03.Equals(other.C03) &&
               C11.Equals(other.C11) && C12.Equals(other.C12) && C13.Equals(other.C13) &&
               C22.Equals(other.C22) && C23.Equals(other.C23) &&
               C33.Equals(other.C33) &&
               GripToBoneDensity.Equals(other.GripToBoneDensity) &&
               BoneDensityToLungVolume.Equals(other.BoneDensityToLungVolume) &&
               KeratinArmorToAgility.Equals(other.KeratinArmorToAgility) &&
               OcularToEcholocation.Equals(other.OcularToEcholocation) &&
               StatureToMetabolism.Equals(other.StatureToMetabolism) &&
               NervousSpeedToEndurance.Equals(other.NervousSpeedToEndurance);
    }

    public override readonly bool Equals(object? obj) => obj is PleiotropicCouplingTensor other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(C00); hash.Add(C01); hash.Add(C11); hash.Add(C22); hash.Add(C33);
        hash.Add(GripToBoneDensity); hash.Add(OcularToEcholocation);
        return hash.ToHashCode();
    }
}
