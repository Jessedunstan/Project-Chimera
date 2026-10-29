using System;
using Chimera.Core.MathEngine;

namespace Chimera.Staging.RainWorldEcology.Sliders;

/// <summary>
/// Universal continuous slider definitions and mathematical transfer functions
/// for Rain World autonomous creatures and ecosystems.
/// Everything operates on continuous normalized or physical scales.
/// </summary>
public static class EcologySliderDefinitions
{
    // SliderId block extensions (400 - 449)
    public const SliderId EcologyFearScore = (SliderId)400;
    public const SliderId EcologyAggressionScore = (SliderId)401;
    public const SliderId EcologyTerritorialDominance = (SliderId)402;
    public const SliderId EcologyTerritoryFamiliarity = (SliderId)403;
    public const SliderId EcologyCaloricSatisfaction = (SliderId)404;
    public const SliderId EcologyPrecycleIntensity = (SliderId)405;
    public const SliderId EcologyRainCycleHazardIntensity = (SliderId)406;
    public const SliderId EcologyShelterLockdownRatio = (SliderId)407;
    public const SliderId EcologySeasonalScarcityFactor = (SliderId)408;
    public const SliderId EcologyHypothermiaExposure = (SliderId)409;
    public const SliderId EcologyTrophicBiomassDensity = (SliderId)410;
    public const SliderId EcologyLineageTier = (SliderId)411;

    // Additional staged continuous creature anatomy & movement sliders
    public const SliderId EcologySpineFlexibility = (SliderId)412;
    public const SliderId EcologySegmentCount = (SliderId)413;
    public const SliderId EcologyLocomotionAgility = (SliderId)414;
    public const SliderId EcologyGripFactor = (SliderId)415;
    public const SliderId EcologyBiteForceMultiplier = (SliderId)416;
    public const SliderId EcologyAquaticPropulsionForce = (SliderId)418;
    public const SliderId EcologyBuoyancyFactor = (SliderId)419;
    public const SliderId EcologySubmersionTolerance = (SliderId)420;
    public const SliderId EcologyDropbugAmbushRadius = (SliderId)421;
    public const SliderId EcologyCentipedeShockVoltage = (SliderId)422;
    public const SliderId EcologyCentipedeCarapaceHardness = (SliderId)423;
    public const SliderId EcologyVultureWingFlapLift = (SliderId)424;
    public const SliderId EcologyVultureHarpoonWinchSpeed = (SliderId)425;
    public const SliderId EcologyScavengerKarmaScore = (SliderId)426;
    public const SliderId EcologySpearThrowVelocity = (SliderId)427;

    /// <summary>
    /// Computes physical mass from body scale slider (Kleiber / Cube law).
    /// Standard density: 1000 kg / m^3.
    /// </summary>
    public static float ComputeMassKg(float bodySizeSlider, float baseMass = 10.0f)
    {
        float scale = Math.Clamp(bodySizeSlider, 0.1f, 10.0f);
        float safeBase = MathF.Max(0.01f, baseMass);
        return safeBase * (scale * scale * scale);
    }

    /// <summary>
    /// Computes basal metabolic burn rate (Watts / caloric units per sec) using Kleiber's 3/4 power law.
    /// </summary>
    public static float ComputeBasalMetabolicBurn(float massKg, float metabolicRateSlider = 1.0f)
    {
        float mass = MathF.Max(0.1f, massKg);
        float rate = Math.Clamp(metabolicRateSlider, 0.1f, 5.0f);
        return 0.0005f * rate * MathF.Pow(mass, 0.75f);
    }

    /// <summary>
    /// Computes dynamic aggression threshold using smooth sigmoid hunger drive and allometric mass dominance.
    /// </summary>
    public static float ComputeDynamicAggression(
        float baseAggression,
        float hungerRatio01,
        float massRatio,
        float fearScore)
    {
        // Sigmoid hunger drive (accelerates steeply as hunger exceeds 0.5)
        float hungerDrive = ContinuousCurves.Sigmoid(hungerRatio01, midpoint: 0.5f, steepness: 6.0f);
        // Allometric mass ratio scaling (square root exponent)
        float massMultiplier = MathF.Sqrt(Math.Clamp(massRatio, 0.1f, 5.0f));

        float rawScore = (baseAggression * massMultiplier * (1.0f + hungerDrive)) - (0.5f * fearScore);
        return Math.Clamp(rawScore, 0.0f, 2.0f);
    }

    /// <summary>
    /// Computes dynamic fear score from predator threat, self vulnerability, and trauma memory.
    /// </summary>
    public static float ComputeDynamicFear(
        float baseFear,
        float inverseMassRatio,
        float healthRatio01,
        float rememberedTrauma)
    {
        float threatMultiplier = MathF.Sqrt(Math.Clamp(inverseMassRatio, 0.2f, 5.0f));
        float vulnerability = 1.5f - (0.5f * Math.Clamp(healthRatio01, 0.0f, 1.0f));

        float rawFear = (baseFear * threatMultiplier * vulnerability) + rememberedTrauma;
        return Math.Clamp(rawFear, 0.0f, 1.0f);
    }

    /// <summary>
    /// Computes spring-damper joint parameters from flexibility and agility sliders.
    /// </summary>
    public static void DeriveJointSpringConstants(
        float flexibilitySlider,
        float agilitySlider,
        out float stiffnessK,
        out float dampingC)
    {
        float flex = Math.Clamp(flexibilitySlider, 0.05f, 1.0f);
        float agi = Math.Clamp(agilitySlider, 0.1f, 5.0f);

        // Lower flexibility = stiffer spring (higher K)
        stiffnessK = (1.1f - flex) * 240.0f;
        // Damping proportional to stiffness and agility
        dampingC = MathF.Sqrt(stiffnessK) * (0.8f + (0.2f * agi));
    }
}
