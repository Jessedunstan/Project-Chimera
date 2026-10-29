using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Physics;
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
    bool IsHumanoid = false);

/// <summary>
/// Environmental rendering state (rain, hazard, ambient lighting).
/// </summary>
public readonly record struct EnvironmentalRenderState(
    float AmbientTemperatureK,
    float RainIntensity,
    float FloodWaterLevel,
    float TremorIntensity,
    bool LethalCrushingRainActive,
    float HazardTimeRemainingSeconds);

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

    public WorldRenderSnapshot(
        ulong microTickIndex,
        ulong simulationTickIndex,
        IReadOnlyList<ChunkMeshData>? dirtyMeshes = null,
        IReadOnlyList<PawnRenderState>? pawns = null,
        EnvironmentalRenderState environment = default,
        KinematicBodyState heroKinematicState = default)
    {
        MicroTickIndex = microTickIndex;
        SimulationTickIndex = simulationTickIndex;
        DirtyMeshes = dirtyMeshes ?? System.Array.Empty<ChunkMeshData>();
        Pawns = pawns ?? System.Array.Empty<PawnRenderState>();
        Environment = environment;
        HeroKinematicState = heroKinematicState;
    }
}
