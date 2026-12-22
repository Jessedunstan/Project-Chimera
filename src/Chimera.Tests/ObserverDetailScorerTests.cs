using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Presentation.Foveation;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class ObserverDetailScorerTests
{
    private readonly ITestOutputHelper _output;

    public ObserverDetailScorerTests(ITestOutputHelper output)
    {
        _output = output;
    }

    // A 1080 px high screen with a 70 degree vertical field of view.
    private static ObserverView ForwardView() => new()
    {
        Position = Vector3.Zero,
        GazeDirection = Vector3.UnitZ,
        LinearVelocity = Vector3.Zero,
        AngularSpeedRadPerSec = 0f,
        ViewHalfAngleDeg = 50f,
        PixelsPerDegree = 1080f / 70f,
    };

    private static Vector3 DirectionAtYaw(float yawDeg)
    {
        float r = yawDeg / ObserverDetailScorer.RadToDeg;
        return new Vector3(MathF.Sin(r), 0f, MathF.Cos(r));
    }

    private static DetailTarget TargetAt(float yawDeg, float distance, float radius) => new()
    {
        Centre = DirectionAtYaw(yawDeg) * distance,
        Radius = radius,
        VoxelSize = 1f,
    };

    private static DetailScore ScoreOnce(in DetailTarget target, bool settled = true)
    {
        ObserverView view = ForwardView();
        FoveationSettings settings = FoveationSettings.Default;
        return ObserverDetailScorer.Score(in view, settled, in target, ObserverDetailScorer.NoLastLevel, in settings);
    }

    [Fact]
    public void TargetOnGazeAxis_GetsLevel0_AndTheSameTargetAt30Degrees_GetsACoarserLevel()
    {
        DetailScore onAxis = ScoreOnce(TargetAt(0f, 64f, 2f));
        DetailScore offAxis = ScoreOnce(TargetAt(30f, 64f, 2f));

        Assert.Equal(0, onAxis.Level);
        Assert.Equal(0f, onAxis.EccentricityDeg, 3);
        Assert.True(offAxis.Level > onAxis.Level, $"Level at 30 degrees: {offAxis.Level}");
        Assert.True(offAxis.Priority < onAxis.Priority);
    }

    [Fact]
    public void NearLargeChunkThatOverlapsTheCone_CountsAsFoveal()
    {
        // Centre at 40 degrees, but the chunk is near and large: its angular radius covers the gaze axis.
        DetailScore nearLarge = ScoreOnce(TargetAt(40f, 20f, 13.86f));
        DetailScore farSmall = ScoreOnce(TargetAt(40f, 20f, 1f));

        Assert.Equal(0, nearLarge.Level);
        Assert.Equal(0f, nearLarge.EccentricityDeg, 3);
        Assert.True(farSmall.Level > 0);
    }

    [Fact]
    public void FarTargetInTheFovea_IsCappedByScreenSize()
    {
        // At 5 km one voxel covers less than one pixel: full detail cannot be seen there.
        DetailScore far = ScoreOnce(TargetAt(0f, 5000f, 2f));
        Assert.True(far.PixelsPerVoxel < FoveationSettings.Default.Level0MinPixelsPerVoxel);
        Assert.True(far.Level > 0);
    }

    [Fact]
    public void FastTurn_LowersLevels_AndTheyReturnAfterTheSettleTime()
    {
        FoveationSettings settings = FoveationSettings.Default;
        ulong settleTicks = (ulong)MathF.Round(settings.SettleTimeSeconds * ObserverDetailScorer.TicksPerSecond);
        Assert.True(settleTicks > 2);

        var motion = new ObserverMotionState();
        DetailTarget target = TargetAt(0f, 64f, 2f);
        ObserverView view = ForwardView();

        Assert.True(motion.Observe(Vector3.Zero, Vector3.UnitZ, 100, in settings));

        // 5 degrees in one tick = 300 degrees per second: a saccade-like turn.
        Vector3 turned = DirectionAtYaw(5f);
        bool settled = motion.Observe(Vector3.Zero, turned, 101, in settings);
        Assert.False(settled);
        Assert.InRange(motion.AngularSpeedRadPerSec * ObserverDetailScorer.RadToDeg, 299f, 301f);

        view.GazeDirection = turned;
        DetailTarget onNewAxis = TargetAt(5f, 64f, 2f);
        Assert.True(ObserverDetailScorer.Score(in view, settled, in onNewAxis, ObserverDetailScorer.NoLastLevel, in settings).Level > 0);

        // The gaze stays steady after the turn.
        ulong tick = 102;
        for (; tick < 101 + settleTicks; tick++)
        {
            Assert.False(motion.Observe(Vector3.Zero, turned, tick, in settings), $"Settled too early at tick {tick}");
        }

        Assert.True(motion.Observe(Vector3.Zero, turned, tick, in settings));
        Assert.Equal(0, ObserverDetailScorer.Score(in view, true, in onNewAxis, ObserverDetailScorer.NoLastLevel, in settings).Level);
        _ = target;
    }

    [Fact]
    public void FastTravel_LowersLevels()
    {
        FoveationSettings settings = FoveationSettings.Default;
        var motion = new ObserverMotionState();
        motion.Observe(Vector3.Zero, Vector3.UnitZ, 10, in settings);

        // 1 metre in one tick = 60 m/s, above the fast travel speed.
        Assert.False(motion.Observe(new Vector3(1f, 0f, 0f), Vector3.UnitZ, 11, in settings));
        Assert.InRange(motion.LinearSpeedMetersPerSec, 59f, 61f);

        // A new session starts the tick index again: the state resets and is settled.
        Assert.True(motion.Observe(Vector3.Zero, Vector3.UnitZ, 0, in settings));
        Assert.Equal(0f, motion.LinearSpeedMetersPerSec);
    }

    [Fact]
    public void AngularSpeed_ComesFromTickIndexDifferences_AndIsZeroWhenTicksDoNotAdvance()
    {
        Vector3 a = Vector3.UnitZ;
        Vector3 b = DirectionAtYaw(6f);
        Assert.InRange(ObserverDetailScorer.AngularSpeedRadPerSec(a, 10, b, 12) * ObserverDetailScorer.RadToDeg, 179f, 181f);
        Assert.Equal(0f, ObserverDetailScorer.AngularSpeedRadPerSec(a, 12, b, 12));
        Assert.Equal(0f, ObserverDetailScorer.AngularSpeedRadPerSec(a, 13, b, 12));
    }

    [Fact]
    public void Hysteresis_PreventsLevelFlips_ForATargetOnAThresholdWhileTheGazeJitters()
    {
        FoveationSettings defaults = FoveationSettings.Default;
        int flipsWith = CountFlips(defaults);

        var noMargin = new FoveationSettings(defaults.Enabled, defaults.ConeHalfAngleDeg, defaults.AcuityHalfEccentricityDeg,
            defaults.Level1MinAcuity, 0f, 0f, defaults.SaccadeSpeedDegPerSec, defaults.FastTravelSpeedMetersPerSec,
            defaults.SettleTimeSeconds, defaults.Level0Budget, defaults.Level1Budget, defaults.Level0MinPixelsPerVoxel,
            defaults.Level1MinPixelsPerVoxel, defaults.CoarseResidualScale, defaults.ReselectIntervalTicks, defaults.MaxRemeshPerSelect, defaults.BudgetHoldMargin);
        int flipsWithout = CountFlips(noMargin);

        Assert.Equal(0, flipsWith);
        Assert.True(flipsWithout > 10, $"Without a margin the target must flip (flips: {flipsWithout}).");

        static int CountFlips(FoveationSettings settings)
        {
            // The nearest edge of the target sits on the foveal cone edge (5 degrees).
            float radius = 0.5f;
            float distance = 100f;
            float angularRadiusDeg = MathF.Asin(radius / distance) * ObserverDetailScorer.RadToDeg;
            DetailTarget target = TargetAt(settings.ConeHalfAngleDeg + angularRadiusDeg, distance, radius);
            ObserverView view = ForwardView();

            byte last = ObserverDetailScorer.NoLastLevel;
            int flips = 0;
            for (int tick = 0; tick < 100; tick++)
            {
                // The gaze jitters by 0.3 degrees each tick.
                view.GazeDirection = DirectionAtYaw((tick & 1) == 0 ? 0.3f : -0.3f);
                byte level = ObserverDetailScorer.Score(in view, true, in target, last, in settings).Level;
                if (last != ObserverDetailScorer.NoLastLevel && level != last)
                {
                    flips++;
                }

                last = level;
            }

            return flips;
        }
    }

    [Fact]
    public void SelectBatch_RespectsTheBudget_AndTheBestScoredTargetsWin()
    {
        FoveationSettings d = FoveationSettings.Default;
        var settings = new FoveationSettings(true, d.ConeHalfAngleDeg, d.AcuityHalfEccentricityDeg, d.Level1MinAcuity,
            d.HysteresisMarginDeg, d.HysteresisPixelMargin, d.SaccadeSpeedDegPerSec, d.FastTravelSpeedMetersPerSec,
            d.SettleTimeSeconds, level0Budget: 3, level1Budget: 4, d.Level0MinPixelsPerVoxel, d.Level1MinPixelsPerVoxel,
            d.CoarseResidualScale, d.ReselectIntervalTicks, d.MaxRemeshPerSelect, d.BudgetHoldMargin);

        // Ten small targets inside the cone. Smaller eccentricity = better score. The indices are shuffled.
        float[] yaws = { 3.0f, 0.5f, 4.5f, 1.0f, 2.0f, 0.0f, 4.0f, 1.5f, 3.5f, 2.5f };
        var targets = new DetailTarget[yaws.Length];
        for (int i = 0; i < yaws.Length; i++)
        {
            targets[i] = TargetAt(yaws[i], 64f, 0.25f);
        }

        var levels = new byte[targets.Length];
        Array.Fill(levels, ObserverDetailScorer.NoLastLevel);
        var order = new int[targets.Length];
        var scratch = new ulong[targets.Length];
        ObserverView view = ForwardView();

        ObserverDetailScorer.SelectBatch(in view, true, in settings, targets, levels, order, scratch);

        Assert.Equal(new[] { 5, 1, 3, 7, 4, 9, 0, 8, 6, 2 }, order);
        for (int k = 0; k < order.Length; k++)
        {
            byte expected = k < 3 ? (byte)0 : k < 7 ? (byte)1 : (byte)2;
            Assert.Equal(expected, levels[order[k]]);
        }
    }

    [Fact]
    public void SelectBatch_EqualScores_KeepIndexOrder()
    {
        var targets = new DetailTarget[6];
        for (int i = 0; i < targets.Length; i++)
        {
            targets[i] = TargetAt(0f, 64f, 2f);
        }

        var levels = new byte[targets.Length];
        Array.Fill(levels, ObserverDetailScorer.NoLastLevel);
        var order = new int[targets.Length];
        var scratch = new ulong[targets.Length];
        ObserverView view = ForwardView();
        FoveationSettings settings = FoveationSettings.Default;

        ObserverDetailScorer.SelectBatch(in view, true, in settings, targets, levels, order, scratch);

        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, order);
    }

    [Fact]
    public void SelectBatch_4096Targets_DoesNotAllocate()
    {
        const int count = 4096;
        var targets = new DetailTarget[count];
        int n = 0;
        for (int x = 0; x < 16; x++)
        {
            for (int y = 0; y < 16; y++)
            {
                for (int z = 0; z < 16; z++)
                {
                    targets[n++] = FoveatedDetailMesher.ChunkTarget(new ChunkCoord(x - 8, y - 8, z - 8));
                }
            }
        }

        var levels = new byte[count];
        Array.Fill(levels, ObserverDetailScorer.NoLastLevel);
        var order = new int[count];
        var scratch = new ulong[count];
        ObserverView view = ForwardView();
        FoveationSettings settings = FoveationSettings.Default;

        for (int i = 0; i < 5; i++)
        {
            ObserverDetailScorer.SelectBatch(in view, true, in settings, targets, levels, order, scratch);
        }

        const int runs = 20;
        var watch = Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < runs; i++)
        {
            view.GazeDirection = DirectionAtYaw(i);
            ObserverDetailScorer.SelectBatch(in view, (i & 1) == 0, in settings, targets, levels, order, scratch);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        watch.Stop();

        _output.WriteLine($"SelectBatch over {count} targets: {watch.Elapsed.TotalMilliseconds / runs:F3} ms per call (machine under load).");
        Assert.Equal(0L, after - before);

        int level0 = 0;
        for (int i = 0; i < count; i++)
        {
            if (levels[i] == 0) level0++;
        }

        Assert.True(level0 <= settings.Level0Budget);
    }

    [Fact]
    public void AllSliderRanges_GiveFiniteOutputs_ForDegenerateInputs()
    {
        var bankMin = new ContinuousParameterBank();
        var bankMax = new ContinuousParameterBank();
        int found = 0;
        foreach (SliderDefinition def in ContinuousParameterBank.AllDefinitions)
        {
            ushort id = (ushort)def.Id;
            if (id < 910 || id > 929) continue;
            found++;
            bankMin.SetSliderValue(def.Id, def.MinValue);
            bankMax.SetSliderValue(def.Id, def.MaxValue);
        }

        Assert.Equal(17, found);

        FoveationSettings[] all = { FoveationSettings.FromBank(bankMin), FoveationSettings.FromBank(bankMax), FoveationSettings.Default };
        ObserverView[] views =
        {
            ForwardView(),
            new ObserverView { Position = Vector3.Zero, GazeDirection = Vector3.Zero, ViewHalfAngleDeg = 0f, PixelsPerDegree = 0f },
            new ObserverView { Position = new Vector3(5f, 5f, 5f), GazeDirection = -Vector3.UnitZ, ViewHalfAngleDeg = 180f, PixelsPerDegree = 1000f },
        };
        DetailTarget[] targets =
        {
            new() { Centre = Vector3.Zero, Radius = 0f, VoxelSize = 1f },          // at the eye, zero size
            new() { Centre = new Vector3(0f, 0f, 10f), Radius = 0f, VoxelSize = 0f }, // gaze parallel, zero size
            new() { Centre = new Vector3(0f, 0f, -10f), Radius = 1f, VoxelSize = 1f }, // behind
            new() { Centre = new Vector3(5f, 5f, 5f), Radius = 20f, VoxelSize = 1f }, // observer inside
        };

        foreach (FoveationSettings s in all)
        {
            foreach (ObserverView v in views)
            {
                var motion = new ObserverMotionState();
                bool settled = motion.Observe(v.Position, v.GazeDirection, 1, in s);
                settled = motion.Observe(v.Position, v.GazeDirection, 2, in s) && settled;
                Assert.True(float.IsFinite(motion.AngularSpeedRadPerSec));
                Assert.True(float.IsFinite(motion.LinearSpeedMetersPerSec));

                foreach (DetailTarget t in targets)
                {
                    foreach (byte last in new byte[] { ObserverDetailScorer.NoLastLevel, 0, 1, 2 })
                    {
                        DetailScore score = ObserverDetailScorer.Score(in v, settled, in t, last, in s);
                        Assert.True(float.IsFinite(score.EccentricityDeg));
                        Assert.True(float.IsFinite(score.AngularRadiusDeg));
                        Assert.True(float.IsFinite(score.PixelsPerVoxel));
                        Assert.True(float.IsFinite(score.Priority) && score.Priority >= 0f);
                        Assert.InRange(score.Level, (byte)0, ObserverDetailScorer.CoarsestLevel);
                    }
                }
            }
        }
    }

    // ---- Integration seam: FoveatedDetailMesher around DualContourMesher ----

    private static VoxelChunk FlatSoilChunk(ChunkCoord coord)
    {
        var chunk = new VoxelChunk(coord);
        for (int z = 0; z < VoxelChunk.SizeZ; z++)
            for (int x = 0; x < VoxelChunk.SizeX; x++)
                for (int y = 0; y <= 7; y++)
                    chunk.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam));
        return chunk;
    }

    private static ulong MeshHash(ChunkMeshData mesh)
    {
        var hash = new HashCode();
        hash.Add(mesh.VertexCount);
        hash.Add(mesh.IndexCount);
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            hash.Add(mesh.Vertices[i]);
            hash.Add(mesh.Normals[i]);
            hash.Add(mesh.Colors[i]);
        }

        for (int i = 0; i < mesh.IndexCount; i++)
        {
            hash.Add(mesh.Indices[i]);
        }

        return (uint)hash.ToHashCode();
    }

    private static FoveationSettings EnabledSettings()
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.FoveaDetailEnabled, 1f);
        return FoveationSettings.FromBank(bank);
    }

    private static ObserverView ViewLookingAt(Vector3 eye, Vector3 point) => new()
    {
        Position = eye,
        GazeDirection = Vector3.Normalize(point - eye),
        ViewHalfAngleDeg = 50f,
        PixelsPerDegree = 1080f / 70f,
    };

    [Fact]
    public void FoveatedMesher_Off_GivesTheMeshOfToday()
    {
        VoxelChunk chunk = FlatSoilChunk(new ChunkCoord(0, 0, 0));
        var plain = new ChunkMeshData();
        new DualContourMesher().GenerateMesh(chunk, plain);

        var foveated = new FoveatedDetailMesher(new DualContourMesher(), FoveationSettings.Default);
        Assert.False(FoveationSettings.Default.Enabled);
        // Look away from the chunk: with the slider off this must not matter.
        foveated.PublishObserver(ViewLookingAt(new Vector3(8f, 30f, -200f), new Vector3(8f, 30f, -400f)), settled: false);
        var mesh = new ChunkMeshData();
        foveated.GenerateMesh(chunk, mesh);

        Assert.Equal(MeshHash(plain), MeshHash(mesh));
    }

    [Fact]
    public void FoveatedMesher_On_GivesTheFullMeshInsideTheCone_AndACoarserMeshOutsideIt()
    {
        VoxelChunk chunk = FlatSoilChunk(new ChunkCoord(0, 0, 0));
        var plain = new ChunkMeshData();
        new DualContourMesher().GenerateMesh(chunk, plain);

        var foveated = new FoveatedDetailMesher(new DualContourMesher(), EnabledSettings());
        Vector3 chunkCentre = FoveatedDetailMesher.ChunkTarget(chunk.Coord).Centre;
        Vector3 eye = chunkCentre + new Vector3(0f, 20f, -40f);

        foveated.PublishObserver(ViewLookingAt(eye, chunkCentre), settled: true);
        var inside = new ChunkMeshData();
        foveated.GenerateMesh(chunk, inside);
        Assert.Equal(0, foveated.LastLevel);
        Assert.Equal(MeshHash(plain), MeshHash(inside));

        // Look the other way: the chunk is outside the view.
        foveated.PublishObserver(ViewLookingAt(eye, eye + new Vector3(0f, 0f, -1f)), settled: true);
        var outside = new ChunkMeshData();
        foveated.GenerateMesh(chunk, outside);
        Assert.Equal(ObserverDetailScorer.CoarsestLevel, foveated.LastLevel);
        Assert.True(outside.IndexCount < plain.IndexCount,
            $"Outside the cone the mesh must be coarser ({outside.IndexCount / 3} triangles, full {plain.IndexCount / 3}).");

        // The inner mesher keeps its own settings after a coarse mesh.
        Assert.True(foveated.Inner.EnableAdaptiveOctreeCollapse);
        Assert.False(foveated.Inner.EnableDistantLevel2OctreeCollapse);
        var again = new ChunkMeshData();
        foveated.Inner.GenerateMesh(chunk, again);
        Assert.Equal(MeshHash(plain), MeshHash(again));
    }

    [Fact]
    public void SimulationVoxels_AreTheSame_WithAndWithoutTheSelection()
    {
        const int ticks = 30;
        ulong hashWithout = RunWorld(useFoveation: false, out int trianglesWithout, out _);
        ulong hashWith = RunWorld(useFoveation: true, out int trianglesWith, out int coarseChunks);

        Assert.Equal(hashWithout, hashWith);
        Assert.True(coarseChunks > 0, "The selection must be active in the run with foveation.");
        Assert.True(trianglesWith < trianglesWithout, $"Meshes with foveation: {trianglesWith}, without: {trianglesWithout}.");

        static ulong RunWorld(bool useFoveation, out int triangles, out int coarseChunks)
        {
            var world = new VoxelWorld();
            for (int cx = -2; cx <= 2; cx++)
            {
                for (int cz = -2; cz <= 2; cz++)
                {
                    VoxelChunk chunk = world.GetOrCreateChunk(new ChunkCoord(cx, 0, cz));
                    for (int z = 0; z < VoxelChunk.SizeZ; z++)
                        for (int x = 0; x < VoxelChunk.SizeX; x++)
                            for (int y = 0; y <= 7; y++)
                                chunk.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                }
            }

            var inner = new DualContourMesher();
            var foveated = new FoveatedDetailMesher(inner, EnabledSettings());
            IVoxelMesher mesher = useFoveation ? foveated : inner;
            FoveationSettings settings = EnabledSettings();

            var coords = new List<ChunkCoord>(world.Chunks.Keys);
            coords.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
            var targets = new DetailTarget[coords.Count];
            for (int i = 0; i < coords.Count; i++)
            {
                targets[i] = FoveatedDetailMesher.ChunkTarget(coords[i]);
            }

            var levels = new byte[targets.Length];
            Array.Fill(levels, ObserverDetailScorer.NoLastLevel);
            var order = new int[targets.Length];
            var scratch = new ulong[targets.Length];
            var motion = new ObserverMotionState();
            var meshes = new List<ChunkMeshData>();
            triangles = 0;

            for (ulong tick = 1; tick <= ticks; tick++)
            {
                // The simulation edits: dig one voxel each tick at a place from the tick index.
                int wx = (int)(tick * 7 % 80) - 40;
                int wz = (int)(tick * 13 % 80) - 40;
                world.SetVoxel(wx, 7, wz, Voxel.Air);

                if (useFoveation)
                {
                    Vector3 eye = new(0f, 30f, -60f);
                    Vector3 gaze = DirectionAtYaw(tick * 2f) + new Vector3(0f, -0.4f, 0f);
                    bool settled = motion.Observe(eye, gaze, tick, in settings);
                    var view = new ObserverView
                    {
                        Position = eye,
                        GazeDirection = gaze,
                        AngularSpeedRadPerSec = motion.AngularSpeedRadPerSec,
                        ViewHalfAngleDeg = 50f,
                        PixelsPerDegree = 1080f / 70f,
                    };
                    ObserverDetailScorer.SelectBatch(in view, settled, in settings, targets, levels, order, scratch);
                    foveated.PublishObserver(in view, settled);
                }

                meshes.Clear();
                world.RemeshDirty(mesher, meshes);
                foreach (ChunkMeshData m in meshes)
                {
                    triangles += m.TriangleCount;
                }
            }

            coarseChunks = foveated.LevelCounts[1] + foveated.LevelCounts[2];

            ulong hash = 14695981039346656037UL; // FNV-1a offset basis
            foreach (ChunkCoord coord in coords)
            {
                world.TryGetChunk(coord, out VoxelChunk? chunk);
                for (int z = 0; z < VoxelChunk.SizeZ; z++)
                    for (int y = 0; y < VoxelChunk.SizeY; y++)
                        for (int x = 0; x < VoxelChunk.SizeX; x++)
                        {
                            Voxel v = chunk!.GetVoxel(x, y, z);
                            foreach (byte b in MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref v, 1)))
                            {
                                hash = (hash ^ b) * 1099511628211UL; // FNV-1a prime
                            }
                        }
            }

            return hash;
        }
    }

    // ---- Chunk selector: budgeted levels drive the meshes, bounded remesh work ----

    private static FoveationSettings SelectorSettings(int maxRemesh)
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.FoveaDetailEnabled, 1f);
        bank.SetSliderValue(SliderId.FoveaMaxRemeshPerSelect, maxRemesh);
        return FoveationSettings.FromBank(bank);
    }

    [Fact]
    public void ChunkSelector_ReportsChangedChunksOnce_AndRespectsTheRemeshLimit()
    {
        var front = new ChunkCoord(0, 0, 4);    // on the gaze axis: keeps the full mesh
        var behind = new ChunkCoord(0, 0, -6);  // behind the observer: goes to level 2
        var behind2 = new ChunkCoord(1, 0, -6); // behind the observer: goes to level 2
        ChunkCoord[] chunks = { behind, front, behind2 };
        var changed = new ChunkCoord[chunks.Length];
        ObserverView view = ViewLookingAt(new Vector3(8f, 8f, 8f), FoveatedDetailMesher.ChunkTarget(front).Centre);

        var mesher = new FoveatedDetailMesher(new DualContourMesher(), SelectorSettings(16));
        var selector = new FoveatedChunkSelector(16);
        FoveationSettings all = SelectorSettings(16);

        // The meshes that exist are full meshes: only the chunks that go coarser change.
        Assert.Equal(2, selector.Select(in view, true, in all, chunks, mesher, changed));
        Assert.Equal(1, selector.LevelCounts[0]);
        Assert.Equal(2, selector.LevelCounts[2]);
        Assert.Equal(0, selector.Select(in view, true, in all, chunks, mesher, changed));

        // With a limit of one remesh per call, the chunks change one at a time, in index order for equal scores.
        var limited = new FoveatedChunkSelector(16);
        FoveationSettings one = SelectorSettings(1);
        Assert.Equal(1, limited.Select(in view, true, in one, chunks, mesher, changed));
        Assert.Equal(behind, changed[0]);
        Assert.Equal(1, limited.PendingCount);
        Assert.Equal(1, limited.Select(in view, true, in one, chunks, mesher, changed));
        Assert.Equal(behind2, changed[0]);
        Assert.Equal(0, limited.Select(in view, true, in one, chunks, mesher, changed));
        Assert.Equal(0, limited.PendingCount);

        // A fast turn lowers the level of the foveal chunk: it must get a new mesh.
        Assert.Equal(1, selector.Select(in view, false, in all, chunks, mesher, changed));
        Assert.Equal(front, changed[0]);
    }

    [Fact]
    public void ChunkSelector_TurningOnWithAllTargetsAtLevel0_MarksZeroChunksDirty()
    {
        // Chunks in front of the observer, all inside the foveal cone and near: all want level 0.
        ChunkCoord[] chunks = { new(0, 0, 3), new(0, 0, 4), new(0, 0, 5) };
        var changed = new ChunkCoord[chunks.Length];
        ObserverView view = ViewLookingAt(new Vector3(8f, 8f, 8f), FoveatedDetailMesher.ChunkTarget(chunks[1]).Centre);
        var mesher = new FoveatedDetailMesher(new DualContourMesher(), SelectorSettings(16));
        var selector = new FoveatedChunkSelector(16);
        FoveationSettings settings = SelectorSettings(16);

        Assert.Equal(0, selector.Select(in view, true, in settings, chunks, mesher, changed));
        Assert.Equal(3, selector.LevelCounts[0]);
    }

    [Fact]
    public void ChunkSelector_ChunkMeshedAtItsOwnScore_IsNotMeshedAgain()
    {
        VoxelChunk chunk = FlatSoilChunk(new ChunkCoord(0, 0, 0));
        Vector3 centre = FoveatedDetailMesher.ChunkTarget(chunk.Coord).Centre;
        Vector3 eye = centre + new Vector3(0f, 20f, -40f);
        ObserverView away = ViewLookingAt(eye, eye + new Vector3(0f, 0f, -1f));
        var mesher = new FoveatedDetailMesher(new DualContourMesher(), SelectorSettings(16));
        mesher.PublishObserver(in away, settled: true);

        // A new chunk streams in: the mesher meshes it at its own score (level 2, out of view) and records that.
        mesher.GenerateMesh(chunk, new ChunkMeshData());
        Assert.Equal(2, mesher.MeshedLevel(chunk.Coord));

        var selector = new FoveatedChunkSelector(16);
        FoveationSettings settings = SelectorSettings(16);
        ChunkCoord[] chunks = { chunk.Coord };
        var changed = new ChunkCoord[1];
        Assert.Equal(0, selector.Select(in away, true, in settings, chunks, mesher, changed));
        Assert.Equal(1, selector.LevelCounts[2]);
    }

    [Fact]
    public void ChunkSelector_SteadyState_DoesNotAllocate()
    {
        var chunks = new ChunkCoord[4096];
        int n = 0;
        for (int x = 0; x < 16; x++)
            for (int y = 0; y < 16; y++)
                for (int z = 0; z < 16; z++)
                    chunks[n++] = new ChunkCoord(x - 8, y - 8, z - 8);

        var changed = new ChunkCoord[chunks.Length];
        var mesher = new FoveatedDetailMesher(new DualContourMesher(), SelectorSettings(256));
        var selector = new FoveatedChunkSelector(chunks.Length);
        FoveationSettings settings = SelectorSettings(256);
        ObserverView view = ForwardView();

        // Warm-up: every chunk gets a last level and a published level.
        for (int i = 0; i < 40; i++)
        {
            selector.Select(in view, true, in settings, chunks, mesher, changed);
        }

        Assert.Equal(0, selector.PendingCount);

        // A steady view changes no level: the selection does not allocate.
        int changes = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++)
        {
            changes += selector.Select(in view, true, in settings, chunks, mesher, changed);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, changes);
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void FoveatedMesher_AssignedLevel_WinsOverTheOwnScore()
    {
        VoxelChunk chunk = FlatSoilChunk(new ChunkCoord(0, 0, 0));
        var plain = new ChunkMeshData();
        new DualContourMesher().GenerateMesh(chunk, plain);

        var foveated = new FoveatedDetailMesher(new DualContourMesher(), EnabledSettings());
        Vector3 centre = FoveatedDetailMesher.ChunkTarget(chunk.Coord).Centre;
        foveated.PublishObserver(ViewLookingAt(centre + new Vector3(0f, 20f, -40f), centre), settled: true);

        foveated.PublishAssignedLevels(new Dictionary<ChunkCoord, byte> { [chunk.Coord] = 2 }.ToFrozenDictionary());
        var coarse = new ChunkMeshData();
        foveated.GenerateMesh(chunk, coarse);
        Assert.Equal(2, foveated.LastLevel);
        Assert.True(coarse.IndexCount < plain.IndexCount);

        foveated.PublishAssignedLevels(null);
        var full = new ChunkMeshData();
        foveated.GenerateMesh(chunk, full);
        Assert.Equal(0, foveated.LastLevel);
        Assert.Equal(MeshHash(plain), MeshHash(full));
    }

    [Fact]
    public void FoveatedMesher_LevelTableSwap_IsSafeWhileAnotherThreadMeshes()
    {
        VoxelChunk chunk = FlatSoilChunk(new ChunkCoord(0, 0, 0));
        var foveated = new FoveatedDetailMesher(new DualContourMesher(), EnabledSettings());
        Vector3 centre = FoveatedDetailMesher.ChunkTarget(chunk.Coord).Centre;
        foveated.PublishObserver(ViewLookingAt(centre + new Vector3(0f, 20f, -40f), centre), settled: true);

        // Two tables with many entries, so a torn read of a table that changes in place would show.
        var table1 = new Dictionary<ChunkCoord, byte>();
        var table2 = new Dictionary<ChunkCoord, byte>();
        for (int i = 0; i < 2000; i++)
        {
            table1[new ChunkCoord(i, 1, 0)] = 1;
            table2[new ChunkCoord(0, 1, i)] = 2;
        }

        table1[chunk.Coord] = 1;
        table2[chunk.Coord] = 2;
        FrozenDictionary<ChunkCoord, byte> frozen1 = table1.ToFrozenDictionary();
        FrozenDictionary<ChunkCoord, byte> frozen2 = table2.ToFrozenDictionary();
        foveated.PublishAssignedLevels(frozen1);

        var stop = new ManualResetEventSlim(false);
        Exception? meshError = null;
        int meshes = 0;
        bool badLevel = false;
        var mesherThread = new Thread(() =>
        {
            try
            {
                var mesh = new ChunkMeshData();
                while (!stop.IsSet)
                {
                    foveated.GenerateMesh(chunk, mesh);
                    byte level = foveated.LastLevel;
                    if (level != 1 && level != 2) badLevel = true;
                    meshes++;
                }
            }
            catch (Exception e)
            {
                meshError = e;
            }
        });
        mesherThread.Start();

        // The selection thread (here: the test thread) swaps the tables while the other thread meshes.
        int swaps = 0;
        var watch = Stopwatch.StartNew();
        while ((meshes < 50 || swaps < 1000) && watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            foveated.PublishAssignedLevels((swaps & 1) == 0 ? frozen2 : frozen1);
            swaps++;
        }

        stop.Set();
        mesherThread.Join();

        Assert.Null(meshError);
        Assert.False(badLevel, "Each mesh must use a level from one of the published tables.");
        Assert.True(meshes > 0);
        Assert.Equal(meshes, foveated.LevelCounts[1] + foveated.LevelCounts[2]);
    }

    [Fact]
    public void ChunkSelector_ForgetAndRetainOnly_RemoveTheLevelsOfUnloadedChunks()
    {
        var behind = new ChunkCoord(0, 0, -6);
        var other = new ChunkCoord(0, 0, 4);
        ChunkCoord[] chunks = { behind };
        var changed = new ChunkCoord[2];
        ObserverView view = ViewLookingAt(new Vector3(8f, 8f, 8f), FoveatedDetailMesher.ChunkTarget(other).Centre);
        var mesher = new FoveatedDetailMesher(new DualContourMesher(), SelectorSettings(16));
        var selector = new FoveatedChunkSelector(16);
        FoveationSettings settings = SelectorSettings(16);

        Assert.Equal(1, selector.Select(in view, true, in settings, chunks, mesher, changed));
        Assert.Equal(0, selector.Select(in view, true, in settings, chunks, mesher, changed));
        selector.Forget(behind);

        // The chunk loads again with a full mesh: it is new to the selector, so it goes coarser again.
        Assert.Equal(1, selector.Select(in view, true, in settings, chunks, mesher, changed));

        // A rescan without the chunk prunes it.
        selector.RetainOnly(new[] { other }, mesher);
        Assert.Equal(1, selector.Select(in view, true, in settings, chunks, mesher, changed));
    }

    [Fact]
    public void SelectBatch_BudgetHoldMargin_StopsSwapsAtTheBudgetCutWhileTheGazeJitters()
    {
        int swapsWith = CountSwaps(0.5f);
        int swapsWithout = CountSwaps(0f);
        Assert.Equal(0.5f, FoveationSettings.Default.BudgetHoldMargin);
        Assert.Equal(0, swapsWith);
        Assert.True(swapsWithout > 10, $"Without the hold margin the targets at the cut must swap (swaps: {swapsWithout}).");

        static int CountSwaps(float holdMargin)
        {
            FoveationSettings d = FoveationSettings.Default;
            var settings = new FoveationSettings(true, d.ConeHalfAngleDeg, d.AcuityHalfEccentricityDeg, d.Level1MinAcuity,
                d.HysteresisMarginDeg, d.HysteresisPixelMargin, d.SaccadeSpeedDegPerSec, d.FastTravelSpeedMetersPerSec,
                d.SettleTimeSeconds, level0Budget: 3, d.Level1Budget, d.Level0MinPixelsPerVoxel, d.Level1MinPixelsPerVoxel,
                d.CoarseResidualScale, d.ReselectIntervalTicks, d.MaxRemeshPerSelect, holdMargin);

            // Ten small targets in a row across the gaze, 0.2 degrees apart; more want level 0 than the budget gives.
            var targets = new DetailTarget[10];
            for (int i = 0; i < targets.Length; i++)
            {
                targets[i] = TargetAt(-0.9f + (i * 0.2f), 64f, 0.05f);
            }

            var levels = new byte[targets.Length];
            Array.Fill(levels, ObserverDetailScorer.NoLastLevel);
            var previous = new byte[targets.Length];
            var order = new int[targets.Length];
            var scratch = new ulong[targets.Length];
            ObserverView view = ForwardView();
            int swaps = 0;
            for (int tick = 0; tick < 60; tick++)
            {
                // The gaze jitters by 0.3 degrees each selection.
                view.GazeDirection = DirectionAtYaw((tick & 1) == 0 ? 0.3f : -0.3f);
                ObserverDetailScorer.SelectBatch(in view, true, in settings, targets, levels, order, scratch);
                if (tick > 0)
                {
                    for (int i = 0; i < levels.Length; i++)
                    {
                        if (levels[i] != previous[i]) swaps++;
                    }
                }

                Array.Copy(levels, previous, levels.Length);
            }

            return swaps;
        }
    }

    [Fact]
    public void FoveatedMesher_MicroVoxelBricks_Emit125mmDetailInFovea_AndCoarseQefOutsideWithZeroGc()
    {
        VoxelChunk chunk = FlatSoilChunk(new ChunkCoord(0, 0, 0));
        var pool = new CopyOnWriteMicroBrickPool();

        // Carve a 12.5cm micro-voxel notch in a surface cell inside the chunk.
        chunk.SetVoxel(8, 7, 8, Voxel.CreateSolid(MaterialId.RockGranite).WithMicroCarved());
        var brick = MicroVoxelBrick8x8x8.Full;
        for (int sy = 4; sy < 8; sy++)
            for (int sz = 0; sz < 4; sz++)
                for (int sx = 0; sx < 8; sx++)
                    brick.SetSubVoxel(sx, sy, sz, false);
        pool.UpdateBrick(8, 7, 8, in brick, MaterialId.RockGranite);

        var inner = new DualContourMesher { MicroBrickPool = pool };
        var foveated = new FoveatedDetailMesher(inner, EnabledSettings());
        Vector3 chunkCentre = FoveatedDetailMesher.ChunkTarget(chunk.Coord).Centre;
        Vector3 eye = chunkCentre + new Vector3(0f, 20f, -40f);

        // Inside the foveal cone (settled): Level 0 emits full QEF + 12.5cm micro-voxel faces.
        foveated.PublishObserver(ViewLookingAt(eye, chunkCentre), settled: true);
        var fovealMesh = new ChunkMeshData();
        foveated.GenerateMesh(chunk, fovealMesh);
        Assert.Equal(0, foveated.LastLevel);

        // Outside the foveal cone: Level 2 emits coarse QEF collapse without 12.5cm micro-voxel subdivision.
        foveated.PublishObserver(ViewLookingAt(eye, eye + new Vector3(0f, 0f, -1f)), settled: true);
        var peripheralMesh = new ChunkMeshData();
        foveated.GenerateMesh(chunk, peripheralMesh);
        Assert.Equal(ObserverDetailScorer.CoarsestLevel, foveated.LastLevel);
        Assert.True(fovealMesh.IndexCount > peripheralMesh.IndexCount,
            $"Foveal mesh with 12.5cm micro-voxels ({fovealMesh.IndexCount / 3} tris) must exceed coarse peripheral mesh ({peripheralMesh.IndexCount / 3} tris).");

        // Zero steady-state GC allocations in both foveal (Level 0) and peripheral (Level 2) passes.
        for (int i = 0; i < 4; i++)
        {
            foveated.PublishObserver(ViewLookingAt(eye, chunkCentre), settled: true);
            foveated.GenerateMesh(chunk, fovealMesh);
            foveated.PublishObserver(ViewLookingAt(eye, eye + new Vector3(0f, 0f, -1f)), settled: true);
            foveated.GenerateMesh(chunk, peripheralMesh);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            foveated.PublishObserver(ViewLookingAt(eye, chunkCentre), settled: true);
            foveated.GenerateMesh(chunk, fovealMesh);
            foveated.PublishObserver(ViewLookingAt(eye, eye + new Vector3(0f, 0f, -1f)), settled: true);
            foveated.GenerateMesh(chunk, peripheralMesh);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void PrioritizeChunkCoords_OrdersFovealChunksFirst_WithZeroGc()
    {
        var behind = new ChunkCoord(0, 0, -6);
        var peripheral = new ChunkCoord(4, 0, 4);
        var foveal = new ChunkCoord(0, 0, 4);
        ChunkCoord[] coords = { behind, peripheral, foveal };

        var targets = new DetailTarget[coords.Length];
        var levels = new byte[coords.Length];
        var order = new int[coords.Length];
        var scratch = new ulong[coords.Length];

        ObserverView view = ViewLookingAt(new Vector3(8f, 8f, 8f), FoveatedDetailMesher.ChunkTarget(foveal).Centre);
        FoveationSettings settings = EnabledSettings();

        for (int i = 0; i < 3; i++)
            ObserverDetailScorer.PrioritizeChunkCoords(in view, true, in settings, coords, targets, levels, order, scratch);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
            ObserverDetailScorer.PrioritizeChunkCoords(in view, true, in settings, coords, targets, levels, order, scratch);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.Equal(2, order[0]); // foveal chunk first
        Assert.Equal(0, levels[2]);
        Assert.Equal(ObserverDetailScorer.CoarsestLevel, levels[0]);
    }
}
