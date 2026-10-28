using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.Behavior;
using Chimera.Staging.RainWorldEcology.Memory;

namespace Chimera.Staging.RainWorldEcology.Behavior;

/// <summary>
/// Unmanaged species relationship pair record.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct UnmanagedRelationshipRecord(
    RelationshipType Type,
    float Intensity,
    float BaseFear,
    float BaseAggression);

/// <summary>
/// Contiguous 2D unmanaged relationship matrix.
/// Supports up to 16 species IDs with constant-time O(1) index lookups and zero steady-state heap allocations.
/// </summary>
public sealed class UnmanagedRelationshipMatrix
{
    public const int MaxSpecies = 16;

    private readonly UnmanagedRelationshipRecord[] _table = new UnmanagedRelationshipRecord[MaxSpecies * MaxSpecies];

    public UnmanagedRelationshipMatrix()
    {
        // Initialize default neutral relationships
        for (int i = 0; i < MaxSpecies; i++)
        {
            for (int j = 0; j < MaxSpecies; j++)
            {
                _table[i * MaxSpecies + j] = i == j
                    ? new UnmanagedRelationshipRecord(RelationshipType.Ignores, 0.0f, 0.0f, 0.0f)
                    : new UnmanagedRelationshipRecord(RelationshipType.Ignores, 0.0f, 0.1f, 0.1f);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetRelationship(byte observerSpecies, byte targetSpecies, RelationshipType type, float intensity, float baseFear, float baseAggression)
    {
        if (observerSpecies >= MaxSpecies || targetSpecies >= MaxSpecies) return;

        _table[observerSpecies * MaxSpecies + targetSpecies] = new UnmanagedRelationshipRecord(
            type,
            Math.Clamp(intensity, 0.0f, 1.0f),
            Math.Clamp(baseFear, 0.0f, 1.0f),
            Math.Clamp(baseAggression, 0.0f, 1.0f));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UnmanagedRelationshipRecord GetRelationship(byte observerSpecies, byte targetSpecies)
    {
        if (observerSpecies >= MaxSpecies || targetSpecies >= MaxSpecies)
        {
            return new UnmanagedRelationshipRecord(RelationshipType.Ignores, 0.0f, 0.1f, 0.1f);
        }

        return _table[observerSpecies * MaxSpecies + targetSpecies];
    }

    /// <summary>
    /// Evaluates continuous dynamic threat and intent using continuous allometric ratios,
    /// dynamic health, and persistent unmanaged creature memory.
    /// Returns AggressionScore and FearScore without any heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public unsafe void EvaluateDynamicResponse(
        byte observerSpecies,
        byte targetSpecies,
        ulong targetEntityId,
        float observerMass,
        float targetMass,
        float observerHealth,
        float observerHunger,
        in UnmanagedCreatureMemory memory,
        out float outAggressionScore,
        out float outFearScore,
        out RelationshipType outEffectiveIntent)
    {
        var record = GetRelationship(observerSpecies, targetSpecies);

        float memoryFear = memory.GetFear(targetEntityId);
        float memoryAggression = memory.GetAggression(targetEntityId);

        // Mass ratio (Kleiber / physical scale)
        float massRatio = observerMass / MathF.Max(0.1f, targetMass);
        float inverseMassRatio = targetMass / MathF.Max(0.1f, observerMass);

        // Fear calculation: base fear + mass threat + health vulnerability + remembered trauma
        float calculatedFear = record.BaseFear * MathF.Min(3.0f, inverseMassRatio) * (1.5f - 0.5f * observerHealth) + memoryFear;
        outFearScore = Math.Clamp(calculatedFear, 0.0f, 1.0f);

        // Aggression calculation: base aggression * mass dominance * hunger driver - fear
        float calculatedAggression = record.BaseAggression * MathF.Min(3.0f, massRatio) * (1.0f + observerHunger) + memoryAggression - (outFearScore * 0.5f);
        outAggressionScore = Math.Clamp(calculatedAggression, 0.0f, 2.0f);

        // Resolve effective intent
        if (outFearScore > 0.6f && outFearScore > outAggressionScore)
        {
            outEffectiveIntent = RelationshipType.Afraid;
        }
        else if (record.Type == RelationshipType.Eats && outAggressionScore >= 0.5f)
        {
            outEffectiveIntent = RelationshipType.Eats;
        }
        else if (outAggressionScore >= 0.8f)
        {
            outEffectiveIntent = RelationshipType.Attacks;
        }
        else if (record.Type == RelationshipType.StayOutOfWay)
        {
            outEffectiveIntent = RelationshipType.StayOutOfWay;
        }
        else
        {
            outEffectiveIntent = record.Type;
        }
    }
}
