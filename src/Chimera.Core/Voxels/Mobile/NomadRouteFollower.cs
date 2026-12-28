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
    private int _blockedHysteresisTicks;
    private int _detourCooldownTicks;
    private int _detourTimerTicks;
    private int _lastDetourSign = 1;
    private bool _detourActive;
    private Vector3 _detourGoal;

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
        if (Crab.IsDirectSteering)
        {
            _blockedHysteresisTicks = 0;
            _detourCooldownTicks = 0;
            _detourTimerTicks = 0;
            _detourActive = false;
            Crab.Step(world);
            return;
        }

        if (IsResting)
        {
            Need = MathF.Max(0f, Need - _settings.RecoveryPerSecond * Dt);
            if (Need <= _settings.ResumeThreshold)
            {
                IsResting = false;
                _blockedHysteresisTicks = 0;
                _detourTimerTicks = 0;
                _detourActive = false;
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
                _blockedHysteresisTicks = 0;
                _detourTimerTicks = 0;
                _detourActive = false;
                Crab.Halt();
            }
            else
            {
                if (_detourCooldownTicks > 0) _detourCooldownTicks--;

                if (Crab.Blocked)
                {
                    Vector2 toGoal = new(Crab.Goal.X - Crab.BodyCenter.X, Crab.Goal.Z - Crab.BodyCenter.Z);
                    float goalAngle = MathF.Atan2(toGoal.X, toGoal.Y);
                    float angleErr = MathF.Abs(WrapAngle(goalAngle - Crab.Heading));
                    // Give turning-in-place extra room before treating a large yaw alignment as blocked
                    if (angleErr <= 0.55f || (Crab.BlockedTicks & 1) == 0)
                    {
                        _blockedHysteresisTicks++;
                    }
                }
                else if (_blockedHysteresisTicks > 0)
                {
                    _blockedHysteresisTicks--;
                }

                if (_detourActive)
                {
                    if (_detourTimerTicks > 0) _detourTimerTicks--;

                    if (Crab.Arrived)
                    {
                        _detourActive = false;
                        _detourTimerTicks = 0;
                        _detourCooldownTicks = Math.Max(1, Crab.CycleTicks / 2);
                        _blockedHysteresisTicks = 0;
                        Crab.SetGoal(_waypoints[CurrentWaypoint]);
                    }
                    else if (_blockedHysteresisTicks >= BlockedCyclesBeforeSkip * Crab.CycleTicks)
                    {
                        WaypointsSkipped++;
                        CurrentWaypoint = (CurrentWaypoint + 1) % WaypointCount;
                        _detourActive = false;
                        _detourTimerTicks = 0;
                        _blockedHysteresisTicks = 0;
                        _detourCooldownTicks = Crab.CycleTicks;
                        Crab.SetGoal(_waypoints[CurrentWaypoint]);
                    }
                    else if (_detourTimerTicks == 0)
                    {
                        _detourActive = false;
                        _blockedHysteresisTicks = 0;
                        _detourCooldownTicks = Crab.CycleTicks;
                        Crab.SetGoal(_waypoints[CurrentWaypoint]);
                    }
                }
                else if (_blockedHysteresisTicks >= Crab.CycleTicks && _detourCooldownTicks == 0 &&
                         TryPickClearanceDetour(world, out Vector3 detour))
                {
                    _detourActive = true;
                    _detourGoal = detour;
                    _detourTimerTicks = 4 * Crab.CycleTicks;
                    _blockedHysteresisTicks = 0;
                    Crab.SetGoal(_detourGoal);
                }
                else if (_blockedHysteresisTicks >= BlockedCyclesBeforeSkip * Crab.CycleTicks)
                {
                    WaypointsSkipped++;
                    CurrentWaypoint = (CurrentWaypoint + 1) % WaypointCount;
                    _detourActive = false;
                    _detourTimerTicks = 0;
                    _blockedHysteresisTicks = 0;
                    _detourCooldownTicks = Crab.CycleTicks;
                    Crab.SetGoal(_waypoints[CurrentWaypoint]);
                }
                else if (Crab.Arrived)
                {
                    WaypointsReached++;
                    CurrentWaypoint = (CurrentWaypoint + 1) % WaypointCount;
                    _blockedHysteresisTicks = 0;
                    Crab.SetGoal(_waypoints[CurrentWaypoint]);
                }
            }
        }

        Crab.Step(world);
    }

    private bool TryPickClearanceDetour(IVoxelVolume world, out Vector3 detour)
    {
        float probeDist = MathF.Max(Crab.StrideLength * 2.5f, 0.75f * _settings.LegDistanceStrides * Crab.StrideLength);
        float baseHeading = Crab.Heading;
        float bestClimb = float.MaxValue;
        detour = default;
        bool found = false;

        // Probe preferred turn side first, then opposite side, at 45 deg and 85 deg
        for (int pass = 0; pass < 4; pass++)
        {
            int sign = (pass & 1) == 0 ? _lastDetourSign : -_lastDetourSign;
            float angleMag = pass < 2 ? 0.7853982f : 1.4835298f; // 45 deg, 85 deg
            float h = baseHeading + sign * angleMag;
            float x = Crab.BodyCenter.X + MathF.Sin(h) * probeDist;
            float z = Crab.BodyCenter.Z + MathF.Cos(h) * probeDist;
            if (!Crab.TryGetTerrainTop(world, x, z, Crab.BodyCenter.Y, out float top)) continue;
            if (world.GetVoxel((int)MathF.Floor(x), (int)top, (int)MathF.Floor(z)).IsFluid) continue;
            float climb = MathF.Abs(top - (Crab.BodyCenter.Y - Crab.BodyHeightAboveFeet));
            if (climb > Crab.LegLength * 0.9f) continue;

            if (climb < bestClimb)
            {
                bestClimb = climb;
                detour = new Vector3(x, top, z);
                _lastDetourSign = sign;
                found = true;
                if (pass < 2) break; // prefer 45 deg smooth clearance if walkable
            }
        }

        return found;
    }

    private static float WrapAngle(float a)
    {
        while (a > MathF.PI) a -= 2f * MathF.PI;
        while (a < -MathF.PI) a += 2f * MathF.PI;
        return a;
    }
}
