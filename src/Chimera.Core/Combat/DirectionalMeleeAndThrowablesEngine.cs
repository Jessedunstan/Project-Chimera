using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Micro.Combat;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Combat;

public enum MeleeSwingDirection : byte { None = 0, HorizontalSlash = 1, OverheadCleave = 2, ThrustStab = 3, DiagonalChop = 4 }

public enum ThrowableKind : byte { SteelKnife = 0, FireRunedKnife = 1, FrostRunedKnife = 2, FireFlask = 3, AcidFlask = 4, FrostFlask = 5, SmokeFlask = 6, SilenceFlask = 7, RunicScroll = 8 }

public enum MeleeHazardZoneKind : byte { None = 0, FireBlaze = 1, VitriolAcid = 2, RimeFrost = 3, AlchemicalSmoke = 4, SilencingMist = 5 }

public enum MeleeHitZoneBias : byte { TorsoAndArms = 0, CrownAndCollar = 1, HeartAndThroat = 2, ShoulderAndRibs = 3 }

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct MeleeSwingProfile
{
    public readonly MeleeSwingDirection Direction;
    public readonly MeleeHitZoneBias HitZoneBias;
    public readonly byte GuardBreakBonusByte, Reserved;
    public readonly float ArcRadians, ReachMeters, StaminaCost, ArmorPenetration, BaseDamageMultiplier, GuardBreakPressure, SharpnessRatio, ContactAreaMm2;

    public MeleeSwingProfile(
        MeleeSwingDirection direction, MeleeHitZoneBias hitZoneBias, float arcRadians, float reachMeters,
        float staminaCost, float armorPenetration, float baseDamageMultiplier, float guardBreakPressure,
        float sharpnessRatio, float contactAreaMm2)
    {
        Direction = direction; HitZoneBias = hitZoneBias;
        GuardBreakBonusByte = guardBreakPressure >= 1.25f ? (byte)1 : (byte)0; Reserved = 0;
        ArcRadians = arcRadians; ReachMeters = reachMeters; StaminaCost = staminaCost;
        ArmorPenetration = armorPenetration; BaseDamageMultiplier = baseDamageMultiplier;
        GuardBreakPressure = guardBreakPressure; SharpnessRatio = sharpnessRatio; ContactAreaMm2 = contactAreaMm2;
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MeleeCombatantState
{
    public ulong EntityId;
    public Vector3 Position, Velocity, FacingForward;
    public float MassKg, RadiusM, HeightM, MaxHp, Hp, MaxStamina, Stamina, GuardPosture, MaxGuardPosture;
    public float StaggerRemainingSeconds, GuardBrokenRemainingSeconds, BurnRemainingSeconds, AcidCorrosionSeconds, FrostChillSeconds, SilencedRemainingSeconds, ObscuredRemainingSeconds;
    public float StrikeCycleSeconds, StrikePeriodSeconds;
    public byte IsActive, IsGuarding, IsWindingUpStrike, StrikeEvaluatedThisCycle;
    public DfBodyPartAnatomy HeadPart, TorsoPart, ArmPart, LegPart;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MeleeThrowableProjectile
{
    public ulong ProjectileId;
    public ThrowableKind Kind;
    public byte Active, StuckInSolid, Reserved;
    public Vector3 Position, Velocity;
    public float MassKg, DragCoefficient, CrossSectionalAreaM2, SpinRadians, AgeSeconds, MaxLifetimeSeconds;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ActiveHazardZone
{
    public MeleeHazardZoneKind Kind;
    public byte Active;
    public ushort Reserved;
    public Vector3 Center;
    public float RadiusMeters, RemainingSeconds, MaxDurationSeconds, Intensity01;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ThrowableRenderItem
{
    public ulong ProjectileId;
    public ThrowableKind Kind;
    public byte Active, StuckInSolid, Reserved;
    public Vector3 Position, Velocity;
    public float SpinRadians;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HazardZoneRenderItem
{
    public MeleeHazardZoneKind Kind;
    public byte Active;
    public ushort Reserved;
    public Vector3 Center;
    public float RadiusMeters, Intensity01;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CombatantRenderItem
{
    public ulong EntityId;
    public Vector3 Position, FacingForward;
    public float RadiusM, HeightM, Hp, MaxHp, GuardPosture01;
    public byte Active, IsGuarding, IsWindingUpStrike, IsStaggered, IsGuardBroken, IsBurning, IsSilenced, IsFrosted;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SwingArcEvent
{
    public Vector3 Origin, Forward;
    public MeleeSwingDirection Direction;
    public byte WasChargedHeavy, WasCounterStrike, LandedHit;
    public float ChargeRatio01, ReachMeters, ArcRadians;
    public ulong EmittedMicroTick;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DirectionalMeleeTelemetry
{
    public ulong MicroTick;
    public Vector3 HeroPosition;
    public MeleeSwingDirection ActiveSwingDirection;
    public ThrowableKind SelectedThrowable;
    public byte IsChargingSwing, IsBlocking, ParryWindowActive, LastParryPerfect, InCounterWindow, EvadeActive, KickActive, Reserved;
    public float HeroStamina, HeroMaxStamina, ChargeSeconds, ChargeRatio01, CounterWindowRemainingSeconds, LastSwingDamage, LastKickImpulseNs, LastEvadeSpeedMs;
    public int TotalSwingsExecuted, TotalGuardBreaks, TotalKicksLanded, TotalVoxelsBashed, TotalParriesSucceeded, TotalThrowablesDetonated;
    public int ActiveThrowableCount, ActiveHazardZoneCount, ActiveTargetCount;
    public SwingArcEvent LastSwingArc;
}

public sealed class DirectionalMeleeSnapshot
{
    public DirectionalMeleeTelemetry Telemetry;
    public readonly ThrowableRenderItem[] Throwables = new ThrowableRenderItem[DirectionalMeleeAndThrowablesEngine.MaxActiveThrowables];
    public readonly HazardZoneRenderItem[] HazardZones = new HazardZoneRenderItem[DirectionalMeleeAndThrowablesEngine.MaxActiveHazardZones];
    public readonly CombatantRenderItem[] Combatants = new CombatantRenderItem[DirectionalMeleeAndThrowablesEngine.MaxCombatants];
    public int ThrowableCount;
    public int HazardZoneCount;
    public int CombatantCount;
}

/// <summary>
/// Pure C# 60 Hz Tactile Directional Melee, Physical Kick, Momentum Parry, Evade &amp; Sandbox Throwables engine.
/// Zero Godot references, zero LINQ, zero steady-state GC allocations.
/// Couples directly to <see cref="UniversalKineticStrikerEngine"/>, <see cref="MomentumParryAndBossGauntletEngine"/>,
/// <see cref="VoxelWorld"/>, <see cref="CausalFluxBus"/>, and <see cref="DfThermodynamicsEngine"/>.
/// </summary>
public sealed class DirectionalMeleeAndThrowablesEngine
{
    public const int MaxActiveThrowables = 32;
    public const int MaxActiveHazardZones = 24;
    public const int MaxCombatants = 8;
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime;
    public const float GravityMs2 = 9.81f;
    public const float MaxChargeSeconds = 1.25f;
    public const float ParryWindowSeconds = 0.24f;
    public const float DefaultHeroMassKg = 78.0f;
    public const float DefaultHeroStamina = 100.0f;

    private readonly MeleeThrowableProjectile[] _throwables = new MeleeThrowableProjectile[MaxActiveThrowables];
    private readonly ActiveHazardZone[] _hazardZones = new ActiveHazardZone[MaxActiveHazardZones];
    private readonly MeleeCombatantState[] _combatants = new MeleeCombatantState[MaxCombatants];
    private readonly DirectionalMeleeSnapshot[] _snapshotPackets = { new(), new() };
    private int _snapshotBufIdx;
    public DoubleBufferedSnapshot<DirectionalMeleeSnapshot> SnapshotBuffer { get; }

    private CausalFluxBus? _fluxBus;
    private DfThermodynamicsEngine? _thermoEngine;
    private Vector3 _thermoOriginWorld;

    private Vector3 _heroPosition;
    private Vector3 _heroForward = -Vector3.UnitZ;
    private float _heroMassKg = DefaultHeroMassKg;
    private float _heroStamina = DefaultHeroStamina;
    private float _heroMaxStamina = DefaultHeroStamina;
    private float _staminaRecoveryRatePerSec = 18.0f;
    private float _muscleFatigueFactor = 1.0f;

    private MeleeSwingDirection _classifiedSwing = MeleeSwingDirection.HorizontalSlash;
    private Vector2 _accumulatedMouseDelta;
    private Vector2 _lastMoveVector;
    private bool _isChargingSwing;
    private float _chargeSeconds;
    private float _swingFatigueGateSeconds;
    private SwingArcEvent _lastSwingArc;

    private bool _isBlocking;
    private ulong _blockRaisedTick;
    private float _parryActiveSeconds;
    private float _counterWindowSeconds;
    private byte _lastParryPerfect;
    private ParryExchangeOutcome _lastParryOutcome;

    private float _evadeActiveSeconds;
    private float _evadeRecoveryFatigueSeconds;
    private float _kickActiveSeconds;
    private float _kickRecoveryFatigueSeconds;

    private ThrowableKind _selectedThrowable = ThrowableKind.SteelKnife;
    private ulong _nextProjectileId = 1UL;
    private float _lastSwingDamage, _lastKickImpulseNs, _lastEvadeSpeedMs;
    private int _totalSwingsExecuted, _totalGuardBreaks, _totalKicksLanded, _totalVoxelsBashed, _totalParriesSucceeded, _totalThrowablesDetonated;

    public DirectionalMeleeAndThrowablesEngine() => SnapshotBuffer = new DoubleBufferedSnapshot<DirectionalMeleeSnapshot>(_snapshotPackets[0]);

    public ThrowableKind SelectedThrowable { get => _selectedThrowable; set => _selectedThrowable = value; }
    public MeleeSwingDirection ActiveSwingDirection => _classifiedSwing;
    public float HeroStamina => _heroStamina;
    public float HeroMaxStamina => _heroMaxStamina;
    public bool IsBlocking => _isBlocking;
    public bool IsChargingSwing => _isChargingSwing;
    public float ChargeRatio01 => Math.Clamp(_chargeSeconds / MaxChargeSeconds, 0.0f, 1.0f);
    public bool InCounterWindow => _counterWindowSeconds > 0.0f;
    public int ActiveThrowableCount { get; private set; }
    public int ActiveHazardZoneCount { get; private set; }
    public int ActiveTargetCount { get; private set; }

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;

    public void AttachDfThermodynamics(DfThermodynamicsEngine? thermoEngine, Vector3 originWorld)
    {
        _thermoEngine = thermoEngine;
        _thermoOriginWorld = IsFiniteVec3(originWorld) ? originWorld : Vector3.Zero;
    }

    public void Reset(Vector3 heroPosition, float heroMassKg = DefaultHeroMassKg, float maxStamina = DefaultHeroStamina)
    {
        _heroPosition = IsFiniteVec3(heroPosition) ? heroPosition : Vector3.Zero;
        _heroForward = -Vector3.UnitZ;
        _heroMassKg = IsFinitePositive(heroMassKg, DefaultHeroMassKg);
        _heroMaxStamina = IsFinitePositive(maxStamina, DefaultHeroStamina);
        _heroStamina = _heroMaxStamina;
        _staminaRecoveryRatePerSec = 18.0f; _muscleFatigueFactor = 1.0f;
        _classifiedSwing = MeleeSwingDirection.HorizontalSlash;
        _accumulatedMouseDelta = Vector2.Zero; _lastMoveVector = Vector2.Zero;
        _isChargingSwing = false; _chargeSeconds = 0.0f; _swingFatigueGateSeconds = 0.0f; _lastSwingArc = default;
        _isBlocking = false; _blockRaisedTick = 0UL; _parryActiveSeconds = 0.0f; _counterWindowSeconds = 0.0f;
        _lastParryPerfect = 0; _lastParryOutcome = default;
        _evadeActiveSeconds = 0.0f; _evadeRecoveryFatigueSeconds = 0.0f; _kickActiveSeconds = 0.0f; _kickRecoveryFatigueSeconds = 0.0f;
        _lastSwingDamage = 0.0f; _lastKickImpulseNs = 0.0f; _lastEvadeSpeedMs = 0.0f;
        _totalSwingsExecuted = 0; _totalGuardBreaks = 0; _totalKicksLanded = 0;
        _totalVoxelsBashed = 0; _totalParriesSucceeded = 0; _totalThrowablesDetonated = 0;

        Array.Clear(_throwables); Array.Clear(_hazardZones); Array.Clear(_combatants);
        ActiveThrowableCount = 0; ActiveHazardZoneCount = 0; ActiveTargetCount = 0;
        PublishSnapshot(0UL);
    }

    public void SetMuscleFatigueFactor(float factor)
    {
        if (!float.IsFinite(factor)) return;
        _muscleFatigueFactor = Math.Clamp(factor, 0.35f, 2.5f);
    }

    public int SpawnSparringTarget(
        ulong entityId, Vector3 position, float maxHp = 140.0f, float massKg = 82.0f,
        bool startsGuarding = false, float strikePeriodSeconds = 2.6f)
    {
        if (!IsFiniteVec3(position)) return -1;
        int freeIdx = -1;
        for (int i = 0; i < MaxCombatants; i++)
        {
            if (_combatants[i].IsActive == 0 && freeIdx < 0) freeIdx = i;
            else if (_combatants[i].IsActive != 0 && _combatants[i].EntityId == entityId) { freeIdx = i; break; }
        }
        if (freeIdx < 0) return -1;

        float safeHp = IsFinitePositive(maxHp, 140.0f);
        _combatants[freeIdx] = new MeleeCombatantState
        {
            EntityId = entityId,
            Position = position,
            Velocity = Vector3.Zero,
            FacingForward = Vector3.UnitZ,
            MassKg = IsFinitePositive(massKg, 82.0f),
            RadiusM = 0.45f,
            HeightM = 1.78f,
            MaxHp = safeHp,
            Hp = safeHp,
            MaxStamina = 100.0f,
            Stamina = 100.0f,
            GuardPosture = 100.0f,
            MaxGuardPosture = 100.0f,
            StrikePeriodSeconds = IsFinitePositive(strikePeriodSeconds, 2.6f),
            IsActive = 1,
            IsGuarding = startsGuarding ? (byte)1 : (byte)0,
            HeadPart = DfBodyPartAnatomy.CreateHumanoidPart(1, 0, 1.8f, 2.5f, 5.0f, 10.0f),
            TorsoPart = DfBodyPartAnatomy.CreateHumanoidPart(2, 0, 2.5f, 6.0f, 18.0f, 14.0f),
            ArmPart = DfBodyPartAnatomy.CreateStandardHumanoidLimb(3, 2),
            LegPart = DfBodyPartAnatomy.CreateStandardHumanoidLimb(4, 0)
        };
        RecountEntities();
        return freeIdx;
    }

    public bool TryGetCombatant(int index, out MeleeCombatantState state)
    {
        if ((uint)index >= MaxCombatants || _combatants[index].IsActive == 0) { state = default; return false; }
        state = _combatants[index];
        return true;
    }

    public void SetCombatantGuarding(int index, bool guarding)
    {
        if ((uint)index >= MaxCombatants || _combatants[index].IsActive == 0) return;
        _combatants[index].IsGuarding = guarding ? (byte)1 : (byte)0;
        if (guarding && _combatants[index].GuardPosture <= 1.0f)
            _combatants[index].GuardPosture = _combatants[index].MaxGuardPosture;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static MeleeSwingDirection ClassifySwingDirection(Vector2 mouseDelta, Vector2 moveVector, out float alignmentScore)
    {
        float mx = float.IsFinite(mouseDelta.X) ? mouseDelta.X : 0.0f;
        float my = float.IsFinite(mouseDelta.Y) ? mouseDelta.Y : 0.0f;
        float moveY = float.IsFinite(moveVector.Y) ? moveVector.Y : 0.0f;
        float mouseLen = MathF.Sqrt((mx * mx) + (my * my));

        if (mouseLen < 4.5f)
        {
            if (moveY > 0.25f) { alignmentScore = Math.Clamp(moveY, 0.25f, 1.0f); return MeleeSwingDirection.ThrustStab; }
            alignmentScore = 0.5f;
            return MeleeSwingDirection.HorizontalSlash;
        }

        Vector2 dir = new Vector2(mx, my) / mouseLen;
        float absX = MathF.Abs(dir.X);
        float absY = MathF.Abs(dir.Y);
        if (dir.Y < -0.68f && moveY > 0.55f && mouseLen < 22.0f)
        {
            alignmentScore = Math.Clamp((-dir.Y + moveY) * 0.5f, 0.0f, 1.0f);
            return MeleeSwingDirection.ThrustStab;
        }
        if (absY >= 0.78f) { alignmentScore = absY; return MeleeSwingDirection.OverheadCleave; }
        if (absX >= 0.78f) { alignmentScore = absX; return MeleeSwingDirection.HorizontalSlash; }
        alignmentScore = MathF.Min(absX, absY) * 1.4142f;
        return MeleeSwingDirection.DiagonalChop;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static MeleeSwingProfile GetSwingProfile(MeleeSwingDirection direction) => direction switch
    {
        MeleeSwingDirection.HorizontalSlash => new(direction, MeleeHitZoneBias.TorsoAndArms, 1.92f, 2.35f, 14.0f, 0.42f, 1.00f, 0.85f, 1.05f, 4.5f),
        MeleeSwingDirection.OverheadCleave => new(direction, MeleeHitZoneBias.CrownAndCollar, 0.84f, 2.20f, 21.0f, 0.85f, 1.38f, 1.65f, 1.20f, 3.0f),
        MeleeSwingDirection.ThrustStab => new(direction, MeleeHitZoneBias.HeartAndThroat, 0.45f, 2.85f, 15.5f, 1.18f, 1.18f, 1.10f, 1.55f, 1.3f),
        MeleeSwingDirection.DiagonalChop => new(direction, MeleeHitZoneBias.ShoulderAndRibs, 1.29f, 2.48f, 17.0f, 0.68f, 1.15f, 1.20f, 1.18f, 3.1f),
        _ => new(MeleeSwingDirection.HorizontalSlash, MeleeHitZoneBias.TorsoAndArms, 1.92f, 2.35f, 14.0f, 0.42f, 1.00f, 0.85f, 1.05f, 4.5f)
    };

    public void BeginSwingCharge(Vector2 mouseDelta, Vector2 moveVector)
    {
        _accumulatedMouseDelta = SanitizeVec2(mouseDelta);
        _lastMoveVector = SanitizeVec2(moveVector);
        _classifiedSwing = ClassifySwingDirection(_accumulatedMouseDelta, _lastMoveVector, out _);
        _isChargingSwing = true;
        _chargeSeconds = 0.0f;
    }

    public void UpdateSwingCharge(Vector2 mouseDelta, Vector2 moveVector)
    {
        if (!_isChargingSwing) return;
        Vector2 safeDelta = SanitizeVec2(mouseDelta);
        Vector2 safeMove = SanitizeVec2(moveVector);
        _accumulatedMouseDelta = (_accumulatedMouseDelta * 0.72f) + safeDelta;
        _lastMoveVector = safeMove;
        if (_accumulatedMouseDelta.LengthSquared() > 4.0f || safeMove.LengthSquared() > 0.04f)
            _classifiedSwing = ClassifySwingDirection(_accumulatedMouseDelta, _lastMoveVector, out _);
    }

    public bool ReleaseSwing(
        Vector3 heroPos, Vector3 aimForward, ulong microTickIndex, VoxelWorld? voxelWorld,
        out float totalDamageDealt, out bool guardBroken,
        MaterialId weaponMaterial = MaterialId.MetalSteel, float weaponMassKg = 1.6f)
    {
        totalDamageDealt = 0.0f;
        guardBroken = false;
        if (!IsFiniteVec3(heroPos) || !IsFiniteVec3(aimForward) || aimForward.LengthSquared() < 1e-6f)
        {
            _isChargingSwing = false;
            _chargeSeconds = 0.0f;
            return false;
        }

        Vector3 fwd = Vector3.Normalize(aimForward);
        _heroPosition = heroPos;
        _heroForward = fwd;
        MeleeSwingDirection dir = _classifiedSwing == MeleeSwingDirection.None ? MeleeSwingDirection.HorizontalSlash : _classifiedSwing;
        MeleeSwingProfile profile = GetSwingProfile(dir);

        float chargeRatio = _isChargingSwing ? Math.Clamp(_chargeSeconds / MaxChargeSeconds, 0.0f, 1.0f) : 0.0f;
        bool isChargedHeavy = chargeRatio >= 0.40f;
        bool isCounter = _counterWindowSeconds > 0.0f;
        _isChargingSwing = false;
        _chargeSeconds = 0.0f;

        if (_swingFatigueGateSeconds > 0.0f) return false;
        float staminaNeed = profile.StaminaCost * (1.0f + (0.65f * chargeRatio)) * _muscleFatigueFactor;
        if (_heroStamina < staminaNeed * 0.45f) return false;

        _heroStamina = MathF.Max(0.0f, _heroStamina - staminaNeed);
        _swingFatigueGateSeconds = (isChargedHeavy ? 0.34f : 0.22f) * _muscleFatigueFactor;
        _totalSwingsExecuted++;

        float speedMs = (11.5f + (9.5f * chargeRatio)) * (isCounter ? 1.25f : 1.0f);
        float effMassKg = IsFinitePositive(weaponMassKg, 1.6f) * (1.0f + (0.55f * chargeRatio));
        var striker = new StrikerGeometry(effMassKg, speedMs, profile.ContactAreaMm2, profile.SharpnessRatio * (1.0f + (0.25f * chargeRatio)), weaponMaterial);

        float halfArcCos = MathF.Cos(profile.ArcRadians * 0.5f);
        bool landedAny = false;
        float strikerDensity = MaterialRegistry.GetProperties(weaponMaterial).SolidDensity;
        float densitySafe = strikerDensity > 100.0f ? strikerDensity : 7850.0f;

        for (int i = 0; i < MaxCombatants; i++)
        {
            ref var target = ref _combatants[i];
            if (target.IsActive == 0) continue;

            Vector3 targetCenter = target.Position + new Vector3(0.0f, target.HeightM * 0.55f, 0.0f);
            Vector3 toTarget = targetCenter - heroPos;
            float dist = toTarget.Length();
            if (dist > profile.ReachMeters + target.RadiusM || dist < 1e-4f) continue;

            Vector3 toDir = toTarget / dist;
            if (Vector3.Dot(fwd, toDir) < halfArcCos) continue;

            landedAny = true;
            float guardBreakForce = profile.GuardBreakPressure * (1.0f + (1.35f * chargeRatio)) * (isCounter ? 1.4f : 1.0f);

            if (target.IsGuarding != 0 && !isCounter)
            {
                target.GuardPosture = MathF.Max(0.0f, target.GuardPosture - (48.0f * guardBreakForce));
                if (target.GuardPosture <= 0.0f || guardBreakForce >= 1.85f)
                {
                    target.IsGuarding = 0;
                    target.GuardBrokenRemainingSeconds = 1.65f;
                    target.StaggerRemainingSeconds = MathF.Max(target.StaggerRemainingSeconds, 1.20f);
                    guardBroken = true;
                    _totalGuardBreaks++;
                    EmitFlux(targetCenter, 420.0f, 3.2f, microTickIndex, CausalFluxKind.KineticShockwave);
                }
                else
                {
                    float chip = 6.5f * profile.ArmorPenetration * (1.0f + chargeRatio);
                    target.Hp = MathF.Max(0.0f, target.Hp - chip);
                    totalDamageDealt += chip;
                    target.Velocity += new Vector3(toDir.X, 0.08f, toDir.Z) * (3.2f * (1.0f + chargeRatio));
                    continue;
                }
            }

            ref DfBodyPartAnatomy hitPart = ref SelectHitZonePart(ref target, profile.HitZoneBias);
            float armorMod = Math.Clamp(1.15f - (0.35f * profile.ArmorPenetration), 0.45f, 1.35f);
            float contactDt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in striker, hitPart.Layer2.GetTensor());
            DfWoundOutcome wound = UniversalKineticStrikerEngine.EvaluateAnatomicalStrike(ref hitPart, in striker, armorMod, densitySafe, contactDt);

            float staggerScale = target.GuardBrokenRemainingSeconds > 0.0f ? 1.45f : 1.0f;
            float counterScale = isCounter ? 1.55f : 1.0f;
            float rawDamage = (14.0f + (wound.PainInflicted * 0.45f) + (wound.BleedRateAddedMlPerTick * 6.0f)) *
                              profile.BaseDamageMultiplier * (1.0f + (0.85f * chargeRatio)) * staggerScale * counterScale;

            target.Hp = MathF.Max(0.0f, target.Hp - rawDamage);
            totalDamageDealt += rawDamage;
            target.Velocity += new Vector3(toDir.X, 0.14f, toDir.Z) * ((4.8f + (5.2f * chargeRatio)) / MathF.Max(1.0f, target.MassKg * 0.015f));
            target.StaggerRemainingSeconds = MathF.Max(target.StaggerRemainingSeconds, isChargedHeavy ? 0.65f : 0.25f);
            if (target.Hp <= 0.0f) target.IsActive = 0;

            EmitFlux(targetCenter, 220.0f + (rawDamage * 6.0f), 2.5f, microTickIndex, CausalFluxKind.KineticShockwave);
        }

        if (voxelWorld != null && VoxelRaycast.Cast(voxelWorld, heroPos, fwd, profile.ReachMeters, out var hit))
        {
            if (IsBashableDoorOrCrateMaterial(hit.Voxel.Material) &&
                voxelWorld.MineVoxelWithStriker(hit.VoxelX, hit.VoxelY, hit.VoxelZ, in striker, out _, out _))
            {
                _totalVoxelsBashed++;
                EmitFlux(new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.5f, hit.VoxelZ + 0.5f), 190.0f, 2.4f, microTickIndex, CausalFluxKind.KineticShockwave);
            }
        }

        if (isCounter) _counterWindowSeconds = 0.0f;
        _lastSwingDamage = totalDamageDealt;
        _lastSwingArc = new SwingArcEvent
        {
            Origin = heroPos,
            Forward = fwd,
            Direction = dir,
            WasChargedHeavy = isChargedHeavy ? (byte)1 : (byte)0,
            WasCounterStrike = isCounter ? (byte)1 : (byte)0,
            LandedHit = landedAny ? (byte)1 : (byte)0,
            ChargeRatio01 = chargeRatio,
            ReachMeters = profile.ReachMeters,
            ArcRadians = profile.ArcRadians,
            EmittedMicroTick = microTickIndex
        };
        return landedAny;
    }

    public bool TryTriggerDirectionalEvade(
        Vector2 moveInput, Vector3 aimForward, float heroAgility, float groundSlopeCos,
        float surfaceWetness01, bool isGrounded, ulong microTickIndex, out Vector3 evadeVelocityMs)
    {
        evadeVelocityMs = Vector3.Zero;
        if (!IsFiniteVec3(aimForward) || aimForward.LengthSquared() < 1e-6f) return false;
        if (_evadeRecoveryFatigueSeconds > 0.0f) return false;

        float agility = Math.Clamp(float.IsFinite(heroAgility) ? heroAgility : 1.0f, 0.4f, 2.2f);
        float slopeCos = Math.Clamp(float.IsFinite(groundSlopeCos) ? groundSlopeCos : 1.0f, 0.25f, 1.0f);
        float wetness = Math.Clamp(float.IsFinite(surfaceWetness01) ? surfaceWetness01 : 0.0f, 0.0f, 1.0f);

        float staminaCost = (16.0f / MathF.Sqrt(agility)) * _muscleFatigueFactor;
        if (_heroStamina < staminaCost * 0.5f) return false;

        _heroStamina = MathF.Max(0.0f, _heroStamina - staminaCost);
        _evadeActiveSeconds = 0.22f;
        _evadeRecoveryFatigueSeconds = (0.48f / agility) * _muscleFatigueFactor;

        Vector3 flatFwd = new Vector3(aimForward.X, 0.0f, aimForward.Z);
        flatFwd = flatFwd.LengthSquared() < 1e-6f ? -Vector3.UnitZ : Vector3.Normalize(flatFwd);
        Vector3 flatRight = Vector3.Normalize(Vector3.Cross(flatFwd, Vector3.UnitY));

        Vector2 safeMove = SanitizeVec2(moveInput);
        Vector3 evadeDir = safeMove.LengthSquared() > 0.04f
            ? Vector3.Normalize((flatFwd * safeMove.Y) + (flatRight * safeMove.X))
            : -flatFwd;

        float slopeTraction = Math.Clamp(0.65f + (0.35f * slopeCos), 0.55f, 1.0f);
        float wetTraction = Math.Clamp(1.0f - (wetness * 0.22f / agility), 0.55f, 1.05f);
        float speedMs = 9.4f * MathF.Sqrt(agility) * slopeTraction * wetTraction * (isGrounded ? 1.0f : 0.62f);

        evadeVelocityMs = new Vector3(evadeDir.X * speedMs, isGrounded ? 1.85f * agility : 0.5f, evadeDir.Z * speedMs);
        _lastEvadeSpeedMs = evadeVelocityMs.Length();
        EmitFlux(_heroPosition, 95.0f, 1.8f, microTickIndex, CausalFluxKind.KineticShockwave);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float ComputeJumpImpulseMs(float heroAgility, float groundSlopeCos, float surfaceWetness01)
    {
        float agility = Math.Clamp(float.IsFinite(heroAgility) ? heroAgility : 1.0f, 0.4f, 2.2f);
        float slopeCos = Math.Clamp(float.IsFinite(groundSlopeCos) ? groundSlopeCos : 1.0f, 0.25f, 1.0f);
        float wetness = Math.Clamp(float.IsFinite(surfaceWetness01) ? surfaceWetness01 : 0.0f, 0.0f, 1.0f);
        float staminaFactor = 0.72f + (0.28f * Math.Clamp(_heroStamina / MathF.Max(1.0f, _heroMaxStamina), 0.0f, 1.0f));
        return 8.65f * MathF.Pow(agility, 0.35f) * (0.80f + (0.20f * slopeCos)) * (1.0f - (wetness * 0.14f)) * staminaFactor;
    }

    public bool TriggerPhysicalKick(
        Vector3 heroPos, Vector3 aimForward, ulong microTickIndex, VoxelWorld? voxelWorld,
        out int targetsKicked, out int voxelsBashed)
    {
        targetsKicked = 0;
        voxelsBashed = 0;
        if (!IsFiniteVec3(heroPos) || !IsFiniteVec3(aimForward) || aimForward.LengthSquared() < 1e-6f) return false;
        if (_kickRecoveryFatigueSeconds > 0.0f) return false;

        float staminaCost = 12.0f * _muscleFatigueFactor;
        if (_heroStamina < staminaCost * 0.5f) return false;

        _heroStamina = MathF.Max(0.0f, _heroStamina - staminaCost);
        _kickActiveSeconds = 0.20f;
        _kickRecoveryFatigueSeconds = 0.36f * _muscleFatigueFactor;

        Vector3 fwd = Vector3.Normalize(aimForward);
        Vector3 horizFwd = new Vector3(fwd.X, 0.0f, fwd.Z);
        horizFwd = horizFwd.LengthSquared() < 1e-6f ? -Vector3.UnitZ : Vector3.Normalize(horizFwd);

        const float kickReachM = 2.05f;
        float kickImpulseNs = _heroMassKg * 9.8f;
        _lastKickImpulseNs = kickImpulseNs;
        var kickStriker = new StrikerGeometry(16.0f, 11.5f, 2400.0f, 0.14f, MaterialId.MetalIron);
        float coneCos = MathF.Cos(0.75f);

        for (int i = 0; i < MaxCombatants; i++)
        {
            ref var target = ref _combatants[i];
            if (target.IsActive == 0) continue;

            Vector3 targetCenter = target.Position + new Vector3(0.0f, target.HeightM * 0.45f, 0.0f);
            Vector3 toTarget = targetCenter - heroPos;
            float dist = toTarget.Length();
            if (dist > kickReachM + target.RadiusM || dist < 1e-4f) continue;
            if (Vector3.Dot(fwd, toTarget / dist) < coneCos) continue;

            targetsKicked++;
            _totalKicksLanded++;
            if (target.IsGuarding != 0)
            {
                target.IsGuarding = 0;
                target.GuardPosture = 0.0f;
                target.GuardBrokenRemainingSeconds = 1.85f;
                _totalGuardBreaks++;
            }

            target.StaggerRemainingSeconds = MathF.Max(target.StaggerRemainingSeconds, 1.35f);
            float dv = kickImpulseNs / MathF.Max(20.0f, target.MassKg);
            target.Velocity += new Vector3(horizFwd.X * dv, 2.85f, horizFwd.Z * dv);
            target.Hp = MathF.Max(0.0f, target.Hp - 8.5f);
            if (target.Hp <= 0.0f) target.IsActive = 0;
            EmitFlux(targetCenter, 340.0f, 3.0f, microTickIndex, CausalFluxKind.KineticShockwave);
        }

        if (voxelWorld != null && VoxelRaycast.Cast(voxelWorld, heroPos, fwd, kickReachM, out var hit) &&
            IsBashableDoorOrCrateMaterial(hit.Voxel.Material) &&
            voxelWorld.MineVoxelWithStriker(hit.VoxelX, hit.VoxelY, hit.VoxelZ, in kickStriker, out _, out _, shearThresholdModifier: 0.25f))
        {
            voxelsBashed++;
            _totalVoxelsBashed++;
            EmitFlux(new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.5f, hit.VoxelZ + 0.5f), 280.0f, 3.0f, microTickIndex, CausalFluxKind.KineticShockwave);
        }
        return targetsKicked > 0 || voxelsBashed > 0;
    }

    public void BeginBlock(ulong microTickIndex)
    {
        if (!_isBlocking)
        {
            _blockRaisedTick = microTickIndex;
            _parryActiveSeconds = ParryWindowSeconds;
        }
        _isBlocking = true;
    }

    public void EndBlock() { _isBlocking = false; _parryActiveSeconds = 0.0f; }

    public ParryExchangeOutcome EvaluateIncomingStrike(
        int attackerIndex, Vector3 incomingVelocity, float attackerMassKg, float rawStrikeDamage,
        ulong microTickIndex, out float damageTakenByHero)
    {
        damageTakenByHero = 0.0f;
        Vector3 safeVel = IsFiniteVec3(incomingVelocity) ? incomingVelocity : new Vector3(0.0f, 0.0f, 10.0f);
        float safeAttackerMass = IsFinitePositive(attackerMassKg, 80.0f);
        float safeDamage = MathF.Max(0.0f, float.IsFinite(rawStrikeDamage) ? rawStrikeDamage : 15.0f);

        if (!_isBlocking)
        {
            damageTakenByHero = safeDamage;
            _lastParryOutcome = default;
            _lastParryPerfect = 0;
            return default;
        }

        float elapsedSinceRaise = (microTickIndex >= _blockRaisedTick)
            ? (microTickIndex - _blockRaisedTick) * FixedDt
            : ParryWindowSeconds + 0.5f;

        MomentumParryAndBossGauntletEngine.EvaluateMomentumParry(
            in safeVel, safeAttackerMass, _heroMassKg, elapsedSinceRaise, ParryWindowSeconds, out _lastParryOutcome);

        if (_lastParryOutcome.Deflected != 0)
        {
            _totalParriesSucceeded++;
            _lastParryPerfect = _lastParryOutcome.IsPerfectMomentumParry;
            _counterWindowSeconds = _lastParryOutcome.CounterWindowTicks * FixedDt;
            _heroStamina = MathF.Max(0.0f, _heroStamina - _lastParryOutcome.DefenderStaminaCost);

            if ((uint)attackerIndex < MaxCombatants && _combatants[attackerIndex].IsActive != 0)
            {
                ref var attacker = ref _combatants[attackerIndex];
                Vector3 recoilDir = safeVel.LengthSquared() > 1e-4f ? -Vector3.Normalize(safeVel) : -_heroForward;
                attacker.Velocity += recoilDir * (_lastParryOutcome.AttackerRecoilImpulseNs / MathF.Max(20.0f, attacker.MassKg));
                attacker.StaggerRemainingSeconds = MathF.Max(attacker.StaggerRemainingSeconds, _lastParryOutcome.IsPerfectMomentumParry != 0 ? 1.80f : 0.95f);
                attacker.IsGuarding = 0;
                attacker.GuardBrokenRemainingSeconds = _lastParryOutcome.IsPerfectMomentumParry != 0 ? 1.50f : 0.0f;
            }
            EmitFlux(_heroPosition + _heroForward * 0.9f, _lastParryPerfect != 0 ? 480.0f : 260.0f, 3.5f, microTickIndex, CausalFluxKind.KineticShockwave);
            return _lastParryOutcome;
        }

        float blockStaminaCost = _lastParryOutcome.DefenderStaminaCost * 0.12f;
        if (_heroStamina >= blockStaminaCost) { _heroStamina -= blockStaminaCost; damageTakenByHero = safeDamage * 0.25f; }
        else { _heroStamina = 0.0f; _isBlocking = false; damageTakenByHero = safeDamage * 0.90f; }

        _lastParryPerfect = 0;
        return _lastParryOutcome;
    }

    public void CycleSelectedThrowable(int delta)
    {
        const int count = 9;
        _selectedThrowable = (ThrowableKind)((((int)_selectedThrowable + delta) % count + count) % count);
    }

    public bool TryThrowOffHand(ThrowableKind kind, Vector3 muzzlePos, Vector3 aimDir, float throwCharge01, ulong microTickIndex)
    {
        if (!IsFiniteVec3(muzzlePos) || !IsFiniteVec3(aimDir) || aimDir.LengthSquared() < 1e-6f) return false;
        int slot = FindFreeThrowableSlot();
        if (slot < 0) return false;

        float charge = Math.Clamp(float.IsFinite(throwCharge01) ? throwCharge01 : 0.5f, 0.0f, 1.0f);
        float staminaCost = kind == ThrowableKind.RunicScroll ? 10.0f : 8.0f;
        if (_heroStamina < staminaCost * 0.35f) return false;
        _heroStamina = MathF.Max(0.0f, _heroStamina - staminaCost);

        Vector3 dir = Vector3.Normalize(aimDir);
        (float massKg, float speedMs, float cd, float areaM2) = GetBallisticParams(kind, charge);
        bool wasFreeSlot = _throwables[slot].Active == 0;
        _throwables[slot] = new MeleeThrowableProjectile
        {
            ProjectileId = _nextProjectileId++,
            Kind = kind,
            Active = 1,
            Position = muzzlePos,
            Velocity = (dir * speedMs) + (Vector3.UnitY * (kind == ThrowableKind.RunicScroll ? 0.35f : 1.85f)),
            MassKg = massKg,
            DragCoefficient = cd,
            CrossSectionalAreaM2 = areaM2,
            MaxLifetimeSeconds = kind is ThrowableKind.SteelKnife or ThrowableKind.FireRunedKnife or ThrowableKind.FrostRunedKnife ? 8.0f : 6.0f
        };
        if (wasFreeSlot) ActiveThrowableCount++;
        EmitFlux(muzzlePos, 70.0f, 1.5f, microTickIndex, CausalFluxKind.KineticShockwave);
        return true;
    }

    public int Step(ulong microTickIndex, VoxelWorld? voxelWorld, Vector3 heroPosition, Vector3 heroForward, Vector3 windVelocity)
    {
        if (IsFiniteVec3(heroPosition)) _heroPosition = heroPosition;
        if (IsFiniteVec3(heroForward) && heroForward.LengthSquared() > 1e-6f) _heroForward = Vector3.Normalize(heroForward);
        Vector3 safeWind = IsFiniteVec3(windVelocity) ? windVelocity : Vector3.Zero;

        if (_isChargingSwing) _chargeSeconds = MathF.Min(MaxChargeSeconds, _chargeSeconds + FixedDt);
        else
        {
            float recScale = _isBlocking ? 0.28f : 1.0f;
            _heroStamina = MathF.Min(_heroMaxStamina, _heroStamina + (_staminaRecoveryRatePerSec * recScale / _muscleFatigueFactor) * FixedDt);
        }

        if (_swingFatigueGateSeconds > 0.0f) _swingFatigueGateSeconds = MathF.Max(0.0f, _swingFatigueGateSeconds - FixedDt);
        if (_parryActiveSeconds > 0.0f) _parryActiveSeconds = MathF.Max(0.0f, _parryActiveSeconds - FixedDt);
        if (_counterWindowSeconds > 0.0f) _counterWindowSeconds = MathF.Max(0.0f, _counterWindowSeconds - FixedDt);
        if (_evadeActiveSeconds > 0.0f) _evadeActiveSeconds = MathF.Max(0.0f, _evadeActiveSeconds - FixedDt);
        if (_evadeRecoveryFatigueSeconds > 0.0f) _evadeRecoveryFatigueSeconds = MathF.Max(0.0f, _evadeRecoveryFatigueSeconds - FixedDt);
        if (_kickActiveSeconds > 0.0f) _kickActiveSeconds = MathF.Max(0.0f, _kickActiveSeconds - FixedDt);
        if (_kickRecoveryFatigueSeconds > 0.0f) _kickRecoveryFatigueSeconds = MathF.Max(0.0f, _kickRecoveryFatigueSeconds - FixedDt);

        StepCombatants(microTickIndex, voxelWorld);
        int worldMutations = StepThrowables(microTickIndex, voxelWorld, safeWind);
        worldMutations += StepHazardZones(microTickIndex, voxelWorld);
        RecountEntities();
        PublishSnapshot(microTickIndex);
        return worldMutations;
    }

    private void StepCombatants(ulong microTickIndex, VoxelWorld? voxelWorld)
    {
        for (int i = 0; i < MaxCombatants; i++)
        {
            ref var c = ref _combatants[i];
            if (c.IsActive == 0) continue;

            if (c.StaggerRemainingSeconds > 0.0f) c.StaggerRemainingSeconds = MathF.Max(0.0f, c.StaggerRemainingSeconds - FixedDt);
            if (c.GuardBrokenRemainingSeconds > 0.0f) c.GuardBrokenRemainingSeconds = MathF.Max(0.0f, c.GuardBrokenRemainingSeconds - FixedDt);
            if (c.BurnRemainingSeconds > 0.0f) { c.BurnRemainingSeconds = MathF.Max(0.0f, c.BurnRemainingSeconds - FixedDt); c.Hp = MathF.Max(0.0f, c.Hp - (7.5f * FixedDt)); }
            if (c.AcidCorrosionSeconds > 0.0f) { c.AcidCorrosionSeconds = MathF.Max(0.0f, c.AcidCorrosionSeconds - FixedDt); c.Hp = MathF.Max(0.0f, c.Hp - (6.0f * FixedDt)); c.GuardPosture = MathF.Max(0.0f, c.GuardPosture - (18.0f * FixedDt)); }
            if (c.FrostChillSeconds > 0.0f) c.FrostChillSeconds = MathF.Max(0.0f, c.FrostChillSeconds - FixedDt);
            if (c.SilencedRemainingSeconds > 0.0f) c.SilencedRemainingSeconds = MathF.Max(0.0f, c.SilencedRemainingSeconds - FixedDt);
            if (c.ObscuredRemainingSeconds > 0.0f) c.ObscuredRemainingSeconds = MathF.Max(0.0f, c.ObscuredRemainingSeconds - FixedDt);
            if (c.Hp <= 0.0f) { c.IsActive = 0; continue; }

            if (c.GuardBrokenRemainingSeconds <= 0.0f) c.GuardPosture = MathF.Min(c.MaxGuardPosture, c.GuardPosture + (14.0f * FixedDt));

            Vector3 nextPos = c.Position + (c.Velocity * FixedDt);
            if (voxelWorld != null)
            {
                int gx = (int)MathF.Floor(nextPos.X), gy = (int)MathF.Floor(nextPos.Y - 0.05f), gz = (int)MathF.Floor(nextPos.Z);
                if (!voxelWorld.GetVoxel(gx, gy, gz).IsSolid) c.Velocity.Y -= GravityMs2 * FixedDt;
                else if (c.Velocity.Y < 0.0f) { c.Velocity.Y = 0.0f; nextPos.Y = gy + 1.0f; }

                if (voxelWorld.GetVoxel((int)MathF.Floor(nextPos.X), (int)MathF.Floor(nextPos.Y + 0.9f), (int)MathF.Floor(nextPos.Z)).IsSolid)
                {
                    nextPos.X = c.Position.X; nextPos.Z = c.Position.Z;
                    c.Velocity.X *= -0.25f; c.Velocity.Z *= -0.25f;
                }
            }

            c.Position = nextPos;
            float drag = MathF.Exp(-6.0f * FixedDt);
            c.Velocity.X *= drag; c.Velocity.Z *= drag;

            Vector3 flatToHero = new Vector3(_heroPosition.X - c.Position.X, 0.0f, _heroPosition.Z - c.Position.Z);
            float heroDist = flatToHero.Length();
            if (heroDist > 0.05f) c.FacingForward = flatToHero / heroDist;

            if (c.StaggerRemainingSeconds <= 0.0f && c.GuardBrokenRemainingSeconds <= 0.0f && heroDist <= 2.65f)
            {
                c.StrikeCycleSeconds += FixedDt * (c.FrostChillSeconds > 0.0f ? 0.55f : 1.0f);
                float windupStart = MathF.Max(0.4f, c.StrikePeriodSeconds - 0.50f);
                c.IsWindingUpStrike = c.StrikeCycleSeconds >= windupStart && c.StrikeCycleSeconds < c.StrikePeriodSeconds ? (byte)1 : (byte)0;
                if (c.StrikeCycleSeconds >= c.StrikePeriodSeconds)
                {
                    c.StrikeCycleSeconds = 0.0f;
                    c.IsWindingUpStrike = 0;
                    EvaluateIncomingStrike(i, c.FacingForward * 11.5f, c.MassKg, 16.0f, microTickIndex, out _);
                }
            }
            else c.IsWindingUpStrike = 0;
        }
    }

    private int StepThrowables(ulong microTickIndex, VoxelWorld? voxelWorld, Vector3 windVelocity)
    {
        int worldMutations = 0;
        for (int i = 0; i < MaxActiveThrowables; i++)
        {
            ref var p = ref _throwables[i];
            if (p.Active == 0) continue;
            p.AgeSeconds += FixedDt;
            if (p.AgeSeconds >= p.MaxLifetimeSeconds) { p.Active = 0; continue; }
            if (p.StuckInSolid != 0) continue;

            Vector3 relVel = p.Velocity - windVelocity;
            float relSpeed = relVel.Length();
            Vector3 dragAccel = relSpeed > 1e-3f
                ? -(relVel / relSpeed) * (0.5f * 1.225f * relSpeed * relSpeed * p.DragCoefficient * p.CrossSectionalAreaM2 / MathF.Max(0.02f, p.MassKg))
                : Vector3.Zero;

            Vector3 netAccel = new Vector3(0.0f, -GravityMs2 * (p.Kind == ThrowableKind.RunicScroll ? 0.18f : 1.0f), 0.0f) + dragAccel;
            Vector3 startPos = p.Position;
            Vector3 disp = (p.Velocity * FixedDt) + (0.5f * netAccel * FixedDt * FixedDt);
            float dispLen = disp.Length();

            bool hitTarget = false;
            for (int cIdx = 0; cIdx < MaxCombatants; cIdx++)
            {
                ref var target = ref _combatants[cIdx];
                if (target.IsActive == 0) continue;
                Vector3 targetCenter = target.Position + new Vector3(0.0f, target.HeightM * 0.55f, 0.0f);
                if (SegmentIntersectsSphere(startPos, startPos + disp, targetCenter, target.RadiusM + 0.25f))
                {
                    worldMutations += ResolveThrowableImpact(ref p, targetCenter, cIdx, voxelWorld, microTickIndex);
                    hitTarget = true;
                    break;
                }
            }
            if (hitTarget) continue;

            if (voxelWorld != null && dispLen > 1e-4f && VoxelRaycast.Cast(voxelWorld, startPos, disp, dispLen, out var hit, hitFluids: true))
            {
                worldMutations += ResolveThrowableImpact(ref p, startPos + (Vector3.Normalize(disp) * hit.Distance), -1, voxelWorld, microTickIndex);
                continue;
            }

            p.Position = startPos + disp;
            p.Velocity += netAccel * FixedDt;
            p.SpinRadians = (p.SpinRadians + (18.0f * FixedDt)) % MathF.Tau;
        }
        return worldMutations;
    }

    private int ResolveThrowableImpact(ref MeleeThrowableProjectile proj, Vector3 impactPos, int hitCombatantIndex, VoxelWorld? voxelWorld, ulong microTickIndex)
    {
        int mutations = 0;
        _totalThrowablesDetonated++;

        switch (proj.Kind)
        {
            case ThrowableKind.SteelKnife:
            case ThrowableKind.FireRunedKnife:
            case ThrowableKind.FrostRunedKnife:
                if (hitCombatantIndex >= 0)
                {
                    ref var target = ref _combatants[hitCombatantIndex];
                    var knifeStriker = new StrikerGeometry(proj.MassKg, MathF.Max(8.0f, proj.Velocity.Length()), 1.8f, 1.40f, MaterialId.MetalSteel);
                    UniversalKineticStrikerEngine.EvaluateAnatomicalStrike(ref target.TorsoPart, in knifeStriker);
                    target.Hp = MathF.Max(0.0f, target.Hp - 26.0f);
                    target.Velocity += Vector3.Normalize(proj.Velocity) * 2.4f;
                    if (proj.Kind == ThrowableKind.FireRunedKnife) target.BurnRemainingSeconds = MathF.Max(target.BurnRemainingSeconds, 4.0f);
                    if (proj.Kind == ThrowableKind.FrostRunedKnife) target.FrostChillSeconds = MathF.Max(target.FrostChillSeconds, 4.5f);
                    if (target.Hp <= 0.0f) target.IsActive = 0;
                    proj.Active = 0;
                }
                else { proj.Position = impactPos; proj.Velocity = Vector3.Zero; proj.StuckInSolid = 1; }

                if (proj.Kind == ThrowableKind.FireRunedKnife)
                {
                    EmitFlux(impactPos, 320.0f, 3.0f, microTickIndex, CausalFluxKind.Thermal);
                    InjectThermalDelta(impactPos, DfMaterialManifest.MatGranite, 720.0f);
                    mutations += ApplyVoxelElementalSplash(voxelWorld, impactPos, 1.4f, true, false, false, microTickIndex);
                }
                else if (proj.Kind == ThrowableKind.FrostRunedKnife)
                {
                    EmitFlux(impactPos, 280.0f, 3.0f, microTickIndex, CausalFluxKind.Thermal);
                    InjectThermalDelta(impactPos, DfMaterialManifest.MatIce, 195.0f);
                    mutations += ApplyVoxelElementalSplash(voxelWorld, impactPos, 1.6f, false, true, false, microTickIndex);
                }
                else EmitFlux(impactPos, 140.0f, 1.8f, microTickIndex, CausalFluxKind.KineticShockwave);
                break;

            case ThrowableKind.FireFlask:
                SpawnHazardZone(MeleeHazardZoneKind.FireBlaze, impactPos, 2.8f, 6.5f);
                EmitFlux(impactPos, 560.0f, 4.5f, microTickIndex, CausalFluxKind.Thermal);
                InjectThermalDelta(impactPos, DfMaterialManifest.MatMagma, 1180.0f);
                mutations += ApplyVoxelElementalSplash(voxelWorld, impactPos, 2.5f, true, false, false, microTickIndex);
                proj.Active = 0;
                break;

            case ThrowableKind.AcidFlask:
                SpawnHazardZone(MeleeHazardZoneKind.VitriolAcid, impactPos, 2.6f, 7.0f);
                EmitFlux(impactPos, 420.0f, 4.0f, microTickIndex, CausalFluxKind.BioElectricSomatic);
                mutations += ApplyVoxelElementalSplash(voxelWorld, impactPos, 2.2f, false, false, true, microTickIndex);
                proj.Active = 0;
                break;

            case ThrowableKind.FrostFlask:
                SpawnHazardZone(MeleeHazardZoneKind.RimeFrost, impactPos, 3.0f, 6.0f);
                EmitFlux(impactPos, 460.0f, 4.5f, microTickIndex, CausalFluxKind.Thermal);
                InjectThermalDelta(impactPos, DfMaterialManifest.MatIce, 155.0f);
                mutations += ApplyVoxelElementalSplash(voxelWorld, impactPos, 2.8f, false, true, false, microTickIndex);
                proj.Active = 0;
                break;

            case ThrowableKind.SmokeFlask:
                SpawnHazardZone(MeleeHazardZoneKind.AlchemicalSmoke, impactPos, 3.8f, 8.5f);
                EmitFlux(impactPos, 260.0f, 4.2f, microTickIndex, CausalFluxKind.KineticShockwave);
                proj.Active = 0;
                break;

            case ThrowableKind.SilenceFlask:
                SpawnHazardZone(MeleeHazardZoneKind.SilencingMist, impactPos, 3.4f, 8.0f);
                EmitFlux(impactPos, 390.0f, 4.2f, microTickIndex, CausalFluxKind.BioElectricSomatic);
                proj.Active = 0;
                break;

            case ThrowableKind.RunicScroll:
                EmitFlux(impactPos, 680.0f, 5.0f, microTickIndex, CausalFluxKind.KineticShockwave);
                EmitFlux(impactPos, 490.0f, 4.2f, microTickIndex, CausalFluxKind.Thermal);
                InjectThermalDelta(impactPos, DfMaterialManifest.MatObsidian, 940.0f);
                ApplyRunicScrollBlast(impactPos, voxelWorld, ref mutations);
                proj.Active = 0;
                break;
        }
        return mutations;
    }

    private int StepHazardZones(ulong microTickIndex, VoxelWorld? voxelWorld)
    {
        int mutations = 0;
        for (int i = 0; i < MaxActiveHazardZones; i++)
        {
            ref var z = ref _hazardZones[i];
            if (z.Active == 0) continue;
            z.RemainingSeconds -= FixedDt;
            if (z.RemainingSeconds <= 0.0f) { z.Active = 0; continue; }

            z.Intensity01 = Math.Clamp(z.RemainingSeconds / MathF.Max(0.1f, z.MaxDurationSeconds), 0.0f, 1.0f);
            float rSq = z.RadiusMeters * z.RadiusMeters;
            for (int cIdx = 0; cIdx < MaxCombatants; cIdx++)
            {
                ref var target = ref _combatants[cIdx];
                if (target.IsActive == 0 || Vector3.DistanceSquared(target.Position, z.Center) > rSq) continue;
                switch (z.Kind)
                {
                    case MeleeHazardZoneKind.FireBlaze: target.BurnRemainingSeconds = MathF.Max(target.BurnRemainingSeconds, 1.5f); break;
                    case MeleeHazardZoneKind.VitriolAcid: target.AcidCorrosionSeconds = MathF.Max(target.AcidCorrosionSeconds, 1.5f); break;
                    case MeleeHazardZoneKind.RimeFrost: target.FrostChillSeconds = MathF.Max(target.FrostChillSeconds, 1.5f); break;
                    case MeleeHazardZoneKind.AlchemicalSmoke: target.ObscuredRemainingSeconds = MathF.Max(target.ObscuredRemainingSeconds, 1.0f); break;
                    case MeleeHazardZoneKind.SilencingMist: target.SilencedRemainingSeconds = MathF.Max(target.SilencedRemainingSeconds, 1.5f); break;
                }
            }

            if ((microTickIndex % 15UL) == 0UL && voxelWorld != null)
            {
                if (z.Kind == MeleeHazardZoneKind.RimeFrost) mutations += ApplyVoxelElementalSplash(voxelWorld, z.Center, z.RadiusMeters * 0.75f, false, true, false, microTickIndex);
                else if (z.Kind == MeleeHazardZoneKind.FireBlaze) mutations += ApplyVoxelElementalSplash(voxelWorld, z.Center, z.RadiusMeters * 0.65f, true, false, false, microTickIndex);
            }
        }
        return mutations;
    }

    private void ApplyRunicScrollBlast(Vector3 center, VoxelWorld? voxelWorld, ref int mutations)
    {
        const float blastRadius = 3.5f;
        float rSq = blastRadius * blastRadius;
        for (int i = 0; i < MaxCombatants; i++)
        {
            ref var c = ref _combatants[i];
            if (c.IsActive == 0) continue;
            Vector3 diff = (c.Position + new Vector3(0.0f, 0.9f, 0.0f)) - center;
            float dSq = diff.LengthSquared();
            if (dSq > rSq) continue;
            float d = MathF.Sqrt(MathF.Max(1e-4f, dSq));
            float falloff = 1.0f - (d / blastRadius);
            c.Hp = MathF.Max(0.0f, c.Hp - (44.0f * falloff));
            c.IsGuarding = 0;
            c.GuardBrokenRemainingSeconds = MathF.Max(c.GuardBrokenRemainingSeconds, 1.4f * falloff);
            c.StaggerRemainingSeconds = MathF.Max(c.StaggerRemainingSeconds, 1.5f * falloff);
            c.Velocity += (diff / d) * (11.5f * falloff);
            if (c.Hp <= 0.0f) c.IsActive = 0;
        }

        if (voxelWorld != null)
        {
            var scrollStriker = new StrikerGeometry(8.5f, 22.0f, 6.0f, 1.35f, MaterialId.GemCrystal);
            int cx = (int)MathF.Floor(center.X), cy = (int)MathF.Floor(center.Y), cz = (int)MathF.Floor(center.Z);
            for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (voxelWorld.GetVoxel(cx + dx, cy + dy, cz + dz).IsSolid &&
                            voxelWorld.MineVoxelWithStriker(cx + dx, cy + dy, cz + dz, in scrollStriker, out _, out _, shearThresholdModifier: 0.75f))
                            mutations++;
        }
    }

    private int ApplyVoxelElementalSplash(VoxelWorld? voxelWorld, Vector3 center, float radiusM, bool isFire, bool isFrost, bool isAcid, ulong microTickIndex)
    {
        if (voxelWorld == null) return 0;
        int mutations = 0;
        int r = Math.Clamp((int)MathF.Ceiling(radiusM), 1, 4);
        int cx = (int)MathF.Floor(center.X), cy = (int)MathF.Floor(center.Y), cz = (int)MathF.Floor(center.Z);
        var acidStriker = isAcid ? new StrikerGeometry(1.4f, 14.0f, 8.0f, 1.25f, MaterialId.MineralSlag) : default;

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if ((dx * dx + dy * dy + dz * dz) > (radiusM * radiusM)) continue;
                    int vx = cx + dx, vy = cy + dy, vz = cz + dz;
                    Voxel v = voxelWorld.GetVoxel(vx, vy, vz);
                    if (v.IsAir) continue;
                    if (isFrost && v.Material == MaterialId.LiquidWater && voxelWorld.SetVoxel(vx, vy, vz, Voxel.CreateSolid(MaterialId.SolidIce, 258))) mutations++;
                    else if (isFire && v.Material == MaterialId.SolidIce && voxelWorld.SetVoxel(vx, vy, vz, new Voxel(MaterialId.LiquidWater, 295, 0, VoxelFlags.Fluid | VoxelFlags.Transparent, 0, 220, VoxelSliderVector.Default))) mutations++;
                    else if (isAcid && v.IsSolid && (IsBashableDoorOrCrateMaterial(v.Material) || v.Material is MaterialId.RockLimestone or MaterialId.RockChalk) &&
                             voxelWorld.MineVoxelWithStriker(vx, vy, vz, in acidStriker, out _, out _, shearThresholdModifier: 0.65f)) mutations++;
                }
            }
        }
        if (mutations > 0) EmitFlux(center, 110.0f, radiusM, microTickIndex, isFire || isFrost ? CausalFluxKind.Thermal : CausalFluxKind.BioElectricSomatic);
        return mutations;
    }

    private void SpawnHazardZone(MeleeHazardZoneKind kind, Vector3 center, float radiusMeters, float durationSeconds)
    {
        int slot = -1, recycleIdx = 0;
        float lowestRem = float.MaxValue;
        for (int i = 0; i < MaxActiveHazardZones; i++)
        {
            if (_hazardZones[i].Active == 0) { slot = i; break; }
            if (_hazardZones[i].RemainingSeconds < lowestRem) { lowestRem = _hazardZones[i].RemainingSeconds; recycleIdx = i; }
        }
        if (slot < 0) slot = recycleIdx;
        _hazardZones[slot] = new ActiveHazardZone { Kind = kind, Active = 1, Center = center, RadiusMeters = radiusMeters, RemainingSeconds = durationSeconds, MaxDurationSeconds = durationSeconds, Intensity01 = 1.0f };
    }

    private void EmitFlux(Vector3 pos, float magnitude, float radiusM, ulong tick, CausalFluxKind kind)
    {
        if (_fluxBus != null && IsFiniteVec3(pos)) _fluxBus.Emit(CausalFluxQuantum.Create(pos, magnitude, radiusM, tick, kind, sourcePillarId: 10));
    }

    private void InjectThermalDelta(Vector3 worldPos, ushort matCode, float tempKelvin)
    {
        if (_thermoEngine == null) return;
        int gx = (int)MathF.Floor(worldPos.X - _thermoOriginWorld.X) + (_thermoEngine.SizeX / 2);
        int gy = (int)MathF.Floor(worldPos.Y - _thermoOriginWorld.Y) + (_thermoEngine.SizeY / 2);
        int gz = (int)MathF.Floor(worldPos.Z - _thermoOriginWorld.Z) + (_thermoEngine.SizeZ / 2);
        if (_thermoEngine.InBounds(gx, gy, gz)) _thermoEngine.SetCell(gx, gy, gz, matCode, UnifiedCellState.KelvinToUrist(tempKelvin));
    }

    private void PublishSnapshot(ulong microTickIndex)
    {
        _snapshotBufIdx ^= 1;
        DirectionalMeleeSnapshot snap = _snapshotPackets[_snapshotBufIdx];

        int tCount = 0;
        for (int i = 0; i < MaxActiveThrowables; i++)
        {
            ref readonly var p = ref _throwables[i];
            if (p.Active == 0) continue;
            snap.Throwables[tCount++] = new ThrowableRenderItem { ProjectileId = p.ProjectileId, Kind = p.Kind, Active = p.Active, StuckInSolid = p.StuckInSolid, Position = p.Position, Velocity = p.Velocity, SpinRadians = p.SpinRadians };
        }
        snap.ThrowableCount = tCount;

        int hCount = 0;
        for (int i = 0; i < MaxActiveHazardZones; i++)
        {
            ref readonly var z = ref _hazardZones[i];
            if (z.Active == 0) continue;
            snap.HazardZones[hCount++] = new HazardZoneRenderItem { Kind = z.Kind, Active = z.Active, Center = z.Center, RadiusMeters = z.RadiusMeters, Intensity01 = z.Intensity01 };
        }
        snap.HazardZoneCount = hCount;

        int cCount = 0;
        for (int i = 0; i < MaxCombatants; i++)
        {
            ref readonly var c = ref _combatants[i];
            if (c.IsActive == 0) continue;
            snap.Combatants[cCount++] = new CombatantRenderItem
            {
                EntityId = c.EntityId, Position = c.Position, FacingForward = c.FacingForward, RadiusM = c.RadiusM, HeightM = c.HeightM,
                Hp = c.Hp, MaxHp = c.MaxHp, GuardPosture01 = c.GuardPosture / MathF.Max(1.0f, c.MaxGuardPosture),
                Active = c.IsActive, IsGuarding = c.IsGuarding, IsWindingUpStrike = c.IsWindingUpStrike,
                IsStaggered = c.StaggerRemainingSeconds > 0.0f ? (byte)1 : (byte)0,
                IsGuardBroken = c.GuardBrokenRemainingSeconds > 0.0f ? (byte)1 : (byte)0,
                IsBurning = c.BurnRemainingSeconds > 0.0f ? (byte)1 : (byte)0,
                IsSilenced = c.SilencedRemainingSeconds > 0.0f ? (byte)1 : (byte)0,
                IsFrosted = c.FrostChillSeconds > 0.0f ? (byte)1 : (byte)0
            };
        }
        snap.CombatantCount = cCount;

        snap.Telemetry = new DirectionalMeleeTelemetry
        {
            MicroTick = microTickIndex, HeroPosition = _heroPosition, ActiveSwingDirection = _classifiedSwing, SelectedThrowable = _selectedThrowable,
            IsChargingSwing = _isChargingSwing ? (byte)1 : (byte)0, IsBlocking = _isBlocking ? (byte)1 : (byte)0,
            ParryWindowActive = _parryActiveSeconds > 0.0f ? (byte)1 : (byte)0, LastParryPerfect = _lastParryPerfect,
            InCounterWindow = _counterWindowSeconds > 0.0f ? (byte)1 : (byte)0, EvadeActive = _evadeActiveSeconds > 0.0f ? (byte)1 : (byte)0,
            KickActive = _kickActiveSeconds > 0.0f ? (byte)1 : (byte)0, HeroStamina = _heroStamina, HeroMaxStamina = _heroMaxStamina,
            ChargeSeconds = _chargeSeconds, ChargeRatio01 = ChargeRatio01, CounterWindowRemainingSeconds = _counterWindowSeconds,
            LastSwingDamage = _lastSwingDamage, LastKickImpulseNs = _lastKickImpulseNs, LastEvadeSpeedMs = _lastEvadeSpeedMs,
            TotalSwingsExecuted = _totalSwingsExecuted, TotalGuardBreaks = _totalGuardBreaks, TotalKicksLanded = _totalKicksLanded,
            TotalVoxelsBashed = _totalVoxelsBashed, TotalParriesSucceeded = _totalParriesSucceeded, TotalThrowablesDetonated = _totalThrowablesDetonated,
            ActiveThrowableCount = tCount, ActiveHazardZoneCount = hCount, ActiveTargetCount = cCount, LastSwingArc = _lastSwingArc
        };
        SnapshotBuffer.Publish(snap);
    }

    private void RecountEntities()
    {
        int t = 0, h = 0, c = 0;
        for (int i = 0; i < MaxActiveThrowables; i++) if (_throwables[i].Active != 0) t++;
        for (int i = 0; i < MaxActiveHazardZones; i++) if (_hazardZones[i].Active != 0) h++;
        for (int i = 0; i < MaxCombatants; i++) if (_combatants[i].IsActive != 0) c++;
        ActiveThrowableCount = t;
        ActiveHazardZoneCount = h;
        ActiveTargetCount = c;
    }

    private int FindFreeThrowableSlot()
    {
        for (int i = 0; i < MaxActiveThrowables; i++) if (_throwables[i].Active == 0) return i;
        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref DfBodyPartAnatomy SelectHitZonePart(ref MeleeCombatantState target, MeleeHitZoneBias bias)
    {
        if (bias == MeleeHitZoneBias.CrownAndCollar) return ref target.HeadPart;
        if (bias == MeleeHitZoneBias.ShoulderAndRibs) return ref target.ArmPart;
        return ref target.TorsoPart;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsBashableDoorOrCrateMaterial(MaterialId mat) =>
        mat is MaterialId.WoodOak or MaterialId.WoodPine or MaterialId.WoodRedwood
            or MaterialId.WoodTowerCap or MaterialId.SolidIce or MaterialId.SolidSnow or MaterialId.RockChalk;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (float MassKg, float SpeedMs, float DragCoeff, float AreaM2) GetBallisticParams(ThrowableKind kind, float charge01) => kind switch
    {
        ThrowableKind.SteelKnife => (0.36f, 24.0f + (12.0f * charge01), 0.16f, 0.0011f),
        ThrowableKind.FireRunedKnife => (0.38f, 24.0f + (12.0f * charge01), 0.16f, 0.0011f),
        ThrowableKind.FrostRunedKnife => (0.38f, 24.0f + (12.0f * charge01), 0.16f, 0.0011f),
        ThrowableKind.RunicScroll => (0.18f, 32.0f + (10.0f * charge01), 0.08f, 0.0009f),
        _ => (0.62f, 15.5f + (8.5f * charge01), 0.44f, 0.0042f)
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SegmentIntersectsSphere(Vector3 a, Vector3 b, Vector3 center, float radius)
    {
        Vector3 ab = b - a;
        float abLenSq = ab.LengthSquared();
        if (abLenSq < 1e-8f) return Vector3.DistanceSquared(a, center) <= radius * radius;
        float t = Math.Clamp(Vector3.Dot(center - a, ab) / abLenSq, 0.0f, 1.0f);
        return Vector3.DistanceSquared(a + (ab * t), center) <= radius * radius;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVec3(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector2 SanitizeVec2(Vector2 v) => new(float.IsFinite(v.X) ? v.X : 0.0f, float.IsFinite(v.Y) ? v.Y : 0.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float IsFinitePositive(float val, float fallback) => float.IsFinite(val) && val > 1e-4f ? val : fallback;
}
