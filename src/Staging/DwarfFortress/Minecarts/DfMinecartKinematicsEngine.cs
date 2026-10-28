using System;
using System.Numerics;

namespace Chimera.Staging.DwarfFortress.Minecarts;

/// <summary>
/// Deterministic 60Hz kinematics engine for Dwarf Fortress Minecarts.
/// Models slope gravity acceleration, friction stops, powered rollers, centrifugal derailments,
/// and high-velocity ballistic impacts. Zero heap allocations.
/// </summary>
public sealed class DfMinecartKinematicsEngine
{
    private const float EarthGravity = 9.81f;
    private const float FixedDeltaTime = 0.01666667f; // 60 Hz discrete timestep
    private const float CriticalDerailmentSpeed = 18.0f; // m/s (~18 voxels/sec)

    public int TotalDerailments { get; private set; }
    public int TotalKineticCollisions { get; private set; }

    /// <summary>
    /// Evaluates a single discrete 60Hz micro-tick step for a minecart.
    /// </summary>
    /// <param name="cart">Reference to the minecart struct.</param>
    /// <param name="currentTrack">Track type at the cart's current voxel coordinate.</param>
    /// <param name="isRollerPowered">Whether powered rollers on this track have active mechanical power.</param>
    /// <param name="frictionMultiplier">Continuous slider tuning track friction.</param>
    public void StepCart(
        ref DfMinecart cart,
        DfTrackType currentTrack,
        bool isRollerPowered = true,
        float frictionMultiplier = 1.0f)
    {
        if (cart.IsDerailed)
        {
            StepBallisticFlight(ref cart);
            return;
        }

        // 1. Friction Retardation
        float baseFriction = currentTrack switch
        {
            DfTrackType.FrictionStopLowest => 0.15f,
            DfTrackType.FrictionStopMedium => 0.50f,
            DfTrackType.FrictionStopHighest => 1.50f,
            _ => 0.005f // Standard iron rail rolling resistance
        };

        float effectiveFriction = baseFriction * Math.Clamp(frictionMultiplier, 0.1f, 3.0f);
        float speed = cart.Speed;

        if (speed > 0.001f)
        {
            float speedLoss = effectiveFriction * EarthGravity * FixedDeltaTime;
            float newSpeed = MathF.Max(0.0f, speed - speedLoss);
            cart.Velocity = Vector3.Normalize(cart.Velocity) * newSpeed;
        }

        // 2. Gravity Down-Slopes
        switch (currentTrack)
        {
            case DfTrackType.SlopeDownNorth:
                cart.Velocity.Z -= (EarthGravity * 0.707f) * FixedDeltaTime;
                break;
            case DfTrackType.SlopeDownSouth:
                cart.Velocity.Z += (EarthGravity * 0.707f) * FixedDeltaTime;
                break;
            case DfTrackType.SlopeDownEast:
                cart.Velocity.X += (EarthGravity * 0.707f) * FixedDeltaTime;
                break;
            case DfTrackType.SlopeDownWest:
                cart.Velocity.X -= (EarthGravity * 0.707f) * FixedDeltaTime;
                break;
        }

        // 3. Powered Rollers (kinetic injection)
        if (isRollerPowered)
        {
            if (currentTrack == DfTrackType.PoweredRollerEast)
            {
                cart.Velocity.X = MathF.Min(15.0f, cart.Velocity.X + 8.0f * FixedDeltaTime);
            }
            else if (currentTrack == DfTrackType.PoweredRollerNorth)
            {
                cart.Velocity.Z = MathF.Max(-15.0f, cart.Velocity.Z - 8.0f * FixedDeltaTime);
            }
        }

        // 4. Curved Tracks & Derailment Check
        if (IsCurvedTrack(currentTrack))
        {
            float currentSpeed = cart.Speed;

            // Centrifugal force check: excessive velocity jumps the rail!
            if (currentSpeed > CriticalDerailmentSpeed)
            {
                cart.IsDerailed = true;
                TotalDerailments++;
                // Add upward bounce component upon jumping the track
                cart.Velocity.Y += currentSpeed * 0.25f;
                return;
            }

            // Normal guided 90-degree redirection
            RedirectOnCurve(ref cart, currentTrack);
        }

        // 5. Update Guided Position
        cart.Position += cart.Velocity * FixedDeltaTime;
    }

    private void StepBallisticFlight(ref DfMinecart cart)
    {
        // Apply 3D gravity acceleration
        cart.Velocity.Y -= EarthGravity * FixedDeltaTime;

        // Apply slight aerodynamic drag
        cart.Velocity *= 0.998f;

        cart.Position += cart.Velocity * FixedDeltaTime;

        // Ground impact check: cart strikes floor (y <= 0)
        if (cart.Position.Y <= 0.0f)
        {
            cart.Position.Y = 0.0f;
            TotalKineticCollisions++;

            // Ground friction stops forward motion
            cart.Velocity.X *= 0.4f;
            cart.Velocity.Z *= 0.4f;
            cart.Velocity.Y = 0.0f;

            if (cart.Velocity.LengthSquared() < 0.1f)
            {
                cart.Velocity = Vector3.Zero;
            }
        }
    }

    private static bool IsCurvedTrack(DfTrackType track) =>
        track == DfTrackType.TurnNorthEast ||
        track == DfTrackType.TurnNorthWest ||
        track == DfTrackType.TurnSouthEast ||
        track == DfTrackType.TurnSouthWest;

    private static void RedirectOnCurve(ref DfMinecart cart, DfTrackType curve)
    {
        float speed = cart.Speed;
        if (speed < 0.001f) return;

        switch (curve)
        {
            case DfTrackType.TurnNorthEast:
                // Moving North -> turns East; Moving West -> turns South
                if (cart.Velocity.Z < -0.1f) cart.Velocity = new Vector3(speed, 0, 0);
                else if (cart.Velocity.X < -0.1f) cart.Velocity = new Vector3(0, 0, speed);
                break;

            case DfTrackType.TurnNorthWest:
                // Moving North -> turns West; Moving East -> turns South
                if (cart.Velocity.Z < -0.1f) cart.Velocity = new Vector3(-speed, 0, 0);
                else if (cart.Velocity.X > 0.1f) cart.Velocity = new Vector3(0, 0, speed);
                break;

            case DfTrackType.TurnSouthEast:
                // Moving South -> turns East; Moving West -> turns North
                if (cart.Velocity.Z > 0.1f) cart.Velocity = new Vector3(speed, 0, 0);
                else if (cart.Velocity.X < -0.1f) cart.Velocity = new Vector3(0, 0, -speed);
                break;

            case DfTrackType.TurnSouthWest:
                // Moving South -> turns West; Moving East -> turns North
                if (cart.Velocity.Z > 0.1f) cart.Velocity = new Vector3(-speed, 0, 0);
                else if (cart.Velocity.X > 0.1f) cart.Velocity = new Vector3(0, 0, -speed);
                break;
        }
    }
}
