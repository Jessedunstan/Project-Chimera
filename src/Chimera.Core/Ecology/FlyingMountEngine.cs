using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology;

public enum FlyingMountKind : byte
{
    NomadSkyRay = 0,
    CavernWyvern = 1,
    ThermalGlider = 2
}

public enum FlyingMountSteeringMode : byte
{
    AutonomousNomad = 0,
    Waypoint = 1,
    PlayerInput = 2
}

/// <summary>
/// Deterministic convective thermal updraft column with radial bell falloff and gentle helical swirl.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ThermalUpdraftColumn
{
    public Vector2 CenterXZ;
    public float RadiusMeters;
    public float BaseY;
    public float CeilingY;
    public float PeakUpdraftMs;
    public float SwirlRadPerSec;
    public float PhaseOffset;
}

/// <summary>
/// Real-time steering input for a mounted flying creature.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FlyingMountInput
{
    public float SteerYaw;    // -1 (left) .. +1 (right)
    public float Pitch;       // -1 (dive) .. +1 (climb)
    public byte Flap;         // 1 = active wingbeat thrust & climb
    public byte FoldWings;    // 1 = tuck wings for fast dive
    public byte Boost;        // 1 = high-cadence sprint wingbeats
}

/// <summary>
/// Unmanaged state of a single flying nomad mount (0-byte steady-state GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FlyingMountState
{
    public uint MountId;
    public FlyingMountKind Kind;
    public FlyingMountSteeringMode SteeringMode;
    public byte HasRider;
    public byte HasWaypoint;
    public byte IsGrounded;
    public uint RiderEntityId;
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 WaypointTarget;
    public float HeadingRad;
    public float PitchRad;
    public float BankRad;
    public float WingPhaseRad;
    public float WingbeatFrequencyHz;
    public float WingAreaM2;
    public float WingspanMeters;
    public float BodyMassKg;
    public float RiderMassKg;
    public float MaxLiftCoefficient;
    public float LiftToDragRatio;
    public float Stamina01;
    public float LocalUpdraftMs;
    public float LiftForceN;
    public float DragForceN;

    public readonly float TotalMassKg => BodyMassKg + (HasRider != 0 ? RiderMassKg : 0f);
    public readonly float AirspeedMs => Velocity.Length();
}

/// <summary>
/// Pure C# Nomad &amp; Flying Mount Flight Physics Engine.
/// <para>
/// Models aerodynamic wingbeat lift, induced/parasitic drag, coordinated turn banking, convective
/// <see cref="ThermalUpdraftColumn"/> soaring (coupled with terrain slope &amp; weather wind),
/// rider mount/dismount with mass penalty, and waypoint / player input steering.
/// Deterministic 60 Hz ticks; zero <c>System.Random</c>; zero <c>Godot.*</c>; zero steady-state GC.
/// </para>
/// </summary>
public sealed class FlyingMountEngine
{
    public const int MaxMounts = 16;
    public const int MaxThermals = 12;
    private const float FixedDt = SimulationConstants.FixedMicroDeltaTime;

    private readonly FlyingMountState[] _mounts = new FlyingMountState[MaxMounts];
    private readonly FlyingMountInput[] _inputs = new FlyingMountInput[MaxMounts];
    private readonly ThermalUpdraftColumn[] _thermals = new ThermalUpdraftColumn[MaxThermals];
    private readonly float _gravityMs2;
    private readonly float _wingFlapLiftMultiplier;
    private Chimera.Core.MathEngine.DeterministicPrng _prng;
    private int _mountCount;
    private int _thermalCount;

    public int MountCount => _mountCount;
    public int ThermalCount => _thermalCount;
    public ReadOnlySpan<FlyingMountState> Mounts => _mounts.AsSpan(0, _mountCount);
    public ReadOnlySpan<ThermalUpdraftColumn> Thermals => _thermals.AsSpan(0, _thermalCount);

    public FlyingMountEngine(ulong seed, Vector3 centerAnchorWorld, ContinuousParameterBank? sliderBank = null)
    {
        var bank = sliderBank ?? new ContinuousParameterBank();
        _gravityMs2 = MathF.Max(1.0f, bank.GetSliderValue(SliderId.MobilePlatformGravity));
        _wingFlapLiftMultiplier = Math.Clamp(bank.GetSliderValue(SliderId.EcologyVultureWingFlapLift), 0.5f, 3.0f);
        _prng = new Chimera.Core.MathEngine.DeterministicPrng(seed ^ 0x464C594D4F554E54UL);

        SeedThermalColumns(centerAnchorWorld);
    }

    /// <summary>Spawns a flying mount at <paramref name="startPos"/> and returns its index, or -1 if full.</summary>
    public int SpawnMount(FlyingMountKind kind, Vector3 startPos, float headingRad = 0f)
    {
        if (_mountCount >= MaxMounts)
        {
            return -1;
        }

        int idx = _mountCount++;
        (float mass, float area, float span, float clMax, float ld, float freq) = kind switch
        {
            FlyingMountKind.CavernWyvern => (280f, 14.5f, 7.6f, 1.65f, 11.5f, 2.4f),
            FlyingMountKind.ThermalGlider => (95f, 11.0f, 6.4f, 1.50f, 16.0f, 1.9f),
            _ => (145f, 12.8f, 6.8f, 1.55f, 13.5f, 2.2f)
        };

        float cruiseSpeed = MathF.Sqrt((2.0f * mass * _gravityMs2) / (AtmosphericWeatherEngine.AirDensityKgM3 * area * 0.75f));
        _mounts[idx] = new FlyingMountState
        {
            MountId = (uint)(idx + 1),
            Kind = kind,
            SteeringMode = FlyingMountSteeringMode.AutonomousNomad,
            Position = startPos,
            Velocity = new Vector3(MathF.Sin(headingRad) * cruiseSpeed, 0f, MathF.Cos(headingRad) * cruiseSpeed),
            WaypointTarget = startPos,
            HeadingRad = WrapAngle(headingRad),
            WingPhaseRad = idx * 1.37f,
            WingbeatFrequencyHz = freq,
            WingAreaM2 = area,
            WingspanMeters = span,
            BodyMassKg = mass,
            MaxLiftCoefficient = clMax,
            LiftToDragRatio = ld,
            Stamina01 = 1.0f
        };
        _inputs[idx] = default;
        return idx;
    }

    /// <summary>Mounts a rider onto the specified flying mount, shifting steering authority and payload mass.</summary>
    public bool TryMountRider(int mountIndex, uint riderEntityId, float riderMassKg = 78.0f)
    {
        if ((uint)mountIndex >= (uint)_mountCount) return false;
        ref FlyingMountState m = ref _mounts[mountIndex];
        if (m.HasRider != 0 && m.RiderEntityId != riderEntityId)
        {
            return false;
        }

        m.HasRider = 1;
        m.RiderEntityId = riderEntityId;
        m.RiderMassKg = Math.Clamp(riderMassKg, 20f, 400f);
        m.SteeringMode = FlyingMountSteeringMode.PlayerInput;
        return true;
    }

    /// <summary>Dismounts the active rider and returns a safe world-space dismount offset.</summary>
    public bool TryDismountRider(int mountIndex, out Vector3 dismountWorldPos)
    {
        if ((uint)mountIndex >= (uint)_mountCount || _mounts[mountIndex].HasRider == 0)
        {
            dismountWorldPos = Vector3.Zero;
            return false;
        }

        ref FlyingMountState m = ref _mounts[mountIndex];
        dismountWorldPos = GetRiderSeatWorldPosition(mountIndex) + new Vector3(0f, 0.45f, 0f);
        m.HasRider = 0;
        m.RiderEntityId = 0;
        m.RiderMassKg = 0f;
        m.SteeringMode = m.HasWaypoint != 0 ? FlyingMountSteeringMode.Waypoint : FlyingMountSteeringMode.AutonomousNomad;
        _inputs[mountIndex] = default;
        return true;
    }

    /// <summary>Returns the world-space dorsal saddle position accounting for heading, pitch, and wing bob.</summary>
    public Vector3 GetRiderSeatWorldPosition(int mountIndex)
    {
        if ((uint)mountIndex >= (uint)_mountCount) return Vector3.Zero;
        ref readonly FlyingMountState m = ref _mounts[mountIndex];
        float seatUp = m.Kind == FlyingMountKind.CavernWyvern ? 0.85f : 0.55f;
        float bob = MathF.Sin(m.WingPhaseRad) * 0.08f;
        Quaternion q = Quaternion.CreateFromYawPitchRoll(m.HeadingRad, m.PitchRad, m.BankRad);
        return m.Position + Vector3.Transform(new Vector3(0f, seatUp + bob, 0.1f), q);
    }

    /// <summary>Assigns an explicit 3D waypoint target and switches the mount to waypoint steering (when unmounted or requested).</summary>
    public bool SetWaypoint(int mountIndex, Vector3 worldWaypoint, bool overridePlayerSteering = false)
    {
        if ((uint)mountIndex >= (uint)_mountCount) return false;
        ref FlyingMountState m = ref _mounts[mountIndex];
        m.WaypointTarget = worldWaypoint;
        m.HasWaypoint = 1;
        if (m.HasRider == 0 || overridePlayerSteering)
        {
            m.SteeringMode = FlyingMountSteeringMode.Waypoint;
        }
        return true;
    }

    /// <summary>Clears any active waypoint and returns an unmounted creature to autonomous nomad soaring.</summary>
    public bool ClearWaypoint(int mountIndex)
    {
        if ((uint)mountIndex >= (uint)_mountCount) return false;
        ref FlyingMountState m = ref _mounts[mountIndex];
        m.HasWaypoint = 0;
        if (m.HasRider == 0)
        {
            m.SteeringMode = FlyingMountSteeringMode.AutonomousNomad;
        }
        return true;
    }

    /// <summary>Feeds live rider flight controls for the next 60 Hz simulation ticks.</summary>
    public bool SetMountInput(int mountIndex, in FlyingMountInput input)
    {
        if ((uint)mountIndex >= (uint)_mountCount) return false;
        _inputs[mountIndex] = input;
        return true;
    }

    /// <summary>Finds the closest flying mount within <paramref name="maxRadiusM"/> of <paramref name="worldPos"/>.</summary>
    public int FindNearestMount(Vector3 worldPos, float maxRadiusM)
    {
        int best = -1;
        float bestSq = maxRadiusM * maxRadiusM;
        for (int i = 0; i < _mountCount; i++)
        {
            float d2 = Vector3.DistanceSquared(_mounts[i].Position, worldPos);
            if (d2 <= bestSq)
            {
                bestSq = d2;
                best = i;
            }
        }
        return best;
    }

    /// <summary>Evaluates thermal updraft vertical speed (m/s) and horizontal swirl wind at <paramref name="worldPos"/>.</summary>
    public float SampleThermalUpdraft(
        Vector3 worldPos,
        GeologicalStratigraphyGenerator? stratigraphy,
        DfAtmosphericWeatherEngine? weather,
        ulong microTick,
        out Vector3 swirlWind)
    {
        float updraft = 0f;
        swirlWind = Vector3.Zero;
        float t = microTick * FixedDt;

        for (int i = 0; i < _thermalCount; i++)
        {
            ref readonly ThermalUpdraftColumn col = ref _thermals[i];
            if (worldPos.Y < col.BaseY || worldPos.Y > col.CeilingY) continue;

            float dx = worldPos.X - col.CenterXZ.X;
            float dz = worldPos.Z - col.CenterXZ.Y;
            float rSq = dx * dx + dz * dz;
            float maxR = col.RadiusMeters;
            if (rSq >= maxR * maxR) continue;

            float radialFalloff = MathF.Exp(-2.2f * (rSq / (maxR * maxR)));
            float altNorm = (worldPos.Y - col.BaseY) / MathF.Max(1f, col.CeilingY - col.BaseY);
            float altEnvelope = MathF.Sin(Math.Clamp(altNorm, 0f, 1f) * MathF.PI);
            float pulse = 0.85f + 0.15f * MathF.Sin(t * 0.45f + col.PhaseOffset);

            float localUp = col.PeakUpdraftMs * radialFalloff * (0.35f + 0.65f * altEnvelope) * pulse;
            updraft += localUp;

            float swirlMag = col.SwirlRadPerSec * MathF.Sqrt(rSq) * radialFalloff;
            if (rSq > 1e-4f)
            {
                float invR = 1.0f / MathF.Sqrt(rSq);
                swirlWind.X += -dz * invR * swirlMag;
                swirlWind.Z += dx * invR * swirlMag;
            }
        }

        // Optional weather wind + orographic ridge updraft coupling
        if (weather != null && weather.Width > 0 && weather.Length > 0)
        {
            int cx = Math.Clamp((int)MathF.Floor(worldPos.X * 0.0625f), 0, weather.Width - 1);
            int cz = Math.Clamp((int)MathF.Floor(worldPos.Z * 0.0625f), 0, weather.Length - 1);
            ref readonly DfAtmosphericCell cell = ref weather.GetCell(cx, cz);
            swirlWind.X += cell.WindSpeedX;
            swirlWind.Z += cell.WindSpeedZ;

            if (stratigraphy != null)
            {
                int ix = (int)MathF.Floor(worldPos.X);
                int iz = (int)MathF.Floor(worldPos.Z);
                float hL = stratigraphy.GetSurfaceElevation(ix - 2, iz);
                float hR = stratigraphy.GetSurfaceElevation(ix + 2, iz);
                float hD = stratigraphy.GetSurfaceElevation(ix, iz - 2);
                float hU = stratigraphy.GetSurfaceElevation(ix, iz + 2);
                float slopeX = (hR - hL) * 0.25f;
                float slopeZ = (hU - hD) * 0.25f;
                float ridgeLift = MathF.Max(0f, (cell.WindSpeedX * slopeX + cell.WindSpeedZ * slopeZ) * 0.65f);
                updraft += MathF.Min(6.0f, ridgeLift);
            }
        }

        return updraft;
    }

    /// <summary>Advances all flying mounts by one deterministic 60 Hz micro-tick (0-byte steady-state GC).</summary>
    public void Step(
        ulong microTick,
        IVoxelVolume? world = null,
        GeologicalStratigraphyGenerator? stratigraphy = null,
        DfAtmosphericWeatherEngine? weather = null)
    {
        for (int i = 0; i < _mountCount; i++)
        {
            StepSingleMount(i, microTick, world, stratigraphy, weather);
        }
    }

    private void StepSingleMount(
        int idx,
        ulong microTick,
        IVoxelVolume? world,
        GeologicalStratigraphyGenerator? stratigraphy,
        DfAtmosphericWeatherEngine? weather)
    {
        ref FlyingMountState m = ref _mounts[idx];
        FlyingMountInput input = _inputs[idx];

        float totalMass = MathF.Max(10f, m.TotalMassKg);
        float weightN = totalMass * _gravityMs2;

        // 1. Determine steering controls from PlayerInput, Waypoint, or AutonomousNomad
        float steerYaw = 0f;
        float desiredPitch = 0f;
        bool wantFlap = false;
        bool wantFold = false;
        bool wantBoost = false;

        float groundTopY = SampleFloorElevation(world, stratigraphy, m.Position.X, m.Position.Z, m.Position.Y + 4.0f);
        float agl = m.Position.Y - groundTopY;

        if (m.HasRider != 0 && m.SteeringMode == FlyingMountSteeringMode.PlayerInput)
        {
            steerYaw = Math.Clamp(input.SteerYaw, -1f, 1f);
            desiredPitch = Math.Clamp(input.Pitch, -1f, 1f) * 0.55f;
            wantFlap = input.Flap != 0;
            wantFold = input.FoldWings != 0;
            wantBoost = input.Boost != 0;
        }
        else if (m.HasWaypoint != 0 && m.SteeringMode == FlyingMountSteeringMode.Waypoint)
        {
            Vector3 toWp = m.WaypointTarget - m.Position;
            float distSq = toWp.LengthSquared();
            if (distSq < 9.0f)
            {
                m.HasWaypoint = 0;
                if (m.HasRider == 0) m.SteeringMode = FlyingMountSteeringMode.AutonomousNomad;
            }
            else
            {
                ComputeGuidanceSteer(in m, m.WaypointTarget, groundTopY, out steerYaw, out desiredPitch, out wantFlap);
            }
        }
        else
        {
            // Autonomous nomad soaring: seek thermals when low on altitude/stamina, otherwise patrol circle
            Vector3 nomadTarget = SelectNomadPatrolTarget(in m, idx, microTick, groundTopY);
            ComputeGuidanceSteer(in m, nomadTarget, groundTopY, out steerYaw, out desiredPitch, out wantFlap);
        }

        // Prevent unintended terrain collision when un-folded
        if (!wantFold && agl < 6.0f && m.Velocity.Y < 1.5f)
        {
            desiredPitch = MathF.Max(desiredPitch, 0.25f);
            wantFlap = true;
        }

        // 2. Angular orientation update (coordinated turn bank + smooth pitch)
        float turnRateRadS = steerYaw * 1.45f;
        m.HeadingRad = WrapAngle(m.HeadingRad + turnRateRadS * FixedDt);
        float targetBank = -steerYaw * 0.58f;
        m.BankRad += (targetBank - m.BankRad) * Math.Clamp(5.5f * FixedDt, 0f, 1f);
        m.PitchRad += (desiredPitch - m.PitchRad) * Math.Clamp(4.5f * FixedDt, 0f, 1f);

        // 3. Atmospheric thermal updraft & airflow
        float updraftMs = SampleThermalUpdraft(m.Position, stratigraphy, weather, microTick, out Vector3 airWind);
        m.LocalUpdraftMs = updraftMs;
        Vector3 ambientAirVel = new(airWind.X, updraftMs, airWind.Z);
        Vector3 vRel = m.Velocity - ambientAirVel;
        float relSpeed = vRel.Length();

        Vector3 forward = ComputeForwardVector(m.HeadingRad, m.PitchRad);
        Vector3 right = new(MathF.Cos(m.HeadingRad), 0f, -MathF.Sin(m.HeadingRad));
        Vector3 wingUp = Vector3.Normalize(Vector3.Cross(right, forward));
        if (MathF.Abs(m.BankRad) > 1e-4f)
        {
            wingUp = Vector3.Normalize(Vector3.Transform(wingUp, Quaternion.CreateFromAxisAngle(forward, m.BankRad)));
        }

        // 4. Wingbeat frequency, stamina & active flapping lift/thrust
        bool activeFlap = !wantFold && wantFlap && m.Stamina01 > 0.02f;
        float targetFreq = activeFlap ? (wantBoost ? 3.8f : 2.7f) : 0.35f;
        m.WingbeatFrequencyHz += (targetFreq - m.WingbeatFrequencyHz) * Math.Clamp(6.0f * FixedDt, 0f, 1f);

        if (wantFold)
        {
            m.WingPhaseRad = 0f;
            m.Stamina01 = MathF.Min(1.0f, m.Stamina01 + 0.06f * FixedDt);
        }
        else if (activeFlap)
        {
            m.WingPhaseRad = WrapAngle(m.WingPhaseRad + MathF.Tau * m.WingbeatFrequencyHz * FixedDt);
            float drain = (wantBoost ? 0.11f : 0.06f) * (totalMass / MathF.Max(10f, m.BodyMassKg));
            m.Stamina01 = MathF.Max(0.0f, m.Stamina01 - drain * FixedDt);
        }
        else
        {
            // Gentle glide breathing; thermal soaring recovers stamina faster
            m.WingPhaseRad += (0.15f - MathF.Sin(m.WingPhaseRad)) * 2.5f * FixedDt;
            float regen = 0.045f + MathF.Max(0f, updraftMs) * 0.012f;
            m.Stamina01 = MathF.Min(1.0f, m.Stamina01 + regen * FixedDt);
        }

        // 5. Aerodynamic lift, thrust & drag
        Vector3 totalForce = new(0f, -weightN, 0f);
        float forwardAirspeed = MathF.Max(0f, Vector3.Dot(vRel, forward));
        float liftForceN = 0f;
        float dragForceN = 0f;

        if (!wantFold)
        {
            float rho = AtmosphericWeatherEngine.AirDensityKgM3;
            float qDyn = 0.5f * rho * (forwardAirspeed * forwardAirspeed);
            float aoaBoost = Math.Clamp(0.75f + m.PitchRad * 1.1f, 0.25f, m.MaxLiftCoefficient);
            float glideLift = qDyn * m.WingAreaM2 * aoaBoost;

            // Wingbeat downstroke impulse + propulsive forward thrust
            float downstrokePulse = activeFlap ? MathF.Max(0.25f, 0.65f + 0.55f * MathF.Sin(m.WingPhaseRad)) : 0f;
            float strokeAirspeed = wantBoost ? 11.5f : 8.5f;
            float strokeLift = activeFlap
                ? 0.5f * rho * m.WingAreaM2 * m.MaxLiftCoefficient * (strokeAirspeed * strokeAirspeed) * _wingFlapLiftMultiplier * downstrokePulse
                : 0f;

            liftForceN = glideLift + strokeLift;
            totalForce += wingUp * liftForceN;

            if (activeFlap)
            {
                float thrustN = strokeLift * 0.58f;
                totalForce += forward * thrustN;
            }

            float parasiticArea = 0.14f * (m.WingAreaM2 * 0.12f);
            float inducedDrag = liftForceN / MathF.Max(4.0f, m.LiftToDragRatio);
            dragForceN = inducedDrag + (0.5f * rho * relSpeed * relSpeed * parasiticArea);
        }
        else
        {
            // Folded dive: low cross-sectional drag, near-zero lift
            dragForceN = 0.5f * AtmosphericWeatherEngine.AirDensityKgM3 * relSpeed * relSpeed * 0.18f;
        }

        if (relSpeed > 1e-4f)
        {
            totalForce -= (vRel / relSpeed) * dragForceN;
        }

        // Align velocity gently into forward heading to simulate directional weathercock stability
        Vector3 accel = totalForce / totalMass;
        m.Velocity += accel * FixedDt;
        if (m.Velocity.LengthSquared() > 1e-3f && !wantFold)
        {
            float spd = m.Velocity.Length();
            Vector3 velDir = m.Velocity / spd;
            Vector3 blended = Vector3.Normalize(Vector3.Lerp(velDir, forward, Math.Clamp(1.8f * FixedDt, 0f, 1f)));
            m.Velocity = blended * Math.Clamp(spd, 0f, 48.0f);
        }

        Vector3 nextPos = m.Position + m.Velocity * FixedDt;
        if (world != null)
        {
            const float mountHalfHeight = 0.65f;
            float radXZ = Math.Clamp(m.WingspanMeters * 0.12f, 0.55f, 0.95f);
            Vector3 halfExtents = new(radXZ, mountHalfHeight, radXZ);
            Vector3 feet = m.Position - new Vector3(0f, mountHalfHeight, 0f);

            // Swept 3D IVoxelVolume collision (Y -> X -> Z) prevents flying through floors, cliffs, and cavern roofs.
            bool hitY = AabbVoxelCollider.MoveAlongAxis(world, ref feet, halfExtents, 1, m.Velocity.Y * FixedDt);
            bool hitX = AabbVoxelCollider.MoveAlongAxis(world, ref feet, halfExtents, 0, m.Velocity.X * FixedDt);
            bool hitZ = AabbVoxelCollider.MoveAlongAxis(world, ref feet, halfExtents, 2, m.Velocity.Z * FixedDt);

            if (hitY)
            {
                if (m.Velocity.Y < 0f)
                {
                    m.Velocity.Y = 0f;
                    m.Velocity.X *= 0.92f;
                    m.Velocity.Z *= 0.92f;
                    m.IsGrounded = 1;
                }
                else
                {
                    // Stopped by cavern ceiling / overhang
                    m.Velocity.Y = 0f;
                    m.IsGrounded = 0;
                }
            }
            else
            {
                bool resting = m.Velocity.Y <= 0f &&
                    AabbVoxelCollider.Overlaps(world, Aabb.FromFeetCenter(feet - new Vector3(0f, 0.02f, 0f), halfExtents));
                if (resting)
                {
                    m.Velocity.X *= 0.92f;
                    m.Velocity.Z *= 0.92f;
                    m.IsGrounded = 1;
                }
                else
                {
                    m.IsGrounded = 0;
                    if (stratigraphy != null &&
                        world is VoxelWorld vw &&
                        !vw.TryGetChunk(new ChunkCoord((int)MathF.Floor(feet.X) >> 4, (int)MathF.Floor(feet.Y) >> 4, (int)MathF.Floor(feet.Z) >> 4), out _))
                    {
                        float stratFloor = stratigraphy.GetSurfaceElevation((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z)) + 1.0f;
                        if (feet.Y <= stratFloor)
                        {
                            feet.Y = stratFloor;
                            if (m.Velocity.Y < 0f) m.Velocity.Y = 0f;
                            m.Velocity.X *= 0.92f;
                            m.Velocity.Z *= 0.92f;
                            m.IsGrounded = 1;
                        }
                    }
                }
            }

            if (hitX)
            {
                m.Velocity.X = 0f;
            }
            if (hitZ)
            {
                m.Velocity.Z = 0f;
            }

            nextPos = feet + new Vector3(0f, mountHalfHeight, 0f);
        }
        else
        {
            float nextFloor = SampleFloorElevation(null, stratigraphy, nextPos.X, nextPos.Z, nextPos.Y + 3.0f);
            if (nextPos.Y <= nextFloor + 0.65f)
            {
                nextPos.Y = nextFloor + 0.65f;
                if (m.Velocity.Y < 0f) m.Velocity.Y = 0f;
                m.Velocity.X *= 0.92f;
                m.Velocity.Z *= 0.92f;
                m.IsGrounded = 1;
            }
            else
            {
                m.IsGrounded = 0;
            }
        }

        m.Position = nextPos;
        m.LiftForceN = liftForceN;
        m.DragForceN = dragForceN;
    }

    private void ComputeGuidanceSteer(
        in FlyingMountState m,
        Vector3 target,
        float groundTopY,
        out float steerYaw,
        out float desiredPitch,
        out bool wantFlap)
    {
        Vector3 delta = target - m.Position;
        float horizDist = MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
        float desiredHeading = horizDist > 0.5f ? MathF.Atan2(delta.X, delta.Z) : m.HeadingRad;
        float yawErr = WrapAngle(desiredHeading - m.HeadingRad);

        steerYaw = Math.Clamp(yawErr * 1.4f, -1f, 1f);
        float minSafeAlt = groundTopY + 14.0f;
        float targetY = MathF.Max(target.Y, minSafeAlt);
        float altErr = targetY - m.Position.Y;

        desiredPitch = Math.Clamp(altErr * 0.045f, -0.35f, 0.42f);
        wantFlap = altErr > 2.0f || m.Velocity.LengthSquared() < 36.0f || m.Position.Y < minSafeAlt;
    }

    private Vector3 SelectNomadPatrolTarget(in FlyingMountState m, int mountIdx, ulong microTick, float groundTopY)
    {
        // If tired or losing altitude, steer into the closest strong thermal column
        if ((m.Stamina01 < 0.45f || m.Position.Y < groundTopY + 18.0f) && _thermalCount > 0)
        {
            int bestThermal = 0;
            float bestDistSq = float.MaxValue;
            for (int t = 0; t < _thermalCount; t++)
            {
                float dx = _thermals[t].CenterXZ.X - m.Position.X;
                float dz = _thermals[t].CenterXZ.Y - m.Position.Z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    bestThermal = t;
                }
            }

            ref readonly ThermalUpdraftColumn col = ref _thermals[bestThermal];
            float orbitAngle = (microTick * FixedDt * 0.45f) + mountIdx * 1.5f;
            float r = col.RadiusMeters * 0.45f;
            return new Vector3(
                col.CenterXZ.X + MathF.Cos(orbitAngle) * r,
                MathF.Max(groundTopY + 28.0f, (col.BaseY + col.CeilingY) * 0.5f),
                col.CenterXZ.Y + MathF.Sin(orbitAngle) * r);
        }

        // Otherwise soar in a wide deterministic nomad figure-eight across the sky
        ref readonly ThermalUpdraftColumn anchor = ref _thermals[mountIdx % Math.Max(1, _thermalCount)];
        float phase = (microTick * FixedDt * 0.14f) + mountIdx * 2.1f;
        float radius = 38.0f + (mountIdx % 3) * 14.0f;
        return new Vector3(
            anchor.CenterXZ.X + MathF.Cos(phase) * radius,
            MathF.Max(groundTopY + 24.0f, 118.0f + MathF.Sin(phase * 2.0f) * 12.0f),
            anchor.CenterXZ.Y + MathF.Sin(phase) * radius);
    }

    private void SeedThermalColumns(Vector3 centerAnchorWorld)
    {
        _thermalCount = 8;
        for (int i = 0; i < _thermalCount; i++)
        {
            float angle = (i / (float)_thermalCount) * MathF.Tau + (_prng.NextFloat01() * 0.45f);
            float dist = 18.0f + (i & 1) * 28.0f + _prng.NextFloat01() * 18.0f;
            _thermals[i] = new ThermalUpdraftColumn
            {
                CenterXZ = new Vector2(
                    centerAnchorWorld.X + MathF.Cos(angle) * dist,
                    centerAnchorWorld.Z + MathF.Sin(angle) * dist),
                RadiusMeters = 12.0f + _prng.NextFloat01() * 8.0f,
                BaseY = MathF.Max(16.0f, centerAnchorWorld.Y - 12.0f),
                CeilingY = MathF.Max(140.0f, centerAnchorWorld.Y + 110.0f),
                PeakUpdraftMs = 4.2f + _prng.NextFloat01() * 3.4f,
                SwirlRadPerSec = (i & 1) == 0 ? 0.35f : -0.35f,
                PhaseOffset = _prng.NextFloat01() * MathF.Tau
            };
        }
    }

    private static float SampleFloorElevation(
        IVoxelVolume? world,
        GeologicalStratigraphyGenerator? stratigraphy,
        float worldX,
        float worldZ,
        float startY)
    {
        if (world != null)
        {
            int ix = (int)MathF.Floor(worldX);
            int iz = (int)MathF.Floor(worldZ);
            int topY = (int)MathF.Floor(startY);
            int minY = topY - 24;
            for (int y = topY; y >= minY; y--)
            {
                if (world.GetVoxel(ix, y, iz).IsSolid)
                {
                    return y + 1.0f;
                }
            }
        }

        if (stratigraphy != null)
        {
            return stratigraphy.GetSurfaceElevation((int)MathF.Floor(worldX), (int)MathF.Floor(worldZ)) + 1.0f;
        }

        return 0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 ComputeForwardVector(float headingRad, float pitchRad)
    {
        float cp = MathF.Cos(pitchRad);
        return Vector3.Normalize(new Vector3(MathF.Sin(headingRad) * cp, MathF.Sin(pitchRad), MathF.Cos(headingRad) * cp));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float WrapAngle(float rad)
    {
        rad %= MathF.Tau;
        if (rad > MathF.PI) rad -= MathF.Tau;
        else if (rad < -MathF.PI) rad += MathF.Tau;
        return rad;
    }
}
