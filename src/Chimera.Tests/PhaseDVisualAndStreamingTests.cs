using System;
using System.Collections.Generic;
using Chimera.Core.Contracts;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Independent Phase D verification tests (Invariant VI):
/// 1) 3D rock crag fracture determinism, ridge variation, and zero-allocation execution.
/// 2) Surface-band chunk mesh readiness (non-blocking on off-band mantle/sky neighbors while still blocking on same-band neighbors).
/// 3) SurfaceLookSettings slider defaults within registered bounds.
/// </summary>
public class PhaseDVisualAndStreamingTests
{
    private const ulong PrimarySeed = 0x03249654F4F44954UL;
    private const ulong SecondarySeed = 0x0000000012345678UL;

    [Fact]
    public void SampleRockCragFracture3D_IsDeterministicBoundedAndVariesAcrossRidges()
    {
        float minVal = float.MaxValue;
        float maxVal = float.MinValue;
        double sum = 0.0;
        double sumSq = 0.0;
        int sampleCount = 0;
        int diffFromSecondarySeedCount = 0;

        for (int ix = -4; ix <= 4; ix++)
        {
            float wx = ix * 3.7f;
            for (int iy = 0; iy <= 5; iy++)
            {
                float wy = 48.0f + (iy * 1.9f);
                for (int iz = -4; iz <= 4; iz++)
                {
                    float wz = iz * 3.7f;
                    float s1 = ContinuousBiomeBlender.SampleRockCragFracture3D(PrimarySeed, wx, wy, wz);
                    float s2 = ContinuousBiomeBlender.SampleRockCragFracture3D(PrimarySeed, wx, wy, wz);
                    float sOther = ContinuousBiomeBlender.SampleRockCragFracture3D(SecondarySeed, wx, wy, wz);

                    Assert.True(float.IsFinite(s1));
                    Assert.InRange(s1, -1.0f, 1.0f);
                    Assert.Equal(s1, s2);

                    if (s1 != sOther)
                    {
                        diffFromSecondarySeedCount++;
                    }

                    if (s1 < minVal) minVal = s1;
                    if (s1 > maxVal) maxVal = s1;
                    sum += s1;
                    sumSq += s1 * s1;
                    sampleCount++;
                }
            }
        }

        double mean = sum / sampleCount;
        double variance = (sumSq / sampleCount) - (mean * mean);

        Assert.True(diffFromSecondarySeedCount > sampleCount / 2, $"Expected distinct seeds to produce different crag patterns, differed at {diffFromSecondarySeedCount}/{sampleCount} points.");
        Assert.True(minVal < -0.25f, $"Expected negative cleft values, got min={minVal:F4}");
        Assert.True(maxVal > 0.25f, $"Expected positive ridge juts, got max={maxVal:F4}");
        Assert.True(maxVal - minVal > 0.8f, $"Expected substantial ridge-to-cleft dynamic range, got {maxVal - minVal:F4}");
        Assert.True(variance > 0.05, $"Expected non-trivial fracture variance, got {variance:F4}");

        Assert.True(float.IsFinite(SmoothVoxelSdfEvaluator.RockCragBandMeters) && SmoothVoxelSdfEvaluator.RockCragBandMeters > 0f);
        Assert.True(float.IsFinite(SmoothVoxelSdfEvaluator.RockCragFractureScale) && SmoothVoxelSdfEvaluator.RockCragFractureScale > 0f);

        // Verify exposed natural rock surface corners integrate crag fracture cleanly without NaN/Inf.
        Voxel rock = Voxel.CreateSolid(MaterialId.RockGranite);
        Voxel air = Voxel.Air;
        bool computed = SmoothVoxelSdfEvaluator.TryComputeIntactNaturalSurfaceCornerDensity(
            PrimarySeed,
            wx: 12, wy: 64, wz: -8,
            surfY: 64.25f,
            in rock, in rock, in air,
            in rock, 64, in rock, 64, in rock, 64, in rock, 64,
            out float density);

        Assert.True(computed);
        Assert.True(float.IsFinite(density));
        Assert.InRange(density, -1.0f, 1.0f);
    }

    [Fact]
    public void SampleRockCragFracture3D_SteadyState_ZeroHeapAllocations()
    {
        float acc = 0f;
        for (int i = 0; i < 64; i++)
        {
            acc += ContinuousBiomeBlender.SampleRockCragFracture3D(PrimarySeed, i * 1.3f, 60f + (i * 0.2f), -i * 0.9f);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++)
        {
            acc += ContinuousBiomeBlender.SampleRockCragFracture3D(PrimarySeed, (i & 63) * 1.1f, 50f + ((i >> 6) * 0.7f), (i & 31) * -1.4f);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(float.IsFinite(acc));
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void IsAwaitingLoadForMesh_DoesNotBlockSurfaceBandOnOffBandMantleOrSkyNeighbors()
    {
        var config = new WorldConfig(PrimarySeed, renderDistanceChunks: 4);
        var streamer = new VoxelChunkStreamer(config);
        streamer.SetSurfaceChunkSampler((_, _) => 4, bandMarginChunks: 0);
        streamer.UpdateCenter(0, 4, 0, minChunkY: -6, maxChunkY: 24);

        var surfaceCenter = new ChunkCoord(0, 4, 0);
        var mantleBelow = new ChunkCoord(0, 3, 0);
        var skyAbove = new ChunkCoord(0, 5, 0);

        // Both off-band neighbors are still in the streamer's load queue.
        Assert.True(streamer.IsAwaitingLoad(mantleBelow));
        Assert.True(streamer.IsAwaitingLoad(skyAbove));

        // Yet surface-band meshing must NOT stall on off-band mantle or sky neighbors.
        Assert.False(streamer.IsAwaitingLoadForMesh(surfaceCenter, mantleBelow));
        Assert.False(streamer.IsAwaitingLoadForMesh(surfaceCenter, skyAbove));

        // End-to-end check with VoxelWorld.RemeshDirty: when all same-band horizontal neighbors are loaded
        // and only off-band mantle/sky neighbors are missing, RemeshDirty meshes the surface chunk immediately.
        var world = new VoxelWorld();
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                var coord = new ChunkCoord(dx, 4, dz);
                VoxelChunk chunk = world.GetOrCreateChunk(coord);
                chunk.IsDirty = (dx == 0 && dz == 0);
                streamer.MarkChunkLoaded(coord);
            }
        }
        world.SetVoxel(8, (4 * VoxelChunk.SizeY) + 4, 8, Voxel.CreateSolid(MaterialId.RockGranite));

        var meshes = new List<ChunkMeshData>();
        int remeshed = world.RemeshDirty(new GreedyVoxelMesher(), meshes, fogOfWar: null, streamer);

        Assert.Equal(1, remeshed);
        Assert.Equal(0, world.DeferredDirtyCount);
        Assert.Single(meshes);
        Assert.Equal(surfaceCenter, meshes[0].Coord);
    }

    [Fact]
    public void IsAwaitingLoadForMesh_BlocksOnUnloadedSameBandHorizontalAndVerticalNeighbors()
    {
        var config = new WorldConfig(PrimarySeed, renderDistanceChunks: 4);
        // Column (0,0) has surface chunk Y=4; adjacent column (1,0) rises to Y=5, so (0,0)'s 3x3 band is [4..5].
        var streamer = new VoxelChunkStreamer(config);
        streamer.SetSurfaceChunkSampler((cx, cz) => (cx == 1 && cz == 0) ? 5 : 4, bandMarginChunks: 0);
        streamer.UpdateCenter(0, 4, 0, minChunkY: -6, maxChunkY: 24);

        var center = new ChunkCoord(0, 4, 0);
        var sameBandHorizontal = new ChunkCoord(1, 4, 0);
        var sameBandVertical = new ChunkCoord(0, 5, 0);
        var offBandMantle = new ChunkCoord(0, 3, 0);
        var offBandCenter = new ChunkCoord(0, 2, 0);
        var offBandCenterNeighbor = new ChunkCoord(0, 1, 0);

        Assert.True(streamer.IsAwaitingLoadForMesh(center, sameBandHorizontal));
        Assert.True(streamer.IsAwaitingLoadForMesh(center, sameBandVertical));
        Assert.False(streamer.IsAwaitingLoadForMesh(center, offBandMantle));
        Assert.True(streamer.IsAwaitingLoadForMesh(offBandCenter, offBandCenterNeighbor));

        // End-to-end check with VoxelWorld.RemeshDirty: missing same-band horizontal neighbor defers meshing.
        var world = new VoxelWorld();
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int cy = 4; cy <= 5; cy++)
                {
                    if (dx == 1 && dz == 0 && cy == 4) continue; // leave (1, 4, 0) unloaded
                    var coord = new ChunkCoord(dx, cy, dz);
                    VoxelChunk chunk = world.GetOrCreateChunk(coord);
                    chunk.IsDirty = (dx == 0 && dz == 0 && cy == 4);
                    streamer.MarkChunkLoaded(coord);
                }
            }
        }
        world.SetVoxel(8, (4 * VoxelChunk.SizeY) + 4, 8, Voxel.CreateSolid(MaterialId.RockGranite));

        var meshes = new List<ChunkMeshData>();
        int remeshedBefore = world.RemeshDirty(new GreedyVoxelMesher(), meshes, fogOfWar: null, streamer);
        Assert.Equal(0, remeshedBefore);
        Assert.Equal(1, world.DeferredDirtyCount);
        Assert.Empty(meshes);

        // Once the same-band neighbor loads, the deferred surface chunk meshes cleanly.
        VoxelChunk loadedNeighbor = world.GetOrCreateChunk(sameBandHorizontal);
        loadedNeighbor.IsDirty = false;
        streamer.MarkChunkLoaded(sameBandHorizontal);

        int remeshedAfter = world.RemeshDirty(new GreedyVoxelMesher(), meshes, fogOfWar: null, streamer);
        Assert.Equal(1, remeshedAfter);
        Assert.Equal(0, world.DeferredDirtyCount);
        Assert.Single(meshes);
    }

    [Fact]
    public void IsAwaitingLoadForMesh_SteadyState_ZeroHeapAllocations()
    {
        var config = new WorldConfig(PrimarySeed, renderDistanceChunks: 4);
        var streamer = new VoxelChunkStreamer(config);
        streamer.SetSurfaceChunkSampler((_, _) => 4, bandMarginChunks: 0);
        streamer.UpdateCenter(0, 4, 0, minChunkY: -6, maxChunkY: 24);

        var center = new ChunkCoord(0, 4, 0);
        var sameBand = new ChunkCoord(1, 4, 0);
        var offBand = new ChunkCoord(0, 3, 0);

        bool dummy = false;
        for (int i = 0; i < 64; i++)
        {
            dummy ^= streamer.IsAwaitingLoadForMesh(center, (i & 1) == 0 ? sameBand : offBand);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++)
        {
            dummy ^= streamer.IsAwaitingLoadForMesh(center, (i & 1) == 0 ? sameBand : offBand);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        _ = dummy;
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void SurfaceLookSettings_SliderDefaults_AreFiniteAndWithinRegisteredBounds()
    {
        SliderId[] surfaceLookSliders =
        {
            SliderId.TerrainRockPatinaRed,
            SliderId.TerrainRockPatinaGreen,
            SliderId.TerrainRockPatinaBlue,
            SliderId.TerrainRockPatinaCoverage,
            SliderId.TerrainRockBrightness,
            SliderId.TerrainRockStrataContrast,
            SliderId.TerrainRockCreviceShade,
            SliderId.TerrainRockReliefStrength,
            SliderId.TerrainOreSurfaceWeathering,
            SliderId.TerrainGrassDetailStrength,
            SliderId.TerrainGrassDetailRange,
            SliderId.TerrainGrassBladeFrequency,
            SliderId.CloudHorizonFadeLowElevation,
            SliderId.CloudHorizonFadeHighElevation,
            SliderId.WaterSkyReflectionStrength,
            SliderId.TerrainSurfaceToneVariation,
            SliderId.TerrainDampPatchShade,
            SliderId.SurfaceShadeSkyLightShare,
            SliderId.TerrainAerialHazeMax,
            SliderId.TerrainAerialHazeDensity,
        };

        var bank = new ContinuousParameterBank();
        foreach (SliderId id in surfaceLookSliders)
        {
            Assert.True(ContinuousParameterBank.TryGetDefinition(id, out SliderDefinition def), $"Missing SliderDefinition for {id}");
            Assert.True(float.IsFinite(def.MinValue) && float.IsFinite(def.MaxValue) && float.IsFinite(def.DefaultValue));
            Assert.True(def.MinValue <= def.MaxValue, $"{id}: MinValue ({def.MinValue}) > MaxValue ({def.MaxValue})");
            Assert.InRange(def.DefaultValue, def.MinValue, def.MaxValue);
            Assert.Equal(def.DefaultValue, bank.GetSliderValue(id));
        }

        SurfaceLookSettings look = SurfaceLookSettings.Default;
        Assert.InRange(look.RockPatinaColor.X, 0.0f, 1.0f);
        Assert.InRange(look.RockPatinaColor.Y, 0.0f, 1.0f);
        Assert.InRange(look.RockPatinaColor.Z, 0.0f, 1.0f);
        Assert.InRange(look.RockPatinaCoverage, 0.0f, 1.0f);
        Assert.InRange(look.RockBrightness, 0.3f, 2.0f);
        Assert.InRange(look.RockStrataContrast, 0.0f, 1.0f);
        Assert.InRange(look.RockCreviceShade, 0.0f, 1.0f);
        Assert.InRange(look.RockReliefStrength, 0.0f, 1.0f);
        Assert.InRange(look.OreSurfaceWeathering, 0.0f, 1.0f);
        Assert.InRange(look.GrassDetailStrength, 0.0f, 2.0f);
        Assert.InRange(look.GrassDetailRangeM, 4.0f, 120.0f);
        Assert.InRange(look.GrassBladeFrequency, 4.0f, 60.0f);
        Assert.InRange(look.WaterSkyReflection, 0.0f, 2.0f);
        Assert.InRange(look.SurfaceToneVariation, 0.0f, 1.0f);
        Assert.InRange(look.DampPatchShade, 0.0f, 1.0f);
        Assert.InRange(look.ShadeSkyLightShare, 0.0f, 1.0f);
        Assert.InRange(look.AerialHazeMax, 0.0f, 1.0f);
        Assert.InRange(look.AerialHazeDensity, 0.0f, 0.01f);
        Assert.True(look.CloudFadeLowSin >= 0.0f && look.CloudFadeLowSin < look.CloudFadeHighSin && look.CloudFadeHighSin <= 1.0f);
    }
}
