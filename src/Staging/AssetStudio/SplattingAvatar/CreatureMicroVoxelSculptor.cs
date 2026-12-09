using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Staging.AssetStudio.SplattingAvatar;

/// <summary>
/// Pure C# Micro-Voxel Creature & Humanoid Anatomical Sculptor.
/// Strictly enforces Law IV & Law X (Zero primitive BoxMesh mockups; authentic discrete micro-voxels
/// with hue-shifted HLD + BG2 color ramps and 3:1 edge-to-plane contrast).
/// Produces ToolMicroVoxel[] arrays consumable by both VoxelToolMeshBuilder and GaussianSplatAnchorTable.
/// </summary>
public static class CreatureMicroVoxelSculptor
{
    public enum HumanoidSpecies
    {
        Human = 0,
        HighElf = 1,
        Dwarf = 2,
        Goblin = 3
    }

    private static uint Pack(byte r, byte g, byte b, byte a = 255) =>
        ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b;

    /// <summary>
    /// Sculpts a complete multi-part micro-voxel humanoid specimen with continuous facial morph sliders
    /// (ear elongation, jaw width), species-specific armor/apparel, and 5-digit extremities.
    /// </summary>
    public static ToolMicroVoxel[] BuildHumanoidPhenotype(
        HumanoidSpecies species,
        float earElongation01 = 0.0f,
        float jawWidth01 = 0.0f)
    {
        var voxels = new List<ToolMicroVoxel>(512);
        const float s = 0.035f; // 35mm anatomical micro-voxel unit

        // Species Palettes (Law X Hue-Shifted Ramps)
        uint skinHigh, skinMid, skinShadow;
        uint tunicHigh, tunicMid, tunicShadow;
        uint accentGlow, hairCol;

        switch (species)
        {
            case HumanoidSpecies.HighElf:
                skinHigh   = Pack(252, 238, 225);
                skinMid    = Pack(232, 208, 192);
                skinShadow = Pack(178, 148, 138);
                tunicHigh  = Pack(45, 195, 225);
                tunicMid   = Pack(25, 135, 175);
                tunicShadow = Pack(15, 75, 110);
                accentGlow = Pack(0, 245, 255);
                hairCol    = Pack(255, 235, 140);
                break;
            case HumanoidSpecies.Dwarf:
                skinHigh   = Pack(225, 175, 140);
                skinMid    = Pack(190, 135, 100);
                skinShadow = Pack(135, 88, 65);
                tunicHigh  = Pack(195, 140, 70);
                tunicMid   = Pack(140, 90, 40);
                tunicShadow = Pack(80, 48, 22);
                accentGlow = Pack(255, 215, 0);
                hairCol    = Pack(185, 75, 30);
                break;
            case HumanoidSpecies.Goblin:
                skinHigh   = Pack(135, 205, 115);
                skinMid    = Pack(95, 160, 80);
                skinShadow = Pack(55, 100, 48);
                tunicHigh  = Pack(130, 85, 65);
                tunicMid   = Pack(85, 52, 38);
                tunicShadow = Pack(48, 28, 20);
                accentGlow = Pack(255, 0, 128);
                hairCol    = Pack(35, 30, 45);
                break;
            default: // Human
                skinHigh   = Pack(238, 202, 178);
                skinMid    = Pack(205, 165, 140);
                skinShadow = Pack(150, 112, 95);
                tunicHigh  = Pack(150, 170, 198);
                tunicMid   = Pack(98, 118, 148);
                tunicShadow = Pack(55, 68, 92);
                accentGlow = Pack(0, 245, 255);
                hairCol    = Pack(95, 62, 38);
                break;
        }

        uint bootCol = Pack(55, 38, 26);
        uint bootBuckle = Pack(245, 195, 100);
        uint trouserCol = Pack(45, 52, 68);
        uint steelHigh = Pack(215, 228, 242);
        uint steelMid = Pack(135, 152, 175);

        float heightScale = species == HumanoidSpecies.Dwarf ? 0.86f : (species == HumanoidSpecies.Goblin ? 0.82f : 1.0f);
        float widthScale = species == HumanoidSpecies.Dwarf ? 1.22f : 1.0f;

        // 1. Boots & Sabatons (Left & Right Legs, Y: 0..10 slices)
        for (int side = -1; side <= 1; side += 2)
        {
            float legX = side * 2.4f * s * widthScale;
            for (int y = 0; y < 11; y++)
            {
                float py = (y + 0.5f) * s * heightScale;
                bool isBoot = y < 4;
                uint col = isBoot ? bootCol : trouserCol;
                if (y == 3) col = bootBuckle;

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        voxels.Add(new ToolMicroVoxel(
                            new Vector3(legX + dx * s * 0.85f, py, dz * s * 0.85f),
                            new Vector3(s, s * heightScale, s),
                            col,
                            MaterialId.WoodOak
                        ));
                    }
                }
                // Boot toe cap (+Z)
                if (y <= 1)
                {
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(legX, py, 1.8f * s),
                        new Vector3(s * 2.2f, s * heightScale, s),
                        steelMid,
                        MaterialId.MetalSteel
                    ));
                }
            }
        }

        // 2. Belt & Torso Cuirass (Y: 11..22 slices)
        for (int y = 11; y <= 22; y++)
        {
            float py = (y + 0.5f) * s * heightScale;
            bool isBelt = (y == 11 || y == 12);
            for (int dx = -3; dx <= 3; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    uint col = isBelt ? bootCol : (dz > 0 ? tunicHigh : (dz < 0 ? tunicShadow : tunicMid));
                    if (isBelt && dx == 0 && dz == 1) col = bootBuckle;
                    if (!isBelt && dx == 0 && (y == 17 || y == 18) && dz == 1) col = accentGlow; // Heraldic Chest Rune

                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(dx * s * widthScale, py, dz * s),
                        new Vector3(s * widthScale, s * heightScale, s),
                        col,
                        MaterialId.MetalSteel
                    ));
                }
            }
        }

        // 3. Shoulder Pauldrons, Arms & 5-Digit Hands
        for (int side = -1; side <= 1; side += 2)
        {
            float armX = side * 4.6f * s * widthScale;
            // Pauldron at top of shoulder
            voxels.Add(new ToolMicroVoxel(
                new Vector3(armX, 21.5f * s * heightScale, 0),
                new Vector3(s * 2.4f, s * 2.2f, s * 2.6f),
                steelHigh,
                MaterialId.MetalSteel
            ));

            // Upper & Forearm
            for (int y = 12; y <= 20; y++)
            {
                float py = (y + 0.5f) * s * heightScale;
                uint col = (y >= 16) ? tunicMid : skinMid;
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(armX, py, 0),
                    new Vector3(s * 1.6f, s * heightScale, s * 1.6f),
                    col,
                    MaterialId.WoodOak
                ));
            }

            // 5-Digit Articulated Hand
            float handY = 11.2f * s * heightScale;
            for (int d = 0; d < 5; d++)
            {
                float dz = (d - 2) * s * 0.45f;
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(armX + side * s * 0.2f, handY, dz),
                    new Vector3(s * 0.55f, s * 1.1f, s * 0.38f),
                    skinHigh,
                    MaterialId.WoodOak
                ));
            }
        }

        // 4. Sculpted Head, Jaw, Eyes, Ears & Beard/Helm (Y: 23..30 slices)
        float headBaseY = 23.0f * s * heightScale;
        float jawSpread = 1.0f + jawWidth01 * 0.25f;

        for (int hy = 0; hy < 7; hy++)
        {
            float py = headBaseY + (hy + 0.5f) * s;
            float rowW = (hy <= 2) ? jawSpread : 1.0f;

            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    uint col = (hy >= 5) ? hairCol : (dz == 2 ? skinHigh : (dz == -2 ? skinShadow : skinMid));

                    // Glowing Eyes on front face (hy == 3, dz == 2, dx == ±1)
                    if (hy == 3 && dz == 2 && Math.Abs(dx) == 1)
                        col = accentGlow;

                    // Nose bridge (hy == 2..3, dz == 2, dx == 0)
                    if ((hy == 2 || hy == 3) && dz == 2 && dx == 0)
                    {
                        voxels.Add(new ToolMicroVoxel(
                            new Vector3(0, py, 2.6f * s),
                            new Vector3(s * 0.8f, s, s * 0.8f),
                            skinHigh,
                            MaterialId.WoodOak
                        ));
                    }

                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(dx * s * rowW, py, dz * s),
                        new Vector3(s * rowW, s, s),
                        col,
                        MaterialId.WoodOak
                    ));
                }
            }
        }

        // Sculpted Ears scaled by earElongation01
        float earLen = (1.5f + Math.Max(0f, earElongation01) * 2.5f) * s;
        for (int side = -1; side <= 1; side += 2)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(side * 3.1f * s, headBaseY + 3.5f * s, 0),
                new Vector3(earLen, s * 1.4f, s * 0.8f),
                skinHigh,
                MaterialId.WoodOak
            ));
        }

        // Dwarf Magnificent Braided Beard & Horned Khazalid Helm
        if (species == HumanoidSpecies.Dwarf)
        {
            for (int by = 0; by < 7; by++)
            {
                float py = headBaseY + (1.5f - by) * s;
                int bw = Math.Max(1, 2 - by / 3);
                for (int dx = -bw; dx <= bw; dx++)
                {
                    uint bCol = (by == 3 || by == 5) ? bootBuckle : hairCol;
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(dx * s * 0.9f, py, 2.5f * s),
                        new Vector3(s * 0.95f, s, s * 0.95f),
                        bCol,
                        MaterialId.WoodOak
                    ));
                }
            }
        }

        return voxels.ToArray();
    }

    /// <summary>
    /// Sculpts a detailed subterranean Troglodyte climber (Troglodytes subterraneus)
    /// with hunched dorsal ridges, 4-talon rock-climbing claws, and bioluminescent amber eyes.
    /// </summary>
    public static ToolMicroVoxel[] BuildSubterraneanTroglodyte()
    {
        var voxels = new List<ToolMicroVoxel>(420);
        const float s = 0.042f;

        uint hideHigh   = Pack(110, 155, 130);
        uint hideMid    = Pack(72, 110, 90);
        uint hideShadow = Pack(42, 68, 55);
        uint spineCol   = Pack(0, 235, 215);
        uint eyeGlow    = Pack(255, 220, 40);
        uint clawCol    = Pack(240, 235, 215);

        // 1. Digitigrade Hind Legs & Talons
        for (int side = -1; side <= 1; side += 2)
        {
            float lx = side * 3.0f * s;
            for (int y = 0; y < 8; y++)
            {
                float zOff = (y >= 3 && y <= 5) ? -0.8f * s : 0.4f * s;
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(lx, (y + 0.5f) * s, zOff),
                    new Vector3(s * 2.1f, s, s * 2.1f),
                    y < 3 ? hideShadow : hideMid,
                    MaterialId.WoodOak
                ));
            }
            // 3 Front Climbing Talons per foot
            for (int t = -1; t <= 1; t++)
            {
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(lx + t * s * 0.7f, 0.4f * s, 2.0f * s),
                    new Vector3(s * 0.5f, s * 0.7f, s * 1.4f),
                    clawCol,
                    MaterialId.RockGranite
                ));
            }
        }

        // 2. Hunched Muscular Torso & Bioluminescent Dorsal Spine Crest
        for (int y = 7; y <= 17; y++)
        {
            float py = y * s;
            float zLean = (y - 7) * 0.22f * s;
            for (int dx = -3; dx <= 3; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    if (Math.Abs(dx) == 3 && Math.Abs(dz) == 2) continue;
                    uint col = (dz > 0) ? hideHigh : (dz < 0 ? hideShadow : hideMid);
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(dx * s, py, zLean + dz * s),
                        new Vector3(s, s, s),
                        col,
                        MaterialId.WoodOak
                    ));
                }
            }
            // Dorsal Spine Ridge (-Z)
            if (y % 2 == 0)
            {
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(0, py, zLean - 2.8f * s),
                    new Vector3(s * 0.8f, s * 1.3f, s * 1.2f),
                    spineCol,
                    MaterialId.GemSapphire
                ));
            }
        }

        // 3. Long Muscular Rock-Climbing Forearms & Hooked Claws
        for (int side = -1; side <= 1; side += 2)
        {
            float ax = side * 4.5f * s;
            for (int ay = 5; ay <= 16; ay++)
            {
                float az = 1.5f * s + (16 - ay) * 0.15f * s;
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(ax, ay * s, az),
                    new Vector3(s * 1.8f, s, s * 1.8f),
                    hideMid,
                    MaterialId.WoodOak
                ));
            }
            // 3 Hooked Climbing Claws per hand
            for (int c = -1; c <= 1; c++)
            {
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(ax + c * s * 0.65f, 4.2f * s, 3.6f * s),
                    new Vector3(s * 0.45f, s * 1.4f, s * 0.9f),
                    clawCol,
                    MaterialId.RockGranite
                ));
            }
        }

        // 4. Prognathic Cavern Skull, Bioluminescent Amber Eyes & Fangs
        float headY = 17.5f * s;
        float headZ = 3.2f * s;
        for (int hy = 0; hy < 5; hy++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    uint col = hideHigh;
                    if (hy == 2 && dz == 2 && Math.Abs(dx) == 1)
                        col = eyeGlow;

                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(dx * s, headY + hy * s, headZ + dz * s),
                        new Vector3(s, s, s),
                        col,
                        MaterialId.WoodOak
                    ));
                }
            }
        }
        // Lower Fangs
        voxels.Add(new ToolMicroVoxel(new Vector3(-1.2f * s, headY + 0.5f * s, headZ + 2.6f * s), new Vector3(s * 0.5f, s * 1.2f, s * 0.5f), clawCol, MaterialId.RockGranite));
        voxels.Add(new ToolMicroVoxel(new Vector3(1.2f * s, headY + 0.5f * s, headZ + 2.6f * s), new Vector3(s * 0.5f, s * 1.2f, s * 0.5f), clawCol, MaterialId.RockGranite));

        return voxels.ToArray();
    }

    /// <summary>
    /// Sculpts a detailed micro-voxel subterranean quadruped (Blind Cave Mole-Rat / Cavern Hound).
    /// </summary>
    public static ToolMicroVoxel[] BuildCavernQuadruped(bool isPredator = false)
    {
        var voxels = new List<ToolMicroVoxel>(320);
        const float s = 0.045f;

        uint bodyHigh   = isPredator ? Pack(215, 75, 55)  : Pack(185, 155, 130);
        uint bodyMid    = isPredator ? Pack(165, 45, 35)  : Pack(145, 115, 92);
        uint bodyShadow = isPredator ? Pack(105, 22, 18)  : Pack(95, 72, 55);
        uint eyeGlow    = isPredator ? Pack(255, 230, 50) : Pack(0, 245, 255);
        uint clawCol    = Pack(245, 240, 225);

        // 1. Contoured Ribcage & Spine (Z: -5..+5, Y: 4..8, X: -2..+2)
        for (int dz = -5; dz <= 5; dz++)
        {
            for (int dy = 4; dy <= 8; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    if (Math.Abs(dx) == 2 && (dy == 4 || dy == 8)) continue;
                    uint col = (dy == 8) ? bodyHigh : (dy == 4 ? bodyShadow : bodyMid);
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(dx * s, dy * s, dz * s),
                        new Vector3(s, s, s),
                        col,
                        MaterialId.WoodOak
                    ));
                }
            }
            if (dz % 2 == 0)
            {
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(0, 8.8f * s, dz * s),
                    new Vector3(s * 0.7f, s * 0.9f, s * 0.9f),
                    eyeGlow,
                    MaterialId.GemSapphire
                ));
            }
        }

        // 2. 4 Articulated Legs & Excavation Claws
        int[] legZ = { -4, 4 };
        for (int lz = 0; lz < 2; lz++)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                for (int y = 0; y <= 4; y++)
                {
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(side * 2.4f * s, (y + 0.5f) * s, legZ[lz] * s),
                        new Vector3(s * 1.4f, s, s * 1.4f),
                        y == 0 ? clawCol : bodyShadow,
                        MaterialId.WoodOak
                    ));
                }
            }
        }

        // 3. Sculpted Head, Snout & Bioluminescent Eyes (+Z)
        for (int dz = 6; dz <= 9; dz++)
        {
            int maxW = dz >= 8 ? 1 : 2;
            for (int dy = 5; dy <= 8; dy++)
            {
                for (int dx = -maxW; dx <= maxW; dx++)
                {
                    uint col = (dy == 7 && dz == 7 && Math.Abs(dx) == 2) ? eyeGlow : bodyHigh;
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(dx * s, dy * s, dz * s),
                        new Vector3(s, s, s),
                        col,
                        MaterialId.WoodOak
                    ));
                }
            }
        }

        // 4. Segmented Tail (-Z)
        for (int tz = 1; tz <= 5; tz++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, (6.5f + tz * 0.3f) * s, (-5 - tz) * s),
                new Vector3(s * 0.9f, s * 0.9f, s),
                tz == 5 ? eyeGlow : bodyMid,
                MaterialId.WoodOak
            ));
        }

        return voxels.ToArray();
    }

    /// <summary>
    /// Sculpts a contoured, hue-shifted discrete micro-voxel limb/segment for articulated
    /// creature animation rigs, eliminating primitive Godot BoxMesh placeholders (Law IV & Law X).
    /// </summary>
    public static ToolMicroVoxel[] BuildArticulatedLimb(
        float sizeX,
        float sizeY,
        float sizeZ,
        byte baseR,
        byte baseG,
        byte baseB,
        bool hasClawTip = false)
    {
        const float s = 0.055f;
        int nx = Math.Max(2, (int)Math.Round(sizeX / s));
        int ny = Math.Max(2, (int)Math.Round(sizeY / s));
        int nz = Math.Max(2, (int)Math.Round(sizeZ / s));

        uint colHigh   = Pack((byte)Math.Min(255, baseR + 36), (byte)Math.Min(255, baseG + 34), (byte)Math.Min(255, baseB + 28));
        uint colMid    = Pack(baseR, baseG, baseB);
        uint colShadow = Pack((byte)(baseR * 0.62f), (byte)(baseG * 0.60f), (byte)(baseB * 0.66f));
        uint colClaw   = Pack(238, 232, 210);

        var voxels = new List<ToolMicroVoxel>(nx * ny * nz);
        float stepX = sizeX / nx;
        float stepY = sizeY / ny;
        float stepZ = sizeZ / nz;

        for (int y = 0; y < ny; y++)
        {
            for (int z = 0; z < nz; z++)
            {
                for (int x = 0; x < nx; x++)
                {
                    bool isCornerEdge = (x == 0 || x == nx - 1) && (z == 0 || z == nz - 1) && nx >= 4 && nz >= 4;
                    if (isCornerEdge && (y == 0 || y == ny - 1))
                        continue; // Contoured bevel corner

                    float px = (x - (nx - 1) * 0.5f) * stepX;
                    float py = (y - (ny - 1) * 0.5f) * stepY;
                    float pz = (z - (nz - 1) * 0.5f) * stepZ;

                    uint col = colMid;
                    if (hasClawTip && y == 0 && z >= nz - 2)
                        col = colClaw;
                    else if (y >= ny - 2 || z >= nz - 1)
                        col = colHigh;
                    else if (y == 0 || z == 0)
                        col = colShadow;

                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(px, py, pz),
                        new Vector3(stepX, stepY, stepZ),
                        col,
                        MaterialId.WoodOak
                    ));
                }
            }
        }

        return voxels.ToArray();
    }

    /// <summary>
    /// Sculpts a Rain World style predatory cavern lizard (Green, Pink, or Red Apex).
    /// Features articulated armored head shield, dorsal spine crest, four sprawled clawed legs,
    /// and a segmented tapering whip-tail.
    /// </summary>
    public static ToolMicroVoxel[] BuildCavernLizard(CreatureSpeciesId species)
    {
        var voxels = new List<ToolMicroVoxel>(420);
        const float s = 0.040f; // 40mm micro-voxel unit

        uint headShield, bodyHigh, bodyMid, bodyShadow, throatHigh, eyeGlow, dorsalFrill, clawCol;
        clawCol = Pack(240, 235, 215);

        if (species == CreatureSpeciesId.RedLizardApex)
        {
            headShield  = Pack(220, 20, 30);
            bodyHigh    = Pack(255, 60, 40);
            bodyMid     = Pack(180, 25, 20);
            bodyShadow  = Pack(95, 12, 10);
            throatHigh  = Pack(255, 140, 50);
            eyeGlow     = Pack(255, 235, 0);
            dorsalFrill = Pack(255, 215, 0);
        }
        else if (species == CreatureSpeciesId.PinkLizard)
        {
            headShield  = Pack(225, 65, 175);
            bodyHigh    = Pack(245, 115, 205);
            bodyMid     = Pack(175, 45, 135);
            bodyShadow  = Pack(95, 20, 75);
            throatHigh  = Pack(255, 185, 225);
            eyeGlow     = Pack(0, 255, 240);
            dorsalFrill = Pack(255, 0, 165);
        }
        else if (species == CreatureSpeciesId.WhiteLizard)
        {
            // Neutral pale-white ramp so AlbedoColor tints cleanly to sampled terrain tint
            headShield  = Pack(248, 248, 250);
            bodyHigh    = Pack(252, 252, 255);
            bodyMid     = Pack(232, 232, 238);
            bodyShadow  = Pack(195, 198, 206);
            throatHigh  = Pack(245, 245, 248);
            eyeGlow     = Pack(210, 245, 255);
            dorsalFrill = Pack(240, 242, 248);
        }
        else if (species == CreatureSpeciesId.CyanLizard)
        {
            // Deep obsidian-slate body with bright electric cyan frills & bioluminescent vent nodes
            headShield  = Pack(24, 34, 48);
            bodyHigh    = Pack(36, 48, 66);
            bodyMid     = Pack(20, 28, 40);
            bodyShadow  = Pack(10, 14, 22);
            throatHigh  = Pack(0, 225, 255);
            eyeGlow     = Pack(120, 255, 255);
            dorsalFrill = Pack(0, 245, 255);
        }
        else // Green Lizard (Default terrestrial heavy)
        {
            headShield  = Pack(45, 175, 65);
            bodyHigh    = Pack(75, 215, 95);
            bodyMid     = Pack(35, 145, 50);
            bodyShadow  = Pack(18, 75, 28);
            throatHigh  = Pack(165, 235, 115);
            eyeGlow     = Pack(255, 215, 30);
            dorsalFrill = Pack(0, 255, 128);
        }

        // 1. Armored Spatulate Head & Frill (+Z)
        for (int dz = 6; dz <= 11; dz++)
        {
            int w = (dz <= 8) ? 3 : (12 - dz);
            for (int dx = -w; dx <= w; dx++)
            {
                for (int dy = 1; dy <= 4; dy++)
                {
                    if (Math.Abs(dx) == w && dy == 1) continue;
                    uint col = (dy >= 3) ? headShield : ((dy == 1) ? throatHigh : bodyMid);
                    // Glowing lateral eyes
                    if (dz == 8 && Math.Abs(dx) == 3 && dy == 3)
                        col = eyeGlow;

                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(dx * s, (dy + 0.5f) * s, dz * s),
                        new Vector3(s, s, s),
                        col,
                        MaterialId.RockGranite
                    ));
                }
            }
        }

        // 2. Muscular Low-Slung Torso & Segmented Back (Z: -6..+5)
        for (int dz = -6; dz <= 5; dz++)
        {
            for (int dy = 1; dy <= 5; dy++)
            {
                for (int dx = -3; dx <= 3; dx++)
                {
                    if (Math.Abs(dx) == 3 && (dy == 1 || dy == 5)) continue;
                    uint col = (dy == 5) ? bodyHigh : ((dy == 1) ? throatHigh : bodyMid);
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(dx * s, (dy + 0.5f) * s, dz * s),
                        new Vector3(s, s, s),
                        col,
                        MaterialId.WoodOak
                    ));
                }
            }
            // Dorsal Spines / Frills on top (dy = 6)
            if (dz % 2 == 0)
            {
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(0, 6.2f * s, dz * s),
                    new Vector3(s * 0.7f, s * 1.3f, s * 0.8f),
                    dorsalFrill,
                    MaterialId.GemEmerald
                ));
            }
        }

        // 3. Sprawled Quadruped Legs & Grasping Talons (Front: Z=3, Rear: Z=-4)
        int[] legPositionsZ = { 3, -4 };
        for (int l = 0; l < 2; l++)
        {
            int lz = legPositionsZ[l];
            for (int side = -1; side <= 1; side += 2)
            {
                // Thigh / upper joint extending outwards
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(side * 3.8f * s, 2.5f * s, lz * s),
                    new Vector3(s * 1.6f, s * 1.2f, s * 1.4f),
                    bodyHigh,
                    MaterialId.WoodOak
                ));
                // Knee & lower claw touching ground
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(side * 4.6f * s, 1.0f * s, lz * s),
                    new Vector3(s * 1.2f, s * 1.8f, s * 1.2f),
                    bodyMid,
                    MaterialId.WoodOak
                ));
                // 3 Sharp Ground Talons per foot
                for (int t = -1; t <= 1; t++)
                {
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(side * 4.6f * s + t * s * 0.5f, 0.4f * s, (lz + 1) * s),
                        new Vector3(s * 0.4f, s * 0.6f, s * 1.1f),
                        clawCol,
                        MaterialId.RockGranite
                    ));
                }
            }
        }

        // 4. Long Tapering Whip-Tail (-Z: -7..-16)
        for (int tz = -7; tz >= -16; tz--)
        {
            float taper = Math.Max(0.35f, 1.0f - (Math.Abs(tz) - 7) * 0.07f);
            float sW = s * taper;
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, (2.8f + (tz + 7) * 0.05f) * s, tz * s),
                new Vector3(sW * 2.2f, sW * 2.0f, s),
                (tz % 2 == 0) ? dorsalFrill : bodyMid,
                MaterialId.WoodOak
            ));
        }

        return voxels.ToArray();
    }

    /// <summary>
    /// Sculpts an agile winged cavern micro-organism (Batfly).
    /// Features central bioluminescent body, compound eyes, and translucent dual micro-voxel wings.
    /// </summary>
    public static ToolMicroVoxel[] BuildBatfly()
    {
        var voxels = new List<ToolMicroVoxel>(84);
        const float s = 0.025f; // 25mm miniature micro-voxel

        uint bodyDark   = Pack(28, 22, 35);
        uint bodyMid    = Pack(52, 44, 65);
        uint wingGlow   = Pack(80, 225, 245, 180);
        uint eyeRed     = Pack(255, 30, 45);
        uint abdomenLum = Pack(0, 255, 200);

        // 1. Central Body & Head
        for (int z = -2; z <= 2; z++)
        {
            for (int y = 0; y <= 2; y++)
            {
                for (int x = -1; x <= 1; x++)
                {
                    uint col = (z == 2 && y == 1 && Math.Abs(x) == 1) ? eyeRed :
                               (z == -2 && y == 1) ? abdomenLum :
                               (y == 2 ? bodyMid : bodyDark);
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(x * s, (y + 1) * s, z * s),
                        new Vector3(s, s, s),
                        col,
                        MaterialId.FloraSporeCap
                    ));
                }
            }
        }

        // 2. Articulated Thin Wings extending laterally
        for (int side = -1; side <= 1; side += 2)
        {
            for (int wx = 2; wx <= 5; wx++)
            {
                for (int wz = -1; wz <= 2; wz++)
                {
                    float wy = 2.4f * s + (wx - 2) * 0.25f * s;
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(side * wx * s, wy, wz * s),
                        new Vector3(s, s * 0.35f, s),
                        wingGlow,
                        MaterialId.GemCrystal
                    ));
                }
            }
        }

        // 3. Hanging Cling Claws (3 pairs for anchoring to cavern ceilings)
        uint clawColor = Pack(40, 42, 48);
        for (int side = -1; side <= 1; side += 2)
        {
            for (int pair = -1; pair <= 1; pair++)
            {
                voxels.Add(new ToolMicroVoxel(
                    new Vector3(side * 0.8f * s, 0.4f * s, pair * 0.9f * s),
                    new Vector3(s * 0.4f, s * 0.6f, s * 0.4f),
                    clawColor,
                    MaterialId.Bone
                ));
            }
        }

        // 4. Sensory Antennae (dual curved forward vibrissae)
        for (int side = -1; side <= 1; side += 2)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(side * 0.6f * s, 2.6f * s, 2.8f * s),
                new Vector3(s * 0.35f, s * 0.5f, s * 0.8f),
                wingGlow,
                MaterialId.GemCrystal
            ));
        }

        return voxels.ToArray();
    }

    /// <summary>
    /// Master Factory: Resolves and sculpts authentic Law X micro-voxel models for any CreatureSpeciesId.
    /// </summary>
    public static ToolMicroVoxel[] BuildCreatureModel(CreatureSpeciesId speciesId)
    {
        return speciesId switch
        {
            CreatureSpeciesId.HighElf => BuildHumanoidPhenotype(HumanoidSpecies.HighElf, earElongation01: 1.0f, jawWidth01: 0.1f),
            CreatureSpeciesId.Dwarf   => BuildHumanoidPhenotype(HumanoidSpecies.Dwarf, earElongation01: 0.0f, jawWidth01: 0.9f),
            CreatureSpeciesId.Human   => BuildHumanoidPhenotype(HumanoidSpecies.Human, earElongation01: 0.0f, jawWidth01: 0.5f),
            CreatureSpeciesId.Goblin  => BuildHumanoidPhenotype(HumanoidSpecies.Goblin, earElongation01: 0.7f, jawWidth01: 0.8f),
            CreatureSpeciesId.SubterraneanTroglodyte => BuildSubterraneanTroglodyte(),
            CreatureSpeciesId.CavernQuadruped       => BuildCavernQuadruped(isPredator: false),
            CreatureSpeciesId.GreenLizard   => BuildCavernLizard(CreatureSpeciesId.GreenLizard),
            CreatureSpeciesId.PinkLizard    => BuildCavernLizard(CreatureSpeciesId.PinkLizard),
            CreatureSpeciesId.RedLizardApex => BuildCavernLizard(CreatureSpeciesId.RedLizardApex),
            CreatureSpeciesId.WhiteLizard   => BuildCavernLizard(CreatureSpeciesId.WhiteLizard),
            CreatureSpeciesId.CyanLizard    => BuildCavernLizard(CreatureSpeciesId.CyanLizard),
            CreatureSpeciesId.Batfly        => BuildBatfly(),
            CreatureSpeciesId.ForgottenBeastQuadruped => BuildForgottenBeast(0),
            CreatureSpeciesId.ForgottenBeastSerpent   => BuildForgottenBeast(1),
            CreatureSpeciesId.ForgottenBeastBlob      => BuildForgottenBeast(2),
            CreatureSpeciesId.ForgottenBeastArthropod => BuildForgottenBeast(3),
            CreatureSpeciesId.ForgottenBeastAvian     => BuildForgottenBeast(4),
            CreatureSpeciesId.ForgottenBeastHumanoid  => BuildForgottenBeast(5),
            CreatureSpeciesId.ThrallSeveredHand       => BuildUndeadThrall(0),
            CreatureSpeciesId.ThrallSeveredHead       => BuildUndeadThrall(1),
            CreatureSpeciesId.ThrallSkeletalRemains   => BuildUndeadThrall(2),
            CreatureSpeciesId.EvolutionaryRobot       => BuildEvolutionaryRobot(),
            _ => BuildHumanoidPhenotype(HumanoidSpecies.Dwarf)
        };
    }

    private static ToolMicroVoxel[] BuildEvolutionaryRobot()
    {
        var voxels = new List<ToolMicroVoxel>(64);
        const float s = 0.075f;
        uint bronzeLight = Pack(212, 168, 92);
        uint bronzeDark = Pack(128, 88, 42);
        uint steelCore = Pack(145, 155, 168);
        uint cyanOptic = Pack(40, 235, 255);

        void Box(int x0, int x1, int y0, int y1, int z0, int z1, uint col, MaterialId mat = MaterialId.MetalBronze)
        {
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        voxels.Add(new ToolMicroVoxel(new Vector3(x * s, (y + 0.5f) * s, z * s), new Vector3(s, s, s), col, mat));
        }

        // Bipedal clockwork legs
        Box(-2, -1, 0, 3, -1, 0, bronzeDark, MaterialId.MetalSteel);
        Box(1, 2, 0, 3, -1, 0, bronzeDark, MaterialId.MetalSteel);
        // Armored brass torso & core
        Box(-2, 2, 4, 8, -1, 1, bronzeLight);
        Box(-1, 1, 5, 7, 2, 2, steelCore, MaterialId.MetalSteel);
        // Articulated stabilizer arms
        Box(-3, -3, 5, 7, 0, 1, steelCore, MaterialId.MetalSteel);
        Box(3, 3, 5, 7, 0, 1, steelCore, MaterialId.MetalSteel);
        // Sensor head & glowing optic visor
        Box(-1, 1, 9, 11, -1, 1, bronzeLight);
        Box(-1, 1, 10, 10, 2, 2, cyanOptic);

        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildUndeadThrall(int thrallKind)
    {
        var voxels = new List<ToolMicroVoxel>(48);
        const float s = 0.08f;
        uint boneCol = Pack(228, 222, 205);
        uint darkCol = Pack(95, 32, 48);
        uint glowCol = Pack(195, 65, 245);

        void Box(int x0, int x1, int y0, int y1, int z0, int z1, uint col, MaterialId mat = MaterialId.Bone)
        {
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        voxels.Add(new ToolMicroVoxel(new Vector3(x * s, y * s, z * s), new Vector3(s, s, s), col, mat));
        }

        if (thrallKind == 0) // Crawling Severed Hand
        {
            Box(-1, 1, 0, 1, -1, 1, boneCol); // Palm
            Box(-1, -1, 0, 1, 2, 4, boneCol); // Finger 1
            Box(0, 0, 0, 1, 2, 4, boneCol);   // Finger 2
            Box(1, 1, 0, 1, 2, 3, boneCol);   // Finger 3
            Box(0, 0, 0, 1, -2, -2, darkCol); // Severed wrist stump
        }
        else if (thrallKind == 1) // Biting Severed Head
        {
            Box(-2, 2, 1, 4, -2, 2, boneCol);
            Box(-1, 1, 0, 0, 1, 2, boneCol);  // Jaw
            Box(-1, -1, 3, 3, 2, 2, glowCol, MaterialId.GemCrystal);
            Box(1, 1, 3, 3, 2, 2, glowCol, MaterialId.GemCrystal);
            Box(0, 0, 0, 0, -1, 0, darkCol);  // Neck stump
        }
        else // Skeletal Remains
        {
            Box(-1, 1, 4, 8, -1, 1, boneCol); // Ribcage
            Box(-1, 1, 9, 11, -1, 1, boneCol); // Skull
            Box(-1, -1, 10, 10, 1, 1, glowCol, MaterialId.GemCrystal);
            Box(1, 1, 10, 10, 1, 1, glowCol, MaterialId.GemCrystal);
            Box(-1, -1, 0, 3, 0, 0, boneCol); Box(1, 1, 0, 3, 0, 0, boneCol); // Legs
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildForgottenBeast(int morphologyKind)
    {
        var voxels = new List<ToolMicroVoxel>(128);
        const float s = 0.22f;
        uint bodyCol = Pack(215, 215, 220);
        uint crestCol = Pack(245, 165, 95);
        uint eyeCol = Pack(255, 70, 50);

        void Box(int x0, int x1, int y0, int y1, int z0, int z1, uint col, MaterialId mat = MaterialId.RockBasalt)
        {
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        voxels.Add(new ToolMicroVoxel(new Vector3(x * s, y * s, z * s), new Vector3(s, s, s), col, mat));
        }

        switch (morphologyKind)
        {
            case 0: // Quadruped: Broad horned torso, 4 pillar legs, sweeping tail
                Box(-2, 2, 2, 4, -3, 2, bodyCol);
                Box(-1, 1, 3, 5, 3, 5, bodyCol); // Head
                Box(-2, -2, 5, 6, 4, 5, crestCol, MaterialId.Bone); // Left horn
                Box(2, 2, 5, 6, 4, 5, crestCol, MaterialId.Bone);   // Right horn
                Box(-1, -1, 4, 4, 5, 5, eyeCol, MaterialId.GemRuby);
                Box(1, 1, 4, 4, 5, 5, eyeCol, MaterialId.GemRuby);
                Box(-2, -2, 0, 1, -3, -2, bodyCol); Box(2, 2, 0, 1, -3, -2, bodyCol);
                Box(-2, -2, 0, 1, 1, 2, bodyCol);   Box(2, 2, 0, 1, 1, 2, bodyCol);
                Box(0, 0, 2, 3, -6, -4, crestCol);
                break;
            case 1: // Serpent: Sinuous coiling spine, hooded crest, fanged head
                for (int seg = -6; seg <= 4; seg++)
                {
                    int sx = (int)MathF.Round(MathF.Sin(seg * 0.7f) * 1.6f);
                    int sy = seg >= 2 ? 2 + (seg - 2) : 1;
                    Box(sx - 1, sx + 1, sy, sy + 1, seg, seg, seg % 2 == 0 ? bodyCol : crestCol);
                }
                Box(-1, 1, 4, 6, 5, 7, bodyCol);
                Box(-1, -1, 5, 5, 7, 7, eyeCol, MaterialId.GemRuby);
                Box(1, 1, 5, 5, 7, 7, eyeCol, MaterialId.GemRuby);
                break;
            case 2: // Blob: Asymmetric bulbous mass with pseudopod tendrils
                Box(-3, 3, 0, 3, -3, 3, bodyCol);
                Box(-2, 2, 4, 5, -2, 2, crestCol);
                Box(-4, -4, 0, 1, 2, 3, bodyCol);
                Box(4, 4, 0, 2, -2, -1, bodyCol);
                Box(-1, 1, 3, 3, 3, 3, eyeCol, MaterialId.GemRuby);
                break;
            case 3: // Arthropod: Segmented carapace, 6 chitinous legs, twin mandibles
                Box(-1, 1, 2, 3, -4, 3, bodyCol);
                Box(-2, 2, 3, 4, -2, 1, crestCol);
                for (int side = -1; side <= 1; side += 2)
                    for (int leg = -3; leg <= 1; leg += 2)
                    {
                        Box(side * 2, side * 3, 2, 2, leg, leg, crestCol);
                        Box(side * 3, side * 3, 0, 1, leg, leg, bodyCol);
                    }
                Box(-2, -2, 2, 2, 4, 5, crestCol, MaterialId.Bone);
                Box(2, 2, 2, 2, 4, 5, crestCol, MaterialId.Bone);
                Box(-1, 1, 3, 3, 4, 4, eyeCol, MaterialId.GemRuby);
                break;
            case 4: // Avian: Tall crested body, wide swept wings, taloned legs
                Box(-1, 1, 2, 5, -1, 2, bodyCol);
                Box(-1, 1, 5, 7, 1, 3, crestCol);
                Box(0, 0, 6, 6, 4, 5, crestCol, MaterialId.Bone); // Beak
                Box(-6, -2, 4, 5, -1, 1, crestCol); // Left wing
                Box(2, 6, 4, 5, -1, 1, crestCol);   // Right wing
                Box(-1, -1, 0, 1, 0, 0, bodyCol); Box(1, 1, 0, 1, 0, 0, bodyCol);
                break;
            default: // Humanoid Titan: Towering broad-shouldered colossus
                Box(-2, 2, 3, 7, -1, 1, bodyCol);
                Box(-1, 1, 8, 9, -1, 1, crestCol);
                Box(-1, -1, 9, 9, 1, 1, eyeCol, MaterialId.GemRuby);
                Box(1, 1, 9, 9, 1, 1, eyeCol, MaterialId.GemRuby);
                Box(-4, -3, 3, 7, 0, 0, bodyCol); // Left arm
                Box(3, 4, 3, 7, 0, 0, bodyCol);   // Right arm
                Box(-2, -1, 0, 2, 0, 0, bodyCol); Box(1, 2, 0, 2, 0, 0, bodyCol);
                break;
        }

        return voxels.ToArray();
    }

    /// <summary>
    /// Master Articulated Rig Factory: Generates multi-part skeletal segments for presentation animation.
    /// </summary>
    public static Dictionary<string, ToolMicroVoxel[]> BuildArticulatedCreatureRig(CreatureSpeciesId speciesId)
    {
        var rig = new Dictionary<string, ToolMicroVoxel[]>();

        if (speciesId == CreatureSpeciesId.Batfly)
        {
            rig["Body"] = BuildBatfly();
            return rig;
        }

        if (speciesId == CreatureSpeciesId.GreenLizard ||
            speciesId == CreatureSpeciesId.PinkLizard ||
            speciesId == CreatureSpeciesId.RedLizardApex ||
            speciesId == CreatureSpeciesId.WhiteLizard ||
            speciesId == CreatureSpeciesId.CyanLizard)
        {
            rig["FullBody"] = BuildCavernLizard(speciesId);
            return rig;
        }

        if (speciesId == CreatureSpeciesId.CavernQuadruped)
        {
            rig["FullBody"] = BuildCavernQuadruped(isPredator: false);
            return rig;
        }

        if (speciesId == CreatureSpeciesId.SubterraneanTroglodyte)
        {
            rig["FullBody"] = BuildSubterraneanTroglodyte();
            return rig;
        }

        // Default Humanoid Phenotypes
        HumanoidSpecies hs = speciesId switch
        {
            CreatureSpeciesId.HighElf => HumanoidSpecies.HighElf,
            CreatureSpeciesId.Goblin => HumanoidSpecies.Goblin,
            CreatureSpeciesId.Human => HumanoidSpecies.Human,
            _ => HumanoidSpecies.Dwarf
        };

        rig["FullBody"] = BuildHumanoidPhenotype(hs);
        return rig;
    }
}
