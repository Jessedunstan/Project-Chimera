using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;

namespace Chimera.Core.Possession;

/// <summary>
/// Curated, image-only communication motifs emitted by the orb familiar (REQ-ORB-06).
/// The orb never emits text; presentation maps each ID through the async VLM/image pipeline.
/// </summary>
public enum OrbSpeechImageId : ushort
{
    None = 0,
    CuriousSpark = 1,
    GentleMending = 2,
    CombatWarning = 3,
    WoundStabilizedSeal = 4,
    SeekingMonkBeacon = 5,
    FriendFollowSignal = 6,
    PossessVesselBeacon = 7,
    NoHostFastForwardAlert = 8,
    MonkReviveRadiance = 9
}

/// <summary>Emotional mood tint driving curated image selection and orb aura.</summary>
public enum OrbImageMood : byte
{
    Calm = 0,
    Nurturing = 1,
    Vigilant = 2,
    Urgent = 3,
    Hopeful = 4,
    Solemn = 5
}

/// <summary>Deterministic orb personality archetype seeded from <c>WorldConfig.Seed</c>.</summary>
public enum OrbPersonalityTrait : byte
{
    StoicSentinel = 0,
    MischievousWisp = 1,
    ReverentGuide = 2,
    FierceGuardian = 3
}

/// <summary>Kind of world entity considered during 40 m rescue or death-possession (REQ-ORB-07).</summary>
public enum OrbCandidateKind : byte
{
    None = 0,
    HealerMonk = 1,
    FriendlyCompanion = 2,
    Humanoid = 3,
    Creature = 4
}

/// <summary>Active phase of the Orb Regeneration &amp; Rescue finite state machine.</summary>
public enum OrbRescuePhase : byte
{
    Idle = 0,
    NonCombatRegen = 1,
    StabilizingWounds = 2,
    FetchingHealer = 3,
    EscortingHealerToBody = 4,
    EscortingFriendToBody = 5,
    OrbPossessOnDeath = 6,
    AwaitingTimelineFastForward = 7
}

/// <summary>
/// Slider-backed configuration for orb non-combat regeneration, image-only communication,
/// and 40 m healer/Monk rescue &amp; possession (Law V compliant).
/// </summary>
public readonly struct OrbRegenAndRescueSettings
{
    public const int TicksPerSecond = 60;
    public const float FixedDeltaSeconds = 1.0f / TicksPerSecond;

    public float OrbRegenHpPerSecond { get; }
    public int CombatCooldownTicks { get; }
    public float StabilizeBleedDecayPerTick { get; }
    public float StabilizeBloodLossCeiling { get; }
    public float ImageDisplaySeconds { get; }
    public int ImageCooldownTicks { get; }
    public float LeapRadiusM { get; }
    public float RescueSeekSpeedMs { get; }
    public float HealerReachM { get; }
    public float MonkRevivePartFloor { get; }

    public OrbRegenAndRescueSettings(
        float orbRegenHpPerSecond,
        float combatCooldownSeconds,
        float stabilizeBleedDecayPerSecond,
        float stabilizeBloodLossCeiling,
        float imageDisplaySeconds,
        float imageCooldownSeconds,
        float leapRadiusM,
        float rescueSeekSpeedMs,
        float healerReachM,
        float monkRevivePartFloor)
    {
        OrbRegenHpPerSecond = MathF.Max(0.0f, orbRegenHpPerSecond);
        CombatCooldownTicks = (int)MathF.Round(MathF.Max(0.0f, combatCooldownSeconds) * TicksPerSecond);
        StabilizeBleedDecayPerTick = MathF.Max(0.0001f, stabilizeBleedDecayPerSecond) * FixedDeltaSeconds;
        StabilizeBloodLossCeiling = Math.Clamp(stabilizeBloodLossCeiling, 0.0f, 0.75f);
        ImageDisplaySeconds = MathF.Max(0.5f, imageDisplaySeconds);
        ImageCooldownTicks = (int)MathF.Round(MathF.Max(0.0f, imageCooldownSeconds) * TicksPerSecond);
        LeapRadiusM = MathF.Max(1.0f, leapRadiusM);
        RescueSeekSpeedMs = MathF.Max(0.5f, rescueSeekSpeedMs);
        HealerReachM = MathF.Max(0.25f, healerReachM);
        MonkRevivePartFloor = Math.Clamp(monkRevivePartFloor, 0.05f, 1.0f);
    }

    public static OrbRegenAndRescueSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static OrbRegenAndRescueSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new OrbRegenAndRescueSettings(
            bank.GetSliderValue(SliderId.OrbRegenHpPerSecond),
            bank.GetSliderValue(SliderId.OrbCombatCooldownSeconds),
            bank.GetSliderValue(SliderId.OrbStabilizeBleedDecayPerSecond),
            bank.GetSliderValue(SliderId.AfterlifeMendBloodLossCeiling),
            bank.GetSliderValue(SliderId.OrbImageDisplaySeconds),
            bank.GetSliderValue(SliderId.OrbImageCooldownSeconds),
            bank.GetSliderValue(SliderId.LeapRadiusM),
            bank.GetSliderValue(SliderId.OrbRescueSeekSpeedMs),
            bank.GetSliderValue(SliderId.OrbHealerReachM),
            bank.GetSliderValue(SliderId.OrbMonkRevivePartFloor));
    }
}

/// <summary>
/// Unmanaged candidate descriptor passed in a pre-allocated <see cref="ReadOnlySpan{T}"/>
/// during 40 m rescue/possession search (0-byte steady-state GC).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct OrbRescueCandidate
{
    public readonly int SlotIndex;
    public readonly ulong EntityId;
    public readonly OrbCandidateKind Kind;
    public readonly Vector3 Position;
    public readonly float OpinionOfHero;
    public readonly bool IsAlive;
    public readonly bool IsConscious;
    public readonly bool CanHealOrRevive;
    public readonly bool RecognizesOrb;

    public OrbRescueCandidate(
        int slotIndex,
        ulong entityId,
        OrbCandidateKind kind,
        Vector3 position,
        float opinionOfHero,
        bool isAlive,
        bool isConscious,
        bool canHealOrRevive,
        bool recognizesOrb)
    {
        SlotIndex = slotIndex;
        EntityId = entityId;
        Kind = kind;
        Position = position;
        OpinionOfHero = opinionOfHero;
        IsAlive = isAlive;
        IsConscious = isConscious;
        CanHealOrRevive = canHealOrRevive;
        RecognizesOrb = recognizesOrb;
    }
}

/// <summary>
/// Unmanaged request emitted to the async VLM/image pipeline for curated image-only orb speech (REQ-ORB-06).
/// Contains zero text strings; presentation renders images only.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct OrbImageCommRequest
{
    public OrbSpeechImageId ImageId;
    public OrbImageMood Mood;
    public OrbPersonalityTrait Personality;
    public ulong SequenceId;
    public ulong EmittedTick;
    public ulong DeterministicPromptSeed;
    public float DisplayDurationSeconds;
    public float Urgency01;
    public bool IsTextForbidden => true;
}

/// <summary>Current state of the image-only orb communication channel.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct OrbImageCommState
{
    public OrbSpeechImageId ActiveImageId;
    public OrbImageMood CurrentMood;
    public OrbPersonalityTrait Personality;
    public ulong ActiveSequenceId;
    public ulong DeterministicPromptSeed;
    public float RemainingDisplaySeconds;
    public int CooldownTicksLeft;
    public bool HasActiveImage;
}

/// <summary>Per-tick inputs evaluated by <see cref="OrbRegenAndRescueEngine.StepMicroTick"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct OrbRescueTickInput
{
    public Vector3 HeroPosition;
    public Vector3 HeroVelocity;
    public bool IsGrounded;
    public bool IsInFluid;
    public bool JumpPressed;
    public bool ActivelyAttacking;
    public int TicksSinceLastStrike;
    public bool HasOrbBond;

    public readonly bool IsJumping => JumpPressed || (!IsGrounded && !IsInFluid && HeroVelocity.Y > 0.05f) || (!IsGrounded && !IsInFluid);
}

/// <summary>
/// Unmanaged, lock-free snapshot of orb regeneration, wound stabilization, image-only speech,
/// and 40 m healer/Monk rescue &amp; possession state.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct OrbRescueSnapshot
{
    public ulong MicroTick;
    public OrbRescuePhase Phase;
    public Vector3 OrbPosition;
    public Vector3 AnchorBodyPosition;
    public Vector3 TargetPosition;
    public float LeapRadiusM;
    public bool IsOutOfCombat;
    public bool IsJumping;
    public bool OrbRegenActive;
    public bool WoundStabilized;
    public bool HealerFetched;
    public bool FriendFollowing;
    public bool HeroRevivedByMonk;
    public bool NoHostWithinLeapRadius;
    public bool HasPendingPossessOnDeath;
    public int ActiveCandidateSlot;
    public ulong ActiveCandidateEntityId;
    public OrbCandidateKind ActiveCandidateKind;
    public int PendingPossessSlot;
    public ulong PendingPossessEntityId;
    public OrbCandidateKind PendingPossessKind;
    public float TotalHpRegenerated;
    public float TotalBleedStabilizedMl;
    public OrbImageCommState ImageComm;
}

/// <summary>
/// Pre-allocated reference frame wrapper for lock-free <see cref="Chimera.Core.Presentation.DoubleBufferedSnapshot{T}"/>.
/// </summary>
public sealed class OrbRescueSnapshotFrame
{
    public OrbRescueSnapshot Data;
}

/// <summary>
/// Pure C# 60 Hz deterministic state machine implementing:
/// - REQ-ORB-05: Out-of-combat, non-jumping orb regeneration (<c>NonCombatRegen</c>/<c>OrbRegen</c>) &amp; wound stabilization (<c>StabilizeWound</c>).
/// - REQ-ORB-06: Curated image-only VLM/image orb communication pipeline (<c>OrbImageComm</c>/<c>ImageOnlyOrb</c>/<c>OrbSpeechImage</c>).
/// - REQ-ORB-07: 40 m orb healer/Monk fetch (<c>FetchHealer</c>/<c>RescueMonk</c>) &amp; auto-possess on death (<c>OrbPossessOnDeath</c>).
/// Zero <c>Godot.*</c>, zero <c>System.Random</c>, zero steady-state heap allocations.
/// </summary>
public sealed class OrbRegenAndRescueEngine
{
    private const float OrbitHoverHeightM = 1.65f;
    private const float OrbitRadiusM = 1.15f;

    private OrbRegenAndRescueSettings _settings;
    private ulong _worldSeed;
    private OrbPersonalityTrait _personality;
    private OrbRescuePhase _phase;
    private Vector3 _orbPosition;
    private Vector3 _anchorBodyPosition;
    private Vector3 _targetPosition;

    private int _combatSuppressTicksLeft;
    private int _activeCandidateSlot = -1;
    private ulong _activeCandidateEntityId;
    private OrbCandidateKind _activeCandidateKind;
    private Vector3 _activeCandidatePosition;

    private int _pendingPossessSlot = -1;
    private ulong _pendingPossessEntityId;
    private OrbCandidateKind _pendingPossessKind;

    private bool _woundStabilized;
    private bool _healerFetched;
    private bool _friendFollowing;
    private bool _heroRevivedByMonk;
    private bool _noHostWithinLeapRadius;
    private bool _lastIsJumping;

    private float _totalHpRegenerated;
    private float _totalBleedStabilizedMl;

    private OrbImageCommState _imageComm;
    private OrbImageCommRequest _latestImageRequest;
    private bool _hasPendingImageRequest;
    private ulong _imageSequenceCounter;
    private bool _initialized;

    public OrbRegenAndRescueEngine() : this(OrbRegenAndRescueSettings.Default) { }

    public OrbRegenAndRescueEngine(in OrbRegenAndRescueSettings settings)
    {
        _settings = settings;
    }

    public OrbRegenAndRescueSettings Settings => _settings;
    public OrbRescuePhase Phase => _phase;
    public OrbPersonalityTrait Personality => _personality;
    public Vector3 OrbPosition => _orbPosition;
    public Vector3 AnchorBodyPosition => _anchorBodyPosition;
    public bool IsOutOfCombat { get; private set; }
    public bool OrbRegenActive { get; private set; }
    public bool WoundStabilized => _woundStabilized;
    public bool HealerFetched => _healerFetched;
    public bool FriendFollowing => _friendFollowing;
    public bool HeroRevivedByMonk => _heroRevivedByMonk;
    public bool NoHostWithinLeapRadius => _noHostWithinLeapRadius;
    public float TotalHpRegenerated => _totalHpRegenerated;
    public float TotalBleedStabilizedMl => _totalBleedStabilizedMl;
    public OrbImageCommState ImageComm => _imageComm;

    public void UpdateSettings(in OrbRegenAndRescueSettings settings) => _settings = settings;

    public void Reset(ulong worldSeed, Vector3 heroPosition)
    {
        _worldSeed = worldSeed;
        _personality = (OrbPersonalityTrait)(Mix64(worldSeed ^ 0x4F5242504552534FUL) % 4UL);
        _phase = OrbRescuePhase.Idle;
        _anchorBodyPosition = heroPosition;
        _orbPosition = heroPosition + new Vector3(OrbitRadiusM, OrbitHoverHeightM, 0.0f);
        _targetPosition = _orbPosition;

        _combatSuppressTicksLeft = 0;
        ClearRescueTarget();
        ClearPendingPossess();
        _woundStabilized = false;
        _heroRevivedByMonk = false;
        _noHostWithinLeapRadius = false;
        _totalHpRegenerated = 0.0f;
        _totalBleedStabilizedMl = 0.0f;
        IsOutOfCombat = true;
        OrbRegenActive = false;

        _imageSequenceCounter = 0;
        _imageComm = new OrbImageCommState { Personality = _personality };
        _latestImageRequest = default;
        _hasPendingImageRequest = false;
        _initialized = true;
    }

    /// <summary>
    /// Consumes the latest curated image-only communication request emitted for the async VLM/image pipeline.
    /// Returns false when no new image event has been emitted since the previous consumption.
    /// </summary>
    public bool TryDequeueImageCommRequest(out OrbImageCommRequest request)
    {
        if (!_hasPendingImageRequest)
        {
            request = default;
            return false;
        }
        request = _latestImageRequest;
        _hasPendingImageRequest = false;
        return true;
    }

    /// <summary>
    /// Consumes the pending death-possession target (<c>OrbPossessOnDeath</c>) and resets the 40 m leap origin
    /// to the newly possessed host position.
    /// </summary>
    public bool TryConsumePossessOnDeath(out int slotIndex, out ulong entityId, out OrbCandidateKind kind)
    {
        if (_pendingPossessSlot < 0)
        {
            slotIndex = -1;
            entityId = 0;
            kind = OrbCandidateKind.None;
            return false;
        }

        slotIndex = _pendingPossessSlot;
        entityId = _pendingPossessEntityId;
        kind = _pendingPossessKind;
        _anchorBodyPosition = _activeCandidatePosition;
        ClearPendingPossess();
        return true;
    }

    /// <summary>
    /// Executes one deterministic 60 Hz simulation tick across REQ-ORB-05, REQ-ORB-06, and REQ-ORB-07.
    /// Zero heap allocations.
    /// </summary>
    public void StepMicroTick(
        ulong microTick,
        in OrbRescueTickInput input,
        ref PawnHealthSet heroHealth,
        HumanoidCombatAnatomy? heroAnatomy,
        ReadOnlySpan<OrbRescueCandidate> candidates,
        out Vector3 escortMoveTarget,
        out int escortCandidateSlot)
    {
        if (!_initialized)
        {
            Reset(0x3249654F4F44954UL, input.HeroPosition);
        }

        escortMoveTarget = Vector3.Zero;
        escortCandidateSlot = -1;
        _heroRevivedByMonk = false;

        StepImageCommTimers();

        if (input.ActivelyAttacking || input.TicksSinceLastStrike < _settings.CombatCooldownTicks)
        {
            _combatSuppressTicksLeft = Math.Max(_combatSuppressTicksLeft, _settings.CombatCooldownTicks - Math.Max(0, input.TicksSinceLastStrike));
            if (input.ActivelyAttacking)
            {
                _combatSuppressTicksLeft = _settings.CombatCooldownTicks;
            }
        }
        else if (_combatSuppressTicksLeft > 0)
        {
            _combatSuppressTicksLeft--;
        }

        bool wasOutOfCombat = IsOutOfCombat;
        IsOutOfCombat = _combatSuppressTicksLeft == 0 && input.TicksSinceLastStrike >= _settings.CombatCooldownTicks;
        bool isJumping = input.IsJumping;
        _lastIsJumping = isJumping;

        // If Hero is dead or incapacitated (Downed), enter wound stabilization + 40m rescue/possession pipeline.
        bool needsRescue = heroHealth.IsDead || heroHealth.IsDowned;
        if (needsRescue && input.HasOrbBond)
        {
            OrbRegenActive = false;
            StepRescueAndStabilize(
                microTick,
                in input,
                ref heroHealth,
                heroAnatomy,
                candidates,
                out escortMoveTarget,
                out escortCandidateSlot);
            return;
        }

        // Living hero branch: clear rescue mission state and evaluate NonCombatRegen (REQ-ORB-05).
        if (_phase is not (OrbRescuePhase.Idle or OrbRescuePhase.NonCombatRegen))
        {
            ClearRescueTarget();
            ClearPendingPossess();
            _noHostWithinLeapRadius = false;
            _woundStabilized = false;
        }

        _anchorBodyPosition = input.HeroPosition;

        if (!input.HasOrbBond || heroHealth.IsDead)
        {
            _phase = OrbRescuePhase.Idle;
            OrbRegenActive = false;
            StepOrbOrbit(microTick, input.HeroPosition);
            return;
        }

        float healedThisTick = NonCombatRegen(
            ref heroHealth,
            heroAnatomy,
            IsOutOfCombat,
            isJumping,
            _settings.OrbRegenHpPerSecond * OrbRegenAndRescueSettings.FixedDeltaSeconds);

        OrbRegenActive = healedThisTick > 0.0f;
        _phase = OrbRegenActive ? OrbRescuePhase.NonCombatRegen : OrbRescuePhase.Idle;
        StepOrbOrbit(microTick, input.HeroPosition);

        // Image-only feedback (REQ-ORB-06): combat warning vs gentle mending vs ambient spark.
        if (wasOutOfCombat && !IsOutOfCombat)
        {
            EmitOrbSpeechImage(microTick, OrbSpeechImageId.CombatWarning, OrbImageMood.Vigilant, urgency01: 0.75f);
        }
        else if (OrbRegenActive && _imageComm.CooldownTicksLeft == 0)
        {
            EmitOrbSpeechImage(microTick, OrbSpeechImageId.GentleMending, OrbImageMood.Nurturing, urgency01: 0.45f);
        }
        else if (_imageComm.CooldownTicksLeft == 0 && (microTick % 600UL) == 0UL)
        {
            float roll = DeterministicUnitFloat(_worldSeed, microTick);
            if (roll < 0.35f)
            {
                OrbImageMood ambientMood = _personality switch
                {
                    OrbPersonalityTrait.ReverentGuide => OrbImageMood.Hopeful,
                    OrbPersonalityTrait.FierceGuardian => OrbImageMood.Vigilant,
                    _ => OrbImageMood.Calm
                };
                EmitOrbSpeechImage(microTick, OrbSpeechImageId.CuriousSpark, ambientMood, urgency01: 0.20f);
            }
        }
    }

    /// <summary>
    /// REQ-ORB-05: Out-of-combat, non-jumping orb regeneration (<c>OrbRegen</c>).
    /// Slowly heals damaged, non-severed parts ONLY when alive, out of combat, and not jumping.
    /// Never self-revives a dead body.
    /// </summary>
    public unsafe float NonCombatRegen(
        ref PawnHealthSet health,
        HumanoidCombatAnatomy? anatomy,
        bool isOutOfCombat,
        bool isJumping,
        float healBudgetHp)
    {
        if (health.IsDead || !isOutOfCombat || isJumping || healBudgetHp <= 0.0f)
        {
            return 0.0f;
        }

        // Count damaged non-destroyed parts so regeneration distributes smoothly across wounds.
        int damagedCount = 0;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            float maxHp = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).MaxHp;
            float hp = health.PartHealth[i];
            if (hp > 0.0f && hp < maxHp)
            {
                damagedCount++;
            }
        }

        float totalHealed = 0.0f;
        if (damagedCount > 0)
        {
            float perPart = healBudgetHp / damagedCount;
            for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
            {
                var part = (PawnBodyPartIndex)i;
                float maxHp = PawnBodyPartRegistry.GetPart(part).MaxHp;
                float hp = health.PartHealth[i];
                if (hp <= 0.0f || hp >= maxHp) continue;
                if (anatomy != null && AnatomicalCombatResolver.GetPartCondition(anatomy, in health, part) == HumanoidPartCondition.Severed) continue;

                float newHp = MathF.Min(maxHp, hp + perPart);
                float delta = newHp - hp;
                if (delta > 0.0f)
                {
                    health.PartHealth[i] = newHp;
                    totalHealed += delta;
                    if (anatomy != null)
                    {
                        ref DfBodyPartAnatomy tissue = ref anatomy.GetPart(part);
                        float oldMissing = maxHp - hp;
                        if (oldMissing > 1e-5f)
                        {
                            float ratio = Math.Clamp((maxHp - newHp) / oldMissing, 0.0f, 1.0f);
                            tissue.AccumulatedDamage *= ratio;
                            tissue.PainLevel *= ratio;
                        }
                    }
                }
            }
        }

        bool hasOpenBleed = anatomy != null && anatomy.ActiveBleedMlPerTick > 0.0f;
        if (!hasOpenBleed && health.BloodLoss > 0.0f)
        {
            health.BloodLoss = MathF.Max(0.0f, health.BloodLoss - (healBudgetHp * 0.008f));
        }
        if (health.Pain > 0.0f)
        {
            health.Pain = MathF.Max(0.0f, health.Pain - (healBudgetHp * 0.015f));
        }

        _totalHpRegenerated += totalHealed;
        return totalHealed;
    }

    /// <summary>
    /// REQ-ORB-05: Stabilizes open wounds on an incapacitated or dead body so a reviver
    /// will not lose the body again to bleedout. Cannot self-revive (<see cref="PawnHealthSet.IsDead"/> is preserved).
    /// </summary>
    public float StabilizeWound(
        ref PawnHealthSet health,
        HumanoidCombatAnatomy? anatomy,
        float bleedDecayPerTick,
        float bloodLossCeiling)
    {
        float stabilized = 0.0f;
        if (anatomy != null)
        {
            for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
            {
                ref DfBodyPartAnatomy part = ref anatomy.GetPart((PawnBodyPartIndex)i);
                if (part.CurrentBleedRateMlPerTick <= 0.0f) continue;

                float next = MathF.Max(0.0f, part.CurrentBleedRateMlPerTick - MathF.Max(0.0f, bleedDecayPerTick));
                stabilized += part.CurrentBleedRateMlPerTick - next;
                part.CurrentBleedRateMlPerTick = next;
            }
        }

        if (health.BloodLoss > bloodLossCeiling)
        {
            health.BloodLoss = MathF.Max(bloodLossCeiling, health.BloodLoss - (bleedDecayPerTick * 0.25f));
        }

        _totalBleedStabilizedMl += stabilized;
        bool bleedsClear = anatomy == null || anatomy.ActiveBleedMlPerTick <= 1e-6f;
        if (bleedsClear && health.BloodLoss <= bloodLossCeiling + 1e-4f)
        {
            _woundStabilized = true;
        }
        return stabilized;
    }

    /// <summary>
    /// REQ-ORB-07: Applies a fetched healer/Monk's revival onto the stabilized body.
    /// Non-severed destroyed parts recover to <see cref="OrbRegenAndRescueSettings.MonkRevivePartFloor"/>,
    /// active bleeds are sealed, and the body becomes alive again.
    /// </summary>
    public unsafe bool ApplyMonkRevive(ref PawnHealthSet health, HumanoidCombatAnatomy? anatomy)
    {
        if (anatomy != null && HeroFateRules.IsDecapitated(anatomy, in health))
        {
            return false;
        }

        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            var part = (PawnBodyPartIndex)i;
            if (anatomy != null)
            {
                anatomy.GetPart(part).CurrentBleedRateMlPerTick = 0.0f;
            }
            if (anatomy != null && AnatomicalCombatResolver.GetPartCondition(anatomy, in health, part) == HumanoidPartCondition.Severed)
            {
                continue;
            }

            float floorHp = PawnBodyPartRegistry.GetPart(part).MaxHp * _settings.MonkRevivePartFloor;
            if (health.PartHealth[i] < floorHp)
            {
                health.PartHealth[i] = floorHp;
            }
        }

        health.BloodLoss = MathF.Min(health.BloodLoss, _settings.StabilizeBloodLossCeiling);
        health.Pain = MathF.Min(health.Pain, 0.35f);
        health.IsDead = false;
        _woundStabilized = true;
        return true;
    }

    private void StepRescueAndStabilize(
        ulong microTick,
        in OrbRescueTickInput input,
        ref PawnHealthSet heroHealth,
        HumanoidCombatAnatomy? heroAnatomy,
        ReadOnlySpan<OrbRescueCandidate> candidates,
        out Vector3 escortMoveTarget,
        out int escortCandidateSlot)
    {
        escortMoveTarget = Vector3.Zero;
        escortCandidateSlot = -1;
        _anchorBodyPosition = input.HeroPosition;

        // 1. Always stabilize wounds first so any reviver will not lose the body again (REQ-ORB-05).
        bool wasStabilized = _woundStabilized;
        StabilizeWound(ref heroHealth, heroAnatomy, _settings.StabilizeBleedDecayPerTick, _settings.StabilizeBloodLossCeiling);
        if (!wasStabilized && _woundStabilized)
        {
            EmitOrbSpeechImage(microTick, OrbSpeechImageId.WoundStabilizedSeal, OrbImageMood.Solemn, urgency01: 0.85f);
        }

        if (!_woundStabilized)
        {
            _phase = OrbRescuePhase.StabilizingWounds;
            MoveOrbToward(input.HeroPosition + new Vector3(0.0f, 1.0f, 0.0f));
            return;
        }

        // 2. Validate active rescue/possession candidate or acquire the best one within LeapRadiusM (40m).
        if (!TryRefreshActiveCandidate(candidates, out OrbRescueCandidate activeCandidate))
        {
            ClearRescueTarget();
            if (!TrySelectBestCandidateWithinRadius(input.HeroPosition, candidates, out activeCandidate))
            {
                // Nothing within LeapRadiusM (40 m) -> hand off to Timeline Fast-Forward (REQ-ORB-08 boundary).
                _phase = OrbRescuePhase.AwaitingTimelineFastForward;
                if (!_noHostWithinLeapRadius)
                {
                    _noHostWithinLeapRadius = true;
                    EmitOrbSpeechImage(microTick, OrbSpeechImageId.NoHostFastForwardAlert, OrbImageMood.Urgent, urgency01: 1.0f);
                }
                StepOrbOrbit(microTick, input.HeroPosition);
                return;
            }

            _noHostWithinLeapRadius = false;
            _activeCandidateSlot = activeCandidate.SlotIndex;
            _activeCandidateEntityId = activeCandidate.EntityId;
            _activeCandidateKind = activeCandidate.Kind;
            _activeCandidatePosition = activeCandidate.Position;
            _targetPosition = activeCandidate.Position;

            if (activeCandidate.Kind == OrbCandidateKind.HealerMonk)
            {
                _phase = OrbRescuePhase.FetchingHealer;
                EmitOrbSpeechImage(microTick, OrbSpeechImageId.SeekingMonkBeacon, OrbImageMood.Hopeful, urgency01: 0.95f);
            }
            else if (activeCandidate.Kind == OrbCandidateKind.FriendlyCompanion && activeCandidate.RecognizesOrb)
            {
                _phase = OrbRescuePhase.FetchingHealer;
                EmitOrbSpeechImage(microTick, OrbSpeechImageId.FriendFollowSignal, OrbImageMood.Hopeful, urgency01: 0.90f);
            }
            else
            {
                _phase = OrbRescuePhase.OrbPossessOnDeath;
                EmitOrbSpeechImage(microTick, OrbSpeechImageId.PossessVesselBeacon, OrbImageMood.Urgent, urgency01: 0.95f);
            }
        }

        _activeCandidatePosition = activeCandidate.Position;
        _targetPosition = activeCandidate.Position + new Vector3(0.0f, 1.4f, 0.0f);

        // 3. Execute FetchHealer / RescueMonk / Friend Escort / OrbPossessOnDeath.
        if (_phase == OrbRescuePhase.FetchingHealer)
        {
            MoveOrbToward(_targetPosition);
            if (Vector3.Distance(_orbPosition, _targetPosition) <= _settings.HealerReachM)
            {
                if (activeCandidate.Kind == OrbCandidateKind.HealerMonk)
                {
                    _healerFetched = true;
                    _phase = OrbRescuePhase.EscortingHealerToBody;
                }
                else
                {
                    _friendFollowing = true;
                    _phase = OrbRescuePhase.EscortingFriendToBody;
                }
            }
            return;
        }

        if (_phase is OrbRescuePhase.EscortingHealerToBody or OrbRescuePhase.EscortingFriendToBody)
        {
            // Guide candidate back to the fallen hero body.
            Vector3 bodyHover = input.HeroPosition + new Vector3(0.0f, 1.35f, 0.0f);
            Vector3 leadPoint = Vector3.Lerp(activeCandidate.Position + new Vector3(0.0f, 1.35f, 0.0f), bodyHover, 0.45f);
            MoveOrbToward(leadPoint);
            escortMoveTarget = input.HeroPosition;
            escortCandidateSlot = activeCandidate.SlotIndex;

            if (Vector3.Distance(activeCandidate.Position, input.HeroPosition) <= _settings.HealerReachM)
            {
                if (_phase == OrbRescuePhase.EscortingHealerToBody || activeCandidate.CanHealOrRevive)
                {
                    if (ApplyMonkRevive(ref heroHealth, heroAnatomy))
                    {
                        _heroRevivedByMonk = true;
                        _phase = OrbRescuePhase.Idle;
                        ClearRescueTarget();
                        EmitOrbSpeechImage(microTick, OrbSpeechImageId.MonkReviveRadiance, OrbImageMood.Hopeful, urgency01: 1.0f);
                    }
                }
                else
                {
                    // Recognizing friend reached the fallen body; keep wounds stabilized and signal aid.
                    StabilizeWound(ref heroHealth, heroAnatomy, _settings.StabilizeBleedDecayPerTick * 2.0f, _settings.StabilizeBloodLossCeiling);
                    EmitOrbSpeechImage(microTick, OrbSpeechImageId.WoundStabilizedSeal, OrbImageMood.Nurturing, urgency01: 0.70f);
                }
            }
            return;
        }

        if (_phase == OrbRescuePhase.OrbPossessOnDeath)
        {
            MoveOrbToward(_targetPosition);
            if (Vector3.Distance(_orbPosition, _targetPosition) <= _settings.HealerReachM)
            {
                _pendingPossessSlot = activeCandidate.SlotIndex;
                _pendingPossessEntityId = activeCandidate.EntityId;
                _pendingPossessKind = activeCandidate.Kind;
                _anchorBodyPosition = activeCandidate.Position;
                EmitOrbSpeechImage(microTick, OrbSpeechImageId.PossessVesselBeacon, OrbImageMood.Urgent, urgency01: 1.0f);
            }
        }
    }

    private bool TryRefreshActiveCandidate(ReadOnlySpan<OrbRescueCandidate> candidates, out OrbRescueCandidate found)
    {
        if (_activeCandidateSlot < 0)
        {
            found = default;
            return false;
        }

        for (int i = 0; i < candidates.Length; i++)
        {
            ref readonly OrbRescueCandidate c = ref candidates[i];
            if (c.SlotIndex == _activeCandidateSlot && c.EntityId == _activeCandidateEntityId && c.IsAlive && c.IsConscious)
            {
                found = c;
                return true;
            }
        }

        found = default;
        return false;
    }

    private bool TrySelectBestCandidateWithinRadius(
        Vector3 origin,
        ReadOnlySpan<OrbRescueCandidate> candidates,
        out OrbRescueCandidate best)
    {
        float radiusSq = _settings.LeapRadiusM * _settings.LeapRadiusM;
        int bestIdx = -1;
        int bestTier = int.MaxValue;
        float bestDistSq = float.PositiveInfinity;

        for (int i = 0; i < candidates.Length; i++)
        {
            ref readonly OrbRescueCandidate c = ref candidates[i];
            if (!c.IsAlive || !c.IsConscious) continue;

            float dSq = Vector3.DistanceSquared(origin, c.Position);
            if (dSq > radiusSq) continue;

            // Priority 0: Healer / Monk within 40 m (REQ-ORB-07)
            // Priority 1: Recognizing Friend / Companion within 40 m (REQ-ORB-07)
            // Priority 2: Any living conscious Humanoid within 40 m (OrbPossessOnDeath)
            // Priority 3: Any living conscious Creature within 40 m — even a slug (OrbPossessOnDeath)
            int tier = c.Kind == OrbCandidateKind.HealerMonk || c.CanHealOrRevive ? 0
                : c.Kind == OrbCandidateKind.FriendlyCompanion && c.RecognizesOrb ? 1
                : c.Kind == OrbCandidateKind.Humanoid ? 2
                : 3;

            if (tier < bestTier || (tier == bestTier && dSq < bestDistSq))
            {
                bestTier = tier;
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        if (bestIdx < 0)
        {
            best = default;
            return false;
        }

        best = candidates[bestIdx];
        return true;
    }

    private void StepOrbOrbit(ulong microTick, Vector3 bodyPos)
    {
        float angle = (microTick % 3600UL) * (MathF.Tau / 240.0f);
        float bob = MathF.Sin(angle * 2.0f) * 0.14f;
        Vector3 desired = bodyPos + new Vector3(
            MathF.Cos(angle) * OrbitRadiusM,
            OrbitHoverHeightM + bob,
            MathF.Sin(angle) * OrbitRadiusM);
        MoveOrbToward(desired);
    }

    private void MoveOrbToward(Vector3 target)
    {
        Vector3 delta = target - _orbPosition;
        float dist = delta.Length();
        if (dist <= 1e-4f)
        {
            _orbPosition = target;
            return;
        }
        float step = MathF.Min(dist, _settings.RescueSeekSpeedMs * OrbRegenAndRescueSettings.FixedDeltaSeconds);
        _orbPosition += (delta / dist) * step;
    }

    private void StepImageCommTimers()
    {
        if (_imageComm.CooldownTicksLeft > 0)
        {
            _imageComm.CooldownTicksLeft--;
        }
        if (_imageComm.HasActiveImage)
        {
            _imageComm.RemainingDisplaySeconds -= OrbRegenAndRescueSettings.FixedDeltaSeconds;
            if (_imageComm.RemainingDisplaySeconds <= 0.0f)
            {
                _imageComm.RemainingDisplaySeconds = 0.0f;
                _imageComm.HasActiveImage = false;
                _imageComm.ActiveImageId = OrbSpeechImageId.None;
            }
        }
    }

    private void EmitOrbSpeechImage(ulong microTick, OrbSpeechImageId imageId, OrbImageMood mood, float urgency01)
    {
        if (imageId == OrbSpeechImageId.None) return;
        _imageSequenceCounter++;
        ulong promptSeed = Mix64(_worldSeed ^ ((ulong)imageId << 32) ^ ((ulong)_personality << 16) ^ _imageSequenceCounter ^ microTick);

        _imageComm.ActiveImageId = imageId;
        _imageComm.CurrentMood = mood;
        _imageComm.Personality = _personality;
        _imageComm.ActiveSequenceId = _imageSequenceCounter;
        _imageComm.DeterministicPromptSeed = promptSeed;
        _imageComm.RemainingDisplaySeconds = _settings.ImageDisplaySeconds;
        _imageComm.CooldownTicksLeft = _settings.ImageCooldownTicks;
        _imageComm.HasActiveImage = true;

        _latestImageRequest = new OrbImageCommRequest
        {
            ImageId = imageId,
            Mood = mood,
            Personality = _personality,
            SequenceId = _imageSequenceCounter,
            EmittedTick = microTick,
            DeterministicPromptSeed = promptSeed,
            DisplayDurationSeconds = _settings.ImageDisplaySeconds,
            Urgency01 = Math.Clamp(urgency01, 0.0f, 1.0f)
        };
        _hasPendingImageRequest = true;
    }

    private void ClearRescueTarget()
    {
        _activeCandidateSlot = -1;
        _activeCandidateEntityId = 0;
        _activeCandidateKind = OrbCandidateKind.None;
        _activeCandidatePosition = Vector3.Zero;
        _healerFetched = false;
        _friendFollowing = false;
    }

    private void ClearPendingPossess()
    {
        _pendingPossessSlot = -1;
        _pendingPossessEntityId = 0;
        _pendingPossessKind = OrbCandidateKind.None;
    }

    public void CopySnapshotTo(ref OrbRescueSnapshot dest, ulong microTick)
    {
        dest = new OrbRescueSnapshot
        {
            MicroTick = microTick,
            Phase = _phase,
            OrbPosition = _orbPosition,
            AnchorBodyPosition = _anchorBodyPosition,
            TargetPosition = _targetPosition,
            LeapRadiusM = _settings.LeapRadiusM,
            IsOutOfCombat = IsOutOfCombat,
            IsJumping = _lastIsJumping,
            OrbRegenActive = OrbRegenActive,
            WoundStabilized = _woundStabilized,
            HealerFetched = _healerFetched,
            FriendFollowing = _friendFollowing,
            HeroRevivedByMonk = _heroRevivedByMonk,
            NoHostWithinLeapRadius = _noHostWithinLeapRadius,
            HasPendingPossessOnDeath = _pendingPossessSlot >= 0,
            ActiveCandidateSlot = _activeCandidateSlot,
            ActiveCandidateEntityId = _activeCandidateEntityId,
            ActiveCandidateKind = _activeCandidateKind,
            PendingPossessSlot = _pendingPossessSlot,
            PendingPossessEntityId = _pendingPossessEntityId,
            PendingPossessKind = _pendingPossessKind,
            TotalHpRegenerated = _totalHpRegenerated,
            TotalBleedStabilizedMl = _totalBleedStabilizedMl,
            ImageComm = _imageComm
        };
    }

    /// <summary>Deterministic SplitMix64 mixing function (zero System.Random).</summary>
    public static ulong Mix64(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Deterministic [0, 1) unit float derived from seed + salt (zero System.Random).</summary>
    public static float DeterministicUnitFloat(ulong seed, ulong salt)
    {
        ulong mixed = Mix64(seed ^ Mix64(salt));
        return (mixed >> 40) * (1.0f / 16777216.0f);
    }
}
