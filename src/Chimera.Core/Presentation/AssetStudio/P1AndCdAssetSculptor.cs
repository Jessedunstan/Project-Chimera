using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Core.Presentation.AssetStudio;

/// <summary>
/// Pure C# Law-IV &amp; Law-X compliant discrete micro-voxel &amp; Blockbench (.bbmodel) sculptor
/// for all 25 P1-A..P1-H and CD-5..CD-10 entities.
/// Zero Godot references, zero System.Random, zero BoxMesh/SphereMesh/CylinderMesh mockups;
/// hue-shifted ramps and socketed .bbmodel exports.
/// </summary>
public static class P1AndCdAssetSculptor
{
    public readonly record struct AssetSpec(
        string Key,
        string MilestoneTag,
        string DisplayName,
        MaterialId PrimaryMaterial,
        Func<ToolMicroVoxel[]> Builder,
        Vector3 GripPivotMeters,
        Vector3 MountPivotMeters,
        Vector3 AnchorPivotMeters);

    private static uint Pack(byte r, byte g, byte b, byte a = 255) =>
        ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b;

    // Law X Hue-Shifted Material Palettes
    private static readonly uint OakDark = Pack(56, 32, 18);
    private static readonly uint OakMid = Pack(118, 72, 38);
    private static readonly uint OakHigh = Pack(172, 118, 68);
    private static readonly uint IronDark = Pack(34, 38, 46);
    private static readonly uint IronMid = Pack(88, 98, 114);
    private static readonly uint IronHigh = Pack(178, 194, 214);
    private static readonly uint CopperMid = Pack(184, 108, 56);
    private static readonly uint CopperHigh = Pack(236, 162, 92);
    private static readonly uint StoneDark = Pack(58, 62, 70);
    private static readonly uint StoneMid = Pack(108, 112, 122);
    private static readonly uint StoneHigh = Pack(164, 170, 182);
    private static readonly uint BoneMid = Pack(212, 204, 186);
    private static readonly uint BoneHigh = Pack(242, 236, 222);
    private static readonly uint RuneCyan = Pack(0, 240, 255);
    private static readonly uint RuneViolet = Pack(195, 72, 248);
    private static readonly uint EmberOrange = Pack(255, 132, 32);
    private static readonly uint SailCloth = Pack(235, 226, 205);

    public static readonly AssetSpec[] AllAssets =
    {
        // P1-A: Forgotten Beasts (6 morphologies)
        new("forgotten_beast_quadruped", "P1-A", "Forgotten Beast (Quadruped)", MaterialId.RockBasalt,
            () => CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.ForgottenBeastQuadruped),
            new(0, 0.8f, 0), new(0, 1.1f, 0), new(0, 0, 0)),
        new("forgotten_beast_serpent", "P1-A", "Forgotten Beast (Serpent)", MaterialId.RockBasalt,
            () => CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.ForgottenBeastSerpent),
            new(0, 0.6f, 0), new(0, 0.9f, 0), new(0, 0, 0)),
        new("forgotten_beast_blob", "P1-A", "Forgotten Beast (Blob)", MaterialId.RockBasalt,
            () => CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.ForgottenBeastBlob),
            new(0, 0.5f, 0), new(0, 0.8f, 0), new(0, 0, 0)),
        new("forgotten_beast_arthropod", "P1-A", "Forgotten Beast (Arthropod)", MaterialId.RockBasalt,
            () => CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.ForgottenBeastArthropod),
            new(0, 0.6f, 0), new(0, 0.9f, 0), new(0, 0, 0)),
        new("forgotten_beast_avian", "P1-A", "Forgotten Beast (Avian)", MaterialId.RockBasalt,
            () => CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.ForgottenBeastAvian),
            new(0, 0.9f, 0), new(0, 1.2f, 0), new(0, 0, 0)),
        new("forgotten_beast_humanoid", "P1-A", "Forgotten Beast (Humanoid)", MaterialId.RockBasalt,
            () => CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.ForgottenBeastHumanoid),
            new(0, 1.2f, 0), new(0, 1.5f, 0), new(0, 0, 0)),

        // P1-B: Brewing Vat & Artifact Workshop
        new("brewing_vat", "P1-B", "Dwarven Brewing Vat", MaterialId.WoodOak, BuildBrewingVat,
            new(0.45f, 0.55f, 0), new(0, 1.1f, 0), new(0, 0, 0)),
        new("artifact_workshop", "P1-B", "Strange Mood Artifact Workshop", MaterialId.RockGranite, BuildArtifactWorkshop,
            new(0, 0.85f, 0.35f), new(0, 1.0f, 0), new(0, 0, 0)),

        // P1-C: Drawbridge & Siege Ballista / Catapult
        new("drawbridge", "P1-C", "Counterweighted Voxel Drawbridge", MaterialId.WoodOak, BuildDrawbridge,
            new(-0.9f, 0.25f, 0), new(0.9f, 0.25f, 0), new(0, 0, 0)),
        new("siege_ballista", "P1-C", "Dwarven Siege Ballista", MaterialId.WoodOak, BuildSiegeBallista,
            new(0, 0.65f, -0.45f), new(0, 0.72f, 0.2f), new(0, 0, 0)),
        new("siege_catapult", "P1-C", "Dwarven Siege Catapult", MaterialId.WoodOak, BuildSiegeCatapult,
            new(0, 0.85f, -0.55f), new(0, 1.2f, 0), new(0, 0, 0)),

        // P1-D: Caravan Trade Wagon & Syndrome Venom Vial
        new("caravan_trade_wagon", "P1-D", "Caravan Trade Wagon", MaterialId.WoodOak, BuildCaravanTradeWagon,
            new(0, 0.65f, 0.9f), new(0, 0.95f, 0), new(0, 0, 0)),
        new("syndrome_venom_vial", "P1-D", "Syndrome Venom Vial", MaterialId.GemCrystal, BuildSyndromeVenomVial,
            new(0, 0.08f, 0), new(0, 0.14f, 0), new(0, 0, 0)),

        // P1-E: Necromancer Grimoire
        new("necromancer_grimoire", "P1-E", "Necromancer Grimoire", MaterialId.Bone, BuildNecromancerGrimoire,
            new(0, 0.06f, 0), new(0.14f, 0.06f, 0), new(0, 0, 0)),

        // P1-F: Cyan Lizard & White Lizard
        new("cyan_lizard", "P1-F", "Cyan Jet-Leap Lizard", MaterialId.Bone,
            () => CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.CyanLizard),
            new(0, 0.35f, 0), new(0, 0.42f, -0.15f), new(0, 0, 0)),
        new("white_lizard", "P1-F", "White Chromatic Lizard", MaterialId.Bone,
            () => CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.WhiteLizard),
            new(0, 0.35f, 0), new(0, 0.42f, -0.15f), new(0, 0, 0)),

        // P1-G: Storyteller Hearth Table
        new("storyteller_hearth_table", "P1-G", "Storyteller Hearth Table", MaterialId.WoodOak, BuildStorytellerHearthTable,
            new(0, 0.72f, 0.35f), new(0, 0.85f, 0), new(0, 0, 0)),

        // P1-H: Evolutionary Clockwork Automaton
        new("evolutionary_clockwork_automaton", "P1-H", "Evolutionary Clockwork Automaton", MaterialId.MetalBronze,
            () => CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.EvolutionaryRobot),
            new(0.22f, 0.52f, 0.1f), new(0, 0.75f, 0), new(0, 0, 0)),

        // CD-5: Voxel Jail Cell & Shackles
        new("voxel_jail_cell", "CD-5", "Voxel Jail Gate & Bounty Cell", MaterialId.MetalSteel, BuildVoxelJailCell,
            new(0.28f, 0.95f, 0.12f), new(0, 1.8f, 0), new(0, 0, 0)),

        // CD-6: Allometric Wyvern & Dwarven Clockwork Automaton
        new("allometric_wyvern", "CD-6", "Allometric Wyvern Mount", MaterialId.Bone,
            () => FiveStageCreaturePipeline.BuildCompleteStage5Specimen(Stage5QueueSpecies.AllometricWyvern, 2).Voxels.ToArray(),
            new(0, 1.15f, 0.1f), new(0, 1.35f, 0), new(0, 0, 0)),
        new("dwarven_clockwork_automaton", "CD-6", "Dwarven Soul-Stone Clockwork Automaton", MaterialId.MetalBronze, BuildDwarvenClockworkAutomaton,
            new(0.28f, 0.72f, 0.12f), new(0, 1.05f, 0), new(0, 0, 0)),

        // CD-7: Destructible Voxel Ship
        new("destructible_ship", "CD-7", "Destructible Voxel Ship", MaterialId.WoodOak, BuildDestructibleShip,
            new(0, 0.95f, -1.1f), new(0, 2.2f, 0), new(0, 0, 0)),

        // CD-8: Destructible Voxel Submarine
        new("destructible_submarine", "CD-8", "Destructible Abyssal Submarine", MaterialId.MetalBronze, BuildDestructibleSubmarine,
            new(0, 0.85f, 0.6f), new(0, 1.35f, 0), new(0, 0, 0)),

        // CD-9: Destructible Voxel Airship
        new("destructible_airship", "CD-9", "Destructible Sky-Stone Airship", MaterialId.WoodOak, BuildDestructibleAirship,
            new(0, 0.75f, -0.9f), new(0, 1.95f, 0), new(0, 0, 0)),

        // CD-10: Stronghold Hearth & Forge Counter
        new("stronghold_hearth_counter", "CD-10", "Stronghold Hearth & Business Counter", MaterialId.RockGranite, BuildStrongholdHearthCounter,
            new(0, 0.88f, 0.35f), new(0, 1.45f, 0), new(0, 0, 0))
    };

    /// <summary>
    /// Resolves a P1/CD asset index by key (case-insensitive) without heap allocation.
    /// </summary>
    public static int GetAssetIndex(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return -1;
        for (int i = 0; i < AllAssets.Length; i++)
        {
            if (string.Equals(AllAssets[i].Key, key, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Resolves a P1/CD AssetSpec by key (case-insensitive) without heap allocation.
    /// </summary>
    public static bool TryGetAsset(string key, out AssetSpec spec)
    {
        int idx = GetAssetIndex(key);
        if (idx >= 0)
        {
            spec = AllAssets[idx];
            return true;
        }
        spec = default;
        return false;
    }

    public static int ExportAllBbmodels(string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        int count = 0;
        foreach (var asset in AllAssets)
        {
            var voxels = asset.Builder();
            string path = Path.Combine(targetDir, $"{asset.Key}.bbmodel");
            BlockbenchModelExporter.SaveToFile(
                path,
                asset.Key,
                asset.DisplayName,
                voxels,
                new("GripSocket", asset.GripPivotMeters, Vector3.Zero),
                new("SheathSocket", asset.MountPivotMeters, Vector3.Zero),
                new("PocketSocket", asset.AnchorPivotMeters, Vector3.Zero));
            count++;
        }
        return count;
    }

    private static void AddBox(List<ToolMicroVoxel> v, int x0, int x1, int y0, int y1, int z0, int z1, float s, uint col, MaterialId mat)
    {
        for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    v.Add(new ToolMicroVoxel(new Vector3(x * s, (y + 0.5f) * s, z * s), new Vector3(s, s, s), col, mat));
    }

    public static ToolMicroVoxel[] BuildBrewingVat()
    {
        var v = new List<ToolMicroVoxel>(256);
        const float s = 0.08f;
        // Copper-banded oak cylindrical vat (stepped octagon)
        for (int y = 0; y <= 9; y++)
        {
            bool band = (y == 2 || y == 7);
            for (int x = -4; x <= 4; x++)
                for (int z = -4; z <= 4; z++)
                {
                    int r2 = x * x + z * z;
                    if (r2 > 20 || (y > 1 && y < 9 && r2 < 9)) continue;
                    uint col = band ? CopperHigh : ((x + z) % 2 == 0 ? OakMid : OakDark);
                    v.Add(new ToolMicroVoxel(new Vector3(x * s, (y + 0.5f) * s, z * s), new Vector3(s, s, s), col, band ? MaterialId.MetalCopper : MaterialId.WoodOak));
                }
        }
        // Frothy ale surface & copper condenser coil
        AddBox(v, -2, 2, 8, 8, -2, 2, s, Pack(235, 198, 92), MaterialId.GemCrystal);
        AddBox(v, 3, 5, 3, 3, 0, 0, s, CopperMid, MaterialId.MetalCopper); // Spigot tap
        AddBox(v, 0, 1, 10, 12, -2, -1, s, CopperHigh, MaterialId.MetalCopper); // Condenser neck
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildArtifactWorkshop()
    {
        var v = new List<ToolMicroVoxel>(256);
        const float s = 0.09f;
        AddBox(v, -5, 5, 0, 1, -4, 4, s, StoneMid, MaterialId.RockGranite); // Stone dais
        AddBox(v, -1, 1, 2, 5, -1, 1, s, IronDark, MaterialId.MetalSteel); // Anvil base
        AddBox(v, -2, 2, 6, 7, -1, 1, s, IronHigh, MaterialId.MetalSteel); // Anvil horn/face
        AddBox(v, -5, -3, 2, 6, -3, -1, s, StoneDark, MaterialId.RockBasalt); // Forge hearth
        AddBox(v, -4, -4, 3, 4, -2, -2, s, EmberOrange, MaterialId.RockBituminousCoal); // Glowing coals
        AddBox(v, 3, 4, 2, 4, 2, 3, s, RuneCyan, MaterialId.GemCrystal); // Runic pedestal
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildDrawbridge()
    {
        var v = new List<ToolMicroVoxel>(256);
        const float s = 0.12f;
        // Hinged oak plank deck with iron strapping
        AddBox(v, -5, 5, 0, 0, -4, 4, s, OakMid, MaterialId.WoodOak);
        AddBox(v, -5, -5, 1, 1, -4, 4, s, IronMid, MaterialId.MetalSteel);
        AddBox(v, 5, 5, 1, 1, -4, 4, s, IronMid, MaterialId.MetalSteel);
        AddBox(v, -5, 5, 1, 1, 0, 0, s, IronHigh, MaterialId.MetalSteel);
        // Stone winch pillars & counterweight chains
        AddBox(v, -6, -6, 0, 6, -4, -3, s, StoneHigh, MaterialId.RockGranite);
        AddBox(v, 6, 6, 0, 6, -4, -3, s, StoneHigh, MaterialId.RockGranite);
        for (int y = 2; y <= 6; y++)
        {
            AddBox(v, -5, -5, y, y, 3 - (y / 2), 3 - (y / 2), s, IronDark, MaterialId.MetalSteel);
            AddBox(v, 5, 5, y, y, 3 - (y / 2), 3 - (y / 2), s, IronDark, MaterialId.MetalSteel);
        }
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildSiegeBallista()
    {
        var v = new List<ToolMicroVoxel>(192);
        const float s = 0.08f;
        AddBox(v, -2, 2, 2, 3, -5, 4, s, OakMid, MaterialId.WoodOak); // Carriage rail
        AddBox(v, -6, -2, 3, 4, 3, 4, s, OakHigh, MaterialId.WoodOak); // Left torsion arm
        AddBox(v, 2, 6, 3, 4, 3, 4, s, OakHigh, MaterialId.WoodOak); // Right torsion arm
        AddBox(v, 0, 0, 4, 4, -2, 6, s, IronHigh, MaterialId.MetalSteel); // Iron-tipped bolt
        // Spoked wheels
        for (int side = -1; side <= 1; side += 2)
            AddBox(v, side * 3, side * 3, 0, 2, -1, 1, s, OakDark, MaterialId.WoodOak);
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildSiegeCatapult()
    {
        var v = new List<ToolMicroVoxel>(192);
        const float s = 0.09f;
        AddBox(v, -4, 4, 0, 1, -5, 5, s, OakDark, MaterialId.WoodOak); // Heavy base frame
        AddBox(v, -3, -3, 2, 7, -1, 0, s, OakMid, MaterialId.WoodOak); // Left A-frame
        AddBox(v, 3, 3, 2, 7, -1, 0, s, OakMid, MaterialId.WoodOak); // Right A-frame
        AddBox(v, 0, 0, 2, 8, -4, -3, s, OakHigh, MaterialId.WoodOak); // Throwing arm
        AddBox(v, -1, 1, 8, 9, -5, -3, s, IronMid, MaterialId.MetalSteel); // Sling cup
        AddBox(v, 0, 0, 9, 10, -4, -4, s, StoneHigh, MaterialId.RockBasalt); // Basalt boulder
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildCaravanTradeWagon()
    {
        var v = new List<ToolMicroVoxel>(220);
        const float s = 0.09f;
        AddBox(v, -3, 3, 2, 4, -5, 4, s, OakMid, MaterialId.WoodOak); // Wagon bed
        AddBox(v, -3, 3, 5, 8, -4, 3, s, SailCloth, MaterialId.WoodOak); // Ribbed canvas canopy
        AddBox(v, -4, -4, 0, 2, -4, -2, s, OakDark, MaterialId.WoodOak);
        AddBox(v, 4, 4, 0, 2, -4, -2, s, OakDark, MaterialId.WoodOak);
        AddBox(v, -4, -4, 0, 2, 2, 4, s, OakDark, MaterialId.WoodOak);
        AddBox(v, 4, 4, 0, 2, 2, 4, s, OakDark, MaterialId.WoodOak);
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildSyndromeVenomVial()
    {
        var v = new List<ToolMicroVoxel>(64);
        const float s = 0.015f;
        AddBox(v, -2, 2, 0, 4, -2, 2, s, Pack(45, 225, 95), MaterialId.GemCrystal);
        AddBox(v, -1, 1, 5, 6, -1, 1, s, Pack(185, 245, 210), MaterialId.GemCrystal);
        AddBox(v, -1, 1, 7, 7, -1, 1, s, CopperHigh, MaterialId.MetalCopper);
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildNecromancerGrimoire()
    {
        var v = new List<ToolMicroVoxel>(128);
        const float s = 0.018f;
        AddBox(v, -5, 5, 0, 0, -6, 6, s, BoneMid, MaterialId.Bone); // Lower bone cover
        AddBox(v, -4, 4, 1, 2, -5, 5, s, SailCloth, MaterialId.WoodOak); // Parchment pages
        AddBox(v, -5, 5, 3, 3, -6, 6, s, BoneHigh, MaterialId.Bone); // Upper bone cover
        AddBox(v, -5, -5, 0, 3, -6, 6, s, IronDark, MaterialId.MetalSteel); // Ribbed spine
        AddBox(v, -1, 1, 4, 4, -1, 1, s, RuneViolet, MaterialId.GemCrystal); // Amethyst skull sigil
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildStorytellerHearthTable()
    {
        var v = new List<ToolMicroVoxel>(128);
        const float s = 0.08f;
        AddBox(v, -4, 4, 4, 4, -3, 3, s, OakHigh, MaterialId.WoodOak);
        AddBox(v, -3, -3, 0, 3, -2, -2, s, OakDark, MaterialId.WoodOak);
        AddBox(v, 3, 3, 0, 3, -2, -2, s, OakDark, MaterialId.WoodOak);
        AddBox(v, -3, -3, 0, 3, 2, 2, s, OakDark, MaterialId.WoodOak);
        AddBox(v, 3, 3, 0, 3, 2, 2, s, OakDark, MaterialId.WoodOak);
        AddBox(v, 0, 0, 5, 6, 0, 0, s, EmberOrange, MaterialId.RockBituminousCoal);
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildVoxelJailCell()
    {
        var v = new List<ToolMicroVoxel>(160);
        const float s = 0.10f;
        AddBox(v, -4, 4, 0, 0, -4, 4, s, StoneDark, MaterialId.RockBasalt); // Stone cell floor
        for (int x = -4; x <= 4; x += 2)
            AddBox(v, x, x, 1, 9, 4, 4, s, IronMid, MaterialId.MetalSteel); // Iron bars
        AddBox(v, -4, 4, 9, 9, 4, 4, s, IronHigh, MaterialId.MetalSteel); // Top lintel
        AddBox(v, 2, 3, 4, 5, 4, 4, s, CopperHigh, MaterialId.MetalCopper); // Heavy padlock
        AddBox(v, -2, -1, 1, 1, 0, 1, s, OakHigh, MaterialId.WoodOak); // Rope hogtie coil
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildDwarvenClockworkAutomaton()
    {
        var v = new List<ToolMicroVoxel>(192);
        const float s = 0.08f;
        AddBox(v, -2, -1, 0, 4, -1, 0, s, IronDark, MaterialId.MetalSteel);
        AddBox(v, 1, 2, 0, 4, -1, 0, s, IronDark, MaterialId.MetalSteel);
        AddBox(v, -3, 3, 5, 10, -2, 2, s, CopperMid, MaterialId.MetalBronze); // Gear-train chassis
        AddBox(v, -1, 1, 6, 8, 2, 3, s, RuneCyan, MaterialId.GemCrystal); // Runic Soul-Stone core
        AddBox(v, -4, -4, 5, 9, 0, 1, s, CopperHigh, MaterialId.MetalBronze);
        AddBox(v, 4, 4, 5, 9, 0, 1, s, CopperHigh, MaterialId.MetalBronze);
        AddBox(v, -1, 1, 11, 13, -1, 1, s, IronHigh, MaterialId.MetalSteel);
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildDestructibleShip()
    {
        var v = new List<ToolMicroVoxel>(280);
        const float s = 0.14f;
        // Multi-compartment oak keel & hull ribs
        AddBox(v, -2, 2, 0, 1, -8, 8, s, OakDark, MaterialId.WoodOak);
        AddBox(v, -4, -3, 1, 3, -7, 7, s, OakMid, MaterialId.WoodOak);
        AddBox(v, 3, 4, 1, 3, -7, 7, s, OakMid, MaterialId.WoodOak);
        AddBox(v, -3, 3, 2, 2, -7, 7, s, OakHigh, MaterialId.WoodOak); // Deck
        AddBox(v, 0, 0, 3, 12, 0, 0, s, OakDark, MaterialId.WoodOak); // Mainmast
        AddBox(v, -4, 4, 6, 11, 1, 1, s, SailCloth, MaterialId.WoodOak); // Wind sail
        AddBox(v, 0, 0, 0, 2, -9, -9, s, IronMid, MaterialId.MetalSteel); // Rudder
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildDestructibleSubmarine()
    {
        var v = new List<ToolMicroVoxel>(256);
        const float s = 0.12f;
        // Riveted bronze pressure hull + ballast saddle tanks
        AddBox(v, -2, 2, 1, 4, -7, 7, s, CopperMid, MaterialId.MetalBronze);
        AddBox(v, -3, -3, 1, 2, -5, 4, s, IronMid, MaterialId.MetalSteel); // Port ballast tank
        AddBox(v, 3, 3, 1, 2, -5, 4, s, IronMid, MaterialId.MetalSteel); // Starboard ballast tank
        AddBox(v, -1, 1, 5, 7, -1, 2, s, CopperHigh, MaterialId.MetalBronze); // Conning tower
        AddBox(v, 0, 0, 8, 9, 1, 1, s, IronHigh, MaterialId.MetalSteel); // Periscope
        AddBox(v, -1, 1, 2, 3, -8, -8, s, IronHigh, MaterialId.MetalSteel); // Propeller
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildDestructibleAirship()
    {
        var v = new List<ToolMicroVoxel>(280);
        const float s = 0.14f;
        // Timber gondola + harnessed Altitude-Locked Magnetic Sky-Stone cluster
        AddBox(v, -3, 3, 0, 2, -6, 6, s, OakMid, MaterialId.WoodOak);
        AddBox(v, -1, 1, 3, 5, -2, 2, s, IronMid, MaterialId.MetalSteel); // Sky-stone cradle
        AddBox(v, -2, 2, 6, 8, -3, 3, s, RuneCyan, MaterialId.GemCrystal); // Magnetic Sky-Stone cluster
        AddBox(v, -5, -4, 4, 7, -2, 2, s, SailCloth, MaterialId.WoodOak); // Port wind sail
        AddBox(v, 4, 5, 4, 7, -2, 2, s, SailCloth, MaterialId.WoodOak); // Starboard wind sail
        AddBox(v, 0, 0, 1, 4, -8, -7, s, OakHigh, MaterialId.WoodOak); // Rudder fin
        return v.ToArray();
    }

    public static ToolMicroVoxel[] BuildStrongholdHearthCounter()
    {
        var v = new List<ToolMicroVoxel>(180);
        const float s = 0.09f;
        AddBox(v, -5, 5, 0, 3, -2, 2, s, StoneMid, MaterialId.RockGranite); // Stone serving counter
        AddBox(v, -5, 5, 4, 4, -2, 2, s, OakHigh, MaterialId.WoodOak); // Timber counter top
        AddBox(v, -4, -1, 4, 9, -2, -1, s, StoneDark, MaterialId.RockBasalt); // Hearth chimney
        AddBox(v, -3, -2, 5, 6, -1, -1, s, EmberOrange, MaterialId.RockBituminousCoal); // Hearth fire
        AddBox(v, 2, 4, 5, 5, 0, 1, s, CopperHigh, MaterialId.MetalCopper); // Serving platters
        return v.ToArray();
    }
}
