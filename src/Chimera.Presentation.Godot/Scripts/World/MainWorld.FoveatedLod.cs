using System;
using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.Presentation.Foveation;
using Chimera.Core.Voxels;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Phase E3 — Pillar 6 (Quantum Foveated Gaze-Cone LOD) wiring for <see cref="MainWorld"/>.
/// Bridges <see cref="QuantumFoveatedLodScorer"/> (&lt; 5 deg foveal cone + 60 Hz angular velocity scoring)
/// with <see cref="VoxelWorldPresentation"/> and the 60 Hz simulation worker with zero steady-state GC.
/// </summary>
public partial class MainWorld
{
    private const int PhaseEFoveatedLodCapacity = 512;

    /// <summary>
    /// Unmanaged blittable telemetry snapshot produced at 60 Hz by <see cref="StepPhaseEFoveatedLod"/>
    /// and read lock-safely on the presentation thread.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct PhaseEFoveatedLodSnapshot
    {
        public ulong LastMicroTick;
        public int CandidateCount;
        public int FovealCount;
        public int MidCount;
        public int PeripheralCount;
        public ChunkCoord TopPriorityChunk;
        public float TopPriorityScore;
        public float MeanPriorityScore;
        public float AngularVelocityRadPerSec;
        public float LinearSpeedMetersPerSec;
        public byte IsSaccading;
        public byte Initialized;
    }

    private readonly object _phaseELodLock = new();
    private bool _phaseELodInitialized;

    // Pre-allocated shared & worker buffers (zero steady-state GC)
    private ChunkCoord[] _phaseELodSharedChunks = Array.Empty<ChunkCoord>();
    private int _phaseELodSharedChunkCount;
    private ChunkCoord[] _phaseELodRenderChunks = Array.Empty<ChunkCoord>();
    private int _phaseELodRenderChunkCount;
    private ChunkCoord _phaseELodScanCenter = new(int.MinValue, int.MinValue, int.MinValue);
    private int _phaseELodScanNodeCount = -1;

    private ChunkCoord[] _phaseELodWorkerChunks = Array.Empty<ChunkCoord>();
    private QuantumFoveatedLodResult[] _phaseELodWorkerResults = Array.Empty<QuantumFoveatedLodResult>();
    private int[] _phaseELodWorkerOrder = Array.Empty<int>();
    private ulong[] _phaseELodWorkerScratch = Array.Empty<ulong>();

    // Observer motion & scoring state
    private QuantumFoveatedObserverState _phaseELodObserver;
    private float _phaseELodCoarseResidualScale = 4.0f;
    private SVector3 _phaseELodPrevPosition;
    private SVector3 _phaseELodPrevForward = new(0.0f, 0.0f, -1.0f);
    private ulong _phaseELodPrevTick;
    private bool _phaseELodHasCameraSample;
    private ulong _phaseELodLastSaccadeTick;
    private bool _phaseELodHadSaccade;

    private PhaseEFoveatedLodSnapshot _phaseELodSnapshot;

    /// <summary>Latest thread-safe blittable snapshot from <see cref="StepPhaseEFoveatedLod"/>.</summary>
    public PhaseEFoveatedLodSnapshot CurrentPhaseEFoveatedLodSnapshot
    {
        get
        {
            lock (_phaseELodLock)
            {
                return _phaseELodSnapshot;
            }
        }
    }

    /// <summary>
    /// Phase E3 initialization hook: pre-allocates fixed-capacity LOD buffers and seeds initial
    /// observer state from the active camera and slider settings.
    /// </summary>
    public void InitPhaseEFoveatedLod()
    {
        EnsurePhaseEFoveatedLodBuffers();

        FoveationSettings settings = FoveationSettings.FromBank(_commandLineSliderBank);
        SVector3 initPos = new(_streamingCenterChunkX * VoxelChunk.SizeX, _streamingCenterChunkY * VoxelChunk.SizeY, _streamingCenterChunkZ * VoxelChunk.SizeZ);
        SVector3 initForward = new(0.0f, 0.0f, -1.0f);

        Camera3D? cam = _cameraController?.Camera;
        if (cam != null && IsInstanceValid(cam))
        {
            Transform3D t = cam.GlobalTransform;
            Vector3 fwd = -t.Basis.Z;
            initPos = new SVector3(t.Origin.X, t.Origin.Y, t.Origin.Z);
            initForward = new SVector3(fwd.X, fwd.Y, fwd.Z);
        }

        float saccadeRadPerSec = MathF.Max(0.05f, settings.SaccadeSpeedDegPerSec / QuantumFoveatedLodScorer.RadToDeg);
        float coneHalfDeg = Math.Clamp(settings.ConeHalfAngleDeg, 0.25f, QuantumFoveatedLodScorer.MaxFovealConeHalfAngleDeg);

        lock (_phaseELodLock)
        {
            _phaseELodObserver = QuantumFoveatedObserverState.Create(
                in initPos,
                in initForward,
                angularVelocityRadPerSec: 0.0f,
                linearSpeedMetersPerSec: 0.0f,
                fovealConeHalfAngleDeg: coneHalfDeg,
                saccadeAngularThresholdRadPerSec: saccadeRadPerSec);
            _phaseELodCoarseResidualScale = MathF.Max(1.0f, settings.CoarseResidualScale);
            _phaseELodPrevPosition = initPos;
            _phaseELodPrevForward = _phaseELodObserver.Forward;
            _phaseELodPrevTick = 0UL;
            _phaseELodHasCameraSample = cam != null && IsInstanceValid(cam);
            _phaseELodHadSaccade = false;
            _phaseELodLastSaccadeTick = 0UL;
            _phaseELodSharedChunkCount = 0;
            _phaseELodRenderChunkCount = 0;
            _phaseELodScanNodeCount = -1;
            _phaseELodSnapshot = new PhaseEFoveatedLodSnapshot { Initialized = 1 };
            _phaseELodInitialized = true;
        }

        RefreshPhaseEFoveatedLodCandidates(initPos);
    }

    /// <summary>
    /// Phase E3 60 Hz simulation worker hook (pure C#, zero Godot calls, zero GC allocations):
    /// scores loaded candidate chunks by &lt; 5 deg foveal gaze cone and angular velocity,
    /// publishing continuous priority and LOD tier telemetry (<see cref="FoveatedLodTier"/>).
    /// </summary>
    public void StepPhaseEFoveatedLod(ulong microTick)
    {
        EnsurePhaseEFoveatedLodBuffers();

        QuantumFoveatedObserverState observer;
        float coarseScale;
        int count;

        lock (_phaseELodLock)
        {
            observer = _phaseELodObserver;
            coarseScale = _phaseELodCoarseResidualScale;
            count = Math.Min(_phaseELodSharedChunkCount, PhaseEFoveatedLodCapacity);
            if (count > 0)
            {
                Array.Copy(_phaseELodSharedChunks, 0, _phaseELodWorkerChunks, 0, count);
            }
        }

        // Headless fallback before first render scan: seed a local 3x3x3 neighborhood around streaming center.
        if (count == 0)
        {
            int cx = _streamingCenterChunkX;
            int cy = _streamingCenterChunkY;
            int cz = _streamingCenterChunkZ;
            for (int dx = -1; dx <= 1 && count < PhaseEFoveatedLodCapacity; dx++)
            {
                for (int dy = -1; dy <= 1 && count < PhaseEFoveatedLodCapacity; dy++)
                {
                    for (int dz = -1; dz <= 1 && count < PhaseEFoveatedLodCapacity; dz++)
                    {
                        _phaseELodWorkerChunks[count++] = new ChunkCoord(cx + dx, cy + dy, cz + dz);
                    }
                }
            }
        }

        QuantumFoveatedLodScorer.ScoreChunksBatch(
            in observer,
            _phaseELodWorkerChunks.AsSpan(0, count),
            _phaseELodWorkerResults.AsSpan(0, count),
            _phaseELodWorkerOrder.AsSpan(0, count),
            _phaseELodWorkerScratch.AsSpan(0, count),
            coarseScale);

        int foveal = 0;
        int mid = 0;
        int peripheral = 0;
        float sumPriority = 0.0f;
        for (int i = 0; i < count; i++)
        {
            ref readonly QuantumFoveatedLodResult r = ref _phaseELodWorkerResults[i];
            sumPriority += r.PriorityScore;
            switch (r.Tier)
            {
                case FoveatedLodTier.FovealFullQef:
                    foveal++;
                    break;
                case FoveatedLodTier.Mid:
                    mid++;
                    break;
                default:
                    peripheral++;
                    break;
            }
        }

        ChunkCoord topChunk = default;
        float topScore = 0.0f;
        if (count > 0)
        {
            int topIdx = _phaseELodWorkerOrder[0];
            topChunk = _phaseELodWorkerChunks[topIdx];
            topScore = _phaseELodWorkerResults[topIdx].PriorityScore;
        }

        bool isSaccading = observer.AngularVelocityRadPerSec >= observer.SaccadeAngularThresholdRadPerSec;

        lock (_phaseELodLock)
        {
            _phaseELodSnapshot = new PhaseEFoveatedLodSnapshot
            {
                LastMicroTick = microTick,
                CandidateCount = count,
                FovealCount = foveal,
                MidCount = mid,
                PeripheralCount = peripheral,
                TopPriorityChunk = topChunk,
                TopPriorityScore = topScore,
                MeanPriorityScore = count > 0 ? sumPriority / count : 0.0f,
                AngularVelocityRadPerSec = observer.AngularVelocityRadPerSec,
                LinearSpeedMetersPerSec = observer.LinearSpeedMetersPerSec,
                IsSaccading = isSaccading ? (byte)1 : (byte)0,
                Initialized = 1,
            };
        }
    }

    /// <summary>
    /// Phase E3 Godot presentation hook (main thread): samples camera forward &amp; angular velocity,
    /// refreshes loaded chunk candidates from <see cref="_voxelPresentation"/>, and forwards the observer
    /// gaze-cone state to <see cref="VoxelWorldPresentation.SetFoveaObserver"/>.
    /// </summary>
    public void RenderPhaseEFoveatedLod()
    {
        EnsurePhaseEFoveatedLodBuffers();

        Camera3D? cam = _cameraController?.Camera;
        if (cam == null || !IsInstanceValid(cam))
        {
            return;
        }

        FoveationSettings settings = FoveationSettings.FromBank(_commandLineSliderBank);
        Transform3D t = cam.GlobalTransform;
        Vector3 forward = -t.Basis.Z;
        var position = new SVector3(t.Origin.X, t.Origin.Y, t.Origin.Z);
        var gaze = forward.LengthSquared() > 1e-8f
            ? SVector3.Normalize(new SVector3(forward.X, forward.Y, forward.Z))
            : new SVector3(0.0f, 0.0f, -1.0f);

        ulong tick = _snapshotBuffer?.Current?.MicroTickIndex ?? _currentSimMicroTick;

        float angularSpeedRadPerSec = 0.0f;
        SVector3 linearVelocity = SVector3.Zero;
        float linearSpeed = 0.0f;

        if (_phaseELodHasCameraSample)
        {
            if (tick < _phaseELodPrevTick)
            {
                _phaseELodHasCameraSample = false;
                _phaseELodHadSaccade = false;
            }
            else if (tick > _phaseELodPrevTick)
            {
                ulong deltaTicks = tick - _phaseELodPrevTick;
                angularSpeedRadPerSec = QuantumFoveatedLodScorer.ComputeAngularVelocityRadPerSec(in _phaseELodPrevForward, in gaze, deltaTicks);
                float seconds = deltaTicks / QuantumFoveatedLodScorer.TicksPerSecond;
                linearVelocity = (position - _phaseELodPrevPosition) / seconds;
                linearSpeed = linearVelocity.Length();
            }
            else
            {
                angularSpeedRadPerSec = _phaseELodObserver.AngularVelocityRadPerSec;
                linearSpeed = _phaseELodObserver.LinearSpeedMetersPerSec;
            }
        }

        if (!_phaseELodHasCameraSample || tick > _phaseELodPrevTick)
        {
            _phaseELodPrevPosition = position;
            _phaseELodPrevForward = gaze;
            _phaseELodPrevTick = tick;
            _phaseELodHasCameraSample = true;
        }

        float saccadeRadPerSec = MathF.Max(0.05f, settings.SaccadeSpeedDegPerSec / QuantumFoveatedLodScorer.RadToDeg);
        if (angularSpeedRadPerSec >= saccadeRadPerSec || linearSpeed > settings.FastTravelSpeedMetersPerSec)
        {
            _phaseELodLastSaccadeTick = tick;
            _phaseELodHadSaccade = true;
        }

        ulong settleTicks = (ulong)MathF.Round(MathF.Max(0.0f, settings.SettleTimeSeconds) * QuantumFoveatedLodScorer.TicksPerSecond);
        bool settled = !_phaseELodHadSaccade || (tick >= _phaseELodLastSaccadeTick && tick - _phaseELodLastSaccadeTick >= settleTicks);

        float coneHalfDeg = Math.Clamp(settings.ConeHalfAngleDeg, 0.25f, QuantumFoveatedLodScorer.MaxFovealConeHalfAngleDeg);
        QuantumFoveatedObserverState observer = QuantumFoveatedObserverState.Create(
            in position,
            in gaze,
            angularSpeedRadPerSec,
            linearSpeed,
            fovealConeHalfAngleDeg: coneHalfDeg,
            saccadeAngularThresholdRadPerSec: saccadeRadPerSec);

        lock (_phaseELodLock)
        {
            _phaseELodObserver = observer;
            _phaseELodCoarseResidualScale = MathF.Max(1.0f, settings.CoarseResidualScale);
            _phaseELodInitialized = true;
        }

        RefreshPhaseEFoveatedLodCandidates(position);

        if (_voxelPresentation != null)
        {
            Viewport? vp = GetViewport();
            Vector2 screen = vp != null ? vp.GetVisibleRect().Size : new Vector2(1280.0f, 720.0f);
            float verticalFovDeg = Mathf.Max(cam.Fov, 1.0f);
            float aspect = screen.Y > 0.0f ? screen.X / screen.Y : 1.0f;
            float tanHalfV = Mathf.Tan(Mathf.DegToRad(verticalFovDeg * 0.5f));
            float cornerHalfDeg = Mathf.RadToDeg(Mathf.Atan(tanHalfV * Mathf.Sqrt(1.0f + (aspect * aspect))));

            var view = new ObserverView
            {
                Position = position,
                GazeDirection = gaze,
                LinearVelocity = linearVelocity,
                AngularSpeedRadPerSec = angularSpeedRadPerSec,
                ViewHalfAngleDeg = cornerHalfDeg,
                PixelsPerDegree = screen.Y / verticalFovDeg,
            };

            _voxelPresentation.SetFoveaObserver(in view, settled, in settings);
        }
    }

    private void EnsurePhaseEFoveatedLodBuffers()
    {
        if (_phaseELodSharedChunks.Length == PhaseEFoveatedLodCapacity)
        {
            return;
        }

        lock (_phaseELodLock)
        {
            if (_phaseELodSharedChunks.Length != PhaseEFoveatedLodCapacity)
            {
                _phaseELodSharedChunks = new ChunkCoord[PhaseEFoveatedLodCapacity];
                _phaseELodRenderChunks = new ChunkCoord[PhaseEFoveatedLodCapacity];
                _phaseELodWorkerChunks = new ChunkCoord[PhaseEFoveatedLodCapacity];
                _phaseELodWorkerResults = new QuantumFoveatedLodResult[PhaseEFoveatedLodCapacity];
                _phaseELodWorkerOrder = new int[PhaseEFoveatedLodCapacity];
                _phaseELodWorkerScratch = new ulong[PhaseEFoveatedLodCapacity];
            }
        }
    }

    private void RefreshPhaseEFoveatedLodCandidates(SVector3 cameraPos)
    {
        if (_voxelPresentation == null)
        {
            return;
        }

        ChunkCoord center = VoxelWorld.WorldToChunk(
            Mathf.FloorToInt(cameraPos.X),
            Mathf.FloorToInt(cameraPos.Y),
            Mathf.FloorToInt(cameraPos.Z),
            out _, out _, out _);

        int activeNodes = _voxelPresentation.ActiveChunkNodeCount;
        if (activeNodes == _phaseELodScanNodeCount && center.Equals(_phaseELodScanCenter))
        {
            return;
        }

        _phaseELodScanCenter = center;
        _phaseELodScanNodeCount = activeNodes;
        _phaseELodRenderChunkCount = 0;

        int radius = Math.Max(2, _config.UnloadDistanceChunks);
        for (int dx = -radius; dx <= radius && _phaseELodRenderChunkCount < PhaseEFoveatedLodCapacity; dx++)
        {
            for (int dy = -radius; dy <= radius && _phaseELodRenderChunkCount < PhaseEFoveatedLodCapacity; dy++)
            {
                for (int dz = -radius; dz <= radius && _phaseELodRenderChunkCount < PhaseEFoveatedLodCapacity; dz++)
                {
                    var coord = new ChunkCoord(center.X + dx, center.Y + dy, center.Z + dz);
                    if (_voxelPresentation.HasChunkNode(coord))
                    {
                        _phaseELodRenderChunks[_phaseELodRenderChunkCount++] = coord;
                    }
                }
            }
        }

        lock (_phaseELodLock)
        {
            _phaseELodSharedChunkCount = _phaseELodRenderChunkCount;
            if (_phaseELodRenderChunkCount > 0)
            {
                Array.Copy(_phaseELodRenderChunks, 0, _phaseELodSharedChunks, 0, _phaseELodRenderChunkCount);
            }
        }
    }

    private bool TryHandlePhaseEFoveatedLodCommand(string verb, string[] parts)
    {
        if (verb != "/fovealod")
        {
            return false;
        }

        PhaseEFoveatedLodSnapshot snap = CurrentPhaseEFoveatedLodSnapshot;
        _commandChat?.AddLogMessage(
            $"[color=#80deea]👁️ Phase E3 Foveated LOD:[/color] Init={snap.Initialized == 1} | Candidates={snap.CandidateCount} | " +
            $"Foveal={snap.FovealCount} Mid={snap.MidCount} Periph={snap.PeripheralCount} | " +
            $"TopChunk={snap.TopPriorityChunk} ({snap.TopPriorityScore:F2}) | Saccade={snap.IsSaccading == 1}");
        return true;
    }
}
