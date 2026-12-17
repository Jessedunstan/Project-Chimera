using System;
using System.Numerics;
using Chimera.Core.Common;

namespace Chimera.Core.Presentation;

/// <summary>
/// Pure C# 60Hz Collision-Free Flying Photographer / Robotics Camera Navigator.
/// Flies around a target subject to frame a 3/4 hero composition while guaranteeing
/// the camera NEVER moves through solid objects or terrain. Zero steady-state allocations.
/// </summary>
public sealed class FlyingPhotographerEngine
{
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime;
    private Vector3 _position;
    private Vector3 _velocity;
    private float _orbitAngleRad = 0.65f; // ~37 deg 3/4 hero angle

    public Vector3 Position => _position;
    public Vector3 Velocity => _velocity;

    public void ResetAt(Vector3 startPos)
    {
        _position = startPos;
        _velocity = Vector3.Zero;
    }

    /// <summary>
    /// Steps the flying photographer toward an ideal 3/4 hero vantage around <paramref name="targetPos"/>,
    /// probing <paramref name="isSolidAt"/> so it never enters or passes through solid voxels.
    /// </summary>
    public void StepMicroTick(
        Vector3 targetPos,
        float desiredDistanceMeters,
        float desiredHeightOffsetMeters,
        Func<Vector3, bool> isSolidAt)
    {
        // Ideal 3/4 hero vantage
        Vector3 ideal = targetPos + new Vector3(
            MathF.Cos(_orbitAngleRad) * desiredDistanceMeters,
            desiredHeightOffsetMeters,
            MathF.Sin(_orbitAngleRad) * desiredDistanceMeters);

        Vector3 toIdeal = ideal - _position;
        float dist = toIdeal.Length();
        Vector3 desiredVel = dist > 0.05f ? (toIdeal / dist) * MathF.Min(12.0f, dist * 2.5f) : Vector3.Zero;
        _velocity = Vector3.Lerp(_velocity, desiredVel, 0.18f);

        Vector3 nextPos = _position + _velocity * FixedDt;

        // Collision-free guard: never move through solid objects
        if (!isSolidAt(nextPos) && !isSolidAt(nextPos + new Vector3(0f, 0.4f, 0f)))
        {
            _position = nextPos;
        }
        else
        {
            // Slide upward/laterally to clear obstacle and rotate orbit angle
            Vector3 upEscape = _position + new Vector3(0f, 2.5f * FixedDt, 0f);
            if (!isSolidAt(upEscape))
            {
                _position = upEscape;
            }
            _velocity = Vector3.Zero;
            _orbitAngleRad = (_orbitAngleRad + 0.35f) % (MathF.PI * 2.0f);
        }
    }
}
