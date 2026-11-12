using System;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Biomes;

/// <summary>
/// Static zero-allocation registry of all 24 Project Chimera biomes.
/// Maps 5D climate coordinates (Temperature, Moisture, Continentalness, Erosion, Weirdness)
/// to deterministic surface, subterranean, and atmospheric biomes.
/// </summary>
public static class BiomeRegistry
{
    private static readonly BiomeDefinition[] Definitions = new BiomeDefinition[64];
    private static readonly BiomeDefinition[] SurfaceBiomes;

    static BiomeRegistry()
    {
        // 1. Minecraft Standard Surface Biomes
        Register(new BiomeDefinition(
            BiomeId.Plains, "Temperate Plains",
            new BiomeClimateParameters(0.2f, 0.1f, 0.2f, 0.6f, 0.0f),
            MaterialId.SoilLoam, MaterialId.SoilHumus, MaterialId.RockLimestone,
            baseElevationOffset: 0f, roughnessScale: 0.6f, treeDensity: 0.05f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.Forest, "Deciduous Forest",
            new BiomeClimateParameters(0.1f, 0.4f, 0.3f, 0.4f, 0.0f),
            MaterialId.SoilLoam, MaterialId.SoilHumus, MaterialId.RockSandstone,
            baseElevationOffset: 4f, roughnessScale: 0.8f, treeDensity: 0.35f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.BirchForest, "Birch Forest",
            new BiomeClimateParameters(0.0f, 0.3f, 0.3f, 0.4f, 0.1f),
            MaterialId.SoilLoam, MaterialId.SoilClay, MaterialId.RockLimestone,
            baseElevationOffset: 2f, roughnessScale: 0.7f, treeDensity: 0.40f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.DarkForest, "Dense Dark Forest",
            new BiomeClimateParameters(0.0f, 0.65f, 0.4f, 0.2f, 0.2f),
            MaterialId.SoilHumus, MaterialId.SoilPeat, MaterialId.RockSlate,
            baseElevationOffset: 6f, roughnessScale: 0.9f, treeDensity: 0.70f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.Taiga, "Subarctic Taiga",
            new BiomeClimateParameters(-0.4f, 0.2f, 0.4f, 0.1f, 0.0f),
            MaterialId.SoilPeat, MaterialId.SoilHumus, MaterialId.RockGranite,
            baseElevationOffset: 12f, roughnessScale: 1.1f, treeDensity: 0.45f,
            MaterialId.WoodPine, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.SnowyTundra, "Glacial Snowy Tundra",
            new BiomeClimateParameters(-0.8f, -0.1f, 0.5f, 0.3f, 0.0f),
            MaterialId.SolidSnow, MaterialId.SoilSand, MaterialId.RockGranite,
            baseElevationOffset: 16f, roughnessScale: 0.9f, treeDensity: 0.02f,
            MaterialId.WoodPine, MaterialId.FloraLeaves, hasGrassTurf: false));

        Register(new BiomeDefinition(
            BiomeId.Desert, "Arid Dune Desert",
            new BiomeClimateParameters(0.85f, -0.85f, 0.3f, 0.5f, -0.2f),
            MaterialId.SoilSand, MaterialId.SoilSand, MaterialId.RockSandstone,
            baseElevationOffset: -4f, roughnessScale: 0.5f, treeDensity: 0.0f,
            MaterialId.None, MaterialId.None, hasGrassTurf: false));

        Register(new BiomeDefinition(
            BiomeId.Savanna, "Acacia Savanna",
            new BiomeClimateParameters(0.65f, -0.3f, 0.25f, 0.5f, -0.1f),
            MaterialId.SoilLoam, MaterialId.SoilSand, MaterialId.RockLimestone,
            baseElevationOffset: 2f, roughnessScale: 0.5f, treeDensity: 0.08f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.Jungle, "Tropical Rainforest",
            new BiomeClimateParameters(0.7f, 0.85f, 0.2f, -0.2f, 0.2f),
            MaterialId.SoilClay, MaterialId.SoilHumus, MaterialId.RockGneiss,
            baseElevationOffset: 8f, roughnessScale: 1.3f, treeDensity: 0.75f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.BadlandsMesa, "Terraced Badlands Mesa",
            new BiomeClimateParameters(0.9f, -0.7f, 0.6f, -0.6f, 0.3f),
            MaterialId.SoilClay, MaterialId.RockShale, MaterialId.RockSandstone,
            baseElevationOffset: 24f, roughnessScale: 1.8f, treeDensity: 0.01f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: false));

        Register(new BiomeDefinition(
            BiomeId.Swamp, "Mangrove Peat Swamp",
            new BiomeClimateParameters(0.3f, 0.9f, -0.2f, 0.7f, 0.0f),
            MaterialId.SoilPeat, MaterialId.SoilSilt, MaterialId.RockMudstone,
            baseElevationOffset: -8f, roughnessScale: 0.4f, treeDensity: 0.25f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.MangroveSwamp, "Tidal Mangrove Bayou",
            new BiomeClimateParameters(0.5f, 0.95f, -0.35f, 0.8f, 0.1f),
            MaterialId.SoilSilt, MaterialId.SoilClay, MaterialId.RockMudstone,
            baseElevationOffset: -10f, roughnessScale: 0.3f, treeDensity: 0.35f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.MushroomFields, "Mycelial Spore Island",
            new BiomeClimateParameters(0.2f, 0.7f, -0.8f, 0.3f, 0.6f),
            MaterialId.SoilHumus, MaterialId.SoilPeat, MaterialId.RockLimestone,
            baseElevationOffset: -2f, roughnessScale: 0.6f, treeDensity: 0.15f,
            MaterialId.WoodTowerCap, MaterialId.FloraPlumpHelmet, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.DeepDark, "Subterranean Deep Dark",
            new BiomeClimateParameters(-0.2f, 0.0f, 0.0f, -0.8f, 0.5f),
            MaterialId.RockSlate, MaterialId.RockGabbro, MaterialId.RockGabbro,
            baseElevationOffset: -60f, roughnessScale: 1.5f, treeDensity: 0.0f,
            MaterialId.None, MaterialId.None, hasGrassTurf: false, isSubterranean: true));

        // 2. Dwarf Fortress Surface & Cavern Biomes
        Register(new BiomeDefinition(
            BiomeId.DfGlacialWasteland, "DF Glacial Wasteland",
            new BiomeClimateParameters(-0.95f, 0.1f, 0.7f, -0.3f, 0.2f),
            MaterialId.SolidIce, MaterialId.SolidSnow, MaterialId.RockGranite,
            baseElevationOffset: 30f, roughnessScale: 1.4f, treeDensity: 0.0f,
            MaterialId.None, MaterialId.None, hasGrassTurf: false));

        Register(new BiomeDefinition(
            BiomeId.DfPeatBog, "DF Arable Peat Bog",
            new BiomeClimateParameters(-0.1f, 0.95f, 0.1f, 0.5f, -0.1f),
            MaterialId.SoilPeat, MaterialId.SoilHumus, MaterialId.RockMudstone,
            baseElevationOffset: -6f, roughnessScale: 0.3f, treeDensity: 0.10f,
            MaterialId.WoodPine, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.DfVolcanicCaldera, "DF Volcanic Caldera",
            new BiomeClimateParameters(0.92f, -0.5f, 0.8f, -0.9f, 0.4f),
            MaterialId.RockBasalt, MaterialId.RockObsidian, MaterialId.RockBasalt,
            baseElevationOffset: 45f, roughnessScale: 2.2f, treeDensity: 0.0f,
            MaterialId.None, MaterialId.None, hasGrassTurf: false));

        Register(new BiomeDefinition(
            BiomeId.DfSiltBasin, "DF Fluvial Silt Basin",
            new BiomeClimateParameters(0.2f, 0.5f, -0.4f, 0.9f, -0.2f),
            MaterialId.SoilSilt, MaterialId.SoilLoam, MaterialId.RockLimestone,
            baseElevationOffset: -12f, roughnessScale: 0.2f, treeDensity: 0.12f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.DfTowerCapForest, "DF Cavern Layer 1 Spore Forest",
            new BiomeClimateParameters(0.1f, 0.8f, 0.0f, 0.0f, 0.4f),
            MaterialId.SoilPeat, MaterialId.RockLimestone, MaterialId.RockDolomite,
            baseElevationOffset: 0f, roughnessScale: 1.0f, treeDensity: 0.40f,
            MaterialId.WoodTowerCap, MaterialId.FloraSporeCap, hasGrassTurf: false, isSubterranean: true));

        Register(new BiomeDefinition(
            BiomeId.DfSunkenSea, "DF Cavern Layer 2 Sunken Sea",
            new BiomeClimateParameters(0.0f, 1.0f, -0.5f, 0.0f, 0.3f),
            MaterialId.SoilSilt, MaterialId.RockMarble, MaterialId.RockQuartzite,
            baseElevationOffset: 0f, roughnessScale: 1.0f, treeDensity: 0.05f,
            MaterialId.WoodTowerCap, MaterialId.FloraBioluminescentFungus, hasGrassTurf: false, isSubterranean: true));

        Register(new BiomeDefinition(
            BiomeId.DfMagmaSea, "DF Cavern Layer 3 Magma Sea",
            new BiomeClimateParameters(1.0f, -1.0f, 0.0f, 0.0f, 0.6f),
            MaterialId.RockBasalt, MaterialId.RockObsidian, MaterialId.RockGabbro,
            baseElevationOffset: 0f, roughnessScale: 1.0f, treeDensity: 0.0f,
            MaterialId.None, MaterialId.None, hasGrassTurf: false, isSubterranean: true));

        // 3. Novel Requested Biomes
        Register(new BiomeDefinition(
            BiomeId.PandoraFloatingIslands, "Pandora Sky Islands",
            new BiomeClimateParameters(0.35f, 0.65f, 0.3f, -0.7f, 0.85f),
            MaterialId.SoilLoam, MaterialId.SoilClay, MaterialId.RockQuartzite,
            baseElevationOffset: 0f, roughnessScale: 1.6f, treeDensity: 0.30f,
            MaterialId.WoodOak, MaterialId.FloraLeaves, hasGrassTurf: true, isFloatingSky: true));

        Register(new BiomeDefinition(
            BiomeId.GiantRedwoodCanopyGrove, "Yggdrasil Giant Redwood Grove",
            new BiomeClimateParameters(0.15f, 0.78f, 0.65f, -0.4f, 0.72f),
            MaterialId.SoilHumus, MaterialId.SoilLoam, MaterialId.RockGranite,
            baseElevationOffset: 28f, roughnessScale: 1.2f, treeDensity: 0.25f,
            MaterialId.WoodRedwood, MaterialId.FloraLeaves, hasGrassTurf: true));

        Register(new BiomeDefinition(
            BiomeId.SubterraneanCrystalGrotto, "Subterranean Crystal Grotto",
            new BiomeClimateParameters(-0.1f, 0.9f, 0.1f, -0.5f, 0.75f),
            MaterialId.RockQuartzite, MaterialId.GemCrystal, MaterialId.RockSlate,
            baseElevationOffset: 0f, roughnessScale: 1.2f, treeDensity: 0.0f,
            MaterialId.None, MaterialId.GemCrystal, hasGrassTurf: false, isSubterranean: true));

        // Build list of surface-eligible biomes for fast Euclidean matching
        var list = new System.Collections.Generic.List<BiomeDefinition>();
        for (int i = 0; i < Definitions.Length; i++)
        {
            if (Definitions[i].Id != BiomeId.None && !Definitions[i].IsSubterranean)
            {
                list.Add(Definitions[i]);
            }
        }
        SurfaceBiomes = list.ToArray();
    }

    private static void Register(BiomeDefinition def)
    {
        ushort idx = (ushort)def.Id;
        if (idx < Definitions.Length)
        {
            Definitions[idx] = def;
        }
    }

    /// <summary>
    /// Gets the biome definition by ID in O(1) time with zero allocations.
    /// </summary>
    public static ref readonly BiomeDefinition Get(BiomeId id)
    {
        ushort idx = (ushort)id;
        if (idx < Definitions.Length && Definitions[idx].Id != BiomeId.None)
        {
            return ref Definitions[idx];
        }

        return ref Definitions[(ushort)BiomeId.Plains];
    }

    /// <summary>
    /// Finds the nearest surface biome for the given 5D climate coordinates via Euclidean distance.
    /// Zero heap allocations.
    /// </summary>
    public static BiomeId FindSurfaceBiome(in BiomeClimateParameters climate)
    {
        // Special check: If Weirdness is very high (>= 0.75), prioritize Pandora or Giant Redwood
        if (climate.Weirdness >= 0.78f)
        {
            return BiomeId.PandoraFloatingIslands;
        }
        if (climate.Weirdness >= 0.65f && climate.Moisture > 0.3f)
        {
            return BiomeId.GiantRedwoodCanopyGrove;
        }

        BiomeId bestId = BiomeId.Plains;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < SurfaceBiomes.Length; i++)
        {
            float distSq = SurfaceBiomes[i].TargetClimate.DistanceSquared(in climate);
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestId = SurfaceBiomes[i].Id;
            }
        }

        return bestId;
    }
}
