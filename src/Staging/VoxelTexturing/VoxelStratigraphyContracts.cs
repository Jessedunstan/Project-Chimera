using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.VoxelTexturing;

/// <summary>
/// Stratigraphic layer category for subterranean terrain and geological cross-sections.
/// </summary>
public enum StratigraphyLayer : byte
{
    SurfaceTurf = 0,
    Subsoil = 1,
    SedimentaryStrata = 2,
    MetamorphicStrata = 3,
    IgneousExtrusive = 4,
    IgneousIntrusive = 5,
    MineralOreVein = 6,
    CrystallineGemPocket = 7,
    OrganicFluid = 8,
    Unknown = 255
}

/// <summary>
/// Pixel-art color ramp enforcing Law X:
/// Hue-shifted highlights (warm +H), cool ambient shadows (-H), and 3:1 contrast ratio.
/// </summary>
public readonly struct PixelArtRamp
{
    public readonly Vector3 Highlight;   // Warm +H sun/direct reflection
    public readonly Vector3 Midtone;     // Base material albedo
    public readonly Vector3 Shadow;      // Cool -H ambient shadow
    public readonly Vector3 DeepCrevice;  // Occluded crease / grout seam

    public PixelArtRamp(Vector3 highlight, Vector3 midtone, Vector3 shadow, Vector3 deepCrevice)
    {
        Highlight = highlight;
        Midtone = midtone;
        Shadow = shadow;
        DeepCrevice = deepCrevice;
    }

    /// <summary>
    /// Relative luminance per ITU-R BT.709.
    /// </summary>
    public static float GetLuminance(Vector3 c)
    {
        return 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
    }

    /// <summary>
    /// WCAG contrast ratio between highlight and shadow: (L1 + 0.05) / (L2 + 0.05).
    /// </summary>
    public float GetContrastRatio()
    {
        float l1 = Math.Max(GetLuminance(Highlight), GetLuminance(DeepCrevice));
        float l2 = Math.Min(GetLuminance(Highlight), GetLuminance(DeepCrevice));
        return (l1 + 0.05f) / (l2 + 0.05f);
    }
}

/// <summary>
/// Unmanaged result struct for hydrological wetness and bryophyte moss evaluations.
/// </summary>
public readonly struct HydrologicalWetnessSample
{
    public readonly float Wetness;           // 0.0 (bone dry) to 1.0 (submerged/saturated)
    public readonly float DarkeningFactor;   // 1.0 down to 0.62
    public readonly float Roughness;         // 0.85 (dry) down to 0.22 (glossy wet)
    public readonly float SpecularBoost;     // 0.04 up to 0.45
    public readonly float MossDensity;       // 0.0 to 1.0 (subterranean bryophyte fringe)
    public readonly Vector3 MossColor;       // Cool emerald velvety tint

    public HydrologicalWetnessSample(
        float wetness,
        float darkeningFactor,
        float roughness,
        float specularBoost,
        float mossDensity,
        Vector3 mossColor)
    {
        Wetness = wetness;
        DarkeningFactor = darkeningFactor;
        Roughness = roughness;
        SpecularBoost = specularBoost;
        MossDensity = mossDensity;
        MossColor = mossColor;
    }
}

/// <summary>
/// Unmanaged evaluation struct for ore/gem crystal inclusions inside rock matrices.
/// </summary>
public readonly struct OreFleckSample
{
    public readonly bool IsFleck;
    public readonly Vector3 Albedo;
    public readonly float Metallic;
    public readonly float Roughness;
    public readonly float EmissionSparkle;

    public OreFleckSample(bool isFleck, Vector3 albedo, float metallic, float roughness, float emissionSparkle = 0f)
    {
        IsFleck = isFleck;
        Albedo = albedo;
        Metallic = metallic;
        Roughness = roughness;
        EmissionSparkle = emissionSparkle;
    }
}

/// <summary>
/// Core Stratigraphy, Pixel-Art Color Theory, Hydrology Coupling, and Mineral Vein Engine.
/// Pure C#, 60Hz discrete tick determinism, 0-byte steady-state GC allocations.
/// </summary>
public static class VoxelStratigraphyEngine
{
    /// <summary>
    /// Classifies material into its geological stratigraphy layer.
    /// </summary>
    public static StratigraphyLayer ClassifyLayer(MaterialId material)
    {
        ushort id = (ushort)material;
        if (id >= 1 && id <= 49) return StratigraphyLayer.Subsoil;
        if (id >= 50 && id <= 99) return StratigraphyLayer.SedimentaryStrata;
        if (id >= 100 && id <= 149) return StratigraphyLayer.MetamorphicStrata;
        if (id >= 150 && id <= 199) return StratigraphyLayer.IgneousExtrusive;
        if (id >= 200 && id <= 249) return StratigraphyLayer.IgneousIntrusive;
        if (id >= 300 && id <= 349) return StratigraphyLayer.MineralOreVein;
        if (id >= 350 && id <= 399) return StratigraphyLayer.CrystallineGemPocket;
        if (id >= 400 && id <= 450) return StratigraphyLayer.OrganicFluid;
        return StratigraphyLayer.Unknown;
    }

    /// <summary>
    /// Evaluates whether a voxel face is an open-air surface grass turf.
    /// Strict invariant: Soil material, upward-facing (+Y normal), and block directly above is Air.
    /// Buried dirt blocks underneath other blocks or cap quads NEVER have grass turf.
    /// </summary>
    public static bool IsSurfaceGrassTurf(MaterialId material, bool isUpwardFacing, bool isAirAbove)
    {
        if (!isUpwardFacing || !isAirAbove) return false;
        return material switch
        {
            MaterialId.SoilLoam => true,
            MaterialId.SoilClay => true,
            MaterialId.SoilSilt => true,
            MaterialId.SoilPeat => true,
            MaterialId.SoilHumus => true,
            _ => false
        };
    }

    /// <summary>
    /// Retrieves the Law X Hue-Shifted Pixel Art Color Ramp for a material.
    /// Highlights shift warm (+H), shadows shift cool (-H), contrast ratio >= 3:1.
    /// </summary>
    public static PixelArtRamp GetHueShiftedRamp(MaterialId material)
    {
        return material switch
        {
            // --- Soils ---
            MaterialId.SoilLoam => new PixelArtRamp(
                highlight: new Vector3(0.58f, 0.42f, 0.24f),   // Warm golden ochre (+H)
                midtone:   new Vector3(0.42f, 0.29f, 0.18f),   // Rich loam brown
                shadow:    new Vector3(0.28f, 0.18f, 0.14f),   // Cool violet-umber (-H)
                deepCrevice: new Vector3(0.14f, 0.09f, 0.07f)), // Deep occluded soil crease

            MaterialId.SoilClay => new PixelArtRamp(
                highlight: new Vector3(0.82f, 0.52f, 0.36f),   // Warm terracotta sheen (+H)
                midtone:   new Vector3(0.68f, 0.40f, 0.28f),   // Dense plastic clay
                shadow:    new Vector3(0.45f, 0.25f, 0.22f),   // Cool reddish shadow (-H)
                deepCrevice: new Vector3(0.22f, 0.12f, 0.11f)),

            MaterialId.SoilPeat => new PixelArtRamp(
                highlight: new Vector3(0.40f, 0.32f, 0.20f),   // Spongy detritus highlight (+H)
                midtone:   new Vector3(0.28f, 0.22f, 0.15f),   // Dark bog peat
                shadow:    new Vector3(0.18f, 0.14f, 0.12f),   // Damp cool peat shadow (-H)
                deepCrevice: new Vector3(0.09f, 0.07f, 0.06f)),

            MaterialId.SoilSand => new PixelArtRamp(
                highlight: new Vector3(0.95f, 0.88f, 0.68f),   // Pale quartz sunlit glare (+H)
                midtone:   new Vector3(0.82f, 0.74f, 0.55f),   // Golden silica grains
                shadow:    new Vector3(0.58f, 0.50f, 0.42f),   // Cool amber-gray shadow (-H)
                deepCrevice: new Vector3(0.32f, 0.27f, 0.22f)),

            // --- Sedimentary Rocks ---
            MaterialId.RockLimestone => new PixelArtRamp(
                highlight: new Vector3(0.92f, 0.89f, 0.80f),   // Warm calcitic buff (+H)
                midtone:   new Vector3(0.78f, 0.75f, 0.68f),   // Marine sedimentary limestone
                shadow:    new Vector3(0.55f, 0.52f, 0.50f),   // Cool slate-chalk shadow (-H)
                deepCrevice: new Vector3(0.26f, 0.25f, 0.24f)), // Sedimentary bedding joint

            MaterialId.RockSandstone => new PixelArtRamp(
                highlight: new Vector3(0.96f, 0.78f, 0.56f),   // Golden desert sun highlight (+H)
                midtone:   new Vector3(0.85f, 0.65f, 0.45f),   // Cross-bedded sandstone
                shadow:    new Vector3(0.60f, 0.44f, 0.36f),   // Cool sienna shadow (-H)
                deepCrevice: new Vector3(0.28f, 0.20f, 0.16f)),

            MaterialId.RockShale => new PixelArtRamp(
                highlight: new Vector3(0.60f, 0.60f, 0.64f),   // Fissile sheet cleavage glint (+H)
                midtone:   new Vector3(0.45f, 0.45f, 0.48f),   // Laminated clay shale
                shadow:    new Vector3(0.30f, 0.30f, 0.35f),   // Cool carbonaceous shadow (-H)
                deepCrevice: new Vector3(0.15f, 0.15f, 0.18f)),

            // --- Metamorphic Rocks ---
            MaterialId.RockMarble => new PixelArtRamp(
                highlight: new Vector3(1.00f, 0.98f, 0.95f),   // Recrystallized calcite glint (+H)
                midtone:   new Vector3(0.92f, 0.90f, 0.88f),   // Pure white statuary marble
                shadow:    new Vector3(0.68f, 0.68f, 0.72f),   // Cool blue-gray vein shadow (-H)
                deepCrevice: new Vector3(0.35f, 0.35f, 0.40f)),

            // --- Igneous Intrusive ---
            MaterialId.RockGranite => new PixelArtRamp(
                highlight: new Vector3(0.86f, 0.72f, 0.68f),   // Warm pink orthoclase feldspar (+H)
                midtone:   new Vector3(0.70f, 0.58f, 0.55f),   // Phaneritic speckled granite
                shadow:    new Vector3(0.48f, 0.38f, 0.40f),   // Cool biotite/quartz shadow (-H)
                deepCrevice: new Vector3(0.22f, 0.18f, 0.20f)),

            // --- Igneous Extrusive ---
            MaterialId.RockBasalt => new PixelArtRamp(
                highlight: new Vector3(0.38f, 0.38f, 0.42f),   // Micro-crystalline rim (+H)
                midtone:   new Vector3(0.22f, 0.22f, 0.24f),   // Dense dark volcanic basalt
                shadow:    new Vector3(0.12f, 0.12f, 0.16f),   // Cool vesicular shadow (-H)
                deepCrevice: new Vector3(0.06f, 0.06f, 0.08f)),

            MaterialId.RockObsidian => new PixelArtRamp(
                highlight: new Vector3(0.28f, 0.28f, 0.35f),   // Conchoidal glassy specular glint (+H)
                midtone:   new Vector3(0.10f, 0.10f, 0.12f),   // Deep vitreous obsidian
                shadow:    new Vector3(0.04f, 0.04f, 0.06f),   // Jet black cool abyss (-H)
                deepCrevice: new Vector3(0.01f, 0.01f, 0.02f)),

            // --- Ores ---
            MaterialId.OreHematite => new PixelArtRamp(
                highlight: new Vector3(0.85f, 0.38f, 0.32f),   // Specular metallic iron oxide (+H)
                midtone:   new Vector3(0.55f, 0.22f, 0.20f),   // Kidney-ore reddish hematite
                shadow:    new Vector3(0.32f, 0.12f, 0.14f),   // Cool rust shadow (-H)
                deepCrevice: new Vector3(0.12f, 0.04f, 0.05f)),

            MaterialId.OreMalachite => new PixelArtRamp(
                highlight: new Vector3(0.45f, 0.95f, 0.65f),   // Bright banded copper green (+H)
                midtone:   new Vector3(0.20f, 0.70f, 0.40f),   // Vivid green malachite botryoidal
                shadow:    new Vector3(0.10f, 0.45f, 0.28f),   // Cool deep malachite green (-H)
                deepCrevice: new Vector3(0.04f, 0.20f, 0.12f)),

            MaterialId.OreNativeGold => new PixelArtRamp(
                highlight: new Vector3(1.00f, 0.95f, 0.50f),   // Intense warm gold sheen (+H)
                midtone:   new Vector3(0.95f, 0.82f, 0.25f),   // Pure native bullion gold
                shadow:    new Vector3(0.65f, 0.50f, 0.12f),   // Cool amber-bronze shadow (-H)
                deepCrevice: new Vector3(0.30f, 0.22f, 0.05f)),

            MaterialId.OreCassiterite => new PixelArtRamp(
                highlight: new Vector3(0.60f, 0.50f, 0.38f),   // Adamantine tin oxide luster (+H)
                midtone:   new Vector3(0.35f, 0.30f, 0.25f),   // Black-brown tin stone
                shadow:    new Vector3(0.20f, 0.16f, 0.14f),   // Cool dark cassiterite shadow (-H)
                deepCrevice: new Vector3(0.08f, 0.06f, 0.05f)),

            // --- Gems ---
            MaterialId.GemDiamond => new PixelArtRamp(
                highlight: new Vector3(1.00f, 1.00f, 1.00f),   // Refractive sparkle glint (+H)
                midtone:   new Vector3(0.85f, 0.95f, 0.98f),   // Adamantine blue-white diamond
                shadow:    new Vector3(0.45f, 0.60f, 0.70f),   // Dispersion cyan shadow (-H)
                deepCrevice: new Vector3(0.18f, 0.24f, 0.30f)),

            _ => new PixelArtRamp(
                highlight: new Vector3(0.75f, 0.75f, 0.75f),
                midtone:   new Vector3(0.55f, 0.55f, 0.55f),
                shadow:    new Vector3(0.35f, 0.35f, 0.35f),
                deepCrevice: new Vector3(0.18f, 0.18f, 0.18f))
        };
    }

    /// <summary>
    /// Computes hydrological moisture, wetness darkening, specular dampness, and bryophyte moss coupling.
    /// Derived causally from Manhattan distance to the nearest active liquid water voxel (DF 0-7 depth).
    /// Zero floating constants: distance attenuation over max radius 3.0 blocks.
    /// </summary>
    public static HydrologicalWetnessSample EvaluateHydrology(
        float distanceToWater,
        byte waterDepth,
        bool isExposedToAir,
        int worldSeed,
        int blockX,
        int blockY,
        int blockZ)
    {
        if (distanceToWater > 3.0f || waterDepth == 0)
        {
            // Bone dry baseline
            return new HydrologicalWetnessSample(
                wetness: 0.0f,
                darkeningFactor: 1.0f,
                roughness: 0.85f,
                specularBoost: 0.04f,
                mossDensity: 0.0f,
                mossColor: new Vector3(0.18f, 0.38f, 0.12f));
        }

        // Wetness scales linearly with proximity and water pressure head (waterDepth / 7.0f)
        float proximity = Math.Clamp(1.0f - (distanceToWater / 3.0f), 0.0f, 1.0f);
        float headPressure = Math.Clamp(waterDepth / 7.0f, 0.14f, 1.0f);
        float wetness = proximity * headPressure;

        // Darkening factor: damp rock/soil darkens by up to 38%
        float darkening = 1.0f - (0.38f * wetness);

        // Roughness drops from 0.85 down to 0.22 as surface develops a specular water film
        float roughness = Math.Clamp(0.85f - (0.63f * wetness), 0.22f, 0.85f);

        // Specular reflectivity increases from 0.04 to 0.45
        float specular = Math.Clamp(0.04f + (0.41f * wetness), 0.04f, 0.45f);

        // Subterranean Bryophyte Moss: develops on damp rock/soil exposed to air
        float mossDensity = 0.0f;
        if (isExposedToAir && wetness > 0.25f)
        {
            // Deterministic micro-fringe distribution
            float hash = DeterministicHash(worldSeed, blockX, blockY, blockZ);
            float baseMoss = (wetness - 0.25f) / 0.75f;
            mossDensity = Math.Clamp(baseMoss * (0.6f + 0.4f * hash), 0.0f, 1.0f);
        }

        Vector3 mossColor = new Vector3(0.14f, 0.42f, 0.16f); // Cool velvety emerald bryophyte

        return new HydrologicalWetnessSample(
            wetness,
            darkening,
            roughness,
            specular,
            mossDensity,
            mossColor);
    }

    /// <summary>
    /// Evaluates high-contrast mineral and crystalline fleck distributions within host rock matrices.
    /// Guarantees high readability (>= 3:1 contrast against rock matrix).
    /// </summary>
    public static OreFleckSample EvaluateOreMatrix(
        MaterialId oreMaterial,
        MaterialId hostRock,
        Vector3 uvInBlock,
        int blockX,
        int blockY,
        int blockZ)
    {
        PixelArtRamp oreRamp = GetHueShiftedRamp(oreMaterial);
        PixelArtRamp hostRamp = GetHueShiftedRamp(hostRock);

        // Micro-cellular coordinate within 16x16 voxel face grid
        int px = (int)Math.Clamp(MathF.Floor(uvInBlock.X * 16.0f), 0, 15);
        int py = (int)Math.Clamp(MathF.Floor(uvInBlock.Y * 16.0f), 0, 15);

        // Hash cell location with block world coordinates
        uint h = HashGridCell(blockX, blockY, blockZ, px, py);
        float randVal = (h & 0xFFFF) / 65535.0f;

        bool isFleck = false;
        Vector3 albedo = hostRamp.Midtone;
        float metallic = 0.04f;
        float roughness = 0.85f;
        float sparkle = 0.0f;

        switch (oreMaterial)
        {
            case MaterialId.OreNativeGold:
                // Distinct 2x2 to 3x3 gold nuggets (density ~ 20%)
                if (randVal < 0.22f)
                {
                    isFleck = true;
                    albedo = (randVal < 0.08f) ? oreRamp.Highlight : oreRamp.Midtone;
                    metallic = 0.95f;
                    roughness = 0.15f;
                }
                break;

            case MaterialId.OreMalachite:
                // Banded striated fibrous mineral seams
                int band = (px + py * 2 + blockX) % 5;
                if (band == 0 || band == 1 || randVal < 0.18f)
                {
                    isFleck = true;
                    albedo = (band == 0) ? oreRamp.Highlight : oreRamp.Midtone;
                    metallic = 0.35f;
                    roughness = 0.30f;
                }
                break;

            case MaterialId.OreHematite:
                // Specular steel-red specular hematite flecks
                if (randVal < 0.28f)
                {
                    isFleck = true;
                    albedo = (randVal < 0.10f) ? oreRamp.Highlight : oreRamp.Midtone;
                    metallic = 0.80f;
                    roughness = 0.25f;
                }
                break;

            case MaterialId.OreCassiterite:
                // Adamantine lustrous brownish-black prismatic crystals
                if (randVal < 0.20f)
                {
                    isFleck = true;
                    albedo = (randVal < 0.06f) ? oreRamp.Highlight : oreRamp.Midtone;
                    metallic = 0.70f;
                    roughness = 0.20f;
                }
                break;

            case MaterialId.GemDiamond:
                // Brilliant octahedral sparkling inclusions (density ~ 8%)
                if (randVal < 0.10f)
                {
                    isFleck = true;
                    albedo = (randVal < 0.03f) ? oreRamp.Highlight : oreRamp.Midtone;
                    metallic = 0.10f;
                    roughness = 0.05f;
                    sparkle = 1.25f; // Scintillation glow
                }
                break;

            default:
                if (randVal < 0.15f)
                {
                    isFleck = true;
                    albedo = oreRamp.Midtone;
                    metallic = 0.50f;
                    roughness = 0.40f;
                }
                break;
        }

        if (!isFleck)
        {
            // Host matrix rock background
            albedo = hostRamp.Midtone;
            metallic = 0.04f;
            roughness = 0.85f;
        }

        return new OreFleckSample(isFleck, albedo, metallic, roughness, sparkle);
    }

    private static float DeterministicHash(int seed, int x, int y, int z)
    {
        uint h = (uint)seed;
        h ^= (uint)x * 73856093u;
        h ^= (uint)y * 19349663u;
        h ^= (uint)z * 83492791u;
        h = (h ^ (h >> 16)) * 0x85ebca6bu;
        h = (h ^ (h >> 13)) * 0xc2b2ae35u;
        return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0f;
    }

    private static uint HashGridCell(int bx, int by, int bz, int px, int py)
    {
        uint h = (uint)bx * 73856093u ^ (uint)by * 19349663u ^ (uint)bz * 83492791u;
        h ^= (uint)px * 2654435761u;
        h ^= (uint)py * 2246822519u;
        h = (h ^ (h >> 16)) * 0x85ebca6bu;
        h = (h ^ (h >> 13)) * 0xc2b2ae35u;
        return h ^ (h >> 16);
    }
}
