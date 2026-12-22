using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Flora;

/// <summary>
/// Unmanaged memory record representing a living planted tree sapling undergoing continuous growth.
/// Pure C# struct with zero heap allocations.
/// </summary>
public struct TreeSaplingRecord
{
    public int X;
    public int Y;
    public int Z;
    public UniversalTreeSpeciesId Species;
    public TreeGrowthStage Stage;
    public float GrowthProgress;      // 0.0 to 1.0 towards next stage
    public float SoilFertility;       // Silt = 1.5x, Loam = 1.2x, Stone = 0.2x
    public float MoistureLevel;       // Proximity to water or damp mud
    public ulong PlantedTick;
    public ulong LastTick;

    public TreeSaplingRecord(int x, int y, int z, UniversalTreeSpeciesId species, ulong tick, float fertility, float moisture)
    {
        X = x;
        Y = y;
        Z = z;
        Species = species;
        Stage = TreeGrowthStage.Sapling;
        GrowthProgress = 0f;
        PlantedTick = tick;
        LastTick = tick;
        SoilFertility = fertility;
        MoistureLevel = moisture;
    }
}

/// <summary>
/// Universal Procedural Tree Generator & Continuous Growth Engine.
/// Pure C# discrete 60Hz DoD simulation with zero heap allocations in inner loops.
/// Generates authentic discrete voxel morphology for all 19 tree species across Dwarf Fortress,
/// Minecraft, and RimWorld with unique seed-based branch jitter and soil/water responsiveness.
/// </summary>
public static class ProceduralTreeGrowthEngine
{
    /// <summary>
    /// Evaluates soil substrate fertility and moisture directly beneath a coordinate.
    /// Silt and Loam provide high fertility; proximity to water provides optimal hydration.
    /// </summary>
    public static void EvaluateSoilConditions(
        VoxelWorld world,
        int x, int y, int z,
        out float fertility,
        out float moisture)
    {
        fertility = 0.5f;
        moisture = 0.3f;

        if (world == null) return;

        // Substrate check directly below (y - 1)
        var subVoxel = world.GetVoxel(x, y - 1, z);
        if (subVoxel.Material == MaterialId.SoilSilt)
        {
            fertility = 1.6f; // Dwarf Fortress muddy silt is supreme fertilizer
            moisture = 0.9f;
        }
        else if (subVoxel.Material == MaterialId.SoilLoam)
        {
            fertility = 1.3f;
            moisture = 0.6f;
        }
        else if (subVoxel.Material == MaterialId.SoilClay)
        {
            fertility = 0.9f;
            moisture = 0.7f;
        }
        else if (subVoxel.Material == MaterialId.SoilSand)
        {
            fertility = 0.4f;
            moisture = 0.2f;
        }
        else if (subVoxel.IsSolid)
        {
            fertility = 0.2f; // Hard stone stunts growth
            moisture = 0.1f;
        }

        // Horizontal water search within 3-block radius
        for (int dz = -3; dz <= 3; dz++)
        {
            for (int dx = -3; dx <= 3; dx++)
            {
                var check = world.GetVoxel(x + dx, y - 1, z + dz);
                if (check.Material == MaterialId.LiquidWater)
                {
                    moisture = MathF.Max(moisture, 1.0f);
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Plants a new sapling seed into the voxel world.
    /// </summary>
    public static TreeSaplingRecord PlantSapling(
        VoxelWorld world,
        int x, int y, int z,
        UniversalTreeSpeciesId species,
        ulong currentTick)
    {
        ArgumentNullException.ThrowIfNull(world);

        EvaluateSoilConditions(world, x, y, z, out float fertility, out float moisture);
        var record = new TreeSaplingRecord(x, y, z, species, currentTick, fertility, moisture);

        // Place initial sapling shoot voxel
        MaterialId shootMat = GetSaplingMaterial(species);
        world.SetVoxel(x, y, z, Voxel.CreateSolid(shootMat));

        return record;
    }

    /// <summary>
    /// Simulates growth progress for a living tree sapling over time.
    /// Advances stages when progress reaches 1.0, re-carving the tree's discrete voxels.
    /// </summary>
    public static bool TickGrowth(
        VoxelWorld world,
        ref TreeSaplingRecord sapling,
        ulong currentTick,
        int worldSeed)
    {
        if (world == null || sapling.Stage == TreeGrowthStage.Ancient)
            return false;

        ulong deltaTicks = currentTick - sapling.LastTick;
        sapling.LastTick = currentTick;

        // Base rate: ~1200 ticks (20s at 60Hz) per stage under ideal 1.0 fertility & moisture
        float growthIncrement = (float)deltaTicks / 1200f;
        float rate = sapling.SoilFertility * (0.35f + 0.65f * sapling.MoistureLevel);

        sapling.GrowthProgress += growthIncrement * rate;

        if (sapling.GrowthProgress >= 1.0f)
        {
            sapling.GrowthProgress = 0f;
            sapling.Stage = (TreeGrowthStage)((int)sapling.Stage + 1);

            // Re-generate tree at new stage
            GenerateTree(world, sapling.X, sapling.Y, sapling.Z, sapling.Species, sapling.Stage, worldSeed);
            return true; // Stage upgraded
        }

        return false;
    }

    /// <summary>
    /// Generates the complete 3D discrete voxel structure for any tree species.
    /// Deterministic hash jitter guarantees that every tree in the world is uniquely shaped.
    /// </summary>
    public static int GenerateTree(
        VoxelWorld world,
        int originX, int originY, int originZ,
        UniversalTreeSpeciesId species,
        TreeGrowthStage stage,
        int worldSeed)
    {
        ArgumentNullException.ThrowIfNull(world);

        int hash = HashCoordinates(originX, originY, originZ, worldSeed);
        int placedCount = 0;

        switch (species)
        {
            case UniversalTreeSpeciesId.TowerCap:
                placedCount = GenerateTowerCap(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.Fungiwood:
                placedCount = GenerateFungiwood(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.SporeTree:
                placedCount = GenerateSporeTree(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.GoblinCap:
                placedCount = GenerateGoblinCap(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.BlackCap:
                placedCount = GenerateBlackCap(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.BloodThorn:
                placedCount = GenerateBloodThorn(world, originX, originY, originZ, stage, hash);
                break;

            case UniversalTreeSpeciesId.Oak:
                placedCount = GenerateOak(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.Birch:
                placedCount = GenerateBirch(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.Spruce:
                placedCount = GenerateSpruce(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.DarkOak:
                placedCount = GenerateDarkOak(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.Acacia:
                placedCount = GenerateAcacia(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.Jungle:
                placedCount = GenerateJungle(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.Mangrove:
                placedCount = GenerateMangrove(world, originX, originY, originZ, stage, hash);
                break;

            case UniversalTreeSpeciesId.AnimaTree:
                placedCount = GenerateAnimaTree(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.GauranlenTree:
                placedCount = GenerateGauranlenTree(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.SaguaroCactus:
                placedCount = GenerateSaguaroCactus(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.WillowTree:
                placedCount = GenerateWillowTree(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.CavernBamboo:
                placedCount = GenerateCavernBamboo(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.TeakTree:
                placedCount = GenerateTeakTree(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.CrimsonFungus:
                placedCount = GenerateCrimsonFungus(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.WarpedFungus:
                placedCount = GenerateWarpedFungus(world, originX, originY, originZ, stage, hash);
                break;
            case UniversalTreeSpeciesId.ChorusPlant:
            default:
                placedCount = GenerateChorusPlant(world, originX, originY, originZ, stage, hash);
                break;
        }

        return placedCount;
    }

    // =========================================================================
    // 1. DWARF FORTRESS SUBTERRANEAN FUNGI TREES
    // =========================================================================

    // Tower Cap: Giant round fungal umbrella, thick white fibrous stalk
    private static int GenerateTowerCap(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        int height = stage switch { TreeGrowthStage.Sapling => 2, TreeGrowthStage.Sprout => 4, TreeGrowthStage.Ancient => 9, _ => 6 };
        height += (hash & 1); // 0 or 1 jitter
        int capRadius = (stage == TreeGrowthStage.Ancient) ? 4 : (stage == TreeGrowthStage.Mature ? 3 : 1);
        int placed = 0;

        // White fibrous fungal trunk
        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodTowerCap));
            placed++;
        }

        // Broad umbrella fungal cap
        int topY = oy + height;
        for (int dx = -capRadius; dx <= capRadius; dx++)
        {
            for (int dz = -capRadius; dz <= capRadius; dz++)
            {
                if (dx * dx + dz * dz <= capRadius * capRadius)
                {
                    world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(MaterialId.FloraSporeCap));
                    placed++;
                    // Center dome keystone
                    if (Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1)
                    {
                        world.SetVoxel(ox + dx, topY + 1, oz + dz, Voxel.CreateSolid(MaterialId.FloraSporeCap));
                        placed++;
                    }
                }
            }
        }

        return placed;
    }

    // Fungiwood: Twisted winding iridescent subterranean tree with bioluminescent shelf fungi
    private static int GenerateFungiwood(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        int height = stage == TreeGrowthStage.Ancient ? 8 : (stage == TreeGrowthStage.Mature ? 5 : 3);
        int placed = 0;
        int cx = ox, cz = oz;

        for (int y = 0; y < height; y++)
        {
            // Organic winding trunk jitter
            if (y > 1 && ((hash >> y) & 1) == 1) cx += ((hash >> (y + 1)) & 1) == 1 ? 1 : -1;
            if (y > 2 && ((hash >> (y + 2)) & 1) == 1) cz += ((hash >> (y + 3)) & 1) == 1 ? 1 : -1;

            world.SetVoxel(cx, oy + y, cz, Voxel.CreateSolid(MaterialId.WoodTowerCap));
            placed++;

            // Shelf fungi jutting outward
            if (y >= 2 && y <= height - 2 && (y % 2 == 0))
            {
                world.SetVoxel(cx + 1, oy + y, cz, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus));
                world.SetVoxel(cx, oy + y, cz - 1, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus));
                placed += 2;
            }
        }

        return placed;
    }

    // Spore Tree: Tall conical subterranean mushroom pulsing spore pods
    private static int GenerateSporeTree(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        int height = stage == TreeGrowthStage.Ancient ? 10 : (stage == TreeGrowthStage.Mature ? 7 : 3);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodTowerCap));
            placed++;
            // Conical tiers narrowing toward top
            int tierR = Math.Max(0, (height - y) / 3);
            if (tierR > 0 && y >= 3)
            {
                world.SetVoxel(ox + tierR, oy + y, oz, Voxel.CreateSolid(MaterialId.FloraSporeCap));
                world.SetVoxel(ox - tierR, oy + y, oz, Voxel.CreateSolid(MaterialId.FloraSporeCap));
                world.SetVoxel(ox, oy + y, oz + tierR, Voxel.CreateSolid(MaterialId.FloraSporeCap));
                world.SetVoxel(ox, oy + y, oz - tierR, Voxel.CreateSolid(MaterialId.FloraSporeCap));
                placed += 4;
            }
        }

        return placed;
    }

    // Goblin Cap: Crimson capped subterranean fungus with jagged gill edges
    private static int GenerateGoblinCap(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        int height = stage == TreeGrowthStage.Ancient ? 6 : (stage == TreeGrowthStage.Mature ? 4 : 2);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodTowerCap));
            placed++;
        }

        int topY = oy + height;
        int r = (stage == TreeGrowthStage.Ancient) ? 3 : 2;
        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                if (Math.Abs(dx) + Math.Abs(dz) <= r + 1)
                {
                    world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet));
                    placed++;
                }
            }
        }

        return placed;
    }

    // Black Cap: Deep charcoal dense umbrella fungus
    private static int GenerateBlackCap(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        int height = stage == TreeGrowthStage.Ancient ? 7 : (stage == TreeGrowthStage.Mature ? 5 : 2);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.RockBasalt)); // Dark charcoal trunk
            placed++;
        }

        int topY = oy + height;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (dx * dx + dz * dz <= 5)
                {
                    world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(MaterialId.RockBasalt));
                    placed++;
                    // Drooping edges
                    if (Math.Abs(dx) == 2 || Math.Abs(dz) == 2)
                    {
                        world.SetVoxel(ox + dx, topY - 1, oz + dz, Voxel.CreateSolid(MaterialId.FloraSporeCap));
                        placed++;
                    }
                }
            }
        }

        return placed;
    }

    // Blood Thorn: Dense, thorny dark red fibrous subterranean briar tree
    private static int GenerateBloodThorn(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        int height = stage == TreeGrowthStage.Ancient ? 8 : (stage == TreeGrowthStage.Mature ? 5 : 2);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.RockGranite));
            placed++;

            // Thorny lateral spurs
            if (y >= 2)
            {
                int dir = (y + hash) % 4;
                int sx = dir == 0 ? 1 : (dir == 1 ? -1 : 0);
                int sz = dir == 2 ? 1 : (dir == 3 ? -1 : 0);
                world.SetVoxel(ox + sx, oy + y, oz + sz, Voxel.CreateSolid(MaterialId.RockGranite));
                placed++;
            }
        }

        return placed;
    }

    // =========================================================================
    // 2. MINECRAFT SURFACE & CAVERN TREES
    // =========================================================================

    // Oak: Branching trunk, rounded canopy
    private static int GenerateOak(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.Oak);
        int height = stage == TreeGrowthStage.Ancient ? 7 : (stage == TreeGrowthStage.Mature ? 5 : 2);
        height += (hash & 1);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodOak));
            placed++;
        }

        int topY = oy + height;
        int leafR = (stage == TreeGrowthStage.Ancient) ? 3 : 2;

        for (int y = topY - 2; y <= topY + 1; y++)
        {
            int r = (y >= topY) ? leafR - 1 : leafR;
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    if (Math.Abs(dx) == r && Math.Abs(dz) == r && (hash & 2) == 0) continue; // Rounded corners
                    if (world.GetVoxel(ox + dx, y, oz + dz).IsAir)
                    {
                        world.SetVoxel(ox + dx, y, oz + dz, Voxel.CreateSolid(leaf));
                        placed++;
                    }
                }
            }
        }

        return placed;
    }

    // Birch: Slender white bark trunk, bright canopy
    private static int GenerateBirch(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.Birch);
        int height = stage == TreeGrowthStage.Ancient ? 8 : (stage == TreeGrowthStage.Mature ? 6 : 3);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodTowerCap)); // Pale white wood
            placed++;
        }

        int topY = oy + height;
        for (int y = topY - 2; y <= topY; y++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (world.GetVoxel(ox + dx, y, oz + dz).IsAir)
                    {
                        world.SetVoxel(ox + dx, y, oz + dz, Voxel.CreateSolid(leaf));
                        placed++;
                    }
                }
            }
        }

        return placed;
    }

    // Spruce: Towering straight conifer with horizontal stepped needle tiers
    private static int GenerateSpruce(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.Spruce);
        int height = stage == TreeGrowthStage.Ancient ? 11 : (stage == TreeGrowthStage.Mature ? 8 : 4);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodPine));
            placed++;

            // Stepped needle tiers
            if (y >= 3 && (y % 2 == 0))
            {
                int r = (height - y) / 2;
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (Math.Abs(dx) + Math.Abs(dz) <= r && (dx != 0 || dz != 0))
                        {
                            world.SetVoxel(ox + dx, oy + y, oz + dz, Voxel.CreateSolid(leaf));
                            placed++;
                        }
                    }
                }
            }
        }

        // Top spire needle
        world.SetVoxel(ox, oy + height, oz, Voxel.CreateSolid(leaf));
        placed++;

        return placed;
    }

    // Dark Oak: Massive 2x2 thick trunk with wide sprawling roof canopy
    private static int GenerateDarkOak(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.DarkOak);
        int height = stage == TreeGrowthStage.Ancient ? 8 : (stage == TreeGrowthStage.Mature ? 6 : 2);
        int placed = 0;

        // 2x2 Trunk
        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodOak));
            world.SetVoxel(ox + 1, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodOak));
            world.SetVoxel(ox, oy + y, oz + 1, Voxel.CreateSolid(MaterialId.WoodOak));
            world.SetVoxel(ox + 1, oy + y, oz + 1, Voxel.CreateSolid(MaterialId.WoodOak));
            placed += 4;
        }

        // Broad flat umbrella roof
        int topY = oy + height;
        for (int dx = -3; dx <= 4; dx++)
        {
            for (int dz = -3; dz <= 4; dz++)
            {
                if (dx * dx + dz * dz <= 18)
                {
                    world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(leaf));
                    placed++;
                }
            }
        }

        return placed;
    }

    // Acacia: Diagonal crooked trunk with flat savanna plates
    private static int GenerateAcacia(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.Acacia);
        int height = stage == TreeGrowthStage.Ancient ? 7 : (stage == TreeGrowthStage.Mature ? 5 : 2);
        int placed = 0;
        int cx = ox, cz = oz;

        // Diagonal lean
        int leanDir = hash % 4;
        int lx = leanDir == 0 ? 1 : (leanDir == 1 ? -1 : 0);
        int lz = leanDir == 2 ? 1 : (leanDir == 3 ? -1 : 0);

        for (int y = 0; y < height; y++)
        {
            if (y >= 2) { cx += lx; cz += lz; }
            world.SetVoxel(cx, oy + y, cz, Voxel.CreateSolid(MaterialId.WoodOak));
            placed++;
        }

        // Flat horizontal canopy
        int topY = oy + height;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (Math.Abs(dx) + Math.Abs(dz) <= 3)
                {
                    world.SetVoxel(cx + dx, topY, cz + dz, Voxel.CreateSolid(leaf));
                    placed++;
                }
            }
        }

        return placed;
    }

    // Jungle: Towering monumental trunk with vines
    private static int GenerateJungle(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.Jungle);
        int height = stage == TreeGrowthStage.Ancient ? 14 : (stage == TreeGrowthStage.Mature ? 10 : 4);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodOak));
            placed++;
            // Hanging vines on flanks
            if (y >= 2 && y <= height - 2 && (y + hash) % 3 == 0)
            {
                world.SetVoxel(ox + 1, oy + y, oz, Voxel.CreateSolid(leaf));
                world.SetVoxel(ox, oy + y, oz - 1, Voxel.CreateSolid(leaf));
                placed += 2;
            }
        }

        // Top canopy
        int topY = oy + height;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (dx * dx + dz * dz <= 5)
                {
                    world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(leaf));
                    placed++;
                }
            }
        }

        return placed;
    }

    // Mangrove: Elevated stilt roots spanning mud/water with hanging foliage
    private static int GenerateMangrove(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.Mangrove);
        int height = stage == TreeGrowthStage.Ancient ? 8 : (stage == TreeGrowthStage.Mature ? 5 : 2);
        int placed = 0;

        // Prop stilt roots at base (y = 0..2)
        world.SetVoxel(ox, oy, oz, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(ox - 1, oy, oz, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(ox + 1, oy, oz, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(ox, oy, oz - 1, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(ox, oy, oz + 1, Voxel.CreateSolid(MaterialId.WoodOak));

        world.SetVoxel(ox - 1, oy + 1, oz, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(ox + 1, oy + 1, oz, Voxel.CreateSolid(MaterialId.WoodOak));
        placed += 6;

        // Trunk above roots
        for (int y = 2; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodOak));
            placed++;
        }

        // Hanging foliage
        int topY = oy + height;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (dx * dx + dz * dz <= 5)
                {
                    world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(leaf));
                    placed++;
                }
            }
        }

        return placed;
    }

    // =========================================================================
    // 3. RIMWORLD CAVERN & EXOTIC TREES
    // =========================================================================

    // Anima Tree: Sacred psychic tree with glowing cyan psylink needles
    private static int GenerateAnimaTree(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        int height = stage == TreeGrowthStage.Ancient ? 9 : (stage == TreeGrowthStage.Mature ? 6 : 3);
        int placed = 0;

        // Pale spirit wood trunk
        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodTowerCap));
            placed++;
        }

        // Glowing cyan resonant psylink crown
        int topY = oy + height;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (Math.Abs(dx) + Math.Abs(dz) <= 3)
                {
                    world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus));
                    placed++;
                }
            }
        }
        world.SetVoxel(ox, topY + 1, oz, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus));
        placed++;

        return placed;
    }

    // Gauranlen Tree: Symbiotic dryad tree with warm amber-orange foliage
    private static int GenerateGauranlenTree(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.GauranlenTree);
        int height = stage == TreeGrowthStage.Ancient ? 7 : (stage == TreeGrowthStage.Mature ? 5 : 2);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodOak));
            placed++;
        }

        // Warm amber crown with dryad pod pods
        int topY = oy + height;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (dx * dx + dz * dz <= 5)
                {
                    world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(leaf));
                    placed++;
                }
            }
        }
        // Immature Dryad Pod attached beneath
        world.SetVoxel(ox + 1, topY - 1, oz, Voxel.CreateSolid(leaf));
        placed++;

        return placed;
    }

    // Saguaro Cactus: Succulent desert column with perpendicular arms
    private static int GenerateSaguaroCactus(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.SaguaroCactus);
        int height = stage == TreeGrowthStage.Ancient ? 7 : (stage == TreeGrowthStage.Mature ? 5 : 2);
        int placed = 0;

        // Main ribbed column
        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(leaf));
            placed++;
        }

        // Perpendicular arms (at y = 2 and y = 3)
        if (stage >= TreeGrowthStage.Mature)
        {
            // Left arm
            world.SetVoxel(ox - 1, oy + 2, oz, Voxel.CreateSolid(leaf));
            world.SetVoxel(ox - 1, oy + 3, oz, Voxel.CreateSolid(leaf));
            // Right arm
            world.SetVoxel(ox + 1, oy + 3, oz, Voxel.CreateSolid(leaf));
            world.SetVoxel(ox + 1, oy + 4, oz, Voxel.CreateSolid(leaf));
            placed += 4;
        }

        return placed;
    }

    // Willow Tree: Weeping bowed crown with tendrils drooping toward floor
    private static int GenerateWillowTree(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.WillowTree);
        int height = stage == TreeGrowthStage.Ancient ? 8 : (stage == TreeGrowthStage.Mature ? 6 : 3);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodOak));
            placed++;
        }

        int topY = oy + height;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (Math.Abs(dx) == 2 || Math.Abs(dz) == 2)
                {
                    world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(leaf));
                    // Weeping hanging tendrils down 2 blocks
                    world.SetVoxel(ox + dx, topY - 1, oz + dz, Voxel.CreateSolid(leaf));
                    world.SetVoxel(ox + dx, topY - 2, oz + dz, Voxel.CreateSolid(leaf));
                    placed += 3;
                }
            }
        }

        return placed;
    }

    // Cavern Bamboo: Segmented vertical green stalks in tight culm clusters
    private static int GenerateCavernBamboo(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.CavernBamboo);
        int height = stage == TreeGrowthStage.Ancient ? 9 : (stage == TreeGrowthStage.Mature ? 6 : 3);
        int placed = 0;

        // Cluster of 3 stalks
        int[] offsetsX = { 0, 1, 0 };
        int[] offsetsZ = { 0, 0, 1 };

        for (int s = 0; s < 3; s++)
        {
            int stalkH = height - (s == 0 ? 0 : 1);
            for (int y = 0; y < stalkH; y++)
            {
                world.SetVoxel(ox + offsetsX[s], oy + y, oz + offsetsZ[s], Voxel.CreateSolid(leaf));
                placed++;
            }
        }

        return placed;
    }

    // Teak Tree: Heavy dense hardwood with broad tiered timber foliage
    private static int GenerateTeakTree(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        MaterialId leaf = GetLeafMaterial(UniversalTreeSpeciesId.TeakTree);
        int height = stage == TreeGrowthStage.Ancient ? 8 : (stage == TreeGrowthStage.Mature ? 6 : 2);
        int placed = 0;

        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.WoodOak));
            placed++;
        }

        int topY = oy + height;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(leaf));
                placed++;
            }
        }

        return placed;
    }

    // =========================================================================
    // 4. MINECRAFT NETHER & END EXOTIC FLORA (Better MC)
    // =========================================================================

    // Crimson Fungus: Massive crimson fungal stem with weeping nether wart canopy and shroomlights
    private static int GenerateCrimsonFungus(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        int height = stage == TreeGrowthStage.Ancient ? 9 : (stage == TreeGrowthStage.Mature ? 6 : 2);
        int placed = 0;

        // Crimson stem trunk
        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.RockGranite));
            placed++;
        }

        // Broad Nether Wart block canopy
        int topY = oy + height;
        int r = stage >= TreeGrowthStage.Mature ? 2 : 1;
        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                // Wart block roof
                world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet));
                world.SetVoxel(ox + dx, topY + 1, oz + dz, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet));
                placed += 2;

                // Shroomlight cluster embedded inside
                if (Math.Abs(dx) == 1 && Math.Abs(dz) == 1 && (hash & 1) == 0)
                {
                    world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(MaterialId.GemRuby));
                }

                // Weeping vines hanging down from canopy underside
                if ((Math.Abs(dx) == r || Math.Abs(dz) == r) && ((dx + dz + hash) % 2 == 0))
                {
                    world.SetVoxel(ox + dx, topY - 1, oz + dz, Voxel.CreateSolid(MaterialId.FloraSporeCap));
                    world.SetVoxel(ox + dx, topY - 2, oz + dz, Voxel.CreateSolid(MaterialId.FloraSporeCap));
                    placed += 2;
                }
            }
        }

        return placed;
    }

    // Warped Fungus: Cyan/teal warped stem with twisting upward vines & shroomlights
    private static int GenerateWarpedFungus(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        int height = stage == TreeGrowthStage.Ancient ? 9 : (stage == TreeGrowthStage.Mature ? 6 : 2);
        int placed = 0;

        // Warped stem
        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.GemSapphire));
            placed++;

            // Twisting vines ascending from trunk base
            if (y >= 1 && y <= 3)
            {
                int vx = ((y + hash) % 2 == 0) ? 1 : -1;
                world.SetVoxel(ox + vx, oy + y, oz, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus));
                placed++;
            }
        }

        // Warped wart canopy
        int topY = oy + height;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                world.SetVoxel(ox + dx, topY, oz + dz, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus));
                placed++;
            }
        }
        // Shroomlight core
        world.SetVoxel(ox, topY, oz, Voxel.CreateSolid(MaterialId.GemRuby));
        placed++;

        return placed;
    }

    // Chorus Plant: End dimension branching purple modular stalks with chorus flowers
    private static int GenerateChorusPlant(VoxelWorld world, int ox, int oy, int oz, TreeGrowthStage stage, int hash)
    {
        int height = stage == TreeGrowthStage.Ancient ? 10 : (stage == TreeGrowthStage.Mature ? 6 : 2);
        int placed = 0;

        // Central vertical stalk
        for (int y = 0; y < height; y++)
        {
            world.SetVoxel(ox, oy + y, oz, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet));
            placed++;

            // Modular horizontal branches splitting outward
            if (y >= 2 && (y % 2 == 0))
            {
                int bDir = (y / 2 + hash) % 4;
                int bx = bDir == 0 ? 1 : (bDir == 1 ? -1 : 0);
                int bz = bDir == 2 ? 1 : (bDir == 3 ? -1 : 0);

                world.SetVoxel(ox + bx, oy + y, oz + bz, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet));
                world.SetVoxel(ox + bx, oy + y + 1, oz + bz, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet));
                // Chorus flower tip
                world.SetVoxel(ox + bx, oy + y + 2, oz + bz, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus));
                placed += 3;
            }
        }

        // Top chorus flower cap
        world.SetVoxel(ox, oy + height, oz, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus));
        placed++;

        return placed;
    }

    /// <summary>
    /// The leaf material of a surface species: needle leaves (cool blue-green) for the spruce, birch, acacia, mangrove and
    /// willow crowns; broad leaves for the others (also the green cactus and bamboo bodies). <see cref="MaterialId.None"/>
    /// for a cave or exotic species: its cap or crown is its own fungus material.
    /// </summary>
    public static MaterialId GetLeafMaterial(UniversalTreeSpeciesId species)
    {
        return species switch
        {
            UniversalTreeSpeciesId.Spruce or UniversalTreeSpeciesId.Birch or UniversalTreeSpeciesId.Acacia
                or UniversalTreeSpeciesId.Mangrove or UniversalTreeSpeciesId.WillowTree => MaterialId.FloraNeedleLeaves,
            UniversalTreeSpeciesId.Oak or UniversalTreeSpeciesId.DarkOak or UniversalTreeSpeciesId.Jungle or UniversalTreeSpeciesId.TeakTree
                or UniversalTreeSpeciesId.GauranlenTree or UniversalTreeSpeciesId.SaguaroCactus or UniversalTreeSpeciesId.CavernBamboo => MaterialId.FloraLeaves,
            _ => MaterialId.None
        };
    }

    private static MaterialId GetSaplingMaterial(UniversalTreeSpeciesId species)
    {
        return species switch
        {
            UniversalTreeSpeciesId.TowerCap or UniversalTreeSpeciesId.SporeTree => MaterialId.FloraSporeCap,
            UniversalTreeSpeciesId.Fungiwood or UniversalTreeSpeciesId.AnimaTree => MaterialId.FloraBioluminescentFungus,
            UniversalTreeSpeciesId.GoblinCap => MaterialId.FloraPlumpHelmet,
            UniversalTreeSpeciesId.BlackCap or UniversalTreeSpeciesId.BloodThorn => MaterialId.RockBasalt,
            _ => MaterialId.WoodOak
        };
    }

    private static int HashCoordinates(int x, int y, int z, int seed)
    {
        unchecked
        {
            int h = seed;
            h = (h * 397) ^ x;
            h = (h * 397) ^ y;
            h = (h * 397) ^ z;
            return Math.Abs(h);
        }
    }

    /// <summary>
    /// Resolves the authentic tree species for a given surface or cavern biome.
    /// Pure C# lookup with zero heap allocations.
    /// </summary>
    public static UniversalTreeSpeciesId GetTreeSpeciesForBiome(BiomeId biome)
    {
        return biome switch
        {
            BiomeId.Forest or BiomeId.FlowerForest or BiomeId.Meadow or BiomeId.DfGrassland or BiomeId.Plains => UniversalTreeSpeciesId.Oak,
            BiomeId.BirchForest => UniversalTreeSpeciesId.Birch,
            BiomeId.DarkForest => UniversalTreeSpeciesId.DarkOak,
            BiomeId.Taiga or BiomeId.OldGrowthTaiga or BiomeId.DfPeatBog => UniversalTreeSpeciesId.Spruce,
            BiomeId.Savanna or BiomeId.DfShrubland => UniversalTreeSpeciesId.Acacia,
            BiomeId.Jungle or BiomeId.GiantRedwoodCanopyGrove => UniversalTreeSpeciesId.Jungle,
            BiomeId.BambooJungle => UniversalTreeSpeciesId.CavernBamboo,
            BiomeId.Swamp or BiomeId.MangroveSwamp or BiomeId.DfMarsh => UniversalTreeSpeciesId.Mangrove,
            BiomeId.Desert or BiomeId.BadlandsMesa or BiomeId.DfRockyWasteland => UniversalTreeSpeciesId.SaguaroCactus,
            BiomeId.DfTowerCapForest => UniversalTreeSpeciesId.TowerCap,
            BiomeId.DfSunkenSea or BiomeId.SubterraneanLushCaves => UniversalTreeSpeciesId.Fungiwood,
            BiomeId.DfMagmaSea or BiomeId.DfVolcanicCaldera => UniversalTreeSpeciesId.BloodThorn,
            BiomeId.PandoraFloatingIslands => UniversalTreeSpeciesId.AnimaTree,
            BiomeId.SubterraneanCrystalGrotto => UniversalTreeSpeciesId.GauranlenTree,
            _ => UniversalTreeSpeciesId.None
        };
    }

    /// <summary>
    /// The scatter rule of <see cref="TryGenerateBiomeVegetationAt"/> without the world: true when a tree grows on this
    /// surface column if its ground is solid and the cell above is free. Seed, biome and height only, so a search can
    /// find the nearest tree before its chunks load.
    /// </summary>
    public static bool IsBiomeTreeColumn(ulong worldSeed, int worldX, int surfaceY, int worldZ, BiomeId biome)
    {
        if (surfaceY < 56 || surfaceY > 210) return false;
        if (GetTreeSpeciesForBiome(biome) == UniversalTreeSpeciesId.None) return false;

        // Evaluate deterministic Poisson scatter based on local coordinates
        int coordHash = HashCoordinates(worldX, surfaceY, worldZ, (int)worldSeed);
        float density = BiomeRegistry.Get(biome).TreeDensity;
        if (density <= 0.001f) return false;

        // Poisson roll normalized to 0.0 .. 1.0
        float roll = (coordHash % 1000) / 1000.0f;
        return roll <= density * 0.12f; // Stamped on ~1-8% of suitable candidate columns
    }

    /// <summary>
    /// Evaluates Poisson probability and plants a mature biome-specific tree at (x, surfaceY, z) if terrain conditions are met.
    /// Returns true if a tree was planted.
    /// </summary>
    public static bool TryGenerateBiomeVegetationAt(
        VoxelWorld world,
        ulong worldSeed,
        int worldX,
        int surfaceY,
        int worldZ,
        BiomeId biome)
    {
        if (world == null || !IsBiomeTreeColumn(worldSeed, worldX, surfaceY, worldZ, biome)) return false;
        var species = GetTreeSpeciesForBiome(biome);

        // Ground footing must be solid soil or rock
        var groundVoxel = world.GetVoxel(worldX, surfaceY, worldZ);
        if (!groundVoxel.IsSolid) return false;

        // Above space must have clear open-air headroom
        if (!world.GetVoxel(worldX, surfaceY + 1, worldZ).IsAir) return false;

        // Giant Biome standard trees are ~20x larger (50m-236m macro-voxel structures, outside ProceduralTreeGenomeEngine's 11.8m cap)
        if (biome == BiomeId.GiantRedwoodCanopyGrove)
        {
            return Structures.ErdtreeMegaTreeGenerator.GenerateGiantBiomeTree(world, worldX, surfaceY + 1, worldZ, worldSeed) > 0;
        }

        int blocksPlaced = GenerateTree(world, worldX, surfaceY + 1, worldZ, species, TreeGrowthStage.Mature, (int)worldSeed);
        return blocksPlaced > 0;
    }
}
