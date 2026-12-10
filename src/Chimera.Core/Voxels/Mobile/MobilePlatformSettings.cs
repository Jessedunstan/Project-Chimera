using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>
/// Tuning values of mobile voxel platforms (giant crabs, ships, airships). All values come from sliders 850 to 869.
/// </summary>
public readonly struct MobilePlatformSettings
{
    /// <summary>Gravity on a platform and on its riders, m/s² (minimum 9.81).</summary>
    public float GravityMs2 { get; }
    /// <summary>Linear water drag on a submerged hull volume, 1/s. Higher values stop a bobbing hull faster.</summary>
    public float HullWaterDragPerSecond { get; }
    /// <summary>Number of buoyancy sample points on the hull (16 to 32).</summary>
    public int BuoyancySampleCount { get; }
    /// <summary>Distance between two hull contact points against terrain, m.</summary>
    public float ContactPointSpacing { get; }

    public MobilePlatformSettings(float gravityMs2, float hullWaterDragPerSecond, int buoyancySampleCount, float contactPointSpacing)
    {
        GravityMs2 = gravityMs2;
        HullWaterDragPerSecond = hullWaterDragPerSecond;
        BuoyancySampleCount = Math.Clamp(buoyancySampleCount, 1, MobileVoxelPlatform.MaxBuoyancySamples);
        ContactPointSpacing = contactPointSpacing;
    }

    public static MobilePlatformSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static MobilePlatformSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new MobilePlatformSettings(
            bank.GetSliderValue(SliderId.MobilePlatformGravity),
            bank.GetSliderValue(SliderId.MobileHullWaterDrag),
            (int)MathF.Round(bank.GetSliderValue(SliderId.MobileBuoyancySampleCount)),
            bank.GetSliderValue(SliderId.MobileHullContactSpacing));
    }
}
