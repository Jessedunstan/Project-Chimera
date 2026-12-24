using System;
using System.Collections.Generic;
using Chimera.Core.Contracts;

namespace Chimera.Core.MathEngine;

public enum SliderCategory : byte
{
    Material = 1,
    Biology = 2,
    Thermodynamics = 3,
    Social = 4,
    Ecology = 5
}

public enum SliderCurveType : byte
{
    Linear = 0,
    Sigmoid = 1,
    AllometricPower = 2,
    Exponential = 3,
    Harmonic = 4
}

/// <summary>
/// Immutable schema definition for a continuous slider parameter.
/// </summary>
public readonly struct SliderDefinition
{
    public SliderId Id { get; }
    public SliderCategory Category { get; }
    public string Name { get; }
    public string Unit { get; }
    public float MinValue { get; }
    public float MaxValue { get; }
    public float DefaultValue { get; }
    public SliderCurveType CurveType { get; }

    public SliderDefinition(
        SliderId id,
        SliderCategory category,
        string name,
        string unit,
        float minValue,
        float maxValue,
        float defaultValue,
        SliderCurveType curveType = SliderCurveType.Linear)
    {
        Id = id;
        Category = category;
        Name = name;
        Unit = unit;
        MinValue = minValue;
        MaxValue = maxValue;
        DefaultValue = Math.Clamp(defaultValue, minValue, maxValue);
        CurveType = curveType;
    }

    public float Clamp(float value) => Math.Clamp(value, MinValue, MaxValue);
}

/// <summary>
/// High-performance, zero-allocation parameter bank for storing and modifying continuous sliders.
/// Uses fixed-size flat array indexed by SliderId (ushort) with O(1) performance.
/// </summary>
public sealed class ContinuousParameterBank : ISliderModifiable
{
    private const int MaxSliderCapacity = 2048; // buffer capacity: every SliderId must be below it (SliderBankCapacityTests)
    private readonly float[] _values = new float[MaxSliderCapacity];
    private static readonly Dictionary<string, SliderId> StringToIdMap = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<SliderId, SliderDefinition> Registry = new();

    static ContinuousParameterBank()
    {
        RegisterAllDefaults();
    }

    public ContinuousParameterBank()
    {
        // Initialize all parameters to their registered default values
        foreach (var kvp in Registry)
        {
            ushort idx = (ushort)kvp.Key;
            if (idx < MaxSliderCapacity)
            {
                _values[idx] = kvp.Value.DefaultValue;
            }
        }
    }

    public static void Register(SliderDefinition def)
    {
        Registry[def.Id] = def;
        StringToIdMap[def.Name] = def.Id;
        StringToIdMap[def.Id.ToString()] = def.Id;
    }

    public static bool TryGetDefinition(SliderId id, out SliderDefinition def)
    {
        return Registry.TryGetValue(id, out def);
    }

    public static IReadOnlyCollection<SliderDefinition> AllDefinitions => Registry.Values;

    /// <summary>The number of slider slots in a bank. A slider id at or above it cannot hold a value.</summary>
    public static int Capacity => MaxSliderCapacity;

    public float GetSliderValue(SliderId sliderId)
    {
        ushort idx = (ushort)sliderId;
        return idx < MaxSliderCapacity ? _values[idx] : 0.0f;
    }

    public void SetSliderValue(SliderId sliderId, float value)
    {
        ushort idx = (ushort)sliderId;
        if (idx < MaxSliderCapacity)
        {
            if (Registry.TryGetValue(sliderId, out var def))
            {
                _values[idx] = def.Clamp(value);
            }
            else
            {
                _values[idx] = value;
            }
        }
    }

    public float GetSliderValue(string parameterKey)
    {
        if (StringToIdMap.TryGetValue(parameterKey, out var id))
        {
            return GetSliderValue(id);
        }
        return 0.0f;
    }

    public void SetSliderValue(string parameterKey, float value)
    {
        if (StringToIdMap.TryGetValue(parameterKey, out var id))
        {
            SetSliderValue(id, value);
        }
    }

    private static void RegisterAllDefaults()
    {
        // Material Sliders
        Register(new SliderDefinition(SliderId.MaterialDensity, SliderCategory.Material, "Density", "kg/m^3", 1.0f, 30000.0f, 2500.0f));
        Register(new SliderDefinition(SliderId.MaterialRigidity, SliderCategory.Material, "Rigidity", "normalized [0..1]", 0.0f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.MaterialBrittleness, SliderCategory.Material, "Brittleness", "normalized [0..1]", 0.0f, 1.0f, 0.3f));
        Register(new SliderDefinition(SliderId.MaterialMalleability, SliderCategory.Material, "Malleability", "normalized [0..1]", 0.0f, 1.0f, 0.4f));
        Register(new SliderDefinition(SliderId.MaterialThermalConductivity, SliderCategory.Material, "ThermalConductivity", "normalized [0..1]", 0.0f, 1.0f, 0.5f, SliderCurveType.Harmonic));
        Register(new SliderDefinition(SliderId.MaterialSpecificHeatCapacity, SliderCategory.Material, "SpecificHeatCapacity", "J/(kg*K)", 50.0f, 5000.0f, 900.0f));
        Register(new SliderDefinition(SliderId.MaterialMeltingPoint, SliderCategory.Material, "MeltingPoint", "K", 0.0f, 6000.0f, 1350.0f));
        Register(new SliderDefinition(SliderId.MaterialBoilingPoint, SliderCategory.Material, "BoilingPoint", "K", 0.0f, 10000.0f, 2500.0f));
        Register(new SliderDefinition(SliderId.MaterialFrictionCoefficient, SliderCategory.Material, "FrictionCoefficient", "normalized [0..1]", 0.0f, 1.0f, 0.6f));
        Register(new SliderDefinition(SliderId.MaterialTensileYield, SliderCategory.Material, "TensileYield", "MPa", 0.1f, 5000.0f, 250.0f));

        // Biological Sliders
        Register(new SliderDefinition(SliderId.BioBodySize, SliderCategory.Biology, "BodySize", "scalar [0.1..5.0]", 0.1f, 5.0f, 1.0f, SliderCurveType.AllometricPower));
        Register(new SliderDefinition(SliderId.BioMetabolicRate, SliderCategory.Biology, "MetabolicRate", "scalar [0.5..3.0]", 0.5f, 3.0f, 1.0f));
        Register(new SliderDefinition(SliderId.BioBioluminescenceIntensity, SliderCategory.Biology, "BioluminescenceIntensity", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.BioChromaticAdaptationRate, SliderCategory.Biology, "ChromaticAdaptationRate", "normalized [0..1]", 0.0f, 1.0f, 0.1f));
        Register(new SliderDefinition(SliderId.BioCaloricIntakeRatio, SliderCategory.Biology, "CaloricIntakeRatio", "ratio [0..3.0]", 0.0f, 3.0f, 1.0f));
        Register(new SliderDefinition(SliderId.BioGenerationalGrowthFactor, SliderCategory.Biology, "GenerationalGrowthFactor", "scalar [0..1.0]", 0.0f, 1.0f, 0.15f));
        Register(new SliderDefinition(SliderId.BioMutationRate, SliderCategory.Biology, "MutationRate", "std dev", 0.0f, 0.5f, 0.05f));
        Register(new SliderDefinition(SliderId.BioActivityLevel, SliderCategory.Biology, "ActivityLevel", "scalar [0..3.0]", 0.0f, 3.0f, 0.2f));
        Register(new SliderDefinition(SliderId.BioBaseMass, SliderCategory.Biology, "BaseMass", "kg", 1.0f, 500.0f, 70.0f));
        Register(new SliderDefinition(SliderId.BioHypertrophicPenaltyCoeff, SliderCategory.Biology, "HypertrophicPenaltyCoeff", "scalar", 0.0f, 2.0f, 0.4f));

        // Thermodynamic Sliders
        Register(new SliderDefinition(SliderId.ThermoTemperatureDelta, SliderCategory.Thermodynamics, "TemperatureDelta", "K", -1000.0f, 3000.0f, 0.0f));
        Register(new SliderDefinition(SliderId.ThermoForceVectorX, SliderCategory.Thermodynamics, "ForceVectorX", "N", -10000.0f, 10000.0f, 0.0f));
        Register(new SliderDefinition(SliderId.ThermoForceVectorY, SliderCategory.Thermodynamics, "ForceVectorY", "N", -10000.0f, 10000.0f, 0.0f));
        Register(new SliderDefinition(SliderId.ThermoForceVectorZ, SliderCategory.Thermodynamics, "ForceVectorZ", "N", -10000.0f, 10000.0f, 0.0f));
        Register(new SliderDefinition(SliderId.ThermoAcousticDamping, SliderCategory.Thermodynamics, "AcousticDamping", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.ThermoNeuralDisruption, SliderCategory.Thermodynamics, "NeuralDisruption", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.ThermoPhotonicFlux, SliderCategory.Thermodynamics, "PhotonicFlux", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.ThermoAmbientHumidity, SliderCategory.Thermodynamics, "AmbientHumidity", "normalized [0..1]", 0.0f, 1.0f, 0.3f));
        Register(new SliderDefinition(SliderId.ThermoFuel, SliderCategory.Thermodynamics, "Fuel", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.ThermoOxidant, SliderCategory.Thermodynamics, "Oxidant", "normalized [0..1]", 0.0f, 1.0f, 0.21f));
        Register(new SliderDefinition(SliderId.ThermoThermalInertia, SliderCategory.Thermodynamics, "ThermalInertia", "scalar", 0.1f, 10.0f, 1.0f));
        Register(new SliderDefinition(SliderId.ThermoCombustionActivationEnergy, SliderCategory.Thermodynamics, "CombustionActivationEnergy", "kJ/mol", 10.0f, 200.0f, 50.0f));

        // Social Sliders
        Register(new SliderDefinition(SliderId.SocialReligiousCompatibility, SliderCategory.Social, "ReligiousCompatibility", "normalized [-1..1]", -1.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.SocialClanFeudScore, SliderCategory.Social, "ClanFeudScore", "normalized [-1..0]", -1.0f, 0.0f, 0.0f));
        Register(new SliderDefinition(SliderId.SocialSportsRivalryAlignment, SliderCategory.Social, "SportsRivalryAlignment", "normalized [-0.2..0.2]", -0.2f, 0.2f, 0.0f));
        Register(new SliderDefinition(SliderId.SocialNeuroticismEvaluator, SliderCategory.Social, "NeuroticismEvaluator", "normalized [0..1]", 0.0f, 1.0f, 0.2f));
        Register(new SliderDefinition(SliderId.SocialDevotionEvaluator, SliderCategory.Social, "DevotionEvaluator", "normalized [0..1]", 0.0f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.SocialTribalismEvaluator, SliderCategory.Social, "TribalismEvaluator", "normalized [0..1]", 0.0f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.SocialIronWillEvaluator, SliderCategory.Social, "IronWillEvaluator", "normalized [0..1]", 0.0f, 1.0f, 0.2f));
        Register(new SliderDefinition(SliderId.SocialOpinionBaseline, SliderCategory.Social, "OpinionBaseline", "points [-100..100]", -100.0f, 100.0f, 0.0f));
        Register(new SliderDefinition(SliderId.SocialDecayedMemorySum, SliderCategory.Social, "DecayedMemorySum", "points [-100..100]", -100.0f, 100.0f, 0.0f));
        Register(new SliderDefinition(SliderId.SocialMoodBreakMinorThreshold, SliderCategory.Social, "MoodBreakMinorThreshold", "normalized [0..1]", 0.05f, 0.6f, 0.35f));
        Register(new SliderDefinition(SliderId.SocialMoodBreakMajorThreshold, SliderCategory.Social, "MoodBreakMajorThreshold", "normalized [0..1]", 0.02f, 0.4f, 0.20f));
        Register(new SliderDefinition(SliderId.SocialMoodBreakExtremeThreshold, SliderCategory.Social, "MoodBreakExtremeThreshold", "normalized [0..1]", 0.0f, 0.2f, 0.05f));

        // Ecology & Environmental Hazard Sliders
        Register(new SliderDefinition(SliderId.EcologyFearScore, SliderCategory.Ecology, "EcologyFearScore", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.EcologyAggressionScore, SliderCategory.Ecology, "EcologyAggressionScore", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.EcologyTerritorialDominance, SliderCategory.Ecology, "TerritorialDominance", "normalized [0..1]", 0.0f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.EcologyTerritoryFamiliarity, SliderCategory.Ecology, "TerritoryFamiliarity", "normalized [0..1]", 0.0f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.EcologyCaloricSatisfaction, SliderCategory.Ecology, "CaloricSatisfaction", "normalized [0..1]", 0.0f, 1.0f, 1.0f));
        Register(new SliderDefinition(SliderId.EcologyPrecycleIntensity, SliderCategory.Ecology, "PrecycleIntensity", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.EcologyRainCycleHazardIntensity, SliderCategory.Ecology, "RainCycleHazardIntensity", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.EcologyShelterLockdownRatio, SliderCategory.Ecology, "ShelterLockdownRatio", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.EcologySeasonalScarcityFactor, SliderCategory.Ecology, "SeasonalScarcityFactor", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.EcologyHypothermiaExposure, SliderCategory.Ecology, "HypothermiaExposure", "normalized [0..1]", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.EcologyTrophicBiomassDensity, SliderCategory.Ecology, "TrophicBiomassDensity", "biomass units", 0.0f, 10000.0f, 100.0f));
        Register(new SliderDefinition(SliderId.EcologyLineageTier, SliderCategory.Ecology, "LineageTier", "tier index [0..5]", 0.0f, 5.0f, 0.0f));

        // Elven Race Sliders (600 block). These ranges and defaults are the only place where elven trait numbers live.
        Register(new SliderDefinition(SliderId.ElvenStature, SliderCategory.Biology, "ElvenStature", "m", 1.4f, 2.4f, 1.88f));
        Register(new SliderDefinition(SliderId.ElvenBodyMassIndex, SliderCategory.Biology, "ElvenBodyMassIndex", "kg/m^2", 12.0f, 26.0f, 16.41f, SliderCurveType.AllometricPower));
        Register(new SliderDefinition(SliderId.ElvenLegLengthRatio, SliderCategory.Biology, "ElvenLegLengthRatio", "fraction of stature", 0.42f, 0.62f, 0.53f));
        Register(new SliderDefinition(SliderId.ElvenStrideFroude, SliderCategory.Biology, "ElvenStrideFroude", "Froude number", 0.10f, 0.50f, 0.25f));
        Register(new SliderDefinition(SliderId.ElvenGripStrength, SliderCategory.Biology, "ElvenGripStrength", "N", 200.0f, 2000.0f, 1100.0f));
        Register(new SliderDefinition(SliderId.ElvenLifespanYears, SliderCategory.Biology, "ElvenLifespanYears", "years", 100.0f, 3000.0f, 750.0f));
        Register(new SliderDefinition(SliderId.ElvenCanopyAffinity, SliderCategory.Social, "ElvenCanopyAffinity", "normalized [0..1]", 0.0f, 1.0f, 0.8f));
        Register(new SliderDefinition(SliderId.ElvenSkyNeed, SliderCategory.Social, "ElvenSkyNeed", "normalized [0..1]", 0.0f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.ElvenNatureSanctity, SliderCategory.Social, "ElvenNatureSanctity", "normalized [-1..1]", -1.0f, 1.0f, 1.0f));
        Register(new SliderDefinition(SliderId.ElvenSongShapingPower, SliderCategory.Ecology, "ElvenSongShapingPower", "voxels/s per singer", 0.0f, 5.0f, 1.0f));
        Register(new SliderDefinition(SliderId.ElvenBridgeSpanLimit, SliderCategory.Ecology, "ElvenBridgeSpanLimit", "m", 8.0f, 96.0f, 44.0f));
        Register(new SliderDefinition(SliderId.ElvenDwellingSpacing, SliderCategory.Ecology, "ElvenDwellingSpacing", "m", 3.0f, 24.0f, 8.0f));
        Register(new SliderDefinition(SliderId.ElvenForageRange, SliderCategory.Ecology, "ElvenForageRange", "m", 8.0f, 128.0f, 48.0f));
        Register(new SliderDefinition(SliderId.ElvenVigilance, SliderCategory.Social, "ElvenVigilance", "normalized [0..1]", 0.0f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.ElvenGriefSensitivity, SliderCategory.Social, "ElvenGriefSensitivity", "grief per unit tree health", 0.0f, 500.0f, 50.0f));
        Register(new SliderDefinition(SliderId.ElvenTraitVariation, SliderCategory.Biology, "ElvenTraitVariation", "std dev fraction", 0.0f, 0.3f, 0.06f));
        Register(new SliderDefinition(SliderId.ElvenSettlementPopulation, SliderCategory.Social, "ElvenSettlementPopulation", "elves", 1.0f, 64.0f, 12.0f));
        Register(new SliderDefinition(SliderId.ElvenNeedCycleSeconds, SliderCategory.Biology, "ElvenNeedCycleSeconds", "s", 30.0f, 7200.0f, 300.0f));
        Register(new SliderDefinition(SliderId.ElvenNeedRecoveryRatio, SliderCategory.Biology, "ElvenNeedRecoveryRatio", "ratio", 1.5f, 20.0f, 6.0f));
        Register(new SliderDefinition(SliderId.ElvenTalanWidth, SliderCategory.Ecology, "ElvenTalanWidth", "m", 2.0f, 6.0f, 3.0f));
        Register(new SliderDefinition(SliderId.ElvenBridgeSagRatio, SliderCategory.Ecology, "ElvenBridgeSagRatio", "fraction of span", 0.0f, 0.25f, 0.08f));
        Register(new SliderDefinition(SliderId.ElvenLanternsPerTalan, SliderCategory.Ecology, "ElvenLanternsPerTalan", "count", 0.0f, 8.0f, 4.0f));
        Register(new SliderDefinition(SliderId.ElvenLanternGlow, SliderCategory.Ecology, "ElvenLanternGlow", "normalized [0..1]", 0.0f, 1.0f, 0.8f));
        Register(new SliderDefinition(SliderId.ElvenRitualAnthropophagy, SliderCategory.Social, "ElvenRitualAnthropophagy", "normalized [-1..1]", -1.0f, 1.0f, 0.85f));
        Register(new SliderDefinition(SliderId.ElvenMercantileHonesty, SliderCategory.Social, "ElvenMercantileHonesty", "normalized [-1..1]", -1.0f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.ElvenSlaveryTolerance, SliderCategory.Social, "ElvenSlaveryTolerance", "normalized [-1..1]", -1.0f, 1.0f, -1.0f));

        // Surface Climate Sliders (frost index, snow line, alpine grass)
        Register(new SliderDefinition(SliderId.ClimateSeaLevelMeanTemperature, SliderCategory.Thermodynamics, "ClimateSeaLevelMeanTemperature", "K", 233.15f, 323.15f, 288.15f));
        Register(new SliderDefinition(SliderId.ClimateTemperatureAmplitude, SliderCategory.Thermodynamics, "ClimateTemperatureAmplitude", "K per climate unit", 0.0f, 40.0f, 14.0f));
        Register(new SliderDefinition(SliderId.ClimateAltitudeExaggeration, SliderCategory.Thermodynamics, "ClimateAltitudeExaggeration", "climate m per world m", 1.0f, 200.0f, 60.0f));
        Register(new SliderDefinition(SliderId.ClimateFrostOnsetAboveFreezing, SliderCategory.Thermodynamics, "ClimateFrostOnsetAboveFreezing", "K", 0.0f, 30.0f, 9.0f));
        Register(new SliderDefinition(SliderId.ClimateDeepFrostBelowFreezing, SliderCategory.Thermodynamics, "ClimateDeepFrostBelowFreezing", "K", 0.0f, 30.0f, 3.0f));
        Register(new SliderDefinition(SliderId.ClimateSnowHoldSlope, SliderCategory.Thermodynamics, "ClimateSnowHoldSlope", "deg", 0.0f, 90.0f, 32.0f));
        Register(new SliderDefinition(SliderId.ClimateSnowShedSlope, SliderCategory.Thermodynamics, "ClimateSnowShedSlope", "deg", 0.0f, 90.0f, 52.0f));

        // --- Anatomical Combat (640 - 645) ---
        Register(new SliderDefinition(SliderId.CombatNaturalWeaponMassFraction, SliderCategory.Biology, "CombatNaturalWeaponMassFraction", "ratio", 0.005f, 0.5f, 0.05f));
        Register(new SliderDefinition(SliderId.CombatNaturalStrikeSpeed, SliderCategory.Biology, "CombatNaturalStrikeSpeed", "m/s", 1.0f, 40.0f, 9.0f));
        Register(new SliderDefinition(SliderId.CombatClottingTime, SliderCategory.Biology, "CombatClottingTime", "s", 1.0f, 600.0f, 6.0f));
        Register(new SliderDefinition(SliderId.CombatBloodVolumePerBodyMass, SliderCategory.Biology, "CombatBloodVolumePerBodyMass", "ml/kg", 40.0f, 110.0f, 70.0f));
        Register(new SliderDefinition(SliderId.CombatHumanoidBodyMass, SliderCategory.Biology, "CombatHumanoidBodyMass", "kg", 30.0f, 200.0f, 70.0f));
        Register(new SliderDefinition(SliderId.CombatHeroRespawnDelay, SliderCategory.Biology, "CombatHeroRespawnDelay", "s", 0.0f, 120.0f, 5.0f));

        // --- Faith Power Reservoir (740 - 758) ---
        Register(new SliderDefinition(SliderId.FaithDevotionPowerRate, SliderCategory.Social, "FaithDevotionPowerRate", "power/s per believer", 0.0f, 1.0f, 0.02f));
        Register(new SliderDefinition(SliderId.FaithPrayerPowerRate, SliderCategory.Social, "FaithPrayerPowerRate", "power/s per praying believer", 0.0f, 5.0f, 0.5f));
        Register(new SliderDefinition(SliderId.FaithDecayHalfLife, SliderCategory.Social, "FaithDecayHalfLife", "s", 10.0f, 86400.0f, 1800.0f));
        Register(new SliderDefinition(SliderId.FaithSacrificePowerCeiling, SliderCategory.Social, "FaithSacrificePowerCeiling", "power", 0.0f, 1000.0f, 60.0f));
        Register(new SliderDefinition(SliderId.FaithSacrificeValueScale, SliderCategory.Social, "FaithSacrificeValueScale", "coins", 1.0f, 10000.0f, 40.0f));
        Register(new SliderDefinition(SliderId.FaithSacrificeValuePerKg, SliderCategory.Social, "FaithSacrificeValuePerKg", "coins/kg", 0.0f, 100.0f, 2.0f));
        Register(new SliderDefinition(SliderId.FaithBlessingMinimumSpend, SliderCategory.Social, "FaithBlessingMinimumSpend", "power", 0.0f, 1000.0f, 5.0f));
        Register(new SliderDefinition(SliderId.FaithBlessingSpendFraction, SliderCategory.Social, "FaithBlessingSpendFraction", "ratio", 0.01f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.FaithBlessingStrengthScale, SliderCategory.Social, "FaithBlessingStrengthScale", "power", 1.0f, 1000.0f, 25.0f));
        Register(new SliderDefinition(SliderId.FaithSerenityMaxMoodPoints, SliderCategory.Social, "FaithSerenityMaxMoodPoints", "mood points", 0.0f, 50.0f, 15.0f));
        Register(new SliderDefinition(SliderId.FaithSerenityHalfLife, SliderCategory.Social, "FaithSerenityHalfLife", "s", 10.0f, 86400.0f, 600.0f));
        Register(new SliderDefinition(SliderId.FaithSerenityDuration, SliderCategory.Social, "FaithSerenityDuration", "s", 10.0f, 86400.0f, 2400.0f));
        Register(new SliderDefinition(SliderId.FaithMendingMaxFraction, SliderCategory.Biology, "FaithMendingMaxFraction", "ratio", 0.0f, 1.0f, 0.6f));
        Register(new SliderDefinition(SliderId.FaithPrayerSessionDuration, SliderCategory.Social, "FaithPrayerSessionDuration", "s", 1.0f, 600.0f, 20.0f));
        Register(new SliderDefinition(SliderId.FaithAltarReach, SliderCategory.Social, "FaithAltarReach", "m", 0.5f, 10.0f, 3.5f));
        Register(new SliderDefinition(SliderId.FaithBelieverDevotionMin, SliderCategory.Social, "FaithBelieverDevotionMin", "normalized [0..1]", 0.0f, 1.0f, 0.35f));
        Register(new SliderDefinition(SliderId.FaithBelieverDevotionMax, SliderCategory.Social, "FaithBelieverDevotionMax", "normalized [0..1]", 0.0f, 1.0f, 0.95f));
        Register(new SliderDefinition(SliderId.FaithRitualAskThreshold, SliderCategory.Social, "FaithRitualAskThreshold", "urgency x strength", 0.0f, 1.0f, 0.1f));
        Register(new SliderDefinition(SliderId.FaithSerenityMoodNeed, SliderCategory.Social, "FaithSerenityMoodNeed", "mood [0..1]", 0.0f, 1.0f, 0.35f));
        // --- Voice-to-Sim Resolver and Colonist Talk (720 - 726) ---
        Register(new SliderDefinition(SliderId.VoiceAmbiguityMargin, SliderCategory.Social, "VoiceAmbiguityMargin", "score", 0.0f, 0.5f, 0.08f));
        Register(new SliderDefinition(SliderId.VoiceMinimumConfidence, SliderCategory.Social, "VoiceMinimumConfidence", "score", 0.1f, 0.95f, 0.5f));
        Register(new SliderDefinition(SliderId.VoiceTypoPenaltyPerEdit, SliderCategory.Social, "VoiceTypoPenaltyPerEdit", "score", 0.0f, 0.5f, 0.15f));
        Register(new SliderDefinition(SliderId.VoiceCharactersPerTypoEdit, SliderCategory.Social, "VoiceCharactersPerTypoEdit", "chars", 2.0f, 12.0f, 5.0f));
        Register(new SliderDefinition(SliderId.VoiceQueryCoverageWeight, SliderCategory.Social, "VoiceQueryCoverageWeight", "ratio", 0.0f, 0.6f, 0.2f));
        Register(new SliderDefinition(SliderId.VoiceColonistTalkDistance, SliderCategory.Social, "VoiceColonistTalkDistance", "m", 1.0f, 30.0f, 6.0f));
        Register(new SliderDefinition(SliderId.VoiceHumanizerTimeout, SliderCategory.Social, "VoiceHumanizerTimeout", "s", 0.5f, 30.0f, 4.0f));
        // --- World Generation & Chunk Streaming (700 - 719) ---
        Register(new SliderDefinition(SliderId.SoilBareRockBelowFreezing, SliderCategory.Thermodynamics, "SoilBareRockBelowFreezing", "K", 0.0f, 30.0f, 7.8f));
        Register(new SliderDefinition(SliderId.StreamingChunkLoadsPerTick, SliderCategory.Material, "StreamingChunkLoadsPerTick", "chunks per streaming tick", 1.0f, 128.0f, 16.0f));
        Register(new SliderDefinition(SliderId.StreamingChunkUnloadsPerTick, SliderCategory.Material, "StreamingChunkUnloadsPerTick", "chunks per streaming tick", 1.0f, 512.0f, 16.0f));
        Register(new SliderDefinition(SliderId.StreamingSurfaceBandMargin, SliderCategory.Material, "StreamingSurfaceBandMargin", "chunks", 0.0f, 4.0f, 1.0f));
        Register(new SliderDefinition(SliderId.StreamingOffBandVerticalWeight, SliderCategory.Material, "StreamingOffBandVerticalWeight", "priority per squared chunk", 1.0f, 256.0f, 64.0f));
        Register(new SliderDefinition(SliderId.TeleportPrewarmRadiusChunks, SliderCategory.Material, "TeleportPrewarmRadiusChunks", "chunks", 0.0f, 2.0f, 1.0f));
        Register(new SliderDefinition(SliderId.TeleportPrewarmMaxFrameWaitMs, SliderCategory.Material, "TeleportPrewarmMaxFrameWaitMs", "ms", 0.0f, 16.0f, 8.0f));
        // --- Combat 2: tissue thickness as a fraction of the body part radius, wound healing (646 - 659) ---
        Register(new SliderDefinition(SliderId.CombatSkinThicknessFraction, SliderCategory.Biology, "CombatSkinThicknessFraction", "fraction of part radius", 0.005f, 0.1f, 0.02f));
        Register(new SliderDefinition(SliderId.CombatFatThicknessFraction, SliderCategory.Biology, "CombatFatThicknessFraction", "fraction of part radius", 0.005f, 0.3f, 0.04f));
        Register(new SliderDefinition(SliderId.CombatMuscleThicknessFraction, SliderCategory.Biology, "CombatMuscleThicknessFraction", "fraction of part radius", 0.02f, 0.5f, 0.12f));
        Register(new SliderDefinition(SliderId.CombatBoneThicknessFraction, SliderCategory.Biology, "CombatBoneThicknessFraction", "fraction of part radius", 0.02f, 0.4f, 0.15f));
        Register(new SliderDefinition(SliderId.CombatWoundHealTime, SliderCategory.Biology, "CombatWoundHealTime", "s", 10.0f, 3600.0f, 240.0f));
        Register(new SliderDefinition(SliderId.CombatBloodRecoveryTime, SliderCategory.Biology, "CombatBloodRecoveryTime", "s", 10.0f, 7200.0f, 600.0f));
        Register(new SliderDefinition(SliderId.CombatCardiacOutput, SliderCategory.Biology, "CombatCardiacOutput", "ml/s", 40.0f, 500.0f, 100.0f));
        // Default 0.85: a tuning choice, not a measured value. It puts the share of Forgotten Beast limb strikes that
        // sever in the design band of 10% to 25% (test TuningTarget_DefaultJointMassCoupling_...; 15.9% measured).
        Register(new SliderDefinition(SliderId.CombatJointMassCoupling, SliderCategory.Biology, "CombatJointMassCoupling", "fraction for each joint", 0.0f, 1.0f, 0.85f));
        Register(new SliderDefinition(SliderId.CombatHeroStartBandages, SliderCategory.Biology, "CombatHeroStartBandages", "cloth rolls", 0.0f, 10.0f, 3.0f));
        Register(new SliderDefinition(SliderId.CombatStrikeSpeedSpread, SliderCategory.Biology, "CombatStrikeSpeedSpread", "fraction", 0.0f, 0.5f, 0.3f));
        Register(new SliderDefinition(SliderId.CombatMaxGlancingAngle, SliderCategory.Biology, "CombatMaxGlancingAngle", "deg", 0.0f, 80.0f, 60.0f));
        Register(new SliderDefinition(SliderId.CombatExertionCardiacFactor, SliderCategory.Biology, "CombatExertionCardiacFactor", "x resting output", 1.0f, 4.0f, 3.0f));
        Register(new SliderDefinition(SliderId.CombatExertionSeconds, SliderCategory.Biology, "CombatExertionSeconds", "s", 1.0f, 120.0f, 10.0f));
        // --- Cavern Ecology: Lizard Camouflage Concealment & Hazard Den Trips (790 - 798) ---
        Register(new SliderDefinition(SliderId.EcologyCamouflageConcealThreshold, SliderCategory.Ecology, "EcologyCamouflageConcealThreshold", "stealth [0..1]", 0.05f, 1.0f, 0.6f));
        Register(new SliderDefinition(SliderId.EcologyCamouflageStillSpeed, SliderCategory.Ecology, "EcologyCamouflageStillSpeed", "m/s", 0.0f, 2.0f, 0.1f));
        Register(new SliderDefinition(SliderId.EcologyDenMoveSpeed, SliderCategory.Ecology, "EcologyDenMoveSpeed", "m/s", 0.5f, 10.0f, 3.0f));
        Register(new SliderDefinition(SliderId.EcologyDenArrivalRadius, SliderCategory.Ecology, "EcologyDenArrivalRadius", "m", 0.2f, 6.0f, 0.5f));
        Register(new SliderDefinition(SliderId.EcologyDenMinimumUrgency, SliderCategory.Ecology, "EcologyDenMinimumUrgency", "urgency [0..1]", 0.06f, 1.0f, 0.3f));
        Register(new SliderDefinition(SliderId.EcologyDenRepathTicks, SliderCategory.Ecology, "EcologyDenRepathTicks", "ticks", 10.0f, 600.0f, 30.0f));
        Register(new SliderDefinition(SliderId.EcologyDenSearchRadius, SliderCategory.Ecology, "EcologyDenSearchRadius", "blocks", 2.0f, 48.0f, 20.0f));
        Register(new SliderDefinition(SliderId.EcologyDenMaxRoofHeight, SliderCategory.Ecology, "EcologyDenMaxRoofHeight", "blocks", 3.0f, 16.0f, 6.0f));
        Register(new SliderDefinition(SliderId.EcologyDenMinEnclosedSides, SliderCategory.Ecology, "EcologyDenMinEnclosedSides", "sides", 0.0f, 4.0f, 2.0f));
        // --- Surface Look (680 - 694): art values of the terrain, cloud and water shaders (P1-I pass 2) ---
        // --- Surface Look (680 - 697): art values of the terrain, cloud and water shaders (P1-I pass 2) ---
        // --- Surface Look (680 - 699): art values of the terrain, cloud and water shaders (P1-I pass 2) ---
        Register(new SliderDefinition(SliderId.TerrainRockPatinaRed, SliderCategory.Material, "TerrainRockPatinaRed", "linear albedo", 0.0f, 1.0f, 0.30f));
        Register(new SliderDefinition(SliderId.TerrainRockPatinaGreen, SliderCategory.Material, "TerrainRockPatinaGreen", "linear albedo", 0.0f, 1.0f, 0.24f));
        Register(new SliderDefinition(SliderId.TerrainRockPatinaBlue, SliderCategory.Material, "TerrainRockPatinaBlue", "linear albedo", 0.0f, 1.0f, 0.18f));
        Register(new SliderDefinition(SliderId.TerrainRockPatinaCoverage, SliderCategory.Material, "TerrainRockPatinaCoverage", "ratio", 0.0f, 1.0f, 0.50f));
        Register(new SliderDefinition(SliderId.TerrainRockBrightness, SliderCategory.Material, "TerrainRockBrightness", "ratio", 0.3f, 2.0f, 1.0f));
        Register(new SliderDefinition(SliderId.TerrainRockStrataContrast, SliderCategory.Material, "TerrainRockStrataContrast", "ratio", 0.0f, 1.0f, 0.34f));
        Register(new SliderDefinition(SliderId.TerrainRockCreviceShade, SliderCategory.Material, "TerrainRockCreviceShade", "ratio", 0.0f, 1.0f, 0.42f));
        Register(new SliderDefinition(SliderId.TerrainRockReliefStrength, SliderCategory.Material, "TerrainRockReliefStrength", "ratio", 0.0f, 1.0f, 0.56f));
        Register(new SliderDefinition(SliderId.TerrainOreSurfaceWeathering, SliderCategory.Material, "TerrainOreSurfaceWeathering", "ratio", 0.0f, 1.0f, 0.95f));
        Register(new SliderDefinition(SliderId.TerrainGrassDetailStrength, SliderCategory.Ecology, "TerrainGrassDetailStrength", "ratio", 0.0f, 2.0f, 1.35f));
        Register(new SliderDefinition(SliderId.TerrainGrassDetailRange, SliderCategory.Ecology, "TerrainGrassDetailRange", "m", 4.0f, 120.0f, 48.0f));
        Register(new SliderDefinition(SliderId.TerrainGrassBladeFrequency, SliderCategory.Ecology, "TerrainGrassBladeFrequency", "1/m", 4.0f, 60.0f, 28.0f));
        Register(new SliderDefinition(SliderId.CloudHorizonFadeLowElevation, SliderCategory.Thermodynamics, "CloudHorizonFadeLowElevation", "deg", 0.0f, 30.0f, 3.0f));
        Register(new SliderDefinition(SliderId.CloudHorizonFadeHighElevation, SliderCategory.Thermodynamics, "CloudHorizonFadeHighElevation", "deg", 0.0f, 45.0f, 14.0f));
        Register(new SliderDefinition(SliderId.WaterSkyReflectionStrength, SliderCategory.Material, "WaterSkyReflectionStrength", "ratio", 0.0f, 2.0f, 1.0f));
        Register(new SliderDefinition(SliderId.ElvenStairTreadLength, SliderCategory.Ecology, "ElvenStairTreadLength", "m per step", 1.0f, 4.0f, 2.0f));
        Register(new SliderDefinition(SliderId.ElvenYearsPerHour, SliderCategory.Biology, "ElvenYearsPerHour", "elf years per game hour", 1.0f, 100000.0f, 100.0f));
        Register(new SliderDefinition(SliderId.ElvenStarvationDeathHours, SliderCategory.Biology, "ElvenStarvationDeathHours", "h", 0.01f, 24.0f, 0.5f));
        Register(new SliderDefinition(SliderId.ElvenBirthIntervalYears, SliderCategory.Social, "ElvenBirthIntervalYears", "years per pair", 1.0f, 3000.0f, 150.0f));
        Register(new SliderDefinition(SliderId.ElvenBirthMinSatiety, SliderCategory.Biology, "ElvenBirthMinSatiety", "normalized [0..1]", 0.0f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.ElvenSpeechRange, SliderCategory.Social, "ElvenSpeechRange", "m", 2.0f, 30.0f, 8.0f));
        Register(new SliderDefinition(SliderId.ElvenGroundForageYield, SliderCategory.Ecology, "ElvenGroundForageYield", "ratio to canopy yield", 0.0f, 3.0f, 1.5f));
        Register(new SliderDefinition(SliderId.ElvenMaturityYears, SliderCategory.Biology, "ElvenMaturityYears", "years", 5.0f, 500.0f, 50.0f));
        Register(new SliderDefinition(SliderId.ElvenNewbornStatureFraction, SliderCategory.Biology, "ElvenNewbornStatureFraction", "fraction of adult stature", 0.1f, 0.9f, 0.3f));
        Register(new SliderDefinition(SliderId.ColonistIdleRestSeconds, SliderCategory.Social, "ColonistIdleRestSeconds", "s", 0.0f, 120.0f, 8.0f));
        Register(new SliderDefinition(SliderId.TerrainSurfaceToneVariation, SliderCategory.Material, "TerrainSurfaceToneVariation", "ratio", 0.0f, 1.0f, 0.35f));
        Register(new SliderDefinition(SliderId.TerrainDampPatchShade, SliderCategory.Material, "TerrainDampPatchShade", "ratio", 0.0f, 1.0f, 0.22f));
        Register(new SliderDefinition(SliderId.SurfaceShadeSkyLightShare, SliderCategory.Thermodynamics, "SurfaceShadeSkyLightShare", "ratio", 0.0f, 1.0f, 0.45f));
        Register(new SliderDefinition(SliderId.EcologyStormBuildUpRate, SliderCategory.Ecology, "EcologyStormBuildUpRate", "budget/s per cloud", 0.0f, 20.0f, 1.0f));
        Register(new SliderDefinition(SliderId.EcologyStormDrainRate, SliderCategory.Ecology, "EcologyStormDrainRate", "budget/s", 0.01f, 500.0f, 2.0f));
        Register(new SliderDefinition(SliderId.EcologyStormCloudThreshold, SliderCategory.Ecology, "EcologyStormCloudThreshold", "cloud [0..1]", 0.0f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.EcologyStormStartBudget, SliderCategory.Ecology, "EcologyStormStartBudget", "budget", 1.0f, 5000.0f, 300.0f));
        Register(new SliderDefinition(SliderId.EcologyStormMaxBudget, SliderCategory.Ecology, "EcologyStormMaxBudget", "budget", 1.0f, 10000.0f, 600.0f));
        Register(new SliderDefinition(SliderId.EcologyHomeReturnTimeoutTicks, SliderCategory.Ecology, "EcologyHomeReturnTimeoutTicks", "ticks", 60.0f, 36000.0f, 1800.0f));
        Register(new SliderDefinition(SliderId.EcologyDenSearchMaxCells, SliderCategory.Ecology, "EcologyDenSearchMaxCells", "cells", 64.0f, 32768.0f, 4096.0f));
        // --- Lineage Evolution (830 - 845): population genetics of the dwarf and elf lineages over centuries ---
        Register(new SliderDefinition(SliderId.EvolutionSpanYears, SliderCategory.Biology, "EvolutionSpanYears", "years", 0.0f, 10000.0f, 2000.0f));
        Register(new SliderDefinition(SliderId.EvolutionSelectionStrength, SliderCategory.Biology, "EvolutionSelectionStrength", "ratio", 0.0f, 4.0f, 1.0f));
        Register(new SliderDefinition(SliderId.EvolutionSelectionWidth, SliderCategory.Biology, "EvolutionSelectionWidth", "fraction of gene range", 0.05f, 2.0f, 0.35f));
        Register(new SliderDefinition(SliderId.EvolutionOptimumShift, SliderCategory.Biology, "EvolutionOptimumShift", "fraction of gene range", 0.0f, 1.0f, 0.35f));
        Register(new SliderDefinition(SliderId.EvolutionNeutralTemperatureK, SliderCategory.Biology, "EvolutionNeutralTemperatureK", "K", 250.0f, 310.0f, 288.0f));
        Register(new SliderDefinition(SliderId.EvolutionTemperatureSpanK, SliderCategory.Biology, "EvolutionTemperatureSpanK", "K", 5.0f, 60.0f, 25.0f));
        Register(new SliderDefinition(SliderId.EvolutionAltitudeSpanM, SliderCategory.Biology, "EvolutionAltitudeSpanM", "m", 100.0f, 5000.0f, 1500.0f));
        Register(new SliderDefinition(SliderId.EvolutionGenerationLifespanFraction, SliderCategory.Biology, "EvolutionGenerationLifespanFraction", "fraction of lifespan", 0.05f, 0.6f, 0.25f));
        Register(new SliderDefinition(SliderId.EvolutionDwarfLifespanYears, SliderCategory.Biology, "EvolutionDwarfLifespanYears", "years", 40.0f, 400.0f, 150.0f));
        Register(new SliderDefinition(SliderId.EvolutionEffectivePopulation, SliderCategory.Biology, "EvolutionEffectivePopulation", "individuals", 10.0f, 20000.0f, 400.0f));
        Register(new SliderDefinition(SliderId.EvolutionMigrationRate, SliderCategory.Biology, "EvolutionMigrationRate", "fraction per generation", 0.0f, 0.5f, 0.02f));
        Register(new SliderDefinition(SliderId.EvolutionContactDistanceM, SliderCategory.Biology, "EvolutionContactDistanceM", "m", 100.0f, 20000.0f, 2500.0f));
        Register(new SliderDefinition(SliderId.EvolutionAtavismReactivationRate, SliderCategory.Biology, "EvolutionAtavismReactivationRate", "per locus per generation", 0.0f, 0.01f, 0.0002f));
        Register(new SliderDefinition(SliderId.EvolutionAtavismCost, SliderCategory.Biology, "EvolutionAtavismCost", "selection coefficient", 0.0f, 0.5f, 0.02f));
        Register(new SliderDefinition(SliderId.EvolutionDwarfHoldCount, SliderCategory.Biology, "EvolutionDwarfHoldCount", "populations", 1.0f, 16.0f, 4.0f));
        Register(new SliderDefinition(SliderId.EvolutionDwarfHoldRingRadiusM, SliderCategory.Biology, "EvolutionDwarfHoldRingRadiusM", "m", 100.0f, 5000.0f, 1500.0f));
        // --- Pre-Play History: rise and fall of realms over 2,000+ years (810 - 826) ---
        // --- Pre-Play History: rise and fall of realms over 2,000+ years (810 - 829) ---
        Register(new SliderDefinition(SliderId.HistorySpanYears, SliderCategory.Social, "HistorySpanYears", "years", 250f, 4000f, 2000f));
        Register(new SliderDefinition(SliderId.HistoryDetailWindowYears, SliderCategory.Social, "HistoryDetailWindowYears", "years", 0f, 4000f, 250f));
        Register(new SliderDefinition(SliderId.HistoryGrowthRate, SliderCategory.Social, "HistoryGrowthRate", "fraction per year", 0.001f, 0.2f, 0.05f));
        Register(new SliderDefinition(SliderId.HistoryCarryingCapacity, SliderCategory.Social, "HistoryCarryingCapacity", "people", 500f, 200000f, 20000f));
        Register(new SliderDefinition(SliderId.HistoryFoundingPopulationFraction, SliderCategory.Social, "HistoryFoundingPopulationFraction", "fraction of capacity", 0.05f, 1.0f, 0.3f));
        Register(new SliderDefinition(SliderId.HistoryFamineChance, SliderCategory.Social, "HistoryFamineChance", "chance per year", 0.0f, 0.5f, 0.06f));
        Register(new SliderDefinition(SliderId.HistoryFamineLossFraction, SliderCategory.Social, "HistoryFamineLossFraction", "fraction", 0.0f, 0.9f, 0.25f));
        Register(new SliderDefinition(SliderId.HistoryPlagueChanceAtCapacity, SliderCategory.Social, "HistoryPlagueChanceAtCapacity", "chance per year", 0.0f, 0.5f, 0.012f));
        Register(new SliderDefinition(SliderId.HistoryPlagueLossFraction, SliderCategory.Social, "HistoryPlagueLossFraction", "fraction", 0.0f, 0.9f, 0.4f));
        Register(new SliderDefinition(SliderId.HistoryWarLossFraction, SliderCategory.Social, "HistoryWarLossFraction", "fraction", 0.0f, 0.9f, 0.2f));
        Register(new SliderDefinition(SliderId.HistoryCollapsePopulationFraction, SliderCategory.Social, "HistoryCollapsePopulationFraction", "fraction of capacity", 0.01f, 0.5f, 0.12f));
        Register(new SliderDefinition(SliderId.HistoryStabilityShockFactor, SliderCategory.Social, "HistoryStabilityShockFactor", "stability per loss fraction", 0.0f, 5.0f, 1.0f));
        Register(new SliderDefinition(SliderId.HistoryStabilityRecovery, SliderCategory.Social, "HistoryStabilityRecovery", "stability per year", 0.0f, 0.5f, 0.04f));
        Register(new SliderDefinition(SliderId.HistorySchismStabilityFloor, SliderCategory.Social, "HistorySchismStabilityFloor", "stability [0..1]", -1.0f, 0.9f, 0.0f));
        Register(new SliderDefinition(SliderId.HistoryMeanReignYears, SliderCategory.Social, "HistoryMeanReignYears", "years", 1f, 200f, 28f));
        Register(new SliderDefinition(SliderId.HistoryMeanRuinsYears, SliderCategory.Social, "HistoryMeanRuinsYears", "years", 1f, 1000f, 40f));
        Register(new SliderDefinition(SliderId.HistorySuccessorCapitalDrift, SliderCategory.Social, "HistorySuccessorCapitalDrift", "m", 0f, 160f, 64f));
        // Pledged Companions (890 - 909)
        Register(new SliderDefinition(SliderId.CompanionRosterCapacity, SliderCategory.Social, "CompanionRosterCapacity", "count", 1.0f, 7.0f, 7.0f));
        Register(new SliderDefinition(SliderId.CompanionsPledgedAtStart, SliderCategory.Social, "CompanionsPledgedAtStart", "count", 0.0f, 7.0f, 7.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionBaseline, SliderCategory.Social, "CompanionOpinionBaseline", "opinion", -100.0f, 100.0f, 10.0f));
        Register(new SliderDefinition(SliderId.CompanionPledgeBaseThreshold, SliderCategory.Social, "CompanionPledgeBaseThreshold", "opinion", -100.0f, 100.0f, 30.0f));
        Register(new SliderDefinition(SliderId.CompanionPledgePersonalityWeight, SliderCategory.Social, "CompanionPledgePersonalityWeight", "opinion", 0.0f, 100.0f, 25.0f));
        Register(new SliderDefinition(SliderId.CompanionPledgeTraitWeight, SliderCategory.Social, "CompanionPledgeTraitWeight", "opinion", 0.0f, 50.0f, 12.0f));
        Register(new SliderDefinition(SliderId.CompanionOathBreakThreshold, SliderCategory.Social, "CompanionOathBreakThreshold", "opinion", -100.0f, 100.0f, -20.0f));
        Register(new SliderDefinition(SliderId.CompanionOathBreakSeconds, SliderCategory.Social, "CompanionOathBreakSeconds", "s", 1.0f, 3600.0f, 120.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionChitchat, SliderCategory.Social, "CompanionOpinionChitchat", "opinion", -50.0f, 50.0f, 2.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionDeepTalk, SliderCategory.Social, "CompanionOpinionDeepTalk", "opinion", -50.0f, 50.0f, 8.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionKindWords, SliderCategory.Social, "CompanionOpinionKindWords", "opinion", -50.0f, 50.0f, 6.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionSlighted, SliderCategory.Social, "CompanionOpinionSlighted", "opinion", -50.0f, 50.0f, -6.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionInsulted, SliderCategory.Social, "CompanionOpinionInsulted", "opinion", -50.0f, 50.0f, -12.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionSocialFight, SliderCategory.Social, "CompanionOpinionSocialFight", "opinion", -50.0f, 50.0f, -20.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionBlessed, SliderCategory.Social, "CompanionOpinionBlessed", "opinion", -50.0f, 50.0f, 10.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionMended, SliderCategory.Social, "CompanionOpinionMended", "opinion", -50.0f, 50.0f, 15.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionHeroDefended, SliderCategory.Social, "CompanionOpinionHeroDefended", "opinion", -50.0f, 50.0f, 8.0f));
        Register(new SliderDefinition(SliderId.CompanionOpinionWitnessedDeath, SliderCategory.Social, "CompanionOpinionWitnessedDeath", "opinion", -50.0f, 50.0f, -6.0f));
        Register(new SliderDefinition(SliderId.CompanionNeedSeekThreshold, SliderCategory.Social, "CompanionNeedSeekThreshold", "ratio", 0.05f, 0.9f, 0.3f));
        Register(new SliderDefinition(SliderId.CompanionWalkSpeed, SliderCategory.Social, "CompanionWalkSpeed", "m/s", 0.3f, 6.0f, 1.4f));

        // Foveated Detail (910 - 926): mesh detail from the observer gaze cone, acuity curve and gaze motion.
        Register(new SliderDefinition(SliderId.FoveaDetailEnabled, SliderCategory.Material, "FoveaDetailEnabled", "flag", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.FoveaConeHalfAngle, SliderCategory.Material, "FoveaConeHalfAngle", "deg", 1.0f, 30.0f, 5.0f));
        Register(new SliderDefinition(SliderId.FoveaAcuityHalfEccentricity, SliderCategory.Material, "FoveaAcuityHalfEccentricity", "deg", 0.5f, 10.0f, 2.0f));
        Register(new SliderDefinition(SliderId.FoveaLevel1MinAcuity, SliderCategory.Material, "FoveaLevel1MinAcuity", "ratio", 0.01f, 1.0f, 0.1f));
        Register(new SliderDefinition(SliderId.FoveaHysteresisMarginAngle, SliderCategory.Material, "FoveaHysteresisMarginAngle", "deg", 0.0f, 5.0f, 1.0f));
        Register(new SliderDefinition(SliderId.FoveaHysteresisPixelMargin, SliderCategory.Material, "FoveaHysteresisPixelMargin", "ratio", 0.0f, 0.9f, 0.15f));
        Register(new SliderDefinition(SliderId.FoveaSaccadeSpeed, SliderCategory.Material, "FoveaSaccadeSpeed", "deg/s", 10.0f, 720.0f, 90.0f));
        Register(new SliderDefinition(SliderId.FoveaFastTravelSpeed, SliderCategory.Material, "FoveaFastTravelSpeed", "m/s", 1.0f, 100.0f, 15.0f));
        Register(new SliderDefinition(SliderId.FoveaSettleTime, SliderCategory.Material, "FoveaSettleTime", "s", 0.0f, 2.0f, 0.25f));
        Register(new SliderDefinition(SliderId.FoveaLevel0Budget, SliderCategory.Material, "FoveaLevel0Budget", "targets", 0.0f, 4096.0f, 64.0f));
        Register(new SliderDefinition(SliderId.FoveaLevel1Budget, SliderCategory.Material, "FoveaLevel1Budget", "targets", 0.0f, 4096.0f, 512.0f));
        Register(new SliderDefinition(SliderId.FoveaLevel0MinPixelsPerVoxel, SliderCategory.Material, "FoveaLevel0MinPixelsPerVoxel", "px", 0.0f, 64.0f, 2.0f));
        Register(new SliderDefinition(SliderId.FoveaLevel1MinPixelsPerVoxel, SliderCategory.Material, "FoveaLevel1MinPixelsPerVoxel", "px", 0.0f, 64.0f, 0.5f));
        Register(new SliderDefinition(SliderId.FoveaCoarseResidualScale, SliderCategory.Material, "FoveaCoarseResidualScale", "ratio", 1.0f, 100.0f, 4.0f));
        Register(new SliderDefinition(SliderId.FoveaReselectInterval, SliderCategory.Material, "FoveaReselectInterval", "ticks", 1.0f, 120.0f, 10.0f));
        Register(new SliderDefinition(SliderId.FoveaMaxRemeshPerSelect, SliderCategory.Material, "FoveaMaxRemeshPerSelect", "chunks", 0.0f, 256.0f, 16.0f));
        // --- Mobile Voxel Platforms (850 - 869): giant crab, ship and airship hulls ---
        Register(new SliderDefinition(SliderId.MobilePlatformGravity, SliderCategory.Material, "MobilePlatformGravity", "m/s2", 9.81f, 40.0f, 9.81f));
        Register(new SliderDefinition(SliderId.MobileHullWaterDrag, SliderCategory.Material, "MobileHullWaterDrag", "1/s", 0.1f, 8.0f, 1.2f));
        Register(new SliderDefinition(SliderId.MobileBuoyancySampleCount, SliderCategory.Material, "MobileBuoyancySampleCount", "points", 16.0f, 32.0f, 16.0f));
        Register(new SliderDefinition(SliderId.MobileHullContactSpacing, SliderCategory.Material, "MobileHullContactSpacing", "m", 0.25f, 1.0f, 1.0f));
        Register(new SliderDefinition(SliderId.CrabLegCount, SliderCategory.Biology, "CrabLegCount", "legs", 4.0f, 12.0f, 8.0f));
        Register(new SliderDefinition(SliderId.CrabLegLengthRatio, SliderCategory.Biology, "CrabLegLengthRatio", "leg length / deck width", 0.3f, 1.5f, 0.6f));
        Register(new SliderDefinition(SliderId.CrabStrideRatio, SliderCategory.Biology, "CrabStrideRatio", "stride / leg length", 0.2f, 1.2f, 0.7f));
        Register(new SliderDefinition(SliderId.CrabFroudeNumber, SliderCategory.Biology, "CrabFroudeNumber", "v^2 / (g L)", 0.02f, 0.5f, 0.2f));
        Register(new SliderDefinition(SliderId.CrabDutyFactor, SliderCategory.Biology, "CrabDutyFactor", "stance / cycle", 0.5f, 0.9f, 0.6f));
        Register(new SliderDefinition(SliderId.CrabBodyClearanceRatio, SliderCategory.Biology, "CrabBodyClearanceRatio", "body height / leg length", 0.2f, 0.9f, 0.6f));
        Register(new SliderDefinition(SliderId.CrabMaxDeckTilt, SliderCategory.Biology, "CrabMaxDeckTilt", "deg", 2.0f, 35.0f, 30.0f));
        Register(new SliderDefinition(SliderId.NomadWaypointCount, SliderCategory.Ecology, "NomadWaypointCount", "waypoints", 2.0f, 16.0f, 6.0f));
        Register(new SliderDefinition(SliderId.NomadLegDistanceStrides, SliderCategory.Ecology, "NomadLegDistanceStrides", "strides", 2.0f, 40.0f, 8.0f));
        Register(new SliderDefinition(SliderId.NomadFatiguePerSecond, SliderCategory.Ecology, "NomadFatiguePerSecond", "need/s", 0.001f, 0.5f, 0.01f));
        Register(new SliderDefinition(SliderId.NomadRecoveryPerSecond, SliderCategory.Ecology, "NomadRecoveryPerSecond", "need/s", 0.001f, 0.5f, 0.05f));
        Register(new SliderDefinition(SliderId.NomadRestThreshold, SliderCategory.Ecology, "NomadRestThreshold", "need [0..1]", 0.3f, 1.0f, 0.8f));
        Register(new SliderDefinition(SliderId.NomadResumeThreshold, SliderCategory.Ecology, "NomadResumeThreshold", "need [0..1]", 0.0f, 0.7f, 0.2f));
        Register(new SliderDefinition(SliderId.CombatPinnedWallGap, SliderCategory.Biology, "CombatPinnedWallGap", "m", 0.0f, 1.0f, 0.375f));
        // --- Builder Crew: Scaffolds and Quarry Supply Loop (870 - 874) ---
        Register(new SliderDefinition(SliderId.BuilderReachAboveFeet, SliderCategory.Social, "BuilderReachAboveFeet", "blocks", 1.0f, 6.0f, 3.0f));
        Register(new SliderDefinition(SliderId.BuilderScaffoldsEnabled, SliderCategory.Social, "BuilderScaffoldsEnabled", "0/1", 0.0f, 1.0f, 1.0f));
        Register(new SliderDefinition(SliderId.BuilderQuarryEnabled, SliderCategory.Social, "BuilderQuarryEnabled", "0/1", 0.0f, 1.0f, 1.0f));
        Register(new SliderDefinition(SliderId.BuilderQuarrySearchRadius, SliderCategory.Social, "BuilderQuarrySearchRadius", "blocks", 4.0f, 48.0f, 24.0f));
        Register(new SliderDefinition(SliderId.BuilderNoSourceRetryCycles, SliderCategory.Social, "BuilderNoSourceRetryCycles", "work cycles", 10.0f, 2000.0f, 200.0f));

        // --- Grapple Hook and Surface-Friction Climbing (950 - 969) ---
        Register(new SliderDefinition(SliderId.GrappleHookMass, SliderCategory.Material, "GrappleHookMass", "kg", 0.2f, 5.0f, 1.2f));
        Register(new SliderDefinition(SliderId.GrappleLaunchSpeed, SliderCategory.Material, "GrappleLaunchSpeed", "m/s", 2.0f, 40.0f, 14.0f));
        Register(new SliderDefinition(SliderId.GrappleMaxRopeLength, SliderCategory.Material, "GrappleMaxRopeLength", "m", 2.0f, 100.0f, 30.0f));
        Register(new SliderDefinition(SliderId.GrappleRopeBreakingStrength, SliderCategory.Material, "GrappleRopeBreakingStrength", "N", 500.0f, 60000.0f, 12000.0f));
        Register(new SliderDefinition(SliderId.GrappleTineWidth, SliderCategory.Material, "GrappleTineWidth", "m", 0.002f, 0.03f, 0.006f));
        Register(new SliderDefinition(SliderId.GrappleTineWedgeSlope, SliderCategory.Material, "GrappleTineWedgeSlope", "ratio", 0.05f, 1.0f, 0.3f));
        Register(new SliderDefinition(SliderId.GrappleTineLength, SliderCategory.Material, "GrappleTineLength", "m", 0.02f, 0.3f, 0.12f));
        Register(new SliderDefinition(SliderId.GrappleTineCount, SliderCategory.Material, "GrappleTineCount", "count", 1.0f, 6.0f, 3.0f));
        Register(new SliderDefinition(SliderId.GrappleMinBiteDepth, SliderCategory.Material, "GrappleMinBiteDepth", "m", 0.005f, 0.1f, 0.025f));
        Register(new SliderDefinition(SliderId.GrappleBounceRestitution, SliderCategory.Material, "GrappleBounceRestitution", "ratio", 0.0f, 0.9f, 0.3f));
        Register(new SliderDefinition(SliderId.GrappleArmPower, SliderCategory.Material, "GrappleArmPower", "W", 50.0f, 1500.0f, 300.0f));
        Register(new SliderDefinition(SliderId.GrappleMaxHandSpeed, SliderCategory.Material, "GrappleMaxHandSpeed", "m/s", 0.2f, 4.0f, 1.5f));
        Register(new SliderDefinition(SliderId.GrappleHookDragArea, SliderCategory.Material, "GrappleHookDragArea", "m2", 0.0005f, 0.05f, 0.004f));
        Register(new SliderDefinition(SliderId.ClimbGripNormalForce, SliderCategory.Material, "ClimbGripNormalForce", "N", 200.0f, 4000.0f, 1200.0f));
        Register(new SliderDefinition(SliderId.ClimbMaxSpeed, SliderCategory.Material, "ClimbMaxSpeed", "m/s", 0.1f, 2.0f, 0.6f));
        Register(new SliderDefinition(SliderId.ClimbFallGripRatio, SliderCategory.Material, "ClimbFallGripRatio", "ratio", 0.1f, 0.99f, 0.6f));
        Register(new SliderDefinition(SliderId.ClimbStaminaSeconds, SliderCategory.Material, "ClimbStaminaSeconds", "s", 10.0f, 600.0f, 90.0f));
        Register(new SliderDefinition(SliderId.ClimbStaminaRecoverySeconds, SliderCategory.Material, "ClimbStaminaRecoverySeconds", "s", 5.0f, 300.0f, 30.0f));
        Register(new SliderDefinition(SliderId.HistoryCapitalMinSpacing, SliderCategory.Social, "HistoryCapitalMinSpacing", "m", 0f, 400f, 160f));
        Register(new SliderDefinition(SliderId.HistoryWarChance, SliderCategory.Social, "HistoryWarChance", "chance per year", 0f, 0.85f, 0.17f)); // below the 0.88 relic band of the same yearly roll
        Register(new SliderDefinition(SliderId.HistorySurvivorFraction, SliderCategory.Social, "HistorySurvivorFraction", "fraction", 0.01f, 1.0f, 0.3f));
        Register(new SliderDefinition(SliderId.EvolutionTemperatureWeight, SliderCategory.Biology, "EvolutionTemperatureWeight", "ratio", 0.0f, 2.0f, 1.0f));
        Register(new SliderDefinition(SliderId.EvolutionAltitudeWeight, SliderCategory.Biology, "EvolutionAltitudeWeight", "ratio", 0.0f, 2.0f, 0.5f));
        Register(new SliderDefinition(SliderId.EvolutionHazardWeight, SliderCategory.Biology, "EvolutionHazardWeight", "ratio", 0.0f, 2.0f, 0.5f));
        Register(new SliderDefinition(SliderId.EvolutionFoodWeight, SliderCategory.Biology, "EvolutionFoodWeight", "ratio", 0.0f, 2.0f, 0.5f));
        Register(new SliderDefinition(SliderId.EvolutionLizardLifespanYears, SliderCategory.Biology, "EvolutionLizardLifespanYears", "years", 2.0f, 60.0f, 12.0f));
        Register(new SliderDefinition(SliderId.EvolutionLizardGeneRange, SliderCategory.Biology, "EvolutionLizardGeneRange", "fraction of spawn value", 0.05f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.EvolutionEffectiveToCensusRatio, SliderCategory.Biology, "EvolutionEffectiveToCensusRatio", "Ne / N", 0.01f, 1.0f, 0.1f));
        Register(new SliderDefinition(SliderId.ElvenCanopyFoodPerTree, SliderCategory.Ecology, "ElvenCanopyFoodPerTree", "full meals", 0.5f, 50.0f, 6.0f));
        Register(new SliderDefinition(SliderId.ElvenCanopyFoodRegrowHours, SliderCategory.Ecology, "ElvenCanopyFoodRegrowHours", "h (empty to full, full leaves, full light)", 0.02f, 24.0f, 0.05f));
        Register(new SliderDefinition(SliderId.ElvenGroundFoodRatio, SliderCategory.Ecology, "ElvenGroundFoodRatio", "ratio to one tree store", 0.0f, 20.0f, 4.0f));
        Register(new SliderDefinition(SliderId.ElvenGroundFoodRegrowHours, SliderCategory.Ecology, "ElvenGroundFoodRegrowHours", "h (empty to full)", 0.02f, 48.0f, 0.25f));
        // Human Castles (930 - 949)
        Register(new SliderDefinition(SliderId.HumanCastleEnabled, SliderCategory.Material, "HumanCastleEnabled", "flag", 0f, 1f, 0f));
        Register(new SliderDefinition(SliderId.HumanCastlePopulation, SliderCategory.Social, "HumanCastlePopulation", "people", 2f, 64f, 12f));
        Register(new SliderDefinition(SliderId.HumanCastleWardAreaPerPerson, SliderCategory.Material, "HumanCastleWardAreaPerPerson", "m2 per person", 10f, 200f, 40f));
        Register(new SliderDefinition(SliderId.HumanCastleKeepAreaPerPerson, SliderCategory.Material, "HumanCastleKeepAreaPerPerson", "m2 per person", 2f, 40f, 6f));
        Register(new SliderDefinition(SliderId.HumanCastleKeepFloors, SliderCategory.Material, "HumanCastleKeepFloors", "floors", 2f, 8f, 3f));
        Register(new SliderDefinition(SliderId.HumanCastleKeepFloorHeight, SliderCategory.Material, "HumanCastleKeepFloorHeight", "m", 3f, 8f, 4f));
        Register(new SliderDefinition(SliderId.HumanCastleWallHeight, SliderCategory.Material, "HumanCastleWallHeight", "m", 4f, 20f, 7f));
        Register(new SliderDefinition(SliderId.HumanCastleWallThickness, SliderCategory.Material, "HumanCastleWallThickness", "m", 2f, 5f, 2f));
        Register(new SliderDefinition(SliderId.HumanCastleMerlonWidth, SliderCategory.Material, "HumanCastleMerlonWidth", "m", 1f, 4f, 1f));
        Register(new SliderDefinition(SliderId.HumanCastleCrenelGapWidth, SliderCategory.Material, "HumanCastleCrenelGapWidth", "m", 1f, 4f, 1f));
        Register(new SliderDefinition(SliderId.HumanCastleTowerSize, SliderCategory.Material, "HumanCastleTowerSize", "m", 3f, 8f, 4f));
        Register(new SliderDefinition(SliderId.HumanCastleTowerExtraHeight, SliderCategory.Material, "HumanCastleTowerExtraHeight", "m", 1f, 12f, 4f));
        Register(new SliderDefinition(SliderId.HumanCastleGateWidth, SliderCategory.Material, "HumanCastleGateWidth", "m", 2f, 6f, 3f));
        Register(new SliderDefinition(SliderId.HumanCastleGateHeight, SliderCategory.Material, "HumanCastleGateHeight", "m", 3f, 8f, 4f));
        Register(new SliderDefinition(SliderId.HumanCastleSiteMinDistance, SliderCategory.Material, "HumanCastleSiteMinDistance", "m", 32f, 1000f, 160f));
        Register(new SliderDefinition(SliderId.HumanCastleDefensibilityWeight, SliderCategory.Material, "HumanCastleDefensibilityWeight", "ratio", 0f, 10f, 1f));
        Register(new SliderDefinition(SliderId.HumanCastleWaterWeight, SliderCategory.Material, "HumanCastleWaterWeight", "ratio", 0f, 10f, 0.5f));
        Register(new SliderDefinition(SliderId.HumanCastleWalkSpeed, SliderCategory.Social, "HumanCastleWalkSpeed", "m/s", 0.3f, 5f, 1.3f));
        Register(new SliderDefinition(SliderId.HumanCastleCarryCapacity, SliderCategory.Social, "HumanCastleCarryCapacity", "voxels per trip", 1f, 8f, 2f));
        Register(new SliderDefinition(SliderId.HumanCastleMasonSecondsPerVoxel, SliderCategory.Social, "HumanCastleMasonSecondsPerVoxel", "s", 0.1f, 120f, 3f));
        Register(new SliderDefinition(SliderId.TerrainAerialHazeMax, SliderCategory.Thermodynamics, "TerrainAerialHazeMax", "ratio", 0.0f, 1.0f, 0.30f));
        Register(new SliderDefinition(SliderId.TerrainAerialHazeDensity, SliderCategory.Thermodynamics, "TerrainAerialHazeDensity", "1/m", 0.0f, 0.01f, 0.0012f));
        Register(new SliderDefinition(SliderId.GrappleRopeStretchAtBreak, SliderCategory.Material, "GrappleRopeStretchAtBreak", "strain", 0.01f, 0.5f, 0.1f));
        // --- Pre-Play History: voxel ruins of fallen realms (980 - 988) ---
        Register(new SliderDefinition(SliderId.RuinAreaPerPerson, SliderCategory.Social, "RuinAreaPerPerson", "m2 per person", 0.0f, 1.0f, 0.02f));
        Register(new SliderDefinition(SliderId.RuinMinHalfSize, SliderCategory.Social, "RuinMinHalfSize", "m", 1f, 16f, 3f));
        Register(new SliderDefinition(SliderId.RuinMaxHalfSize, SliderCategory.Social, "RuinMaxHalfSize", "m", 2f, 32f, 10f));
        Register(new SliderDefinition(SliderId.RuinOriginalWallHeight, SliderCategory.Social, "RuinOriginalWallHeight", "m", 1f, 12f, 5f));
        Register(new SliderDefinition(SliderId.RuinWallLossPerCentury, SliderCategory.Social, "RuinWallLossPerCentury", "m per 100 years", 0.0f, 5.0f, 1.0f));
        Register(new SliderDefinition(SliderId.RuinMaxVoxels, SliderCategory.Social, "RuinMaxVoxels", "voxels", 64f, 16384f, 2048f));
        Register(new SliderDefinition(SliderId.RuinTimberLifetimeYears, SliderCategory.Social, "RuinTimberLifetimeYears", "years", 10f, 2000f, 300f));
        Register(new SliderDefinition(SliderId.RuinSiteMargin, SliderCategory.Social, "RuinSiteMargin", "m", 0f, 256f, 48f));
        Register(new SliderDefinition(SliderId.RuinsPerWorldCap, SliderCategory.Social, "RuinsPerWorldCap", "ruins", 0f, 256f, 64f));
        // --- Creature possession: the player plays as a creature (990 - 1009) ---
        Register(new SliderDefinition(SliderId.PossessionTrotFroudeNumber, SliderCategory.Biology, "PossessionTrotFroudeNumber", "Froude number v^2/(g h) of the default gait, h = body height", 0.1f, 3f, 1f));
        Register(new SliderDefinition(SliderId.PossessionSprintFroudeNumber, SliderCategory.Biology, "PossessionSprintFroudeNumber", "Froude number v^2/(g h) with Shift held", 0.5f, 6f, 3f));
        Register(new SliderDefinition(SliderId.PossessionJumpHeightPerBodyHeight, SliderCategory.Biology, "PossessionJumpHeightPerBodyHeight", "jump height / body height", 0f, 5f, 2f));
        Register(new SliderDefinition(SliderId.PossessionStepHeightPerBodyHeight, SliderCategory.Biology, "PossessionStepHeightPerBodyHeight", "step-up height / body height (the collider limits it to 1 voxel)", 0f, 5f, 3f));
        Register(new SliderDefinition(SliderId.PossessionBodyWidthPerHeight, SliderCategory.Biology, "PossessionBodyWidthPerHeight", "collision box width / body height", 0.3f, 4f, 1.2f));
        Register(new SliderDefinition(SliderId.PossessionHungerPerSecond, SliderCategory.Biology, "PossessionHungerPerSecond", "hunger fraction per s at body size 1 (Kleiber: x size^0.75)", 0f, 0.05f, 0.002f));
        Register(new SliderDefinition(SliderId.PossessionGrowthSecondsToAdult, SliderCategory.Biology, "PossessionGrowthSecondsToAdult", "s from hatchling to adult while fed", 10f, 36000f, 600f));
        Register(new SliderDefinition(SliderId.PossessionGrowthMaxHunger, SliderCategory.Biology, "PossessionGrowthMaxHunger", "hunger fraction above which growth stops", 0f, 1f, 0.8f));
        Register(new SliderDefinition(SliderId.PossessionHatchlingSizeFraction, SliderCategory.Biology, "PossessionHatchlingSizeFraction", "hatchling body size / adult body size", 0.05f, 1f, 0.4f));
        Register(new SliderDefinition(SliderId.PossessionPointsPerSurvivedMinute, SliderCategory.Biology, "PossessionPointsPerSurvivedMinute", "adaptation points per minute alive and not starving", 0f, 20f, 1f));
        Register(new SliderDefinition(SliderId.PossessionPointsPerMeal, SliderCategory.Biology, "PossessionPointsPerMeal", "adaptation points per eaten prey", 0f, 20f, 2f));
        Register(new SliderDefinition(SliderId.PossessionAdaptCostPoints, SliderCategory.Biology, "PossessionAdaptCostPoints", "adaptation points for one /adapt step", 0f, 50f, 2f));
        Register(new SliderDefinition(SliderId.PossessionAdaptGeneStep, SliderCategory.Biology, "PossessionAdaptGeneStep", "change of the lineage gene for one /adapt step", 0.001f, 0.5f, 0.05f));
        Register(new SliderDefinition(SliderId.PossessionBiteReachPerBodyHeight, SliderCategory.Biology, "PossessionBiteReachPerBodyHeight", "bite reach / body height", 0.5f, 10f, 3f));
        Register(new SliderDefinition(SliderId.PossessionMealSatiationPerMassRatio, SliderCategory.Biology, "PossessionMealSatiationPerMassRatio", "hunger removed per (prey mass / own mass)", 0f, 5f, 1f));
        Register(new SliderDefinition(SliderId.PossessionEatMinHunger, SliderCategory.Biology, "PossessionEatMinHunger", "hunger fraction below which the creature does not eat", 0f, 1f, 0.05f));
        Register(new SliderDefinition(SliderId.PossessionOffspringStartHunger, SliderCategory.Biology, "PossessionOffspringStartHunger", "hunger fraction of a new hatchling", 0f, 1f, 0.3f));
        Register(new SliderDefinition(SliderId.PossessionCameraDistancePerBodyHeight, SliderCategory.Biology, "PossessionCameraDistancePerBodyHeight", "third-person camera distance / body height (3.5: the body fills about a fifth of a 75 degree view)", 1f, 30f, 3.5f));
        Register(new SliderDefinition(SliderId.PossessionCameraHeightPerBodyHeight, SliderCategory.Biology, "PossessionCameraHeightPerBodyHeight", "camera height above the body centre / body height", 0f, 10f, 1f));
        Register(new SliderDefinition(SliderId.PossessionStarvationSeconds, SliderCategory.Biology, "PossessionStarvationSeconds", "seconds at zero energy (hunger 100%) before the possessed creature dies", 1f, 3600f, 120f));
        Register(new SliderDefinition(SliderId.PossessionCameraMinDistancePerBodyHeight, SliderCategory.Biology, "PossessionCameraMinDistancePerBodyHeight", "closest third-person camera distance / body height (the camera rises or orbits instead)", 0.5f, 10f, 1.5f));
        Register(new SliderDefinition(SliderId.PossessionMinScreenHeightFraction, SliderCategory.Biology, "PossessionMinScreenHeightFraction", "smallest share of the view height the possessed body must fill to count as clearly visible", 0.01f, 0.9f, 0.08f));
        Register(new SliderDefinition(SliderId.PossessionFoodSearchRadiusMeters, SliderCategory.Biology, "PossessionFoodSearchRadiusMeters", "horizontal reach of the possessed creature's search for food it can walk to (m)", 4f, 64f, 32f));
        Register(new SliderDefinition(SliderId.PossessionFoodSearchHeightMeters, SliderCategory.Biology, "PossessionFoodSearchHeightMeters", "vertical reach of the food search above and below the creature (m)", 2f, 48f, 16f));
        Register(new SliderDefinition(SliderId.PossessionRouteStuckSeconds, SliderCategory.Biology, "PossessionRouteStuckSeconds", "walking time with no approach to the next food route node before that route edge counts as failed (s)", 0.5f, 30f, 3f));
        Register(new SliderDefinition(SliderId.PossessionRouteMaxFailedPlans, SliderCategory.Biology, "PossessionRouteMaxFailedPlans", "failed food routes before the HUD reports no route (count)", 1f, 20f, 4f));
        Register(new SliderDefinition(SliderId.PossessionClingAdhesionPascals, SliderCategory.Biology, "PossessionClingAdhesionPascals", "toe pad adhesion per m2 of body footprint (Pa): a possessed body holds a wall or a ceiling when adhesion x footprint >= weight (m g); weight grows with size^3, the footprint with size^2, so a large body falls off", 0f, 20000f, 1800f));
        Register(new SliderDefinition(SliderId.PossessionClimbSpeedPerGaitSpeed, SliderCategory.Biology, "PossessionClimbSpeedPerGaitSpeed", "speed on a wall or a ceiling / speed on the floor in the same gait (trot or sprint)", 0.05f, 1f, 0.6f));
        Register(new SliderDefinition(SliderId.PossessionGripReachPerBodyHeight, SliderCategory.Biology, "PossessionGripReachPerBodyHeight", "how far the claws reach to a voxel face to hold it / body height (an edge is gone round, a face out of reach is let go)", 0.02f, 0.5f, 0.15f));
        Register(new SliderDefinition(SliderId.PossessionWingAdaptCostPoints, SliderCategory.Biology, "PossessionWingAdaptCostPoints", "adaptation points for /adapt wings (the forelimbs become wings; the trait passes to the offspring)", 0f, 50f, 2f));
        Register(new SliderDefinition(SliderId.PossessionWingSpanPerBodyHeight, SliderCategory.Biology, "PossessionWingSpanPerBodyHeight", "wing span tip to tip / body height", 0.5f, 10f, 4f));
        Register(new SliderDefinition(SliderId.PossessionWingChordPerBodyHeight, SliderCategory.Biology, "PossessionWingChordPerBodyHeight", "mean wing chord (front to back) / body height; wing area = span x chord, so it grows with size^2 and the weight with size^3", 0.05f, 3f, 0.8f));
        Register(new SliderDefinition(SliderId.PossessionWingMaxLiftCoefficient, SliderCategory.Biology, "PossessionWingMaxLiftCoefficient", "maximum lift coefficient of the wing: lift = 1/2 x air density x airspeed^2 x wing area x this", 0.2f, 3f, 1.6f));
        Register(new SliderDefinition(SliderId.PossessionWingLiftToDragRatio, SliderCategory.Biology, "PossessionWingLiftToDragRatio", "lift / drag of the wing: the glide ratio; flap thrust = stroke force / this; drag = lift at the airspeed / this", 1f, 30f, 8f));
        Register(new SliderDefinition(SliderId.PossessionWingStrokeAirspeed, SliderCategory.Biology, "PossessionWingStrokeAirspeed", "air speed over the wing from one flap stroke (m/s); stroke force = 1/2 x air density x this^2 x wing area x max lift coefficient; a body takes off only when the stroke force >= m g", 1f, 80f, 24f));
        Register(new SliderDefinition(SliderId.PossessionWingStallLiftFraction, SliderCategory.Biology, "PossessionWingStallLiftFraction", "share of the lift that a gliding wing keeps below its stall speed (the speed where the lift at the max coefficient equals the weight)", 0f, 1f, 0.3f));
        Register(new SliderDefinition(SliderId.PossessionFlightEnergyJoulesPerKg, SliderCategory.Biology, "PossessionFlightEnergyJoulesPerKg", "flap work that empties a full stomach, per kg of body mass (J/kg); a flap costs stroke force x stroke air speed per second", 1000f, 1000000f, 100000f));
        Register(new SliderDefinition(SliderId.PossessionWingGripAreaFraction, SliderCategory.Biology, "PossessionWingGripAreaFraction", "wings as extra legs: share of the wing area whose folded hands and membrane grip a wall or a ceiling; adhesion x (footprint + this x wing area) must carry the body and wing weight", 0f, 1f, 0.5f));
        Register(new SliderDefinition(SliderId.PossessionWingArealMassKgPerM2, SliderCategory.Biology, "PossessionWingArealMassKgPerM2", "mass of the wings per m2 of wing area (kg/m2): the body carries it in the air and on a wall (1: about 7% of the White Lizard's mass)", 0f, 10f, 1f));
        Register(new SliderDefinition(SliderId.EcologyDenStartRetryTicks, SliderCategory.Ecology, "EcologyDenStartRetryTicks", "ticks", 0.0f, 3600.0f, 300.0f));
        Register(new SliderDefinition(SliderId.EcologyDenSearchCellsPerTick, SliderCategory.Ecology, "EcologyDenSearchCellsPerTick", "cells", 16.0f, 4096.0f, 256.0f));
        Register(new SliderDefinition(SliderId.CrabDeckWidth, SliderCategory.Biology, "CrabDeckWidth", "voxels", 8.0f, 32.0f, 16.0f));
        Register(new SliderDefinition(SliderId.CrabDeckLength, SliderCategory.Biology, "CrabDeckLength", "voxels", 8.0f, 32.0f, 12.0f));
        Register(new SliderDefinition(SliderId.CrabSpawnAtStart, SliderCategory.Biology, "CrabSpawnAtStart", "0 off, 1 on", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.BuilderQuarryGiveUpFactor, SliderCategory.Social, "BuilderQuarryGiveUpFactor", "x expected strikes", 1.5f, 20.0f, 4.0f));
        Register(new SliderDefinition(SliderId.BuilderStockpileDrySearchRadius, SliderCategory.Social, "BuilderStockpileDrySearchRadius", "blocks", 2.0f, 48.0f, 16.0f));
        Register(new SliderDefinition(SliderId.BuilderReachHorizontalMeters, SliderCategory.Social, "BuilderReachHorizontalMeters", "m", 1.2f, 6.0f, 2.2f));
        Register(new SliderDefinition(SliderId.ElvenNeedUrgencyFloor, SliderCategory.Biology, "ElvenNeedUrgencyFloor", "need fraction (below it the need comes first)", 0.0f, 0.9f, 0.25f));
        Register(new SliderDefinition(SliderId.ElvenNightSongDrainRatio, SliderCategory.Biology, "ElvenNightSongDrainRatio", "ratio of the day drain in full darkness", 0.0f, 1.0f, 0.25f));
        Register(new SliderDefinition(SliderId.ElvenBirthFoodMealsPerElf, SliderCategory.Biology, "ElvenBirthFoodMealsPerElf", "stored meals per elf for a birth", 0.0f, 20.0f, 2.0f));
        Register(new SliderDefinition(SliderId.EcologyStormStaticWindowSeconds, SliderCategory.Ecology, "EcologyStormStaticWindowSeconds", "s", 30.0f, 3600.0f, 300.0f));
        Register(new SliderDefinition(SliderId.StreamingGenerationThreads, SliderCategory.Material, "StreamingGenerationThreads", "threads (1 = single thread, the default; 0 = auto: half the processors, 1 to 4)", 0.0f, 8.0f, 1.0f));
        Register(new SliderDefinition(SliderId.FoveaBudgetHoldMargin, SliderCategory.Material, "FoveaBudgetHoldMargin", "ratio", 0.0f, 4.0f, 0.5f));
        // --- NPC economy: markets, merchants, plots (1030 - 1049) ---
        Register(new SliderDefinition(SliderId.MarketProductionValuePerPerson, SliderCategory.Social, "MarketProductionValuePerPerson", "coin of goods per person per year", 0.0f, 10000.0f, 480.0f));
        Register(new SliderDefinition(SliderId.MarketConsumptionValuePerPerson, SliderCategory.Social, "MarketConsumptionValuePerPerson", "coin of goods per person per year", 0.0f, 10000.0f, 400.0f));
        Register(new SliderDefinition(SliderId.MarketPriceElasticity, SliderCategory.Social, "MarketPriceElasticity", "exponent of (need / stock)", 0.1f, 3.0f, 1.0f));
        Register(new SliderDefinition(SliderId.MarketPriceFloorFactor, SliderCategory.Social, "MarketPriceFloorFactor", "x production cost", 0.01f, 1.0f, 0.5f));
        Register(new SliderDefinition(SliderId.MarketPriceCeilingFactor, SliderCategory.Social, "MarketPriceCeilingFactor", "x production cost", 1.0f, 20.0f, 4.0f));
        Register(new SliderDefinition(SliderId.MarketSpoilagePerYear, SliderCategory.Social, "MarketSpoilagePerYear", "fraction of stock per year", 0.0f, 1.0f, 0.25f));
        Register(new SliderDefinition(SliderId.MarketCoinPerPerson, SliderCategory.Social, "MarketCoinPerPerson", "coin", 0.0f, 100000.0f, 500.0f));
        Register(new SliderDefinition(SliderId.MarketPeoplePerMerchant, SliderCategory.Social, "MarketPeoplePerMerchant", "people", 10.0f, 100000.0f, 500.0f));
        Register(new SliderDefinition(SliderId.MarketTradeRadius, SliderCategory.Social, "MarketTradeRadius", "m", 50.0f, 10000.0f, 1200.0f));
        Register(new SliderDefinition(SliderId.MarketLandSampleRadius, SliderCategory.Social, "MarketLandSampleRadius", "m", 16.0f, 512.0f, 64.0f));
        Register(new SliderDefinition(SliderId.MarketMineSampleDepth, SliderCategory.Social, "MarketMineSampleDepth", "m below the surface", 1.0f, 64.0f, 16.0f));
        Register(new SliderDefinition(SliderId.MerchantStartCapital, SliderCategory.Social, "MerchantStartCapital", "coin", 0.0f, 1000000.0f, 4000.0f));
        Register(new SliderDefinition(SliderId.MerchantCarryCapacityKg, SliderCategory.Social, "MerchantCarryCapacityKg", "kg", 1.0f, 10000.0f, 150.0f));
        Register(new SliderDefinition(SliderId.MerchantTravelSpeed, SliderCategory.Social, "MerchantTravelSpeed", "m/s", 0.1f, 50.0f, 1.4f));
        Register(new SliderDefinition(SliderId.MerchantTransportCostPerKgKm, SliderCategory.Social, "MerchantTransportCostPerKgKm", "coin per kg per km", 0.0f, 10.0f, 0.05f));
        Register(new SliderDefinition(SliderId.MerchantUpkeepPerYear, SliderCategory.Social, "MerchantUpkeepPerYear", "coin per year", 0.0f, 100000.0f, 100.0f));
        Register(new SliderDefinition(SliderId.MerchantPlotPrice, SliderCategory.Social, "MerchantPlotPrice", "coin", 0.0f, 10000000.0f, 8000.0f));
        Register(new SliderDefinition(SliderId.MerchantCloseAfterLossYears, SliderCategory.Social, "MerchantCloseAfterLossYears", "years in a row with a loss", 1.0f, 100.0f, 5.0f));
        Register(new SliderDefinition(SliderId.MarketHistoryStepsPerYear, SliderCategory.Social, "MarketHistoryStepsPerYear", "steps per year of the pre-play history (bounds the start-up time)", 0.0f, 12.0f, 1.0f));
        Register(new SliderDefinition(SliderId.MarketCoastPostPopulationShare, SliderCategory.Social, "MarketCoastPostPopulationShare", "fraction of the realm that lives at its coast post", 0.0f, 0.5f, 0.05f));
        Register(new SliderDefinition(SliderId.TreeFellMaxBodyVoxels, SliderCategory.Material, "TreeFellMaxBodyVoxels", "voxels (buffer capacity; a larger tree is not felled)", 64.0f, 16384.0f, 4096.0f));
        Register(new SliderDefinition(SliderId.TreeCanopyReachCells, SliderCategory.Material, "TreeCanopyReachCells", "cells of canopy that fall with the wood", 0.0f, 16.0f, 8.0f));
        Register(new SliderDefinition(SliderId.TreePileSearchCells, SliderCategory.Material, "TreePileSearchCells", "cells one micro-voxel pile may visit", 4.0f, 256.0f, 32.0f));
        Register(new SliderDefinition(SliderId.TreeFallMaxSeconds, SliderCategory.Material, "TreeFallMaxSeconds", "s (time limit of one fall)", 1.0f, 30.0f, 12.0f));
        Register(new SliderDefinition(SliderId.TreeFluidDisplaceSearchCells, SliderCategory.Material, "TreeFluidDisplaceSearchCells", "cells searched for room for displaced fluid", 4.0f, 512.0f, 64.0f));
        Register(new SliderDefinition(SliderId.TreeSectionMaxCells, SliderCategory.Material, "TreeSectionMaxCells", "1 m cells in one trunk section (buffer capacity)", 1.0f, 1024.0f, 256.0f));
        Register(new SliderDefinition(SliderId.TreeSplashFullEnergyJoules, SliderCategory.Material, "TreeSplashFullEnergyJoules", "J of impact energy for the full splash particle count", 1000.0f, 10000000.0f, 200000.0f));
        Register(new SliderDefinition(SliderId.AfterlifeHostKnockoutConsciousness, SliderCategory.Biology, "AfterlifeHostKnockoutConsciousness", "consciousness of a host body below which the host is knocked out and the spirit is thrown out (0..1)", 0.0f, 1.0f, 0.25f));
        Register(new SliderDefinition(SliderId.AfterlifeEnabled, SliderCategory.Biology, "AfterlifeEnabled", "0 off (a dead Hero respawns at the shelter), 1 on (mortal wound, encounter, fate)", 0.0f, 1.0f, 1.0f));
        Register(new SliderDefinition(SliderId.AfterlifeDyingSeconds, SliderCategory.Biology, "AfterlifeDyingSeconds", "s the Hero lies dying before the encounter or the amulet mend", 1.0f, 120.0f, 8.0f));
        Register(new SliderDefinition(SliderId.AfterlifeChoiceSeconds, SliderCategory.Biology, "AfterlifeChoiceSeconds", "s the deity waits for a choice (then the Hero dies for good)", 5.0f, 1800.0f, 120.0f));
        Register(new SliderDefinition(SliderId.AfterlifeRecoverySeconds, SliderCategory.Biology, "AfterlifeRecoverySeconds", "s the Hero lies after an amulet mend before waking", 1.0f, 600.0f, 10.0f));
        Register(new SliderDefinition(SliderId.AfterlifeRecoveryGrowth, SliderCategory.Biology, "AfterlifeRecoveryGrowth", "extra recovery time for each earlier mend, as a fraction of the base time", 0.0f, 10.0f, 1.0f));
        Register(new SliderDefinition(SliderId.AfterlifeMendPartFloor, SliderCategory.Biology, "AfterlifeMendPartFloor", "fraction of full health that an amulet mend gives each destroyed (not severed) part", 0.05f, 1.0f, 0.25f));
        Register(new SliderDefinition(SliderId.AfterlifeMendBloodLossCeiling, SliderCategory.Biology, "AfterlifeMendBloodLossCeiling", "blood loss fraction after an amulet mend, at most", 0.0f, 0.8f, 0.5f));
        Register(new SliderDefinition(SliderId.AfterlifeHealCost, SliderCategory.Social, "AfterlifeHealCost", "faith power that one healing touch spends", 0.0f, 100.0f, 1.0f));
        Register(new SliderDefinition(SliderId.AfterlifeHealCooldownSeconds, SliderCategory.Social, "AfterlifeHealCooldownSeconds", "s between two healing touches", 0.0f, 600.0f, 20.0f));
        Register(new SliderDefinition(SliderId.AfterlifeHealStrength, SliderCategory.Social, "AfterlifeHealStrength", "mending strength of one healing touch (0..1)", 0.0f, 1.0f, 0.6f));
        Register(new SliderDefinition(SliderId.AfterlifeTouchReach, SliderCategory.Biology, "AfterlifeTouchReach", "m: a healing touch or a spirit entering a host needs this contact distance", 0.5f, 6.0f, 2.0f));
        Register(new SliderDefinition(SliderId.AfterlifeSpiritSpeed, SliderCategory.Biology, "AfterlifeSpiritSpeed", "m/s of the floating spirit", 0.5f, 20.0f, 2.5f));
        Register(new SliderDefinition(SliderId.AfterlifeSpiritLeash, SliderCategory.Biology, "AfterlifeSpiritLeash", "m the spirit can go from its body or its last host", 2.0f, 500.0f, 40.0f));
        Register(new SliderDefinition(SliderId.AfterlifeHostAttachSeconds, SliderCategory.Biology, "AfterlifeHostAttachSeconds", "s in a host after which the spirit cannot leave it (0 = never attaches)", 0.0f, 36000.0f, 1800.0f));
        Register(new SliderDefinition(SliderId.AutoSaveIntervalSeconds, SliderCategory.Material, "AutoSaveIntervalSeconds", "s between two auto-saves", 10.0f, 3600.0f, 120.0f));
        Register(new SliderDefinition(SliderId.AutoSaveBackupCount, SliderCategory.Material, "AutoSaveBackupCount", "backup files kept (the oldest rotates out)", 1.0f, 8.0f, 3.0f));
        Register(new SliderDefinition(SliderId.AutoSaveBackupSpacingSeconds, SliderCategory.Material, "AutoSaveBackupSpacingSeconds", "s between two backups, at least", 30.0f, 7200.0f, 300.0f));
        Register(new SliderDefinition(SliderId.AutoSaveOfferDeaths, SliderCategory.Material, "AutoSaveOfferDeaths", "true deaths within the window that offer a backup", 1.0f, 10.0f, 2.0f));
        Register(new SliderDefinition(SliderId.AutoSaveOfferWindowSeconds, SliderCategory.Material, "AutoSaveOfferWindowSeconds", "s window for the quick deaths", 10.0f, 7200.0f, 600.0f));
        Register(new SliderDefinition(SliderId.AutoSaveTrappedSeconds, SliderCategory.Material, "AutoSaveTrappedSeconds", "s in a sealed air pocket (no air path to the surface) that offer a backup", 10.0f, 3600.0f, 120.0f));
        Register(new SliderDefinition(SliderId.SkyIslandMaxRadius, SliderCategory.Material, "SkyIslandMaxRadius", "m (a free island is cut to this crown radius)", 3.0f, 18.0f, 5.0f));
        Register(new SliderDefinition(SliderId.SkyIslandMaxKeelDepth, SliderCategory.Material, "SkyIslandMaxKeelDepth", "m (a free island is cut to this keel depth)", 3.0f, 35.0f, 7.0f));
        Register(new SliderDefinition(SliderId.SkyIslandSailWidth, SliderCategory.Material, "SkyIslandSailWidth", "voxels (woven vine sail)", 2.0f, 32.0f, 14.0f));
        Register(new SliderDefinition(SliderId.SkyIslandSailHeight, SliderCategory.Material, "SkyIslandSailHeight", "voxels (woven vine sail)", 2.0f, 32.0f, 14.0f));
        Register(new SliderDefinition(SliderId.SkyIslandSailDragCoefficient, SliderCategory.Material, "SkyIslandSailDragCoefficient", "drag coefficient of the sail", 0.1f, 2.5f, 1.2f));
        Register(new SliderDefinition(SliderId.SkyIslandHullDragCoefficient, SliderCategory.Material, "SkyIslandHullDragCoefficient", "drag coefficient of the island rock in the wind", 0.1f, 2.5f, 1.0f));
        Register(new SliderDefinition(SliderId.SkyIslandFieldDragAlong, SliderCategory.Material, "SkyIslandFieldDragAlong", "1/s per kg of Malachor V: magnetic field drag along the heading", 0.0f, 1.0f, 0.008f));
        Register(new SliderDefinition(SliderId.SkyIslandFieldDragAcross, SliderCategory.Material, "SkyIslandFieldDragAcross", "1/s per kg of Malachor V: magnetic keel drag across the heading", 0.0f, 10.0f, 1.5f));
        Register(new SliderDefinition(SliderId.SkyIslandVerticalDamping, SliderCategory.Material, "SkyIslandVerticalDamping", "1/s: magnetic damping of the bob around the float height", 0.0f, 5.0f, 0.8f));
        Register(new SliderDefinition(SliderId.SkyIslandMaxRudderDegrees, SliderCategory.Material, "SkyIslandMaxRudderDegrees", "degrees", 5.0f, 60.0f, 35.0f));
        Register(new SliderDefinition(SliderId.SkyIslandAnchorDragFactor, SliderCategory.Material, "SkyIslandAnchorDragFactor", "times the field drag while anchored", 1.0f, 200.0f, 30.0f));
        Register(new SliderDefinition(SliderId.SkyIslandSkyCurrentSpeed, SliderCategory.Material, "SkyIslandSkyCurrentSpeed", "m/s of the seeded sky current at island height (added to the weather wind)", 0.0f, 40.0f, 14.0f));
        Register(new SliderDefinition(SliderId.SkyIslandGroundClearance, SliderCategory.Material, "SkyIslandGroundClearance", "m above the terrain surface that the keel must keep", 0.0f, 30.0f, 4.0f));
        Register(new SliderDefinition(SliderId.SkyIslandSpawnSearchRings, SliderCategory.Material, "SkyIslandSpawnSearchRings", "sky cells around the Hero searched for a free island", 1.0f, 16.0f, 6.0f));
        Register(new SliderDefinition(SliderId.SkyIslandHelmReach, SliderCategory.Material, "SkyIslandHelmReach", "m from the Hero feet to the helm for a hand on it", 1.0f, 6.0f, 2.5f));
        Register(new SliderDefinition(SliderId.SkyIslandHelmSailRate, SliderCategory.Material, "SkyIslandHelmSailRate", "sail fraction per s while W or S is held at the helm", 0.05f, 2.0f, 0.5f));
        Register(new SliderDefinition(SliderId.SkyIslandHelmRudderRate, SliderCategory.Material, "SkyIslandHelmRudderRate", "degrees per s while A or D is held at the helm", 5.0f, 180.0f, 45.0f));
        Register(new SliderDefinition(SliderId.SkyIslandRideDriftBound, SliderCategory.Material, "SkyIslandRideDriftBound", "m of Hero drift on the deck that the self-test accepts", 0.01f, 2.0f, 0.25f));
        Register(new SliderDefinition(SliderId.SkyIslandSailHeadroom, SliderCategory.Material, "SkyIslandSailHeadroom", "voxels of air between the deck and the lowest sail row", 2.0f, 6.0f, 3.0f));
        Register(new SliderDefinition(SliderId.VoxelLookFaceVariation, SliderCategory.Material, "VoxelLookFaceVariation", "fraction of tone change between blocks, planks and leaf cells", 0.0f, 0.6f, 0.22f));
        Register(new SliderDefinition(SliderId.VoxelLookEdgeDarkening, SliderCategory.Material, "VoxelLookEdgeDarkening", "fraction of darkening at a built block edge", 0.0f, 0.8f, 0.38f));
        Register(new SliderDefinition(SliderId.VoxelLookEdgeWidth, SliderCategory.Material, "VoxelLookEdgeWidth", "fraction of a block face that the edge darkening covers", 0.01f, 0.4f, 0.12f));
        Register(new SliderDefinition(SliderId.VoxelLookFoliageGapShade, SliderCategory.Material, "VoxelLookFoliageGapShade", "fraction of darkening in the gaps of the leaf clusters", 0.0f, 1.0f, 0.62f));
        Register(new SliderDefinition(SliderId.VoxelLookBarkGrainStrength, SliderCategory.Material, "VoxelLookBarkGrainStrength", "strength of the bark furrows and wood grain", 0.0f, 1.0f, 0.75f));
        Register(new SliderDefinition(SliderId.VoxelLookMicroCellsPerMetre, SliderCategory.Material, "VoxelLookMicroCellsPerMetre", "micro-voxel cells of face detail for each metre", 2.0f, 16.0f, 8.0f));
        Register(new SliderDefinition(SliderId.VoxelLookDetailRange, SliderCategory.Material, "VoxelLookDetailRange", "m (the fine face detail has faded at this distance)", 8.0f, 200.0f, 60.0f));
        Register(new SliderDefinition(SliderId.MerchantPlotSize, SliderCategory.Social, "MerchantPlotSize", "m (side of one store plot)", 7.0f, 31.0f, 9.0f));
        Register(new SliderDefinition(SliderId.MerchantPlotMaxRise, SliderCategory.Social, "MerchantPlotMaxRise", "m (largest height difference of the plot corners; the store foundation levels it)", 0.0f, 8.0f, 2.0f));
        Register(new SliderDefinition(SliderId.MerchantStoreStoreyHeight, SliderCategory.Social, "MerchantStoreStoreyHeight", "m (clear height of one storey: a 2 m door and the sign above it)", 3.0f, 6.0f, 3.0f));
        Register(new SliderDefinition(SliderId.MerchantStoreMaxFloors, SliderCategory.Social, "MerchantStoreMaxFloors", "storeys (one for each plot and each storey the merchant bought, up to this)", 1.0f, 6.0f, 3.0f));
        Register(new SliderDefinition(SliderId.MerchantStoreRichCoinPlots, SliderCategory.Social, "MerchantStoreRichCoinPlots", "plot prices of coin (a merchant this rich builds in stone, one metre taller)", 1.0f, 10000.0f, 20.0f));
        Register(new SliderDefinition(SliderId.MerchantStoreBuildVoxelsPerSecond, SliderCategory.Social, "MerchantStoreBuildVoxelsPerSecond", "voxels per second (a store that grows near the Hero)", 1.0f, 600.0f, 60.0f));
        Register(new SliderDefinition(SliderId.MerchantStoreTreeClearance, SliderCategory.Social, "MerchantStoreTreeClearance", "m (no tree grows this near a store plot)", 0.0f, 32.0f, 8.0f));
        Register(new SliderDefinition(SliderId.MagePeoplePerMage, SliderCategory.Social, "MagePeoplePerMage", "people of all living markets for each wandering mage (few: mages are rare)", 1000.0f, 10000000.0f, 10000.0f));
        Register(new SliderDefinition(SliderId.MageStonesPerYear, SliderCategory.Social, "MageStonesPerYear", "rune stones that one mage carves in a year (it carries them up to the merchant load)", 0.0f, 1000.0f, 24.0f));
        Register(new SliderDefinition(SliderId.MageStaySeconds, SliderCategory.Social, "MageStaySeconds", "s (a mage stays this long at each market of its route before it walks on)", 0.0f, 43200.0f, 1800.0f));
        Register(new SliderDefinition(SliderId.RuneStoneNeedPerPerson, SliderCategory.Social, "RuneStoneNeedPerPerson", "rune stones per person per year (the demand of a market)", 0.0f, 1.0f, 0.002f));
        Register(new SliderDefinition(SliderId.RuneDeepBreathFactor, SliderCategory.Social, "RuneDeepBreathFactor", "x the extra breath of a plain air bladder, for a bladder with the deep-breath rune", 1.0f, 10.0f, 3.0f));
        Register(new SliderDefinition(SliderId.RuneEnchantSeconds, SliderCategory.Social, "RuneEnchantSeconds", "s (the Hero holds still this long to set a rune into an item)", 0.5f, 60.0f, 4.0f));
        Register(new SliderDefinition(SliderId.RuneFarLightFactor, SliderCategory.Social, "RuneFarLightFactor", "x the light range of the Hero, with a far-light rune torch in the backpack", 1.0f, 4.0f, 2.0f));
        Register(new SliderDefinition(SliderId.RuneLodestoneFactor, SliderCategory.Social, "RuneLodestoneFactor", "x the magnetic lift of a plain Malachor V shard, for a shard with the lodestone rune (its mass stays)", 1.0f, 10.0f, 3.0f));

        // --- Spectral Ocean Waves, Deep Abyss & Creature Rigging Criteria (1140 - 1151) ---
        Register(new SliderDefinition(SliderId.OceanWindFetchKm, SliderCategory.Thermodynamics, "OceanWindFetchKm", "km of open water fetch driving wave energy", 0.01f, 50.0f, 12.0f));
        Register(new SliderDefinition(SliderId.OceanWaveSteepness, SliderCategory.Thermodynamics, "OceanWaveSteepness", "trochoidal Gerstner crest steepness [0..0.90]", 0.0f, 0.90f, 0.45f));
        Register(new SliderDefinition(SliderId.OceanSwellAmplitude, SliderCategory.Thermodynamics, "OceanSwellAmplitude", "m multiplier for weather-driven ocean swell height", 0.0f, 12.0f, 1.0f));
        Register(new SliderDefinition(SliderId.OceanRogueSolitonIntensity, SliderCategory.Thermodynamics, "OceanRogueSolitonIntensity", "normalized [0..1] nonlinear KdV rogue soliton wave packet amplitude", 0.0f, 1.0f, 0.0f));
        Register(new SliderDefinition(SliderId.OceanShoreShoalingFactor, SliderCategory.Thermodynamics, "OceanShoreShoalingFactor", "depth shoaling & surf foam multiplier", 0.0f, 2.0f, 1.0f));
        Register(new SliderDefinition(SliderId.AbyssalLightExtinctionK, SliderCategory.Thermodynamics, "AbyssalLightExtinctionK", "1/m Beer-Lambert underwater attenuation coefficient", 0.01f, 0.25f, 0.06f));
        Register(new SliderDefinition(SliderId.HydrostaticCrushTolerance, SliderCategory.Material, "HydrostaticCrushTolerance", "MPa hull or tissue crush resistance under depth pressure", 0.1f, 50.0f, 1.2f));
        Register(new SliderDefinition(SliderId.MarineBioluminescenceDensity, SliderCategory.Ecology, "MarineBioluminescenceDensity", "multiplier for deep-sea flora & fauna bioluminescence", 0.0f, 5.0f, 1.5f));
        Register(new SliderDefinition(SliderId.CreatureAllometricScale, SliderCategory.Biology, "CreatureAllometricScale", "linear length scale factor driving M ~ s^3 and Kleiber M^0.75 metabolism", 0.1f, 25.0f, 1.0f));
        Register(new SliderDefinition(SliderId.CreatureMorphologyVariance, SliderCategory.Biology, "CreatureMorphologyVariance", "normalized [0..1] procedural limb/appendage proportion variance", 0.0f, 1.0f, 0.2f));
        Register(new SliderDefinition(SliderId.CreatureTendonElasticity, SliderCategory.Biology, "CreatureTendonElasticity", "elasticity multiplier scaling tendon spring stiffness (k_eff = k_0 / e)", 0.1f, 5.0f, 1.0f));
        Register(new SliderDefinition(SliderId.CreatureDecapitationShearMultiplier, SliderCategory.Biology, "CreatureDecapitationShearMultiplier", "multiplier scaling anatomical decapitation/sever fracture threshold", 0.05f, 5.0f, 1.0f));

        // --- Orb Familiar, Birth Age-Up, Cliff-Dump Portal & Spellcraft Disparity (1152 - 1161) ---
        Register(new SliderDefinition(SliderId.AgeBond, SliderCategory.Biology, "AgeBond", "years (coming-of-age threshold when the orb familiar bonds and unlocks active abilities and origin-portal quest)", 1.0f, 30.0f, 16.0f));
        Register(new SliderDefinition(SliderId.AgeOpenWorld, SliderCategory.Biology, "AgeOpenWorld", "years (adulthood threshold for open-world departure and Narrative Director activation)", 1.0f, 40.0f, 18.0f));
        Register(new SliderDefinition(SliderId.OrbBirthSlideshowSecondsPerStage, SliderCategory.Biology, "OrbBirthSlideshowSecondsPerStage", "s per AI-generated age-up slideshow stage during mandatory fresh birth intro", 0.5f, 30.0f, 3.0f));
        Register(new SliderDefinition(SliderId.OrbCliffDumpIdleThresholdTicks, SliderCategory.Material, "OrbCliffDumpIdleThresholdTicks", "ticks of low-CPU idle budget cadence between cliff-dump portal ejections", 1.0f, 600.0f, 30.0f));
        Register(new SliderDefinition(SliderId.OrbCliffDumpMaxBatch, SliderCategory.Material, "OrbCliffDumpMaxBatch", "items or blocks maximum ejected per idle-tick cliff-dump portal pulse", 1.0f, 64.0f, 8.0f));
        Register(new SliderDefinition(SliderId.OrbCliffDumpSearchRadiusM, SliderCategory.Material, "OrbCliffDumpSearchRadiusM", "m horizontal search radius around hero to locate a cliff-facing dump portal ledge", 4.0f, 128.0f, 32.0f));
        Register(new SliderDefinition(SliderId.OrbCliffDumpMinDropMeters, SliderCategory.Material, "OrbCliffDumpMinDropMeters", "m minimum vertical air drop below portal mouth to qualify as a cliff drop-off", 2.0f, 32.0f, 4.0f));
        Register(new SliderDefinition(SliderId.OrbSpellcraftSynergyMultiplier, SliderCategory.Social, "OrbSpellcraftSynergyMultiplier", "x combinatorial spellcraft synergy multiplier granted to an orb-bonded caster", 1.0f, 5.0f, 1.85f));
        Register(new SliderDefinition(SliderId.NpcWizardSpellEfficiency, SliderCategory.Social, "NpcWizardSpellEfficiency", "fractional spellcraft efficiency of unbonded NPC wizards relative to orb-bonded lineage", 0.05f, 1.0f, 0.42f));
        Register(new SliderDefinition(SliderId.OrbSpellcraftDescendantDecay, SliderCategory.Social, "OrbSpellcraftDescendantDecay", "per-generation retention factor (0..1) of First-Soul orb spellcraft resonance in descendants", 0.25f, 1.0f, 0.88f));

        // --- Orb Familiar Regeneration, Image-Only Comm & 40m Rescue/Possession (1162 - 1170) ---
        Register(new SliderDefinition(SliderId.OrbRegenHpPerSecond, SliderCategory.Biology, "OrbRegenHpPerSecond", "HP per second restored to damaged non-severed parts while out of combat and not jumping", 0.05f, 25.0f, 1.25f));
        Register(new SliderDefinition(SliderId.OrbCombatCooldownSeconds, SliderCategory.Biology, "OrbCombatCooldownSeconds", "s after last strike or attack before the Hero counts as out of combat for orb regeneration", 0.5f, 60.0f, 6.0f));
        Register(new SliderDefinition(SliderId.OrbStabilizeBleedDecayPerSecond, SliderCategory.Biology, "OrbStabilizeBleedDecayPerSecond", "ml/tick per second by which the orb clamps open wound bleeding on an incapacitated/dead body", 0.05f, 10.0f, 0.50f));
        Register(new SliderDefinition(SliderId.OrbImageDisplaySeconds, SliderCategory.Social, "OrbImageDisplaySeconds", "s each curated image-only orb communication frame remains displayed", 1.0f, 30.0f, 4.5f));
        Register(new SliderDefinition(SliderId.OrbImageCooldownSeconds, SliderCategory.Social, "OrbImageCooldownSeconds", "s minimum cooldown between ambient orb image communication emissions", 0.5f, 30.0f, 3.0f));
        Register(new SliderDefinition(SliderId.LeapRadiusM, SliderCategory.Biology, "LeapRadiusM", "m search radius for orb healer/Monk rescue and host possession on death", 5.0f, 200.0f, 40.0f));
        Register(new SliderDefinition(SliderId.OrbRescueSeekSpeedMs, SliderCategory.Biology, "OrbRescueSeekSpeedMs", "m/s flight speed of the orb when fetching a healer/Monk or leaping to a host", 1.0f, 60.0f, 14.0f));
        Register(new SliderDefinition(SliderId.OrbHealerReachM, SliderCategory.Biology, "OrbHealerReachM", "m contact distance for orb-to-healer signal and healer-to-body revival", 0.5f, 6.0f, 2.0f));
        Register(new SliderDefinition(SliderId.OrbMonkRevivePartFloor, SliderCategory.Biology, "OrbMonkRevivePartFloor", "minimum health fraction restored to non-severed parts when a fetched Monk/healer revives the body", 0.10f, 1.0f, 0.45f));

        // --- Orb Tether, 2.5D Empty-Radius Fast-Forward, Host Lock-In, Soul Trails & Timeline Respawn (1171 - 1181) ---
        Register(new SliderDefinition(SliderId.HardLeashM, SliderCategory.Biology, "HardLeashM", "m hard disconnect leash distance from leap origin before pulling into the sky Timeline Screen", 20.0f, 300.0f, 60.0f));
        Register(new SliderDefinition(SliderId.HostlessTimeoutSeconds, SliderCategory.Biology, "HostlessTimeoutSeconds", "s hostless duration before SkyTimelinePull triggers (default 40 min)", 5.0f, 7200.0f, 2400.0f));
        Register(new SliderDefinition(SliderId.EmptyRadiusFastForwardMinHours, SliderCategory.Ecology, "EmptyRadiusFastForwardMinHours", "hours minimum simulation horizon for empty-radius 2.5D Commander fast-forward", 0.25f, 24.0f, 1.0f));
        Register(new SliderDefinition(SliderId.EmptyRadiusFastForwardMaxYears, SliderCategory.Ecology, "EmptyRadiusFastForwardMaxYears", "years maximum simulation horizon for empty-radius 2.5D Commander fast-forward", 1.0f, 5000.0f, 2000.0f));
        Register(new SliderDefinition(SliderId.EmptyRadiusFastForwardTicksPerFrame, SliderCategory.Ecology, "EmptyRadiusFastForwardTicksPerFrame", "accelerated world ticks advanced per 60Hz tick during empty-radius 2.5D fast-forward", 60.0f, 216000.0f, 3600.0f));
        Register(new SliderDefinition(SliderId.HostLockSec, SliderCategory.Biology, "HostLockSec", "s in a new host before auto-eject / Stay-as-host lock-in prompt (default 40 min)", 5.0f, 7200.0f, 2400.0f));
        Register(new SliderDefinition(SliderId.HostLockPromptWindowSec, SliderCategory.Social, "HostLockPromptWindowSec", "s window for the Stay-as-host popup before auto-eject occurs", 2.0f, 120.0f, 20.0f));
        Register(new SliderDefinition(SliderId.SoulTrailHistorySamples, SliderCategory.Biology, "SoulTrailHistorySamples", "count of Red-to-Pinky-Purple-to-Blue trail nodes sampled per tracked entity orb", 4.0f, 32.0f, 12.0f));
        Register(new SliderDefinition(SliderId.SoulTrailPredictionSeconds, SliderCategory.Biology, "SoulTrailPredictionSeconds", "s forward horizon for Blue predicted future path trail", 0.5f, 20.0f, 4.0f));
        Register(new SliderDefinition(SliderId.TimelineRespawnForgetRandomRarityBias, SliderCategory.Ecology, "TimelineRespawnForgetRandomRarityBias", "0..1 weighting toward rare/unseen species when picking ForgetEverything 18-year-old respawn", 0.0f, 1.0f, 0.25f));
        Register(new SliderDefinition(SliderId.TimelineExistingCharCollapseSec, SliderCategory.Social, "TimelineExistingCharCollapseSec", "s blackout and collapse duration before RememberEverything awakening in Existing Character mode", 0.5f, 10.0f, 2.5f));
    }
}
