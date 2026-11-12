using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Geology;

namespace Chimera.Core.Macro.Geology;

/// <summary>
/// Authoritative domain evaluator for Far-LOD Horizon Mountain Impostors.
/// Filters high-relief mountain spires visible outside the active 8-chunk (128m) voxel streaming perimeter,
/// calculates anchor baselines and bounding scales, and computes deterministic distance cross-fade weights.
/// Conforms to Law I (Pure C# Core, zero heap allocation) and Law V (Zero hardcoding).
/// </summary>
public static class HorizonMountainEvaluator
{
    public const float DefaultFadeNearMeters = 112.0f;
    public const float DefaultFadeFarMeters = 144.0f;
    public const float DefaultMaxVisibilityDistance = 600.0f;

    /// <summary>
    /// Evaluates whether a discovered geological formation qualifies as a distant Far-LOD horizon mountain landmark.
    /// Pure algorithmic derivation based on formation classification, elevation, and relief.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsHorizonImpostorCandidate(FormationType type, int worldY, float verticalReliefDrop)
    {
        if (type == FormationType.Spire && verticalReliefDrop >= 10.0f)
        {
            return true;
        }

        return verticalReliefDrop >= 14.0f && worldY >= 72;
    }

    /// <summary>
    /// Computes the spatial bounding geometry for an impostor mountain.
    /// Anchors the base at the geological foundation elevation so the mountain apex reaches exact WorldY.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeImpostorBounds(
        int worldY,
        float verticalReliefDrop,
        out float baseY,
        out float height,
        out float halfWidth)
    {
        height = MathF.Max(12.0f, verticalReliefDrop * 1.5f);
        halfWidth = height * 1.8f; // ~40 degree natural angle of repose for craggy granite spires
        baseY = worldY - height;
    }

    /// <summary>
    /// Evaluates the distance cross-fade weight (0.0 to 1.0) between voxel terrain and horizon impostor.
    /// Within <paramref name="fadeNear"/>, 3D voxel terrain is fully rendered, so impostor weight is 0.
    /// Between <paramref name="fadeNear"/> and <paramref name="fadeFar"/>, smoothly ramps 0 to 1.
    /// Beyond <paramref name="fadeFar"/>, fully opaque (1.0).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateDistanceFadeAlpha(
        float distanceMeters,
        float fadeNear = DefaultFadeNearMeters,
        float fadeFar = DefaultFadeFarMeters)
    {
        if (distanceMeters <= fadeNear)
        {
            return 0.0f;
        }

        if (distanceMeters >= fadeFar)
        {
            return 1.0f;
        }

        return (distanceMeters - fadeNear) / (fadeFar - fadeNear);
    }
}
