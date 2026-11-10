using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.ContinuousVoxelSliders;

/// <summary>
/// Continuous tool edge dulling and striker contact area wear driven by AggregateGravelSlider.
/// In accordance with Law X (Causal Mass Conservation & Sharpening):
/// Sharp tool: Atip = 12 mm^2. Dull tool: Atip = 45 mm^2.
/// Coarse aggregate gravel accelerates abrasive micro-chipping and dulling compared to soft loam.
/// Zero heap allocations, pure deterministic math.
/// </summary>
public static class ContinuousStrikerWearModifier
{
    public const float MinSharpTipAreaMm2 = 12.0f;
    public const float MaxDullTipAreaMm2 = 45.0f;
    public const float BaseTipWearPerStrikeMm2 = 0.5f;

    /// <summary>
    /// Computes dulling rate multiplier based on AggregateGravelSlider [0.0..1.0].
    /// Soft fine loam/clay causes minimal dulling (multiplier = 1.0x).
    /// Hard abrasive quartz gravel triples dulling rate (multiplier = 4.0x).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float GetAbrasiveDullingMultiplier(float aggregateGravelSlider)
    {
        float clamped = Math.Clamp(aggregateGravelSlider, 0.0f, 1.0f);
        return 1.0f + (3.0f * clamped);
    }

    /// <summary>
    /// Updates the striker tip contact area after a kinetic strike against a voxel with aggregate gravel.
    /// Tip area expands as tool dulls, diminishing applied shear stress in UniversalKineticStrikerEngine.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ApplyToolDulling(
        float currentTipAreaMm2,
        in ContinuousVoxel targetVoxel,
        float strikeMomentumKgMs = 5.0f)
    {
        float gravel = targetVoxel.Sliders.AggregateGravelSlider;
        float multiplier = GetAbrasiveDullingMultiplier(gravel);

        // Momentum scaling: harder strikes cause more abrasive micro-fracture of tool edge
        float momentumScale = Math.Clamp(strikeMomentumKgMs / 5.0f, 0.5f, 2.5f);
        float deltaArea = BaseTipWearPerStrikeMm2 * multiplier * momentumScale;

        return Math.Min(MaxDullTipAreaMm2, currentTipAreaMm2 + deltaArea);
    }
}
