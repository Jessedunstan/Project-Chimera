using System;
using System.Numerics;
using Chimera.Core.Micro.Combat;
using Chimera.Core.Micro.Magic;
using Chimera.Core.Physics;
using Xunit;

namespace Chimera.Tests.Micro;

/// <summary>
/// Behavioral tests for Pillar 7A.CD-3 (Momentum Parry &amp; Boss Gauntlet)
/// and Pillar 7A.CD-4 (Combinatorial SimRuneCoreRecord ability merging).
/// </summary>
public sealed class CombatParryBossAndRuneCoreTests
{
    [Fact]
    public void MomentumParry_PerfectWindowHasZeroStaminaCostAndRecoilImpulse_ZeroGc()
    {
        Vector3 incomingVel = new(0.0f, 0.0f, -8.0f);
        MomentumParryAndBossGauntletEngine.EvaluateMomentumParry(
            in incomingVel, attackerMassKg: 100.0f, defenderMassKg: 80.0f,
            timingErrorSeconds: 0.04f, parryWindowSeconds: 0.25f, out ParryExchangeOutcome perfect);

        Assert.Equal((byte)1, perfect.Deflected);
        Assert.Equal((byte)1, perfect.IsPerfectMomentumParry);
        Assert.Equal(0.0f, perfect.DefenderStaminaCost);
        Assert.True(perfect.AttackerRecoilImpulseNs > 0.0f);
        Assert.True(perfect.CounterWindowTicks > 20);

        MomentumParryAndBossGauntletEngine.EvaluateMomentumParry(
            in incomingVel, attackerMassKg: 100.0f, defenderMassKg: 80.0f,
            timingErrorSeconds: 0.40f, parryWindowSeconds: 0.25f, out ParryExchangeOutcome missed);

        Assert.Equal((byte)0, missed.Deflected);
        Assert.True(missed.DefenderStaminaCost > 0.0f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            MomentumParryAndBossGauntletEngine.EvaluateMomentumParry(in incomingVel, 100.0f, 80.0f, 0.05f, 0.25f, out _);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void BossGauntlet_TransitionsAcrossPhases_And_StaggerUnlocksFinisher()
    {
        var boss = new BossGauntletState
        {
            BossId = 1,
            MaxHp = 1000.0f,
            CurrentHp = 1000.0f,
            MaxStaggerGauge = 100.0f,
            Phase = BossGauntletPhase.Phase1Opening,
        };

        MomentumParryAndBossGauntletEngine.StepBossGauntletHit(ref boss, incomingDamage: 100.0f, staggerDelta: 100.0f, microTickIndex: 10);
        Assert.Equal((byte)1, boss.FinisherVulnerable);

        // Finisher hit gets 1.65x bonus damage and pushes into Phase2Enraged (<= 65%)
        MomentumParryAndBossGauntletEngine.StepBossGauntletHit(ref boss, incomingDamage: 200.0f, staggerDelta: 0.0f, microTickIndex: 20);
        Assert.Equal((byte)0, boss.FinisherVulnerable);
        Assert.Equal(BossGauntletPhase.Phase2Enraged, boss.Phase);
        Assert.InRange(boss.CurrentHp, 569.0f, 571.0f);

        MomentumParryAndBossGauntletEngine.StepBossGauntletHit(ref boss, incomingDamage: 600.0f, staggerDelta: 0.0f, microTickIndex: 30);
        Assert.Equal(BossGauntletPhase.Defeated, boss.Phase);
    }

    [Fact]
    public void SimRuneCoreEngine_MergesFireAndCryoIntoSteamShockNova_ZeroGc()
    {
        var fireBolt = new SimRuneCoreRecord
        {
            RuneCoreId = 10,
            Element = ElementalInjectionKind.Fire,
            DeliveryShape = RuneDeliveryShape.Projectile,
            BasePower = 40.0f,
            EnergyCost = 20.0f,
            RangeMeters = 18.0f,
            CastDurationTicks = 30,
        };

        var cryoNova = new SimRuneCoreRecord
        {
            RuneCoreId = 20,
            Element = ElementalInjectionKind.Cryo,
            DeliveryShape = RuneDeliveryShape.Nova,
            BasePower = 30.0f,
            EnergyCost = 25.0f,
            RangeMeters = 8.0f,
            CastDurationTicks = 40,
        };

        SimRuneCoreEngine.MergeRuneCores(in fireBolt, in cryoNova, out MergedRuneAbility merged);
        Assert.Equal(RuneSynergyKind.SteamShock, merged.Synergy);
        Assert.Equal(RuneDeliveryShape.Nova, merged.DeliveryShape);
        Assert.True(merged.CombinedPower > fireBolt.BasePower + cryoNova.BasePower * 0.65f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            SimRuneCoreEngine.MergeRuneCores(in fireBolt, in cryoNova, out _);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
