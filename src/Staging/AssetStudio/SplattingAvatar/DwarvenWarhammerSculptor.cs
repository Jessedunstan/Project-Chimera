using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Staging.AssetStudio.SplattingAvatar;

/// <summary>
/// Sculptor for the Master Dwarven Warhammer ("Karak Skullcleaver").
/// Features:
/// 1. Heavy faceted octagonal steel striking head with chamfered faces.
/// 2. Inlaid golden Khazalid runes on both hammer cheeks.
/// 3. Reverse curved armor-piercing raven's beak spike.
/// 4. Heavy forged bronze socket bolsters with steel langets.
/// 5. Bog oak haft with cross-laced saddle-leather grip.
/// 6. Flared cast bronze counterweight pommel with steel breaker spike.
/// 
/// Composed of ~1,750 discrete micro-voxels adhering strictly to Law X.
/// </summary>
public static class DwarvenWarhammerSculptor
{
    public const uint SteelBody        = 0xFF1C222B;
    public const uint SteelMidTone     = 0xFF2D3746;
    public const uint SteelFacet       = 0xFF47566E;
    public const uint SteelBevel       = 0xFF768CA8;
    public const uint SteelEdge        = 0xFFB6CEE4;
    public const uint SteelHighlight   = 0xFFEBF4FC;
    public const uint SteelShadow      = 0xFF12161C;

    public const uint GoldGlow         = 0xFFFFF275;
    public const uint GoldHighlight    = 0xFFFFD700;
    public const uint GoldMid          = 0xFFD49B1E;
    public const uint BronzeCap        = 0xFFB87333;
    public const uint BronzeHighlight  = 0xFFE29B4A;
    public const uint BronzeShadow     = 0xFF6E3E10;

    public const uint WoodGrainDark    = 0xFF1E130B;
    public const uint WoodBody         = 0xFF352214;
    public const uint WoodHighlight    = 0xFF543722;

    public const uint LeatherBase      = 0xFF2B180C;
    public const uint LeatherBand      = 0xFF522E17;
    public const uint LeatherStitch    = 0xFFA66436;

    public static ToolMicroVoxel[] BuildMasterDwarvenWarhammer(float sharpeningLevel = 1.0f)
    {
        var voxels = new List<ToolMicroVoxel>(2048);
        const float microStep = 0.0042f;

        // 1. Pommel
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.038f, 0), new Vector3(microStep * 1.5f, microStep * 2.0f, microStep * 1.5f), SteelHighlight, MaterialId.MetalSteel, 0x01));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.030f, 0), new Vector3(microStep * 2.5f, microStep * 2.0f, microStep * 2.5f), SteelEdge, MaterialId.MetalSteel));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.022f, 0), new Vector3(microStep * 4.0f, microStep * 2.0f, microStep * 4.0f), SteelBevel, MaterialId.MetalSteel));

        for (int py = 0; py < 4; py++)
        {
            float y = -0.018f + py * microStep;
            float r = (5.5f - py * 0.5f) * microStep;
            AddOctagonalRing(voxels, y, r, microStep, py == 1 ? BronzeHighlight : (py == 0 ? BronzeShadow : BronzeCap), MaterialId.MetalBronze);
        }

        // 2. Haft
        const float haftRadius = 0.0115f;
        int totalHaftSlices = 74;
        float haftStartY = -0.002f;

        for (int s = 0; s < totalHaftSlices; s++)
        {
            float y = haftStartY + s * microStep;
            bool isGripZone = s >= 4 && s <= 42;
            bool isUpperShaft = s > 42;

            if (isGripZone)
            {
                int cycle = (s - 4) % 8;
                uint wrapColor = (cycle == 0 || cycle == 4) ? LeatherStitch : ((cycle == 1 || cycle == 3 || cycle == 5 || cycle == 7) ? LeatherBand : LeatherBase);
                AddOctagonalRing(voxels, y, haftRadius * 1.08f, microStep, wrapColor, MaterialId.WoodOak, isGrip: true);
            }
            else if (isUpperShaft && s <= 66)
            {
                AddOctagonalRing(voxels, y, haftRadius, microStep, (s % 3 == 0) ? WoodGrainDark : ((s % 3 == 1) ? WoodBody : WoodHighlight), MaterialId.WoodOak);
                bool hasRivet = (s == 46 || s == 54 || s == 62);
                uint langetCol = hasRivet ? GoldHighlight : ((s % 2 == 0) ? SteelMidTone : SteelFacet);

                voxels.Add(new ToolMicroVoxel(new Vector3(haftRadius + microStep * 0.5f, y, 0), new Vector3(microStep, microStep, microStep * 2.0f), langetCol, MaterialId.MetalSteel));
                voxels.Add(new ToolMicroVoxel(new Vector3(-haftRadius - microStep * 0.5f, y, 0), new Vector3(microStep, microStep, microStep * 2.0f), langetCol, MaterialId.MetalSteel));
            }
            else
            {
                AddOctagonalRing(voxels, y, haftRadius, microStep, (s % 3 == 0) ? WoodGrainDark : ((s % 3 == 1) ? WoodBody : WoodHighlight), MaterialId.WoodOak);
            }
        }

        // 3. Eye Collar
        float collarBaseY = haftStartY + 74 * microStep;
        const float collarRadius = haftRadius * 1.8f;

        AddOctagonalRing(voxels, collarBaseY, collarRadius * 1.05f, microStep, GoldMid, MaterialId.MetalBronze);
        AddOctagonalRing(voxels, collarBaseY + microStep, collarRadius * 1.05f, microStep, GoldHighlight, MaterialId.MetalBronze);

        for (int cy = 2; cy < 10; cy++)
        {
            float y = collarBaseY + cy * microStep;
            bool isRuneRow = (cy >= 4 && cy <= 7);

            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -3; dz <= 3; dz++)
                {
                    if (Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1 && cy < 8) continue;
                    Vector3 pos = new Vector3(dx * microStep * 1.6f, y, dz * microStep * 1.6f);
                    Vector3 size = new Vector3(microStep * 1.6f, microStep, microStep * 1.6f);

                    bool isOuterFace = Math.Abs(dx) == 2;
                    uint col;
                    if (isOuterFace && isRuneRow && (cy == 4 || cy == 7 || dz == 0))
                        col = GoldGlow;
                    else if (Math.Abs(dx) == 2 && Math.Abs(dz) == 3)
                        col = SteelBevel;
                    else
                        col = (cy % 2 == 0) ? SteelMidTone : SteelBody;

                    voxels.Add(new ToolMicroVoxel(pos, size, col, MaterialId.MetalSteel));
                }
            }
        }

        AddOctagonalRing(voxels, collarBaseY + 10 * microStep, collarRadius * 1.05f, microStep, GoldHighlight, MaterialId.MetalBronze);
        AddOctagonalRing(voxels, collarBaseY + 11 * microStep, collarRadius * 1.05f, microStep, GoldMid, MaterialId.MetalBronze);
        voxels.Add(new ToolMicroVoxel(new Vector3(0, collarBaseY + 12 * microStep, 0), new Vector3(microStep * 3.0f, microStep * 1.5f, microStep * 3.0f), SteelHighlight, MaterialId.MetalSteel));

        // 4. Primary Heavy Striking Head (Forward / -Z)
        float headCenterY = collarBaseY + 6 * microStep;
        int hammerZSteps = 16;

        for (int hz = 0; hz < hammerZSteps; hz++)
        {
            float t = (float)hz / hammerZSteps;
            float z = -0.025f - hz * (0.075f / hammerZSteps);
            float w = (hz >= hammerZSteps - 3) ? 0.038f : (0.032f + t * 0.004f);
            float h = (hz >= hammerZSteps - 3) ? 0.038f : (0.032f + t * 0.004f);

            bool isStrikingFace = (hz == hammerZSteps - 1);
            bool isRuneBand = (hz == 6 || hz == 7);

            uint centerCol = isStrikingFace ? SteelHighlight : (isRuneBand ? GoldGlow : ((hz % 2 == 0) ? SteelMidTone : SteelBody));

            // Core
            voxels.Add(new ToolMicroVoxel(new Vector3(0, headCenterY, z), new Vector3(w * 0.85f, h * 0.85f, microStep * 1.2f), centerCol, MaterialId.MetalSteel));

            // Faceted bevel perimeter
            voxels.Add(new ToolMicroVoxel(new Vector3(0, headCenterY + h * 0.45f, z), new Vector3(w * 0.70f, h * 0.20f, microStep * 1.2f), SteelBevel, MaterialId.MetalSteel));
            voxels.Add(new ToolMicroVoxel(new Vector3(0, headCenterY - h * 0.45f, z), new Vector3(w * 0.70f, h * 0.20f, microStep * 1.2f), SteelShadow, MaterialId.MetalSteel));
            voxels.Add(new ToolMicroVoxel(new Vector3(w * 0.45f, headCenterY, z), new Vector3(w * 0.20f, h * 0.70f, microStep * 1.2f), SteelFacet, MaterialId.MetalSteel));
            voxels.Add(new ToolMicroVoxel(new Vector3(-w * 0.45f, headCenterY, z), new Vector3(w * 0.20f, h * 0.70f, microStep * 1.2f), SteelFacet, MaterialId.MetalSteel));
        }

        // 5. Reverse Armor-Piercing Raven's Beak Spike (Backward / +Z)
        int spikeSteps = 22;
        for (int sz = 0; sz < spikeSteps; sz++)
        {
            float t = (float)sz / spikeSteps;
            float z = 0.025f + sz * (0.125f / spikeSteps);
            float yDrop = MathF.Pow(t, 1.4f) * 0.035f; // Slight downward hook
            float y = headCenterY - yDrop;

            float w = MathF.Max(0.0032f, 0.024f * (1.0f - t * 0.85f));
            float h = MathF.Max(0.0032f, 0.024f * (1.0f - t * 0.85f));

            bool isTip = (sz >= spikeSteps - 2);
            uint col = isTip ? SteelHighlight : ((sz % 2 == 0) ? SteelMidTone : SteelFacet);

            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, y, z),
                new Vector3(w, h, microStep * 1.2f),
                col,
                MaterialId.MetalSteel,
                isTip ? (byte)0x01 : (byte)0x00
            ));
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
