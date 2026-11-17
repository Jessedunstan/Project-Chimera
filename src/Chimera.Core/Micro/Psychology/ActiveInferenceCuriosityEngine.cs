using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Psychology;

/// <summary>
/// Unmanaged 32-byte struct modeling Karl Friston's Free Energy Principle and Active Inference.
/// Governs organic curiosity and exploratory sweep purely through surprise minimization and
/// epistemic uncertainty resolution, eliminating artificial waypoint markers.
/// Strictly 0 GC allocation, pure C# (Law I, Law V, Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ActiveInferenceCuriosityEngine : IEquatable<ActiveInferenceCuriosityEngine>
{
    // Localized 32-sector spatial observation bitmasks (8 bytes = 2 uints)
    public uint ObservedSectorBitmask;     // Bit i = 1 if sector i has been directly perceived
    public uint PredictedSolidBitmask;    // Internal world model: predicted solid matter

    // Continuous Free Energy & Epistemic Metrics (16 bytes = 4 floats)
    public float EpistemicSurpriseMetric; // Current variational free energy / surprise [0.0 to 1.0]
    public float CuriosityExplorationDrive;// Drive to move towards ambiguous sensory volumes [0.0 to 1.0]
    public float HabituationBoredomTimer; // Ticks spent in completely predicted static terrain
    public float CumulativeEpistemicGain; // Lifetime information entropy resolved

    // Sector counts (8 bytes = 2 floats)
    public float ObservedSectorRatio;     // Percentage of surrounding 32 sectors fully mapped [0.0 to 1.0]
    public float AmbiguityResolutionRate; // Rate of converting unknown space into validated observations

    public static ActiveInferenceCuriosityEngine CreateDefault() => new()
    {
        ObservedSectorBitmask = 0u,
        PredictedSolidBitmask = 0xFFFFFFFFu, // Default prior belief: world is solid stone until mined/explored
        EpistemicSurpriseMetric = 0f,
        CuriosityExplorationDrive = 0.85f,   // High initial exploratory drive
        HabituationBoredomTimer = 0f,
        CumulativeEpistemicGain = 0f,
        ObservedSectorRatio = 0f,
        AmbiguityResolutionRate = 0f
    };

    /// <summary>
    /// Updates the internal world model when a localized spatial sector is perceived by sensory vision or raycasts.
    /// Computes sensory surprise (variational free energy delta) when observation disagrees with prior prediction.
    /// </summary>
    public void ObserveSector(int sectorIndex, bool actualIsSolid)
    {
        if (sectorIndex < 0 || sectorIndex >= 32) return;

        uint bit = 1u << sectorIndex;
        bool wasPreviouslyObserved = (ObservedSectorBitmask & bit) != 0;
        bool priorPredictedSolid = (PredictedSolidBitmask & bit) != 0;

        // 1. Calculate Sensory Surprise:
        // High surprise if the agent predicted solid rock but discovered an open cavern chasm,
        // or predicted open air but collided with unexpected stone
        if (!wasPreviouslyObserved || priorPredictedSolid != actualIsSolid)
        {
            float predictionError = priorPredictedSolid == actualIsSolid ? 0.05f : 0.80f;
            EpistemicSurpriseMetric = Math.Clamp(EpistemicSurpriseMetric + predictionError * 0.40f, 0.0f, 1.0f);
            CumulativeEpistemicGain += 1.0f;
        }

        // 2. Update Internal Expectancy Beliefs (Belief Updating / Active Inference):
        ObservedSectorBitmask |= bit;
        if (actualIsSolid)
            PredictedSolidBitmask |= bit;
        else
            PredictedSolidBitmask &= ~bit;

        // Update ratio of observed sectors
        int observedCount = System.Numerics.BitOperations.PopCount(ObservedSectorBitmask);
        ObservedSectorRatio = observedCount / 32.0f;
    }

    /// <summary>
    /// Calculates the directional epistemic gain (information reward) for a candidate movement heading.
    /// Headings pointing toward unmapped/ambiguous sectors receive high positive curiosity scores,
    /// pulling autonomous bots to sweep unknown corridors without artificial carrot waypoints.
    /// </summary>
    public readonly float CalculateDirectionalEpistemicGain(Vector3 currentHeading, Vector3 candidateHeading)
    {
        // Discretize candidate heading into an azimuth sector (0..7 for 8 horizontal quadrants)
        float angleRad = MathF.Atan2(candidateHeading.Z, candidateHeading.X);
        if (angleRad < 0f) angleRad += MathF.PI * 2f;
        int horizontalSector = Math.Clamp((int)(angleRad / (MathF.PI * 2f) * 8f), 0, 7);

        // Check the 4 elevation layers for this horizontal sector
        int unobservedInSector = 0;
        for (int layer = 0; layer < 4; layer++)
        {
            int sectorIdx = (layer * 8) + horizontalSector;
            if ((ObservedSectorBitmask & (1u << sectorIdx)) == 0)
            {
                unobservedInSector++;
            }
        }

        // Unobserved sectors provide epistemic information gain [0.0 to 1.0]
        float infoGain = unobservedInSector / 4.0f;

        // If heavily habituated/bored, boost exploratory hunger
        float boredomBoost = HabituationBoredomTimer > 5.0f ? 0.35f : 0.0f;

        return Math.Clamp((infoGain * CuriosityExplorationDrive) + boredomBoost, 0.0f, 1.0f);
    }

    /// <summary>
    /// Discrete 60Hz tick simulation step.
    /// Integrates surprise decay and habituation / boredom timers.
    /// </summary>
    public void StepSimulation(float deltaSeconds = 1.0f / 60.0f)
    {
        // 1. Surprise decay: As sensory observations are integrated, free energy returns to equilibrium
        EpistemicSurpriseMetric = Math.Max(0.0f, EpistemicSurpriseMetric - 0.15f * deltaSeconds);

        // 2. Habituation / Boredom:
        // If surrounding space is >= 85% observed, the environment becomes predictable (Surprise ~ 0).
        // This triggers boredom, ramping up curiosity drive to seek distant unexplored terrain.
        if (ObservedSectorRatio >= 0.85f)
        {
            HabituationBoredomTimer += deltaSeconds;
            CuriosityExplorationDrive = Math.Min(1.0f, CuriosityExplorationDrive + 0.08f * deltaSeconds);
        }
        else
        {
            HabituationBoredomTimer = Math.Max(0.0f, HabituationBoredomTimer - deltaSeconds * 0.5f);
            // In fresh uncharted space, curiosity is fulfilled as observations pour in
            CuriosityExplorationDrive = Math.Clamp(0.70f + (1.0f - ObservedSectorRatio) * 0.30f, 0.20f, 1.0f);
        }
    }

    /// <summary>
    /// Resets localized sector bitmask when agent moves into an entirely new macro-chunk,
    /// while preserving accumulated epistemic knowledge metrics.
    /// </summary>
    public void ShiftToNewMacroChunk()
    {
        ObservedSectorBitmask = 0u;
        ObservedSectorRatio = 0f;
        HabituationBoredomTimer = 0f;
    }

    public readonly bool Equals(ActiveInferenceCuriosityEngine other) =>
        ObservedSectorBitmask == other.ObservedSectorBitmask &&
        PredictedSolidBitmask == other.PredictedSolidBitmask &&
        EpistemicSurpriseMetric.Equals(other.EpistemicSurpriseMetric) &&
        CuriosityExplorationDrive.Equals(other.CuriosityExplorationDrive) &&
        HabituationBoredomTimer.Equals(other.HabituationBoredomTimer) &&
        ObservedSectorRatio.Equals(other.ObservedSectorRatio);

    public override readonly bool Equals(object? obj) => obj is ActiveInferenceCuriosityEngine other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ObservedSectorBitmask);
        hash.Add(PredictedSolidBitmask);
        hash.Add(CuriosityExplorationDrive);
        hash.Add(ObservedSectorRatio);
        return hash.ToHashCode();
    }
}
