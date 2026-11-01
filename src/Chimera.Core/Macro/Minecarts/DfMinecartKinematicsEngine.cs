using System;
using System.Numerics;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Minecarts;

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

    /// <summary>
    /// Evaluates 3D swept AABB collisions between a moving minecart and entities (heroes, dwarves, creatures).
    /// Applies momentum transfer, kinetic impulse, vertical ragdoll loft, and damage shear stress.
    /// Zero heap allocations.
    /// </summary>
    public void EvaluateEntityCollisions(
        ref DfMinecart cart,
        Span<KinematicBodyState> entityBodies,
        ReadOnlySpan<float> entityMassesKg,
        Span<DfMinecartCollisionEvent> outCollisions,
        out int collisionCount)
    {
        collisionCount = 0;
        if (cart.Speed < 0.05f) return;

        Aabb cartBounds = cart.Bounds;

        for (int i = 0; i < entityBodies.Length; i++)
        {
            ref KinematicBodyState entity = ref entityBodies[i];
            Aabb entityBounds = entity.Bounds;

            if (cartBounds.Intersects(in entityBounds))
            {
                Vector3 relativeVelocity = cart.Velocity - entity.Velocity;
                float relativeSpeed = relativeVelocity.Length();
                if (relativeSpeed < 0.1f) continue;

                float entityMass = (i < entityMassesKg.Length && entityMassesKg[i] > 1.0f) ? entityMassesKg[i] : 70.0f; // Default 70kg dwarf/humanoid
                float cartMass = cart.TotalMassKg;

                // Reduced mass mu = (m1 * m2) / (m1 + m2)
                float reducedMass = (cartMass * entityMass) / (cartMass + entityMass);
                const float restitution = 0.45f; // Semi-elastic bumper strike

                float impulseMagnitude = (1.0f + restitution) * reducedMass * relativeSpeed;
                Vector3 collisionNormal = Vector3.Normalize(relativeVelocity);
                Vector3 impulseVector = collisionNormal * impulseMagnitude;

                // Dwarf Fortress Ragdoll Toss: add vertical loft proportional to horizontal strike force
                Vector3 knockbackVelocity = (impulseVector / entityMass);
                knockbackVelocity.Y += MathF.Min(12.0f, relativeSpeed * 0.4f);

                // Transfer impulse to entity
                entity.Velocity += knockbackVelocity;

                // Decelerate minecart along strike normal (conservation of momentum)
                Vector3 cartDecel = (impulseVector / cartMass);
                cart.Velocity.X -= cartDecel.X;
                cart.Velocity.Z -= cartDecel.Z;

                // Compute kinetic energy and shear stress tau = J / (A * dt)
                float impactEnergy = 0.5f * reducedMass * (relativeSpeed * relativeSpeed);
                const float contactAreaM2 = 0.35f; // Front bumper area
                const float contactDurationSec = 0.005f; // 5ms impact duration
                float shearStressKPa = (impulseMagnitude / (contactAreaM2 * contactDurationSec)) * 0.001f;

                // Derailment check: striking a massive target (> 250kg e.g. forgotten beast) at high speed can derail the cart
                bool causedDerailment = false;
                if (entityMass > 250.0f && relativeSpeed > 10.0f)
                {
                    cart.IsDerailed = true;
                    TotalDerailments++;
                    causedDerailment = true;
                }

                bool causedPayloadEjection = false;
                if (cart.HasPayload && relativeSpeed > 12.0f)
                {
                    cart.HasPayload = false;
                    causedPayloadEjection = true;
                }

                TotalKineticCollisions++;

                Vector3 contactPoint = (cart.Position + entity.Position) * 0.5f;

                if (collisionCount < outCollisions.Length)
                {
                    outCollisions[collisionCount++] = new DfMinecartCollisionEvent(
                        cart.CartId,
                        i,
                        contactPoint,
                        impulseVector,
                        relativeSpeed,
                        impactEnergy,
                        shearStressKPa,
                        causedDerailment,
                        causedPayloadEjection);
                }
            }
        }
    }

    /// <summary>
    /// Evaluates forward bumper collision against solid voxels (e.g. wall crash, buffer stops).
    /// Decelerates cart, rebounds with restitution, triggers derailment or payload spill upon high-speed impact.
    /// Zero heap allocations.
    /// </summary>
    public void EvaluateVoxelCollisions(
        ref DfMinecart cart,
        VoxelWorld voxelWorld,
        out DfMinecartCollisionEvent wallCollision,
        out bool hitWall)
    {
        wallCollision = default;
        hitWall = false;

        float speed = cart.Speed;
        if (speed < 0.2f || voxelWorld == null) return;

        // Front bumper test point: 0.5m ahead of cart center in velocity direction
        Vector3 heading = Vector3.Normalize(cart.Velocity);
        Vector3 frontBumper = cart.Position + new Vector3(0, 0.4f, 0) + heading * 0.5f;

        int vx = (int)MathF.Floor(frontBumper.X);
        int vy = (int)MathF.Floor(frontBumper.Y);
        int vz = (int)MathF.Floor(frontBumper.Z);

        Voxel voxel = voxelWorld.GetVoxel(vx, vy, vz);
        if (voxel.IsSolid)
        {
            hitWall = true;
            TotalKineticCollisions++;

            float impactEnergy = cart.KineticEnergyJoules;
            float cartMass = cart.TotalMassKg;
            float impulseMagnitude = cart.Momentum * 1.2f; // Rebound impulse

            // Deceleration / Rebound
            cart.Velocity = -cart.Velocity * 0.2f; // Rebound with 20% restitution
            if (cart.Speed < 0.5f) cart.Velocity = Vector3.Zero;

            // Payload spill on high-speed crash
            bool causedPayloadEjection = false;
            if (cart.HasPayload && speed > 5.0f)
            {
                cart.HasPayload = false;
                causedPayloadEjection = true;
            }

            // Derailment on violent wall slam (> 14 m/s)
            bool causedDerailment = false;
            if (speed > 14.0f)
            {
                cart.IsDerailed = true;
                TotalDerailments++;
                causedDerailment = true;
            }

            const float bumperAreaM2 = 0.45f;
            const float impactDtSec = 0.005f;
            float shearStressKPa = (impulseMagnitude / (bumperAreaM2 * impactDtSec)) * 0.001f;

            wallCollision = new DfMinecartCollisionEvent(
                cart.CartId,
                -1, // Terrain/Voxel
                frontBumper,
                -heading * impulseMagnitude,
                speed,
                impactEnergy,
                shearStressKPa,
                causedDerailment,
                causedPayloadEjection);
        }
    }
}
