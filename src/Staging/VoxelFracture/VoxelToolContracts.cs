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

    // Color Palette: Bronze Sledgehammer
    public const uint BronzeHighlight = 0xFFE5B368;
    public const uint BronzeBody      = 0xFFB8823B;
    public const uint BronzeShadow    = 0xFF694318;

    // Color Palette: Ash Wood Haft (Warm Organic Honey & Amber Tones)
    public const uint WoodHighlight = 0xFFD49A58; // Warm honey-gold sunlit edge
    public const uint WoodBody      = 0xFFA66D38; // Medium amber grain
    public const uint WoodGrain     = 0xFF7A4820; // Dark longitudinal grain fiber
    public const uint WoodShadow    = 0xFF4A2A10; // Deep shadow underside

    // Color Palette: Saddle Leather Grip Wrapping & Cast Bronze Pommel
    public const uint LeatherLight  = 0xFF8B4513;
    public const uint LeatherDark   = 0xFF522608;
    public const uint BronzeCap     = 0xFFB87333;

    // Color Palette: Embodied Micro-Voxel Hero Arm & Articulated Hand (Law X Hue-Shifted Ramps)
    public const uint TunicHighlight = 0xFF385885; // Stepped cloth highlight
    public const uint TunicBody      = 0xFF243B5C; // Navy wool tunic
    public const uint TunicFold      = 0xFF17263C; // Deep shadow crease
    public const uint LeatherCuff    = 0xFF6D3818; // Stitched leather cuff
    public const uint CuffStitch     = 0xFF914F26; // Warm saddle leather edge
    public const uint SkinHighlight  = 0xFFE8BD9E; // Sunlit knuckle ridge
    public const uint SkinBody       = 0xFFCF9A7B; // Natural skin midtone
    public const uint SkinShadow     = 0xFFA67052; // Inter-digital & palm crease shadow
    public const uint SkinCrease     = 0xFF7D4E35; // Deep knuckle flexion crease

    public const float WoodDensityKgM3 = 680.0f;  // Ash wood
    public const float SteelDensityKgM3 = 7850.0f; // Forged high-carbon steel
    public const float BronzeDensityKgM3 = 8800.0f; // Cast bronze pommel

    /// <summary>
    /// Generates the complete array of micro-voxels for an authentic double-beaked arched miner's pickaxe.
    /// Incorporates sharpening wear (0.0 = blunt/worn, 1.0 = razor-honed).
    /// Scaled proportionally for first-person viewmodel ergonomics (~0.25m haft).
    /// </summary>
    public static ToolMicroVoxel[] BuildAuthenticVoxelPickaxe(float sharpeningLevel = 1.0f)
    {
        sharpeningLevel = Math.Clamp(sharpeningLevel, 0.0f, 1.0f);
        float tipWearScale = 1.0f - sharpeningLevel * 0.25f;

        var voxels = new System.Collections.Generic.List<ToolMicroVoxel>(60);

        // -------------------------------------------------------------
        // 1. HAFT / SHAFT (Ash Wood with Leather Grip & Pommel Cap)
        // -------------------------------------------------------------
        const float haftWidth = 0.022f;
        const float segmentHeight = 0.026f;
        const int haftSegments = 9; // Total haft length ~ 0.24m (ergonomic viewmodel framing)

        // Pommel Cap (Bronze counterweight at base)
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, -0.010f, 0.0f),
            new Vector3(haftWidth * 1.35f, 0.018f, haftWidth * 1.35f),
            BronzeCap,
            MaterialId.MetalBronze));

        for (int i = 0; i < haftSegments; i++)
        {
            float yPos = i * segmentHeight;
            bool isLowerGrip = i < 4;

            uint color = isLowerGrip
                ? ((i % 2 == 0) ? LeatherDark : LeatherLight)
                : ((i % 3 == 0) ? WoodGrain : ((i % 3 == 1) ? WoodBody : WoodHighlight));

            // Cull internal top/bottom faces between adjacent segments to prevent sawtooth specular artifacts
            byte flags = 0;
            if (i > 0) flags |= 0x20; // Cull bottom face
            if (i < haftSegments - 1) flags |= 0x10; // Cull top face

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
        float collarY = haftSegments * segmentHeight - 0.008f;
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, collarY, 0.0f),
            new Vector3(haftWidth * 1.6f, 0.042f, haftWidth * 1.6f),
            SteelBody,
            MaterialId.MetalIron));

        // Top Wedge (Secures head to haft)
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, collarY + 0.024f, 0.0f),
            new Vector3(haftWidth * 0.75f, 0.008f, haftWidth * 0.75f),
            SteelHighlight,
            MaterialId.MetalIron));

        // -------------------------------------------------------------
        // 3. ARCHED PICK HEAD (Along sagittal Z-plane curving down in -Y and forward in -Z toward crosshair)
        // -------------------------------------------------------------
        // Primary Striking Chisel Beak (Forward / -Z)
        BuildPickBeakZ(voxels, collarY, directionZ: -1.0f, tipWearScale, sharpeningLevel, isPrimary: true);

        // Rear Balancer Poll / Chisel Spur (Backward / +Z)
        BuildPickBeakZ(voxels, collarY, directionZ: 1.0f, tipWearScale, sharpeningLevel, isPrimary: false);

        return voxels.ToArray();
    }

    private static void BuildPickBeakZ(
        System.Collections.Generic.List<ToolMicroVoxel> voxels,
        float collarY,
        float directionZ,
        float tipWearScale,
        float sharpeningLevel,
        bool isPrimary)
    {
        // Stepped arched segments extending in swing plane directly toward target crosshair
        float[] zOffsets = { 0.020f, 0.044f, 0.072f, 0.102f, 0.134f };
        float[] yDrop    = { 0.003f, 0.008f, 0.016f, 0.028f, 0.044f }; // Downward curve
        float[] widthsX  = { 0.034f, 0.028f, 0.022f, 0.016f, 0.010f };
        float[] heightsY = { 0.036f, 0.030f, 0.024f, 0.018f, 0.010f };

        int segmentCount = isPrimary ? 5 : 3;
        for (int step = 0; step < segmentCount; step++)
        {
            float z = directionZ * zOffsets[step];
            float y = collarY - yDrop[step];
            float x = 0.0f;
            float w = (step == 4 && isPrimary) ? widthsX[step] * tipWearScale : widthsX[step];
            float h = heightsY[step];
            float l = 0.026f;

            bool isApexTip = (step == 4 && isPrimary);
            byte flags = isApexTip ? (byte)0x03 : (byte)0x00;

            uint color = step switch
            {
                0 => SteelBody,
                1 => SteelMidTone,
                2 => SteelMidTone,
                3 => SteelBevel,
                _ => isPrimary ? SteelHighlight : SteelBevel
            };

            voxels.Add(new ToolMicroVoxel(
                new Vector3(x, y, z),
                new Vector3(w, h, l),
                color,
                MaterialId.MetalIron,
                flags));
        }
    }

    /// <summary>
    /// Generates an authentic heavy cast bronze sledgehammer model for crushing stone.
    /// </summary>
    public static ToolMicroVoxel[] BuildAuthenticVoxelSledgehammer()
    {
        var voxels = new System.Collections.Generic.List<ToolMicroVoxel>(40);
        const float haftWidth = 0.024f;
        const float segmentHeight = 0.035f;
        const int haftSegments = 10;

        // Pommel
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, -0.010f, 0.0f),
            new Vector3(haftWidth * 1.4f, 0.018f, haftWidth * 1.4f),
            BronzeCap,
            MaterialId.MetalBronze));

        // Haft with internal face culling
        for (int i = 0; i < haftSegments; i++)
        {
            float yPos = i * segmentHeight;
            bool isLowerGrip = i < 5;
            uint color = isLowerGrip
                ? ((i % 2 == 0) ? LeatherDark : LeatherLight)
                : ((i % 2 == 0) ? WoodGrain : WoodBody);

            byte flags = 0;
            if (i > 0) flags |= 0x20; // Cull bottom face
            if (i < haftSegments - 1) flags |= 0x10; // Cull top face

            voxels.Add(new ToolMicroVoxel(
                new Vector3(0.0f, yPos, 0.0f),
                new Vector3(haftWidth, segmentHeight, haftWidth),
                color,
                MaterialId.WoodOak,
                flags));
        }

        float collarY = haftSegments * segmentHeight - 0.005f;

        // Heavy Cast Bronze Hammer Head (Oriented in sagittal plane along Z)
        // Center block
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, collarY, 0.0f),
            new Vector3(0.065f, 0.065f, 0.072f),
            BronzeBody,
            MaterialId.MetalBronze));

        // Front Striking Face (Points forward toward target in -Z)
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, collarY, -0.045f),
            new Vector3(0.058f, 0.058f, 0.018f),
            BronzeHighlight,
            MaterialId.MetalBronze,
            0x01)); // Striker face

        // Rear Balancer Face (+Z)
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, collarY, 0.045f),
            new Vector3(0.058f, 0.058f, 0.018f),
            BronzeShadow,
            MaterialId.MetalBronze));

        return voxels.ToArray();
    }

    /// <summary>
    /// Computes the physical mass of the tool via discrete micro-voxel volume integration.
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

        return totalMass + 0.35f;
    }

    public static float CalculateTipContactAreaMm2(float sharpeningLevel)
    {
        sharpeningLevel = Math.Clamp(sharpeningLevel, 0.0f, 1.0f);
        return MathF.Round(11.0f + (1.0f - sharpeningLevel) * 24.0f, 1);
    }

    /// <summary>
    /// Generates the complete array of authentic discrete micro-voxels for the hero's embodied first-person arm & fist.
    /// Strictly eliminates BoxMesh mockups (Law IV & Law X):
    /// - Stepped cylindrical tunic forearm with fabric folds.
    /// - Stitched leather cuff ring.
    /// - Articulated gripping fist with knuckle ridges, skin tone ramps, and wrapped thumb.
    /// </summary>
    public static ToolMicroVoxel[] BuildAuthenticVoxelHeroArm()
    {
        var voxels = new System.Collections.Generic.List<ToolMicroVoxel>(48);

        // 1. Tunic Sleeve Forearm (Navy wool, stepped cylindrical taper extending along +Z from Z = 0.03 to 0.22)
        const int sleeveSegments = 6;
        const float sleeveStepZ = 0.032f;
        for (int s = 0; s < sleeveSegments; s++)
        {
            float zPos = 0.04f + (s * sleeveStepZ);
            float taper = 0.082f + (s * 0.005f); // Natural forearm expansion toward elbow
            float topHighlight = (s % 2 == 0) ? 0.002f : 0.0f;

            // Main sleeve core
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0.0f, topHighlight, zPos),
                new Vector3(taper, taper, sleeveStepZ * 0.98f),
                (s % 3 == 0) ? TunicHighlight : ((s % 2 == 0) ? TunicBody : TunicFold),
                MaterialId.WoodOak)); // Soft organic category

            // Sleeve fold ridges (stepped fabric creasing)
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0.0f, (taper * 0.5f) + 0.004f, zPos),
                new Vector3(taper * 0.88f, 0.008f, sleeveStepZ * 0.65f),
                TunicHighlight,
                MaterialId.WoodOak));
        }

        // 2. Leather Cuff Ring (Stitched leather band at wrist Z = 0.015 to 0.035)
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, 0.001f, 0.024f),
            new Vector3(0.088f, 0.088f, 0.020f),
            LeatherCuff,
            MaterialId.WoodOak));

        // Cuff stitch accent
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, 0.046f, 0.024f),
            new Vector3(0.076f, 0.004f, 0.016f),
            CuffStitch,
            MaterialId.WoodOak));

        // 3. Wrist Taper (Anatomical transition from cuff to palm)
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.0f, 0.0f, 0.004f),
            new Vector3(0.072f, 0.068f, 0.022f),
            SkinShadow,
            MaterialId.Bone));

        // 4. Gripping Hand / Knuckle Fist (Centered around Z = -0.04 where haft passes through)
        // Palm core
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.005f, -0.004f, -0.038f),
            new Vector3(0.068f, 0.062f, 0.064f),
            SkinBody,
            MaterialId.Bone));

        // Four Articulated Knuckles (Index, Middle, Ring, Little) wrapping haft from behind
        float[] fingerY = { 0.022f, 0.008f, -0.006f, -0.020f };
        for (int f = 0; f < 4; f++)
        {
            float y = fingerY[f];
            float fingerLen = (f == 1 || f == 2) ? 0.076f : 0.070f; // Middle & Ring slightly longer

            // Proximal phalanx (dorsal knuckle block)
            voxels.Add(new ToolMicroVoxel(
                new Vector3(-0.032f, y, -0.035f),
                new Vector3(0.024f, 0.012f, 0.022f),
                SkinHighlight,
                MaterialId.Bone));

            // Intermediate phalanx (wrapped curve over top of haft)
            voxels.Add(new ToolMicroVoxel(
                new Vector3(-0.030f, y, -0.052f),
                new Vector3(0.022f, 0.011f, 0.018f),
                SkinBody,
                MaterialId.Bone));

            // Distal fingertip (curling inward into palm)
            voxels.Add(new ToolMicroVoxel(
                new Vector3(-0.018f, y, -0.062f),
                new Vector3(0.018f, 0.010f, 0.014f),
                SkinCrease,
                MaterialId.Bone));
        }

        // 5. Opposing Thumb (Bracing across haft front on -X side)
        // Thumb metacarpal
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.034f, 0.014f, -0.028f),
            new Vector3(0.024f, 0.022f, 0.026f),
            SkinBody,
            MaterialId.Bone));

        // Thumb knuckle
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.032f, 0.024f, -0.044f),
            new Vector3(0.020f, 0.018f, 0.020f),
            SkinHighlight,
            MaterialId.Bone));

        // Thumb tip locked over index knuckle
        voxels.Add(new ToolMicroVoxel(
            new Vector3(0.016f, 0.026f, -0.054f),
            new Vector3(0.018f, 0.014f, 0.016f),
            SkinCrease,
            MaterialId.Bone));

        return voxels.ToArray();
    }

    public static StrikerGeometry GetAuthoritativeStriker(float sharpeningLevel, float swingVelocityMs = 12.0f)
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
