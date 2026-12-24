using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels.DualContouring;

namespace Chimera.Core.Voxels;

/// <summary>
/// Continuous foveated LOD tier selected for a voxel chunk based on observer gaze-cone eccentricity,
/// distance, and angular velocity.
/// </summary>
public enum FoveatedLodTier : byte
{
    /// <summary>Inside the foveal cone (&lt; 5 deg) and settled: full QEF and micro-voxel detail.</summary>
    FovealFullQef = 0,

    /// <summary>Near-peripheral / mid-eccentricity or transitional saccade: moderate QEF collapse.</summary>
    Mid = 1,

    /// <summary>Outer peripheral or rapid saccade: coarse Level-2 4x4x4 QEF octree collapse.</summary>
    PeripheralCoarse = 2,
}

/// <summary>
/// Pure C# unmanaged observer kinematics and gaze-cone parameters for
/// <see cref="QuantumFoveatedLodScorer"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct QuantumFoveatedObserverState
{
    public Vector3 Position;
    public Vector3 Forward;
    public float AngularVelocityRadPerSec;
    public float LinearSpeedMetersPerSec;
    public float FovealConeHalfAngleDeg;
    public float MidConeHalfAngleDeg;
    public float SaccadeAngularThresholdRadPerSec;
    public float FovealMaxDistanceMeters;
    public float MidMaxDistanceMeters;

    public static QuantumFoveatedObserverState Create(
        in Vector3 position,
        in Vector3 forward,
        float angularVelocityRadPerSec = 0.0f,
        float linearSpeedMetersPerSec = 0.0f,
        float fovealConeHalfAngleDeg = QuantumFoveatedLodScorer.DefaultFovealConeHalfAngleDeg,
        float midConeHalfAngleDeg = QuantumFoveatedLodScorer.DefaultMidConeHalfAngleDeg,
        float saccadeAngularThresholdRadPerSec = QuantumFoveatedLodScorer.DefaultSaccadeAngularThresholdRadPerSec,
        float fovealMaxDistanceMeters = QuantumFoveatedLodScorer.DefaultFovealMaxDistanceMeters,
        float midMaxDistanceMeters = QuantumFoveatedLodScorer.DefaultMidMaxDistanceMeters)
    {
        Vector3 dir = forward.LengthSquared() > 1e-8f ? Vector3.Normalize(forward) : new Vector3(0.0f, 0.0f, -1.0f);
        float clampedFoveal = Math.Clamp(fovealConeHalfAngleDeg, 0.25f, QuantumFoveatedLodScorer.MaxFovealConeHalfAngleDeg);
        float clampedMid = Math.Clamp(midConeHalfAngleDeg, clampedFoveal + 1.0f, 180.0f);

        return new QuantumFoveatedObserverState
        {
            Position = position,
            Forward = dir,
            AngularVelocityRadPerSec = float.IsFinite(angularVelocityRadPerSec) ? MathF.Max(0.0f, angularVelocityRadPerSec) : 0.0f,
            LinearSpeedMetersPerSec = float.IsFinite(linearSpeedMetersPerSec) ? MathF.Max(0.0f, linearSpeedMetersPerSec) : 0.0f,
            FovealConeHalfAngleDeg = clampedFoveal,
            MidConeHalfAngleDeg = clampedMid,
            SaccadeAngularThresholdRadPerSec = float.IsFinite(saccadeAngularThresholdRadPerSec)
                ? MathF.Max(0.05f, saccadeAngularThresholdRadPerSec)
                : QuantumFoveatedLodScorer.DefaultSaccadeAngularThresholdRadPerSec,
            FovealMaxDistanceMeters = MathF.Max(1.0f, fovealMaxDistanceMeters),
            MidMaxDistanceMeters = MathF.Max(MathF.Max(1.0f, fovealMaxDistanceMeters), midMaxDistanceMeters),
        };
    }
}

/// <summary>
/// Per-chunk foveated LOD scoring output from <see cref="QuantumFoveatedLodScorer"/>.
/// Unmanaged blittable struct with zero heap references.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct QuantumFoveatedLodResult
{
    public FoveatedLodTier Tier;
    public byte EnableLevel2OctreeCollapse;
    public byte EnableMicroVoxelDetail;
    public byte IsInFovealCone;
    public float PriorityScore;
    public float EccentricityDeg;
    public float AngularVelocityPenalty;
    public float DistanceMeters;
    public float CollapseResidualMultiplier;
}

/// <summary>
/// Pillar 6: Quantum Foveated Gaze-Cone LOD Scorer.
/// Computes continuous chunk priority scores and discrete LOD tiers (<see cref="FoveatedLodTier.FovealFullQef"/>,
/// <see cref="FoveatedLodTier.Mid"/>, <see cref="FoveatedLodTier.PeripheralCoarse"/>) from an observer's
/// &lt; 5-degree foveal gaze cone, distance falloff, and 60 Hz angular velocity (saccadic suppression).
/// Pure C#, zero Godot dependencies, zero <see cref="Random"/>, zero steady-state heap allocations.
/// </summary>
public static class QuantumFoveatedLodScorer
{
    /// <summary>Strict upper bound ensuring the foveal cone stays under 5 degrees.</summary>
    public const float MaxFovealConeHalfAngleDeg = 4.99f;

    /// <summary>Default foveal cone half-angle in degrees (&lt; 5 deg).</summary>
    public const float DefaultFovealConeHalfAngleDeg = 4.5f;

    /// <summary>Default mid-periphery cone half-angle in degrees.</summary>
    public const float DefaultMidConeHalfAngleDeg = 22.5f;

    /// <summary>Default angular velocity threshold (90 deg/s in rad/s) above which foveal full-QEF detail is suppressed.</summary>
    public const float DefaultSaccadeAngularThresholdRadPerSec = MathF.PI * 0.5f;

    /// <summary>Default maximum distance in meters for full-QEF foveal detail.</summary>
    public const float DefaultFovealMaxDistanceMeters = 64.0f;

    /// <summary>Default maximum distance in meters for mid-tier LOD.</summary>
    public const float DefaultMidMaxDistanceMeters = 144.0f;

    /// <summary>Radians-to-degrees conversion factor.</summary>
    public const float RadToDeg = 180.0f / MathF.PI;

    /// <summary>Fixed simulation tick rate in Hz.</summary>
    public const float TicksPerSecond = 1.0f / FixedTimeStep.MicroTickDeltaTime;

    private const float ChunkHalfExtentMeters = VoxelChunk.SizeX * 0.5f * SimulationConstants.VoxelSizeMeters;
    private const float ChunkBoundingRadiusMeters = ChunkHalfExtentMeters * 1.7320508f; // half * sqrt(3)

    /// <summary>
    /// Computes discrete 60 Hz angular velocity in radians per second between two observer forward vectors.
    /// Returns 0 if <paramref name="deltaMicroTicks"/> is 0 or either vector is degenerate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeAngularVelocityRadPerSec(in Vector3 previousForward, in Vector3 currentForward, ulong deltaMicroTicks)
    {
        if (deltaMicroTicks == 0UL)
        {
            return 0.0f;
        }

        float prevLenSq = previousForward.LengthSquared();
        float currLenSq = currentForward.LengthSquared();
        if (prevLenSq < 1e-8f || currLenSq < 1e-8f)
        {
            return 0.0f;
        }

        float cross = Vector3.Cross(previousForward, currentForward).Length();
        float dot = Vector3.Dot(previousForward, currentForward);
        float angleRad = MathF.Atan2(cross, dot);
        float speed = angleRad * (TicksPerSecond / deltaMicroTicks);
        return float.IsFinite(speed) ? MathF.Max(0.0f, speed) : 0.0f;
    }

    /// <summary>
    /// Computes the unsigned angle in degrees between two vectors using <see cref="MathF.Atan2"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float AngleBetweenDeg(in Vector3 a, in Vector3 b)
    {
        float cross = Vector3.Cross(a, b).Length();
        float dot = Vector3.Dot(a, b);
        float deg = MathF.Atan2(cross, dot) * RadToDeg;
        return float.IsFinite(deg) ? MathF.Max(0.0f, deg) : 0.0f;
    }

    /// <summary>
    /// Computes the world-space bounding sphere center and radius of a 16x16x16 voxel chunk.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void GetChunkBoundingSphere(ChunkCoord coord, out Vector3 center, out float radius)
    {
        center = new Vector3(
            ((coord.X * VoxelChunk.SizeX) + (VoxelChunk.SizeX * 0.5f)) * SimulationConstants.VoxelSizeMeters,
            ((coord.Y * VoxelChunk.SizeY) + (VoxelChunk.SizeY * 0.5f)) * SimulationConstants.VoxelSizeMeters,
            ((coord.Z * VoxelChunk.SizeZ) + (VoxelChunk.SizeZ * 0.5f)) * SimulationConstants.VoxelSizeMeters);
        radius = ChunkBoundingRadiusMeters;
    }

    /// <summary>
    /// Scores a single <paramref name="coord"/> against <paramref name="observer"/>, returning continuous
    /// priority and LOD tier (<see cref="FoveatedLodTier.FovealFullQef"/>, <see cref="FoveatedLodTier.Mid"/>,
    /// or <see cref="FoveatedLodTier.PeripheralCoarse"/>). Zero heap allocations.
    /// </summary>
    public static QuantumFoveatedLodResult ScoreChunk(
        in QuantumFoveatedObserverState observer,
        ChunkCoord coord,
        float coarseResidualScale = 4.0f)
    {
        GetChunkBoundingSphere(coord, out Vector3 chunkCenter, out float chunkRadius);

        Vector3 forward = observer.Forward.LengthSquared() > 1e-8f
            ? Vector3.Normalize(observer.Forward)
            : new Vector3(0.0f, 0.0f, -1.0f);

        float fovealConeHalfDeg = observer.FovealConeHalfAngleDeg > 0.0f
            ? Math.Clamp(observer.FovealConeHalfAngleDeg, 0.25f, MaxFovealConeHalfAngleDeg)
            : DefaultFovealConeHalfAngleDeg;

        float midConeHalfDeg = observer.MidConeHalfAngleDeg > fovealConeHalfDeg
            ? Math.Clamp(observer.MidConeHalfAngleDeg, fovealConeHalfDeg + 1.0f, 180.0f)
            : DefaultMidConeHalfAngleDeg;

        float saccadeThreshold = observer.SaccadeAngularThresholdRadPerSec > 0.05f
            ? observer.SaccadeAngularThresholdRadPerSec
            : DefaultSaccadeAngularThresholdRadPerSec;

        float fovealMaxDist = observer.FovealMaxDistanceMeters > 1.0f
            ? observer.FovealMaxDistanceMeters
            : DefaultFovealMaxDistanceMeters;

        float midMaxDist = observer.MidMaxDistanceMeters >= fovealMaxDist
            ? observer.MidMaxDistanceMeters
            : MathF.Max(fovealMaxDist, DefaultMidMaxDistanceMeters);

        Vector3 toChunk = chunkCenter - observer.Position;
        float centerDistance = toChunk.Length();

        float edgeEccentricityDeg;
        float edgeDistanceMeters;
        if (centerDistance <= chunkRadius)
        {
            edgeEccentricityDeg = 0.0f;
            edgeDistanceMeters = 0.0f;
        }
        else
        {
            float ratio = Math.Clamp(chunkRadius / centerDistance, -1.0f, 1.0f);
            float angularRadiusDeg = MathF.Asin(ratio) * RadToDeg;
            float centerAngleDeg = AngleBetweenDeg(in forward, in toChunk);
            edgeEccentricityDeg = MathF.Max(0.0f, centerAngleDeg - angularRadiusDeg);
            edgeDistanceMeters = centerDistance - chunkRadius;
        }

        float angVel = float.IsFinite(observer.AngularVelocityRadPerSec) ? MathF.Max(0.0f, observer.AngularVelocityRadPerSec) : 0.0f;
        float angRatio = angVel / saccadeThreshold;
        float angularSuppression01 = 1.0f / (1.0f + (angRatio * angRatio));
        float angularPenalty01 = 1.0f - angularSuppression01;

        // Effective foveal half-angle narrows smoothly as angular velocity approaches saccade threshold.
        float coneScale = Math.Clamp(angularSuppression01 * 1.25f, 0.25f, 1.0f);
        float effectiveFovealHalfDeg = fovealConeHalfDeg * coneScale;
        bool inFovealCone = edgeEccentricityDeg <= effectiveFovealHalfDeg;
        bool isSaccading = angVel >= saccadeThreshold;

        FoveatedLodTier tier;
        if (!isSaccading && inFovealCone && edgeDistanceMeters <= fovealMaxDist)
        {
            tier = FoveatedLodTier.FovealFullQef;
        }
        else if (edgeEccentricityDeg <= midConeHalfDeg && edgeDistanceMeters <= midMaxDist)
        {
            tier = FoveatedLodTier.Mid;
        }
        else
        {
            tier = FoveatedLodTier.PeripheralCoarse;
        }

        // Continuous priority score combining human visual acuity curve, distance falloff, foveal cone boost,
        // and angular-velocity saccadic suppression.
        float acuity = 1.0f / (1.0f + (edgeEccentricityDeg / fovealConeHalfDeg));
        float distanceFactor = 1.0f / (1.0f + (edgeDistanceMeters / 32.0f));
        float fovealBoost = inFovealCone
            ? 1.5f + (0.5f * (1.0f - (edgeEccentricityDeg / MathF.Max(effectiveFovealHalfDeg, 1e-4f))))
            : 1.0f;
        float velocityWeight = 0.25f + (0.75f * angularSuppression01);
        float priorityScore = acuity * distanceFactor * fovealBoost * velocityWeight;
        if (!float.IsFinite(priorityScore) || priorityScore < 0.0f)
        {
            priorityScore = 0.0f;
        }

        float safeScale = float.IsFinite(coarseResidualScale) ? MathF.Max(1.0f, coarseResidualScale) : 4.0f;
        float residualMult = tier switch
        {
            FoveatedLodTier.FovealFullQef => 1.0f,
            FoveatedLodTier.Mid => MathF.Max(1.0f, 1.0f + ((safeScale - 1.0f) * 0.5f)),
            _ => safeScale,
        };

        return new QuantumFoveatedLodResult
        {
            Tier = tier,
            EnableLevel2OctreeCollapse = tier == FoveatedLodTier.PeripheralCoarse ? (byte)1 : (byte)0,
            EnableMicroVoxelDetail = tier == FoveatedLodTier.FovealFullQef ? (byte)1 : (byte)0,
            IsInFovealCone = edgeEccentricityDeg <= fovealConeHalfDeg ? (byte)1 : (byte)0,
            PriorityScore = priorityScore,
            EccentricityDeg = edgeEccentricityDeg,
            AngularVelocityPenalty = angularPenalty01,
            DistanceMeters = edgeDistanceMeters,
            CollapseResidualMultiplier = residualMult,
        };
    }

    /// <summary>
    /// Scores a batch of chunks into <paramref name="results"/> and writes descending-priority permutation indices
    /// into <paramref name="sortedOrder"/> using caller-owned <paramref name="sortScratch"/> (zero heap allocations).
    /// </summary>
    public static int ScoreChunksBatch(
        in QuantumFoveatedObserverState observer,
        ReadOnlySpan<ChunkCoord> coords,
        Span<QuantumFoveatedLodResult> results,
        Span<int> sortedOrder,
        Span<ulong> sortScratch,
        float coarseResidualScale = 4.0f)
    {
        int count = coords.Length;
        if (results.Length < count || sortedOrder.Length < count || sortScratch.Length < count)
        {
            throw new ArgumentException("ScoreChunksBatch: output and scratch spans must be at least coords.Length.");
        }

        if (count == 0)
        {
            return 0;
        }

        for (int i = 0; i < count; i++)
        {
            QuantumFoveatedLodResult score = ScoreChunk(in observer, coords[i], coarseResidualScale);
            results[i] = score;

            uint priorityBits = BitConverter.SingleToUInt32Bits(score.PriorityScore);
            sortScratch[i] = ((ulong)(~priorityBits) << 32) | (uint)i;
        }

        Span<ulong> keys = sortScratch[..count];
        keys.Sort();

        for (int k = 0; k < count; k++)
        {
            sortedOrder[k] = (int)(uint)keys[k];
        }

        return count;
    }

    /// <summary>
    /// Translates a <see cref="FoveatedLodTier"/> into <see cref="DualContourMesher"/> /
    /// <see cref="AdaptiveOctreeQefCollapser"/> collapse parameters.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ResolveDualContourCollapseSettings(
        FoveatedLodTier tier,
        float baseResidualThreshold,
        float coarseResidualScale,
        out bool enableAdaptiveCollapse,
        out float effectiveResidualThreshold,
        out bool enableLevel2Collapse,
        out bool enableMicroVoxelDetail)
    {
        float safeBase = MathF.Max(0.0f, baseResidualThreshold);
        float safeScale = MathF.Max(1.0f, coarseResidualScale);

        switch (tier)
        {
            case FoveatedLodTier.FovealFullQef:
                enableAdaptiveCollapse = safeBase > 0.0f;
                effectiveResidualThreshold = safeBase;
                enableLevel2Collapse = false;
                enableMicroVoxelDetail = true;
                break;

            case FoveatedLodTier.Mid:
                enableAdaptiveCollapse = true;
                effectiveResidualThreshold = safeBase * (1.0f + ((safeScale - 1.0f) * 0.5f));
                enableLevel2Collapse = false;
                enableMicroVoxelDetail = false;
                break;

            default:
                enableAdaptiveCollapse = true;
                effectiveResidualThreshold = safeBase * safeScale;
                enableLevel2Collapse = true;
                enableMicroVoxelDetail = false;
                break;
        }
    }

    /// <summary>
    /// Evaluates octant QEF collapse via <see cref="AdaptiveOctreeQefCollapser.TryCollapseOctant"/>
    /// using the residual threshold scaled for <paramref name="tier"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryCollapseOctantForTier(
        ReadOnlySpan<QefOctreeCell> children,
        FoveatedLodTier tier,
        float baseResidualThreshold,
        float coarseResidualScale,
        out QefOctreeCell parentCell,
        out Vector3 collapsedVertex,
        out float residualError)
    {
        ResolveDualContourCollapseSettings(
            tier,
            baseResidualThreshold,
            coarseResidualScale,
            out _,
            out float effectiveThreshold,
            out _,
            out _);

        return AdaptiveOctreeQefCollapser.TryCollapseOctant(
            children,
            effectiveThreshold,
            out parentCell,
            out collapsedVertex,
            out residualError);
    }

    /// <summary>
    /// Maps <see cref="FoveatedLodTier"/> to the 0/1/2 level byte used by <see cref="Presentation.Foveation.ObserverDetailScorer"/>
    /// and <see cref="Presentation.Foveation.FoveatedDetailMesher"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte ToDetailLevel(FoveatedLodTier tier) => (byte)tier;
}
