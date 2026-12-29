using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Presentation.AssetStudio;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Procedural 32x32 Micro-Voxel Pixel Art Tool Icon Generator.
/// Enforces Law X (Pixel-Theory & Hue-Shifted Color Ramps):
/// - Warm highlights (+H) and cool ambient shadows (-H)
/// - 3:1 edge-to-plane contrast ratio
/// - Crisp nearest-neighbor texture filtering
/// - Zero external PNG asset dependencies
/// Covers the full Dwarf Fortress, Minecraft, and RimWorld mashup arsenal:
/// Tools, Weapons, Utility, Organics, Gibs, and Voxel Blocks.
/// Powered by unified PixelArtRasterizer master aesthetic engine (HLD + BG2).
/// </summary>
public static class PixelArtToolIconGenerator
{
    private static readonly Dictionary<string, ImageTexture> _cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageTexture GetIcon(string toolKey)
    {
        if (_cache.TryGetValue(toolKey, out var tex))
            return tex;

        var img = GetImage(toolKey);
        var imageTexture = ImageTexture.CreateFromImage(img);
        _cache[toolKey] = imageTexture;
        return imageTexture;
    }

    public static uint[,] GetPixelGrid(string toolKey) =>
        PixelArtRasterizer.GetPixelGrid(toolKey);

    public static Image GetImage(string toolKey)
    {
        uint[,] grid = PixelArtRasterizer.GetPixelGrid(toolKey);
        var img = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                uint pixel = grid[x, y];
                byte a = (byte)((pixel >> 24) & 0xFF);
                if (a == 0) continue;
                byte r = (byte)((pixel >> 16) & 0xFF);
                byte g = (byte)((pixel >> 8) & 0xFF);
                byte b = (byte)(pixel & 0xFF);
                img.SetPixel(x, y, new Color(r / 255f, g / 255f, b / 255f, a / 255f));
            }
        }
        return img;
    }

    public static Image GetImageLegacy(string toolKey)
    {
        var img = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);

        switch (toolKey.ToLowerInvariant())
        {
            // --- TOOLS ---
            case "pickaxe":
            case "iron_pickaxe":
                DrawPickaxe(img);
                break;
            case "steel_battleaxe":
            case "battleaxe":
            case "axe":
                DrawBattleaxe(img);
                break;
            case "iron_shovel":
            case "shovel":
                DrawShovel(img);
                break;
            case "surgical_scalpel":
            case "scalpel":
                DrawScalpel(img);
                break;
            case "smithing_hammer":
            case "hammer":
                DrawSmithingHammer(img);
                break;
            case "carving_dagger":
            case "dagger":
                DrawDagger(img);
                break;
            case "fishing_rod":
                DrawFishingRod(img);
                break;

            // --- WEAPONS ---
            case "gladius_sword":
            case "sword":
                DrawSword(img);
                break;
            case "iron_spear":
            case "spear":
                DrawSpear(img);
                break;
            case "hunting_crossbow":
            case "crossbow":
                DrawCrossbow(img);
                break;
            case "round_shield":
            case "shield":
                DrawShield(img);
                break;
            case "warhammer":
                DrawWarhammer(img);
                break;
            case "adamantine_blade":
                DrawAdamantineBlade(img);
                break;
            case "quiver_bolts":
            case "quiver":
                DrawQuiver(img);
                break;

            // --- ENGINEERING & MECHANISMS ---
            case "clockwork_core":
                DrawClockworkCore(img);
                break;
            case "steam_valve":
                DrawSteamValve(img);
                break;
            case "pneumatic_piston":
                DrawPneumaticPiston(img);
                break;
            case "gear_mechanism":
            case "gear":
                DrawGearMechanism(img);
                break;
            case "firefoam_flask":
                DrawFirefoamFlask(img);
                break;
            case "runic_resonator":
                DrawRunicResonator(img);
                break;

            // --- PROSTHETICS & GRAFTS ---
            case "ironwood_peg_leg":
                DrawIronwoodPegLeg(img);
                break;
            case "living_branch_hand":
                DrawLivingBranchHand(img);
                break;
            case "clockwork_arm":
                DrawClockworkArm(img);
                break;
            case "clockwork_leg":
                DrawClockworkLeg(img);
                break;
            case "mythril_spine":
                DrawMythrilSpine(img);
                break;
            case "dragon_eye_jewel":
                DrawDragonEyeJewel(img);
                break;

            // --- ALCHEMY & BREWS ---
            case "herbal_poultice":
                DrawHerbalPoultice(img);
                break;
            case "dwarven_ale":
            case "ale":
                DrawDwarvenAle(img);
                break;
            case "dreamweed_sachet":
            case "dreamweed":
                DrawDreamweedSachet(img);
                break;
            case "moondust_vial":
            case "moondust":
                DrawMoonDustVial(img);
                break;
            case "cinder_tincture":
                DrawCinderTincture(img);
                break;
            case "berserker_draught":
                DrawBerserkerDraught(img);
                break;
            case "troll_salve":
                DrawTrollSalve(img);
                break;

            // --- UTILITY ---
            case "safety_torch":
            case "torch":
            case "flashlight":
                DrawSafetyTorch(img);
                break;
            case "soul_lantern":
                DrawSoulLantern(img);
                break;
            case "bestiary_lens":
            case "bio_scanner":
            case "scanner":
                DrawBioScanner(img);
                break;
            case "water_bucket":
                DrawWaterBucket(img);
                break;
            case "magma_crucible":
                DrawMagmaCrucible(img);
                break;
            case "backpack":
                DrawBackpack(img);
                break;

            // --- ORGANICS & GIBS ---
            case "plump_helmet":
            case "mushroom":
            case "feed":
                DrawPlumpHelmet(img);
                break;
            case "pig_tail":
                DrawPigTail(img);
                break;
            case "sweet_pod":
                DrawSweetPod(img);
                break;
            case "healroot_plant":
            case "healroot":
                DrawHealrootPlant(img);
                break;
            case "severed_ear":
            case "ear":
                DrawSeveredEar(img);
                break;
            case "extracted_tooth":
            case "tooth":
                DrawExtractedTooth(img);
                break;
            case "creature_bone":
            case "bone":
                DrawBone(img);
                break;
            case "cave_wheat":
            case "wheat":
                DrawCaveWheat(img);
                break;
            case "mushroom_stew":
                DrawMushroomStew(img);
                break;
            case "dwarf_bread":
                DrawDwarfBread(img);
                break;
            case "spore_pod":
            case "spore":
                DrawSporePod(img);
                break;
            case "raw_meat":
            case "meat":
                DrawRawMeat(img);
                break;

            // --- BLOCKS & MINERALS ---
            case "granite_block":
                DrawVoxelBlock(img, new Color(0.85f, 0.82f, 0.78f), new Color(0.58f, 0.54f, 0.50f), new Color(0.35f, 0.32f, 0.28f));
                break;
            case "basalt_block":
                DrawVoxelBlock(img, new Color(0.42f, 0.42f, 0.46f), new Color(0.24f, 0.24f, 0.28f), new Color(0.14f, 0.14f, 0.16f));
                break;
            case "limestone_block":
                DrawVoxelBlock(img, new Color(0.92f, 0.88f, 0.82f), new Color(0.72f, 0.68f, 0.62f), new Color(0.48f, 0.44f, 0.38f));
                break;
            case "adamantine_wafer":
            case "adamantine":
                DrawAdamantineWafer(img);
                break;

            default:
                DrawGenericItem(img);
                break;
        }

        return img;
    }

    private static void DrawPickaxe(Image img)
    {
        Color woodMid = new(0.48f, 0.28f, 0.12f);
        Color woodDark = new(0.28f, 0.14f, 0.05f);
        Color woodHl = new(0.68f, 0.44f, 0.24f);

        for (int i = 0; i < 18; i++)
        {
            int x = 6 + i;
            int y = 25 - i;
            img.SetPixel(x, y, woodMid);
            img.SetPixel(x - 1, y, woodDark);
            img.SetPixel(x, y - 1, woodHl);
        }

        Color steelHl = new(0.96f, 0.98f, 1.0f);
        Color steelMid = new(0.72f, 0.78f, 0.85f);
        Color steelShadow = new(0.38f, 0.44f, 0.52f);
        Color steelOutline = new(0.18f, 0.22f, 0.28f);

        for (int dx = -2; dx <= 2; dx++)
            for (int dy = -2; dy <= 2; dy++)
                img.SetPixel(22 + dx, 9 + dy, steelMid);

        int[,] leftBlade = { {20, 7}, {19, 6}, {18, 6}, {17, 5}, {16, 5}, {15, 6}, {14, 7}, {13, 8}, {12, 10}, {11, 12}, {10, 14} };
        for (int i = 0; i < leftBlade.GetLength(0); i++)
        {
            int bx = leftBlade[i, 0];
            int by = leftBlade[i, 1];
            img.SetPixel(bx, by, steelMid);
            img.SetPixel(bx, by - 1, steelHl);
            img.SetPixel(bx, by + 1, steelShadow);
            img.SetPixel(bx - 1, by, steelOutline);
        }
        img.SetPixel(9, 15, steelHl);

        int[,] rightBlade = { {23, 8}, {24, 7}, {25, 7}, {26, 8}, {27, 10}, {28, 12}, {28, 14}, {27, 16}, {26, 18} };
        for (int i = 0; i < rightBlade.GetLength(0); i++)
        {
            int bx = rightBlade[i, 0];
            int by = rightBlade[i, 1];
            img.SetPixel(bx, by, steelMid);
            img.SetPixel(bx + 1, by, steelHl);
            img.SetPixel(bx - 1, by, steelShadow);
        }
        img.SetPixel(25, 19, steelHl);
    }

    private static void DrawBattleaxe(Image img)
    {
        // Wood Handle diagonal
        for (int i = 0; i < 18; i++)
        {
            int x = 6 + i;
            int y = 25 - i;
            img.SetPixel(x, y, new Color(0.48f, 0.28f, 0.12f));
            img.SetPixel(x - 1, y, new Color(0.28f, 0.14f, 0.05f));
            img.SetPixel(x, y - 1, new Color(0.68f, 0.44f, 0.24f));
        }

        // Broad Double-Bearded Steel Crescent
        Color steelHl = new(0.96f, 0.98f, 1.0f);
        Color steelMid = new(0.65f, 0.72f, 0.82f);
        Color steelDark = new(0.28f, 0.32f, 0.40f);

        for (int x = 16; x <= 27; x++)
        {
            for (int y = 4; y <= 15; y++)
            {
                int dx = x - 22;
                int dy = y - 9;
                if (dx * dx + dy * dy <= 28)
                {
                    img.SetPixel(x, y, (x >= 25 || y <= 6) ? steelHl : ((dx < 0) ? steelDark : steelMid));
                }
            }
        }
        // Crescent Back Spike
        for (int i = 0; i < 5; i++)
        {
            img.SetPixel(20 - i, 11 + i, steelDark);
            img.SetPixel(20 - i, 10 + i, steelHl);
        }
    }

    private static void DrawShovel(Image img)
    {
        // Handle
        for (int i = 0; i < 16; i++)
        {
            int x = 7 + i;
            int y = 24 - i;
            img.SetPixel(x, y, new Color(0.55f, 0.32f, 0.15f));
            img.SetPixel(x, y - 1, new Color(0.72f, 0.48f, 0.28f));
        }
        // D-grip top
        img.SetPixel(22, 7, new Color(0.85f, 0.62f, 0.18f));
        img.SetPixel(23, 7, new Color(0.85f, 0.62f, 0.18f));
        img.SetPixel(24, 8, new Color(0.85f, 0.62f, 0.18f));

        // Spade Curved Scoop Blade
        Color steelHl = new(0.95f, 0.98f, 1.0f);
        Color steelMid = new(0.68f, 0.75f, 0.85f);
        Color steelDark = new(0.32f, 0.38f, 0.46f);

        for (int dx = -3; dx <= 3; dx++)
        {
            for (int dy = -3; dy <= 3; dy++)
            {
                if (dx * dx + dy * dy <= 10)
                {
                    img.SetPixel(7 + dx, 24 + dy, (dy < 0) ? steelHl : ((dx < 0) ? steelDark : steelMid));
                }
            }
        }
    }

    private static void DrawScalpel(Image img)
    {
        Color brassHl = new(0.98f, 0.85f, 0.38f);
        Color brassMid = new(0.85f, 0.62f, 0.18f);
        Color brassDark = new(0.55f, 0.38f, 0.08f);

        for (int i = 0; i < 14; i++)
        {
            int x = 6 + i;
            int y = 25 - i;
            img.SetPixel(x, y, brassMid);
            img.SetPixel(x + 1, y, brassHl);
            img.SetPixel(x - 1, y, brassDark);
            if (i % 3 == 0) img.SetPixel(x, y, brassDark);
        }

        Color bladeEdge = new(1.0f, 1.0f, 1.0f);
        Color bladeMid = new(0.85f, 0.90f, 0.95f);
        Color bladeBack = new(0.45f, 0.52f, 0.62f);

        for (int i = 0; i < 9; i++)
        {
            int x = 19 + i;
            int y = 12 - i;
            img.SetPixel(x, y, bladeMid);
            img.SetPixel(x, y - 1, bladeEdge);
            img.SetPixel(x - 1, y, bladeBack);
        }
        img.SetPixel(27, 3, bladeEdge);
    }

    private static void DrawSmithingHammer(Image img)
    {
        // Haft
        for (int i = 0; i < 16; i++)
        {
            int x = 6 + i;
            int y = 25 - i;
            img.SetPixel(x, y, new Color(0.48f, 0.28f, 0.12f));
            img.SetPixel(x, y - 1, new Color(0.68f, 0.44f, 0.24f));
        }
        // Heavy Bronze Block Head
        Color bronzeHl = new(0.95f, 0.80f, 0.45f);
        Color bronzeMid = new(0.78f, 0.55f, 0.25f);
        Color bronzeDark = new(0.42f, 0.28f, 0.12f);

        for (int x = 17; x <= 26; x++)
        {
            for (int y = 5; y <= 13; y++)
            {
                img.SetPixel(x, y, (x <= 19 || y <= 6) ? bronzeHl : ((x >= 24 || y >= 11) ? bronzeDark : bronzeMid));
            }
        }
    }

    private static void DrawDagger(Image img)
    {
        // Leather grip
        for (int i = 0; i < 8; i++)
        {
            int x = 6 + i;
            int y = 25 - i;
            img.SetPixel(x, y, new Color(0.55f, 0.32f, 0.15f));
            img.SetPixel(x, y - 1, new Color(0.85f, 0.62f, 0.18f));
        }
        // Crossguard
        for (int d = -3; d <= 3; d++)
        {
            img.SetPixel(14 + d, 18 + d, new Color(0.85f, 0.62f, 0.18f));
        }
        // Steel blade
        for (int i = 0; i < 10; i++)
        {
            int x = 15 + i;
            int y = 17 - i;
            img.SetPixel(x, y, new Color(0.85f, 0.90f, 0.98f));
            img.SetPixel(x, y - 1, Colors.White);
            img.SetPixel(x - 1, y, new Color(0.45f, 0.52f, 0.62f));
        }
    }

    private static void DrawSword(Image img)
    {
        // Pommel & Grip
        img.SetPixel(5, 26, new Color(0.85f, 0.65f, 0.20f));
        for (int i = 0; i < 7; i++)
        {
            int x = 6 + i;
            int y = 25 - i;
            img.SetPixel(x, y, new Color(0.28f, 0.14f, 0.05f));
            img.SetPixel(x, y - 1, new Color(0.48f, 0.28f, 0.12f));
        }
        // Crossguard
        for (int d = -4; d <= 4; d++)
        {
            img.SetPixel(13 + d, 19 + d, new Color(0.85f, 0.65f, 0.20f));
        }
        // Long Blade with Fuller
        for (int i = 0; i < 14; i++)
        {
            int x = 14 + i;
            int y = 18 - i;
            img.SetPixel(x, y, new Color(0.72f, 0.78f, 0.88f));
            img.SetPixel(x, y - 1, Colors.White);
            img.SetPixel(x - 1, y, new Color(0.38f, 0.44f, 0.55f));
        }
    }

    private static void DrawSpear(Image img)
    {
        // Shaft
        for (int i = 0; i < 22; i++)
        {
            int x = 4 + i;
            int y = 27 - i;
            img.SetPixel(x, y, new Color(0.55f, 0.32f, 0.15f));
            img.SetPixel(x, y - 1, new Color(0.72f, 0.48f, 0.28f));
        }
        // Leaf-shaped spearhead
        for (int i = 0; i < 6; i++)
        {
            int x = 23 + i;
            int y = 8 - i;
            img.SetPixel(x, y, Colors.White);
            img.SetPixel(x, y - 1, new Color(0.85f, 0.92f, 1.0f));
            img.SetPixel(x - 1, y, new Color(0.45f, 0.52f, 0.62f));
        }
    }

    private static void DrawCrossbow(Image img)
    {
        // Stock
        for (int i = 0; i < 14; i++)
        {
            int x = 7 + i;
            int y = 24 - i;
            img.SetPixel(x, y, new Color(0.48f, 0.28f, 0.12f));
            img.SetPixel(x, y - 1, new Color(0.68f, 0.44f, 0.24f));
        }
        // Steel Prod (Bow Arms)
        for (int d = -6; d <= 6; d++)
        {
            img.SetPixel(19 + d, 12 + d, new Color(0.72f, 0.78f, 0.85f));
        }
        // String
        img.SetPixel(13, 18, new Color(0.95f, 0.95f, 0.95f));
        img.SetPixel(25, 6, new Color(0.95f, 0.95f, 0.95f));
    }

    private static void DrawShield(Image img)
    {
        // Round Rimmed Buckler
        Color rimHl = new(0.95f, 0.98f, 1.0f);
        Color rimDark = new(0.32f, 0.38f, 0.48f);
        Color wood = new(0.58f, 0.35f, 0.18f);
        Color bossHl = new(0.98f, 0.85f, 0.35f);

        for (int x = 6; x <= 25; x++)
        {
            for (int y = 6; y <= 25; y++)
            {
                int dx = x - 15;
                int dy = y - 15;
                int r2 = dx * dx + dy * dy;
                if (r2 <= 85)
                {
                    if (r2 <= 12)
                        img.SetPixel(x, y, bossHl);
                    else if (r2 >= 64)
                        img.SetPixel(x, y, (dx < 0 || dy < 0) ? rimHl : rimDark);
                    else
                        img.SetPixel(x, y, wood);
                }
            }
        }
    }

    private static void DrawSafetyTorch(Image img)
    {
        for (int y = 17; y <= 28; y++)
        {
            img.SetPixel(15, y, new Color(0.48f, 0.28f, 0.12f));
            img.SetPixel(16, y, new Color(0.68f, 0.44f, 0.24f));
            img.SetPixel(14, y, new Color(0.28f, 0.14f, 0.05f));
        }

        for (int x = 11; x <= 19; x++)
        {
            img.SetPixel(x, 16, new Color(0.32f, 0.38f, 0.45f));
            img.SetPixel(x, 6, new Color(0.32f, 0.38f, 0.45f));
        }
        img.SetPixel(11, 7, new Color(0.32f, 0.38f, 0.45f));
        img.SetPixel(11, 15, new Color(0.32f, 0.38f, 0.45f));
        img.SetPixel(19, 7, new Color(0.32f, 0.38f, 0.45f));
        img.SetPixel(19, 15, new Color(0.32f, 0.38f, 0.45f));

        for (int x = 13; x <= 17; x++)
            for (int y = 8; y <= 14; y++)
                img.SetPixel(x, y, new Color(0.98f, 0.45f, 0.08f));

        for (int x = 14; x <= 16; x++)
            for (int y = 9; y <= 13; y++)
                img.SetPixel(x, y, new Color(0.98f, 0.85f, 0.18f));

        img.SetPixel(15, 10, Colors.White);
        img.SetPixel(15, 11, Colors.White);
        img.SetPixel(13, 4, new Color(0.98f, 0.85f, 0.18f));
    }

    private static void DrawBioScanner(Image img)
    {
        for (int x = 8; x <= 23; x++)
        {
            for (int y = 8; y <= 23; y++)
            {
                if (x == 8 || x == 23 || y == 8 || y == 23)
                    img.SetPixel(x, y, (x == 8 || y == 8) ? new Color(0.35f, 0.85f, 0.98f) : new Color(0.06f, 0.22f, 0.38f));
                else
                    img.SetPixel(x, y, new Color(0.05f, 0.12f, 0.18f));
            }
        }

        for (int d = -4; d <= 4; d++)
        {
            img.SetPixel(15 + d, 15, new Color(0.22f, 0.98f, 0.65f));
            img.SetPixel(15, 15 + d, new Color(0.22f, 0.98f, 0.65f));
        }
        img.SetPixel(15, 15, Colors.White);

        for (int y = 24; y <= 28; y++)
        {
            img.SetPixel(15, y, new Color(0.12f, 0.45f, 0.68f));
            img.SetPixel(16, y, new Color(0.35f, 0.85f, 0.98f));
        }
    }

    private static void DrawWaterBucket(Image img)
    {
        for (int y = 11; y <= 25; y++)
        {
            int inset = (25 - y) / 3;
            for (int x = 9 + inset; x <= 22 - inset; x++)
            {
                if (x == 9 + inset || x == 22 - inset || y == 25)
                    img.SetPixel(x, y, (x == 9 + inset) ? new Color(0.75f, 0.82f, 0.90f) : new Color(0.28f, 0.32f, 0.40f));
                else
                    img.SetPixel(x, y, new Color(0.48f, 0.55f, 0.65f));
            }
        }
        for (int x = 11; x <= 20; x++)
        {
            img.SetPixel(x, 13, new Color(0.45f, 0.85f, 0.98f));
            img.SetPixel(x, 14, new Color(0.12f, 0.55f, 0.88f));
        }
    }

    private static void DrawMagmaCrucible(Image img)
    {
        for (int y = 11; y <= 25; y++)
        {
            int inset = (25 - y) / 3;
            for (int x = 9 + inset; x <= 22 - inset; x++)
            {
                if (x == 9 + inset || x == 22 - inset || y == 25)
                    img.SetPixel(x, y, (x == 9 + inset) ? new Color(0.45f, 0.42f, 0.40f) : new Color(0.12f, 0.10f, 0.10f));
                else
                    img.SetPixel(x, y, new Color(0.25f, 0.22f, 0.20f));
            }
        }
        for (int x = 11; x <= 20; x++)
        {
            img.SetPixel(x, 13, (x % 3 == 0) ? new Color(1.0f, 0.92f, 0.35f) : new Color(0.98f, 0.45f, 0.08f));
            img.SetPixel(x, 14, new Color(0.85f, 0.12f, 0.05f));
        }
    }

    private static void DrawPlumpHelmet(Image img)
    {
        for (int y = 6; y <= 16; y++)
        {
            int halfW = (y < 10) ? (y - 5) * 2 + 3 : 11 - (y - 10);
            for (int x = 15 - halfW; x <= 15 + halfW; x++)
            {
                Color c = new(0.65f, 0.18f, 0.78f);
                if (y <= 8 || x < 15 - halfW + 2) c = new Color(0.85f, 0.45f, 0.98f);
                else if (y >= 15 || x > 15 + halfW - 2) c = new Color(0.38f, 0.08f, 0.48f);
                img.SetPixel(x, y, c);
            }
        }
        img.SetPixel(12, 10, Colors.White);
        img.SetPixel(17, 11, Colors.White);

        for (int y = 17; y <= 26; y++)
        {
            for (int x = 13; x <= 17; x++)
            {
                img.SetPixel(x, y, (x <= 14) ? new Color(0.98f, 0.95f, 0.82f) : new Color(0.55f, 0.48f, 0.35f));
            }
        }
    }

    private static void DrawSeveredEar(Image img)
    {
        // Cartilage Ear (Elongated Elven Tip)
        Color skinHl = new(1.0f, 0.92f, 0.85f);
        Color skinMid = new(0.92f, 0.78f, 0.70f);
        Color skinDark = new(0.72f, 0.52f, 0.42f);
        Color blood = new(0.75f, 0.12f, 0.12f);

        // Lobe & Tragus
        for (int x = 11; x <= 20; x++)
        {
            for (int y = 12; y <= 25; y++)
            {
                int dx = x - 15;
                int dy = y - 18;
                if (dx * dx + dy * dy <= 28)
                {
                    img.SetPixel(x, y, (x < 14) ? skinHl : ((x > 18) ? skinDark : skinMid));
                }
            }
        }
        // Elongated Helix Tip (+Y)
        for (int i = 0; i < 7; i++)
        {
            img.SetPixel(14 + i, 12 - i, skinHl);
            img.SetPixel(15 + i, 12 - i, skinMid);
        }
        // Severed Base Stump Blood
        img.SetPixel(13, 24, blood);
        img.SetPixel(14, 25, blood);
        img.SetPixel(15, 25, blood);
    }

    private static void DrawBone(Image img)
    {
        Color boneHl = Colors.White;
        Color boneMid = new(0.92f, 0.94f, 0.96f);
        Color boneDark = new(0.72f, 0.75f, 0.80f);

        // Shaft
        for (int i = 0; i < 16; i++)
        {
            int x = 7 + i;
            int y = 24 - i;
            img.SetPixel(x, y, boneMid);
            img.SetPixel(x, y - 1, boneHl);
            img.SetPixel(x - 1, y, boneDark);
        }
        // Condyle Ends
        img.SetPixel(6, 26, boneMid);
        img.SetPixel(8, 25, boneDark);
        img.SetPixel(23, 7, boneHl);
        img.SetPixel(24, 9, boneMid);
    }

    private static void DrawCaveWheat(Image img)
    {
        Color wheatHl = new(1.0f, 0.92f, 0.45f);
        Color wheatMid = new(0.88f, 0.72f, 0.22f);
        Color wheatDark = new(0.55f, 0.42f, 0.12f);

        // Stems
        for (int y = 14; y <= 28; y++)
        {
            img.SetPixel(15, y, wheatMid);
            img.SetPixel(16, y, wheatHl);
        }
        // Grains / Spikes
        for (int y = 6; y <= 16; y++)
        {
            int offset = (y % 2 == 0) ? 2 : -2;
            img.SetPixel(15 + offset, y, wheatHl);
            img.SetPixel(15 + offset + (offset > 0 ? 1 : -1), y, wheatMid);
            img.SetPixel(15, y, wheatDark);
        }
    }

    private static void DrawSporePod(Image img)
    {
        Color sporeHl = new(0.85f, 0.65f, 1.0f);
        Color sporeMid = new(0.62f, 0.25f, 0.88f);
        Color sporeDark = new(0.35f, 0.10f, 0.55f);

        for (int x = 9; x <= 22; x++)
        {
            for (int y = 9; y <= 22; y++)
            {
                int dx = x - 15;
                int dy = y - 15;
                if (dx * dx + dy * dy <= 30)
                {
                    img.SetPixel(x, y, (dx < -1 || dy < -1) ? sporeHl : ((dx > 1 || dy > 1) ? sporeDark : sporeMid));
                }
            }
        }
        img.SetPixel(12, 12, Colors.White); // Specular gleam
    }

    private static void DrawRawMeat(Image img)
    {
        Color meatHl = new(0.95f, 0.35f, 0.35f);
        Color meatMid = new(0.82f, 0.18f, 0.18f);
        Color meatDark = new(0.52f, 0.08f, 0.08f);

        for (int x = 8; x <= 23; x++)
        {
            for (int y = 11; y <= 21; y++)
            {
                int dx = x - 15;
                int dy = y - 16;
                if (dx * dx * 0.7f + dy * dy * 1.4f <= 25)
                {
                    img.SetPixel(x, y, (dy < 0) ? meatHl : ((dy > 2) ? meatDark : meatMid));
                }
            }
        }
        // Bone center
        img.SetPixel(15, 16, Colors.White);
        img.SetPixel(16, 16, Colors.White);
    }

    private static void DrawAdamantineWafer(Image img)
    {
        Color cyanHl = new(0.85f, 1.0f, 1.0f);
        Color cyanMid = new(0.0f, 0.92f, 0.98f);
        Color cyanDark = new(0.0f, 0.55f, 0.65f);

        for (int x = 6; x <= 25; x++)
        {
            for (int y = 12; y <= 20; y++)
            {
                img.SetPixel(x, y, (y == 12 || x == 6) ? cyanHl : ((y == 20 || x == 25) ? cyanDark : cyanMid));
            }
        }
        // Shimmer glint line
        for (int i = 0; i < 7; i++)
        {
            img.SetPixel(10 + i, 18 - i, Colors.White);
        }
    }

    private static void DrawVoxelBlock(Image img, Color topColor, Color sideColor, Color shadowColor)
    {
        for (int row = 0; row < 6; row++)
        {
            int y = 7 + row;
            for (int x = 15 - row; x <= 15 + row; x++)
                img.SetPixel(x, y, topColor);
        }
        for (int row = 0; row < 5; row++)
        {
            int y = 13 + row;
            for (int x = 10 + row; x <= 20 - row; x++)
                img.SetPixel(x, y, topColor);
        }

        for (int x = 10; x <= 15; x++)
        {
            int topY = 17 - (x - 10);
            for (int y = topY; y <= topY + 7; y++)
                img.SetPixel(x, y, sideColor);
        }

        for (int x = 16; x <= 20; x++)
        {
            int topY = 12 + (x - 16);
            for (int y = topY; y <= topY + 7; y++)
                img.SetPixel(x, y, shadowColor);
        }
    }

    private static void DrawFishingRod(Image img)
    {
        Color bamboo = new(0.78f, 0.62f, 0.25f);
        Color line = new(0.85f, 0.85f, 0.90f);
        Color hook = new(0.95f, 0.95f, 1.0f);
        for (int i = 0; i < 18; i++)
        {
            int x = 6 + i;
            int y = 26 - (int)(Math.Sqrt(i) * 5.2);
            img.SetPixel(x, y, bamboo);
            img.SetPixel(x + 1, y, bamboo);
        }
        for (int y = 14; y <= 24; y++) img.SetPixel(23, y, line);
        img.SetPixel(23, 25, hook);
        img.SetPixel(24, 25, hook);
        img.SetPixel(24, 24, hook);
    }

    private static void DrawWarhammer(Image img)
    {
        Color wood = new(0.48f, 0.28f, 0.12f);
        for (int i = 0; i < 16; i++) img.SetPixel(6 + i, 25 - i, wood);
        Color steel = new(0.68f, 0.75f, 0.85f);
        Color steelHl = new(0.95f, 0.98f, 1.0f);
        Color steelDark = new(0.32f, 0.38f, 0.46f);
        for (int dx = -4; dx <= 4; dx++)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                int px = 20 + dx, py = 11 + dy;
                img.SetPixel(px, py, (dx + dy < 0) ? steelHl : ((dx + dy > 2) ? steelDark : steel));
            }
        }
    }

    private static void DrawAdamantineBlade(Image img)
    {
        Color gold = new(1.0f, 0.85f, 0.25f);
        for (int i = 0; i < 6; i++) img.SetPixel(6 + i, 25 - i, gold);
        img.SetPixel(11, 19, gold);
        img.SetPixel(13, 21, gold);
        Color cyanEdge = new(0.90f, 1.0f, 1.0f);
        Color cyanMid = new(0.0f, 0.90f, 1.0f);
        Color cyanCore = new(0.0f, 0.65f, 0.85f);
        for (int i = 0; i < 14; i++)
        {
            int x = 12 + i, y = 19 - i;
            img.SetPixel(x, y, cyanCore);
            img.SetPixel(x, y - 1, cyanEdge);
            img.SetPixel(x + 1, y, cyanMid);
        }
        img.SetPixel(26, 5, cyanEdge);
    }

    private static void DrawQuiver(Image img)
    {
        Color leather = new(0.55f, 0.35f, 0.18f);
        Color leatherDk = new(0.35f, 0.20f, 0.08f);
        Color feather = new(0.95f, 0.95f, 0.95f);
        for (int x = 10; x <= 18; x++)
        {
            for (int y = 10; y <= 26; y++)
            {
                img.SetPixel(x, y, (x == 10 || y == 26) ? leatherDk : leather);
            }
        }
        // Fletched arrow nocks
        img.SetPixel(12, 7, feather); img.SetPixel(12, 8, feather); img.SetPixel(12, 9, feather);
        img.SetPixel(15, 6, feather); img.SetPixel(15, 7, feather); img.SetPixel(15, 8, feather);
        img.SetPixel(17, 8, feather); img.SetPixel(17, 9, feather);
    }

    private static void DrawClockworkCore(Image img)
    {
        Color brass = new(0.85f, 0.65f, 0.18f);
        Color brassDk = new(0.55f, 0.38f, 0.08f);
        Color soulGem = new(0.0f, 0.95f, 1.0f);
        Color soulGemHl = new(0.85f, 1.0f, 1.0f);
        for (int x = 8; x <= 23; x++)
        {
            for (int y = 8; y <= 23; y++)
            {
                bool isBorder = x == 8 || x == 23 || y == 8 || y == 23;
                img.SetPixel(x, y, isBorder ? brass : brassDk);
            }
        }
        // Glowing gem center
        for (int x = 13; x <= 18; x++)
        {
            for (int y = 13; y <= 18; y++)
            {
                img.SetPixel(x, y, (x == 13 || y == 13) ? soulGemHl : soulGem);
            }
        }
    }

    private static void DrawSteamValve(Image img)
    {
        Color brass = new(0.88f, 0.68f, 0.20f);
        Color brassHl = new(1.0f, 0.88f, 0.45f);
        Color brassDk = new(0.55f, 0.38f, 0.08f);
        // Center stem
        for (int y = 16; y <= 26; y++)
        {
            img.SetPixel(15, y, brass);
            img.SetPixel(16, y, brassDk);
        }
        // Wheel
        for (int x = 8; x <= 23; x++)
        {
            for (int y = 8; y <= 16; y++)
            {
                int dx = x - 15, dy = y - 12;
                int r2 = dx * dx + dy * dy;
                if (r2 >= 36 && r2 <= 64)
                    img.SetPixel(x, y, (dy < 0) ? brassHl : brass);
                else if (r2 <= 9)
                    img.SetPixel(x, y, brassHl);
            }
        }
    }

    private static void DrawPneumaticPiston(Image img)
    {
        Color bronze = new(0.78f, 0.52f, 0.22f);
        Color steel = new(0.85f, 0.88f, 0.92f);
        // Lower cylinder
        for (int x = 11; x <= 20; x++)
            for (int y = 16; y <= 27; y++)
                img.SetPixel(x, y, (x <= 13) ? bronze : new Color(0.55f, 0.35f, 0.12f));
        // Steel rod extending upward
        for (int x = 14; x <= 17; x++)
            for (int y = 5; y <= 15; y++)
                img.SetPixel(x, y, steel);
    }

    private static void DrawGearMechanism(Image img)
    {
        Color bronze = new(0.85f, 0.60f, 0.18f);
        Color bronzeHl = new(1.0f, 0.82f, 0.38f);
        Color bronzeDk = new(0.48f, 0.30f, 0.08f);
        for (int x = 8; x <= 23; x++)
        {
            for (int y = 8; y <= 23; y++)
            {
                int dx = x - 15, dy = y - 15;
                int r2 = dx * dx + dy * dy;
                if (r2 <= 49 && r2 >= 9)
                    img.SetPixel(x, y, (dx + dy < 0) ? bronzeHl : ((dx + dy > 2) ? bronzeDk : bronze));
            }
        }
        // Teeth
        for (int i = 0; i < 4; i++)
        {
            img.SetPixel(15, 6 + i, bronzeHl);
            img.SetPixel(15, 24 - i, bronzeDk);
            img.SetPixel(6 + i, 15, bronzeHl);
            img.SetPixel(24 - i, 15, bronzeDk);
        }
    }

    private static void DrawFirefoamFlask(Image img)
    {
        Color bronze = new(0.78f, 0.52f, 0.22f);
        Color foam = new(0.95f, 0.98f, 1.0f);
        for (int x = 10; x <= 21; x++)
            for (int y = 12; y <= 25; y++)
                img.SetPixel(x, y, bronze);
        // Nozzle & spray
        for (int y = 7; y <= 11; y++)
        {
            img.SetPixel(15, y, bronze);
            img.SetPixel(16, y, bronze);
        }
        img.SetPixel(14, 5, foam); img.SetPixel(16, 4, foam); img.SetPixel(17, 6, foam);
    }

    private static void DrawRunicResonator(Image img)
    {
        Color copper = new(0.85f, 0.48f, 0.25f);
        Color quartz = new(0.85f, 1.0f, 1.0f);
        Color quartzHl = new(1.0f, 1.0f, 1.0f);
        for (int x = 10; x <= 21; x++)
            for (int y = 22; y <= 26; y++)
                img.SetPixel(x, y, copper);
        // Hexagonal crystal
        for (int dy = -10; dy <= 4; dy++)
        {
            int span = 5 - Math.Abs(dy + 3) / 2;
            for (int dx = -span; dx <= span; dx++)
            {
                img.SetPixel(15 + dx, 14 + dy, (dx < 0) ? quartzHl : quartz);
            }
        }
    }

    private static void DrawIronwoodPegLeg(Image img)
    {
        Color wood = new(0.38f, 0.22f, 0.10f);
        Color brass = new(0.85f, 0.65f, 0.18f);
        Color leather = new(0.55f, 0.35f, 0.18f);
        // Cuff
        for (int x = 11; x <= 20; x++)
            for (int y = 6; y <= 10; y++)
                img.SetPixel(x, y, leather);
        // Tapered stave
        for (int y = 11; y <= 23; y++)
        {
            int w = (24 - y) / 4 + 2;
            for (int dx = -w / 2; dx <= w / 2; dx++)
                img.SetPixel(15 + dx, y, wood);
        }
        // Ferrule tip
        for (int x = 14; x <= 16; x++)
            for (int y = 24; y <= 26; y++)
                img.SetPixel(x, y, brass);
    }

    private static void DrawLivingBranchHand(Image img)
    {
        Color bark = new(0.48f, 0.28f, 0.12f);
        Color leaf = new(0.25f, 0.78f, 0.25f);
        for (int y = 18; y <= 26; y++)
        {
            img.SetPixel(15, y, bark);
            img.SetPixel(16, y, bark);
        }
        // Palm & digits
        for (int x = 12; x <= 19; x++)
            for (int y = 13; y <= 17; y++)
                img.SetPixel(x, y, bark);
        img.SetPixel(11, 10, bark); img.SetPixel(11, 9, leaf);
        img.SetPixel(13, 8, bark); img.SetPixel(13, 7, leaf);
        img.SetPixel(16, 7, bark); img.SetPixel(16, 6, leaf);
        img.SetPixel(18, 8, bark); img.SetPixel(18, 7, leaf);
        img.SetPixel(20, 10, bark); img.SetPixel(20, 9, leaf);
    }

    private static void DrawClockworkArm(Image img)
    {
        Color brass = new(0.85f, 0.65f, 0.18f);
        Color steel = new(0.85f, 0.88f, 0.92f);
        for (int x = 12; x <= 19; x++)
            for (int y = 12; y <= 24; y++)
                img.SetPixel(x, y, brass);
        // Exposed gear at elbow
        img.SetPixel(15, 20, steel); img.SetPixel(16, 20, steel);
        // Piston fingers
        for (int d = -2; d <= 2; d++)
        {
            img.SetPixel(15 + d * 2, 9, steel);
            img.SetPixel(15 + d * 2, 8, steel);
        }
    }

    private static void DrawClockworkLeg(Image img)
    {
        Color brass = new(0.85f, 0.65f, 0.18f);
        Color steel = new(0.85f, 0.88f, 0.92f);
        for (int x = 13; x <= 18; x++)
            for (int y = 6; y <= 15; y++)
                img.SetPixel(x, y, brass);
        for (int x = 14; x <= 17; x++)
            for (int y = 16; y <= 23; y++)
                img.SetPixel(x, y, steel);
        for (int x = 12; x <= 21; x++)
            for (int y = 24; y <= 26; y++)
                img.SetPixel(x, y, brass);
    }

    private static void DrawMythrilSpine(Image img)
    {
        Color mythril = new(0.70f, 0.85f, 0.95f);
        Color cyanRune = new(0.0f, 0.95f, 1.0f);
        for (int v = 0; v < 7; v++)
        {
            int y = 6 + v * 3;
            for (int x = 11; x <= 20; x++)
                img.SetPixel(x, y, (x >= 14 && x <= 16) ? cyanRune : mythril);
        }
    }

    private static void DrawDragonEyeJewel(Image img)
    {
        Color gold = new(1.0f, 0.85f, 0.25f);
        Color ruby = new(0.90f, 0.10f, 0.15f);
        Color rubyHl = new(1.0f, 0.40f, 0.45f);
        for (int x = 9; x <= 22; x++)
        {
            for (int y = 9; y <= 22; y++)
            {
                int dx = x - 15, dy = y - 15;
                if (dx * dx + dy * dy <= 36)
                    img.SetPixel(x, y, (dx < -1 && dy < -1) ? rubyHl : ruby);
            }
        }
        // Vertical slit pupil
        for (int y = 11; y <= 19; y++)
            img.SetPixel(15, y, Colors.Black);
        // Golden prongs
        img.SetPixel(15, 8, gold); img.SetPixel(15, 23, gold);
        img.SetPixel(8, 15, gold); img.SetPixel(23, 15, gold);
    }

    private static void DrawHerbalPoultice(Image img)
    {
        Color linen = new(0.92f, 0.88f, 0.80f);
        Color greenPaste = new(0.18f, 0.65f, 0.22f);
        for (int x = 9; x <= 22; x++)
            for (int y = 11; y <= 22; y++)
                img.SetPixel(x, y, linen);
        for (int x = 12; x <= 19; x++)
            for (int y = 13; y <= 19; y++)
                img.SetPixel(x, y, greenPaste);
    }

    private static void DrawDwarvenAle(Image img)
    {
        Color stoneware = new(0.42f, 0.28f, 0.18f);
        Color foam = new(0.98f, 0.98f, 0.92f);
        Color aleDark = new(0.30f, 0.18f, 0.08f);
        for (int x = 10; x <= 20; x++)
            for (int y = 13; y <= 25; y++)
                img.SetPixel(x, y, stoneware);
        // Handle
        for (int y = 16; y <= 22; y++)
        {
            img.SetPixel(21, y, aleDark);
            img.SetPixel(22, y, aleDark);
        }
        // Foam head
        for (int x = 9; x <= 21; x++)
        {
            img.SetPixel(x, 11, foam);
            img.SetPixel(x, 12, foam);
        }
        img.SetPixel(12, 10, foam); img.SetPixel(15, 9, foam); img.SetPixel(18, 10, foam);
    }

    private static void DrawDreamweedSachet(Image img)
    {
        Color burlap = new(0.60f, 0.48f, 0.32f);
        Color stringGreen = new(0.25f, 0.70f, 0.25f);
        for (int x = 10; x <= 21; x++)
            for (int y = 14; y <= 25; y++)
                img.SetPixel(x, y, burlap);
        // Tied neck
        for (int x = 13; x <= 18; x++)
            img.SetPixel(x, 13, stringGreen);
        // Smoke wisps
        img.SetPixel(15, 10, new Color(0.85f, 0.90f, 0.85f, 0.8f));
        img.SetPixel(16, 8, new Color(0.85f, 0.90f, 0.85f, 0.6f));
        img.SetPixel(14, 6, new Color(0.85f, 0.90f, 0.85f, 0.4f));
    }

    private static void DrawMoonDustVial(Image img)
    {
        Color glass = new(0.85f, 0.95f, 1.0f, 0.7f);
        Color dust = new(0.95f, 0.98f, 1.0f);
        Color cork = new(0.62f, 0.45f, 0.25f);
        for (int x = 11; x <= 20; x++)
            for (int y = 13; y <= 25; y++)
                img.SetPixel(x, y, (y >= 17) ? dust : glass);
        for (int x = 13; x <= 18; x++)
            for (int y = 9; y <= 12; y++)
                img.SetPixel(x, y, cork);
    }

    private static void DrawCinderTincture(Image img)
    {
        Color amber = new(0.90f, 0.45f, 0.05f);
        Color glow = new(1.0f, 0.80f, 0.15f);
        for (int y = 12; y <= 25; y++)
        {
            int span = (y - 12) / 2 + 2;
            for (int dx = -span; dx <= span; dx++)
                img.SetPixel(15 + dx, y, (Math.Abs(dx) < span - 1) ? glow : amber);
        }
    }

    private static void DrawBerserkerDraught(Image img)
    {
        Color horn = new(0.92f, 0.88f, 0.78f);
        Color redBlood = new(0.75f, 0.08f, 0.12f);
        for (int i = 0; i < 16; i++)
        {
            int x = 8 + i;
            int y = 24 - (int)(Math.Sqrt(i) * 4.5);
            img.SetPixel(x, y, horn);
            img.SetPixel(x, y + 1, horn);
            if (i > 8) img.SetPixel(x, y - 1, redBlood);
        }
    }

    private static void DrawTrollSalve(Image img)
    {
        Color pot = new(0.92f, 0.92f, 0.95f);
        Color salve = new(0.0f, 0.90f, 0.45f);
        for (int x = 9; x <= 22; x++)
            for (int y = 14; y <= 25; y++)
                img.SetPixel(x, y, pot);
        for (int x = 11; x <= 20; x++)
            for (int y = 11; y <= 13; y++)
                img.SetPixel(x, y, salve);
    }

    private static void DrawSoulLantern(Image img)
    {
        Color iron = new(0.20f, 0.22f, 0.26f);
        Color soulFlame = new(0.0f, 0.92f, 1.0f);
        Color soulHl = new(0.85f, 1.0f, 1.0f);
        for (int x = 9; x <= 22; x++)
        {
            img.SetPixel(x, 10, iron);
            img.SetPixel(x, 24, iron);
        }
        for (int y = 10; y <= 24; y++)
        {
            img.SetPixel(9, y, iron);
            img.SetPixel(22, y, iron);
            img.SetPixel(15, y, iron);
        }
        // Soul flame interior
        for (int x = 12; x <= 18; x++)
            for (int y = 14; y <= 20; y++)
                img.SetPixel(x, y, (x == 15 && y == 16) ? soulHl : soulFlame);
    }

    private static void DrawBackpack(Image img)
    {
        Color leather = new(0.48f, 0.30f, 0.15f);
        Color leatherDk = new(0.28f, 0.16f, 0.08f);
        Color bedroll = new(0.50f, 0.60f, 0.65f);
        Color buckle = new(1.0f, 0.85f, 0.25f);
        // Bedroll top
        for (int x = 8; x <= 23; x++)
            for (int y = 7; y <= 11; y++)
                img.SetPixel(x, y, bedroll);
        // Body
        for (int x = 9; x <= 22; x++)
            for (int y = 12; y <= 25; y++)
                img.SetPixel(x, y, (x == 9 || x == 22 || y == 25) ? leatherDk : leather);
        // Buckles
        img.SetPixel(12, 18, buckle);
        img.SetPixel(19, 18, buckle);
    }

    private static void DrawPigTail(Image img)
    {
        Color stem = new(0.25f, 0.65f, 0.25f);
        Color plume = new(0.95f, 0.95f, 0.98f);
        for (int y = 12; y <= 26; y++) img.SetPixel(15, y, stem);
        for (int x = 12; x <= 18; x++)
            for (int y = 6; y <= 11; y++)
                img.SetPixel(x, y, plume);
    }

    private static void DrawSweetPod(Image img)
    {
        Color purple = new(0.55f, 0.15f, 0.65f);
        Color green = new(0.30f, 0.75f, 0.30f);
        for (int x = 9; x <= 22; x++)
        {
            for (int y = 13; y <= 25; y++)
            {
                int dx = x - 15, dy = y - 19;
                if (dx * dx + dy * dy <= 36) img.SetPixel(x, y, purple);
            }
        }
        img.SetPixel(15, 10, green); img.SetPixel(14, 11, green); img.SetPixel(16, 11, green);
    }

    private static void DrawHealrootPlant(Image img)
    {
        Color leaf = new(0.18f, 0.62f, 0.22f);
        Color tuber = new(0.92f, 0.78f, 0.25f);
        // Leaves
        for (int x = 8; x <= 23; x++)
            for (int y = 10; y <= 18; y++)
                img.SetPixel(x, y, leaf);
        // Tuber
        for (int x = 13; x <= 18; x++)
            for (int y = 19; y <= 26; y++)
                img.SetPixel(x, y, tuber);
    }

    private static void DrawExtractedTooth(Image img)
    {
        Color enamel = new(0.98f, 0.98f, 0.92f);
        Color root = new(0.80f, 0.15f, 0.15f);
        for (int x = 11; x <= 20; x++)
            for (int y = 8; y <= 16; y++)
                img.SetPixel(x, y, enamel);
        // Roots
        for (int y = 17; y <= 24; y++)
        {
            img.SetPixel(12, y, root);
            img.SetPixel(19, y, root);
        }
    }

    private static void DrawMushroomStew(Image img)
    {
        Color bowl = new(0.48f, 0.28f, 0.12f);
        Color broth = new(0.55f, 0.35f, 0.20f);
        Color shroom = new(0.60f, 0.15f, 0.65f);
        for (int x = 8; x <= 23; x++)
        {
            for (int y = 14; y <= 24; y++)
            {
                int dx = x - 15, dy = y - 18;
                if (dx * dx + dy * dy <= 49)
                    img.SetPixel(x, y, (y <= 16) ? broth : bowl);
            }
        }
        img.SetPixel(13, 15, shroom);
        img.SetPixel(17, 16, shroom);
    }

    private static void DrawDwarfBread(Image img)
    {
        Color crust = new(0.45f, 0.28f, 0.15f);
        Color crumb = new(0.65f, 0.45f, 0.28f);
        Color flour = new(0.90f, 0.88f, 0.82f);
        for (int x = 7; x <= 24; x++)
        {
            for (int y = 12; y <= 22; y++)
            {
                bool isFlour = y == 12 && (x % 3 == 0);
                img.SetPixel(x, y, isFlour ? flour : ((x == 7 || x == 24 || y == 22) ? crust : crumb));
            }
        }
    }

    private static void DrawGenericItem(Image img)
    {
        Color c = new(0.85f, 0.85f, 0.90f);
        for (int i = -6; i <= 6; i++)
        {
            int span = 6 - Math.Abs(i);
            for (int dx = -span; dx <= span; dx++)
                img.SetPixel(15 + dx, 15 + i, c);
        }
    }
}
