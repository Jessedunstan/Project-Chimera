namespace Chimera.Core.Simulation;

using System;
using System.Numerics;
using Chimera.Core.Contracts;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

/// <summary>
/// Latent Action State representing continuous kinematic and physical contact tensors
/// derived from Native LAM / PAWlicy architectures.
/// Operates 100% on unmanaged memory structures with zero heap allocation.
/// </summary>
public struct LatentActionState
{
    public Vector3 Position;
    public Vector3 Velocity;
    public float Mass;
    public float StrideFrequency;
    public float GroundContactYield;
    public float LatentPhase;
    public ulong TickCount;
    public float CumulativeEntropy;
    public uint CollisionEvents;
}

/// <summary>
/// Autonomous Sim-Layer Bot Harness.
/// Executes continuous latent locomotion loops directly on Chimera.Core unmanaged state.
/// Incorporates Anti-Cheat, Anti-Sandbagging, and Behavioral Entropy Gates.
/// </summary>
public sealed class LatentBotHarness : ISimulationTickable, ISliderModifiable
{
    private LatentActionState _state;
    private KinematicBodyState _body;
    private readonly float _baseMass;
    private Vector3 _lastPosition;
    private ulong _stationaryTicks;
    private BotMultiHorizonRingBuffer _horizons;
    private BotReflectionTrigger _lastReflectionTrigger;

    public BotReflectionTrigger LastReflectionTrigger => _lastReflectionTrigger;

    public void GetHorizons(
        out BotHorizonSnapshot now,
        out BotHorizonSnapshot sec1Ago,
        out BotHorizonSnapshot min1Ago,
        out BotHorizonSnapshot hour1Ago) =>
        _horizons.GetHorizons(out now, out sec1Ago, out min1Ago, out hour1Ago);

    // Hard Anti-Cheat & Anti-Sandbagging thresholds
    private const float MinimumMovementPerTick = 0.0001f;
    private const ulong MaxStationarySandbagLimit = 300; // 5 seconds of total inaction fails the audit

    public LatentActionState State => _state;

    public LatentBotHarness(Vector3 startPosition, float mass = 75.0f, float strideFrequency = 2.0f)
    {
        _baseMass = MathF.Max(1.0f, mass);
        _state = new LatentActionState
        {
            Position = startPosition,
            Velocity = Vector3.Zero,
            Mass = _baseMass,
            StrideFrequency = strideFrequency,
            GroundContactYield = 1.0f,
            LatentPhase = 0.0f,
            TickCount = 0,
            CumulativeEntropy = 0.0f,
            CollisionEvents = 0
        };
        _lastPosition = startPosition;
        _stationaryTicks = 0;
        _body = new KinematicBodyState(feetPosition: startPosition, halfExtents: new Vector3(0.32f, 0.88f, 0.32f));
    }

    public void StepMicroTick(ulong microTickIndex)
    {
        _state.TickCount = microTickIndex;
        const float fixedDeltaSeconds = 1.0f / 60.0f; // Bit-identical 60Hz micro-tick

        // Advance continuous latent locomotion phase
        _state.LatentPhase = (_state.LatentPhase + _state.StrideFrequency * fixedDeltaSeconds) % (2.0f * MathF.PI);

        // Continuous sinusoidal gait impulse modulated by ground compliance yield
        float strideImpulse = MathF.Sin(_state.LatentPhase) * (1.0f / MathF.Max(0.1f, _state.GroundContactYield));
        
        // Kinematic integration step: forward traversal drive modulated by StrideFrequency
        Vector3 forwardDrive = _state.StrideFrequency > 0.05f 
            ? new Vector3(MathF.Cos(_state.LatentPhase * 0.5f) * 2.0f, 0, (strideImpulse + 2.5f) * 3.0f)
            : Vector3.Zero;
        _state.Velocity = (_state.Velocity * 0.85f) + (forwardDrive * (50.0f / _state.Mass) * fixedDeltaSeconds);
        _state.Position += _state.Velocity * fixedDeltaSeconds;

        // Compute step delta and verify against sandbagging
        float stepDist = Vector3.Distance(_state.Position, _lastPosition);
        if (stepDist < MinimumMovementPerTick)
        {
            _stationaryTicks++;
        }
        else
        {
            _stationaryTicks = 0;
            _state.CumulativeEntropy += stepDist;
        }

        _lastPosition = _state.Position;

        float speedNorm = Math.Clamp(_state.Velocity.Length() / 6.0f, 0.0f, 1.0f);
        var sliders = new BotSomaticSliders
        {
            Flow = _stationaryTicks > 30 ? -0.7f : Math.Clamp(speedNorm * 2.0f - 1.0f, -1.0f, 1.0f),
            Safety = _body.InFluid ? -0.5f : 0.8f,
            Novelty = 0.3f,
            Energy = 0.7f,
            Openness = (_body.HitWallX || _body.HitWallZ) ? -0.4f : 0.6f
        };
        var hSnap = new BotHorizonSnapshot
        {
            TickIndex = microTickIndex,
            Position = _state.Position,
            Discomfort = sliders.ComputeDiscomfort(),
            Flow = sliders.Flow,
            Safety = sliders.Safety,
            Novelty = sliders.Novelty,
            Energy = sliders.Energy,
            Openness = sliders.Openness,
            MaterialUnderFeet = 0,
            ActiveGoalId = (byte)(_state.StrideFrequency > 0.05f ? 1 : 0)
        };
        _horizons.RecordTick(in hSnap, out _lastReflectionTrigger);
    }

    /// <summary>
    /// Authoritative real-world 60Hz terrain traversal step bound directly to <see cref="IVoxelVolume"/>
    /// via swept <see cref="AabbVoxelCollider.Step"/> (Law VIII &amp; Universal Kinematic Embodiment).
    /// Zero steady-state heap allocations.
    /// </summary>
    public void StepMicroTick(ulong microTickIndex, IVoxelVolume world)
    {
        ArgumentNullException.ThrowIfNull(world);

        _state.TickCount = microTickIndex;
        const float fixedDeltaSeconds = 1.0f / 60.0f;

        _state.LatentPhase = (_state.LatentPhase + _state.StrideFrequency * fixedDeltaSeconds) % (2.0f * MathF.PI);
        float strideImpulse = MathF.Sin(_state.LatentPhase) * (1.0f / MathF.Max(0.1f, _state.GroundContactYield));

        Vector2 moveDir = _state.StrideFrequency > 0.05f
            ? Vector2.Normalize(new Vector2(MathF.Cos(_state.LatentPhase * 0.5f) * 0.65f, 1.0f + strideImpulse * 0.25f))
            : Vector2.Zero;

        float massScale = Math.Clamp(75.0f / MathF.Max(1.0f, _state.Mass), 0.25f, 2.0f);
        float speed = _state.StrideFrequency > 0.05f ? Math.Clamp(2.2f * _state.StrideFrequency * massScale, 1.0f, 7.0f) : 0.0f;

        bool hitWall = _body.HitWallX || _body.HitWallZ;
        bool wantJump = _state.StrideFrequency > 0.05f && ((hitWall && _body.IsGrounded) || _body.InFluid);

        var input = new KinematicInput(moveDirection: moveDir, jump: wantJump, dive: false, moveSpeed: speed);
        AabbVoxelCollider.Step(world, ref _body, in input);

        if (_body.HitWallX || _body.HitWallZ)
        {
            RegisterCollisionImpulse(1.1f);
        }

        _state.Position = _body.Position;
        _state.Velocity = _body.Velocity;

        float stepDist = Vector3.Distance(_state.Position, _lastPosition);
        if (stepDist < MinimumMovementPerTick)
        {
            _stationaryTicks++;
        }
        else
        {
            _stationaryTicks = 0;
            _state.CumulativeEntropy += stepDist;
        }

        _lastPosition = _state.Position;

        float speedNorm = Math.Clamp(_state.Velocity.Length() / 6.0f, 0.0f, 1.0f);
        var sliders = new BotSomaticSliders
        {
            Flow = _stationaryTicks > 30 ? -0.7f : Math.Clamp(speedNorm * 2.0f - 1.0f, -1.0f, 1.0f),
            Safety = _body.InFluid ? -0.5f : 0.8f,
            Novelty = 0.3f,
            Energy = 0.7f,
            Openness = (_body.HitWallX || _body.HitWallZ) ? -0.4f : 0.6f
        };
        var hSnap = new BotHorizonSnapshot
        {
            TickIndex = microTickIndex,
            Position = _state.Position,
            Discomfort = sliders.ComputeDiscomfort(),
            Flow = sliders.Flow,
            Safety = sliders.Safety,
            Novelty = sliders.Novelty,
            Energy = sliders.Energy,
            Openness = sliders.Openness,
            MaterialUnderFeet = (ushort)world.GetVoxel(
                (int)MathF.Floor(_state.Position.X),
                (int)MathF.Floor(_state.Position.Y - 0.1f),
                (int)MathF.Floor(_state.Position.Z)).Material,
            ActiveGoalId = (byte)(_state.StrideFrequency > 0.05f ? 1 : 0)
        };
        _horizons.RecordTick(in hSnap, out _lastReflectionTrigger);
    }

    public void StepSimulationTick(ulong simulationTickIndex)
    {
        // 1 Hz sanity assertions and recovery bounds
        if (_state.Mass < 1.0f) _state.Mass = _baseMass;
    }

    public void StepMacroTick(ulong macroTickIndex)
    {
        // Low-frequency lifecycle updates
    }

    /// <summary>
    /// Anti-Sandbagging Behavioral Verification Gate.
    /// Fails if the bot stood still to fake zero crashes / zero errors.
    /// </summary>
    public bool VerifyActiveWorkEntropy(out string failureReason)
    {
        if (_stationaryTicks > MaxStationarySandbagLimit)
        {
            failureReason = $"Sandbagging Detected: Bot remained stationary for {_stationaryTicks} ticks.";
            return false;
        }

        if (_state.CumulativeEntropy < 0.5f && _state.TickCount > 60)
        {
            failureReason = $"Zero-Work Trap: Bot produced insufficient spatial entropy ({_state.CumulativeEntropy:F4}m over {_state.TickCount} ticks).";
            return false;
        }

        failureReason = "Entropy Validated";
        return true;
    }

    public void RegisterCollisionImpulse(float impulseMagnitude)
    {
        _state.CollisionEvents++;
        _state.CumulativeEntropy += MathF.Abs(impulseMagnitude) * 0.1f;
    }

    public float GetSliderValue(SliderId sliderId)
    {
        return sliderId switch
        {
            SliderId.LocomotionMass => _state.Mass,
            SliderId.LocomotionStrideFrequency => _state.StrideFrequency,
            SliderId.LocomotionGroundContactYield => _state.GroundContactYield,
            SliderId.LocomotionLatentPhase => _state.LatentPhase,
            _ => 0.0f
        };
    }

    public void SetSliderValue(SliderId sliderId, float value)
    {
        switch (sliderId)
        {
            case SliderId.LocomotionMass:
                _state.Mass = MathF.Max(1.0f, value);
                break;
            case SliderId.LocomotionStrideFrequency:
                _state.StrideFrequency = Math.Clamp(value, 0.1f, 10.0f);
                break;
            case SliderId.LocomotionGroundContactYield:
                _state.GroundContactYield = Math.Clamp(value, 0.01f, 5.0f);
                break;
            case SliderId.LocomotionLatentPhase:
                _state.LatentPhase = value % (2.0f * MathF.PI);
                break;
        }
    }
}
