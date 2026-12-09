using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.WorldGen;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class LandmarkDeClusteringTests
{
    [Fact]
    public void LandmarkAnchorRecord_IsExact24ByteUnmanagedStruct()
    {
        Assert.Equal(24, Marshal.SizeOf<LandmarkAnchorRecord>());
    }

    [Fact]
    public void RelaxLandmarkAnchors_Separates12ClumpedSurfaceLandmarks_PreservingPinnedOriginAndCavernLayers()
    {
        var origin = new Vector3(470f, 60f, -345f);
        Span<LandmarkAnchorRecord> anchors = stackalloc LandmarkAnchorRecord[15];

        // 0: Pinned Shelter origin
        anchors[0] = new LandmarkAnchorRecord { Position = origin, MinRadiusM = 14f, LayerIndex = 0, IsPinned = 1 };
        // 1..11: Tightly clumped surface landmarks within +-4m of Shelter
        for (int i = 1; i <= 11; i++)
        {
            anchors[i] = new LandmarkAnchorRecord
            {
                Position = origin + new Vector3((i % 3) - 1f, 0f, (i % 4) - 1.5f),
                MinRadiusM = 14f,
                LayerIndex = 0,
                IsPinned = 0
            };
        }
        // 12..14: Subterranean cavern layers (1, 2, 3) directly below Shelter — must NOT be pushed laterally!
        anchors[12] = new LandmarkAnchorRecord { Position = origin + new Vector3(0f, -25f, 0f), LayerIndex = 1, IsPinned = 0 };
        anchors[13] = new LandmarkAnchorRecord { Position = origin + new Vector3(0f, -50f, 0f), LayerIndex = 2, IsPinned = 0 };
        anchors[14] = new LandmarkAnchorRecord { Position = origin + new Vector3(0f, -65f, 0f), LayerIndex = 3, IsPinned = 0 };

        int adjustments = LandmarkDeClusteringEngine.RelaxLandmarkAnchors(anchors, minSeparationMeters: 14.0f, maxIterations: 32);
        Assert.True(adjustments > 0);

        // Pinned shelter must remain immutable
        Assert.Equal(origin, anchors[0].Position);

        // Every pair of surface landmarks must be separated by >= 13.9m
        for (int i = 0; i <= 11; i++)
        {
            for (int j = i + 1; j <= 11; j++)
            {
                float dx = anchors[j].Position.X - anchors[i].Position.X;
                float dz = anchors[j].Position.Z - anchors[i].Position.Z;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                Assert.True(dist >= 13.9f, $"Surface landmarks {i} and {j} remain clumped ({dist:F2}m < 14m).");
            }
        }

        // Subterranean cavern layers stay vertically aligned below shelter
        Assert.Equal(origin.X, anchors[12].Position.X);
        Assert.Equal(origin.X, anchors[13].Position.X);
        Assert.Equal(origin.X, anchors[14].Position.X);

        // Stratigraphy snapping aligns surface landmarks to authentic terrain elevation
        var strat = new GeologicalStratigraphyGenerator(0x03249654F4F44954UL);
        LandmarkDeClusteringEngine.SnapSurfaceAnchorsToStratigraphy(anchors, strat, heightOffsetMeters: 1.5f);
        int expectedY = strat.GetSurfaceElevation((int)MathF.Floor(anchors[1].Position.X), (int)MathF.Floor(anchors[1].Position.Z));
        Assert.Equal(expectedY + 1.5f, anchors[1].Position.Y, precision: 3);
    }

    [Fact]
    public void RelaxLandmarkAnchors_ZeroSteadyStateGcAllocationsAndSubMillisecondBudget()
    {
        var buffer = new LandmarkAnchorRecord[16];
        for (int i = 0; i < 16; i++)
            buffer[i] = new LandmarkAnchorRecord { Position = new Vector3(100f + (i % 4), 60f, 100f + (i / 4)), LayerIndex = 0, IsPinned = (byte)(i == 0 ? 1 : 0) };

        LandmarkDeClusteringEngine.RelaxLandmarkAnchors(buffer, 14.0f, 24);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();

        // 200 runs as 5 batches of 40; keep the fastest batch.
        // The fastest batch removes OS scheduler noise when all test assemblies run in parallel.
        const int batches = 5;
        const int runsPerBatch = 40;
        double avgMs = double.MaxValue;
        for (int b = 0; b < batches; b++)
        {
            long tsBefore = Stopwatch.GetTimestamp();
            for (int run = 0; run < runsPerBatch; run++)
            {
                for (int i = 0; i < 16; i++)
                    buffer[i].Position = new Vector3(100f + (i % 4), 60f, 100f + (i / 4));
                LandmarkDeClusteringEngine.RelaxLandmarkAnchors(buffer, 14.0f, 24);
            }
            long tsAfter = Stopwatch.GetTimestamp();
            avgMs = Math.Min(avgMs, ((tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency) / runsPerBatch);
        }

        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(avgMs < 0.25, $"Landmark de-clustering must stay under 0.25ms/run (got {avgMs:F4}ms).");
    }
}
