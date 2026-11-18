using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Staging.ProceduralInteriors;

public enum MiningStructuralHazardSeverity : byte
{
    Safe = 0,
    ElevatedTension = 1,
    CriticalWarning = 2,
    ImminentCaveIn = 3
}

public enum DwarvenExcavationDecision : byte
{
    Proceed = 0,
    HaltAndWarn = 1,
    ConstructSupportPillar = 2,
    FleeUnstableGround = 3
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DestabilizedCeilingRegion
{
    public int MinX;
    public int CeilingY;
    public int MinZ;
    public int MaxX;
    public int MaxZ;
    public int EstimatedVoxelMassKg;
    public int VoxelCount;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MiningSafetyAssessment
{
    public int TargetVoxelX;
    public int TargetVoxelY;
    public int TargetVoxelZ;
    public MiningStructuralHazardSeverity HazardSeverity;
    public float CurrentSpanMeters;
    public float ProjectedSpanMeters;
    public float MaxPermissibleSpanMeters;
    public float StressRatio; // ProjectedSpan / MaxPermissibleSpan (1.0 = 100% of yield)
    
    // Multisensory telegraph metrics
    public float AcousticGroanFrequencyHz; // 40Hz (deep rumble) to 120Hz (high creak)
    public float AcousticGroanAmplitude;   // 0.0 to 1.0 volume intensity
    public float DustParticleTrickleRate;  // 0.0 to 1.0 (particles/sec factor)
    public float HairlineCrackDensity;     // 0.0 to 1.0 visual micro-fractures

    public DestabilizedCeilingRegion DestabilizedRegion;
}

public sealed class CantileverMiningSafetyEvaluator
{
    public const float DefaultCeilingThicknessMeters = 2.0f;
    public const float VoxelGridCellSizeMeters = 1.0f;

    /// <summary>
    /// Evaluates the structural roof safety impact of removing a specific load-bearing rock voxel.
    /// Allocates ZERO heap memory; writes directly to out parameter.
    /// </summary>
    public static void EvaluateVoxelRemovalSafety(
        int targetX, int targetY, int targetZ,
        float rockTensileYieldKPa,
        float rockDensityKgM3,
        float ceilingThicknessMeters,
        int spanDistanceWest, int spanDistanceEast,
        int spanDistanceNorth, int spanDistanceSouth,
        out MiningSafetyAssessment assessment)
    {
        assessment = default;
        assessment.TargetVoxelX = targetX;
        assessment.TargetVoxelY = targetY;
        assessment.TargetVoxelZ = targetZ;

        // Calculate maximum permissible cantilever span under DF continuum physics
        int maxPermissibleVoxels = ProceduralInteriorGrammarEngine.ComputeMaxCantileverSpan(
            rockTensileYieldKPa,
            ceilingThicknessMeters > 0f ? ceilingThicknessMeters : DefaultCeilingThicknessMeters,
            rockDensityKgM3);

        assessment.MaxPermissibleSpanMeters = maxPermissibleVoxels * VoxelGridCellSizeMeters;

        // Current unsupported spans on each axis
        float currentSpanX = (spanDistanceWest + spanDistanceEast) * VoxelGridCellSizeMeters;
        float currentSpanZ = (spanDistanceNorth + spanDistanceSouth) * VoxelGridCellSizeMeters;
        assessment.CurrentSpanMeters = MathF.Max(currentSpanX, currentSpanZ);

        // Projected span if the targeted voxel (support) is removed:
        // Removing the central support joins the left and right spans into a combined open vault span
        float projectedSpanX = (spanDistanceWest + spanDistanceEast + 1) * VoxelGridCellSizeMeters;
        float projectedSpanZ = (spanDistanceNorth + spanDistanceSouth + 1) * VoxelGridCellSizeMeters;
        assessment.ProjectedSpanMeters = MathF.Max(projectedSpanX, projectedSpanZ);

        // Stress ratio relative to tensile yield limit
        float stressRatio = assessment.ProjectedSpanMeters / MathF.Max(0.1f, assessment.MaxPermissibleSpanMeters);
        assessment.StressRatio = stressRatio;

        // Determine hazard severity and telegraph feedback
        if (stressRatio < 0.75f)
        {
            assessment.HazardSeverity = MiningStructuralHazardSeverity.Safe;
            assessment.AcousticGroanFrequencyHz = 0f;
            assessment.AcousticGroanAmplitude = 0f;
            assessment.DustParticleTrickleRate = 0f;
            assessment.HairlineCrackDensity = 0f;
            assessment.DestabilizedRegion = default;
        }
        else if (stressRatio < 1.0f)
        {
            // Approaching limit - rock groaning slightly, warning miners
            assessment.HazardSeverity = MiningStructuralHazardSeverity.ElevatedTension;
            assessment.AcousticGroanFrequencyHz = 110.0f;
            assessment.AcousticGroanAmplitude = (stressRatio - 0.75f) * 1.6f; // 0.0 .. 0.4
            assessment.DustParticleTrickleRate = 0.15f;
            assessment.HairlineCrackDensity = 0.20f;
            assessment.DestabilizedRegion = default;
        }
        else if (stressRatio < 1.35f)
        {
            // Over yield limit - cave-in critical!
            assessment.HazardSeverity = MiningStructuralHazardSeverity.CriticalWarning;
            assessment.AcousticGroanFrequencyHz = 65.0f; // Deep ominous creaking
            assessment.AcousticGroanAmplitude = 0.75f;
            assessment.DustParticleTrickleRate = 0.65f;
            assessment.HairlineCrackDensity = 0.70f;
            PopulateDestabilizedRegion(targetX, targetY, targetZ, spanDistanceWest, spanDistanceEast, spanDistanceNorth, spanDistanceSouth, rockDensityKgM3, ceilingThicknessMeters, out assessment.DestabilizedRegion);
        }
        else
        {
            // Catastrophic collapse imminent
            assessment.HazardSeverity = MiningStructuralHazardSeverity.ImminentCaveIn;
            assessment.AcousticGroanFrequencyHz = 42.0f; // Sub-bass structural shudder
            assessment.AcousticGroanAmplitude = 1.0f;
            assessment.DustParticleTrickleRate = 1.0f;
            assessment.HairlineCrackDensity = 1.0f;
            PopulateDestabilizedRegion(targetX, targetY, targetZ, spanDistanceWest, spanDistanceEast, spanDistanceNorth, spanDistanceSouth, rockDensityKgM3, ceilingThicknessMeters, out assessment.DestabilizedRegion);
        }
    }

    /// <summary>
    /// Simulates authentic Dwarven Mining AI perception and decision-making.
    /// Incorporates miner skill level (0 = Dabbling, 5 = Competent, 15+ = Legendary).
    /// </summary>
    public static DwarvenExcavationDecision EvaluateDwarvenDecision(
        in MiningSafetyAssessment assessment,
        int minerSkillLevel,
        ulong seed)
    {
        if (assessment.HazardSeverity == MiningStructuralHazardSeverity.Safe)
            return DwarvenExcavationDecision.Proceed;

        // Legendary Dwarf Miner (Skill >= 15) has 100% precision and architectural intuition
        if (minerSkillLevel >= 15)
        {
            if (assessment.HazardSeverity >= MiningStructuralHazardSeverity.CriticalWarning)
            {
                // Master miner halts and erects a support pillar rather than blindly digging
                return DwarvenExcavationDecision.ConstructSupportPillar;
            }
            if (assessment.HazardSeverity == MiningStructuralHazardSeverity.ElevatedTension)
            {
                return DwarvenExcavationDecision.HaltAndWarn;
            }
            return DwarvenExcavationDecision.Proceed;
        }

        // Competent Miner (Skill 5..14) respects acoustic creaking and dust warnings
        if (minerSkillLevel >= 5)
        {
            if (assessment.HazardSeverity == MiningStructuralHazardSeverity.ImminentCaveIn)
                return DwarvenExcavationDecision.FleeUnstableGround;

            if (assessment.HazardSeverity == MiningStructuralHazardSeverity.CriticalWarning)
                return DwarvenExcavationDecision.ConstructSupportPillar;

            return DwarvenExcavationDecision.Proceed;
        }

        // Inexperienced / Dabbling Miner (Skill < 5):
        // Like classic Dwarf Fortress, inexperienced dwarfs may ignore the creaks or fail to evaluate hidden stress!
        ulong rng = seed ^ (ulong)assessment.TargetVoxelX * 31UL ^ (ulong)assessment.TargetVoxelZ * 17UL;
        int errorRoll = (int)(rng % 100);

        if (assessment.HazardSeverity == MiningStructuralHazardSeverity.ImminentCaveIn)
        {
            // 25% chance a novice miner recklessly strikes the keystone anyway
            return errorRoll < 25 ? DwarvenExcavationDecision.Proceed : DwarvenExcavationDecision.FleeUnstableGround;
        }

        if (assessment.HazardSeverity == MiningStructuralHazardSeverity.CriticalWarning)
        {
            // 45% chance novice miner ignores warning and digs out the pillar
            return errorRoll < 45 ? DwarvenExcavationDecision.Proceed : DwarvenExcavationDecision.HaltAndWarn;
        }

        return DwarvenExcavationDecision.Proceed;
    }

    /// <summary>
    /// Generates HUD Reticle warning string without allocating on the heap (fills caller char span).
    /// </summary>
    public static int FormatReticleWarning(
        in MiningSafetyAssessment assessment,
        Span<char> destination)
    {
        if (assessment.HazardSeverity < MiningStructuralHazardSeverity.CriticalWarning)
            return 0;

        string msg = $"CRITICAL: Removing support column will cause ceiling collapse (Span {assessment.ProjectedSpanMeters:F1}m > {assessment.MaxPermissibleSpanMeters:F1}m Limit)!";
        if (destination.Length < msg.Length)
            return 0;

        msg.AsSpan().CopyTo(destination);
        return msg.Length;
    }

    private static void PopulateDestabilizedRegion(
        int targetX, int targetY, int targetZ,
        int spanWest, int spanEast,
        int spanNorth, int spanSouth,
        float rockDensityKgM3,
        float ceilingThicknessMeters,
        out DestabilizedCeilingRegion region)
    {
        region = new DestabilizedCeilingRegion
        {
            MinX = targetX - spanWest,
            CeilingY = targetY + 1, // Directly above the removed pillar
            MinZ = targetZ - spanNorth,
            MaxX = targetX + spanEast,
            MaxZ = targetZ + spanSouth
        };

        int widthX = region.MaxX - region.MinX + 1;
        int depthZ = region.MaxZ - region.MinZ + 1;
        int heightY = Math.Max(1, (int)MathF.Ceiling(ceilingThicknessMeters));
        region.VoxelCount = widthX * depthZ * heightY;

        float volumeM3 = region.VoxelCount * (VoxelGridCellSizeMeters * VoxelGridCellSizeMeters * VoxelGridCellSizeMeters);
        region.EstimatedVoxelMassKg = (int)(volumeM3 * rockDensityKgM3);
    }
}
