using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.Navigation;

/// <summary>
/// Zero-heap-allocation 3D voxel pathfinding steering controller.
/// Connects dynamic creature agents to <see cref="VoxelPathfinder"/> using pre-allocated buffers.
/// Operates at 60Hz discrete micro-ticks with zero steady-state heap allocations.
/// </summary>
public sealed class ZeroAllocPathfinderSteering
{
    public const int MaxWaypoints = 256;
    public const float DefaultReachDistance = 0.6f;

    private readonly Vector3[] _waypointBuffer = new Vector3[MaxWaypoints];
    private int _waypointCount;
    private int _currentWaypointIndex;
    private Vector3 _currentTarget;
    private bool _hasActivePath;
    private ulong _lastPathTick;

    public bool HasActivePath => _hasActivePath;
    public int RemainingWaypoints => _hasActivePath ? Math.Max(0, _waypointCount - _currentWaypointIndex) : 0;
    public Vector3 CurrentTarget => _currentTarget;
    public ulong LastPathTick => _lastPathTick;

    /// <summary>
    /// Resolves the nearest valid stand position foot block for a given spatial position.
    /// Checks foot block at Floor(pos) or Floor(pos.Y - 1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ResolveFootBlock(IVoxelVolume volume, Vector3 position)
    {
        ArgumentNullException.ThrowIfNull(volume);
        int x = (int)MathF.Floor(position.X);
        int y = (int)MathF.Floor(position.Y);
        int z = (int)MathF.Floor(position.Z);

        if (VoxelPathfinder.IsValidStandPosition(volume, x, y, z))
        {
            return new Vector3(x, y, z);
        }

        if (VoxelPathfinder.IsValidStandPosition(volume, x, y - 1, z))
        {
            return new Vector3(x, y - 1, z);
        }

        if (VoxelPathfinder.IsValidStandPosition(volume, x, y + 1, z))
        {
            return new Vector3(x, y + 1, z);
        }

        // If surface blocks were excavated below the nominal position, search downward to the actual solid floor
        for (int dy = 2; dy <= 24; dy++)
        {
            if (VoxelPathfinder.IsValidStandPosition(volume, x, y - dy, z))
            {
                return new Vector3(x, y - dy, z);
            }
        }

        return new Vector3(x, y, z);
    }

    /// <summary>
    /// Computes a new 3D path to <paramref name="destination"/> using the provided pathfinder and voxel volume.
    /// Copies waypoints directly into the pre-allocated internal buffer with zero allocations.
    /// </summary>
    public bool RequestPath(
        VoxelPathfinder pathfinder,
        IVoxelVolume volume,
        Vector3 currentPosition,
        Vector3 destination,
        ulong currentTick,
        int maxSteps = 512)
    {
        ArgumentNullException.ThrowIfNull(pathfinder);
        ArgumentNullException.ThrowIfNull(volume);

        Vector3 startFoot = ResolveFootBlock(volume, currentPosition);
        Vector3 destFoot = ResolveFootBlock(volume, destination);

        var result = pathfinder.FindPath(volume, startFoot, destFoot, maxSteps);
        if (!result.Success || result.WaypointCount == 0)
        {
            _hasActivePath = false;
            _waypointCount = 0;
            _currentWaypointIndex = 0;
            return false;
        }

        int copyCount = Math.Min(result.WaypointCount, MaxWaypoints);
        result.Waypoints.Slice(0, copyCount).CopyTo(_waypointBuffer.AsSpan(0, copyCount));

        _waypointCount = copyCount;
        _currentWaypointIndex = 0;
        _currentTarget = destination;
        _hasActivePath = true;
        _lastPathTick = currentTick;
        return true;
    }

    /// <summary>
    /// Advances navigation by 1 discrete 60Hz micro-tick.
    /// Calculates desired velocity towards current waypoint and advances waypoint index upon arrival.
    /// Returns velocity vector in meters per second.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 StepSteering(
        Vector3 currentPosition,
        float moveSpeedUnitsPerSec,
        float reachRadius = DefaultReachDistance)
    {
        if (!_hasActivePath || _currentWaypointIndex >= _waypointCount)
        {
            _hasActivePath = false;
            return Vector3.Zero;
        }

        Vector3 targetWaypoint = _waypointBuffer[_currentWaypointIndex];
        // Waypoint (X, Y, Z) is the solid foot block; standing surface is Y + 1.0f
        Vector3 targetCenter = new(targetWaypoint.X + 0.5f, targetWaypoint.Y + 1.0f, targetWaypoint.Z + 0.5f);

        Vector3 diff = targetCenter - currentPosition;
        float horizontalDistSq = (diff.X * diff.X) + (diff.Z * diff.Z);

        // Advance to next waypoint if reached horizontally and within step height
        if (horizontalDistSq <= (reachRadius * reachRadius) && MathF.Abs(diff.Y) <= 1.5f)
        {
            _currentWaypointIndex++;
            if (_currentWaypointIndex >= _waypointCount)
            {
                _hasActivePath = false;
                return Vector3.Zero;
            }

            targetWaypoint = _waypointBuffer[_currentWaypointIndex];
            targetCenter = new(targetWaypoint.X + 0.5f, targetWaypoint.Y + 1.0f, targetWaypoint.Z + 0.5f);
            diff = targetCenter - currentPosition;
        }

        float horizontalLen = MathF.Sqrt((diff.X * diff.X) + (diff.Z * diff.Z));
        if (horizontalLen < 1e-4f)
        {
            // At horizontal target, adjust Y if needed
            float vy = Math.Clamp(diff.Y, -moveSpeedUnitsPerSec, moveSpeedUnitsPerSec);
            return new Vector3(0.0f, vy, 0.0f);
        }

        float invLen = 1.0f / horizontalLen;
        float vx = diff.X * invLen * moveSpeedUnitsPerSec;
        float vz = diff.Z * invLen * moveSpeedUnitsPerSec;
        float vyStep = Math.Clamp(diff.Y * 4.0f, -moveSpeedUnitsPerSec, moveSpeedUnitsPerSec);

        return new Vector3(vx, vyStep, vz);
    }

    /// <summary>
    /// Cancels active path navigation immediately.
    /// </summary>
    public void CancelPath()
    {
        _hasActivePath = false;
        _waypointCount = 0;
        _currentWaypointIndex = 0;
    }
}
