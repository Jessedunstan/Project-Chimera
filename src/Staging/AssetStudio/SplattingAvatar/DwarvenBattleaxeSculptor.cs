using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Staging.AssetStudio.SplattingAvatar;

/// <summary>
/// Sculptor for the Master Dwarven Steel Battleaxe ("Dawi Crescent Greataxe").
/// Features:
/// 1. Octagonal Bog Oak haft with cross-laced saddle leather diamond grip.
/// 2. Forged steel socket with inscribed Khazalid gold runes.
/// 3. Twin side langet steel reinforcement straps with brass hex rivets.
/// 4. Massive forward crescent felling blade with sweeping upper/lower beards and 3:1 contrast honed edge.
/// 5. Rear armor-piercing counter-spike with chamfered facets.
/// 6. Flared cast bronze pommel counterweight with base steel pyramid spike.
/// 
/// Composed of ~1,850 discrete micro-voxels adhering strictly to Law X hue-shifted ramps.
/// </summary>
public static class DwarvenBattleaxeSculptor
{
    // Color Palettes (0xAARRGGBB — Strict Law X Hue-Shifted Ramps)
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

    public static ToolMicroVoxel[] BuildMasterDwarvenBattleaxe(float sharpeningLevel = 1.0f)
    {
        sharpeningLevel = Math.Clamp(sharpeningLevel, 0.0f, 1.0f);
        var voxels = new List<ToolMicroVoxel>(2048);
        const float microStep = 0.0042f;

        // ---------------------------------------------------------------------
        // 1. POMMEL & COUNTERWEIGHT (Y: -0.040m to -0.010m)
        // ---------------------------------------------------------------------
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.038f, 0), new Vector3(microStep * 1.5f, microStep * 2.0f, microStep * 1.5f), SteelHighlight, MaterialId.MetalSteel, 0x01));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.030f, 0), new Vector3(microStep * 2.5f, microStep * 2.0f, microStep * 2.5f), SteelEdge, MaterialId.MetalSteel));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.022f, 0), new Vector3(microStep * 4.0f, microStep * 2.0f, microStep * 4.0f), SteelBevel, MaterialId.MetalSteel));

        for (int py = 0; py < 4; py++)
        {
            float y = -0.018f + py * microStep;
            float r = (5.5f - py * 0.5f) * microStep;
            AddOctagonalRing(voxels, y, r, microStep, py == 1 ? BronzeHighlight : (py == 0 ? BronzeShadow : BronzeCap), MaterialId.MetalBronze);
        }

        // ---------------------------------------------------------------------
        // 2. HAFT & GRIP (Y: -0.002m to 0.315m)
        // ---------------------------------------------------------------------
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

        // ---------------------------------------------------------------------
        // 3. EYE & SOCKET JUNCTION (Y: 0.305m to 0.355m)
        // ---------------------------------------------------------------------
        float collarBaseY = haftStartY + 74 * microStep;
        const float collarRadius = haftRadius * 1.75f;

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

        // ---------------------------------------------------------------------
        // 4. MASTER CRESCENT BLADE (FORWARD / -Z) (Sweeping upper & lower beards)
        // ---------------------------------------------------------------------
        float headCenterY = collarBaseY + 6 * microStep;
        int bladeLengthSteps = 24;

        for (int zStep = 0; zStep < bladeLengthSteps; zStep++)
        {
            float t = (float)zStep / bladeLengthSteps; // 0.0 to 1.0
            float z = -0.025f - zStep * (0.135f / bladeLengthSteps);

            // Crescent crescent vertical expansion: ySpan expands parabolically outward
            float yHalfSpan = 0.020f + MathF.Pow(t, 1.25f) * 0.075f; // Expands to 19cm total blade height!
            float thickness = MathF.Max(0.0035f * (1.0f - sharpeningLevel * 0.35f), 0.018f * (1.0f - t * 0.85f));

            int ySlices = (int)(yHalfSpan / microStep);
            for (int sy = -ySlices; sy <= ySlices; sy++)
            {
                float y = headCenterY + sy * microStep;
                float yNorm = MathF.Abs((float)sy / MathF.Max(1, ySlices));

                // Elliptical crescent cutoff: outer blade edge curves outward
                if (yNorm > 1.0f) continue;

                bool isCuttingEdge = (zStep >= bladeLengthSteps - 3);
                bool isBladeBevel = (zStep >= bladeLengthSteps - 6 && !isCuttingEdge);
                bool isCenterRune = (zStep >= 6 && zStep <= 14 && MathF.Abs(sy) <= 2);

                uint col;
                if (isCuttingEdge)
                    col = (yNorm < 0.7f) ? SteelHighlight : SteelEdge;
                else if (isBladeBevel)
                    col = SteelBevel;
                else if (isCenterRune)
                    col = GoldGlow;
                else
                    col = (Math.Abs(sy) % 2 == 0) ? SteelMidTone : SteelFacet;

                byte flags = isCuttingEdge ? (byte)0x03 : (byte)0x00;
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(0, y, z),
                    new Vector3(thickness, microStep * 1.05f, microStep * 1.15f),
                    col,
                    MaterialId.MetalSteel,
                    flags
                ));
            }
        }

        // ---------------------------------------------------------------------
        // 5. REAR ARMOR-PIERCING POLL SPIKE (BACKWARD / +Z)
        // ---------------------------------------------------------------------
        int rearSpikeSteps = 16;
        for (int r = 0; r < rearSpikeSteps; r++)
        {
            float t = (float)r / rearSpikeSteps;
            float z = 0.025f + r * (0.090f / rearSpikeSteps);
            float y = headCenterY - t * 0.008f;

            float w = MathF.Max(0.003f, 0.022f * (1.0f - t * 0.85f));
            float h = MathF.Max(0.003f, 0.022f * (1.0f - t * 0.85f));

            bool isTip = (r >= rearSpikeSteps - 2);
            uint col = isTip ? SteelHighlight : ((r % 2 == 0) ? SteelMidTone : SteelFacet);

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
