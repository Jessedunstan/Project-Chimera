using System;

namespace Chimera.Core.Macro.Geology;

/// <summary>
/// The three distinct subterranean cavern biomes defined by canonical Dwarf Fortress worldgen geology:
/// - Layer 1 (y 75..95): SporeForest — warm, humid fungal forest, mud silt, Plump Helmets, Tower Caps.
/// - Layer 2 (y 45..70): SunkenSea — vast underground water reservoirs, hydrostatic pressure heads, light/heavy aquifers, Goblin Caps.
/// - Layer 3 (y 16..40): AdamantineAbyss — magma fissures, basalt/obsidian shores, Nether-Cap perpetual 10,000 Urist chill, Raw Adamantine spires.
/// </summary>
public enum DfCavernBiomeType : byte
{
    None = 0,
    SporeForest = 1,
    SunkenSea = 2,
    AdamantineAbyss = 3
}

/// <summary>
/// Unmanaged metadata descriptor for subterranean cavern biomes. Blittable, 0 GC allocations.
/// </summary>
public readonly struct DfCavernBiomeDescriptor
{
    public DfCavernBiomeType BiomeType { get; }
    public float AmbientTemperatureUrist { get; }
    public float HumidityFactor { get; }
    public float FloraDensity { get; }
    public float FluidFrequency { get; }
    public ushort DominantSporeFloraMaterial { get; }

    public DfCavernBiomeDescriptor(
        DfCavernBiomeType biomeType,
        float ambientTemperatureUrist,
        float humidityFactor,
        float floraDensity,
        float fluidFrequency,
        ushort dominantSporeFloraMaterial)
    {
        BiomeType = biomeType;
        AmbientTemperatureUrist = ambientTemperatureUrist;
        HumidityFactor = humidityFactor;
        FloraDensity = floraDensity;
        FluidFrequency = fluidFrequency;
        DominantSporeFloraMaterial = dominantSporeFloraMaterial;
    }

    public static DfCavernBiomeDescriptor GetDescriptor(DfCavernBiomeType biomeType) => biomeType switch
    {
        DfCavernBiomeType.SporeForest => new DfCavernBiomeDescriptor(
            DfCavernBiomeType.SporeForest,
            ambientTemperatureUrist: 10020.0f, // Warm, damp fungal environment
            humidityFactor: 0.85f,
            floraDensity: 0.75f,
            fluidFrequency: 0.20f,
            dominantSporeFloraMaterial: 110 // Oak / Tower Cap wood
        ),
        DfCavernBiomeType.SunkenSea => new DfCavernBiomeDescriptor(
            DfCavernBiomeType.SunkenSea,
            ambientTemperatureUrist: 10005.0f, // Cool cavern lake environment
            humidityFactor: 0.98f,
            floraDensity: 0.35f,
            fluidFrequency: 0.70f,
            dominantSporeFloraMaterial: 101 // Water
        ),
        DfCavernBiomeType.AdamantineAbyss => new DfCavernBiomeDescriptor(
            DfCavernBiomeType.AdamantineAbyss,
            ambientTemperatureUrist: 10250.0f, // Intense geothermal heat from magma sea
            humidityFactor: 0.15f,
            floraDensity: 0.10f,
            fluidFrequency: 0.50f,
            dominantSporeFloraMaterial: 14 // Adamantine
        ),
        _ => default
    };
}
