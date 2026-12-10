using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>Tuning values of the nomad route follower. All values come from sliders 861 to 866.</summary>
public readonly struct NomadRouteSettings
{
    /// <summary>Smallest gap between the rest and resume need values (need units; prevents a flip each tick).</summary>
    public const float NeedHysteresis = 0.1f;

    public int WaypointCount { get; }
    /// <summary>Distance between two waypoints, in crab strides.</summary>
    public float LegDistanceStrides { get; }
    /// <summary>Rise of the rest need while the crab walks, 1/s.</summary>
    public float FatiguePerSecond { get; }
    /// <summary>Fall of the rest need while the crab rests, 1/s.</summary>
    public float RecoveryPerSecond { get; }
    /// <summary>The crab stops for a rest when the need reaches this value.</summary>
    public float RestThreshold { get; }
    /// <summary>The crab walks again when the need falls to this value.</summary>
    public float ResumeThreshold { get; }

    public NomadRouteSettings(int waypointCount, float legDistanceStrides, float fatiguePerSecond, float recoveryPerSecond,
        float restThreshold, float resumeThreshold)
    {
        WaypointCount = Math.Clamp(waypointCount, 2, NomadRouteFollower.MaxWaypoints);
        LegDistanceStrides = legDistanceStrides;
        FatiguePerSecond = fatiguePerSecond;
        RecoveryPerSecond = recoveryPerSecond;
        RestThreshold = restThreshold;
        // Resume must lie clearly below rest, or the crab would rest and walk on alternate ticks.
        ResumeThreshold = Math.Min(resumeThreshold, restThreshold - NeedHysteresis);
    }

    public static NomadRouteSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static NomadRouteSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new NomadRouteSettings(
            (int)MathF.Round(bank.GetSliderValue(SliderId.NomadWaypointCount)),
            bank.GetSliderValue(SliderId.NomadLegDistanceStrides),
            bank.GetSliderValue(SliderId.NomadFatiguePerSecond),
            bank.GetSliderValue(SliderId.NomadRecoveryPerSecond),
            bank.GetSliderValue(SliderId.NomadRestThreshold),
            bank.GetSliderValue(SliderId.NomadResumeThreshold));
    }
}

/// <summary>
/// Seed of the nomad AI for a <see cref="GiantCrabWalker"/>: a closed loop of waypoints made from a seed and the
/// terrain, and rest stops driven by one need value. Deterministic, zero heap allocation in <see cref="Step"/>.
/// </summary>
public sealed class NomadRouteFollower
{
    /// <summary>Buffer capacity of the waypoint array.</summary>
    public const int MaxWaypoints = 16;
    // Candidate headings tried for each waypoint before the route keeps the flattest one (search budget).
    private const int CandidatesPerWaypoint = 8;
    private const float Dt = SimulationConstants.FixedMicroDeltaTime;

    private readonly Vector3[] _waypoints = new Vector3[MaxWaypoints];
    private readonly NomadRouteSettings _settings;

    public GiantCrabWalker Crab { get; }
    public int WaypointCount { get; }
    public ReadOnlySpan<Vector3> Waypoints => _waypoints.AsSpan(0, WaypointCount);
    public int CurrentWaypoint { get; private set; }
    public int WaypointsReached { get; private set; }
    /// <summary>Waypoints given up because the crab was blocked.</summary>
    public int WaypointsSkipped { get; private set; }
    /// <summary>Gait cycles of blocked travel before the nomad skips to the next waypoint (no slider id is free in block 850-869).</summary>
    public const int BlockedCyclesBeforeSkip = 2;
    /// <summary>Rest need in [0, 1].</summary>
    public float Need { get; private set; }
    public bool IsResting { get; private set; }
    public int RestStops { get; private set; }

    public NomadRouteFollower(GiantCrabWalker crab, IVoxelVolume world, ulong seed, in NomadRouteSettings settings)
    {
        ArgumentNullException.ThrowIfNull(crab);
        ArgumentNullException.ThrowIfNull(world);
        Crab = crab;
        _settings = settings;
        WaypointCount = settings.WaypointCount;

        // Waypoints: from the crab start, each leg goes one leg distance in a seeded heading. Of a few seeded
        // candidates, the route keeps the one with the smallest climb, so the loop follows the gentle terrain.
        var rng = new DeterministicPrng(seed);
        float legDistance = settings.LegDistanceStrides * crab.StrideLength;
        Vector3 at = crab.BodyCenter;
        float heading = crab.Heading;
        float hipY = at.Y;
        for (int i = 0; i < WaypointCount; i++)
        {
            float bestClimb = float.MaxValue;
            Vector3 best = at;
            float bestHeading = heading;
            for (int c = 0; c < CandidatesPerWaypoint; c++)
            {
                // A loop turns 2π in WaypointCount legs; the seed adds up to ± half a leg turn.
                float turn = MathF.Tau / WaypointCount * (1f + (rng.NextFloat01() - 0.5f));
                float h = heading + turn;
                float x = at.X + MathF.Sin(h) * legDistance, z = at.Z + MathF.Cos(h) * legDistance;
                if (!crab.TryGetTerrainTop(world, x, z, hipY, out float top)) continue;
                if (world.GetVoxel((int)MathF.Floor(x), (int)top, (int)MathF.Floor(z)).IsFluid) continue; // a lake bed is no waypoint
                float climb = MathF.Abs(top - (hipY - crab.BodyHeightAboveFeet));
                if (climb < bestClimb)
                {
                    bestClimb = climb;
                    best = new Vector3(x, top, z);
                    bestHeading = h;
                }
            }
            _waypoints[i] = best;
            at = best;
            heading = bestHeading;
            hipY = best.Y + crab.BodyHeightAboveFeet;
        }
        crab.SetGoal(_waypoints[0]);
    }

    /// <summary>Advances the nomad one 60 Hz tick: needs, rest stops, waypoint changes, then the crab gait.</summary>
    public void Step(IVoxelVolume world)
    {
        if (IsResting)
        {
            Need = MathF.Max(0f, Need - _settings.RecoveryPerSecond * Dt);
            if (Need <= _settings.ResumeThreshold)
            {
                IsResting = false;
                Crab.SetGoal(_waypoints[CurrentWaypoint]);
            }
        }
        else
        {
            Need = MathF.Min(1f, Need + _settings.FatiguePerSecond * Dt);
            if (Need >= _settings.RestThreshold)
            {
                IsResting = true;
                RestStops++;
                Crab.Halt();
            }
            else if (Crab.BlockedTicks >= BlockedCyclesBeforeSkip * Crab.CycleTicks)
            {
                // The way is blocked (cliff, chasm, deep water): give up this waypoint and walk to the next one.
                WaypointsSkipped++;
                CurrentWaypoint = (CurrentWaypoint + 1) % WaypointCount;
                Crab.SetGoal(_waypoints[CurrentWaypoint]);
            }
            else if (Crab.Arrived)
            {
                WaypointsReached++;
                CurrentWaypoint = (CurrentWaypoint + 1) % WaypointCount;
                Crab.SetGoal(_waypoints[CurrentWaypoint]);
            }
        }

        Crab.Step(world);
    }
}
