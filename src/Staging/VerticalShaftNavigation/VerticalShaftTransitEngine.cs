using System;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.VerticalShaftNavigation;

/// <summary>
/// Continuous Physical Transit Evaluator for Subterranean Vertical Shafts.
/// Enforces discrete 60Hz tick determinism, unmanaged struct allocations (0-byte GC delta),
/// and authentic Dwarf Fortress / Minecraft kinetic mechanics (gravity chutes with fluid cushions,
/// helical spiral stair inclines, and ladder climb fatigue).
/// </summary>
public static class VerticalShaftTransitEngine
{
    public const float GravityConstant = 9.81f; // m/s^2 (Law V compliant physics constant)
    public const float DefaultActorMassKg = 80.0f; // Standard adult dwarf or human mass
    public const float SafeImpactThresholdNewtons = 4500.0f; // Max non-damaging normal deceleration force

    /// <summary>
    /// Evaluates the physical travel duration, energy expenditure, and injury hazards
    /// for traversing a multi-level vertical shaft in a specified direction.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EvaluateTransit(
        in VerticalShaftDescriptor shaft,
        VerticalTransitDirection direction,
        float actorMassKg,
        out VerticalTransitResult result)
    {
        result = default;
        float heightMeters = (float)shaft.HeightVoxels;

        // Zero height means instant arrival
        if (heightMeters <= 0.05f)
        {
            result.DurationSeconds = 0.01f;
            result.EnergyCostJoules = 0.0f;
            result.IsTraversable = 1;
            return;
        }

        // Atmosphere check: Magma is impassable to organic living actors
        if (shaft.Atmosphere == ShaftAtmosphereState.MagmaSubmerged)
        {
            result.IsTraversable = 0;
            result.CausesBluntInjury = 1;
            return;
        }

        // Flooded water changes transit physics entirely to vertical swimming
        if (shaft.Atmosphere == ShaftAtmosphereState.FloodedWater)
        {
            EvaluateFloodedSwimming(heightMeters, direction, actorMassKg, ref result);
            return;
        }

        switch (shaft.Modality)
        {
            case VerticalShaftModality.GravityChuteWaterBrake:
                EvaluateGravityChute(heightMeters, direction, actorMassKg, shaft.WaterCushionDepthMeters, ref result);
                break;

            case VerticalShaftModality.Ladder:
                EvaluateLadder(heightMeters, direction, actorMassKg, shaft.StructuralWearPercent, ref result);
                break;

            case VerticalShaftModality.SpiralStaircase:
                EvaluateSpiralStaircase(heightMeters, direction, actorMassKg, shaft.CrossSectionWidth, ref result);
                break;

            case VerticalShaftModality.MechanicalHoist:
                EvaluateMechanicalHoist(heightMeters, direction, shaft.HoistSpeedMetersPerSec, ref result);
                break;

            case VerticalShaftModality.FreeClimbRope:
                EvaluateRopeClimb(heightMeters, direction, actorMassKg, ref result);
                break;

            default:
                result.IsTraversable = 0;
                break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateGravityChute(
        float heightMeters,
        VerticalTransitDirection direction,
        float massKg,
        byte waterCushionDepth,
        ref VerticalTransitResult result)
    {
        // Physics Invariant: Gravity chutes are strictly UNIDIRECTIONAL (down only)
        if (direction == VerticalTransitDirection.Ascending)
        {
            result.IsTraversable = 0;
            result.DurationSeconds = float.PositiveInfinity;
            return;
        }

        // Freefall kinematics: v = sqrt(2 * g * h), t = sqrt(2 * h / g)
        float terminalVelocity = MathF.Sqrt(2.0f * GravityConstant * heightMeters);
        float fallTime = MathF.Sqrt((2.0f * heightMeters) / GravityConstant);

        result.TerminalVelocityMps = terminalVelocity;
        result.DurationSeconds = fallTime;
        result.EnergyCostJoules = 0.0f; // Zero metabolic expenditure during passive freefall
        result.IsTraversable = 1;

        // Fluid brake deceleration check
        float cushionDepth = (float)waterCushionDepth;
        if (cushionDepth >= 2.0f)
        {
            // Safe hydrodynamic immersion: water displacement and viscous drag provide effective fluid compliance
            float effectiveDecelDistance = cushionDepth * 3.6f;
            float decel = (terminalVelocity * terminalVelocity) / (2.0f * effectiveDecelDistance);
            float impactForce = massKg * decel;
            result.ImpactForceNewtons = impactForce;
            result.CausesBluntInjury = (byte)(impactForce > SafeImpactThresholdNewtons ? 1 : 0);
            result.DurationSeconds += 0.8f; // Recovery splash and wade out
        }
        else if (cushionDepth >= 1.0f)
        {
            // Shallow puddle: severe deceleration shock
            float effectiveDecelDistance = cushionDepth * 1.5f;
            float decel = (terminalVelocity * terminalVelocity) / (2.0f * effectiveDecelDistance);
            float impactForce = massKg * decel;
            result.ImpactForceNewtons = impactForce;
            result.CausesBluntInjury = 1; // Sprained ankles or fracture
            result.DurationSeconds += 1.5f;
        }
        else
        {
            // Zero water: direct bedrock cratering impact
            float bedrockDecel = (terminalVelocity * terminalVelocity) / (2.0f * 0.05f); // 5cm body compaction
            result.ImpactForceNewtons = massKg * bedrockDecel;
            result.CausesBluntInjury = 1; // Fatal blunt impact
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateLadder(
        float heightMeters,
        VerticalTransitDirection direction,
        float massKg,
        float wearPercent,
        ref VerticalTransitResult result)
    {
        result.IsTraversable = 1;

        if (direction == VerticalTransitDirection.Ascending)
        {
            // Climbing rate: ~1.15 m/s, degraded by wear
            float climbSpeed = MathF.Max(0.5f, 1.15f * (1.0f - wearPercent * 0.35f));
            result.DurationSeconds = heightMeters / climbSpeed;
            result.TerminalVelocityMps = climbSpeed;

            // Metabolic work: W = m * g * h / efficiency (humanoid climbing efficiency ~ 0.22)
            result.EnergyCostJoules = (massKg * GravityConstant * heightMeters) / 0.22f;
        }
        else
        {
            // Controlled ladder descent / stile slide: ~2.4 m/s
            float slideSpeed = MathF.Max(1.0f, 2.40f * (1.0f - wearPercent * 0.25f));
            result.DurationSeconds = heightMeters / slideSpeed;
            result.TerminalVelocityMps = slideSpeed;

            // Eccentric braking energy: ~25% of positive work
            result.EnergyCostJoules = (massKg * GravityConstant * heightMeters) * 0.25f;
        }

        result.ImpactForceNewtons = 0.0f;
        result.CausesBluntInjury = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateSpiralStaircase(
        float heightMeters,
        VerticalTransitDirection direction,
        float massKg,
        byte width,
        ref VerticalTransitResult result)
    {
        result.IsTraversable = 1;

        // Helical geometry: radius based on shaft width, 1 full turn every 2.5m vertical
        float radius = MathF.Max(1.0f, width * 0.5f);
        float turns = heightMeters / 2.5f;
        float horizontalPath = turns * (2.0f * MathF.PI * radius);
        float totalWalkDistance = MathF.Sqrt(heightMeters * heightMeters + horizontalPath * horizontalPath);

        if (direction == VerticalTransitDirection.Ascending)
        {
            float walkSpeed = 1.85f; // m/s along continuous incline
            result.DurationSeconds = totalWalkDistance / walkSpeed;
            result.TerminalVelocityMps = walkSpeed;
            result.EnergyCostJoules = (massKg * GravityConstant * heightMeters) / 0.35f;
        }
        else
        {
            float walkSpeed = 2.25f; // Descending steps
            result.DurationSeconds = totalWalkDistance / walkSpeed;
            result.TerminalVelocityMps = walkSpeed;
            result.EnergyCostJoules = (massKg * GravityConstant * heightMeters) * 0.15f;
        }

        result.ImpactForceNewtons = 0.0f;
        result.CausesBluntInjury = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateMechanicalHoist(
        float heightMeters,
        VerticalTransitDirection direction,
        float hoistSpeed,
        ref VerticalTransitResult result)
    {
        result.IsTraversable = 1;
        float speed = MathF.Max(1.0f, hoistSpeed);
        result.DurationSeconds = heightMeters / speed;
        result.TerminalVelocityMps = speed;
        result.EnergyCostJoules = 50.0f; // Minimal pawn energy (standing on platform)
        result.ImpactForceNewtons = 0.0f;
        result.CausesBluntInjury = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateRopeClimb(
        float heightMeters,
        VerticalTransitDirection direction,
        float massKg,
        ref VerticalTransitResult result)
    {
        result.IsTraversable = 1;

        if (direction == VerticalTransitDirection.Ascending)
        {
            float climbSpeed = 0.65f; // Grueling hand-over-hand rope ascent
            result.DurationSeconds = heightMeters / climbSpeed;
            result.TerminalVelocityMps = climbSpeed;
            result.EnergyCostJoules = (massKg * GravityConstant * heightMeters) / 0.15f;
        }
        else
        {
            float descentSpeed = 1.65f; // Rappel / controlled friction slide
            result.DurationSeconds = heightMeters / descentSpeed;
            result.TerminalVelocityMps = descentSpeed;
            result.EnergyCostJoules = (massKg * GravityConstant * heightMeters) * 0.20f;
        }

        result.ImpactForceNewtons = 0.0f;
        result.CausesBluntInjury = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateFloodedSwimming(
        float heightMeters,
        VerticalTransitDirection direction,
        float massKg,
        ref VerticalTransitResult result)
    {
        float swimSpeed = direction == VerticalTransitDirection.Ascending ? 0.85f : 0.70f;
        float duration = heightMeters / swimSpeed;

        result.IsTraversable = 1;
        result.DurationSeconds = duration;
        result.TerminalVelocityMps = swimSpeed;
        result.EnergyCostJoules = 450.0f * duration; // Swimming power ~450W
        result.RequiresBreathHolding = 1;
        result.ImpactForceNewtons = 0.0f;

        // If submerged duration exceeds typical breath capacity (30s), injury/drowning risk occurs
        if (duration > 30.0f)
        {
            result.CausesBluntInjury = 1; // Asphyxiation / drowning marker
        }
    }
}
