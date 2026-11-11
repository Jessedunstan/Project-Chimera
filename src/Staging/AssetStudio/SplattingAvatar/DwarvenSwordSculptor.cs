using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Staging.AssetStudio.SplattingAvatar;

/// <summary>
/// Sculptor for Master Dwarven Swords:
/// - Gladius Shortsword ("Dawi Cavern Cleaver")
/// - Adamantine Wafer Blade ("Divine Monomolecular Edge")
/// Features:
/// 1. Double-edged diamond cross-section blade with central fuller groove.
/// 2. 3:1 contrast razor-honed cutting edges.
/// 3. Winged Dwarven runic crossguard with inlaid gold runes.
/// 4. Fluted Bog Oak grip with cross-laced leather wire wrap.
/// 5. Heavy faceted counterweight pommel.
/// 
/// Composed of ~1,600 discrete micro-voxels adhering strictly to Law X.
/// </summary>
public static class DwarvenSwordSculptor
{
    public const uint SteelShadow      = 0xFF121620;
    public const uint SteelBody        = 0xFF1C222B;
    public const uint SteelMidTone     = 0xFF2D3746;
    public const uint SteelFacet       = 0xFF47566E;
    public const uint SteelBevel       = 0xFF768CA8;
    public const uint SteelEdge        = 0xFFB6CEE4;
    public const uint SteelHighlight   = 0xFFEBF4FC;

    public const uint AdamantineCore   = 0xFF005577;
    public const uint AdamantineMid    = 0xFF0099AA;
    public const uint AdamantineEdge   = 0xFF00E5FF;
    public const uint AdamantineGlow   = 0xFF80FFFF;

    public const uint GoldGlow         = 0xFFFFF275;
    public const uint GoldHighlight    = 0xFFFFD700;
    public const uint GoldMid          = 0xFFD49B1E;
    public const uint BronzeCap        = 0xFFB87333;
    public const uint BronzeHighlight  = 0xFFE29B4A;

    public const uint WoodGrainDark    = 0xFF1E130B;
    public const uint WoodBody         = 0xFF352214;
    public const uint LeatherBase      = 0xFF2B180C;
    public const uint LeatherStitch    = 0xFFA66436;

    public static ToolMicroVoxel[] BuildMasterDwarvenSword(bool isAdamantine = false, float sharpeningLevel = 1.0f)
    {
        var voxels = new List<ToolMicroVoxel>(2048);
        const float microStep = 0.0042f;

        MaterialId bladeMat = isAdamantine ? MaterialId.MetalAdamantine : MaterialId.MetalSteel;
        uint edgeCol = isAdamantine ? AdamantineEdge : SteelEdge;
        uint hlCol = isAdamantine ? AdamantineGlow : SteelHighlight;
        uint bevelCol = isAdamantine ? AdamantineMid : SteelBevel;
        uint bodyCol = isAdamantine ? AdamantineCore : SteelBody;
        uint midCol = isAdamantine ? AdamantineMid : SteelMidTone;

        // 1. Heavy Counterweight Pommel (Y: -0.060m to -0.035m)
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.055f, 0), new Vector3(microStep * 2.0f, microStep * 2.0f, microStep * 2.0f), hlCol, bladeMat, 0x01));
        for (int py = 0; py < 5; py++)
        {
            float y = -0.050f + py * microStep;
            float r = (5.0f - MathF.Abs(py - 2) * 0.8f) * microStep;
            AddOctagonalRing(voxels, y, r, microStep, py == 2 ? GoldHighlight : BronzeCap, MaterialId.MetalBronze);
        }

        // 2. Grip (Y: -0.030m to 0.080m)
        const float gripRadius = 0.010f;
        int gripSlices = 26;
        for (int gy = 0; gy < gripSlices; gy++)
        {
            float y = -0.030f + gy * microStep;
            int cycle = gy % 6;
            uint wrapCol = (cycle == 0 || cycle == 3) ? LeatherStitch : LeatherBase;
            AddOctagonalRing(voxels, y, gripRadius, microStep, wrapCol, MaterialId.WoodOak, isGrip: true);
        }

        // 3. Ornate Winged Crossguard (Y: 0.080m to 0.105m)
        float guardBaseY = 0.080f;
        int guardWidthSteps = 16;
        for (int gx = -guardWidthSteps; gx <= guardWidthSteps; gx++)
        {
            float x = gx * microStep * 1.35f;
            float xNorm = MathF.Abs((float)gx / guardWidthSteps);

            // Downturned quillons
            float yDrop = MathF.Pow(xNorm, 1.8f) * -0.015f;
            float y = guardBaseY + yDrop;
            float guardThick = MathF.Max(0.006f, 0.024f * (1.0f - xNorm * 0.5f));
            float guardHeight = MathF.Max(0.006f, 0.018f * (1.0f - xNorm * 0.4f));

            bool isRune = (Math.Abs(gx) <= 3 || Math.Abs(gx) == 8 || Math.Abs(gx) == 14);
            uint gCol = isRune ? GoldGlow : ((Math.Abs(gx) % 2 == 0) ? GoldMid : BronzeCap);

            voxels.Add(new ToolMicroVoxel(
                new Vector3(x, y, 0),
                new Vector3(microStep * 1.35f, guardHeight, guardThick),
                gCol,
                MaterialId.MetalBronze
            ));
        }

        // 4. Double-Edged Blade with Central Fuller (Y: 0.105m to 0.480m)
        float bladeStartY = 0.105f;
        int bladeSlices = 88; // 37cm long blade
        const float baseHalfWidth = 0.022f; // 44mm blade width

        for (int by = 0; by < bladeSlices; by++)
        {
            float t = (float)by / bladeSlices; // 0.0 to 1.0
            float y = bladeStartY + by * microStep;

            // Taper profile: straight until final 20% where it converges to acute point
            float widthTaper = (t < 0.80f) ? (1.0f - t * 0.12f) : (1.0f - 0.80f * 0.12f - (t - 0.80f) * 4.5f);
            float halfWidth = MathF.Max(0.0015f, baseHalfWidth * widthTaper);
            float thickness = MathF.Max(0.0025f, 0.009f * (1.0f - t * 0.65f));

            bool isTip = (by >= bladeSlices - 3);

            // Central Fuller Blood-Groove (-Z and +Z indentation)
            bool hasFuller = (t < 0.72f);
            uint coreCol = hasFuller ? SteelShadow : bodyCol;

            // Core center
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, y, 0),
                new Vector3(microStep * 1.1f, microStep * 1.05f, hasFuller ? thickness * 0.55f : thickness),
                coreCol,
                bladeMat,
                isTip ? (byte)0x01 : (byte)0x00
            ));

            // Left & Right blade flats
            if (halfWidth > 0.008f)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(halfWidth * 0.45f, y, 0), new Vector3(halfWidth * 0.45f, microStep * 1.05f, thickness * 0.80f), midCol, bladeMat));
                voxels.Add(new ToolMicroVoxel(new Vector3(-halfWidth * 0.45f, y, 0), new Vector3(halfWidth * 0.45f, microStep * 1.05f, thickness * 0.80f), midCol, bladeMat));
            }

            // Outer Razor Cutting Edges (-X and +X)
            float edgeThick = MathF.Max(0.0010f, 0.0028f * (1.0f - sharpeningLevel * 0.35f));
            uint outerCol = (by % 2 == 0) ? edgeCol : hlCol;

            voxels.Add(new ToolMicroVoxel(new Vector3(halfWidth, y, 0), new Vector3(microStep * 0.8f, microStep * 1.05f, edgeThick), outerCol, bladeMat, 0x03));
            voxels.Add(new ToolMicroVoxel(new Vector3(-halfWidth, y, 0), new Vector3(microStep * 0.8f, microStep * 1.05f, edgeThick), outerCol, bladeMat, 0x03));
        }

        return voxels.ToArray();
    }

    private static void AddOctagonalRing(
        List<ToolMicroVoxel> voxels,
        float y,
        float radius,
        float height,
        uint color,
        MaterialId mat,
        bool isGrip = false)
    {
        byte flags = isGrip ? (byte)0x04 : (byte)0x00;
        voxels.Add(new ToolMicroVoxel(new Vector3(0, y, radius * 0.75f), new Vector3(radius * 0.85f, height, radius * 0.50f), color, mat, flags));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, y, -radius * 0.75f), new Vector3(radius * 0.85f, height, radius * 0.50f), color, mat, flags));
        voxels.Add(new ToolMicroVoxel(new Vector3(radius * 0.75f, y, 0), new Vector3(radius * 0.50f, height, radius * 0.85f), color, mat, flags));
        voxels.Add(new ToolMicroVoxel(new Vector3(-radius * 0.75f, y, 0), new Vector3(radius * 0.50f, height, radius * 0.85f), color, mat, flags));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, y, 0), new Vector3(radius * 1.1f, height, radius * 1.1f), color, mat, flags));
    }
}
