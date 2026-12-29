using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Navigation;

/// <summary>
/// Unmanaged acoustic echo contact record emitted by <see cref="AbyssalSoundingHornCartographyEngine"/>.
/// Strictly 0-byte steady-state GC allocation, Pack = 4, pure C# (Law I, Law V).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SoundingHornPingEcho : IEquatable<SoundingHornPingEcho>
{
    public Vector3 HitVoxelPos;
    public int AzimuthIndex;
    public int ElevationIndex;
    public float RangeMeters;
    public float AcousticReflectivity01;
    public float EchoStrength01;
    public float SoundSpeedMps;
    public float AcousticImpedanceRayl;
    public ulong PingTick;
    public MaterialId HitMaterialId;
    public byte IsSubmergedContact;
    public byte Valid;

    public readonly bool Equals(SoundingHornPingEcho other) =>
        HitVoxelPos.Equals(other.HitVoxelPos) &&
        AzimuthIndex == other.AzimuthIndex &&
        ElevationIndex == other.ElevationIndex &&
        RangeMeters.Equals(other.RangeMeters) &&
        AcousticReflectivity01.Equals(other.AcousticReflectivity01) &&
        EchoStrength01.Equals(other.EchoStrength01) &&
        SoundSpeedMps.Equals(other.SoundSpeedMps) &&
        AcousticImpedanceRayl.Equals(other.AcousticImpedanceRayl) &&
        PingTick == other.PingTick &&
        HitMaterialId == other.HitMaterialId &&
        IsSubmergedContact == other.IsSubmergedContact &&
        Valid == other.Valid;

    public override readonly bool Equals(object? obj) => obj is SoundingHornPingEcho other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(HitVoxelPos);
        hash.Add(AzimuthIndex);
        hash.Add(ElevationIndex);
        hash.Add(RangeMeters);
        hash.Add(AcousticReflectivity01);
        hash.Add(EchoStrength01);
        hash.Add(SoundSpeedMps);
        hash.Add(AcousticImpedanceRayl);
        hash.Add(PingTick);
        hash.Add(HitMaterialId);
        hash.Add(IsSubmergedContact);
        hash.Add(Valid);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Unmanaged telemetry summary frame published by <see cref="AbyssalSoundingHornCartographyEngine"/>.
/// Strictly 0-byte steady-state GC allocation, Pack = 4.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AbyssalSoundingHornSnapshotFrame : IEquatable<AbyssalSoundingHornSnapshotFrame>
{
    public Vector3 EmitterPosition;
    public Vector3 ForwardDirection;
    public Vector3 NearestContactPos;
    public ulong MicroTickIndex;
    public ulong LastPingTick;
    public ulong TotalPingsEmitted;
    public float LocalSoundSpeedMps;
    public float HydrostaticPressureKpa;
    public float SubmersionDepthMeters;
    public float MinDetectedRangeMeters;
    public float MaxDetectedRangeMeters;
    public float MeanBathymetricDepthMeters;
    public float MeanReflectivity01;
    public float PeakEchoStrength01;
    public int ActiveEchoCount;
    public int ValidBathymetryCellCount;
    public int SubmergedRayCount;
    public MaterialId NearestMaterialId;
    public byte AutoPingEnabled;
    public byte IsEmitterSubmerged;

    public readonly bool Equals(AbyssalSoundingHornSnapshotFrame other) =>
        EmitterPosition.Equals(other.EmitterPosition) &&
        ForwardDirection.Equals(other.ForwardDirection) &&
        NearestContactPos.Equals(other.NearestContactPos) &&
        MicroTickIndex == other.MicroTickIndex &&
        LastPingTick == other.LastPingTick &&
        TotalPingsEmitted == other.TotalPingsEmitted &&
        LocalSoundSpeedMps.Equals(other.LocalSoundSpeedMps) &&
        HydrostaticPressureKpa.Equals(other.HydrostaticPressureKpa) &&
        SubmersionDepthMeters.Equals(other.SubmersionDepthMeters) &&
        MinDetectedRangeMeters.Equals(other.MinDetectedRangeMeters) &&
        MaxDetectedRangeMeters.Equals(other.MaxDetectedRangeMeters) &&
        MeanBathymetricDepthMeters.Equals(other.MeanBathymetricDepthMeters) &&
        MeanReflectivity01.Equals(other.MeanReflectivity01) &&
        PeakEchoStrength01.Equals(other.PeakEchoStrength01) &&
        ActiveEchoCount == other.ActiveEchoCount &&
        ValidBathymetryCellCount == other.ValidBathymetryCellCount &&
        SubmergedRayCount == other.SubmergedRayCount &&
        NearestMaterialId == other.NearestMaterialId &&
        AutoPingEnabled == other.AutoPingEnabled &&
        IsEmitterSubmerged == other.IsEmitterSubmerged;

    public override readonly bool Equals(object? obj) => obj is AbyssalSoundingHornSnapshotFrame other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(EmitterPosition);
        hash.Add(ForwardDirection);
        hash.Add(MicroTickIndex);
        hash.Add(LastPingTick);
        hash.Add(TotalPingsEmitted);
        hash.Add(LocalSoundSpeedMps);
        hash.Add(HydrostaticPressureKpa);
        hash.Add(ActiveEchoCount);
        hash.Add(ValidBathymetryCellCount);
        hash.Add(NearestMaterialId);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Pure C# 60 Hz deterministic Abyssal Sounding Horn Cartography Engine.
/// Performs 3D Amanatides-Woo DDA acoustic raymarching through submerged <see cref="IVoxelVolume"/> cells,
/// evaluates underwater sound-speed and material echo impedance
/// via <see cref="MaterialRegistry"/>, and maintains a preallocated echo ring + 32x32 sea-floor depth grid
/// with strictly 0-byte steady-state GC allocations.
/// </summary>
public sealed class AbyssalSoundingHornCartographyEngine
{
    public const int BathymetryGridSize = 32;
    public const int BathymetryCellCount = BathymetryGridSize * BathymetryGridSize;
    public const int DefaultEchoRingCapacity = 256;
    public const int DefaultAzimuthSectors = 16;
    public const int DefaultElevationBeams = 6;
    public const float DefaultMaxRangeMeters = 64.0f;
    public const float DefaultBathymetryCellSizeMeters = 4.0f;
    public const ulong DefaultAutoPingIntervalTicks = 60UL;

    public const float AtmosphericPressureKpa = 101.325f;
    public const float SeawaterDensityKgM3 = 1025.0f;
    public const float GravityMs2 = 9.80665f;
    public const float DefaultSalinityPpt = 35.0f;
    public const float SeawaterAcousticAttenuationPerMeter = 0.0025f;
    public const float AirAcousticAttenuationPerMeter = 0.035f;
    public const float AirSoundSpeedMps = 343.0f;
    public const float EchoDecayHalfLifeSeconds = 7.5f;

    // Elevation fan angles biased downward for bathymetric floor mapping while still probing cavern ceilings.
    private static readonly float[] ElevationAnglesRad =
    {
        -68.0f * (MathF.PI / 180.0f),
        -44.0f * (MathF.PI / 180.0f),
        -22.0f * (MathF.PI / 180.0f),
        -6.0f * (MathF.PI / 180.0f),
        10.0f * (MathF.PI / 180.0f),
        30.0f * (MathF.PI / 180.0f)
    };

    private readonly SoundingHornPingEcho[] _echoRing;
    private readonly float[] _bathymetricDepthGrid = new float[BathymetryCellCount];
    private readonly float[] _bathymetricElevationGrid = new float[BathymetryCellCount];
    private readonly float[] _bathymetricReflectivityGrid = new float[BathymetryCellCount];
    private readonly float[] _bathymetricConfidenceGrid = new float[BathymetryCellCount];
    private readonly MaterialId[] _bathymetricMaterialGrid = new MaterialId[BathymetryCellCount];
    private readonly ulong[] _bathymetricPingTickGrid = new ulong[BathymetryCellCount];

    private readonly float _maxRangeMeters;
    private readonly float _bathymetryCellSizeMeters;

    private Vector3 _bathymetryOrigin;
    private bool _hasBathymetryOrigin;
    private int _seaLevelY;
    private int _echoWriteCursor;
    private int _activeEchoCount;
    private ulong _lastPingTick;
    private ulong _totalPingsEmitted;
    private ulong _autoPingIntervalTicks = DefaultAutoPingIntervalTicks;
    private bool _autoPingEnabled = true;
    private int _lastSubmergedRayCount;
    private AbyssalSoundingHornSnapshotFrame _latestFrame;
    private CausalFluxBus? _fluxBus;

    public AbyssalSoundingHornCartographyEngine(
        int echoRingCapacity = DefaultEchoRingCapacity,
        float maxRangeMeters = DefaultMaxRangeMeters,
        float bathymetryCellSizeMeters = DefaultBathymetryCellSizeMeters,
        int seaLevelY = 56)
    {
        if (echoRingCapacity <= 0) throw new ArgumentOutOfRangeException(nameof(echoRingCapacity));
        if (!float.IsFinite(maxRangeMeters) || maxRangeMeters <= 1.0f) throw new ArgumentOutOfRangeException(nameof(maxRangeMeters));
        if (!float.IsFinite(bathymetryCellSizeMeters) || bathymetryCellSizeMeters <= 0.25f) throw new ArgumentOutOfRangeException(nameof(bathymetryCellSizeMeters));

        _echoRing = new SoundingHornPingEcho[echoRingCapacity];
        _maxRangeMeters = maxRangeMeters;
        _bathymetryCellSizeMeters = bathymetryCellSizeMeters;
        _seaLevelY = seaLevelY;
    }

    public AbyssalSoundingHornSnapshotFrame LatestFrame => _latestFrame;
    public Vector3 BathymetryOrigin => _bathymetryOrigin;
    public float BathymetryCellSizeMeters => _bathymetryCellSizeMeters;
    public int SeaLevelY => _seaLevelY;
    public bool AutoPingEnabled => _autoPingEnabled;
    public int ActiveEchoCount => _activeEchoCount;
    public int EchoCapacity => _echoRing.Length;
    public ReadOnlySpan<SoundingHornPingEcho> EchoRingSpan => _echoRing;
    public ReadOnlySpan<float> BathymetricDepthGridSpan => _bathymetricDepthGrid;
    public ReadOnlySpan<float> BathymetricElevationGridSpan => _bathymetricElevationGrid;
    public ReadOnlySpan<float> BathymetricReflectivityGridSpan => _bathymetricReflectivityGrid;

    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    public void SetSeaLevelY(int seaLevelY)
    {
        _seaLevelY = seaLevelY;
    }

    public void SetAutoPing(bool enabled, ulong intervalTicks = DefaultAutoPingIntervalTicks)
    {
        _autoPingEnabled = enabled;
        _autoPingIntervalTicks = intervalTicks == 0UL ? 1UL : intervalTicks;
    }

    public void Reset(Vector3 bathymetryOrigin, int seaLevelY = 56)
    {
        _seaLevelY = seaLevelY;
        _bathymetryOrigin = SanitizeVector(bathymetryOrigin);
        _hasBathymetryOrigin = true;
        Clear();
    }

    public void Clear()
    {
        Array.Clear(_echoRing);
        Array.Clear(_bathymetricDepthGrid);
        Array.Clear(_bathymetricElevationGrid);
        Array.Clear(_bathymetricReflectivityGrid);
        Array.Clear(_bathymetricConfidenceGrid);
        Array.Clear(_bathymetricMaterialGrid);
        Array.Clear(_bathymetricPingTickGrid);

        _echoWriteCursor = 0;
        _activeEchoCount = 0;
        _lastPingTick = 0UL;
        _totalPingsEmitted = 0UL;
        _lastSubmergedRayCount = 0;
        _latestFrame = default;
        _latestFrame.AutoPingEnabled = _autoPingEnabled ? (byte)1 : (byte)0;
    }

    /// <summary>
    /// Computes hydrostatic seawater sound speed (m/s) using the UNESCO/Mackenzie temperature, salinity, and depth curve.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeHydrostaticSoundSpeedMps(
        float temperatureK,
        float depthMeters,
        float salinityPpt = DefaultSalinityPpt)
    {
        float tempK = float.IsFinite(temperatureK) && temperatureK > 0.0f
            ? temperatureK
            : Voxel.StandardRoomTemperatureK;
        float tempC = Math.Clamp(SimulationConstants.KelvinToCelsius(tempK), -2.0f, 120.0f);
        float z = float.IsFinite(depthMeters) ? Math.Clamp(depthMeters, 0.0f, 11_000.0f) : 0.0f;
        float sal = float.IsFinite(salinityPpt) ? Math.Clamp(salinityPpt, 0.0f, 45.0f) : DefaultSalinityPpt;

        float speed = 1448.96f
            + (4.591f * tempC)
            - (0.05304f * tempC * tempC)
            + (0.0002374f * tempC * tempC * tempC)
            + (1.340f * (sal - 35.0f))
            + (0.0163f * z)
            + (1.675e-7f * z * z);

        return Math.Clamp(speed, 1350.0f, 1850.0f);
    }

    /// <summary>
    /// Computes normal-incidence acoustic impedance (Rayls) and reflection coefficient [0..1] against seawater
    /// from authoritative <see cref="MaterialRegistry"/> density and elastic modulus constants.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeMaterialAcousticImpedance(
        MaterialId materialId,
        float waterSoundSpeedMps,
        out float materialImpedanceRayl,
        out float reflectivity01)
    {
        float waterSpeed = float.IsFinite(waterSoundSpeedMps) && waterSoundSpeedMps > 100.0f
            ? waterSoundSpeedMps
            : 1500.0f;
        float zWater = SeawaterDensityKgM3 * waterSpeed;

        if (!MaterialRegistry.TryGetProperties(materialId, out RawMaterialProperties props))
        {
            materialImpedanceRayl = zWater;
            reflectivity01 = 0.25f;
            return;
        }

        float density = MathF.Max(1.0f, props.SolidDensity);
        float modulusPa = MathF.Max(props.CompressiveYoungsModulusPa, props.TensileYoungsModulusPa);
        float matSpeed = modulusPa > 1.0f
            ? MathF.Sqrt(modulusPa / density)
            : MathF.Max(100.0f, props.AcousticSpeedMs);

        materialImpedanceRayl = density * matSpeed;
        float denom = materialImpedanceRayl + zWater;
        float rawRefl = denom > 1.0f ? MathF.Abs(materialImpedanceRayl - zWater) / denom : 0.5f;
        reflectivity01 = Math.Clamp(rawRefl, 0.05f, 1.0f);
    }

    /// <summary>
    /// Emits a deterministic 3D acoustic sonar sweep across <see cref="DefaultAzimuthSectors"/> x
    /// <see cref="DefaultElevationBeams"/> beams through <paramref name="oceanVolume"/>, updating the echo ring
    /// and the 32x32 bathymetric depth grid with zero steady-state heap allocations.
    /// </summary>
    public void EmitSonarPing(
        Vector3 emitterPos,
        Vector3 forwardDir,
        ulong microTickIndex,
        IVoxelVolume? oceanVolume,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        Vector3 cleanPos = SanitizeVector(emitterPos);
        Vector3 cleanForward = SanitizeForward(forwardDir);

        if (!_hasBathymetryOrigin || ShouldRecenterBathymetry(cleanPos))
        {
            _bathymetryOrigin = cleanPos;
            _hasBathymetryOrigin = true;
            if (_totalPingsEmitted == 0UL)
            {
                Array.Clear(_bathymetricConfidenceGrid);
            }
        }

        _lastPingTick = microTickIndex;
        _totalPingsEmitted++;
        _lastSubmergedRayCount = 0;

        float ambientNoiseFloor01 = 0.0f;
        if (fluxBus != null)
        {
            float seismicStrainFlux = fluxBus.Sample(cleanPos, CausalFluxKind.SeismicStrain, microTickIndex);
            float hydroPressureFlux = fluxBus.Sample(cleanPos, CausalFluxKind.HydrologyPressure, microTickIndex);
            float safeSeismic = float.IsFinite(seismicStrainFlux) && seismicStrainFlux > 0.0f ? seismicStrainFlux : 0.0f;
            float safeHydro = float.IsFinite(hydroPressureFlux) && hydroPressureFlux > 0.0f ? hydroPressureFlux : 0.0f;
            ambientNoiseFloor01 = Math.Clamp((safeSeismic * 0.045f) + (safeHydro * 0.025f), 0.0f, 0.45f);
        }

        if (oceanVolume == null)
        {
            if (fluxBus != null)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    cleanPos,
                    cleanPos.Y <= _seaLevelY ? 4.5f : 1.75f,
                    _maxRangeMeters,
                    microTickIndex,
                    CausalFluxKind.KineticShockwave,
                    sourcePillarId: 31));
            }
            RefreshSnapshotFrame(microTickIndex, cleanPos, cleanForward, null);
            return;
        }

        // Build horizontal orthonormal basis aligned with emitter forward vector.
        Vector3 horizFwd = new(cleanForward.X, 0.0f, cleanForward.Z);
        float horizLenSq = horizFwd.LengthSquared();
        horizFwd = horizLenSq > 1e-6f ? horizFwd / MathF.Sqrt(horizLenSq) : new Vector3(0.0f, 0.0f, -1.0f);
        Vector3 horizRight = Vector3.Normalize(Vector3.Cross(horizFwd, Vector3.UnitY));

        int ex = (int)MathF.Floor(cleanPos.X);
        int ey = (int)MathF.Floor(cleanPos.Y);
        int ez = (int)MathF.Floor(cleanPos.Z);
        Voxel emitterVoxel = oceanVolume.GetVoxel(ex, ey, ez);
        bool emitterInWater = IsSubmergedVoxel(in emitterVoxel, ey);

        if (fluxBus != null)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(
                cleanPos,
                emitterInWater ? 4.5f : 1.75f,
                _maxRangeMeters,
                microTickIndex,
                CausalFluxKind.KineticShockwave,
                sourcePillarId: 31));
        }

        int submergedRays = 0;

        for (int az = 0; az < DefaultAzimuthSectors; az++)
        {
            float azAngle = az * (MathF.Tau / DefaultAzimuthSectors);
            float cosAz = MathF.Cos(azAngle);
            float sinAz = MathF.Sin(azAngle);
            Vector3 azDir = (horizFwd * cosAz) + (horizRight * sinAz);

            for (int el = 0; el < DefaultElevationBeams; el++)
            {
                float elevRad = ElevationAnglesRad[el];
                float cosEl = MathF.Cos(elevRad);
                float sinEl = MathF.Sin(elevRad);
                Vector3 rayDir = Vector3.Normalize((azDir * cosEl) + (Vector3.UnitY * sinEl));

                if (RaymarchAcousticBeam(
                    oceanVolume,
                    cleanPos,
                    rayDir,
                    emitterInWater,
                    az,
                    el,
                    microTickIndex,
                    out bool traversedWater,
                    out SoundingHornPingEcho echo))
                {
                    if (ambientNoiseFloor01 > 0.0f)
                    {
                        echo.EchoStrength01 = Math.Clamp(echo.EchoStrength01 * (1.0f - ambientNoiseFloor01), 0.01f, 1.0f);
                    }
                    RecordEcho(in echo);
                    UpdateBathymetricCell(in echo);
                }

                if (traversedWater)
                {
                    submergedRays++;
                }
            }
        }

        _lastSubmergedRayCount = submergedRays;
        RefreshSnapshotFrame(microTickIndex, cleanPos, cleanForward, oceanVolume);
    }

    /// <summary>
    /// Advances sonar echo decay, optionally emits periodic auto-pings, and refreshes <see cref="LatestFrame"/>.
    /// Strictly 0-byte steady-state GC allocation.
    /// </summary>
    public void Tick(
        ulong microTickIndex,
        Vector3 emitterPos,
        Vector3 forwardDir,
        IVoxelVolume? oceanVolume,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        Vector3 cleanPos = SanitizeVector(emitterPos);
        Vector3 cleanForward = SanitizeForward(forwardDir);

        DecayEchoRingAndBathymetry();

        bool shouldAutoPing = _autoPingEnabled &&
            (_totalPingsEmitted == 0UL ||
             (microTickIndex > _lastPingTick && (microTickIndex - _lastPingTick) >= _autoPingIntervalTicks));

        if (shouldAutoPing)
        {
            EmitSonarPing(cleanPos, cleanForward, microTickIndex, oceanVolume, fluxBus);
            return;
        }

        RefreshSnapshotFrame(microTickIndex, cleanPos, cleanForward, oceanVolume);
    }

    public int CopyEchoesTo(Span<SoundingHornPingEcho> destination)
    {
        int count = Math.Min(_echoRing.Length, destination.Length);
        int written = 0;
        for (int i = 0; i < _echoRing.Length && written < count; i++)
        {
            if (_echoRing[i].Valid != 0 && _echoRing[i].EchoStrength01 > 0.005f)
            {
                destination[written++] = _echoRing[i];
            }
        }
        return written;
    }

    public int CopyBathymetricDepthGridTo(Span<float> destination)
    {
        int count = Math.Min(BathymetryCellCount, destination.Length);
        _bathymetricDepthGrid.AsSpan(0, count).CopyTo(destination);
        return count;
    }

    public int CopyBathymetricElevationGridTo(Span<float> destination)
    {
        int count = Math.Min(BathymetryCellCount, destination.Length);
        _bathymetricElevationGrid.AsSpan(0, count).CopyTo(destination);
        return count;
    }

    public int CopyBathymetricReflectivityGridTo(Span<float> destination)
    {
        int count = Math.Min(BathymetryCellCount, destination.Length);
        _bathymetricReflectivityGrid.AsSpan(0, count).CopyTo(destination);
        return count;
    }

    private bool RaymarchAcousticBeam(
        IVoxelVolume volume,
        Vector3 origin,
        Vector3 dir,
        bool emitterInWater,
        int azimuthIdx,
        int elevationIdx,
        ulong microTickIndex,
        out bool traversedWater,
        out SoundingHornPingEcho echo)
    {
        traversedWater = emitterInWater;
        echo = default;

        int x = (int)MathF.Floor(origin.X);
        int y = (int)MathF.Floor(origin.Y);
        int z = (int)MathF.Floor(origin.Z);

        int stepX = dir.X > 1e-6f ? 1 : (dir.X < -1e-6f ? -1 : 0);
        int stepY = dir.Y > 1e-6f ? 1 : (dir.Y < -1e-6f ? -1 : 0);
        int stepZ = dir.Z > 1e-6f ? 1 : (dir.Z < -1e-6f ? -1 : 0);

        float tDeltaX = stepX != 0 ? MathF.Abs(1.0f / dir.X) : float.PositiveInfinity;
        float tDeltaY = stepY != 0 ? MathF.Abs(1.0f / dir.Y) : float.PositiveInfinity;
        float tDeltaZ = stepZ != 0 ? MathF.Abs(1.0f / dir.Z) : float.PositiveInfinity;

        float tMaxX = stepX > 0 ? ((x + 1) - origin.X) / dir.X : (stepX < 0 ? (origin.X - x) / -dir.X : float.PositiveInfinity);
        float tMaxY = stepY > 0 ? ((y + 1) - origin.Y) / dir.Y : (stepY < 0 ? (origin.Y - y) / -dir.Y : float.PositiveInfinity);
        float tMaxZ = stepZ > 0 ? ((z + 1) - origin.Z) / dir.Z : (stepZ < 0 ? (origin.Z - z) / -dir.Z : float.PositiveInfinity);

        float currentDist = 0.0f;
        float submergedDist = 0.0f;
        float airDist = 0.0f;
        float soundSpeedSum = 0.0f;
        int fluidSamples = 0;
        ushort lastFluidTempK = Voxel.StandardRoomTemperatureK;

        const int maxDdaSteps = 192;
        for (int step = 0; step < maxDdaSteps && currentDist <= _maxRangeMeters; step++)
        {
            float prevDist = currentDist;
            if (tMaxX < tMaxY)
            {
                if (tMaxX < tMaxZ)
                {
                    currentDist = tMaxX;
                    x += stepX;
                    tMaxX += tDeltaX;
                }
                else
                {
                    currentDist = tMaxZ;
                    z += stepZ;
                    tMaxZ += tDeltaZ;
                }
            }
            else
            {
                if (tMaxY < tMaxZ)
                {
                    currentDist = tMaxY;
                    y += stepY;
                    tMaxY += tDeltaY;
                }
                else
                {
                    currentDist = tMaxZ;
                    z += stepZ;
                    tMaxZ += tDeltaZ;
                }
            }

            if (currentDist > _maxRangeMeters)
            {
                break;
            }

            float segLen = MathF.Max(0.0f, currentDist - prevDist);
            Voxel voxel = volume.GetVoxel(x, y, z);

            if (voxel.IsSolid)
            {
                float hitDepthM = MathF.Max(0.0f, _seaLevelY - y);
                float localWaterSpeed = ComputeHydrostaticSoundSpeedMps(lastFluidTempK, hitDepthM);
                float pathAvgSpeed = fluidSamples > 0
                    ? soundSpeedSum / fluidSamples
                    : (traversedWater ? localWaterSpeed : AirSoundSpeedMps);

                ComputeMaterialAcousticImpedance(
                    voxel.Material,
                    localWaterSpeed,
                    out float zMat,
                    out float reflectivity01);

                float range = MathF.Max(0.25f, currentDist);
                float spreading = 1.0f / (1.0f + (0.045f * range));
                float absorption = MathF.Exp(
                    -(SeawaterAcousticAttenuationPerMeter * submergedDist)
                    - (AirAcousticAttenuationPerMeter * airDist));
                float strength01 = Math.Clamp(reflectivity01 * spreading * absorption * 1.65f, 0.02f, 1.0f);

                echo = new SoundingHornPingEcho
                {
                    HitVoxelPos = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f),
                    AzimuthIndex = azimuthIdx,
                    ElevationIndex = elevationIdx,
                    RangeMeters = range,
                    AcousticReflectivity01 = reflectivity01,
                    EchoStrength01 = strength01,
                    SoundSpeedMps = pathAvgSpeed,
                    AcousticImpedanceRayl = zMat,
                    PingTick = microTickIndex,
                    HitMaterialId = voxel.Material,
                    IsSubmergedContact = traversedWater ? (byte)1 : (byte)0,
                    Valid = 1
                };
                return true;
            }

            if (IsSubmergedVoxel(in voxel, y))
            {
                traversedWater = true;
                submergedDist += segLen;
                if (voxel.TemperatureK > 0)
                {
                    lastFluidTempK = voxel.TemperatureK;
                }
                float cellDepth = MathF.Max(0.0f, _seaLevelY - y);
                soundSpeedSum += ComputeHydrostaticSoundSpeedMps(lastFluidTempK, cellDepth);
                fluidSamples++;
            }
            else
            {
                airDist += segLen;
            }
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSubmergedVoxel(in Voxel voxel, int worldY)
    {
        if (voxel.IsSolid) return false;
        if (voxel.IsFluid || voxel.FluidVolume > 0 || voxel.Material == MaterialId.LiquidWater || voxel.Material == MaterialId.LiquidMagma)
        {
            return true;
        }
        return worldY <= _seaLevelY && voxel.IsAir;
    }

    private void RecordEcho(in SoundingHornPingEcho echo)
    {
        bool wasValid = _echoRing[_echoWriteCursor].Valid != 0;
        _echoRing[_echoWriteCursor] = echo;
        _echoWriteCursor = (_echoWriteCursor + 1) % _echoRing.Length;
        if (!wasValid && _activeEchoCount < _echoRing.Length)
        {
            _activeEchoCount++;
        }
    }

    private void UpdateBathymetricCell(in SoundingHornPingEcho echo)
    {
        float halfSpan = (BathymetryGridSize * 0.5f) * _bathymetryCellSizeMeters;
        int gx = (int)MathF.Floor(((echo.HitVoxelPos.X - _bathymetryOrigin.X) + halfSpan) / _bathymetryCellSizeMeters);
        int gz = (int)MathF.Floor(((echo.HitVoxelPos.Z - _bathymetryOrigin.Z) + halfSpan) / _bathymetryCellSizeMeters);

        if ((uint)gx >= BathymetryGridSize || (uint)gz >= BathymetryGridSize)
        {
            return;
        }

        int idx = (gz * BathymetryGridSize) + gx;
        float depthMeters = MathF.Max(0.0f, _seaLevelY - echo.HitVoxelPos.Y);

        // Keep deepest floor/cavern datum per cell within the same ping, or blend smoothly across pings.
        if (_bathymetricConfidenceGrid[idx] <= 0.01f || _bathymetricPingTickGrid[idx] != echo.PingTick)
        {
            _bathymetricDepthGrid[idx] = depthMeters;
            _bathymetricElevationGrid[idx] = echo.HitVoxelPos.Y;
            _bathymetricReflectivityGrid[idx] = echo.AcousticReflectivity01;
            _bathymetricMaterialGrid[idx] = echo.HitMaterialId;
        }
        else if (echo.HitVoxelPos.Y <= _bathymetricElevationGrid[idx])
        {
            _bathymetricDepthGrid[idx] = depthMeters;
            _bathymetricElevationGrid[idx] = echo.HitVoxelPos.Y;
            _bathymetricReflectivityGrid[idx] = echo.AcousticReflectivity01;
            _bathymetricMaterialGrid[idx] = echo.HitMaterialId;
        }

        _bathymetricConfidenceGrid[idx] = 1.0f;
        _bathymetricPingTickGrid[idx] = echo.PingTick;
    }

    private void DecayEchoRingAndBathymetry()
    {
        const float dt = SimulationConstants.FixedMicroDeltaTime;
        float echoDecayFactor = MathF.Exp((-MathF.Log(2.0f) / EchoDecayHalfLifeSeconds) * dt);
        float bathymetryDecay = dt / 90.0f;

        int liveCount = 0;
        for (int i = 0; i < _echoRing.Length; i++)
        {
            if (_echoRing[i].Valid == 0) continue;

            float decayed = _echoRing[i].EchoStrength01 * echoDecayFactor;
            if (decayed <= 0.005f)
            {
                _echoRing[i].EchoStrength01 = 0.0f;
                _echoRing[i].Valid = 0;
            }
            else
            {
                _echoRing[i].EchoStrength01 = decayed;
                liveCount++;
            }
        }
        _activeEchoCount = liveCount;

        for (int i = 0; i < BathymetryCellCount; i++)
        {
            if (_bathymetricConfidenceGrid[i] > 0.0f)
            {
                _bathymetricConfidenceGrid[i] = MathF.Max(0.0f, _bathymetricConfidenceGrid[i] - bathymetryDecay);
            }
        }
    }

    private void RefreshSnapshotFrame(ulong microTickIndex, Vector3 emitterPos, Vector3 forwardDir, IVoxelVolume? oceanVolume)
    {
        int ex = (int)MathF.Floor(emitterPos.X);
        int ey = (int)MathF.Floor(emitterPos.Y);
        int ez = (int)MathF.Floor(emitterPos.Z);

        bool isSubmerged = emitterPos.Y <= _seaLevelY;
        ushort emitterTempK = Voxel.StandardRoomTemperatureK;
        if (oceanVolume != null)
        {
            Voxel ev = oceanVolume.GetVoxel(ex, ey, ez);
            isSubmerged = IsSubmergedVoxel(in ev, ey);
            if (ev.TemperatureK > 0) emitterTempK = ev.TemperatureK;
        }

        float submersionDepth = MathF.Max(0.0f, _seaLevelY - emitterPos.Y);
        float pressureKpa = AtmosphericPressureKpa + ((SeawaterDensityKgM3 * GravityMs2 * submersionDepth) / 1000.0f);
        float localSoundSpeed = isSubmerged
            ? ComputeHydrostaticSoundSpeedMps(emitterTempK, submersionDepth)
            : AirSoundSpeedMps;

        float minRange = float.MaxValue;
        float maxRange = 0.0f;
        float reflSum = 0.0f;
        float peakStrength = 0.0f;
        int validEchoes = 0;
        Vector3 nearestPos = emitterPos;
        MaterialId nearestMat = MaterialId.None;

        for (int i = 0; i < _echoRing.Length; i++)
        {
            ref readonly SoundingHornPingEcho e = ref _echoRing[i];
            if (e.Valid == 0 || e.EchoStrength01 <= 0.005f) continue;

            validEchoes++;
            reflSum += e.AcousticReflectivity01;
            if (e.EchoStrength01 > peakStrength) peakStrength = e.EchoStrength01;
            if (e.RangeMeters < minRange)
            {
                minRange = e.RangeMeters;
                nearestPos = e.HitVoxelPos;
                nearestMat = e.HitMaterialId;
            }
            if (e.RangeMeters > maxRange)
            {
                maxRange = e.RangeMeters;
            }
        }

        float bathDepthSum = 0.0f;
        int validBathCells = 0;
        for (int i = 0; i < BathymetryCellCount; i++)
        {
            if (_bathymetricConfidenceGrid[i] > 0.01f)
            {
                bathDepthSum += _bathymetricDepthGrid[i];
                validBathCells++;
            }
        }

        _latestFrame = new AbyssalSoundingHornSnapshotFrame
        {
            EmitterPosition = emitterPos,
            ForwardDirection = forwardDir,
            NearestContactPos = nearestPos,
            MicroTickIndex = microTickIndex,
            LastPingTick = _lastPingTick,
            TotalPingsEmitted = _totalPingsEmitted,
            LocalSoundSpeedMps = localSoundSpeed,
            HydrostaticPressureKpa = pressureKpa,
            SubmersionDepthMeters = submersionDepth,
            MinDetectedRangeMeters = validEchoes > 0 ? minRange : 0.0f,
            MaxDetectedRangeMeters = validEchoes > 0 ? maxRange : 0.0f,
            MeanBathymetricDepthMeters = validBathCells > 0 ? bathDepthSum / validBathCells : 0.0f,
            MeanReflectivity01 = validEchoes > 0 ? reflSum / validEchoes : 0.0f,
            PeakEchoStrength01 = peakStrength,
            ActiveEchoCount = validEchoes,
            ValidBathymetryCellCount = validBathCells,
            SubmergedRayCount = _lastSubmergedRayCount,
            NearestMaterialId = nearestMat,
            AutoPingEnabled = _autoPingEnabled ? (byte)1 : (byte)0,
            IsEmitterSubmerged = isSubmerged ? (byte)1 : (byte)0
        };
    }

    private bool ShouldRecenterBathymetry(Vector3 pos)
    {
        float recenterThreshold = (BathymetryGridSize * 0.25f) * _bathymetryCellSizeMeters;
        return MathF.Abs(pos.X - _bathymetryOrigin.X) > recenterThreshold ||
               MathF.Abs(pos.Z - _bathymetryOrigin.Z) > recenterThreshold;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) ? v : Vector3.Zero;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeForward(Vector3 dir)
    {
        if (!float.IsFinite(dir.X) || !float.IsFinite(dir.Y) || !float.IsFinite(dir.Z))
        {
            return new Vector3(0.0f, 0.0f, -1.0f);
        }
        float lenSq = dir.LengthSquared();
        return lenSq > 1e-6f ? dir / MathF.Sqrt(lenSq) : new Vector3(0.0f, 0.0f, -1.0f);
    }
}
