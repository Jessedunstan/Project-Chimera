using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Godot;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for chunk streaming, waypoint beacons, the Detonate bridge, the chunk mesh handoff,
/// and 4x2x4 distant macro-chunk RenderingServer batching (&gt; 32m).
/// </summary>
public partial class MainWorld
{
    private const int NearChunkRadiusChunks = 2; // 2 chunks * 16m = 32m horizontal near radius
    private const int NearChunkRadiusSq = NearChunkRadiusChunks * NearChunkRadiusChunks;
    private const int MacroShiftX = 2; // 4 chunks = 64m
    private const int MacroShiftY = 1; // 2 chunks = 32m
    private const int MacroShiftZ = 2; // 4 chunks = 64m
    private const float MacroBoundingSphereRadius = 48.0f; // sqrt(32^2 + 16^2 + 32^2) enclosing 64x32x64m macro-chunk
    private const float MacroShadowUpdateMoveThresholdSq = 16.0f; // re-evaluate macro shadow culling every 4m moved
    private const int MacroMergeBatchCap = 8;
    private const double MacroUploadBudgetMs = 0.40;
    private const int NearPromoteBudgetPerFrame = 8;
    private const int CachedChunkPoolMax = 2048;
    private const int CachedChunkPoolSmallMaxVerts = 1024;
    private const int CachedChunkPoolMediumMaxVerts = 2048;

    private readonly record struct MacroChunkKey(int Mx, int My, int Mz)
    {
        public static MacroChunkKey FromChunk(ChunkCoord c) => new(c.X >> MacroShiftX, c.Y >> MacroShiftY, c.Z >> MacroShiftZ);
    }

    private sealed class CachedChunkMesh
    {
        public SVector3[] SolidVerts = Array.Empty<SVector3>();
        public SVector3[] SolidNormals = Array.Empty<SVector3>();
        public SVector4[] SolidColors = Array.Empty<SVector4>();
        public SVector2[] SolidUVs = Array.Empty<SVector2>();
        public SVector2[] SolidUV2s = Array.Empty<SVector2>();
        public int[] SolidIndices = Array.Empty<int>();
        public int SolidVertexCount;
        public int SolidIndexCount;

        public SVector3[] FluidVerts = Array.Empty<SVector3>();
        public SVector3[] FluidNormals = Array.Empty<SVector3>();
        public SVector4[] FluidColors = Array.Empty<SVector4>();
        public SVector2[] FluidUVs = Array.Empty<SVector2>();
        public int[] FluidIndices = Array.Empty<int>();
        public int FluidVertexCount;
        public int FluidIndexCount;

        public void Reset()
        {
            SolidVertexCount = 0;
            SolidIndexCount = 0;
            FluidVertexCount = 0;
            FluidIndexCount = 0;
        }

        public void CopyFrom(ChunkMeshData src)
        {
            int vc = src.VertexCount;
            int ic = src.IndexCount;
            if (vc > 0 && ic > 0)
            {
                if (SolidVerts.Length < vc)
                {
                    int cap = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(vc, 512));
                    SolidVerts = new SVector3[cap];
                    SolidNormals = new SVector3[cap];
                    SolidColors = new SVector4[cap];
                    SolidUVs = new SVector2[cap];
                    SolidUV2s = new SVector2[cap];
                }
                if (SolidIndices.Length < ic)
                {
                    int cap = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(ic, 1024));
                    SolidIndices = new int[cap];
                }
                src.VerticesSpan.CopyTo(SolidVerts);
                src.NormalsSpan.CopyTo(SolidNormals);
                src.ColorsSpan.CopyTo(SolidColors);
                src.UVsSpan.CopyTo(SolidUVs);
                src.UV2sSpan.CopyTo(SolidUV2s);
                src.IndicesSpan.CopyTo(SolidIndices);
                SolidVertexCount = vc;
                SolidIndexCount = ic;
            }
            else
            {
                SolidVertexCount = 0;
                SolidIndexCount = 0;
            }

            int fvc = src.FluidVertexCount;
            int fic = src.FluidIndexCount;
            if (fvc > 0 && fic > 0)
            {
                if (FluidVerts.Length < fvc)
                {
                    int cap = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(fvc, 128));
                    FluidVerts = new SVector3[cap];
                    FluidNormals = new SVector3[cap];
                    FluidColors = new SVector4[cap];
                    FluidUVs = new SVector2[cap];
                }
                if (FluidIndices.Length < fic)
                {
                    int cap = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(fic, 256));
                    FluidIndices = new int[cap];
                }
                src.FluidVerticesSpan.CopyTo(FluidVerts);
                src.FluidNormalsSpan.CopyTo(FluidNormals);
                src.FluidColorsSpan.CopyTo(FluidColors);
                src.FluidUVsSpan.CopyTo(FluidUVs);
                src.FluidIndicesSpan.CopyTo(FluidIndices);
                FluidVertexCount = fvc;
                FluidIndexCount = fic;
            }
            else
            {
                FluidVertexCount = 0;
                FluidIndexCount = 0;
            }
        }

        public bool TryCopyTo(ChunkMeshData dst)
        {
            if (FluidVertexCount > 0 && (FluidVertexCount % 4 != 0 || FluidIndexCount != (FluidVertexCount / 4) * 6))
            {
                return false;
            }

            if (SolidVertexCount > 0 && SolidIndexCount > 0)
            {
                dst.EnsureCapacity(SolidVertexCount, SolidIndexCount);
                for (int i = 0; i < SolidVertexCount; i++)
                {
                    dst.AddVertex(in SolidVerts[i], in SolidNormals[i], in SolidColors[i], in SolidUVs[i], in SolidUV2s[i]);
                }
                for (int i = 0; i < SolidIndexCount; i++)
                {
                    dst.AddIndex(SolidIndices[i]);
                }
            }

            if (FluidVertexCount > 0 && FluidIndexCount > 0)
            {
                dst.EnsureFluidCapacity(FluidVertexCount, FluidIndexCount);
                int quadCount = FluidVertexCount / 4;
                for (int q = 0; q < quadCount; q++)
                {
                    int b = q * 4;
                    float w = FluidUVs[b + 1].X;
                    float h = FluidUVs[b + 2].Y;
                    dst.AddFluidQuad(
                        in FluidVerts[b],
                        in FluidVerts[b + 1],
                        in FluidVerts[b + 2],
                        in FluidVerts[b + 3],
                        in FluidNormals[b],
                        in FluidColors[b],
                        w,
                        h);
                }
                FluidVerts.AsSpan(0, FluidVertexCount).CopyTo(dst.FluidVertices);
                FluidNormals.AsSpan(0, FluidVertexCount).CopyTo(dst.FluidNormals);
                FluidColors.AsSpan(0, FluidVertexCount).CopyTo(dst.FluidColors);
                FluidUVs.AsSpan(0, FluidVertexCount).CopyTo(dst.FluidUVs);
                FluidIndices.AsSpan(0, FluidIndexCount).CopyTo(dst.FluidIndices);
            }

            return true;
        }
    }

    private sealed class MacroChunkState
    {
        public MacroChunkKey Key;
        public readonly List<ChunkCoord> Members = new(32);
        public Rid SolidMeshRid;
        public Rid SolidInstanceRid;
        public Rid FluidMeshRid;
        public Rid FluidInstanceRid;
        public bool HasSolid;
        public bool HasFluid;
        public bool SolidCastsShadow = true;
        public bool FluidCastsShadow = true;
        public bool IsDirty;
        public bool IsQueued;
        public int Version;

        public void Reset(MacroChunkKey key)
        {
            Key = key;
            Members.Clear();
            SolidMeshRid = default;
            SolidInstanceRid = default;
            FluidMeshRid = default;
            FluidInstanceRid = default;
            HasSolid = false;
            HasFluid = false;
            SolidCastsShadow = true;
            FluidCastsShadow = true;
            IsDirty = false;
            IsQueued = false;
            Version++;
        }
    }

    private sealed class MacroMergeWorkItem : IThreadPoolWorkItem
    {
        private readonly MainWorld _owner;

        public MacroMergeWorkItem(MainWorld owner) => _owner = owner;

        public void Execute() => _owner.RunMacroMergeBatch();
    }

    private sealed class MacroMergeSlot
    {
        public MacroChunkKey Key;
        public int TargetVersion;
        public bool Ready;
        public readonly List<(ChunkCoord Coord, CachedChunkMesh Mesh)> Inputs = new(32);
        public readonly List<ChunkCoord> UploadedCoords = new(32);

        public GVector3[] SolidVerts = new GVector3[16384];
        public GVector3[] SolidNormals = new GVector3[16384];
        public GColor[] SolidColors = new GColor[16384];
        public GVector2[] SolidUVs = new GVector2[16384];
        public GVector2[] SolidUV2s = new GVector2[16384];
        public int[] SolidIndices = new int[24576];
        public int SolidVertCount;
        public int SolidIndexCount;

        public GVector3[] FluidVerts = new GVector3[1024];
        public GVector3[] FluidNormals = new GVector3[1024];
        public GColor[] FluidColors = new GColor[1024];
        public GVector2[] FluidUVs = new GVector2[1024];
        public int[] FluidIndices = new int[1536];
        public int FluidVertCount;
        public int FluidIndexCount;

        public void EnsureSolidCapacity(int vertCount, int indexCount)
        {
            if (SolidVerts.Length < vertCount)
            {
                int cap = Math.Max(vertCount, SolidVerts.Length * 2);
                SolidVerts = new GVector3[cap];
                SolidNormals = new GVector3[cap];
                SolidColors = new GColor[cap];
                SolidUVs = new GVector2[cap];
                SolidUV2s = new GVector2[cap];
            }
            if (SolidIndices.Length < indexCount)
            {
                int cap = Math.Max(indexCount, SolidIndices.Length * 2);
                SolidIndices = new int[cap];
            }
        }

        public void EnsureFluidCapacity(int vertCount, int indexCount)
        {
            if (FluidVerts.Length < vertCount)
            {
                int cap = Math.Max(vertCount, FluidVerts.Length * 2);
                FluidVerts = new GVector3[cap];
                FluidNormals = new GVector3[cap];
                FluidColors = new GColor[cap];
                FluidUVs = new GVector2[cap];
            }
            if (FluidIndices.Length < indexCount)
            {
                int cap = Math.Max(indexCount, FluidIndices.Length * 2);
                FluidIndices = new int[cap];
            }
        }
    }

    private readonly object _detonateObserverLock = new();
    private System.Numerics.Vector3 _detonateObserverPos;
    private bool _hasDetonateObserverPos;
    private readonly List<ChunkMeshData> _meshHandoffBatch = new(64);
    private readonly Dictionary<ChunkCoord, int> _meshHandoffCoordIndex = new(64);
    private readonly List<ChunkMeshData> _nearMeshHandoffBatch = new(64);

    // 4x2x4 Distant Macro-Chunk RenderingServer Batching (> 32m)
    private readonly Dictionary<ChunkCoord, CachedChunkMesh> _cachedChunkMeshes = new(1024);
    private readonly Stack<CachedChunkMesh> _cachedChunkPoolSmall = new(512);
    private readonly Stack<CachedChunkMesh> _cachedChunkPoolMedium = new(1024);
    private readonly Stack<CachedChunkMesh> _cachedChunkPoolLarge = new(512);
    private readonly List<CachedChunkMesh> _retiredCachedChunksPendingRecycle = new(256);
    private readonly Dictionary<MacroChunkKey, MacroChunkState> _macroChunks = new(128);
    private readonly Stack<MacroChunkState> _macroChunkStatePool = new(64);
    private readonly Dictionary<ChunkCoord, MacroChunkKey> _chunkToMacro = new(1024);
    private readonly List<MacroChunkKey> _dirtyMacroList = new(128);
    private readonly HashSet<ChunkCoord> _knownPresentationNodes = new(256);
    private readonly List<ChunkCoord> _presentationScanScratch = new(256);
    private readonly List<ChunkCoord> _distantScanScratch = new(128);
    private readonly HashSet<ChunkCoord> _macroCaptureRequested = new(256);
    private readonly Queue<ChunkCoord> _promoteToNearQueue = new(128);
    private readonly HashSet<ChunkCoord> _promoteToNearSet = new(128);
    private readonly Stack<(Rid MeshRid, Rid InstanceRid)> _recycledMacroRidPairs = new(64);
    private readonly MacroMergeSlot[] _macroMergeSlots = CreateMacroMergeSlots();
    private MacroMergeWorkItem? _macroMergeWorkItem;
    private static readonly global::Godot.Collections.Array s_macroSolidArrays = CreateMacroMeshArrayBuffer();
    private static readonly global::Godot.Collections.Array s_macroFluidArrays = CreateMacroMeshArrayBuffer();
    private static readonly global::Godot.Collections.Array s_emptyMacroBlendShapes = new();
    private static readonly global::Godot.Collections.Dictionary s_emptyMacroLods = new();

    private readonly Stopwatch _macroUploadWatch = new();
    private volatile bool _macroMergeInFlight;
    private volatile bool _macroMergeReady;
    private volatile bool _macroDisposed;
    private int _macroActiveBatchCount;
    private int _macroConsumeIndex;
    private bool _macroTreeExitingHooked;
    private bool _macroStartupScanned;
    private IVoxelMesher? _lastMacroMesherRef;
    private int _macroLastCenterX = int.MinValue;
    private int _macroLastCenterZ = int.MinValue;
    private bool _lastMacroRadialHidden;
    private bool _lastMacroUnderground;
    private int _lastMacroHeroChunkY = int.MinValue;
    private Vector3 _lastMacroShadowRefPos = new(float.NaN, float.NaN, float.NaN);
    private float _lastMacroShadowMaxDist = float.NaN;
    private bool _lastMacroHasSunLight;

    private static MacroMergeSlot[] CreateMacroMergeSlots()
    {
        var slots = new MacroMergeSlot[MacroMergeBatchCap];
        for (int i = 0; i < MacroMergeBatchCap; i++)
        {
            slots[i] = new MacroMergeSlot();
        }
        return slots;
    }

    private static global::Godot.Collections.Array CreateMacroMeshArrayBuffer()
    {
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        return arr;
    }

    private static void ClearMacroArraySlots(global::Godot.Collections.Array arrays)
    {
        arrays[(int)Mesh.ArrayType.Vertex] = default;
        arrays[(int)Mesh.ArrayType.Normal] = default;
        arrays[(int)Mesh.ArrayType.Color] = default;
        arrays[(int)Mesh.ArrayType.TexUV] = default;
        arrays[(int)Mesh.ArrayType.TexUV2] = default;
        arrays[(int)Mesh.ArrayType.Index] = default;
    }

    private bool IsNearChunk(ChunkCoord coord)
    {
        int dx = coord.X - _streamingCenterChunkX;
        int dz = coord.Z - _streamingCenterChunkZ;
        return (dx * dx) + (dz * dz) <= NearChunkRadiusSq;
    }

    private int TotalCachedChunkPoolCount =>
        _cachedChunkPoolSmall.Count + _cachedChunkPoolMedium.Count + _cachedChunkPoolLarge.Count;

    private CachedChunkMesh RentCachedChunkMesh(int requiredSolidVerts)
    {
        CachedChunkMesh? m = null;
        if (requiredSolidVerts > CachedChunkPoolMediumMaxVerts)
        {
            if (_cachedChunkPoolLarge.Count > 0) m = _cachedChunkPoolLarge.Pop();
            else if (_cachedChunkPoolMedium.Count > 0) m = _cachedChunkPoolMedium.Pop();
            else if (_cachedChunkPoolSmall.Count > 0) m = _cachedChunkPoolSmall.Pop();
        }
        else if (requiredSolidVerts > CachedChunkPoolSmallMaxVerts)
        {
            if (_cachedChunkPoolMedium.Count > 0) m = _cachedChunkPoolMedium.Pop();
            else if (_cachedChunkPoolLarge.Count > 0) m = _cachedChunkPoolLarge.Pop();
            else if (_cachedChunkPoolSmall.Count > 0) m = _cachedChunkPoolSmall.Pop();
        }
        else
        {
            if (_cachedChunkPoolSmall.Count > 0) m = _cachedChunkPoolSmall.Pop();
            else if (_cachedChunkPoolMedium.Count > 0) m = _cachedChunkPoolMedium.Pop();
            else if (_cachedChunkPoolLarge.Count > 0) m = _cachedChunkPoolLarge.Pop();
        }

        if (m != null)
        {
            m.Reset();
            return m;
        }
        return new CachedChunkMesh();
    }

    private void ReturnCachedChunkMeshToPool(CachedChunkMesh m)
    {
        if (TotalCachedChunkPoolCount >= CachedChunkPoolMax)
        {
            return;
        }
        int cap = m.SolidVerts.Length;
        m.Reset();
        if (cap > CachedChunkPoolMediumMaxVerts)
        {
            _cachedChunkPoolLarge.Push(m);
        }
        else if (cap > CachedChunkPoolSmallMaxVerts)
        {
            _cachedChunkPoolMedium.Push(m);
        }
        else
        {
            _cachedChunkPoolSmall.Push(m);
        }
    }

    private void DrainRetiredCachedChunks()
    {
        if (_macroMergeInFlight || _retiredCachedChunksPendingRecycle.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _retiredCachedChunksPendingRecycle.Count; i++)
        {
            ReturnCachedChunkMeshToPool(_retiredCachedChunksPendingRecycle[i]);
        }
        _retiredCachedChunksPendingRecycle.Clear();
    }

    /// <summary>Moves the chunk streaming center to the hero, the possessed creature or the Commander target.</summary>
    private void UpdateStreamingCenter()
    {
        // 0. Dynamic Minecraft-Scale Chunk Streaming around Hero/Camera position (thread-safe handoff to 60Hz worker)
        if (_cameraController != null && !_isPaused)
        {
            Vector3 centerPos;
            if (_cameraController.Mode == CameraMode.CommanderOrbit)
            {
                // In Commander Orbit, center streaming directly on CommanderTarget on the ground to prevent voids
                centerPos = _cameraController.CommanderTarget;
            }
            else if (!TryGetPossessionStreamingAnchor(out centerPos) && !TryGetSimBotObserverStreamingAnchor(out centerPos))
            {
                centerPos = _cameraController.HeroPosition;
            }
            lock (_detonateObserverLock)
            {
                _detonateObserverPos = new System.Numerics.Vector3(centerPos.X, centerPos.Y, centerPos.Z);
                _hasDetonateObserverPos = true;
            }
            _streamingCenterChunkX = (int)MathF.Floor(centerPos.X / 16.0f);
            _streamingCenterChunkY = (int)MathF.Floor(centerPos.Y / 16.0f);
            _streamingCenterChunkZ = (int)MathF.Floor(centerPos.Z / 16.0f);
            _voxelPresentation?.SetStreamingCenter(new ChunkCoord(_streamingCenterChunkX, _streamingCenterChunkY, _streamingCenterChunkZ));
            var activeCamPos = GetViewport()?.GetCamera3D()?.GlobalPosition ?? centerPos;
            _horizonSkirtRenderer?.UpdateCenter(activeCamPos);
        }
    }

    /// <summary>Updates the floating in-world waypoint beacons.</summary>
    private void UpdateWaypointBeacons(double delta)
    {
        // Floating In-World 3D Waypoint Beacons Update
        if (_cameraController != null && _beaconManager != null)
        {
            _beaconManager.UpdateBeacons(_cameraController.HeroPosition, (float)delta);
        }
    }

    /// <summary>Syncs the Detonate presenter and plays the first fluid splash event.</summary>
    private void ProcessDetonateSync()
    {
        // Sync Hybrid Detonate x Teardown Presenter + CoW Damaged Terrain Bricks (read-only Model-View bridge)
        _detonatePresenter?.SyncFromEngine(_detonateEngine);
        _detonatePresenter?.SyncDamagedTerrainBricks(_microBrickPool);
        Span<FluidSplashEvent> splashEvents = stackalloc FluidSplashEvent[8];
        int splashCount = _detonateEngine.DrainFluidSplashEvents(splashEvents);
        if (splashCount > 0)
        {
            TriggerFluidSplash(splashEvents[0].Position, splashEvents[0].IsMagma);
        }
    }

    /// <summary>Unloads retired chunk meshes and applies the remeshed chunks from the worker thread.</summary>
    private void ProcessChunkMeshHandoff()
    {
        if (!_macroTreeExitingHooked)
        {
            _macroTreeExitingHooked = true;
            TreeExiting += DisposeOverworldMacroChunks;
        }

        while (_retiredChunkMeshes.TryDequeue(out var unloadCoord))
        {
            _voxelPresentation.UnloadChunkMesh(unloadCoord);
            _knownPresentationNodes.Remove(unloadCoord);
            RetireChunkFromMacroSystem(unloadCoord);
            OnFoveaChunkUnloaded(unloadCoord);
            int colX = (unloadCoord.X * VoxelChunk.SizeX) + 8;
            int colZ = (unloadCoord.Z * VoxelChunk.SizeZ) + 8;
            if (_stratigraphy != null && unloadCoord.Y == (_stratigraphy.GetSurfaceElevation(colX, colZ) >> 4))
            {
                _microVoxelForestPresenter?.QueueChunkUnload(unloadCoord.X, unloadCoord.Z);
            }
        }

        if (IsRadialHollowEarthActive)
        {
            ProcessChunkMeshHandoffUnbatched();
            UpdateMacroChunkVisibility();
            return;
        }

        HandleMesherSwitchResetIfNeeded();
        EnsureStartupPresentationNodesScanned();

        // Lossless Chunk Mesh Handoff: Drain all remeshed chunk meshes from the 60Hz worker thread.
        // Guarantees zero dropped chunks, zero missing terrain holes, and immediate appearance of placed blocks!
        _meshHandoffBatch.Clear();
        _meshHandoffCoordIndex.Clear();
        while (_completedChunkMeshes.TryDequeue(out var meshData))
        {
            if (meshData.VertexCount == 0 && meshData.FluidVertexCount == 0 && !_voxelPresentation.HasChunkNode(meshData.Coord) && !_chunkToMacro.ContainsKey(meshData.Coord))
            {
                meshData.ReturnToPool();
                continue;
            }

            if (meshData.TriangleCount > 0 || _foveaChunkTriangles.ContainsKey(meshData.Coord))
            {
                TrackFoveaChunkMesh(meshData);
            }

            if (_meshHandoffCoordIndex.TryGetValue(meshData.Coord, out int existingIdx))
            {
                _meshHandoffBatch[existingIdx].ReturnToPool();
                _meshHandoffBatch[existingIdx] = meshData;
            }
            else
            {
                _meshHandoffCoordIndex[meshData.Coord] = _meshHandoffBatch.Count;
                _meshHandoffBatch.Add(meshData);
            }
        }

        _nearMeshHandoffBatch.Clear();
        for (int i = 0; i < _meshHandoffBatch.Count; i++)
        {
            ChunkMeshData meshData = _meshHandoffBatch[i];
            ChunkCoord coord = meshData.Coord;
            _macroCaptureRequested.Remove(coord);

            bool hasGeometry = meshData.VertexCount > 0 || meshData.FluidVertexCount > 0;
            if (hasGeometry)
            {
                if (_cachedChunkMeshes.TryGetValue(coord, out var existingCached))
                {
                    if (!_macroMergeInFlight)
                    {
                        // Safe to update in-place when no background merge worker is reading CachedChunkMesh arrays.
                        existingCached.CopyFrom(meshData);
                    }
                    else
                    {
                        CachedChunkMesh cached = RentCachedChunkMesh(meshData.VertexCount);
                        cached.CopyFrom(meshData);
                        _retiredCachedChunksPendingRecycle.Add(existingCached);
                        _cachedChunkMeshes[coord] = cached;
                    }
                }
                else
                {
                    CachedChunkMesh cached = RentCachedChunkMesh(meshData.VertexCount);
                    cached.CopyFrom(meshData);
                    _cachedChunkMeshes[coord] = cached;
                }
            }
            else if (_cachedChunkMeshes.Remove(coord, out var oldCached))
            {
                _retiredCachedChunksPendingRecycle.Add(oldCached);
            }

            if (IsNearChunk(coord))
            {
                _nearMeshHandoffBatch.Add(meshData);
            }
            else
            {
                if (hasGeometry)
                {
                    AssignChunkToMacro(coord);
                }
                else
                {
                    RemoveChunkFromMacro(coord);
                    if (_voxelPresentation.HasChunkNode(coord))
                    {
                        _voxelPresentation.UnloadChunkMesh(coord);
                    }
                    _knownPresentationNodes.Remove(coord);
                }
                meshData.ReturnToPool();
            }
        }

        _meshHandoffBatch.Clear();
        _meshHandoffCoordIndex.Clear();

        if (_nearMeshHandoffBatch.Count > 0)
        {
            if (_nearMeshHandoffBatch.Count <= 8)
            {
                for (int i = 0; i < _nearMeshHandoffBatch.Count; i++)
                {
                    ChunkCoord c = _nearMeshHandoffBatch[i].Coord;
                    bool hasGeom = _nearMeshHandoffBatch[i].VertexCount > 0 || _nearMeshHandoffBatch[i].FluidVertexCount > 0;
                    _voxelPresentation.ApplyChunkMesh(_nearMeshHandoffBatch[i]);
                    if (hasGeom) _knownPresentationNodes.Add(c);
                    else _knownPresentationNodes.Remove(c);
                    RemoveChunkFromMacro(c);
                }
            }
            else
            {
                for (int i = 0; i < _nearMeshHandoffBatch.Count; i++)
                {
                    ChunkCoord c = _nearMeshHandoffBatch[i].Coord;
                    bool hasGeom = _nearMeshHandoffBatch[i].VertexCount > 0 || _nearMeshHandoffBatch[i].FluidVertexCount > 0;
                    _voxelPresentation.EnqueueMeshUpload(_nearMeshHandoffBatch[i]);
                    if (hasGeom) _knownPresentationNodes.Add(c);
                    else _knownPresentationNodes.Remove(c);
                }
                _voxelPresentation.ProcessQueuedMeshUploads();
                for (int i = 0; i < _nearMeshHandoffBatch.Count; i++)
                {
                    ChunkCoord c = _nearMeshHandoffBatch[i].Coord;
                    if (_chunkToMacro.ContainsKey(c) && _voxelPresentation.HasChunkNode(c))
                    {
                        RemoveChunkFromMacro(c);
                    }
                }
            }
            _nearMeshHandoffBatch.Clear();
        }

        SyncMacroChunkTransitionsOnCenterMove();
        PumpNearPromotions();
        PumpMacroChunkMergePipeline();
        UpdateMacroChunkVisibility();
        UpdateMacroChunkShadowCulling();
    }

    private void ProcessChunkMeshHandoffUnbatched()
    {
        _meshHandoffBatch.Clear();
        _meshHandoffCoordIndex.Clear();
        while (_completedChunkMeshes.TryDequeue(out var meshData))
        {
            if (meshData.VertexCount == 0 && meshData.FluidVertexCount == 0 && !_voxelPresentation.HasChunkNode(meshData.Coord))
            {
                meshData.ReturnToPool();
                continue;
            }
            if (meshData.TriangleCount > 0 || _foveaChunkTriangles.ContainsKey(meshData.Coord))
            {
                TrackFoveaChunkMesh(meshData);
            }
            if (_meshHandoffCoordIndex.TryGetValue(meshData.Coord, out int existingIdx))
            {
                _meshHandoffBatch[existingIdx].ReturnToPool();
                _meshHandoffBatch[existingIdx] = meshData;
            }
            else
            {
                _meshHandoffCoordIndex[meshData.Coord] = _meshHandoffBatch.Count;
                _meshHandoffBatch.Add(meshData);
            }
        }
        if (_meshHandoffBatch.Count > 0)
        {
            if (_meshHandoffBatch.Count <= 8)
            {
                for (int i = 0; i < _meshHandoffBatch.Count; i++)
                {
                    _voxelPresentation.ApplyChunkMesh(_meshHandoffBatch[i]);
                }
            }
            else
            {
                for (int i = 0; i < _meshHandoffBatch.Count; i++)
                {
                    _voxelPresentation.EnqueueMeshUpload(_meshHandoffBatch[i]);
                }
                _voxelPresentation.ProcessQueuedMeshUploads();
            }
            _meshHandoffBatch.Clear();
            _meshHandoffCoordIndex.Clear();
        }
    }

    private void HandleMesherSwitchResetIfNeeded()
    {
        if (_lastMacroMesherRef == null)
        {
            _lastMacroMesherRef = _mesher;
            return;
        }
        if (ReferenceEquals(_mesher, _lastMacroMesherRef))
        {
            return;
        }

        _lastMacroMesherRef = _mesher;
        _macroStartupScanned = false;
        _macroCaptureRequested.Clear();
        _promoteToNearQueue.Clear();
        _promoteToNearSet.Clear();

        foreach (var kvp in _cachedChunkMeshes)
        {
            _retiredCachedChunksPendingRecycle.Add(kvp.Value);
        }
        _cachedChunkMeshes.Clear();
        _chunkToMacro.Clear();
        _dirtyMacroList.Clear();

        foreach (var state in _macroChunks.Values)
        {
            RecycleMacroChunkRids(state);
            state.Reset(default);
            _macroChunkStatePool.Push(state);
        }
        _macroChunks.Clear();
    }

    private void EnsureStartupPresentationNodesScanned()
    {
        if (_macroStartupScanned || _voxelPresentation == null)
        {
            return;
        }

        _macroStartupScanned = true;
        _macroLastCenterX = _streamingCenterChunkX;
        _macroLastCenterZ = _streamingCenterChunkZ;

        bool requestedRemesh = false;
        int childCount = _voxelPresentation.GetChildCount();
        for (int i = 0; i < childCount; i++)
        {
            if (_voxelPresentation.GetChild(i) is not VoxelChunkNode cn) continue;
            ChunkCoord coord = cn.Coord;
            if (!_voxelPresentation.HasChunkNode(coord)) continue;

            _knownPresentationNodes.Add(coord);
            if (!IsNearChunk(coord))
            {
                if (_cachedChunkMeshes.ContainsKey(coord))
                {
                    AssignChunkToMacro(coord);
                }
                else if (_macroCaptureRequested.Add(coord))
                {
                    _voxelWorld?.MarkChunkDirty(coord);
                    requestedRemesh = true;
                }
            }
        }
        if (requestedRemesh)
        {
            RequestRemesh(RemeshWriter.ChunkStreaming);
        }
    }
}
