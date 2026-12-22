using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Combat;

public enum EnemyDetectionState : byte
{
    Hidden = 0,
    QuestionMarkAudioOrLastSeen = 1,
    SpottedOutline = 2,
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct EnemyDetectionRecord
{
    public ulong EnemyEntityId;
    public Vector3 LastKnownPosition;
    public EnemyDetectionState State;
    public byte WasEverSpotted;
}

/// <summary>
/// Pure C# tactical stealth, line-of-sight, and acoustic '?' detection engine:
/// - Unspotted, silent enemies are completely hidden (zero omniscient D&amp;D vision).
/// - Audible unspotted enemies or spotted enemies who break LoS / turn invisible
///   show a bobbing red '?' at their last-known or acoustic position.
/// Zero steady-state GC allocations.
/// </summary>
public static class TacticalStealthDetectionEngine
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static EnemyDetectionState EvaluatePartyEnemyDetection(
        ReadOnlySpan<Vector3> partyPositions,
        float partyHearingRadiusM,
        Vector3 enemyPos,
        bool enemyStealthedOrInvisible,
        bool hasLineOfSightToAnyPartyMember,
        float enemyNoiseRadiusM,
        ref EnemyDetectionRecord record)
    {
        if (hasLineOfSightToAnyPartyMember && !enemyStealthedOrInvisible)
        {
            record.State = EnemyDetectionState.SpottedOutline;
            record.LastKnownPosition = enemyPos;
            record.WasEverSpotted = 1;
            return record.State;
        }

        // Check acoustic detection by any party member
        bool heardByParty = false;
        float hearRangeSq = (MathF.Max(0.0f, partyHearingRadiusM) + MathF.Max(0.0f, enemyNoiseRadiusM));
        hearRangeSq *= hearRangeSq;
        for (int i = 0; i < partyPositions.Length; i++)
        {
            if (Vector3.DistanceSquared(partyPositions[i], enemyPos) <= hearRangeSq)
            {
                heardByParty = true;
                break;
            }
        }

        if (heardByParty)
        {
            record.State = EnemyDetectionState.QuestionMarkAudioOrLastSeen;
            record.LastKnownPosition = enemyPos;
            return record.State;
        }

        if (record.WasEverSpotted != 0)
        {
            // Enemy ducked behind a wall or turned invisible after being spotted -> '?' at last-seen spot
            record.State = EnemyDetectionState.QuestionMarkAudioOrLastSeen;
            return record.State;
        }

        record.State = EnemyDetectionState.Hidden;
        return record.State;
    }
}
