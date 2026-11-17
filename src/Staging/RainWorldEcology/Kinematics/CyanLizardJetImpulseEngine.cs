using System;
using System.Numerics;

namespace Chimera.Staging.RainWorldEcology.Kinematics;

public enum JetLeapState : byte
{
    Ready = 0,
    Charging = 1,
    Leaping = 2,
    Cooldown = 3
}

/// <summary>
/// 3D Explosive Jet Leap Engine.
/// Direct 3D adaptation of Rain World's Cyan Lizard acrobatic jet-jump mechanics.
/// Evaluates charge anticipation, explosive directional kinetic propulsion, and landing recovery.
/// Zero steady-state heap allocations.
/// </summary>
public sealed class CyanLizardJetImpulseEngine
{
    public const float DefaultLeapSpeed = 14.0f; // m/s
    public const ulong ChargeDurationTicks = 15; // 0.25 seconds @ 60Hz
    public const ulong CooldownDurationTicks = 90; // 1.5 seconds @ 60Hz
    public const float MaxChamberPressure = 2.5f; // MPa

    public JetLeapState State { get; private set; } = JetLeapState.Ready;
    public float LeapSpeed { get; set; } = DefaultLeapSpeed;
    public float ChargeProgress => State == JetLeapState.Charging ? (float)_chargeTimer / ChargeDurationTicks : 0.0f;

    /// <summary>
    /// Continuous pneumatic accumulator chamber pressure in [0.0, 2.5 MPa].
    /// Scales kinetic launch impulse continuously and re-accumulates at +0.035 MPa/tick.
    /// </summary>
    public float ChamberPressure { get; set; } = MaxChamberPressure;

    private Vector3 _leapDirection;
    private ulong _chargeTimer;
    private ulong _flightTimer;
    private ulong _leapStartTick;
    private ulong _cooldownEndTick;

    /// <summary>
    /// Initiates a charged jet leap towards <paramref name="targetPosition"/>.
    /// </summary>
    public bool TryInitiateLeap(Vector3 currentPos, Vector3 targetPosition, ulong currentTick)
    {
        if (State != JetLeapState.Ready || (currentTick < _cooldownEndTick && ChamberPressure < 1.0f)) return false;

        Vector3 diff = targetPosition - currentPos;
        float dist = diff.Length();
        if (dist < 1.0f || dist > 20.0f) return false;

        // Leap arc: add upward lift (+0.35 Y)
        Vector3 arcDir = Vector3.Normalize(diff + new Vector3(0, MathF.Min(5.0f, dist * 0.35f), 0));
        if (float.IsNaN(arcDir.X)) return false;

        _leapDirection = arcDir;
        _chargeTimer = 0;
        State = JetLeapState.Charging;
        return true;
    }

    /// <summary>
    /// Discrete 60Hz micro-tick update.
    /// Returns true on the exact tick the explosive jet impulse is unleashed.
    /// </summary>
    public bool StepJetTick(ulong currentTick, ref Vector3 currentVelocity, bool isGrounded, out Vector3 outImpulse)
    {
        outImpulse = Vector3.Zero;

        switch (State)
        {
            case JetLeapState.Charging:
            {
                _chargeTimer++;
                // Damps velocity while crouching/charging; accumulates continuous pressure
                currentVelocity *= 0.5f;
                ChamberPressure = MathF.Min(MaxChamberPressure, ChamberPressure + (MaxChamberPressure / (float)ChargeDurationTicks));

                if (_chargeTimer >= ChargeDurationTicks)
                {
                    // Unleash explosive kinetic propulsion scaled continuously by chamber pressure!
                    State = JetLeapState.Leaping;
                    _leapStartTick = currentTick;
                    _flightTimer = 0;
                    float pressureRatio = Math.Clamp(ChamberPressure / MaxChamberPressure, 0.2f, 1.0f);
                    outImpulse = _leapDirection * (LeapSpeed * pressureRatio);
                    currentVelocity = outImpulse;
                    // Expends pneumatic pressure
                    ChamberPressure = MathF.Max(0.0f, ChamberPressure - 2.0f);
                    return true;
                }
                break;
            }

            case JetLeapState.Leaping:
            {
                _flightTimer++;
                // In flight: check if landed on surface after initial launch
                if (isGrounded && (currentTick >= _leapStartTick + 10 || _flightTimer >= 5))
                {
                    State = JetLeapState.Cooldown;
                    _cooldownEndTick = currentTick + CooldownDurationTicks;
                }
                break;
            }

            case JetLeapState.Cooldown:
            {
                // Continuous pressure re-accumulation: +0.035 MPa per tick
                ChamberPressure = MathF.Min(MaxChamberPressure, ChamberPressure + 0.035f);
                if (currentTick >= _cooldownEndTick || ChamberPressure >= MaxChamberPressure)
                {
                    State = JetLeapState.Ready;
                }
                break;
            }
        }

        return false;
    }

    public void CancelLeap()
    {
        State = JetLeapState.Ready;
        _chargeTimer = 0;
    }
}
