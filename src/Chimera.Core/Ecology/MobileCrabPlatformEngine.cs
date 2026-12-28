using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;

namespace Chimera.Core.Ecology;

/// <summary>
/// Unmanaged per-leg articulated kinematic state for a Giant Roaming Crab platform.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CrabLegStepState
{
    public Vector3 LocalHipOffset;
    public Vector3 FootWorldPos;
    public Vector3 SwingStartWorld;
    public Vector3 SwingTargetWorld;
    public float PhaseOffset01;
    public float SwingProgress01;
    public float StepHeightMeters;
    public float Traction01;
    public byte IsRightSide;
    public byte IsPlanted;
    public byte GaitGroup;
    public byte LegIndex;
}

/// <summary>
/// Fixed inline buffer for crab leg world hips/feet in snapshots (zero heap allocation).
/// </summary>
[InlineArray(MobileCrabPlatformEngine.MaxLegs)]
public struct CrabPlatformLegVecBuffer
{
    private Vector3 _element0;
}

/// <summary>
/// Unmanaged 60 Hz snapshot of <see cref="MobileCrabPlatformEngine"/> for lock-free thread handoff.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MobileCrabPlatformSnapshot
{
    public ulong MicroTick;
    public Vector3 BodyCenterWorld;
    public Vector3 CarapaceOriginWorld;
    public Quaternion Orientation;
    public Vector3 Velocity;
    public float HeadingRad;
    public float PitchRad;
    public float RollRad;
    public float GaitPhase01;
    public float LegLengthMeters;
    public float TotalCarapaceMassKg;
    public float Traction01;
    public int DeckWidth;
    public int DeckLength;
    public int SolidVoxelCount;
    public int CarvedBrickCount;
    public int EditVersion;
    public int LegCount;
    public int PlantedFootCount;
    public ushort PlantedMask;
    public byte IsMoving;
    public byte IsBlocked;
    public CrabPlatformLegVecBuffer HipsWorld;
    public CrabPlatformLegVecBuffer FeetWorld;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool IsLegPlanted(int index) => (uint)index < (uint)LegCount && (PlantedMask & (1 << index)) != 0;
}

/// <summary>
/// Pure C# articulated Giant Roaming Crab carrying a local buildable <see cref="VoxelChunk"/> and
/// 12.5 cm <see cref="MicroVoxelBrick8x8x8"/> carapace platform grid.
/// <para>
/// Supports voxel placement/removal and 12.5 cm micro-voxel sculpting directly on the moving carapace,
/// exact rigid <see cref="LocalToWorld"/> / <see cref="WorldToLocal"/> transforms, and deterministic 60 Hz
/// alternating leg-stepping kinematics over <see cref="IVoxelVolume"/> / <see cref="GeologicalStratigraphyGenerator"/>
/// terrain with zero steady-state heap allocations.
/// </para>
/// </summary>
public sealed class MobileCrabPlatformEngine
{
    public const int MaxLegs = GiantCrabWalker.MaxLegs;
    public const int CarapaceFloorY = 1;
    public const int MaxBuildHeight = VoxelChunk.SizeY - 1;
    private const float FixedDt = SimulationConstants.FixedMicroDeltaTime;
    private const float SwingLiftFraction = 0.28f;
    public const float MaxLegReachRatio = GiantCrabWalker.MaxLegReachRatio;

    private readonly GiantCrabSettings _settings;
    private readonly CrabLegStepState[] _legs = new CrabLegStepState[MaxLegs];
    private readonly MicroVoxelBrick8x8x8[] _microBricks = new MicroVoxelBrick8x8x8[VoxelChunk.TotalVoxels];
    private readonly byte[] _hasCustomMicroBrick = new byte[VoxelChunk.TotalVoxels];
    private readonly Vector3 _homeAnchorWorld;
    private Chimera.Core.MathEngine.DeterministicPrng _prng;

    private float _gaitPhase01;
    private float _pitchRad;
    private float _rollRad;
    private float _verticalVelMs;
    private float _pitchVelRadS;
    private float _rollVelRadS;
    private Vector2 _horizontalVelXZ;
    private double _massKg;
    private int _carvedBrickCount;
    private Vector3 _roamingTargetWorld;
    private bool _hasRoamingTarget;
    private ulong _nextWaypointTick;
    private bool _isDirectSteering;
    private bool _directHasTargetHeading;
    private float _directThrottle;
    private float _directTurnInput;
    private float _directTargetHeadingRad;
    private int _cliffAvoidTurnSign = 1;
    private MobileCrabPlatformSnapshot _snapshot;

    public VoxelChunk CarapaceChunk { get; }
    public int DeckWidth { get; }
    public int DeckLength { get; }
    public int LegCount { get; }
    public float LegLengthMeters { get; }
    public float StrideLengthMeters { get; }
    public float BaseSpeedMs { get; }
    public float BodyClearanceMeters => _settings.BodyClearanceRatio * LegLengthMeters;
    public Vector3 CarapacePivotLocal { get; }

    public Vector3 BodyCenterWorld { get; private set; }
    public Quaternion Orientation { get; private set; } = Quaternion.Identity;
    public Vector3 Velocity { get; private set; }
    public float HeadingRad { get; private set; }
    public float TotalCarapaceMassKg => (float)_massKg;
    public int CarvedBrickCount => _carvedBrickCount;
    public int EditVersion { get; private set; }
    public bool IsBlocked { get; private set; }
    public int PlantedFootCount { get; private set; }
    public float Traction01 { get; private set; }
    public bool IsDirectSteering => _isDirectSteering;

    public ReadOnlySpan<CrabLegStepState> Legs => _legs.AsSpan(0, LegCount);
    public ref readonly MobileCrabPlatformSnapshot CurrentSnapshot => ref _snapshot;

    public MobileCrabPlatformEngine(
        ulong seed,
        Vector3 startBodyCenterWorld,
        float startHeadingRad = 0f,
        ContinuousParameterBank? sliderBank = null,
        IVoxelVolume? world = null,
        GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        var bank = sliderBank ?? new ContinuousParameterBank();
        _settings = GiantCrabSettings.FromBank(bank);

        DeckWidth = Math.Clamp((int)MathF.Round(bank.GetSliderValue(SliderId.CrabDeckWidth)), 4, VoxelChunk.SizeX - 2);
        DeckLength = Math.Clamp((int)MathF.Round(bank.GetSliderValue(SliderId.CrabDeckLength)), 4, VoxelChunk.SizeZ - 2);
        LegCount = Math.Clamp(_settings.LegCount, 4, MaxLegs);
        LegLengthMeters = MathF.Max(2.0f, _settings.LegLengthRatio * DeckWidth);
        StrideLengthMeters = MathF.Max(0.8f, _settings.StrideRatio * LegLengthMeters);
        BaseSpeedMs = MathF.Sqrt(MathF.Max(0.05f, _settings.FroudeNumber) * MathF.Max(1.0f, _settings.GravityMs2) * LegLengthMeters);

        CarapaceChunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        CarapacePivotLocal = new Vector3(DeckWidth * 0.5f + 1.0f, CarapaceFloorY, DeckLength * 0.5f + 1.0f);

        _prng = new Chimera.Core.MathEngine.DeterministicPrng(seed ^ 0x43524142504C4154UL);
        _homeAnchorWorld = startBodyCenterWorld;
        BodyCenterWorld = startBodyCenterWorld;
        HeadingRad = WrapAngle(startHeadingRad);
        Orientation = Quaternion.CreateFromYawPitchRoll(HeadingRad, 0f, 0f);

        BuildInitialCarapacePlatform();
        InitializeLegs(world, stratigraphy);
        EvaluatePlantedFootTraction(world, stratigraphy, allowGroundLossUnplant: false);
        PickNextAutonomousWaypoint(0UL);
        CaptureSnapshot(0UL);
    }

    /// <summary>Transforms a local carapace-grid coordinate into world space.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 LocalToWorld(Vector3 localPoint)
    {
        return BodyCenterWorld + Vector3.Transform(localPoint - CarapacePivotLocal, Orientation);
    }

    /// <summary>Transforms a world-space coordinate into the local carapace-grid frame.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 WorldToLocal(Vector3 worldPoint)
    {
        return Vector3.Transform(worldPoint - BodyCenterWorld, Quaternion.Conjugate(Orientation)) + CarapacePivotLocal;
    }

    /// <summary>Returns the world-space position of local chunk origin (0,0,0) and rigid orientation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void GetCarapaceTransform(out Vector3 originWorld, out Quaternion orientation)
    {
        originWorld = LocalToWorld(Vector3.Zero);
        orientation = Orientation;
    }

    /// <summary>Sets a world-space navigation target for the roaming crab platform.</summary>
    public void SetRoamingTarget(Vector3 worldTarget)
    {
        _roamingTargetWorld = worldTarget;
        _hasRoamingTarget = true;
    }

    /// <summary>Clears any explicit navigation target so the crab resumes autonomous deterministic roaming.</summary>
    public void ClearRoamingTarget()
    {
        _hasRoamingTarget = false;
    }

    /// <summary>Engages player direct throttle [-1, 1] and normalized turn rate [-1, 1] steering.</summary>
    public void SetDirectSteer(float throttle01, float turnRate01)
    {
        _isDirectSteering = true;
        _directHasTargetHeading = false;
        _directThrottle = Math.Clamp(throttle01, -1f, 1f);
        _directTurnInput = Math.Clamp(turnRate01, -1f, 1f);
    }

    /// <summary>Engages player direct steering toward a world heading (radians) with signed throttle [-1, 1].</summary>
    public void SetDirectSteerDirection(float throttle01, float targetHeadingRad)
    {
        _isDirectSteering = true;
        _directHasTargetHeading = true;
        _directThrottle = Math.Clamp(throttle01, -1f, 1f);
        _directTargetHeadingRad = WrapAngle(targetHeadingRad);
        _directTurnInput = 0f;
    }

    /// <summary>Releases player direct steering so autonomous roaming resumes.</summary>
    public void ClearDirectSteer()
    {
        _isDirectSteering = false;
        _directHasTargetHeading = false;
        _directThrottle = 0f;
        _directTurnInput = 0f;
    }

    /// <summary>Places an architectural or organic voxel on the moving carapace local grid.</summary>
    public bool TryPlaceCarapaceVoxel(
        int localX,
        int localY,
        int localZ,
        MaterialId material,
        ushort temperatureK = Voxel.StandardRoomTemperatureK,
        bool architectural = true)
    {
        if (material == MaterialId.None || !VoxelChunk.IsInBounds(localX, localY, localZ) || localY > MaxBuildHeight)
        {
            return false;
        }

        Voxel next = architectural
            ? Voxel.CreateArchitectural(material, temperatureK).WithPlayerBuilt()
            : Voxel.CreateSolid(material, temperatureK).WithPlayerBuilt();

        return SetCarapaceVoxelInternal(localX, localY, localZ, in next);
    }

    /// <summary>Removes a buildable voxel from the moving carapace local grid (preserving base spine core).</summary>
    public bool TryRemoveCarapaceVoxel(int localX, int localY, int localZ)
    {
        if (!VoxelChunk.IsInBounds(localX, localY, localZ) || localY <= CarapaceFloorY)
        {
            return false;
        }

        Voxel existing = CarapaceChunk.GetVoxel(localX, localY, localZ);
        if (existing.IsAir)
        {
            return false;
        }

        return SetCarapaceVoxelInternal(localX, localY, localZ, in Voxel.Air);
    }

    /// <summary>Places a voxel using a world-space position projected into the moving carapace grid.</summary>
    public bool TryPlaceCarapaceVoxelWorld(
        Vector3 worldPos,
        MaterialId material,
        ushort temperatureK = Voxel.StandardRoomTemperatureK)
    {
        Vector3 local = WorldToLocal(worldPos);
        int lx = (int)MathF.Floor(local.X);
        int ly = (int)MathF.Floor(local.Y);
        int lz = (int)MathF.Floor(local.Z);
        return TryPlaceCarapaceVoxel(lx, ly, lz, material, temperatureK);
    }

    /// <summary>Removes a voxel using a world-space position projected into the moving carapace grid.</summary>
    public bool TryRemoveCarapaceVoxelWorld(Vector3 worldPos)
    {
        Vector3 local = WorldToLocal(worldPos);
        int lx = (int)MathF.Floor(local.X);
        int ly = (int)MathF.Floor(local.Y);
        int lz = (int)MathF.Floor(local.Z);
        return TryRemoveCarapaceVoxel(lx, ly, lz);
    }

    /// <summary>
    /// Edits a single 12.5 cm sub-voxel inside a carapace <see cref="MicroVoxelBrick8x8x8"/> cell (0 GC allocations).
    /// </summary>
    public bool TrySetCarapaceMicroVoxel(
        int localX,
        int localY,
        int localZ,
        int subX,
        int subY,
        int subZ,
        bool solid,
        MaterialId fallbackMaterial = MaterialId.WoodOak)
    {
        if (!VoxelChunk.IsInBounds(localX, localY, localZ) ||
            (uint)subX >= 8u || (uint)subY >= 8u || (uint)subZ >= 8u)
        {
            return false;
        }

        int idx = VoxelChunk.GetIndex(localX, localY, localZ);
        Voxel cell = CarapaceChunk.GetVoxel(localX, localY, localZ);

        if (cell.IsAir)
        {
            if (!solid || fallbackMaterial == MaterialId.None)
            {
                return false;
            }

            cell = Voxel.CreateArchitectural(fallbackMaterial).WithMicroCarved();
            CarapaceChunk.SetVoxel(localX, localY, localZ, in cell);
            _microBricks[idx] = MicroVoxelBrick8x8x8.Empty;
            _hasCustomMicroBrick[idx] = 1;
            _carvedBrickCount++;
            _massKg += GetVoxelFullMassKg(fallbackMaterial) * (1.0 / MicroVoxelBrick8x8x8.TotalSubVoxels);
            _microBricks[idx].SetSubVoxel(subX, subY, subZ, true);
            EditVersion++;
            CarapaceChunk.IsDirty = true;
            return true;
        }

        double oldFraction = _hasCustomMicroBrick[idx] != 0 ? _microBricks[idx].MassFraction : 1.0;
        if (_hasCustomMicroBrick[idx] == 0)
        {
            _microBricks[idx] = MicroVoxelBrick8x8x8.Full;
            _hasCustomMicroBrick[idx] = 1;
            _carvedBrickCount++;
        }

        bool wasSolid = _microBricks[idx].GetSubVoxel(subX, subY, subZ);
        if (wasSolid == solid)
        {
            return false;
        }

        _microBricks[idx].SetSubVoxel(subX, subY, subZ, solid);

        if (_microBricks[idx].IsEmpty)
        {
            _hasCustomMicroBrick[idx] = 0;
            _carvedBrickCount = Math.Max(0, _carvedBrickCount - 1);
            CarapaceChunk.SetVoxel(localX, localY, localZ, in Voxel.Air);
            _massKg = Math.Max(0.0, _massKg - GetVoxelFullMassKg(cell.Material) * oldFraction);
        }
        else if (_microBricks[idx].IsFull)
        {
            _hasCustomMicroBrick[idx] = 0;
            _carvedBrickCount = Math.Max(0, _carvedBrickCount - 1);
            Voxel restored = new(cell.Material, cell.TemperatureK, cell.Bioluminescence, cell.Flags & ~VoxelFlags.MicroCarved, cell.LightLevel, cell.FluidVolume, cell.Sliders);
            CarapaceChunk.SetVoxel(localX, localY, localZ, in restored);
            _massKg += GetVoxelFullMassKg(cell.Material) * (1.0 - oldFraction);
        }
        else
        {
            if (!cell.IsMicroCarved)
            {
                Voxel carved = cell.WithMicroCarved();
                CarapaceChunk.SetVoxel(localX, localY, localZ, in carved);
            }
            double newFraction = _microBricks[idx].MassFraction;
            _massKg = Math.Max(0.0, _massKg + GetVoxelFullMassKg(cell.Material) * (newFraction - oldFraction));
        }

        EditVersion++;
        CarapaceChunk.IsDirty = true;
        return true;
    }

    /// <summary>Reads the custom 8x8x8 micro-voxel brick at a carapace local cell, if carved.</summary>
    public bool TryGetCarapaceMicroBrick(int localX, int localY, int localZ, out MicroVoxelBrick8x8x8 brick)
    {
        if (!VoxelChunk.IsInBounds(localX, localY, localZ))
        {
            brick = default;
            return false;
        }

        int idx = VoxelChunk.GetIndex(localX, localY, localZ);
        if (_hasCustomMicroBrick[idx] != 0)
        {
            brick = _microBricks[idx];
            return true;
        }

        brick = default;
        return false;
    }

    /// <summary>
    /// Synchronizes any carved 12.5 cm micro-bricks into a <see cref="CopyOnWriteMicroBrickPool"/> for remeshing.
    /// Called only when <see cref="EditVersion"/> changes.
    /// </summary>
    public void SyncCarvedBricksToPool(CopyOnWriteMicroBrickPool targetPool)
    {
        ArgumentNullException.ThrowIfNull(targetPool);
        for (int y = 0; y < VoxelChunk.SizeY; y++)
        {
            for (int z = 0; z < VoxelChunk.SizeZ; z++)
            {
                for (int x = 0; x < VoxelChunk.SizeX; x++)
                {
                    int idx = VoxelChunk.GetIndex(x, y, z);
                    Voxel cell = CarapaceChunk.GetVoxel(x, y, z);
                    if (_hasCustomMicroBrick[idx] != 0 && !cell.IsAir)
                    {
                        targetPool.UpdateBrick(x, y, z, in _microBricks[idx], cell.Material);
                    }
                    else
                    {
                        targetPool.UpdateBrick(x, y, z, MicroVoxelBrick8x8x8.Empty, MaterialId.None);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Advances the giant crab platform and articulated leg-stepping kinematics by one deterministic 60 Hz micro-tick.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void Step(ulong microTick, IVoxelVolume? world = null, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        // 1. Evaluate planted foot-ground contact & Coulomb slope grip before computing travel traction
        EvaluatePlantedFootTraction(world, stratigraphy, allowGroundLossUnplant: true);

        bool wantsMove = false;
        float payloadFactor = Math.Clamp(1.0f - ((float)_massKg / 450_000.0f), 0.35f, 1.0f);
        float maxTurnRate = 0.85f;
        float targetTurnRate = 0f;
        Vector2 desiredVelXZ = Vector2.Zero;

        if (_isDirectSteering)
        {
            wantsMove = MathF.Abs(_directThrottle) > 0.01f || MathF.Abs(_directTurnInput) > 0.01f || _directHasTargetHeading;
            if (_directHasTargetHeading)
            {
                float headingDelta = WrapAngle(_directTargetHeadingRad - HeadingRad);
                targetTurnRate = Math.Clamp(headingDelta / FixedDt, -maxTurnRate, maxTurnRate);
                float alignFactor = Math.Clamp(MathF.Cos(headingDelta), 0.20f, 1.0f);
                Vector2 fwd2 = new(MathF.Sin(HeadingRad), MathF.Cos(HeadingRad));
                desiredVelXZ = fwd2 * (BaseSpeedMs * payloadFactor * _directThrottle * alignFactor);
            }
            else
            {
                targetTurnRate = _directTurnInput * maxTurnRate;
                Vector2 fwd2 = new(MathF.Sin(HeadingRad), MathF.Cos(HeadingRad));
                desiredVelXZ = fwd2 * (BaseSpeedMs * payloadFactor * _directThrottle);
            }
        }
        else
        {
            if (!_hasRoamingTarget && microTick >= _nextWaypointTick)
            {
                PickNextAutonomousWaypoint(microTick);
            }

            Vector3 target = _roamingTargetWorld;
            Vector2 toTarget = new(target.X - BodyCenterWorld.X, target.Z - BodyCenterWorld.Z);
            float distSq = toTarget.LengthSquared();
            float arrivalSq = StrideLengthMeters * StrideLengthMeters;

            wantsMove = distSq > arrivalSq;
            if (!wantsMove && !_hasRoamingTarget)
            {
                PickNextAutonomousWaypoint(microTick);
                target = _roamingTargetWorld;
                toTarget = new Vector2(target.X - BodyCenterWorld.X, target.Z - BodyCenterWorld.Z);
                distSq = toTarget.LengthSquared();
                wantsMove = distSq > arrivalSq;
            }
            else if (!wantsMove && _hasRoamingTarget)
            {
                _hasRoamingTarget = false;
            }

            if (wantsMove)
            {
                float desiredHeading = MathF.Atan2(toTarget.X, toTarget.Y);
                float headingDelta = WrapAngle(desiredHeading - HeadingRad);
                targetTurnRate = Math.Clamp(headingDelta / FixedDt, -maxTurnRate * 0.85f, maxTurnRate * 0.85f);
                float alignFactor = Math.Clamp(MathF.Cos(headingDelta), 0.18f, 1.0f);
                Vector2 fwd2 = new(MathF.Sin(HeadingRad), MathF.Cos(HeadingRad));
                desiredVelXZ = fwd2 * (BaseSpeedMs * payloadFactor * alignFactor);
            }
        }

        // Apply traction authority & damp body velocity when < 2 feet are planted
        float tractionAuthority;
        if (PlantedFootCount < 2)
        {
            tractionAuthority = 0f;
            _horizontalVelXZ *= MathF.Exp(-10.0f * FixedDt);
            if (_horizontalVelXZ.LengthSquared() < 1e-4f) _horizontalVelXZ = Vector2.Zero;
            targetTurnRate *= 0.25f;
        }
        else
        {
            float supportFactor = PlantedFootCount == 2 ? 0.55f : 1.0f;
            tractionAuthority = supportFactor * Math.Clamp(0.25f + 0.75f * Traction01, 0.20f, 1.0f);
            float accelRate = wantsMove ? (9.0f * MathF.Max(0.25f, Traction01)) : 12.0f;
            float alpha = Math.Clamp(accelRate * FixedDt, 0f, 1f);
            _horizontalVelXZ = Vector2.Lerp(_horizontalVelXZ, desiredVelXZ * tractionAuthority, alpha);
            if (!wantsMove && _horizontalVelXZ.LengthSquared() < 1e-4f) _horizontalVelXZ = Vector2.Zero;
        }

        HeadingRad = WrapAngle(HeadingRad + targetTurnRate * FixedDt);
        Vector3 forwardXZ = new(MathF.Sin(HeadingRad), 0f, MathF.Cos(HeadingRad));
        Vector3 horizontalStep = new(_horizontalVelXZ.X * FixedDt, 0f, _horizontalVelXZ.Y * FixedDt);

        float cycleSeconds = MathF.Max(0.4f, (StrideLengthMeters * 2.0f) / MathF.Max(0.25f, BaseSpeedMs));
        if (wantsMove || _horizontalVelXZ.LengthSquared() > 0.04f)
        {
            _gaitPhase01 = (_gaitPhase01 + (FixedDt / cycleSeconds)) % 1.0f;
        }

        StepArticulatedLegs(wantsMove || _horizontalVelXZ.LengthSquared() > 0.04f, horizontalStep, cycleSeconds, world, stratigraphy);
        EvaluatePlantedFootTraction(world, stratigraphy, allowGroundLossUnplant: false);

        // Evaluate least-squares plane of planted feet for natural terrain-conforming carapace tilt
        float sumY = 0f, sumX = 0f, sumZ = 0f;
        int plantedCount = 0;
        for (int i = 0; i < LegCount; i++)
        {
            if (_legs[i].IsPlanted != 0)
            {
                sumY += _legs[i].FootWorldPos.Y;
                sumX += _legs[i].FootWorldPos.X;
                sumZ += _legs[i].FootWorldPos.Z;
                plantedCount++;
            }
        }

        if (plantedCount == 0)
        {
            for (int i = 0; i < LegCount; i++)
            {
                sumY += _legs[i].FootWorldPos.Y;
                sumX += _legs[i].FootWorldPos.X;
                sumZ += _legs[i].FootWorldPos.Z;
            }
            plantedCount = LegCount;
        }

        float meanFootY = sumY / plantedCount;
        float meanX = sumX / plantedCount;
        float meanZ = sumZ / plantedCount;

        // Compute world slope along forward and right axes of the crab
        float covFwd = 0f, varFwd = 0f, covRight = 0f, varRight = 0f;
        Vector3 rightXZ = new(forwardXZ.Z, 0f, -forwardXZ.X);
        for (int i = 0; i < LegCount; i++)
        {
            if (_legs[i].IsPlanted == 0 && plantedCount < LegCount) continue;
            float dx = _legs[i].FootWorldPos.X - meanX;
            float dy = _legs[i].FootWorldPos.Y - meanFootY;
            float dz = _legs[i].FootWorldPos.Z - meanZ;
            float pf = dx * forwardXZ.X + dz * forwardXZ.Z;
            float pr = dx * rightXZ.X + dz * rightXZ.Z;
            covFwd += pf * dy;
            varFwd += pf * pf;
            covRight += pr * dy;
            varRight += pr * pr;
        }

        float maxTilt = _settings.MaxDeckTiltRadians;
        float targetPitch = varFwd > 1e-3f ? Math.Clamp(-MathF.Atan(covFwd / varFwd), -maxTilt, maxTilt) : 0f;
        float targetRoll = varRight > 1e-3f ? Math.Clamp(MathF.Atan(covRight / varRight), -maxTilt, maxTilt) : 0f;

        // Critically damped spring suspension on carapace height & tilt
        const float omega = 8.0f;
        float targetBodyY = meanFootY + BodyClearanceMeters;
        float accY = (targetBodyY - BodyCenterWorld.Y) * (omega * omega) - (2.0f * omega * _verticalVelMs);
        _verticalVelMs += accY * FixedDt;

        float accPitch = (targetPitch - _pitchRad) * (omega * omega) - (2.0f * omega * _pitchVelRadS);
        _pitchVelRadS += accPitch * FixedDt;
        _pitchRad = Math.Clamp(_pitchRad + _pitchVelRadS * FixedDt, -maxTilt, maxTilt);

        float accRoll = (targetRoll - _rollRad) * (omega * omega) - (2.0f * omega * _rollVelRadS);
        _rollVelRadS += accRoll * FixedDt;
        _rollRad = Math.Clamp(_rollRad + _rollVelRadS * FixedDt, -maxTilt, maxTilt);

        // Verify terrain headroom before advancing horizontally
        Vector3 candidateBody = new(
            BodyCenterWorld.X + horizontalStep.X,
            BodyCenterWorld.Y + _verticalVelMs * FixedDt,
            BodyCenterWorld.Z + horizontalStep.Z);

        float groundBelowCenter = SampleGroundTopY(world, stratigraphy, candidateBody.X, candidateBody.Z, candidateBody.Y + 4.0f);
        if (candidateBody.Y < groundBelowCenter + 1.15f)
        {
            candidateBody.Y = groundBelowCenter + 1.15f;
            _verticalVelMs = MathF.Max(0f, _verticalVelMs);
        }

        bool blocked = _horizontalVelXZ.LengthSquared() > 1e-4f &&
            IsPathBlockedByCliff(world, stratigraphy, candidateBody.X, candidateBody.Y, candidateBody.Z, _horizontalVelXZ);
        IsBlocked = blocked;
        if (blocked)
        {
            // Smoothly damp forward velocity and pivot consistently when facing a sheer cliff
            _horizontalVelXZ *= MathF.Exp(-12.0f * FixedDt);
            if (_horizontalVelXZ.LengthSquared() < 1e-4f) _horizontalVelXZ = Vector2.Zero;
            if (!_isDirectSteering)
            {
                HeadingRad = WrapAngle(HeadingRad + _cliffAvoidTurnSign * 0.85f * FixedDt);
            }
            Velocity = new Vector3(_horizontalVelXZ.X, _verticalVelMs, _horizontalVelXZ.Y);
            BodyCenterWorld = new Vector3(BodyCenterWorld.X, candidateBody.Y, BodyCenterWorld.Z);
        }
        else
        {
            Velocity = new Vector3(_horizontalVelXZ.X, _verticalVelMs, _horizontalVelXZ.Y);
            BodyCenterWorld = candidateBody;
        }

        Orientation = Quaternion.CreateFromYawPitchRoll(HeadingRad, _pitchRad, _rollRad);
        CaptureSnapshot(microTick + 1);
    }

    private void StepArticulatedLegs(
        bool isMoving,
        Vector3 bodyDeltaXZ,
        float cycleSeconds,
        IVoxelVolume? world,
        GeologicalStratigraphyGenerator? stratigraphy)
    {
        float duty = _settings.DutyFactor;
        float swingSpan = MathF.Max(0.05f, 1.0f - duty);
        float swingDuration = MathF.Max(FixedDt, swingSpan * cycleSeconds);
        float maxReach = LegLengthMeters * MaxLegReachRatio;
        float maxReachSq = maxReach * maxReach;
        float recoveryReachSq = (0.88f * maxReach) * (0.88f * maxReach);
        float idleRecoverySq = (0.75f * StrideLengthMeters) * (0.75f * StrideLengthMeters);
        float lateralStance = 0.55f * LegLengthMeters;
        bool hasLinearMotion = bodyDeltaXZ.LengthSquared() > 1e-6f;
        float stepAheadLead = (isMoving && hasLinearMotion) ? 0.45f * StrideLengthMeters : 0f;
        Vector3 fwdXZ = new(MathF.Sin(HeadingRad), 0f, MathF.Cos(HeadingRad));
        Vector3 rightXZ = new(fwdXZ.Z, 0f, -fwdXZ.X);
        Vector3 moveDirXZ = hasLinearMotion
            ? Vector3.Normalize(new Vector3(bodyDeltaXZ.X, 0f, bodyDeltaXZ.Z))
            : fwdXZ;

        int minSupportFeet = Math.Max(2, (LegCount / 2) - 1);
        int currentPlanted = PlantedFootCount;

        for (int i = 0; i < LegCount; i++)
        {
            ref CrabLegStepState leg = ref _legs[i];
            Vector3 hipWorld = LocalToWorld(leg.LocalHipOffset);
            float localPhase = (_gaitPhase01 + leg.PhaseOffset01) % 1.0f;
            bool inSwingPhase = isMoving && localPhase >= duty;

            float hipToFootDistSq = Vector3.DistanceSquared(hipWorld, leg.FootWorldPos);
            bool overstretched = hipToFootDistSq > maxReachSq || hipToFootDistSq > recoveryReachSq;

            float sideSign = leg.IsRightSide != 0 ? 1.0f : -1.0f;
            float neutralX = hipWorld.X + rightXZ.X * (sideSign * lateralStance);
            float neutralZ = hipWorld.Z + rightXZ.Z * (sideSign * lateralStance);
            float neutralDistSq = ((leg.FootWorldPos.X - neutralX) * (leg.FootWorldPos.X - neutralX)) +
                                  ((leg.FootWorldPos.Z - neutralZ) * (leg.FootWorldPos.Z - neutralZ));
            bool idleRecovery = !isMoving && neutralDistSq > idleRecoverySq;

            if (leg.IsPlanted != 0)
            {
                if ((inSwingPhase || overstretched || idleRecovery) && (overstretched || currentPlanted > minSupportFeet))
                {
                    // Initiate swing to a newly probed solid voxel landing site
                    leg.IsPlanted = 0;
                    leg.Traction01 = 0f;
                    leg.SwingStartWorld = leg.FootWorldPos;
                    float lead = overstretched ? 0f : stepAheadLead;
                    float targetX = neutralX + moveDirXZ.X * lead + bodyDeltaXZ.X * 6.0f;
                    float targetZ = neutralZ + moveDirXZ.Z * lead + bodyDeltaXZ.Z * 6.0f;
                    float targetY = SampleGroundTopY(world, stratigraphy, targetX, targetZ, hipWorld.Y + LegLengthMeters * 0.6f);
                    leg.SwingTargetWorld = new Vector3(targetX, targetY, targetZ);
                    leg.SwingProgress01 = 0f;
                    leg.StepHeightMeters = MathF.Min(LegLengthMeters * SwingLiftFraction, 0.35f * LegLengthMeters);
                    currentPlanted = Math.Max(0, currentPlanted - 1);
                }
            }

            if (leg.IsPlanted == 0)
            {
                float progress = Math.Clamp(leg.SwingProgress01 + (FixedDt / swingDuration), 0f, 1f);

                leg.SwingProgress01 = progress;
                Vector3 linear = Vector3.Lerp(leg.SwingStartWorld, leg.SwingTargetWorld, SmoothStep01(progress));
                float arcLift = MathF.Sin(progress * MathF.PI) * leg.StepHeightMeters;
                leg.FootWorldPos = new Vector3(linear.X, linear.Y + arcLift, linear.Z);

                if (progress >= 0.999f)
                {
                    float finalY = SampleGroundTopY(world, stratigraphy, leg.SwingTargetWorld.X, leg.SwingTargetWorld.Z, hipWorld.Y + LegLengthMeters * 0.6f);
                    leg.FootWorldPos = new Vector3(leg.SwingTargetWorld.X, finalY, leg.SwingTargetWorld.Z);
                    leg.IsPlanted = 1;
                    leg.SwingProgress01 = 1f;
                    leg.Traction01 = EvaluateSingleFootTraction(world, stratigraphy, leg.FootWorldPos);
                    currentPlanted++;
                }
            }
        }
    }

    private void EvaluatePlantedFootTraction(
        IVoxelVolume? world,
        GeologicalStratigraphyGenerator? stratigraphy,
        bool allowGroundLossUnplant)
    {
        int planted = 0;
        float tractionSum = 0f;

        for (int i = 0; i < LegCount; i++)
        {
            ref CrabLegStepState leg = ref _legs[i];
            if (leg.IsPlanted == 0)
            {
                leg.Traction01 = 0f;
                continue;
            }

            if (world != null)
            {
                int fx = (int)MathF.Floor(leg.FootWorldPos.X);
                int fy = (int)MathF.Round(leg.FootWorldPos.Y);
                int fz = (int)MathF.Floor(leg.FootWorldPos.Z);
                bool hasGround = world.GetVoxel(fx, fy - 1, fz).IsSolid && !world.GetVoxel(fx, fy, fz).IsSolid;
                if (!hasGround && allowGroundLossUnplant)
                {
                    float newTop = SampleGroundTopY(world, stratigraphy, leg.FootWorldPos.X, leg.FootWorldPos.Z, leg.FootWorldPos.Y + 1.5f);
                    if (MathF.Abs(newTop - leg.FootWorldPos.Y) > 0.35f)
                    {
                        leg.IsPlanted = 0;
                        leg.Traction01 = 0f;
                        leg.SwingStartWorld = leg.FootWorldPos;
                        leg.SwingTargetWorld = new Vector3(leg.FootWorldPos.X, newTop, leg.FootWorldPos.Z);
                        leg.SwingProgress01 = 0f;
                        leg.StepHeightMeters = MathF.Min(LegLengthMeters * SwingLiftFraction, 0.35f * LegLengthMeters);
                        continue;
                    }
                }
            }

            float traction = EvaluateSingleFootTraction(world, stratigraphy, leg.FootWorldPos);
            leg.Traction01 = traction;
            planted++;
            tractionSum += traction;
        }

        PlantedFootCount = planted;
        Traction01 = planted > 0 ? tractionSum / planted : 0f;
    }

    private static float EvaluateSingleFootTraction(
        IVoxelVolume? world,
        GeologicalStratigraphyGenerator? stratigraphy,
        Vector3 footPos)
    {
        if (world == null && stratigraphy == null) return 1.0f;

        const float span = 1.5f;
        float hpx = SampleGroundTopY(world, stratigraphy, footPos.X + span, footPos.Z, footPos.Y + 3.0f);
        float hnx = SampleGroundTopY(world, stratigraphy, footPos.X - span, footPos.Z, footPos.Y + 3.0f);
        float hpz = SampleGroundTopY(world, stratigraphy, footPos.X, footPos.Z + span, footPos.Y + 3.0f);
        float hnz = SampleGroundTopY(world, stratigraphy, footPos.X, footPos.Z - span, footPos.Y + 3.0f);

        float dSlopeX = (hpx - hnx) / (2.0f * span);
        float dSlopeZ = (hpz - hnz) / (2.0f * span);
        Vector3 normal = Vector3.Normalize(new Vector3(-dSlopeX, 1.0f, -dSlopeZ));

        float mu = 0.85f;
        if (world != null)
        {
            int fx = (int)MathF.Floor(footPos.X);
            int fy = (int)MathF.Round(footPos.Y);
            int fz = (int)MathF.Floor(footPos.Z);
            Voxel below = world.GetVoxel(fx, fy - 1, fz);
            Voxel above = world.GetVoxel(fx, fy, fz);
            mu = below.Material switch
            {
                MaterialId.SolidIce => 0.20f,
                MaterialId.SolidSnow => 0.35f,
                MaterialId.SoilSand or MaterialId.SoilClay or MaterialId.SoilSilt => 0.55f,
                _ => MaterialRegistry.GetProperties(below.Material).Category switch
                {
                    MaterialCategory.Soil => 0.72f,
                    MaterialCategory.Organic => 0.78f,
                    MaterialCategory.Metal => 0.75f,
                    _ => 0.88f
                }
            };
            if (above.IsFluid) mu *= 0.65f;
        }

        float cosTheta = Math.Clamp(normal.Y, 0.05f, 1.0f);
        float tanTheta = MathF.Sqrt(MathF.Max(0f, 1.0f - cosTheta * cosTheta)) / cosTheta;
        float coulombReserve = Math.Clamp(1.0f - (tanTheta / MathF.Max(mu, 0.05f)), 0f, 1.0f);
        float materialGrip = Math.Clamp(mu / 0.65f, 0.18f, 1.0f);
        return Math.Clamp(cosTheta * coulombReserve * materialGrip, 0f, 1.0f);
    }

    private void BuildInitialCarapacePlatform()
    {
        int x0 = 1;
        int z0 = 1;
        int x1 = x0 + DeckWidth - 1;
        int z1 = z0 + DeckLength - 1;

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                bool isBorder = x == x0 || x == x1 || z == z0 || z == z1;
                bool isCorner = (x == x0 || x == x1) && (z == z0 || z == z1);
                if (isCorner) continue; // Tapered organic crab shell silhouette

                // Natural smooth chitin under-shell (y=0) contoured by DualContourMesher
                SetCarapaceVoxelInternal(x, 0, z, Voxel.CreateSolid(MaterialId.Bone));

                // Crisp buildable architectural deck floor (y=1)
                SetCarapaceVoxelInternal(x, CarapaceFloorY, z, Voxel.CreateArchitectural(MaterialId.WoodOak));

                // Low protective chitin/timber parapet on side edges
                if (isBorder && ((x + z) & 1) == 0)
                {
                    SetCarapaceVoxelInternal(x, CarapaceFloorY + 1, z, Voxel.CreateArchitectural(MaterialId.WoodPine));
                }
            }
        }

        // Raised dorsal carapace ridge crest at the bow
        int midX = x0 + DeckWidth / 2;
        SetCarapaceVoxelInternal(midX, CarapaceFloorY + 1, z1, Voxel.CreateSolid(MaterialId.Bone));
        SetCarapaceVoxelInternal(midX - 1, CarapaceFloorY + 1, z1, Voxel.CreateSolid(MaterialId.Bone));
    }

    private void InitializeLegs(IVoxelVolume? world, GeologicalStratigraphyGenerator? stratigraphy)
    {
        int perSide = LegCount / 2;
        float xSpan = DeckWidth * 0.48f;
        float zSpan = DeckLength * 0.72f;
        float lateralStance = 0.58f * LegLengthMeters;
        Vector3 fwdXZ = new(MathF.Sin(HeadingRad), 0f, MathF.Cos(HeadingRad));
        Vector3 rightXZ = new(fwdXZ.Z, 0f, -fwdXZ.X);

        for (int i = 0; i < LegCount; i++)
        {
            int sideIdx = i & 1; // 0 = left, 1 = right
            int pairIdx = i >> 1;
            float sideSign = sideIdx == 1 ? 1.0f : -1.0f;
            float tZ = perSide > 1 ? (pairIdx / (float)(perSide - 1)) - 0.5f : 0f;

            Vector3 localHip = CarapacePivotLocal + new Vector3(
                sideSign * xSpan,
                0.2f,
                tZ * zSpan);

            Vector3 hipWorld = LocalToWorld(localHip);
            float footX = hipWorld.X + rightXZ.X * (sideSign * lateralStance);
            float footZ = hipWorld.Z + rightXZ.Z * (sideSign * lateralStance);
            float footY = SampleGroundTopY(world, stratigraphy, footX, footZ, hipWorld.Y + 4.0f);

            byte gaitGroup = (byte)((pairIdx + sideIdx) & 1);
            _legs[i] = new CrabLegStepState
            {
                LegIndex = (byte)i,
                IsRightSide = (byte)sideIdx,
                GaitGroup = gaitGroup,
                PhaseOffset01 = gaitGroup * 0.5f + (pairIdx * 0.06f),
                LocalHipOffset = localHip,
                FootWorldPos = new Vector3(footX, footY, footZ),
                SwingStartWorld = new Vector3(footX, footY, footZ),
                SwingTargetWorld = new Vector3(footX, footY, footZ),
                IsPlanted = 1,
                SwingProgress01 = 1f,
                StepHeightMeters = LegLengthMeters * SwingLiftFraction
            };
        }
    }

    private void PickNextAutonomousWaypoint(ulong microTick)
    {
        float angle = _prng.NextFloat01() * MathF.Tau;
        float radius = 12.0f + _prng.NextFloat01() * 24.0f;
        _roamingTargetWorld = new Vector3(
            _homeAnchorWorld.X + MathF.Cos(angle) * radius,
            _homeAnchorWorld.Y,
            _homeAnchorWorld.Z + MathF.Sin(angle) * radius);
        _nextWaypointTick = microTick + (ulong)(18 * SimulationConstants.MicroTicksPerSecond);
    }

    private bool SetCarapaceVoxelInternal(int localX, int localY, int localZ, in Voxel next)
    {
        int idx = VoxelChunk.GetIndex(localX, localY, localZ);
        Voxel prev = CarapaceChunk.GetVoxel(localX, localY, localZ);

        double prevMass = prev.IsAir
            ? 0.0
            : GetVoxelFullMassKg(prev.Material) * (_hasCustomMicroBrick[idx] != 0 ? _microBricks[idx].MassFraction : 1.0);

        if (!CarapaceChunk.SetVoxel(localX, localY, localZ, in next))
        {
            return false;
        }

        if (_hasCustomMicroBrick[idx] != 0)
        {
            _hasCustomMicroBrick[idx] = 0;
            _carvedBrickCount = Math.Max(0, _carvedBrickCount - 1);
        }

        double nextMass = next.IsAir ? 0.0 : GetVoxelFullMassKg(next.Material);
        _massKg = Math.Max(0.0, _massKg - prevMass + nextMass);
        EditVersion++;
        CarapaceChunk.IsDirty = true;
        return true;
    }

    private static double GetVoxelFullMassKg(MaterialId material)
    {
        float density = MaterialRegistry.GetProperties(material).SolidDensity;
        return density > 1.0f ? density : 750.0;
    }

    private static float SampleGroundTopY(
        IVoxelVolume? world,
        GeologicalStratigraphyGenerator? stratigraphy,
        float worldX,
        float worldZ,
        float startSearchY)
    {
        if (world != null)
        {
            int ix = (int)MathF.Floor(worldX);
            int iz = (int)MathF.Floor(worldZ);
            int topY = (int)MathF.Floor(startSearchY);
            int minY = topY - 14;
            for (int y = topY; y >= minY; y--)
            {
                Voxel v = world.GetVoxel(ix, y, iz);
                if (v.IsSolid)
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

    private bool IsPathBlockedByCliff(
        IVoxelVolume? world,
        GeologicalStratigraphyGenerator? stratigraphy,
        float bodyX,
        float bodyY,
        float bodyZ,
        Vector2 travelVelXZ)
    {
        Vector2 dir = travelVelXZ.LengthSquared() > 1e-6f
            ? Vector2.Normalize(travelVelXZ)
            : new Vector2(MathF.Sin(HeadingRad), MathF.Cos(HeadingRad));
        float probeDist = DeckLength * 0.55f + 1.25f;
        float px = bodyX + dir.X * probeDist;
        float pz = bodyZ + dir.Y * probeDist;
        float aheadGroundY = SampleGroundTopY(world, stratigraphy, px, pz, bodyY + 6.0f);
        float maxStepUp = BodyClearanceMeters * 0.85f;
        if ((aheadGroundY - (bodyY - BodyClearanceMeters)) <= maxStepUp)
        {
            return false;
        }

        // Probe left/right clearance so autonomous cliff pivot chooses the lower/open side consistently
        Vector2 right = new(dir.Y, -dir.X);
        float leftY = SampleGroundTopY(world, stratigraphy, bodyX - right.X * probeDist, bodyZ - right.Y * probeDist, bodyY + 6.0f);
        float rightY = SampleGroundTopY(world, stratigraphy, bodyX + right.X * probeDist, bodyZ + right.Y * probeDist, bodyY + 6.0f);
        _cliffAvoidTurnSign = rightY < leftY ? -1 : 1;
        return true;
    }

    private void CaptureSnapshot(ulong tick)
    {
        _snapshot.MicroTick = tick;
        _snapshot.BodyCenterWorld = BodyCenterWorld;
        _snapshot.CarapaceOriginWorld = LocalToWorld(Vector3.Zero);
        _snapshot.Orientation = Orientation;
        _snapshot.Velocity = Velocity;
        _snapshot.HeadingRad = HeadingRad;
        _snapshot.PitchRad = _pitchRad;
        _snapshot.RollRad = _rollRad;
        _snapshot.GaitPhase01 = _gaitPhase01;
        _snapshot.LegLengthMeters = LegLengthMeters;
        _snapshot.TotalCarapaceMassKg = (float)_massKg;
        _snapshot.Traction01 = Traction01;
        _snapshot.DeckWidth = DeckWidth;
        _snapshot.DeckLength = DeckLength;
        _snapshot.SolidVoxelCount = CarapaceChunk.NonAirCount;
        _snapshot.CarvedBrickCount = _carvedBrickCount;
        _snapshot.EditVersion = EditVersion;
        _snapshot.LegCount = LegCount;
        _snapshot.PlantedFootCount = PlantedFootCount;
        _snapshot.IsMoving = (byte)(Velocity.X * Velocity.X + Velocity.Z * Velocity.Z > 0.01f ? 1 : 0);
        _snapshot.IsBlocked = (byte)(IsBlocked ? 1 : 0);

        ushort mask = 0;
        for (int i = 0; i < LegCount; i++)
        {
            _snapshot.HipsWorld[i] = LocalToWorld(_legs[i].LocalHipOffset);
            _snapshot.FeetWorld[i] = _legs[i].FootWorldPos;
            if (_legs[i].IsPlanted != 0)
            {
                mask |= (ushort)(1 << i);
            }
        }
        _snapshot.PlantedMask = mask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SmoothStep01(float t) => t * t * (3.0f - 2.0f * t);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float WrapAngle(float rad)
    {
        rad %= MathF.Tau;
        if (rad > MathF.PI) rad -= MathF.Tau;
        else if (rad < -MathF.PI) rad += MathF.Tau;
        return rad;
    }
}
