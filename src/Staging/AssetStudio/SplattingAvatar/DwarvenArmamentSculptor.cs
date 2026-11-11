using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Staging.AssetStudio.SplattingAvatar;

/// <summary>
/// Sculptor for Heavy Dwarven Defense & Ranged Armaments:
/// - Round Shield ("Iron-Rimmed Dawi Bulwark")
/// - Crossbow ("Karak Arbalest")
/// - Spear ("Boar-Bane Cavern Pike")
/// </summary>
public static class DwarvenArmamentSculptor
{
    public const uint SteelBody        = 0xFF1C222B;
    public const uint SteelMidTone     = 0xFF2D3746;
    public const uint SteelFacet       = 0xFF47566E;
    public const uint SteelBevel       = 0xFF768CA8;
    public const uint SteelEdge        = 0xFFB6CEE4;
    public const uint SteelHighlight   = 0xFFEBF4FC;

    public const uint GoldGlow         = 0xFFFFF275;
    public const uint GoldHighlight    = 0xFFFFD700;
    public const uint GoldMid          = 0xFFD49B1E;
    public const uint BronzeCap        = 0xFFB87333;

    public const uint WoodGrainDark    = 0xFF1E130B;
    public const uint WoodBody         = 0xFF352214;
    public const uint WoodHighlight    = 0xFF543722;
    public const uint LeatherBase      = 0xFF2B180C;
    public const uint LeatherStitch    = 0xFFA66436;

    public static ToolMicroVoxel[] BuildMasterRoundShield()
    {
        var voxels = new List<ToolMicroVoxel>(2048);
        const float microStep = 0.0075f;
        const int radiusSteps = 24; // ~36cm diameter round shield

        for (int x = -radiusSteps; x <= radiusSteps; x++)
        {
            for (int y = -radiusSteps; y <= radiusSteps; y++)
            {
                float distSq = x * x + y * y;
                float rNorm = MathF.Sqrt(distSq) / radiusSteps;
                if (rNorm > 1.0f) continue;

                Vector3 pos = new Vector3(x * microStep, y * microStep, 0);
                Vector3 size = new Vector3(microStep * 1.05f, microStep * 1.05f, microStep * 1.4f);

                // 1. Center Boss (Heavy protruding forged steel dome)
                if (rNorm <= 0.28f)
                {
                    float bossZ = (0.28f - rNorm) * 0.045f;
                    uint bossCol = (rNorm <= 0.08f) ? SteelHighlight : ((rNorm <= 0.20f) ? SteelBevel : SteelMidTone);
                    voxels.Add(new ToolMicroVoxel(new Vector3(pos.X, pos.Y, bossZ), new Vector3(size.X, size.Y, microStep * 2.5f), bossCol, MaterialId.MetalSteel));
                }
                // 2. Boss Gold Collar Ring
                else if (rNorm <= 0.35f)
                {
                    voxels.Add(new ToolMicroVoxel(pos, size, (x % 3 == 0) ? GoldGlow : GoldMid, MaterialId.MetalBronze));
                }
                // 3. Forged Steel Outer Rim Band
                else if (rNorm >= 0.88f)
                {
                    uint rimCol = (rNorm >= 0.95f) ? SteelHighlight : SteelMidTone;
                    voxels.Add(new ToolMicroVoxel(pos, new Vector3(size.X, size.Y, microStep * 1.8f), rimCol, MaterialId.MetalSteel));
                }
                // 4. Heavy Oak Radial Planks
                else
                {
                    uint woodCol = (Math.Abs(x) % 4 == 0) ? WoodGrainDark : ((Math.Abs(x) % 4 == 1) ? WoodBody : WoodHighlight);
                    voxels.Add(new ToolMicroVoxel(pos, size, woodCol, MaterialId.WoodOak));
                }
            }
        }

        return voxels.ToArray();
    }

    public static ToolMicroVoxel[] BuildMasterCrossbow()
    {
        var voxels = new List<ToolMicroVoxel>(1800);
        const float microStep = 0.0042f;

        // 1. Stock / Tiller (Bog Oak)
        int stockLength = 80;
        for (int sz = 0; sz < stockLength; sz++)
        {
            float z = -0.15f + sz * microStep;
            float t = (float)sz / stockLength;

            float w = (t > 0.7f) ? 0.032f : 0.022f; // Buttstock expands
            float h = (t > 0.7f) ? 0.045f : 0.028f;

            uint col = (sz % 3 == 0) ? WoodGrainDark : ((sz % 3 == 1) ? WoodBody : WoodHighlight);
            voxels.Add(new ToolMicroVoxel(new Vector3(0, 0, z), new Vector3(w, h, microStep * 1.1f), col, MaterialId.WoodOak));
        }

        // 2. Heavy Steel Prod (Bow Limbs extending -X and +X at z = -0.12m)
        int limbSteps = 34; // ~30cm prod span
        float prodZ = -0.12f;

        for (int lx = -limbSteps; lx <= limbSteps; lx++)
        {
            float x = lx * microStep * 1.1f;
            float xNorm = MathF.Abs((float)lx / limbSteps);

            // Recurve sweep forward
            float zCurve = prodZ - MathF.Pow(xNorm, 1.6f) * 0.035f;
            float thick = MathF.Max(0.004f, 0.016f * (1.0f - xNorm * 0.5f));

            bool isTip = (Math.Abs(lx) >= limbSteps - 2);
            uint pCol = isTip ? GoldHighlight : ((Math.Abs(lx) % 2 == 0) ? SteelMidTone : SteelBevel);

            voxels.Add(new ToolMicroVoxel(
                new Vector3(x, 0.005f, zCurve),
                new Vector3(microStep * 1.1f, 0.018f, thick),
                pCol,
                MaterialId.MetalSteel,
                isTip ? (byte)0x01 : (byte)0x00
            ));
        }

        // 3. Bronze Front Stirrup (Foot bracket)
        for (int sx = -8; sx <= 8; sx++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(sx * microStep, -0.015f, -0.18f), new Vector3(microStep, 0.008f, 0.012f), BronzeCap, MaterialId.MetalBronze));
        }

        // 4. Brass Lock Mechanism & Trigger Nut
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.018f, 0.02f), new Vector3(0.016f, 0.012f, 0.035f), GoldHighlight, MaterialId.MetalBronze));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.022f, 0.03f), new Vector3(0.006f, 0.018f, 0.008f), SteelHighlight, MaterialId.MetalSteel));

        return voxels.ToArray();
    }

    public static ToolMicroVoxel[] BuildMasterSpear(float sharpeningLevel = 1.0f)
    {
        var voxels = new List<ToolMicroVoxel>(1800);
        const float microStep = 0.0042f;

        // 1. Long Bog Oak Shaft (1.4m reach)
        const float haftRadius = 0.011f;
        int shaftSlices = 110;
        for (int s = 0; s < shaftSlices; s++)
        {
            float y = -0.35f + s * microStep * 1.5f;
            bool isGrip = (s >= 20 && s <= 55);
            uint col = isGrip ? ((s % 4 == 0) ? LeatherStitch : LeatherBase) : ((s % 3 == 0) ? WoodGrainDark : WoodBody);
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y, 0), new Vector3(haftRadius * 2f, microStep * 1.5f, haftRadius * 2f), col, MaterialId.WoodOak, isGrip ? (byte)0x04 : (byte)0x00));
        }

        // 2. Cross-Lug Stop Bars (Wings behind socket)
        float socketY = -0.35f + 110 * microStep * 1.5f;
        for (int wx = -10; wx <= 10; wx++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(wx * microStep, socketY, 0), new Vector3(microStep, 0.014f, 0.014f), GoldMid, MaterialId.MetalBronze));
        }

        // 3. Forged Steel Leaf Spearhead
        int bladeSteps = 42;
        float spearStartY = socketY + 0.015f;
        for (int b = 0; b < bladeSteps; b++)
        {
            float t = (float)b / bladeSteps;
            float y = spearStartY + b * microStep;

            // Leaf contour: bulges at 35% length then tapers to lethal point
            float leafWidth = (t < 0.35f) ? (0.010f + t * 0.038f) : (0.023f * (1.0f - (t - 0.35f) / 0.65f));
            leafWidth = MathF.Max(0.0018f, leafWidth);
            float thick = MathF.Max(0.0022f, 0.012f * (1.0f - t * 0.75f));

            bool isTip = (b >= bladeSteps - 3);
            uint col = isTip ? SteelHighlight : ((b % 2 == 0) ? SteelMidTone : SteelBevel);

            voxels.Add(new ToolMicroVoxel(new Vector3(0, y, 0), new Vector3(leafWidth * 2f, microStep, thick), col, MaterialId.MetalSteel, isTip ? (byte)0x03 : (byte)0x00));
        }

        return voxels.ToArray();
    }
}
