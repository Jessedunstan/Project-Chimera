using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structures;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Voxels;

/// <summary>
/// Phase 2B verification (Zero-Floating Roots, Supports &amp; Foundations):
/// Verifies <see cref="TerrainGroundingUtility"/>, all sloped structure stampers in
/// <see cref="ProceduralStructurePlacer"/>, <see cref="VoxelShelterBuilder.ConstructShelter"/>,
/// and <see cref="NaturalForestPlacementEngine.TryEvaluateCellCandidate"/> on ~30°-35° slopes.
/// </summary>
public sealed class TerrainGroundingTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;
    private readonly ITestOutputHelper _output;

    public TerrainGroundingTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// Creates a deterministic sloped natural terrain world (<see cref="MaterialId.RockGranite"/> sub-surface
    /// capped with <see cref="MaterialId.SoilLoam"/>). Slope angle is atan(sqrt(slopeX^2 + slopeZ^2)).
    /// At (originX, originZ), top natural solid surface sits at (int)MathF.Floor(baseY).
    /// </summary>
    private static VoxelWorld CreateSlopedNaturalTerrainWorld(
        int minX,
        int maxX,
        int minZ,
        int maxZ,
        int originX,
        int originZ,
        float baseY,
        float slopeX,
        float slopeZ)
    {
        var world = new VoxelWorld();
        for (int z = minZ; z <= maxZ; z++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                int topY = (int)MathF.Floor(baseY + (slopeX * (x - originX)) + (slopeZ * (z - originZ)));
                for (int y = 0; y <= topY; y++)
                {
                    MaterialId mat = y == topY ? MaterialId.SoilLoam : MaterialId.RockGranite;
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(mat));
                }
            }
        }

        return world;
    }

    private static bool IsNaturalTerrainMaterial(MaterialId mat) =>
        mat == MaterialId.RockGranite ||
        mat == MaterialId.SoilLoam ||
        mat == MaterialId.RockSlade;

    /// <summary>
    /// Scans straight down from <paramref name="baseY"/> - 1 in column (<paramref name="x"/>, <paramref name="z"/>)
    /// until reaching natural solid terrain whose smooth SDF density meets <see cref="SmoothVoxelSdfEvaluator.IsoLevel"/>.
    /// Fails if any air or fluid gap exists beneath the base/floor/buttress/pier voxel.
    /// </summary>
    private static int AssertColumnGroundedToSmoothSdf(
        VoxelWorld world,
        int x,
        int baseY,
        int z,
        int maxScanDepth,
        string context)
    {
        Voxel baseVoxel = world.GetVoxel(x, baseY, z);
        Assert.True(baseVoxel.IsSolid, $"{context}: base/pier voxel at ({x}, {baseY}, {z}) is not solid (Material={baseVoxel.Material}).");

        int minScanY = Math.Max(1, baseY - maxScanDepth);
        int anchorY = -1;

        for (int py = baseY - 1; py >= minScanY; py--)
        {
            Voxel v = world.GetVoxel(x, py, z);
            Assert.True(v.IsSolid, $"{context}: floating air/fluid gap at ({x}, {py}, {z}) beneath baseY={baseY} (Material={v.Material}).");

            if (!v.IsArchitectural && IsNaturalTerrainMaterial(v.Material))
            {
                float density = SmoothVoxelSdfEvaluator.SampleDensity(world, null, x + 0.5f, py + 0.5f, z + 0.5f);
                if (v.Material == MaterialId.RockSlade || density >= SmoothVoxelSdfEvaluator.IsoLevel)
                {
                    anchorY = py;
                    break;
                }
            }
        }

        Assert.True(anchorY >= minScanY, $"{context}: column ({x}, {z}) from baseY={baseY} never reached smooth-SDF solid natural terrain within {maxScanDepth}m.");
        return anchorY;
    }

    [Fact]
    public void GroundFoundationColumn_OnSteep33DegreeSlope_ReachesSmoothSdfWithZeroAirGaps()
    {
        // slopeX = -0.65 => atan(0.65) = 33.02 degrees
        const int originX = 16;
        const int originZ = 16;
        const int floorY = 48;
        var world = CreateSlopedNaturalTerrainWorld(
            minX: 8, maxX: 36,
            minZ: 8, maxZ: 24,
            originX: originX, originZ: originZ,
            baseY: floorY,
            slopeX: -0.65f,
            slopeZ: 0.0f);

        // Overhanging downhill positions x = 17..28 (drops up to ~7.8m below floorY)
        for (int x = originX + 1; x <= originX + 12; x++)
        {
            world.SetVoxel(x, floorY, originZ, Voxel.CreateArchitectural(MaterialId.RockLimestone));
            TerrainGroundingUtility.GroundFoundationColumn(
                world,
                x,
                floorY,
                originZ,
                MaterialId.RockLimestone,
                isArchitectural: true,
                maxDepth: 16);

            // Locate expected smooth-SDF anchor in natural terrain
            int anchorY = -1;
            for (int py = floorY - 1; py >= floorY - 16; py--)
            {
                Voxel v = world.GetVoxel(x, py, originZ);
                if (v.IsSolid && !v.IsArchitectural)
                {
                    float density = SmoothVoxelSdfEvaluator.SampleDensity(world, null, x + 0.5f, py + 0.5f, originZ + 0.5f);
                    if (density >= SmoothVoxelSdfEvaluator.IsoLevel)
                    {
                        anchorY = py;
                        break;
                    }
                }
            }

            Assert.True(anchorY >= 2, $"Expected smooth-SDF natural anchor for downhill x={x}.");
            float anchorDensity = SmoothVoxelSdfEvaluator.SampleDensity(world, null, x + 0.5f, anchorY + 0.5f, originZ + 0.5f);
            Assert.True(anchorDensity >= SmoothVoxelSdfEvaluator.IsoLevel, $"Anchor ({x}, {anchorY}, {originZ}) SDF density {anchorDensity} < IsoLevel.");

            for (int py = floorY - 1; py >= anchorY + 1; py--)
            {
                Voxel col = world.GetVoxel(x, py, originZ);
                Assert.True(col.IsSolid, $"Air gap detected at ({x}, {py}, {originZ}) above anchorY={anchorY}.");
            }
        }
    }

    [Fact]
    public void GroundFoundationColumn_OverEmptyVoidOrOutOfRangeTerrain_PlacesZeroStalactites()
    {
        // Case 1: Completely empty VoxelWorld
        var emptyWorld = new VoxelWorld();
        TerrainGroundingUtility.GroundFoundationColumn(emptyWorld, 8, 40, 8, MaterialId.RockLimestone, maxDepth: 16);
        for (int y = 0; y <= 45; y++)
        {
            Assert.True(emptyWorld.GetVoxel(8, y, 8).IsAir, $"Unexpected dangling stalactite voxel at y={y} over empty void.");
        }

        // Case 2: Solid floor far below maxDepth (y = 0..10 while floorY = 40, maxDepth = 16 -> minY = 24)
        var chasmWorld = new VoxelWorld();
        for (int z = 4; z <= 12; z++)
        {
            for (int x = 4; x <= 12; x++)
            {
                for (int y = 0; y <= 10; y++)
                {
                    chasmWorld.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
                }
            }
        }

        TerrainGroundingUtility.GroundFoundationColumn(chasmWorld, 8, 40, 8, MaterialId.RockLimestone, maxDepth: 16);
        for (int y = 11; y <= 40; y++)
        {
            Assert.True(chasmWorld.GetVoxel(8, y, 8).IsAir, $"Unexpected dangling stalactite voxel at y={y} above deep chasm.");
        }
    }

    [Fact]
    public void TerrainGroundingUtility_SteadyState_AllocatesZeroBytes()
    {
        const int x = 16;
        const int z = 16;
        const int floorY = 48;

        var world = CreateSlopedNaturalTerrainWorld(
            minX: 10, maxX: 22,
            minZ: 10, maxZ: 22,
            originX: 12, originZ: 16,
            baseY: floorY,
            slopeX: -0.65f,
            slopeZ: 0.0f);

        // Pre-touch target chunks and warm up JIT
        world.SetVoxel(x, floorY, z, Voxel.CreateArchitectural(MaterialId.RockLimestone));
        TerrainGroundingUtility.GroundFoundationColumn(world, x, floorY, z, MaterialId.RockLimestone, isArchitectural: true, maxDepth: 16);

        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        float minElevWarm = TerrainGroundingUtility.SampleMinFootprintElevation(stratigraphy, 128.5f, -64.25f, 3.5f);
        Assert.False(float.IsNaN(minElevWarm));

        // Reset only the filled architectural air cells above terrain, keeping chunks resident
        static void ClearArchitecturalColumn(VoxelWorld w, int cx, int cy, int cz)
        {
            for (int py = cy - 1; py >= cy - 16; py--)
            {
                if (w.GetVoxel(cx, py, cz).IsArchitectural)
                {
                    w.SetVoxel(cx, py, cz, Voxel.Air);
                }
            }
        }

        // Warm up clear + ground cycle
        ClearArchitecturalColumn(world, x, floorY, z);
        TerrainGroundingUtility.GroundFoundationColumn(world, x, floorY, z, MaterialId.RockLimestone, isArchitectural: true, maxDepth: 16);

        long beforeGround = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            ClearArchitecturalColumn(world, x, floorY, z);
            TerrainGroundingUtility.GroundFoundationColumn(world, x, floorY, z, MaterialId.RockLimestone, isArchitectural: true, maxDepth: 16);
        }
        long groundAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeGround;
        Assert.Equal(0L, groundAlloc);

        long beforeFootprint = GC.GetAllocatedBytesForCurrentThread();
        float sink = 0.0f;
        for (int i = 0; i < 1000; i++)
        {
            sink += TerrainGroundingUtility.SampleMinFootprintElevation(stratigraphy, 128.5f + (i * 0.01f), -64.25f, 3.5f);
        }
        long footprintAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeFootprint;
        Assert.False(float.IsNaN(sink));
        Assert.Equal(0L, footprintAlloc);
    }

    [Fact]
    public void SlopedStructure_GiantRedwoodTree_AllRootButtressesAndTrunkRingGrounded()
    {
        const int cx = 32;
        const int cz = 32;
        const int surfaceY = 52;
        // Diagonal slope: (-0.45, -0.45) => grad = 0.6364 => 32.5 degrees
        var world = CreateSlopedNaturalTerrainWorld(
            minX: 12, maxX: 52,
            minZ: 12, maxZ: 52,
            originX: cx, originZ: cz,
            baseY: surfaceY,
            slopeX: -0.45f,
            slopeZ: -0.45f);

        ProceduralStructurePlacer.GenerateGiantRedwoodTree(world, cx, surfaceY, cz, height: 70);

        int groundedColumns = 0;

        // 4 cardinal root buttresses (r = 0..8)
        for (int r = 0; r <= 8; r++)
        {
            int flareY = surfaceY - (r / 2);
            AssertColumnGroundedToSmoothSdf(world, cx + r + 3, flareY, cz, 22, $"Redwood +X buttress r={r}");
            AssertColumnGroundedToSmoothSdf(world, cx - r - 3, flareY, cz, 22, $"Redwood -X buttress r={r}");
            AssertColumnGroundedToSmoothSdf(world, cx, flareY, cz + r + 3, 22, $"Redwood +Z buttress r={r}");
            AssertColumnGroundedToSmoothSdf(world, cx, flareY, cz - r - 3, 22, $"Redwood -Z buttress r={r}");
            groundedColumns += 4;
        }

        // Solid trunk ring at surfaceY
        for (int dz = -6; dz <= 6; dz++)
        {
            for (int dx = -6; dx <= 6; dx++)
            {
                Voxel v = world.GetVoxel(cx + dx, surfaceY, cz + dz);
                if (v.Material == MaterialId.WoodRedwood)
                {
                    AssertColumnGroundedToSmoothSdf(world, cx + dx, surfaceY, cz + dz, 22, $"Redwood trunk ({dx},{dz})");
                    groundedColumns++;
                }
            }
        }

        Assert.True(groundedColumns > 36, "Expected root buttresses and trunk ring columns to be grounded.");
    }

    [Fact]
    public void SlopedStructure_DwarvenFortress_AllFootprintColumnsGrounded()
    {
        const int cx = 32;
        const int cz = 32;
        const int surfaceY = 52;
        var world = CreateSlopedNaturalTerrainWorld(16, 48, 16, 48, cx, cz, surfaceY, -0.45f, -0.45f);

        ProceduralStructurePlacer.GenerateDwarvenFortress(world, cx, surfaceY, cz);

        int groundedColumns = 0;
        for (int dz = -6; dz <= 6; dz++)
        {
            for (int dx = -6; dx <= 6; dx++)
            {
                AssertColumnGroundedToSmoothSdf(world, cx + dx, surfaceY, cz + dz, 20, $"DwarvenFortress ({dx},{dz})");
                groundedColumns++;
            }
        }

        Assert.Equal(13 * 13, groundedColumns);
    }

    [Fact]
    public void SlopedStructure_AncientShrine_PlatformPillarsAndCryptStairsGrounded()
    {
        const int cx = 32;
        const int cz = 32;
        const int surfaceY = 54;
        var world = CreateSlopedNaturalTerrainWorld(16, 48, 16, 52, cx, cz, surfaceY, -0.45f, -0.45f);

        ProceduralStructurePlacer.GenerateAncientShrine(world, cx, surfaceY, cz);

        int groundedColumns = 0;
        for (int dz = -5; dz <= 5; dz++)
        {
            for (int dx = -5; dx <= 5; dx++)
            {
                if ((dx * dx) + (dz * dz) > 25) continue;
                // Crypt stairs cut through dx == 0, dz >= 3
                if (dx == 0 && dz >= 3) continue;

                AssertColumnGroundedToSmoothSdf(world, cx + dx, surfaceY, cz + dz, 20, $"AncientShrine platform ({dx},{dz})");
                groundedColumns++;
            }
        }

        // Crypt stair steps (step = 0..7)
        for (int step = 0; step < 8; step++)
        {
            int stepY = surfaceY - step;
            int stepZ = cz + 3 + step;
            AssertColumnGroundedToSmoothSdf(world, cx, stepY - 1, stepZ, 16, $"AncientShrine crypt step={step}");
            groundedColumns++;
        }

        Assert.True(groundedColumns > 70);
    }

    [Fact]
    public void SlopedStructure_DesertSunPyramid_AllBaseFootprintColumnsGrounded()
    {
        const int cx = 32;
        const int cz = 32;
        const int surfaceY = 52;
        var world = CreateSlopedNaturalTerrainWorld(16, 48, 16, 48, cx, cz, surfaceY, -0.45f, -0.45f);

        ProceduralStructurePlacer.GenerateDesertSunPyramid(world, cx, surfaceY, cz);

        int groundedColumns = 0;
        for (int dz = -7; dz <= 7; dz++)
        {
            for (int dx = -7; dx <= 7; dx++)
            {
                AssertColumnGroundedToSmoothSdf(world, cx + dx, surfaceY, cz + dz, 20, $"DesertSunPyramid ({dx},{dz})");
                groundedColumns++;
            }
        }

        Assert.Equal(15 * 15, groundedColumns);
    }

    [Fact]
    public void SlopedStructure_AgriculturalOutpost_AllBaseFootprintColumnsGrounded()
    {
        const int cx = 32;
        const int cz = 32;
        const int surfaceY = 52;
        var world = CreateSlopedNaturalTerrainWorld(16, 48, 16, 48, cx, cz, surfaceY, -0.45f, -0.45f);

        ProceduralStructurePlacer.GenerateAgriculturalOutpost(world, cx, surfaceY, cz);

        int groundedColumns = 0;
        for (int dz = -4; dz <= 4; dz++)
        {
            for (int dx = -4; dx <= 4; dx++)
            {
                AssertColumnGroundedToSmoothSdf(world, cx + dx, surfaceY, cz + dz, 20, $"AgriculturalOutpost ({dx},{dz})");
                groundedColumns++;
            }
        }

        Assert.Equal(9 * 9, groundedColumns);
    }

    [Fact]
    public void SlopedStructure_FrontierWatchtower_AllBaseFootprintColumnsGrounded()
    {
        const int cx = 32;
        const int cz = 32;
        const int surfaceY = 52;
        var world = CreateSlopedNaturalTerrainWorld(16, 48, 16, 48, cx, cz, surfaceY, -0.45f, -0.45f);

        ProceduralStructurePlacer.GenerateFrontierWatchtower(world, cx, surfaceY, cz);

        int groundedColumns = 0;
        for (int dz = -3; dz <= 3; dz++)
        {
            for (int dx = -3; dx <= 3; dx++)
            {
                AssertColumnGroundedToSmoothSdf(world, cx + dx, surfaceY, cz + dz, 20, $"FrontierWatchtower ({dx},{dz})");
                groundedColumns++;
            }
        }

        Assert.Equal(7 * 7, groundedColumns);
    }

    [Fact]
    public void SlopedStructure_VoxelShelterBuilder_AllFootprintAndPierColumnsGrounded()
    {
        const int originX = 32;
        const int originY = 56;
        const int originZ = 32;

        // Test diagonal slope dropping toward +X/+Z AND a second slope dropping toward -X/-Z
        // so every wing, depot, entrance threshold, arch pier, and waterworks pier overhangs air.
        var slopes = new (float sx, float sz, string label)[]
        {
            (-0.45f, -0.45f, "Downhill +X/+Z"),
            (0.45f, 0.45f, "Downhill -X/-Z"),
        };

        int groundedColumns = 0;
        foreach (var (sx, sz, label) in slopes)
        {
            var world = CreateSlopedNaturalTerrainWorld(
                minX: 12, maxX: 52,
                minZ: 12, maxZ: 52,
                originX: originX, originZ: originZ,
                baseY: originY,
                slopeX: sx,
                slopeZ: sz);

            VoxelShelterBuilder.ConstructShelter(world, originX, originY, originZ);

            // 1. Main shelter (dx: 0..4), west brewery wing (dx: -4..-1), east trade depot (dx: 5..8), dz: 0..4
            for (int dz = 0; dz < VoxelShelterBuilder.ShelterLength; dz++)
            {
                for (int dx = -4; dx <= 8; dx++)
                {
                    AssertColumnGroundedToSmoothSdf(world, originX + dx, originY, originZ + dz, 20, $"Shelter [{label}] floor ({dx},{dz})");
                    groundedColumns++;
                }
            }

            // 2. Entrance pressure plate & spike trap (originX + 2, originY, originZ + 5..6)
            AssertColumnGroundedToSmoothSdf(world, originX + 2, originY, originZ + 5, 20, $"Shelter [{label}] pressure plate");
            AssertColumnGroundedToSmoothSdf(world, originX + 2, originY, originZ + 6, 20, $"Shelter [{label}] spike trap");
            groundedColumns += 2;

            // 3. Structural timber post & stone arch abutment piers (originX - 3, originY + 1, originZ - 3..-1)
            for (int az = originZ - 3; az <= originZ - 1; az++)
            {
                AssertColumnGroundedToSmoothSdf(world, originX - 3, originY + 1, az, 20, $"Shelter [{label}] arch/colonnade pier z={az - originZ}");
                groundedColumns++;
            }

            // 4. Waterworks foundations & piers at originY
            var ww = VoxelShelterBuilder.ComputeWaterworksLayout(originX, originY, originZ);

            // Sluice gate sump trench
            for (int gz = ww.SluiceGateZ - 1; gz <= ww.SluiceGateZ + 1; gz++)
            {
                AssertColumnGroundedToSmoothSdf(world, ww.SluiceGateX, originY, gz, 20, $"Shelter [{label}] sluice gate z={gz}");
                groundedColumns++;
            }

            // Hydrostatic dam piers, sill, reservoir bed, and flume chute
            AssertColumnGroundedToSmoothSdf(world, ww.DamX, originY, ww.DamZ - 1, 20, $"Shelter [{label}] dam north pier");
            AssertColumnGroundedToSmoothSdf(world, ww.DamX, originY, ww.DamZ + 1, 20, $"Shelter [{label}] dam south pier");
            groundedColumns += 2;
            for (int dx = -3; dx <= 3; dx++)
            {
                AssertColumnGroundedToSmoothSdf(world, ww.DamX + dx, originY, ww.DamZ, 20, $"Shelter [{label}] dam/flume bed dx={dx}");
                groundedColumns++;
            }

            // Alluvial farm terrace (3x3)
            for (int fz = -1; fz <= 1; fz++)
            {
                for (int fx = -2; fx <= 0; fx++)
                {
                    AssertColumnGroundedToSmoothSdf(world, ww.FarmX + fx, originY, ww.FarmZ + fz, 20, $"Shelter [{label}] farm ({fx},{fz})");
                    groundedColumns++;
                }
            }

            // Overshot waterwheel stanchion piers & transverse axle/millstone piers
            AssertColumnGroundedToSmoothSdf(world, ww.WaterwheelX, originY, ww.WaterwheelZ - 1, 20, $"Shelter [{label}] waterwheel north pier");
            AssertColumnGroundedToSmoothSdf(world, ww.WaterwheelX, originY, ww.WaterwheelZ + 1, 20, $"Shelter [{label}] waterwheel south pier");
            groundedColumns += 2;
            for (int az = -5; az <= -2; az++)
            {
                AssertColumnGroundedToSmoothSdf(world, ww.WaterwheelX, originY, ww.WaterwheelZ + az, 20, $"Shelter [{label}] axle/millstone pier dz={az}");
                groundedColumns++;
            }
        }

        Assert.True(groundedColumns > 150);
    }

    [Fact]
    public void NaturalForestPlacement_SteepSlopes_SeatsRootsBelowMinFootprintWithoutArtificial65cmCap()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);

        int steepTreeCount = 0;
        int deepSeatedOver65cmCount = 0;
        float maxObservedDrop = 0.0f;

        // Scan chunks across TEST SEED 3249654f4f44954 to find steep-slope trees (slopeDeg >= 25 deg)
        for (int cz = -80; cz <= 80; cz++)
        {
            for (int cx = -80; cx <= 80; cx++)
            {
                int baseCellX = cx * NaturalForestPlacementEngine.CellsPerChunkAxis;
                int baseCellZ = cz * NaturalForestPlacementEngine.CellsPerChunkAxis;

                for (int dz = 0; dz < NaturalForestPlacementEngine.CellsPerChunkAxis; dz++)
                {
                    for (int dx = 0; dx < NaturalForestPlacementEngine.CellsPerChunkAxis; dx++)
                    {
                        if (!NaturalForestPlacementEngine.TryEvaluateCellCandidate(
                                stratigraphy,
                                baseCellX + dx,
                                baseCellZ + dz,
                                out NaturalTreePlacement p))
                        {
                            continue;
                        }

                        if (p.SlopeDeg < 25.0f)
                        {
                            continue;
                        }

                        steepTreeCount++;

                        float probeR = MathF.Max(0.5f, p.Genome.RootSpreadMeters * 0.75f);
                        float minFootprintElev = TerrainGroundingUtility.SampleMinFootprintElevation(
                            stratigraphy,
                            p.WorldX,
                            p.WorldZ,
                            probeR);

                        Assert.True(
                            p.RootSeatY <= minFootprintElev,
                            $"Steep tree at ({p.WorldX:F2}, {p.WorldZ:F2}), slope={p.SlopeDeg:F2}°, spread={p.Genome.RootSpreadMeters:F2}m: " +
                            $"RootSeatY ({p.RootSeatY:F3}) > minFootprintElev ({minFootprintElev:F3}).");

                        float drop = p.ContinuousSurfaceY - p.RootSeatY;
                        if (drop > maxObservedDrop)
                        {
                            maxObservedDrop = drop;
                        }

                        if (drop > 0.65f)
                        {
                            deepSeatedOver65cmCount++;
                        }
                    }
                }
            }

            if (steepTreeCount >= 200 && deepSeatedOver65cmCount >= 10)
            {
                break;
            }
        }

        _output.WriteLine($"Steep trees (>=25 deg): {steepTreeCount}, drops > 0.65m: {deepSeatedOver65cmCount}, maxDrop: {maxObservedDrop:F3}m");

        Assert.True(steepTreeCount > 0, "Expected to find steep-slope (>=25 deg) tree candidates on TEST SEED.");
        Assert.True(
            deepSeatedOver65cmCount > 0,
            $"Expected steep-slope trees with wide root spread to seat deeper than the old 0.65m cap (maxObservedDrop={maxObservedDrop:F3}m).");
    }
}
