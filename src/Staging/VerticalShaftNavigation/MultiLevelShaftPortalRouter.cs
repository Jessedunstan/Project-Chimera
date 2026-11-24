using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Staging.VerticalShaftNavigation;

/// <summary>
/// Unmanaged fixed-capacity transit plan across vertical shafts.
/// Zero-allocation, pack = 4.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct VerticalTransitPlan
{
    public const int MaxHops = 8;

    public float TotalDurationSeconds;
    public float TotalEnergyCostJoules;
    public int HopCount;
    public byte IsValid;
    public byte HasHazardRisk;
    public fixed int ShaftIds[MaxHops];
}

/// <summary>
/// Multi-Level Vertical Shaft Portal Router.
/// Manages vertical apertures connecting distinct subterranean chunk elevations,
/// resolving optimal vertical routes with ZERO steady-state heap allocations.
/// </summary>
public sealed class MultiLevelShaftPortalRouter
{
    public const int MaxRegisteredShafts = 64;

    private readonly VerticalShaftDescriptor[] _shafts;
    private int _shaftCount;

    public int ShaftCount => _shaftCount;

    public MultiLevelShaftPortalRouter(int capacity = MaxRegisteredShafts)
    {
        _shafts = new VerticalShaftDescriptor[Math.Min(capacity, MaxRegisteredShafts)];
        _shaftCount = 0;
    }

    /// <summary>
    /// Registers a vertical shaft in the coarse navigation network.
    /// </summary>
    public bool RegisterShaft(in VerticalShaftDescriptor shaft)
    {
        if (_shaftCount >= _shafts.Length)
            return false;

        _shafts[_shaftCount++] = shaft;
        return true;
    }

    /// <summary>
    /// Finds the optimal vertical transit route connecting startY to goalY.
    /// Prefers fastest traversable modalities without injury risk.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public unsafe void FindOptimalVerticalRoute(
        int startY,
        int goalY,
        float actorMassKg,
        out VerticalTransitPlan plan)
    {
        plan = default;
        if (startY == goalY)
        {
            plan.IsValid = 1;
            return;
        }

        VerticalTransitDirection direction = startY > goalY 
            ? VerticalTransitDirection.Descending 
            : VerticalTransitDirection.Ascending;

        // Direct shaft evaluation pass: look for a single continuous shaft spanning the vertical span
        int bestDirectIndex = -1;
        float bestDuration = float.PositiveInfinity;
        VerticalTransitResult bestDirectResult = default;

        for (int i = 0; i < _shaftCount; i++)
        {
            ref readonly var shaft = ref _shafts[i];
            
            bool spansInterval = false;
            if (direction == VerticalTransitDirection.Descending)
            {
                spansInterval = shaft.TopVoxelY >= startY && shaft.BottomVoxelY <= goalY;
            }
            else
            {
                spansInterval = shaft.BottomVoxelY <= startY && shaft.TopVoxelY >= goalY;
            }

            if (!spansInterval)
                continue;

            VerticalShaftTransitEngine.EvaluateTransit(in shaft, direction, actorMassKg, out var res);
            if (res.Traversable && !res.HasInjuryRisk && res.DurationSeconds < bestDuration)
            {
                bestDuration = res.DurationSeconds;
                bestDirectIndex = i;
                bestDirectResult = res;
            }
        }

        if (bestDirectIndex >= 0)
        {
            plan.IsValid = 1;
            plan.HopCount = 1;
            plan.TotalDurationSeconds = bestDirectResult.DurationSeconds;
            plan.TotalEnergyCostJoules = bestDirectResult.EnergyCostJoules;
            plan.HasHazardRisk = (byte)(bestDirectResult.NeedsBreath ? 1 : 0);
            plan.ShaftIds[0] = _shafts[bestDirectIndex].ShaftId;
            return;
        }

        // Multi-hop greedy traversal pass across shaft junctions
        int currentY = startY;
        int hops = 0;
        float accumulatedDuration = 0.0f;
        float accumulatedEnergy = 0.0f;
        byte hazardRisk = 0;

        while (hops < VerticalTransitPlan.MaxHops)
        {
            int bestNextIndex = -1;
            int bestProgress = 0;
            float bestSegmentDuration = float.PositiveInfinity;
            VerticalTransitResult bestSegmentResult = default;

            for (int i = 0; i < _shaftCount; i++)
            {
                ref readonly var s = ref _shafts[i];

                if (direction == VerticalTransitDirection.Descending)
                {
                    // Must connect to currentY and reach downward
                    if (s.TopVoxelY >= currentY && s.BottomVoxelY < currentY)
                    {
                        int targetBottom = Math.Max(s.BottomVoxelY, goalY);
                        int progress = currentY - targetBottom;

                        VerticalShaftTransitEngine.EvaluateTransit(in s, direction, actorMassKg, out var res);
                        if (res.Traversable && !res.HasInjuryRisk && (progress > bestProgress || (progress == bestProgress && res.DurationSeconds < bestSegmentDuration)))
                        {
                            bestProgress = progress;
                            bestSegmentDuration = res.DurationSeconds;
                            bestNextIndex = i;
                            bestSegmentResult = res;
                        }
                    }
                }
                else
                {
                    // Must connect to currentY and reach upward
                    if (s.BottomVoxelY <= currentY && s.TopVoxelY > currentY)
                    {
                        int targetTop = Math.Min(s.TopVoxelY, goalY);
                        int progress = targetTop - currentY;

                        VerticalShaftTransitEngine.EvaluateTransit(in s, direction, actorMassKg, out var res);
                        if (res.Traversable && !res.HasInjuryRisk && (progress > bestProgress || (progress == bestProgress && res.DurationSeconds < bestSegmentDuration)))
                        {
                            bestProgress = progress;
                            bestSegmentDuration = res.DurationSeconds;
                            bestNextIndex = i;
                            bestSegmentResult = res;
                        }
                    }
                }
            }

            if (bestNextIndex < 0 || bestProgress <= 0)
                break; // No further traversable shafts found

            plan.ShaftIds[hops] = _shafts[bestNextIndex].ShaftId;
            hops++;
            accumulatedDuration += bestSegmentResult.DurationSeconds;
            accumulatedEnergy += bestSegmentResult.EnergyCostJoules;
            if (bestSegmentResult.NeedsBreath) hazardRisk = 1;

            currentY = direction == VerticalTransitDirection.Descending
                ? Math.Max(_shafts[bestNextIndex].BottomVoxelY, goalY)
                : Math.Min(_shafts[bestNextIndex].TopVoxelY, goalY);

            if (currentY == goalY)
            {
                plan.IsValid = 1;
                plan.HopCount = hops;
                plan.TotalDurationSeconds = accumulatedDuration;
                plan.TotalEnergyCostJoules = accumulatedEnergy;
                plan.HasHazardRisk = hazardRisk;
                return;
            }
        }

        // Could not reach goalY
        plan.IsValid = 0;
        plan.HopCount = hops;
        plan.TotalDurationSeconds = accumulatedDuration;
        plan.TotalEnergyCostJoules = accumulatedEnergy;
    }
}
