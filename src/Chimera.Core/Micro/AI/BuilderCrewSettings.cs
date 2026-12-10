using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Micro.AI;

/// <summary>Tuning of the builder crew: reach, scaffolds and the quarry supply loop (sliders 870 to 874).</summary>
public readonly struct BuilderCrewSettings
{
    /// <summary>A builder with feet at height F can place or strike a voxel at a maximum height of F + this value.</summary>
    public int ReachAboveFeetVoxels { get; }

    /// <summary>When false, the crew builds no scaffold. Blueprint voxels out of reach then wait.</summary>
    public bool ScaffoldsEnabled { get; }

    /// <summary>When false, no builder quarries a missing material.</summary>
    public bool QuarryEnabled { get; }

    /// <summary>Half size of the cube around the stockpile in which a quarrier looks for a source voxel, in voxels.</summary>
    public int QuarrySearchRadiusVoxels { get; }

    /// <summary>Work cycles before the crew looks again for a source that it did not find.</summary>
    public int NoSourceRetryWorkCycles { get; }

    /// <summary>A quarrier gives up a voxel after this multiple of the strikes that the material needs (Hero pick).</summary>
    public float QuarryGiveUpFactor { get; }

    public BuilderCrewSettings(int reachAboveFeetVoxels, bool scaffoldsEnabled, bool quarryEnabled, int quarrySearchRadiusVoxels, int noSourceRetryWorkCycles, float quarryGiveUpFactor = 4.0f)
    {
        QuarryGiveUpFactor = MathF.Max(1.0f, quarryGiveUpFactor);
        ReachAboveFeetVoxels = Math.Max(0, reachAboveFeetVoxels);
        ScaffoldsEnabled = scaffoldsEnabled;
        QuarryEnabled = quarryEnabled;
        QuarrySearchRadiusVoxels = Math.Max(1, quarrySearchRadiusVoxels);
        NoSourceRetryWorkCycles = Math.Max(1, noSourceRetryWorkCycles);
    }

    public static BuilderCrewSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static BuilderCrewSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new BuilderCrewSettings(
            (int)MathF.Round(bank.GetSliderValue(SliderId.BuilderReachAboveFeet)),
            bank.GetSliderValue(SliderId.BuilderScaffoldsEnabled) >= 0.5f, // 0/1 switch
            bank.GetSliderValue(SliderId.BuilderQuarryEnabled) >= 0.5f, // 0/1 switch
            (int)MathF.Round(bank.GetSliderValue(SliderId.BuilderQuarrySearchRadius)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.BuilderNoSourceRetryCycles)),
            bank.GetSliderValue(SliderId.BuilderQuarryGiveUpFactor));
    }

    public BuilderCrewSettings WithScaffolds(bool enabled) =>
        new(ReachAboveFeetVoxels, enabled, QuarryEnabled, QuarrySearchRadiusVoxels, NoSourceRetryWorkCycles, QuarryGiveUpFactor);
}
