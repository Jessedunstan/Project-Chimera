using System;
using System.Numerics;
using Chimera.Core.Micro.Combat;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class TacticalStealthDetectionTests
{
    [Fact]
    public void EvaluatePartyEnemyDetection_TransitionsBetweenHiddenAcousticAndSpotted()
    {
        Span<Vector3> party = stackalloc Vector3[1];
        party[0] = Vector3.Zero;

        var record = new EnemyDetectionRecord { EnemyEntityId = 901UL };

        // 1. Far, silent, no LoS -> Hidden
        var state1 = TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
            party, 10.0f, new Vector3(50f, 0f, 0f),
            enemyStealthedOrInvisible: false, hasLineOfSightToAnyPartyMember: false,
            enemyNoiseRadiusM: 4.0f, ref record);
        Assert.Equal(EnemyDetectionState.Hidden, state1);

        // 2. Within hearing + noise radius, no LoS -> QuestionMarkAudioOrLastSeen
        var state2 = TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
            party, 10.0f, new Vector3(12f, 0f, 0f),
            enemyStealthedOrInvisible: false, hasLineOfSightToAnyPartyMember: false,
            enemyNoiseRadiusM: 4.0f, ref record);
        Assert.Equal(EnemyDetectionState.QuestionMarkAudioOrLastSeen, state2);
        Assert.Equal(new Vector3(12f, 0f, 0f), record.LastKnownPosition);

        // 3. Clear LoS -> SpottedOutline
        var state3 = TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
            party, 10.0f, new Vector3(20f, 0f, 0f),
            enemyStealthedOrInvisible: false, hasLineOfSightToAnyPartyMember: true,
            enemyNoiseRadiusM: 0.0f, ref record);
        Assert.Equal(EnemyDetectionState.SpottedOutline, state3);
        Assert.Equal(1, record.WasEverSpotted);

        // 4. Breaks LoS far away -> remembers last seen with '?'
        var state4 = TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
            party, 10.0f, new Vector3(60f, 0f, 0f),
            enemyStealthedOrInvisible: false, hasLineOfSightToAnyPartyMember: false,
            enemyNoiseRadiusM: 0.0f, ref record);
        Assert.Equal(EnemyDetectionState.QuestionMarkAudioOrLastSeen, state4);
        Assert.Equal(new Vector3(20f, 0f, 0f), record.LastKnownPosition);
    }

    [Fact]
    public void EvaluatePartyEnemyDetection_SteadyStateLoop_ZeroGcAllocations()
    {
        Span<Vector3> party = stackalloc Vector3[2];
        party[0] = Vector3.Zero;
        party[1] = new Vector3(4f, 0f, 0f);
        var record = new EnemyDetectionRecord { EnemyEntityId = 1UL };

        TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
            party, 10.0f, new Vector3(15f, 0f, 0f), false, true, 5.0f, ref record);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
                party, 10.0f, new Vector3(15f, 0f, 0f), false, (i & 1) == 0, 5.0f, ref record);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}
