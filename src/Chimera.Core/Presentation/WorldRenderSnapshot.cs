using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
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
/// Immutable state snapshot passed from the pure C# simulation worker to the Godot presentation thread
/// via <see cref="DoubleBufferedSnapshot{TSnapshot}"/>.
/// Guarantees lock-free, zero-tear frame reading.
/// </summary>
public sealed class WorldRenderSnapshot : IRenderSnapshot
{
    public ulong MicroTickIndex { get; }
    public ulong SimulationTickIndex { get; }

    public IReadOnlyList<ChunkMeshData> DirtyMeshes { get; }
    public IReadOnlyList<PawnRenderState> Pawns { get; }
    public EnvironmentalRenderState Environment { get; }
    public KinematicBodyState HeroKinematicState { get; }
    public FluidSubmersionState HeroSubmersionState { get; }
    public IReadOnlyList<SeveredLimbRenderEvent> SeveredLimbs { get; }
    public IReadOnlyList<ProceduralIkTarget> CombatIkTargets { get; }
    public IReadOnlyList<DfCaveInEvent> CaveInEvents { get; }
    public IReadOnlyList<Chimera.Core.Ecology.SkyCreatureState> SkyCreatures { get; }
    public IReadOnlyList<ColonistRenderState> Colonists { get; }
    public IReadOnlyList<SiegeProjectileRenderState> SiegeProjectiles { get; }
    public IReadOnlyList<Chimera.Core.Ecology.MarineCreatureRenderState> MarineCreatures { get; }
    public DfPressurizedHydrologyTelemetry PressurizedHydrology { get; }
    public Chimera.Core.Micro.Psychology.BrainBubbleState ColonistBrainBubble { get; }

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
        Chimera.Core.Micro.Psychology.BrainBubbleState colonistBrainBubble = default)
    {
        MicroTickIndex = microTickIndex;
        SimulationTickIndex = simulationTickIndex;
        DirtyMeshes = dirtyMeshes ?? System.Array.Empty<ChunkMeshData>();
        Pawns = pawns ?? System.Array.Empty<PawnRenderState>();
        Environment = environment;
        HeroKinematicState = heroKinematicState;
        HeroSubmersionState = heroSubmersionState;
        SeveredLimbs = severedLimbs ?? System.Array.Empty<SeveredLimbRenderEvent>();
        CombatIkTargets = combatIkTargets ?? System.Array.Empty<ProceduralIkTarget>();
        CaveInEvents = caveInEvents ?? System.Array.Empty<DfCaveInEvent>();
        SkyCreatures = skyCreatures ?? System.Array.Empty<Chimera.Core.Ecology.SkyCreatureState>();
        Colonists = colonists ?? System.Array.Empty<ColonistRenderState>();
        SiegeProjectiles = siegeProjectiles ?? System.Array.Empty<SiegeProjectileRenderState>();
        MarineCreatures = marineCreatures ?? System.Array.Empty<Chimera.Core.Ecology.MarineCreatureRenderState>();
        PressurizedHydrology = pressurizedHydrology;
        ColonistBrainBubble = colonistBrainBubble;
    }
}
