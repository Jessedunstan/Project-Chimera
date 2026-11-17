using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.HypergraphGenetics;

/// <summary>
/// Unmanaged 64-byte multi-species evolvable hypergraph genome.
/// Supports arbitrary species manifolds, continuous pleiotropic coupling tensors,
/// environmental mutagen integration (ionizing radiation & heavy silt),
/// and discrete morphological phase bifurcations.
/// Strictly 64 bytes (Pack = 4), 0 GC allocation, pure C# (Law I, Law V, Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MultiSpeciesGenome : IEquatable<MultiSpeciesGenome>
{
    // Morphological & Biomechanical Continuous Sliders (16 bytes = 4 floats)
    public float BoneDensity;           // Skeletal mass and fracture toughness (0.2 to 3.0)
    public float Stature;               // Height / length leverage (0.4 to 2.5)
    public float MuscleFastTwitchRatio; // Explosive power vs sustained aerobic efficiency (0.0 to 1.0)
    public float OcularAcuity;          // Photoreceptor density: > 1.2 high light, < 0.2 blind pit organ (0.0 to 2.0)

    // Metabolic & Homeostatic Continuous Sliders (16 bytes = 4 floats)
    public float MetabolicRate;         // Caloric burn per 60Hz tick (0.3 to 3.0)
    public float CaloricEfficiency;     // Mechanical work done per calorie (0.5 to 2.5)
    public float ThermalToleranceWidth; // Temperature comfort span in Kelvin (20K to 150K)
    public float KeratinPlateThickness;// Integument armor / scute depth in mm (0.0 to 25.0mm)

    // Neuro-Sensory & Specialized Organ Sliders (8 bytes = 2 floats)
    public float SensoryPitOrganSensitivity; // Thermal / micro-seismic acoustic sensitivity (0.0 to 2.0)
    public float PrehensileGripStrength;     // Climbing talon & friction anchor multiplier (0.1 to 3.0)

    // Discrete Phase Transitions & Lineage State (24 bytes = 4 + 4 + 1 + 1 + 2 + 4 + 8)
    public MorphologicalFlags Morphology;   // 4 bytes: Discrete topological branching flags (Hox triggers)
    public float MutationRate;              // 4 bytes: Base meiosis mutation variance (0.005 to 0.35)
    public SpeciesArchetype Species;        // 1 byte: Core species manifold
    public byte SubSpeciesBranchId;         // 1 byte: Speciation branch index when divergent
    public ushort GenerationIndex;          // 2 bytes: Lineage generation count
    public uint PackedLineageData;          // 4 bytes: Bits 0..5: Rigidity, Bits 6..9: OffspringCount, Bits 10..15: SexPropensity, Bits 16..31: MutagenExposureRecord
    public ulong LineageHash;               // 8 bytes: Deterministic ancestry fingerprint

    // Total struct size: 16 + 16 + 8 + 24 = 64 bytes. Exactly 64 bytes!
    // Morphology(4) + MutationRate(4) + Species(1) + SubSpeciesBranchId(1) + GenerationIndex(2) + PackedLineageData(4) + LineageHash(8) = 24 bytes.
    // 44 + 24 = 68 bytes.
    // If we want exactly 64 bytes:
    // Let's pack GenerationIndex (16 bits) and OffspringCount (4 bits) and FemalePropensity (6 bits) into PackedLineageData!
    // Or reduce 1 float:
    // 10 floats (40 bytes):
    // BoneDensity, Stature, MuscleFastTwitchRatio, OcularAcuity
    // MetabolicRate, CaloricEfficiency, ThermalToleranceWidth, KeratinPlateThickness
    // SensoryPitOrganSensitivity, PrehensileGripStrength
    // LungThoracicVolume can be coupled or packed!
    // Or let's see: 10 floats = 40 bytes.
    // Morphology: 4 bytes.
    // MutationRate: 4 bytes.
    // Species (1 byte), SubSpeciesBranchId (1 byte), GenerationIndex (2 bytes) = 4 bytes.
    // PackedLineageData: 4 bytes.
    // LineageHash: 8 bytes.
    // 40 + 4 + 4 + 4 + 4 + 8 = 64 bytes! EXACTLY 64 BYTES!

    public float PleiotropicCouplingRigidity
    {
        readonly get => (PackedLineageData & 0x3F) / 63.0f;
        set => PackedLineageData = (PackedLineageData & ~0x3Fu) | ((uint)Math.Clamp((int)(value * 63.0f), 0, 63) & 0x3Fu);
    }

    public uint OffspringCount
    {
        readonly get => (PackedLineageData >> 6) & 0x0F;
        set => PackedLineageData = (PackedLineageData & ~(0x0Fu << 6)) | ((value & 0x0Fu) << 6);
    }

    public float FemaleOffspringPropensity
    {
        readonly get => ((PackedLineageData >> 10) & 0x3F) / 63.0f;
        set => PackedLineageData = (PackedLineageData & ~(0x3Fu << 10)) | ((uint)Math.Clamp((int)(value * 63.0f), 0, 63) << 10);
    }

    public float AccumulatedRadiationDose
    {
        readonly get => ((PackedLineageData >> 16) & 0xFFFF) / 65535.0f * 100.0f; // 0 to 100 Gray
        set
        {
            uint quant = (uint)Math.Clamp((int)(value / 100.0f * 65535.0f), 0, 65535);
            PackedLineageData = (PackedLineageData & ~(0xFFFFu << 16)) | (quant << 16);
        }
    }

    public static MultiSpeciesGenome CreateDefault(SpeciesArchetype species, ulong lineageSeed = 1337UL)
    {
        var g = new MultiSpeciesGenome
        {
            Species = species,
            SubSpeciesBranchId = 0,
            GenerationIndex = 0,
            LineageHash = lineageSeed,
            PackedLineageData = 0,
            Morphology = MorphologicalFlags.None
        };

        switch (species)
        {
            case SpeciesArchetype.Dwarf:
                g.BoneDensity = 1.40f;
                g.Stature = 0.85f;
                g.MuscleFastTwitchRatio = 0.40f;
                g.OcularAcuity = 0.80f;
                g.MetabolicRate = 1.0f;
                g.CaloricEfficiency = 1.20f;
                g.ThermalToleranceWidth = 60.0f;
                g.KeratinPlateThickness = 1.0f;
                g.SensoryPitOrganSensitivity = 0.40f;
                g.PrehensileGripStrength = 1.30f;
                g.MutationRate = 0.04f;
                g.PleiotropicCouplingRigidity = 0.85f;
                g.FemaleOffspringPropensity = 0.45f;
                break;

            case SpeciesArchetype.Troglodyte:
                g.BoneDensity = 1.10f;
                g.Stature = 1.10f;
                g.MuscleFastTwitchRatio = 0.70f;
                g.OcularAcuity = 0.15f; // Highly degraded eyes
                g.MetabolicRate = 1.25f;
                g.CaloricEfficiency = 1.10f;
                g.ThermalToleranceWidth = 45.0f;
                g.KeratinPlateThickness = 2.5f;
                g.SensoryPitOrganSensitivity = 1.60f; // High acoustic / seismic sensitivity
                g.PrehensileGripStrength = 1.95f;    // Extreme climbing claws
                g.MutationRate = 0.07f;
                g.PleiotropicCouplingRigidity = 0.90f;
                g.FemaleOffspringPropensity = 0.50f;
                g.Morphology |= MorphologicalFlags.PrehensileClimbingDigits | MorphologicalFlags.VibrissalCrustaceanSensors;
                break;

            case SpeciesArchetype.SubterraneanLizard:
                g.BoneDensity = 1.60f;
                g.Stature = 0.70f;
                g.MuscleFastTwitchRatio = 0.85f;
                g.OcularAcuity = 0.30f;
                g.MetabolicRate = 0.60f; // Ectothermic low metabolic base
                g.CaloricEfficiency = 1.80f;
                g.ThermalToleranceWidth = 35.0f;
                g.KeratinPlateThickness = 12.0f; // Heavy scute armor
                g.SensoryPitOrganSensitivity = 1.75f; // Thermal pit organ
                g.PrehensileGripStrength = 1.40f;
                g.MutationRate = 0.06f;
                g.PleiotropicCouplingRigidity = 0.80f;
                g.FemaleOffspringPropensity = 0.50f;
                g.Morphology |= MorphologicalFlags.InfraredPitReceptors | MorphologicalFlags.SubterraneanChitinousCarapace;
                break;

            case SpeciesArchetype.Human:
                g.BoneDensity = 1.0f;
                g.Stature = 1.0f;
                g.MuscleFastTwitchRatio = 0.50f;
                g.OcularAcuity = 1.0f;
                g.MetabolicRate = 1.0f;
                g.CaloricEfficiency = 1.0f;
                g.ThermalToleranceWidth = 45.0f;
                g.KeratinPlateThickness = 0.2f;
                g.SensoryPitOrganSensitivity = 0.10f;
                g.PrehensileGripStrength = 1.0f;
                g.MutationRate = 0.05f;
                g.PleiotropicCouplingRigidity = 0.65f;
                g.FemaleOffspringPropensity = 0.50f;
                break;

            case SpeciesArchetype.Elf:
                g.BoneDensity = 0.75f;
                g.Stature = 1.25f;
                g.MuscleFastTwitchRatio = 0.65f;
                g.OcularAcuity = 1.80f; // Exceptional vision
                g.MetabolicRate = 0.85f;
                g.CaloricEfficiency = 1.30f;
                g.ThermalToleranceWidth = 55.0f;
                g.KeratinPlateThickness = 0.1f;
                g.SensoryPitOrganSensitivity = 0.80f;
                g.PrehensileGripStrength = 0.85f;
                g.MutationRate = 0.02f; // Low mutation rate / stable genome
                g.PleiotropicCouplingRigidity = 0.75f;
                g.FemaleOffspringPropensity = 0.55f;
                g.Morphology |= MorphologicalFlags.HypertrophicAuditoryConchs;
                break;
        }

        EvaluateMorphologicalPhaseTransitions(ref g);
        return g;
    }

    /// <summary>
    /// Non-linear Hill equation bifurcation curve: f(x) = x^n / (x_0^n + x^n).
    /// Creates sharp, bistable phenotypic switches when biometric sliders cross critical thresholds.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EvaluateHillBifurcation(float x, float x0, float hillCoefficient = 4.0f)
    {
        if (x <= 0.001f) return false;
        float xPow = MathF.Pow(x, hillCoefficient);
        float x0Pow = MathF.Pow(x0, hillCoefficient);
        float activation = xPow / (x0Pow + xPow);
        return activation > 0.50f;
    }

    /// <summary>
    /// Evaluates continuous sliders against non-linear Hox bifurcation thresholds,
    /// setting or clearing discrete morphological flags (Phase Transitions).
    /// </summary>
    public static void EvaluateMorphologicalPhaseTransitions(ref MultiSpeciesGenome g)
    {
        var defaultEpigenetics = EpigeneticState.CreateDefault();
        EvaluateMorphologicalPhaseTransitions(ref g, in defaultEpigenetics);
    }

    /// <summary>
    /// Evaluates continuous sliders and epigenetic state against non-linear Hox bifurcation curves,
    /// setting or clearing discrete morphological flags with epigenetic modulation.
    /// </summary>
    public static void EvaluateMorphologicalPhaseTransitions(ref MultiSpeciesGenome g, in EpigeneticState epigenetics)
    {
        // Epigenetic modulation: methylation silences expression; acetylation enhances euchromatic expression
        bool ocularRepressed = (epigenetics.MethylationMask & 0x01) != 0;
        bool chitinPromoted = (epigenetics.HistoneAcetylationMask & 0x02) != 0;

        float effectiveOcular = ocularRepressed ? g.OcularAcuity * 0.5f : g.OcularAcuity;
        float effectiveKeratin = chitinPromoted ? g.KeratinPlateThickness * 1.35f : g.KeratinPlateThickness;

        // 1. Blind ocular pits: When ocular acuity drops below 0.20
        if (effectiveOcular < 0.20f)
            g.Morphology |= MorphologicalFlags.AtrophiedBlindOcularPits;
        else
            g.Morphology &= ~MorphologicalFlags.AtrophiedBlindOcularPits;

        // 2. Prehensile climbing digits: Hill bifurcation at x0 = 1.80f
        if (EvaluateHillBifurcation(g.PrehensileGripStrength, 1.80f))
            g.Morphology |= MorphologicalFlags.PrehensileClimbingDigits;
        else
            g.Morphology &= ~MorphologicalFlags.PrehensileClimbingDigits;

        // 3. Supernumerary joint segments (Digit Duplication): Grip > 2.20 and Stature > 1.15
        if ((g.PrehensileGripStrength > 2.20f && g.Stature > 1.15f) || epigenetics.RadiationDoseGray > 25.0f)
            g.Morphology |= MorphologicalFlags.SupernumeraryJointSegments;
        else
            g.Morphology &= ~MorphologicalFlags.SupernumeraryJointSegments;

        // 4. Subterranean Chitinous Carapace: Keratin plate thickness Hill bifurcation at x0 = 8.0mm
        if (EvaluateHillBifurcation(effectiveKeratin, 8.0f))
            g.Morphology |= MorphologicalFlags.SubterraneanChitinousCarapace;
        else
            g.Morphology &= ~MorphologicalFlags.SubterraneanChitinousCarapace;

        // 5. Infrared Pit Receptors: Sensory pit organ > 1.40 and Ocular Acuity < 0.50
        if (g.SensoryPitOrganSensitivity > 1.40f && effectiveOcular < 0.50f)
            g.Morphology |= MorphologicalFlags.InfraredPitReceptors;
        else
            g.Morphology &= ~MorphologicalFlags.InfraredPitReceptors;

        // 6. Hypertrophic Auditory Conchs: Sensory pit > 1.10 and Ocular > 1.20 (Elf/Hybrid echo-scouts)
        if (g.SensoryPitOrganSensitivity > 1.10f && effectiveOcular > 1.20f)
            g.Morphology |= MorphologicalFlags.HypertrophicAuditoryConchs;

        // 7. Vibrissal Crustacean Sensors: Sensory pit > 1.50
        if (EvaluateHillBifurcation(g.SensoryPitOrganSensitivity, 1.50f))
            g.Morphology |= MorphologicalFlags.VibrissalCrustaceanSensors;
        else
            g.Morphology &= ~MorphologicalFlags.VibrissalCrustaceanSensors;

        // 8. Bioluminescent Dermal Glands: Fungal spore exposure > 0.45 and dark cavern living
        if (epigenetics.SporeToxicityLevel > 0.45f && effectiveOcular < 0.40f)
            g.Morphology |= MorphologicalFlags.BioluminescentDermalGland;

        // 9. Radioresistant Guanine Glands: Triggered when accumulated radiation dose exceeds 20.0 Gray
        if (g.AccumulatedRadiationDose > 20.0f || epigenetics.RadiationDoseGray > 15.0f)
            g.Morphology |= MorphologicalFlags.RadioresistantGuanineGlands;

        // 10. Insulative Subcutaneous Lipid: Thermal tolerance width > 80.0K or thermal stress > 30K
        if (g.ThermalToleranceWidth > 80.0f || MathF.Abs(epigenetics.ThermalStressDeltaK) > 30.0f)
            g.Morphology |= MorphologicalFlags.InsulativeSubcutaneousLipid;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong NextPrng(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float NextFloat01(ref ulong state)
    {
        return (NextPrng(ref state) >> 40) * (1.0f / 16777216.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float NextGaussian(ref ulong state, float mean, float stdDev)
    {
        float u1 = MathF.Max(1e-6f, NextFloat01(ref state));
        float u2 = NextFloat01(ref state);
        float randStdNormal = MathF.Sqrt(-2.0f * MathF.Log(u1)) * MathF.Cos(2.0f * MathF.PI * u2);
        return mean + stdDev * randStdNormal;
    }

    /// <summary>
    /// Recombines two genomes under environmental catalyst fields (radiation Φ_rad and heavy mutagenic silt).
    /// Pure deterministic meiosis with pleiotropic stiffness tension and non-linear bifurcation checking.
    /// </summary>
    public static MultiSpeciesGenome Recombine(
        in MultiSpeciesGenome parentA,
        in MultiSpeciesGenome parentB,
        ulong stepSeed,
        float ambientRadiationGray = 0.0f,
        float mutagenicSiltDensity = 0.0f,
        float ambientTemperatureKelvin = 293.15f)
    {
        ushort childGen = (ushort)(Math.Max(parentA.GenerationIndex, parentB.GenerationIndex) + 1);

        // Environmental radiation catalyst: Ionizing radiation (Pitchblende / Uranium voxels)
        // scales mutation variance exponentially: σ_mut = σ_base * (1.0 + 3.5 * Φ_rad)
        float radFactor = 1.0f + (3.5f * MathF.Min(10.0f, ambientRadiationGray));
        float siltFactor = 1.0f + (1.8f * Math.Clamp(mutagenicSiltDensity, 0.0f, 1.0f));
        float effectiveMutVariance = Math.Clamp(
            (parentA.MutationRate + parentB.MutationRate) * 0.5f * radFactor * siltFactor,
            0.005f, 0.45f);

        ulong prng = (parentA.LineageHash * 6364136223846793005UL)
                   ^ (parentB.LineageHash * 1442695040888963407UL)
                   ^ stepSeed;

        float Blend(float a, float b, float min, float max)
        {
            float alpha = NextFloat01(ref prng);
            float baseVal = (alpha * a) + ((1.0f - alpha) * b);
            float delta = NextGaussian(ref prng, 0.0f, effectiveMutVariance * (max - min) * 0.25f);
            return Math.Clamp(baseVal + delta, min, max);
        }

        // Inherit species from dominant parent or hybridize
        SpeciesArchetype childSpecies = NextFloat01(ref prng) < 0.5f ? parentA.Species : parentB.Species;
        byte subBranch = (byte)Math.Max(parentA.SubSpeciesBranchId, parentB.SubSpeciesBranchId);

        var tensor = PleiotropicCouplingTensor.CreateForSpecies(childSpecies);

        float bone = Blend(parentA.BoneDensity, parentB.BoneDensity, 0.2f, 3.0f);
        float stature = Blend(parentA.Stature, parentB.Stature, 0.4f, 2.5f);
        float fastTwitch = Blend(parentA.MuscleFastTwitchRatio, parentB.MuscleFastTwitchRatio, 0.0f, 1.0f);
        float ocular = Blend(parentA.OcularAcuity, parentB.OcularAcuity, 0.0f, 2.0f);

        float metabolic = Blend(parentA.MetabolicRate, parentB.MetabolicRate, 0.3f, 3.0f);
        float efficiency = Blend(parentA.CaloricEfficiency, parentB.CaloricEfficiency, 0.5f, 2.5f);
        float thermal = Blend(parentA.ThermalToleranceWidth, parentB.ThermalToleranceWidth, 20.0f, 150.0f);
        float keratin = Blend(parentA.KeratinPlateThickness, parentB.KeratinPlateThickness, 0.0f, 25.0f);

        float sensoryPit = Blend(parentA.SensoryPitOrganSensitivity, parentB.SensoryPitOrganSensitivity, 0.0f, 2.0f);
        float grip = Blend(parentA.PrehensileGripStrength, parentB.PrehensileGripStrength, 0.1f, 3.0f);

        float couplingRigidity = Blend(parentA.PleiotropicCouplingRigidity, parentB.PleiotropicCouplingRigidity, 0.0f, 1.0f);
        float femalePropensity = Blend(parentA.FemaleOffspringPropensity, parentB.FemaleOffspringPropensity, 0.05f, 0.95f);
        float childMutBase = Blend(parentA.MutationRate, parentB.MutationRate, 0.01f, 0.25f);

        // Apply Pleiotropic Stiffness Tensor Coupling:
        // Moving one trait exerts elastic tension on coupled manifold traits
        float gripDelta = grip - 1.0f;
        bone += gripDelta * tensor.GripToBoneDensity * couplingRigidity * 0.4f;

        float ocularDelta = ocular - 1.0f;
        sensoryPit += (-ocularDelta) * (-tensor.OcularToEcholocation) * couplingRigidity * 0.5f;

        float keratinDelta = keratin / 10.0f;
        grip += (-keratinDelta) * (-tensor.KeratinArmorToAgility) * couplingRigidity * 0.3f;

        float statureDelta = stature - 1.0f;
        metabolic += statureDelta * tensor.StatureToMetabolism * couplingRigidity * 0.3f;

        // Cold ambient adaptation epigenetic shift
        if (ambientTemperatureKelvin < 275.0f)
        {
            float chill = (275.0f - ambientTemperatureKelvin) / 50.0f;
            thermal += chill * 20.0f;
        }

        // Mutation rate can evolve upward under high radiation (genomic hypermutability)
        if (ambientRadiationGray > 1.0f)
        {
            childMutBase = Math.Clamp(childMutBase + (ambientRadiationGray * 0.01f), 0.01f, 0.30f);
        }

        float totalDose = Math.Clamp(
            (parentA.AccumulatedRadiationDose + parentB.AccumulatedRadiationDose) * 0.5f + ambientRadiationGray,
            0.0f, 100.0f);

        ulong childHash = NextPrng(ref prng);

        var child = new MultiSpeciesGenome
        {
            Species = childSpecies,
            SubSpeciesBranchId = subBranch,
            GenerationIndex = childGen,
            LineageHash = childHash,
            PackedLineageData = 0,

            BoneDensity = Math.Clamp(bone, 0.2f, 3.0f),
            Stature = Math.Clamp(stature, 0.4f, 2.5f),
            MuscleFastTwitchRatio = Math.Clamp(fastTwitch, 0.0f, 1.0f),
            OcularAcuity = Math.Clamp(ocular, 0.0f, 2.0f),

            MetabolicRate = Math.Clamp(metabolic, 0.3f, 3.0f),
            CaloricEfficiency = Math.Clamp(efficiency, 0.5f, 2.5f),
            ThermalToleranceWidth = Math.Clamp(thermal, 20.0f, 150.0f),
            KeratinPlateThickness = Math.Clamp(keratin, 0.0f, 25.0f),

            SensoryPitOrganSensitivity = Math.Clamp(sensoryPit, 0.0f, 2.0f),
            PrehensileGripStrength = Math.Clamp(grip, 0.1f, 3.0f),

            MutationRate = Math.Clamp(childMutBase, 0.005f, 0.35f),
            Morphology = MorphologicalFlags.None
        };

        child.PleiotropicCouplingRigidity = Math.Clamp(couplingRigidity, 0.0f, 1.0f);
        child.FemaleOffspringPropensity = Math.Clamp(femalePropensity, 0.05f, 0.95f);
        child.OffspringCount = 0;
        child.AccumulatedRadiationDose = totalDose;

        // Check if morphological divergence constitutes a new subspecies branch
        EvaluateMorphologicalPhaseTransitions(ref child);

        if ((child.Morphology & (MorphologicalFlags.AtrophiedBlindOcularPits | MorphologicalFlags.PrehensileClimbingDigits))
            == (MorphologicalFlags.AtrophiedBlindOcularPits | MorphologicalFlags.PrehensileClimbingDigits)
            && child.Species == SpeciesArchetype.Dwarf)
        {
            // Diverged subterranean proto-troglodyte branch!
            child.SubSpeciesBranchId = (byte)Math.Max(1, subBranch + 1);
        }

        return child;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Equals(MultiSpeciesGenome other)
    {
        return LineageHash == other.LineageHash &&
               PackedLineageData == other.PackedLineageData &&
               Species == other.Species &&
               SubSpeciesBranchId == other.SubSpeciesBranchId &&
               GenerationIndex == other.GenerationIndex &&
               Morphology == other.Morphology &&
               BoneDensity.Equals(other.BoneDensity) &&
               Stature.Equals(other.Stature);
    }

    public override readonly bool Equals(object? obj) => obj is MultiSpeciesGenome other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(LineageHash, PackedLineageData, Species, Morphology);
}
