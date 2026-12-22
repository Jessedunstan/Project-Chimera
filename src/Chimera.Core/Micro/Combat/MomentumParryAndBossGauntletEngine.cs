using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Combat;

public enum BossGauntletPhase : byte
{
    Phase1Opening = 0,
    Phase2Enraged = 1,
    Phase3Desperation = 2,
    Defeated = 3,
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ParryExchangeOutcome
{
    public float AttackerRecoilImpulseNs;
    public float DefenderStaminaCost;
    public int CounterWindowTicks;
    public byte Deflected;
    public byte IsPerfectMomentumParry;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BossGauntletState
{
    public int BossId;
    public float MaxHp;
    public float CurrentHp;
    public float MaxStaggerGauge;
    public float StaggerGauge;
    public ulong PhaseEnteredMicroTick;
    public BossGauntletPhase Phase;
    public byte FinisherVulnerable;
}

/// <summary>
/// Pure C# Momentum Parry, Finisher Window &amp; Multi-Phase Boss Gauntlet engine (Pillar 7A.CD-3).
/// Zero Godot references; zero steady-state GC allocations.
/// </summary>
public static class MomentumParryAndBossGauntletEngine
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EvaluateMomentumParry(
        in Vector3 incomingVelocity,
        float attackerMassKg,
        float defenderMassKg,
        float timingErrorSeconds,
        float parryWindowSeconds,
        out ParryExchangeOutcome outcome)
    {
        float safeWindow = MathF.Max(0.05f, parryWindowSeconds);
        float absErr = MathF.Abs(timingErrorSeconds);
        float incomingSpeed = incomingVelocity.Length();
        float safeAttackerMass = MathF.Max(1.0f, attackerMassKg);
        float safeDefenderMass = MathF.Max(1.0f, defenderMassKg);
        float incomingMomentum = safeAttackerMass * incomingSpeed;

        if (absErr > safeWindow)
        {
            outcome = new ParryExchangeOutcome
            {
                AttackerRecoilImpulseNs = 0.0f,
                DefenderStaminaCost = incomingMomentum * 0.12f,
                CounterWindowTicks = 0,
                Deflected = 0,
                IsPerfectMomentumParry = 0,
            };
            return;
        }

        bool perfect = absErr <= safeWindow * 0.35f;
        float massFactor = Math.Clamp(safeDefenderMass / (safeAttackerMass + safeDefenderMass) * 2.0f, 0.5f, 1.8f);

        outcome = new ParryExchangeOutcome
        {
            AttackerRecoilImpulseNs = incomingMomentum * (perfect ? 1.35f : 0.90f) * massFactor,
            DefenderStaminaCost = perfect ? 0.0f : incomingMomentum * 0.04f,
            CounterWindowTicks = perfect ? 48 : 20,
            Deflected = 1,
            IsPerfectMomentumParry = perfect ? (byte)1 : (byte)0,
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StepBossGauntletHit(
        ref BossGauntletState boss,
        float incomingDamage,
        float staggerDelta,
        ulong microTickIndex)
    {
        if (boss.Phase == BossGauntletPhase.Defeated)
        {
            return;
        }

        float dmg = MathF.Max(0.0f, incomingDamage);
        float bonus = boss.FinisherVulnerable != 0 ? 1.65f : 1.0f;
        boss.CurrentHp = MathF.Max(0.0f, boss.CurrentHp - (dmg * bonus));

        if (boss.FinisherVulnerable != 0 && dmg > 0.0f)
        {
            // Finisher consumed
            boss.FinisherVulnerable = 0;
            boss.StaggerGauge = 0.0f;
        }
        else
        {
            boss.StaggerGauge = MathF.Min(boss.MaxStaggerGauge, boss.StaggerGauge + MathF.Max(0.0f, staggerDelta));
            if (boss.MaxStaggerGauge > 0.0f && boss.StaggerGauge >= boss.MaxStaggerGauge)
            {
                boss.FinisherVulnerable = 1;
            }
        }

        BossGauntletPhase nextPhase = boss.CurrentHp <= 0.0f
            ? BossGauntletPhase.Defeated
            : (boss.CurrentHp / MathF.Max(1.0f, boss.MaxHp)) switch
            {
                <= 0.30f => BossGauntletPhase.Phase3Desperation,
                <= 0.65f => BossGauntletPhase.Phase2Enraged,
                _ => BossGauntletPhase.Phase1Opening,
            };

        if (nextPhase != boss.Phase)
        {
            boss.Phase = nextPhase;
            boss.PhaseEnteredMicroTick = microTickIndex;
        }
    }
}
