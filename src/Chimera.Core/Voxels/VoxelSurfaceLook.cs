using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Voxels;

/// <summary>The face treatment that the terrain shader draws on a greedy-meshed (block) voxel face.</summary>
public enum VoxelSurfaceKind : byte
{
    /// <summary>The material colour with the older shading (soil, fluids, unknown).</summary>
    Plain = 0,
    /// <summary>Leaf mass of micro-voxel leaf clusters: three ramp tones, dark gaps, light top faces.</summary>
    Foliage = 1,
    /// <summary>Tree bark: vertical grain on the side faces, growth rings on cut faces.</summary>
    Bark = 2,
    /// <summary>Built stone: a tone for each block from a position hash and soft chiselled edges.</summary>
    Masonry = 3,
    /// <summary>Built wood: planks with a tone each, soft seams and grain along the plank.</summary>
    Timber = 4,
    /// <summary>Built metal: brushed streaks and soft edges.</summary>
    Metal = 5,
    /// <summary>Snow: soft drifts, cool shadow tone on the steep and lower faces.</summary>
    Snow = 6,
    /// <summary>Ice: clear tone with darker cracks.</summary>
    Ice = 7,
    /// <summary>Ores and gems: the crystal and vein effects of the shader.</summary>
    OreGem = 8,
    /// <summary>Natural stone blocks: micro-voxel tone grain from the ramp.</summary>
    Rock = 9,
    /// <summary>Woven cloth (a built vine sail): over and under threads, a hem on the thin edges.</summary>
    Cloth = 10
}

/// <summary>One look entry: the face treatment and a hue-shifted colour ramp (shadow, mid, light) for one material.</summary>
public readonly struct VoxelSurfaceLook
{
    public readonly VoxelSurfaceKind Kind;
    /// <summary>Shadow tone: darker and cooler (shifted to blue) than the mid tone.</summary>
    public readonly Vector3 Dark;
    public readonly Vector3 Mid;
    /// <summary>Light tone: lighter and warmer (shifted to yellow) than the mid tone.</summary>
    public readonly Vector3 Light;

    public VoxelSurfaceLook(VoxelSurfaceKind kind, Vector3 dark, Vector3 mid, Vector3 light)
    {
        Kind = kind;
        Dark = dark;
        Mid = mid;
        Light = light;
    }
}

/// <summary>
/// Look data of every material for the block (greedy) faces of the terrain shader (Law X: hue-shifted ramps with at
/// least 3:1 contrast). A face carries a look code: the material id, plus <see cref="BuiltOffset"/> when the voxel was
/// built (architectural or player-built flag). Natural and built voxels of one material can look different: a natural
/// oak trunk shows bark, a built oak block shows timber planks. The ramps derive from <see cref="VoxelColorPalette"/>,
/// except for open-sky leaves and bark, which have their own ramps here. Pure data: no gameplay value changes.
/// </summary>
public static class VoxelSurfaceLookTable
{
    /// <summary>Material ids are below this value (the palette and registry capacity).</summary>
    public const int MaterialCapacity = 512;
    /// <summary>Added to the material id for a built voxel.</summary>
    public const int BuiltOffset = MaterialCapacity;
    /// <summary>Number of look codes (natural and built).</summary>
    public const int CodeCount = MaterialCapacity * 2;
    /// <summary>Smallest contrast (relative luminance, light against dark) of a ramp (Law X).</summary>
    public const float MinRampContrast = 3.0f;

    private static readonly VoxelSurfaceLook[] Looks = new VoxelSurfaceLook[CodeCount];

    static VoxelSurfaceLookTable()
    {
        for (int id = 0; id < MaterialCapacity; id++)
        {
            var mat = (MaterialId)id;
            Vector3 baseColor = VoxelColorPalette.GetBaseColor(mat);
            MaterialCategory category = MaterialRegistry.GetCategory(mat);
            Looks[id] = Derive(NaturalKind(mat, category), baseColor);
            Looks[BuiltOffset + id] = Derive(BuiltKind(mat, category), baseColor);
        }

        // Open-sky foliage. The surface tree species use these flora materials as leaves (ProceduralTreeGrowthEngine);
        // the shader shows them as leaves under open sky and with their own colour in caves or when they glow.
        // Needle leaves (spruce, birch, acacia, mangrove, willow crowns): cool blue-green.
        SetNatural(MaterialId.FloraSporeCap, VoxelSurfaceKind.Foliage, new(0.03f, 0.085f, 0.07f), new(0.11f, 0.25f, 0.13f), new(0.30f, 0.44f, 0.17f));
        // Broad leaves (oak, dark oak, jungle and teak crowns): warm green.
        SetNatural(MaterialId.FloraPlumpHelmet, VoxelSurfaceKind.Foliage, new(0.045f, 0.11f, 0.06f), new(0.17f, 0.34f, 0.10f), new(0.42f, 0.53f, 0.16f));
        SetNatural(MaterialId.FloraLeaves, VoxelSurfaceKind.Foliage, new(0.04f, 0.12f, 0.06f), new(0.15f, 0.38f, 0.13f), new(0.38f, 0.56f, 0.18f));
        // Hanging vines and sky roots: leafy dark green.
        SetNatural(MaterialId.FloraVine, VoxelSurfaceKind.Foliage, new(0.04f, 0.10f, 0.07f), new(0.14f, 0.30f, 0.16f), new(0.36f, 0.48f, 0.20f));
        // Built vine is woven cloth (the sail of a sailing island): pale green-tan fibre.
        Looks[BuiltOffset + (int)MaterialId.FloraVine] = new VoxelSurfaceLook(VoxelSurfaceKind.Cloth, new(0.17f, 0.18f, 0.17f), new(0.50f, 0.50f, 0.34f), new(0.80f, 0.78f, 0.50f));

        // Bark: each species its own ramp (the palette colour is the sawn wood, not the bark).
        SetNatural(MaterialId.WoodOak, VoxelSurfaceKind.Bark, new(0.08f, 0.065f, 0.068f), new(0.27f, 0.21f, 0.15f), new(0.47f, 0.38f, 0.25f));
        SetNatural(MaterialId.WoodPine, VoxelSurfaceKind.Bark, new(0.11f, 0.07f, 0.07f), new(0.36f, 0.22f, 0.15f), new(0.60f, 0.44f, 0.25f));
        SetNatural(MaterialId.WoodRedwood, VoxelSurfaceKind.Bark, new(0.13f, 0.05f, 0.05f), new(0.42f, 0.17f, 0.10f), new(0.66f, 0.36f, 0.16f));
        SetNatural(MaterialId.WoodTowerCap, VoxelSurfaceKind.Bark, new(0.40f, 0.38f, 0.40f), new(0.74f, 0.71f, 0.64f), new(0.95f, 0.92f, 0.78f));
    }

    /// <summary>The look of a code (material id, plus <see cref="BuiltOffset"/> when built).</summary>
    public static VoxelSurfaceLook Get(int code) => (uint)code < CodeCount ? Looks[code] : default;

    /// <summary>The look code of a voxel face.</summary>
    public static int CodeOf(MaterialId material, bool built) =>
        Math.Min((int)material, MaterialCapacity - 1) + (built ? BuiltOffset : 0);

    /// <summary>Contrast of two sRGB colours as the ratio of their relative luminances (each plus 0.05).</summary>
    public static float Contrast(Vector3 light, Vector3 dark) =>
        (RelativeLuminance(light) + 0.05f) / (RelativeLuminance(dark) + 0.05f);

    public static float RelativeLuminance(Vector3 srgb)
    {
        static float Lin(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        return (0.2126f * Lin(srgb.X)) + (0.7152f * Lin(srgb.Y)) + (0.0722f * Lin(srgb.Z));
    }

    private static void SetNatural(MaterialId mat, VoxelSurfaceKind kind, Vector3 dark, Vector3 mid, Vector3 light) =>
        Looks[(int)mat] = new VoxelSurfaceLook(kind, dark, mid, light);

    private static VoxelSurfaceKind NaturalKind(MaterialId mat, MaterialCategory category)
    {
        if (mat == MaterialId.SolidSnow) return VoxelSurfaceKind.Snow;
        if (mat == MaterialId.SolidIce) return VoxelSurfaceKind.Ice;
        if (MaterialRegistry.IsWood(mat)) return VoxelSurfaceKind.Bark;
        return category switch
        {
            MaterialCategory.Ore or MaterialCategory.Gem => VoxelSurfaceKind.OreGem,
            MaterialCategory.SedimentaryRock or MaterialCategory.MetamorphicRock or MaterialCategory.IgneousExtrusiveRock or MaterialCategory.IgneousIntrusiveRock => VoxelSurfaceKind.Rock,
            MaterialCategory.Metal => mat == MaterialId.MetalAdamantine ? VoxelSurfaceKind.OreGem : VoxelSurfaceKind.Metal,
            _ => VoxelSurfaceKind.Plain
        };
    }

    private static VoxelSurfaceKind BuiltKind(MaterialId mat, MaterialCategory category)
    {
        if (mat == MaterialId.SolidSnow) return VoxelSurfaceKind.Snow;
        if (mat == MaterialId.SolidIce) return VoxelSurfaceKind.Ice;
        if (MaterialRegistry.IsWood(mat)) return VoxelSurfaceKind.Timber;
        return category switch
        {
            MaterialCategory.Gem => VoxelSurfaceKind.OreGem,
            MaterialCategory.Ore or MaterialCategory.SedimentaryRock or MaterialCategory.MetamorphicRock or MaterialCategory.IgneousExtrusiveRock or MaterialCategory.IgneousIntrusiveRock => VoxelSurfaceKind.Masonry,
            MaterialCategory.Metal => mat == MaterialId.MetalAdamantine ? VoxelSurfaceKind.OreGem : VoxelSurfaceKind.Metal,
            _ => VoxelSurfaceKind.Plain
        };
    }

    /// <summary>
    /// A ramp from one base colour: the shadow tone is darker and shifted to a cool blue, the light tone is lighter
    /// and shifted to a warm yellow. The shadow tone darkens further (and for a near-black material the light tone rises) until the ramp has 3:1 contrast.
    /// </summary>
    private static VoxelSurfaceLook Derive(VoxelSurfaceKind kind, Vector3 baseColor)
    {
        var cool = new Vector3(0.80f, 0.90f, 1.25f);  // shadow hue shift (more blue, less red)
        var warm = new Vector3(1.12f, 1.05f, 0.86f);  // light hue shift (more red and green, less blue)
        Vector3 light = Vector3.Clamp(baseColor * 1.18f * warm, Vector3.Zero, new Vector3(0.97f));
        Vector3 dark = Vector3.Clamp(baseColor * 0.50f * cool, Vector3.Zero, Vector3.One);
        for (int i = 0; i < 32 && Contrast(light, dark) < MinRampContrast; i++) dark *= 0.85f;
        // A near-black material cannot reach the contrast by a darker shadow: its light tone (the highlight) rises.
        for (int i = 0; i < 64 && Contrast(light, dark) < MinRampContrast; i++) light += (Vector3.One - light) * 0.08f;
        return new VoxelSurfaceLook(kind, dark, baseColor, light);
    }
}

/// <summary>Art values of the block face looks (sliders 1110 - 1116), read once from a <see cref="ContinuousParameterBank"/>.</summary>
public readonly struct VoxelBlockLookSettings
{
    /// <summary>Tone change between blocks, planks and leaf cells [0..0.6].</summary>
    public readonly float FaceVariation;
    /// <summary>Darkening at the edge of a built block [0..0.8].</summary>
    public readonly float EdgeDarkening;
    /// <summary>Part of a block face that the edge darkening covers [0.01..0.4].</summary>
    public readonly float EdgeWidth;
    /// <summary>Darkening in the gaps between leaf clusters [0..1].</summary>
    public readonly float FoliageGapShade;
    /// <summary>Strength of the bark furrows and the wood grain [0..1].</summary>
    public readonly float BarkGrainStrength;
    /// <summary>Micro-voxel cells of face detail for each metre.</summary>
    public readonly float MicroCellsPerMetre;
    /// <summary>Distance (m) where the fine face detail has faded to the mean tone.</summary>
    public readonly float DetailRangeM;

    public VoxelBlockLookSettings(float faceVariation, float edgeDarkening, float edgeWidth, float foliageGapShade, float barkGrainStrength, float microCellsPerMetre, float detailRangeM)
    {
        FaceVariation = faceVariation;
        EdgeDarkening = edgeDarkening;
        EdgeWidth = edgeWidth;
        FoliageGapShade = foliageGapShade;
        BarkGrainStrength = barkGrainStrength;
        MicroCellsPerMetre = microCellsPerMetre;
        DetailRangeM = detailRangeM;
    }

    public static VoxelBlockLookSettings FromBank(ContinuousParameterBank bank) => new(
        bank.GetSliderValue(SliderId.VoxelLookFaceVariation),
        bank.GetSliderValue(SliderId.VoxelLookEdgeDarkening),
        bank.GetSliderValue(SliderId.VoxelLookEdgeWidth),
        bank.GetSliderValue(SliderId.VoxelLookFoliageGapShade),
        bank.GetSliderValue(SliderId.VoxelLookBarkGrainStrength),
        bank.GetSliderValue(SliderId.VoxelLookMicroCellsPerMetre),
        bank.GetSliderValue(SliderId.VoxelLookDetailRange));
}
