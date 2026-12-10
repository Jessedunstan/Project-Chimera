using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Settlements;

/// <summary>Tuning of a Human castle, read from sliders 930 - 949.</summary>
public readonly record struct HumanCastleSettings(
    bool Enabled,
    int Population,
    float WardAreaPerPerson,
    float KeepAreaPerPerson,
    int KeepFloors,
    int KeepFloorHeight,
    int WallHeight,
    int WallThickness,
    int MerlonWidth,
    int CrenelGapWidth,
    int TowerSize,
    int TowerExtraHeight,
    int GateWidth,
    int GateHeight,
    float SiteMinDistance,
    float DefensibilityWeight,
    float WaterWeight,
    float WalkSpeed,
    int CarryCapacity,
    float MasonSecondsPerVoxel)
{
    public static HumanCastleSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        static int R(ContinuousParameterBank b, SliderId id) => (int)MathF.Round(b.GetSliderValue(id));
        return new HumanCastleSettings(
            bank.GetSliderValue(SliderId.HumanCastleEnabled) >= 0.5f,
            Math.Max(1, R(bank, SliderId.HumanCastlePopulation)),
            bank.GetSliderValue(SliderId.HumanCastleWardAreaPerPerson),
            bank.GetSliderValue(SliderId.HumanCastleKeepAreaPerPerson),
            Math.Max(2, R(bank, SliderId.HumanCastleKeepFloors)),
            Math.Max(3, R(bank, SliderId.HumanCastleKeepFloorHeight)),
            Math.Max(4, R(bank, SliderId.HumanCastleWallHeight)),
            Math.Max(2, R(bank, SliderId.HumanCastleWallThickness)),
            Math.Max(1, R(bank, SliderId.HumanCastleMerlonWidth)),
            Math.Max(1, R(bank, SliderId.HumanCastleCrenelGapWidth)),
            Math.Max(3, R(bank, SliderId.HumanCastleTowerSize)),
            Math.Max(1, R(bank, SliderId.HumanCastleTowerExtraHeight)),
            Math.Max(2, R(bank, SliderId.HumanCastleGateWidth)),
            Math.Max(3, R(bank, SliderId.HumanCastleGateHeight)),
            bank.GetSliderValue(SliderId.HumanCastleSiteMinDistance),
            bank.GetSliderValue(SliderId.HumanCastleDefensibilityWeight),
            bank.GetSliderValue(SliderId.HumanCastleWaterWeight),
            bank.GetSliderValue(SliderId.HumanCastleWalkSpeed),
            Math.Max(1, R(bank, SliderId.HumanCastleCarryCapacity)),
            bank.GetSliderValue(SliderId.HumanCastleMasonSecondsPerVoxel));
    }

    /// <summary>Inner half width of the ward (from the centre to the inner face of the curtain wall), from the population.</summary>
    public int WardHalfWidth
    {
        get
        {
            int keepSide = KeepOuterSide;
            int side = (int)MathF.Ceiling(MathF.Sqrt(Population * WardAreaPerPerson));
            // The ward must hold the keep, the wall stair row and one free row on each side of the keep.
            side = Math.Max(side, keepSide + 8);
            return (side + 1) / 2;
        }
    }

    /// <summary>Inner side of the keep: the floor area of all floors houses the population. Minimum 5 (stair ring, floor ring, pillar).</summary>
    public int KeepInnerSide => Math.Max(5, (int)MathF.Ceiling(MathF.Sqrt(Population * KeepAreaPerPerson / KeepFloors)));

    public int KeepOuterSide => (KeepInnerSide | 1) + 2; // the plan makes the inner side odd
}

/// <summary>A chosen castle site: the ward centre column and the facts that made it win.</summary>
public readonly record struct HumanCastleSite(
    int CenterX,
    int CenterZ,
    int SurfaceY,
    float Score,
    float HeightAboveRing,
    float FootprintStdDev,
    float WaterDistance,
    MaterialId LocalRock);

/// <summary>
/// Chooses the site of the Human castle from the seed and the real terrain (<see cref="GeologicalStratigraphyGenerator"/>).
/// Humans build on a defensible spur or hill: high above its surroundings, flat on top, near water, and not on top of
/// the dwarf shelter or the elven grove. Deterministic. Zero heap allocations.
/// </summary>
public static class HumanCastleSiteLocator
{
    /// <summary>Radial span of the scan beyond the minimum distance (scan bound, buffer capacity of the search).</summary>
    public const int SearchSpanMeters = 512;

    /// <summary>World bounds rule (Law IV): a settlement stays within 500 m of the start area.</summary>
    public const float MaxDistanceFromStart = 500.0f;

    /// <summary>Search radius for open water around a candidate (scan bound).</summary>
    public const int WaterSearchRadius = 128;

    private const int WaterSearchStep = 8;   // sample spacing of the water rings (scan resolution)
    private const int RingSamples = 16;      // samples on the defensibility ring (scan resolution)
    private const int RockSearchDepth = 32;  // deepest probe for the local rock (scan bound)

    /// <summary>
    /// Scans candidates around (<paramref name="fromX"/>, <paramref name="fromZ"/>) and returns the best site.
    /// Returns false ("no site") when no candidate is on land, outside the exclusion zones, and higher than its ring.
    /// <paramref name="avoidX"/> / <paramref name="avoidZ"/>: other settlements (the elven grove) that the castle keeps
    /// at least the minimum distance from. The search origin itself (the dwarf shelter) is always avoided.
    /// </summary>
    public static bool TryLocate(
        GeologicalStratigraphyGenerator stratigraphy,
        in HumanCastleSettings settings,
        int fromX,
        int fromZ,
        ReadOnlySpan<int> avoidX,
        ReadOnlySpan<int> avoidZ,
        out HumanCastleSite site)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        site = default;
        int half = settings.WardHalfWidth;
        int reach = half + settings.WallThickness + settings.TowerSize; // half width of the full castle footprint
        int step = Math.Max(4, half);
        float minDist = MathF.Max(settings.SiteMinDistance, reach * 2.0f);
        float maxDist = MathF.Min(minDist + SearchSpanMeters, MaxDistanceFromStart - reach);
        if (maxDist < minDist)
        {
            return false; // the minimum distance slider puts every site outside the world bounds
        }
        int rings = (int)(maxDist / step) + 1;
        int sea = stratigraphy.SeaLevelY;

        bool found = false;
        float bestScore = float.NegativeInfinity;
        for (int gz = -rings; gz <= rings; gz++)
        {
            for (int gx = -rings; gx <= rings; gx++)
            {
                int cx = fromX + (gx * step);
                int cz = fromZ + (gz * step);
                float dist = MathF.Sqrt(((float)gx * gx + (float)gz * gz)) * step;
                if (dist < minDist || dist > maxDist || IsNear(cx, cz, avoidX, avoidZ, minDist))
                {
                    continue;
                }

                // Footprint: mean and spread of the ground; every sample must be dry land.
                float sum = 0, sumSq = 0;
                int n = 0;
                bool dry = true;
                for (int dz = -reach; dz <= reach && dry; dz += 4)
                {
                    for (int dx = -reach; dx <= reach; dx += 4)
                    {
                        int h = stratigraphy.GetSurfaceElevation(cx + dx, cz + dz);
                        if (h <= sea) { dry = false; break; }
                        sum += h;
                        sumSq += (float)h * h;
                        n++;
                    }
                }
                if (!dry || n == 0)
                {
                    continue;
                }

                float mean = sum / n;
                float std = MathF.Sqrt(MathF.Max(0.0f, (sumSq / n) - (mean * mean)));

                // Defensibility: the ground of the footprint stands above a ring at twice the castle reach.
                float ring = 0;
                int ringRadius = reach * 2;
                for (int i = 0; i < RingSamples; i++)
                {
                    float a = i * (MathF.Tau / RingSamples);
                    ring += stratigraphy.GetSurfaceElevation(cx + (int)MathF.Round(MathF.Cos(a) * ringRadius), cz + (int)MathF.Round(MathF.Sin(a) * ringRadius));
                }
                ring /= RingSamples;
                float above = mean - ring;
                if (above <= 0.0f)
                {
                    continue;
                }

                // Reference weight 1 for flatness (1 m of spread) and for the distance term (one search span).
                float dryScore = (settings.DefensibilityWeight * MathF.Min(above, settings.WallHeight * 2.0f) / settings.WallHeight)
                    - std
                    - ((dist - minDist) / SearchSpanMeters);
                if (dryScore <= bestScore)
                {
                    continue; // even water at the foot of the wall cannot make this candidate win
                }

                float water = WaterDistance(stratigraphy, cx, cz, reach);
                float score = dryScore - (settings.WaterWeight * water / WaterSearchRadius);
                if (score > bestScore)
                {
                    bestScore = score;
                    int surface = stratigraphy.GetSurfaceElevation(cx, cz);
                    site = new HumanCastleSite(cx, cz, surface, score, above, std, water, FindLocalRock(stratigraphy, cx, cz, surface));
                    found = true;
                }
            }
        }

        return found;
    }

    /// <summary>Distance from the footprint edge to the nearest column at or below sea level (water), or the search radius.</summary>
    private static float WaterDistance(GeologicalStratigraphyGenerator stratigraphy, int cx, int cz, int reach)
    {
        int sea = stratigraphy.SeaLevelY;
        for (int r = reach + WaterSearchStep; r <= reach + WaterSearchRadius; r += WaterSearchStep)
        {
            for (int i = 0; i < RingSamples; i++)
            {
                float a = i * (MathF.Tau / RingSamples);
                if (stratigraphy.GetSurfaceElevation(cx + (int)MathF.Round(MathF.Cos(a) * r), cz + (int)MathF.Round(MathF.Sin(a) * r)) <= sea)
                {
                    return r - reach;
                }
            }
        }
        return WaterSearchRadius;
    }

    /// <summary>The first rock below the soil at the site column. <see cref="MaterialId.None"/> when no rock is in reach.</summary>
    public static MaterialId FindLocalRock(GeologicalStratigraphyGenerator stratigraphy, int x, int z, int surfaceY)
    {
        for (int y = surfaceY; y > surfaceY - RockSearchDepth; y--)
        {
            MaterialId m = stratigraphy.SampleVoxel(x, y, z).EffectiveMaterial;
            if (IsBuildingStone(m))
            {
                return m;
            }
        }
        return MaterialId.None;
    }

    /// <summary>True for rock that masons cut into blocks (sedimentary, metamorphic and igneous rock; not coal, salt or slade).</summary>
    public static bool IsBuildingStone(MaterialId m) =>
        (m >= MaterialId.RockLimestone && m <= MaterialId.RockGabbro)
        && m != MaterialId.RockBituminousCoal && m != MaterialId.RockLignite && m != MaterialId.RockRockSalt;

    private static bool IsNear(int x, int z, ReadOnlySpan<int> avoidX, ReadOnlySpan<int> avoidZ, float minDist)
    {
        int count = Math.Min(avoidX.Length, avoidZ.Length);
        for (int i = 0; i < count; i++)
        {
            float dx = x - avoidX[i];
            float dz = z - avoidZ[i];
            if ((dx * dx) + (dz * dz) < minDist * minDist)
            {
                return true;
            }
        }
        return false;
    }
}
