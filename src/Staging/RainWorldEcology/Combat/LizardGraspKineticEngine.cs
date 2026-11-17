using System;
using System.Numerics;
using Chimera.Core.Voxels;

namespace Chimera.Staging.RainWorldEcology.Combat;

public enum TongueState : byte
{
    Idle = 0,
    Extending = 1,
    Latched = 2,
    Retracting = 3,
    Cooldown = 4
}

/// <summary>
/// 3D Kinetic Lizard Tongue and Jaw Grasp Engine.
/// Direct 3D adaptation of Rain World's White Lizard tongue mechanics and predator jaw snap.
/// Evaluates physical tensile pull forces, kinetic momentum transfer, and 3D voxel obstacle severance.
/// Zero steady-state heap allocations.
/// </summary>
public sealed class LizardGraspKineticEngine
{
    public const float DefaultTongueSpeed = 24.0f; // m/s
    public const float DefaultTensileStrength = 350.0f; // Newtons
    public const float JawContactRadius = 0.8f; // Distance threshold for lethal bite

    public TongueState State { get; private set; } = TongueState.Idle;
    public Vector3 TongueTipPosition { get; private set; }
    public ulong LatchedEntityId { get; private set; }

    public float MaxTongueReach { get; set; } = 6.0f;
    public float TensileStrength { get; set; } = DefaultTensileStrength;
    public float BiteDamageMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Continuous jaw muscle fatigue slider [0.0, 1.0].
    /// Dynamic energy/fatigue curve recovering continuously at 0.015/tick (0.90/s @ 60Hz).
    /// </summary>
    public float MuscleFatigueSlider { get; set; } = 0.0f;

    private Vector3 _shootDirection;
    private float _currentLength;
    private ulong _cooldownEndTick;

    /// <summary>
    /// Attempts to shoot tongue towards target entity.
    /// </summary>
    public bool TryShootTongue(Vector3 mouthPosition, Vector3 targetPosition, ulong targetEntityId, ulong currentTick)
    {
        if (State != TongueState.Idle || (currentTick < _cooldownEndTick && MuscleFatigueSlider > 0.85f)) return false;

        Vector3 diff = targetPosition - mouthPosition;
        float dist = diff.Length();
        if (dist > MaxTongueReach || dist < 0.2f) return false;

        _shootDirection = diff / dist;
        TongueTipPosition = mouthPosition;
        _currentLength = 0.0f;
        LatchedEntityId = targetEntityId;
        State = TongueState.Extending;
        return true;
    }

    /// <summary>
    /// Discrete 60Hz micro-tick update for tongue kinematics.
    /// Evaluates extension, latching, tensile pulling, obstacle severance, and jaw bite contact.
    /// </summary>
    public void StepTongueTick(
        ulong currentTick,
        Vector3 mouthPosition,
        ref Vector3 targetPosition,
        ref Vector3 targetVelocity,
        float targetMass,
        IVoxelVolume? volume,
        out bool outBiteContact,
        out float outBiteDamage)
    {
        outBiteContact = false;
        outBiteDamage = 0.0f;
        float dt = 1.0f / 60.0f;

        // Continuous muscle fatigue recovery
        MuscleFatigueSlider = MathF.Max(0.0f, MuscleFatigueSlider - 0.015f);

        switch (State)
        {
            case TongueState.Extending:
            {
                _currentLength += DefaultTongueSpeed * dt;
                TongueTipPosition = mouthPosition + (_shootDirection * _currentLength);

                // Check if tongue hit a solid voxel obstruction
                if (volume != null)
                {
                    int bx = (int)MathF.Floor(TongueTipPosition.X);
                    int by = (int)MathF.Floor(TongueTipPosition.Y);
                    int bz = (int)MathF.Floor(TongueTipPosition.Z);
                    if (volume.GetVoxel(bx, by, bz).IsSolid)
                    {
                        // Severed on wall; retract
                        State = TongueState.Retracting;
                        break;
                    }
                }

                // Check hit target
                float distToTarget = Vector3.Distance(TongueTipPosition, targetPosition);
                if (distToTarget <= 0.6f)
                {
                    State = TongueState.Latched;
                    TongueTipPosition = targetPosition;
                }
                else if (_currentLength >= MaxTongueReach)
                {
                    State = TongueState.Retracting;
                }
                break;
            }

            case TongueState.Latched:
            {
                TongueTipPosition = targetPosition;
                Vector3 pullVector = mouthPosition - targetPosition;
                float distToMouth = pullVector.Length();

                if (distToMouth <= JawContactRadius)
                {
                    // Target reeled into jaws -> Apply lethal bite attenuated by muscle fatigue
                    outBiteContact = true;
                    MuscleFatigueSlider = Math.Clamp(MuscleFatigueSlider + 0.65f, 0.0f, 1.0f);
                    float fatigueAtten = MathF.Max(0.15f, 1.0f - MuscleFatigueSlider);
                    outBiteDamage = 0.40f * BiteDamageMultiplier * fatigueAtten;
                    State = TongueState.Cooldown;
                    _cooldownEndTick = currentTick + 120; // 2 second window
                    break;
                }

                // Apply tensile pull force to victim with kinetic drag damping
                Vector3 pullDir = distToMouth > 1e-4f ? pullVector / distToMouth : Vector3.Zero;
                float accel = (TensileStrength / MathF.Max(0.5f, targetMass)) * dt;
                targetVelocity = (targetVelocity + pullDir * accel) * 0.85f;
                targetPosition += targetVelocity * dt;

                // Sever tongue if distance exceeds reach * 1.3 (pulled away by external forces)
                if (distToMouth > MaxTongueReach * 1.3f)
                {
                    State = TongueState.Retracting;
                }
                break;
            }

            case TongueState.Retracting:
            {
                _currentLength = MathF.Max(0.0f, _currentLength - (DefaultTongueSpeed * 1.5f * dt));
                TongueTipPosition = mouthPosition + (_shootDirection * _currentLength);

                if (_currentLength <= 0.1f)
                {
                    State = TongueState.Cooldown;
                    _cooldownEndTick = currentTick + 60; // 1 second cooldown
                }
                break;
            }

            case TongueState.Cooldown:
            {
                if (currentTick >= _cooldownEndTick || MuscleFatigueSlider <= 0.05f)
                {
                    State = TongueState.Idle;
                    LatchedEntityId = 0;
                }
                break;
            }
        }
    }

    public void ReleaseGrasp(ulong currentTick)
    {
        MuscleFatigueSlider = Math.Clamp(MuscleFatigueSlider + 0.35f, 0.0f, 1.0f);
        State = TongueState.Cooldown;
        LatchedEntityId = 0;
        _cooldownEndTick = currentTick + 60;
    }
}
