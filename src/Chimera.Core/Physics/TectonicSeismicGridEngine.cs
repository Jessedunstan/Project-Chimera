using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Unmanaged crustal stress and 2D elastic wave state for a single cell in the tectonic seismic grid.
/// Strictly 0-byte steady-state GC allocation, pure C# (Law I, Law V).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CrustalStressCell : IEquatable<CrustalStressCell>
{
    public int GridX;
    public int GridZ;
    public float ShearStressPa;
    public float WaveAmplitude;
    public float WaveVelocity;
    public ulong LastImpulseTick;

    public readonly bool Equals(CrustalStressCell other) =>
        GridX == other.GridX &&
        GridZ == other.GridZ &&
        ShearStressPa.Equals(other.ShearStressPa) &&
        WaveAmplitude.Equals(other.WaveAmplitude) &&
        WaveVelocity.Equals(other.WaveVelocity) &&
        LastImpulseTick == other.LastImpulseTick;

    public override readonly bool Equals(object? obj) => obj is CrustalStressCell other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(GridX, GridZ, ShearStressPa, WaveAmplitude, WaveVelocity, LastImpulseTick);
}

/// <summary>
/// Unmanaged record of a discrete seismic tremor or crustal fault rupture event.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SeismicTremorEvent : IEquatable<SeismicTremorEvent>
{
    public Vector3 Epicenter;
    public float MagnitudeMw;
    public float PeakAcceleration;
    public ulong TickIndex;
    public int TriggeredCaveInCount;

    public readonly bool Equals(SeismicTremorEvent other) =>
        Epicenter.Equals(other.Epicenter) &&
        MagnitudeMw.Equals(other.MagnitudeMw) &&
        PeakAcceleration.Equals(other.PeakAcceleration) &&
        TickIndex == other.TickIndex &&
        TriggeredCaveInCount == other.TriggeredCaveInCount;

    public override readonly bool Equals(object? obj) => obj is SeismicTremorEvent other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(Epicenter, MagnitudeMw, PeakAcceleration, TickIndex, TriggeredCaveInCount);
}

/// <summary>
/// Lock-free double-buffered snapshot payload published by <see cref="TectonicSeismicGridEngine"/>
/// for Godot presentation consumption with zero steady-state heap allocations.
/// </summary>
public sealed class TectonicSeismicSnapshot
{
    public const int DefaultMaxRecentEvents = 32;

    public int GridSize { get; }
    public float CellSizeMeters { get; }
    public Vector3 GridOriginWorld { get; internal set; }
    public ulong TickIndex { get; internal set; }
    public float PeakWaveAmplitude { get; internal set; }
    public float PeakShearStressPa { get; internal set; }
    public float PeakGroundAccelerationMs2 { get; internal set; }
    public float MaxMagnitudeMw { get; internal set; }
    public int ActiveCellCount { get; internal set; }
    public int TotalTremorEvents { get; internal set; }
    public int TotalCaveInsTriggered { get; internal set; }
    public int RecentEventCount { get; internal set; }

    public readonly CrustalStressCell[] Cells;
    public readonly float[] CellAccelerationsMs2;
    public readonly SeismicTremorEvent[] RecentEvents;

    public TectonicSeismicSnapshot(int gridSize, float cellSizeMeters, int maxRecentEvents = DefaultMaxRecentEvents)
    {
        if (gridSize <= 0) throw new ArgumentOutOfRangeException(nameof(gridSize));
        if (cellSizeMeters <= 0.0f) throw new ArgumentOutOfRangeException(nameof(cellSizeMeters));
        if (maxRecentEvents <= 0) throw new ArgumentOutOfRangeException(nameof(maxRecentEvents));

        GridSize = gridSize;
        CellSizeMeters = cellSizeMeters;
        Cells = new CrustalStressCell[gridSize * gridSize];
        CellAccelerationsMs2 = new float[gridSize * gridSize];
        RecentEvents = new SeismicTremorEvent[maxRecentEvents];
    }

    /// <summary>
    /// Samples bilinearly interpolated scalar ground acceleration (m/s^2) at <paramref name="worldPos"/>.
    /// Strictly 0-byte GC allocation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float SampleGroundAcceleration(Vector3 worldPos)
    {
        if (!float.IsFinite(worldPos.X) || !float.IsFinite(worldPos.Z))
            return 0.0f;

        float halfGrid = GridSize * 0.5f;
        float gxF = (worldPos.X - GridOriginWorld.X) / CellSizeMeters + halfGrid - 0.5f;
        float gzF = (worldPos.Z - GridOriginWorld.Z) / CellSizeMeters + halfGrid - 0.5f;

        int maxIdx = GridSize - 1;
        if (gxF < -0.5f || gxF > maxIdx + 0.5f || gzF < -0.5f || gzF > maxIdx + 0.5f)
            return 0.0f;

        gxF = Math.Clamp(gxF, 0.0f, maxIdx);
        gzF = Math.Clamp(gzF, 0.0f, maxIdx);

        int x0 = (int)MathF.Floor(gxF);
        int z0 = (int)MathF.Floor(gzF);
        int x1 = Math.Min(x0 + 1, maxIdx);
        int z1 = Math.Min(z0 + 1, maxIdx);

        float tx = gxF - x0;
        float tz = gzF - z0;

        float a00 = CellAccelerationsMs2[z0 * GridSize + x0];
        float a10 = CellAccelerationsMs2[z0 * GridSize + x1];
        float a01 = CellAccelerationsMs2[z1 * GridSize + x0];
        float a11 = CellAccelerationsMs2[z1 * GridSize + x1];

        float a0 = a00 + (a10 - a00) * tx;
        float a1 = a01 + (a11 - a01) * tx;
        return a0 + (a1 - a0) * tz;
    }

    /// <summary>
    /// Converts grid indices (<paramref name="gx"/>, <paramref name="gz"/>) into world-space cell center coordinates.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 GridToWorldCenter(int gx, int gz, float worldY = 0.0f)
    {
        float halfGrid = GridSize * 0.5f;
        float wx = GridOriginWorld.X + (gx - halfGrid + 0.5f) * CellSizeMeters;
        float wz = GridOriginWorld.Z + (gz - halfGrid + 0.5f) * CellSizeMeters;
        return new Vector3(wx, worldY, wz);
    }
}

/// <summary>
/// Pure C# 2D continuous damped elastic seismic wave &amp; crustal shear stress grid engine.
/// Simulates wave propagation across strata at fixed 60 Hz ticks, accumulates dynamic shear stress,
/// emits <see cref="SeismicTremorEvent"/> ruptures, and couples crustal fracture directly to
/// <see cref="DfStructuralIntegrityScanner"/> and <see cref="VoxelWorld"/> cavern instability.
/// Strictly 0-byte steady-state GC allocation (Law I, Law V).
/// </summary>
public sealed class TectonicSeismicGridEngine
{
    public const int GridSize32 = 32;
    public const int GridSize64 = 64;
    public const int DefaultGridSize = GridSize64;
    public const float DefaultCellSizeMeters = 16.0f;
    public const float FixedDtSeconds = 1.0f / 60.0f;

    // Physical crustal constants (granite/sedimentary rock strata, zero arbitrary magic constants)
    public const float CrustalDensityKgM3 = 2680.0f;                // Granite solid density (MaterialRegistry)
    public const float EffectiveStrataThicknessM = 4.0f;            // Effective upper crustal wave guide thickness
    public const float SeismicRadiatedEfficiency = 0.05f;           // 5% blast/impact energy radiates as seismic waves
    public const float EffectiveRockMassShearModulusPa = 6.0e8f;    // Fractured rock-mass shear modulus (0.6 GPa)
    public const float DefaultRockFractureThresholdPa = 2.4e6f;     // 2.4 MPa crustal shear fracture threshold
    public const float WaveSpeedMps = 320.0f;                       // Upper-crust shear wave velocity (m/s)
    public const float InteriorDampingRatePerSec = 1.65f;           // Anelastic attenuation gamma (s^-1)
    public const float BoundarySpongeDampingPerSec = 14.0f;         // Absorbing edge sponge damping (s^-1)
    public const float RestoringStiffnessSq = 4.5f;                 // Substrate elastic restoring omega_0^2 (s^-2)
    public const float ShearRelaxationRatePerSec = 0.12f;           // Viscoelastic stress relaxation rate (s^-1)
    public const float MaxWaveVelocityMps = 40.0f;
    public const float MaxWaveAmplitudeMeters = 2.5f;
    public const float MinTremorEventEnergyJoules = 1.0e4f;
    private const ulong CellRuptureCooldownTicks = 15;
    private const int MaxCaveInScansPerTick = 4;

    private readonly int _gridSize;
    private readonly int _cellCount;
    private readonly float _cellSizeMeters;
    private readonly float _rockFractureThresholdPa;
    private Vector3 _gridOriginWorld;

    // Preallocated contiguous simulation buffers (0-byte steady-state GC)
    private readonly ContiguousBuffer<CrustalStressCell> _cells;
    private readonly ContiguousBuffer<float> _nextAmplitudes;
    private readonly ContiguousBuffer<float> _nextVelocities;
    private readonly ContiguousBuffer<float> _cellAccelerations;
    private readonly float[] _cellImpulseY;
    private readonly byte[] _cellHasImpulseY;
    private readonly ulong[] _cellLastRuptureTick;
    private readonly DfCaveInEvent[] _caveInScratch = new DfCaveInEvent[64];
    private readonly CausalFluxQuantum[] _fluxScratch = new CausalFluxQuantum[CausalFluxBus.Capacity];
    private readonly SeismicTremorEvent[] _recentEvents = new SeismicTremorEvent[TectonicSeismicSnapshot.DefaultMaxRecentEvents];
    private readonly TectonicSeismicSnapshot[] _snapshotBuffers;
    private UnifiedPotentialField? _unifiedField;
    private CausalFluxBus? _fluxBus;
    private int _snapshotBufferIdx;
    private int _recentEventCount;

    private ulong _currentTick;
    private ulong _nextStressFluxEmitTick;
    private float _peakWaveAmplitude;
    private float _peakShearStressPa;
    private float _peakGroundAccelerationMs2;
    private float _maxMagnitudeMw;
    private int _activeCellCount;
    private int _totalTremorEvents;
    private int _totalCaveInsTriggered;

    public int GridSize => _gridSize;
    public float CellSizeMeters => _cellSizeMeters;
    public Vector3 GridOriginWorld => _gridOriginWorld;
    public float RockFractureThresholdPa => _rockFractureThresholdPa;
    public ulong CurrentTick => _currentTick;
    public int TotalTremorEvents => _totalTremorEvents;
    public int TotalCaveInsTriggered => _totalCaveInsTriggered;
    public float PeakWaveAmplitude => _peakWaveAmplitude;
    public float PeakShearStressPa => _peakShearStressPa;
    public float PeakGroundAccelerationMs2 => _peakGroundAccelerationMs2;
    public float MaxMagnitudeMw => _maxMagnitudeMw;

    public TectonicSeismicGridEngine()
        : this(DefaultGridSize, DefaultCellSizeMeters, Vector3.Zero, DefaultRockFractureThresholdPa)
    {
    }

    public TectonicSeismicGridEngine(
        int gridSize = DefaultGridSize,
        float cellSizeMeters = DefaultCellSizeMeters,
        Vector3 gridOriginWorld = default,
        float rockFractureThresholdPa = DefaultRockFractureThresholdPa)
    {
        if (gridSize < 8 || gridSize > 128)
            throw new ArgumentOutOfRangeException(nameof(gridSize), "Grid size must be between 8 and 128.");
        if (!float.IsFinite(cellSizeMeters) || cellSizeMeters <= 0.1f)
            throw new ArgumentOutOfRangeException(nameof(cellSizeMeters), "Cell size must be > 0.1 meters.");
        if (!float.IsFinite(rockFractureThresholdPa) || rockFractureThresholdPa <= 1000.0f)
            throw new ArgumentOutOfRangeException(nameof(rockFractureThresholdPa), "Rock fracture threshold must be > 1000 Pa.");

        _gridSize = gridSize;
        _cellCount = gridSize * gridSize;
        _cellSizeMeters = cellSizeMeters;
        _gridOriginWorld = gridOriginWorld;
        _rockFractureThresholdPa = rockFractureThresholdPa;

        _cells = new ContiguousBuffer<CrustalStressCell>(_cellCount) { Count = _cellCount };
        _nextAmplitudes = new ContiguousBuffer<float>(_cellCount) { Count = _cellCount };
        _nextVelocities = new ContiguousBuffer<float>(_cellCount) { Count = _cellCount };
        _cellAccelerations = new ContiguousBuffer<float>(_cellCount) { Count = _cellCount };
        _cellImpulseY = new float[_cellCount];
        _cellHasImpulseY = new byte[_cellCount];
        _cellLastRuptureTick = new ulong[_cellCount];

        _snapshotBuffers = new[]
        {
            new TectonicSeismicSnapshot(_gridSize, _cellSizeMeters),
            new TectonicSeismicSnapshot(_gridSize, _cellSizeMeters)
        };

        Reset(gridOriginWorld);
    }

    /// <summary>
    /// Resets all grid cells, wave energy, accumulated shear stress, and event history to rest.
    /// Zero steady-state allocations.
    /// </summary>
    public void Reset(Vector3? newOriginWorld = null)
    {
        if (newOriginWorld.HasValue && float.IsFinite(newOriginWorld.Value.X) && float.IsFinite(newOriginWorld.Value.Z))
        {
            _gridOriginWorld = newOriginWorld.Value;
        }

        for (int z = 0; z < _gridSize; z++)
        {
            for (int x = 0; x < _gridSize; x++)
            {
                int idx = z * _gridSize + x;
                _cells[idx] = new CrustalStressCell
                {
                    GridX = x,
                    GridZ = z,
                    ShearStressPa = 0.0f,
                    WaveAmplitude = 0.0f,
                    WaveVelocity = 0.0f,
                    LastImpulseTick = 0
                };
                _nextAmplitudes[idx] = 0.0f;
                _nextVelocities[idx] = 0.0f;
                _cellAccelerations[idx] = 0.0f;
                _cellImpulseY[idx] = _gridOriginWorld.Y;
                _cellHasImpulseY[idx] = 0;
                _cellLastRuptureTick[idx] = 0;
            }
        }

        Array.Clear(_recentEvents, 0, _recentEvents.Length);
        _recentEventCount = 0;
        _currentTick = 0;
        _nextStressFluxEmitTick = 0;
        _peakWaveAmplitude = 0.0f;
        _peakShearStressPa = 0.0f;
        _peakGroundAccelerationMs2 = 0.0f;
        _maxMagnitudeMw = 0.0f;
        _activeCellCount = 0;
        _totalTremorEvents = 0;
        _totalCaveInsTriggered = 0;
    }

    /// <summary>
    /// Returns a read-only reference to the cell at (<paramref name="gx"/>, <paramref name="gz"/>).
    /// </summary>
    public ref readonly CrustalStressCell GetCell(int gx, int gz)
    {
        int cx = Math.Clamp(gx, 0, _gridSize - 1);
        int cz = Math.Clamp(gz, 0, _gridSize - 1);
        return ref _cells[cz * _gridSize + cx];
    }

    /// <summary>
    /// Maps world-space coordinates to clamped interior grid coordinates (<paramref name="gx"/>, <paramref name="gz"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WorldToGrid(Vector3 worldPos, out int gx, out int gz)
    {
        float halfGrid = _gridSize * 0.5f;
        gx = (int)MathF.Floor((worldPos.X - _gridOriginWorld.X) / _cellSizeMeters + halfGrid);
        gz = (int)MathF.Floor((worldPos.Z - _gridOriginWorld.Z) / _cellSizeMeters + halfGrid);
        gx = Math.Clamp(gx, 1, _gridSize - 2);
        gz = Math.Clamp(gz, 1, _gridSize - 2);
    }

    /// <summary>
    /// Converts grid indices (<paramref name="gx"/>, <paramref name="gz"/>) into world-space cell center coordinates.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 GridToWorldCenter(int gx, int gz, float worldY = 0.0f)
    {
        float halfGrid = _gridSize * 0.5f;
        float wx = _gridOriginWorld.X + (gx - halfGrid + 0.5f) * _cellSizeMeters;
        float wz = _gridOriginWorld.Z + (gz - halfGrid + 0.5f) * _cellSizeMeters;
        return new Vector3(wx, worldY, wz);
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> to couple crustal stress/waves
    /// into its 2D crustal projection (<c>SetCrustalCell</c> / <c>AddCrustalImpulse</c> / <c>StepCrustal2D</c>).
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? field) => _unifiedField = field;

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for cross-pillar seismic coupling.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? bus) => _fluxBus = bus;

    /// <summary>
    /// Injects kinetic/seismic energy at <paramref name="worldPos"/> into the crustal stress and wave grid.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void InjectCrustalImpulse(Vector3 worldPos, float energyJoules, ulong tick, CausalFluxBus? fluxBus = null)
    {
        if (!float.IsFinite(worldPos.X) || !float.IsFinite(worldPos.Y) || !float.IsFinite(worldPos.Z))
            return;
        if (!float.IsFinite(energyJoules) || energyJoules <= 0.0f)
            return;

        WorldToGrid(worldPos, out int cx, out int cz);

        float cellVolume = _cellSizeMeters * _cellSizeMeters * EffectiveStrataThicknessM;
        float cellMassKg = CrustalDensityKgM3 * cellVolume;
        float seismicEnergyJ = energyJoules * SeismicRadiatedEfficiency;

        // Kinetic wave velocity kick: E_s = 0.5 * m * dv^2 -> dv = sqrt(2 * E_s / m)
        float velocityKick = MathF.Sqrt((2.0f * seismicEnergyJ) / MathF.Max(1.0f, cellMassKg));
        velocityKick = Math.Clamp(velocityKick, 0.0f, MaxWaveVelocityMps);

        // Initial dynamic shear stress concentration: tau = sqrt(2 * G * E_s / V)
        float shearKickPa = MathF.Sqrt((2.0f * EffectiveRockMassShearModulusPa * seismicEnergyJ) / MathF.Max(1.0f, cellVolume));

        // Isotropic 5-point stencil injection (center 60%, cardinal neighbors 10% each)
        ApplyCellImpulse(cx, cz, velocityKick * 0.60f, shearKickPa * 0.60f, worldPos.Y, tick);
        ApplyCellImpulse(cx + 1, cz, velocityKick * 0.10f, shearKickPa * 0.10f, worldPos.Y, tick);
        ApplyCellImpulse(cx - 1, cz, velocityKick * 0.10f, shearKickPa * 0.10f, worldPos.Y, tick);
        ApplyCellImpulse(cx, cz + 1, velocityKick * 0.10f, shearKickPa * 0.10f, worldPos.Y, tick);
        ApplyCellImpulse(cx, cz - 1, velocityKick * 0.10f, shearKickPa * 0.10f, worldPos.Y, tick);

        if (energyJoules >= MinTremorEventEnergyJoules)
        {
            float mw = ComputeMomentMagnitude(seismicEnergyJ);
            float instantAccel = velocityKick / FixedDtSeconds;
            RecordTremorEvent(new SeismicTremorEvent
            {
                Epicenter = worldPos,
                MagnitudeMw = mw,
                PeakAcceleration = instantAccel,
                TickIndex = tick,
                TriggeredCaveInCount = 0
            });
        }

        fluxBus ??= _fluxBus;
        if (fluxBus != null)
        {
            float seismicMag = Math.Clamp(MathF.Log10(MathF.Max(1.0f, seismicEnergyJ)) * 0.35f, 0.10f, 4.0f);
            float radiusM = Math.Clamp(_cellSizeMeters * 2.5f, 16.0f, 64.0f);
            fluxBus.Emit(CausalFluxQuantum.Create(
                worldPos,
                seismicMag,
                radiusM,
                tick,
                CausalFluxKind.SeismicStrain,
                sourcePillarId: 10));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyCellImpulse(int gx, int gz, float velocityDelta, float shearDeltaPa, float worldY, ulong tick)
    {
        if ((uint)gx >= (uint)_gridSize || (uint)gz >= (uint)_gridSize)
            return;

        int idx = gz * _gridSize + gx;
        ref CrustalStressCell cell = ref _cells[idx];
        cell.WaveVelocity = Math.Clamp(cell.WaveVelocity + velocityDelta, -MaxWaveVelocityMps, MaxWaveVelocityMps);
        cell.ShearStressPa = MathF.Min(cell.ShearStressPa + shearDeltaPa, _rockFractureThresholdPa * 8.0f);
        cell.LastImpulseTick = tick;
        _cellAccelerations[idx] = MathF.Max(_cellAccelerations[idx], MathF.Abs(velocityDelta) / FixedDtSeconds);
        _cellImpulseY[idx] = worldY;
        _cellHasImpulseY[idx] = 1;

        if (_unifiedField != null)
        {
            _unifiedField.AddCrustalImpulse(gx, gz, shearDeltaPa, velocityDelta);
        }
    }

    /// <summary>
    /// Advances the continuous damped 2D elastic wave equation at fixed 60 Hz (<paramref name="microTickIndex"/>),
    /// accumulates crustal shear stress, and couples rock shear fractures directly to
    /// <see cref="DfStructuralIntegrityScanner"/> and <see cref="VoxelWorld"/> cavern instability.
    /// Zero steady-state heap allocations.
    /// </summary>
    public int Tick(
        ulong microTickIndex,
        VoxelWorld? voxelWorld = null,
        bool enableCaveInCoupling = true,
        CausalFluxBus? fluxBus = null)
    {
        _currentTick = microTickIndex;
        const float dt = FixedDtSeconds;

        fluxBus ??= _fluxBus;
        if (fluxBus != null)
        {
            SampleExternalFluxAndInjectStress(fluxBus, microTickIndex);
        }

        if (_unifiedField != null)
        {
            _unifiedField.StepCrustal2D(microTickIndex, dt);

            int syncW = Math.Min(_gridSize, _unifiedField.CrustalWidthX);
            int syncD = Math.Min(_gridSize, _unifiedField.CrustalDepthZ);
            for (int z = 0; z < syncD; z++)
            {
                int row = z * _gridSize;
                for (int x = 0; x < syncW; x++)
                {
                    if (_unifiedField.TryGetCrustalCell(x, z, out CrustalProjectionCell uCell) &&
                        uCell.LastImpulseTick > _cells[row + x].LastImpulseTick &&
                        uCell.ShearStressPa > _cells[row + x].ShearStressPa)
                    {
                        ref CrustalStressCell c = ref _cells[row + x];
                        c.ShearStressPa = MathF.Min(uCell.ShearStressPa, _rockFractureThresholdPa * 8.0f);
                        c.WaveVelocity = Math.Clamp(uCell.WaveVelocity, -MaxWaveVelocityMps, MaxWaveVelocityMps);
                        c.LastImpulseTick = uCell.LastImpulseTick;
                    }
                }
            }
        }

        // Enforce 2D explicit finite-difference CFL stability: c * dt / dx <= 0.45
        float maxStableWaveSpeed = 0.45f * _cellSizeMeters / dt;
        float effectiveWaveSpeed = MathF.Min(WaveSpeedMps, maxStableWaveSpeed);
        float c2OverDx2 = (effectiveWaveSpeed * effectiveWaveSpeed) / (_cellSizeMeters * _cellSizeMeters);

        float peakAmp = 0.0f;
        float peakStress = 0.0f;
        int peakStressIdx = 0;
        float peakAccel = 0.0f;
        int activeCells = 0;

        // 1. Continuous 2D damped wave equation + dynamic shear stress accumulation
        for (int z = 0; z < _gridSize; z++)
        {
            bool isEdgeZ = (z == 0 || z == _gridSize - 1);
            int zUp = Math.Max(0, z - 1);
            int zDown = Math.Min(_gridSize - 1, z + 1);

            for (int x = 0; x < _gridSize; x++)
            {
                int idx = z * _gridSize + x;
                ref CrustalStressCell cell = ref _cells[idx];
                bool isBoundary = isEdgeZ || x == 0 || x == _gridSize - 1;

                if (isBoundary)
                {
                    // Absorbing sponge boundary prevents artificial edge reflections
                    float vEdge = cell.WaveVelocity * MathF.Exp(-BoundarySpongeDampingPerSec * dt);
                    float uEdge = cell.WaveAmplitude * MathF.Exp(-BoundarySpongeDampingPerSec * dt);
                    if (MathF.Abs(vEdge) < 1e-5f) vEdge = 0.0f;
                    if (MathF.Abs(uEdge) < 1e-6f) uEdge = 0.0f;
                    _nextVelocities[idx] = vEdge;
                    _nextAmplitudes[idx] = uEdge;
                    _cellAccelerations[idx] = MathF.Abs(vEdge - cell.WaveVelocity) / dt;
                    cell.ShearStressPa = MathF.Max(0.0f, cell.ShearStressPa * (1.0f - ShearRelaxationRatePerSec * dt));
                    continue;
                }

                float uC = cell.WaveAmplitude;
                float vC = cell.WaveVelocity;

                float uL = _cells[z * _gridSize + (x - 1)].WaveAmplitude;
                float uR = _cells[z * _gridSize + (x + 1)].WaveAmplitude;
                float uD = _cells[zUp * _gridSize + x].WaveAmplitude;
                float uU = _cells[zDown * _gridSize + x].WaveAmplitude;

                float laplacian = (uL + uR + uD + uU) - (4.0f * uC);
                float accel = (c2OverDx2 * laplacian) - (InteriorDampingRatePerSec * vC) - (RestoringStiffnessSq * uC);
                if (!float.IsFinite(accel)) accel = 0.0f;

                float vNext = Math.Clamp(vC + accel * dt, -MaxWaveVelocityMps, MaxWaveVelocityMps);
                float uNext = Math.Clamp(uC + vNext * dt, -MaxWaveAmplitudeMeters, MaxWaveAmplitudeMeters);

                if (MathF.Abs(vNext) < 1e-5f && MathF.Abs(uNext) < 1e-6f && MathF.Abs(accel) < 1e-4f)
                {
                    vNext = 0.0f;
                    uNext = 0.0f;
                    accel = 0.0f;
                }
                else
                {
                    activeCells++;
                }

                _nextVelocities[idx] = vNext;
                _nextAmplitudes[idx] = uNext;

                float absAccel = MathF.Abs(accel);
                _cellAccelerations[idx] = absAccel;

                // Dynamic shear strain from particle velocity + spatial displacement gradient
                float gradX = MathF.Abs(uR - uL) / (2.0f * _cellSizeMeters);
                float gradZ = MathF.Abs(uU - uD) / (2.0f * _cellSizeMeters);
                float dynamicStrain = (MathF.Abs(vNext) / MathF.Max(1.0f, effectiveWaveSpeed)) + 0.5f * (gradX + gradZ);
                float shearIncrement = EffectiveRockMassShearModulusPa * dynamicStrain * dt;

                // Accumulate shear stress while gently relaxing dormant stress
                float nextStress = cell.ShearStressPa * (1.0f - ShearRelaxationRatePerSec * dt) + shearIncrement;
                if (!float.IsFinite(nextStress) || nextStress < 1.0f) nextStress = 0.0f;
                cell.ShearStressPa = MathF.Min(nextStress, _rockFractureThresholdPa * 8.0f);

                float absAmp = MathF.Abs(uNext);
                if (absAmp > peakAmp) peakAmp = absAmp;
                if (cell.ShearStressPa > peakStress)
                {
                    peakStress = cell.ShearStressPa;
                    peakStressIdx = idx;
                }
                if (absAccel > peakAccel) peakAccel = absAccel;
            }
        }

        // 2. Commit wave state & evaluate rock shear fracture -> DfStructuralIntegrityScanner coupling
        int scansThisTick = 0;
        int tickCaveIns = 0;
        bool emittedFluxThisTick = false;

        for (int i = 0; i < _cellCount; i++)
        {
            ref CrustalStressCell cell = ref _cells[i];
            cell.WaveAmplitude = _nextAmplitudes[i];
            cell.WaveVelocity = _nextVelocities[i];

            if (cell.ShearStressPa >= _rockFractureThresholdPa &&
                (microTickIndex == 0 || microTickIndex >= _cellLastRuptureTick[i] + CellRuptureCooldownTicks))
            {
                _cellLastRuptureTick[i] = microTickIndex;

                // Stress drop releases 65% of accumulated shear into a secondary seismic rupture pulse
                float stressDropPa = cell.ShearStressPa * 0.65f;
                cell.ShearStressPa -= stressDropPa;

                float cellVolume = _cellSizeMeters * _cellSizeMeters * EffectiveStrataThicknessM;
                float cellMassKg = CrustalDensityKgM3 * cellVolume;
                float releasedStrainEnergyJ = 0.5f * (stressDropPa * stressDropPa / EffectiveRockMassShearModulusPa) * cellVolume;
                float ruptureKick = MathF.Sqrt((2.0f * releasedStrainEnergyJ * SeismicRadiatedEfficiency) / MathF.Max(1.0f, cellMassKg));
                ruptureKick = Math.Clamp(ruptureKick, 0.25f, MaxWaveVelocityMps * 0.5f);

                float sign = cell.WaveVelocity >= 0.0f ? -1.0f : 1.0f;
                cell.WaveVelocity = Math.Clamp(cell.WaveVelocity + sign * ruptureKick, -MaxWaveVelocityMps, MaxWaveVelocityMps);
                cell.LastImpulseTick = microTickIndex;

                float localAccel = MathF.Max(_cellAccelerations[i], ruptureKick / dt);
                _cellAccelerations[i] = localAccel;
                if (localAccel > peakAccel) peakAccel = localAccel;

                float scanY = ResolveScanElevationY(i, cell.GridX, cell.GridZ, voxelWorld);
                Vector3 epicenter = GridToWorldCenter(cell.GridX, cell.GridZ, scanY);

                int caveInsAtCell = 0;
                if (voxelWorld != null && enableCaveInCoupling && scansThisTick < MaxCaveInScansPerTick)
                {
                    scansThisTick++;
                    caveInsAtCell = CoupleFractureToVoxelCavern(voxelWorld, (int)MathF.Floor(epicenter.X), (int)MathF.Floor(scanY), (int)MathF.Floor(epicenter.Z), cell.ShearStressPa + stressDropPa);
                    tickCaveIns += caveInsAtCell;
                    _totalCaveInsTriggered += caveInsAtCell;
                }

                float mw = ComputeMomentMagnitude(MathF.Max(1.0f, releasedStrainEnergyJ));
                RecordTremorEvent(new SeismicTremorEvent
                {
                    Epicenter = epicenter,
                    MagnitudeMw = mw,
                    PeakAcceleration = localAccel,
                    TickIndex = microTickIndex,
                    TriggeredCaveInCount = caveInsAtCell
                });

                if (fluxBus != null)
                {
                    float ruptureMag = Math.Clamp((mw * 0.45f) + (ruptureKick * 0.05f), 0.25f, 4.0f);
                    float ruptureRadius = Math.Clamp(_cellSizeMeters * 3.0f, 16.0f, 64.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        epicenter,
                        ruptureMag,
                        ruptureRadius,
                        microTickIndex,
                        CausalFluxKind.SeismicStrain,
                        sourcePillarId: 10));
                    emittedFluxThisTick = true;
                }
            }
        }

        if (fluxBus != null && !emittedFluxThisTick && peakStress >= 1000.0f && microTickIndex >= _nextStressFluxEmitTick)
        {
            _nextStressFluxEmitTick = microTickIndex + 6;
            ref readonly CrustalStressCell peakCell = ref _cells[peakStressIdx];
            float stressY = _cellHasImpulseY[peakStressIdx] != 0 ? _cellImpulseY[peakStressIdx] : _gridOriginWorld.Y;
            Vector3 stressPos = GridToWorldCenter(peakCell.GridX, peakCell.GridZ, stressY);
            float stressMag = Math.Clamp(peakStress / _rockFractureThresholdPa, 0.08f, 3.0f);
            float stressRadius = Math.Clamp(_cellSizeMeters * 2.5f, 16.0f, 64.0f);
            fluxBus.Emit(CausalFluxQuantum.Create(
                stressPos,
                stressMag,
                stressRadius,
                microTickIndex,
                CausalFluxKind.SeismicStrain,
                sourcePillarId: 10));
        }

        _peakWaveAmplitude = peakAmp;
        _peakShearStressPa = peakStress;
        _peakGroundAccelerationMs2 = peakAccel;
        _activeCellCount = activeCells;

        if (_unifiedField != null)
        {
            int syncW = Math.Min(_gridSize, _unifiedField.CrustalWidthX);
            int syncD = Math.Min(_gridSize, _unifiedField.CrustalDepthZ);
            for (int z = 0; z < syncD; z++)
            {
                int row = z * _gridSize;
                for (int x = 0; x < syncW; x++)
                {
                    int idx = row + x;
                    ref readonly CrustalStressCell c = ref _cells[idx];
                    if (_unifiedField.TryGetCrustalCell(x, z, out CrustalProjectionCell proj))
                    {
                        proj.ShearStressPa = c.ShearStressPa;
                        proj.WaveAmplitude = c.WaveAmplitude;
                        proj.WaveVelocity = c.WaveVelocity;
                        proj.AccumulatedStressImpulseNs = 0.0f;
                        proj.LastImpulseTick = c.LastImpulseTick;
                        if (_cellHasImpulseY[idx] != 0 && proj.ElevationMeters == 0.0f)
                        {
                            proj.ElevationMeters = _cellImpulseY[idx];
                        }
                        _unifiedField.SetCrustalCell(x, z, in proj);
                    }
                }
            }
        }

        return tickCaveIns;
    }

    private void SampleExternalFluxAndInjectStress(CausalFluxBus fluxBus, ulong microTickIndex)
    {
        if (fluxBus.ActiveCount <= 0)
            return;

        float originShock = fluxBus.Sample(_gridOriginWorld, CausalFluxKind.KineticShockwave, microTickIndex);
        float originHydro = fluxBus.Sample(_gridOriginWorld, CausalFluxKind.HydrologyPressure, microTickIndex);
        WorldToGrid(_gridOriginWorld, out int ox, out int oz);
        int originCellIdx = oz * _gridSize + ox;

        if (originShock > 0.0f || originHydro > 0.0f)
        {
            float velKick = Math.Clamp(originShock * 2.5f * FixedDtSeconds, 0.0f, 4.0f);
            float shearKick = Math.Clamp(
                ((originShock * 60_000.0f) + (originHydro * 40_000.0f)) * FixedDtSeconds,
                0.0f,
                _rockFractureThresholdPa * 0.5f);
            ApplyCellImpulse(ox, oz, velKick, shearKick, _gridOriginWorld.Y, microTickIndex);
        }

        int recentCount = fluxBus.CopyRecent(_fluxScratch);
        int coupledCells = 0;
        Span<int> coupledIndices = stackalloc int[4];

        for (int i = 0; i < recentCount && coupledCells < 4; i++)
        {
            ref readonly CausalFluxQuantum q = ref _fluxScratch[i];
            if (q.Kind != CausalFluxKind.KineticShockwave && q.Kind != CausalFluxKind.HydrologyPressure)
                continue;
            if (q.EmittedTick > microTickIndex || (microTickIndex - q.EmittedTick) > 60)
                continue;

            WorldToGrid(q.WorldPosition, out int qx, out int qz);
            int cellIdx = qz * _gridSize + qx;
            if ((originShock > 0.0f || originHydro > 0.0f) && cellIdx == originCellIdx)
                continue;

            bool alreadyCoupled = false;
            for (int k = 0; k < coupledCells; k++)
            {
                if (coupledIndices[k] == cellIdx)
                {
                    alreadyCoupled = true;
                    break;
                }
            }
            if (alreadyCoupled)
                continue;

            float localShock = fluxBus.Sample(q.WorldPosition, CausalFluxKind.KineticShockwave, microTickIndex);
            float localHydro = fluxBus.Sample(q.WorldPosition, CausalFluxKind.HydrologyPressure, microTickIndex);
            if (localShock <= 0.0f && localHydro <= 0.0f)
                continue;

            float velKick = Math.Clamp(localShock * 2.5f * FixedDtSeconds, 0.0f, 4.0f);
            float shearKick = Math.Clamp(
                ((localShock * 60_000.0f) + (localHydro * 40_000.0f)) * FixedDtSeconds,
                0.0f,
                _rockFractureThresholdPa * 0.5f);
            ApplyCellImpulse(qx, qz, velKick, shearKick, q.WorldPosition.Y, microTickIndex);
            coupledIndices[coupledCells++] = cellIdx;
        }
    }

    private float ResolveScanElevationY(int cellIdx, int gx, int gz, VoxelWorld? voxelWorld)
    {
        if (_cellHasImpulseY[cellIdx] != 0)
            return _cellImpulseY[cellIdx];

        if (voxelWorld?.Stratigraphy != null)
        {
            Vector3 center = GridToWorldCenter(gx, gz);
            return voxelWorld.Stratigraphy.GetSurfaceElevation((int)MathF.Floor(center.X), (int)MathF.Floor(center.Z)) - 6.0f;
        }

        return _gridOriginWorld.Y;
    }

    private int CoupleFractureToVoxelCavern(VoxelWorld voxelWorld, int wx, int wy, int wz, float totalShearPa)
    {
        int directFractures = 0;

        // Fracture weakened cavern ceiling keystones if seismic shear exceeds material shear fracture strength
        for (int dy = -2; dy <= 10; dy++)
        {
            int checkY = wy + dy;
            Voxel ceiling = voxelWorld.GetVoxel(wx, checkY, wz);
            if (!ceiling.IsSolid) continue;

            Voxel below = voxelWorld.GetVoxel(wx, checkY - 1, wz);
            if (!below.IsAir) continue;

            var props = MaterialRegistry.GetProperties(ceiling.Material);
            float shearFracturePa = MathF.Max(10_000.0f, props.ShearFracture * 1000.0f);
            if (totalShearPa >= shearFracturePa * 0.5f)
            {
                voxelWorld.SetVoxel(wx, checkY, wz, Voxel.Air);
                directFractures++;
                break;
            }
        }

        int caveIns = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(
            voxelWorld,
            wx,
            wy,
            wz,
            _caveInScratch,
            scanRadius: 6,
            scanHeight: 14);

        return directFractures + caveIns;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeMomentMagnitude(float seismicEnergyJoules)
    {
        // Gutenberg-Richter energy-magnitude relation: log10(E_s) = 1.5 * M_w + 4.8
        float logE = MathF.Log10(MathF.Max(1.0f, seismicEnergyJoules));
        return Math.Clamp((logE - 4.8f) / 1.5f, 0.0f, 9.5f);
    }

    private void RecordTremorEvent(in SeismicTremorEvent evt)
    {
        _totalTremorEvents++;
        if (evt.MagnitudeMw > _maxMagnitudeMw)
            _maxMagnitudeMw = evt.MagnitudeMw;

        int maxEvents = _recentEvents.Length;
        if (_recentEventCount < maxEvents)
        {
            _recentEvents[_recentEventCount++] = evt;
        }
        else
        {
            // Shift left in fixed ring to keep chronological order without allocating
            Array.Copy(_recentEvents, 1, _recentEvents, 0, maxEvents - 1);
            _recentEvents[maxEvents - 1] = evt;
        }
    }

    /// <summary>
    /// Samples bilinearly interpolated scalar ground acceleration (m/s^2) at <paramref name="worldPos"/>.
    /// Zero steady-state heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float SampleGroundAcceleration(Vector3 worldPos)
    {
        if (!float.IsFinite(worldPos.X) || !float.IsFinite(worldPos.Z))
            return 0.0f;

        float halfGrid = _gridSize * 0.5f;
        float gxF = (worldPos.X - _gridOriginWorld.X) / _cellSizeMeters + halfGrid - 0.5f;
        float gzF = (worldPos.Z - _gridOriginWorld.Z) / _cellSizeMeters + halfGrid - 0.5f;

        int maxIdx = _gridSize - 1;
        if (gxF < -0.5f || gxF > maxIdx + 0.5f || gzF < -0.5f || gzF > maxIdx + 0.5f)
            return 0.0f;

        gxF = Math.Clamp(gxF, 0.0f, maxIdx);
        gzF = Math.Clamp(gzF, 0.0f, maxIdx);

        int x0 = (int)MathF.Floor(gxF);
        int z0 = (int)MathF.Floor(gzF);
        int x1 = Math.Min(x0 + 1, maxIdx);
        int z1 = Math.Min(z0 + 1, maxIdx);

        float tx = gxF - x0;
        float tz = gzF - z0;

        float a00 = _cellAccelerations[z0 * _gridSize + x0];
        float a10 = _cellAccelerations[z0 * _gridSize + x1];
        float a01 = _cellAccelerations[z1 * _gridSize + x0];
        float a11 = _cellAccelerations[z1 * _gridSize + x1];

        float a0 = a00 + (a10 - a00) * tx;
        float a1 = a01 + (a11 - a01) * tx;
        return a0 + (a1 - a0) * tz;
    }

    /// <summary>
    /// Copies the current simulation state into a caller-provided <see cref="TectonicSeismicSnapshot"/>
    /// with 0-byte heap allocations.
    /// </summary>
    public void CopySnapshotTo(TectonicSeismicSnapshot destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (destination.GridSize != _gridSize)
            throw new ArgumentException($"Snapshot GridSize ({destination.GridSize}) does not match engine GridSize ({_gridSize}).", nameof(destination));

        destination.GridOriginWorld = _gridOriginWorld;
        destination.TickIndex = _currentTick;
        destination.PeakWaveAmplitude = _peakWaveAmplitude;
        destination.PeakShearStressPa = _peakShearStressPa;
        destination.PeakGroundAccelerationMs2 = _peakGroundAccelerationMs2;
        destination.MaxMagnitudeMw = _maxMagnitudeMw;
        destination.ActiveCellCount = _activeCellCount;
        destination.TotalTremorEvents = _totalTremorEvents;
        destination.TotalCaveInsTriggered = _totalCaveInsTriggered;
        destination.RecentEventCount = Math.Min(_recentEventCount, destination.RecentEvents.Length);

        _cells.AsReadOnlySpan().CopyTo(destination.Cells);
        _cellAccelerations.AsReadOnlySpan().CopyTo(destination.CellAccelerationsMs2);
        if (destination.RecentEventCount > 0)
        {
            Array.Copy(_recentEvents, destination.RecentEvents, destination.RecentEventCount);
        }
    }

    /// <summary>
    /// Returns a lock-safe, zero-allocation snapshot from the engine's internal ping-pong buffer.
    /// </summary>
    public TectonicSeismicSnapshot GetSnapshot()
    {
        _snapshotBufferIdx ^= 1;
        TectonicSeismicSnapshot target = _snapshotBuffers[_snapshotBufferIdx];
        CopySnapshotTo(target);
        return target;
    }
}
