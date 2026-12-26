using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Physics;

/// <summary>
/// Craftsmanship quality tier governing tool balance, grip stability, parasitic wobble, and energy transfer.
/// Continuous float multiplier [0.40 .. 2.00] — never a brittle switch ladder.
/// </summary>
public enum ItemQualityTier : byte
{
    Shoddy = 0,     // 0.55x balance/transfer, high wrist wobble
    Ordinary = 1,   // 1.00x baseline
    Fine = 2,       // 1.25x tighter balance & grip
    Masterwork = 3, // 1.60x crisp torque transfer, minimal recoil slip
    Artifact = 4    // 1.90x near-perfect harmonic balance
}

/// <summary>
/// Unmanaged physical properties of whatever object/tool the character is currently holding in hand.
/// Drives real-time rotational inertia (I = I_arm + m * L^2), gravity sag torque, locomotion burden,
/// windup cadence, and contact impact momentum. Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HeldItemPhysicsProfile
{
    public readonly float MassKg;              // Actual held mass in kg (0.0 = bare hands, 0.75 = chisel, 4.2 = warhammer, 18.0 = granite block)
    public readonly float LeverArmMeters;      // Distance from wrist grip to item Center of Mass (m)
    public readonly float QualityFactor;       // Continuous [0.4..2.0]: 0.55 shoddy, 1.0 ordinary, 1.25 fine, 1.6 masterwork, 1.9 artifact
    public readonly float SharpnessRatio;      // From StrikerGeometry (affects follow-through vs bounce)
    public readonly ItemQualityTier QualityTier;

    public HeldItemPhysicsProfile(
        float massKg,
        float leverArmMeters,
        float qualityFactor,
        float sharpnessRatio,
        ItemQualityTier qualityTier = ItemQualityTier.Ordinary)
    {
        MassKg = Math.Clamp(massKg, 0.0f, 100.0f);
        LeverArmMeters = Math.Clamp(leverArmMeters, 0.05f, 1.60f);
        QualityFactor = Math.Clamp(qualityFactor, 0.40f, 2.00f);
        SharpnessRatio = Math.Clamp(sharpnessRatio, 0.01f, 5.0f);
        QualityTier = qualityTier;
    }

    public static float QualityMultiplierFromTier(ItemQualityTier tier) => tier switch
    {
        ItemQualityTier.Shoddy => 0.55f,
        ItemQualityTier.Fine => 1.25f,
        ItemQualityTier.Masterwork => 1.60f,
        ItemQualityTier.Artifact => 1.90f,
        _ => 1.00f
    };

    /// <summary>Rotational moment of inertia of arm + held tool around the shoulder pivot (kg*m^2).</summary>
    public float TotalShoulderInertiaKgM2
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            const float BareArmInertia = 0.28f;
            float effectiveLever = 0.48f + LeverArmMeters * (1.15f - Math.Clamp((QualityFactor - 1.0f) * 0.18f, -0.15f, 0.22f));
            return BareArmInertia + MassKg * (effectiveLever * effectiveLever);
        }
    }

    /// <summary>Continuous locomotion speed multiplier from held mass &amp; ergonomic craftsmanship balance (Law V &amp; Mass Conservation).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float ComputeLocomotionSpeedFactor(float bodyMassKg = 75.0f)
    {
        // Higher craftsmanship balance reduces awkward postural torque; shoddy balance increases clumsiness
        float balancePenalty = 1.0f - Math.Clamp((QualityFactor - 1.0f) * 0.20f, -0.18f, 0.18f);
        float effectiveBurden = MassKg * 1.45f * balancePenalty;
        return Math.Clamp(bodyMassKg / (bodyMassKg + effectiveBurden), 0.38f, 1.0f);
    }

    /// <summary>Continuous jump impulse multiplier from held mass &amp; ergonomic balance.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float ComputeJumpImpulseFactor(float bodyMassKg = 75.0f)
    {
        float balancePenalty = 1.0f - Math.Clamp((QualityFactor - 1.0f) * 0.16f, -0.15f, 0.15f);
        return Math.Clamp(bodyMassKg / (bodyMassKg + MassKg * 1.15f * balancePenalty), 0.48f, 1.0f);
    }

    public static ItemQualityTier QualityTierFromFactor(float qualityFactor)
    {
        if (qualityFactor < 0.78f) return ItemQualityTier.Shoddy;
        if (qualityFactor < 1.12f) return ItemQualityTier.Ordinary;
        if (qualityFactor < 1.42f) return ItemQualityTier.Fine;
        if (qualityFactor < 1.75f) return ItemQualityTier.Masterwork;
        return ItemQualityTier.Artifact;
    }
}

public enum ActiveSwingPhase : byte
{
    Idle = 0,
    Windup = 1,
    Accelerating = 2,
    FollowThrough = 3,
    RecoilRecovery = 4
}

/// <summary>
/// Real-time 60Hz output telemetry from the PD-torque active-ragdoll arm solver.
/// Consumed directly by Godot presentation without any canned keyframe animations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ActiveRagdollArmSnapshot
{
    public float ShoulderPitchRad;
    public float ShoulderYawRad;
    public float ElbowFlexRad;
    public float WristPitchRad;
    public float WristRollRad;
    public float TorsoTwistRad;
    public float GravitySagMeters;
    public float LiveTipVelocityMs;
    public float AppliedMuscleTorqueNm;
    public float StaminaFraction;
    public float LocomotionSpeedFactor;
    public float LastImpactVelocityMs;
    public float LastImpactEnergyJoules;
    public ActiveSwingPhase Phase;
    public bool ContactJustCrossed;
}

/// <summary>
/// Real-Time Active-Ragdoll &amp; Embodied Mass-Quality PD-Torque Solver (Pure C# Core).
/// Strictly 0-byte steady-state GC allocation, discrete 60Hz ticks, zero Godot dependencies.
/// </summary>
public sealed class ActiveRagdollLimbEngine
{
    public const float GravityMs2 = 9.81f;
    public const float BodyMassKg = 75.0f;
    private const float MaxShoulderMuscleTorqueNm = 165.0f;

    // Articulated joint states (angles in radians, angular velocities in rad/s)
    private float _shoulderPitch;
    private float _shoulderPitchVel;
    private float _shoulderYaw;
    private float _shoulderYawVel;
    private float _elbowFlex;
    private float _elbowFlexVel;
    private float _wristPitch;
    private float _wristPitchVel;
    private float _wristRoll;
    private float _wristRollVel;
    private float _torsoTwist;
    private float _torsoTwistVel;

    // Physical muscle fatigue / stamina [0..1]
    private float _stamina = 1.0f;
    private float _gaitPhase;
    private float _lastHeroVelY;

    // Real-time swing state machine driven by physical joint angle thresholds
    private ActiveSwingPhase _phase = ActiveSwingPhase.Idle;
    private float _phaseElapsed;
    private bool _contactFiredThisSwing;
    private float _lastImpactVelocityMs;
    private float _lastImpactEnergyJoules;
    private HeldItemPhysicsProfile _heldItem = new(1.8f, 0.55f, 1.25f, 0.85f, ItemQualityTier.Fine);

    public HeldItemPhysicsProfile HeldItem => _heldItem;
    public ActiveSwingPhase Phase => _phase;
    public float Stamina => _stamina;

    public void SetHeldItem(in HeldItemPhysicsProfile profile)
    {
        float massDelta = profile.MassKg - _heldItem.MassKg;
        _heldItem = profile;
        if (massDelta > 0.25f)
        {
            _shoulderPitchVel -= MathF.Min(4.5f, massDelta * 0.45f);
            _wristPitchVel -= MathF.Min(6.0f, massDelta * 0.65f);
        }
    }

    public bool RequestPhysicalSwing()
    {
        if (_phase == ActiveSwingPhase.Windup || _phase == ActiveSwingPhase.Accelerating)
            return false;

        _phase = ActiveSwingPhase.Windup;
        _phaseElapsed = 0.0f;
        _contactFiredThisSwing = false;
        return true;
    }

    public void ApplyImpactRecoilImpulse(float materialHardness01, float impactVelocityMs)
    {
        float hardness = Math.Clamp(materialHardness01, 0.0f, 1.0f);
        float qualityDamp = Math.Clamp(1.35f - _heldItem.QualityFactor * 0.30f, 0.55f, 1.35f);
        float inertia = _heldItem.TotalShoulderInertiaKgM2;
        float impulseMag = (0.35f + hardness * 0.95f) * MathF.Min(impactVelocityMs, 22.0f) * qualityDamp / MathF.Sqrt(MathF.Max(0.25f, inertia));

        _shoulderPitchVel = MathF.Max(1.2f, impulseMag * 0.75f);
        _wristPitchVel += impulseMag * 1.35f;
        _elbowFlexVel += impulseMag * 0.55f;
        _torsoTwistVel -= impulseMag * 0.22f;

        _phase = hardness > 0.45f ? ActiveSwingPhase.RecoilRecovery : ActiveSwingPhase.FollowThrough;
        _phaseElapsed = 0.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ActiveRagdollArmSnapshot Step(
        float dt,
        Vector3 heroWorldVelocity,
        Vector3 heroForwardXZ,
        float cameraYawRateRadS,
        float cameraPitchRateRadS,
        bool isGrounded,
        bool swingHeld)
    {
        dt = Math.Clamp(dt, 0.001f, 0.033f);
        _phaseElapsed += dt;

        if (swingHeld && _phase == ActiveSwingPhase.Idle && _stamina > 0.08f)
        {
            RequestPhysicalSwing();
        }

        float mass = _heldItem.MassKg;
        float lever = _heldItem.LeverArmMeters;
        float quality = _heldItem.QualityFactor;
        float inertia = _heldItem.TotalShoulderInertiaKgM2;

        float staminaScale = 0.48f + 0.52f * _stamina;
        float muscleGain = Math.Clamp(quality * 0.15f + 0.85f, 0.72f, 1.25f) * staminaScale;

        float targetShoulderPitch = 0.0f;
        float targetShoulderYaw = 0.0f;
        float targetElbowFlex = 0.22f;
        float targetWristPitch = 0.0f;
        float targetTorsoTwist = 0.0f;
        float kpShoulder = 68.0f * muscleGain;
        float kdShoulder = 11.5f * MathF.Sqrt(inertia);

        bool contactJustCrossed = false;
        float prevShoulderPitch = _shoulderPitch;

        switch (_phase)
        {
            case ActiveSwingPhase.Windup:
                targetShoulderPitch = 0.72f + MathF.Min(0.28f, mass * 0.05f);
                targetShoulderYaw = 0.24f;
                targetElbowFlex = 0.65f;
                targetWristPitch = 0.35f;
                targetTorsoTwist = 0.26f;
                kpShoulder = 88.0f * muscleGain;
                kdShoulder = 10.0f * MathF.Sqrt(inertia);

                if (_shoulderPitch >= targetShoulderPitch * 0.78f || _phaseElapsed > (0.28f + mass * 0.055f))
                {
                    _phase = ActiveSwingPhase.Accelerating;
                    _phaseElapsed = 0.0f;
                    _stamina = Math.Max(0.0f, _stamina - (0.045f + mass * 0.018f));
                }
                break;

            case ActiveSwingPhase.Accelerating:
                targetShoulderPitch = -1.08f;
                targetShoulderYaw = -0.22f;
                targetElbowFlex = 0.05f;
                targetWristPitch = -0.45f;
                targetTorsoTwist = -0.24f;
                kpShoulder = 165.0f * muscleGain;
                kdShoulder = 6.5f * MathF.Sqrt(inertia);
                break;

            case ActiveSwingPhase.FollowThrough:
                targetShoulderPitch = -0.45f;
                targetShoulderYaw = -0.10f;
                targetElbowFlex = 0.30f;
                targetWristPitch = -0.15f;
                targetTorsoTwist = -0.06f;
                kpShoulder = 46.0f * muscleGain;
                if (_phaseElapsed > (0.14f + mass * 0.025f))
                {
                    _phase = ActiveSwingPhase.Idle;
                    _phaseElapsed = 0.0f;
                }
                break;

            case ActiveSwingPhase.RecoilRecovery:
                targetShoulderPitch = 0.05f;
                targetShoulderYaw = 0.0f;
                targetElbowFlex = 0.28f;
                targetWristPitch = 0.05f;
                targetTorsoTwist = 0.0f;
                kpShoulder = 54.0f * muscleGain;
                kdShoulder = 13.0f * MathF.Sqrt(inertia);
                if (_phaseElapsed > (0.16f + mass * 0.030f))
                {
                    _phase = ActiveSwingPhase.Idle;
                    _phaseElapsed = 0.0f;
                }
                break;

            default:
                float regenRate = 0.24f * _heldItem.ComputeLocomotionSpeedFactor(BodyMassKg);
                _stamina = Math.Min(1.0f, _stamina + regenRate * dt);
                break;
        }

        float horizSpeed = MathF.Sqrt(heroWorldVelocity.X * heroWorldVelocity.X + heroWorldVelocity.Z * heroWorldVelocity.Z);
        if (isGrounded && horizSpeed > 0.15f)
        {
            float strideFreq = 6.8f + horizSpeed * 0.85f;
            _gaitPhase += strideFreq * dt;
            float walkTorque = MathF.Sin(_gaitPhase) * (0.45f + mass * 0.22f) * Math.Clamp(horizSpeed / 4.5f, 0.0f, 1.5f);
            _shoulderPitchVel += walkTorque * dt * 12.0f;
            _shoulderYawVel += MathF.Cos(_gaitPhase * 0.5f) * (0.35f + mass * 0.16f) * dt * 10.0f;
        }

        float accelY = (heroWorldVelocity.Y - _lastHeroVelY) / dt;
        _lastHeroVelY = heroWorldVelocity.Y;
        if (isGrounded && accelY > 6.0f)
        {
            float landingImpulse = MathF.Min(accelY, 40.0f) * (0.04f + mass * 0.025f);
            _shoulderPitchVel -= landingImpulse;
            _wristPitchVel -= landingImpulse * 1.4f;
        }

        float lagScale = (0.14f + mass * 0.085f) / MathF.Sqrt(MathF.Max(0.4f, quality));
        _shoulderYawVel -= cameraYawRateRadS * lagScale * 3.8f * dt;
        _wristRollVel += cameraYawRateRadS * lagScale * 4.5f * dt;
        _shoulderPitchVel -= cameraPitchRateRadS * lagScale * 3.2f * dt;

        float qualityWobble = MathF.Max(0.0f, 1.0f - quality) * (0.5f + mass * 0.2f);
        if (qualityWobble > 0.01f)
        {
            _wristRollVel += MathF.Sin(_gaitPhase * 3.7f + _phaseElapsed * 19.0f) * qualityWobble * 2.5f * dt;
        }

        float gravityTorque = -mass * GravityMs2 * lever * 0.55f * MathF.Cos(_shoulderPitch);
        float rawMuscleTorque = kpShoulder * (targetShoulderPitch - _shoulderPitch) - kdShoulder * _shoulderPitchVel;
        float clampedMuscleTorque = Math.Clamp(rawMuscleTorque, -MaxShoulderMuscleTorqueNm * muscleGain, MaxShoulderMuscleTorqueNm * muscleGain);

        float shoulderPitchAccel = (clampedMuscleTorque + gravityTorque) / inertia;
        _shoulderPitchVel += shoulderPitchAccel * dt;
        _shoulderPitch = Math.Clamp(_shoulderPitch + _shoulderPitchVel * dt, -1.35f, 1.15f);

        float shoulderYawAccel = (72.0f * (targetShoulderYaw - _shoulderYaw) - 11.0f * _shoulderYawVel) / inertia;
        _shoulderYawVel += shoulderYawAccel * dt;
        _shoulderYaw = Math.Clamp(_shoulderYaw + _shoulderYawVel * dt, -0.85f, 0.85f);

        float elbowAccel = (85.0f * (targetElbowFlex - _elbowFlex) - 12.0f * _elbowFlexVel) / (0.18f + mass * 0.09f);
        _elbowFlexVel += elbowAccel * dt;
        _elbowFlex = Math.Clamp(_elbowFlex + _elbowFlexVel * dt, 0.0f, 1.35f);

        float wristInertia = 0.06f + mass * (lever * lever) * 0.35f;
        float wristTorque = (42.0f * quality) * (targetWristPitch - _wristPitch) - (6.8f * MathF.Sqrt(wristInertia)) * _wristPitchVel - shoulderPitchAccel * wristInertia * 0.45f;
        _wristPitchVel += (wristTorque / wristInertia) * dt;
        _wristPitch = Math.Clamp(_wristPitch + _wristPitchVel * dt, -0.75f, 0.75f);

        float wristRollTorque = (38.0f * quality) * (0.0f - _wristRoll) - 6.5f * _wristRollVel;
        _wristRollVel += (wristRollTorque / wristInertia) * dt;
        _wristRoll = Math.Clamp(_wristRoll + _wristRollVel * dt, -0.65f, 0.65f);

        float torsoAccel = (55.0f * (targetTorsoTwist - _torsoTwist) - 9.5f * _torsoTwistVel) / (1.8f + mass * 0.15f);
        _torsoTwistVel += torsoAccel * dt;
        _torsoTwist = Math.Clamp(_torsoTwist + _torsoTwistVel * dt, -0.50f, 0.50f);

        float effectiveArcRadius = 0.58f + lever;
        float angularTipSpeed = MathF.Abs(_shoulderPitchVel) * effectiveArcRadius
                              + MathF.Abs(_wristPitchVel) * (lever * 0.65f)
                              + MathF.Abs(_torsoTwistVel) * 0.38f;

        float forwardSpeedContribution = 0.0f;
        float fwdLenSq = heroForwardXZ.X * heroForwardXZ.X + heroForwardXZ.Z * heroForwardXZ.Z;
        if (fwdLenSq > 1e-4f)
        {
            float invLen = 1.0f / MathF.Sqrt(fwdLenSq);
            forwardSpeedContribution = MathF.Max(0.0f, (heroWorldVelocity.X * heroForwardXZ.X + heroWorldVelocity.Z * heroForwardXZ.Z) * invLen);
        }

        float qualityTransfer = Math.Clamp(0.75f + quality * 0.22f, 0.75f, 1.25f);
        float liveTipVelocityMs = (angularTipSpeed + forwardSpeedContribution) * qualityTransfer;

        const float ContactPlanePitchRad = -0.52f;
        if (_phase == ActiveSwingPhase.Accelerating)
        {
            if (!_contactFiredThisSwing && prevShoulderPitch > ContactPlanePitchRad && _shoulderPitch <= ContactPlanePitchRad)
            {
                _contactFiredThisSwing = true;
                contactJustCrossed = true;
                _lastImpactVelocityMs = MathF.Max(1.5f, liveTipVelocityMs);
                _lastImpactEnergyJoules = 0.5f * MathF.Max(0.65f, mass) * _lastImpactVelocityMs * _lastImpactVelocityMs;
                _phase = ActiveSwingPhase.FollowThrough;
                _phaseElapsed = 0.0f;
            }
            else if (_phaseElapsed > 0.45f)
            {
                if (!_contactFiredThisSwing)
                {
                    _contactFiredThisSwing = true;
                    contactJustCrossed = true;
                    _lastImpactVelocityMs = MathF.Max(1.5f, liveTipVelocityMs);
                    _lastImpactEnergyJoules = 0.5f * MathF.Max(0.65f, mass) * _lastImpactVelocityMs * _lastImpactVelocityMs;
                }
                _phase = ActiveSwingPhase.FollowThrough;
                _phaseElapsed = 0.0f;
            }
        }

        float gravitySagMeters = Math.Clamp(mass * 0.0085f / MathF.Max(0.5f, staminaScale), 0.0f, 0.095f);

        return new ActiveRagdollArmSnapshot
        {
            ShoulderPitchRad = _shoulderPitch,
            ShoulderYawRad = _shoulderYaw,
            ElbowFlexRad = _elbowFlex,
            WristPitchRad = _wristPitch,
            WristRollRad = _wristRoll,
            TorsoTwistRad = _torsoTwist,
            GravitySagMeters = gravitySagMeters,
            LiveTipVelocityMs = liveTipVelocityMs,
            AppliedMuscleTorqueNm = clampedMuscleTorque,
            StaminaFraction = _stamina,
            LocomotionSpeedFactor = _heldItem.ComputeLocomotionSpeedFactor(BodyMassKg),
            LastImpactVelocityMs = _lastImpactVelocityMs,
            LastImpactEnergyJoules = _lastImpactEnergyJoules,
            Phase = _phase,
            ContactJustCrossed = contactJustCrossed
        };
    }

    public float ParryWindowRemainingSec { get; private set; }
    public bool RiposteReady { get; private set; }

    /// <summary>
    /// Raises the active-ragdoll arm into a high-stiffness cross-guard parry stance (0.28s timed deflection window).
    /// </summary>
    public bool BeginParryGuard()
    {
        if (_stamina < 0.06f) return false;
        ParryWindowRemainingSec = 0.28f;
        _shoulderPitch = 0.35f;
        _shoulderYaw = -0.38f;
        _elbowFlex = 0.85f;
        _wristRoll = 0.48f;
        _stamina = MathF.Max(0.0f, _stamina - 0.04f);
        return true;
    }

    /// <summary>
    /// Evaluates whether an incoming strike is parried via timed guard window and momentum conservation.
    /// </summary>
    public bool EvaluateIncomingStrikeParry(float incomingMomentumKgMs, out float staggerDurationSec, out float recoilImpulseRadS)
    {
        float inertia = _heldItem.TotalShoulderInertiaKgM2;
        float guardCapacity = (inertia * _heldItem.QualityFactor * 38.0f) + 8.0f;

        if (ParryWindowRemainingSec > 0.0f && guardCapacity >= incomingMomentumKgMs * 0.45f)
        {
            ParryWindowRemainingSec = 0.0f;
            RiposteReady = true;
            staggerDurationSec = Math.Clamp(1.1f + _heldItem.QualityFactor * 0.35f, 0.9f, 2.2f);
            recoilImpulseRadS = Math.Clamp(incomingMomentumKgMs / MathF.Max(0.35f, inertia) * 0.12f, 0.5f, 4.0f);
            _shoulderPitchVel += recoilImpulseRadS;
            return true;
        }

        staggerDurationSec = 0.0f;
        recoilImpulseRadS = Math.Clamp(incomingMomentumKgMs / MathF.Max(0.35f, inertia) * 0.25f, 0.8f, 6.0f);
        _shoulderPitchVel -= recoilImpulseRadS;
        return false;
    }

    /// <summary>
    /// Channels a high-torque PD-torque finisher strike when RiposteReady or target is staggered.
    /// </summary>
    public bool TriggerFinisherStrike(bool targetStaggered)
    {
        if (!RiposteReady && !targetStaggered) return false;
        RiposteReady = false;
        _phase = ActiveSwingPhase.Accelerating;
        _phaseElapsed = 0.0f;
        _contactFiredThisSwing = false;
        _shoulderPitch = 0.88f;
        _shoulderPitchVel = -12.5f * Math.Clamp(_heldItem.QualityFactor, 0.7f, 1.8f);
        _torsoTwistVel = -5.5f;
        _stamina = MathF.Max(0.0f, _stamina - 0.10f);
        return true;
    }
}
