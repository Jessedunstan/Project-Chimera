using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Combat;

namespace Chimera.Core.Abyssal;

/// <summary>
/// Configuration parameters for depth mana poisoning and Spirit Beast mana absorption (REQ-PRT-06).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct ManaPoisoningSettings
{
    public readonly float OnsetDepthMeters;
    public readonly float SevereDepthMeters;
    public readonly float BaseDrainAtTwoMilesPerSec;
    public readonly float DepthExponent;
    public readonly float BaseManaAbsorptionRate;
    public readonly float AbsorptionRatePerUpgrade;
    public readonly int MaxSpiritBeastUpgradeLevel;
    public readonly float SafeDepthMetersPerAbsorptionUnit;
    public readonly float ToxicBuildupRatePerDrain;
    public readonly float ToxicDecayRatePerSec;
    public readonly float FatalHealthDrainPerSec;
    public readonly float BaseUpgradeCostMana;

    public ManaPoisoningSettings(
        float onsetDepthMeters,
        float severeDepthMeters,
        float baseDrainAtTwoMilesPerSec,
        float depthExponent,
        float baseManaAbsorptionRate,
        float absorptionRatePerUpgrade,
        int maxSpiritBeastUpgradeLevel,
        float safeDepthMetersPerAbsorptionUnit,
        float toxicBuildupRatePerDrain,
        float toxicDecayRatePerSec,
        float fatalHealthDrainPerSec,
        float baseUpgradeCostMana)
    {
        OnsetDepthMeters = Math.Clamp(onsetDepthMeters, 200.0f, AbyssalManaLayerSettings.TwoMilesMeters);
        SevereDepthMeters = Math.Max(OnsetDepthMeters + 200.0f, severeDepthMeters);
        BaseDrainAtTwoMilesPerSec = Math.Clamp(baseDrainAtTwoMilesPerSec, 1.0f, 120.0f);
        DepthExponent = Math.Clamp(depthExponent, 1.0f, 3.0f);
        BaseManaAbsorptionRate = Math.Clamp(baseManaAbsorptionRate, 0.1f, 30.0f);
        AbsorptionRatePerUpgrade = Math.Clamp(absorptionRatePerUpgrade, 0.5f, 40.0f);
        MaxSpiritBeastUpgradeLevel = Math.Clamp(maxSpiritBeastUpgradeLevel, 1, 20);
        SafeDepthMetersPerAbsorptionUnit = Math.Clamp(safeDepthMetersPerAbsorptionUnit, 20.0f, 600.0f);
        ToxicBuildupRatePerDrain = Math.Clamp(toxicBuildupRatePerDrain, 0.002f, 0.25f);
        ToxicDecayRatePerSec = Math.Clamp(toxicDecayRatePerSec, 0.005f, 0.5f);
        FatalHealthDrainPerSec = Math.Clamp(fatalHealthDrainPerSec, 0.005f, 0.40f);
        BaseUpgradeCostMana = Math.Clamp(baseUpgradeCostMana, 5.0f, 500.0f);
    }

    public static ManaPoisoningSettings Default => new(
        onsetDepthMeters: 1200.0f,
        severeDepthMeters: AbyssalManaLayerSettings.TwoMilesMeters,
        baseDrainAtTwoMilesPerSec: 12.0f,
        depthExponent: 1.65f,
        baseManaAbsorptionRate: 2.0f,
        absorptionRatePerUpgrade: 3.6f,
        maxSpiritBeastUpgradeLevel: 10,
        safeDepthMetersPerAbsorptionUnit: 115.0f,
        toxicBuildupRatePerDrain: 0.018f,
        toxicDecayRatePerSec: 0.045f,
        fatalHealthDrainPerSec: 0.065f,
        baseUpgradeCostMana: 35.0f);
}

/// <summary>
/// Configuration parameters for territorial adolescent bosses emerging from PureManaLake metamorphosis (REQ-PRT-07).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct BossArenaSettings
{
    public readonly int BossCount;
    public readonly float ArenaRingRadiusMeters;
    public readonly float ArenaRadiusMeters;
    public readonly float MetamorphosisDurationSeconds;
    public readonly float EmergenceSpeedMps;
    public readonly float PatrolSpeedMps;
    public readonly float RetreatSpeedMps;
    public readonly float InvasionSpeedMps;
    public readonly float RetreatHpFractionThreshold;
    public readonly float InvasionMinHpFraction;
    public readonly float RecoveryDurationSeconds;
    public readonly float BaseBossMaxHp;
    public readonly float BaseBossStagger;

    public BossArenaSettings(
        int bossCount,
        float arenaRingRadiusMeters,
        float arenaRadiusMeters,
        float metamorphosisDurationSeconds,
        float emergenceSpeedMps,
        float patrolSpeedMps,
        float retreatSpeedMps,
        float invasionSpeedMps,
        float retreatHpFractionThreshold,
        float invasionMinHpFraction,
        float recoveryDurationSeconds,
        float baseBossMaxHp,
        float baseBossStagger)
    {
        BossCount = Math.Clamp(bossCount, 2, ManaPoisoningAndBossArenaEngine.MaxBosses);
        ArenaRingRadiusMeters = Math.Clamp(arenaRingRadiusMeters, 32.0f, 180.0f);
        ArenaRadiusMeters = Math.Clamp(arenaRadiusMeters, 18.0f, 80.0f);
        MetamorphosisDurationSeconds = Math.Clamp(metamorphosisDurationSeconds, 2.0f, 180.0f);
        EmergenceSpeedMps = Math.Clamp(emergenceSpeedMps, 2.0f, 40.0f);
        PatrolSpeedMps = Math.Clamp(patrolSpeedMps, 2.0f, 30.0f);
        RetreatSpeedMps = Math.Clamp(retreatSpeedMps, 4.0f, 50.0f);
        InvasionSpeedMps = Math.Clamp(invasionSpeedMps, 4.0f, 45.0f);
        RetreatHpFractionThreshold = Math.Clamp(retreatHpFractionThreshold, 0.15f, 0.75f);
        InvasionMinHpFraction = Math.Clamp(invasionMinHpFraction, 0.50f, 0.95f);
        RecoveryDurationSeconds = Math.Clamp(recoveryDurationSeconds, 3.0f, 180.0f);
        BaseBossMaxHp = Math.Clamp(baseBossMaxHp, 100.0f, 25000.0f);
        BaseBossStagger = Math.Clamp(baseBossStagger, 20.0f, 2000.0f);
    }

    public static BossArenaSettings Default => new(
        bossCount: 3,
        arenaRingRadiusMeters: 64.0f,
        arenaRadiusMeters: 36.0f,
        metamorphosisDurationSeconds: 18.0f,
        emergenceSpeedMps: 9.0f,
        patrolSpeedMps: 7.5f,
        retreatSpeedMps: 14.5f,
        invasionSpeedMps: 13.0f,
        retreatHpFractionThreshold: 0.50f,
        invasionMinHpFraction: 0.65f,
        recoveryDurationSeconds: 20.0f,
        baseBossMaxHp: 1200.0f,
        baseBossStagger: 160.0f);
}

/// <summary>
/// Per-tick depth mana poisoning and Spirit Beast mana absorption state (REQ-PRT-06).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct DepthManaDrain
{
    public float DepthMeters;
    public float SafeDepthMeters;
    public float RawManaDrainPerSec;
    public float ManaAbsorptionRate;
    public float NetManaDrainPerSec;
    public float ManaPoisoning01;
    public float HealthDrainFractionPerSec;
    public float SafeDwellTimeRemainingSeconds;
    public int SpiritBeastAbsorptionLevel;
    public float AbsorbedManaReservoir;
    public bool IsPoisoned;
    public bool IsFatalExposure;
    public bool IsSpiritBeastOverloaded;
}

/// <summary>
/// Lifecycle stages for a Law IX/XI compliant adolescent endgame boss originating from
/// <see cref="AbyssalStratumZone.PureManaLake"/> metamorphosis (REQ-PRT-07).
/// </summary>
public enum AdolescentBossState : byte
{
    MetamorphosingInManaLake = 0,
    EmergingToMagmaArena = 1,
    PatrollingArena = 2,
    EngagedWithPlayer = 3,
    RetreatingBelowHalfHp = 4,
    RecoveringInManaLake = 5,
    RivalArenaInvasion = 6,
    Defeated = 7
}

/// <summary>
/// Metamorphosis cocoon telemetry inside the Pure Mana Lake before boss emergence (REQ-PRT-07).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ManaLakeMetamorphosis
{
    public int BossId;
    public Vector3 LakeOriginPosition;
    public float Progress01;
    public float AbsorbedLakeManaJoules;
    public float ChrysalisPulsePhase01;
    public bool HasEmerged;
}

/// <summary>
/// Territorial arena anchored in the abyssal magma/cavern stratum.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TerritorialBossArena
{
    public int ArenaId;
    public int OwnerBossId;
    public Vector3 CenterPosition;
    public float RadiusMeters;
    public bool IsRealPlayerFightingHere;
    public int InvadingRivalBossId;
}

/// <summary>
/// Opportunistic rival invasion record triggered strictly when a real player is fighting in another arena.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct RivalArenaInvasion
{
    public int InvaderBossId;
    public int HomeArenaId;
    public int TargetArenaId;
    public ulong StartedMicroTick;
    public float DistanceRemainingMeters;
    public bool IsActive;
}

/// <summary>
/// Live simulation state of a territorial adolescent boss (REQ-PRT-07).
/// Integrates <see cref="BossGauntletState"/> from <see cref="MomentumParryAndBossGauntletEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct AdolescentBoss
{
    public BossGauntletState Gauntlet;
    public AdolescentBossState State;
    public int HomeArenaId;
    public int ActiveArenaId;
    public Vector3 Position;
    public Vector3 Velocity;
    public float HeadingRadians;
    public float BodyScale;
    public float MetamorphosisProgress01;
    public float RecoveryProgress01;
    public float AttackCooldownSeconds;
    public ulong StateEnteredMicroTick;
    public int RetreatCount;
    public int InvasionCount;
    public bool IsInManaLake;
}

/// <summary>
/// Lock-free unmanaged summary snapshot for REQ-PRT-06 and REQ-PRT-07.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ManaPoisoningAndBossArenaSnapshot
{
    public ulong MicroTick;
    public DepthManaDrain Poisoning;
    public RivalArenaInvasion ActiveInvasion;
    public int ArenaCount;
    public int BossCount;
    public int EmergedBossCount;
    public int RetreatingBossCount;
    public int DefeatedBossCount;
    public int HeroCurrentArenaId;
    public bool HeroInCombatWithBoss;
    public float NearestBossDistanceMeters;
    public float NearestBossHpFraction01;
    public AdolescentBossState NearestBossState;
}

/// <summary>
/// Pure C# 60Hz deterministic engine implementing:
/// - REQ-PRT-06 (<c>ManaPoisoning</c> / <c>ManaAbsorptionRate</c> / <c>DepthManaDrain</c>):
///   Extreme depth drains mana and lethally poisons even high-level players; upgrading the spirit beast's
///   mana absorption rate extends safe depth and dwell time.
/// - REQ-PRT-07 (<c>ManaLakeMetamorphosis</c> / <c>AdolescentBoss</c> / <c>RivalArenaInvasion</c>):
///   Territorial adolescent bosses emerge solely from metamorphosis inside the pure mana lake into shared
///   abyssal magma arenas, retreat below 50% HP back to the mana lake, and only invade a rival arena
///   opportunistically when a real player is actively fighting there.
/// Zero <c>Godot.*</c>, zero <c>System.Random</c>, and 0-byte steady-state GC.
/// </summary>
public sealed class ManaPoisoningAndBossArenaEngine
{
    public const int MaxBosses = 4;
    public const float MaxDwellDisplaySeconds = 9999.0f;

    private readonly TerritorialBossArena[] _arenas = new TerritorialBossArena[MaxBosses];
    private readonly ManaLakeMetamorphosis[] _metamorphoses = new ManaLakeMetamorphosis[MaxBosses];
    private readonly AdolescentBoss[] _bosses = new AdolescentBoss[MaxBosses];

    private ulong _worldSeed = 0x3249654F4F44954UL;
    private DeterministicPrng _prng = new(0xB055A4E4A0607UL);
    private int _activeBossCount;
    private int _spiritBeastAbsorptionLevel;
    private float _manaAbsorptionRate;
    private float _manaPoisoning01;
    private float _absorbedManaReservoir;
    private DepthManaDrain _lastDrain;
    private RivalArenaInvasion _activeInvasion;
    private bool _initialized;

    public bool IsInitialized => _initialized;
    public int ArenaCount => _activeBossCount;
    public int BossCount => _activeBossCount;
    public int SpiritBeastAbsorptionLevel => _spiritBeastAbsorptionLevel;
    public float ManaAbsorptionRate => _manaAbsorptionRate;
    public float ManaPoisoning01 => _manaPoisoning01;
    public float AbsorbedManaReservoir => _absorbedManaReservoir;
    public DepthManaDrain LastDepthManaDrain => _lastDrain;
    public RivalArenaInvasion ActiveInvasion => _activeInvasion;

    public ReadOnlySpan<TerritorialBossArena> GetArenas() => _arenas.AsSpan(0, _activeBossCount);
    public ReadOnlySpan<ManaLakeMetamorphosis> GetMetamorphoses() => _metamorphoses.AsSpan(0, _activeBossCount);
    public ReadOnlySpan<AdolescentBoss> GetBosses() => _bosses.AsSpan(0, _activeBossCount);

    public void Reset(
        ulong worldSeed,
        Vector3 arenaBasinOrigin,
        int surfaceY,
        in AbyssalManaLayerSettings abyssSettings,
        in ManaPoisoningSettings poisonSettings,
        in BossArenaSettings bossSettings,
        int initialSpiritBeastLevel = 0)
    {
        _worldSeed = worldSeed == 0 ? 0x3249654F4F44954UL : worldSeed;
        _prng = new DeterministicPrng(_worldSeed ^ 0xB055A4E4A0607UL);

        _activeBossCount = Math.Clamp(bossSettings.BossCount, 2, MaxBosses);
        _spiritBeastAbsorptionLevel = Math.Clamp(initialSpiritBeastLevel, 0, poisonSettings.MaxSpiritBeastUpgradeLevel);
        _manaAbsorptionRate = ComputeAbsorptionRateForLevel(_spiritBeastAbsorptionLevel, in poisonSettings);
        _manaPoisoning01 = 0.0f;
        _absorbedManaReservoir = 0.0f;
        _lastDrain = default;
        _activeInvasion = new RivalArenaInvasion { InvaderBossId = -1, HomeArenaId = -1, TargetArenaId = -1 };

        Array.Clear(_arenas, 0, _arenas.Length);
        Array.Clear(_metamorphoses, 0, _metamorphoses.Length);
        Array.Clear(_bosses, 0, _bosses.Length);

        float magmaTopY = AbyssalManaLayerEngine.GetAbyssalMagmaHorizonWorldY(surfaceY, in abyssSettings);
        float lakeTopY = AbyssalManaLayerEngine.GetPureManaLakeTopWorldY(surfaceY, in abyssSettings);
        float lakeCocoonY = lakeTopY - 12.0f;
        float arenaFloorY = magmaTopY + 2.5f;

        float baseAngle = _prng.NextFloat01() * MathF.Tau;
        float angleStep = MathF.Tau / _activeBossCount;

        for (int i = 0; i < _activeBossCount; i++)
        {
            float angle = baseAngle + (i * angleStep);
            float radialJitter = 0.85f + (_prng.NextFloat01() * 0.30f);
            float r = bossSettings.ArenaRingRadiusMeters * radialJitter;
            float cx = arenaBasinOrigin.X + (MathF.Cos(angle) * r);
            float cz = arenaBasinOrigin.Z + (MathF.Sin(angle) * r);

            Vector3 arenaCenter = new(cx, arenaFloorY, cz);
            Vector3 lakeOrigin = new(cx, lakeCocoonY - (i * 3.0f), cz);

            _arenas[i] = new TerritorialBossArena
            {
                ArenaId = i,
                OwnerBossId = i,
                CenterPosition = arenaCenter,
                RadiusMeters = bossSettings.ArenaRadiusMeters,
                IsRealPlayerFightingHere = false,
                InvadingRivalBossId = -1
            };

            // Bosses start inside PureManaLake in ManaLakeMetamorphosis (staggered so one is nearly ready to emerge)
            float initialProgress = i == 0 ? 0.72f : Math.Clamp(0.20f + (_prng.NextFloat01() * 0.35f), 0.10f, 0.65f);
            _metamorphoses[i] = new ManaLakeMetamorphosis
            {
                BossId = i,
                LakeOriginPosition = lakeOrigin,
                Progress01 = initialProgress,
                AbsorbedLakeManaJoules = initialProgress * 1000.0f,
                ChrysalisPulsePhase01 = 0.0f,
                HasEmerged = false
            };

            float maxHp = bossSettings.BaseBossMaxHp * (1.0f + (i * 0.15f));
            _bosses[i] = new AdolescentBoss
            {
                Gauntlet = new BossGauntletState
                {
                    BossId = i + 1,
                    MaxHp = maxHp,
                    CurrentHp = maxHp,
                    MaxStaggerGauge = bossSettings.BaseBossStagger * (1.0f + (i * 0.10f)),
                    StaggerGauge = 0.0f,
                    PhaseEnteredMicroTick = 0UL,
                    Phase = BossGauntletPhase.Phase1Opening,
                    FinisherVulnerable = 0
                },
                State = AdolescentBossState.MetamorphosingInManaLake,
                HomeArenaId = i,
                ActiveArenaId = i,
                Position = lakeOrigin,
                Velocity = Vector3.Zero,
                HeadingRadians = angle + MathF.PI,
                BodyScale = 1.0f + (i * 0.12f),
                MetamorphosisProgress01 = initialProgress,
                RecoveryProgress01 = 0.0f,
                AttackCooldownSeconds = 0.0f,
                StateEnteredMicroTick = 0UL,
                RetreatCount = 0,
                InvasionCount = 0,
                IsInManaLake = true
            };
        }

        _initialized = true;
    }

    public static float ComputeAbsorptionRateForLevel(int level, in ManaPoisoningSettings settings)
    {
        int clamped = Math.Clamp(level, 0, settings.MaxSpiritBeastUpgradeLevel);
        return settings.BaseManaAbsorptionRate + (clamped * settings.AbsorptionRatePerUpgrade);
    }

    public static float ComputeSafeDepthMeters(float manaAbsorptionRate, in ManaPoisoningSettings settings)
    {
        return settings.OnsetDepthMeters + (MathF.Max(0.0f, manaAbsorptionRate) * settings.SafeDepthMetersPerAbsorptionUnit);
    }

    public static float ComputeNextUpgradeCost(int currentLevel, in ManaPoisoningSettings settings)
    {
        return settings.BaseUpgradeCostMana * MathF.Pow(1.45f, Math.Max(0, currentLevel));
    }

    /// <summary>
    /// Computes raw abyssal depth mana drain (units/sec) before Spirit Beast absorption mitigation (REQ-PRT-06).
    /// Zero heap allocations.
    /// </summary>
    public static float ComputeDepthManaDrain(
        float depthMeters,
        in AbyssalStratumSample stratum,
        in ManaPoisoningSettings settings)
    {
        if (depthMeters <= settings.OnsetDepthMeters)
        {
            return 0.0f;
        }

        float span = MathF.Max(1.0f, settings.SevereDepthMeters - settings.OnsetDepthMeters);
        float normalizedDepth = MathF.Max(0.0f, (depthMeters - settings.OnsetDepthMeters) / span);
        float baseCurve = settings.BaseDrainAtTwoMilesPerSec * MathF.Pow(normalizedDepth, settings.DepthExponent);

        float zoneFactor = stratum.Zone switch
        {
            AbyssalStratumZone.PureManaLake => 2.15f,
            AbyssalStratumZone.AbyssalMagma => 1.55f,
            AbyssalStratumZone.AbyssalCrustRock => 1.15f,
            AbyssalStratumZone.TripleBarrier or AbyssalStratumZone.BarrierInterstice or AbyssalStratumZone.BelowMapBottom => 1.85f,
            AbyssalStratumZone.AbyssalCavernAir => 1.10f,
            _ => 1.0f
        };

        float ambientMultiplier = 1.0f + (Math.Clamp(stratum.ManaConcentration01, 0.0f, 1.0f) * 0.75f);
        return baseCurve * zoneFactor * ambientMultiplier;
    }

    /// <summary>
    /// Upgrades the Spirit Beast's <see cref="ManaAbsorptionRate"/> using available mana/essence,
    /// extending safe depth and dwell time (REQ-PRT-06).
    /// </summary>
    public bool TryUpgradeSpiritBeastAbsorption(
        ref float availableManaOrEssence,
        in ManaPoisoningSettings settings,
        out float costPaid)
    {
        costPaid = 0.0f;
        if (_spiritBeastAbsorptionLevel >= settings.MaxSpiritBeastUpgradeLevel)
        {
            return false;
        }

        float cost = ComputeNextUpgradeCost(_spiritBeastAbsorptionLevel, in settings);
        if (availableManaOrEssence < cost)
        {
            return false;
        }

        availableManaOrEssence -= cost;
        costPaid = cost;
        _spiritBeastAbsorptionLevel++;
        _manaAbsorptionRate = ComputeAbsorptionRateForLevel(_spiritBeastAbsorptionLevel, in settings);
        return true;
    }

    /// <summary>
    /// Grants a direct Spirit Beast mana absorption upgrade tier (e.g. from quest/artifact or command)
    /// without requiring mana currency.
    /// </summary>
    public bool GrantSpiritBeastAbsorptionUpgrade(in ManaPoisoningSettings settings)
    {
        if (_spiritBeastAbsorptionLevel >= settings.MaxSpiritBeastUpgradeLevel)
        {
            return false;
        }

        _spiritBeastAbsorptionLevel++;
        _manaAbsorptionRate = ComputeAbsorptionRateForLevel(_spiritBeastAbsorptionLevel, in settings);
        return true;
    }

    /// <summary>
    /// Evaluates REQ-PRT-06 depth mana poisoning for one 60Hz tick and applies real mana drain
    /// and anatomical organ stress onto <see cref="PawnHealthSet"/> so unshielded high-level players die.
    /// Zero heap allocations.
    /// </summary>
    public DepthManaDrain StepDepthManaPoisoning(
        float depthMeters,
        in AbyssalStratumSample stratum,
        in ManaPoisoningSettings settings,
        ref float heroManaCurrent,
        float heroManaMax,
        ref PawnHealthSet heroHealth,
        float dtSeconds)
    {
        float rawDrain = ComputeDepthManaDrain(depthMeters, in stratum, in settings);
        float safeDepth = ComputeSafeDepthMeters(_manaAbsorptionRate, in settings);

        // Even above safe depth threshold, extreme pure mana lake / magma immersion adds residual strain
        float depthExceedsSafe = MathF.Max(0.0f, depthMeters - safeDepth);
        float netDrain = MathF.Max(0.0f, rawDrain - _manaAbsorptionRate);
        if (depthExceedsSafe > 0.0f && netDrain <= 0.0f)
        {
            // Gradual pressure leak once past safe depth
            netDrain = depthExceedsSafe * 0.015f;
        }

        float absorbedThisTick = MathF.Min(rawDrain, _manaAbsorptionRate) * dtSeconds;
        if (absorbedThisTick > 0.0f)
        {
            _absorbedManaReservoir = MathF.Min(500.0f, _absorbedManaReservoir + absorbedThisTick);
        }
        else if (_absorbedManaReservoir > 0.0f)
        {
            _absorbedManaReservoir = MathF.Max(0.0f, _absorbedManaReservoir - (1.5f * dtSeconds));
        }

        if (netDrain > 0.0f)
        {
            float manaDrained = netDrain * dtSeconds;
            heroManaCurrent = MathF.Max(0.0f, heroManaCurrent - manaDrained);
            _manaPoisoning01 = Math.Clamp(_manaPoisoning01 + (netDrain * settings.ToxicBuildupRatePerDrain * dtSeconds), 0.0f, 1.0f);
        }
        else
        {
            _manaPoisoning01 = Math.Clamp(_manaPoisoning01 - (settings.ToxicDecayRatePerSec * dtSeconds), 0.0f, 1.0f);
        }

        bool manaDepleted = heroManaCurrent <= 0.01f;
        bool isPoisoned = _manaPoisoning01 > 0.02f || netDrain > 0.0f;
        bool isFatalExposure = netDrain > 0.0f && (_manaPoisoning01 >= 0.35f || manaDepleted);

        float healthDrainFractionPerSec = 0.0f;
        if (isFatalExposure && !heroHealth.IsDead)
        {
            float severityScale = 0.45f + (0.95f * _manaPoisoning01) + (manaDepleted ? 0.50f : 0.0f);
            healthDrainFractionPerSec = settings.FatalHealthDrainPerSec * severityScale;
            float fracTick = healthDrainFractionPerSec * dtSeconds;

            heroHealth.BloodLoss = Math.Clamp(heroHealth.BloodLoss + (fracTick * 0.70f), 0.0f, 1.0f);
            heroHealth.Pain = Math.Clamp(heroHealth.Pain + (fracTick * 0.55f), 0.0f, 1.0f);

            // Inflict distributed internal mana-toxicity trauma on heart/lungs/brain
            float organDmg = fracTick * 24.0f;
            heroHealth.InflictDamage(PawnBodyPartIndex.Heart, organDmg * 0.45f);
            heroHealth.InflictDamage(PawnBodyPartIndex.LeftLung, organDmg * 0.20f);
            heroHealth.InflictDamage(PawnBodyPartIndex.RightLung, organDmg * 0.20f);
            heroHealth.InflictDamage(PawnBodyPartIndex.Brain, organDmg * 0.15f);

            if (heroHealth.BloodLoss >= 0.85f)
            {
                heroHealth.IsDead = true;
            }
        }

        // Estimate safe dwell time remaining at current depth & absorption rate
        float dwellSeconds;
        if (netDrain <= 0.001f && _manaPoisoning01 <= 0.01f)
        {
            dwellSeconds = MaxDwellDisplaySeconds;
        }
        else if (netDrain <= 0.001f)
        {
            dwellSeconds = MaxDwellDisplaySeconds;
        }
        else
        {
            float timeUntilManaEmpty = heroManaCurrent / MathF.Max(0.01f, netDrain);
            float timeUntilToxicThreshold = MathF.Max(0.0f, 1.0f - _manaPoisoning01) /
                                            MathF.Max(0.001f, netDrain * settings.ToxicBuildupRatePerDrain);
            float effectiveHpFrac = MathF.Max(0.0f, 1.0f - heroHealth.BloodLoss);
            float lethalTime = effectiveHpFrac / MathF.Max(0.005f, settings.FatalHealthDrainPerSec);
            dwellSeconds = Math.Clamp(MathF.Min(timeUntilToxicThreshold, timeUntilManaEmpty + lethalTime), 0.0f, MaxDwellDisplaySeconds);
        }

        _lastDrain = new DepthManaDrain
        {
            DepthMeters = depthMeters,
            SafeDepthMeters = safeDepth,
            RawManaDrainPerSec = rawDrain,
            ManaAbsorptionRate = _manaAbsorptionRate,
            NetManaDrainPerSec = netDrain,
            ManaPoisoning01 = _manaPoisoning01,
            HealthDrainFractionPerSec = healthDrainFractionPerSec,
            SafeDwellTimeRemainingSeconds = dwellSeconds,
            SpiritBeastAbsorptionLevel = _spiritBeastAbsorptionLevel,
            AbsorbedManaReservoir = _absorbedManaReservoir,
            IsPoisoned = isPoisoned,
            IsFatalExposure = isFatalExposure,
            IsSpiritBeastOverloaded = netDrain > 0.0f && rawDrain > _manaAbsorptionRate
        };

        return _lastDrain;
    }

    /// <summary>
    /// Applies a combat strike to a specific territorial <see cref="AdolescentBoss"/> using
    /// <see cref="MomentumParryAndBossGauntletEngine.StepBossGauntletHit"/> and immediately triggers
    /// the Law IX/XI &lt;50% HP retreat into the PureManaLake if crossed.
    /// </summary>
    public bool TryStrikeBoss(
        int bossIndex,
        float incomingDamage,
        float staggerDelta,
        ulong microTick,
        in BossArenaSettings bossSettings,
        out bool triggeredRetreat)
    {
        triggeredRetreat = false;
        if ((uint)bossIndex >= (uint)_activeBossCount) return false;

        ref AdolescentBoss boss = ref _bosses[bossIndex];
        if (boss.State is AdolescentBossState.MetamorphosingInManaLake
            or AdolescentBossState.RecoveringInManaLake
            or AdolescentBossState.Defeated)
        {
            return false;
        }

        MomentumParryAndBossGauntletEngine.StepBossGauntletHit(
            ref boss.Gauntlet,
            incomingDamage,
            staggerDelta,
            microTick);

        if (boss.Gauntlet.Phase == BossGauntletPhase.Defeated || boss.Gauntlet.CurrentHp <= 0.0f)
        {
            boss.State = AdolescentBossState.Defeated;
            boss.Velocity = Vector3.Zero;
            boss.StateEnteredMicroTick = microTick;
            ClearInvasionIfInvolvingBoss(bossIndex);
            return true;
        }

        float hpFraction = boss.Gauntlet.CurrentHp / MathF.Max(1.0f, boss.Gauntlet.MaxHp);
        if (hpFraction < bossSettings.RetreatHpFractionThreshold &&
            boss.State != AdolescentBossState.RetreatingBelowHalfHp)
        {
            boss.State = AdolescentBossState.RetreatingBelowHalfHp;
            boss.StateEnteredMicroTick = microTick;
            boss.RetreatCount++;
            ClearInvasionIfInvolvingBoss(bossIndex);
            triggeredRetreat = true;
        }
        else if (boss.State == AdolescentBossState.PatrollingArena || boss.State == AdolescentBossState.EmergingToMagmaArena)
        {
            boss.State = AdolescentBossState.EngagedWithPlayer;
            boss.StateEnteredMicroTick = microTick;
        }

        return true;
    }

    /// <summary>
    /// Evaluates a player parry against an attacking boss using <see cref="MomentumParryAndBossGauntletEngine"/>.
    /// Perfect parries stagger the boss directly through the gauntlet state machine.
    /// </summary>
    public bool TryParryBossStrike(
        int bossIndex,
        float timingErrorSeconds,
        float parryWindowSeconds,
        ulong microTick,
        out ParryExchangeOutcome outcome)
    {
        outcome = default;
        if ((uint)bossIndex >= (uint)_activeBossCount) return false;

        ref AdolescentBoss boss = ref _bosses[bossIndex];
        if (boss.State is AdolescentBossState.Defeated or AdolescentBossState.MetamorphosingInManaLake or AdolescentBossState.RecoveringInManaLake)
        {
            return false;
        }

        Vector3 strikeVel = boss.Velocity.LengthSquared() > 0.25f ? boss.Velocity : new Vector3(12.0f, 0.0f, 0.0f);
        MomentumParryAndBossGauntletEngine.EvaluateMomentumParry(
            in strikeVel,
            attackerMassKg: 420.0f * boss.BodyScale,
            defenderMassKg: 82.0f,
            timingErrorSeconds,
            parryWindowSeconds,
            out outcome);

        if (outcome.Deflected != 0)
        {
            float stagger = outcome.IsPerfectMomentumParry != 0 ? 55.0f : 25.0f;
            float counterDmg = outcome.IsPerfectMomentumParry != 0 ? 45.0f : 15.0f;
            MomentumParryAndBossGauntletEngine.StepBossGauntletHit(ref boss.Gauntlet, counterDmg, stagger, microTick);
        }

        return true;
    }

    /// <summary>
    /// Advances 60Hz depth mana poisoning and territorial adolescent boss AI (metamorphosis emergence,
    /// arena patrol/combat, &lt;50% HP retreat to PureManaLake, and opportunistic rival arena invasion
    /// strictly when a real player is fighting in a rival's arena). Zero steady-state heap allocations.
    /// </summary>
    public ManaPoisoningAndBossArenaSnapshot StepMicroTick(
        ulong microTick,
        Vector3 heroPosition,
        bool isRealPlayerHeroActive,
        int surfaceY,
        in AbyssalManaLayerSettings abyssSettings,
        in AbyssalStratumSample heroStratum,
        in ManaPoisoningSettings poisonSettings,
        in BossArenaSettings bossSettings,
        ref float heroManaCurrent,
        float heroManaMax,
        ref PawnHealthSet heroHealth,
        out int bossStrikeDamagePlayerIndex,
        out float bossStrikeDamage)
    {
        bossStrikeDamagePlayerIndex = -1;
        bossStrikeDamage = 0.0f;

        if (!_initialized)
        {
            Reset(_worldSeed, new Vector3(heroPosition.X, 0.0f, heroPosition.Z), surfaceY, in abyssSettings, in poisonSettings, in bossSettings);
        }

        const float dt = SimulationConstants.FixedMicroDeltaTime;
        float heroDepth = surfaceY - heroPosition.Y;

        // 1. REQ-PRT-06: Depth Mana Poisoning & Spirit Beast Mana Absorption
        DepthManaDrain drain = StepDepthManaPoisoning(
            heroDepth,
            in heroStratum,
            in poisonSettings,
            ref heroManaCurrent,
            heroManaMax,
            ref heroHealth,
            dt);

        // 2. Determine which TerritorialBossArena (if any) the real player is fighting inside
        int heroArenaId = FindArenaContainingPlayer(heroPosition);
        bool heroInCombat = false;

        for (int a = 0; a < _activeBossCount; a++)
        {
            _arenas[a].IsRealPlayerFightingHere = false;
        }

        float magmaFloorY = AbyssalManaLayerEngine.GetAbyssalMagmaHorizonWorldY(surfaceY, in abyssSettings) + 2.5f;
        float lakeSurfaceY = AbyssalManaLayerEngine.GetPureManaLakeTopWorldY(surfaceY, in abyssSettings);

        // 3. Step each AdolescentBoss lifecycle (metamorphosis -> emergence -> fight -> <50% retreat -> recovery)
        for (int i = 0; i < _activeBossCount; i++)
        {
            ref AdolescentBoss boss = ref _bosses[i];
            ref ManaLakeMetamorphosis meta = ref _metamorphoses[i];
            ref TerritorialBossArena homeArena = ref _arenas[boss.HomeArenaId];

            if (boss.AttackCooldownSeconds > 0.0f)
            {
                boss.AttackCooldownSeconds = MathF.Max(0.0f, boss.AttackCooldownSeconds - dt);
            }

            switch (boss.State)
            {
                case AdolescentBossState.MetamorphosingInManaLake:
                {
                    boss.IsInManaLake = true;
                    meta.ChrysalisPulsePhase01 = 0.5f + 0.5f * MathF.Sin((microTick * 0.07f) + i * 1.3f);
                    float rate = 1.0f / MathF.Max(0.5f, bossSettings.MetamorphosisDurationSeconds);
                    meta.Progress01 = Math.Clamp(meta.Progress01 + (rate * dt), 0.0f, 1.0f);
                    meta.AbsorbedLakeManaJoules = meta.Progress01 * 1000.0f;
                    boss.MetamorphosisProgress01 = meta.Progress01;
                    boss.Position = meta.LakeOriginPosition + new Vector3(0.0f, MathF.Sin((microTick * 0.05f) + i) * 0.45f, 0.0f);
                    boss.Velocity = Vector3.Zero;

                    if (meta.Progress01 >= 1.0f)
                    {
                        meta.HasEmerged = true;
                        boss.State = AdolescentBossState.EmergingToMagmaArena;
                        boss.StateEnteredMicroTick = microTick;
                    }
                    break;
                }

                case AdolescentBossState.EmergingToMagmaArena:
                {
                    Vector3 target = homeArena.CenterPosition;
                    bool arrived = MoveTowards(ref boss.Position, ref boss.Velocity, ref boss.HeadingRadians, target, bossSettings.EmergenceSpeedMps, dt, stopDistance: 1.5f);
                    boss.IsInManaLake = boss.Position.Y <= lakeSurfaceY;
                    if (arrived)
                    {
                        boss.IsInManaLake = false;
                        boss.ActiveArenaId = boss.HomeArenaId;
                        boss.State = AdolescentBossState.PatrollingArena;
                        boss.StateEnteredMicroTick = microTick;
                    }
                    break;
                }

                case AdolescentBossState.PatrollingArena:
                {
                    boss.IsInManaLake = false;
                    float orbitAng = (microTick * 0.015f) + (i * 2.1f);
                    float orbitR = homeArena.RadiusMeters * 0.42f;
                    Vector3 patrolTarget = homeArena.CenterPosition + new Vector3(MathF.Cos(orbitAng) * orbitR, 1.8f + MathF.Sin(orbitAng * 2.0f) * 0.6f, MathF.Sin(orbitAng) * orbitR);
                    MoveTowards(ref boss.Position, ref boss.Velocity, ref boss.HeadingRadians, patrolTarget, bossSettings.PatrolSpeedMps, dt, stopDistance: 0.5f);

                    if (isRealPlayerHeroActive && heroArenaId == boss.HomeArenaId)
                    {
                        boss.State = AdolescentBossState.EngagedWithPlayer;
                        boss.StateEnteredMicroTick = microTick;
                        homeArena.IsRealPlayerFightingHere = true;
                        heroInCombat = true;
                    }
                    break;
                }

                case AdolescentBossState.EngagedWithPlayer:
                {
                    boss.IsInManaLake = false;
                    float hpFrac = boss.Gauntlet.CurrentHp / MathF.Max(1.0f, boss.Gauntlet.MaxHp);
                    if (hpFrac < bossSettings.RetreatHpFractionThreshold)
                    {
                        boss.State = AdolescentBossState.RetreatingBelowHalfHp;
                        boss.StateEnteredMicroTick = microTick;
                        boss.RetreatCount++;
                        ClearInvasionIfInvolvingBoss(i);
                        break;
                    }

                    bool playerStillInArena = isRealPlayerHeroActive && heroArenaId == boss.ActiveArenaId;
                    if (!playerStillInArena)
                    {
                        boss.ActiveArenaId = boss.HomeArenaId;
                        boss.State = AdolescentBossState.PatrollingArena;
                        boss.StateEnteredMicroTick = microTick;
                        break;
                    }

                    _arenas[boss.ActiveArenaId].IsRealPlayerFightingHere = true;
                    heroInCombat = true;

                    Vector3 engageTarget = new(heroPosition.X, MathF.Max(magmaFloorY, heroPosition.Y + 1.2f), heroPosition.Z);
                    MoveTowards(ref boss.Position, ref boss.Velocity, ref boss.HeadingRadians, engageTarget, bossSettings.PatrolSpeedMps * 1.25f, dt, stopDistance: 3.2f);

                    float distToHero = Vector3.Distance(boss.Position, heroPosition);
                    if (distToHero <= 4.2f && boss.AttackCooldownSeconds <= 0.0f && !heroHealth.IsDead)
                    {
                        boss.AttackCooldownSeconds = 2.4f;
                        bossStrikeDamagePlayerIndex = i;
                        bossStrikeDamage = 14.0f * boss.BodyScale;
                    }
                    break;
                }

                case AdolescentBossState.RetreatingBelowHalfHp:
                {
                    Vector3 retreatTarget = meta.LakeOriginPosition;
                    bool reachedLake = MoveTowards(ref boss.Position, ref boss.Velocity, ref boss.HeadingRadians, retreatTarget, bossSettings.RetreatSpeedMps, dt, stopDistance: 1.5f);
                    boss.IsInManaLake = boss.Position.Y <= lakeSurfaceY;
                    if (reachedLake)
                    {
                        boss.IsInManaLake = true;
                        boss.RecoveryProgress01 = 0.0f;
                        boss.ActiveArenaId = boss.HomeArenaId;
                        boss.State = AdolescentBossState.RecoveringInManaLake;
                        boss.StateEnteredMicroTick = microTick;
                    }
                    break;
                }

                case AdolescentBossState.RecoveringInManaLake:
                {
                    boss.IsInManaLake = true;
                    float rate = 1.0f / MathF.Max(1.0f, bossSettings.RecoveryDurationSeconds);
                    boss.RecoveryProgress01 = Math.Clamp(boss.RecoveryProgress01 + (rate * dt), 0.0f, 1.0f);
                    boss.Gauntlet.CurrentHp = MathF.Min(boss.Gauntlet.MaxHp, boss.Gauntlet.CurrentHp + (boss.Gauntlet.MaxHp * rate * 0.75f * dt));
                    boss.Position = meta.LakeOriginPosition + new Vector3(0.0f, MathF.Sin((microTick * 0.08f) + i) * 0.6f, 0.0f);
                    boss.Velocity = Vector3.Zero;

                    if (boss.RecoveryProgress01 >= 1.0f && boss.Gauntlet.CurrentHp >= boss.Gauntlet.MaxHp * 0.85f)
                    {
                        boss.Gauntlet.Phase = BossGauntletPhase.Phase1Opening;
                        boss.Gauntlet.StaggerGauge = 0.0f;
                        boss.Gauntlet.FinisherVulnerable = 0;
                        boss.State = AdolescentBossState.EmergingToMagmaArena;
                        boss.StateEnteredMicroTick = microTick;
                    }
                    break;
                }

                case AdolescentBossState.RivalArenaInvasion:
                {
                    boss.IsInManaLake = false;
                    float hpFrac = boss.Gauntlet.CurrentHp / MathF.Max(1.0f, boss.Gauntlet.MaxHp);
                    if (hpFrac < bossSettings.RetreatHpFractionThreshold)
                    {
                        boss.State = AdolescentBossState.RetreatingBelowHalfHp;
                        boss.StateEnteredMicroTick = microTick;
                        boss.RetreatCount++;
                        ClearInvasionIfInvolvingBoss(i);
                        break;
                    }

                    // Abort invasion and return home if no real player is fighting in the target arena anymore
                    bool targetStillActiveFight = isRealPlayerHeroActive &&
                                                  heroArenaId == boss.ActiveArenaId &&
                                                  boss.ActiveArenaId >= 0 &&
                                                  boss.ActiveArenaId < _activeBossCount;
                    if (!targetStillActiveFight)
                    {
                        ClearInvasionIfInvolvingBoss(i);
                        boss.ActiveArenaId = boss.HomeArenaId;
                        boss.State = AdolescentBossState.EmergingToMagmaArena;
                        boss.StateEnteredMicroTick = microTick;
                        break;
                    }

                    _arenas[boss.ActiveArenaId].IsRealPlayerFightingHere = true;
                    heroInCombat = true;

                    Vector3 target = new(heroPosition.X, MathF.Max(magmaFloorY, heroPosition.Y + 1.8f), heroPosition.Z);
                    MoveTowards(ref boss.Position, ref boss.Velocity, ref boss.HeadingRadians, target, bossSettings.InvasionSpeedMps, dt, stopDistance: 3.6f);

                    float distToTarget = Vector3.Distance(boss.Position, heroPosition);
                    if (_activeInvasion.IsActive && _activeInvasion.InvaderBossId == i)
                    {
                        _activeInvasion.DistanceRemainingMeters = distToTarget;
                    }

                    if (distToTarget <= 4.5f && boss.AttackCooldownSeconds <= 0.0f && !heroHealth.IsDead)
                    {
                        boss.AttackCooldownSeconds = 2.8f;
                        bossStrikeDamagePlayerIndex = i;
                        bossStrikeDamage = 12.0f * boss.BodyScale;
                    }
                    break;
                }

                case AdolescentBossState.Defeated:
                    boss.Velocity = Vector3.Zero;
                    break;
            }
        }

        // 4. Opportunistic Rival Arena Invasion check (ONLY when a real player is actively fighting in a rival's arena)
        if (isRealPlayerHeroActive && heroInCombat && heroArenaId >= 0 && !_activeInvasion.IsActive)
        {
            TryTriggerOpportunisticRivalInvasion(heroArenaId, microTick, in bossSettings);
        }

        // 5. Build telemetry summary
        int emergedCount = 0;
        int retreatingCount = 0;
        int defeatedCount = 0;
        float nearestDist = float.MaxValue;
        float nearestHpFrac = 1.0f;
        AdolescentBossState nearestState = AdolescentBossState.MetamorphosingInManaLake;

        for (int i = 0; i < _activeBossCount; i++)
        {
            ref readonly AdolescentBoss b = ref _bosses[i];
            if (b.State != AdolescentBossState.MetamorphosingInManaLake && b.State != AdolescentBossState.RecoveringInManaLake)
            {
                emergedCount++;
            }
            if (b.State == AdolescentBossState.RetreatingBelowHalfHp) retreatingCount++;
            if (b.State == AdolescentBossState.Defeated) defeatedCount++;

            float d = Vector3.Distance(heroPosition, b.Position);
            if (d < nearestDist)
            {
                nearestDist = d;
                nearestHpFrac = b.Gauntlet.CurrentHp / MathF.Max(1.0f, b.Gauntlet.MaxHp);
                nearestState = b.State;
            }
        }

        if (nearestDist == float.MaxValue) nearestDist = 0.0f;

        return new ManaPoisoningAndBossArenaSnapshot
        {
            MicroTick = microTick,
            Poisoning = drain,
            ActiveInvasion = _activeInvasion,
            ArenaCount = _activeBossCount,
            BossCount = _activeBossCount,
            EmergedBossCount = emergedCount,
            RetreatingBossCount = retreatingCount,
            DefeatedBossCount = defeatedCount,
            HeroCurrentArenaId = heroArenaId,
            HeroInCombatWithBoss = heroInCombat,
            NearestBossDistanceMeters = nearestDist,
            NearestBossHpFraction01 = nearestHpFrac,
            NearestBossState = nearestState
        };
    }

    private int FindArenaContainingPlayer(Vector3 heroPosition)
    {
        for (int i = 0; i < _activeBossCount; i++)
        {
            ref readonly TerritorialBossArena arena = ref _arenas[i];
            float dx = heroPosition.X - arena.CenterPosition.X;
            float dz = heroPosition.Z - arena.CenterPosition.Z;
            float dy = MathF.Abs(heroPosition.Y - arena.CenterPosition.Y);
            if ((dx * dx) + (dz * dz) <= (arena.RadiusMeters * arena.RadiusMeters) && dy <= 40.0f)
            {
                return arena.ArenaId;
            }
        }
        return -1;
    }

    private void TryTriggerOpportunisticRivalInvasion(int contestedArenaId, ulong microTick, in BossArenaSettings bossSettings)
    {
        if (!_arenas[contestedArenaId].IsRealPlayerFightingHere) return;

        int chosenRival = -1;
        float bestDist = float.MaxValue;

        for (int i = 0; i < _activeBossCount; i++)
        {
            ref readonly AdolescentBoss candidate = ref _bosses[i];
            if (candidate.HomeArenaId == contestedArenaId) continue;
            if (candidate.State != AdolescentBossState.PatrollingArena) continue;

            float hpFrac = candidate.Gauntlet.CurrentHp / MathF.Max(1.0f, candidate.Gauntlet.MaxHp);
            if (hpFrac < bossSettings.InvasionMinHpFraction) continue;

            float d = Vector3.Distance(candidate.Position, _arenas[contestedArenaId].CenterPosition);
            if (d < bestDist)
            {
                bestDist = d;
                chosenRival = i;
            }
        }

        if (chosenRival < 0) return;

        ref AdolescentBoss invader = ref _bosses[chosenRival];
        invader.State = AdolescentBossState.RivalArenaInvasion;
        invader.ActiveArenaId = contestedArenaId;
        invader.StateEnteredMicroTick = microTick;
        invader.InvasionCount++;

        _arenas[contestedArenaId].InvadingRivalBossId = chosenRival;
        _activeInvasion = new RivalArenaInvasion
        {
            InvaderBossId = chosenRival,
            HomeArenaId = invader.HomeArenaId,
            TargetArenaId = contestedArenaId,
            StartedMicroTick = microTick,
            DistanceRemainingMeters = bestDist,
            IsActive = true
        };
    }

    private void ClearInvasionIfInvolvingBoss(int bossIndex)
    {
        if (!_activeInvasion.IsActive || _activeInvasion.InvaderBossId != bossIndex) return;

        if (_activeInvasion.TargetArenaId >= 0 && _activeInvasion.TargetArenaId < _activeBossCount)
        {
            _arenas[_activeInvasion.TargetArenaId].InvadingRivalBossId = -1;
        }
        _activeInvasion = new RivalArenaInvasion { InvaderBossId = -1, HomeArenaId = -1, TargetArenaId = -1, IsActive = false };
    }

    private static bool MoveTowards(
        ref Vector3 position,
        ref Vector3 velocity,
        ref float headingRadians,
        Vector3 target,
        float speedMps,
        float dt,
        float stopDistance)
    {
        Vector3 delta = target - position;
        float distSq = delta.LengthSquared();
        if (distSq <= stopDistance * stopDistance)
        {
            velocity = Vector3.Zero;
            return true;
        }

        float dist = MathF.Sqrt(distSq);
        Vector3 dir = delta / dist;
        float step = MathF.Min(dist - stopDistance, speedMps * dt);
        if (step <= 0.0f)
        {
            velocity = Vector3.Zero;
            return true;
        }

        velocity = dir * speedMps;
        position += dir * step;
        if ((dir.X * dir.X) + (dir.Z * dir.Z) > 0.0001f)
        {
            headingRadians = MathF.Atan2(dir.X, dir.Z);
        }
        return false;
    }
}
