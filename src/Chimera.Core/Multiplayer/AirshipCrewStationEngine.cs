using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Vehicles;
using Chimera.Core.Voxels;

namespace Chimera.Core.Multiplayer;

/// <summary>
/// Co-op airship crew station specializations along the ship's deck.
/// </summary>
public enum StationRole : byte
{
    Helm = 0,
    SailTrim = 1,
    Ballast = 2,
    BroadsideReload = 3,
}

/// <summary>
/// Unmanaged 6-DOF deck reference frame bridging world space and deck-local voxel coordinates.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AirshipDeckTransform
{
    public Vector3 WorldCenter;
    public Quaternion Orientation;
    public Vector3 LinearVelocity;
    public Vector3 AngularVelocityRadPerSec;

    /// <summary>
    /// Offset from <see cref="WorldCenter"/> to deck voxel grid origin (0, 0, 0) in ship-local space.
    /// </summary>
    public Vector3 DeckLocalOrigin;

    public static AirshipDeckTransform CreateDefault(Vector3 worldCenter, int sizeX = 7, int sizeZ = 15) => new()
    {
        WorldCenter = worldCenter,
        Orientation = Quaternion.Identity,
        LinearVelocity = Vector3.Zero,
        AngularVelocityRadPerSec = Vector3.Zero,
        DeckLocalOrigin = new Vector3(-sizeX * 0.5f, -1.0f, -sizeZ * 0.5f),
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector3 LocalToWorldPoint(Vector3 deckLocalPoint) =>
        WorldCenter + Vector3.Transform(deckLocalPoint + DeckLocalOrigin, Orientation);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector3 WorldToLocalPoint(Vector3 worldPoint) =>
        Vector3.Transform(worldPoint - WorldCenter, Quaternion.Conjugate(Orientation)) - DeckLocalOrigin;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector3 LocalToWorldDirection(Vector3 localDirection) =>
        Vector3.Transform(localDirection, Orientation);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector3 WorldToLocalDirection(Vector3 worldDirection) =>
        Vector3.Transform(worldDirection, Quaternion.Conjugate(Orientation));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector3 ComputeDeckPointWorldVelocity(Vector3 deckLocalPoint)
    {
        Vector3 arm = Vector3.Transform(deckLocalPoint + DeckLocalOrigin, Orientation);
        return LinearVelocity + Vector3.Cross(AngularVelocityRadPerSec, arm);
    }
}

/// <summary>
/// Unmanaged per-station operational state on an airship deck.
/// Uses continuous fatigue and pneumatic chamber pressure curves (zero rigid integer cooldowns).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CrewStationState
{
    public uint StationId;
    public StationRole Role;
    private byte _reserved0;
    private ushort _reserved1;
    public Vector3 LocalPosition;
    public float InteractionRadiusMeters;
    public ulong AssignedCrewId;
    public float ControlInputSigned;
    public float Effort01;
    public float ReloadProgress01;
    public float ChamberPressure01;
    public float CrewFatigue01;
    public ulong LastWorkedMicroTick;

    public readonly bool IsManned => AssignedCrewId != 0UL;
}

/// <summary>
/// Unmanaged state of a crew member walking and working inside an airship's relative deck frame.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CrewMemberDeckState
{
    public ulong CrewId;
    public KinematicBodyState LocalBody;
    public Vector3 WorldPosition;
    public Vector3 WorldVelocity;
    public uint ActiveStationId;
    public StationRole ActiveRole;
    public byte IsBoarded;
    public byte IsAssignedToStation;
    private byte _reserved0;
    public float BoardingStability01;
    public float Fatigue01;
}

/// <summary>
/// Per-tick crew deck locomotion and station manipulation intent.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CrewDeckControlInput
{
    public Vector2 LocalMoveDirection;
    public float MoveSpeedMps;
    public float StationControlSigned;
    public byte Jump;
    public byte InteractStation;
    public byte FireOrTrigger;
    private byte _reserved0;
}

/// <summary>
/// Aggregated control signals produced by manned airship stations each 60 Hz tick.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AirshipAggregateControlOutput
{
    public float HelmYawTorque01;
    public float SailTrim01;
    public float BallastTarget01;
    public float BroadsideReadyRatio01;
    public uint BroadsidesFiredThisTick;
    public int MannedStationCount;
    public int BoardedCrewCount;
}

/// <summary>
/// Zero-allocation <see cref="IVoxelVolume"/> adapter over an <see cref="ObbVehicleHullGrid"/>
/// so <see cref="AabbVoxelCollider.Step"/> resolves crew deck walking and hull breaches directly.
/// </summary>
public sealed class AirshipDeckVoxelVolume : IVoxelVolume
{
    private readonly ObbVehicleHullGrid _hull;

    public AirshipDeckVoxelVolume(ObbVehicleHullGrid hull)
    {
        _hull = hull ?? throw new ArgumentNullException(nameof(hull));
    }

    public int SizeX => _hull.SizeX;
    public int SizeY => _hull.SizeY;
    public int SizeZ => _hull.SizeZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel GetVoxel(int x, int y, int z)
    {
        if ((uint)x >= (uint)_hull.SizeX || (uint)y >= (uint)_hull.SizeY || (uint)z >= (uint)_hull.SizeZ)
        {
            return Voxel.Air;
        }

        MaterialId mat = _hull.Cells[_hull.Index(x, y, z)];
        if (mat == MaterialId.None)
        {
            return Voxel.Air;
        }

        return new Voxel(
            mat,
            Voxel.StandardRoomTemperatureK,
            0,
            VoxelFlags.Solid | VoxelFlags.Architectural,
            0,
            0,
            VoxelSliderVector.Default);
    }

    public bool SetVoxel(int x, int y, int z, in Voxel voxel)
    {
        if ((uint)x >= (uint)_hull.SizeX || (uint)y >= (uint)_hull.SizeY || (uint)z >= (uint)_hull.SizeZ)
        {
            return false;
        }

        _hull.Cells[_hull.Index(x, y, z)] = voxel.IsSolid ? voxel.Material : MaterialId.None;
        return true;
    }
}

/// <summary>
/// Pure C# 0-GC co-op skyship crew station &amp; relative-frame deck boarding engine.
/// Integrates <see cref="AabbVoxelCollider"/> in the airship's local frame and drives
/// <see cref="ObbVoxelVehicleEngine"/> helm, sail trim, ballast, and broadside reload.
/// </summary>
public sealed class AirshipCrewStationEngine
{
    public const int MaxStations = 16;
    public const int MaxCrew = 32;

    private static readonly Vector3 DefaultCrewHalfExtents = new(0.32f, 0.90f, 0.32f);

    private readonly ContiguousBuffer<CrewStationState> _stations = new(MaxStations);
    private readonly ContiguousBuffer<CrewMemberDeckState> _crew = new(MaxCrew);
    private readonly CrewDeckControlInput[] _crewInputs = new CrewDeckControlInput[MaxCrew];

    private ObbVehicleHullGrid _hullGrid;
    private AirshipDeckVoxelVolume _deckVolume;
    private AirshipDeckTransform _deckTransform;
    private ObbVehicleState _vehicleState;
    private AirshipAggregateControlOutput _lastOutput;
    private uint _nextStationId = 1U;
    private bool _initialized;

    public AirshipCrewStationEngine()
    {
        _hullGrid = CreateDefaultAirshipHull();
        _deckVolume = new AirshipDeckVoxelVolume(_hullGrid);
        _deckTransform = AirshipDeckTransform.CreateDefault(new Vector3(0f, 96f, 0f), _hullGrid.SizeX, _hullGrid.SizeZ);
        _vehicleState = CreateDefaultVehicleState(_deckTransform.WorldCenter, _hullGrid);
    }

    public bool IsInitialized => _initialized;
    public ObbVehicleHullGrid HullGrid => _hullGrid;
    public IVoxelVolume DeckVolume { get => _deckVolume; }
    public ReadOnlySpan<CrewStationState> Stations => _stations.AsReadOnlySpan();
    public ReadOnlySpan<CrewMemberDeckState> Crew => _crew.AsReadOnlySpan();
    public ref readonly AirshipDeckTransform DeckTransform => ref _deckTransform;
    public ref readonly ObbVehicleState VehicleState => ref _vehicleState;
    public ref readonly AirshipAggregateControlOutput LastOutput => ref _lastOutput;

    public void InitializeDefaultStations(Vector3 worldCenter, ObbVehicleHullGrid? customHull = null)
    {
        _stations.Clear();
        _crew.Clear();
        Array.Clear(_crewInputs, 0, _crewInputs.Length);
        _nextStationId = 1U;

        _hullGrid = customHull ?? CreateDefaultAirshipHull();
        _deckVolume = new AirshipDeckVoxelVolume(_hullGrid);
        _deckTransform = AirshipDeckTransform.CreateDefault(worldCenter, _hullGrid.SizeX, _hullGrid.SizeZ);
        _vehicleState = CreateDefaultVehicleState(worldCenter, _hullGrid);

        float midX = _hullGrid.SizeX * 0.5f;
        float sternZ = MathF.Max(1.5f, _hullGrid.SizeZ - 2.2f);
        float midZ = _hullGrid.SizeZ * 0.5f;
        float bowZ = MathF.Min(_hullGrid.SizeZ - 1.5f, 2.5f);

        TryRegisterStation(StationRole.Helm, new Vector3(midX, 1.0f, sternZ), 1.85f, out _);
        TryRegisterStation(StationRole.SailTrim, new Vector3(midX, 1.0f, midZ), 1.85f, out _);
        TryRegisterStation(StationRole.Ballast, new Vector3(midX, 1.0f, bowZ), 1.85f, out _);
        TryRegisterStation(StationRole.BroadsideReload, new Vector3(1.5f, 1.0f, midZ), 1.85f, out _);
        TryRegisterStation(StationRole.BroadsideReload, new Vector3(_hullGrid.SizeX - 1.5f, 1.0f, midZ), 1.85f, out _);

        _lastOutput = new AirshipAggregateControlOutput
        {
            SailTrim01 = _vehicleState.SailTrim01,
            BallastTarget01 = _vehicleState.BallastFlood01,
            BroadsideReadyRatio01 = 1.0f,
        };
        _initialized = true;
    }

    public bool TryRegisterStation(StationRole role, Vector3 localPosition, float interactionRadiusMeters, out uint stationId)
    {
        if (_stations.Count >= MaxStations)
        {
            stationId = 0U;
            return false;
        }

        stationId = _nextStationId++;
        _stations.Add(new CrewStationState
        {
            StationId = stationId,
            Role = role,
            LocalPosition = localPosition,
            InteractionRadiusMeters = Math.Clamp(interactionRadiusMeters, 0.5f, 6.0f),
            AssignedCrewId = 0UL,
            ControlInputSigned = 0.0f,
            Effort01 = 0.0f,
            ReloadProgress01 = role == StationRole.BroadsideReload ? 1.0f : 0.0f,
            ChamberPressure01 = 0.0f,
            CrewFatigue01 = 0.0f,
            LastWorkedMicroTick = 0UL,
        });
        return true;
    }

    public bool TryBoardCrew(ulong crewId, Vector3 deckLocalFeetPos, out int crewIndex)
    {
        if (crewId == 0UL)
        {
            crewIndex = -1;
            return false;
        }

        Span<CrewMemberDeckState> span = _crew.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].CrewId == crewId)
            {
                span[i].LocalBody.Position = deckLocalFeetPos;
                span[i].LocalBody.Velocity = Vector3.Zero;
                span[i].IsBoarded = 1;
                span[i].BoardingStability01 = 1.0f;
                span[i].WorldPosition = _deckTransform.LocalToWorldPoint(deckLocalFeetPos);
                span[i].WorldVelocity = _deckTransform.ComputeDeckPointWorldVelocity(deckLocalFeetPos);
                crewIndex = i;
                return true;
            }
        }

        if (_crew.Count >= MaxCrew)
        {
            crewIndex = -1;
            return false;
        }

        crewIndex = _crew.Count;
        _crewInputs[crewIndex] = default;
        _crew.Add(new CrewMemberDeckState
        {
            CrewId = crewId,
            LocalBody = new KinematicBodyState(deckLocalFeetPos, DefaultCrewHalfExtents),
            WorldPosition = _deckTransform.LocalToWorldPoint(deckLocalFeetPos),
            WorldVelocity = _deckTransform.ComputeDeckPointWorldVelocity(deckLocalFeetPos),
            ActiveStationId = 0U,
            ActiveRole = StationRole.Helm,
            IsBoarded = 1,
            IsAssignedToStation = 0,
            BoardingStability01 = 1.0f,
            Fatigue01 = 0.0f,
        });
        return true;
    }

    public bool TryDisembarkCrew(ulong crewId)
    {
        if (crewId == 0UL) return false;
        TryReleaseCrewFromStation(crewId);

        Span<CrewMemberDeckState> span = _crew.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].CrewId == crewId)
            {
                span[i].IsBoarded = 0;
                span[i].IsAssignedToStation = 0;
                span[i].ActiveStationId = 0U;
                _crewInputs[i] = default;
                return true;
            }
        }
        return false;
    }

    public bool SetCrewInput(ulong crewId, in CrewDeckControlInput input)
    {
        Span<CrewMemberDeckState> span = _crew.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].CrewId == crewId)
            {
                _crewInputs[i] = input;
                return true;
            }
        }
        return false;
    }

    public bool TryAssignCrewToNearestStation(ulong crewId, out uint stationId, StationRole? preferredRole = null)
    {
        stationId = 0U;
        int crewIdx = FindCrewIndex(crewId);
        if (crewIdx < 0) return false;

        ref CrewMemberDeckState crew = ref _crew[crewIdx];
        if (crew.IsBoarded == 0) return false;

        Span<CrewStationState> stations = _stations.AsSpan();
        int bestIdx = -1;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < stations.Length; i++)
        {
            ref readonly CrewStationState st = ref stations[i];
            if (preferredRole.HasValue && st.Role != preferredRole.Value) continue;
            if (st.AssignedCrewId != 0UL && st.AssignedCrewId != crewId) continue;

            float dSq = Vector3.DistanceSquared(crew.LocalBody.Position, st.LocalPosition);
            float maxR = st.InteractionRadiusMeters;
            if (dSq <= maxR * maxR && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        if (bestIdx < 0) return false;

        ReleaseCrewInternal(crewId, ref crew, stations);
        stations[bestIdx].AssignedCrewId = crewId;
        crew.ActiveStationId = stations[bestIdx].StationId;
        crew.ActiveRole = stations[bestIdx].Role;
        crew.IsAssignedToStation = 1;
        stationId = stations[bestIdx].StationId;
        return true;
    }

    public bool TryMoveAndAssignCrewToStation(ulong crewId, StationRole role, out uint stationId)
    {
        stationId = 0U;
        int crewIdx = FindCrewIndex(crewId);
        if (crewIdx < 0) return false;

        Span<CrewStationState> stations = _stations.AsSpan();
        for (int i = 0; i < stations.Length; i++)
        {
            if (stations[i].Role == role && (stations[i].AssignedCrewId == 0UL || stations[i].AssignedCrewId == crewId))
            {
                ref CrewMemberDeckState crew = ref _crew[crewIdx];
                ReleaseCrewInternal(crewId, ref crew, stations);
                crew.LocalBody.Position = stations[i].LocalPosition;
                crew.LocalBody.Velocity = Vector3.Zero;
                crew.IsBoarded = 1;
                crew.ActiveStationId = stations[i].StationId;
                crew.ActiveRole = stations[i].Role;
                crew.IsAssignedToStation = 1;
                crew.WorldPosition = _deckTransform.LocalToWorldPoint(crew.LocalBody.Position);
                stations[i].AssignedCrewId = crewId;
                stationId = stations[i].StationId;
                return true;
            }
        }
        return false;
    }

    public bool TryReleaseCrewFromStation(ulong crewId)
    {
        int crewIdx = FindCrewIndex(crewId);
        if (crewIdx < 0) return false;

        ref CrewMemberDeckState crew = ref _crew[crewIdx];
        return ReleaseCrewInternal(crewId, ref crew, _stations.AsSpan());
    }

    /// <summary>
    /// Relative-frame deck walking and swept <see cref="AabbVoxelCollider"/> crew collision helper.
    /// Converts deck tilt &amp; angular velocity into deck-local inertial forces, executes swept Y->X->Z
    /// collision against <paramref name="deckVolume"/>, and projects back to world coordinates.
    /// Zero steady-state heap allocations.
    /// </summary>
    public static void StepDeckCrewCollision(
        IVoxelVolume deckVolume,
        in AirshipDeckTransform deckTransform,
        ref CrewMemberDeckState crew,
        in CrewDeckControlInput input,
        ulong microTickIndex)
    {
        ArgumentNullException.ThrowIfNull(deckVolume);
        if (crew.IsBoarded == 0) return;

        float dt = SimulationConstants.FixedMicroDeltaTime;

        // Project world gravity into the ship's tilted deck frame.
        Vector3 localGravity = deckTransform.WorldToLocalDirection(new Vector3(0f, -KinematicInput.DefaultGravity, 0f));
        float normalGravity = MathF.Max(4.0f, -localGravity.Y);

        // Apply lateral slope slip & rotational centrifugal drift when deck pitches/rolls or yaws.
        Vector3 arm = Vector3.Transform(crew.LocalBody.Position + deckTransform.DeckLocalOrigin, deckTransform.Orientation);
        Vector3 centripetalWorld = Vector3.Cross(deckTransform.AngularVelocityRadPerSec, Vector3.Cross(deckTransform.AngularVelocityRadPerSec, arm));
        Vector3 centripetalLocal = deckTransform.WorldToLocalDirection(centripetalWorld);

        if (crew.LocalBody.IsGrounded)
        {
            crew.LocalBody.Velocity.X += (localGravity.X - centripetalLocal.X * 0.25f) * dt;
            crew.LocalBody.Velocity.Z += (localGravity.Z - centripetalLocal.Z * 0.25f) * dt;
        }

        float baseSpeed = input.MoveSpeedMps > 0.0f ? input.MoveSpeedMps : KinematicInput.DefaultMoveSpeed;
        float fatigueSpeedScale = 1.0f - (0.35f * Math.Clamp(crew.Fatigue01, 0.0f, 1.0f));
        float effectiveSpeed = baseSpeed * fatigueSpeedScale;

        var kinInput = new KinematicInput(
            input.LocalMoveDirection,
            jump: input.Jump != 0,
            dive: false,
            moveSpeed: effectiveSpeed,
            jumpVelocity: KinematicInput.DefaultJumpVelocity,
            gravity: normalGravity,
            terminalVelocity: KinematicInput.DefaultTerminalVelocity);

        AabbVoxelCollider.Step(deckVolume, ref crew.LocalBody, in kinInput);

        // Continuous deck stability metric derived from deck tilt & angular velocity.
        Vector3 deckUp = deckTransform.LocalToWorldDirection(Vector3.UnitY);
        float upright01 = Math.Clamp(deckUp.Y, 0.0f, 1.0f);
        float spinPenalty = Math.Clamp(deckTransform.AngularVelocityRadPerSec.Length() * 0.15f, 0.0f, 0.5f);
        crew.BoardingStability01 = Math.Clamp(upright01 - spinPenalty, 0.05f, 1.0f);

        // Disembark cleanly if crew falls below the ship's keel (e.g., through a breached hull cell).
        if (crew.LocalBody.Position.Y < -2.0f)
        {
            crew.IsBoarded = 0;
            crew.IsAssignedToStation = 0;
            crew.ActiveStationId = 0U;
        }

        crew.WorldPosition = deckTransform.LocalToWorldPoint(crew.LocalBody.Position);
        crew.WorldVelocity = deckTransform.ComputeDeckPointWorldVelocity(crew.LocalBody.Position)
            + deckTransform.LocalToWorldDirection(crew.LocalBody.Velocity);
        _ = microTickIndex;
    }

    /// <summary>
    /// Advances all boarded crew collisions, station interactions, continuous fatigue/pressure curves,
    /// and vehicle propulsion for one fixed 60 Hz micro-tick with 0B steady-state GC.
    /// </summary>
    public AirshipAggregateControlOutput Tick(
        ulong microTickIndex,
        Vector3 windVelocity,
        float seaLevelY = 0.0f,
        IVoxelVolume? externalDeckVolume = null)
    {
        if (!_initialized)
        {
            InitializeDefaultStations(_deckTransform.WorldCenter);
        }

        const float dt = SimulationConstants.FixedMicroDeltaTime;
        IVoxelVolume deckVol = externalDeckVolume ?? DeckVolume;
        Span<CrewMemberDeckState> crewSpan = _crew.AsSpan();
        Span<CrewStationState> stations = _stations.AsSpan();

        // 1. Step crew collision in deck-local frame & process station toggle/maintenance.
        int boardedCount = 0;
        for (int i = 0; i < crewSpan.Length; i++)
        {
            ref CrewMemberDeckState member = ref crewSpan[i];
            if (member.IsBoarded == 0) continue;

            boardedCount++;
            ref CrewDeckControlInput input = ref _crewInputs[i];
            StepDeckCrewCollision(deckVol, in _deckTransform, ref member, in input, microTickIndex);

            if (member.IsBoarded == 0)
            {
                boardedCount--;
                ReleaseCrewInternal(member.CrewId, ref member, stations);
                continue;
            }

            if (input.InteractStation != 0)
            {
                input.InteractStation = 0; // Edge-consume interaction request
                if (member.IsAssignedToStation != 0)
                {
                    ReleaseCrewInternal(member.CrewId, ref member, stations);
                }
                else
                {
                    TryAssignCrewToNearestStation(member.CrewId, out _);
                }
            }

            if (member.IsAssignedToStation != 0)
            {
                int stIdx = FindStationIndex(stations, member.ActiveStationId);
                if (stIdx < 0)
                {
                    member.IsAssignedToStation = 0;
                    member.ActiveStationId = 0U;
                }
                else
                {
                    float maxDist = stations[stIdx].InteractionRadiusMeters * 1.45f;
                    if (Vector3.DistanceSquared(member.LocalBody.Position, stations[stIdx].LocalPosition) > maxDist * maxDist)
                    {
                        ReleaseCrewInternal(member.CrewId, ref member, stations);
                    }
                    else
                    {
                        member.Fatigue01 = Math.Clamp(member.Fatigue01 + (0.045f * dt), 0.0f, 1.0f);
                        stations[stIdx].ControlInputSigned = Math.Clamp(input.StationControlSigned, -1.0f, 1.0f);
                        stations[stIdx].Effort01 = Math.Clamp(0.65f + (0.35f * member.BoardingStability01), 0.0f, 1.0f);
                        stations[stIdx].CrewFatigue01 = member.Fatigue01;
                        stations[stIdx].LastWorkedMicroTick = microTickIndex;
                    }
                }
            }
            else
            {
                member.Fatigue01 = Math.Clamp(member.Fatigue01 - (0.08f * dt), 0.0f, 1.0f);
            }
        }

        // 2. Integrate station actuators (continuous pressure & fatigue curves) and aggregate outputs.
        float helmSum = 0.0f;
        int helmManned = 0;
        float sailAccum = _vehicleState.SailTrim01;
        bool hasSailInput = false;
        float ballastAccum = _vehicleState.BallastFlood01;
        bool hasBallastInput = false;
        float broadsideSum = 0.0f;
        int broadsideCount = 0;
        uint firedCount = 0U;
        int mannedCount = 0;

        for (int s = 0; s < stations.Length; s++)
        {
            ref CrewStationState st = ref stations[s];
            bool manned = st.AssignedCrewId != 0UL;
            if (manned) mannedCount++;
            else
            {
                st.Effort01 = 0.0f;
                st.ControlInputSigned *= 0.92f;
                st.CrewFatigue01 = Math.Clamp(st.CrewFatigue01 - (0.08f * dt), 0.0f, 1.0f);
            }

            st.ChamberPressure01 = Math.Clamp(st.ChamberPressure01 - (0.35f * dt), 0.0f, 1.0f);

            switch (st.Role)
            {
                case StationRole.Helm:
                    if (manned)
                    {
                        helmSum += st.ControlInputSigned * st.Effort01;
                        helmManned++;
                    }
                    break;

                case StationRole.SailTrim:
                    if (manned)
                    {
                        sailAccum = Math.Clamp(sailAccum + (st.ControlInputSigned * st.Effort01 * 0.45f * dt), 0.0f, 1.0f);
                        hasSailInput = true;
                    }
                    break;

                case StationRole.Ballast:
                    if (manned)
                    {
                        ballastAccum = Math.Clamp(ballastAccum + (st.ControlInputSigned * st.Effort01 * 0.35f * dt), 0.0f, 1.0f);
                        hasBallastInput = true;
                    }
                    break;

                case StationRole.BroadsideReload:
                    broadsideCount++;
                    if (manned)
                    {
                        float fatigueMod = 1.0f - (0.55f * st.CrewFatigue01);
                        float reloadRate = 0.35f * st.Effort01 * fatigueMod * (1.0f - 0.35f * st.ChamberPressure01);
                        st.ReloadProgress01 = Math.Clamp(st.ReloadProgress01 + (reloadRate * dt), 0.0f, 1.0f);

                        int crewIdx = FindCrewIndex(st.AssignedCrewId);
                        if (crewIdx >= 0 && _crewInputs[crewIdx].FireOrTrigger != 0)
                        {
                            _crewInputs[crewIdx].FireOrTrigger = 0;
                            if (st.ReloadProgress01 >= 0.999f)
                            {
                                st.ReloadProgress01 = 0.0f;
                                st.ChamberPressure01 = 1.0f;
                                firedCount++;

                                // Recoil impulse along opposite side of deck-local cannon placement.
                                float recoilSign = st.LocalPosition.X < (_hullGrid.SizeX * 0.5f) ? 1.0f : -1.0f;
                                _vehicleState.Velocity += _deckTransform.LocalToWorldDirection(new Vector3(recoilSign * 0.45f, 0f, 0f));
                            }
                        }
                    }
                    broadsideSum += st.ReloadProgress01;
                    break;
            }
        }

        float helmTorque = helmManned > 0 ? Math.Clamp(helmSum / helmManned, -1.0f, 1.0f) : 0.0f;
        if (hasSailInput) _vehicleState.SailTrim01 = sailAccum;
        if (hasBallastInput) _vehicleState.BallastFlood01 = ballastAccum;

        // Apply Sky-Stone ballast trim modulation & helm yaw rotation.
        float yawRate = helmTorque * 0.55f;
        _deckTransform.AngularVelocityRadPerSec = new Vector3(0.0f, yawRate, 0.0f);
        if (MathF.Abs(yawRate) > 1e-5f)
        {
            Quaternion deltaYaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawRate * dt);
            _vehicleState.Orientation = Quaternion.Normalize(deltaYaw * _vehicleState.Orientation);
        }

        // Map ballast [0..1] into SkyStone ballast offset around neutral levitation equilibrium.
        float baseDryMass = MathF.Max(100.0f, _vehicleState.TotalMassKg - 1600.0f);
        float targetSkyStone = baseDryMass * (0.45f + (1.0f - _vehicleState.BallastFlood01) * 0.35f);
        _vehicleState.SkyStoneBallastKg = targetSkyStone;

        ObbVoxelVehicleEngine.StepObbVehicleTick(
            ref _vehicleState,
            oceanField: null,
            seaLevelY: seaLevelY,
            windVelocity: windVelocity,
            microTickIndex: microTickIndex,
            dt: dt);

        _deckTransform.WorldCenter = _vehicleState.Center;
        _deckTransform.Orientation = _vehicleState.Orientation;
        _deckTransform.LinearVelocity = _vehicleState.Velocity;

        _lastOutput = new AirshipAggregateControlOutput
        {
            HelmYawTorque01 = helmTorque,
            SailTrim01 = _vehicleState.SailTrim01,
            BallastTarget01 = _vehicleState.BallastFlood01,
            BroadsideReadyRatio01 = broadsideCount > 0 ? broadsideSum / broadsideCount : 0.0f,
            BroadsidesFiredThisTick = firedCount,
            MannedStationCount = mannedCount,
            BoardedCrewCount = boardedCount,
        };
        return _lastOutput;
    }

    private int FindCrewIndex(ulong crewId)
    {
        ReadOnlySpan<CrewMemberDeckState> span = _crew.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].CrewId == crewId) return i;
        }
        return -1;
    }

    private static int FindStationIndex(Span<CrewStationState> stations, uint stationId)
    {
        for (int i = 0; i < stations.Length; i++)
        {
            if (stations[i].StationId == stationId) return i;
        }
        return -1;
    }

    private static bool ReleaseCrewInternal(ulong crewId, ref CrewMemberDeckState crew, Span<CrewStationState> stations)
    {
        bool released = false;
        for (int i = 0; i < stations.Length; i++)
        {
            if (stations[i].AssignedCrewId == crewId)
            {
                stations[i].AssignedCrewId = 0UL;
                stations[i].Effort01 = 0.0f;
                released = true;
            }
        }

        if (crew.IsAssignedToStation != 0 || crew.ActiveStationId != 0U)
        {
            crew.IsAssignedToStation = 0;
            crew.ActiveStationId = 0U;
            released = true;
        }

        return released;
    }

    private static ObbVehicleHullGrid CreateDefaultAirshipHull() => new(7, 3, 15, MaterialId.WoodOak);

    private static ObbVehicleState CreateDefaultVehicleState(Vector3 center, ObbVehicleHullGrid hull)
    {
        int intact = hull.CountIntactVoxels();
        return new ObbVehicleState
        {
            VehicleId = 1U,
            Kind = ObbVoxelVehicleKind.SkyAirship,
            Center = center,
            Orientation = Quaternion.Identity,
            Velocity = Vector3.Zero,
            HalfExtents = new Vector3(hull.SizeX * 0.5f, hull.SizeY * 0.5f, hull.SizeZ * 0.5f),
            TotalMassKg = 4800.0f,
            SkyStoneBallastKg = 1900.0f,
            BallastFlood01 = 0.5f,
            BreachFlood01 = 0.0f,
            SailTrim01 = 0.5f,
            CurrentPressureMPa = 0.101325f,
            MaxCrushPressureMPa = 2.5f,
            IntactVoxelCount = intact,
            InitialVoxelCount = intact,
            IsSinking = 0,
            IsCrushed = 0,
        };
    }
}
