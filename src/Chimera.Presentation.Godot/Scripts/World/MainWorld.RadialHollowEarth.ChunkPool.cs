using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Radial Hollow Earth chunk node pool, GPU mesh upload, chunk pruning/remesh staging,
/// visual root/node initialization, and async flora tree recentering helpers for <see cref="MainWorld"/>.
/// </summary>
public partial class MainWorld
{
    private const int RadialParallelRemeshBatchCap = 32;
    private const float RadialChunkShadowMaxDistanceMeters = 36.0f;
    private const float RadialChunkShadowMaxDistanceSq = RadialChunkShadowMaxDistanceMeters * RadialChunkShadowMaxDistanceMeters;
    private const float RadialChunkShadowRefreshMoveDistSq = 4.0f * 4.0f;
    private const float RadialOceanProbeSunCosThreshold = 0.999390827f; // cos(2 deg)
    private const float RadialOceanProbeMoveThresholdSq = 256.0f * 256.0f;
    private const uint RadialOceanProbeCullMask = 1u;
    private readonly ChunkNeighborhood[] _radialParallelNeighborhoods = CreateParallelRemeshNeighborhoods();
    private readonly ChunkMeshData?[] _radialParallelMeshes = new ChunkMeshData?[RadialParallelRemeshBatchCap];
    private readonly List<(ChunkCoord Coord, VoxelChunk Chunk, float DistSq)> _radialWorkerDirtyRemeshScratch = new(1280);
    private readonly ChunkNeighborhood[] _radialWorkerParallelNeighborhoods = CreateParallelRemeshNeighborhoods();
    private readonly ChunkMeshData?[] _radialWorkerParallelMeshes = new ChunkMeshData?[RadialParallelRemeshBatchCap];
    private SVector3 _lastRadialChunkShadowPlayerPos = new(float.NaN, 0.0f, 0.0f);
    private bool _radialChunkShadowTierDirty = true;
    private SVector3 _radialRenderPlayerPos;
    private ReflectionProbe? _radialOceanReflectionProbeNear;
    private ReflectionProbe? _radialOceanReflectionProbeBasin;
    private SVector3 _lastOceanProbePlayerPos = new(float.NaN, 0.0f, 0.0f);
    private SVector3 _lastOceanProbeSunDir = SVector3.UnitY;

    private static ChunkNeighborhood[] CreateParallelRemeshNeighborhoods()
    {
        var arr = new ChunkNeighborhood[RadialParallelRemeshBatchCap];
        for (int i = 0; i < arr.Length; i++) arr[i] = new ChunkNeighborhood();
        return arr;
    }

    private static global::Godot.Collections.Array CreateRadialMeshArrayBuffer()
    {
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        return arr;
    }


    private void TrackRadialLoadedChunkUnsafe(ChunkCoord coord)
    {
        if (_radialLoadedChunkSet.Add(coord))
        {
            _radialLoadedChunks.Add(coord);
        }
    }

    private void UntrackRadialLoadedChunkAtUnsafe(int index)
    {
        int last = _radialLoadedChunks.Count - 1;
        ChunkCoord removed = _radialLoadedChunks[index];
        _radialLoadedChunkSet.Remove(removed);
        _radialLoadedChunks[index] = _radialLoadedChunks[last];
        _radialLoadedChunks.RemoveAt(last);
    }

    private void ClearRadialChunkTrackingUnsafe()
    {
        _radialLoadedChunks.Clear();
        _radialLoadedChunkSet.Clear();
        lock (_radialSnapshotLock)
        {
            _radialUnloadedForRender.Clear();
            _radialUnloadedForRenderSet.Clear();
        }
    }

    private void PruneFarRadialChunksUnsafe(SVector3 centerPos, SVector3 planetoidCenter = default, float planetoidRetentionRadius = 0.0f, int maxPrune = 32)
    {
        if (_radialHollowLoop == null || !_radialHollowLoop.World.StreamsChunks) return;

        VoxelWorld world = _radialHollowLoop.World;
        ChunkCoord centerChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(centerPos.X),
            (int)MathF.Floor(centerPos.Y),
            (int)MathF.Floor(centerPos.Z),
            out _, out _, out _);

        SVector3 centerOffset = centerPos - _radialHollowConfig.SphereCenter;
        float centerR = centerOffset.Length();
        SVector3 centerDir = centerR > 1e-4f ? centerOffset / centerR : -SVector3.UnitY;
        float centerSurfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, centerDir);
        bool allowLocalFlightBubble = (centerSurfR - centerR) > 64.0f;
        float pRetSq = planetoidRetentionRadius > 0.0f ? (planetoidRetentionRadius + 14.0f) * (planetoidRetentionRadius + 14.0f) : 0.0f;

        bool hasActivePlanetoid = planetoidRetentionRadius > 0.0f;

        int pruned = 0;

        if (maxPrune == int.MaxValue)
        {
            _radialPruneAllScratch.Clear();
            if (world.Chunks is Dictionary<ChunkCoord, VoxelChunk> concreteChunks)
            {
                foreach (ChunkCoord coord in concreteChunks.Keys)
                {
                    if (!ShouldKeepRadialChunk(in _radialHollowConfig, centerPos, centerChunk, allowLocalFlightBubble, hasActivePlanetoid, planetoidCenter, planetoidRetentionRadius, pRetSq, coord))
                    {
                        _radialPruneAllScratch.Add(coord);
                    }
                }
            }
            else
            {
                foreach (ChunkCoord coord in world.Chunks.Keys)
                {
                    if (!ShouldKeepRadialChunk(in _radialHollowConfig, centerPos, centerChunk, allowLocalFlightBubble, hasActivePlanetoid, planetoidCenter, planetoidRetentionRadius, pRetSq, coord))
                    {
                        _radialPruneAllScratch.Add(coord);
                    }
                }
            }

            lock (_radialSnapshotLock)
            {
                for (int i = 0; i < _radialPruneAllScratch.Count; i++)
                {
                    ChunkCoord coord = _radialPruneAllScratch[i];
                    if (world.UnloadChunk(coord))
                    {
                        if (_radialPendingByCoord.TryGetValue(coord, out ChunkMeshData? pending))
                        {
                            pending.ReturnToPool();
                            _radialPendingByCoord.Remove(coord);
                        }
                        if (_radialUnloadedForRenderSet.Add(coord))
                        {
                            _radialUnloadedForRender.Add(coord);
                        }
                    }
                }
            }
            _radialPruneAllScratch.Clear();

            for (int i = _radialLoadedChunks.Count - 1; i >= 0; i--)
            {
                if (!ShouldKeepRadialChunk(in _radialHollowConfig, centerPos, centerChunk, allowLocalFlightBubble, hasActivePlanetoid, planetoidCenter, planetoidRetentionRadius, pRetSq, _radialLoadedChunks[i]))
                {
                    UntrackRadialLoadedChunkAtUnsafe(i);
                }
            }
            return;
        }

        lock (_radialSnapshotLock)
        {
            for (int i = _radialLoadedChunks.Count - 1; i >= 0 && pruned < maxPrune; i--)
            {
                ChunkCoord coord = _radialLoadedChunks[i];
                if (ShouldKeepRadialChunk(in _radialHollowConfig, centerPos, centerChunk, allowLocalFlightBubble, hasActivePlanetoid, planetoidCenter, planetoidRetentionRadius, pRetSq, coord)) continue;
                if (world.UnloadChunk(coord))
                {
                    if (_radialPendingByCoord.TryGetValue(coord, out ChunkMeshData? pending))
                    {
                        pending.ReturnToPool();
                        _radialPendingByCoord.Remove(coord);
                    }
                    if (_radialUnloadedForRenderSet.Add(coord))
                    {
                        _radialUnloadedForRender.Add(coord);
                    }
                    pruned++;
                }
                UntrackRadialLoadedChunkAtUnsafe(i);
            }
        }
    }

    private static bool ShouldKeepRadialChunk(
        in HollowSphereConfig config,
        SVector3 centerPos,
        ChunkCoord centerChunk,
        bool allowLocalFlightBubble,
        bool hasActivePlanetoid,
        SVector3 planetoidCenter,
        float planetoidRetentionRadius,
        float pRetSq,
        ChunkCoord coord)
    {
        if (pRetSq > 0.0f)
        {
            SVector3 chunkCenter = new((coord.X * VoxelChunk.SizeX) + 8.0f, (coord.Y * VoxelChunk.SizeY) + 8.0f, (coord.Z * VoxelChunk.SizeZ) + 8.0f);
            if (SVector3.DistanceSquared(chunkCenter, planetoidCenter) <= pRetSq) return true;
        }
        if (RadialSurfaceChunkPlanner.IsChunkInSurfaceSpreadRange(
                in config,
                centerPos,
                coord,
                in s_radialSurfaceStreamConfig,
                hasActivePlanetoid,
                planetoidCenter,
                planetoidRetentionRadius))
        {
            return true;
        }
        if (!allowLocalFlightBubble) return false;
        int dx = coord.X - centerChunk.X;
        int dy = coord.Y - centerChunk.Y;
        int dz = coord.Z - centerChunk.Z;
        return ((dx * dx) + (dy * dy) + (dz * dz)) <= 16;
    }

    private void EnsureRadialInitialMeshesUnsafe(int maxChunks = RadialMaxRemeshChunksPerTick)
    {
        if (_radialHollowLoop == null || maxChunks <= 0) return;

        VoxelWorld world = _radialHollowLoop.HollowWorld.World;
        IVoxelMesher mesher = _radialHollowLoop.HollowWorld.Mesher;
        ChunkMeshDataPool? meshPool = _radialHollowLoop.HollowWorld.MeshPool;

        SVector3 playerPos = _radialHollowLoop.PlayerBody.Position;
        _radialDirtyRemeshScratch.Clear();
        if (world.Chunks is Dictionary<ChunkCoord, VoxelChunk> concreteChunks)
        {
            foreach (KeyValuePair<ChunkCoord, VoxelChunk> pair in concreteChunks)
            {
                if (!pair.Value.IsDirty) continue;
                ChunkCoord c = pair.Key;
                float dx = (c.X * VoxelChunk.SizeX) + 8.0f - playerPos.X;
                float dy = (c.Y * VoxelChunk.SizeY) + 8.0f - playerPos.Y;
                float dz = (c.Z * VoxelChunk.SizeZ) + 8.0f - playerPos.Z;
                _radialDirtyRemeshScratch.Add((c, pair.Value, (dx * dx) + (dy * dy) + (dz * dz)));
            }
        }
        else
        {
            foreach (KeyValuePair<ChunkCoord, VoxelChunk> pair in world.Chunks)
            {
                if (!pair.Value.IsDirty) continue;
                ChunkCoord c = pair.Key;
                float dx = (c.X * VoxelChunk.SizeX) + 8.0f - playerPos.X;
                float dy = (c.Y * VoxelChunk.SizeY) + 8.0f - playerPos.Y;
                float dz = (c.Z * VoxelChunk.SizeZ) + 8.0f - playerPos.Z;
                _radialDirtyRemeshScratch.Add((c, pair.Value, (dx * dx) + (dy * dy) + (dz * dz)));
            }
        }

        int dirtyCount = _radialDirtyRemeshScratch.Count;
        if (dirtyCount == 0)
        {
            _radialHollowMeshDirty = false;
            return;
        }

        int toMesh = Math.Min(maxChunks, dirtyCount);
        if (toMesh < dirtyCount)
        {
            for (int i = 0; i < toMesh; i++)
            {
                int bestIdx = i;
                float bestDistSq = _radialDirtyRemeshScratch[i].DistSq;
                for (int j = i + 1; j < dirtyCount; j++)
                {
                    float dSq = _radialDirtyRemeshScratch[j].DistSq;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = j;
                    }
                }
                if (bestIdx != i)
                {
                    (_radialDirtyRemeshScratch[i], _radialDirtyRemeshScratch[bestIdx]) =
                        (_radialDirtyRemeshScratch[bestIdx], _radialDirtyRemeshScratch[i]);
                }
            }
        }

        bool enforceBudget = maxChunks < int.MaxValue;
        _radialPendingMeshesScratch.Clear();
        _radialRemeshWatch.Restart();
        int meshedCount = 0;

        for (int start = 0; start < toMesh; start += RadialParallelRemeshBatchCap)
        {
            if (enforceBudget && start > 0 && _radialRemeshWatch.Elapsed.TotalMilliseconds >= RadialMaxRemeshBudgetMs)
            {
                break;
            }

            int batchCount = Math.Min(RadialParallelRemeshBatchCap, toMesh - start);
            for (int b = 0; b < batchCount; b++)
            {
                (ChunkCoord coord, VoxelChunk chunk, _) = _radialDirtyRemeshScratch[start + b];
                ChunkNeighborhood nb = _radialParallelNeighborhoods[b];
                for (int nz = -1; nz <= 1; nz++)
                {
                    for (int ny = -1; ny <= 1; ny++)
                    {
                        for (int nx = -1; nx <= 1; nx++)
                        {
                            VoxelChunk? slotChunk = (nx == 0 && ny == 0 && nz == 0)
                                ? chunk
                                : (world.TryGetChunk(coord.Step(nx, ny, nz), out VoxelChunk? nChunk) ? nChunk : null);
                            nb.SetNeighbor(nx, ny, nz, slotChunk);
                        }
                    }
                }
                _radialParallelMeshes[b] = meshPool != null ? meshPool.Rent(coord) : new ChunkMeshData();
            }

            if (batchCount == 1)
            {
                mesher.GenerateMesh(_radialDirtyRemeshScratch[start].Chunk, _radialParallelMeshes[0]!, _radialParallelNeighborhoods[0]);
            }
            else
            {
                Parallel.For(0, batchCount, b =>
                {
                    mesher.GenerateMesh(_radialDirtyRemeshScratch[start + b].Chunk, _radialParallelMeshes[b]!, _radialParallelNeighborhoods[b]);
                });
            }

            for (int b = 0; b < batchCount; b++)
            {
                _radialParallelNeighborhoods[b].Clear();
                _radialDirtyRemeshScratch[start + b].Chunk.IsDirty = false;
                _radialPendingMeshesScratch.Add(_radialParallelMeshes[b]!);
                _radialParallelMeshes[b] = null;
                meshedCount++;
            }
        }

        lock (_radialSnapshotLock)
        {
            for (int i = 0; i < _radialPendingMeshesScratch.Count; i++)
            {
                ChunkMeshData mesh = _radialPendingMeshesScratch[i];
                if (_radialPendingByCoord.TryGetValue(mesh.Coord, out ChunkMeshData? existing))
                {
                    existing.ReturnToPool();
                }
                _radialPendingByCoord[mesh.Coord] = mesh;
            }
        }
        _radialPendingMeshesScratch.Clear();
        _radialDirtyRemeshScratch.Clear();
        _radialHollowMeshDirty = dirtyCount > meshedCount;
    }

    private int PrepareWorkerRadialRemeshBatchUnsafe(int maxChunks, out IVoxelMesher? mesher)
    {
        mesher = null;
        if (_radialHollowLoop == null || maxChunks <= 0)
        {
            _radialHollowMeshDirty = false;
            return 0;
        }

        VoxelWorld? world = _radialHollowLoop.HollowWorld?.World;
        mesher = _radialHollowLoop.HollowWorld?.Mesher;
        if (world == null || mesher == null)
        {
            _radialHollowMeshDirty = false;
            return 0;
        }
        ChunkMeshDataPool? meshPool = _radialHollowLoop.HollowWorld!.MeshPool;

        SVector3 playerPos = _radialHollowLoop.PlayerBody.Position;
        _radialWorkerDirtyRemeshScratch.Clear();
        if (world.Chunks is Dictionary<ChunkCoord, VoxelChunk> concreteChunks)
        {
            foreach (KeyValuePair<ChunkCoord, VoxelChunk> pair in concreteChunks)
            {
                if (!pair.Value.IsDirty) continue;
                ChunkCoord c = pair.Key;
                float dx = (c.X * VoxelChunk.SizeX) + 8.0f - playerPos.X;
                float dy = (c.Y * VoxelChunk.SizeY) + 8.0f - playerPos.Y;
                float dz = (c.Z * VoxelChunk.SizeZ) + 8.0f - playerPos.Z;
                _radialWorkerDirtyRemeshScratch.Add((c, pair.Value, (dx * dx) + (dy * dy) + (dz * dz)));
            }
        }
        else
        {
            foreach (KeyValuePair<ChunkCoord, VoxelChunk> pair in world.Chunks)
            {
                if (!pair.Value.IsDirty) continue;
                ChunkCoord c = pair.Key;
                float dx = (c.X * VoxelChunk.SizeX) + 8.0f - playerPos.X;
                float dy = (c.Y * VoxelChunk.SizeY) + 8.0f - playerPos.Y;
                float dz = (c.Z * VoxelChunk.SizeZ) + 8.0f - playerPos.Z;
                _radialWorkerDirtyRemeshScratch.Add((c, pair.Value, (dx * dx) + (dy * dy) + (dz * dz)));
            }
        }

        int dirtyCount = _radialWorkerDirtyRemeshScratch.Count;
        if (dirtyCount == 0)
        {
            _radialHollowMeshDirty = false;
            return 0;
        }

        int batchCount = Math.Min(Math.Min(maxChunks, RadialParallelRemeshBatchCap), dirtyCount);
        if (batchCount < dirtyCount)
        {
            for (int i = 0; i < batchCount; i++)
            {
                int bestIdx = i;
                float bestDistSq = _radialWorkerDirtyRemeshScratch[i].DistSq;
                for (int j = i + 1; j < dirtyCount; j++)
                {
                    float dSq = _radialWorkerDirtyRemeshScratch[j].DistSq;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = j;
                    }
                }
                if (bestIdx != i)
                {
                    (_radialWorkerDirtyRemeshScratch[i], _radialWorkerDirtyRemeshScratch[bestIdx]) =
                        (_radialWorkerDirtyRemeshScratch[bestIdx], _radialWorkerDirtyRemeshScratch[i]);
                }
            }
        }

        for (int b = 0; b < batchCount; b++)
        {
            (ChunkCoord coord, VoxelChunk chunk, _) = _radialWorkerDirtyRemeshScratch[b];
            ChunkNeighborhood nb = _radialWorkerParallelNeighborhoods[b];
            for (int nz = -1; nz <= 1; nz++)
            {
                for (int ny = -1; ny <= 1; ny++)
                {
                    for (int nx = -1; nx <= 1; nx++)
                    {
                        VoxelChunk? slotChunk = (nx == 0 && ny == 0 && nz == 0)
                            ? chunk
                            : (world.TryGetChunk(coord.Step(nx, ny, nz), out VoxelChunk? nChunk) ? nChunk : null);
                        nb.SetNeighbor(nx, ny, nz, slotChunk);
                    }
                }
            }
            _radialWorkerParallelMeshes[b] = meshPool != null ? meshPool.Rent(coord) : new ChunkMeshData();
            chunk.IsDirty = false;
        }

        _radialHollowMeshDirty = dirtyCount > batchCount;
        return batchCount;
    }

    private void ExecuteWorkerRadialRemeshBatchOutsideLock(IVoxelMesher mesher, int batchCount)
    {
        if (batchCount <= 0) return;

        if (batchCount == 1)
        {
            mesher.GenerateMesh(_radialWorkerDirtyRemeshScratch[0].Chunk, _radialWorkerParallelMeshes[0]!, _radialWorkerParallelNeighborhoods[0]);
        }
        else
        {
            Parallel.For(0, batchCount, b =>
            {
                mesher.GenerateMesh(_radialWorkerDirtyRemeshScratch[b].Chunk, _radialWorkerParallelMeshes[b]!, _radialWorkerParallelNeighborhoods[b]);
            });
        }

        lock (_radialSnapshotLock)
        {
            for (int b = 0; b < batchCount; b++)
            {
                _radialWorkerParallelNeighborhoods[b].Clear();
                ChunkMeshData mesh = _radialWorkerParallelMeshes[b]!;
                _radialWorkerParallelMeshes[b] = null;
                if (_radialPendingByCoord.TryGetValue(mesh.Coord, out ChunkMeshData? existing))
                {
                    existing.ReturnToPool();
                }
                _radialPendingByCoord[mesh.Coord] = mesh;
            }
        }
        _radialWorkerDirtyRemeshScratch.Clear();
    }

    private void RecycleOrFreeRadialChunkNode(ChunkCoord coord)
    {
        _radialChunkOcclusionCache.Remove(coord);
        if (!_radialChunkRids.Remove(coord, out var entry)) return;
        if (IsInstanceValid(entry.Instance))
        {
            if (entry.MeshRid.IsValid) RenderingServer.MeshClear(entry.MeshRid);
            RenderingServer.InstanceSetBase(entry.Instance.GetInstance(), default);
            entry.Instance.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            entry.Instance.Visible = false;
            if (_radialRecycledChunkNodes.Count < MaxRadialRecycledChunkNodes)
            {
                _radialRecycledChunkNodes.Enqueue(entry);
            }
            else
            {
                if (entry.MeshRid.IsValid) RenderingServer.FreeRid(entry.MeshRid);
                entry.Instance.QueueFree();
            }
        }
        else if (entry.MeshRid.IsValid)
        {
            RenderingServer.FreeRid(entry.MeshRid);
        }
    }

    private bool _radialVisualNodesInitialized;

    private void EnsureRadialHollowVisualNodes()
    {
        if (_radialVisualNodesInitialized && _radialHollowRoot != null && IsInstanceValid(_radialHollowRoot))
        {
            return;
        }

        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot))
        {
            _radialHollowRoot = new Node3D { Name = "RadialHollowEarthRoot" };
            _radialHollowRoot.TreeExiting += DisposeRadialComputeHiZAndChunkPool;
            AddChild(_radialHollowRoot);
        }

        _radialTerrainMaterial ??= CreateRadialTerrainShaderMaterial(in _radialHollowConfig);
        _radialTerrainMaterial.SetShaderParameter("u_snow_start_h", MathF.Max(48.0f, _radialHollowConfig.ReliefAmplitude * 0.88f));
        _radialChunkWaterMaterial ??= CreateRadialChunkWaterShaderMaterial(in _radialHollowConfig);
        SyncRadialWaterShellHoleUniforms(_radialChunkWaterMaterial);

        if (_radialDragonSunLight == null || !IsInstanceValid(_radialDragonSunLight))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialDragonSunLight = new OmniLight3D { Name = "RadialDragonSunLight", Position = new GVector3(c.X, c.Y, c.Z), OmniRange = MathF.Max(140.0f, _radialHollowConfig.InnerRadius * 2.2f), OmniAttenuation = _radialHollowConfig.InnerRadius > 160.0f ? 0.16f : 0.45f, LightColor = new GColor(1.0f, 0.90f, 0.68f), LightEnergy = 0.82f, ShadowEnabled = false };
            _radialHollowRoot.AddChild(_radialDragonSunLight);
        }

        if (_radialSolarFillLight == null || !IsInstanceValid(_radialSolarFillLight))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialSolarFillLight = new DirectionalLight3D
            {
                Name = "RadialDragonSolarFillLight",
                Position = new GVector3(c.X, c.Y, c.Z),
                LightColor = new GColor(1.0f, 0.90f, 0.72f),
                LightEnergy = 0.14f,
                ShadowEnabled = true,
                DirectionalShadowMaxDistance = RadialChunkShadowMaxDistanceMeters,
                ShadowBias = 0.06f,
                ShadowNormalBias = 1.6f,
                DirectionalShadowBlendSplits = false,
                DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal
            };
            _radialHollowRoot.AddChild(_radialSolarFillLight);
        }

        if (_radialCavernBounceLight == null || !IsInstanceValid(_radialCavernBounceLight))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialCavernBounceLight = new DirectionalLight3D { Name = "RadialCavernBounceLight", Position = new GVector3(c.X, c.Y, c.Z), LightColor = new GColor(0.26f, 0.58f, 0.52f), LightEnergy = 0.16f, ShadowEnabled = false };
            _radialHollowRoot.AddChild(_radialCavernBounceLight);
        }

        if (_radialFarShellMesh == null || !IsInstanceValid(_radialFarShellMesh))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialFarShellMaterial = CreateRadialFarShellShaderMaterial(in _radialHollowConfig);
            SyncRadialWaterShellHoleUniforms(_radialFarShellMaterial);
            EnsureRadialComputeHiZInitialized();
            ApplyBakedMacroTexturesToFarShellMaterial();
            const int farFaceSegs = 32;
            var farQuadMeshes = new ArrayMesh[RadialShellQuadrantCount];
            BuildProceduralRadialInnerCavernShellQuadrants(
                in _radialHollowConfig,
                faceSegs: farFaceSegs,
                farQuadMeshes,
                _radialFarShellQuadCenters,
                _radialFarShellQuadRadii);
            for (int q = 0; q < RadialShellQuadrantCount; q++)
            {
                var qInst = new MeshInstance3D
                {
                    Name = $"RadialHollowInnerCavernShell_Q{q}",
                    Position = new GVector3(c.X, c.Y, c.Z),
                    Mesh = farQuadMeshes[q],
                    MaterialOverride = _radialFarShellMaterial,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Visible = false
                };
                _radialHollowRoot.AddChild(qInst);
                _radialFarShellQuadrants[q] = qInst;
            }
            _radialFarShellMesh = _radialFarShellQuadrants[0];
        }

        if (_radialWaterShellMesh == null || !IsInstanceValid(_radialWaterShellMesh))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialWaterShellMaterial = CreateRadialWaterShellShaderMaterial(in _radialHollowConfig);
            int waterFaceSegs = _radialHollowConfig.InnerRadius >= 1500.0f ? 80 : 64;
            var waterQuadMeshes = new ArrayMesh?[RadialShellQuadrantCount];
            BuildProceduralRadialWaterShellQuadrants(
                in _radialHollowConfig,
                faceSegs: waterFaceSegs,
                waterQuadMeshes,
                _radialWaterShellQuadCenters,
                _radialWaterShellQuadRadii);
            for (int q = 0; q < RadialShellQuadrantCount; q++)
            {
                if (waterQuadMeshes[q] == null)
                {
                    _radialWaterShellQuadrants[q] = null;
                    continue;
                }
                var qInst = new MeshInstance3D
                {
                    Name = $"RadialHollowWaterShell_Q{q}",
                    Position = new GVector3(c.X, c.Y, c.Z),
                    Mesh = waterQuadMeshes[q],
                    MaterialOverride = _radialWaterShellMaterial,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                _radialHollowRoot.AddChild(qInst);
                _radialWaterShellQuadrants[q] = qInst;
                _radialWaterShellMesh ??= qInst;
            }
            if (_radialWaterShellMesh == null)
            {
                _radialWaterShellMesh = new MeshInstance3D { Name = "RadialHollowWaterShellEmpty", Visible = false };
                _radialHollowRoot.AddChild(_radialWaterShellMesh);
            }
        }
        SyncRadialWaterShellHoleUniforms(_radialWaterShellMaterial);
        EnsureRadialOceanReflectionProbesInitialized();

        EnsureRadialFarLodInitializedUnsafe();
        EnsureRadialDragonSunNodes();

        if (_radialGrazerMultiMeshInst == null || !IsInstanceValid(_radialGrazerMultiMeshInst)) (_radialGrazerMultiMesh, _radialGrazerMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowGrazers", CreatureSpeciesId.CyanLizard);
        if (_radialTitanGrazerMultiMeshInst == null || !IsInstanceValid(_radialTitanGrazerMultiMeshInst)) (_radialTitanGrazerMultiMesh, _radialTitanGrazerMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowTitanGrazers", CreatureSpeciesId.ForgottenBeastQuadruped);
        if (_radialPredatorMultiMeshInst == null || !IsInstanceValid(_radialPredatorMultiMeshInst)) (_radialPredatorMultiMesh, _radialPredatorMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowPredators", CreatureSpeciesId.RedLizardApex);
        if (_radialWyrmMultiMeshInst == null || !IsInstanceValid(_radialWyrmMultiMeshInst)) (_radialWyrmMultiMesh, _radialWyrmMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowAbyssalWyrms", CreatureSpeciesId.ForgottenBeastSerpent);
        if (_radialStalkerMultiMeshInst == null || !IsInstanceValid(_radialStalkerMultiMeshInst)) (_radialStalkerMultiMesh, _radialStalkerMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowLuminousStalkers", CreatureSpeciesId.SubterraneanTroglodyte);

        if (_radialFluidMultiMeshInst == null || !IsInstanceValid(_radialFluidMultiMeshInst))
        {
            ArrayMesh fluidMeniscus = BuildProceduralRadialFluidMeniscusCwMesh();
            ShaderMaterial fluidMat = CreateRadialFluidShaderMaterial(in _radialHollowConfig);
            _radialFluidMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = RadialMaxFluidRenderInstances, VisibleInstanceCount = 0, Mesh = fluidMeniscus };
            _radialFluidMultiMeshInst = new MultiMeshInstance3D { Name = "RadialHollowFluids", Multimesh = _radialFluidMultiMesh, MaterialOverride = fluidMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _radialHollowRoot.AddChild(_radialFluidMultiMeshInst);
        }

        EnsureRadialTreesInitializedUnsafe();
        EnsureRadialWaterfallsInitializedUnsafe();
        _radialVisualNodesInitialized = true;
    }


    private volatile bool _radialFloraAsyncInFlight;
    private volatile bool _radialFloraAsyncReady;
    private bool _radialFloraAsyncRecentered;
    private HollowSphereConfig _radialFloraBgCfg;
    private FloatingPlanetoidField _radialFloraBgPlanetoids;
    private DragonSunLighting? _radialFloraBgSun;
    private SVector3 _radialFloraBgDir;
    private GVector3 _radialFloraBgPlayerPos;
    private VoxelWorld? _radialFloraBgWorld;
    private static readonly Action<MainWorld> s_radialFloraAsyncWorkCallback = static world =>
    {
        RadialFloraField targetStaging = world._radialFloraFieldStaging ?? new RadialFloraField(
            in world._radialFloraBgCfg,
            in world._radialFloraBgPlanetoids,
            world._radialFloraBgSun!,
            microTickIndex: 0);
        world._radialFloraFieldStaging = targetStaging;
        bool recentered = targetStaging.RecenterHollowTreesAround(
            in world._radialFloraBgCfg,
            in world._radialFloraBgPlanetoids,
            world._radialFloraBgSun!,
            world._radialFloraBgDir,
            minArcMoveMeters: 0.0f);
        if (recentered)
        {
            world.BuildRadialFloraStagingBatches(
                targetStaging,
                in world._radialFloraBgCfg,
                world._radialFloraBgPlayerPos,
                world._radialFloraBgDir,
                isProofMode: false,
                useLiveTargets: false,
                world: world._radialFloraBgWorld);
        }
        world._radialFloraAsyncRecentered = recentered;
        world._radialFloraAsyncReady = true;
    };

    private void UpdateRadialTreesAsyncOrThrottled(SVector3 playerPos, int chunkUploadsThisFrame)
    {
        if (_radialFloraField == null || _radialHollowLoop == null) return;

        if (_radialHollowConfig.InnerRadius < 1500.0f || _autoCaptureRadialBiomeProof)
        {
            RefreshRadialTreesIfRecentered(playerPos);
            return;
        }

        if (_radialFloraAsyncReady)
        {
            bool ok = _radialFloraAsyncRecentered;
            _radialFloraAsyncReady = false;
            _radialFloraAsyncInFlight = false;
            if (ok && _radialFloraFieldStaging != null)
            {
                (_radialFloraField, _radialFloraFieldStaging) = (_radialFloraFieldStaging, _radialFloraField);
                _radialHollowLoop.SetFloraField(_radialFloraField);
                _radialFloraActiveDir = _radialFloraScheduledDir;
                CommitRadialFloraStagingBatchesToLive();
            }
        }

        if (_radialClusterUploadPending)
        {
            StepRadialClusterUploadsWithBudget(chunkUploadsThisFrame > 0 ? 0.15 : 0.25);
        }

        UpdateRadialFloraClusterVisibility();

        SVector3 offset = playerPos - _radialHollowConfig.SphereCenter;
        float lenSq = offset.LengthSquared();
        SVector3 dir = lenSq > 1e-8f ? offset / MathF.Sqrt(lenSq) : -SVector3.UnitY;
        float arcDist = SVector3.Distance(dir, _radialFloraActiveDir) * _radialHollowConfig.InnerRadius;

        if (arcDist >= 140.0f && !_radialFloraAsyncInFlight && !_radialFloraAsyncReady && !_radialClusterUploadPending)
        {
            ulong nowMs = Time.GetTicksMsec();
            if (nowMs - _radialFloraLastRecenterMs >= 1000UL)
            {
                _radialFloraLastRecenterMs = nowMs;
                _radialFloraScheduledDir = dir;
                _radialFloraBgCfg = _radialHollowConfig;
                _radialFloraBgPlanetoids = _radialPlanetoidField;
                _radialFloraBgSun = _radialHollowLoop.DragonSun;
                _radialFloraBgDir = dir;
                _radialFloraBgPlayerPos = new GVector3(playerPos.X, playerPos.Y, playerPos.Z);
                _radialFloraBgWorld = _radialHollowVoxelWorld ?? _radialHollowLoop.World;
                _radialFloraAsyncRecentered = false;
                _radialFloraAsyncInFlight = true;
                System.Threading.ThreadPool.UnsafeQueueUserWorkItem(s_radialFloraAsyncWorkCallback, this, preferLocal: false);
            }
        }

        UpdateRadialFloraFx(playerPos);
    }

    private void UploadRadialChunkMesh(ChunkCoord coord, ChunkMeshData chunkMesh)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;

        bool hasSolid = chunkMesh.VertexCount > 0 && chunkMesh.IndexCount > 0;
        bool hasFluid = chunkMesh.FluidVertexCount > 0 && chunkMesh.FluidIndexCount > 0;
        bool isEmpty = !hasSolid && !hasFluid;
        if (!_radialChunkRids.TryGetValue(coord, out var entry) || !IsInstanceValid(entry.Instance))
        {
            if (entry.MeshRid.IsValid && !IsInstanceValid(entry.Instance))
            {
                RenderingServer.FreeRid(entry.MeshRid);
            }
            if (isEmpty)
            {
                _radialChunkRids.Remove(coord);
                return;
            }

            GVector3 chunkPos = new(
                coord.X * VoxelChunk.SizeX,
                coord.Y * VoxelChunk.SizeY,
                coord.Z * VoxelChunk.SizeZ);

            MeshInstance3D? pooledInst = null;
            Rid pooledRid = default;
            while (_radialRecycledChunkNodes.Count > 0)
            {
                var candidate = _radialRecycledChunkNodes.Dequeue();
                if (IsInstanceValid(candidate.Instance))
                {
                    pooledInst = candidate.Instance;
                    pooledRid = candidate.MeshRid.IsValid ? candidate.MeshRid : RenderingServer.MeshCreate();
                    break;
                }
                if (candidate.MeshRid.IsValid)
                {
                    RenderingServer.FreeRid(candidate.MeshRid);
                }
            }

            GeometryInstance3D.ShadowCastingSetting shadowSetting = GetRadialChunkShadowSetting(coord, _radialRenderPlayerPos);
            if (pooledInst == null)
            {
                pooledInst = new MeshInstance3D
                {
                    Name = $"RadialHollowChunk_{coord.X}_{coord.Y}_{coord.Z}",
                    Position = chunkPos,
                    CastShadow = shadowSetting
                };
                _radialHollowRoot.AddChild(pooledInst);
                pooledRid = RenderingServer.MeshCreate();
            }
            else
            {
                pooledInst.Position = chunkPos;
                pooledInst.CastShadow = shadowSetting;
                pooledInst.Visible = true;
            }

            entry = (pooledInst, pooledRid);
            _radialChunkRids[coord] = entry;
        }
        else
        {
            GeometryInstance3D.ShadowCastingSetting shadowSetting = GetRadialChunkShadowSetting(coord, _radialRenderPlayerPos);
            if (entry.Instance.CastShadow != shadowSetting)
            {
                entry.Instance.CastShadow = shadowSetting;
            }
        }

        if (isEmpty)
        {
            if (entry.MeshRid.IsValid) RenderingServer.MeshClear(entry.MeshRid);
            RenderingServer.InstanceSetBase(entry.Instance.GetInstance(), default);
            entry.Instance.Visible = false;
            return;
        }

        RenderingServer.MeshClear(entry.MeshRid);
        int surfaceIdx = 0;
        if (hasSolid)
        {
            _radialMeshArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(CastSpan<SVector3, GVector3>(chunkMesh.VerticesSpan));
            _radialMeshArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(CastSpan<SVector3, GVector3>(chunkMesh.NormalsSpan));
            _radialMeshArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(CastSpan<SVector4, GColor>(chunkMesh.ColorsSpan));
            _radialMeshArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(CastSpan<SVector2, GVector2>(chunkMesh.UVsSpan));
            _radialMeshArrays[(int)Mesh.ArrayType.TexUV2] = Variant.CreateFrom(CastSpan<SVector2, GVector2>(chunkMesh.UV2sSpan));
            _radialMeshArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(CastSpan<int, int>(chunkMesh.IndicesSpan));

            RenderingServer.MeshAddSurfaceFromArrays(entry.MeshRid, RenderingServer.PrimitiveType.Triangles, _radialMeshArrays);
            if (_radialTerrainMaterial != null)
            {
                RenderingServer.MeshSurfaceSetMaterial(entry.MeshRid, surfaceIdx, _radialTerrainMaterial.GetRid());
            }
            ClearProvingArraySlots(_radialMeshArrays);
            surfaceIdx++;
        }

        if (hasFluid)
        {
            _radialMeshArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(CastSpan<SVector3, GVector3>(chunkMesh.FluidVerticesSpan));
            _radialMeshArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(CastSpan<SVector3, GVector3>(chunkMesh.FluidNormalsSpan));
            _radialMeshArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(CastSpan<SVector4, GColor>(chunkMesh.FluidColorsSpan));
            _radialMeshArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(CastSpan<SVector2, GVector2>(chunkMesh.FluidUVsSpan));
            _radialMeshArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(CastSpan<int, int>(chunkMesh.FluidIndicesSpan));

            RenderingServer.MeshAddSurfaceFromArrays(entry.MeshRid, RenderingServer.PrimitiveType.Triangles, _radialMeshArrays);
            if (_radialChunkWaterMaterial != null)
            {
                RenderingServer.MeshSurfaceSetMaterial(entry.MeshRid, surfaceIdx, _radialChunkWaterMaterial.GetRid());
            }
            ClearProvingArraySlots(_radialMeshArrays);
        }

        RenderingServer.InstanceSetBase(entry.Instance.GetInstance(), entry.MeshRid);
        entry.Instance.MaterialOverride = null;
        ApplyUploadedChunkOcclusionVisibility(coord, entry.Instance);
    }

    private static void SyncRadialWaterShellHoleUniforms(ShaderMaterial? mat)
    {
        if (mat == null || !IsInstanceValid(mat)) return;
        mat.SetShaderParameter(UniformInnerHoleRadius, RadialFarShellHoleRadiusMeters);
        mat.SetShaderParameter(UniformShellHoleRadius, RadialFarShellHoleRadiusMeters);
        mat.SetShaderParameter(UniformFadeBandMeters, RadialShellWaterFadeBandMeters);
    }

    private int ProcessRadialChunkEvictionsAndUploadsWithBudget(int uploadCount)
    {
        _radialGpuUploadWatch.Restart();

        // Remove any coord about to be re-uploaded from deferred evictions before recycling (O(1) HashSet removal).
        if (_radialUnloadedRenderScratchSet.Count > 0 && uploadCount > 0)
        {
            for (int i = 0; i < uploadCount; i++)
            {
                _radialUnloadedRenderScratchSet.Remove(_radialMainUploadScratch[i].Coord);
            }
        }

        // Evict unloaded chunks within budget (drain up to 1.0ms when uploads are queued, or full 2.8ms when idle).
        double evictBudgetMs = uploadCount > 0 ? 1.0 : MaxRadialGpuUploadBudgetMs;
        int evicted = 0;
        while (_radialUnloadedRenderScratch.Count > 0)
        {
            if (evicted >= 32 && _radialGpuUploadWatch.Elapsed.TotalMilliseconds >= evictBudgetMs)
            {
                break;
            }
            int last = _radialUnloadedRenderScratch.Count - 1;
            ChunkCoord unloadedCoord = _radialUnloadedRenderScratch[last];
            _radialUnloadedRenderScratch.RemoveAt(last);
            if (!_radialUnloadedRenderScratchSet.Remove(unloadedCoord))
            {
                continue;
            }
            RecycleOrFreeRadialChunkNode(unloadedCoord);
            evicted++;
        }

        int uploadedCount = 0;
        for (int i = 0; i < uploadCount; i++)
        {
            if (i > 0 && _radialGpuUploadWatch.Elapsed.TotalMilliseconds >= MaxRadialGpuUploadBudgetMs)
            {
                break;
            }

            UploadRadialChunkMesh(_radialMainUploadScratch[i].Coord, _radialMainUploadScratch[i].Mesh);
            _radialMainUploadScratch[i].Mesh.ReturnToPool();
            uploadedCount++;
        }

        if (uploadedCount < uploadCount)
        {
            lock (_radialSnapshotLock)
            {
                for (int i = uploadedCount; i < uploadCount; i++)
                {
                    ChunkCoord deferredCoord = _radialMainUploadScratch[i].Coord;
                    ChunkMeshData deferredMesh = _radialMainUploadScratch[i].Mesh;
                    if (_radialPendingByCoord.ContainsKey(deferredCoord) || _radialUnloadedForRenderSet.Contains(deferredCoord))
                    {
                        deferredMesh.ReturnToPool();
                    }
                    else
                    {
                        _radialPendingByCoord[deferredCoord] = deferredMesh;
                    }
                }
            }
        }

        _radialMainUploadScratch.Clear();
        return uploadedCount;
    }

    private static GeometryInstance3D.ShadowCastingSetting GetRadialChunkShadowSetting(ChunkCoord coord, SVector3 playerPos)
    {
        float minX = coord.X * VoxelChunk.SizeX;
        float minY = coord.Y * VoxelChunk.SizeY;
        float minZ = coord.Z * VoxelChunk.SizeZ;
        float cx = Math.Clamp(playerPos.X, minX, minX + VoxelChunk.SizeX);
        float cy = Math.Clamp(playerPos.Y, minY, minY + VoxelChunk.SizeY);
        float cz = Math.Clamp(playerPos.Z, minZ, minZ + VoxelChunk.SizeZ);
        float dx = playerPos.X - cx;
        float dy = playerPos.Y - cy;
        float dz = playerPos.Z - cz;
        return ((dx * dx) + (dy * dy) + (dz * dz)) <= RadialChunkShadowMaxDistanceSq
            ? GeometryInstance3D.ShadowCastingSetting.On
            : GeometryInstance3D.ShadowCastingSetting.Off;
    }

    private void UpdateRadialChunkShadowTiers(SVector3 playerPos)
    {
        if (!_radialChunkShadowTierDirty &&
            float.IsFinite(_lastRadialChunkShadowPlayerPos.X) &&
            SVector3.DistanceSquared(playerPos, _lastRadialChunkShadowPlayerPos) < RadialChunkShadowRefreshMoveDistSq)
        {
            return;
        }

        _lastRadialChunkShadowPlayerPos = playerPos;
        _radialChunkShadowTierDirty = false;
        foreach (KeyValuePair<ChunkCoord, (MeshInstance3D Instance, Rid MeshRid)> kvp in _radialChunkRids)
        {
            MeshInstance3D inst = kvp.Value.Instance;
            if (!IsInstanceValid(inst)) continue;
            GeometryInstance3D.ShadowCastingSetting desired = GetRadialChunkShadowSetting(kvp.Key, playerPos);
            if (inst.CastShadow != desired)
            {
                inst.CastShadow = desired;
            }
        }
    }

    private void EnsureRadialOceanReflectionProbesInitialized()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;
        if (_radialOceanReflectionProbeNear == null || !IsInstanceValid(_radialOceanReflectionProbeNear))
        {
            _radialOceanReflectionProbeNear = new ReflectionProbe
            {
                Name = "RadialOceanReflectionOrb_Near",
                Size = new GVector3(640.0f, 260.0f, 640.0f),
                BlendDistance = 48.0f,
                BoxProjection = true,
                AmbientMode = ReflectionProbe.AmbientModeEnum.Environment,
                EnableShadows = false,
                Intensity = 0.95f,
                CullMask = RadialOceanProbeCullMask,
                UpdateMode = ReflectionProbe.UpdateModeEnum.Once
            };
            _radialHollowRoot.AddChild(_radialOceanReflectionProbeNear);
            _lastOceanProbePlayerPos = new SVector3(float.NaN, 0.0f, 0.0f);
        }
        if (_radialOceanReflectionProbeBasin == null || !IsInstanceValid(_radialOceanReflectionProbeBasin))
        {
            _radialOceanReflectionProbeBasin = new ReflectionProbe
            {
                Name = "RadialOceanReflectionOrb_Basin",
                Size = new GVector3(2400.0f, 960.0f, 2400.0f),
                BlendDistance = 160.0f,
                BoxProjection = false,
                AmbientMode = ReflectionProbe.AmbientModeEnum.Environment,
                EnableShadows = false,
                Intensity = 0.85f,
                CullMask = RadialOceanProbeCullMask,
                UpdateMode = ReflectionProbe.UpdateModeEnum.Once
            };
            _radialHollowRoot.AddChild(_radialOceanReflectionProbeBasin);
            _lastOceanProbePlayerPos = new SVector3(float.NaN, 0.0f, 0.0f);
        }
    }

    private void UpdateRadialOceanReflectionProbes(SVector3 playerPos, SVector3 directionToSun)
    {
        if (_radialOceanReflectionProbeNear == null || !IsInstanceValid(_radialOceanReflectionProbeNear) ||
            _radialOceanReflectionProbeBasin == null || !IsInstanceValid(_radialOceanReflectionProbeBasin))
        {
            return;
        }

        SVector3 sunDir = directionToSun;
        float sunLenSq = sunDir.LengthSquared();
        if (sunLenSq < 1e-6f)
        {
            SVector3 toCenter = _radialHollowConfig.SphereCenter - playerPos;
            float toCenterLenSq = toCenter.LengthSquared();
            sunDir = toCenterLenSq > 1e-6f ? toCenter / MathF.Sqrt(toCenterLenSq) : SVector3.UnitY;
        }
        else if (MathF.Abs(sunLenSq - 1.0f) > 1e-4f)
        {
            sunDir /= MathF.Sqrt(sunLenSq);
        }

        bool needsBake = !float.IsFinite(_lastOceanProbePlayerPos.X) ||
            SVector3.DistanceSquared(playerPos, _lastOceanProbePlayerPos) > RadialOceanProbeMoveThresholdSq ||
            SVector3.Dot(sunDir, _lastOceanProbeSunDir) < RadialOceanProbeSunCosThreshold;
        if (!needsBake) return;

        _lastOceanProbePlayerPos = playerPos;
        _lastOceanProbeSunDir = sunDir;

        SVector3 outward = -sunDir;
        GVector3 up = new(sunDir.X, sunDir.Y, sunDir.Z);
        GVector3 refAx = MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Right;
        GVector3 right = refAx.Cross(up).Normalized();
        GVector3 fwd = right.Cross(up).Normalized();
        Basis basis = new(right, up, fwd);

        float seaR = _radialHollowConfig.InnerRadius;
        SVector3 c = _radialHollowConfig.SphereCenter;
        SVector3 nearPos = c + (outward * MathF.Max(4.0f, seaR - 8.0f));
        SVector3 basinPos = c + (outward * MathF.Max(4.0f, seaR - 90.0f));

        _radialOceanReflectionProbeNear.GlobalTransform = new Transform3D(basis, new GVector3(nearPos.X, nearPos.Y, nearPos.Z));
        _radialOceanReflectionProbeNear.UpdateMode = ReflectionProbe.UpdateModeEnum.Once;

        _radialOceanReflectionProbeBasin.GlobalTransform = new Transform3D(basis, new GVector3(basinPos.X, basinPos.Y, basinPos.Z));
        _radialOceanReflectionProbeBasin.UpdateMode = ReflectionProbe.UpdateModeEnum.Once;
    }
}
