using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Presentation;

/// <summary>
/// Unmanaged descriptor of a single discrete micro-voxel comprising an embodied tool or weapon.
/// Strictly zero-allocation and adheres to Law X (Voxel Asset Artistry & Pixel-Theory Standard).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct ToolMicroVoxel
{
    public readonly Vector3 LocalPosition;
    public readonly Vector3 Size;
    public readonly uint ColorRgba;
    public readonly MaterialId Material;
    public readonly byte Flags; // Bit 0: IsBladeTip, Bit 1: IsSharpenedFacet, Bit 2: IsGrip

    public ToolMicroVoxel(Vector3 position, Vector3 size, uint colorRgba, MaterialId material, byte flags = 0)
    {
        LocalPosition = position;
        Size = size;
        ColorRgba = colorRgba;
        Material = material;
        Flags = flags;
    }

    public bool IsBladeTip => (Flags & 0x01) != 0;
    public bool IsSharpenedFacet => (Flags & 0x02) != 0;
    public bool IsGrip => (Flags & 0x04) != 0;

    public float VolumeCubicMeters => Size.X * Size.Y * Size.Z;
}

/// <summary>
/// C# Model-layer generator and simulation bridge for authentic pixel-art sculpted voxel tools.
/// Calculates physical mass conservation (<c>m = sum(V_i * rho_i)</c>), sharpening scale degradation,
/// and feeds authoritative striker geometry into <see cref="UniversalKineticStrikerEngine"/>.
/// </summary>
public static class VoxelToolModelGenerator
{
    // Color Palette: Classical Pixel Art Hue-Shifted Forged High-Carbon Steel
    public const uint SteelHighlight = 0xFFD8E6F5; // Warm sky highlight on honed ridge
    public const uint SteelBevel     = 0xFF9DAFC7; // Bevel light facet
    public const uint SteelMidTone   = 0xFF5C687E; // Cold slate steel mid
    public const uint SteelBody      = 0xFF3C4452; // Forge body
    public const uint SteelShadow    = 0xFF22262E; // Deep cool ambient shadow

    // Color Palette: Ash Wood Haft
    public const uint WoodHighlight  = 0xFFC48754; // Sunlit top grain
    public const uint WoodBody       = 0xFF9E6338; // Medium ash wood
    public const uint WoodGrain      = 0xFF6A3E20; // Dark grain line
    public const uint WoodShadow     = 0xFF382012; // Deep shadow underside

    // Color Palette: Leather Grip Wrapping & Bronze Pommel
    public const uint LeatherLight   = 0xFF703E1F;
    public const uint LeatherDark    = 0xFF3A1E0D;
    public const uint BronzeCap      = 0xFF8C6239;

    public const float WoodDensityKgM3 = 680.0f;  // Ash wood
    public const float SteelDensityKgM3 = 7850.0f; // Forged high-carbon steel
    public const float BronzeDensityKgM3 = 8800.0f; // Cast bronze pommel

    /// <summary>
    /// Generates the complete array of micro-voxels for an authentic double-beaked arched miner's pickaxe.
    /// Incorporates sharpening wear (0.0 = blunt/worn, 1.0 = razor-honed).
    /// </summary>
    public static ToolMicroVoxel[] BuildAuthenticVoxelPickaxe(float sharpeningLevel = 1.0f)
    {
        // Clamp sharpening level [0.0..1.0]
        sharpeningLevel = Math.Clamp(sharpeningLevel, 0.0f, 1.0f);

        // Honing/sharpening on a grindstone physically grinds away outer metal voxels.
        // As sharpening increases from 0.0 (unworked/thick stock) to 1.0 (razor-honed), tip volume and mass decrease.
        float tipWearScale = 1.0f - sharpeningLevel * 0.25f;

        var voxels = new System.Collections.Generic.List<ToolMicroVoxel>(80);

        // -------------------------------------------------------------
        // 1. HAFT / SHAFT (Ash Wood with Leather Grip & Pommel Cap)
        // -------------------------------------------------------------
        const float haftWidth = 0.026f;
        const float segmentHeight = 0.038f;
        const int haftSegments = 14;

        // Pommel Cap (Bronze counterweight at base of haft)
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, -0.012f, 0.0f),
            new Vector3(haftWidth * 1.35f, 0.024f, haftWidth * 1.35f),
            BronzeCap,
            MaterialId.MetalBronze));

        for (int i = 0; i < haftSegments; i++)
        {
            float yPos = i * segmentHeight;
            bool isLowerGrip = i < 7;

            // Hue-shifted color selection based on grain & grip
            uint color;
            if (isLowerGrip)
            {
                // Alternating criss-cross leather wrap
                color = (i % 2 == 0) ? LeatherDark : LeatherLight;
            }
            else
            {
                // Ash wood grain alternation
                color = (i % 3 == 0) ? WoodGrain : ((i % 3 == 1) ? WoodBody : WoodHighlight);
            }

            byte flags = isLowerGrip ? (byte)0x04 : (byte)0x00;

            voxels.Add(new ToolMicroVoxel(
                new Vector3(0.0f, yPos, 0.0f),
                new Vector3(haftWidth, segmentHeight, haftWidth),
                color,
                MaterialId.WoodOak,
                flags));
        }

        // -------------------------------------------------------------
        // 2. EYE & COLLAR (Socket Junction)
        // -------------------------------------------------------------
        float collarY = haftSegments * segmentHeight - 0.015f;
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, collarY, 0.0f),
            new Vector3(haftWidth * 1.55f, 0.055f, haftWidth * 1.75f),
            SteelBody,
            MaterialId.MetalIron));

        // Top wedge (Secures head to haft)
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, collarY + 0.035f, 0.0f),
            new Vector3(haftWidth * 0.8f, 0.012f, haftWidth * 0.8f),
            SteelHighlight,
            MaterialId.MetalIron));

        // -------------------------------------------------------------
        // 3. ARCHED PICK HEAD (Forged Steel with Downward Curvature & Tapered Points)
        // -------------------------------------------------------------
        // Primary Striking Beak (Forward / +Z)
        // Curves downward as it extends forward to strike perpendicular to the rock plane.
        BuildPickBeak(voxels, collarY, directionZ: 1.0f, tipWearScale, sharpeningLevel, isPrimary: true);

        // Rear Balancer Beak (Backward / -Z)
        BuildPickBeak(voxels, collarY, directionZ: -1.0f, tipWearScale, sharpeningLevel, isPrimary: false);

        return voxels.ToArray();
    }

    private static void BuildPickBeak(
        System.Collections.Generic.List<ToolMicroVoxel> voxels,
        float collarY,
        float directionZ,
        float tipWearScale,
        float sharpeningLevel,
        bool isPrimary)
    {
        // 5 stepped segments per beak creating an authentic arched parabolic curve
        float[] xzOffsets = { 0.025f, 0.055f, 0.090f, 0.130f, 0.175f };
        float[] yDrop     = { 0.003f, 0.009f, 0.020f, 0.038f, 0.062f }; // Downward curvature
        float[] widths    = { 0.038f, 0.032f, 0.026f, 0.019f, 0.012f }; // Tapering
        float[] heights   = { 0.042f, 0.036f, 0.028f, 0.020f, 0.012f };

        for (int step = 0; step < 5; step++)
        {
            float z = directionZ * xzOffsets[step];
            float y = collarY - yDrop[step];
            float w = widths[step];
            float h = heights[step];
            float l = (step == 4) ? 0.045f * tipWearScale : 0.035f;

            bool isApexTip = (step == 4);
            byte flags = isApexTip ? (byte)0x03 : (byte)0x00; // Blade tip + Sharpened facet

            uint color = step switch
            {
                0 => SteelBody,
                1 => SteelMidTone,
                2 => SteelMidTone,
                3 => SteelBevel,
                _ => isPrimary ? SteelHighlight : SteelBevel
            };

            voxels.Add(new ToolMicroVoxel(
                new Vector3(0.0f, y, z),
                new Vector3(w, h, l),
                color,
                MaterialId.MetalIron,
                flags));
        }
    }

    /// <summary>
    /// Computes the exact physical mass of the tool via discrete micro-voxel volume integration.
    /// Strictly conserves mass: <c>m = sum(V_i * rho_i)</c>.
    /// </summary>
    public static float CalculateToolMassKg(ReadOnlySpan<ToolMicroVoxel> voxels)
    {
        float totalMass = 0.0f;
        for (int i = 0; i < voxels.Length; i++)
        {
            ref readonly var v = ref voxels[i];
            float density = v.Material switch
            {
                MaterialId.WoodOak => WoodDensityKgM3,
                MaterialId.MetalBronze => BronzeDensityKgM3,
                _ => SteelDensityKgM3
            };
            totalMass += v.VolumeCubicMeters * density;
        }

        // Add 0.35kg for player arm/wrist effective coupling mass
        return totalMass + 0.35f;
    }

    /// <summary>
    /// Computes the physical contact area of the primary striking chisel tip in square millimeters.
    /// Sharpening drastically concentrates force: 35 mm² (blunt) down to 10 mm² (razor-honed).
    /// </summary>
    public static float CalculateTipContactAreaMm2(float sharpeningLevel)
    {
        sharpeningLevel = Math.Clamp(sharpeningLevel, 0.0f, 1.0f);
        // Blunt tool spreads force over 35 mm²; Honed tool concentrates force into 11 mm²
        return MathF.Round(11.0f + (1.0f - sharpeningLevel) * 24.0f, 1);
    }

    /// <summary>
    /// Constructs authoritative <see cref="StrikerGeometry"/> for kinetic simulation.
    /// </summary>
    public static StrikerGeometry GetAuthoritativeStriker(float sharpeningLevel, float swingVelocityMs = 12.5f)
    {
        var voxels = BuildAuthenticVoxelPickaxe(sharpeningLevel);
        float mass = CalculateToolMassKg(voxels);
        float tipAreaMm2 = CalculateTipContactAreaMm2(sharpeningLevel);
        float sharpness = 0.65f + 0.35f * Math.Clamp(sharpeningLevel, 0.0f, 1.0f);

        return new StrikerGeometry(
            massKg: mass,
            velocityMs: swingVelocityMs,
            contactAreaMm2: tipAreaMm2,
            sharpnessRatio: sharpness,
            strikerMaterial: MaterialId.MetalIron);
    }
}
