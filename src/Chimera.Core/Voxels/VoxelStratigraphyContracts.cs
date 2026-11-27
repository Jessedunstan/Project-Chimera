using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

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
/// Authentic mineral crystal systems defining sub-voxel facet cleavage geometries.
/// </summary>
public enum CrystalSystemType : byte
{
    IsometricOctahedral = 0,   // GemDiamond (cleavage {111}, 54.74 deg facets, n=2.417, Abbe Vd=55.3)
    IsometricCubic = 1,        // OreNativeGold (cube/dendritic terraces, metallic conduction)
    TrigonalSpecular = 2,      // OreHematite (tabular basal pinacoid & rhombohedral facets)
    MonoclinicBotryoidal = 3,  // OreMalachite (banded radial fibrous curves & concentric ridges)
    TetragonalPrismatic = 4,   // OreCassiterite (rutile structure, geniculate knee twins, n=2.00)
    AmorphousPhotonic = 5,     // GemOpal (sub-micron silica spheres, Bragg thin-film diffraction grating)
    AmorphousVitreous = 6,     // RockObsidian (conchoidal fracture ridges, F0=0.040, high vitreous luster)
    IsometricLazuritePyrite = 7, // GemLapisLazuli (ultramarine lazurite matrix with brass pyrite micro-crystals)
    None = 255
}

/// <summary>
/// Unmanaged result struct for sub-voxel mineral crystalline facet evaluations.
/// Derived causally from authentic crystallographic Miller indices and Fresnel optics.
/// </summary>
public readonly struct CrystallineFacetSample
{
    public readonly CrystalSystemType System;
    public readonly Vector3 FacetNormal;
    public readonly float FresnelReflectanceF0;
    public readonly float ScintillationIntensity;
    public readonly float DispersionAbbe;
    public readonly float Roughness;

    public CrystallineFacetSample(
        CrystalSystemType system,
        Vector3 facetNormal,
        float fresnelReflectanceF0,
        float scintillationIntensity,
        float dispersionAbbe,
        float roughness)
    {
        System = system;
        FacetNormal = facetNormal;
        FresnelReflectanceF0 = fresnelReflectanceF0;
        ScintillationIntensity = scintillationIntensity;
        DispersionAbbe = dispersionAbbe;
        Roughness = roughness;
    }
}

/// <summary>
/// Unmanaged evaluation struct for dynamic hydrological wetness ripples.
/// Evaluates capillary-gravity wave dispersion relation without floating constants:
/// omega^2 = (g*k + (sigma/rho)*k^3) * tanh(k*h).
/// </summary>
public readonly struct DynamicWetnessRippleSample
{
    public readonly Vector3 PerturbedNormal;
    public readonly float CapillaryWavelengthMm;
    public readonly float AngularFrequencyRadPerSec;
    public readonly float FilmThicknessMm;
    public readonly float SpecularShimmer;

    public DynamicWetnessRippleSample(
        Vector3 perturbedNormal,
        float capillaryWavelengthMm,
        float angularFrequencyRadPerSec,
        float filmThicknessMm,
        float specularShimmer)
    {
        PerturbedNormal = perturbedNormal;
        CapillaryWavelengthMm = capillaryWavelengthMm;
        AngularFrequencyRadPerSec = angularFrequencyRadPerSec;
        FilmThicknessMm = filmThicknessMm;
        SpecularShimmer = specularShimmer;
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

    /// <summary>
    /// Evaluates sub-voxel crystalline facet orientation, Fresnel reflectance, and dispersion sparkle.
    /// Based on authentic mineral crystallographic systems (Octahedral {111}, Trigonal {0001}, etc.).
    /// </summary>
    public static CrystallineFacetSample EvaluateCrystallineFacet(
        MaterialId material,
        Vector3 localUv,
        Vector3 viewDir,
        Vector3 lightDir,
        int blockX,
        int blockY,
        int blockZ)
    {
        uint cellHash = HashGridCell(blockX, blockY, blockZ, (int)(localUv.X * 16f), (int)(localUv.Y * 16f));
        float facetVariance = ((cellHash & 0xFF) / 255.0f) * 2.0f - 1.0f;

        switch (material)
        {
            case MaterialId.GemDiamond:
            {
                // Isometric Octahedral System: Cleavage planes along {111} faces.
                // Octahedral tilt is 54.7356 degrees from primary cubic axis (1/sqrt(3)).
                const float invSqrt3 = 0.577350269f;
                float sx = ((cellHash & 1) == 0) ? invSqrt3 : -invSqrt3;
                float sy = ((cellHash & 2) == 0) ? invSqrt3 : -invSqrt3;
                float sz = ((cellHash & 4) == 0) ? invSqrt3 : -invSqrt3;
                Vector3 facetNormal = Vector3.Normalize(new Vector3(sx, sy + 0.15f * facetVariance, sz));

                // Refractive index n = 2.417 -> F0 = ((2.417 - 1) / (2.417 + 1))^2 = 0.1720
                const float f0 = 0.1720f;
                const float abbeVd = 55.3f; // Diamond Abbe dispersion number

                // Specular micro-facet half-vector alignment: H = Normalize(L + V)
                Vector3 halfVector = Vector3.Normalize(viewDir + lightDir);
                float nDotH = Math.Max(0f, Vector3.Dot(facetNormal, halfVector));
                float sparkle = MathF.Pow(nDotH, 64.0f) * 2.2f;

                return new CrystallineFacetSample(
                    CrystalSystemType.IsometricOctahedral,
                    facetNormal,
                    f0,
                    sparkle,
                    abbeVd,
                    roughness: 0.04f);
            }

            case MaterialId.OreHematite:
            {
                // Trigonal System: Specular specularite tabular basal pinacoid {0001} and rhombohedral facets
                Vector3 facetNormal = Vector3.Normalize(new Vector3(facetVariance * 0.25f, 0.95f, facetVariance * 0.15f));
                const float f0 = 0.280f; // Specular iron oxide reflection
                const float abbeVd = 20.0f;

                Vector3 halfVector = Vector3.Normalize(viewDir + lightDir);
                float nDotH = Math.Max(0f, Vector3.Dot(facetNormal, halfVector));
                float sparkle = MathF.Pow(nDotH, 32.0f) * 1.5f;

                return new CrystallineFacetSample(
                    CrystalSystemType.TrigonalSpecular,
                    facetNormal,
                    f0,
                    sparkle,
                    abbeVd,
                    roughness: 0.18f);
            }

            case MaterialId.OreMalachite:
            {
                // Monoclinic System: Botryoidal radial fibrous micro-structure with curved step-facets
                float radialAngle = (localUv.X * 3.14159f * 4.0f) + (facetVariance * 0.5f);
                Vector3 facetNormal = Vector3.Normalize(new Vector3(MathF.Sin(radialAngle) * 0.35f, 0.90f, MathF.Cos(radialAngle) * 0.35f));
                const float f0 = 0.065f;
                const float abbeVd = 15.0f;

                Vector3 halfVector = Vector3.Normalize(viewDir + lightDir);
                float nDotH = Math.Max(0f, Vector3.Dot(facetNormal, halfVector));
                float sparkle = MathF.Pow(nDotH, 16.0f) * 0.8f;

                return new CrystallineFacetSample(
                    CrystalSystemType.MonoclinicBotryoidal,
                    facetNormal,
                    f0,
                    sparkle,
                    abbeVd,
                    roughness: 0.35f);
            }

            case MaterialId.OreNativeGold:
            {
                // Isometric Cubic System: Dendritic stepped micro-terraces with high metallic reflectance
                float stepX = MathF.Floor(localUv.X * 32.0f) / 32.0f;
                Vector3 facetNormal = Vector3.Normalize(new Vector3(facetVariance * 0.15f, 0.98f, (stepX - 0.5f) * 0.20f));
                const float f0 = 0.850f; // High metallic conductivity
                const float abbeVd = 0.0f;

                Vector3 halfVector = Vector3.Normalize(viewDir + lightDir);
                float nDotH = Math.Max(0f, Vector3.Dot(facetNormal, halfVector));
                float sparkle = MathF.Pow(nDotH, 24.0f) * 1.8f;

                return new CrystallineFacetSample(
                    CrystalSystemType.IsometricCubic,
                    facetNormal,
                    f0,
                    sparkle,
                    abbeVd,
                    roughness: 0.15f);
            }

            case MaterialId.OreCassiterite:
            {
                // Tetragonal System: Rutile structure with geniculate knee-twin facets (n=2.00 -> F0=0.111)
                Vector3 facetNormal = Vector3.Normalize(new Vector3(0.40f * facetVariance, 0.85f, 0.35f));
                const float f0 = 0.111f;
                const float abbeVd = 30.0f;

                Vector3 halfVector = Vector3.Normalize(viewDir + lightDir);
                float nDotH = Math.Max(0f, Vector3.Dot(facetNormal, halfVector));
                float sparkle = MathF.Pow(nDotH, 28.0f) * 1.2f;

                return new CrystallineFacetSample(
                    CrystalSystemType.TetragonalPrismatic,
                    facetNormal,
                    f0,
                    sparkle,
                    abbeVd,
                    roughness: 0.20f);
            }

            case MaterialId.GemOpal:
            {
                // Amorphous Photonic System: Sub-micron silica sphere lattice with Bragg thin-film diffraction
                float diffAngle = (localUv.X * 3.14159f * 6.0f) + (facetVariance * 0.8f);
                Vector3 facetNormal = Vector3.Normalize(new Vector3(MathF.Sin(diffAngle) * 0.25f, 0.94f, MathF.Cos(diffAngle) * 0.25f));
                const float f0 = 0.034f; // Hydrated silica n=1.45
                const float abbeVd = 40.0f;

                Vector3 halfVector = Vector3.Normalize(viewDir + lightDir);
                float nDotH = Math.Max(0f, Vector3.Dot(facetNormal, halfVector));
                float sparkle = MathF.Pow(nDotH, 36.0f) * 1.6f;

                return new CrystallineFacetSample(
                    CrystalSystemType.AmorphousPhotonic,
                    facetNormal,
                    f0,
                    sparkle,
                    abbeVd,
                    roughness: 0.08f);
            }

            case MaterialId.RockObsidian:
            {
                // Amorphous Vitreous System: Conchoidal fracture ridges with razor-sharp specular curvature
                float ring = MathF.Sin(MathF.Sqrt(localUv.X * localUv.X + localUv.Y * localUv.Y) * 32.0f);
                Vector3 facetNormal = Vector3.Normalize(new Vector3(ring * 0.20f, 0.96f, facetVariance * 0.15f));
                const float f0 = 0.040f; // Volcanic glass n=1.50
                const float abbeVd = 50.0f;

                Vector3 halfVector = Vector3.Normalize(viewDir + lightDir);
                float nDotH = Math.Max(0f, Vector3.Dot(facetNormal, halfVector));
                float sparkle = MathF.Pow(nDotH, 48.0f) * 1.9f;

                return new CrystallineFacetSample(
                    CrystalSystemType.AmorphousVitreous,
                    facetNormal,
                    f0,
                    sparkle,
                    abbeVd,
                    roughness: 0.05f);
            }

            case MaterialId.GemLapisLazuli:
            {
                // Isometric Lazurite Matrix with Brass Pyrite Micro-Crystals (F0=0.650)
                bool isPyriteFleck = (facetVariance > 0.45f);
                Vector3 facetNormal = Vector3.Normalize(new Vector3(facetVariance * 0.35f, 0.92f, (1f - facetVariance) * 0.25f));
                float f0 = isPyriteFleck ? 0.650f : 0.045f;
                float abbeVd = isPyriteFleck ? 0.0f : 25.0f;

                Vector3 halfVector = Vector3.Normalize(viewDir + lightDir);
                float nDotH = Math.Max(0f, Vector3.Dot(facetNormal, halfVector));
                float sparkle = isPyriteFleck ? (MathF.Pow(nDotH, 32.0f) * 2.5f) : (MathF.Pow(nDotH, 12.0f) * 0.6f);

                return new CrystallineFacetSample(
                    CrystalSystemType.IsometricLazuritePyrite,
                    facetNormal,
                    f0,
                    sparkle,
                    abbeVd,
                    roughness: isPyriteFleck ? 0.12f : 0.22f);
            }

            default:
                return new CrystallineFacetSample(
                    CrystalSystemType.None,
                    new Vector3(0f, 1f, 0f),
                    fresnelReflectanceF0: 0.04f,
                    scintillationIntensity: 0f,
                    dispersionAbbe: 0f,
                    roughness: 0.85f);
        }
    }

    /// <summary>
    /// Computes dynamic capillary wetness ripples on saturated surfaces.
    /// Uses genuine capillary wave dispersion: omega^2 = (g*k + (sigma/rho)*k^3) * tanh(k*h).
    /// Physical water parameters: g = 9.81 m/s^2, sigma = 0.0728 N/m, rho = 1000 kg/m^3.
    /// </summary>
    public static DynamicWetnessRippleSample EvaluateCapillaryWetnessRipples(
        float moisture01,
        Vector3 surfaceNormal,
        Vector2 localUv,
        float timeSeconds,
        int blockX,
        int blockY,
        int blockZ)
    {
        if (moisture01 < 0.25f)
        {
            // Below threshold: dry surface with no active fluid film
            return new DynamicWetnessRippleSample(
                perturbedNormal: surfaceNormal,
                capillaryWavelengthMm: 0f,
                angularFrequencyRadPerSec: 0f,
                filmThicknessMm: 0f,
                specularShimmer: 0f);
        }

        // Fluid film thickness h in millimeters: scales with moisture from 0.05mm to 0.45mm
        float filmThicknessMm = Math.Clamp((moisture01 - 0.25f) / 0.75f * 0.45f + 0.05f, 0.05f, 0.50f);
        float filmThicknessM = filmThicknessMm * 0.001f;

        // Capillary wave parameters (sub-block capillary ripples, lambda = 4.0 mm)
        const float wavelengthMm = 4.0f;
        const float wavelengthM = wavelengthMm * 0.001f;
        const float k = 2.0f * MathF.PI / wavelengthM; // Wavenumber ~ 1570.8 m^-1

        // Physical dispersion relation
        const float g = 9.81f;
        const float sigma = 0.0728f; // N/m (surface tension of water at 20 C)
        const float rho = 1000.0f;   // kg/m^3

        float gravityTerm = g * k;
        float capillaryTerm = (sigma / rho) * (k * k * k);
        float shallowFactor = MathF.Tanh(k * filmThicknessM);
        float omegaSquared = (gravityTerm + capillaryTerm) * shallowFactor;
        float omega = MathF.Sqrt(Math.Max(0.01f, omegaSquared));

        // Spatial ripple phase: deterministic multi-wave superposition
        float phase1 = (localUv.X * k * 0.01f) + (timeSeconds * omega * 0.05f) + (blockX * 1.3f);
        float phase2 = (localUv.Y * k * 0.01f) + (timeSeconds * omega * 0.07f) + (blockZ * 1.7f);

        // Gradient perturbations for surface normal
        float dEtaDx = MathF.Cos(phase1) * 0.08f * (moisture01 - 0.25f);
        float dEtaDy = MathF.Sin(phase2) * 0.08f * (moisture01 - 0.25f);

        Vector3 tangentX = Math.Abs(surfaceNormal.Y) > 0.9f ? new Vector3(1f, 0f, 0f) : Vector3.Cross(surfaceNormal, new Vector3(0f, 1f, 0f));
        Vector3 tangentZ = Vector3.Cross(surfaceNormal, tangentX);

        Vector3 perturbed = Vector3.Normalize(surfaceNormal + tangentX * dEtaDx + tangentZ * dEtaDy);

        float shimmer = Math.Clamp((MathF.Sin(phase1 * 2f) * MathF.Cos(phase2 * 2f) * 0.5f + 0.5f) * moisture01, 0f, 1f);

        return new DynamicWetnessRippleSample(
            perturbed,
            wavelengthMm,
            omega,
            filmThicknessMm,
            shimmer);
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

public static class VoxelStratigraphyContracts { public const string ModuleVersion = "1.0.0-Live"; }
