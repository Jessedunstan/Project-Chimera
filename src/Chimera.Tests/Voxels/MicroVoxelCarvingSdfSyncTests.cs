using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests.Voxels;

[Collection(PerfTestCollection.Name)]
public sealed class MicroVoxelCarvingSdfSyncTests
{
    private const ulong CanonicalTestSeed = 0x03249654F4F44954UL;

    private static (int X, int Y, int Z) FindSlopedStratigraphySurfaceCell(
        VoxelWorld world,
        GeologicalStratigraphyGenerator stratigraphy,
        int baseX,
        int baseZ)
    {
        for (int z = baseZ - 16; z <= baseZ + 32; z++)
        {
            for (int x = baseX - 16; x <= baseX + 32; x++)
            {
                float surfY = stratigraphy.GetContinuousSurfaceElevation(x, z);
                int wy = (int)MathF.Floor(surfY);
                Voxel v = world.GetVoxel(x, wy, z);
                Voxel above = world.GetVoxel(x, wy + 1, z);
                if (!v.IsSolid || v.IsArchitectural || !above.IsAir) continue;

                // Ensure the SDF actually cuts diagonally through this cell (not 0 and not 512)
                int sdfCount = 0;
                for (int sy = 0; sy < 8; sy++)
                    for (int sz = 0; sz < 8; sz++)
                        for (int sx = 0; sx < 8; sx++)
                        {
                            float wx = x + (sx + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
                            float wySample = wy + (sy + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
                            float wz = z + (sz + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
                            if (SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, wx, wySample, wz) >= SmoothVoxelSdfEvaluator.IsoLevel)
                                sdfCount++;
                        }

                if (sdfCount >= 32 && sdfCount <= 440)
                {
                    return (x, wy, z);
                }
            }
        }

        throw new InvalidOperationException("Expected at least one sloped stratigraphy surface cell in generated region.");
    }

    private static StrikerGeometry CreateSubFractureStrikerFor(MaterialId material)
    {
        var props = MaterialRegistry.GetProperties(material);
        float rawYield = props.ShearYield < props.ShearFracture ? props.ShearYield : props.ShearFracture * 0.5f;
        float effectiveYield = Math.Clamp(rawYield, 1.0f, MathF.Max(1.0f, props.ShearFracture - 0.1f));
        // Aim squarely inside the plastic deformation window [effectiveYield .. 0.85 * ShearFracture]
        float targetStressKpa = Math.Clamp(
            0.5f * (effectiveYield + props.ShearFracture * 0.80f),
            effectiveYield * 1.05f,
            props.ShearFracture * 0.75f);

        float contactAreaMm2 = 100.0f;
        float sharpness = 0.01f;
        var probe = new StrikerGeometry(1.0f, 1.0f, contactAreaMm2, sharpness, MaterialId.MetalIron);
        float dt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in probe, in props);
        // tau_kPa = (momentum * sharpness) / (area_m2 * dt) / 1000
        float areaM2 = contactAreaMm2 * 1e-6f;
        float requiredMomentum = (targetStressKpa * 1000.0f * areaM2 * dt) / sharpness;
        float massKg = 1.0f;
        float velocityMs = MathF.Max(0.001f, requiredMomentum / massKg);

        return new StrikerGeometry(massKg, velocityMs, contactAreaMm2, sharpness, MaterialId.MetalIron);
    }

    [Fact]
    public void MineVoxelWithStriker_SlopedStratigraphyCell_InitializesBrickFromSmoothSdf_NotFullCube()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(CanonicalTestSeed);
        var world = new VoxelWorld();
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(stratigraphy, WorldConfig.HashSeed("3249654f4f44954"));
        var sc = VoxelWorld.WorldToChunk((int)spawn.X, (int)spawn.Y, (int)spawn.Z, out _, out _, out _);
        world.GenerateRegion(stratigraphy, new ChunkCoord(sc.X - 1, sc.Y - 1, sc.Z - 1), new ChunkCoord(sc.X + 2, sc.Y + 2, sc.Z + 2));

        var (tx, ty, tz) = FindSlopedStratigraphySurfaceCell(world, stratigraphy, (int)MathF.Floor(spawn.X), (int)MathF.Floor(spawn.Z));
        Voxel target = world.GetVoxel(tx, ty, tz);
        Assert.True(target.IsSolid);

        var striker = CreateSubFractureStrikerFor(target.Material);
        bool excavated = world.MineVoxelWithStriker(tx, ty, tz, in striker, out _, out var outcome);

        Assert.False(excavated);
        Assert.Equal(DfStrikeResultType.PlasticDeformation, outcome.StrikeType);
        Assert.True(world.MicroBricks.TryGetBrick(tx, ty, tz, out var brick),
            "Sub-fracture strike on sloped terrain cell must initialize a CoW MicroVoxelBrick8x8x8.");

        int pop = brick.PopCount();
        Assert.InRange(pop, 1, MicroVoxelBrick8x8x8.TotalSubVoxels - 1);
        Assert.True(pop <= 440, $"Expected sloped SDF brick occupancy significantly < 512, got {pop}.");

        // Verify exact bit-for-bit parity with SmoothVoxelSdfEvaluator.SampleDensity >= IsoLevel at all 512 sub-voxel centers
        for (int sy = 0; sy < 8; sy++)
        {
            for (int sz = 0; sz < 8; sz++)
            {
                for (int sx = 0; sx < 8; sx++)
                {
                    float wx = tx + (sx + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
                    float wy = ty + (sy + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
                    float wz = tz + (sz + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
                    bool expectedOccupied = SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, wx, wy, wz) >= SmoothVoxelSdfEvaluator.IsoLevel;
                    Assert.Equal(expectedOccupied, brick.GetSubVoxel(sx, sy, sz));
                }
            }
        }
    }

    [Fact]
    public void MineVoxelWithStriker_Sloped27TapWedge_InitializesBrickFromSmoothSdf_NotFullCube()
    {
        var world = new VoxelWorld();
        // Construct a sloped 3D terrain wedge descending along +X without stratigraphy (27-tap SDF)
        for (int z = 0; z < 12; z++)
        {
            for (int x = 0; x < 12; x++)
            {
                int topY = Math.Clamp(8 - (x / 2), 2, 8);
                for (int y = 0; y <= topY; y++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                }
            }
        }

        // Cell (4, 6, 5) sits right on the descending slope step
        const int tx = 4, ty = 6, tz = 5;
        var striker = CreateSubFractureStrikerFor(MaterialId.SoilLoam);
        bool excavated = world.MineVoxelWithStriker(tx, ty, tz, in striker, out _, out var outcome);

        Assert.False(excavated);
        Assert.Equal(DfStrikeResultType.PlasticDeformation, outcome.StrikeType);
        Assert.True(world.MicroBricks.TryGetBrick(tx, ty, tz, out var brick));

        int pop = brick.PopCount();
        Assert.InRange(pop, 1, 450);

        for (int sy = 0; sy < 8; sy++)
            for (int sz = 0; sz < 8; sz++)
                for (int sx = 0; sx < 8; sx++)
                {
                    float wx = tx + (sx + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
                    float wy = ty + (sy + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
                    float wz = tz + (sz + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
                    bool expected = SmoothVoxelSdfEvaluator.SampleDensity(world, null, wx, wy, wz) >= SmoothVoxelSdfEvaluator.IsoLevel;
                    Assert.Equal(expected, brick.GetSubVoxel(sx, sy, sz));
                }
    }

    [Fact]
    public void MineVoxelWithStriker_EmptyInitializedSdfBrick_ClearsToAirRemovesBrickAndDirtiesChunk()
    {
        // Part 1: Under Phase 1D peak preservation, a single placed SoilClay spike (6, 5, 6)
        // on a solid y<=4 floor retains a positive peak (occupiedCount > 0).
        var floorWorld = new VoxelWorld();
        for (int z = 2; z <= 10; z++)
            for (int x = 2; x <= 10; x++)
                for (int y = 0; y <= 4; y++)
                    floorWorld.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));

        const int tx = 6, ty = 5, tz = 6;
        floorWorld.SetVoxel(tx, ty, tz, Voxel.CreateSolid(MaterialId.SoilClay));
        MicroVoxelBrick8x8x8.CreateFromSdf(floorWorld, null, tx, ty, tz, out int floorSpikePop);
        Assert.True(floorSpikePop > 0, "Phase 1D peak preservation must keep a single placed voxel on a floor non-empty.");

        // Part 2: A diagonal 26-neighbor spur ((5, 4, 5) solid, (6, 5, 6) SoilClay) passes HasAnySolid26Neighbor
        // yet trilinearly evaluates < IsoLevel at all 512 sub-voxels, exercising the empty-SDF clearing path.
        var world = new VoxelWorld();
        world.SetVoxel(tx - 1, ty - 1, tz - 1, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(tx, ty, tz, Voxel.CreateSolid(MaterialId.SoilClay));

        // Clear dirty state prior to strike so we prove strike marks chunk dirty
        var remeshOut = new List<ChunkMeshData>();
        var mesher = new DualContourMesher();
        world.RemeshDirty(mesher, remeshOut);
        Assert.Equal(0, world.CountDirty());

        var striker = CreateSubFractureStrikerFor(MaterialId.SoilClay);
        bool cleared = world.MineVoxelWithStriker(tx, ty, tz, in striker, out _, out var outcome);

        Assert.True(cleared);
        Assert.True(outcome.IsExcavated);
        Assert.True(world.GetVoxel(tx, ty, tz).IsAir);
        Assert.Equal(MaterialId.None, world.GetVoxel(tx, ty, tz).Material);
        Assert.Equal(0, world.MicroBricks.ActiveBrickCount);
        Assert.True(world.CountDirty() > 0, "Clearing an empty-SDF voxel must mark its chunk dirty for remeshing.");
    }

    [Fact]
    public void ContinuedCarving_DepletesBrickToZero_ClearsToAirRemovesBrickAndRemovesCollision()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(CanonicalTestSeed);
        var world = new VoxelWorld();
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(stratigraphy, WorldConfig.HashSeed("3249654f4f44954"));
        var sc = VoxelWorld.WorldToChunk((int)spawn.X, (int)spawn.Y, (int)spawn.Z, out _, out _, out _);
        world.GenerateRegion(stratigraphy, new ChunkCoord(sc.X - 1, sc.Y - 1, sc.Z - 1), new ChunkCoord(sc.X + 2, sc.Y + 2, sc.Z + 2));

        var (tx, ty, tz) = FindSlopedStratigraphySurfaceCell(world, stratigraphy, (int)MathF.Floor(spawn.X), (int)MathF.Floor(spawn.Z));
        MaterialId mat = world.GetVoxel(tx, ty, tz).Material;

        // Clear initial dirty flags
        var mesher = new DualContourMesher(stratigraphy);
        var meshBatch = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshBatch);
        Assert.Equal(0, world.CountDirty());

        // 1. Sub-fracture strike initializes SDF brick (< 512 sub-voxels)
        var striker = CreateSubFractureStrikerFor(mat);
        bool initialExcavated = world.MineVoxelWithStriker(tx, ty, tz, in striker, out _, out _);
        Assert.False(initialExcavated);
        Assert.True(world.MicroBricks.TryGetBrick(tx, ty, tz, out var initialBrick));
        int initialPop = initialBrick.PopCount();
        Assert.InRange(initialPop, 1, 440);

        // 2. Continued carving sweeps across the brick until occupancy reaches 0
        Span<MicroVoxelBrick8x8x8> detached = stackalloc MicroVoxelBrick8x8x8[4];
        bool emptied = false;
        Vector3[] carveHits =
        {
            new(0.25f, 0.25f, 0.25f),
            new(0.75f, 0.25f, 0.25f),
            new(0.25f, 0.25f, 0.75f),
            new(0.75f, 0.25f, 0.75f),
            new(0.25f, 0.75f, 0.25f),
            new(0.75f, 0.75f, 0.25f),
            new(0.25f, 0.75f, 0.75f),
            new(0.75f, 0.75f, 0.75f),
        };

        for (int i = 0; i < carveHits.Length && !emptied; i++)
        {
            world.MicroBricks.CarveAtWorldHit(
                world,
                tx, ty, tz,
                carveHits[i],
                Vector3.UnitY,
                radiusMeters: 0.45f,
                mat,
                detached,
                out _,
                out _,
                out emptied);
        }

        Assert.True(emptied, "Continued carving must deplete remaining SDF sub-voxels to 0.");
        Assert.False(world.MicroBricks.TryGetBrick(tx, ty, tz, out _), "Empty brick must be removed from CopyOnWriteMicroBrickPool.");
        Assert.Equal(0, world.MicroBricks.ActiveBrickCount);

        Voxel after = world.GetVoxel(tx, ty, tz);
        Assert.True(after.IsAir, "Depleted voxel must clear cleanly to Voxel.Air.");
        Assert.Equal(MaterialId.None, after.Material);

        // 3. Chunk must be dirty and remeshing must succeed without stale geometry at cleared cell
        Assert.True(world.CountDirty() > 0, "Clearing voxel to Air must mark chunk dirty.");
        meshBatch.Clear();
        int remeshed = world.RemeshDirty(mesher, meshBatch);
        Assert.True(remeshed > 0);

        // 4. Core AabbVoxelCollider must no longer collide at that cleared cell
        var body = new KinematicBodyState(
            new Vector3(tx + 0.5f, ty + 0.95f, tz + 0.5f),
            new Vector3(0.30f, 0.85f, 0.30f));

        for (int t = 0; t < 15; t++)
        {
            AabbVoxelCollider.Step(world, ref body, KinematicInput.Idle, stratigraphy);
        }

        // Body started near top of cleared cell (ty + 0.95f) and must fall downward into/through the cleared cell (below ty + 0.70f)
        Assert.True(body.Position.Y < ty + 0.70f,
            $"Body must fall cleanly into cleared cell ({tx},{ty},{tz}) without invisible collision; Y={body.Position.Y:F3}, ty={ty}.");
    }

    [Fact]
    public void SteadyStateCarvingAndClearing_ZeroGcAllocations()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(CanonicalTestSeed);
        var world = new VoxelWorld();
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(stratigraphy, WorldConfig.HashSeed("3249654f4f44954"));
        var sc = VoxelWorld.WorldToChunk((int)spawn.X, (int)spawn.Y, (int)spawn.Z, out _, out _, out _);
        world.GenerateRegion(stratigraphy, new ChunkCoord(sc.X - 1, sc.Y - 1, sc.Z - 1), new ChunkCoord(sc.X + 2, sc.Y + 2, sc.Z + 2));

        var (tx, ty, tz) = FindSlopedStratigraphySurfaceCell(world, stratigraphy, (int)MathF.Floor(spawn.X), (int)MathF.Floor(spawn.Z));
        Voxel origVoxel = world.GetVoxel(tx, ty, tz);
        var striker = CreateSubFractureStrikerFor(origVoxel.Material);
        Span<MicroVoxelBrick8x8x8> detached = stackalloc MicroVoxelBrick8x8x8[4];

        // Warmup JIT and dictionary/chunk caches
        for (int w = 0; w < 8; w++)
        {
            world.SetVoxel(tx, ty, tz, origVoxel);
            _ = world.MineVoxelWithStriker(tx, ty, tz, in striker, out _, out _);
            world.MicroBricks.CarveAtWorldHit(world, tx, ty, tz, new Vector3(0.5f, 0.4f, 0.5f), Vector3.UnitY, 0.30f, origVoxel.Material, detached, out _, out _, out _);
            world.MicroBricks.CarveAtWorldHit(world, tx, ty, tz, new Vector3(0.5f, 0.4f, 0.5f), Vector3.UnitY, 1.50f, origVoxel.Material, detached, out _, out _, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        const int iterations = 200;
        for (int i = 0; i < iterations; i++)
        {
            world.SetVoxel(tx, ty, tz, origVoxel);
            _ = world.MineVoxelWithStriker(tx, ty, tz, in striker, out _, out _);
            world.MicroBricks.CarveAtWorldHit(world, tx, ty, tz, new Vector3(0.5f, 0.4f, 0.5f), Vector3.UnitY, 0.28f, origVoxel.Material, detached, out _, out _, out _);
            world.MicroBricks.CarveAtWorldHit(world, tx, ty, tz, new Vector3(0.5f, 0.4f, 0.5f), Vector3.UnitY, 1.50f, origVoxel.Material, detached, out _, out _, out bool emptied);
            if (!emptied)
            {
                world.SetVoxel(tx, ty, tz, Voxel.Air);
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
