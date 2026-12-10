using Chimera.Core.MathEngine;

namespace Chimera.Core.Presentation.Foveation;

/// <summary>
/// Slider values for observer-driven mesh detail (sliders 910 to 926). Read once from a <see cref="ContinuousParameterBank"/>.
/// </summary>
public readonly struct FoveationSettings
{
    /// <summary>True when the foveated mesh detail changes the terrain meshes. False gives the meshes of today.</summary>
    public readonly bool Enabled;

    /// <summary>Half angle of the foveal cone in degrees. Only a target that touches this cone can get level 0.</summary>
    public readonly float ConeHalfAngleDeg;

    /// <summary>Eccentricity e2 in degrees where the acuity 1 / (1 + e / e2) is one half.</summary>
    public readonly float AcuityHalfEccentricityDeg;

    /// <summary>Lowest acuity that keeps level 1. A target with less acuity gets level 2.</summary>
    public readonly float Level1MinAcuity;

    /// <summary>Hysteresis margin in degrees between the level-up and the level-down eccentricity thresholds.</summary>
    public readonly float HysteresisMarginDeg;

    /// <summary>Hysteresis margin as a fraction of the pixels-per-voxel thresholds.</summary>
    public readonly float HysteresisPixelMargin;

    /// <summary>Gaze rotation speed in degrees per second above which the observer cannot see fine detail.</summary>
    public readonly float SaccadeSpeedDegPerSec;

    /// <summary>Observer travel speed in metres per second above which the observer cannot see fine detail.</summary>
    public readonly float FastTravelSpeedMetersPerSec;

    /// <summary>Time in seconds that the gaze must be steady before the full detail returns.</summary>
    public readonly float SettleTimeSeconds;

    /// <summary>Maximum number of targets at level 0 in one selection.</summary>
    public readonly int Level0Budget;

    /// <summary>Maximum number of targets at level 1 in one selection.</summary>
    public readonly int Level1Budget;

    /// <summary>Lowest screen size of one voxel in pixels that keeps level 0.</summary>
    public readonly float Level0MinPixelsPerVoxel;

    /// <summary>Lowest screen size of one voxel in pixels that keeps level 1.</summary>
    public readonly float Level1MinPixelsPerVoxel;

    /// <summary>Multiplier on the mesher QEF collapse residual threshold for levels 1 and 2.</summary>
    public readonly float CoarseResidualScale;

    /// <summary>Simulation ticks between two chunk selections.</summary>
    public readonly int ReselectIntervalTicks;

    /// <summary>Maximum number of chunks that one selection sends to a new mesh (bounds the remesh cost of a turn).</summary>
    public readonly int MaxRemeshPerSelect;

    /// <summary>Priority bonus (fraction) in the budget cut for a target that holds level 0 or 1, so jitter does not swap targets.</summary>
    public readonly float BudgetHoldMargin;

    public FoveationSettings(bool enabled, float coneHalfAngleDeg, float acuityHalfEccentricityDeg, float level1MinAcuity,
        float hysteresisMarginDeg, float hysteresisPixelMargin, float saccadeSpeedDegPerSec, float fastTravelSpeedMetersPerSec,
        float settleTimeSeconds, int level0Budget, int level1Budget, float level0MinPixelsPerVoxel, float level1MinPixelsPerVoxel,
        float coarseResidualScale, int reselectIntervalTicks, int maxRemeshPerSelect, float budgetHoldMargin)
    {
        Enabled = enabled;
        ConeHalfAngleDeg = coneHalfAngleDeg;
        AcuityHalfEccentricityDeg = acuityHalfEccentricityDeg;
        Level1MinAcuity = level1MinAcuity;
        HysteresisMarginDeg = hysteresisMarginDeg;
        HysteresisPixelMargin = hysteresisPixelMargin;
        SaccadeSpeedDegPerSec = saccadeSpeedDegPerSec;
        FastTravelSpeedMetersPerSec = fastTravelSpeedMetersPerSec;
        SettleTimeSeconds = settleTimeSeconds;
        Level0Budget = level0Budget;
        Level1Budget = level1Budget;
        Level0MinPixelsPerVoxel = level0MinPixelsPerVoxel;
        Level1MinPixelsPerVoxel = level1MinPixelsPerVoxel;
        CoarseResidualScale = coarseResidualScale;
        ReselectIntervalTicks = reselectIntervalTicks;
        MaxRemeshPerSelect = maxRemeshPerSelect;
        BudgetHoldMargin = budgetHoldMargin;
    }

    public static FoveationSettings FromBank(ContinuousParameterBank bank) => new(
        bank.GetSliderValue(SliderId.FoveaDetailEnabled) >= 0.5f,
        bank.GetSliderValue(SliderId.FoveaConeHalfAngle),
        bank.GetSliderValue(SliderId.FoveaAcuityHalfEccentricity),
        bank.GetSliderValue(SliderId.FoveaLevel1MinAcuity),
        bank.GetSliderValue(SliderId.FoveaHysteresisMarginAngle),
        bank.GetSliderValue(SliderId.FoveaHysteresisPixelMargin),
        bank.GetSliderValue(SliderId.FoveaSaccadeSpeed),
        bank.GetSliderValue(SliderId.FoveaFastTravelSpeed),
        bank.GetSliderValue(SliderId.FoveaSettleTime),
        (int)bank.GetSliderValue(SliderId.FoveaLevel0Budget),
        (int)bank.GetSliderValue(SliderId.FoveaLevel1Budget),
        bank.GetSliderValue(SliderId.FoveaLevel0MinPixelsPerVoxel),
        bank.GetSliderValue(SliderId.FoveaLevel1MinPixelsPerVoxel),
        bank.GetSliderValue(SliderId.FoveaCoarseResidualScale),
        (int)bank.GetSliderValue(SliderId.FoveaReselectInterval),
        (int)bank.GetSliderValue(SliderId.FoveaMaxRemeshPerSelect),
        bank.GetSliderValue(SliderId.FoveaBudgetHoldMargin));

    /// <summary>The settings from the registered slider defaults.</summary>
    public static FoveationSettings Default { get; } = FromBank(new ContinuousParameterBank());
}
