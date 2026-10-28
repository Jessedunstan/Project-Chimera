using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Staging.RainWorldEcology.Memory;

/// <summary>
/// High-performance unmanaged creature memory matrix.
/// Tracks individual entity interactions, fear vectors, aggression records, and time-decay with ZERO heap allocations.
/// Designed for high-frequency 60Hz tick evaluation.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct UnmanagedCreatureMemory
{
    public const int MaxTrackedEntities = 16;

    public fixed ulong EntityIds[MaxTrackedEntities];
    public fixed float FearScores[MaxTrackedEntities];
    public fixed float AggressionScores[MaxTrackedEntities];
    public fixed ulong LastSeenTicks[MaxTrackedEntities];
    public fixed ulong LastDecayTicks[MaxTrackedEntities];
    public fixed byte ActiveSlots[MaxTrackedEntities];

    public int TrackedCount;

    /// <summary>
    /// Records an interaction with a target entity, adjusting fear and aggression values.
    /// Uses LRU / oldest-seen replacement if capacity is reached.
    /// </summary>
    public void RecordInteraction(ulong entityId, float fearDelta, float aggressionDelta, ulong currentTick)
    {
        if (entityId == 0) return;

        int targetIndex = -1;
        ulong oldestTick = ulong.MaxValue;
        int oldestIndex = 0;

        for (int i = 0; i < MaxTrackedEntities; i++)
        {
            if (ActiveSlots[i] == 1)
            {
                if (EntityIds[i] == entityId)
                {
                    targetIndex = i;
                    break;
                }

                if (LastSeenTicks[i] < oldestTick)
                {
                    oldestTick = LastSeenTicks[i];
                    oldestIndex = i;
                }
            }
            else if (targetIndex == -1)
            {
                targetIndex = i; // First empty slot
            }
        }

        if (targetIndex == -1)
        {
            // Slots full; replace oldest entity
            targetIndex = oldestIndex;
        }

        if (ActiveSlots[targetIndex] == 0)
        {
            ActiveSlots[targetIndex] = 1;
            EntityIds[targetIndex] = entityId;
            FearScores[targetIndex] = Math.Clamp(fearDelta, 0.0f, 1.0f);
            AggressionScores[targetIndex] = Math.Clamp(aggressionDelta, 0.0f, 1.0f);
            TrackedCount++;
        }
        else if (EntityIds[targetIndex] == entityId)
        {
            FearScores[targetIndex] = Math.Clamp(FearScores[targetIndex] + fearDelta, 0.0f, 1.0f);
            AggressionScores[targetIndex] = Math.Clamp(AggressionScores[targetIndex] + aggressionDelta, 0.0f, 1.0f);
        }
        else
        {
            // Evicting oldest entity for a new entity
            EntityIds[targetIndex] = entityId;
            FearScores[targetIndex] = Math.Clamp(fearDelta, 0.0f, 1.0f);
            AggressionScores[targetIndex] = Math.Clamp(aggressionDelta, 0.0f, 1.0f);
        }

        LastSeenTicks[targetIndex] = currentTick;
        LastDecayTicks[targetIndex] = currentTick;
    }

    /// <summary>
    /// Decays all active memories towards zero baseline based on elapsed ticks since last decay.
    /// Eliminates compounding quadratic decay across iterative calls.
    /// </summary>
    public void DecayMemory(ulong currentTick, float decayRatePerSecond = 0.01f)
    {
        for (int i = 0; i < MaxTrackedEntities; i++)
        {
            if (ActiveSlots[i] == 0) continue;

            ulong elapsedDecayTicks = currentTick > LastDecayTicks[i] ? currentTick - LastDecayTicks[i] : 0;
            float elapsedSeconds = elapsedDecayTicks / 60.0f;

            if (elapsedSeconds > 0.0f)
            {
                float decayFactor = MathF.Exp(-decayRatePerSecond * elapsedSeconds);
                FearScores[i] *= decayFactor;
                AggressionScores[i] *= decayFactor;
                LastDecayTicks[i] = currentTick;

                ulong totalElapsedTicks = currentTick > LastSeenTicks[i] ? currentTick - LastSeenTicks[i] : 0;
                float totalElapsedSeconds = totalElapsedTicks / 60.0f;

                // Evict if negligible and unseen for over 60 seconds
                if (FearScores[i] < 0.01f && AggressionScores[i] < 0.01f && totalElapsedSeconds > 60.0f)
                {
                    ActiveSlots[i] = 0;
                    EntityIds[i] = 0;
                    FearScores[i] = 0.0f;
                    AggressionScores[i] = 0.0f;
                    LastSeenTicks[i] = 0;
                    LastDecayTicks[i] = 0;
                    TrackedCount--;
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetFear(ulong entityId)
    {
        for (int i = 0; i < MaxTrackedEntities; i++)
        {
            if (ActiveSlots[i] == 1 && EntityIds[i] == entityId)
            {
                return FearScores[i];
            }
        }
        return 0.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetAggression(ulong entityId)
    {
        for (int i = 0; i < MaxTrackedEntities; i++)
        {
            if (ActiveSlots[i] == 1 && EntityIds[i] == entityId)
            {
                return AggressionScores[i];
            }
        }
        return 0.0f;
    }

    public void Clear()
    {
        for (int i = 0; i < MaxTrackedEntities; i++)
        {
            ActiveSlots[i] = 0;
            EntityIds[i] = 0;
            FearScores[i] = 0.0f;
            AggressionScores[i] = 0.0f;
            LastSeenTicks[i] = 0;
            LastDecayTicks[i] = 0;
        }
        TrackedCount = 0;
    }
}
