using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Staging.AssetStudio.SplattingAvatar;

/// <summary>
/// Sculptor for High-Fidelity Master Dwarven Relics, Alchemy & Tools:
/// - Clockwork Automaton Core
/// - Subterranean Soul Lantern
/// - Hearty Dwarven Ale Flagon
/// - Heavy Bronze Smithing Hammer
/// </summary>
public static class DwarvenRelicsSculptor
{
    public const uint SteelBody        = 0xFF1C222B;
    public const uint SteelMidTone     = 0xFF2D3746;
    public const uint SteelFacet       = 0xFF47566E;
    public const uint SteelBevel       = 0xFF768CA8;
    public const uint SteelHighlight   = 0xFFEBF4FC;

    public const uint GoldGlow         = 0xFFFFF275;
    public const uint GoldHighlight    = 0xFFFFD700;
    public const uint GoldMid          = 0xFFD49B1E;
    public const uint BronzeCap        = 0xFFB87333;
    public const uint BronzeHighlight  = 0xFFE29B4A;

    public const uint SoulFireCore     = 0xFF00FFFF;
    public const uint SoulFireMid      = 0xFF00BFFF;
    public const uint GemMagenta       = 0xFFFF007F;
    public const uint GemGlow          = 0xFFFF77CC;

    public const uint PewterMid        = 0xFF707882;
    public const uint PewterDark       = 0xFF424750;
    public const uint AleFoam          = 0xFFFFFDE0;
    public const uint AleAmber         = 0xFF8B4513;

    public const uint WoodGrainDark    = 0xFF1E130B;
    public const uint WoodBody         = 0xFF352214;

    public static ToolMicroVoxel[] BuildClockworkCore()
    {
        var voxels = new List<ToolMicroVoxel>(1800);
        const float microStep = 0.0055f;
        const int radius = 14;

        for (int x = -radius; x <= radius; x++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                for (int z = -radius; z <= radius; z++)
                {
                    float distSq = x * x + y * y + z * z;
                    float r = MathF.Sqrt(distSq);

                    Vector3 pos = new Vector3(x * microStep, y * microStep, z * microStep);
                    Vector3 size = new Vector3(microStep * 1.05f, microStep * 1.05f, microStep * 1.05f);

                    // 1. Central Resonant Magenta Soul Gem (Internal glowing core)
                    if (r <= 5.0f)
                    {
                        uint gemCol = (r <= 2.5f) ? GemGlow : GemMagenta;
                        voxels.Add(new ToolMicroVoxel(pos, size, gemCol, MaterialId.MetalAdamantine));
                    }
                    // 2. Brass Gear Cage & Interlocking Cogs
                    else if (r <= 11.5f)
                    {
                        // 3 Cardinal Orthogonal Rings + Gear Teeth
                        bool isXyRing = MathF.Abs(z) <= 1 && MathF.Abs(r - 10f) <= 2f;
                        bool isXzRing = MathF.Abs(y) <= 1 && MathF.Abs(r - 10f) <= 2f;
                        bool isYzRing = MathF.Abs(x) <= 1 && MathF.Abs(r - 10f) <= 2f;

                        // Cogwheel teeth projecting outwards
                        bool isGearTooth = (r >= 10f && r <= 13f) && ((x * x + y * y + z * z) % 7 == 0);

                        if (isXyRing || isXzRing || isYzRing || isGearTooth)
                        {
                            uint brassCol = isGearTooth ? GoldHighlight : ((x % 2 == 0) ? BronzeHighlight : BronzeCap);
                            voxels.Add(new ToolMicroVoxel(pos, size, brassCol, MaterialId.MetalBronze));
                        }
                    }
                }
            }
        }

        return voxels.ToArray();
    }

    public static ToolMicroVoxel[] BuildSoulLantern()
    {
        var voxels = new List<ToolMicroVoxel>(1900);
        const float microStep = 0.0045f;
        const int halfW = 14;
        const int height = 36;

        // 1. Base Plate & Feet
        for (int x = -halfW; x <= halfW; x++)
        {
            for (int z = -halfW; z <= halfW; z++)
            {
                if (Math.Abs(x) <= halfW && Math.Abs(z) <= halfW)
                {
                    voxels.Add(new ToolMicroVoxel(new Vector3(x * microStep, 0, z * microStep), new Vector3(microStep, microStep * 1.2f, microStep), SteelMidTone, MaterialId.MetalSteel));
                }
            }
        }

        // 2. Corner Iron Pillars & Center Cyan Soul Fire
        for (int y = 1; y < height - 6; y++)
        {
            float yPos = y * microStep;

            // 4 Corner Forged Pillars
            for (int cx = -halfW; cx <= halfW; cx += halfW * 2)
            {
                for (int cz = -halfW; cz <= halfW; cz += halfW * 2)
                {
                    voxels.Add(new ToolMicroVoxel(new Vector3(cx * microStep, yPos, cz * microStep), new Vector3(microStep * 1.4f, microStep, microStep * 1.4f), SteelBody, MaterialId.MetalSteel));
                }
            }

            // Central Pulsing Cyan Soul Flame
            if (y >= 8 && y <= 22)
            {
                float flameR = 4.5f * (1.0f - MathF.Abs(y - 15) / 10f);
                int fr = (int)flameR;
                for (int fx = -fr; fx <= fr; fx++)
                {
                    for (int fz = -fr; fz <= fr; fz++)
                    {
                        if (fx * fx + fz * fz <= flameR * flameR)
                        {
                            uint fCol = (fx == 0 && fz == 0) ? SoulFireCore : SoulFireMid;
                            voxels.Add(new ToolMicroVoxel(new Vector3(fx * microStep, yPos, fz * microStep), new Vector3(microStep, microStep, microStep), fCol, MaterialId.MetalAdamantine));
                        }
                    }
                }
            }
        }

        // 3. Pyramidal Roof & Hanging Ring
        for (int ry = 0; ry < 6; ry++)
        {
            float yPos = (height - 6 + ry) * microStep;
            int rSpan = halfW - ry * 2;
            for (int rx = -rSpan; rx <= rSpan; rx++)
            {
                for (int rz = -rSpan; rz <= rSpan; rz++)
                {
                    if (Math.Abs(rx) == rSpan || Math.Abs(rz) == rSpan)
                    {
                        voxels.Add(new ToolMicroVoxel(new Vector3(rx * microStep, yPos, rz * microStep), new Vector3(microStep, microStep, microStep), ry == 5 ? GoldHighlight : SteelBevel, MaterialId.MetalSteel));
                    }
                }
            }
        }

        // Top Hanging Ring
        float topY = height * microStep;
        for (int tx = -4; tx <= 4; tx++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(tx * microStep, topY, 0), new Vector3(microStep, microStep, microStep), GoldHighlight, MaterialId.MetalBronze));
        }

        return voxels.ToArray();
    }

    public static ToolMicroVoxel[] BuildDwarvenFlagon()
    {
        var voxels = new List<ToolMicroVoxel>(1800);
        const float microStep = 0.0052f;
        const int radius = 13;
        const int height = 30;

        for (int y = 0; y < height; y++)
        {
            float yPos = y * microStep;
            bool isBase = y <= 2;
            bool isFoamTop = y >= height - 3;
            bool isBrassBand = (y == 8 || y == 9 || y == 20 || y == 21);

            for (int x = -radius; x <= radius; x++)
            {
                for (int z = -radius; z <= radius; z++)
                {
                    float r = MathF.Sqrt(x * x + z * z);
                    if (r > radius) continue;

                    Vector3 pos = new Vector3(x * microStep, yPos, z * microStep);
                    Vector3 size = new Vector3(microStep * 1.05f, microStep * 1.05f, microStep * 1.05f);

                    // Foam topping
                    if (isFoamTop)
                    {
                        if (r <= radius)
                        {
                            voxels.Add(new ToolMicroVoxel(pos, size, AleFoam, MaterialId.SoilSilt));
                        }
                    }
                    // Outer tankard wall
                    else if (r >= radius - 2 || isBase)
                    {
                        uint col = isBrassBand ? GoldHighlight : ((y % 2 == 0) ? PewterMid : PewterDark);
                        voxels.Add(new ToolMicroVoxel(pos, size, col, MaterialId.MetalBronze));
                    }
                    // Inner Amber Ale
                    else if (y < height - 4)
                    {
                        if (y == height - 5) // top ale layer
                            voxels.Add(new ToolMicroVoxel(pos, size, AleAmber, MaterialId.SoilSilt));
                    }
                }
            }

            // Heavy Sturdy Handle on +X side
            if (y >= 5 && y <= 24)
            {
                float handleX = (radius + 3) * microStep;
                voxels.Add(new ToolMicroVoxel(new Vector3(handleX, yPos, 0), new Vector3(microStep * 1.5f, microStep, microStep * 1.5f), PewterDark, MaterialId.MetalBronze));
            }
        }

        return voxels.ToArray();
    }

    public static ToolMicroVoxel[] BuildMasterSmithingHammer()
    {
        var voxels = new List<ToolMicroVoxel>(1700);
        const float microStep = 0.0042f;

        // 1. Bog Oak Haft
        const float haftRadius = 0.011f;
        int shaftSlices = 74;
        for (int s = 0; s < shaftSlices; s++)
        {
            float y = -0.05f + s * microStep;
            bool isGrip = (s >= 4 && s <= 38);
            uint col = isGrip ? ((s % 4 == 0) ? 0xFFA66436 : 0xFF2B180C) : ((s % 3 == 0) ? WoodGrainDark : WoodBody);
            AddOctagonalRing(voxels, y, haftRadius, microStep, col, MaterialId.WoodOak, isGrip);
        }

        // 2. Heavy Square Bronze Forging Head (Forward -Z and Backward +Z)
        float headY = -0.05f + 68 * microStep;
        for (int hz = -16; hz <= 16; hz++)
        {
            float z = hz * microStep * 1.1f;
            float t = MathF.Abs((float)hz / 16f);
            float w = 0.034f * (1.0f - t * 0.15f);
            float h = 0.034f * (1.0f - t * 0.15f);

            bool isStrikingFace = (Math.Abs(hz) >= 14);
            uint col = isStrikingFace ? BronzeHighlight : ((Math.Abs(hz) % 2 == 0) ? BronzeCap : 0xFF6E3E10);

            voxels.Add(new ToolMicroVoxel(new Vector3(0, headY, z), new Vector3(w, h, microStep * 1.1f), col, MaterialId.MetalBronze));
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
