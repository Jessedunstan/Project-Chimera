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
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Genetics;
using Chimera.Core.Micro.Psychology;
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
    /// Unified somatic behavior modes shared across Chimera.Core creature engines.
    /// </summary>
    public enum CreatureBehaviorMode : byte
    {
        Patrolling = 0,
        Foraging = 1,
        Hunting = 2,
        Resting = 3,
        Fleeing = 4
    }

    /// <summary>
    /// Unmanaged, blittable somatic, circadian, and genetic multiplier state (64 bytes, 0-byte GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct CreatureSomaticState
    {
        // Somatic Homeostasis
        public float Hunger01;
        public float Fatigue01;
        public float Fear01;
        public float Stamina01;
        public float CircadianActivity01;

        // Genetic Multipliers (derivable from MultiSpeciesGenome or DwarfGenome)
        public float MetabolismScale;
        public float SpeedScale;
        public float SizeScale;
        public float AggressionScale;

        // Trophic Biomass Consumption Telemetry
        public float LastConsumedBiomassKg;
        public float TotalConsumedBiomassKg;
        public float PendingBiomassDeltaKg;
        public ulong LastFedMicroTick;

        // Mode & Circadian Flags
        public CreatureBehaviorMode BehaviorMode;
        public byte IsNocturnal;
        public byte IsCarnivore;
        public byte IsSleeping;

        public static CreatureSomaticState Create(
            uint genomeSeed,
            bool isNocturnal,
            bool isCarnivore,
            float initialHunger01 = 0.25f,
            float initialDaylight01 = 1.0f)
        {
            uint h = genomeSeed ^ 0x9E3779B9u;
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;

            float metab = 0.85f + ((h & 0xFF) / 255.0f) * 0.30f;
            float speed = 0.88f + (((h >> 8) & 0xFF) / 255.0f) * 0.26f;
            float size = 0.85f + (((h >> 16) & 0xFF) / 255.0f) * 0.32f;
            float aggr = 0.80f + (((h >> 24) & 0xFF) / 255.0f) * 0.40f;

            float d = Math.Clamp(initialDaylight01, 0.0f, 1.0f);
            float initialCircadian = isNocturnal
                ? Math.Clamp(1.0f - d * 0.85f, 0.15f, 1.0f)
                : Math.Clamp(0.15f + d * 0.85f, 0.15f, 1.0f);

            return new CreatureSomaticState
            {
                Hunger01 = Math.Clamp(initialHunger01, 0.0f, 1.0f),
                Fatigue01 = 0.10f,
                Fear01 = 0.0f,
                Stamina01 = 1.0f,
                CircadianActivity01 = initialCircadian,
                MetabolismScale = metab,
                SpeedScale = speed,
                SizeScale = size,
                AggressionScale = aggr,
                LastConsumedBiomassKg = 0.0f,
                TotalConsumedBiomassKg = 0.0f,
                PendingBiomassDeltaKg = 0.0f,
                LastFedMicroTick = 0,
                BehaviorMode = CreatureBehaviorMode.Patrolling,
                IsNocturnal = isNocturnal ? (byte)1 : (byte)0,
                IsCarnivore = isCarnivore ? (byte)1 : (byte)0,
                IsSleeping = 0
            };
        }

        public static CreatureSomaticState FromMultiSpeciesGenome(
            in MultiSpeciesGenome genome,
            bool isNocturnal,
            bool isCarnivore,
            float initialHunger01 = 0.25f,
            float initialDaylight01 = 1.0f)
        {
            var s = Create((uint)(genome.LineageHash ^ 0xA5A5A5A5UL), isNocturnal, isCarnivore, initialHunger01, initialDaylight01);
            s.ApplyGenome(in genome);
            return s;
        }

        public static CreatureSomaticState FromDwarfGenome(
            in DwarfGenome genome,
            bool isNocturnal,
            bool isCarnivore,
            float initialHunger01 = 0.25f,
            float initialDaylight01 = 1.0f)
        {
            var s = Create((uint)(genome.LineageHash ^ 0x5A5A5A5AUL), isNocturnal, isCarnivore, initialHunger01, initialDaylight01);
            s.ApplyGenome(in genome);
            return s;
        }

        public void ApplyGenome(in MultiSpeciesGenome genome)
        {
            MetabolismScale = Math.Clamp(genome.MetabolicRate / MathF.Max(0.25f, genome.CaloricEfficiency), 0.35f, 3.0f);
            SpeedScale = Math.Clamp(0.75f + 0.50f * genome.MuscleFastTwitchRatio + 0.15f * genome.Stature, 0.50f, 2.20f);
            SizeScale = Math.Clamp(genome.Stature * MathF.Cbrt(MathF.Max(0.2f, genome.BoneDensity)), 0.40f, 2.80f);
            AggressionScale = Math.Clamp(
                0.65f + 0.45f * genome.MuscleFastTwitchRatio + (genome.KeratinPlateThickness * 0.02f) + (genome.SensoryPitOrganSensitivity * 0.15f),
                0.40f,
                2.50f);
        }

        public void ApplyGenome(in DwarfGenome genome)
        {
            MetabolismScale = Math.Clamp(genome.MetabolicRate / MathF.Max(0.25f, genome.CaloricEfficiency), 0.35f, 3.0f);
            SpeedScale = Math.Clamp(1.0f + (genome.CaloricEfficiency - 1.0f) * 0.35f - (genome.PainSensitivity - 1.0f) * 0.10f, 0.60f, 1.80f);
            SizeScale = Math.Clamp(0.90f + 0.10f * genome.CaloricEfficiency, 0.70f, 1.50f);
            AggressionScale = Math.Clamp(1.0f + (1.0f - genome.ConformityWeight) * 0.40f - (genome.PainSensitivity - 1.0f) * 0.20f, 0.40f, 2.00f);
        }

        public void StepSomatic(
            ulong microTickIndex,
            float dt,
            float daylight01 = 1.0f,
            bool isExerting = false,
            bool hasTarget = false,
            float threatLevel01 = 0.0f)
        {
            if (dt <= 0.0f) return;

            float d = Math.Clamp(daylight01, 0.0f, 1.0f);
            if (threatLevel01 > Fear01)
            {
                Fear01 = Math.Clamp(Fear01 + (threatLevel01 - Fear01) * Math.Clamp(dt * 4.0f, 0.0f, 1.0f), 0.0f, 1.0f);
            }
            else
            {
                Fear01 = Math.Clamp(Fear01 - 0.06f * dt, 0.0f, 1.0f);
            }

            // Nocturnal creatures surge at night/dusk; diurnal creatures surge in daylight and roost when dark & fatigued
            float targetCircadian = IsNocturnal != 0
                ? Math.Clamp(1.0f - d * 0.85f, 0.15f, 1.0f)
                : Math.Clamp(0.15f + d * 0.85f, 0.15f, 1.0f);

            CircadianActivity01 += (targetCircadian - CircadianActivity01) * Math.Clamp(dt * 1.5f, 0.0f, 1.0f);

            bool offCycle = IsNocturnal == 0 ? (d < 0.35f) : (d > 0.68f);
            bool needsSleep = (offCycle && (Fatigue01 > 0.35f || Hunger01 < 0.72f)) || Fatigue01 >= 0.85f;
            bool sleeping = needsSleep && Fear01 < 0.45f && !isExerting;

            IsSleeping = sleeping ? (byte)1 : (byte)0;

            float metab = Math.Clamp(MetabolismScale, 0.35f, 3.0f);
            float burnMul = sleeping ? 0.35f : (isExerting ? 1.85f : 1.0f);
            Hunger01 = Math.Clamp(Hunger01 + 0.0014f * metab * burnMul * dt, 0.0f, 1.0f);

            if (sleeping)
            {
                Fatigue01 = Math.Clamp(Fatigue01 - 0.032f * dt, 0.0f, 1.0f);
                Stamina01 = Math.Clamp(Stamina01 + 0.095f * dt, 0.0f, 1.0f);
                BehaviorMode = CreatureBehaviorMode.Resting;
            }
            else
            {
                float fatigueDelta = isExerting ? (0.012f * metab) : (0.0025f * metab);
                Fatigue01 = Math.Clamp(Fatigue01 + fatigueDelta * dt, 0.0f, 1.0f);

                float staminaDelta = isExerting ? (-0.065f * metab / MathF.Max(0.5f, SpeedScale)) : 0.045f;
                Stamina01 = Math.Clamp(Stamina01 + staminaDelta * dt, 0.0f, 1.0f);

                if (Fear01 > 0.55f)
                {
                    BehaviorMode = CreatureBehaviorMode.Fleeing;
                }
                else if (Hunger01 > 0.42f || (hasTarget && IsCarnivore != 0))
                {
                    BehaviorMode = IsCarnivore != 0 ? CreatureBehaviorMode.Hunting : CreatureBehaviorMode.Foraging;
                }
                else if (Hunger01 > 0.25f)
                {
                    BehaviorMode = CreatureBehaviorMode.Foraging;
                }
                else
                {
                    BehaviorMode = CreatureBehaviorMode.Patrolling;
                }
            }

            _ = microTickIndex;
        }

        /// <summary>
        /// Consumes real prey or flora biomass (optionally harvesting from <see cref="FoodWebEcosystem"/>)
        /// and restores Hunger01 and Stamina01 proportionally to body mass. Returns actual biomass consumed in kg.
        /// </summary>
        public float ConsumePreyBiomass(
            float requestedBiomassKg,
            float consumerMassKg,
            FoodWebEcosystem? foodWeb = null,
            string? predatorSpeciesId = null,
            string? preySpeciesId = null,
            TrophicLevel fallbackPreyLevel = TrophicLevel.PrimaryConsumer,
            ulong microTickIndex = 0)
        {
            if (requestedBiomassKg <= 0.0f) return 0.0f;

            float harvested = requestedBiomassKg;
            if (foodWeb != null)
            {
                harvested = !string.IsNullOrEmpty(preySpeciesId)
                    ? foodWeb.ConsumePreyBiomass(predatorSpeciesId, preySpeciesId, requestedBiomassKg)
                    : foodWeb.ConsumeByTrophicLevel(fallbackPreyLevel, requestedBiomassKg, predatorSpeciesId);
            }

            if (harvested <= 0.0f) return 0.0f;

            float satiationRatio = Math.Clamp(harvested / MathF.Max(0.5f, consumerMassKg * 0.20f), 0.01f, 1.0f);
            Hunger01 = Math.Clamp(Hunger01 - satiationRatio, 0.0f, 1.0f);
            Stamina01 = Math.Clamp(Stamina01 + satiationRatio * 0.65f, 0.0f, 1.0f);
            Fatigue01 = Math.Clamp(Fatigue01 - satiationRatio * 0.12f, 0.0f, 1.0f);

            LastConsumedBiomassKg = harvested;
            TotalConsumedBiomassKg += harvested;
            PendingBiomassDeltaKg += harvested;
            LastFedMicroTick = microTickIndex;
            return harvested;
        }

        public float DrainBiomassDeltaKg()
        {
            float d = PendingBiomassDeltaKg;
            PendingBiomassDeltaKg = 0.0f;
            return d;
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
        /// Steps a cavern lizard with full somatic circadian homeostasis and continuous sensory gradient descent.
        /// </summary>
        public static void StepLizardSomaticGradientTick(
            ref CavernLizardState lizard,
            ref CreatureSomaticState somatic,
            in SomaticSensoryField field,
            ulong microTickIndex,
            float daylight01 = 1.0f,
            float dt = 1.0f / 60.0f)
        {
            float hazardThreat = Math.Clamp(
                (field.ThermalHazardGradient.Length() + field.FloodHazardGradient.Length() + field.SeismicGradient.Length()) * 0.25f,
                0.0f,
                1.0f);
            bool hasPreySignal = field.PreyScentGradient.LengthSquared() > 0.001f;
            somatic.StepSomatic(microTickIndex, dt, daylight01, isExerting: lizard.Velocity.LengthSquared() > 1.0f, hasTarget: hasPreySignal, threatLevel01: hazardThreat);
            lizard.Stamina = somatic.Stamina01;

            float preyWeight = 1.8f * somatic.AggressionScale * (0.4f + 0.6f * somatic.CircadianActivity01) * (0.5f + somatic.Hunger01);
            Vector3 force = EvaluateContinuousSomaticForce(in field, somatic.Stamina01, preyWeight: preyWeight);
            float baseMaxSpeed = lizard.Kind == CavernLizardKind.RedApex ? 7.2f : 5.4f;
            float maxSpeed = baseMaxSpeed * somatic.SpeedScale * (somatic.BehaviorMode == CreatureBehaviorMode.Resting ? 0.25f : (0.55f + 0.45f * somatic.CircadianActivity01));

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
        /// Creates a nocturnal carnivorous somatic state for a cavern lizard, optionally bound to a MultiSpeciesGenome.
        /// </summary>
        public static CreatureSomaticState CreateLizardSomatic(
            CavernLizardKind kind,
            uint seed = 0x112A8D0u,
            in MultiSpeciesGenome? genome = null,
            float initialDaylight01 = 1.0f)
        {
            CreatureSomaticState s = genome.HasValue
                ? CreatureSomaticState.FromMultiSpeciesGenome(genome.Value, isNocturnal: true, isCarnivore: true, initialHunger01: 0.35f, initialDaylight01: initialDaylight01)
                : CreatureSomaticState.Create(seed ^ (uint)kind, isNocturnal: true, isCarnivore: true, initialHunger01: 0.35f, initialDaylight01: initialDaylight01);

            if (!genome.HasValue)
            {
                s.SizeScale = kind switch
                {
                    CavernLizardKind.RedApex => 1.35f,
                    CavernLizardKind.GreenArmored => 1.25f,
                    CavernLizardKind.PinkClimber => 0.90f,
                    CavernLizardKind.CyanLeaper => 0.95f,
                    _ => 1.0f
                };
                s.AggressionScale = kind switch
                {
                    CavernLizardKind.RedApex => 1.55f,
                    CavernLizardKind.GreenArmored => 1.15f,
                    _ => 1.0f
                };
            }

            return s;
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
        /// Steps lizard 60Hz discrete micro-tick kinematics and food-web behaviors with full somatic loop,
        /// nocturnal circadian surge, and real prey biomass consumption. 0-byte steady-state GC allocation.
        /// </summary>
        public static void StepLizardMicroTick(
            ref CavernLizardState lizard,
            ref CreatureSomaticState somatic,
            ulong microTickIndex,
            in Vector3 targetPreyPos,
            bool hasValidPreyTarget,
            bool isNearVerticalWall,
            float daylight01 = 1.0f,
            float availablePreyBiomassKg = 8.0f,
            FoodWebEcosystem? foodWeb = null,
            string? preySpeciesId = null,
            float dt = 1.0f / 60.0f)
        {
            bool isExerting = lizard.Behavior == CavernLizardBehavior.LethalLunge ||
                              lizard.Behavior == CavernLizardBehavior.VerticalClimbing ||
                              lizard.Behavior == CavernLizardBehavior.BiteLatchedDrag;
            somatic.StepSomatic(microTickIndex, dt, daylight01, isExerting, hasValidPreyTarget);
            lizard.Stamina = somatic.Stamina01;

            bool restingDormant = somatic.BehaviorMode == CreatureBehaviorMode.Resting && lizard.IsBiteLatched == 0;
            bool effectiveHasPrey = hasValidPreyTarget && (!restingDormant || somatic.Hunger01 >= 0.72f);

            StepLizardMicroTickCore(ref lizard, in targetPreyPos, effectiveHasPrey, isNearVerticalWall, dt, somatic.SpeedScale * (restingDormant ? 0.25f : (0.55f + 0.55f * somatic.CircadianActivity01)));

            // Real prey consumption while bite-latched onto carcass
            if (lizard.IsBiteLatched == 1 && somatic.Hunger01 > 0.08f && (microTickIndex % 30UL) == 0UL)
            {
                float lizardMassKg = lizard.Kind switch
                {
                    CavernLizardKind.RedApex => 55.0f,
                    CavernLizardKind.GreenArmored => 62.0f,
                    _ => 32.0f
                } * somatic.SizeScale;
                float bitePortionKg = MathF.Min(availablePreyBiomassKg, 1.25f * somatic.SizeScale);
                string predatorId = lizard.Kind.ToString();
                somatic.ConsumePreyBiomass(bitePortionKg, lizardMassKg, foodWeb, predatorId, preySpeciesId, TrophicLevel.PrimaryConsumer, microTickIndex);
                lizard.Stamina = somatic.Stamina01;
            }
        }

        /// <summary>
        /// Steps lizard 60Hz discrete micro-tick kinematics and food-web behaviors (backward-compatible overload).
        /// 0-byte steady-state GC allocation.
        /// </summary>
        public static void StepLizardMicroTick(
            ref CavernLizardState lizard,
            in Vector3 targetPreyPos,
            bool hasValidPreyTarget,
            bool isNearVerticalWall,
            float dt = 1.0f / 60.0f)
        {
            StepLizardMicroTickCore(ref lizard, in targetPreyPos, hasValidPreyTarget, isNearVerticalWall, dt, 1.0f);
        }

        private static void StepLizardMicroTickCore(
            ref CavernLizardState lizard,
            in Vector3 targetPreyPos,
            bool hasValidPreyTarget,
            bool isNearVerticalWall,
            float dt,
            float speedMultiplier)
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
            float speed = (lizard.Behavior switch
            {
                CavernLizardBehavior.LethalLunge => lizard.Kind == CavernLizardKind.RedApex ? 7.5f : 6.0f,
                CavernLizardBehavior.StalkingScent => 3.2f,
                CavernLizardBehavior.VerticalClimbing => 2.8f,
                CavernLizardBehavior.BiteLatchedDrag => 1.8f, // Slower due to prey carcass drag resistance
                _ => 1.4f
            }) * Math.Clamp(speedMultiplier, 0.2f, 2.5f);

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
