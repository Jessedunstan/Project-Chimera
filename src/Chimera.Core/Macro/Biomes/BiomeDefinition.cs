using System.Numerics;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Biomes;

/// <summary>
/// Continuous 5D climate coordinates in normalized [-1.0f .. 1.0f] parameter space.
/// Matches Minecraft multi-noise and Dwarf Fortress climate tensors with zero heap allocations.
/// </summary>
public readonly struct BiomeClimateParameters
{
    /// <summary>Thermal gradient: -1.0 (sub-zero glacial/arctic) to +1.0 (scorching tropical/desert).</summary>
    public readonly float Temperature;

    /// <summary>Hydrological gradient: -1.0 (hyper-arid desert/badlands) to +1.0 (rainforest/peat bog/swamp).</summary>
    public readonly float Moisture;

    /// <summary>Continental gradient: -1.0 (deep ocean basin) to +1.0 (far inland mountain plateau).</summary>
    public readonly float Continentalness;

    /// <summary>Erosion gradient: -1.0 (jagged peaks/canyons) to +1.0 (eroded flat lowlands/valleys).</summary>
    public readonly float Erosion;

    /// <summary>Weirdness gradient: -1.0 (standard terrestrial) to +1.0 (exotic Pandora floating islands/crystal grottos).</summary>
    public readonly float Weirdness;

    public BiomeClimateParameters(float temperature, float moisture, float continentalness, float erosion, float weirdness)
    {
        Temperature = temperature;
        Moisture = moisture;
        Continentalness = continentalness;
        Erosion = erosion;
        Weirdness = weirdness;
    }

    /// <summary>
    /// Computes squared Euclidean distance in 5D climate space to target coordinates.
    /// Weighted to prioritize Temperature and Moisture for terrestrial biome boundaries.
    /// </summary>
    public float DistanceSquared(in BiomeClimateParameters other)
    {
        float dt = (Temperature - other.Temperature) * 1.5f;
        float dm = (Moisture - other.Moisture) * 1.5f;
        float dc = Continentalness - other.Continentalness;
        float de = Erosion - other.Erosion;
        float dw = (Weirdness - other.Weirdness) * 2.0f; // High sensitivity to weirdness for exotic biomes

        return (dt * dt) + (dm * dm) + (dc * dc) + (de * de) + (dw * dw);
    }
}

/// <summary>
/// Immutable definition of a surface or subterranean biome.
/// Encapsulates soil stratigraphy, vegetation, tree canopy specs, and terrain relief.
/// </summary>
public readonly struct BiomeDefinition
{
    public readonly BiomeId Id;
    public readonly string Name;
    public readonly BiomeClimateParameters TargetClimate;
    public readonly MaterialId SurfaceSoilMaterial;
    public readonly MaterialId SubSoilMaterial;
    public readonly MaterialId DominantRockMaterial;
    public readonly float BaseElevationOffset;
    public readonly float RoughnessScale;
    public readonly float TreeDensity;
    public readonly MaterialId TreeWoodMaterial;
    public readonly MaterialId TreeLeafMaterial;
    public readonly bool HasGrassTurf;
    public readonly bool IsSubterranean;
    public readonly bool IsFloatingSky;

    public BiomeDefinition(
        BiomeId id,
        string name,
        BiomeClimateParameters targetClimate,
        MaterialId surfaceSoilMaterial,
        MaterialId subSoilMaterial,
        MaterialId dominantRockMaterial,
        float baseElevationOffset,
        float roughnessScale,
        float treeDensity,
        MaterialId treeWoodMaterial,
        MaterialId treeLeafMaterial,
        bool hasGrassTurf,
        bool isSubterranean = false,
        bool isFloatingSky = false)
    {
        Id = id;
        Name = name;
        TargetClimate = targetClimate;
        SurfaceSoilMaterial = surfaceSoilMaterial;
        SubSoilMaterial = subSoilMaterial;
        DominantRockMaterial = dominantRockMaterial;
        BaseElevationOffset = baseElevationOffset;
        RoughnessScale = roughnessScale;
        TreeDensity = treeDensity;
        TreeWoodMaterial = treeWoodMaterial;
        TreeLeafMaterial = treeLeafMaterial;
        HasGrassTurf = hasGrassTurf;
        IsSubterranean = isSubterranean;
        IsFloatingSky = isFloatingSky;
    }
}
