using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.HypergraphGenetics;

/// <summary>
/// Unmanaged 32-byte atavistic genome state storing dormant ancestral non-coding heterochromatin loci.
/// Under chronic environmental stress, radiation bombardment, or epigenetic histone remodeling,
/// suppressed ancestral phenotypes reactivate, causing atavistic throwback resurgence.
/// Strictly unmanaged struct, Pack = 4, 0 GC allocation (Law I & Law V).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AtavisticGenomeState : IEquatable<AtavisticGenomeState>
{
    // Primordial Ancestral Traits (16 bytes = 4 floats)
    public float AncestralBoneDensity;        // Heavy primordial skeletal structure
    public float AncestralGripStrength;       // Primordial quadrupedal climbing talon leverage
    public float AncestralOcularAcuity;       // Primordial surface vision or deep ocular pit
    public float AncestralMetabolicRate;      // Primitive low-burn reptilian / troglobitic basal rate

    // Ancestral Morphological Features & Dynamics (16 bytes)
    public MorphologicalFlags AncestralMorphology; // 4 bytes: Dormant ancestral topological branching
    public float ResurgenceThreshold;              // 4 bytes: Chronic stress required to break silencing (0.4 to 0.9)
    public float ExpressionIntensity;             // 4 bytes: Real-time atavistic phenotypic penetrance (0.0 to 1.0)
    public SpeciesArchetype AncestralArchetype;    // 1 byte: Primordial lineage origin
    private readonly byte _pad0;                  // 1 byte
    private readonly byte _pad1;                  // 1 byte
    private readonly byte _pad2;                  // 1 byte

    // Total size: 16 + 4 + 4 + 4 + 1 + 3 = 32 bytes. Exactly 32 bytes!

    public static AtavisticGenomeState CreateForSpecies(SpeciesArchetype species)
    {
        var s = new AtavisticGenomeState
        {
            AncestralArchetype = species,
            ResurgenceThreshold = 0.65f,
            ExpressionIntensity = 0.0f
        };

        switch (species)
        {
            case SpeciesArchetype.Troglodyte:
                // Troglodytes carry ancestral subterranean crawler traits: 6-digit grasping claws and heavy scutes
                s.AncestralBoneDensity = 2.4f;
                s.AncestralGripStrength = 2.8f;
                s.AncestralOcularAcuity = 0.05f; // Ancestors were completely blind
                s.AncestralMetabolicRate = 0.65f;
                s.AncestralMorphology = MorphologicalFlags.PrehensileClimbingDigits |
                                        MorphologicalFlags.SupernumeraryJointSegments |
                                        MorphologicalFlags.AtrophiedBlindOcularPits |
                                        MorphologicalFlags.SubterraneanChitinousCarapace;
                break;

            case SpeciesArchetype.Dwarf:
                // Dwarves carry primordial cavern-delver traits: dense rock-resistant skin and subterranean torpor
                s.AncestralBoneDensity = 2.8f;
                s.AncestralGripStrength = 1.6f;
                s.AncestralOcularAcuity = 0.60f;
                s.AncestralMetabolicRate = 0.90f;
                s.AncestralMorphology = MorphologicalFlags.SubterraneanChitinousCarapace |
                                        MorphologicalFlags.DoubleBarreledThorax |
                                        MorphologicalFlags.AnoxicMetabolicDepression;
                break;

            case SpeciesArchetype.SubterraneanLizard:
                // Lizards carry ancient archosaurian sprag gait and infrared pits
                s.AncestralBoneDensity = 1.9f;
                s.AncestralGripStrength = 2.2f;
                s.AncestralOcularAcuity = 0.20f;
                s.AncestralMetabolicRate = 0.40f;
                s.AncestralMorphology = MorphologicalFlags.DigitigradeSpragLimb |
                                        MorphologicalFlags.InfraredPitReceptors |
                                        MorphologicalFlags.SubterraneanChitinousCarapace;
                break;

            default:
                s.AncestralBoneDensity = 1.2f;
                s.AncestralGripStrength = 1.0f;
                s.AncestralOcularAcuity = 1.0f;
                s.AncestralMetabolicRate = 1.0f;
                s.AncestralMorphology = MorphologicalFlags.None;
                break;
        }

        return s;
    }

    /// <summary>
    /// Evaluates atavistic heterochromatin unlocking against current epigenetic stress profile.
    /// When chronic stress or radiation crosses threshold, dormant ancestral genes penetrance rises.
    /// </summary>
    public void EvaluateAtavisticResurgence(in EpigeneticState epigenetics, ref MultiSpeciesGenome genome)
    {
        // Stress triggers: chronic stress or severe radiation dose (> 35 Gy)
        float effectiveStress = MathF.Max(epigenetics.ChronicStressIndex, epigenetics.RadiationDoseGray / 50.0f);

        if (effectiveStress > ResurgenceThreshold)
        {
            // Sigmoidal penetrance equation: 1 / (1 + exp(-k * (stress - thresh)))
            float delta = effectiveStress - ResurgenceThreshold;
            ExpressionIntensity = Math.Clamp(delta / (1.0f - ResurgenceThreshold), 0.0f, 1.0f);

            // 1. Unlocked ancestral morphological flags break into current genome
            genome.Morphology |= AncestralMorphology;

            // 2. Continuous phenotypic blending: traits shift towards ancestral phenotype proportionally to penetrance
            float blend = ExpressionIntensity * 0.45f;
            genome.BoneDensity = genome.BoneDensity * (1.0f - blend) + AncestralBoneDensity * blend;
            genome.PrehensileGripStrength = genome.PrehensileGripStrength * (1.0f - blend) + AncestralGripStrength * blend;
            genome.OcularAcuity = genome.OcularAcuity * (1.0f - blend) + AncestralOcularAcuity * blend;
            genome.MetabolicRate = genome.MetabolicRate * (1.0f - blend) + AncestralMetabolicRate * blend;
        }
        else
        {
            // Resurgence decays slowly when stress is relieved (dormant heterochromatin re-condenses)
            ExpressionIntensity = MathF.Max(0.0f, ExpressionIntensity - 0.05f);
        }
    }

    public bool Equals(AtavisticGenomeState other)
    {
        return MathF.Abs(AncestralBoneDensity - other.AncestralBoneDensity) < 0.001f &&
               MathF.Abs(AncestralGripStrength - other.AncestralGripStrength) < 0.001f &&
               MathF.Abs(AncestralOcularAcuity - other.AncestralOcularAcuity) < 0.001f &&
               AncestralMorphology == other.AncestralMorphology &&
               MathF.Abs(ResurgenceThreshold - other.ResurgenceThreshold) < 0.001f &&
               MathF.Abs(ExpressionIntensity - other.ExpressionIntensity) < 0.001f &&
               AncestralArchetype == other.AncestralArchetype;
    }

    public override bool Equals(object? obj) => obj is AtavisticGenomeState other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(AncestralBoneDensity, AncestralMorphology, ResurgenceThreshold, ExpressionIntensity);
}
