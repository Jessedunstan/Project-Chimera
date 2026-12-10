using System;
using System.Numerics;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>Tuning values of the sailing sky island. All values come from sliders 1070 to 1088.</summary>
public readonly struct SkyIslandSettings
{
    public float MaxRadiusM { get; init; }
    public float MaxKeelDepthM { get; init; }
    public int SailWidth { get; init; }
    public int SailHeight { get; init; }
    public float SailDragCoefficient { get; init; }
    public float HullDragCoefficient { get; init; }
    /// <summary>Magnetic field drag along the heading, 1/s per kg of Malachor V (eddy drag: linear in speed).</summary>
    public float FieldDragAlong { get; init; }
    /// <summary>Magnetic keel drag across the heading, 1/s per kg of Malachor V.</summary>
    public float FieldDragAcross { get; init; }
    /// <summary>Damping of the vertical bob around the float height, 1/s.</summary>
    public float VerticalDampingPerSecond { get; init; }
    public float MaxRudderRadians { get; init; }
    public float AnchorDragFactor { get; init; }
    public float SkyCurrentSpeedMs { get; init; }
    public float GroundClearanceM { get; init; }
    public int SpawnSearchRings { get; init; }
    public float HelmReachM { get; init; }
    public float HelmSailRatePerSecond { get; init; }
    public float HelmRudderRateRadPerSecond { get; init; }
    public float RideDriftBoundM { get; init; }
    public int SailHeadroom { get; init; }

    public static SkyIslandSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static SkyIslandSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        const float degToRad = MathF.PI / 180f;
        return new SkyIslandSettings
        {
            MaxRadiusM = bank.GetSliderValue(SliderId.SkyIslandMaxRadius),
            MaxKeelDepthM = bank.GetSliderValue(SliderId.SkyIslandMaxKeelDepth),
            SailWidth = Math.Max(1, (int)MathF.Round(bank.GetSliderValue(SliderId.SkyIslandSailWidth))),
            SailHeight = Math.Max(1, (int)MathF.Round(bank.GetSliderValue(SliderId.SkyIslandSailHeight))),
            SailDragCoefficient = bank.GetSliderValue(SliderId.SkyIslandSailDragCoefficient),
            HullDragCoefficient = bank.GetSliderValue(SliderId.SkyIslandHullDragCoefficient),
            FieldDragAlong = bank.GetSliderValue(SliderId.SkyIslandFieldDragAlong),
            FieldDragAcross = bank.GetSliderValue(SliderId.SkyIslandFieldDragAcross),
            VerticalDampingPerSecond = bank.GetSliderValue(SliderId.SkyIslandVerticalDamping),
            MaxRudderRadians = bank.GetSliderValue(SliderId.SkyIslandMaxRudderDegrees) * degToRad,
            AnchorDragFactor = bank.GetSliderValue(SliderId.SkyIslandAnchorDragFactor),
            SkyCurrentSpeedMs = bank.GetSliderValue(SliderId.SkyIslandSkyCurrentSpeed),
            GroundClearanceM = bank.GetSliderValue(SliderId.SkyIslandGroundClearance),
            SpawnSearchRings = Math.Max(0, (int)MathF.Round(bank.GetSliderValue(SliderId.SkyIslandSpawnSearchRings))),
            HelmReachM = bank.GetSliderValue(SliderId.SkyIslandHelmReach),
            HelmSailRatePerSecond = bank.GetSliderValue(SliderId.SkyIslandHelmSailRate),
            HelmRudderRateRadPerSecond = bank.GetSliderValue(SliderId.SkyIslandHelmRudderRate) * degToRad,
            RideDriftBoundM = bank.GetSliderValue(SliderId.SkyIslandRideDriftBound),
            SailHeadroom = Math.Max(2, (int)MathF.Round(bank.GetSliderValue(SliderId.SkyIslandSailHeadroom))),
        };
    }

    /// <summary>
    /// The sky current at island height: a steady wind whose direction comes from the seed and whose speed is
    /// <see cref="SkyCurrentSpeedMs"/>. The game adds it to the weather wind at the island (X → world X, Y → world Z).
    /// </summary>
    public Vector2 SkyCurrent(ulong worldSeed)
    {
        ulong h = worldSeed * 0x9E3779B97F4A7C15UL;
        h ^= h >> 29;
        float angle = (h & 0xFFFF) / 65536f * MathF.Tau;
        return new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * SkyCurrentSpeedMs;
    }
}
