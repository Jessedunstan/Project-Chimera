using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.Perception;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.Perception;

public enum ObservedEventKind : byte
{
    None = 0,
    CreatureDied = 1,
    AllyDowned = 2,
    FireStarted = 3,
    CombatClash = 4
}

/// <summary>
/// 64-bit Epistemic Belief Bitfield for 60Hz zero-token Theory of Mind / subjective belief tracking.
/// </summary>
[Flags]
public enum EpistemicBelief : ulong
{
    None                     = 0,
    CaveInImminent           = 1UL << 0,
    MagmaBreachNearby        = 1UL << 1,
    FoodDepleted             = 1UL << 2,
    HostilePredatorDetected  = 1UL << 3,
    OpenSkyReachable         = 1UL << 4,
    WaterContaminated        = 1UL << 5,
    LeaderDowned             = 1UL << 6,
    TavernGatheringActive    = 1UL << 7,
    QuartersStructurallySafe = 1UL << 8,
    ToolDamaged              = 1UL << 9,
    MudSiltTrapped           = 1UL << 10,
    SporeInfectionPresent    = 1UL << 11,
    RichesGoldVeinFound      = 1UL << 12,
    AllClearRelaxed          = 1UL << 13
}

/// <summary>
/// Unmanaged Epistemic Belief Mask for autonomous pawn Theory of Mind.
/// Pure C# bitwise operations evaluating what an agent subjectively believes has occurred.
/// Zero heap allocations, sub-nanosecond propagation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PawnBeliefMask
{
    public EpistemicBelief Beliefs;
    public ulong LastObservationTick;
    public float ConfidenceScore; // [0.0, 1.0]

    public static PawnBeliefMask Default => new() { Beliefs = EpistemicBelief.None, ConfidenceScore = 0.5f, LastObservationTick = 0 };

    public readonly bool Holds(EpistemicBelief belief) => (Beliefs & belief) != 0;

    public void SetBelief(EpistemicBelief belief, ulong currentTick)
    {
        Beliefs |= belief;
        LastObservationTick = currentTick;
    }

    public void ClearBelief(EpistemicBelief belief)
    {
        Beliefs &= ~belief;
    }

    /// <summary>
    /// Zero-token 60Hz Theory of Mind belief propagation between two pawns.
    /// Bitwise OR with confidence blending weighted by interpersonal relationship trust.
    /// </summary>
    public static void PropagateBelief(ref PawnBeliefMask listener, in PawnBeliefMask speaker, float relationshipTrust, ulong currentTick)
    {
        if (relationshipTrust <= 0.10f) return; // Disregard untrusted pawn gossip
        listener.Beliefs |= speaker.Beliefs;
        listener.ConfidenceScore = Math.Clamp(listener.ConfidenceScore * (1.0f - relationshipTrust) + speaker.ConfidenceScore * relationshipTrust, 0.0f, 1.0f);
        listener.LastObservationTick = currentTick;
    }
}

public readonly struct ObservedEventRecord
{
    public ObservedEventKind Kind { get; init; }
    public Vector3 Position { get; init; }
    public ulong TargetEntityId { get; init; }
    public bool IsHostile { get; init; }

    public ObservedEventRecord(ObservedEventKind kind, Vector3 position, ulong targetId = 0, bool isHostile = false)
    {
        Kind = kind;
        Position = position;
        TargetEntityId = targetId;
        IsHostile = isHostile;
    }
}

/// <summary>
/// Humanoid sensory perception controller combining bodily capacities (Sight, Hearing)
/// with 3D voxel line-of-sight occlusion and acoustic wall damping.
/// Zero steady-state heap allocations.
/// </summary>
public static class PawnSensoryPerception
{
    public const float BaselineVisionDistance = 25.0f;
    public const float DarknessVisionDistance = 5.0f;
    public const float BaselineFovDegrees = 110.0f;

    /// <summary>
    /// Evaluates if a pawn can see a target 3D coordinate through voxel terrain.
    /// Modulates vision distance and cone angle by the pawn's continuous Sight capacity and ambient light.
    /// </summary>
    public static bool CanPawnSeeTarget(
        IVoxelVolume volume,
        Vector3 pawnEyePos,
        Vector3 pawnForward,
        Vector3 targetPos,
        in PawnHealthSet health,
        float ambientLux = 1.0f,
        bool hasDragonEye = false)
    {
        health.CalculateCapacities(out _, out _, out _, out float sight, out _, out _, out _, out _);
        if (sight <= 0.05f) return false; // Blind

        // Calculate dynamic vision distance
        float maxDist = BaselineVisionDistance * sight;

        // Darkness attenuation (unless equipped with Dragon-Eye infravision jewel)
        if (ambientLux < 0.15f && !hasDragonEye)
        {
            maxDist = MathF.Min(maxDist, DarknessVisionDistance);
        }

        // Single eye reduces FOV cone
        float fovDegrees = BaselineFovDegrees * Math.Clamp(sight, 0.60f, 1.25f);

        return VoxelSensoryPerceptionEngine.CanSeeTarget(
            volume,
            pawnEyePos,
            pawnForward,
            targetPos,
            visionConeAngleDegrees: fovDegrees,
            maxVisionDistance: maxDist);
    }

    /// <summary>
    /// Evaluates if a pawn can hear an acoustic sound through voxel walls.
    /// Hearing threshold is modulated by the pawn's continuous Hearing capacity.
    /// </summary>
    public static bool CanPawnHearSound(
        IVoxelVolume volume,
        Vector3 pawnEarPos,
        Vector3 soundOrigin,
        float soundLoudness,
        in PawnHealthSet health)
    {
        health.CalculateCapacities(out _, out _, out _, out _, out float hearing, out _, out _, out _);
        if (hearing <= 0.05f) return false; // Deaf

        // Higher hearing capacity detects fainter sounds (lower threshold)
        float threshold = 0.05f / MathF.Max(0.1f, hearing);

        return VoxelSensoryPerceptionEngine.CanHearSound(
            volume,
            pawnEarPos,
            soundOrigin,
            soundLoudness,
            hearingThreshold: threshold);
    }

    /// <summary>
    /// Evaluates observable events within line of sight, converting witnessed horrors or victories
    /// into thought memories in the pawn's memory pool.
    /// </summary>
    public static void ObserveEvents(
        IVoxelVolume volume,
        Vector3 pawnEyePos,
        Vector3 pawnForward,
        ReadOnlySpan<ObservedEventRecord> events,
        in PawnHealthSet health,
        in TraitPsychologyProfile profile,
        ThoughtMemoryPool memoryPool,
        ulong currentTick,
        float ambientLux = 1.0f,
        bool hasDragonEye = false)
    {
        for (int i = 0; i < events.Length; i++)
        {
            ref readonly var evt = ref events[i];
            if (CanPawnSeeTarget(volume, pawnEyePos, pawnForward, evt.Position, in health, ambientLux, hasDragonEye))
            {
                switch (evt.Kind)
                {
                    case ObservedEventKind.CreatureDied:
                        if (evt.IsHostile)
                        {
                            // Defeated enemy: Bloodlust rejoices
                            float mood = profile.TransformThoughtMoodOffset(
                                StagedThoughtDefId.KilledHumanlikeEnemy,
                                ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.KilledHumanlikeEnemy).BaseMoodOffset);

                            memoryPool.AddMemory(
                                ThoughtMemoryDefId.Catharsis, // Using standard id
                                mood,
                                0.0f,
                                (long)currentTick,
                                120_000,
                                60_000);
                        }
                        else
                        {
                            // Witnessed death of colonist or peaceful beast
                            float mood = profile.TransformThoughtMoodOffset(
                                StagedThoughtDefId.WitnessedDeath,
                                ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.WitnessedDeath).BaseMoodOffset);

                            memoryPool.AddMemory(
                                ThoughtMemoryDefId.WitnessedDeath,
                                mood,
                                0.0f,
                                (long)currentTick,
                                60_000,
                                30_000);
                        }
                        break;

                    case ObservedEventKind.FireStarted:
                        if (profile.HasTrait(PawnTraitFlags.Pyromaniac))
                        {
                            // Pyromaniac gains contentment watching flames
                            memoryPool.AddMemory(
                                ThoughtMemoryDefId.Catharsis,
                                12.0f,
                                0.0f,
                                (long)currentTick,
                                30_000,
                                15_000);
                        }
                        break;
                }
            }
        }
    }
}
