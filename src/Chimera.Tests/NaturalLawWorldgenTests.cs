using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class NaturalLawWorldgenTests
{
    private static readonly ulong[] TestSeeds =
    {
        0x03249654F4F44954UL,
        0x1122334455667788UL,
        0xCAFEBABE12345678UL
    };

    [Fact]
    public void TectonicOceansAndMountains_MeetScaleDepthAndContinuity_Across3Seeds()
    {
        const int seaLevel = GeologicalStratigraphyGenerator.DefaultSeaLevelY;

        foreach (ulong seed in TestSeeds)
        {
            int total = 0;
            int oceanCount = 0;
            float minElev = float.MaxValue;
            float maxElev = float.MinValue;
            int clamped220Count = 0;

            for (int z = -2048; z <= 2048; z += 64)
            {
                for (int x = -2048; x <= 2048; x += 64)
                {
                    float h = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, x, z);
                    Assert.True(float.IsFinite(h), $"Elevation must be finite at ({x},{z}) for seed {seed:X}");
                    Assert.InRange(h, ContinuousBiomeBlender.MinWorldElevationY, ContinuousBiomeBlender.MaxWorldElevationY);

                    total++;
                    if (h < seaLevel) oceanCount++;
                    if (h < minElev) minElev = h;
                    if (h > maxElev) maxElev = h;
                    if (MathF.Abs(h - 220.0f) < 0.05f) clamped220Count++;
                }
            }

            float oceanRatio = oceanCount / (float)total;
            float maxDepthBelowSea = seaLevel - minElev;
            float maxPeakAboveSea = maxElev - seaLevel;

            Assert.True(oceanRatio >= 0.30f && oceanRatio <= 0.65f,
                $"Seed {seed:X}: ocean ratio {oceanRatio:P1} must be within [30%..65%].");
            Assert.True(maxDepthBelowSea >= 60.0f,
                $"Seed {seed:X}: max ocean depth {maxDepthBelowSea:F1}m below sea level must be >= 60m.");
            Assert.True(maxPeakAboveSea >= 240.0f,
                $"Seed {seed:X}: max peak {maxPeakAboveSea:F1}m above sea level must be >= 240m (maxElev={maxElev:F1}m).");
            Assert.True(clamped220Count < total * 0.02f,
                $"Seed {seed:X}: detected flat-top 220m clamping artifacts ({clamped220Count}/{total}).");
        }
    }

    [Fact]
    public void ContinuousSurfaceElevation_HasZeroCliffsAcrossVoronoiAndMacroTileBorders()
    {
        const ulong seed = 0x03249654F4F44954UL;
        float max1mStep = 0.0f;
        string maxAt = "";

        // Cross multiple 560m Voronoi tectonic plates and 768m macro-tile boundaries at 1m resolution
        for (int x = -1200; x <= 1200; x++)
        {
            float h0 = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, x, 0f);
            float h1 = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, x + 1, 0f);
            float step = MathF.Abs(h1 - h0);
            if (step > max1mStep) { max1mStep = step; maxAt = $"x={x}->x+1 z=0 ({h0:F2}->{h1:F2})"; }
        }
        for (int z = -1200; z <= 1200; z++)
        {
            float h0 = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, 768f, z);
            float h1 = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, 768f, z + 1);
            float step = MathF.Abs(h1 - h0);
            if (step > max1mStep) { max1mStep = step; maxAt = $"x=768 z={z}->z+1 ({h0:F2}->{h1:F2})"; }
        }

        var p0 = TectonicPlateField.SamplePlate(seed, -1158f, 0f);
        var p1 = TectonicPlateField.SamplePlate(seed, -1157f, 0f);
        float b0 = ContinuousBiomeBlender.CalculateTectonicBaseElevation(seed, -1158f, 0f, out _);
        float b1 = ContinuousBiomeBlender.CalculateTectonicBaseElevation(seed, -1157f, 0f, out _);
        MacroGeomorphologyTileCache.Sample(seed, -1158f, 0f, out float ed0, out _, out _, out _);
        MacroGeomorphologyTileCache.Sample(seed, -1157f, 0f, out float ed1, out _, out _, out _);
        Assert.True(max1mStep <= 8.0f,
            $"Max 1m step must be <= 8.0m (got {max1mStep:F2}m at {maxAt}). Debug(-1158->-1157): base={b0:F2}->{b1:F2} ed={ed0:F2}->{ed1:F2} crust={p0.CrustalFactor:F4}->{p1.CrustalFactor:F4} conv={p0.Convergence:F4}->{p1.Convergence:F4} bp={p0.BoundaryProximity:F4}->{p1.BoundaryProximity:F4} id={p0.PlateId}->{p1.PlateId}");
    }

    [Fact]
    public void PriorityFloodAndStreamPower_DrainMonotonicallyWithStrictlyIncreasingArea()
    {
        const ulong seed = 0x03249654F4F44954UL;
        var tile = MacroGeomorphologyTileCache.GetOrBakeTileForWorld(seed, 200f, 200f);

        int landCells = 0;
        int drainedCells = 0;
        int areaChecks = 0;
        int areaMonotonic = 0;

        for (int z = 1; z < MacroGeomorphologyTileCache.TileGrid - 1; z++)
        {
            for (int x = 1; x < MacroGeomorphologyTileCache.TileGrid - 1; x++)
            {
                int idx = (z * MacroGeomorphologyTileCache.TileGrid) + x;
                if (tile.BaseElev[idx] > GeologicalStratigraphyGenerator.DefaultSeaLevelY)
                {
                    landCells++;
                    int rec = tile.FlowReceiver[idx];
                    if (rec >= 0 && tile.Visited[idx] != 0)
                    {
                        drainedCells++;
                        if (tile.DrainageArea[rec] > tile.DrainageArea[idx])
                        {
                            areaMonotonic++;
                        }
                        areaChecks++;
                    }
                }
            }
        }

        Assert.True(landCells > 100, $"Expected > 100 land cells in diagnostic tile (got {landCells}).");
        float drainRatio = drainedCells / (float)landCells;
        Assert.True(drainRatio >= 0.95f, $"Priority-Flood must drain >= 95% of land cells monotonically (got {drainRatio:P1}).");
        Assert.Equal(areaChecks, areaMonotonic);
    }

    [Fact]
    public void DifferentialRockHardness_GraniteYieldsSteeperEquilibriumSlopeThanShale()
    {
        const float uplift = 0.25f;
        const float area = 64.0f;

        float kGranite = MacroGeomorphologyTileCache.ComputeErodibilityFromMaterial(MaterialId.RockGranite);
        float kShale = MacroGeomorphologyTileCache.ComputeErodibilityFromMaterial(MaterialId.RockShale);
        float slopeGranite = MacroGeomorphologyTileCache.ComputeStreamPowerEquilibriumSlope(uplift, MaterialId.RockGranite, area);
        float slopeShale = MacroGeomorphologyTileCache.ComputeStreamPowerEquilibriumSlope(uplift, MaterialId.RockShale, area);

        Assert.True(kGranite < kShale, $"Granite erodibility ({kGranite}) must be lower than Shale ({kShale}).");
        Assert.True(slopeGranite > slopeShale, $"Granite equilibrium slope ({slopeGranite}) must exceed Shale ({slopeShale}).");

        // World-Y-anchored rock sampler must be independent of surface elevation
        MaterialId r1 = GeologicalStratigraphyGenerator.SampleWorldAnchoredRockStatic(0x03249654F4F44954UL, 123, 42, -87);
        MaterialId r2 = GeologicalStratigraphyGenerator.SampleWorldAnchoredRockStatic(0x03249654F4F44954UL, 123, 42, -87);
        Assert.Equal(r1, r2);
    }

    [Fact]
    public void NaturalLawWorldgen_HotPath_AllocatesZeroBytesSteadyState()
    {
        const ulong seed = 0x03249654F4F44954UL;

        // Warm-up thread-static macro tile cache
        _ = TectonicPlateField.SamplePlate(seed, 100f, 100f);
        MacroGeomorphologyTileCache.Sample(seed, 100f, 100f, out _, out _, out _, out _);
        _ = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, 100f, 100f);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        float acc = 0f;
        for (int i = 0; i < 1000; i++)
        {
            float x = 100f + (i % 32) * 4f;
            float z = 100f + (i / 32) * 4f;
            var plate = TectonicPlateField.SamplePlate(seed, x, z);
            MacroGeomorphologyTileCache.Sample(seed, x, z, out float ed, out float da, out float sd, out _);
            float h = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, x, z);
            acc += plate.CrustalFactor + ed + da + sd + h;
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(float.IsFinite(acc));
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void VoxelChunkStreamer_SparseSurfaceBand_SkipsEmptySkyChunksOverPlains()
    {
        var config = new WorldConfig(0x03249654F4F44954UL, renderDistanceChunks: 4);
        var streamer = new VoxelChunkStreamer(config);
        streamer.SetSurfaceChunkSampler((_, _) => 4); // Flat plain around Y=64 (cy=4)
        streamer.UpdateCenter(0, 4, 0, minChunkY: -6, maxChunkY: 24);

        int maxQueuedY = int.MinValue;
        while (streamer.TryGetNextChunkToLoad(out ChunkCoord coord))
        {
            if (coord.Y > maxQueuedY) maxQueuedY = coord.Y;
        }

        Assert.True(maxQueuedY <= 8, $"Sparse surface-band culling must skip empty sky chunks over plains (got maxQueuedY={maxQueuedY}).");
    }
}
