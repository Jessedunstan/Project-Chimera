using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Common;

namespace Chimera.Staging.ContinuousVoxelSliders;

/// <summary>
/// Continuous physical interactions between kinematically simulated pawns and continuous voxel sliders.
/// Implements:
/// 1. Continuous movement drag in saturated mud (scaled by MoistureSlider).
/// 2. Emergent footpath wear (pawn footsteps smoothly wearing FloraTurfGrowthSlider toward 0.0).
/// 3. Sunlight + moisture driven turf regrowth.
/// Zero heap allocations, pure deterministic math.
/// </summary>
public static class ContinuousKinematicsModifier
{
    public const float MaxMudDragCoefficient = 0.35f; // Up to 35% movement speed penalty in saturated mud
    public const float DefaultFootstepWearRate = 0.04f; // 4% turf wear per solid footstep contact
    public const float DefaultTurfRegenRate = 0.005f;   // 0.5% turf recovery per environmental tick

    /// <summary>
    /// Computes effective horizontal velocity after applying continuous mud drag from the supporting surface voxel.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ApplyMudMovementDrag(Vector3 velocity, in ContinuousVoxel groundVoxel)
    {
        if (!groundVoxel.IsSolid) return velocity;

        float moisture = groundVoxel.Sliders.MoistureSlider;
        if (moisture <= 0.01f) return velocity;

        float drag = Math.Clamp(moisture * MaxMudDragCoefficient, 0f, MaxMudDragCoefficient);
        float multiplier = 1.0f - drag;

        return new Vector3(velocity.X * multiplier, velocity.Y, velocity.Z * multiplier);
    }

    /// <summary>
    /// Simulates a pawn footstep striking a surface voxel, wearing down lush turf into emergent bare dirt pathways.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ContinuousVoxel ApplyFootstepWear(
        in ContinuousVoxel voxel,
        float wearIntensity = 1.0f)
    {
        if (!voxel.IsSolid) return voxel;

        float currentGrowth = voxel.Sliders.FloraTurfGrowthSlider;
        if (currentGrowth <= 0f) return voxel;

        float wear = DefaultFootstepWearRate * wearIntensity;
        float newGrowth = Math.Max(0.0f, currentGrowth - wear);

        return voxel.WithFloraTurfGrowth(newGrowth);
    }

    /// <summary>
    /// Regenerates turf under ambient sunlight and soil moisture.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ContinuousVoxel StepTurfRegeneration(
        in ContinuousVoxel voxel,
        bool hasOpenAirAbove)
    {
        if (!voxel.IsSolid || !hasOpenAirAbove) return voxel;

        float moisture = voxel.Sliders.MoistureSlider;
        if (moisture < 0.1f) return voxel; // Bone dry soil cannot germinate grass

        float currentGrowth = voxel.Sliders.FloraTurfGrowthSlider;
        if (currentGrowth >= 1.0f) return voxel;

        // Regrowth rate is proportional to moisture
        float regen = DefaultTurfRegenRate * (0.2f + 0.8f * moisture);
        float newGrowth = Math.Min(1.0f, currentGrowth + regen);

        return voxel.WithFloraTurfGrowth(newGrowth);
    }
}
