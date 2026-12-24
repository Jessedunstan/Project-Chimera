using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Voxels;

namespace Chimera.Core.Abyssal;

/// <summary>
/// Distinct party buff archetype contributed by a hero or companion resting at a <see cref="RestCampfire"/>.
/// Unique buffs from every resting party member stack at the fire (REQ-PRT-04).
/// </summary>
public enum CampfireBuffKind : byte
{
    None = 0,
    HearthWarmth = 1,       // +Health mending & thermal comfort
    ArcaneEmber = 2,        // +Mana restoration multiplier
    StaminaVigor = 3,       // +Stamina restoration & exertion relief
    NourishingStew = 4,     // +Food satiation & metabolic efficiency
    RestorativeSlumber = 5, // +Sleep / rest energy recovery multiplier
    StonewallResolve = 6,   // +Pain reduction & trauma damping
    RunicFocus = 7,         // +Spellcraft & strike steadiness
    SpiritHarmony = 8       // +Morale / abyssal mana resistance
}

/// <summary>
/// Unmanaged continuous settings for <see cref="RestCampfireEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct RestCampfireSettings
{
    public readonly float WarmthRadiusMeters;
    public readonly float BaseHealFractionPerSec;
    public readonly float BaseManaPerSec;
    public readonly float BaseStaminaPerSec;
    public readonly float BaseNourishPerSec;
    public readonly float BaseSleepRestPerSec;
    public readonly float BasePainReliefPerSec;
    public readonly float UniquePartyBuffStackBonus;
    public readonly float DefaultFuelSeconds;
    public readonly float BuffLingerSeconds;
    public readonly float LitTemperatureKelvin;

    public RestCampfireSettings(
        float warmthRadiusMeters,
        float baseHealFractionPerSec,
        float baseManaPerSec,
        float baseStaminaPerSec,
        float baseNourishPerSec,
        float baseSleepRestPerSec,
        float basePainReliefPerSec,
        float uniquePartyBuffStackBonus,
        float defaultFuelSeconds,
        float buffLingerSeconds,
        float litTemperatureKelvin)
    {
        WarmthRadiusMeters = Math.Clamp(warmthRadiusMeters, 1.5f, 32.0f);
        BaseHealFractionPerSec = Math.Clamp(baseHealFractionPerSec, 0.001f, 0.5f);
        BaseManaPerSec = Math.Clamp(baseManaPerSec, 0.5f, 200.0f);
        BaseStaminaPerSec = Math.Clamp(baseStaminaPerSec, 0.5f, 250.0f);
        BaseNourishPerSec = Math.Clamp(baseNourishPerSec, 0.002f, 0.5f);
        BaseSleepRestPerSec = Math.Clamp(baseSleepRestPerSec, 0.002f, 0.5f);
        BasePainReliefPerSec = Math.Clamp(basePainReliefPerSec, 0.001f, 0.5f);
        UniquePartyBuffStackBonus = Math.Clamp(uniquePartyBuffStackBonus, 0.02f, 1.0f);
        DefaultFuelSeconds = Math.Clamp(defaultFuelSeconds, 10.0f, 7200.0f);
        BuffLingerSeconds = Math.Clamp(buffLingerSeconds, 5.0f, 1800.0f);
        LitTemperatureKelvin = Math.Clamp(litTemperatureKelvin, 450.0f, 1800.0f);
    }

    public static RestCampfireSettings Default => new(
        warmthRadiusMeters: 6.5f,
        baseHealFractionPerSec: 0.035f,
        baseManaPerSec: 14.0f,
        baseStaminaPerSec: 22.0f,
        baseNourishPerSec: 0.045f,
        baseSleepRestPerSec: 0.070f,
        basePainReliefPerSec: 0.040f,
        uniquePartyBuffStackBonus: 0.18f,
        defaultFuelSeconds: 600.0f,
        buffLingerSeconds: 180.0f,
        litTemperatureKelvin: 920.0f);
}

/// <summary>
/// Unmanaged per-participant buff contribution record stored inside a campfire's stacked buff ring.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CampfireBuff
{
    public ulong ContributorEntityId;
    public CampfireBuffKind Kind;
    public float Potency01;
    public ulong LastRefreshedTick;
    public ulong ExpiresAtTick;
    public uint SignatureHash;
    public bool IsActive;
}

/// <summary>
/// Unmanaged runtime state of an active or extinguished world campfire site.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct RestCampfire
{
    public uint CampfireId;
    public ulong OwnerEntityId;
    public Vector3 Position;
    public int VoxelX;
    public int VoxelY;
    public int VoxelZ;
    public float RadiusMeters;
    public float FuelSecondsRemaining;
    public float MaxFuelSeconds;
    public float HeatKelvin;
    public float FlameFlicker01;
    public byte ActiveOccupantCount;
    public byte StackedBuffCount;
    public ushort StackedBuffMask;
    public float CombinedEffectMultiplier;
    public bool IsLit;
    public bool IsOccupied;
}

/// <summary>
/// Input descriptor for a hero or party companion evaluating campfire rest on a 60Hz micro-tick.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CampfireRestParticipant
{
    public ulong EntityId;
    public Vector3 Position;
    public bool IsAlive;
    public bool IsPlayer;
    public bool WantsToRest;
    public CampfireBuffKind PreferredBuffKind;
    public uint TraitSignature;
    public float HealthFraction01;
    public float ManaCurrent;
    public float ManaMax;
    public float StaminaCurrent;
    public float StaminaMax;
    public float Nourishment01;
    public float SleepRest01;
}

/// <summary>
/// Per-tick restorative output for one participant resting at a campfire (<see cref="RestCampfireEngine"/>).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CampfireRest
{
    public ulong EntityId;
    public uint ActiveCampfireId;
    public float HealFractionDelta;
    public float ManaDelta;
    public float StaminaDelta;
    public float NourishDelta;
    public float SleepRestDelta;
    public float PainReliefDelta;
    public float TotalBuffMultiplier;
    public ushort ActiveBuffMask;
    public byte StackedUniqueBuffCount;
    public bool IsRestingAtFire;
    public bool CountsAsSleep;
}

/// <summary>
/// Immutable unmanaged summary published across the lock-free snapshot boundary.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct RestCampfireSnapshot
{
    public ulong MicroTick;
    public int ActiveCampfireCount;
    public int LitCampfireCount;
    public int TotalRestingPartyMembers;
    public uint PrimaryCampfireId;
    public Vector3 PrimaryCampfirePosition;
    public float PrimaryFuelSecondsRemaining;
    public float PrimaryFlameFlicker01;
    public float PrimaryBuffMultiplier;
    public byte PrimaryStackedBuffCount;
    public ushort PrimaryBuffMask;
    public bool PrimaryIsLit;
    public bool HeroIsRestingAtFire;
    public bool HeroCountsAsSleep;
    public float HeroHealRatePerSec;
    public float HeroManaRatePerSec;
    public float HeroStaminaRatePerSec;
    public float HeroNourishRatePerSec;
    public float HeroSleepRatePerSec;
    public float TotalHealApplied;
    public float TotalManaRestored;
    public float TotalStaminaRestored;
    public float TotalNourishRestored;
    public float TotalSleepRestored;
}

/// <summary>
/// Pure C# 60Hz deterministic engine for WoW-style party campfires (REQ-PRT-04):
/// - Restores health (non-destroyed body parts + pain/blood-loss relief), mana, and stamina.
/// - Nourishes participants and counts as restorative sleep (<c>CountsAsSleep</c>).
/// - Stacks a unique <see cref="CampfireBuff"/> from every party member resting around the fire.
/// Zero <c>Godot.*</c>, zero <c>System.Random</c>, and 0-byte steady-state GC.
/// </summary>
public sealed class RestCampfireEngine
{
    public const int MaxCampfires = 16;
    public const int MaxBuffsPerCampfire = 16;
    public const int MaxPartyParticipants = 16;

    private readonly RestCampfire[] _campfires = new RestCampfire[MaxCampfires];
    private readonly CampfireBuff[] _buffMatrix = new CampfireBuff[MaxCampfires * MaxBuffsPerCampfire];
    private readonly CampfireBuff[] _lingerBuffs = new CampfireBuff[MaxPartyParticipants * MaxBuffsPerCampfire];
    private readonly ulong[] _lingerOwnerIds = new ulong[MaxPartyParticipants];
    private int _campfireCount;
    private int _lingerOwnerCount;
    private uint _nextCampfireId = 1U;
    private DeterministicPrng _prng = new(0xCA39F12E5EED004UL);

    private float _totalHealApplied;
    private float _totalManaRestored;
    private float _totalStaminaRestored;
    private float _totalNourishRestored;
    private float _totalSleepRestored;

    public int CampfireCount => _campfireCount;

    public void Reset(ulong seed = 0xCA39F12E5EED004UL)
    {
        _prng = new DeterministicPrng(seed == 0 ? 0xCA39F12E5EED004UL : seed);
        Array.Clear(_campfires, 0, _campfires.Length);
        Array.Clear(_buffMatrix, 0, _buffMatrix.Length);
        Array.Clear(_lingerBuffs, 0, _lingerBuffs.Length);
        Array.Clear(_lingerOwnerIds, 0, _lingerOwnerIds.Length);
        _campfireCount = 0;
        _lingerOwnerCount = 0;
        _nextCampfireId = 1U;
        _totalHealApplied = 0.0f;
        _totalManaRestored = 0.0f;
        _totalStaminaRestored = 0.0f;
        _totalNourishRestored = 0.0f;
        _totalSleepRestored = 0.0f;
    }

    /// <summary>
    /// Lights or relights a campfire at <paramref name="worldPosition"/>. Optionally stamps real stone/ember
    /// voxels if a writable <see cref="VoxelWorld"/> is supplied (without floating blocks).
    /// </summary>
    public bool TryLightCampfire(
        Vector3 worldPosition,
        ulong ownerEntityId,
        in RestCampfireSettings settings,
        out uint campfireId,
        float fuelSecondsOverride = 0.0f,
        VoxelWorld? voxelWorld = null)
    {
        float fuel = fuelSecondsOverride > 0.0f ? fuelSecondsOverride : settings.DefaultFuelSeconds;
        int vx = (int)MathF.Floor(worldPosition.X);
        int vy = (int)MathF.Floor(worldPosition.Y);
        int vz = (int)MathF.Floor(worldPosition.Z);

        // Reuse an existing campfire if within 1.75m
        for (int i = 0; i < _campfireCount; i++)
        {
            if (Vector3.DistanceSquared(_campfires[i].Position, worldPosition) <= 3.0625f)
            {
                _campfires[i].IsLit = true;
                _campfires[i].FuelSecondsRemaining = MathF.Min(settings.DefaultFuelSeconds * 2.0f, _campfires[i].FuelSecondsRemaining + fuel);
                _campfires[i].MaxFuelSeconds = MathF.Max(_campfires[i].MaxFuelSeconds, _campfires[i].FuelSecondsRemaining);
                _campfires[i].HeatKelvin = settings.LitTemperatureKelvin;
                _campfires[i].RadiusMeters = settings.WarmthRadiusMeters;
                campfireId = _campfires[i].CampfireId;
                StampCampfireVoxelsIfWritable(voxelWorld, vx, vy, vz);
                return true;
            }
        }

        int slot = _campfireCount < MaxCampfires ? _campfireCount++ : FindEvictSlot();
        uint id = _nextCampfireId++;
        _campfires[slot] = new RestCampfire
        {
            CampfireId = id,
            OwnerEntityId = ownerEntityId,
            Position = worldPosition,
            VoxelX = vx,
            VoxelY = vy,
            VoxelZ = vz,
            RadiusMeters = settings.WarmthRadiusMeters,
            FuelSecondsRemaining = fuel,
            MaxFuelSeconds = fuel,
            HeatKelvin = settings.LitTemperatureKelvin,
            FlameFlicker01 = 0.75f,
            IsLit = true
        };
        ClearCampfireBuffSlotRange(slot);
        StampCampfireVoxelsIfWritable(voxelWorld, vx, vy, vz);
        campfireId = id;
        return true;
    }

    public bool TryExtinguishCampfire(uint campfireId)
    {
        for (int i = 0; i < _campfireCount; i++)
        {
            if (_campfires[i].CampfireId == campfireId)
            {
                _campfires[i].IsLit = false;
                _campfires[i].HeatKelvin = SimulationConstants.CelsiusToKelvin(22.0f);
                _campfires[i].FlameFlicker01 = 0.0f;
                return true;
            }
        }
        return false;
    }

    public bool TryAddFuel(uint campfireId, float extraFuelSeconds, in RestCampfireSettings settings)
    {
        if (extraFuelSeconds <= 0.0f) return false;
        for (int i = 0; i < _campfireCount; i++)
        {
            if (_campfires[i].CampfireId == campfireId)
            {
                _campfires[i].FuelSecondsRemaining = MathF.Min(settings.DefaultFuelSeconds * 3.0f, _campfires[i].FuelSecondsRemaining + extraFuelSeconds);
                _campfires[i].MaxFuelSeconds = MathF.Max(_campfires[i].MaxFuelSeconds, _campfires[i].FuelSecondsRemaining);
                if (!_campfires[i].IsLit && _campfires[i].FuelSecondsRemaining > 0.0f)
                {
                    _campfires[i].IsLit = true;
                    _campfires[i].HeatKelvin = settings.LitTemperatureKelvin;
                }
                return true;
            }
        }
        return false;
    }

    public ReadOnlySpan<RestCampfire> GetCampfires() => _campfires.AsSpan(0, _campfireCount);

    public ReadOnlySpan<CampfireBuff> GetCampfireBuffs(uint campfireId)
    {
        for (int i = 0; i < _campfireCount; i++)
        {
            if (_campfires[i].CampfireId == campfireId)
            {
                return _buffMatrix.AsSpan(i * MaxBuffsPerCampfire, MaxBuffsPerCampfire);
            }
        }
        return ReadOnlySpan<CampfireBuff>.Empty;
    }

    /// <summary>
    /// Advances all active campfires and party rest interactions by one deterministic 60Hz micro-tick.
    /// Zero heap allocations.
    /// </summary>
    public void StepMicroTick(
        ulong microTick,
        in RestCampfireSettings settings,
        ReadOnlySpan<CampfireRestParticipant> participants,
        Span<CampfireRest> outcomes)
    {
        float dt = SimulationConstants.FixedMicroDeltaTime;
        ulong lingerTicks = (ulong)MathF.Max(1.0f, settings.BuffLingerSeconds * SimulationConstants.MicroTicksPerSecond);

        // 1. Step campfire fuel consumption, deterministic flicker, and expire stale buffs
        for (int c = 0; c < _campfireCount; c++)
        {
            ref RestCampfire fire = ref _campfires[c];
            fire.ActiveOccupantCount = 0;
            fire.IsOccupied = false;

            if (fire.IsLit)
            {
                fire.FuelSecondsRemaining = MathF.Max(0.0f, fire.FuelSecondsRemaining - dt);
                if (fire.FuelSecondsRemaining <= 0.0f)
                {
                    fire.IsLit = false;
                    fire.HeatKelvin = SimulationConstants.CelsiusToKelvin(24.0f);
                    fire.FlameFlicker01 = 0.0f;
                }
                else
                {
                    float noise = _prng.NextFloat01();
                    float wave = 0.5f + 0.5f * MathF.Sin((microTick * 0.17f) + fire.CampfireId * 1.91f);
                    fire.FlameFlicker01 = Math.Clamp(0.65f + (0.20f * wave) + (0.15f * noise), 0.25f, 1.0f);
                    fire.HeatKelvin = settings.LitTemperatureKelvin * (0.85f + 0.15f * fire.FlameFlicker01);
                }
            }

            ExpireCampfireBuffs(c, microTick);
        }

        // 2. Match participants to their nearest lit campfire within WarmthRadiusMeters and register unique party buffs
        int participantCount = Math.Min(participants.Length, outcomes.Length);
        for (int p = 0; p < participantCount; p++)
        {
            outcomes[p] = new CampfireRest { EntityId = participants[p].EntityId };
            ref readonly CampfireRestParticipant part = ref participants[p];
            if (!part.IsAlive || !part.WantsToRest) continue;

            int bestFireIdx = FindNearestLitCampfireIndex(part.Position, settings.WarmthRadiusMeters);
            if (bestFireIdx < 0) continue;

            ref RestCampfire fire = ref _campfires[bestFireIdx];
            fire.ActiveOccupantCount++;
            fire.IsOccupied = true;

            CampfireBuffKind contributedKind = ResolveUniqueBuffKindForParticipant(bestFireIdx, in part);
            RegisterOrRefreshBuff(bestFireIdx, in part, contributedKind, microTick, lingerTicks);
        }

        // 3. Recompute stacked buff multipliers per campfire
        for (int c = 0; c < _campfireCount; c++)
        {
            RecomputeCampfireBuffAggregation(c, in settings);
        }

        // 4. Apply healing, mana/stamina recovery, nourishment, sleep credit, and linger buffs per participant
        for (int p = 0; p < participantCount; p++)
        {
            ref readonly CampfireRestParticipant part = ref participants[p];
            if (!part.IsAlive) continue;

            int fireIdx = part.WantsToRest
                ? FindNearestLitCampfireIndex(part.Position, settings.WarmthRadiusMeters)
                : -1;

            if (fireIdx >= 0)
            {
                ref readonly RestCampfire fire = ref _campfires[fireIdx];
                float mult = fire.CombinedEffectMultiplier;

                float healDelta = settings.BaseHealFractionPerSec * mult * dt;
                float painDelta = settings.BasePainReliefPerSec * mult * dt;
                float manaDelta = settings.BaseManaPerSec * mult * dt;
                float staminaDelta = settings.BaseStaminaPerSec * mult * dt;
                float nourishDelta = settings.BaseNourishPerSec * mult * dt;
                float sleepDelta = settings.BaseSleepRestPerSec * mult * dt;

                // Mirror active campfire buffs into participant's linger buffer so party buffs persist after leaving the fire
                SyncLingerBuffsFromCampfire(part.EntityId, fireIdx, microTick, lingerTicks);

                outcomes[p] = new CampfireRest
                {
                    EntityId = part.EntityId,
                    ActiveCampfireId = fire.CampfireId,
                    HealFractionDelta = healDelta,
                    ManaDelta = manaDelta,
                    StaminaDelta = staminaDelta,
                    NourishDelta = nourishDelta,
                    SleepRestDelta = sleepDelta,
                    PainReliefDelta = painDelta,
                    TotalBuffMultiplier = mult,
                    ActiveBuffMask = fire.StackedBuffMask,
                    StackedUniqueBuffCount = fire.StackedBuffCount,
                    IsRestingAtFire = true,
                    CountsAsSleep = true
                };

                _totalHealApplied += healDelta;
                _totalManaRestored += manaDelta;
                _totalStaminaRestored += staminaDelta;
                _totalNourishRestored += nourishDelta;
                _totalSleepRestored += sleepDelta;
            }
            else
            {
                // Apply lingering stacked party buff aura (25% trickle away from fire while buffs remain active)
                ComputeActiveLingerSummary(part.EntityId, microTick, in settings, out byte lingerCount, out ushort lingerMask, out float lingerMult);
                if (lingerCount > 0)
                {
                    outcomes[p] = new CampfireRest
                    {
                        EntityId = part.EntityId,
                        ActiveCampfireId = 0,
                        HealFractionDelta = 0.0f,
                        ManaDelta = settings.BaseManaPerSec * 0.25f * (lingerMult - 1.0f) * dt,
                        StaminaDelta = settings.BaseStaminaPerSec * 0.25f * (lingerMult - 1.0f) * dt,
                        NourishDelta = 0.0f,
                        SleepRestDelta = 0.0f,
                        PainReliefDelta = 0.0f,
                        TotalBuffMultiplier = lingerMult,
                        ActiveBuffMask = lingerMask,
                        StackedUniqueBuffCount = lingerCount,
                        IsRestingAtFire = false,
                        CountsAsSleep = false
                    };
                }
            }
        }
    }

    /// <summary>
    /// Applies campfire health mending &amp; pain/blood-loss relief directly to a <see cref="PawnHealthSet"/>
    /// without growing back destroyed/severed parts (0-byte GC).
    /// </summary>
    public static unsafe float ApplyCampfireHealing(ref PawnHealthSet health, float healFractionDelta, float painReliefDelta)
    {
        if (health.IsDead) return 0.0f;
        float healedTotal = 0.0f;
        float frac = Math.Clamp(healFractionDelta, 0.0f, 1.0f);
        if (frac > 0.0f)
        {
            for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
            {
                float cur = health.PartHealth[i];
                if (cur <= 0.0f) continue;
                float maxHp = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).MaxHp;
                if (cur < maxHp)
                {
                    float gain = MathF.Min(maxHp - cur, maxHp * frac);
                    health.PartHealth[i] = cur + gain;
                    healedTotal += gain;
                }
            }
            health.BloodLoss = Math.Clamp(health.BloodLoss - (frac * 0.65f), 0.0f, 1.0f);
        }
        if (painReliefDelta > 0.0f)
        {
            health.Pain = Math.Clamp(health.Pain - painReliefDelta, 0.0f, 1.0f);
        }
        return healedTotal;
    }

    /// <summary>
    /// Applies campfire nourishment and restorative sleep directly to a <see cref="PawnNeedTracker"/>.
    /// </summary>
    public static void ApplyCampfireRestToNeeds(PawnNeedTracker? needs, float nourishDelta, float sleepRestDelta, bool countsAsSleep)
    {
        if (needs == null) return;
        if (nourishDelta > 0.0f)
        {
            needs.FoodSaturation = Math.Clamp(needs.FoodSaturation + nourishDelta, 0.0f, 1.0f);
        }
        if (sleepRestDelta > 0.0f)
        {
            needs.RestEnergy = Math.Clamp(needs.RestEnergy + sleepRestDelta, 0.0f, 1.0f);
            needs.PhysicalExertion = Math.Clamp(needs.PhysicalExertion - sleepRestDelta * 1.25f, 0.0f, 1.0f);
        }
        needs.IsSleeping = countsAsSleep;
    }

    /// <summary>Builds a lock-free unmanaged snapshot for presentation.</summary>
    public RestCampfireSnapshot BuildSnapshot(
        ulong microTick,
        in RestCampfireSettings settings,
        in CampfireRest heroOutcome)
    {
        int litCount = 0;
        int totalOccupants = 0;
        int primaryIdx = -1;

        for (int i = 0; i < _campfireCount; i++)
        {
            if (_campfires[i].IsLit) litCount++;
            totalOccupants += _campfires[i].ActiveOccupantCount;
            if (heroOutcome.ActiveCampfireId != 0 && _campfires[i].CampfireId == heroOutcome.ActiveCampfireId)
            {
                primaryIdx = i;
            }
            else if (primaryIdx < 0 && _campfires[i].IsLit)
            {
                primaryIdx = i;
            }
        }
        if (primaryIdx < 0 && _campfireCount > 0) primaryIdx = 0;

        RestCampfireSnapshot snap = new()
        {
            MicroTick = microTick,
            ActiveCampfireCount = _campfireCount,
            LitCampfireCount = litCount,
            TotalRestingPartyMembers = totalOccupants,
            HeroIsRestingAtFire = heroOutcome.IsRestingAtFire,
            HeroCountsAsSleep = heroOutcome.CountsAsSleep,
            HeroHealRatePerSec = heroOutcome.HealFractionDelta * SimulationConstants.MicroTicksPerSecond,
            HeroManaRatePerSec = heroOutcome.ManaDelta * SimulationConstants.MicroTicksPerSecond,
            HeroStaminaRatePerSec = heroOutcome.StaminaDelta * SimulationConstants.MicroTicksPerSecond,
            HeroNourishRatePerSec = heroOutcome.NourishDelta * SimulationConstants.MicroTicksPerSecond,
            HeroSleepRatePerSec = heroOutcome.SleepRestDelta * SimulationConstants.MicroTicksPerSecond,
            TotalHealApplied = _totalHealApplied,
            TotalManaRestored = _totalManaRestored,
            TotalStaminaRestored = _totalStaminaRestored,
            TotalNourishRestored = _totalNourishRestored,
            TotalSleepRestored = _totalSleepRestored
        };

        if (primaryIdx >= 0)
        {
            ref readonly RestCampfire p = ref _campfires[primaryIdx];
            snap.PrimaryCampfireId = p.CampfireId;
            snap.PrimaryCampfirePosition = p.Position;
            snap.PrimaryFuelSecondsRemaining = p.FuelSecondsRemaining;
            snap.PrimaryFlameFlicker01 = p.FlameFlicker01;
            snap.PrimaryBuffMultiplier = p.CombinedEffectMultiplier;
            snap.PrimaryStackedBuffCount = p.StackedBuffCount;
            snap.PrimaryBuffMask = p.StackedBuffMask;
            snap.PrimaryIsLit = p.IsLit;
        }
        else
        {
            snap.PrimaryBuffMultiplier = heroOutcome.TotalBuffMultiplier > 0.0f ? heroOutcome.TotalBuffMultiplier : 1.0f;
            snap.PrimaryStackedBuffCount = heroOutcome.StackedUniqueBuffCount;
            snap.PrimaryBuffMask = heroOutcome.ActiveBuffMask;
        }

        return snap;
    }

    private int FindNearestLitCampfireIndex(Vector3 pos, float maxRadiusMeters)
    {
        int bestIdx = -1;
        float bestDistSq = maxRadiusMeters * maxRadiusMeters;
        for (int i = 0; i < _campfireCount; i++)
        {
            if (!_campfires[i].IsLit) continue;
            float r = MathF.Min(maxRadiusMeters, _campfires[i].RadiusMeters);
            float dSq = Vector3.DistanceSquared(pos, _campfires[i].Position);
            if (dSq <= r * r && dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    private CampfireBuffKind ResolveUniqueBuffKindForParticipant(int fireIdx, in CampfireRestParticipant part)
    {
        int baseOffset = fireIdx * MaxBuffsPerCampfire;
        // If contributor already holds an active buff at this fire, keep its established kind
        for (int s = 0; s < MaxBuffsPerCampfire; s++)
        {
            ref readonly CampfireBuff existing = ref _buffMatrix[baseOffset + s];
            if (existing.IsActive && existing.ContributorEntityId == part.EntityId)
            {
                return existing.Kind;
            }
        }

        CampfireBuffKind candidate = part.PreferredBuffKind != CampfireBuffKind.None
            ? part.PreferredBuffKind
            : (CampfireBuffKind)(1 + (int)((part.EntityId + part.TraitSignature) % 8UL));

        // If another party member already claimed that kind, shift deterministically to an unused buff archetype so party buffs stack cleanly!
        for (int offset = 0; offset < 8; offset++)
        {
            CampfireBuffKind probed = (CampfireBuffKind)(1 + (((int)candidate - 1 + offset) % 8));
            bool takenByOther = false;
            for (int s = 0; s < MaxBuffsPerCampfire; s++)
            {
                ref readonly CampfireBuff b = ref _buffMatrix[baseOffset + s];
                if (b.IsActive && b.Kind == probed && b.ContributorEntityId != part.EntityId)
                {
                    takenByOther = true;
                    break;
                }
            }
            if (!takenByOther) return probed;
        }

        return candidate;
    }

    private void RegisterOrRefreshBuff(
        int fireIdx,
        in CampfireRestParticipant part,
        CampfireBuffKind kind,
        ulong microTick,
        ulong lingerTicks)
    {
        int baseOffset = fireIdx * MaxBuffsPerCampfire;
        int emptySlot = -1;
        uint sig = (uint)(part.EntityId * 2654435761UL) ^ part.TraitSignature ^ ((uint)kind << 16);

        for (int s = 0; s < MaxBuffsPerCampfire; s++)
        {
            ref CampfireBuff b = ref _buffMatrix[baseOffset + s];
            if (b.IsActive && b.ContributorEntityId == part.EntityId)
            {
                b.Kind = kind;
                b.Potency01 = 1.0f;
                b.LastRefreshedTick = microTick;
                b.ExpiresAtTick = microTick + lingerTicks;
                b.SignatureHash = sig;
                return;
            }
            if (!b.IsActive && emptySlot < 0)
            {
                emptySlot = s;
            }
        }

        if (emptySlot >= 0)
        {
            _buffMatrix[baseOffset + emptySlot] = new CampfireBuff
            {
                ContributorEntityId = part.EntityId,
                Kind = kind,
                Potency01 = 1.0f,
                LastRefreshedTick = microTick,
                ExpiresAtTick = microTick + lingerTicks,
                SignatureHash = sig,
                IsActive = true
            };
        }
    }

    private void ExpireCampfireBuffs(int fireIdx, ulong microTick)
    {
        int baseOffset = fireIdx * MaxBuffsPerCampfire;
        for (int s = 0; s < MaxBuffsPerCampfire; s++)
        {
            ref CampfireBuff b = ref _buffMatrix[baseOffset + s];
            if (b.IsActive && microTick > b.ExpiresAtTick)
            {
                b.IsActive = false;
            }
        }
    }

    private void RecomputeCampfireBuffAggregation(int fireIdx, in RestCampfireSettings settings)
    {
        int baseOffset = fireIdx * MaxBuffsPerCampfire;
        ushort mask = 0;
        byte uniqueCount = 0;

        for (int s = 0; s < MaxBuffsPerCampfire; s++)
        {
            ref readonly CampfireBuff b = ref _buffMatrix[baseOffset + s];
            if (!b.IsActive) continue;
            uniqueCount++;
            if (b.Kind != CampfireBuffKind.None)
            {
                mask |= (ushort)(1 << ((int)b.Kind - 1));
            }
        }

        ref RestCampfire fire = ref _campfires[fireIdx];
        fire.StackedBuffCount = uniqueCount;
        fire.StackedBuffMask = mask;
        fire.CombinedEffectMultiplier = fire.IsLit
            ? 1.0f + (uniqueCount * settings.UniquePartyBuffStackBonus)
            : 1.0f;
    }

    private void SyncLingerBuffsFromCampfire(ulong entityId, int fireIdx, ulong microTick, ulong lingerTicks)
    {
        int ownerSlot = GetOrCreateLingerOwnerSlot(entityId);
        if (ownerSlot < 0) return;

        int fireBase = fireIdx * MaxBuffsPerCampfire;
        int ownerBase = ownerSlot * MaxBuffsPerCampfire;

        for (int s = 0; s < MaxBuffsPerCampfire; s++)
        {
            ref readonly CampfireBuff src = ref _buffMatrix[fireBase + s];
            if (!src.IsActive) continue;
            UpsertLingerBuff(ownerBase, in src, microTick, lingerTicks);
        }
    }

    private int GetOrCreateLingerOwnerSlot(ulong entityId)
    {
        for (int i = 0; i < _lingerOwnerCount; i++)
        {
            if (_lingerOwnerIds[i] == entityId) return i;
        }
        if (_lingerOwnerCount < MaxPartyParticipants)
        {
            int idx = _lingerOwnerCount++;
            _lingerOwnerIds[idx] = entityId;
            return idx;
        }
        return -1;
    }

    private void UpsertLingerBuff(int ownerBase, in CampfireBuff src, ulong microTick, ulong lingerTicks)
    {
        int empty = -1;
        for (int i = 0; i < MaxBuffsPerCampfire; i++)
        {
            ref CampfireBuff dst = ref _lingerBuffs[ownerBase + i];
            if (dst.IsActive && dst.ContributorEntityId == src.ContributorEntityId && dst.Kind == src.Kind)
            {
                dst.LastRefreshedTick = microTick;
                dst.ExpiresAtTick = microTick + lingerTicks;
                dst.Potency01 = src.Potency01;
                return;
            }
            if (!dst.IsActive && empty < 0) empty = i;
        }
        if (empty >= 0)
        {
            _lingerBuffs[ownerBase + empty] = src;
        }
    }

    private void ComputeActiveLingerSummary(
        ulong entityId,
        ulong microTick,
        in RestCampfireSettings settings,
        out byte count,
        out ushort mask,
        out float multiplier)
    {
        count = 0;
        mask = 0;
        multiplier = 1.0f;

        int ownerSlot = -1;
        for (int i = 0; i < _lingerOwnerCount; i++)
        {
            if (_lingerOwnerIds[i] == entityId)
            {
                ownerSlot = i;
                break;
            }
        }
        if (ownerSlot < 0) return;

        int ownerBase = ownerSlot * MaxBuffsPerCampfire;
        for (int i = 0; i < MaxBuffsPerCampfire; i++)
        {
            ref CampfireBuff b = ref _lingerBuffs[ownerBase + i];
            if (!b.IsActive) continue;
            if (microTick > b.ExpiresAtTick)
            {
                b.IsActive = false;
                continue;
            }
            count++;
            if (b.Kind != CampfireBuffKind.None)
            {
                mask |= (ushort)(1 << ((int)b.Kind - 1));
            }
        }
        multiplier = 1.0f + (count * settings.UniquePartyBuffStackBonus * 0.5f);
    }

    private void ClearCampfireBuffSlotRange(int fireIdx)
    {
        int baseOffset = fireIdx * MaxBuffsPerCampfire;
        for (int s = 0; s < MaxBuffsPerCampfire; s++)
        {
            _buffMatrix[baseOffset + s] = default;
        }
    }

    private int FindEvictSlot()
    {
        for (int i = 0; i < _campfireCount; i++)
        {
            if (!_campfires[i].IsLit) return i;
        }
        return 0;
    }

    private static void StampCampfireVoxelsIfWritable(VoxelWorld? world, int vx, int vy, int vz)
    {
        if (world == null) return;
        // Anchor hearth base directly onto solid ground below (no floating blocks - Law IV)
        Voxel baseBelow = world.GetVoxel(vx, vy - 1, vz);
        if (baseBelow.IsAir)
        {
            world.SetVoxel(vx, vy - 1, vz, Voxel.CreateSolid(MaterialId.RockBasalt, 340));
        }

        // Ember hearth center + 4 stone hearth curb blocks
        world.SetVoxel(vx, vy, vz, Voxel.CreateSolid(MaterialId.RockBituminousCoal, 920));
        world.SetVoxel(vx + 1, vy, vz, Voxel.CreateSolid(MaterialId.RockGranite, 410));
        world.SetVoxel(vx - 1, vy, vz, Voxel.CreateSolid(MaterialId.RockGranite, 410));
        world.SetVoxel(vx, vy, vz + 1, Voxel.CreateSolid(MaterialId.RockGranite, 410));
        world.SetVoxel(vx, vy, vz - 1, Voxel.CreateSolid(MaterialId.RockGranite, 410));
    }
}
