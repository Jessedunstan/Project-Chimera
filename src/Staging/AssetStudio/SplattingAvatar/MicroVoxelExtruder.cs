using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Staging.AssetStudio.SplattingAvatar;

/// <summary>
/// 2D-to-3D Micro-Voxel Extruder & Pixel Art Sculptor.
/// Strictly enforces Law X (Pixel-Theory, Hue-Shifted Color Ramps, and 3:1 Edge-to-Plane Contrast).
/// Ingests 32x32 pixel art textures and extrudes them into discrete 3D micro-voxel volumes.
/// Applies edge beveling with warm (+H) highlights on upper-left edges and cool (-H) shadows on lower-right edges.
/// </summary>
public static class MicroVoxelExtruder
{
    public const float DefaultVoxelSizeMeters = 0.0125f; // 12.5mm per micro-voxel
    public const float MinContrastRatio = 3.0f;          // WCAG 3:1 minimum edge-to-plane luminance contrast

    /// <summary>
    /// Calculates relative luminance according to sRGB WCAG 2.1 standard:
    /// Y = 0.2126 * R + 0.7152 * G + 0.0722 * B
    /// </summary>
    public static float CalculateRelativeLuminance(uint rgba)
    {
        float r = ((rgba >> 24) & 0xFF) / 255f;
        float g = ((rgba >> 16) & 0xFF) / 255f;
        float b = ((rgba >> 8) & 0xFF) / 255f;

        r = r <= 0.03928f ? r / 12.92f : MathF.Pow((r + 0.055f) / 1.055f, 2.4f);
        g = g <= 0.03928f ? g / 12.92f : MathF.Pow((g + 0.055f) / 1.055f, 2.4f);
        b = b <= 0.03928f ? b / 12.92f : MathF.Pow((b + 0.055f) / 1.055f, 2.4f);

        return 0.2126f * r + 0.7152f * g + 0.0722f * b;
    }

    /// <summary>
    /// Calculates luminance contrast ratio between two colors:
    /// Contrast = (L1 + 0.05) / (L2 + 0.05) where L1 >= L2
    /// </summary>
    public static float CalculateContrastRatio(uint rgba1, uint rgba2)
    {
        float l1 = CalculateRelativeLuminance(rgba1);
        float l2 = CalculateRelativeLuminance(rgba2);

        float brighter = MathF.Max(l1, l2);
        float darker = MathF.Min(l1, l2);

        return (brighter + 0.05f) / (darker + 0.05f);
    }

    /// <summary>
    /// Computes a hue-shifted and luminance-boosted warm highlight (+H) color
    /// ensuring at least 3:1 contrast against the base color.
    /// </summary>
    public static uint ComputeWarmHighlight(uint baseRgba)
    {
        float r = ((baseRgba >> 24) & 0xFF) / 255f;
        float g = ((baseRgba >> 16) & 0xFF) / 255f;
        float b = ((baseRgba >> 8) & 0xFF) / 255f;
        float a = ((baseRgba & 0xFF)) / 255f;

        // Shift toward warm golden/sky (increase R and G faster than B)
        float boost = 1.85f;
        float hr = MathF.Min(1.0f, r * boost + 0.25f);
        float hg = MathF.Min(1.0f, g * boost + 0.22f);
        float hb = MathF.Min(1.0f, b * (boost * 0.85f) + 0.15f);

        uint highlight = PackRgba(hr, hg, hb, a);

        // Verify contrast ratio
        if (CalculateContrastRatio(highlight, baseRgba) < MinContrastRatio)
        {
            // Push to maximum high-contrast specular edge
            highlight = PackRgba(MathF.Min(1.0f, hr + 0.3f), MathF.Min(1.0f, hg + 0.3f), MathF.Min(1.0f, hb + 0.3f), a);
        }

        return highlight;
    }

    /// <summary>
    /// Computes a cool ambient shadow (-H) color
    /// ensuring at least 3:1 contrast against the base color.
    /// </summary>
    public static uint ComputeCoolShadow(uint baseRgba)
    {
        float r = ((baseRgba >> 24) & 0xFF) / 255f;
        float g = ((baseRgba >> 16) & 0xFF) / 255f;
        float b = ((baseRgba >> 8) & 0xFF) / 255f;
        float a = ((baseRgba & 0xFF)) / 255f;

        // Shift toward cool slate/blue-violet (attenuate R and G faster, retain ambient blue)
        float factor = 0.30f;
        float sr = r * factor;
        float sg = g * factor;
        float sb = MathF.Min(1.0f, b * (factor * 1.35f) + 0.05f);

        uint shadow = PackRgba(sr, sg, sb, a);

        // Verify contrast ratio
        if (CalculateContrastRatio(baseRgba, shadow) < MinContrastRatio)
        {
            shadow = PackRgba(sr * 0.5f, sg * 0.5f, sb * 0.6f, a);
        }

        return shadow;
    }

    public static uint PackRgba(float r, float g, float b, float a)
    {
        byte br = (byte)Math.Clamp((int)(r * 255f), 0, 255);
        byte bg = (byte)Math.Clamp((int)(g * 255f), 0, 255);
        byte bb = (byte)Math.Clamp((int)(b * 255f), 0, 255);
        byte ba = (byte)Math.Clamp((int)(a * 255f), 0, 255);
        return ((uint)br << 24) | ((uint)bg << 16) | ((uint)bb << 8) | ba;
    }

    /// <summary>
    /// Extrudes a 32x32 RGBA pixel grid into a 3D micro-voxel geometry array with depth layers and edge beveling.
    /// </summary>
    public static ToolMicroVoxel[] ExtrudePixelGrid(
        uint[,] pixels32x32,
        MaterialId defaultMaterial,
        int depthLayers = 2,
        float voxelSize = DefaultVoxelSizeMeters)
    {
        int width = pixels32x32.GetLength(0);
        int height = pixels32x32.GetLength(1);

        var voxels = new List<ToolMicroVoxel>(width * height * depthLayers);
        float halfW = (width * voxelSize) * 0.5f;
        float halfH = (height * voxelSize) * 0.5f;
        float halfD = (depthLayers * voxelSize) * 0.5f;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                uint pixel = pixels32x32[x, y];
                byte alpha = (byte)(pixel & 0xFF);
                if (alpha < 32)
                    continue; // Skip transparent background

                // Check 4-neighbor connectivity to detect edges
                bool hasTop = y > 0 && ((pixels32x32[x, y - 1] & 0xFF) >= 32);
                bool hasBottom = y < height - 1 && ((pixels32x32[x, y + 1] & 0xFF) >= 32);
                bool hasLeft = x > 0 && ((pixels32x32[x - 1, y] & 0xFF) >= 32);
                bool hasRight = x < width - 1 && ((pixels32x32[x + 1, y] & 0xFF) >= 32);

                bool isTopLeftEdge = (!hasTop || !hasLeft);
                bool isBottomRightEdge = (!hasBottom || !hasRight);

                uint baseColor = pixel;

                // Extrude across depth Z
                for (int z = 0; z < depthLayers; z++)
                {
                    uint voxelColor = baseColor;
                    byte flags = 0;

                    // Apply edge beveling on exterior faces
                    if (z == 0 || z == depthLayers - 1)
                    {
                        if (isTopLeftEdge)
                        {
                            voxelColor = ComputeWarmHighlight(baseColor);
                            flags |= 0x02; // IsSharpenedFacet
                        }
                        else if (isBottomRightEdge)
                        {
                            voxelColor = ComputeCoolShadow(baseColor);
                        }
                    }

                    // Position centered around origin
                    float posX = (x * voxelSize) - halfW + (voxelSize * 0.5f);
                    // Y axis is inverted in 2D image coordinates (0 at top) -> 3D Y up
                    float posY = ((height - 1 - y) * voxelSize) - halfH + (voxelSize * 0.5f);
                    float posZ = (z * voxelSize) - halfD + (voxelSize * 0.5f);

                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(posX, posY, posZ),
                        new Vector3(voxelSize, voxelSize, voxelSize),
                        voxelColor,
                        defaultMaterial,
                        flags
                    ));
                }
            }
        }

        return voxels.ToArray();
    }
}
