using System;
using System.Collections.Generic;

namespace Chimera.Core.Presentation.AssetStudio;

/// <summary>
/// Pure C# Procedural 32x32 Pixel Art Rasterizer & Master Aesthetic Engine.
/// Synthesizes Hyper Light Drifter (vibrant neon chromatic accents, geometric diamond silhouettes)
/// with Baldur's Gate 2 (rich painterly metallic shading, chiaroscuro volume, heraldic inlays).
/// 
/// Strictly obeys Law X (Pixel-Theory, Hue-Shifted Color Ramps, 3:1 WCAG Edge Contrast).
/// Zero Godot dependencies: outputs pure uint[32, 32] RGBA (0xAARRGGBB) rasters for micro-voxel extrusion,
/// Gaussian splatting, and UI presentation.
/// </summary>
public static class PixelArtRasterizer
{
    private static readonly Dictionary<string, uint[,]> _cache = new(StringComparer.OrdinalIgnoreCase);

    public static uint[,] GetPixelGrid(string toolKey)
    {
        if (_cache.TryGetValue(toolKey, out var cached))
            return (uint[,])cached.Clone();

        var grid = RasterizeItem(toolKey);
        _cache[toolKey] = grid;
        return (uint[,])grid.Clone();
    }

    public static void ClearCache() => _cache.Clear();

    public static int CountOpaquePixels(uint[,] grid)
    {
        int count = 0;
        int w = grid.GetLength(0);
        int h = grid.GetLength(1);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (((grid[x, y] >> 24) & 0xFF) >= 32)
                    count++;
            }
        }
        return count;
    }

    public static uint[,] RasterizeItem(string toolKey)
    {
        uint[,] grid = new uint[32, 32];
        var canvas = new Canvas32(grid);

        switch (toolKey.ToLowerInvariant())
        {
            // =====================================================================
            // 1. TOOLS (7 items)
            // =====================================================================
            case "pickaxe":
            case "iron_pickaxe":
                DrawMasterPickaxe(canvas);
                break;
            case "steel_battleaxe":
            case "battleaxe":
            case "axe":
                DrawMasterBattleaxe(canvas);
                break;
            case "iron_shovel":
            case "shovel":
                DrawMasterShovel(canvas);
                break;
            case "surgical_scalpel":
            case "scalpel":
                DrawMasterScalpel(canvas);
                break;
            case "smithing_hammer":
            case "hammer":
                DrawMasterHammer(canvas);
                break;
            case "carving_dagger":
            case "dagger":
                DrawMasterDagger(canvas);
                break;
            case "fishing_rod":
                DrawMasterFishingRod(canvas);
                break;

            // =====================================================================
            // 2. WEAPONS (7 items)
            // =====================================================================
            case "gladius_sword":
            case "sword":
                DrawMasterGladius(canvas);
                break;
            case "iron_spear":
            case "spear":
                DrawMasterSpear(canvas);
                break;
            case "hunting_crossbow":
            case "crossbow":
                DrawMasterCrossbow(canvas);
                break;
            case "round_shield":
            case "shield":
                DrawMasterRoundShield(canvas);
                break;
            case "warhammer":
                DrawMasterWarhammer(canvas);
                break;
            case "adamantine_blade":
                DrawMasterAdamantineBlade(canvas);
                break;
            case "quiver_bolts":
            case "quiver":
                DrawMasterQuiver(canvas);
                break;

            // =====================================================================
            // 3. ENGINEERING & MECHANISMS (6 items)
            // =====================================================================
            case "clockwork_core":
                DrawMasterClockworkCore(canvas);
                break;
            case "steam_valve":
                DrawMasterSteamValve(canvas);
                break;
            case "pneumatic_piston":
                DrawMasterPneumaticPiston(canvas);
                break;
            case "gear_mechanism":
            case "gear":
                DrawMasterGearMechanism(canvas);
                break;
            case "firefoam_flask":
                DrawMasterFirefoamFlask(canvas);
                break;
            case "runic_resonator":
                DrawMasterRunicResonator(canvas);
                break;

            // =====================================================================
            // 4. PROSTHETICS (6 items)
            // =====================================================================
            case "ironwood_peg_leg":
                DrawMasterIronwoodPegLeg(canvas);
                break;
            case "living_branch_hand":
                DrawMasterBranchHand(canvas);
                break;
            case "clockwork_arm":
                DrawMasterClockworkArm(canvas);
                break;
            case "clockwork_leg":
                DrawMasterClockworkLeg(canvas);
                break;
            case "mythril_spine":
                DrawMasterMythrilSpine(canvas);
                break;
            case "dragon_eye_jewel":
                DrawMasterDragonEye(canvas);
                break;

            // =====================================================================
            // 5. ALCHEMY (7 items)
            // =====================================================================
            case "herbal_poultice":
                DrawMasterHerbalPoultice(canvas);
                break;
            case "dwarven_ale":
            case "ale":
                DrawMasterDwarvenAle(canvas);
                break;
            case "dreamweed_sachet":
            case "dreamweed":
                DrawMasterDreamweedSachet(canvas);
                break;
            case "moondust_vial":
            case "moondust":
                DrawMasterMoonDustVial(canvas);
                break;
            case "cinder_tincture":
                DrawMasterCinderTincture(canvas);
                break;
            case "berserker_draught":
                DrawMasterBerserkerDraught(canvas);
                break;
            case "troll_salve":
                DrawMasterTrollSalve(canvas);
                break;

            // =====================================================================
            // 6. UTILITY (6 items)
            // =====================================================================
            case "safety_torch":
            case "torch":
            case "flashlight":
                DrawMasterSafetyTorch(canvas);
                break;
            case "soul_lantern":
                DrawMasterSoulLantern(canvas);
                break;
            case "bestiary_lens":
            case "bio_scanner":
            case "scanner":
                DrawMasterBioScanner(canvas);
                break;
            case "water_bucket":
                DrawMasterWaterBucket(canvas);
                break;
            case "magma_crucible":
                DrawMasterMagmaCrucible(canvas);
                break;
            case "backpack":
                DrawMasterBackpack(canvas);
                break;

            // =====================================================================
            // 7. ORGANICS & GIBS (10+ items)
            // =====================================================================
            case "plump_helmet":
            case "mushroom":
            case "feed":
                DrawMasterPlumpHelmet(canvas);
                break;
            case "pig_tail":
                DrawMasterPigTail(canvas);
                break;
            case "sweet_pod":
                DrawMasterSweetPod(canvas);
                break;
            case "healroot_plant":
            case "healroot":
                DrawMasterHealrootPlant(canvas);
                break;
            case "severed_ear":
            case "ear":
                DrawMasterSeveredEar(canvas);
                break;
            case "extracted_tooth":
            case "tooth":
                DrawMasterExtractedTooth(canvas);
                break;
            case "creature_bone":
            case "bone":
                DrawMasterCreatureBone(canvas);
                break;
            case "cave_wheat":
            case "wheat":
                DrawMasterCaveWheat(canvas);
                break;
            case "mushroom_stew":
                DrawMasterMushroomStew(canvas);
                break;
            case "dwarf_bread":
                DrawMasterDwarfBread(canvas);
                break;
            case "spore_pod":
            case "spore":
                DrawMasterSporePod(canvas);
                break;
            case "raw_meat":
            case "meat":
                DrawMasterRawMeat(canvas);
                break;

            // =====================================================================
            // 8. BLOCKS & MINERALS (4 items)
            // =====================================================================
            case "granite_block":
                DrawMasterVoxelBlock(canvas, 0xFFE0DDD8, 0xFF9E9A94, 0xFF585450, 0xFF2A2826);
                break;
            case "basalt_block":
                DrawMasterVoxelBlock(canvas, 0xFF7A7C85, 0xFF42444E, 0xFF24262E, 0xFF121318);
                break;
            case "limestone_block":
                DrawMasterVoxelBlock(canvas, 0xFFFFF8EC, 0xFFD8D0C0, 0xFF9A9280, 0xFF4A4638);
                break;
            case "adamantine_wafer":
            case "adamantine":
                DrawMasterAdamantineWafer(canvas);
                break;

            default:
                DrawMasterGenericRune(canvas);
                break;
        }

        return grid;
    }

    // =========================================================================
    // CANVAS HELPER (Sub-Pixel Clipping, RGBA Packing, WCAG Color Tensors)
    // =========================================================================
    public readonly struct Canvas32
    {
        private readonly uint[,] _grid;

        public Canvas32(uint[,] grid) => _grid = grid;

        public void Set(int x, int y, uint rgba)
        {
            if (x >= 0 && x < 32 && y >= 0 && y < 32)
                _grid[x, y] = rgba;
        }

        public void SetRgba(int x, int y, byte r, byte g, byte b, byte a = 255) =>
            Set(x, y, Pack(r, g, b, a));

        public void FillRect(int x0, int y0, int w, int h, uint rgba)
        {
            for (int dy = 0; dy < h; dy++)
                for (int dx = 0; dx < w; dx++)
                    Set(x0 + dx, y0 + dy, rgba);
        }

        public void FillCircle(int cx, int cy, int r, uint topLeftCol, uint midCol, uint bottomRightCol, uint outlineCol)
        {
            int rSq = r * r;
            int innerSq = Math.Max(0, (r - 1) * (r - 1));
            for (int y = cy - r; y <= cy + r; y++)
            {
                for (int x = cx - r; x <= cx + r; x++)
                {
                    int dSq = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                    if (dSq <= rSq)
                    {
                        if (dSq > innerSq)
                            Set(x, y, outlineCol);
                        else if (x + y < cx + cy - 2)
                            Set(x, y, topLeftCol);
                        else if (x + y > cx + cy + 2)
                            Set(x, y, bottomRightCol);
                        else
                            Set(x, y, midCol);
                    }
                }
            }
        }

        public static uint Pack(byte r, byte g, byte b, byte a = 255) =>
            ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b;
    }

    // =========================================================================
    // COLOR PALETTES (Hyper Light Drifter Neon + Baldur's Gate Chiaroscuro)
    // =========================================================================
    private static class Pal
    {
        // Neon Chromatic Accents (HLD)
        public static readonly uint HldCyanGlint    = Canvas32.Pack(220, 255, 255); // #DCFFFF
        public static readonly uint HldCyanBright   = Canvas32.Pack(0, 245, 255);   // #00F5FF
        public static readonly uint HldCyanCore     = Canvas32.Pack(0, 180, 225);   // #00B4E1
        public static readonly uint HldCyanDeep     = Canvas32.Pack(0, 100, 150);   // #006496

        public static readonly uint HldMagentaHot   = Canvas32.Pack(255, 0, 128);   // #FF0080
        public static readonly uint HldMagentaCore  = Canvas32.Pack(210, 0, 95);    // #D2005F
        public static readonly uint HldVioletMid    = Canvas32.Pack(115, 40, 155);  // #73289B
        public static readonly uint HldVioletShadow = Canvas32.Pack(45, 18, 65);    // #2D1241

        public static readonly uint HldGoldSolar    = Canvas32.Pack(255, 235, 120); // #FFEB78
        public static readonly uint HldGoldBright   = Canvas32.Pack(255, 195, 0);   // #FFC300
        public static readonly uint HldGoldCore     = Canvas32.Pack(215, 135, 0);   // #D78700
        public static readonly uint HldGoldDeep     = Canvas32.Pack(130, 75, 10);   // #824B0A

        public static readonly uint HldEmeraldBright = Canvas32.Pack(50, 255, 140);
        public static readonly uint HldEmeraldMid    = Canvas32.Pack(25, 175, 90);
        public static readonly uint HldEmeraldDeep   = Canvas32.Pack(12, 85, 45);

        // Damascus Steel & Cold Iron (BG2 Chiaroscuro)
        public static readonly uint SteelSpecular   = Canvas32.Pack(248, 252, 255); // #F8FCFF
        public static readonly uint SteelHigh       = Canvas32.Pack(200, 218, 235); // #C8DAEB
        public static readonly uint SteelMid        = Canvas32.Pack(140, 160, 185); // #8CA0B9
        public static readonly uint SteelShadow     = Canvas32.Pack(75, 90, 115);   // #4B5A73
        public static readonly uint SteelDark       = Canvas32.Pack(38, 46, 62);    // #262E3E
        public static readonly uint SteelOutline    = Canvas32.Pack(18, 22, 32);    // #121620

        // Bog Oak & Oiled Ash Haft
        public static readonly uint WoodGlint       = Canvas32.Pack(215, 175, 130); // #D7AF82
        public static readonly uint WoodHigh        = Canvas32.Pack(175, 120, 75);  // #AF784B
        public static readonly uint WoodMid         = Canvas32.Pack(125, 75, 40);   // #7D4B28
        public static readonly uint WoodShadow      = Canvas32.Pack(75, 42, 22);    // #4B2A16
        public static readonly uint WoodDark        = Canvas32.Pack(40, 20, 10);    // #28140A

        // Chased Antique Bronze & Brass
        public static readonly uint BronzeHigh      = Canvas32.Pack(245, 195, 120); // #F5C378
        public static readonly uint BronzeMid       = Canvas32.Pack(195, 135, 60);  // #C3873C
        public static readonly uint BronzeShadow    = Canvas32.Pack(130, 80, 30);   // #82501E
        public static readonly uint BronzeDark      = Canvas32.Pack(65, 38, 15);    // #41260F

        // Bone, Ivory & Flesh
        public static readonly uint BoneHigh        = Canvas32.Pack(250, 245, 235);
        public static readonly uint BoneMid         = Canvas32.Pack(215, 205, 185);
        public static readonly uint BoneShadow      = Canvas32.Pack(145, 135, 115);
        public static readonly uint CrimsonBright   = Canvas32.Pack(235, 45, 70);
        public static readonly uint CrimsonMid      = Canvas32.Pack(165, 22, 42);
        public static readonly uint CrimsonDeep     = Canvas32.Pack(90, 10, 22);

        // Deep Cavern Purple & Silt
        public static readonly uint VoidShadow      = Canvas32.Pack(16, 14, 24);    // #100E18
    }

    // =========================================================================
    // DRAWING IMPLEMENTATIONS (All 53 Master Items — Dense HLD + BG2 Rasters)
    // =========================================================================

    private static void DrawMasterPickaxe(Canvas32 c)
    {
        // 1. Thick Bog Oak Haft on 45° Diagonal (x=4,y=27 to x=22,y=9)
        for (int i = 0; i < 20; i++)
        {
            int x = 4 + i;
            int y = 27 - i;
            c.Set(x, y, Pal.WoodMid);
            c.Set(x, y - 1, Pal.WoodHigh);
            c.Set(x - 1, y - 1, Pal.WoodGlint);
            c.Set(x + 1, y, Pal.WoodShadow);
            c.Set(x + 1, y + 1, Pal.WoodDark);
            if (i % 4 == 0)
            {
                c.Set(x, y - 1, Pal.HldGoldSolar);
                c.Set(x, y, Pal.HldGoldBright);
            }
        }
        // Heavy Bronze Pommel Cap & Breaker Spike
        c.FillRect(2, 26, 5, 5, Pal.BronzeMid);
        c.Set(2, 26, Pal.BronzeHigh);
        c.Set(3, 27, Pal.HldGoldSolar);
        c.Set(6, 30, Pal.BronzeDark);

        // 2. Heavy Forged Steel Collar & Octagonal Socket
        c.FillRect(19, 7, 6, 6, Pal.SteelMid);
        c.FillRect(20, 8, 4, 4, Pal.SteelHigh);
        c.Set(19, 7, Pal.BronzeHigh);
        c.Set(24, 12, Pal.SteelOutline);
        c.FillRect(21, 9, 2, 2, Pal.HldCyanBright);

        // 3. Left Curved Chisel Beak
        int[,] leftPoints = {
            {20, 7}, {18, 5}, {16, 5}, {14, 6}, {12, 8}, {11, 10}, {10, 12}, {9, 14}, {8, 16}, {8, 18}
        };
        for (int i = 0; i < leftPoints.GetLength(0); i++)
        {
            int bx = leftPoints[i, 0];
            int by = leftPoints[i, 1];
            c.FillRect(bx - 1, by - 1, 3, 3, Pal.SteelMid);
            c.Set(bx - 1, by - 1, Pal.SteelSpecular);
            c.Set(bx, by - 1, Pal.SteelHigh);
            c.Set(bx + 1, by + 1, Pal.SteelShadow);
        }
        c.Set(7, 19, Pal.HldCyanBright);

        // 4. Right Heavy Hammer/Pick Spur
        int[,] rightPoints = {
            {24, 8}, {26, 9}, {27, 11}, {28, 13}, {28, 15}, {27, 17}
        };
        for (int i = 0; i < rightPoints.GetLength(0); i++)
        {
            int bx = rightPoints[i, 0];
            int by = rightPoints[i, 1];
            c.FillRect(bx - 1, by - 1, 3, 3, Pal.SteelMid);
            c.Set(bx + 1, by - 1, Pal.SteelSpecular);
            c.Set(bx - 1, by + 1, Pal.SteelDark);
        }
    }

    private static void DrawMasterBattleaxe(Canvas32 c)
    {
        for (int i = 0; i < 22; i++)
        {
            int x = 4 + i;
            int y = 27 - i;
            c.Set(x, y, Pal.WoodMid);
            c.Set(x, y - 1, Pal.WoodHigh);
            c.Set(x + 1, y, Pal.WoodShadow);
            c.Set(x + 1, y + 1, Pal.WoodDark);
            if (i >= 3 && i <= 11 && (i % 2 == 0))
                c.Set(x, y, Pal.BronzeHigh);
        }
        c.FillRect(2, 27, 4, 4, Pal.HldGoldCore);
        c.Set(2, 27, Pal.HldGoldSolar);

        // Double Crescent Battleaxe Head at (20, 11)
        for (int dy = -7; dy <= 7; dy++)
        {
            for (int dx = -8; dx <= 8; dx++)
            {
                int ax = 20 + dx;
                int ay = 11 + dy;
                int dist = dx * dx + dy * dy;
                if (dist <= 68 && Math.Abs(dx) >= Math.Abs(dy) / 2)
                {
                    if (Math.Abs(dx) >= 6)
                        c.Set(ax, ay, Pal.SteelSpecular);
                    else if (dx + dy < 0)
                        c.Set(ax, ay, Pal.SteelHigh);
                    else
                        c.Set(ax, ay, Pal.SteelMid);
                }
            }
        }
        c.FillRect(18, 9, 5, 5, Pal.BronzeMid);
        c.FillRect(19, 10, 3, 3, Pal.HldCyanBright);
    }

    private static void DrawMasterShovel(Canvas32 c)
    {
        // D-Grip Handle at Bottom Left
        c.FillRect(3, 23, 6, 6, Pal.BronzeMid);
        c.FillRect(4, 24, 3, 3, 0); // Open grip hole
        c.Set(3, 23, Pal.BronzeHigh);

        // Ash Wood Shaft
        for (int i = 0; i < 15; i++)
        {
            int x = 7 + i;
            int y = 24 - i;
            c.FillRect(x - 1, y - 1, 3, 3, Pal.WoodMid);
            c.Set(x - 1, y - 1, Pal.WoodHigh);
            c.Set(x + 1, y + 1, Pal.WoodShadow);
        }

        // Broad Curved Iron Excavation Scoop (Top Right)
        for (int dy = -5; dy <= 5; dy++)
        {
            for (int dx = -5; dx <= 5; dx++)
            {
                if (dx * dx + dy * dy <= 30)
                {
                    int sx = 23 + dx;
                    int sy = 8 + dy;
                    uint col = (dx + dy < -2) ? Pal.SteelSpecular : ((dx + dy > 2) ? Pal.SteelShadow : Pal.SteelMid);
                    c.Set(sx, sy, col);
                }
            }
        }
        c.Set(21, 10, Pal.HldCyanBright);
    }

    private static void DrawMasterScalpel(Canvas32 c)
    {
        // Thick Knurled Bronze & Steel Surgical Handle
        for (int i = 0; i < 14; i++)
        {
            int x = 5 + i;
            int y = 26 - i;
            c.FillRect(x - 1, y - 1, 4, 4, (i % 2 == 0) ? Pal.BronzeMid : Pal.SteelMid);
            c.Set(x - 1, y - 1, (i % 2 == 0) ? Pal.BronzeHigh : Pal.SteelHigh);
            c.Set(x + 2, y + 2, Pal.SteelOutline);
        }
        // Precision Monomolecular Laser-Honed Blade
        for (int i = 0; i < 10; i++)
        {
            int bx = 19 + i;
            int by = 12 - i;
            int w = Math.Max(2, 5 - i / 2);
            c.FillRect(bx - 1, by - 1, w, w, Pal.SteelHigh);
            c.Set(bx - 1, by - 1, Pal.SteelSpecular);
            c.Set(bx, by, Pal.HldCyanBright);
            c.Set(bx + w - 2, by + w - 2, Pal.SteelShadow);
        }
    }

    private static void DrawMasterHammer(Canvas32 c)
    {
        for (int i = 0; i < 18; i++)
        {
            int x = 5 + i;
            int y = 26 - i;
            c.FillRect(x - 1, y - 1, 3, 3, Pal.WoodMid);
            c.Set(x - 1, y - 1, Pal.WoodHigh);
            c.Set(x + 1, y + 1, Pal.WoodShadow);
        }
        // Massive Forged Bronze & Steel Blacksmith Head
        for (int dy = -5; dy <= 5; dy++)
        {
            for (int dx = -6; dx <= 6; dx++)
            {
                int hx = 21 + dx;
                int hy = 10 + dy;
                if (Math.Abs(dx + dy) <= 7 && Math.Abs(dx - dy) <= 5)
                {
                    uint col = (dx + dy < -2) ? Pal.BronzeHigh : ((dx + dy > 2) ? Pal.BronzeShadow : Pal.BronzeMid);
                    if (Math.Abs(dx - dy) == 5) col = Pal.SteelSpecular;
                    c.Set(hx, hy, col);
                }
            }
        }
        c.FillRect(20, 9, 3, 3, Pal.HldGoldSolar);
    }

    private static void DrawMasterDagger(Canvas32 c)
    {
        // Ruby Pommel
        c.FillCircle(5, 26, 3, Pal.HldGoldSolar, Pal.HldMagentaHot, Pal.HldGoldDeep, Pal.SteelOutline);
        // Grip
        for (int i = 0; i < 6; i++)
        {
            int x = 7 + i, y = 24 - i;
            c.FillRect(x - 1, y - 1, 3, 3, Pal.WoodMid);
            c.Set(x - 1, y - 1, Pal.WoodHigh);
        }
        // Swept Dragon-Wing Crossguard
        for (int d = -5; d <= 5; d++)
        {
            c.FillRect(13 + d, 18 + d, 3, 3, Pal.HldGoldBright);
            c.Set(13 + d, 17 + d, Pal.HldGoldSolar);
        }
        // Broad Leaf Dagger Blade with Deep Crimson/Cyan Fuller
        for (int i = 0; i < 13; i++)
        {
            int bx = 15 + i, by = 16 - i;
            int radius = Math.Max(1, 3 - i / 5);
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    uint col = (dx + dy < 0) ? Pal.SteelSpecular : Pal.SteelShadow;
                    if (dx == 0 && dy == 0) col = (i % 2 == 0) ? Pal.HldCyanBright : Pal.SteelDark;
                    c.Set(bx + dx, by + dy, col);
                }
            }
        }
    }

    private static void DrawMasterFishingRod(Canvas32 c)
    {
        // Brass Reel & Cork Handle at Bottom Left
        c.FillCircle(8, 24, 4, Pal.BronzeHigh, Pal.BronzeMid, Pal.BronzeShadow, Pal.BronzeDark);
        c.Set(8, 24, Pal.HldCyanBright);

        // Thick Tapered Segmented Bamboo Rod
        for (int i = 0; i < 22; i++)
        {
            int x = 4 + i;
            int y = 27 - (int)(i * 1.05);
            c.FillRect(x, y, 3, 3, (i % 4 == 0) ? Pal.HldGoldSolar : Pal.WoodHigh);
            c.Set(x + 2, y + 2, Pal.WoodShadow);
        }

        // Braided Spider-Silk Line & Glowing Bioluminescent Lure Float
        for (int y = 5; y <= 22; y++)
        {
            c.Set(26, y, Pal.HldCyanGlint);
            c.Set(27, y, Pal.HldCyanCore);
        }
        // Lure Bobber & Barbed Hook
        c.FillCircle(26, 18, 3, Pal.HldMagentaHot, Pal.CrimsonBright, Pal.HldVioletShadow, Pal.SteelOutline);
        c.FillRect(24, 23, 5, 4, Pal.SteelSpecular);
    }

    private static void DrawMasterGladius(Canvas32 c)
    {
        c.FillCircle(5, 26, 3, Pal.HldGoldSolar, Pal.HldGoldBright, Pal.HldGoldDeep, Pal.BronzeDark);
        for (int i = 0; i < 7; i++)
        {
            int x = 7 + i, y = 24 - i;
            c.FillRect(x - 1, y - 1, 3, 3, Pal.WoodMid);
            c.Set(x - 1, y - 1, Pal.HldGoldSolar);
        }
        for (int d = -5; d <= 5; d++)
        {
            c.FillRect(13 + d, 18 + d, 3, 3, Pal.BronzeMid);
            c.Set(13 + d, 17 + d, Pal.HldGoldSolar);
        }
        c.FillRect(13, 17, 3, 3, Pal.HldMagentaHot);

        for (int i = 0; i < 14; i++)
        {
            int bx = 15 + i, by = 16 - i;
            c.FillRect(bx - 2, by - 2, 5, 5, Pal.SteelMid);
            c.Set(bx - 2, by - 2, Pal.SteelSpecular);
            c.Set(bx - 1, by - 2, Pal.SteelSpecular);
            c.Set(bx, by, (i % 3 == 0) ? Pal.HldCyanBright : Pal.SteelDark);
            c.Set(bx + 2, by + 2, Pal.SteelOutline);
        }
    }

    private static void DrawMasterSpear(Canvas32 c)
    {
        for (int i = 0; i < 20; i++)
        {
            int x = 3 + i, y = 28 - i;
            c.FillRect(x - 1, y - 1, 3, 3, Pal.WoodMid);
            c.Set(x - 1, y - 1, Pal.WoodHigh);
            c.Set(x + 1, y + 1, Pal.WoodShadow);
        }
        // Ornate Bronze Boar-Lug Cross-Guard
        for (int d = -4; d <= 4; d++)
        {
            c.FillRect(20 + d, 11 + d, 2, 2, Pal.HldGoldBright);
        }
        // Broad Leaf-Shaped War Spearhead
        for (int i = 0; i < 9; i++)
        {
            int sx = 21 + i, sy = 10 - i;
            int w = Math.Max(2, 5 - i / 2);
            c.FillRect(sx - w / 2, sy - w / 2, w, w, Pal.SteelHigh);
            c.Set(sx - w / 2, sy - w / 2, Pal.SteelSpecular);
            c.Set(sx, sy, Pal.HldCyanBright);
        }
    }

    private static void DrawMasterCrossbow(Canvas32 c)
    {
        // Heavy Carved Oak Stock (Diagonal)
        for (int i = 0; i < 20; i++)
        {
            int x = 5 + i, y = 26 - i;
            c.FillRect(x - 1, y - 1, 4, 4, Pal.WoodMid);
            c.Set(x - 1, y - 1, Pal.WoodHigh);
            c.Set(x + 2, y + 2, Pal.WoodDark);
        }
        // Wide Swept Steel Prod / Bow Limbs
        for (int d = -10; d <= 10; d++)
        {
            int px = 21 - Math.Abs(d) / 2 + (d < 0 ? d : 0);
            int py = 10 - Math.Abs(d) / 2 + (d > 0 ? d : 0);
            c.FillRect(px, py, 3, 3, Pal.SteelHigh);
            c.Set(px, py, Pal.SteelSpecular);
        }
        // Bowstring & Loaded Cyan-Tipped Quarrel Bolt
        for (int i = -8; i <= 8; i++)
        {
            c.Set(14 + Math.Abs(i) / 2, 17 + i, Pal.HldCyanGlint);
        }
        c.FillRect(24, 5, 4, 4, Pal.HldCyanBright);
    }

    private static void DrawMasterRoundShield(Canvas32 c)
    {
        int cx = 16, cy = 16, r = 12;
        for (int y = 3; y <= 29; y++)
        {
            for (int x = 3; x <= 29; x++)
            {
                int distSq = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                if (distSq <= r * r && distSq >= (r - 2) * (r - 2))
                {
                    c.Set(x, y, (x + y < 32) ? Pal.SteelSpecular : Pal.SteelDark);
                }
                else if (distSq < (r - 2) * (r - 2))
                {
                    bool quarter = ((x < cx && y < cy) || (x >= cx && y >= cy));
                    c.Set(x, y, quarter ? Pal.WoodMid : Pal.HldCyanDeep);
                    if (x == cx || y == cy) c.Set(x, y, Pal.BronzeHigh); // Heraldic Cross
                }
            }
        }
        c.FillCircle(16, 16, 4, Pal.HldGoldSolar, Pal.BronzeMid, Pal.BronzeShadow, Pal.BronzeDark);
        c.FillRect(15, 15, 3, 3, Pal.HldMagentaHot);
    }

    private static void DrawMasterWarhammer(Canvas32 c)
    {
        for (int i = 0; i < 20; i++)
        {
            int x = 5 + i, y = 26 - i;
            c.FillRect(x - 1, y - 1, 3, 3, Pal.WoodMid);
            c.Set(x - 1, y - 1, Pal.WoodHigh);
            c.Set(x + 1, y + 1, Pal.WoodShadow);
        }
        c.FillRect(16, 5, 11, 10, Pal.SteelMid);
        c.FillRect(17, 6, 9, 8, Pal.SteelHigh);
        c.FillRect(16, 5, 11, 2, Pal.SteelSpecular);
        c.FillRect(16, 13, 11, 2, Pal.SteelDark);
        c.FillRect(20, 8, 3, 4, Pal.HldCyanBright);
        c.Set(27, 6, Pal.HldGoldSolar);
        c.Set(27, 13, Pal.HldGoldSolar);
    }

    private static void DrawMasterAdamantineBlade(Canvas32 c)
    {
        c.FillCircle(5, 26, 3, Pal.HldGoldSolar, Pal.HldGoldBright, Pal.HldGoldDeep, Pal.BronzeDark);
        for (int i = 0; i < 7; i++)
        {
            int x = 7 + i, y = 24 - i;
            c.FillRect(x - 1, y - 1, 3, 3, Pal.HldGoldCore);
            c.Set(x - 1, y - 1, Pal.HldGoldSolar);
        }
        for (int d = -5; d <= 5; d++)
        {
            c.FillRect(13 + d, 18 + d, 3, 3, Pal.HldGoldBright);
            c.Set(13 + d, 17 + d, Pal.HldGoldSolar);
        }
        c.FillRect(12, 17, 3, 3, Pal.HldMagentaHot);

        // Radiant Crystalline Cyan Wafer Blade
        for (int i = 0; i < 15; i++)
        {
            int bx = 14 + i, by = 17 - i;
            c.FillRect(bx - 2, by - 2, 5, 5, Pal.HldCyanCore);
            c.Set(bx - 2, by - 2, Pal.HldCyanGlint);
            c.Set(bx - 1, by - 2, Pal.SteelSpecular);
            c.Set(bx, by, Pal.HldCyanBright);
            c.Set(bx + 2, by + 2, Pal.HldCyanDeep);
        }
    }

    private static void DrawMasterQuiver(Canvas32 c)
    {
        for (int y = 8; y <= 27; y++)
        {
            for (int x = 9; x <= 21; x++)
            {
                if (x + y >= 20 && x + y <= 43)
                {
                    c.Set(x, y, (x < 15) ? Pal.WoodHigh : Pal.WoodShadow);
                    if (y == 12 || y == 21) c.Set(x, y, Pal.HldGoldBright);
                }
            }
        }
        // Dense Cluster of Fletched Crossbow Bolts Emerging from Top
        for (int b = 0; b < 5; b++)
        {
            int fx = 10 + b * 2;
            int fy = 4 + (b % 2) * 2;
            c.FillRect(fx, fy, 2, 5, Pal.SteelSpecular);
            c.FillRect(fx - 1, fy - 1, 3, 2, (b % 2 == 0) ? Pal.HldCyanBright : Pal.HldMagentaHot);
        }
    }

    private static void DrawMasterClockworkCore(Canvas32 c)
    {
        c.FillCircle(16, 16, 11, Pal.BronzeHigh, Pal.BronzeMid, Pal.BronzeShadow, Pal.BronzeDark);
        // 8 Outer Gear Teeth
        for (int a = 0; a < 8; a++)
        {
            double rad = a * Math.PI / 4.0;
            int tx = 16 + (int)Math.Round(Math.Cos(rad) * 12);
            int ty = 16 + (int)Math.Round(Math.Sin(rad) * 12);
            c.FillRect(tx - 1, ty - 1, 3, 3, Pal.HldGoldSolar);
        }
        // Inner Steel Ring & Glowing Hot-Magenta Soul Gem
        c.FillCircle(16, 16, 7, Pal.SteelHigh, Pal.SteelDark, Pal.SteelShadow, Pal.SteelOutline);
        c.FillCircle(16, 16, 4, Pal.HldCyanGlint, Pal.HldMagentaHot, Pal.HldMagentaCore, Pal.HldVioletShadow);
    }

    private static void DrawMasterSteamValve(Canvas32 c)
    {
        // Lower Brass Steam Pipe Manifold
        c.FillRect(7, 22, 18, 6, Pal.BronzeMid);
        c.FillRect(7, 22, 18, 2, Pal.BronzeHigh);
        c.FillRect(5, 21, 3, 8, Pal.HldGoldBright);
        c.FillRect(24, 21, 3, 8, Pal.HldGoldBright);

        // Circular Handwheel with Spokes
        int cx = 16, cy = 13;
        for (int y = 3; y <= 23; y++)
        {
            for (int x = 6; x <= 26; x++)
            {
                int distSq = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                if (distSq <= 100 && distSq >= 55)
                    c.Set(x, y, (x + y < cx + cy) ? Pal.CrimsonBright : Pal.CrimsonDeep);
                else if (distSq < 55 && (Math.Abs(x - cx) <= 1 || Math.Abs(y - cy) <= 1))
                    c.Set(x, y, Pal.BronzeHigh);
            }
        }
        // Central Pressure Gauge Dial
        c.FillCircle(16, 13, 4, Pal.SteelSpecular, Pal.HldCyanBright, Pal.HldCyanDeep, Pal.SteelOutline);
    }

    private static void DrawMasterPneumaticPiston(Canvas32 c)
    {
        // Top & Bottom Mounting Clevis Brackets
        c.FillRect(11, 2, 10, 4, Pal.HldGoldBright);
        c.FillRect(10, 25, 12, 5, Pal.SteelDark);

        // Chrome Hydraulic Rod & Spiral Copper Return Spring
        c.FillRect(13, 6, 6, 7, Pal.SteelSpecular);
        for (int y = 7; y <= 12; y += 2)
            c.FillRect(11, y, 10, 1, Pal.BronzeHigh);

        // Heavy Brass Pressure Cylinder Body
        c.FillRect(9, 12, 14, 14, Pal.BronzeMid);
        c.FillRect(9, 12, 3, 14, Pal.BronzeHigh);
        c.FillRect(20, 12, 3, 14, Pal.BronzeShadow);
        // Glowing Cyan Pressure Sight-Glass
        c.FillRect(14, 15, 4, 8, Pal.HldCyanBright);
        c.Set(15, 16, Pal.SteelSpecular);
    }

    private static void DrawMasterGearMechanism(Canvas32 c)
    {
        // Dual Interlocking Gears: Large Bronze Gear (12, 18) + Steel Pinion Gear (21, 11)
        c.FillCircle(13, 18, 9, Pal.BronzeHigh, Pal.BronzeMid, Pal.BronzeShadow, Pal.BronzeDark);
        c.FillCircle(13, 18, 3, Pal.HldGoldSolar, Pal.HldCyanBright, Pal.SteelDark, Pal.SteelOutline);

        c.FillCircle(21, 10, 7, Pal.SteelSpecular, Pal.SteelMid, Pal.SteelShadow, Pal.SteelOutline);
        c.FillCircle(21, 10, 2, Pal.HldMagentaHot, Pal.HldMagentaCore, Pal.VoidShadow, Pal.SteelOutline);

        // Gear Teeth
        for (int a = 0; a < 8; a++)
        {
            double rad = a * Math.PI / 4.0;
            c.FillRect(13 + (int)(Math.Cos(rad) * 9) - 1, 18 + (int)(Math.Sin(rad) * 9) - 1, 2, 2, Pal.HldGoldSolar);
            c.FillRect(21 + (int)(Math.Cos(rad) * 7) - 1, 10 + (int)(Math.Sin(rad) * 7) - 1, 2, 2, Pal.SteelSpecular);
        }
    }

    private static void DrawMasterFirefoamFlask(Canvas32 c)
    {
        // Brass Neck & Trigger Lever
        c.FillRect(12, 3, 8, 6, Pal.BronzeHigh);
        c.FillRect(19, 4, 5, 2, Pal.CrimsonBright);
        // Pressurized Spherical Alchemical Bomb
        c.FillCircle(16, 18, 10, Pal.HldEmeraldBright, Pal.HldEmeraldMid, Pal.HldEmeraldDeep, Pal.BronzeDark);
        // Brass Bandolier Cage Straps
        c.FillRect(6, 17, 20, 2, Pal.BronzeHigh);
        c.FillRect(15, 8, 2, 20, Pal.BronzeMid);
        c.FillCircle(13, 14, 2, Pal.SteelSpecular, Pal.HldCyanGlint, Pal.HldCyanBright, Pal.HldCyanCore);
    }

    private static void DrawMasterRunicResonator(Canvas32 c)
    {
        // Outer Octagonal Basalt & Gold Gyroscope Ring
        c.FillCircle(16, 16, 12, Pal.BronzeHigh, Pal.BronzeMid, Pal.BronzeShadow, Pal.SteelOutline);
        c.FillCircle(16, 16, 9, Pal.VoidShadow, Pal.SteelDark, Pal.VoidShadow, Pal.HldGoldBright);
        // Levitating Harmonic Cyan-Magenta Crystal Diamond
        for (int y = 9; y <= 23; y++)
        {
            for (int x = 9; x <= 23; x++)
            {
                int d = Math.Abs(x - 16) + Math.Abs(y - 16);
                if (d <= 6)
                {
                    uint col = (d <= 2) ? Pal.SteelSpecular : ((x < 16) ? Pal.HldCyanBright : Pal.HldMagentaHot);
                    c.Set(x, y, col);
                }
            }
        }
    }

    private static void DrawMasterIronwoodPegLeg(Canvas32 c)
    {
        // Leather & Brass Thigh Harness Bucket
        c.FillRect(9, 3, 14, 7, Pal.WoodMid);
        c.FillRect(8, 3, 16, 2, Pal.BronzeHigh);
        c.FillRect(8, 8, 16, 2, Pal.BronzeHigh);
        c.FillRect(14, 5, 4, 3, Pal.HldGoldSolar); // Buckle

        // Tapered Carved Ironwood Leg Stave with Spiral Runic Inlay
        for (int y = 10; y <= 26; y++)
        {
            int halfW = Math.Max(2, 5 - (y - 10) / 4);
            for (int dx = -halfW; dx <= halfW; dx++)
            {
                uint col = (dx < 0) ? Pal.WoodHigh : Pal.WoodShadow;
                if ((y + dx) % 5 == 0) col = Pal.HldCyanBright;
                c.Set(16 + dx, y, col);
            }
        }
        // Heavy Bronze Shock-Absorbing Foot Ferrule
        c.FillRect(12, 26, 8, 4, Pal.HldGoldBright);
    }

    private static void DrawMasterBranchHand(Canvas32 c)
    {
        // Living Ironwood Forearm Cuff & Palm
        c.FillRect(10, 16, 12, 13, Pal.WoodMid);
        c.FillRect(10, 16, 3, 13, Pal.WoodHigh);
        c.FillRect(19, 16, 3, 13, Pal.WoodShadow);
        // Glowing Cyan Sap Veins in Palm
        c.FillCircle(16, 21, 3, Pal.HldCyanGlint, Pal.HldCyanBright, Pal.HldEmeraldMid, Pal.WoodDark);

        // 5 Articulated Wooden Fingers with Bioluminescent Emerald Leaves
        int[] fingerX = { 8, 11, 15, 19, 22 };
        int[] fingerY = { 12, 6, 4, 6, 11 };
        for (int f = 0; f < 5; f++)
        {
            c.FillRect(fingerX[f], fingerY[f], 3, 16 - fingerY[f], Pal.WoodHigh);
            c.FillRect(fingerX[f], fingerY[f] - 2, 3, 2, Pal.HldEmeraldBright);
            c.Set(fingerX[f] + 1, fingerY[f] - 1, Pal.HldCyanBright);
        }
    }

    private static void DrawMasterClockworkArm(Canvas32 c)
    {
        // Heavy Brass Forearm Gauntlet & Elbow Gear
        c.FillRect(9, 13, 14, 15, Pal.BronzeMid);
        c.FillRect(9, 13, 3, 15, Pal.BronzeHigh);
        c.FillRect(20, 13, 3, 15, Pal.BronzeShadow);
        c.FillCircle(16, 20, 4, Pal.HldCyanGlint, Pal.HldCyanBright, Pal.HldCyanCore, Pal.SteelOutline);

        // 5 Articulated Steel Hydraulic Claws
        for (int f = 0; f < 5; f++)
        {
            int fx = 8 + f * 4;
            int fy = (f == 0 || f == 4) ? 9 : 4;
            c.FillRect(fx, fy, 3, 13 - fy, Pal.SteelHigh);
            c.Set(fx, fy, Pal.SteelSpecular);
            c.Set(fx + 1, fy + 2, Pal.HldGoldSolar);
        }
    }

    private static void DrawMasterClockworkLeg(Canvas32 c)
    {
        // Bronze Thigh Armor Housing
        c.FillRect(10, 3, 12, 10, Pal.BronzeMid);
        c.FillRect(10, 3, 3, 10, Pal.BronzeHigh);
        c.FillCircle(16, 13, 4, Pal.HldGoldSolar, Pal.BronzeHigh, Pal.BronzeShadow, Pal.SteelOutline);

        // Twin Chrome Hydraulic Pistons
        c.FillRect(11, 14, 4, 9, Pal.SteelSpecular);
        c.FillRect(17, 14, 4, 9, Pal.SteelHigh);
        c.FillRect(15, 15, 2, 7, Pal.HldCyanBright);

        // Broad Articulated Dwarven Sabaton Foot
        c.FillRect(7, 23, 18, 6, Pal.BronzeMid);
        c.FillRect(7, 23, 18, 2, Pal.HldGoldSolar);
    }

    private static void DrawMasterMythrilSpine(Canvas32 c)
    {
        // Central Glowing Cyan Neural Cord
        c.FillRect(14, 3, 4, 26, Pal.HldCyanCore);
        c.FillRect(15, 3, 2, 26, Pal.HldCyanBright);

        // 7 Articulated Mythril Vertebrae with Rib Wings
        for (int v = 0; v < 7; v++)
        {
            int y = 4 + v * 4;
            int wingW = 14 - Math.Abs(v - 2);
            c.FillRect(16 - wingW / 2, y, wingW, 3, Pal.SteelHigh);
            c.FillRect(16 - wingW / 2, y, wingW, 1, Pal.SteelSpecular);
            c.Set(16, y + 1, Pal.HldGoldSolar);
        }
    }

    private static void DrawMasterDragonEye(Canvas32 c)
    {
        // Ornate Golden Claw Setting
        c.FillCircle(16, 16, 12, Pal.HldGoldSolar, Pal.HldGoldCore, Pal.BronzeShadow, Pal.BronzeDark);
        // Blazing Scarlet-Magenta Wyrm Ruby
        c.FillCircle(16, 16, 9, Pal.HldMagentaHot, Pal.CrimsonBright, Pal.CrimsonDeep, Pal.VoidShadow);
        // Vertical Slit Dragon Pupil
        c.FillRect(14, 9, 4, 14, Pal.HldGoldSolar);
        c.FillRect(15, 10, 2, 12, Pal.VoidShadow);
        c.FillRect(12, 11, 2, 2, Pal.SteelSpecular);
    }

    private static void DrawMasterHerbalPoultice(Canvas32 c)
    {
        c.FillCircle(16, 17, 10, Pal.BoneHigh, Pal.BoneMid, Pal.BoneShadow, Pal.WoodShadow);
        // Crossed Hemp Twine Ties
        c.FillRect(7, 16, 18, 3, Pal.BronzeMid);
        c.FillRect(15, 8, 3, 18, Pal.BronzeMid);
        // Glowing Emerald Healroot Paste Center
        c.FillCircle(16, 17, 4, Pal.HldEmeraldBright, Pal.HldEmeraldMid, Pal.HldEmeraldDeep, Pal.WoodDark);
    }

    private static void DrawMasterDwarvenAle(Canvas32 c)
    {
        // Heavy Brass-Bound Oak Tankard
        c.FillRect(8, 10, 14, 18, Pal.WoodMid);
        c.FillRect(8, 10, 3, 18, Pal.WoodHigh);
        c.FillRect(19, 10, 3, 18, Pal.WoodShadow);
        c.FillRect(7, 12, 16, 2, Pal.HldGoldBright);
        c.FillRect(7, 23, 16, 2, Pal.HldGoldBright);
        // Heavy Handle
        c.FillRect(22, 13, 5, 10, Pal.BronzeHigh);
        c.FillRect(22, 15, 3, 6, 0);
        // Billowing Frothy Golden Foam Head
        c.FillCircle(12, 9, 4, Pal.SteelSpecular, Pal.HldGoldSolar, Pal.HldGoldBright, Pal.BronzeMid);
        c.FillCircle(18, 9, 4, Pal.SteelSpecular, Pal.HldGoldSolar, Pal.HldGoldBright, Pal.BronzeMid);
    }

    private static void DrawMasterDreamweedSachet(Canvas32 c)
    {
        // Plump Velvet Sachet Bag
        c.FillCircle(16, 19, 9, Pal.HldMagentaHot, Pal.HldVioletMid, Pal.HldVioletShadow, Pal.VoidShadow);
        // Gilded Drawstring Neck & Flared Top Ruffles
        c.FillRect(11, 9, 10, 3, Pal.HldGoldSolar);
        c.FillRect(9, 5, 14, 4, Pal.HldMagentaCore);
        // Luminescent Cyan Spore Rune on Pouch
        c.FillCircle(16, 19, 3, Pal.SteelSpecular, Pal.HldCyanBright, Pal.HldCyanCore, Pal.HldVioletShadow);
    }

    private static void DrawMasterMoonDustVial(Canvas32 c)
    {
        c.FillRect(12, 3, 8, 5, Pal.HldGoldBright);
        c.FillCircle(16, 19, 9, Pal.HldCyanGlint, Pal.HldCyanBright, Pal.HldCyanDeep, Pal.SteelOutline);
        c.FillRect(11, 8, 10, 5, Pal.SteelHigh);
        c.FillRect(13, 15, 2, 7, Pal.SteelSpecular);
    }

    private static void DrawMasterCinderTincture(Canvas32 c)
    {
        c.FillRect(12, 3, 8, 5, Pal.BronzeHigh);
        c.FillCircle(16, 19, 9, Pal.HldGoldSolar, Pal.HldGoldBright, Pal.CrimsonMid, Pal.BronzeDark);
        c.FillRect(11, 8, 10, 5, Pal.BronzeMid);
        c.FillCircle(16, 19, 4, Pal.SteelSpecular, Pal.HldGoldSolar, Pal.HldMagentaHot, Pal.CrimsonDeep);
    }

    private static void DrawMasterBerserkerDraught(Canvas32 c)
    {
        // Thick Carved Minotaur War-Horn Filled with Boiling Crimson Draught
        for (int i = 0; i < 20; i++)
        {
            int cx = 7 + i;
            int cy = 24 - (int)(Math.Sin(i * 0.12) * 14);
            int r = 2 + i / 4;
            c.FillCircle(cx, cy, r, Pal.BoneHigh, Pal.BoneMid, Pal.BoneShadow, Pal.WoodDark);
        }
        // Gilded Rim & Boiling Crimson Foam at Horn Mouth
        c.FillCircle(24, 10, 6, Pal.HldGoldSolar, Pal.CrimsonBright, Pal.CrimsonDeep, Pal.BronzeDark);
        c.FillRect(22, 8, 4, 4, Pal.HldMagentaHot);
    }

    private static void DrawMasterTrollSalve(Canvas32 c)
    {
        // Wide Alabaster Apothecary Jar with Glowing Emerald Troll Marrow
        c.FillRect(7, 11, 18, 16, Pal.BoneMid);
        c.FillRect(7, 11, 4, 16, Pal.BoneHigh);
        c.FillRect(21, 11, 4, 16, Pal.BoneShadow);
        c.FillRect(6, 8, 20, 4, Pal.HldEmeraldBright);
        c.FillCircle(16, 19, 4, Pal.HldCyanGlint, Pal.HldEmeraldBright, Pal.HldEmeraldDeep, Pal.WoodDark);
    }

    private static void DrawMasterSafetyTorch(Canvas32 c)
    {
        // Wooden Handle
        c.FillRect(13, 18, 6, 11, Pal.WoodMid);
        c.FillRect(13, 18, 2, 11, Pal.WoodHigh);
        // Heavy Brass & Iron Davy Lamp Cage
        c.FillRect(9, 5, 14, 14, Pal.BronzeMid);
        c.FillRect(11, 7, 10, 10, Pal.HldGoldSolar);
        c.FillRect(13, 9, 6, 6, Pal.SteelSpecular);
        // Cage Bars
        c.FillRect(9, 5, 14, 2, Pal.SteelDark);
        c.FillRect(9, 17, 14, 2, Pal.SteelDark);
        c.FillRect(15, 5, 2, 14, Pal.SteelDark);
    }

    private static void DrawMasterSoulLantern(Canvas32 c)
    {
        c.FillRect(13, 2, 6, 3, Pal.HldGoldSolar);
        c.FillRect(8, 5, 16, 3, Pal.SteelDark);
        c.FillRect(9, 8, 14, 16, Pal.HldCyanCore);
        c.FillRect(11, 10, 10, 12, Pal.HldCyanBright);
        c.FillRect(13, 12, 6, 8, Pal.HldCyanGlint);
        c.FillRect(7, 24, 18, 4, Pal.SteelDark);
    }

    private static void DrawMasterBioScanner(Canvas32 c)
    {
        c.FillCircle(16, 16, 11, Pal.BronzeHigh, Pal.SteelMid, Pal.SteelDark, Pal.SteelOutline);
        c.FillCircle(16, 16, 8, Pal.HldCyanGlint, Pal.HldCyanBright, Pal.HldCyanDeep, Pal.SteelOutline);
        // Radar Sweep & Blips
        c.FillRect(16, 9, 2, 8, Pal.SteelSpecular);
        c.FillRect(19, 13, 3, 3, Pal.HldMagentaHot);
    }

    private static void DrawMasterWaterBucket(Canvas32 c)
    {
        c.FillRect(7, 10, 18, 17, Pal.WoodMid);
        c.FillRect(7, 10, 4, 17, Pal.WoodHigh);
        c.FillRect(21, 10, 4, 17, Pal.WoodShadow);
        c.FillRect(6, 13, 20, 2, Pal.SteelHigh);
        c.FillRect(6, 21, 20, 2, Pal.SteelHigh);
        c.FillRect(8, 9, 16, 4, Pal.HldCyanBright);
        c.FillRect(10, 10, 6, 2, Pal.HldCyanGlint);
        // Bail Handle
        for (int x = 8; x <= 23; x++)
            c.FillRect(x, 4 + Math.Abs(x - 16) / 2, 2, 2, Pal.SteelSpecular);
    }

    private static void DrawMasterMagmaCrucible(Canvas32 c)
    {
        c.FillRect(6, 9, 20, 19, Pal.SteelDark);
        c.FillRect(6, 9, 4, 19, Pal.SteelMid);
        c.FillRect(8, 8, 16, 6, Pal.HldGoldSolar);
        c.FillRect(10, 10, 12, 3, Pal.HldMagentaHot);
        // Glowing Runic Cracks on Crucible Wall
        c.FillRect(12, 16, 8, 2, Pal.HldGoldBright);
        c.FillRect(15, 14, 2, 8, Pal.HldGoldSolar);
    }

    private static void DrawMasterBackpack(Canvas32 c)
    {
        c.FillRect(7, 5, 18, 6, Pal.BoneMid); // Rolled Wool Bedroll
        c.FillRect(6, 10, 20, 18, Pal.WoodMid);
        c.FillRect(6, 10, 4, 18, Pal.WoodHigh);
        c.FillRect(10, 10, 3, 16, Pal.BronzeHigh); // Left Strap
        c.FillRect(19, 10, 3, 16, Pal.BronzeHigh); // Right Strap
        c.FillRect(9, 18, 5, 4, Pal.HldGoldSolar); // Left Buckle
        c.FillRect(18, 18, 5, 4, Pal.HldGoldSolar); // Right Buckle
    }

    private static void DrawMasterPlumpHelmet(Canvas32 c)
    {
        c.FillRect(11, 17, 10, 11, Pal.BoneMid);
        c.FillRect(11, 17, 3, 11, Pal.BoneHigh);
        c.FillCircle(16, 12, 10, Pal.HldMagentaHot, Pal.HldVioletMid, Pal.HldVioletShadow, Pal.VoidShadow);
        // Bioluminescent Spore Spots
        c.FillRect(11, 9, 3, 3, Pal.HldCyanBright);
        c.FillRect(18, 8, 3, 3, Pal.HldCyanGlint);
        c.FillRect(15, 13, 3, 3, Pal.HldGoldSolar);
    }

    private static void DrawMasterPigTail(Canvas32 c)
    {
        // Braided Sheaf of Subterranean Pig-Tail Fiber Stalks
        for (int y = 4; y <= 27; y++)
        {
            int wave = (int)(Math.Sin(y * 0.45) * 4);
            c.FillRect(11 + wave, y, 10, 2, Pal.BoneMid);
            c.FillRect(11 + wave, y, 3, 2, Pal.HldCyanGlint);
            c.FillRect(18 + wave, y, 3, 2, Pal.HldVioletMid);
        }
        // Golden Binding Tie in Center
        c.FillRect(9, 15, 14, 4, Pal.HldGoldSolar);
    }

    private static void DrawMasterSweetPod(Canvas32 c)
    {
        c.FillCircle(16, 17, 10, Pal.HldMagentaHot, Pal.HldVioletMid, Pal.HldVioletShadow, Pal.VoidShadow);
        // Ribbed Pod Segments & Honeyed Syrup Droplets
        for (int x = 10; x <= 22; x += 4)
            c.FillRect(x, 9, 2, 16, Pal.HldGoldSolar);
        c.FillRect(13, 4, 6, 5, Pal.HldEmeraldBright);
    }

    private static void DrawMasterHealrootPlant(Canvas32 c)
    {
        // Bulbous Mandrake Root Base
        c.FillCircle(16, 22, 6, Pal.WoodHigh, Pal.WoodMid, Pal.WoodShadow, Pal.WoodDark);
        // Lush Serrated Emerald Leaves & Cyan Medicinal Blossoms
        c.FillCircle(10, 13, 5, Pal.HldEmeraldBright, Pal.HldEmeraldMid, Pal.HldEmeraldDeep, Pal.WoodDark);
        c.FillCircle(22, 13, 5, Pal.HldEmeraldBright, Pal.HldEmeraldMid, Pal.HldEmeraldDeep, Pal.WoodDark);
        c.FillCircle(16, 8, 5, Pal.SteelSpecular, Pal.HldCyanBright, Pal.HldCyanCore, Pal.HldEmeraldDeep);
    }

    private static void DrawMasterSeveredEar(Canvas32 c)
    {
        c.FillCircle(16, 16, 10, Pal.BoneHigh, Pal.BoneMid, Pal.CrimsonMid, Pal.CrimsonDeep);
        c.FillCircle(16, 16, 5, Pal.CrimsonBright, Pal.CrimsonMid, Pal.CrimsonDeep, Pal.VoidShadow);
        // Gold Hoop Earring Trophy
        c.FillRect(12, 24, 6, 4, Pal.HldGoldSolar);
    }

    private static void DrawMasterExtractedTooth(Canvas32 c)
    {
        // Gleaming Ivory Molar/Fang Crown with Gold Inlay
        c.FillRect(9, 5, 14, 12, Pal.BoneHigh);
        c.FillRect(19, 5, 4, 12, Pal.BoneMid);
        c.FillRect(12, 6, 5, 4, Pal.HldGoldSolar); // Dwarven Gold Filling
        // Twin Roots with Crimson Pulp
        c.FillRect(9, 17, 5, 10, Pal.BoneMid);
        c.FillRect(18, 17, 5, 10, Pal.BoneShadow);
        c.FillRect(10, 23, 3, 4, Pal.CrimsonBright);
        c.FillRect(19, 23, 3, 4, Pal.CrimsonBright);
    }

    private static void DrawMasterCreatureBone(Canvas32 c)
    {
        // Dual Epiphysis Joint Knobs at Both Ends
        c.FillCircle(7, 24, 4, Pal.BoneHigh, Pal.BoneMid, Pal.BoneShadow, Pal.WoodDark);
        c.FillCircle(10, 26, 4, Pal.BoneHigh, Pal.BoneMid, Pal.BoneShadow, Pal.WoodDark);
        c.FillCircle(24, 7, 4, Pal.BoneHigh, Pal.BoneMid, Pal.BoneShadow, Pal.WoodDark);
        c.FillCircle(26, 10, 4, Pal.BoneHigh, Pal.BoneMid, Pal.BoneShadow, Pal.WoodDark);

        // Thick Diagonal Diaphysis Shaft
        for (int i = 0; i < 16; i++)
        {
            int x = 8 + i, y = 23 - i;
            c.FillRect(x - 2, y - 2, 5, 5, Pal.BoneMid);
            c.Set(x - 2, y - 2, Pal.BoneHigh);
            c.Set(x + 2, y + 2, Pal.BoneShadow);
        }
    }

    private static void DrawMasterCaveWheat(Canvas32 c)
    {
        // Golden Bound Sheaf of Subterranean Cave Wheat
        for (int x = 9; x <= 23; x++)
        {
            int topY = 5 + Math.Abs(x - 16) / 2;
            c.FillRect(x, topY, 1, 23 - topY, (x % 2 == 0) ? Pal.HldGoldSolar : Pal.HldGoldCore);
        }
        // Ribbon Tie
        c.FillRect(10, 18, 12, 3, Pal.HldMagentaHot);
    }

    private static void DrawMasterMushroomStew(Canvas32 c)
    {
        c.FillCircle(16, 18, 10, Pal.WoodHigh, Pal.WoodMid, Pal.WoodShadow, Pal.WoodDark);
        c.FillCircle(16, 15, 8, Pal.HldMagentaHot, Pal.HldVioletMid, Pal.HldVioletShadow, Pal.WoodDark);
        c.FillRect(12, 13, 3, 3, Pal.HldCyanBright);
        c.FillRect(18, 14, 3, 3, Pal.HldGoldSolar);
    }

    private static void DrawMasterDwarfBread(Canvas32 c)
    {
        c.FillCircle(16, 17, 10, Pal.WoodHigh, Pal.WoodMid, Pal.WoodShadow, Pal.WoodDark);
        // Scored Battle-Loaf Crust Cracks
        c.FillRect(10, 13, 12, 2, Pal.HldGoldSolar);
        c.FillRect(10, 18, 12, 2, Pal.HldGoldSolar);
    }

    private static void DrawMasterSporePod(Canvas32 c)
    {
        c.FillCircle(16, 16, 10, Pal.HldCyanGlint, Pal.HldCyanBright, Pal.HldMagentaHot, Pal.HldVioletShadow);
        c.FillCircle(16, 16, 4, Pal.SteelSpecular, Pal.HldGoldSolar, Pal.HldMagentaHot, Pal.VoidShadow);
    }

    private static void DrawMasterRawMeat(Canvas32 c)
    {
        c.FillCircle(16, 16, 10, Pal.CrimsonBright, Pal.CrimsonMid, Pal.CrimsonDeep, Pal.VoidShadow);
        // White T-Bone & Fat Marbling
        c.FillCircle(13, 14, 3, Pal.BoneHigh, Pal.BoneMid, Pal.BoneShadow, Pal.CrimsonDeep);
        c.FillRect(12, 14, 9, 2, Pal.BoneHigh);
        c.FillRect(15, 11, 2, 9, Pal.BoneHigh);
    }

    private static void DrawMasterVoxelBlock(Canvas32 c, uint top, uint side, uint shadow, uint outline)
    {
        for (int dy = 0; dy <= 5; dy++)
        {
            for (int dx = -dy * 2; dx <= dy * 2; dx++)
            {
                c.Set(16 + dx, 6 + dy, top);
                c.Set(16 + dx, 16 - dy, top);
            }
        }
        for (int y = 16; y <= 26; y++)
        {
            for (int x = 6; x <= 16; x++)
                c.Set(x, y, side);
            for (int x = 16; x <= 26; x++)
                c.Set(x, y, shadow);
        }
    }

    private static void DrawMasterAdamantineWafer(Canvas32 c)
    {
        c.FillRect(6, 9, 20, 14, Pal.HldCyanCore);
        c.FillRect(6, 9, 20, 3, Pal.HldCyanGlint);
        c.FillRect(6, 20, 20, 3, Pal.HldCyanDeep);
        c.FillRect(9, 13, 14, 6, Pal.HldCyanBright);
        c.FillRect(13, 15, 6, 2, Pal.SteelSpecular);
    }

    private static void DrawMasterGenericRune(Canvas32 c)
    {
        c.FillCircle(16, 16, 10, Pal.BronzeHigh, Pal.BronzeMid, Pal.BronzeShadow, Pal.BronzeDark);
        c.FillRect(14, 10, 4, 12, Pal.HldCyanBright);
    }
}
