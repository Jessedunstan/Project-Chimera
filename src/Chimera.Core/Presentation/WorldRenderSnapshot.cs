using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Presentation;

/// <summary>
/// Unmanaged render state for an active pawn / creature in the presentation layer.
/// </summary>
public readonly record struct PawnRenderState(
    ulong EntityId,
    Vector3 Position,
    Vector3 RotationEuler,
    Vector3 Scale,
    Vector4 BaseColor,
    float BioluminescenceIntensity,
    float StressLevel,
    bool IsInMentalBreak,
    float LegSwingAngleRad = 0.0f,
    float ArmSwingAngleRad = 0.0f,
    bool IsHumanoid = false,
    byte SpeciesId = 0);

/// <summary>
/// Environmental rendering state (rain, hazard, ambient lighting, atmospheric precipitation, evil weather).
/// </summary>
public readonly record struct EnvironmentalRenderState(
    float AmbientTemperatureK,
    float RainIntensity,
    float FloodWaterLevel,
    float TremorIntensity,
    bool LethalCrushingRainActive,
    float HazardTimeRemainingSeconds,
    byte PrecipitationType = 0,
    float SurfaceAccumulationMm = 0.0f,
    float EvilTaint = 0.0f,
    float WindVelocityX = 2.5f,
    float WindVelocityZ = 0.0f,
    float OceanSwellAmplitude = 0.35f,
    float OceanWaveSteepness = 0.40f,
    float OceanRogueIntensity = 0.0f,
    float ThermalUpdraftVelocityY = 0.0f)
{
    public Vector3 WindVelocity => new(WindVelocityX, ThermalUpdraftVelocityY, WindVelocityZ);
}

/// <summary>
/// Standard anatomical socket identifiers for procedural contact combat IK and dismemberment targeting.
/// </summary>
public enum AnatomicalSocketId : byte
{
    Head = 0,
    Jaw = 1,
    LeftEar = 2,
    RightEar = 3,
    Throat = 4,
    Torso = 5,
    Heart = 6,
    LeftShoulder = 7,
    RightShoulder = 8,
    LeftHand = 9,
    RightHand = 10,
    LeftHip = 11,
    RightHip = 12,
    LeftKnee = 13,
    RightKnee = 14,
    LeftFoot = 15,
    RightFoot = 16
}

/// <summary>
/// Effector bones articulated by the procedural contact IK solver.
/// </summary>
public enum ProceduralIkEffectorType : byte
{
    LeftHand = 0,
    RightHand = 1,
    Jaw = 2,
    LeftFoot = 3,
    RightFoot = 4
}

/// <summary>
/// Directs a procedural contact combat IK solver in presentation to drive an attacker effector
/// towards a defender anatomical socket (e.g., "LeftEar", "Throat", "LeftShoulder").
/// Unmanaged struct passed via DoubleBufferedSnapshot with zero heap allocations.
/// </summary>
public readonly record struct ProceduralIkTarget(
    ulong AttackerEntityId,
    ProceduralIkEffectorType Effector,
    ulong TargetEntityId,
    AnatomicalSocketId TargetSocket,
    float Weight = 1.0f);

/// <summary>
/// Event emitted when an anatomical body part is severed in simulation (e.g. via DfAnatomicalDamageEvaluator).
/// Informs the presentation layer to dynamically unparent the voxel sub-mesh and spawn an independent tumbling rigid body.
/// </summary>
public readonly record struct SeveredLimbRenderEvent(
    ulong VictimEntityId,
    byte PartId,
    Vector3 WorldPosition,
    Vector3 LinearVelocity,
    Vector3 AngularVelocity,
    Vector3 Dimensions,
    Vector4 BaseColor);

/// <summary>
/// Wave 2 Recipe 8: Unmanaged render state projecting a ColonistLogisticsEngine agent's 3D transform,
/// somatic action, and physical haul payload through DoubleBufferedSnapshot (0-byte steady-state GC).
/// </summary>
public readonly record struct ColonistRenderState(
    int ColonistId,
    Vector3 Position,
    float YawRad,
    byte ActiveAction,
    float EffectiveWalkSpeedMps,
    float CarriedMassKg,
    byte TransportAssistMode,
    bool IsCarrying);

public readonly record struct SiegeProjectileRenderState(
    uint ProjectileId,
    byte EngineType,
    ushort MaterialId,
    Vector3 Position,
    Vector3 Velocity,
    bool IsActive);

/// <summary>
/// State snapshot passed from the pure C# simulation worker to the Godot presentation thread
/// via <see cref="DoubleBufferedSnapshot{TSnapshot}"/>.
/// Supports both one-shot construction and zero-allocation ping-pong reuse via <see cref="Update"/>.
/// Guarantees lock-free, zero-tear frame reading when rotated through <see cref="DoubleBufferedSnapshot{TSnapshot}"/>.
/// </summary>
public sealed class WorldRenderSnapshot : IRenderSnapshot
{
    public const int DefaultSeveredLimbCapacity = 32;
    public const int DefaultCaveInCapacity = 64;
    public const int DefaultCombatIkCapacity = 32;

    private readonly FixedSnapshotList<SeveredLimbRenderEvent> _severedLimbsBuffer;
    private readonly FixedSnapshotList<ProceduralIkTarget> _combatIkTargetsBuffer;
    private readonly FixedSnapshotList<DfCaveInEvent> _caveInEventsBuffer;

    public ulong MicroTickIndex { get; private set; }
    public ulong SimulationTickIndex { get; private set; }

    public IReadOnlyList<ChunkMeshData> DirtyMeshes { get; private set; }
    public IReadOnlyList<PawnRenderState> Pawns { get; private set; }
    public EnvironmentalRenderState Environment { get; private set; }
    public KinematicBodyState HeroKinematicState { get; private set; }
    public FluidSubmersionState HeroSubmersionState { get; private set; }
    public IReadOnlyList<SeveredLimbRenderEvent> SeveredLimbs => _severedLimbsBuffer;
    public IReadOnlyList<ProceduralIkTarget> CombatIkTargets => _combatIkTargetsBuffer;
    public IReadOnlyList<DfCaveInEvent> CaveInEvents => _caveInEventsBuffer;
    public IReadOnlyList<DfCaveInEvent> ActiveCaveIns => _caveInEventsBuffer;
    public int SeveredLimbCount => _severedLimbsBuffer.Count;
    public int ActiveCaveInCount => _caveInEventsBuffer.Count;
    public int CombatIkTargetCount => _combatIkTargetsBuffer.Count;
    public ReadOnlySpan<SeveredLimbRenderEvent> SeveredLimbsSpan => _severedLimbsBuffer.AsSpan();
    public ReadOnlySpan<DfCaveInEvent> ActiveCaveInsSpan => _caveInEventsBuffer.AsSpan();
    public ReadOnlySpan<ProceduralIkTarget> CombatIkTargetsSpan => _combatIkTargetsBuffer.AsSpan();
    public IReadOnlyList<Chimera.Core.Ecology.SkyCreatureState> SkyCreatures { get; private set; }
    public IReadOnlyList<ColonistRenderState> Colonists { get; private set; }
    public IReadOnlyList<SiegeProjectileRenderState> SiegeProjectiles { get; private set; }
    public IReadOnlyList<Chimera.Core.Ecology.MarineCreatureRenderState> MarineCreatures { get; private set; }
    public DfPressurizedHydrologyTelemetry PressurizedHydrology { get; private set; }
    public Chimera.Core.Micro.Psychology.BrainBubbleState ColonistBrainBubble { get; private set; }
    public UnifiedFieldTelemetrySnapshot UnifiedFieldTelemetry { get; private set; }
    public UnifiedSomaticState HeroSomaticSummary { get; private set; }

    public WorldRenderSnapshot() : this(0UL, 0UL)
    {
    }

    public WorldRenderSnapshot(
        ulong microTickIndex,
        ulong simulationTickIndex,
        IReadOnlyList<ChunkMeshData>? dirtyMeshes = null,
        IReadOnlyList<PawnRenderState>? pawns = null,
        EnvironmentalRenderState environment = default,
        KinematicBodyState heroKinematicState = default,
        IReadOnlyList<SeveredLimbRenderEvent>? severedLimbs = null,
        IReadOnlyList<ProceduralIkTarget>? combatIkTargets = null,
        IReadOnlyList<DfCaveInEvent>? caveInEvents = null,
        FluidSubmersionState heroSubmersionState = default,
        IReadOnlyList<Chimera.Core.Ecology.SkyCreatureState>? skyCreatures = null,
        IReadOnlyList<ColonistRenderState>? colonists = null,
        IReadOnlyList<SiegeProjectileRenderState>? siegeProjectiles = null,
        IReadOnlyList<Chimera.Core.Ecology.MarineCreatureRenderState>? marineCreatures = null,
        DfPressurizedHydrologyTelemetry pressurizedHydrology = default,
        Chimera.Core.Micro.Psychology.BrainBubbleState colonistBrainBubble = default,
        UnifiedFieldTelemetrySnapshot unifiedFieldTelemetry = default,
        UnifiedSomaticState heroSomaticSummary = default)
    {
        _severedLimbsBuffer = new FixedSnapshotList<SeveredLimbRenderEvent>(DefaultSeveredLimbCapacity);
        _combatIkTargetsBuffer = new FixedSnapshotList<ProceduralIkTarget>(DefaultCombatIkCapacity);
        _caveInEventsBuffer = new FixedSnapshotList<DfCaveInEvent>(DefaultCaveInCapacity);

        DirtyMeshes = Array.Empty<ChunkMeshData>();
        Pawns = Array.Empty<PawnRenderState>();
        SkyCreatures = Array.Empty<Chimera.Core.Ecology.SkyCreatureState>();
        Colonists = Array.Empty<ColonistRenderState>();
        SiegeProjectiles = Array.Empty<SiegeProjectileRenderState>();
        MarineCreatures = Array.Empty<Chimera.Core.Ecology.MarineCreatureRenderState>();

        Update(
            microTickIndex,
            simulationTickIndex,
            dirtyMeshes,
            pawns,
            environment,
            heroKinematicState,
            severedLimbs,
            combatIkTargets,
            caveInEvents,
            heroSubmersionState,
            skyCreatures,
            colonists,
            siegeProjectiles,
            marineCreatures,
            pressurizedHydrology,
            colonistBrainBubble,
            unifiedFieldTelemetry,
            heroSomaticSummary);
    }

    /// <summary>
    /// Populates this snapshot instance in place for zero-allocation steady-state reuse
    /// with <see cref="DoubleBufferedSnapshot{TSnapshot}"/>.
    /// Must only be called on an un-published back-buffer instance owned exclusively by the simulation worker.
    /// </summary>
    public void Update(
        ulong microTickIndex,
        ulong simulationTickIndex,
        IReadOnlyList<ChunkMeshData>? dirtyMeshes = null,
        IReadOnlyList<PawnRenderState>? pawns = null,
        EnvironmentalRenderState environment = default,
        KinematicBodyState heroKinematicState = default,
        IReadOnlyList<SeveredLimbRenderEvent>? severedLimbs = null,
        IReadOnlyList<ProceduralIkTarget>? combatIkTargets = null,
        IReadOnlyList<DfCaveInEvent>? caveInEvents = null,
        FluidSubmersionState heroSubmersionState = default,
        IReadOnlyList<Chimera.Core.Ecology.SkyCreatureState>? skyCreatures = null,
        IReadOnlyList<ColonistRenderState>? colonists = null,
        IReadOnlyList<SiegeProjectileRenderState>? siegeProjectiles = null,
        IReadOnlyList<Chimera.Core.Ecology.MarineCreatureRenderState>? marineCreatures = null,
        DfPressurizedHydrologyTelemetry pressurizedHydrology = default,
        Chimera.Core.Micro.Psychology.BrainBubbleState colonistBrainBubble = default,
        UnifiedFieldTelemetrySnapshot unifiedFieldTelemetry = default,
        UnifiedSomaticState heroSomaticSummary = default)
    {
        MicroTickIndex = microTickIndex;
        SimulationTickIndex = simulationTickIndex;
        DirtyMeshes = dirtyMeshes ?? Array.Empty<ChunkMeshData>();
        Pawns = pawns ?? Array.Empty<PawnRenderState>();
        Environment = environment;
        HeroKinematicState = heroKinematicState;
        HeroSubmersionState = heroSubmersionState;
        _severedLimbsBuffer.CopyFrom(severedLimbs);
        _combatIkTargetsBuffer.CopyFrom(combatIkTargets);
        _caveInEventsBuffer.CopyFrom(caveInEvents);
        SkyCreatures = skyCreatures ?? Array.Empty<Chimera.Core.Ecology.SkyCreatureState>();
        Colonists = colonists ?? Array.Empty<ColonistRenderState>();
        SiegeProjectiles = siegeProjectiles ?? Array.Empty<SiegeProjectileRenderState>();
        MarineCreatures = marineCreatures ?? Array.Empty<Chimera.Core.Ecology.MarineCreatureRenderState>();
        PressurizedHydrology = pressurizedHydrology;
        ColonistBrainBubble = colonistBrainBubble;
        UnifiedFieldTelemetry = unifiedFieldTelemetry;
        HeroSomaticSummary = heroSomaticSummary;
    }

    public void SetSeveredLimbs(ReadOnlySpan<SeveredLimbRenderEvent> source) =>
        _severedLimbsBuffer.CopyFrom(source);

    public void SetActiveCaveIns(ReadOnlySpan<DfCaveInEvent> source) =>
        _caveInEventsBuffer.CopyFrom(source);

    public void SetCombatIkTargets(ReadOnlySpan<ProceduralIkTarget> source) =>
        _combatIkTargetsBuffer.CopyFrom(source);

    private sealed class FixedSnapshotList<T> : IReadOnlyList<T>
    {
        private T[] _buffer;
        private int _count;

        public FixedSnapshotList(int initialCapacity)
        {
            _buffer = new T[initialCapacity];
        }

        public int Count => _count;

        public T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count)
                {
                    throw new ArgumentOutOfRangeException(nameof(index));
                }
                return _buffer[index];
            }
        }

        public ReadOnlySpan<T> AsSpan() => _buffer.AsSpan(0, _count);

        public void CopyFrom(IReadOnlyList<T>? source)
        {
            if (source == null || source.Count == 0)
            {
                _count = 0;
                return;
            }

            if (source is T[] arr)
            {
                CopyFrom(arr.AsSpan());
                return;
            }

            if (source is List<T> list)
            {
                CopyFrom(CollectionsMarshal.AsSpan(list));
                return;
            }

            int n = source.Count;
            EnsureCapacity(n);
            for (int i = 0; i < n; i++)
            {
                _buffer[i] = source[i];
            }
            _count = n;
        }

        public void CopyFrom(ReadOnlySpan<T> source)
        {
            if (source.IsEmpty)
            {
                _count = 0;
                return;
            }

            EnsureCapacity(source.Length);
            source.CopyTo(_buffer);
            _count = source.Length;
        }

        private void EnsureCapacity(int required)
        {
            if (required <= _buffer.Length)
            {
                return;
            }

            int nextCapacity = _buffer.Length * 2;
            if (nextCapacity < required)
            {
                nextCapacity = required;
            }
            _buffer = new T[nextCapacity];
        }

        public IEnumerator<T> GetEnumerator() => new Enumerator(_buffer, _count);

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private sealed class Enumerator : IEnumerator<T>
        {
            private readonly T[] _buffer;
            private readonly int _count;
            private int _index;

            public Enumerator(T[] buffer, int count)
            {
                _buffer = buffer;
                _count = count;
                _index = -1;
            }

            public T Current => _buffer[_index];
            object? IEnumerator.Current => Current;
            public bool MoveNext() => ++_index < _count;
            public void Reset() => _index = -1;
            public void Dispose() { }
        }
    }
}
