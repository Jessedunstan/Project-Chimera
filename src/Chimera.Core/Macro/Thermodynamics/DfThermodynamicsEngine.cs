using System;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;

namespace Chimera.Core.Macro.Thermodynamics;

/// <summary>
/// Deterministic 3D thermodynamics simulation engine backed by <see cref="UnifiedCellState"/>
/// with a Dwarf Fortress Urist adapter (<see cref="UnifiedCellState.KelvinToUrist"/> / <see cref="UnifiedCellState.UristToKelvin"/>).
/// Models Fourier thermal conduction, geothermal depth gradients, ignition flashpoints,
/// and phase transitions (Ice -> Water -> Steam, Rock -> Magma -> Obsidian). Zero heap allocations.
/// </summary>
public sealed class DfThermodynamicsEngine
{
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }

    private readonly ContiguousBuffer<UnifiedCellState> _unifiedCells;
    private readonly ContiguousBuffer<DfThermalCell> _uristAdapterCells;
    private readonly ContiguousBuffer<float> _nextTempsK;
    private readonly ContiguousBuffer<float> _lastSyncedFieldTempK;
    private UnifiedPotentialField? _unifiedField;

    // Monitoring metrics
    public int TotalIgnitedTiles { get; private set; }
    public int TotalPhaseTransitions { get; private set; }
    public UnifiedPotentialField? UnifiedField => _unifiedField;

    public DfThermodynamicsEngine(int sizeX, int sizeY, int sizeZ)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        int total = sizeX * sizeY * sizeZ;
        _unifiedCells = new ContiguousBuffer<UnifiedCellState>(total) { Count = total };
        _uristAdapterCells = new ContiguousBuffer<DfThermalCell>(total) { Count = total };
        _nextTempsK = new ContiguousBuffer<float>(total) { Count = total };
        _lastSyncedFieldTempK = new ContiguousBuffer<float>(total) { Count = total };

        // Initialize cells to canonical ambient room temperature via UnifiedCellState Kelvin <-> Urist adapter
        float defaultTempK = UnifiedCellState.DefaultTemperatureKelvin;
        float defaultUrist = UnifiedCellState.KelvinToUrist(defaultTempK);
        for (int i = 0; i < total; i++)
        {
            UnifiedCellState u = UnifiedCellState.CreateDefault();
            u.TemperatureKelvin = defaultTempK;
            u.ThermalConductivityWmk = 0.05f; // Ambient air insulation
            _unifiedCells[i] = u;

            _uristAdapterCells[i] = new DfThermalCell
            {
                TemperatureUrist = defaultUrist,
                SpecificHeat = UnifiedCellState.DefaultThermalCapacityJPerK,
                ThermalConductivity = 0.05f
            };
            _nextTempsK[i] = defaultTempK;
            _lastSyncedFieldTempK[i] = defaultTempK;
        }
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> for Cluster 1 thermal enthalpy
    /// and Kelvin &lt;-&gt; Urist synchronization. Zero heap allocations after startup.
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
                    ref var cell = ref _uristAdapterCells[idx];
                    ref var uLocal = ref _unifiedCells[idx];
                    float localK = UnifiedCellState.UristToKelvin(cell.TemperatureUrist);
                    uLocal.TemperatureKelvin = localK;
                    bool localIsDefault = cell.MaterialCode == DfMaterialManifest.MatNone &&
                                          MathF.Abs(cell.TemperatureUrist - UnifiedCellState.DefaultUristTemperature) < 1e-2f;

                    if (unifiedField.TryGetCell(x, y, z, out UnifiedCellState uCell))
                    {
                        bool fieldIsNonDefault = MathF.Abs(uCell.TemperatureKelvin - UnifiedCellState.DefaultTemperatureKelvin) > 1e-3f ||
                                                 MathF.Abs(uCell.ThermalEnthalpyJ) > 1e-3f;
                        if (localIsDefault && fieldIsNonDefault)
                        {
                            cell.TemperatureUrist = Math.Clamp(UnifiedCellState.KelvinToUrist(uCell.TemperatureKelvin), 0.0f, 50000.0f);
                            uLocal.TemperatureKelvin = uCell.TemperatureKelvin;
                            uLocal.ThermalEnthalpyJ = uCell.ThermalEnthalpyJ;
                            _lastSyncedFieldTempK[idx] = uCell.TemperatureKelvin;
                        }
                        else
                        {
                            PushCellToUnifiedField(unifiedField, x, y, z, in cell, localK);
                            _lastSyncedFieldTempK[idx] = localK;
                        }
                    }
                    else if (!localIsDefault)
                    {
                        PushCellToUnifiedField(unifiedField, x, y, z, in cell, localK);
                        _lastSyncedFieldTempK[idx] = localK;
                    }
                    else
                    {
                        _lastSyncedFieldTempK[idx] = UnifiedCellState.DefaultTemperatureKelvin;
                    }
                }
            }
        }
    }

    public int GetIndex(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

    public bool InBounds(int x, int y, int z) =>
        x >= 0 && x < SizeX && y >= 0 && y < SizeY && z >= 0 && z < SizeZ;

    public ref DfThermalCell GetCell(int x, int y, int z)
    {
        return ref _uristAdapterCells[GetIndex(x, y, z)];
    }

    public void SetCell(int x, int y, int z, ushort materialCode, float tempUrist)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        ref var cell = ref _uristAdapterCells[idx];
        var tensor = DfMaterialManifest.Get(materialCode);

        cell.MaterialCode = materialCode;
        cell.TemperatureUrist = tempUrist;
        cell.SpecificHeat = tensor.SpecificHeat;
        cell.ThermalConductivity = tensor.IsMetal ? 50.0f : 1.5f;
        cell.IsSolid = materialCode != DfMaterialManifest.MatWater && materialCode != DfMaterialManifest.MatMagma;
        cell.IsBurning = false;
        cell.IsInsulated = false;

        float tempK = UnifiedCellState.UristToKelvin(tempUrist);
        ref var uLocal = ref _unifiedCells[idx];
        uLocal.TemperatureKelvin = tempK;
        uLocal.ThermalEnthalpyJ = (tempK - UnifiedCellState.DefaultTemperatureKelvin) * UnifiedCellState.DefaultThermalCapacityJPerK;
        uLocal.ThermalConductivityWmk = cell.ThermalConductivity;
        ApplyDfMaterialToUnifiedCell(ref uLocal, in cell);

        if (_unifiedField != null)
        {
            PushCellToUnifiedField(_unifiedField, x, y, z, in cell, tempK);
            _lastSyncedFieldTempK[idx] = tempK;
        }
    }

    /// <summary>
    /// Applies a continuous geothermal gradient across elevation y.
    /// Deep crust approaches magma heat while surface stays near ambient.
    /// </summary>
    public void InitializeGeothermalGradient(float surfaceTempUrist = UnifiedCellState.DefaultUristTemperature, float gradientPerMeter = 15.0f)
    {
        for (int y = 0; y < SizeY; y++)
        {
            // Depth below surface (y = SizeY - 1 is surface, y = 0 is deep mantle)
            int depth = (SizeY - 1) - y;
            float ambientUrist = surfaceTempUrist + (depth * gradientPerMeter);
            float tempK = UnifiedCellState.UristToKelvin(ambientUrist);

            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _uristAdapterCells[idx];
                    cell.TemperatureUrist = ambientUrist;
                    _unifiedCells[idx].TemperatureKelvin = tempK;
                    _unifiedCells[idx].ThermalEnthalpyJ = (tempK - UnifiedCellState.DefaultTemperatureKelvin) * UnifiedCellState.DefaultThermalCapacityJPerK;
                    if (_unifiedField != null)
                    {
                        PushCellToUnifiedField(_unifiedField, x, y, z, in cell, tempK);
                        _lastSyncedFieldTempK[idx] = tempK;
                    }
                }
            }
        }
    }

    public const float FixedDeltaTime = 1.0f / 60.0f; // Deterministic 60Hz micro-tick (PRD Invariant)

    /// <summary>
    /// Discrete tick step for thermodynamic conduction at 60 Hz microTicks.
    /// Zero steady-state GC allocations.
    /// </summary>
    public void Step(ulong microTickIndex)
    {
        // 0. Pull external Kelvin / enthalpy updates from attached UnifiedPotentialField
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
                                float localK = UnifiedCellState.UristToKelvin(_uristAdapterCells[idx].TemperatureUrist);
                                float mergedK = MathF.Max(0.0f, localK + fieldDeltaK);
                                _uristAdapterCells[idx].TemperatureUrist = Math.Clamp(UnifiedCellState.KelvinToUrist(mergedK), 0.0f, 50000.0f);
                                _unifiedCells[idx].TemperatureKelvin = mergedK;
                                _lastSyncedFieldTempK[idx] = uCell.TemperatureKelvin;
                            }
                        }
                    }
                }
            }
        }

        // 1. Compute heat transfer across the 3D grid in Kelvin via UnifiedCellState + Urist adapter
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _uristAdapterCells[idx];
                    float localK = UnifiedCellState.UristToKelvin(cell.TemperatureUrist);
                    _unifiedCells[idx].TemperatureKelvin = localK;

                    if (cell.IsInsulated)
                    {
                        _nextTempsK[idx] = localK;
                        continue;
                    }

                    float temp = cell.TemperatureUrist;
                    float netFlux = 0.0f;

                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x + 1, y, z);
                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x - 1, y, z);
                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x, y + 1, z);
                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x, y - 1, z);
                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x, y, z + 1);
                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x, y, z - 1);

                    // Thermal mass capacity divisor: scaled by material specific heat for 60Hz discrete diffusion
                    float heatCapacity = MathF.Max(100.0f, cell.SpecificHeat);
                    float dUrist = (netFlux * FixedDeltaTime * 1.8f) / heatCapacity; // Scaled to Urist degrees
                    float nextUrist = Math.Clamp(temp + dUrist, 0.0f, 50000.0f);
                    _nextTempsK[idx] = UnifiedCellState.UristToKelvin(nextUrist);
                }
            }
        }

        // 2. Commit updated temperatures & evaluate phase changes/ignition
        int ignited = 0;
        int transitions = 0;

        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int i = GetIndex(x, y, z);
                    ref var cell = ref _uristAdapterCells[i];
                    float nextK = _nextTempsK[i];
                    cell.TemperatureUrist = Math.Clamp(UnifiedCellState.KelvinToUrist(nextK), 0.0f, 50000.0f);

                    ref var uLocal = ref _unifiedCells[i];
                    uLocal.TemperatureKelvin = nextK;
                    uLocal.ThermalEnthalpyJ = (nextK - UnifiedCellState.DefaultTemperatureKelvin) * UnifiedCellState.DefaultThermalCapacityJPerK;

                    var tensor = DfMaterialManifest.Get(cell.MaterialCode);
                    bool materialChanged = false;

                    // Phase transition checks (Ice -> Water -> Steam, Rock -> Magma)
                    if (cell.MaterialCode == DfMaterialManifest.MatIce && cell.TemperatureUrist >= 10000.0f)
                    {
                        cell.MaterialCode = DfMaterialManifest.MatWater;
                        cell.IsSolid = false;
                        var newTensor = DfMaterialManifest.Get(DfMaterialManifest.MatWater);
                        cell.SpecificHeat = newTensor.SpecificHeat;
                        cell.ThermalConductivity = 0.6f;
                        transitions++;
                        materialChanged = true;
                    }
                    else if (cell.MaterialCode == DfMaterialManifest.MatWater && cell.TemperatureUrist < 10000.0f)
                    {
                        cell.MaterialCode = DfMaterialManifest.MatIce;
                        cell.IsSolid = true;
                        var newTensor = DfMaterialManifest.Get(DfMaterialManifest.MatIce);
                        cell.SpecificHeat = newTensor.SpecificHeat;
                        cell.ThermalConductivity = 2.2f;
                        transitions++;
                        materialChanged = true;
                    }

                    // Magma cooling into Obsidian
                    if (cell.MaterialCode == DfMaterialManifest.MatMagma && cell.TemperatureUrist < 11500.0f)
                    {
                        cell.MaterialCode = DfMaterialManifest.MatObsidian;
                        cell.IsSolid = true;
                        var newTensor = DfMaterialManifest.Get(DfMaterialManifest.MatObsidian);
                        cell.SpecificHeat = newTensor.SpecificHeat;
                        cell.ThermalConductivity = 2.0f;
                        transitions++;
                        materialChanged = true;
                    }

                    if (materialChanged)
                    {
                        uLocal.ThermalConductivityWmk = cell.ThermalConductivity;
                        ApplyDfMaterialToUnifiedCell(ref uLocal, in cell);
                    }

                    // Burning / Flashpoint
                    if (tensor.IsFlammable && cell.TemperatureKelvin >= tensor.IgnitePointK && tensor.IgnitePointK > 0f)
                    {
                        cell.IsBurning = true;
                        ignited++;
                    }

                    if (_unifiedField != null)
                    {
                        float newTempK = UnifiedCellState.UristToKelvin(cell.TemperatureUrist);
                        bool inField = _unifiedField.TryGetCell(x, y, z, out UnifiedCellState uCell);
                        float fieldTempK = inField ? uCell.TemperatureKelvin : UnifiedCellState.DefaultTemperatureKelvin;
                        float deltaK = newTempK - fieldTempK;
                        bool nonDefault = cell.MaterialCode != DfMaterialManifest.MatNone ||
                                          MathF.Abs(newTempK - UnifiedCellState.DefaultTemperatureKelvin) > 1e-4f ||
                                          inField;

                        if (nonDefault)
                        {
                            if (MathF.Abs(deltaK) > 1e-5f)
                            {
                                float cap = UnifiedCellState.DefaultThermalCapacityJPerK +
                                            (inField ? MathF.Max(0.0f, uCell.WaterMassKg) * 4184.0f : 0.0f);
                                _unifiedField.AddThermalEnthalpy(x, y, z, deltaK * cap);
                            }

                            if (materialChanged)
                            {
                                PushCellMetadataToUnifiedField(_unifiedField, x, y, z, in cell);
                            }

                            _lastSyncedFieldTempK[i] = newTempK;
                        }
                    }
                }
            }
        }

        TotalIgnitedTiles = ignited;
        TotalPhaseTransitions += transitions;
    }

    private static void PushCellToUnifiedField(
        UnifiedPotentialField field,
        int x,
        int y,
        int z,
        in DfThermalCell cell,
        float tempK)
    {
        if (!field.TryGetCell(x, y, z, out UnifiedCellState uCell))
        {
            uCell = UnifiedCellState.CreateDefault();
        }

        float safeTempK = float.IsFinite(tempK) ? MathF.Max(0.0f, tempK) : UnifiedCellState.DefaultTemperatureKelvin;
        float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, uCell.WaterMassKg) * 4184.0f);
        uCell.TemperatureKelvin = safeTempK;
        uCell.ThermalEnthalpyJ = (safeTempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
        uCell.ThermalConductivityWmk = cell.ThermalConductivity > 0.0f ? cell.ThermalConductivity : UnifiedCellState.DefaultThermalConductivityWmk;
        ApplyDfMaterialToUnifiedCell(ref uCell, in cell);
        field.SetCell(x, y, z, in uCell);
    }

    private static void PushCellMetadataToUnifiedField(
        UnifiedPotentialField field,
        int x,
        int y,
        int z,
        in DfThermalCell cell)
    {
        if (!field.TryGetCell(x, y, z, out UnifiedCellState uCell))
        {
            return;
        }

        uCell.ThermalConductivityWmk = cell.ThermalConductivity > 0.0f ? cell.ThermalConductivity : UnifiedCellState.DefaultThermalConductivityWmk;
        ApplyDfMaterialToUnifiedCell(ref uCell, in cell);
        field.SetCell(x, y, z, in uCell);
    }

    private static void ApplyDfMaterialToUnifiedCell(ref UnifiedCellState uCell, in DfThermalCell cell)
    {
        if (cell.IsSolid) uCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

        if (cell.MaterialCode == DfMaterialManifest.MatWater)
        {
            uCell.MaterialIdRaw = (ushort)MaterialId.LiquidWater;
            uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
            if (uCell.WaterMassKg <= 0.0f)
            {
                uCell.WaterMassKg = 1000.0f;
                uCell.HydrostaticHeadMeters = 1.0f;
            }
        }
        else if (cell.MaterialCode == DfMaterialManifest.MatIce)
        {
            uCell.MaterialIdRaw = (ushort)MaterialId.SolidIce;
            uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;
        }
        else if (cell.MaterialCode == DfMaterialManifest.MatMagma)
        {
            uCell.MaterialIdRaw = (ushort)MaterialId.LiquidMagma;
            uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
        }
        else if (cell.MaterialCode == DfMaterialManifest.MatObsidian)
        {
            uCell.MaterialIdRaw = (ushort)MaterialId.RockObsidian;
            uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;
        }
    }

    private float ComputeConductionFlux(float currentTemp, float currentConductivity, int nx, int ny, int nz)
    {
        if (!InBounds(nx, ny, nz)) return 0.0f;
        ref var neighbor = ref _uristAdapterCells[GetIndex(nx, ny, nz)];

        if (neighbor.IsInsulated) return 0.0f;

        // Harmonic mean of thermal conductivity: k_eff = 2 * k1 * k2 / (k1 + k2)
        float kEff = (2.0f * currentConductivity * neighbor.ThermalConductivity) /
                     MathF.Max(0.01f, currentConductivity + neighbor.ThermalConductivity);

        float tempDiffKelvin = (neighbor.TemperatureUrist - currentTemp) / UnifiedCellState.UristPerKelvinRatio;
        // Fourier 1D: Q = k * A * (dT / dx); A = 1m^2, dx = 1m
        return kEff * tempDiffKelvin;
    }
}

