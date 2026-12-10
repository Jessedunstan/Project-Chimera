using System;
using System.Numerics;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.MathEngine;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Staging.RainWorldEcology.Hazards;

namespace Chimera.Staging.RainWorldEcology.Behavior;

/// <summary>The part of a den trip that a creature is in.</summary>
public enum DenTripPhase : byte
{
    /// <summary>No hazard: the normal behaviour of the creature controls it.</summary>
    Roaming = 0,
    /// <summary>The hazard is dangerous: the creature moves to its den.</summary>
    ToDen = 1,
    /// <summary>The creature is at its den and stays there until the hazard ends.</summary>
    AtDen = 2,
    /// <summary>The hazard ended: the creature walks back to its home position.</summary>
    ReturningHome = 3
}

/// <summary>Den trip parameters from the slider bank.</summary>
public readonly struct CavernDenSettings
{
    /// <summary>The walk speed of the creature (m/s). The evacuation sprint multiplies it.</summary>
    public float MoveSpeedMs { get; }
    /// <summary>The horizontal distance (m) at which the creature is at the den or at home.</summary>
    public float ArrivalRadiusM { get; }
    /// <summary>The lowest hazard urgency (0 to 1) during a dangerous phase.</summary>
    public float MinimumUrgency { get; }
    /// <summary>The number of ticks between two path plans.</summary>
    public int RepathTicks { get; }
    /// <summary>The most ticks of the walk home. After that the creature stops the trip and its present place is its home.</summary>
    public int HomeReturnTimeoutTicks { get; }

    public CavernDenSettings(float moveSpeedMs, float arrivalRadiusM, float minimumUrgency, int repathTicks, int homeReturnTimeoutTicks = 1800)
    {
        MoveSpeedMs = moveSpeedMs;
        ArrivalRadiusM = arrivalRadiusM;
        MinimumUrgency = minimumUrgency;
        RepathTicks = Math.Max(1, repathTicks);
        HomeReturnTimeoutTicks = Math.Max(1, homeReturnTimeoutTicks);
    }

    public static CavernDenSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new CavernDenSettings(
            bank.GetSliderValue(SliderId.EcologyDenMoveSpeed),
            bank.GetSliderValue(SliderId.EcologyDenArrivalRadius),
            bank.GetSliderValue(SliderId.EcologyDenMinimumUrgency),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyDenRepathTicks)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyHomeReturnTimeoutTicks)));
    }
}

/// <summary>
/// The den trip of one creature during the rain hazard cycle of the game.
/// When <see cref="EnvironmentalHazardCycle"/> is dangerous, the creature moves to its den with the
/// evacuation kinematics of <see cref="AntiDenDisasterBehavior"/>. It stays at the den until the hazard ends.
/// Then it walks back to its home position. Each step is one 60 Hz tick and does not allocate.
/// </summary>
public sealed class CavernDenTrip
{
    private readonly ZeroAllocPathfinderSteering _steering = new();
    private bool _pathRequested;
    private ulong _lastPathRequestTick;

    /// <summary>True when the creature follows a voxel path now.</summary>
    public bool HasPath => _steering.HasActivePath;
    private RealizedBehaviorState _behavior = RealizedBehaviorState.Idle;
    private Vector3 _velocity;

    public CavernDenTrip(Vector3 homePosition, Vector3 denPosition)
    {
        HomePosition = homePosition;
        DenPosition = denPosition;
        HasDen = true;
    }

    /// <summary>A trip with no den yet: give the den with <see cref="AssignDen"/> when the hazard starts.</summary>
    public CavernDenTrip(Vector3 homePosition)
    {
        HomePosition = homePosition;
    }

    /// <summary>True when the trip has a den. A trip with no den does not control the creature.</summary>
    public bool HasDen { get; private set; }

    /// <summary>Sets the den of the trip (for example the result of a den search at the start of a hazard).</summary>
    public void AssignDen(Vector3 denPosition)
    {
        DenPosition = denPosition;
        HasDen = true;
        _steering.CancelPath(); _pathRequested = false;
    }

    /// <summary>
    /// The stand point of a den given as a block corner (the convention of <c>ShelterDen.Position</c>: integer X and Z):
    /// the centre of the cell whose corner it is. A trip to the corner itself ends with the body on the cell edge, and
    /// it can rest on the furniture beside the den with air under its centre.
    /// </summary>
    public static Vector3 CellCentreOf(Vector3 denCorner) => new(MathF.Floor(denCorner.X) + 0.5f, denCorner.Y, MathF.Floor(denCorner.Z) + 0.5f);

    /// <summary>Removes the den (for example before a new den search). A trip with no den does not go to a den.</summary>
    public void ClearDen()
    {
        HasDen = false;
        _steering.CancelPath(); _pathRequested = false;
    }

    public Vector3 HomePosition { get; private set; }
    private int _returnTicks;
    public Vector3 DenPosition { get; private set; }
    public DenTripPhase Phase { get; private set; } = DenTripPhase.Roaming;
    public RealizedBehaviorState Behavior => _behavior;

    /// <summary>The velocity (m/s) that the trip wants for this tick. Y above zero asks for a jump.</summary>
    public Vector3 DesiredVelocity => _velocity;

    /// <summary>The collider input for <see cref="DesiredVelocity"/>: unit direction, speed, and a jump when Y asks for a climb.</summary>
    public KinematicInput ToKinematicInput()
    {
        var horizontal = new Vector2(_velocity.X, _velocity.Z);
        float speed = horizontal.Length();
        Vector2 direction = speed > 1e-4f ? horizontal / speed : Vector2.Zero;
        return new KinematicInput(direction, jump: _velocity.Y > 1.0f, moveSpeed: speed, gravity: KinematicInput.DefaultGravity);
    }

    /// <summary>The hazard urgency of the last tick (0 = safe).</summary>
    public float LastHazardUrgency { get; private set; }

    /// <summary>True when the den trip controls the movement of the creature.</summary>
    public bool OwnsMovement => Phase != DenTripPhase.Roaming;

    /// <summary>True when the hazard cycle tells creatures to go to a den (the same rule as the shelter evacuation).</summary>
    public static bool IsHazardDangerous(EnvironmentalHazardCycle cycle)
    {
        ArgumentNullException.ThrowIfNull(cycle);
        return EcologyRealizer.IsShelterSeekingPhase(cycle);
    }

    /// <summary>
    /// The hazard sensor state for a creature at <paramref name="position"/> that moves in <paramref name="escapeDirection"/>.
    /// The creature is in the safe zone when it is at the den.
    /// </summary>
    public static CreatureHazardSensorState BuildSensor(
        EnvironmentalHazardCycle cycle,
        Vector3 position,
        Vector3 denPosition,
        Vector3 escapeDirection,
        in CavernDenSettings settings)
    {
        if (!IsHazardDangerous(cycle)) return CreatureHazardSensorState.Safe;

        var sensor = new CreatureHazardSensorState
        {
            DetectedHazard = EmergentDisasterType.FlashFlood,
            HazardUrgency = Math.Clamp(MathF.Max(cycle.TremorIntensity, settings.MinimumUrgency), 0.0f, 1.0f),
            LocalWaterDepth = cycle.FloodLevelMeters,
            OverheadOverhangDistance = -1.0f,
            EscapeDirection = escapeDirection
        };
        if (IsAt(position, denPosition, settings.ArrivalRadiusM))
        {
            sensor.IsInSafeZone = true;
            sensor.EscapeDirection = Vector3.Zero;
        }
        sensor.RequiresClimb = !sensor.IsInSafeZone && escapeDirection.Y > 0.5f;
        return sensor;
    }

    /// <summary>
    /// Steps the den trip by one tick. Returns true when the den trip controls the creature in this tick.
    /// Read the movement from <see cref="DesiredVelocity"/>.
    /// </summary>
    public bool Step(
        ulong microTickIndex,
        EnvironmentalHazardCycle cycle,
        Vector3 position,
        in CavernDenSettings settings,
        IVoxelVolume? volume = null,
        VoxelPathfinder? pathfinder = null)
    {
        bool dangerous = IsHazardDangerous(cycle) && HasDen;
        DenTripPhase previous = Phase;

        if (dangerous && (Phase == DenTripPhase.Roaming || Phase == DenTripPhase.ReturningHome))
        {
            Phase = DenTripPhase.ToDen;
        }
        else if (!dangerous && (Phase == DenTripPhase.ToDen || Phase == DenTripPhase.AtDen))
        {
            Phase = DenTripPhase.ReturningHome;
        }

        if (Phase != previous) { _steering.CancelPath(); _pathRequested = false; }

        switch (Phase)
        {
            case DenTripPhase.ToDen:
            case DenTripPhase.AtDen:
            {
                Vector3 direction = SteerTowards(microTickIndex, position, DenPosition, in settings, volume, pathfinder);
                var sensor = BuildSensor(cycle, position, DenPosition, direction, in settings);
                LastHazardUrgency = sensor.HazardUrgency;
                AntiDenDisasterBehavior.StepEvacuationKinematics(in sensor, ref _velocity, ref _behavior, settings.MoveSpeedMs);
                if (sensor.IsInSafeZone)
                {
                    Phase = DenTripPhase.AtDen;
                    _behavior = RealizedBehaviorState.InShelter;
                }
                else
                {
                    Phase = DenTripPhase.ToDen;
                }
                return true;
            }
            case DenTripPhase.ReturningHome:
            {
                LastHazardUrgency = 0.0f;
                if (Phase != previous) _returnTicks = 0;
                bool timedOut = ++_returnTicks > settings.HomeReturnTimeoutTicks;
                if (timedOut && IsSafeHome(volume, position)) HomePosition = position; // home cannot be reached: this place is the new home if a creature can live there
                if (timedOut || IsAt(position, HomePosition, settings.ArrivalRadiusM))
                {
                    Phase = DenTripPhase.Roaming;
                    _behavior = RealizedBehaviorState.Idle;
                    _velocity = Vector3.Zero;
                    _steering.CancelPath(); _pathRequested = false;
                    return false;
                }
                Vector3 direction = SteerTowards(microTickIndex, position, HomePosition, in settings, volume, pathfinder);
                _behavior = RealizedBehaviorState.Idle; // the state enum has no walk state; Idle is the normal state
                _velocity = new Vector3(direction.X * settings.MoveSpeedMs, direction.Y > 0.5f ? AntiDenDisasterBehavior.JumpClimbImpulse : 0.0f, direction.Z * settings.MoveSpeedMs);
                return true;
            }
            default:
                LastHazardUrgency = 0.0f;
                _velocity = Vector3.Zero;
                return false;
        }
    }

    /// <summary>
    /// The unit direction to <paramref name="target"/>. It follows the voxel path when a pathfinder is given;
    /// else it is the straight horizontal line. Y is 1 when the next step is more than one block higher.
    /// </summary>
    private Vector3 SteerTowards(
        ulong microTickIndex,
        Vector3 position,
        Vector3 target,
        in CavernDenSettings settings,
        IVoxelVolume? volume,
        VoxelPathfinder? pathfinder)
    {
        Vector3 toward = target - position;
        if (volume != null && pathfinder != null)
        {
            // Keep a found path to its end. A new search from a point between two blocks can fail, and a failed
            // search drops the path: the creature then walks a straight line into the wall. After a failure,
            // try again only after RepathTicks.
            if (!_steering.HasActivePath && (!_pathRequested || microTickIndex - _lastPathRequestTick >= (ulong)settings.RepathTicks))
            {
                _pathRequested = true;
                _lastPathRequestTick = microTickIndex;
                _steering.RequestPath(pathfinder, volume, position, target, microTickIndex, VoxelPathfinder.DefaultMaxSteps); // the same search size as the den search
            }
            Vector3 steer = _steering.StepSteering(position, 1.0f);
            if (steer.X != 0.0f || steer.Z != 0.0f) toward = steer;
        }

        float horizontalLength = MathF.Sqrt((toward.X * toward.X) + (toward.Z * toward.Z));
        if (horizontalLength < 1e-4f) return Vector3.Zero;
        // The path step is higher than the feet (the steer Y is 1 from 0.25 m up), or the straight line goes 1 m up or more.
        // A creature that floats in water is not grounded, so the auto step-up of the collider cannot lift it onto the bank:
        // it must climb (swim up) to the next block.
        float climb = toward.Y >= 1.0f ? 1.0f : 0.0f;
        return new Vector3(toward.X / horizontalLength, climb, toward.Z / horizontalLength);
    }

    /// <summary>True when the creature stands on solid ground here with no fluid at its feet or body (not water, not air).</summary>
    private static bool IsSafeHome(IVoxelVolume? volume, Vector3 position)
    {
        if (volume == null) return false;
        Vector3 foot = ZeroAllocPathfinderSteering.ResolveFootBlock(volume, position);
        int x = (int)foot.X, y = (int)foot.Y, z = (int)foot.Z;
        if (MathF.Abs(position.Y - (y + 1)) > 1.0f) return false; // the ground is not under the feet: the creature is in the air
        return VoxelPathfinder.IsValidStandPosition(volume, x, y, z)
            && volume.GetVoxel(x, y, z).IsSolid
            && !volume.GetVoxel(x, y, z).IsFluid
            && !volume.GetVoxel(x, y + 1, z).IsFluid
            && !volume.GetVoxel(x, y + 2, z).IsFluid;
    }

    private static bool IsAt(Vector3 position, Vector3 target, float radius)
    {
        float dx = target.X - position.X;
        float dz = target.Z - position.Z;
        return (dx * dx) + (dz * dz) <= radius * radius && MathF.Abs(target.Y - position.Y) <= 2.0f; // 2 m: the height of one storey of voxels
    }
}
