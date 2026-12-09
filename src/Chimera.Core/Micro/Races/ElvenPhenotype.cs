using System;
using System.Runtime.CompilerServices;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Micro.Races;

/// <summary>
/// Expressed traits of one elf. Every value is a slider value (<c>SliderId.Elven*</c>) modulated by the
/// individual's genome, or a quantity computed from those values with a physical law. No trait is a literal.
/// Pure value struct, zero heap allocations.
/// </summary>
public readonly struct ElvenPhenotype
{
    /// <summary>Standard gravity (SI constant), m/s^2.</summary>
    public const float StandardGravity = 9.80665f;

    /// <summary>Kleiber's law: mass-specific metabolic rate scales with body mass to the power -1/4.</summary>
    public const float KleiberSpecificExponent = -0.25f;

    /// <summary>Standing height, m. <c>ElvenStature</c> x (1 + stature gene).</summary>
    public float StatureM { get; }

    /// <summary>Leg length, m. Stature x <c>ElvenLegLengthRatio</c> x (1 + leg gene).</summary>
    public float LegLengthM { get; }

    /// <summary>Body mass, kg. Quetelet allometry: body mass index x stature squared.</summary>
    public float MassKg { get; }

    /// <summary>Walking speed, m/s. Froude gait law: sqrt(Froude number x g x leg length).</summary>
    public float WalkSpeedMps { get; }

    /// <summary>Grip force, N. <c>ElvenGripStrength</c> scaled by muscle cross-section (stature ratio squared).</summary>
    public float GripForceN { get; }

    /// <summary>Climbing speed, m/s. Walk speed x the share of grip force that is not needed to hold body weight.</summary>
    public float ClimbSpeedMps { get; }

    public float LifespanYears { get; }

    /// <summary>[0..1] how strongly living wood and leaves around the elf count as comfort.</summary>
    public float CanopyAffinity01 { get; }

    /// <summary>[0..1] how strongly sky access counts as comfort.</summary>
    public float SkyNeed01 { get; }

    /// <summary>[0..1] share of attention the elf gives to the state of the trees.</summary>
    public float Vigilance01 { get; }

    /// <summary>Grief per unit of lost tree health.</summary>
    public float GriefSensitivity { get; }

    /// <summary>Living-wood voxels this elf grows per second while it sings.</summary>
    public float SongShapingVoxelsPerSecond { get; }

    /// <summary>Distance from home this elf goes to forage, m. Slider range scaled by leg length.</summary>
    public float ForageRangeM { get; }

    /// <summary>Hunger rate multiplier from Kleiber's law, relative to an elf of slider-mean mass (1 = mean).</summary>
    public float MetabolicPaceScale { get; }

    /// <summary>Whole voxels of free height the elf needs to stand (ceiling of stature in voxel units).</summary>
    public int HeadroomVoxels { get; }

    private ElvenPhenotype(
        float statureM,
        float legLengthM,
        float massKg,
        float walkSpeedMps,
        float gripForceN,
        float climbSpeedMps,
        float lifespanYears,
        float canopyAffinity01,
        float skyNeed01,
        float vigilance01,
        float griefSensitivity,
        float songShapingVoxelsPerSecond,
        float forageRangeM,
        float metabolicPaceScale,
        int headroomVoxels)
    {
        StatureM = statureM;
        LegLengthM = legLengthM;
        MassKg = massKg;
        WalkSpeedMps = walkSpeedMps;
        GripForceN = gripForceN;
        ClimbSpeedMps = climbSpeedMps;
        LifespanYears = lifespanYears;
        CanopyAffinity01 = canopyAffinity01;
        SkyNeed01 = skyNeed01;
        Vigilance01 = vigilance01;
        GriefSensitivity = griefSensitivity;
        SongShapingVoxelsPerSecond = songShapingVoxelsPerSecond;
        ForageRangeM = forageRangeM;
        MetabolicPaceScale = metabolicPaceScale;
        HeadroomVoxels = headroomVoxels;
    }

    /// <summary>
    /// Builds the phenotype of a founder elf: slider values modulated by deterministic per-individual noise
    /// from <paramref name="lineageSeed"/> (noise width = <c>ElvenTraitVariation</c>).
    /// </summary>
    public static ElvenPhenotype FromParameterBank(ContinuousParameterBank bank, ulong lineageSeed)
    {
        ArgumentNullException.ThrowIfNull(bank);
        ElvenGenome genome = ElvenGenome.CreateFounder(lineageSeed, bank.GetSliderValue(SliderId.ElvenTraitVariation));
        return FromGenome(bank, in genome);
    }

    /// <summary>Expresses a genome against the current slider values.</summary>
    public static ElvenPhenotype FromGenome(ContinuousParameterBank bank, in ElvenGenome genome)
    {
        ArgumentNullException.ThrowIfNull(bank);

        float meanStature = bank.GetSliderValue(SliderId.ElvenStature);
        float meanBmi = bank.GetSliderValue(SliderId.ElvenBodyMassIndex);
        float meanLegRatio = bank.GetSliderValue(SliderId.ElvenLegLengthRatio);
        float froude = bank.GetSliderValue(SliderId.ElvenStrideFroude);

        float stature = Express(SliderId.ElvenStature, meanStature, genome.StatureGene);
        float bmi = Express(SliderId.ElvenBodyMassIndex, meanBmi, genome.BuildGene);
        float legRatio = Express(SliderId.ElvenLegLengthRatio, meanLegRatio, genome.LegGene);

        float legLength = stature * legRatio;
        float mass = bmi * stature * stature;
        float walkSpeed = MathF.Sqrt(froude * StandardGravity * legLength);

        // Muscle force scales with cross-section area (length squared); weight scales with mass.
        float statureRatio = stature / meanStature;
        float grip = Express(SliderId.ElvenGripStrength, bank.GetSliderValue(SliderId.ElvenGripStrength), genome.GripGene)
                     * statureRatio * statureRatio;
        float weight = mass * StandardGravity;
        float climbSpeed = grip > weight ? walkSpeed * (1.0f - (weight / grip)) : 0.0f;

        float meanMass = meanBmi * meanStature * meanStature;
        float metabolicPace = MathF.Pow(mass / meanMass, KleiberSpecificExponent);

        float forageRange = bank.GetSliderValue(SliderId.ElvenForageRange) * (legLength / (meanStature * meanLegRatio));

        return new ElvenPhenotype(
            statureM: stature,
            legLengthM: legLength,
            massKg: mass,
            walkSpeedMps: walkSpeed,
            gripForceN: grip,
            climbSpeedMps: climbSpeed,
            lifespanYears: Express(SliderId.ElvenLifespanYears, bank.GetSliderValue(SliderId.ElvenLifespanYears), genome.LongevityGene),
            canopyAffinity01: Express(SliderId.ElvenCanopyAffinity, bank.GetSliderValue(SliderId.ElvenCanopyAffinity), genome.CanopyGene),
            skyNeed01: Express(SliderId.ElvenSkyNeed, bank.GetSliderValue(SliderId.ElvenSkyNeed), genome.SkyGene),
            vigilance01: Express(SliderId.ElvenVigilance, bank.GetSliderValue(SliderId.ElvenVigilance), genome.VigilanceGene),
            griefSensitivity: Express(SliderId.ElvenGriefSensitivity, bank.GetSliderValue(SliderId.ElvenGriefSensitivity), genome.GriefGene),
            songShapingVoxelsPerSecond: Express(SliderId.ElvenSongShapingPower, bank.GetSliderValue(SliderId.ElvenSongShapingPower), genome.SongGene),
            forageRangeM: forageRange,
            metabolicPaceScale: metabolicPace,
            headroomVoxels: (int)MathF.Ceiling(stature));
    }

    /// <summary>Slider value x (1 + gene), clamped to the registered slider range.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Express(SliderId id, float sliderValue, float gene)
    {
        float value = sliderValue * (1.0f + gene);
        return ContinuousParameterBank.TryGetDefinition(id, out SliderDefinition def) ? def.Clamp(value) : value;
    }
}
