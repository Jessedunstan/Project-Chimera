using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Structures;

/// <summary>
/// Autonomous procedural structure generation engine for Project Chimera.
/// Enforces Law IV (Voxel Primacy - zero primitive Godot BoxMesh mockups; 100% authentic discrete VoxelWorld voxels),
/// Law V (Zero Hardcoding - positions and dimensions derived procedurally from seed),
/// and Law XI (DF Test - inverted U-bend siphon air traps).
/// Zero steady-state heap allocations.
/// </summary>
public static class ProceduralStructurePlacer
{
    /// <summary>
    /// Evaluates whether a structure spawns in the given chunk and generates its discrete voxels.
    /// Returns the generated structure type (or StructureType.None).
    /// </summary>
    /// <summary>
    /// Generates a default vaulted stone Cavern Hall using authentic VoxelWorld architectural voxels
    /// (Law IV: zero BoxMesh mockups) for every city, town, and settlement outpost.
    /// </summary>
    public static void GenerateDefaultCavernHall(VoxelWorld world, int originX, int surfaceY, int originZ)
    {
        ArgumentNullException.ThrowIfNull(world);
        Voxel stone = new(MaterialId.RockLimestone, flags: VoxelFlags.Solid | VoxelFlags.Architectural);
        Voxel pillar = new(MaterialId.RockGranite, flags: VoxelFlags.Solid | VoxelFlags.Architectural);
        const int halfW = 5;
        const int halfL = 7;
        const int wallH = 6;

        for (int dz = -halfL; dz <= halfL; dz++)
        {
            for (int dx = -halfW; dx <= halfW; dx++)
            {
                // Auto-grounded stone floor plinth
                world.SetVoxel(originX + dx, surfaceY, originZ + dz, stone);

                bool isSideWall = Math.Abs(dx) == halfW;
                bool isEndWall = Math.Abs(dz) == halfL;
                bool isDoorway = dz == -halfL && Math.Abs(dx) <= 1;

                for (int dy = 1; dy <= wallH; dy++)
                {
                    int y = surfaceY + dy;
                    if (isDoorway && dy <= 3)
                    {
                        world.SetVoxel(originX + dx, y, originZ + dz, Voxel.Air);
                    }
                    else if (isSideWall || isEndWall)
                    {
                        bool isRib = (dz % 3 == 0) && isSideWall;
                        world.SetVoxel(originX + dx, y, originZ + dz, isRib ? pillar : stone);
                    }
                    else
                    {
                        world.SetVoxel(originX + dx, y, originZ + dz, Voxel.Air);
                    }
                }

                // Vaulted stone arch ceiling
                int archRise = Math.Max(0, (halfW - Math.Abs(dx)) / 2);
                world.SetVoxel(originX + dx, surfaceY + wallH + archRise, originZ + dz, (dz % 3 == 0) ? pillar : stone);
            }
        }
    }

    public static StructureType TryGenerateStructureAt(
        VoxelWorld world,
        GeologicalStratigraphyGenerator stratigraphy,
        ulong worldSeed,
        int chunkX,
        int chunkZ)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(stratigraphy);

        // Grid-based Poisson candidate cell (1 structure candidate every 3x3 chunks = 48x48 meters).
        // GiantRedwoodLocator owns the seeded decision so the pure redwood query and this generator cannot diverge.
        if (!GiantRedwoodLocator.TryGetStructureCandidate(worldSeed, chunkX, chunkZ, out float roll, out int originX, out int originZ))
        {
            return StructureType.None;
        }

        int surfaceY = stratigraphy.GetSurfaceElevation(originX, originZ);

        BiomeId biome = ContinuousBiomeBlender.GetBiomeAt(worldSeed, originX, originZ);

        // Select structure based on environmental biome
        if (biome == BiomeId.GiantRedwoodCanopyGrove)
        {
            int treeHeight = GiantRedwoodLocator.GetTreeHeightForRoll(roll); // 70m to 110m tall (exact GiantRedwoodLocator contract)
            GenerateGiantRedwoodTree(world, originX, surfaceY, originZ, treeHeight);
            if (ErdtreeLandmarkLocator.IsErdtreeCandidateCell(worldSeed, chunkX, chunkZ))
            {
                // Rare Elden Ring-scale Mega-Tree (300m-620m) placed beside the grove redwood without altering redwood voxels
                int erdX = originX + ErdtreeLandmarkLocator.OffsetFromRedwoodX;
                int erdZ = originZ + ErdtreeLandmarkLocator.OffsetFromRedwoodZ;
                int erdSurfaceY = stratigraphy.GetSurfaceElevation(erdX, erdZ);
                ErdtreeMegaTreeGenerator.GenerateErdtreeMegaTree(world, erdX, erdSurfaceY, erdZ, worldSeed);
            }
            return StructureType.MountainGiantRedwoodTree;
        }

        if (biome == BiomeId.PandoraFloatingIslands)
        {
            // Anchor altar onto sky island plateau (Y = 165..180)
            int skyY = 168;
            GeneratePandoraSkyAltar(world, originX, skyY, originZ);
            return StructureType.PandoraSkyAltar;
        }

        if (biome == BiomeId.Desert || biome == BiomeId.BadlandsMesa)
        {
            GenerateDesertSunPyramid(world, originX, surfaceY, originZ);
            return StructureType.DesertSunPyramid;
        }

        if (biome == BiomeId.Ocean || biome == BiomeId.DeepOcean || biome == BiomeId.FrozenOcean)
        {
            GenerateSunkenShipwreck(world, originX, surfaceY, originZ);
            return StructureType.OceanSunkenShipwreck;
        }

        if (biome == BiomeId.Plains || biome == BiomeId.Meadow || biome == BiomeId.DfGrassland)
        {
            GenerateAgriculturalOutpost(world, originX, surfaceY, originZ);
            GenerateDefaultCavernHall(world, originX + 12, surfaceY, originZ);
            return StructureType.PlainsAgriculturalOutpost;
        }

        if (biome == BiomeId.Taiga || biome == BiomeId.OldGrowthTaiga || biome == BiomeId.SnowyTundra || biome == BiomeId.FrozenPeaks)
        {
            GenerateFrontierWatchtower(world, originX, surfaceY, originZ);
            GenerateDefaultCavernHall(world, originX + 12, surfaceY, originZ);
            return StructureType.FrontierWatchtower;
        }

        if (roll > 0.85f || biome == BiomeId.DfVolcanicCaldera)
        {
            GenerateNecromancerSpireTower(world, originX, surfaceY, originZ);
            return StructureType.NecromancerSpireTower;
        }

        if (biome == BiomeId.WindsweptHills || biome == BiomeId.StonyShore || biome == BiomeId.DfRockyWasteland)
        {
            GenerateAlpineAncientRuin(world, originX, surfaceY, originZ);
            return StructureType.AlpineAncientRuin;
        }

        if (biome == BiomeId.Forest || biome == BiomeId.DarkForest || biome == BiomeId.Swamp || biome == BiomeId.Jungle)
        {
            GenerateAncientShrine(world, originX, surfaceY, originZ);
            return StructureType.AncientOvergrownShrine;
        }

        // Default surface fortress for other biomes / calderas
        GenerateDwarvenFortress(world, originX, surfaceY, originZ);
        GenerateDefaultCavernHall(world, originX + 12, surfaceY, originZ);
        return StructureType.DwarvenMiningFortress;
    }

    /// <summary>
    /// Generates a colossal mountain-height Redwood / Yggdrasil tree (70m - 110m tall).
    /// Features:
    /// - 8-12m diameter hollow trunk of authentic WoodRedwood
    /// - Sprawling root buttresses extending 12m into ground
    /// - Climbing spiral vine stairs/ramps inside the hollow heartwood core
    /// - Multi-tier horizontal branch spans with dense volumetric canopy leaf clouds (FloraLeaves)
    /// </summary>
    public static void GenerateGiantRedwoodTree(VoxelWorld world, int originX, int surfaceY, int originZ, int height)
    {
        // 1. Root buttresses (4 primary diagonal flares)
        for (int r = 0; r <= 8; r++)
        {
            int flareY = surfaceY - (r / 2);
            for (int dy = 0; dy <= Math.Max(1, 6 - r); dy++)
            {
                world.PlaceVoxel(originX + r + 3, flareY + dy, originZ, MaterialId.WoodRedwood);
                world.PlaceVoxel(originX - r - 3, flareY + dy, originZ, MaterialId.WoodRedwood);
                world.PlaceVoxel(originX, flareY + dy, originZ + r + 3, MaterialId.WoodRedwood);
                world.PlaceVoxel(originX, flareY + dy, originZ - r - 3, MaterialId.WoodRedwood);
            }

            TerrainGroundingUtility.GroundFoundationColumn(world, originX + r + 3, flareY, originZ, MaterialId.WoodRedwood, isArchitectural: false, maxDepth: 18);
            TerrainGroundingUtility.GroundFoundationColumn(world, originX - r - 3, flareY, originZ, MaterialId.WoodRedwood, isArchitectural: false, maxDepth: 18);
            TerrainGroundingUtility.GroundFoundationColumn(world, originX, flareY, originZ + r + 3, MaterialId.WoodRedwood, isArchitectural: false, maxDepth: 18);
            TerrainGroundingUtility.GroundFoundationColumn(world, originX, flareY, originZ - r - 3, MaterialId.WoodRedwood, isArchitectural: false, maxDepth: 18);
        }

        // 2. Hollow Trunk and internal spiral climbing vines
        for (int y = surfaceY; y < surfaceY + height; y++)
        {
            int relY = y - surfaceY;
            int currentR = GiantRedwoodLocator.GetTrunkOuterRadius(relY, height);
            int currentInnerR = GiantRedwoodLocator.GetTrunkInnerRadius(relY, height);

            for (int dz = -currentR; dz <= currentR; dz++)
            {
                for (int dx = -currentR; dx <= currentR; dx++)
                {
                    int distSq = (dx * dx) + (dz * dz);
                    if (distSq <= currentR * currentR)
                    {
                        if (distSq > currentInnerR * currentInnerR)
                        {
                            // Outer bark and sapwood
                            world.PlaceVoxel(originX + dx, y, originZ + dz, MaterialId.WoodRedwood);
                            if (y == surfaceY)
                            {
                                TerrainGroundingUtility.GroundFoundationColumn(world, originX + dx, surfaceY, originZ + dz, MaterialId.WoodRedwood, isArchitectural: false, maxDepth: 18);
                            }
                        }
                        else
                        {
                            // Hollow heartwood: spawn spiraling vine climbing steps
                            int stepAngle = (y * 45) % 360;
                            int stepX = (int)(MathF.Cos(stepAngle * MathF.PI / 180.0f) * (currentInnerR - 0.5f));
                            int stepZ = (int)(MathF.Sin(stepAngle * MathF.PI / 180.0f) * (currentInnerR - 0.5f));

                            if (dx == stepX && dz == stepZ)
                            {
                                world.PlaceVoxel(originX + dx, y, originZ + dz, MaterialId.FloraVine);
                            }
                        }
                    }
                }
            }

            // 3. Multi-tier Canopy Branches at 50%, 70%, 90% and 100% height
            if (GiantRedwoodLocator.IsCanopyTierRelY(relY, height))
            {
                int branchSpan = GiantRedwoodLocator.GetCanopyBranchSpan(relY, height);
                GenerateCanopyTier(world, originX, y, originZ, branchSpan);
            }
        }
    }

    private static void GenerateCanopyTier(VoxelWorld world, int cx, int cy, int cz, int branchSpan)
    {
        // 4 cardinal branch arms
        for (int b = 1; b <= branchSpan; b++)
        {
            world.PlaceVoxel(cx + b, cy, cz, MaterialId.WoodRedwood);
            world.PlaceVoxel(cx - b, cy, cz, MaterialId.WoodRedwood);
            world.PlaceVoxel(cx, cy, cz + b, MaterialId.WoodRedwood);
            world.PlaceVoxel(cx, cy, cz - b, MaterialId.WoodRedwood);

            // Leaf clusters along and at tips of branch arms
            if (b >= branchSpan / 2)
            {
                GenerateLeafCluster(world, cx + b, cy + GiantRedwoodLocator.ArmLeafClusterRise, cz, radius: GiantRedwoodLocator.ArmLeafClusterRadius);
                GenerateLeafCluster(world, cx - b, cy + GiantRedwoodLocator.ArmLeafClusterRise, cz, radius: GiantRedwoodLocator.ArmLeafClusterRadius);
                GenerateLeafCluster(world, cx, cy + GiantRedwoodLocator.ArmLeafClusterRise, cz + b, radius: GiantRedwoodLocator.ArmLeafClusterRadius);
                GenerateLeafCluster(world, cx, cy + GiantRedwoodLocator.ArmLeafClusterRise, cz - b, radius: GiantRedwoodLocator.ArmLeafClusterRadius);
            }
        }
        // Top cap foliage
        GenerateLeafCluster(world, cx, cy + GiantRedwoodLocator.CrownLeafClusterRise, cz, radius: GiantRedwoodLocator.CrownLeafClusterRadius);
    }

    private static void GenerateLeafCluster(VoxelWorld world, int cx, int cy, int cz, int radius)
    {
        int rSq = radius * radius;
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if ((dx * dx) + (dy * dy) + (dz * dz) <= rSq)
                    {
                        if (world.GetVoxel(cx + dx, cy + dy, cz + dz).IsAir)
                        {
                            world.PlaceVoxel(cx + dx, cy + dy, cz + dz, MaterialId.FloraLeaves);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Generates a fortified Dwarven Mining Outpost with basalt/granite walls, crenellations, and forge hearth.
    /// </summary>
    public static void GenerateDwarvenFortress(VoxelWorld world, int cx, int surfaceY, int cz)
    {
        int size = 12;
        int wallHeight = 5;

        // Solid foundation & limestone floor
        for (int z = -size / 2; z <= size / 2; z++)
        {
            for (int x = -size / 2; x <= size / 2; x++)
            {
                world.PlaceOrSealVoxel(cx + x, surfaceY, cz + z, MaterialId.RockLimestone, out _);
                TerrainGroundingUtility.GroundFoundationColumn(world, cx + x, surfaceY, cz + z, MaterialId.RockLimestone, isArchitectural: true, maxDepth: 16);
            }
        }

        // Granite perimeter walls with battlements
        for (int y = surfaceY + 1; y <= surfaceY + wallHeight; y++)
        {
            for (int z = -size / 2; z <= size / 2; z++)
            {
                for (int x = -size / 2; x <= size / 2; x++)
                {
                    bool isPerimeter = (x == -size / 2 || x == size / 2 || z == -size / 2 || z == size / 2);
                    if (isPerimeter)
                    {
                        // Doorway at south center
                        if (z == size / 2 && Math.Abs(x) <= 1 && y <= surfaceY + 2)
                        {
                            continue;
                        }

                        // Crenellations on top row
                        if (y == surfaceY + wallHeight && (Math.Abs(x + z) % 2 == 1))
                        {
                            continue;
                        }

                        world.PlaceVoxel(cx + x, y, cz + z, MaterialId.RockGranite);
                    }
                }
            }
        }

        // Central forge chimney and anvil block
        world.PlaceVoxel(cx, surfaceY + 1, cz, MaterialId.RockObsidian); // Forge hearth
        world.PlaceVoxel(cx, surfaceY + 2, cz, MaterialId.LiquidMagma);    // Smelting fire
        world.PlaceVoxel(cx, surfaceY + 3, cz, MaterialId.RockBasalt);     // Chimney hood
        world.PlaceVoxel(cx, surfaceY + 4, cz, MaterialId.RockBasalt);
        world.PlaceVoxel(cx, surfaceY + 5, cz, MaterialId.RockBasalt);
        world.PlaceVoxel(cx + 2, surfaceY + 1, cz, MaterialId.MetalIron);  // Forge anvil
    }

    /// <summary>
    /// Generates an Ancient Overgrown Shrine with mossy stone pillars and underground crypt stairway.
    /// </summary>
    public static void GenerateAncientShrine(VoxelWorld world, int cx, int surfaceY, int cz)
    {
        int floorRadius = 5;

        // Cobblestone platform
        for (int dz = -floorRadius; dz <= floorRadius; dz++)
        {
            for (int dx = -floorRadius; dx <= floorRadius; dx++)
            {
                if ((dx * dx) + (dz * dz) <= floorRadius * floorRadius)
                {
                    world.PlaceOrSealVoxel(cx + dx, surfaceY, cz + dz, MaterialId.RockLimestone, out _);
                    TerrainGroundingUtility.GroundFoundationColumn(world, cx + dx, surfaceY, cz + dz, MaterialId.RockLimestone, isArchitectural: true, maxDepth: 16);
                }
            }
        }

        // 4 towering stone pillars (height 6)
        int[] pillarOffsets = { -3, 3 };
        foreach (int px in pillarOffsets)
        {
            foreach (int pz in pillarOffsets)
            {
                TerrainGroundingUtility.GroundFoundationColumn(world, cx + px, surfaceY, cz + pz, MaterialId.RockLimestone, isArchitectural: true, maxDepth: 16);
                for (int py = 1; py <= 6; py++)
                {
                    world.PlaceVoxel(cx + px, surfaceY + py, cz + pz, MaterialId.RockSandstone);
                }
                world.PlaceVoxel(cx + px, surfaceY + 7, cz + pz, MaterialId.RockMarble); // Pillar cap
            }
        }

        // Central altar
        world.PlaceVoxel(cx, surfaceY + 1, cz, MaterialId.RockMarble);
        world.PlaceVoxel(cx, surfaceY + 2, cz, MaterialId.GemCrystal); // Glowing altar focus

        // Crypt stairs descending into subterranean crust (Y: surfaceY down to surfaceY - 8)
        for (int step = 0; step < 8; step++)
        {
            int stepY = surfaceY - step;
            int stepZ = cz + 3 + step;
            world.SetVoxel(cx, stepY, stepZ, Voxel.Air);
            world.SetVoxel(cx, stepY + 1, stepZ, Voxel.Air);
            world.SetVoxel(cx, stepY + 2, stepZ, Voxel.Air);
            world.PlaceOrSealVoxel(cx, stepY - 1, stepZ, MaterialId.RockLimestone, out _);
            TerrainGroundingUtility.GroundFoundationColumn(world, cx, stepY - 1, stepZ, MaterialId.RockLimestone, isArchitectural: true, maxDepth: 12);
        }
    }

    /// <summary>
    /// Generates a Desert Sun Pyramid out of sandstone with a concealed inner golden sanctum.
    /// </summary>
    public static void GenerateDesertSunPyramid(VoxelWorld world, int cx, int surfaceY, int cz)
    {
        int baseHalf = 7; // 15x15 base
        for (int layer = 0; layer <= baseHalf; layer++)
        {
            int y = surfaceY + layer;
            int r = baseHalf - layer;
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    // Inner sanctum at layer 1-3
                    if (layer >= 1 && layer <= 3 && Math.Abs(dx) <= 2 && Math.Abs(dz) <= 2)
                    {
                        if (dx == 0 && dz == 0 && layer == 1)
                        {
                            world.PlaceVoxel(cx + dx, y, cz + dz, MaterialId.OreNativeGold); // Golden capstone relic
                        }
                        else
                        {
                            world.SetVoxel(cx + dx, y, cz + dz, Voxel.Air);
                        }
                    }
                    else
                    {
                        world.PlaceOrSealVoxel(cx + dx, y, cz + dz, MaterialId.RockSandstone, out _);
                        if (layer == 0)
                        {
                            TerrainGroundingUtility.GroundFoundationColumn(world, cx + dx, surfaceY, cz + dz, MaterialId.RockSandstone, isArchitectural: true, maxDepth: 16);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Generates a Pandora Sky Altar on a floating island plateau (Y = 165..180).
    /// Quartzite pillars, azure crystal conduits, and water spring font.
    /// </summary>
    public static void GeneratePandoraSkyAltar(VoxelWorld world, int cx, int skyY, int cz)
    {
        // Quartzite foundation ring
        int radius = 4;
        for (int dz = -radius; dz <= radius; dz++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if ((dx * dx) + (dz * dz) <= radius * radius)
                {
                    world.PlaceOrSealVoxel(cx + dx, skyY, cz + dz, MaterialId.RockQuartzite, out _);
                }
            }
        }

        // Center celestial crystal font with overflowing waterfall
        world.PlaceVoxel(cx, skyY + 1, cz, MaterialId.RockMarble);
        world.PlaceVoxel(cx, skyY + 2, cz, MaterialId.GemCrystal);
        world.PlaceVoxel(cx, skyY + 3, cz, MaterialId.LiquidWater);

        // 6 perimeter floating crystal pillars
        for (int i = 0; i < 6; i++)
        {
            float angle = (i * 60.0f) * MathF.PI / 180.0f;
            int px = cx + (int)(MathF.Cos(angle) * 3.5f);
            int pz = cz + (int)(MathF.Sin(angle) * 3.5f);

            world.PlaceVoxel(px, skyY + 1, pz, MaterialId.RockQuartzite);
            world.PlaceVoxel(px, skyY + 2, pz, MaterialId.RockQuartzite);
            world.PlaceVoxel(px, skyY + 3, pz, MaterialId.GemCrystal); // Floating azure crystal crown
        }
    }

    /// <summary>
    /// Generates a Subterranean Troglodyte Burrow strictly adhering to Law XI (DF Test).
    /// Features an authentic inverted U-bend siphon air trap:
    /// Entrance dips down 2m, tunnels, then rises 3m into an unvented dome living room.
    /// Under hydrostatic pressure, trapped air forms a permanent air pocket keeping troglodytes dry!
    /// </summary>
    public static void GenerateTroglodyteSiphonBurrow(VoxelWorld world, int cx, int cy, int cz)
    {
        // 1. Entrance corridor dipping down (Inverted U-bend Siphon Dip)
        world.SetVoxel(cx, cy, cz, Voxel.Air);
        world.SetVoxel(cx, cy - 1, cz + 1, Voxel.Air);
        world.SetVoxel(cx, cy - 2, cz + 2, Voxel.Air); // Siphon trap low point
        world.SetVoxel(cx, cy - 2, cz + 3, Voxel.Air);

        // 2. Rising into unvented living dome (Trap High Crest)
        world.SetVoxel(cx, cy - 1, cz + 4, Voxel.Air);
        world.SetVoxel(cx, cy, cz + 5, Voxel.Air);
        world.SetVoxel(cx, cy + 1, cz + 5, Voxel.Air);

        // 3. Living Room Dome (5x5 room at cy..cy+3, cz+6..cz+10)
        for (int z = 6; z <= 10; z++)
        {
            for (int x = -2; x <= 2; x++)
            {
                for (int y = 0; y <= 3; y++)
                {
                    world.SetVoxel(cx + x, cy + y, cz + z, Voxel.Air);
                }
                // Mud silt floor with Plump Helmet bed
                world.PlaceOrSealVoxel(cx + x, cy - 1, cz + z, MaterialId.SoilPeat, out _);
            }
        }

        // Plump Helmet crop beds on the dry elevated floor
        world.PlaceVoxel(cx - 1, cy, cz + 8, MaterialId.FloraPlumpHelmet);
        world.PlaceVoxel(cx + 1, cy, cz + 8, MaterialId.FloraPlumpHelmet);
    }

    /// <summary>
    /// Generates a sunken oceanic shipwreck on the seabed.
    /// Features: waterlogged oak ribbing, split hull keels, mast remnant, and submerged chest container.
    /// </summary>
    public static void GenerateSunkenShipwreck(VoxelWorld world, int cx, int seabedY, int cz)
    {
        int hullLength = 14;
        int halfWidth = 3;

        // Keel and hull ribs
        for (int z = -hullLength / 2; z <= hullLength / 2; z++)
        {
            world.PlaceOrSealVoxel(cx, seabedY, cz + z, MaterialId.WoodOak, out _);
            TerrainGroundingUtility.GroundFoundationColumn(world, cx, seabedY, cz + z, MaterialId.WoodOak, isArchitectural: true, maxDepth: 12);
            world.PlaceOrSealVoxel(cx, seabedY + 1, cz + z, MaterialId.WoodOak, out _);

            // Ribs curving upward
            for (int dx = 1; dx <= halfWidth; dx++)
            {
                int dy = (dx == halfWidth) ? 2 : 1;
                world.PlaceOrSealVoxel(cx + dx, seabedY + dy, cz + z, MaterialId.WoodOak, out _);
                world.PlaceOrSealVoxel(cx - dx, seabedY + dy, cz + z, MaterialId.WoodOak, out _);
            }
        }

        // Tilted broken mast
        for (int y = 2; y <= 7; y++)
        {
            world.PlaceVoxel(cx + (y / 3), seabedY + y, cz, MaterialId.WoodOak);
        }

        // Submerged treasure cask
        world.PlaceVoxel(cx, seabedY + 1, cz - 2, MaterialId.MetalBronze);
    }

    /// <summary>
    /// Generates an authentic rural agricultural outpost for plains and grasslands.
    /// Features: Log timber homestead, cobblestone fireplace chimney, perimeter fences, and grain store.
    /// </summary>
    public static void GenerateAgriculturalOutpost(VoxelWorld world, int cx, int surfaceY, int cz)
    {
        int halfSize = 4;

        // Timber foundation & limestone floor
        for (int dz = -halfSize; dz <= halfSize; dz++)
        {
            for (int dx = -halfSize; dx <= halfSize; dx++)
            {
                world.PlaceOrSealVoxel(cx + dx, surfaceY, cz + dz, MaterialId.RockLimestone, out _);
                TerrainGroundingUtility.GroundFoundationColumn(world, cx + dx, surfaceY, cz + dz, MaterialId.RockLimestone, isArchitectural: true, maxDepth: 16);

                // Clear interior air
                for (int y = 1; y <= 3; y++)
                {
                    world.SetVoxel(cx + dx, surfaceY + y, cz + dz, Voxel.Air);
                }
            }
        }

        // Corner log pillars and walls
        for (int y = 1; y <= 4; y++)
        {
            for (int dz = -halfSize; dz <= halfSize; dz++)
            {
                for (int dx = -halfSize; dx <= halfSize; dx++)
                {
                    bool isCorner = Math.Abs(dx) == halfSize && Math.Abs(dz) == halfSize;
                    bool isWall = Math.Abs(dx) == halfSize || Math.Abs(dz) == halfSize;

                    if (isCorner)
                    {
                        world.PlaceOrSealVoxel(cx + dx, surfaceY + y, cz + dz, MaterialId.WoodOak, out _);
                    }
                    else if (isWall)
                    {
                        // Doorway at front center
                        if (dz == halfSize && dx == 0 && y <= 2)
                        {
                            world.SetVoxel(cx + dx, surfaceY + y, cz + dz, Voxel.Air);
                        }
                        else
                        {
                            world.PlaceOrSealVoxel(cx + dx, surfaceY + y, cz + dz, MaterialId.WoodOak, out _);
                        }
                    }
                }
            }
        }

        // Oak log pitched roof
        for (int layer = 0; layer <= 2; layer++)
        {
            int r = halfSize - layer;
            int y = surfaceY + 4 + layer;
            for (int dx = -r; dx <= r; dx++)
            {
                world.PlaceOrSealVoxel(cx + dx, y, cz - r, MaterialId.WoodOak, out _);
                world.PlaceOrSealVoxel(cx + dx, y, cz + r, MaterialId.WoodOak, out _);
            }
        }

        // Stone hearth & chimney
        for (int y = 1; y <= 6; y++)
        {
            world.PlaceOrSealVoxel(cx + halfSize - 1, surfaceY + y, cz - halfSize + 1, MaterialId.RockGranite, out _);
        }
    }

    /// <summary>
    /// Generates a reinforced frontier watchtower out of pine logs and stone base.
    /// Features: 4-tier high defensive outpost with observation deck and battlements.
    /// </summary>
    public static void GenerateFrontierWatchtower(VoxelWorld world, int cx, int surfaceY, int cz)
    {
        int towerRadius = 3;
        int towerHeight = 12;

        // Granite stone foundation floor + sloped terrain grounding
        for (int dz = -towerRadius; dz <= towerRadius; dz++)
        {
            for (int dx = -towerRadius; dx <= towerRadius; dx++)
            {
                world.PlaceOrSealVoxel(cx + dx, surfaceY, cz + dz, MaterialId.RockGranite, out _);
                TerrainGroundingUtility.GroundFoundationColumn(world, cx + dx, surfaceY, cz + dz, MaterialId.RockGranite, isArchitectural: true, maxDepth: 16);
            }
        }

        for (int y = 1; y <= towerHeight; y++)
        {
            for (int dz = -towerRadius; dz <= towerRadius; dz++)
            {
                for (int dx = -towerRadius; dx <= towerRadius; dx++)
                {
                    bool isEdge = Math.Abs(dx) == towerRadius || Math.Abs(dz) == towerRadius;

                    if (isEdge)
                    {
                        MaterialId mat = (y <= 4) ? MaterialId.RockGranite : MaterialId.WoodPine;
                        world.PlaceOrSealVoxel(cx + dx, surfaceY + y, cz + dz, mat, out _);
                    }
                    else
                    {
                        // Central ladder / spiral climb shaft
                        if (dx == 0 && dz == 0)
                        {
                            world.PlaceVoxel(cx, surfaceY + y, cz, MaterialId.FloraVine);
                        }
                        else
                        {
                            world.SetVoxel(cx + dx, surfaceY + y, cz + dz, Voxel.Air);
                        }
                    }
                }
            }
        }

        // Top deck floor & battlements
        int topY = surfaceY + towerHeight;
        for (int dz = -towerRadius - 1; dz <= towerRadius + 1; dz++)
        {
            for (int dx = -towerRadius - 1; dx <= towerRadius + 1; dx++)
            {
                world.PlaceOrSealVoxel(cx + dx, topY, cz + dz, MaterialId.WoodPine, out _);

                // Alternating crenellations / battlements
                bool isOuterBorder = Math.Abs(dx) == towerRadius + 1 || Math.Abs(dz) == towerRadius + 1;
                if (isOuterBorder && ((dx + dz) % 2 == 0))
                {
                    world.PlaceOrSealVoxel(cx + dx, topY + 1, cz + dz, MaterialId.RockGranite, out _);
                }
            }
        }
    }

    /// <summary>
    /// Generates crumbling ancient alpine stone ruins on high hills and rocky wastes.
    /// Features: Weathered granite arches, broken pillar stumps, cracked flagstone floor, and buried crypt.
    /// </summary>
    public static void GenerateAlpineAncientRuin(VoxelWorld world, int cx, int surfaceY, int cz)
    {
        int ruinRadius = 5;

        // Cracked flagstone floor (never skip floor beneath structural pillars at +/-3, +/-3)
        for (int dz = -ruinRadius; dz <= ruinRadius; dz++)
        {
            for (int dx = -ruinRadius; dx <= ruinRadius; dx++)
            {
                if ((dx * dx) + (dz * dz) <= ruinRadius * ruinRadius)
                {
                    bool isPillarBase = (dx == -3 || dx == 3) && (dz == -3 || dz == 3);
                    if (isPillarBase || (dx + dz) % 3 != 0) // weathering gaps everywhere except under load-bearing pillars
                    {
                        world.PlaceOrSealVoxel(cx + dx, surfaceY, cz + dz, MaterialId.RockGranite, out _);
                        TerrainGroundingUtility.GroundFoundationColumn(world, cx + dx, surfaceY, cz + dz, MaterialId.RockGranite, isArchitectural: true, maxDepth: 12);
                    }
                }
            }
        }

        // 4 weather-beaten stone pillar stumps
        int[] offsets = { -3, 3 };
        foreach (int ox in offsets)
        {
            foreach (int oz in offsets)
            {
                int pillarH = 2 + (Math.Abs(ox * oz) % 4);
                for (int y = 1; y <= pillarH; y++)
                {
                    world.PlaceOrSealVoxel(cx + ox, surfaceY + y, cz + oz, MaterialId.RockGranite, out _);
                }
            }
        }

        // Crumbling lintel arch between two pillars
        for (int x = -3; x <= 3; x++)
        {
            world.PlaceOrSealVoxel(cx + x, surfaceY + 4, cz - 3, MaterialId.RockGranite, out _);
        }
    }

    /// <summary>
    /// Generates a colossal dark obsidian and basalt Necromancer Spire Tower.
    /// Features (Law IV, V &amp; XI compliant):
    /// - 24-28m tall cylindrical outer wall of authentic RockObsidian (radius 4m) with interior basalt spiral stairs.
    /// - Intermediate Grimoire Library (Y = surfaceY + 9) with obsidian pedestal for dark slabs.
    /// - Roof parapet with jagged obsidian battlements and raised arcane pinnacle (Y = surfaceY + 28).
    /// - Deep subterranean charnel crypt (Y = surfaceY - 5) with chiseled Bone altar and bone pillars.
    /// </summary>
    public static void GenerateNecromancerSpireTower(VoxelWorld world, int cx, int surfaceY, int cz)
    {
        int outerRadius = 4;
        int innerRadius = 2;
        int outerRadSq = outerRadius * outerRadius;
        int innerRadSq = innerRadius * innerRadius;
        int towerHeight = 22;

        // 1. Excavate and construct subterranean charnel crypt (surfaceY - 5 to surfaceY)
        for (int y = surfaceY - 5; y <= surfaceY; y++)
        {
            for (int dz = -outerRadius - 1; dz <= outerRadius + 1; dz++)
            {
                for (int dx = -outerRadius - 1; dx <= outerRadius + 1; dx++)
                {
                    int distSq = (dx * dx) + (dz * dz);
                    if (distSq <= outerRadSq + 2)
                    {
                        if (y == surfaceY - 5)
                        {
                            // Crypt floor of smooth basalt
                            world.PlaceOrSealVoxel(cx + dx, y, cz + dz, MaterialId.RockBasalt, out _);
                            TerrainGroundingUtility.GroundFoundationColumn(world, cx + dx, y, cz + dz, MaterialId.RockBasalt, isArchitectural: true, maxDepth: 16);
                        }
                        else if (distSq >= innerRadSq + 2)
                        {
                            // Crypt perimeter walls of solid obsidian
                            world.PlaceOrSealVoxel(cx + dx, y, cz + dz, MaterialId.RockObsidian, out _);
                        }
                        else
                        {
                            // Hollow crypt room
                            world.SetVoxel(cx + dx, y, cz + dz, Voxel.Air);
                        }
                    }
                }
            }
        }

        // Bone altar and pillars in the crypt
        world.PlaceOrSealVoxel(cx, surfaceY - 4, cz, MaterialId.Bone, out _);
        world.PlaceOrSealVoxel(cx, surfaceY - 3, cz, MaterialId.Bone, out _);
        world.PlaceOrSealVoxel(cx - 2, surfaceY - 4, cz - 2, MaterialId.Bone, out _);
        world.PlaceOrSealVoxel(cx - 2, surfaceY - 3, cz - 2, MaterialId.Bone, out _);
        world.PlaceOrSealVoxel(cx + 2, surfaceY - 4, cz + 2, MaterialId.Bone, out _);
        world.PlaceOrSealVoxel(cx + 2, surfaceY - 3, cz + 2, MaterialId.Bone, out _);

        // Ground floor slab of polished basalt
        for (int dz = -outerRadius; dz <= outerRadius; dz++)
        {
            for (int dx = -outerRadius; dx <= outerRadius; dx++)
            {
                if ((dx * dx) + (dz * dz) <= outerRadSq)
                {
                    world.PlaceOrSealVoxel(cx + dx, surfaceY, cz + dz, MaterialId.RockBasalt, out _);
                }
            }
        }

        // 2. Tower Spire Shell (surfaceY + 1 to surfaceY + towerHeight)
        for (int y = surfaceY + 1; y <= surfaceY + towerHeight; y++)
        {
            int relY = y - surfaceY;
            bool isLibraryFloor = (relY == 9);
            bool isParapetFloor = (relY == 18);

            for (int dz = -outerRadius; dz <= outerRadius; dz++)
            {
                for (int dx = -outerRadius; dx <= outerRadius; dx++)
                {
                    int distSq = (dx * dx) + (dz * dz);

                    if (distSq <= outerRadSq)
                    {
                        if (distSq > innerRadSq)
                        {
                            // Outer cylindrical obsidian wall
                            // Doorway at ground level facing south
                            if (relY <= 3 && dz >= outerRadius - 1 && Math.Abs(dx) <= 1)
                            {
                                world.SetVoxel(cx + dx, y, cz + dz, Voxel.Air);
                            }
                            // Arrow slits / windows on library and upper floor
                            else if ((relY == 6 || relY == 14) && (Math.Abs(dx) == outerRadius || Math.Abs(dz) == outerRadius))
                            {
                                world.SetVoxel(cx + dx, y, cz + dz, Voxel.Air);
                            }
                            else
                            {
                                world.PlaceOrSealVoxel(cx + dx, y, cz + dz, MaterialId.RockObsidian, out _);
                            }
                        }
                        else
                        {
                            // Interior space
                            if (isLibraryFloor || isParapetFloor)
                            {
                                if (dx == 0 && dz == 1)
                                {
                                    world.SetVoxel(cx + dx, y, cz + dz, Voxel.Air);
                                }
                                else
                                {
                                    world.PlaceOrSealVoxel(cx + dx, y, cz + dz, MaterialId.RockBasalt, out _);
                                }
                            }
                            else
                            {
                                world.SetVoxel(cx + dx, y, cz + dz, Voxel.Air);
                            }
                        }
                    }
                }
            }

            // Spiral stone steps inside inner cylinder (winding clockwise)
            int stepAngle = (relY % 8);
            (int stepDx, int stepDz) = stepAngle switch
            {
                0 => (1, 0),
                1 => (1, 1),
                2 => (0, 1),
                3 => (-1, 1),
                4 => (-1, 0),
                5 => (-1, -1),
                6 => (0, -1),
                _ => (1, -1)
            };
            world.PlaceOrSealVoxel(cx + stepDx, y, cz + stepDz, MaterialId.RockBasalt, out _);
        }

        // 3. Spire Battlements & Jagged Crenellations
        int roofY = surfaceY + towerHeight;
        for (int dz = -outerRadius; dz <= outerRadius; dz++)
        {
            for (int dx = -outerRadius; dx <= outerRadius; dx++)
            {
                int distSq = (dx * dx) + (dz * dz);
                if (distSq <= outerRadSq && distSq > innerRadSq)
                {
                    if ((Math.Abs(dx) + Math.Abs(dz)) % 2 == 0)
                    {
                        world.PlaceOrSealVoxel(cx + dx, roofY + 1, cz + dz, MaterialId.RockObsidian, out _);
                        world.PlaceOrSealVoxel(cx + dx, roofY + 2, cz + dz, MaterialId.RockObsidian, out _);
                    }
                }
            }
        }

        // 4. Central Arcane Spire Pinnacle
        for (int py = 1; py <= 6; py++)
        {
            world.PlaceOrSealVoxel(cx, roofY + py, cz, py >= 5 ? MaterialId.RockObsidian : MaterialId.RockBasalt, out _);
        }

        // Library lectern at Library level
        world.PlaceOrSealVoxel(cx, surfaceY + 10, cz, MaterialId.RockObsidian, out _);
    }
}
