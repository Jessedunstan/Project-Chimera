using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Core.Macro.Thermodynamics;

/// <summary>
/// Deterministic 60Hz 3D Fourier Geothermal Thermodynamics &amp; Hydrothermal Steam Explosion Engine.
/// Pure C# Model-View Isolation (Law I), 0-byte steady-state GC allocations.
///
/// Physical Capabilities:
/// 1. 3D Fourier Heat Conduction (dQ/dt = -k * ∇²T) with numerical stability clamping.
/// 2. Vertical Magma Convection transferring buoyant heat upward through liquid columns.
/// 3. Hydrothermal Steam &amp; Flash Explosions when liquid water contacts high-temp magma (&gt;1,100K).
/// 4. Contact face instant quenching of magma into solid MaterialId.RockObsidian.
/// 5. Pneumatic impulse calculation (1,600x steam expansion) shattering brittle rock overhangs.
/// </summary>
public sealed class GeothermalThermodynamicsEngine
{
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime; // 60Hz discrete tick
    public const float ConvectionRate = 1.85f;        // Buoyant upward advection multiplier
    public const float DiffusionRate = 0.08f;         // Numerical stability conduction rate

    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }

    private readonly ContiguousBuffer<UnifiedCellState> _unifiedCells;
    private readonly ContiguousBuffer<VoxelThermalState> _thermalCells;
    private readonly ContiguousBuffer<VoxelThermalState> _thermalScratch;
    private readonly ContiguousBuffer<float> _lastSyncedFieldTempK;
    private readonly ContiguousBuffer<MaterialId> _lastSyncedMaterial;
    private UnifiedPotentialField? _unifiedField;

    // Fixed pre-allocated unmanaged explosion event buffer (Zero GC allocation)
    private readonly ContiguousBuffer<SteamExplosionEvent> _explosionEvents;
    private int _explosionEventCount;
    private const int MaxExplosionEvents = 256;

    // Live Metrics & Telemetry
    public ulong TotalTicksExecuted { get; private set; }
    public int TotalQuenchedObsidian { get; private set; }
    public int TotalSteamExplosions { get; private set; }
    public float PeakSteamPressureKPa { get; private set; }
    public float TotalThermalEnergyJoules { get; private set; }
    public int ActiveMagmaCells { get; private set; }
    public int ActiveWaterCells { get; private set; }
    public int ShatteredOverhangBlocks { get; private set; }
    public UnifiedPotentialField? UnifiedField => _unifiedField;

    public GeothermalThermodynamicsEngine(int sizeX, int sizeY, int sizeZ)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
            throw new ArgumentOutOfRangeException(nameof(sizeX), "Dimensions must be positive.");

        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        int total = sizeX * sizeY * sizeZ;
        _unifiedCells = new ContiguousBuffer<UnifiedCellState>(total) { Count = total };
        _thermalCells = new ContiguousBuffer<VoxelThermalState>(total) { Count = total };
        _thermalScratch = new ContiguousBuffer<VoxelThermalState>(total) { Count = total };
        _lastSyncedFieldTempK = new ContiguousBuffer<float>(total) { Count = total };
        _lastSyncedMaterial = new ContiguousBuffer<MaterialId>(total) { Count = total };
        _explosionEvents = new ContiguousBuffer<SteamExplosionEvent>(MaxExplosionEvents) { Count = MaxExplosionEvents };

        // Initialize cells to ambient room temperature (293.15 K = 20°C)
        for (int i = 0; i < total; i++)
        {
            _unifiedCells[i] = UnifiedCellState.CreateDefault();
            _thermalCells[i] = VoxelThermalState.CreateDefault(MaterialId.None, UnifiedCellState.DefaultTemperatureKelvin);
            _thermalScratch[i] = _thermalCells[i];
            _lastSyncedFieldTempK[i] = UnifiedCellState.DefaultTemperatureKelvin;
            _lastSyncedMaterial[i] = MaterialId.None;
        }
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> to delegate Kelvin thermal state,
    /// magma quenching, and hydrothermal steam flash events with zero steady-state GC.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField)
    {
        _unifiedField = unifiedField;
        if (unifiedField == null)
        {
            return;
        }

        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _thermalCells[idx];
                    bool localIsDefault = cell.Material == MaterialId.None &&
                                          MathF.Abs(cell.TemperatureKelvin - UnifiedCellState.DefaultTemperatureKelvin) < 1e-3f;

                    if (unifiedField.TryGetCell(x, y, z, out UnifiedCellState uCell))
                    {
                        bool fieldIsNonDefault = MathF.Abs(uCell.TemperatureKelvin - UnifiedCellState.DefaultTemperatureKelvin) > 1e-3f ||
                                                 uCell.MaterialIdRaw != 0;
                        if (localIsDefault && fieldIsNonDefault)
                        {
                            MaterialId mat = Enum.IsDefined(typeof(MaterialId), uCell.MaterialIdRaw)
                                ? (MaterialId)uCell.MaterialIdRaw
                                : MaterialId.None;
                            cell = VoxelThermalState.CreateDefault(mat, uCell.TemperatureKelvin);
                            _thermalScratch[idx] = cell;
                            _unifiedCells[idx] = uCell;
                            _lastSyncedFieldTempK[idx] = uCell.TemperatureKelvin;
                            _lastSyncedMaterial[idx] = mat;
                        }
                        else
                        {
                            SyncCellToUnifiedField(unifiedField, x, y, z, in cell);
                            _lastSyncedFieldTempK[idx] = cell.TemperatureKelvin;
                            _lastSyncedMaterial[idx] = cell.Material;
                        }
                    }
                    else if (!localIsDefault)
                    {
                        SyncCellToUnifiedField(unifiedField, x, y, z, in cell);
                        _lastSyncedFieldTempK[idx] = cell.TemperatureKelvin;
                        _lastSyncedMaterial[idx] = cell.Material;
                    }
                    else
                    {
                        _lastSyncedFieldTempK[idx] = UnifiedCellState.DefaultTemperatureKelvin;
                        _lastSyncedMaterial[idx] = MaterialId.None;
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)SizeX && (uint)y < (uint)SizeY && (uint)z < (uint)SizeZ;

    public ref VoxelThermalState GetCell(int x, int y, int z) =>
        ref _thermalCells[GetIndex(x, y, z)];

    public void SetCell(int x, int y, int z, MaterialId material, float temperatureKelvin)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        _thermalCells[idx] = VoxelThermalState.CreateDefault(material, temperatureKelvin);
        _thermalScratch[idx] = _thermalCells[idx];
        SyncLocalUnifiedCell(ref _unifiedCells[idx], in _thermalCells[idx]);

        if (_unifiedField != null)
        {
            SyncCellToUnifiedField(_unifiedField, x, y, z, in _thermalCells[idx]);
            _lastSyncedFieldTempK[idx] = _thermalCells[idx].TemperatureKelvin;
            _lastSyncedMaterial[idx] = _thermalCells[idx].Material;
        }
    }

    /// <summary>
    /// Returns read-only span of recent hydrothermal flash-steam explosion events emitted during the last tick.
    /// Zero heap allocation.
    /// </summary>
    public ReadOnlySpan<SteamExplosionEvent> GetRecentExplosions() =>
        _explosionEvents.AsReadOnlySpan().Slice(0, _explosionEventCount);

    /// <summary>
    /// Discrete 60Hz tick step for geothermal thermodynamics and steam reactions.
    /// Guaranteed 0-byte steady-state GC allocation.
    /// </summary>
    public void Step(ulong microTickIndex)
    {
        _explosionEventCount = 0;
        int magmaCount = 0;
        int waterCount = 0;
        float totalEnergy = 0.0f;

        // 0. Pull external Kelvin thermal updates from attached UnifiedPotentialField
        if (_unifiedField != null)
        {
            for (int y = 0; y < SizeY; y++)
            {
                for (int z = 0; z < SizeZ; z++)
                {
                    for (int x = 0; x < SizeX; x++)
                    {
                        int idx = GetIndex(x, y, z);
                        if (_unifiedField.TryGetCell(x, y, z, out UnifiedCellState uCell))
                        {
                            float fieldDeltaK = uCell.TemperatureKelvin - _lastSyncedFieldTempK[idx];
                            if (MathF.Abs(fieldDeltaK) > 1e-5f)
                            {
                                _thermalCells[idx].TemperatureKelvin = MathF.Max(0.0f, _thermalCells[idx].TemperatureKelvin + fieldDeltaK);
                                _lastSyncedFieldTempK[idx] = uCell.TemperatureKelvin;
                            }
                        }
                    }
                }
            }
        }

        // 1. Copy current cells to next buffer as baseline
        _thermalCells.AsReadOnlySpan().CopyTo(_thermalScratch.AsSpan());

        // 2. Perform 3D Fourier Conduction, Magma Convection & Flash Steam Interactions
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int centerIdx = GetIndex(x, y, z);
                    ref readonly var center = ref _thermalCells[centerIdx];

                    if (center.Material == MaterialId.LiquidMagma) magmaCount++;
                    else if (center.Material == MaterialId.LiquidWater) waterCount++;

                    totalEnergy += center.TemperatureKelvin * center.HeatCapacity;

                    // Skip insulated boundaries or vacuum
                    if (center.IsInsulated) continue;

                    float currentTemp = center.TemperatureKelvin;
                    float deltaT = 0.0f;

                    // Fourier Conduction: 6-connectivity Laplacian stencil
                    if (x > 0) EvaluateConduction(in center, in _thermalCells[GetIndex(x - 1, y, z)], ref deltaT);
                    if (x < SizeX - 1) EvaluateConduction(in center, in _thermalCells[GetIndex(x + 1, y, z)], ref deltaT);
                    if (z > 0) EvaluateConduction(in center, in _thermalCells[GetIndex(x, y, z - 1)], ref deltaT);
                    if (z < SizeZ - 1) EvaluateConduction(in center, in _thermalCells[GetIndex(x, y, z + 1)], ref deltaT);
                    if (y > 0) EvaluateConduction(in center, in _thermalCells[GetIndex(x, y - 1, z)], ref deltaT);
                    if (y < SizeY - 1) EvaluateConduction(in center, in _thermalCells[GetIndex(x, y + 1, z)], ref deltaT);

                    // Buoyant Magma Convection: Upward heat transfer in vertical columns
                    float convectionFlux = 0.0f;
                    if (center.Material == MaterialId.LiquidMagma)
                    {
                        if (y > 0)
                        {
                            ref readonly var below = ref _thermalCells[GetIndex(x, y - 1, z)];
                            if (below.Material == MaterialId.LiquidMagma && below.TemperatureKelvin > currentTemp)
                            {
                                convectionFlux += (below.TemperatureKelvin - currentTemp) * ConvectionRate * FixedDeltaTime;
                            }
                        }
                        if (y < SizeY - 1)
                        {
                            ref readonly var above = ref _thermalCells[GetIndex(x, y + 1, z)];
                            if (above.Material == MaterialId.LiquidMagma && currentTemp > above.TemperatureKelvin)
                            {
                                convectionFlux -= (currentTemp - above.TemperatureKelvin) * ConvectionRate * FixedDeltaTime;
                            }
                        }
                    }

                    // Apply heat conduction and buoyant convection to next buffer
                    float conductionDelta = deltaT * FixedDeltaTime * DiffusionRate;
                    float newTemp = currentTemp + conductionDelta + convectionFlux;
                    if (newTemp < 0.0f) newTemp = 0.0f;
                    _thermalScratch[centerIdx].TemperatureKelvin = newTemp;

                    // 3. Hydrothermal Steam & Flash Explosions (Water contacting Magma T > 1,100K)
                    if (center.Material == MaterialId.LiquidWater)
                    {
                        CheckAndExecuteHydrothermalFlash(x, y, z, centerIdx);
                    }
                }
            }
        }

        // 4. Phase change transitions (Melting, Boiling, Quenching)
        Span<VoxelThermalState> nextSpan = _thermalScratch.AsSpan();
        for (int i = 0; i < nextSpan.Length; i++)
        {
            ref var cell = ref nextSpan[i];
            if (PhaseChangeRule.EvaluatePhaseChange(in cell, out var transition))
            {
                cell.Material = transition.TargetMaterial;
                cell.PhaseStateFlags = transition.NewPhaseFlags;

                if (transition.TargetMaterial == MaterialId.RockObsidian)
                {
                    cell.HeatCapacity = 920.0f;
                    cell.ThermalConductivity = 1.3f;
                    TotalQuenchedObsidian++;
                }
                else if (transition.TargetMaterial == MaterialId.LiquidMagma)
                {
                    cell.HeatCapacity = 1400.0f;
                    cell.ThermalConductivity = 2.8f;
                }
            }
        }

        // 5. Swap buffer and mirror into UnifiedCellState contiguous storage
        _thermalScratch.AsReadOnlySpan().CopyTo(_thermalCells.AsSpan());
        for (int i = 0; i < _thermalCells.Count; i++)
        {
            SyncLocalUnifiedCell(ref _unifiedCells[i], in _thermalCells[i]);
        }

        // 6. Delegate Kelvin thermal state, magma quenching & steam flash state to UnifiedPotentialField
        if (_unifiedField != null)
        {
            for (int y = 0; y < SizeY; y++)
            {
                for (int z = 0; z < SizeZ; z++)
                {
                    for (int x = 0; x < SizeX; x++)
                    {
                        int idx = GetIndex(x, y, z);
                        ref readonly var cur = ref _thermalCells[idx];
                        bool inField = _unifiedField.TryGetCell(x, y, z, out UnifiedCellState uCell);
                        bool nonDefault = cur.Material != MaterialId.None ||
                                          MathF.Abs(cur.TemperatureKelvin - UnifiedCellState.DefaultTemperatureKelvin) > 1e-4f ||
                                          cur.IsGas ||
                                          cur.IsQuenched ||
                                          inField;

                        if (!nonDefault) continue;

                        float currentFieldK = inField ? uCell.TemperatureKelvin : UnifiedCellState.DefaultTemperatureKelvin;
                        float deltaK = cur.TemperatureKelvin - currentFieldK;
                        if (MathF.Abs(deltaK) > 1e-5f)
                        {
                            float cap = UnifiedCellState.DefaultThermalCapacityJPerK +
                                        (inField ? MathF.Max(0.0f, uCell.WaterMassKg) * 4184.0f : 0.0f);
                            _unifiedField.AddThermalEnthalpy(x, y, z, deltaK * cap);
                        }

                        if (cur.Material != _lastSyncedMaterial[idx] || !inField || cur.IsGas || cur.IsQuenched)
                        {
                            SyncCellMetadataToUnifiedField(_unifiedField, x, y, z, in cur, _lastSyncedMaterial[idx]);
                            _lastSyncedMaterial[idx] = cur.Material;
                        }

                        _lastSyncedFieldTempK[idx] = cur.TemperatureKelvin;
                    }
                }
            }

            for (int e = 0; e < _explosionEventCount; e++)
            {
                ref readonly SteamExplosionEvent ev = ref _explosionEvents[e];
                int ex = (int)MathF.Floor(ev.Position.X);
                int ey = (int)MathF.Floor(ev.Position.Y);
                int ez = (int)MathF.Floor(ev.Position.Z);
                _unifiedField.AddElasticStress(
                    ex,
                    ey,
                    ez,
                    ev.PressureKPa * 1000.0f,
                    ev.ShatteredRock ? 1.0f : 0.0f,
                    ev.ImpulseVector.Length());
            }
        }

        ActiveMagmaCells = magmaCount;
        ActiveWaterCells = waterCount;
        TotalThermalEnergyJoules = totalEnergy;
        TotalTicksExecuted = microTickIndex + 1;
    }

    private static void SyncCellToUnifiedField(
        UnifiedPotentialField field,
        int x,
        int y,
        int z,
        in VoxelThermalState cell)
    {
        if (!field.TryGetCell(x, y, z, out UnifiedCellState uCell))
        {
            uCell = UnifiedCellState.CreateDefault();
        }

        float safeTempK = float.IsFinite(cell.TemperatureKelvin) ? MathF.Max(0.0f, cell.TemperatureKelvin) : UnifiedCellState.DefaultTemperatureKelvin;
        if (cell.Material == MaterialId.LiquidWater && uCell.WaterMassKg <= 0.0f)
        {
            uCell.WaterMassKg = 1000.0f;
            uCell.HydrostaticHeadMeters = 1.0f;
        }

        float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, uCell.WaterMassKg) * 4184.0f);
        uCell.TemperatureKelvin = safeTempK;
        uCell.ThermalEnthalpyJ = (safeTempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
        uCell.ThermalConductivityWmk = cell.ThermalConductivity > 0.0f ? cell.ThermalConductivity : UnifiedCellState.DefaultThermalConductivityWmk;
        uCell.MaterialIdRaw = (ushort)cell.Material;

        if (cell.IsSolid) uCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

        if (cell.IsLiquid) uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;

        field.SetCell(x, y, z, in uCell);
    }

    private static void SyncCellMetadataToUnifiedField(
        UnifiedPotentialField field,
        int x,
        int y,
        int z,
        in VoxelThermalState cur,
        MaterialId prevMaterial)
    {
        if (!field.TryGetCell(x, y, z, out UnifiedCellState uCell))
        {
            uCell = UnifiedCellState.CreateDefault();
        }

        uCell.MaterialIdRaw = (ushort)cur.Material;
        uCell.ThermalConductivityWmk = cur.ThermalConductivity > 0.0f ? cur.ThermalConductivity : UnifiedCellState.DefaultThermalConductivityWmk;

        if (cur.IsSolid) uCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

        if (cur.IsLiquid) uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;

        if (cur.IsGas && (cur.PhaseStateFlags & VoxelThermalState.PhaseSuperheated) != 0)
        {
            float vaporizedKg = MathF.Max(uCell.WaterMassKg, 1.0f);
            if (prevMaterial == MaterialId.LiquidWater || uCell.WaterMassKg > 0.0f)
            {
                uCell.SteamMassKg = MathF.Max(uCell.SteamMassKg, vaporizedKg);
            }
            uCell.WaterMassKg = 0.0f;
            uCell.HydrostaticHeadMeters = 0.0f;
        }
        else if (cur.Material == MaterialId.None && prevMaterial != MaterialId.None && !cur.IsGas)
        {
            uCell.FractureDamage01 = 1.0f;
            uCell.Flags |= (ushort)UnifiedCellFlags.Fractured;
        }

        field.SetCell(x, y, z, in uCell);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SyncLocalUnifiedCell(ref UnifiedCellState uCell, in VoxelThermalState cell)
    {
        float safeTempK = float.IsFinite(cell.TemperatureKelvin) ? MathF.Max(0.0f, cell.TemperatureKelvin) : UnifiedCellState.DefaultTemperatureKelvin;
        if (cell.Material == MaterialId.LiquidWater && uCell.WaterMassKg <= 0.0f)
        {
            uCell.WaterMassKg = 1000.0f;
            uCell.HydrostaticHeadMeters = 1.0f;
        }
        else if (cell.IsGas && (cell.PhaseStateFlags & VoxelThermalState.PhaseSuperheated) != 0)
        {
            uCell.SteamMassKg = MathF.Max(uCell.SteamMassKg, MathF.Max(1.0f, uCell.WaterMassKg));
            uCell.WaterMassKg = 0.0f;
            uCell.HydrostaticHeadMeters = 0.0f;
        }

        float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, uCell.WaterMassKg) * 4184.0f);
        uCell.TemperatureKelvin = safeTempK;
        uCell.ThermalEnthalpyJ = (safeTempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
        uCell.ThermalConductivityWmk = cell.ThermalConductivity > 0.0f ? cell.ThermalConductivity : UnifiedCellState.DefaultThermalConductivityWmk;
        uCell.MaterialIdRaw = (ushort)cell.Material;
        uCell.Flags |= (ushort)UnifiedCellFlags.Active;

        if (cell.IsSolid) uCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

        if (cell.IsLiquid) uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateConduction(in VoxelThermalState center, in VoxelThermalState neighbor, ref float deltaT)
    {
        if (neighbor.IsInsulated) return;
        float k1 = center.ThermalConductivity;
        float k2 = neighbor.ThermalConductivity;
        float kEff = (k1 + k2) > 0.0001f ? (2.0f * k1 * k2) / (k1 + k2) : 0.0f;
        deltaT += kEff * (neighbor.TemperatureKelvin - center.TemperatureKelvin);
    }

    private void CheckAndExecuteHydrothermalFlash(int x, int y, int z, int waterIdx)
    {
        int magmaX = -1, magmaY = -1, magmaZ = -1;
        float magmaTemp = 0.0f;

        if (y > 0 && IsHotMagma(x, y - 1, z, out magmaTemp)) { magmaX = x; magmaY = y - 1; magmaZ = z; }
        else if (x > 0 && IsHotMagma(x - 1, y, z, out magmaTemp)) { magmaX = x - 1; magmaY = y; magmaZ = z; }
        else if (x < SizeX - 1 && IsHotMagma(x + 1, y, z, out magmaTemp)) { magmaX = x + 1; magmaY = y; magmaZ = z; }
        else if (z > 0 && IsHotMagma(x, y, z - 1, out magmaTemp)) { magmaX = x; magmaY = y; magmaZ = z - 1; }
        else if (z < SizeZ - 1 && IsHotMagma(x, y, z + 1, out magmaTemp)) { magmaX = x; magmaY = y; magmaZ = z + 1; }
        else if (y < SizeY - 1 && IsHotMagma(x, y + 1, z, out magmaTemp)) { magmaX = x; magmaY = y + 1; magmaZ = z; }

        if (magmaX < 0) return;

        // a. Water flashes to high-pressure steam (1,600x volume expansion)
        _thermalScratch[waterIdx].Material = MaterialId.None;
        _thermalScratch[waterIdx].PhaseStateFlags = VoxelThermalState.PhaseGas | VoxelThermalState.PhaseSuperheated;
        _thermalScratch[waterIdx].TemperatureKelvin = 423.15f; // Superheated steam at 150°C

        // b. Contact face instantly quenches magma into solid MaterialId.RockObsidian
        int magmaIdx = GetIndex(magmaX, magmaY, magmaZ);
        _thermalScratch[magmaIdx].Material = MaterialId.RockObsidian;
        _thermalScratch[magmaIdx].PhaseStateFlags = VoxelThermalState.PhaseSolid | VoxelThermalState.PhaseQuenched;
        _thermalScratch[magmaIdx].TemperatureKelvin = 820.0f;
        _thermalScratch[magmaIdx].HeatCapacity = 920.0f;
        _thermalScratch[magmaIdx].ThermalConductivity = 1.3f;
        TotalQuenchedObsidian++;

        // c. Local pneumatic impulse calculation
        float steamVolumeLiters = 1000.0f * PhaseChangeRule.WaterToSteamVolumeExpansion;
        const float impulseMagnitude = 28.5f;
        var blastDir = new SVector3(x - magmaX, (y - magmaY) + 1.8f, z - magmaZ);
        blastDir = blastDir.LengthSquared() > 0.001f
            ? SVector3.Normalize(blastDir)
            : SVector3.UnitY;

        var impulseVector = blastDir * impulseMagnitude;
        float pressureKPa = 1250.0f + ((magmaTemp - 1100.0f) * 4.2f);

        if (pressureKPa > PeakSteamPressureKPa)
            PeakSteamPressureKPa = pressureKPa;

        // d. Shatter brittle rock overhangs directly above the steam blast
        bool shattered = false;
        if (y + 1 < SizeY)
        {
            int aboveIdx = GetIndex(x, y + 1, z);
            var aboveMat = _thermalCells[aboveIdx].Material;
            if (aboveMat == MaterialId.RockBasalt || aboveMat == MaterialId.RockGranite || aboveMat == MaterialId.RockLimestone)
            {
                _thermalScratch[aboveIdx].Material = MaterialId.None;
                _thermalScratch[aboveIdx].PhaseStateFlags = VoxelThermalState.PhaseGas;
                ShatteredOverhangBlocks++;
                shattered = true;
            }
        }

        if (_explosionEventCount < MaxExplosionEvents)
        {
            _explosionEvents[_explosionEventCount++] = new SteamExplosionEvent(
                new SVector3(x, y, z),
                impulseVector,
                pressureKPa,
                magmaTemp,
                steamVolumeLiters,
                1,
                shattered
            );
        }

        TotalSteamExplosions++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsHotMagma(int x, int y, int z, out float temp)
    {
        temp = 0.0f;
        if (!InBounds(x, y, z)) return false;
        ref readonly var cell = ref _thermalCells[GetIndex(x, y, z)];
        if (cell.Material == MaterialId.LiquidMagma && cell.TemperatureKelvin >= PhaseChangeRule.MagmaFlashSteamThresholdK)
        {
            temp = cell.TemperatureKelvin;
            return true;
        }
        return false;
    }
}
