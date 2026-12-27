using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60Hz simulation worker bridge for M4B (<c>REQ-PRT-08</c> &amp; <c>REQ-PRT-09</c>):
/// <list type="bullet">
/// <item>REQ-PRT-08: <see cref="PrimordialDragonAndEcologyEngine"/> (<c>PrimordialDragon</c> / <c>FalseSun</c> / <c>ManaGrazer</c> / Predator ecology).</item>
/// <item>REQ-PRT-09: <see cref="HollowEarthDimensionEngine"/> Option A flat-grid <c>+Y</c> up voxel dimension
/// (<see cref="AabbVoxelCollider"/>, 0-7 <c>DfPressurizedHydrologyEngine</c>, <c>DfStructuralIntegrityScanner</c>)
/// paired with the overhead inverted <c>AntipodalSky</c> projection.</item>
/// </list>
/// Uses lock-free <see cref="DoubleBufferedSnapshot{T}"/>, pre-allocated buffers (0-byte steady-state GC),
/// and strict Godot CW <c>CullModeEnum.Back</c> procedural geometry (zero BoxMesh/SphereMesh).
/// </summary>
public partial class MainWorld
{
    private enum HollowDimRequestKind : byte
    {
        ToggleHud = 0,
        EnterDimension = 1,
        ExitDimension = 2,
        SuppressFalseSun = 3,
        AdvanceFalseSun = 4,
        InjectWater = 5,
        MineSample = 6,
        StrikeNearestPredator = 7,
        MovePlayer = 8,
        JumpPlayer = 9
    }

    private readonly record struct HollowDimRequest(
        HollowDimRequestKind Kind,
        float FloatA = 0.0f,
        float FloatB = 0.0f,
        int IntA = 0,
        int IntB = 0,
        int IntC = 0);

    private sealed class HollowEarthDimSnapshotFrame
    {
        public PrimordialDragonAndEcologySnapshot DragonAndEcology;
        public HollowEarthDimensionSnapshot Dimension;
        public readonly HollowEarthEcologyEntity[] Entities =
            new HollowEarthEcologyEntity[PrimordialDragonAndEcologyEngine.MaxEcologyEntities];
        public readonly AntipodalSkyCell[] AntipodalGrid =
            new AntipodalSkyCell[HollowEarthDimensionEngine.AntipodalCellCount];
        public int EntityCount;
        public bool HudVisible;
        public bool Initialized;
    }

    private static readonly GVector3 HollowDimPresentationAnchorOffset = new(144.0f, 4.0f, 0.0f);

    // Pure C# Core engines + worker scratch state
    private readonly PrimordialDragonAndEcologyEngine _primordialDragonEngine = new();
    private readonly HollowEarthDimensionEngine _hollowDimensionEngine = new();
    private readonly ConcurrentQueue<HollowDimRequest> _pendingHollowDimRequests = new();
    private readonly object _hollowDimMeshLock = new();

    private readonly HollowEarthDimSnapshotFrame[] _hollowDimSnapshotBuffers =
    {
        new HollowEarthDimSnapshotFrame(),
        new HollowEarthDimSnapshotFrame()
    };
    private DoubleBufferedSnapshot<HollowEarthDimSnapshotFrame>? _hollowDimSnapshotBuffer;
    private int _hollowDimSnapshotBufIdx;
    private bool _hollowDimInitialized;
    private bool _hollowDimMeshDirty;
    private bool _hollowDimHudVisible;
    private float _hollowDimQueuedMoveX;
    private float _hollowDimQueuedMoveZ;
    private uint _hollowDimQueuedMoveTicks;
    private bool _hollowDimQueuedJump;
    private volatile bool _hollowDimPendingHeroEnter;
    private volatile bool _hollowDimPendingHeroExit;
    private SVector3 _hollowDimPendingEnterLocalPos;
    private SVector3 _hollowDimPendingReturnWorldPos;
    private SVector3 _hollowDimSyncedHeroLocalPos;
    private SVector3 _hollowDimSyncedHeroLocalVel;
    private SVector3 _hollowDimLastAimDir = new(0.0f, -0.35f, -1.0f);
    private volatile byte _hollowDimHeroInBounds;

    // Pre-allocated worker->main chunk mesh handoff buffers
    private readonly ChunkMeshDataPool _hollowDimMeshPool = new(maxCapacity: 128);
    private readonly List<ChunkMeshData> _hollowDimDirtyMeshesScratch = new(32);
    private readonly Dictionary<ChunkCoord, ChunkMeshData> _hollowDimPendingByCoord = new(32);
    private readonly List<ChunkCoord> _hollowDimUploadKeysScratch = new(32);

    // Main-thread Godot procedural nodes & RenderingServer RIDs (zero BoxMesh/SphereMesh)
    private Node3D? _hollowDimRoot;
    private readonly Dictionary<ChunkCoord, (MeshInstance3D Instance, Rid MeshRid)> _hollowDimChunkRids = new(32);
    private readonly global::Godot.Collections.Array _hollowDimChunkArrays = CreateHollowDimArrayBuffer();
    private StandardMaterial3D? _hollowDimTerrainFallbackMat;

    private MeshInstance3D? _falseSunEggMesh;
    private MeshInstance3D? _falseSunCoronaMesh;
    private StandardMaterial3D? _falseSunEggMat;
    private StandardMaterial3D? _falseSunCoronaMat;
    private OmniLight3D? _falseSunLight;

    private MeshInstance3D? _antipodalSkyCanopyMesh;
    private ArrayMesh? _antipodalSkyArrayMesh;
    private StandardMaterial3D? _antipodalSkyMat;
    private readonly GVector3[] _antipodalVerts = new GVector3[HollowEarthDimensionEngine.AntipodalCellCount];
    private readonly GVector3[] _antipodalNormals = new GVector3[HollowEarthDimensionEngine.AntipodalCellCount];
    private readonly GColor[] _antipodalColors = new GColor[HollowEarthDimensionEngine.AntipodalCellCount];
    private readonly int[] _antipodalIndices = BuildAntipodalGridIndices(HollowEarthDimensionEngine.AntipodalGridResolution);
    private readonly global::Godot.Collections.Array _antipodalMeshArrays = CreateHollowDimArrayBuffer();
    private ulong _lastAntipodalUploadTick = ulong.MaxValue;

    private MultiMeshInstance3D? _manaGrazerMultiMeshInst;
    private MultiMesh? _manaGrazerMultiMesh;
    private MultiMeshInstance3D? _hollowPredatorMultiMeshInst;
    private MultiMesh? _hollowPredatorMultiMesh;
    private MeshInstance3D? _hollowDimPlayerRigMesh;

    private CanvasLayer? _hollowDimCanvas;
    private PanelContainer? _hollowDimPanel;
    private Label? _hollowDimHeaderLabel;
    private Label? _hollowDimDragonLabel;
    private Label? _hollowDimEcologyLabel;
    private Label? _hollowDimSpaceLabel;
    private ulong _lastHollowHudRefreshTick;

    private static global::Godot.Collections.Array CreateHollowDimArrayBuffer()
    {
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        return arr;
    }

    /// <summary>
    /// Startup hook: initializes <see cref="HollowEarthDimensionEngine"/> (Option A flat-grid voxel dimension +
    /// inverted <c>AntipodalSky</c>) and <see cref="PrimordialDragonAndEcologyEngine"/> (<c>PrimordialDragon</c>
    /// <c>FalseSun</c> egg + <c>ManaGrazer</c>/Predator ecology), and publishes the initial snapshot.
    /// </summary>
    public void InitHollowEarthDimension()
    {
        ulong seed = _config.Seed != 0 ? _config.Seed : HollowEarthSeedMirror.CanonicalTestSeed;

        var dimConfig = new HollowEarthDimensionConfig(seed: seed);
        _hollowDimensionEngine.Reset(in dimConfig);

        var dragonConfig = new PrimordialDragonConfig(
            seed: seed,
            falseSunCenter: new SVector3(0.0f, dimConfig.FalseSunHeightMeters, 0.0f));
        _primordialDragonEngine.Reset(in dragonConfig, initialMetamorphosis01: 0.28f);

        lock (_hollowDimMeshLock)
        {
            foreach (var kv in _hollowDimPendingByCoord)
            {
                kv.Value.ReturnToPool();
            }
            _hollowDimPendingByCoord.Clear();
            _hollowDimMeshDirty = true;
        }

        _hollowDimSnapshotBuffer ??= new DoubleBufferedSnapshot<HollowEarthDimSnapshotFrame>(_hollowDimSnapshotBuffers[0]);
        PublishHollowDimSnapshot(0UL);
        _hollowDimInitialized = true;
    }

    /// <summary>
    /// 60Hz simulation worker hook: drains commands, steps the <see cref="PrimordialDragonAndEcologyEngine"/>
    /// (<c>FalseSun</c> metamorphosis &amp; <c>ManaGrazer</c>/Predator rapid evolution), steps the separate
    /// flat-grid <see cref="HollowEarthDimensionEngine"/> (<c>AabbVoxelCollider</c>, 0-7 pressurized fluids,
    /// <c>DfStructuralIntegrityScanner</c>, and <c>AntipodalSky</c>), remeshes dirty dimension chunks,
    /// and publishes the lock-free snapshot. Zero steady-state heap allocations.
    /// </summary>
    public void StepHollowEarthDimension(ulong microTick)
    {
        if (!_hollowDimInitialized)
        {
            InitHollowEarthDimension();
        }

        DrainHollowDimRequests();

        SVector2 moveDir = SVector2.Zero;
        float moveSpeed = KinematicInput.DefaultMoveSpeed;
        bool jump = _hollowDimQueuedJump;
        _hollowDimQueuedJump = false;

        if (_hollowDimQueuedMoveTicks > 0U)
        {
            moveDir = new SVector2(_hollowDimQueuedMoveX, _hollowDimQueuedMoveZ);
            _hollowDimQueuedMoveTicks--;
        }
        else if (_hollowDimHeroInBounds != 0)
        {
            SVector3 synced = _hollowDimSyncedHeroLocalPos;
            SVector3 delta = synced - _hollowDimensionEngine.PlayerBody.Position;
            float horizDistSq = (delta.X * delta.X) + (delta.Z * delta.Z);
            if (horizDistSq > 0.0004f)
            {
                float horizDist = MathF.Sqrt(horizDistSq);
                moveDir = new SVector2(delta.X / horizDist, delta.Z / horizDist);
                moveSpeed = MathF.Min(16.0f, horizDist / AabbVoxelCollider.Dt);
            }
            if (delta.Y > 0.45f) jump = true;
        }

        var dimInput = new KinematicInput(
            moveDirection: moveDir,
            jump: jump,
            dive: false,
            moveSpeed: moveSpeed,
            jumpVelocity: KinematicInput.DefaultJumpVelocity,
            gravity: _hollowDimensionEngine.Config.GravityMetersPerSec2);

        _primordialDragonEngine.StepMicroTick(microTick, _hollowDimensionEngine);
        _hollowDimensionEngine.StepMicroTick(microTick, in dimInput, in _primordialDragonEngine.FalseSunEgg);

        // Remesh dirty HollowEarthDimension chunks into pool for main-thread upload
        if (_hollowDimMeshDirty || (microTick % 15UL) == 0UL)
        {
            _hollowDimDirtyMeshesScratch.Clear();
            int remeshed = _hollowDimensionEngine.DimensionWorld.RemeshDirty(
                _hollowDimensionEngine.Mesher,
                _hollowDimDirtyMeshesScratch,
                fogOfWar: null,
                streamer: null,
                meshPool: _hollowDimMeshPool);

            if (remeshed > 0)
            {
                lock (_hollowDimMeshLock)
                {
                    for (int i = 0; i < _hollowDimDirtyMeshesScratch.Count; i++)
                    {
                        ChunkMeshData mesh = _hollowDimDirtyMeshesScratch[i];
                        if (_hollowDimPendingByCoord.TryGetValue(mesh.Coord, out ChunkMeshData? oldMesh))
                        {
                            oldMesh.ReturnToPool();
                        }
                        _hollowDimPendingByCoord[mesh.Coord] = mesh;
                    }
                }
            }
            _hollowDimDirtyMeshesScratch.Clear();
            _hollowDimMeshDirty = false;
        }

        PublishHollowDimSnapshot(microTick);
    }

    /// <summary>
    /// Godot main-thread hook (_Process): updates the procedural <c>HollowEarthDimension</c> voxel chunks,
    /// inverted <c>AntipodalSky</c> canopy overhead, central <c>PrimordialDragon</c> <c>FalseSun</c> egg +
    /// corona light, <c>ManaGrazer</c>/Predator ecology MultiMeshes, and diegetic HUD.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void RenderHollowEarthDimension()
    {
        if (!_hollowDimInitialized || _hollowDimSnapshotBuffer == null) return;
        HollowEarthDimSnapshotFrame snap = _hollowDimSnapshotBuffer.Current;
        if (!snap.Initialized) return;

        EnsureHollowDimVisualNodes();
        if (_hollowDimRoot != null)
        {
            _hollowDimRoot.Position = new GVector3(
                _shelterCenterPos.X + HollowDimPresentationAnchorOffset.X,
                _shelterCenterPos.Y + HollowDimPresentationAnchorOffset.Y,
                _shelterCenterPos.Z + HollowDimPresentationAnchorOffset.Z);
        }

        DrainPendingHollowDimChunkUploads();
        UpdateFalseSunEggVisuals(in snap.DragonAndEcology.FalseSunEgg);
        UpdateAntipodalSkyCanopyMesh(snap);
        UpdateHollowEcologyMultiMeshes(snap);
        UpdateHollowPlayerRig(in snap.Dimension);
        UpdateHollowDimHud(snap);
    }

    /// <summary>
    /// Command Chat router for <c>/hollow</c> (<c>/hollowearth</c>, <c>/falsesun</c>) directives.
    /// </summary>
    public bool TryHandleHollowEarthDimensionCommand(string verb, string[] parts)
    {
        if (verb != "/hollow" && verb != "/hollowearth" && verb != "/falsesun")
        {
            return false;
        }

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "enter":
                _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.EnterDimension));
                _commandChat?.AddLogMessage("[color=#ffb74d]🐉 HollowEarthDimension:[/color] Entering Option A flat-grid Hollow Earth (+Y up, AntipodalSky active).");
                return true;

            case "exit":
                _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.ExitDimension));
                _commandChat?.AddLogMessage("[color=#90caf9]🌍 HollowEarthDimension:[/color] Returning to Overworld surface coordinates.");
                return true;

            case "suppress":
            case "cool":
            {
                float strength = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float s)
                    ? s
                    : 0.12f;
                _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.SuppressFalseSun, FloatA: strength));
                _commandChat?.AddLogMessage($"[color=#4fc3f7]❄ PrimordialDragon:[/color] Applying False Sun stasis seal (-{strength:P0} metamorphosis).");
                return true;
            }

            case "advance":
            case "flare":
            {
                float delta = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float d)
                    ? d
                    : 0.15f;
                _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.AdvanceFalseSun, FloatA: delta));
                _commandChat?.AddLogMessage($"[color=#ff7043]🔥 FalseSun:[/color] Advancing Primordial Dragon egg metamorphosis (+{delta:P0}).");
                return true;
            }

            case "water":
            {
                int wx = parts.Length >= 3 && int.TryParse(parts[2], out int x) ? x : 0;
                int wy = parts.Length >= 4 && int.TryParse(parts[3], out int y) ? y : 18;
                int wz = parts.Length >= 5 && int.TryParse(parts[4], out int z) ? z : 0;
                _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.InjectWater, IntA: wx, IntB: wy, IntC: wz));
                _commandChat?.AddLogMessage($"[color=#29b6f6]💧 HollowEarthDimension:[/color] Injecting 0-7 pressurized water at ({wx},{wy},{wz}).");
                return true;
            }

            case "mine":
            {
                if (parts.Length >= 5 &&
                    int.TryParse(parts[2], out int x) &&
                    int.TryParse(parts[3], out int y) &&
                    int.TryParse(parts[4], out int z))
                {
                    _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.MineSample, IntA: x, IntB: y, IntC: z));
                    _commandChat?.AddLogMessage($"[color=#ffd54f]⛏ HollowEarthDimension:[/color] Kinetic strike & DfStructuralIntegrityScanner check at ({x},{y},{z}).");
                }
                else
                {
                    if (_cameraController != null)
                    {
                        _hollowDimLastAimDir = _cameraController.LookDirection;
                    }
                    _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.MineSample, IntA: int.MinValue));
                    _commandChat?.AddLogMessage("[color=#ffd54f]⛏ HollowEarthDimension:[/color] Raycasting DimensionWorld along gaze for kinetic strike.");
                }
                return true;
            }

            case "strike":
                _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.StrikeNearestPredator, FloatA: 45.0f));
                _commandChat?.AddLogMessage("[color=#ef5350]⚔ Ecology:[/color] Striking nearest Hollow Earth Predator.");
                return true;

            case "move":
            {
                float mx = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ? x : 1.0f;
                float mz = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) ? z : 0.0f;
                _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.MovePlayer, FloatA: mx, FloatB: mz));
                return true;
            }

            case "jump":
                _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.JumpPlayer));
                return true;

            case "hud":
                _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.ToggleHud));
                return true;

            case "status":
            default:
                LogHollowDimStatus();
                return true;
        }
    }

    private void DrainHollowDimRequests()
    {
        while (_pendingHollowDimRequests.TryDequeue(out HollowDimRequest req))
        {
            switch (req.Kind)
            {
                case HollowDimRequestKind.ToggleHud:
                    _hollowDimHudVisible = !_hollowDimHudVisible;
                    break;

                case HollowDimRequestKind.EnterDimension:
                {
                    SVector3 heroPos;
                    lock (_heroInputLock)
                    {
                        heroPos = _heroKinematicBody.Position;
                    }
                    _hollowDimensionEngine.EnterDimension(heroPos);
                    _hollowDimPendingEnterLocalPos = _hollowDimensionEngine.PlayerBody.Position;
                    _hollowDimPendingHeroExit = false;
                    _hollowDimPendingHeroEnter = true;
                    _hollowDimHudVisible = true;
                    _hollowDimMeshDirty = true;
                    break;
                }

                case HollowDimRequestKind.ExitDimension:
                    _hollowDimensionEngine.ExitDimension(out SVector3 returnPos);
                    _hollowDimPendingReturnWorldPos = returnPos;
                    _hollowDimPendingHeroEnter = false;
                    _hollowDimPendingHeroExit = true;
                    _hollowDimHeroInBounds = 0;
                    break;

                case HollowDimRequestKind.SuppressFalseSun:
                    _primordialDragonEngine.SuppressMetamorphosis(req.FloatA);
                    break;

                case HollowDimRequestKind.AdvanceFalseSun:
                    _primordialDragonEngine.AdjustMetamorphosis(req.FloatA);
                    break;

                case HollowDimRequestKind.InjectWater:
                    _hollowDimensionEngine.InjectWater(req.IntA, req.IntB, req.IntC, depth: 7);
                    _hollowDimMeshDirty = true;
                    break;

                case HollowDimRequestKind.MineSample:
                {
                    int tx = req.IntA;
                    int ty = req.IntB;
                    int tz = req.IntC;
                    if (tx == int.MinValue)
                    {
                        SVector3 eyeOrigin = (_hollowDimHeroInBounds != 0 ? _hollowDimSyncedHeroLocalPos : _hollowDimensionEngine.PlayerBody.Position)
                            + new SVector3(0.0f, 1.55f, 0.0f);
                        if (!VoxelRaycast.Cast(_hollowDimensionEngine.DimensionWorld, eyeOrigin, _hollowDimLastAimDir, 8.0f, out var hit))
                        {
                            break;
                        }
                        tx = hit.VoxelX;
                        ty = hit.VoxelY;
                        tz = hit.VoxelZ;
                    }
                    if (_hollowDimensionEngine.TryMineVoxel(tx, ty, tz, StrikerGeometry.CreatePickaxe(), out _))
                    {
                        _hollowDimMeshDirty = true;
                    }
                    break;
                }

                case HollowDimRequestKind.StrikeNearestPredator:
                    StrikeNearestPredatorInEcology(req.FloatA);
                    break;

                case HollowDimRequestKind.MovePlayer:
                    _hollowDimQueuedMoveX = req.FloatA;
                    _hollowDimQueuedMoveZ = req.FloatB;
                    _hollowDimQueuedMoveTicks = 30U;
                    break;

                case HollowDimRequestKind.JumpPlayer:
                    _hollowDimQueuedJump = true;
                    break;
            }
        }
    }

    private void StrikeNearestPredatorInEcology(float damage)
    {
        SVector3 playerPos = _hollowDimensionEngine.PlayerBody.Position;
        ReadOnlySpan<HollowEarthEcologyEntity> entities = _primordialDragonEngine.Entities;
        float bestDistSq = float.PositiveInfinity;
        int bestIdx = -1;

        for (int i = 0; i < entities.Length; i++)
        {
            if (entities[i].Alive == 0 || entities[i].Role != HollowEarthEcologyRole.Predator) continue;
            float dSq = SVector3.DistanceSquared(playerPos, entities[i].Position);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        if (bestIdx >= 0)
        {
            SVector3 push = entities[bestIdx].Position - playerPos;
            push.Y = 0.0f;
            if (push.LengthSquared() > 1e-4f) push = SVector3.Normalize(push) * 320.0f;
            _primordialDragonEngine.TryStrikeEntity(bestIdx, damage, push, out _);
        }
    }

    private void PublishHollowDimSnapshot(ulong microTick)
    {
        _hollowDimSnapshotBufIdx ^= 1;
        HollowEarthDimSnapshotFrame frame = _hollowDimSnapshotBuffers[_hollowDimSnapshotBufIdx];
        _primordialDragonEngine.CopySnapshotTo(ref frame.DragonAndEcology);
        _hollowDimensionEngine.CopySnapshotTo(ref frame.Dimension, microTick);
        frame.EntityCount = _primordialDragonEngine.CopyEntities(frame.Entities);
        _hollowDimensionEngine.AntipodalSkyGrid.CopyTo(frame.AntipodalGrid);
        frame.HudVisible = _hollowDimHudVisible;
        frame.Initialized = true;
        _hollowDimSnapshotBuffer?.Publish(frame);
    }

    private void EnsureHollowDimVisualNodes()
    {
        if (_hollowDimRoot != null && IsInstanceValid(_hollowDimRoot)) return;

        _hollowDimRoot = new Node3D
        {
            Name = "HollowEarthDimensionRoot",
            Position = new GVector3(
                _shelterCenterPos.X + HollowDimPresentationAnchorOffset.X,
                _shelterCenterPos.Y + HollowDimPresentationAnchorOffset.Y,
                _shelterCenterPos.Z + HollowDimPresentationAnchorOffset.Z)
        };
        AddChild(_hollowDimRoot);

        _hollowDimTerrainFallbackMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.85f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        // Central Primordial Dragon "False Sun" egg mesh (procedural CW ovoid, zero SphereMesh)
        _falseSunEggMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new GColor(1.0f, 0.72f, 0.25f, 1.0f),
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.58f, 0.16f),
            EmissionEnergyMultiplier = 3.2f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _falseSunEggMesh = new MeshInstance3D
        {
            Name = "PrimordialDragonFalseSunEgg",
            Mesh = BuildProceduralDragonEggCwMesh(1.0f, 1.38f, 16, 12),
            MaterialOverride = _falseSunEggMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _falseSunLight = new OmniLight3D
        {
            Name = "PrimordialDragonFalseSunLight",
            LightColor = new GColor(1.0f, 0.76f, 0.34f),
            LightEnergy = 4.5f,
            OmniRange = 140.0f
        };
        _falseSunEggMesh.AddChild(_falseSunLight);
        _hollowDimRoot.AddChild(_falseSunEggMesh);

        _falseSunCoronaMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new GColor(1.0f, 0.42f, 0.12f, 0.85f),
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.42f, 0.12f),
            EmissionEnergyMultiplier = 2.5f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _falseSunCoronaMesh = new MeshInstance3D
        {
            Name = "FalseSunCoronaRing",
            Mesh = BuildHollowProceduralTorusCwMesh(1.55f, 0.14f, 24, 8),
            MaterialOverride = _falseSunCoronaMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _hollowDimRoot.AddChild(_falseSunCoronaMesh);

        // Inverted AntipodalSky interior terrain canopy overhead
        _antipodalSkyMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _antipodalSkyArrayMesh = new ArrayMesh();
        _antipodalSkyCanopyMesh = new MeshInstance3D
        {
            Name = "AntipodalSkyCanopy",
            Mesh = _antipodalSkyArrayMesh,
            MaterialOverride = _antipodalSkyMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _hollowDimRoot.AddChild(_antipodalSkyCanopyMesh);

        // ManaGrazer & Predator ecology MultiMeshes (procedural CW faceted creatures)
        var ecoMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.55f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _manaGrazerMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = PrimordialDragonAndEcologyEngine.MaxEcologyEntities,
            VisibleInstanceCount = 0,
            Mesh = BuildHollowProceduralCrystalCwMesh(0.45f, 0.68f, 6)
        };
        _manaGrazerMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "HollowManaGrazers",
            Multimesh = _manaGrazerMultiMesh,
            MaterialOverride = ecoMat
        };
        _hollowDimRoot.AddChild(_manaGrazerMultiMeshInst);

        _hollowPredatorMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = PrimordialDragonAndEcologyEngine.MaxEcologyEntities,
            VisibleInstanceCount = 0,
            Mesh = BuildHollowProceduralCrystalCwMesh(0.58f, 0.96f, 4)
        };
        _hollowPredatorMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "HollowPredators",
            Multimesh = _hollowPredatorMultiMesh,
            MaterialOverride = ecoMat
        };
        _hollowDimRoot.AddChild(_hollowPredatorMultiMeshInst);

        var playerMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new GColor(0.38f, 0.96f, 1.0f, 1.0f),
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _hollowDimPlayerRigMesh = new MeshInstance3D
        {
            Name = "HollowDimensionExplorerRig",
            Mesh = BuildHollowProceduralCrystalCwMesh(0.32f, 0.88f, 6),
            MaterialOverride = playerMat
        };
        _hollowDimRoot.AddChild(_hollowDimPlayerRigMesh);
    }

    private void DrainPendingHollowDimChunkUploads()
    {
        if (_hollowDimRoot == null || !IsInstanceValid(_hollowDimRoot)) return;

        lock (_hollowDimMeshLock)
        {
            if (_hollowDimPendingByCoord.Count == 0) return;
            _hollowDimUploadKeysScratch.Clear();
            foreach (ChunkCoord coord in _hollowDimPendingByCoord.Keys)
            {
                _hollowDimUploadKeysScratch.Add(coord);
            }

            for (int i = 0; i < _hollowDimUploadKeysScratch.Count; i++)
            {
                ChunkCoord coord = _hollowDimUploadKeysScratch[i];
                if (_hollowDimPendingByCoord.Remove(coord, out ChunkMeshData? mesh))
                {
                    UploadHollowDimChunkMesh(coord, mesh);
                    mesh.ReturnToPool();
                }
            }
            _hollowDimUploadKeysScratch.Clear();
        }
    }

    private void UploadHollowDimChunkMesh(ChunkCoord coord, ChunkMeshData chunkMesh)
    {
        if (_hollowDimRoot == null || !IsInstanceValid(_hollowDimRoot)) return;

        if (!_hollowDimChunkRids.TryGetValue(coord, out var entry) || !IsInstanceValid(entry.Instance))
        {
            var inst = new MeshInstance3D
            {
                Name = $"HollowDimChunk_{coord.X}_{coord.Y}_{coord.Z}",
                Position = new GVector3(
                    coord.X * VoxelChunk.SizeX,
                    coord.Y * VoxelChunk.SizeY,
                    coord.Z * VoxelChunk.SizeZ)
            };
            _hollowDimRoot.AddChild(inst);
            entry = (inst, RenderingServer.MeshCreate());
            _hollowDimChunkRids[coord] = entry;
        }

        if (chunkMesh.VertexCount <= 0 || chunkMesh.IndexCount <= 0)
        {
            if (entry.MeshRid.IsValid) RenderingServer.MeshClear(entry.MeshRid);
            RenderingServer.InstanceSetBase(entry.Instance.GetInstance(), default);
            return;
        }

        RenderingServer.MeshClear(entry.MeshRid);
        _hollowDimChunkArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(CastHollowSpan<SVector3, GVector3>(chunkMesh.VerticesSpan));
        _hollowDimChunkArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(CastHollowSpan<SVector3, GVector3>(chunkMesh.NormalsSpan));
        _hollowDimChunkArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(CastHollowSpan<SVector4, GColor>(chunkMesh.ColorsSpan));
        _hollowDimChunkArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(CastHollowSpan<SVector2, GVector2>(chunkMesh.UVsSpan));
        _hollowDimChunkArrays[(int)Mesh.ArrayType.TexUV2] = Variant.CreateFrom(CastHollowSpan<SVector2, GVector2>(chunkMesh.UV2sSpan));
        _hollowDimChunkArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(CastHollowSpan<int, int>(chunkMesh.IndicesSpan));

        RenderingServer.MeshAddSurfaceFromArrays(entry.MeshRid, RenderingServer.PrimitiveType.Triangles, _hollowDimChunkArrays);
        _hollowDimChunkArrays[(int)Mesh.ArrayType.Vertex] = default;
        _hollowDimChunkArrays[(int)Mesh.ArrayType.Normal] = default;
        _hollowDimChunkArrays[(int)Mesh.ArrayType.Color] = default;
        _hollowDimChunkArrays[(int)Mesh.ArrayType.TexUV] = default;
        _hollowDimChunkArrays[(int)Mesh.ArrayType.TexUV2] = default;
        _hollowDimChunkArrays[(int)Mesh.ArrayType.Index] = default;

        RenderingServer.InstanceSetBase(entry.Instance.GetInstance(), entry.MeshRid);
        entry.Instance.MaterialOverride = (Material?)_voxelPresentation?.TerrainMaterial ?? _hollowDimTerrainFallbackMat;
    }

    private void UpdateFalseSunEggVisuals(in PrimordialDragonEggState egg)
    {
        if (_falseSunEggMesh == null || _falseSunEggMat == null) return;

        _falseSunEggMesh.Position = new GVector3(egg.CenterPosition.X, egg.CenterPosition.Y, egg.CenterPosition.Z);
        float radius = egg.ShellRadiusMeters * (1.0f + 0.08f * egg.SolarPulse01);
        _falseSunEggMesh.Scale = new GVector3(radius, radius, radius);

        float spin = (egg.MicroTickIndex % 480UL) * (MathF.Tau / 480.0f);
        _falseSunEggMesh.Rotation = new GVector3(0.18f * MathF.Sin(spin), spin, 0.0f);

        GColor eggColor = new(
            1.0f,
            Math.Clamp(0.76f - 0.48f * egg.ShellFracture01, 0.16f, 0.90f),
            Math.Clamp(0.32f - 0.24f * egg.MetamorphosisProgress01 + 0.18f * egg.SolarPulse01, 0.05f, 0.65f),
            1.0f);
        _falseSunEggMat.AlbedoColor = eggColor;
        _falseSunEggMat.Emission = eggColor;
        _falseSunEggMat.EmissionEnergyMultiplier = 2.6f + (2.4f * egg.MetamorphosisProgress01) + (1.1f * egg.SolarPulse01);

        if (_falseSunLight != null)
        {
            _falseSunLight.LightColor = eggColor;
            _falseSunLight.LightEnergy = 3.5f + (2.5f * egg.SolarPulse01) + (2.0f * egg.MetamorphosisProgress01);
        }

        if (_falseSunCoronaMesh != null && _falseSunCoronaMat != null)
        {
            _falseSunCoronaMesh.Position = _falseSunEggMesh.Position;
            float coronaScale = egg.ShellRadiusMeters * (1.15f + 0.22f * egg.ShellFracture01);
            _falseSunCoronaMesh.Scale = new GVector3(coronaScale, coronaScale, coronaScale);
            _falseSunCoronaMesh.Rotation = new GVector3(MathF.PI * 0.35f, -spin * 1.4f, spin * 0.5f);
            _falseSunCoronaMat.Emission = eggColor;
        }
    }

    private void UpdateAntipodalSkyCanopyMesh(HollowEarthDimSnapshotFrame snap)
    {
        if (_antipodalSkyArrayMesh == null) return;
        if (_lastAntipodalUploadTick != ulong.MaxValue &&
            (snap.Dimension.MicroTickIndex - _lastAntipodalUploadTick) < 10UL)
        {
            return;
        }
        _lastAntipodalUploadTick = snap.Dimension.MicroTickIndex;

        for (int i = 0; i < HollowEarthDimensionEngine.AntipodalCellCount; i++)
        {
            ref readonly AntipodalSkyCell c = ref snap.AntipodalGrid[i];
            _antipodalVerts[i] = new GVector3(c.SkyWorldPos.X, c.SkyWorldPos.Y, c.SkyWorldPos.Z);
            _antipodalNormals[i] = new GVector3(0.0f, -1.0f, 0.0f);
            _antipodalColors[i] = new GColor(c.ColorR, c.ColorG, c.ColorB, 1.0f);
        }

        _antipodalSkyArrayMesh.ClearSurfaces();
        _antipodalMeshArrays[(int)Mesh.ArrayType.Vertex] = _antipodalVerts;
        _antipodalMeshArrays[(int)Mesh.ArrayType.Normal] = _antipodalNormals;
        _antipodalMeshArrays[(int)Mesh.ArrayType.Color] = _antipodalColors;
        _antipodalMeshArrays[(int)Mesh.ArrayType.Index] = _antipodalIndices;
        _antipodalSkyArrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, _antipodalMeshArrays);
        _antipodalMeshArrays[(int)Mesh.ArrayType.Vertex] = default;
        _antipodalMeshArrays[(int)Mesh.ArrayType.Normal] = default;
        _antipodalMeshArrays[(int)Mesh.ArrayType.Color] = default;
        _antipodalMeshArrays[(int)Mesh.ArrayType.Index] = default;
    }

    private void UpdateHollowEcologyMultiMeshes(HollowEarthDimSnapshotFrame snap)
    {
        if (_manaGrazerMultiMesh == null || _hollowPredatorMultiMesh == null) return;

        int grazerVis = 0;
        int predatorVis = 0;

        for (int i = 0; i < snap.EntityCount; i++)
        {
            ref readonly HollowEarthEcologyEntity e = ref snap.Entities[i];
            if (e.Alive == 0) continue;

            float yaw = (e.Velocity.X * e.Velocity.X + e.Velocity.Z * e.Velocity.Z) > 1e-4f
                ? MathF.Atan2(e.Velocity.X, e.Velocity.Z)
                : 0.0f;
            float s = e.ScaleMultiplier;
            Basis basis = new Basis(GVector3.Up, yaw) * Basis.FromScale(new GVector3(s, s, s));
            var xf = new Transform3D(basis, new GVector3(e.Position.X, e.Position.Y + (0.65f * s), e.Position.Z));

            if (e.Role == HollowEarthEcologyRole.ManaGrazer && grazerVis < _manaGrazerMultiMesh.InstanceCount)
            {
                float genTint = Math.Clamp((e.EvolutionGeneration - 1) * 0.14f, 0.0f, 0.65f);
                GColor col = e.IsGrazing != 0
                    ? new GColor(0.28f + genTint, 0.96f, 0.72f, 1.0f)
                    : new GColor(0.20f + genTint, 0.78f, 0.92f, 1.0f);
                _manaGrazerMultiMesh.SetInstanceTransform(grazerVis, xf);
                _manaGrazerMultiMesh.SetInstanceColor(grazerVis, col);
                grazerVis++;
            }
            else if (e.Role == HollowEarthEcologyRole.Predator && predatorVis < _hollowPredatorMultiMesh.InstanceCount)
            {
                float genTint = Math.Clamp((e.EvolutionGeneration - 1) * 0.14f, 0.0f, 0.45f);
                GColor col = e.IsHunting != 0
                    ? new GColor(1.0f, 0.24f + genTint, 0.18f, 1.0f)
                    : new GColor(0.86f, 0.34f + genTint, 0.42f, 1.0f);
                _hollowPredatorMultiMesh.SetInstanceTransform(predatorVis, xf);
                _hollowPredatorMultiMesh.SetInstanceColor(predatorVis, col);
                predatorVis++;
            }
        }

        _manaGrazerMultiMesh.VisibleInstanceCount = grazerVis;
        _hollowPredatorMultiMesh.VisibleInstanceCount = predatorVis;
    }

    internal SVector3 GetHollowDimAnchorWorld() => new(
        _shelterCenterPos.X + HollowDimPresentationAnchorOffset.X,
        _shelterCenterPos.Y + HollowDimPresentationAnchorOffset.Y,
        _shelterCenterPos.Z + HollowDimPresentationAnchorOffset.Z);

    /// <summary>
    /// Unifies Hero 60Hz <see cref="AabbVoxelCollider.Step"/> against <see cref="HollowEarthDimensionEngine.DimensionWorld"/>
    /// and the central <c>FalseSunEgg</c> when the Hero is inside the Option A Hollow Earth dimension,
    /// avoiding Overworld <c>_voxelWorld</c> interference and preserving 0B steady-state GC.
    /// </summary>
    internal bool TryStepHeroInHollowEarthDimension(in KinematicInput intent, ref KinematicBodyState heroBody)
    {
        if (!_hollowDimInitialized) return false;

        SVector3 dimAnchor = GetHollowDimAnchorWorld();
        if (_hollowDimPendingHeroEnter)
        {
            _hollowDimPendingHeroEnter = false;
            heroBody.Position = dimAnchor + _hollowDimPendingEnterLocalPos;
            heroBody.Velocity = SVector3.Zero;
            heroBody.Flags |= KinematicCollisionFlags.Grounded;
        }
        else if (_hollowDimPendingHeroExit)
        {
            _hollowDimPendingHeroExit = false;
            heroBody.Position = _hollowDimPendingReturnWorldPos;
            heroBody.Velocity = SVector3.Zero;
            _hollowDimHeroInBounds = 0;
            return false;
        }

        SVector3 localFeet = heroBody.Position - dimAnchor;
        int half = _hollowDimensionEngine.Config.HalfExtentVoxels;
        bool inDimBounds = _hollowDimensionEngine.IsPlayerInsideDimension ||
            (MathF.Abs(localFeet.X) <= half + 0.5f &&
             MathF.Abs(localFeet.Z) <= half + 0.5f &&
             localFeet.Y >= -1.0f &&
             localFeet.Y <= 48.0f);

        if (!inDimBounds)
        {
            _hollowDimHeroInBounds = 0;
            return false;
        }

        var localBody = new KinematicBodyState(localFeet, heroBody.HalfExtents)
        {
            Velocity = heroBody.Velocity,
            Flags = heroBody.Flags
        };

        var dimIntent = new KinematicInput(
            moveDirection: intent.MoveDirection,
            jump: intent.Jump,
            dive: intent.Dive,
            moveSpeed: intent.MoveSpeed,
            jumpVelocity: intent.JumpVelocity,
            gravity: _hollowDimensionEngine.Config.GravityMetersPerSec2);

        AabbVoxelCollider.Step(
            _hollowDimensionEngine.DimensionWorld,
            ref localBody,
            in dimIntent,
            stratigraphy: null,
            carriedMalachorMassKg: ComputeCarriedMalachorMassKg(),
            liftMalachorMassKg: ComputeMalachorLiftKg());

        float limit = half - 1.5f;
        if (MathF.Abs(localBody.Position.X) > limit)
        {
            localBody.Position.X = Math.Clamp(localBody.Position.X, -limit, limit);
            localBody.Velocity.X = 0.0f;
        }
        if (MathF.Abs(localBody.Position.Z) > limit)
        {
            localBody.Position.Z = Math.Clamp(localBody.Position.Z, -limit, limit);
            localBody.Velocity.Z = 0.0f;
        }

        // Solid collision against the central Primordial Dragon False Sun Egg
        ref readonly PrimordialDragonEggState egg = ref _primordialDragonEngine.FalseSunEgg;
        float eggRadius = egg.ShellRadiusMeters * (1.0f + 0.08f * egg.SolarPulse01);
        SVector3 heroCenter = localBody.Position + new SVector3(0.0f, localBody.HalfExtents.Y, 0.0f);
        SVector3 fromEgg = heroCenter - egg.CenterPosition;
        float minSep = eggRadius + localBody.HalfExtents.X;
        float distSq = fromEgg.LengthSquared();
        if (distSq < minSep * minSep)
        {
            SVector3 normal = distSq > 1e-6f ? fromEgg / MathF.Sqrt(distSq) : SVector3.UnitX;
            SVector3 pushedCenter = egg.CenterPosition + (normal * minSep);
            localBody.Position = pushedCenter - new SVector3(0.0f, localBody.HalfExtents.Y, 0.0f);
            float vn = SVector3.Dot(localBody.Velocity, normal);
            if (vn < 0.0f) localBody.Velocity -= normal * vn;
            if (normal.Y > 0.55f) localBody.Flags |= KinematicCollisionFlags.Grounded;
        }

        heroBody.Position = dimAnchor + localBody.Position;
        heroBody.Velocity = localBody.Velocity;
        heroBody.Flags = localBody.Flags;

        _hollowDimSyncedHeroLocalPos = localBody.Position;
        _hollowDimSyncedHeroLocalVel = localBody.Velocity;
        _hollowDimHeroInBounds = 1;
        return true;
    }

    private void UpdateHollowPlayerRig(in HollowEarthDimensionSnapshot dim)
    {
        if (_hollowDimPlayerRigMesh == null) return;
        bool heroFirstPersonInside = _hollowDimHeroInBounds != 0 &&
            _cameraController != null &&
            _cameraController.Mode == Chimera.Presentation.Godot.Camera.CameraMode.HeroFirstPerson;
        bool show = !heroFirstPersonInside && (dim.IsPlayerInsideDimension != 0 || _hollowDimHeroInBounds != 0);
        _hollowDimPlayerRigMesh.Visible = show;
        if (show)
        {
            SVector3 p = _hollowDimHeroInBounds != 0 ? _hollowDimSyncedHeroLocalPos : dim.PlayerBody.Position;
            _hollowDimPlayerRigMesh.Position = new GVector3(p.X, p.Y + dim.PlayerBody.HalfExtents.Y, p.Z);
        }
    }

    private void UpdateHollowDimHud(HollowEarthDimSnapshotFrame snap)
    {
        if (!snap.HudVisible)
        {
            if (_hollowDimCanvas != null) _hollowDimCanvas.Visible = false;
            return;
        }

        EnsureHollowDimHudInitialized();
        if (_hollowDimCanvas == null) return;
        _hollowDimCanvas.Visible = true;

        ulong tick = snap.Dimension.MicroTickIndex;
        if (tick != 0UL && (tick - _lastHollowHudRefreshTick) < 15UL) return;
        _lastHollowHudRefreshTick = tick;

        ref readonly PrimordialDragonEggState egg = ref snap.DragonAndEcology.FalseSunEgg;
        ref readonly HollowEarthDimensionSnapshot dim = ref snap.Dimension;

        if (_hollowDimHeaderLabel != null)
        {
            string mode = dim.IsPlayerInsideDimension != 0
                ? "INSIDE HOLLOW EARTH (Option A +Y Flat-Grid)"
                : "Overworld (Hollow Earth Sim Active)";
            _hollowDimHeaderLabel.Text = $"Hollow Earth & Primordial Dragon  |  {mode}";
        }

        if (_hollowDimDragonLabel != null)
        {
            _hollowDimDragonLabel.Text =
                $"FalseSun Egg [{egg.Stage}]: Metamorphosis {egg.MetamorphosisProgress01:P1} | Fracture {egg.ShellFracture01:P0} | " +
                $"ManaOut {egg.PlanetaryManaOutput:F1}/s | EvoRate x{egg.EvolutionRateMultiplier:F2} | PlanetRisk {egg.PlanetaryConsumptionRisk01:P0}";
        }

        if (_hollowDimEcologyLabel != null)
        {
            _hollowDimEcologyLabel.Text =
                $"Ecology: ManaGrazers {snap.DragonAndEcology.AliveGrazerCount} | Predators {snap.DragonAndEcology.AlivePredatorCount} | " +
                $"Evolutions {snap.DragonAndEcology.TotalEvolutions} (Mean Gen {snap.DragonAndEcology.MeanEvolutionGeneration:F2}) | Predations {snap.DragonAndEcology.TotalPredations}";
        }

        if (_hollowDimSpaceLabel != null)
        {
            _hollowDimSpaceLabel.Text =
                $"DimensionWorld: Chunks {dim.DimensionChunkCount} | WaterVol {dim.TotalWaterVolume} (MaxP {dim.MaxFluidPressureKPa:F1} kPa) | " +
                $"CaveIns {dim.TotalCaveInsTriggered} | AntipodalSky: {dim.AntipodalSky.SampledCellCount} cells (MeanElev {dim.AntipodalSky.MeanAntipodalElevation:F1}m)";
        }
    }

    private void EnsureHollowDimHudInitialized()
    {
        if (_hollowDimCanvas != null) return;

        _hollowDimCanvas = new CanvasLayer { Name = "HollowEarthDimCanvas", Layer = 29 };
        _hollowDimPanel = new PanelContainer
        {
            Name = "HollowEarthDimPanel",
            AnchorLeft = 0.02f,
            AnchorTop = 0.46f,
            OffsetRight = 600f,
            OffsetBottom = 670f
        };

        var vbox = new VBoxContainer { Name = "HollowEarthDimLayout" };
        vbox.AddThemeConstantOverride("separation", 6);

        _hollowDimHeaderLabel = new Label { Text = "Hollow Earth & Primordial Dragon" };
        _hollowDimDragonLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _hollowDimEcologyLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _hollowDimSpaceLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };

        var btnRow = new HBoxContainer();
        btnRow.AddThemeConstantOverride("separation", 6);

        var enterBtn = new Button { Text = "Enter Hollow Earth" };
        enterBtn.Pressed += () => _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.EnterDimension));
        btnRow.AddChild(enterBtn);

        var exitBtn = new Button { Text = "Exit" };
        exitBtn.Pressed += () => _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.ExitDimension));
        btnRow.AddChild(exitBtn);

        var suppressBtn = new Button { Text = "Seal Egg (-12%)" };
        suppressBtn.Pressed += () => _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.SuppressFalseSun, FloatA: 0.12f));
        btnRow.AddChild(suppressBtn);

        var waterBtn = new Button { Text = "Inject 0-7 Water" };
        waterBtn.Pressed += () => _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.InjectWater, IntA: 0, IntB: 18, IntC: 0));
        btnRow.AddChild(waterBtn);

        var closeBtn = new Button { Text = "Close" };
        closeBtn.Pressed += () => _pendingHollowDimRequests.Enqueue(new HollowDimRequest(HollowDimRequestKind.ToggleHud));
        btnRow.AddChild(closeBtn);

        vbox.AddChild(_hollowDimHeaderLabel);
        vbox.AddChild(_hollowDimDragonLabel);
        vbox.AddChild(_hollowDimEcologyLabel);
        vbox.AddChild(_hollowDimSpaceLabel);
        vbox.AddChild(btnRow);

        _hollowDimPanel.AddChild(vbox);
        _hollowDimCanvas.AddChild(_hollowDimPanel);
        AddChild(_hollowDimCanvas);
    }

    private void LogHollowDimStatus()
    {
        if (_hollowDimSnapshotBuffer == null) return;
        HollowEarthDimSnapshotFrame snap = _hollowDimSnapshotBuffer.Current;
        ref readonly PrimordialDragonEggState egg = ref snap.DragonAndEcology.FalseSunEgg;
        ref readonly HollowEarthDimensionSnapshot dim = ref snap.Dimension;

        _commandChat?.AddLogMessage(
            $"[color=#ffb74d]🐉 FalseSun Egg:[/color] Stage={egg.Stage}, Metamorphosis={egg.MetamorphosisProgress01:P1}, " +
            $"ManaOut={egg.PlanetaryManaOutput:F1}/s, EvoRate=x{egg.EvolutionRateMultiplier:F2}, " +
            $"Grazers={snap.DragonAndEcology.AliveGrazerCount}, Predators={snap.DragonAndEcology.AlivePredatorCount}, Evolutions={snap.DragonAndEcology.TotalEvolutions}.");
        _commandChat?.AddLogMessage(
            $"[color=#4dd0e1]🌌 HollowEarthDimension:[/color] Inside={dim.IsPlayerInsideDimension != 0}, Chunks={dim.DimensionChunkCount}, " +
            $"WaterVol={dim.TotalWaterVolume}, CaveIns={dim.TotalCaveInsTriggered}, AntipodalCells={dim.AntipodalSky.SampledCellCount}.");
    }

    private static int[] BuildAntipodalGridIndices(int res)
    {
        int quads = (res - 1) * (res - 1);
        int[] indices = new int[quads * 6];
        int k = 0;
        for (int z = 0; z < res - 1; z++)
        {
            for (int x = 0; x < res - 1; x++)
            {
                int i00 = (z * res) + x;
                int i10 = i00 + 1;
                int i01 = i00 + res;
                int i11 = i01 + 1;

                // Winding oriented downward (-Y) into the Hollow Earth interior cavity (Godot CW front-face)
                indices[k++] = i00;
                indices[k++] = i10;
                indices[k++] = i11;

                indices[k++] = i00;
                indices[k++] = i11;
                indices[k++] = i01;
            }
        }
        return indices;
    }

    private static ArrayMesh BuildProceduralDragonEggCwMesh(float radiusXZ, float radiusY, int lonSegs, int latSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int lat = 0; lat < latSegs; lat++)
        {
            float v0 = (MathF.PI * lat / latSegs) - (MathF.PI * 0.5f);
            float v1 = (MathF.PI * (lat + 1) / latSegs) - (MathF.PI * 0.5f);

            for (int lon = 0; lon < lonSegs; lon++)
            {
                float u0 = MathF.Tau * lon / lonSegs;
                float u1 = MathF.Tau * (lon + 1) / lonSegs;

                GVector3 p00 = EvalEggPoint(radiusXZ, radiusY, u0, v0);
                GVector3 p10 = EvalEggPoint(radiusXZ, radiusY, u1, v0);
                GVector3 p11 = EvalEggPoint(radiusXZ, radiusY, u1, v1);
                GVector3 p01 = EvalEggPoint(radiusXZ, radiusY, u0, v1);

                EmitHollowCwTri(st, p00, p01, p11, GVector3.Zero);
                EmitHollowCwTri(st, p00, p11, p10, GVector3.Zero);
            }
        }

        return st.Commit();
    }

    private static GVector3 EvalEggPoint(float rxz, float ry, float lon, float lat)
    {
        float cosLat = MathF.Cos(lat);
        float sinLat = MathF.Sin(lat);
        // Subtle ovoid taper: narrower upper pole, fuller lower cradle
        float taper = 1.0f - (0.16f * sinLat);
        return new GVector3(
            rxz * taper * cosLat * MathF.Cos(lon),
            ry * sinLat,
            rxz * taper * cosLat * MathF.Sin(lon));
    }

    private static ArrayMesh BuildHollowProceduralTorusCwMesh(float majorRadius, float minorRadius, int majorSegs, int minorSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int i = 0; i < majorSegs; i++)
        {
            float u0 = MathF.Tau * i / majorSegs;
            float u1 = MathF.Tau * (i + 1) / majorSegs;

            for (int j = 0; j < minorSegs; j++)
            {
                float v0 = MathF.Tau * j / minorSegs;
                float v1 = MathF.Tau * (j + 1) / minorSegs;

                GVector3 p00 = EvalHollowTorus(majorRadius, minorRadius, u0, v0, out GVector3 c00);
                GVector3 p10 = EvalHollowTorus(majorRadius, minorRadius, u1, v0, out GVector3 c10);
                GVector3 p11 = EvalHollowTorus(majorRadius, minorRadius, u1, v1, out GVector3 c11);
                GVector3 p01 = EvalHollowTorus(majorRadius, minorRadius, u0, v1, out GVector3 c01);

                EmitHollowCwTri(st, p00, p01, p11, (c00 + c01 + c11) / 3.0f);
                EmitHollowCwTri(st, p00, p11, p10, (c00 + c11 + c10) / 3.0f);
            }
        }

        return st.Commit();
    }

    private static GVector3 EvalHollowTorus(float majorR, float minorR, float u, float v, out GVector3 center)
    {
        float cosU = MathF.Cos(u);
        float sinU = MathF.Sin(u);
        center = new GVector3(majorR * cosU, 0.0f, majorR * sinU);
        float rad = majorR + minorR * MathF.Cos(v);
        return new GVector3(rad * cosU, minorR * MathF.Sin(v), rad * sinU);
    }

    private static ArrayMesh BuildHollowProceduralCrystalCwMesh(float radius, float halfHeight, int sides)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GVector3 topApex = new(0.0f, halfHeight, 0.0f);
        GVector3 bottomApex = new(0.0f, -halfHeight, 0.0f);

        for (int i = 0; i < sides; i++)
        {
            float a0 = MathF.Tau * i / sides;
            float a1 = MathF.Tau * (i + 1) / sides;
            GVector3 p0 = new(MathF.Cos(a0) * radius, 0.0f, MathF.Sin(a0) * radius);
            GVector3 p1 = new(MathF.Cos(a1) * radius, 0.0f, MathF.Sin(a1) * radius);

            EmitHollowCwTri(st, topApex, p1, p0, GVector3.Zero);
            EmitHollowCwTri(st, bottomApex, p0, p1, GVector3.Zero);
        }

        return st.Commit();
    }

    private static void EmitHollowCwTri(SurfaceTool st, GVector3 a, GVector3 b, GVector3 c, GVector3 interiorRef)
    {
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        GVector3 outwardHint = (a + b + c) / 3.0f - interiorRef;
        if (cross.Dot(outwardHint) > 0.0f)
        {
            (b, c) = (c, b);
            cross = -cross;
        }
        GVector3 n = (-cross).Normalized();
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(a);
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(b);
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(c);
    }

    private static Span<TTo> CastHollowSpan<TFrom, TTo>(ReadOnlySpan<TFrom> raw)
        where TFrom : struct
        where TTo : struct
    {
        if (Unsafe.SizeOf<TFrom>() != Unsafe.SizeOf<TTo>())
        {
            throw new InvalidOperationException($"{typeof(TFrom).Name} and {typeof(TTo).Name} differ in byte size.");
        }
        return MemoryMarshal.Cast<TFrom, TTo>(MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(raw), raw.Length));
    }
}
