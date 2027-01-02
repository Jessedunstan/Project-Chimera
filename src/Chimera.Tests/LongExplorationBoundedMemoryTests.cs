using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Independent verification (Invariant VI) for Milestone 1 bounded-memory &amp; leak-prevention guards
/// across simulated 10 km exploration:
/// 1. Radial VoxelWorld.AdvanceReaderEpoch() reclamation &amp; 0-byte steady-state chunk recycling.
/// 2. FarLOD quadtree node budget (&lt;= FarLodMaxNodes = 2048) &amp; distant/stale subtree reclamation.
/// 3. O(1) HashSet + swap-remove radial chunk tracking &amp; deferred eviction deduplication.
/// 4. MicroVoxelForestPresenter _queuedPopulateSet cleanup &amp; O(1) RemoveActiveTreeSwap index parity.
/// </summary>
public sealed class LongExplorationBoundedMemoryTests
{
    private const int FarLodMaxNodes = 2048;
    private const int FarLodReclaimHighWaterNodes = FarLodMaxNodes - 128;
    private const int FarLodReclaimTargetActiveNodes = FarLodMaxNodes - 512;
    private const int FarLodMaxQuads = FarLodMaxNodes / 4;
    private const int FarLodMaxInstances = 768;

    private static string RepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Chimera.sln")))
        {
            dir = Directory.GetParent(dir)?.FullName;
        }
        Assert.NotNull(dir);
        return dir!;
    }

    // -------------------------------------------------------------------------
    // Guard 1: Radial VoxelWorld.AdvanceReaderEpoch() across 10 km streaming
    // -------------------------------------------------------------------------

    [Fact]
    public void TenKmRadialStreamingCarvingAndPruning_WithAdvanceReaderEpoch_KeepsRetiredAndPooledChunksBounded()
    {
        HollowSphereConfig config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        HollowSphereWorld hollow = HollowSphereGenerator.CreateStreamingWorld(in config);
        VoxelWorld world = hollow.World;
        Assert.True(world.StreamsChunks);

        // Tangential disc along the 5,000 m inner shell, traveling a 10 km geodesic arc (2.0 radians).
        var streamCfg = new RadialSurfaceStreamConfig(
            tangentialRadiusChunks: 3,
            surfaceDepthChunks: 2,
            undergroundDepthExpandChunks: 2,
            undergroundEntryDepthMeters: 4.0f,
            maxChunks: 96);
        var planner = new RadialSurfaceChunkPlanner(capacity: 512);
        var planned = new ChunkCoord[streamCfg.MaxChunks];
        var toUnload = new List<ChunkCoord>(256);

        const int steps = 65; // ~156 m per step => >10,000 m total geodesic travel
        const float arcSpanRad = 2.04f; // 5000 m * 2.04 rad = 10,200 m
        float totalArcMeters = 0.0f;
        Vector3 prevPos = Vector3.Zero;
        int totalLoaded = 0;
        int totalUnloaded = 0;
        int maxResident = 0;
        int maxRetired = 0;
        int maxPooled = 0;

        for (int step = 0; step < steps; step++)
        {
            float theta = (step / (float)(steps - 1)) * arcSpanRad;
            Vector3 radialDir = new(MathF.Sin(theta), -MathF.Cos(theta), 0.0f);
            float surfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, radialDir);
            Vector3 playerPos = config.SphereCenter + (radialDir * (surfR - 1.5f));
            if (step > 0)
            {
                totalArcMeters += Vector3.Distance(prevPos, playerPos);
            }
            prevPos = playerPos;

            // Prune chunks outside active surface-spread window (matching MainWorld.RadialHollowEarth.ChunkPool.cs)
            toUnload.Clear();
            foreach (ChunkCoord resident in world.Chunks.Keys)
            {
                if (!RadialSurfaceChunkPlanner.IsChunkInSurfaceSpreadRange(in config, playerPos, resident, in streamCfg))
                {
                    toUnload.Add(resident);
                }
            }
            for (int i = 0; i < toUnload.Count; i++)
            {
                if (world.UnloadChunk(toUnload[i]))
                {
                    totalUnloaded++;
                }
            }

            // Stream & carve new chunks along the 10 km path
            int plannedCount = planner.CollectPrioritizedSurfaceChunks(in config, playerPos, planned, in streamCfg);
            for (int i = 0; i < plannedCount; i++)
            {
                ChunkCoord coord = planned[i];
                if (world.TryGetChunk(coord, out _))
                {
                    continue;
                }
                VoxelChunk detached = world.RentDetachedChunk(coord);
                HollowSphereGenerator.CarveDetachedChunk(detached, in config);
                world.InsertGeneratedChunkRaw(detached, markIsosurfaceFaceNeighborsDirty: true);
                totalLoaded++;
            }

            // Simulate main-thread frame cadence advancing the reader epoch
            world.AdvanceReaderEpoch();
            world.AdvanceReaderEpoch();

            maxResident = Math.Max(maxResident, world.ChunkCount);
            maxRetired = Math.Max(maxRetired, world.RetiredChunkCount);
            maxPooled = Math.Max(maxPooled, world.PooledChunkCount);
        }

        // Flush final reader epochs
        world.AdvanceReaderEpoch();
        world.AdvanceReaderEpoch();

        Assert.True(totalArcMeters >= 10_000.0f, $"Expected >= 10,000 m travel, got {totalArcMeters:F1} m.");
        Assert.True(totalLoaded > 500, $"Expected > 500 chunks streamed over 10 km, got {totalLoaded}.");
        Assert.True(totalUnloaded > 400, $"Expected > 400 chunks unloaded over 10 km, got {totalUnloaded}.");
        Assert.True(maxResident <= streamCfg.MaxChunks + 32, $"Resident chunks grew unbounded: {maxResident}.");
        Assert.True(maxRetired <= VoxelWorld.RetiredChunkCapacity, $"Retired chunks exceeded ring capacity: {maxRetired}.");
        Assert.True(maxPooled <= VoxelWorld.MaxPooledChunks, $"Pooled chunks exceeded pool capacity: {maxPooled}.");
        Assert.Equal(0, world.RetiredChunkCount);
        Assert.Equal(0L, world.DroppedRetiredChunkCount);
        Assert.Equal(0L, world.DroppedPooledChunkCount);
    }

    [Fact]
    public void RadialStreamingCycle_RentInsertUnloadAdvanceEpoch_AllocatesZeroSteadyStateBytes()
    {
        HollowSphereConfig config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        HollowSphereWorld hollow = HollowSphereGenerator.CreateStreamingWorld(in config);
        VoxelWorld world = hollow.World;

        void StepWindow(int step)
        {
            // Sliding 16-chunk window moving forward along X (simulating continuous 10 km traversal)
            var enter = new ChunkCoord(step + 16, -312, 0);
            var leave = new ChunkCoord(step, -312, 0);

            VoxelChunk chunk = world.RentDetachedChunk(enter);
            chunk.SetVoxel(0, 0, 0, Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.RockGranite));
            world.InsertGeneratedChunkRaw(chunk, markIsosurfaceFaceNeighborsDirty: true);
            world.UnloadChunk(leave);
            world.AdvanceReaderEpoch();
        }

        // Warm up resident window & retire/pool buffers
        for (int i = 0; i < 16; i++)
        {
            var c = new ChunkCoord(i, -312, 0);
            VoxelChunk warm = world.RentDetachedChunk(c);
            world.InsertGeneratedChunkRaw(warm, markIsosurfaceFaceNeighborsDirty: false);
        }
        for (int i = 0; i < 200; i++)
        {
            StepWindow(i);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 200; i < 900; i++) // 700 chunks * 16 m = 11.2 km of steady-state sliding window
        {
            StepWindow(i);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
        Assert.Equal(16, world.ChunkCount);
        Assert.Equal(0L, world.DroppedRetiredChunkCount);
        Assert.Equal(0L, world.DroppedPooledChunkCount);
    }

    // -------------------------------------------------------------------------
    // Guard 2: FarLOD Quadtree Budget (<= FarLodMaxNodes = 2048) & Reclamation
    // -------------------------------------------------------------------------

    private struct SimFarLodNode
    {
        public int Face;
        public int Level;
        public float UMin, UMax, VMin, VMax;
        public int FirstChild;
        public int LastUsedFrame;
        public Vector3 Center;
        public float BoundingRadius;
    }

    private sealed class FarLodBudgetHarness
    {
        private static readonly Vector3[] FaceNormals =
        [
            Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ
        ];
        private static readonly Vector3[] FaceU =
        [
            Vector3.UnitZ, -Vector3.UnitZ, Vector3.UnitX, Vector3.UnitX, -Vector3.UnitX, Vector3.UnitX
        ];
        private static readonly Vector3[] FaceV =
        [
            Vector3.UnitY, Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ, Vector3.UnitY, Vector3.UnitY
        ];

        private readonly HollowSphereConfig _config;
        private readonly SimFarLodNode[] _nodes = new SimFarLodNode[FarLodMaxNodes];
        private readonly int[] _freeQuadStarts = new int[FarLodMaxQuads];
        private readonly int _maxLevel;
        private int _nodeCount;
        private int _freeQuadCount;
        private int _frameCounter;
        private int _pendingVisibleCount;
        private Vector3 _lastCamPos;

        public int NodeCount => _nodeCount;
        public int FreeQuadCount => _freeQuadCount;
        public int ActiveNodeCount => _nodeCount - (_freeQuadCount * 4);
        public int MaxObservedNodeCount { get; private set; }
        public int MaxObservedActiveCount { get; private set; }
        public int ReclamationInvocations { get; private set; }
        public int TotalFreedQuads { get; private set; }

        public FarLodBudgetHarness(in HollowSphereConfig config)
        {
            _config = config;
            _maxLevel = config.InnerRadius >= 8000.0f ? 7 : (config.InnerRadius >= 1500.0f ? 6 : 4);
            for (int f = 0; f < 6; f++)
            {
                InitNode(_nodeCount++, f, 0, -1.0f, 1.0f, -1.0f, 1.0f);
            }
        }

        public void StepFrame(Vector3 camPos, Vector3 camFwd, Vector3 playerPos)
        {
            _frameCounter++;
            _lastCamPos = camPos;

            if (ActiveNodeCount >= FarLodReclaimHighWaterNodes)
            {
                ReclaimDistant(camPos, FarLodReclaimTargetActiveNodes);
            }

            _pendingVisibleCount = 0;
            for (int f = 0; f < 6; f++)
            {
                Traverse(f, camPos, camFwd, playerPos);
            }

            MaxObservedNodeCount = Math.Max(MaxObservedNodeCount, _nodeCount);
            MaxObservedActiveCount = Math.Max(MaxObservedActiveCount, ActiveNodeCount);
        }

        private void InitNode(int idx, int face, int level, float u0, float u1, float v0, float v1)
        {
            Vector3 fn = FaceNormals[face];
            Vector3 fu = FaceU[face];
            Vector3 fv = FaceV[face];
            float uc = 0.5f * (u0 + u1);
            float vc = 0.5f * (v0 + v1);
            Vector3 dir = Vector3.Normalize(fn + (fu * uc) + (fv * vc));
            float rCenter = HollowSphereGenerator.EvaluateLocalInnerRadius(in _config, dir);
            Vector3 centerPos = _config.SphereCenter + (dir * rCenter);

            Vector3 c00 = _config.SphereCenter + (Vector3.Normalize(fn + (fu * u0) + (fv * v0)) * rCenter);
            Vector3 c11 = _config.SphereCenter + (Vector3.Normalize(fn + (fu * u1) + (fv * v1)) * rCenter);
            float halfSpan = 0.5f * Vector3.Distance(c00, c11);
            float reliefPad = MathF.Max(16.0f, _config.ReliefAmplitude * 0.65f);

            _nodes[idx] = new SimFarLodNode
            {
                Face = face,
                Level = level,
                UMin = u0,
                UMax = u1,
                VMin = v0,
                VMax = v1,
                FirstChild = -1,
                LastUsedFrame = _frameCounter,
                Center = centerPos,
                BoundingRadius = halfSpan + reliefPad
            };
        }

        private void Traverse(int nodeIdx, Vector3 camPos, Vector3 camFwd, Vector3 playerPos)
        {
            ref SimFarLodNode node = ref _nodes[nodeIdx];
            node.LastUsedFrame = _frameCounter;

            // Back-hemisphere cone culling matching forward-looking camera frustum
            Vector3 toNode = node.Center - camPos;
            float distToCam = toNode.Length();
            if (distToCam > node.BoundingRadius + 1.0f)
            {
                if (Vector3.Dot(toNode, camFwd) < -node.BoundingRadius)
                {
                    return;
                }
            }

            float distToPlayer = Vector3.Distance(playerPos, node.Center);
            if (distToPlayer + node.BoundingRadius < 104.0f - 8.0f)
            {
                return;
            }

            bool wantsSplit = node.Level < _maxLevel &&
                _pendingVisibleCount + 16 < FarLodMaxInstances &&
                (node.BoundingRadius / MathF.Max(20.0f, distToCam)) > 0.36f;

            if (wantsSplit)
            {
                if (node.FirstChild < 0)
                {
                    SplitChildren(nodeIdx);
                }

                int childStart = _nodes[nodeIdx].FirstChild;
                if (childStart >= 0)
                {
                    for (int c = 0; c < 4; c++)
                    {
                        Traverse(childStart + c, camPos, camFwd, playerPos);
                    }
                    return;
                }
            }

            if (_pendingVisibleCount < FarLodMaxInstances)
            {
                _pendingVisibleCount++;
            }
        }

        private void SplitChildren(int nodeIdx)
        {
            if (_nodes[nodeIdx].FirstChild >= 0) return;
            if (_freeQuadCount == 0 && _nodeCount + 4 > FarLodMaxNodes)
            {
                ReclaimDistant(_lastCamPos, FarLodReclaimTargetActiveNodes, skipCurrentFrame: true);
                if (_freeQuadCount == 0 && _nodeCount + 4 > FarLodMaxNodes) return;
            }

            int fc = _freeQuadCount > 0 ? _freeQuadStarts[--_freeQuadCount] : AllocateTail();
            ref readonly SimFarLodNode node = ref _nodes[nodeIdx];
            float um = 0.5f * (node.UMin + node.UMax);
            float vm = 0.5f * (node.VMin + node.VMax);
            int f = node.Face;
            int lvl = node.Level + 1;

            InitNode(fc + 0, f, lvl, node.UMin, um, node.VMin, vm);
            InitNode(fc + 1, f, lvl, um, node.UMax, node.VMin, vm);
            InitNode(fc + 2, f, lvl, node.UMin, um, vm, node.VMax);
            InitNode(fc + 3, f, lvl, um, node.UMax, vm, node.VMax);
            _nodes[nodeIdx].FirstChild = fc;
        }

        private int AllocateTail()
        {
            int fc = _nodeCount;
            _nodeCount += 4;
            return fc;
        }

        private void ReclaimDistant(Vector3 camPos, int targetActiveNodes, bool skipCurrentFrame = false)
        {
            if (ActiveNodeCount <= targetActiveNodes && _freeQuadCount > 0) return;
            ReclamationInvocations++;

            for (int i = 0; i < _nodeCount && (ActiveNodeCount > targetActiveNodes || _freeQuadCount < 16); i++)
            {
                ref readonly SimFarLodNode node = ref _nodes[i];
                if (node.Level < 2 || node.FirstChild < 0) continue;
                if (skipCurrentFrame && node.LastUsedFrame == _frameCounter) continue;

                float distToCam = Vector3.Distance(camPos, node.Center);
                bool beyondSplitDist = distToCam > MathF.Max(20.0f, node.BoundingRadius) * 3.1f;
                int cs = node.FirstChild;
                int maxChildFrame = Math.Max(
                    Math.Max(_nodes[cs + 0].LastUsedFrame, _nodes[cs + 1].LastUsedFrame),
                    Math.Max(_nodes[cs + 2].LastUsedFrame, _nodes[cs + 3].LastUsedFrame));
                bool childrenStale = (_frameCounter - maxChildFrame) > 90;

                if (beyondSplitDist || childrenStale)
                {
                    TotalFreedQuads += CollapseSubtree(i, skipCurrentFrame);
                }
            }

            while (ActiveNodeCount > targetActiveNodes || _freeQuadCount == 0)
            {
                int farthestIdx = -1;
                float farthestDistSq = -1.0f;
                for (int i = 0; i < _nodeCount; i++)
                {
                    ref readonly SimFarLodNode node = ref _nodes[i];
                    if (node.Level < 2 || node.FirstChild < 0) continue;
                    if (skipCurrentFrame && node.LastUsedFrame == _frameCounter) continue;

                    float dSq = Vector3.DistanceSquared(camPos, node.Center);
                    if (dSq > farthestDistSq)
                    {
                        farthestDistSq = dSq;
                        farthestIdx = i;
                    }
                }

                if (farthestIdx < 0) break;
                int freed = CollapseSubtree(farthestIdx, skipCurrentFrame);
                if (freed == 0) break;
                TotalFreedQuads += freed;
            }
        }

        private int CollapseSubtree(int parentIdx, bool skipCurrentFrame)
        {
            if (_nodes[parentIdx].FirstChild < 0) return 0;
            if (skipCurrentFrame && _nodes[parentIdx].LastUsedFrame == _frameCounter) return 0;

            Span<int> stack = stackalloc int[512];
            int sp = 0;
            stack[sp++] = parentIdx;
            int freedQuads = 0;

            while (sp > 0)
            {
                int idx = stack[--sp];
                int fc = _nodes[idx].FirstChild;
                if (fc < 0) continue;

                if (skipCurrentFrame &&
                    (_nodes[fc + 0].LastUsedFrame == _frameCounter ||
                     _nodes[fc + 1].LastUsedFrame == _frameCounter ||
                     _nodes[fc + 2].LastUsedFrame == _frameCounter ||
                     _nodes[fc + 3].LastUsedFrame == _frameCounter))
                {
                    continue;
                }

                for (int c = 0; c < 4; c++)
                {
                    int childIdx = fc + c;
                    if (_nodes[childIdx].FirstChild >= 0 && sp < stack.Length)
                    {
                        stack[sp++] = childIdx;
                    }
                }

                _nodes[idx].FirstChild = -1;
                for (int c = 0; c < 4; c++)
                {
                    int childIdx = fc + c;
                    if (_nodes[childIdx].FirstChild < 0)
                    {
                        _nodes[childIdx].Level = 0;
                        _nodes[childIdx].BoundingRadius = 0.0f;
                        _nodes[childIdx].Center = _config.SphereCenter;
                        _nodes[childIdx].LastUsedFrame = 0;
                    }
                }

                if (_freeQuadCount < _freeQuadStarts.Length)
                {
                    _freeQuadStarts[_freeQuadCount++] = fc;
                    freedQuads++;
                }
            }

            return freedQuads;
        }

        public void AssertTreeIntegrity()
        {
            Assert.InRange(_nodeCount, 6, FarLodMaxNodes);
            Assert.InRange(ActiveNodeCount, 6, FarLodMaxNodes);
            Assert.InRange(_freeQuadCount, 0, FarLodMaxQuads);

            var seenFreeStarts = new HashSet<int>();
            for (int i = 0; i < _freeQuadCount; i++)
            {
                int fc = _freeQuadStarts[i];
                Assert.True(fc >= 6 && fc + 3 < _nodeCount, $"Free quad start {fc} out of range [6, {_nodeCount}).");
                Assert.True(seenFreeStarts.Add(fc), $"Duplicate free quad start {fc}.");
            }

            for (int i = 0; i < _nodeCount; i++)
            {
                int fc = _nodes[i].FirstChild;
                if (fc >= 0)
                {
                    Assert.True(fc >= 6 && fc + 3 < _nodeCount, $"Node {i} FirstChild {fc} out of range.");
                    Assert.DoesNotContain(fc, seenFreeStarts);
                }
            }
        }
    }

    [Fact]
    public void FarLodQuadtree_TenKmOrbitalSweep_StaysStrictlyBoundedAtOrBelow2048NodesAndReusesQuads()
    {
        HollowSphereConfig config = HollowSphereConfig.CreateTwentyKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var harness = new FarLodBudgetHarness(in config);

        // Travel > 20 km around the 10,000 m inner shell with changing camera orientations to force continuous splits
        const int frames = 480;
        for (int f = 0; f < frames; f++)
        {
            float theta = (f / (float)frames) * 2.4f; // 10,000 m * 2.4 rad = 24,000 m
            float phi = MathF.Sin(f * 0.05f) * 0.45f;
            Vector3 radialDir = Vector3.Normalize(new Vector3(
                MathF.Sin(theta) * MathF.Cos(phi),
                -MathF.Cos(theta) * MathF.Cos(phi),
                MathF.Sin(phi)));
            Vector3 playerPos = config.SphereCenter + (radialDir * (config.InnerRadius - 2.0f));
            Vector3 camPos = config.SphereCenter + (radialDir * (config.InnerRadius - 120.0f));
            Vector3 tangentFwd = Vector3.Normalize(new Vector3(MathF.Cos(theta), MathF.Sin(theta), MathF.Cos(f * 0.08f) * 0.3f));

            harness.StepFrame(camPos, tangentFwd, playerPos);

            Assert.True(harness.NodeCount <= FarLodMaxNodes, $"Frame {f}: NodeCount {harness.NodeCount} > {FarLodMaxNodes}.");
            Assert.True(harness.ActiveNodeCount <= FarLodMaxNodes, $"Frame {f}: ActiveNodeCount {harness.ActiveNodeCount} > {FarLodMaxNodes}.");
        }

        harness.AssertTreeIntegrity();
        Assert.True(harness.ReclamationInvocations > 0, "Expected FarLOD high-water reclamation to trigger during 24 km sweep.");
        Assert.True(harness.TotalFreedQuads > 0, "Expected distant/stale FarLOD quads to be reclaimed.");
        Assert.True(harness.MaxObservedNodeCount <= FarLodMaxNodes);
        Assert.True(harness.MaxObservedActiveCount <= FarLodMaxNodes);
    }

    // -------------------------------------------------------------------------
    // Guard 3: O(1) HashSet + Swap-Remove Radial Chunk Tracking & Eviction
    // -------------------------------------------------------------------------

    [Fact]
    public void RadialChunkTrackingAndDeferredEviction_TenKmTraversal_MaintainsExactSetParityAndZeroDuplicates()
    {
        HollowSphereConfig config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var streamCfg = new RadialSurfaceStreamConfig(
            tangentialRadiusChunks: 4,
            surfaceDepthChunks: 2,
            undergroundDepthExpandChunks: 2,
            undergroundEntryDepthMeters: 4.0f,
            maxChunks: 160);
        var planner = new RadialSurfaceChunkPlanner(capacity: 512);
        var planned = new ChunkCoord[streamCfg.MaxChunks];

        var loadedChunks = new List<ChunkCoord>(1280);
        var loadedChunkSet = new HashSet<ChunkCoord>(1280);
        var unloadedForRender = new List<ChunkCoord>(256);
        var unloadedForRenderSet = new HashSet<ChunkCoord>(256);
        var unloadedRenderScratch = new List<ChunkCoord>(1280);
        var unloadedRenderScratchSet = new HashSet<ChunkCoord>(1280);
        var pendingByCoord = new HashSet<ChunkCoord>(256);

        void TrackLoaded(ChunkCoord coord)
        {
            if (loadedChunkSet.Add(coord))
            {
                loadedChunks.Add(coord);
            }
        }

        void UntrackLoadedAt(int index)
        {
            int last = loadedChunks.Count - 1;
            ChunkCoord removed = loadedChunks[index];
            loadedChunkSet.Remove(removed);
            loadedChunks[index] = loadedChunks[last];
            loadedChunks.RemoveAt(last);
        }

        int maxLoadedCount = 0;
        int totalEvictions = 0;
        int cancelledReuploads = 0;

        const int steps = 80; // >10 km arc
        for (int step = 0; step < steps; step++)
        {
            float theta = (step / (float)(steps - 1)) * 2.1f; // 10,500 m
            Vector3 dir = new(MathF.Sin(theta), -MathF.Cos(theta), 0.0f);
            float surfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            Vector3 pos = config.SphereCenter + (dir * (surfR - 1.0f));

            // 1. Prune out-of-range chunks using swap-remove + HashSet parity
            for (int i = loadedChunks.Count - 1; i >= 0; i--)
            {
                ChunkCoord c = loadedChunks[i];
                if (!RadialSurfaceChunkPlanner.IsChunkInSurfaceSpreadRange(in config, pos, c, in streamCfg))
                {
                    if (unloadedForRenderSet.Add(c))
                    {
                        unloadedForRender.Add(c);
                    }
                    UntrackLoadedAt(i);
                }
            }

            // 2. Plan and track new chunks (including occasional rapid re-entry of an evicted chunk)
            int count = planner.CollectPrioritizedSurfaceChunks(in config, pos, planned, in streamCfg);
            for (int i = 0; i < count; i++)
            {
                ChunkCoord c = planned[i];
                TrackLoaded(c);
                TrackLoaded(c); // duplicate call must remain O(1) idempotent
                pendingByCoord.Add(c);
            }

            // 3. Snapshot drain (mirrors MainWorld.RadialHollowEarth.cs lines 560-574)
            if (unloadedForRender.Count > 0)
            {
                for (int i = 0; i < unloadedForRender.Count; i++)
                {
                    ChunkCoord uc = unloadedForRender[i];
                    if (!pendingByCoord.Contains(uc) && unloadedRenderScratchSet.Add(uc))
                    {
                        unloadedRenderScratch.Add(uc);
                    }
                }
                unloadedForRender.Clear();
                unloadedForRenderSet.Clear();
            }

            // 4. Process deferred evictions & re-upload cancellation (mirrors ChunkPool.cs lines 898-928)
            foreach (ChunkCoord reupload in pendingByCoord)
            {
                if (unloadedRenderScratchSet.Remove(reupload))
                {
                    cancelledReuploads++;
                }
            }
            pendingByCoord.Clear();

            while (unloadedRenderScratch.Count > 0)
            {
                int last = unloadedRenderScratch.Count - 1;
                ChunkCoord uc = unloadedRenderScratch[last];
                unloadedRenderScratch.RemoveAt(last);
                if (!unloadedRenderScratchSet.Remove(uc))
                {
                    continue;
                }
                totalEvictions++;
            }

            Assert.Equal(loadedChunkSet.Count, loadedChunks.Count);
            Assert.Equal(unloadedForRenderSet.Count, unloadedForRender.Count);
            Assert.Equal(0, unloadedRenderScratchSet.Count);
            maxLoadedCount = Math.Max(maxLoadedCount, loadedChunks.Count);
        }

        Assert.True(totalEvictions + cancelledReuploads > 400, "Expected substantial chunk churn over 10 km.");
        Assert.True(maxLoadedCount <= streamCfg.MaxChunks + 64, $"Loaded tracking grew unbounded: {maxLoadedCount}.");
    }

    // -------------------------------------------------------------------------
    // Guard 4: MicroVoxelForestPresenter _queuedPopulateSet & Swap-Remove
    // -------------------------------------------------------------------------

    private sealed class SimTreeState
    {
        public int ActiveTreeIndex = -1;
        public (int Cx, int Cz) ChunkKey;
    }

    [Fact]
    public void ForestPresenterQueuesAndActiveTrees_TenKmChurn_NeverLeakQueuedSetOrBreakSwapRemoveIndices()
    {
        var activeTrees = new List<SimTreeState>(256);
        var chunkTrees = new Dictionary<(int Cx, int Cz), List<SimTreeState>>(256);
        var pendingPopulate = new Queue<(int Cx, int Cz)>(256);
        var queuedPopulateSet = new HashSet<(int Cx, int Cz)>(256);
        var pendingUnload = new Queue<(int Cx, int Cz)>(256);

        void RemoveActiveTreeSwap(SimTreeState tree)
        {
            int idx = tree.ActiveTreeIndex;
            int last = activeTrees.Count - 1;
            if ((uint)idx <= (uint)last && ReferenceEquals(activeTrees[idx], tree))
            {
                if (idx != last)
                {
                    SimTreeState swapped = activeTrees[last];
                    activeTrees[idx] = swapped;
                    swapped.ActiveTreeIndex = idx;
                }
                activeTrees.RemoveAt(last);
            }
            tree.ActiveTreeIndex = -1;
        }

        void PopulateChunkTrees(int cx, int cz, bool forceEmpty)
        {
            if (forceEmpty)
            {
                queuedPopulateSet.Remove((cx, cz));
                return;
            }

            var list = new List<SimTreeState>(3);
            for (int t = 0; t < 3; t++)
            {
                var tree = new SimTreeState { ChunkKey = (cx, cz), ActiveTreeIndex = activeTrees.Count };
                activeTrees.Add(tree);
                list.Add(tree);
            }
            chunkTrees[(cx, cz)] = list;
            queuedPopulateSet.Remove((cx, cz));
        }

        // Simulate 10 km travel (625 chunks * 16m = 10,000 m) with 8-chunk active radius,
        // empty chunks (every 3rd), duplicate enqueues, and mid-flight unloads.
        const int totalChunkSteps = 625;
        const int windowRadius = 4;

        for (int step = 0; step < totalChunkSteps; step++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                var loadCoord = (Cx: step + windowRadius, Cz: dz);
                // Mirror worker-thread OnChunkLoaded: enqueue onto ConcurrentQueue without touching main-thread HashSet
                pendingPopulate.Enqueue(loadCoord);
                pendingPopulate.Enqueue(loadCoord); // duplicate load notification must be deduplicated cleanly

                if (step >= windowRadius * 2)
                {
                    pendingUnload.Enqueue((Cx: step - windowRadius, Cz: dz));
                }
            }

            while (pendingUnload.TryDequeue(out var unloadCoord))
            {
                if (chunkTrees.Remove(unloadCoord, out var list))
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        RemoveActiveTreeSwap(list[i]);
                    }
                }
                queuedPopulateSet.Remove(unloadCoord);
            }

            int populated = 0;
            while (populated < 8 && pendingPopulate.TryDequeue(out var loadCoord))
            {
                if (chunkTrees.ContainsKey(loadCoord))
                {
                    queuedPopulateSet.Remove(loadCoord);
                    continue;
                }
                if (!queuedPopulateSet.Add(loadCoord))
                {
                    continue;
                }
                bool emptyBiomePatch = ((loadCoord.Cx + loadCoord.Cz) % 3) == 0;
                PopulateChunkTrees(loadCoord.Cx, loadCoord.Cz, forceEmpty: emptyBiomePatch);
                populated++;
            }

            // Every active tree's ActiveTreeIndex must exactly match its slot in activeTrees
            for (int i = 0; i < activeTrees.Count; i++)
            {
                Assert.Equal(i, activeTrees[i].ActiveTreeIndex);
            }
            Assert.True(activeTrees.Count <= 64, $"Active trees grew unbounded over 10 km: {activeTrees.Count}.");
        }

        // Drain any remaining queued items and unload all chunks
        while (pendingPopulate.TryDequeue(out var rem))
        {
            if (chunkTrees.ContainsKey(rem))
            {
                queuedPopulateSet.Remove(rem);
                continue;
            }
            PopulateChunkTrees(rem.Cx, rem.Cz, forceEmpty: true);
        }
        foreach (var key in new List<(int, int)>(chunkTrees.Keys))
        {
            if (chunkTrees.Remove(key, out var list))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    RemoveActiveTreeSwap(list[i]);
                }
            }
            queuedPopulateSet.Remove(key);
        }

        Assert.Empty(activeTrees);
        Assert.Empty(chunkTrees);
        Assert.Empty(queuedPopulateSet);
    }

    // -------------------------------------------------------------------------
    // Architectural Contracts: All 4 Leak Guards Stay Wired in Production Code
    // -------------------------------------------------------------------------

    [Fact]
    public void ArchitecturalContract_AllFourLeakGuards_ArePresentAndWiredInPresentation()
    {
        string root = RepoRoot();
        string worldDir = Path.Combine(root, "src", "Chimera.Presentation.Godot", "Scripts", "World");
        string mainWorldAll = MainWorldSource.ReadAll(Path.Combine(worldDir, "MainWorld.cs"));

        // Guard 1: _radialHollowVoxelWorld?.AdvanceReaderEpoch() called in MainWorld.Process.cs
        string processSource = File.ReadAllText(Path.Combine(worldDir, "MainWorld.Process.cs"));
        Assert.Contains("_radialHollowVoxelWorld?.AdvanceReaderEpoch()", processSource, StringComparison.Ordinal);

        // Guard 2: FarLOD bounded node pool & reclamation in MainWorld.RadialHollowEarth.FarLod.cs
        string farLodSource = File.ReadAllText(Path.Combine(worldDir, "MainWorld.RadialHollowEarth.FarLod.cs"));
        Assert.Contains("FarLodMaxNodes = 2048", farLodSource, StringComparison.Ordinal);
        Assert.Contains("FarLodReclaimHighWaterNodes", farLodSource, StringComparison.Ordinal);
        Assert.Contains("FarLodReclaimTargetActiveNodes", farLodSource, StringComparison.Ordinal);
        Assert.Contains("_farLodFreeQuadStarts", farLodSource, StringComparison.Ordinal);
        Assert.Contains("ReclaimDistantFarLodNodes(", farLodSource, StringComparison.Ordinal);
        Assert.Contains("CollapseFarLodSubtree(", farLodSource, StringComparison.Ordinal);

        // Guard 3: O(1) HashSet + swap-remove radial chunk tracking in MainWorld.RadialHollowEarth*.cs
        Assert.Contains("_radialLoadedChunkSet", mainWorldAll, StringComparison.Ordinal);
        Assert.Contains("_radialUnloadedForRenderSet", mainWorldAll, StringComparison.Ordinal);
        Assert.Contains("_radialUnloadedRenderScratchSet", mainWorldAll, StringComparison.Ordinal);
        Assert.Contains("TrackRadialLoadedChunkUnsafe(", mainWorldAll, StringComparison.Ordinal);
        Assert.Contains("UntrackRadialLoadedChunkAtUnsafe(", mainWorldAll, StringComparison.Ordinal);
        Assert.Contains("ClearRadialChunkTrackingUnsafe()", mainWorldAll, StringComparison.Ordinal);
        Assert.DoesNotContain("ContainsChunkCoord(", mainWorldAll, StringComparison.Ordinal);
        Assert.DoesNotContain("RemoveChunkCoord(", mainWorldAll, StringComparison.Ordinal);

        // Guard 4: MicroVoxelForestPresenter _queuedPopulateSet cleanup & O(1) RemoveActiveTreeSwap
        string forestPath = Path.Combine(root, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel", "MicroVoxelForestPresenter.cs");
        string forestSource = File.ReadAllText(forestPath);
        Assert.Contains("RemoveActiveTreeSwap(", forestSource, StringComparison.Ordinal);
        Assert.Contains("ActiveTreeIndex", forestSource, StringComparison.Ordinal);
        Assert.Contains("_queuedPopulateSet.Clear()", forestSource, StringComparison.Ordinal);
        Assert.Contains("_queuedPopulateSet.Remove(loadCoord)", forestSource, StringComparison.Ordinal);
        Assert.Contains("_queuedPopulateSet.Remove((chunkX, chunkZ))", forestSource, StringComparison.Ordinal);
    }
}
