// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Ecology
// File: CavernLizardEcologyEngine.cs
// Purpose: Rain World-inspired Subterranean Cavern Lizard Dynamic Food Web,
//          Wall-Climbing Mechanics, Acoustic Vibration Sensing & Predator
//          Verlet Carcass Drag Kinematics.
//          0-byte steady-state GC allocation across 60Hz discrete ticks.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology
{
    /// <summary>
    /// Discrete species taxonomy of Rain World-inspired cavern lizards.
    /// </summary>
    public enum CavernLizardKind : byte
    {
        None = 0,
        PinkClimber = 1,    // Agile vertical wall-climbing stalker
        GreenArmored = 2,   // Heavy armored brawler, immune to minor strikes
        RedApex = 3,        // Lethal subterranean apex predator with extreme bite force
        CyanLeaper = 4      // Gas-jet leaping cavern ambush predator
    }

    /// <summary>
    /// Active behavioral state of a cavern lizard.
    /// </summary>
    public enum CavernLizardBehavior : byte
    {
        Patrolling = 0,
        StalkingScent = 1,
        VerticalClimbing = 2,
        LethalLunge = 3,
        BiteLatchedDrag = 4,
        FleeingApex = 5
    }

    /// <summary>
    /// Blittable unmanaged state tracking an individual cavern lizard.
    /// Pack = 4, 64 bytes exact.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct CavernLizardState
    {
        /// <summary>Current 3D world position in meters.</summary>
        public Vector3 Position;               // 12 bytes

        /// <summary>Current 3D kinematic velocity in m/s.</summary>
        public Vector3 Velocity;               // 12 bytes

        /// <summary>World position of currently dragged prey carcass.</summary>
        public Vector3 DraggedPreyPosition;     // 12 bytes

        /// <summary>Yaw heading angle in radians.</summary>
        public float HeadingRad;               // 4 bytes

        /// <summary>Pitch angle in radians (positive when looking/climbing up).</summary>
        public float PitchRad;                 // 4 bytes

        /// <summary>Current clamping jaw bite force in Newtons.</summary>
        public float JawBiteForceNewtons;      // 4 bytes

        /// <summary>Continuous metabolic stamina slider [0.0 to 1.0].</summary>
        public float Stamina;                  // 4 bytes

        /// <summary>Entity ID of actively tracked prey/hostile target (0 = none).</summary>
        public uint TargetEntityId;            // 4 bytes

        /// <summary>Unique entity ID for this lizard.</summary>
        public uint EntityId;                  // 4 bytes

        /// <summary>Species kind of this lizard.</summary>
        public CavernLizardKind Kind;          // 1 byte

        /// <summary>Current active behavior.</summary>
        public CavernLizardBehavior Behavior;  // 1 byte

        /// <summary>1 if actively clinging or climbing vertical voxel surfaces, 0 otherwise.</summary>
        public byte IsWallClimbing;            // 1 byte

        /// <summary>1 if jaw is actively clamped onto prey, 0 otherwise.</summary>
        public byte IsBiteLatched;             // 1 byte

        public readonly bool HasLatchedPrey => IsBiteLatched == 1 && TargetEntityId != 0;
        public readonly bool IsApexPredator => Kind == CavernLizardKind.RedApex;
    }

    /// <summary>
    /// Unmanaged 48-byte Recipe 3 Continuous Somatic Sensory Gradient Field.
    /// Encodes local spatial gradients of prey scent, thermal flux, flood moisture hazard,
    /// and seismic vibration so creatures flow down steepest somatic reward gradients without
    /// discrete state-machine threshold ladders. 0-byte GC allocation.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 48)]
    public readonly struct SomaticSensoryField
    {
        public readonly Vector3 PreyScentGradient;    // Points toward higher prey scent concentration
        public readonly Vector3 ThermalHazardGradient;// Points toward extreme heat/magma danger
        public readonly Vector3 FloodHazardGradient;  // Points toward deeper water / submersion danger
        public readonly Vector3 SeismicGradient;      // Points toward tremor / cave-in vibration source

        public SomaticSensoryField(
            Vector3 preyScentGradient,
            Vector3 thermalHazardGradient,
            Vector3 floodHazardGradient,
            Vector3 seismicGradient)
        {
            PreyScentGradient = preyScentGradient;
            ThermalHazardGradient = thermalHazardGradient;
            FloodHazardGradient = floodHazardGradient;
            SeismicGradient = seismicGradient;
        }
    }

    /// <summary>
    /// Unmanaged input gradients for Recipe 3 Continuous Somatic Sensory Gradient Field.
    /// Eliminates brittle discrete state-transition ladders in creature AI.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct SomaticSensoryStimulus
    {
        public Vector3 PreyPotentialGradient;     // Negative toward prey (attractive well)
        public Vector3 ThermalPotentialGradient;  // Points away from comfort zone
        public Vector3 FloodPotentialGradient;    // Points toward rising water (negative grad => upward +Y flee)
        public Vector3 SeismicPotentialGradient;  // Points toward tremor epicenter (negative grad => lateral flee)
        public float PreyWeight;
        public float ThermalWeight;
        public float FloodWeight;
        public float SeismicWeight;

        public static SomaticSensoryStimulus DefaultWeights => new()
        {
            PreyWeight = 1.0f,
            ThermalWeight = 0.65f,
            FloodWeight = 3.2f,
            SeismicWeight = 2.8f
        };
    }

    /// <summary>
    /// Unmanaged 32-byte Recipe 3 Continuous Somatic Locomotion Output.
    /// F_locomotion = -grad(w_prey*Phi_prey + w_thermal*Phi_temp + w_flood*Phi_flood + w_seismic*Phi_seismic).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 32)]
    public readonly struct SomaticSensoryGradientResult
    {
        public readonly Vector3 LocomotionForce;        // 12 bytes
        public readonly Vector3 DesiredHeadingDir;      // 12 bytes
        public readonly float DominantUrgency;          // 4 bytes
        public readonly float HazardRepulsionMagnitude; // 4 bytes

        public SomaticSensoryGradientResult(
            Vector3 locomotionForce,
            Vector3 desiredHeadingDir,
            float dominantUrgency,
            float hazardRepulsionMagnitude)
        {
            LocomotionForce = locomotionForce;
            DesiredHeadingDir = desiredHeadingDir;
            DominantUrgency = dominantUrgency;
            HazardRepulsionMagnitude = hazardRepulsionMagnitude;
        }
    }

    /// <summary>
    /// Pure C# Subterranean Cavern Lizard Simulation & Drag Kinematics Engine.
    /// Strictly complies with Law I (0-byte GC alloc, discrete 60Hz ticks, pure C#).
    /// </summary>
    public static class CavernLizardEcologyEngine
    {
        public const float Gravity = 9.81f;
        public const float DefaultBiteLatchDistance = 1.35f;
        public const float MaxDragConstraintLength = 1.40f;

        /// <summary>
        /// Recipe 3 Continuous Somatic Potential Gradient Descent:
        /// F_locomotion = w_prey * grad(Phi_prey) - w_thermal * grad(Phi_temp) - w_flood * grad(Phi_flood) - w_seismic * grad(Phi_seismic).
        /// Produces smooth, continuous stalking, flood evacuation, thermal recoil, and tremor flight
        /// with zero discrete state-machine distance cutoffs and 0-byte GC.
        /// </summary>
        public static Vector3 EvaluateContinuousSomaticForce(
            in SomaticSensoryField field,
            float stamina01,
            float preyWeight = 1.8f,
            float thermalWeight = 2.6f,
            float floodWeight = 3.2f,
            float seismicWeight = 2.4f)
        {
            // Hungry/rested predators weight prey stronger; low-stamina lizards prioritize hazard survival
            float effectivePreyW = preyWeight * (0.35f + 0.65f * Math.Clamp(stamina01, 0.0f, 1.0f));
            Vector3 force =
                (field.PreyScentGradient * effectivePreyW) -
                (field.ThermalHazardGradient * thermalWeight) -
                (field.FloodHazardGradient * floodWeight) -
                (field.SeismicGradient * seismicWeight);

            // Natural upward buoyancy escape bias when flood gradient pushes from below/sides
            float floodMag = field.FloodHazardGradient.Length();
            if (floodMag > 0.01f)
            {
                force.Y += floodMag * floodWeight * 0.65f;
            }

            return force;
        }

        /// <summary>
        /// Steps a cavern lizard strictly via Recipe 3 continuous somatic gradient descent (0-byte GC).
        /// Smoothly updates heading, pitch, velocity, and position without discrete state-transition ladders.
        /// </summary>
        public static void StepLizardSomaticGradientTick(
            ref CavernLizardState lizard,
            in SomaticSensoryField field,
            float dt = 1.0f / 60.0f)
        {
            Vector3 force = EvaluateContinuousSomaticForce(in field, lizard.Stamina);
            float maxSpeed = lizard.Kind == CavernLizardKind.RedApex ? 7.2f : 5.4f;

            // Smooth exponential velocity relaxation toward somatic force vector
            float forceMag = force.Length();
            Vector3 targetVel = forceMag > 1e-4f
                ? (force / forceMag) * MathF.Min(maxSpeed, forceMag * 2.2f)
                : Vector3.Zero;

            float blend = Math.Clamp(dt * 8.0f, 0.0f, 1.0f);
            lizard.Velocity = Vector3.Lerp(lizard.Velocity, targetVel, blend);
            lizard.Position += lizard.Velocity * dt;

            float horizSpeed = MathF.Sqrt(lizard.Velocity.X * lizard.Velocity.X + lizard.Velocity.Z * lizard.Velocity.Z);
            if (horizSpeed > 0.05f)
            {
                lizard.HeadingRad = MathF.Atan2(lizard.Velocity.X, lizard.Velocity.Z);
                lizard.PitchRad = MathF.Atan2(lizard.Velocity.Y, horizSpeed);
            }
        }

        /// <summary>
        /// Creates a default initialized lizard state.
        /// </summary>
        public static CavernLizardState CreateLizard(uint entityId, CavernLizardKind kind, Vector3 position, float headingRad = 0.0f)
        {
            float biteForce = kind switch
            {
                CavernLizardKind.RedApex => 1250.0f,
                CavernLizardKind.GreenArmored => 650.0f,
                CavernLizardKind.PinkClimber => 380.0f,
                CavernLizardKind.CyanLeaper => 420.0f,
                _ => 300.0f
            };

            return new CavernLizardState
            {
                EntityId = entityId,
                Kind = kind,
                Position = position,
                Velocity = Vector3.Zero,
                DraggedPreyPosition = position,
                HeadingRad = headingRad,
                PitchRad = 0.0f,
                JawBiteForceNewtons = biteForce,
                Stamina = 1.0f,
                TargetEntityId = 0,
                Behavior = CavernLizardBehavior.Patrolling,
                IsWallClimbing = 0,
                IsBiteLatched = 0
            };
        }

        /// <summary>
        /// Steps lizard 60Hz discrete micro-tick kinematics and food-web behaviors.
        /// 0-byte steady-state GC allocation.
        /// </summary>
        public static void StepLizardMicroTick(
            ref CavernLizardState lizard,
            in Vector3 targetPreyPos,
            bool hasValidPreyTarget,
            bool isNearVerticalWall,
            float dt = 1.0f / 60.0f)
        {
            // 1. Evaluate Prey Stalking & Wall Climbing Decision Tree
            if (hasValidPreyTarget)
            {
                Vector3 toPrey = targetPreyPos - lizard.Position;
                float distSq = toPrey.LengthSquared();
                float dist = MathF.Sqrt(distSq);

                if (dist > 0.05f)
                {
                    lizard.HeadingRad = MathF.Atan2(toPrey.X, toPrey.Z);
                    lizard.PitchRad = MathF.Atan2(toPrey.Y, MathF.Sqrt(toPrey.X * toPrey.X + toPrey.Z * toPrey.Z));
                }

                // Pink lizards climb vertical walls if prey is elevated and a wall is adjacent
                if (lizard.Kind == CavernLizardKind.PinkClimber && isNearVerticalWall && toPrey.Y > 0.5f)
                {
                    lizard.IsWallClimbing = 1;
                    lizard.Behavior = CavernLizardBehavior.VerticalClimbing;
                }
                else
                {
                    lizard.IsWallClimbing = 0;
                }

                // Check bite latching threshold
                if (dist <= DefaultBiteLatchDistance && lizard.IsBiteLatched == 0)
                {
                    lizard.IsBiteLatched = 1;
                    lizard.Behavior = CavernLizardBehavior.BiteLatchedDrag;
                    lizard.DraggedPreyPosition = targetPreyPos;
                }
                else if (lizard.IsBiteLatched == 0 && lizard.IsWallClimbing == 0)
                {
                    lizard.Behavior = dist <= 4.0f ? CavernLizardBehavior.LethalLunge : CavernLizardBehavior.StalkingScent;
                }
            }
            else
            {
                lizard.IsWallClimbing = 0;
                lizard.Behavior = CavernLizardBehavior.Patrolling;
            }

            // 2. Kinematic Velocity Update
            float speed = lizard.Behavior switch
            {
                CavernLizardBehavior.LethalLunge => lizard.Kind == CavernLizardKind.RedApex ? 7.5f : 6.0f,
                CavernLizardBehavior.StalkingScent => 3.2f,
                CavernLizardBehavior.VerticalClimbing => 2.8f,
                CavernLizardBehavior.BiteLatchedDrag => 1.8f, // Slower due to prey carcass drag resistance
                _ => 1.4f
            };

            Vector3 desiredDir = Vector3.Zero;
            if (hasValidPreyTarget)
            {
                Vector3 diff = targetPreyPos - lizard.Position;
                float d = diff.Length();
                if (d > 0.01f) desiredDir = diff / d;
            }
            else
            {
                desiredDir = new Vector3(MathF.Sin(lizard.HeadingRad), 0.0f, MathF.Cos(lizard.HeadingRad));
            }

            // If climbing wall, apply vertical ascent velocity against gravity
            if (lizard.IsWallClimbing == 1)
            {
                lizard.Velocity = new Vector3(desiredDir.X * speed * 0.5f, 2.5f, desiredDir.Z * speed * 0.5f);
            }
            else
            {
                // Ground locomotion with gravity
                lizard.Velocity = new Vector3(desiredDir.X * speed, lizard.Velocity.Y - Gravity * dt, desiredDir.Z * speed);
                if (lizard.Velocity.Y < -15.0f) lizard.Velocity = new Vector3(lizard.Velocity.X, -15.0f, lizard.Velocity.Z);
            }

            lizard.Position += lizard.Velocity * dt;

            // 3. Verlet Carcass Drag Distance Constraint
            if (lizard.IsBiteLatched == 1)
            {
                SolveVerletDragConstraint(ref lizard.DraggedPreyPosition, lizard.Position, MaxDragConstraintLength, dt);
            }
            else
            {
                lizard.DraggedPreyPosition = lizard.Position;
            }
        }

        /// <summary>
        /// Solves a stiff Verlet distance constraint pulling the prey carcass toward lizard jaws.
        /// Guarantees that ||preyPos - mouthPos|| <= maxCableLength without oscillation or NaN.
        /// 0-byte GC alloc.
        /// </summary>
        public static void SolveVerletDragConstraint(
            ref Vector3 preyPos,
            in Vector3 mouthPos,
            float maxCableLength,
            float dt)
        {
            Vector3 delta = preyPos - mouthPos;
            float dist = delta.Length();

            if (dist > maxCableLength && dist > 0.0001f)
            {
                Vector3 n = delta / dist;
                // Stiff projection: clamp prey position to cable perimeter
                preyPos = mouthPos + n * maxCableLength;
            }

            // Apply slight ground friction damping to dragged carcass
            Vector3 groundDrag = (mouthPos - preyPos) * (12.0f * dt);
            preyPos += new Vector3(groundDrag.X, 0.0f, groundDrag.Z);
        }

        /// <summary>
        /// Resolves trophic predatory hierarchy between two cavern organisms.
        /// Returns true if predator actively attacks and consumes target.
        /// </summary>
        public static bool CanPredate(CavernLizardKind predator, CavernLizardKind prey)
        {
            if (predator == CavernLizardKind.RedApex)
            {
                // Red apex preys on Green, Pink, and Cyan
                return prey != CavernLizardKind.RedApex && prey != CavernLizardKind.None;
            }

            if (predator == CavernLizardKind.GreenArmored)
            {
                // Green armored attacks Pink or Cyan if cornered, but leaves Red alone
                return prey == CavernLizardKind.PinkClimber;
            }

            return false;
        }

        /// <summary>
        /// Recipe 3: Evaluates continuous potential gradient descent across prey, thermal, flood, and
        /// seismic sensory fields with zero state-transition ladders and 0-byte GC allocation.
        /// F_locomotion = -(w_prey*gradPhi_prey + w_temp*gradPhi_temp + w_flood*gradPhi_flood + w_seis*gradPhi_seis).
        /// </summary>
        public static SomaticSensoryGradientResult EvaluateSomaticSensoryGradient(in SomaticSensoryStimulus stimulus)
        {
            Vector3 preyTerm = stimulus.PreyPotentialGradient * stimulus.PreyWeight;
            Vector3 thermalTerm = stimulus.ThermalPotentialGradient * stimulus.ThermalWeight;
            Vector3 floodTerm = stimulus.FloodPotentialGradient * stimulus.FloodWeight;
            Vector3 seismicTerm = stimulus.SeismicPotentialGradient * stimulus.SeismicWeight;

            Vector3 totalGrad = preyTerm + thermalTerm + floodTerm + seismicTerm;
            Vector3 force = -totalGrad;
            float mag = force.Length();
            Vector3 dir = mag > 1e-5f ? force / mag : Vector3.Zero;
            float hazardMag = (floodTerm + seismicTerm).Length();

            return new SomaticSensoryGradientResult(force, dir, mag, hazardMag);
        }
    }
}
