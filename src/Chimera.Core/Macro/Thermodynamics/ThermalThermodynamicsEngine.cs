using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;

namespace Chimera.Core.Macro.Thermodynamics;

/// <summary>
/// Thermodynamic phase state.
/// </summary>
public enum ThermodynamicPhase : byte
{
    Solid = 0,
    Liquid = 1,
    Gas = 2,
    SupercriticalPlasma = 3
}

/// <summary>
/// Unmanaged 32-byte thermodynamic voxel cell state adhering to zero-allocation DoD principles.
/// Blittable, pack = 4.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 32)]
public struct ThermodynamicCellState : IEquatable<ThermodynamicCellState>
{
    public ushort MaterialCode;           // Dwarf Fortress MaterialId
    public byte Phase;                   // ThermodynamicPhase (Solid, Liquid, Gas)
    public byte Flags;                   // Bit 0 = IsSolid, Bit 1 = IsFluid, Bit 2 = IsConfined
    public float TemperatureKelvin;      // Continuous Kelvin temperature (0.0 to 3500.0 K)
    public float HeatEnergyJoules;       // Thermal energy content Q = m * c_p * T
    public float PhaseTransitionSlider;  // [0.0..1.0] continuous latent heat melting/boiling completion
    public float ExpansionStressKPa;     // Radial hoop stress from 9% ice volumetric expansion or steam pressure
    public float InternalPlasticStrain;  // [0.0..1.0] accumulated rock micro-fissure damage

    public const float RoomTempKelvin = 293.15f;
    public const float FreezingPointKelvin = 273.15f;
    public const float BoilingPointKelvin = 373.15f;
    public const float MagmaSolidusKelvin = 1000.0f;

    public bool IsSolid
    {
        readonly get => (Flags & 0x01) != 0;
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool IsFluid
    {
        readonly get => (Flags & 0x02) != 0;
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public bool IsConfined
    {
        readonly get => (Flags & 0x04) != 0;
        set => Flags = value ? (byte)(Flags | 0x04) : (byte)(Flags & ~0x04);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ThermodynamicCellState(ushort materialCode, float temperatureKelvin, bool isSolid, bool isFluid = false)
    {
        MaterialCode = materialCode;
        Phase = isSolid ? (byte)ThermodynamicPhase.Solid : (isFluid ? (byte)ThermodynamicPhase.Liquid : (byte)ThermodynamicPhase.Gas);
        Flags = 0;
        if (isSolid) Flags |= 0x01;
        if (isFluid) Flags |= 0x02;

        TemperatureKelvin = Math.Max(0.1f, temperatureKelvin);
        HeatEnergyJoules = 0f;
        PhaseTransitionSlider = 1.0f;
        ExpansionStressKPa = 0f;
        InternalPlasticStrain = 0f;
    }

    public readonly bool Equals(ThermodynamicCellState other) =>
        MaterialCode == other.MaterialCode &&
        Phase == other.Phase &&
        Flags == other.Flags &&
        MathF.Abs(TemperatureKelvin - other.TemperatureKelvin) < 0.01f &&
        MathF.Abs(ExpansionStressKPa - other.ExpansionStressKPa) < 0.1f;

    public override readonly bool Equals(object? obj) => obj is ThermodynamicCellState other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(MaterialCode, Phase, Flags, (int)TemperatureKelvin);
}

/// <summary>
/// Continuous 60Hz 3D Thermodynamic Phase Transition, Heat Conduction & Ice Expansion Stress Engine.
/// Simulates:
/// 1. 3D Fourier conduction: dQ/dt = -k * nabla^2 T.
/// 2. Continuous phase transitions: Solid Ice <-> Liquid Water <-> High-Pressure Steam with latent heat buffers.
/// 3. Subterranean Ice Expansion Stress: 9% volumetric expansion generating radial hoop stress and fracturing confining rock.
/// 4. Hydrothermal Magma Quenching: Liquid magma + water flash-chills into solid Obsidian while venting steam.
/// Strictly 0 steady-state heap allocations in 60Hz tick loop.
/// </summary>
public sealed class ThermalThermodynamicsEngine
{
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime; // 1/60s
    public const float IceVolumetricExpansionRatio = 0.09f; // 9% expansion on freezing
    public const float IceBulkModulusKPa = 8_800_000.0f;    // 8.8 GPa bulk modulus

    public int DimX { get; }
    public int DimY { get; }
    public int DimZ { get; }
    public int TotalCells { get; }

    private readonly ContiguousBuffer<UnifiedCellState> _unifiedCells;
    private readonly ContiguousBuffer<ThermodynamicCellState> _thermoCells;
    private readonly ContiguousBuffer<ThermodynamicCellState> _thermoScratch;
    private readonly ContiguousBuffer<float> _lastSyncedFieldTempK;
    private readonly ContiguousBuffer<float> _lastSyncedFieldStressPa;
    private readonly ContiguousBuffer<float> _lastSyncedFieldStrain;
    private UnifiedPotentialField? _unifiedField;

    // Telemetry & Metrics
    public ulong TotalTicksExecuted { get; private set; }
    public int TotalObsidianFormed { get; private set; }
    public int TotalRockFracturesFromIce { get; private set; }
    public int TotalSteamFlashEvents { get; private set; }
    public UnifiedPotentialField? UnifiedField => _unifiedField;

    public ThermalThermodynamicsEngine(int dimX, int dimY, int dimZ)
    {
        if (dimX <= 0 || dimY <= 0 || dimZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;
        TotalCells = dimX * dimY * dimZ;

        _unifiedCells = new ContiguousBuffer<UnifiedCellState>(TotalCells) { Count = TotalCells };
        _thermoCells = new ContiguousBuffer<ThermodynamicCellState>(TotalCells) { Count = TotalCells };
        _thermoScratch = new ContiguousBuffer<ThermodynamicCellState>(TotalCells) { Count = TotalCells };
        _lastSyncedFieldTempK = new ContiguousBuffer<float>(TotalCells) { Count = TotalCells };
        _lastSyncedFieldStressPa = new ContiguousBuffer<float>(TotalCells) { Count = TotalCells };
        _lastSyncedFieldStrain = new ContiguousBuffer<float>(TotalCells) { Count = TotalCells };

        // Default: fill with ambient room temperature air
        for (int i = 0; i < TotalCells; i++)
        {
            _unifiedCells[i] = UnifiedCellState.CreateDefault();
            _thermoCells[i] = new ThermodynamicCellState(0, ThermodynamicCellState.RoomTempKelvin, isSolid: false);
            _lastSyncedFieldTempK[i] = UnifiedCellState.DefaultTemperatureKelvin;
        }
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> to route Kelvin temperatures,
    /// enthalpy exchange, and ice expansion hoop stress with zero steady-state GC.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField)
    {
        _unifiedField = unifiedField;
        if (unifiedField == null)
        {
            return;
        }

        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _thermoCells[idx];
                    bool localIsDefault = cell.MaterialCode == 0 &&
                                          MathF.Abs(cell.TemperatureKelvin - ThermodynamicCellState.RoomTempKelvin) < 1e-3f &&
                                          cell.ExpansionStressKPa == 0.0f &&
                                          cell.InternalPlasticStrain == 0.0f;

                    if (unifiedField.TryGetCell(x, y, z, out UnifiedCellState uCell))
                    {
                        bool fieldIsNonDefault = MathF.Abs(uCell.TemperatureKelvin - UnifiedCellState.DefaultTemperatureKelvin) > 1e-3f ||
                                                 MathF.Abs(uCell.ElasticStressPa) > 1e-3f ||
                                                 uCell.MaterialIdRaw != 0;
                        if (localIsDefault && fieldIsNonDefault)
                        {
                            cell.TemperatureKelvin = MathF.Max(0.1f, uCell.TemperatureKelvin);
                            cell.ExpansionStressKPa = MathF.Max(0.0f, uCell.ElasticStressPa * 0.001f);
                            cell.InternalPlasticStrain = Math.Clamp(uCell.FractureDamage01, 0.0f, 1.0f);
                            cell.MaterialCode = uCell.MaterialIdRaw;
                            cell.IsSolid = uCell.IsSolid;
                            cell.IsFluid = uCell.IsFluid;
                            _unifiedCells[idx] = uCell;
                            _lastSyncedFieldTempK[idx] = uCell.TemperatureKelvin;
                            _lastSyncedFieldStressPa[idx] = uCell.ElasticStressPa;
                            _lastSyncedFieldStrain[idx] = uCell.FractureDamage01;
                        }
                        else
                        {
                            SyncCellToUnifiedField(unifiedField, x, y, z, in cell);
                            _lastSyncedFieldTempK[idx] = cell.TemperatureKelvin;
                            _lastSyncedFieldStressPa[idx] = cell.ExpansionStressKPa * 1000.0f;
                            _lastSyncedFieldStrain[idx] = cell.InternalPlasticStrain;
                        }
                    }
                    else if (!localIsDefault)
                    {
                        SyncCellToUnifiedField(unifiedField, x, y, z, in cell);
                        _lastSyncedFieldTempK[idx] = cell.TemperatureKelvin;
                        _lastSyncedFieldStressPa[idx] = cell.ExpansionStressKPa * 1000.0f;
                        _lastSyncedFieldStrain[idx] = cell.InternalPlasticStrain;
                    }
                    else
                    {
                        _lastSyncedFieldTempK[idx] = UnifiedCellState.DefaultTemperatureKelvin;
                        _lastSyncedFieldStressPa[idx] = 0.0f;
                        _lastSyncedFieldStrain[idx] = 0.0f;
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => (y * DimZ + z) * DimX + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)DimX && (uint)y < (uint)DimY && (uint)z < (uint)DimZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref ThermodynamicCellState GetCell(int x, int y, int z) => ref _thermoCells[GetIndex(x, y, z)];

    public void SetVoxel(int x, int y, int z, ThermodynamicCellState state)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        _thermoCells[idx] = state;
        SyncLocalUnifiedCell(ref _unifiedCells[idx], in state);

        if (_unifiedField != null)
        {
            SyncCellToUnifiedField(_unifiedField, x, y, z, in state);
            _lastSyncedFieldTempK[idx] = state.TemperatureKelvin;
            _lastSyncedFieldStressPa[idx] = state.ExpansionStressKPa * 1000.0f;
            _lastSyncedFieldStrain[idx] = state.InternalPlasticStrain;
        }
    }

    /// <summary>
    /// Executes one 60Hz discrete thermodynamic simulation micro-tick across the 3D volume.
    /// Strictly 0 steady-state heap allocations.
    /// </summary>
    public void StepSimulationTick(ulong tickIndex)
    {
        // 0. Pull external Kelvin & elastic stress updates from UnifiedPotentialField
        if (_unifiedField != null)
        {
            for (int y = 0; y < DimY; y++)
            {
                for (int z = 0; z < DimZ; z++)
                {
                    for (int x = 0; x < DimX; x++)
                    {
                        int idx = GetIndex(x, y, z);
                        if (_unifiedField.TryGetCell(x, y, z, out UnifiedCellState uCell))
                        {
                            float fieldDeltaK = uCell.TemperatureKelvin - _lastSyncedFieldTempK[idx];
                            if (MathF.Abs(fieldDeltaK) > 1e-5f)
                            {
                                _thermoCells[idx].TemperatureKelvin = MathF.Max(0.1f, _thermoCells[idx].TemperatureKelvin + fieldDeltaK);
                                _lastSyncedFieldTempK[idx] = uCell.TemperatureKelvin;
                            }

                            float fieldDeltaStressPa = uCell.ElasticStressPa - _lastSyncedFieldStressPa[idx];
                            if (MathF.Abs(fieldDeltaStressPa) > 1e-3f)
                            {
                                _thermoCells[idx].ExpansionStressKPa = MathF.Max(0.0f, _thermoCells[idx].ExpansionStressKPa + (fieldDeltaStressPa * 0.001f));
                                _lastSyncedFieldStressPa[idx] = uCell.ElasticStressPa;
                            }

                            float fieldDeltaStrain = uCell.FractureDamage01 - _lastSyncedFieldStrain[idx];
                            if (MathF.Abs(fieldDeltaStrain) > 1e-5f)
                            {
                                _thermoCells[idx].InternalPlasticStrain = Math.Clamp(_thermoCells[idx].InternalPlasticStrain + fieldDeltaStrain, 0.0f, 1.0f);
                                _lastSyncedFieldStrain[idx] = uCell.FractureDamage01;
                            }
                        }
                    }
                }
            }
        }

        _thermoCells.AsReadOnlySpan().CopyTo(_thermoScratch.AsSpan());

        Span<(int dx, int dy, int dz)> neighbors = stackalloc (int, int, int)[6]
        {
            (1, 0, 0), (-1, 0, 0),
            (0, 1, 0), (0, -1, 0),
            (0, 0, 1), (0, 0, -1)
        };

        // 1. Fourier 3D Conduction & Hydrothermal Quench Pass
        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int curIdx = GetIndex(x, y, z);
                    ref readonly var cur = ref _thermoCells[curIdx];
                    ref var target = ref _thermoScratch[curIdx];

                    float temp = cur.TemperatureKelvin;
                    float kCur = GetThermalConductivity(cur.MaterialCode, cur.Phase);
                    float cpCur = GetSpecificHeatCapacity(cur.MaterialCode, cur.Phase);

                    float netHeatFluxJoules = 0f;

                    // Scan 6 orthogonal face neighbors
                    for (int n = 0; n < 6; n++)
                    {
                        int nx = x + neighbors[n].dx;
                        int ny = y + neighbors[n].dy;
                        int nz = z + neighbors[n].dz;

                        if (!InBounds(nx, ny, nz)) continue;

                        ref readonly var nb = ref _thermoCells[GetIndex(nx, ny, nz)];
                        float tempNb = nb.TemperatureKelvin;

                        // Hydrothermal Obsidian Quench: Magma meeting Water
                        if (cur.MaterialCode == (ushort)MaterialId.LiquidMagma && nb.MaterialCode == (ushort)MaterialId.LiquidWater)
                        {
                            target.MaterialCode = (ushort)MaterialId.RockObsidian;
                            target.Phase = (byte)ThermodynamicPhase.Solid;
                            target.IsSolid = true;
                            target.IsFluid = false;
                            target.TemperatureKelvin = 700.0f; // Quenched solid basaltic glass
                            TotalObsidianFormed++;
                            continue;
                        }

                        // Harmonic mean thermal conductivity
                        float kNb = GetThermalConductivity(nb.MaterialCode, nb.Phase);
                        float kEff = (kCur + kNb) > 0.001f ? (2f * kCur * kNb) / (kCur + kNb) : 0.001f;

                        // Fourier flux: dQ = kEff * A * (T_nb - T_cur) / dx * dt
                        float deltaT = tempNb - temp;
                        float flux = kEff * deltaT * FixedDt * 50.0f; // Accelerated conduction scaling for sim responsiveness
                        netHeatFluxJoules += flux;
                    }

                    // Update temperature from conduction
                    float newTemp = Math.Max(0.1f, temp + (netHeatFluxJoules / cpCur));
                    target.TemperatureKelvin = newTemp;

                    // 2. Continuous Phase Transitions
                    // Water / Ice / Steam Transitions:
                    if (target.MaterialCode == (ushort)MaterialId.LiquidWater || target.MaterialCode == (ushort)MaterialId.SolidIce)
                    {
                        // Subterranean Freezing: Liquid Water -> Solid Ice
                        if (newTemp < ThermodynamicCellState.FreezingPointKelvin)
                        {
                            target.MaterialCode = (ushort)MaterialId.SolidIce;
                            target.Phase = (byte)ThermodynamicPhase.Solid;
                            target.IsSolid = true;
                            target.IsFluid = false;

                            // 9% Volumetric Expansion -> Calculate Hoop Stress on Confining Walls
                            float confinementCount = 0f;
                            for (int n = 0; n < 6; n++)
                            {
                                int nx = x + neighbors[n].dx;
                                int ny = y + neighbors[n].dy;
                                int nz = z + neighbors[n].dz;
                                if (InBounds(nx, ny, nz) && _thermoCells[GetIndex(nx, ny, nz)].IsSolid)
                                {
                                    confinementCount += 1.0f;
                                }
                            }

                            if (confinementCount >= 4.0f) // Strongly confined pocket
                            {
                                float confinementRatio = confinementCount / 6.0f;
                                float hoopStressKPa = IceBulkModulusKPa * IceVolumetricExpansionRatio * confinementRatio * 0.001f;
                                target.ExpansionStressKPa = hoopStressKPa;

                                // Fracture adjacent confining rock if stress exceeds shear yield
                                for (int n = 0; n < 6; n++)
                                {
                                    int nx = x + neighbors[n].dx;
                                    int ny = y + neighbors[n].dy;
                                    int nz = z + neighbors[n].dz;
                                    if (InBounds(nx, ny, nz))
                                    {
                                        int nbIdx = GetIndex(nx, ny, nz);
                                        ref var nbTarget = ref _thermoScratch[nbIdx];
                                        if (nbTarget.IsSolid && nbTarget.MaterialCode != (ushort)MaterialId.SolidIce)
                                        {
                                            float yieldKPa = GetRockShearYieldKPa(nbTarget.MaterialCode);
                                            if (hoopStressKPa >= yieldKPa)
                                            {
                                                nbTarget.InternalPlasticStrain = Math.Min(1.0f, nbTarget.InternalPlasticStrain + 0.15f);
                                                if (nbTarget.InternalPlasticStrain >= 1.0f)
                                                {
                                                    // Fractured rock collapses into loose gravel/debris
                                                    nbTarget.MaterialCode = (ushort)MaterialId.SoilLoam;
                                                    TotalRockFracturesFromIce++;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        // Thawing / Melting: Solid Ice -> Liquid Water
                        else if (newTemp >= ThermodynamicCellState.FreezingPointKelvin && newTemp < ThermodynamicCellState.BoilingPointKelvin)
                        {
                            target.MaterialCode = (ushort)MaterialId.LiquidWater;
                            target.Phase = (byte)ThermodynamicPhase.Liquid;
                            target.IsSolid = false;
                            target.IsFluid = true;
                            target.ExpansionStressKPa = 0f;
                        }
                        // Flash Boiling: Liquid Water -> Pressurized Steam
                        else if (newTemp >= ThermodynamicCellState.BoilingPointKelvin)
                        {
                            target.Phase = (byte)ThermodynamicPhase.Gas;
                            target.IsSolid = false;
                            target.IsFluid = false;
                            target.ExpansionStressKPa = 1200.0f; // High pressure steam expansion
                            TotalSteamFlashEvents++;
                        }
                    }
                }
            }
        }

        _thermoScratch.AsReadOnlySpan().CopyTo(_thermoCells.AsSpan());
        for (int i = 0; i < TotalCells; i++)
        {
            SyncLocalUnifiedCell(ref _unifiedCells[i], in _thermoCells[i]);
        }

        // 3. Route Kelvin temperatures, thermal enthalpy, ice hoop stress & phase states to UnifiedPotentialField
        if (_unifiedField != null)
        {
            for (int y = 0; y < DimY; y++)
            {
                for (int z = 0; z < DimZ; z++)
                {
                    for (int x = 0; x < DimX; x++)
                    {
                        int idx = GetIndex(x, y, z);
                        ref readonly var cur = ref _thermoCells[idx];
                        bool inField = _unifiedField.TryGetCell(x, y, z, out UnifiedCellState uCell);
                        bool nonDefault = cur.MaterialCode != 0 ||
                                          MathF.Abs(cur.TemperatureKelvin - ThermodynamicCellState.RoomTempKelvin) > 1e-4f ||
                                          cur.ExpansionStressKPa > 0.0f ||
                                          cur.InternalPlasticStrain > 0.0f ||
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

                        float targetStressPa = cur.ExpansionStressKPa * 1000.0f;
                        float currentStressPa = inField ? uCell.ElasticStressPa : 0.0f;
                        float deltaStressPa = targetStressPa - currentStressPa;
                        float currentStrain = inField ? uCell.FractureDamage01 : 0.0f;
                        float deltaStrain = cur.InternalPlasticStrain - currentStrain;
                        if (MathF.Abs(deltaStressPa) > 1e-3f || MathF.Abs(deltaStrain) > 1e-5f)
                        {
                            _unifiedField.AddElasticStress(x, y, z, deltaStressPa, deltaStrain, 0.0f);
                        }

                        if (_unifiedField.TryGetCell(x, y, z, out UnifiedCellState latestCell))
                        {
                            bool needsMetaSync = latestCell.MaterialIdRaw != cur.MaterialCode ||
                                                 latestCell.IsSolid != cur.IsSolid ||
                                                 latestCell.IsFluid != cur.IsFluid ||
                                                 (cur.Phase == (byte)ThermodynamicPhase.Gas && latestCell.SteamMassKg <= 0.0f);
                            if (needsMetaSync)
                            {
                                latestCell.MaterialIdRaw = cur.MaterialCode;
                                latestCell.ThermalConductivityWmk = GetThermalConductivity(cur.MaterialCode, cur.Phase);
                                if (cur.IsSolid) latestCell.Flags |= (ushort)UnifiedCellFlags.Solid;
                                else latestCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

                                if (cur.IsFluid) latestCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
                                else latestCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;

                                if (cur.Phase == (byte)ThermodynamicPhase.Gas)
                                {
                                    latestCell.SteamMassKg = MathF.Max(latestCell.SteamMassKg, MathF.Max(1.0f, latestCell.WaterMassKg));
                                    latestCell.WaterMassKg = 0.0f;
                                    latestCell.HydrostaticHeadMeters = 0.0f;
                                }

                                _unifiedField.SetCell(x, y, z, in latestCell);
                            }
                        }

                        _lastSyncedFieldTempK[idx] = cur.TemperatureKelvin;
                        _lastSyncedFieldStressPa[idx] = targetStressPa;
                        _lastSyncedFieldStrain[idx] = cur.InternalPlasticStrain;
                    }
                }
            }
        }

        TotalTicksExecuted++;
    }

    private static void SyncCellToUnifiedField(
        UnifiedPotentialField field,
        int x,
        int y,
        int z,
        in ThermodynamicCellState state)
    {
        if (!field.TryGetCell(x, y, z, out UnifiedCellState uCell))
        {
            uCell = UnifiedCellState.CreateDefault();
        }

        float safeTempK = float.IsFinite(state.TemperatureKelvin) ? MathF.Max(0.1f, state.TemperatureKelvin) : UnifiedCellState.DefaultTemperatureKelvin;
        if (state.MaterialCode == (ushort)MaterialId.LiquidWater && state.IsFluid && uCell.WaterMassKg <= 0.0f)
        {
            uCell.WaterMassKg = 1000.0f;
            uCell.HydrostaticHeadMeters = 1.0f;
        }

        float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, uCell.WaterMassKg) * 4184.0f);
        uCell.TemperatureKelvin = safeTempK;
        uCell.ThermalEnthalpyJ = (safeTempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
        uCell.ElasticStressPa = MathF.Max(0.0f, state.ExpansionStressKPa) * 1000.0f;
        uCell.FractureDamage01 = Math.Clamp(state.InternalPlasticStrain, 0.0f, 1.0f);
        if (uCell.FractureDamage01 >= 0.99f)
        {
            uCell.Flags |= (ushort)UnifiedCellFlags.Fractured;
        }
        uCell.ThermalConductivityWmk = GetThermalConductivity(state.MaterialCode, state.Phase);
        uCell.MaterialIdRaw = state.MaterialCode;

        if (state.IsSolid) uCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

        if (state.IsFluid) uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;

        if (state.Phase == (byte)ThermodynamicPhase.Gas)
        {
            uCell.SteamMassKg = MathF.Max(uCell.SteamMassKg, MathF.Max(1.0f, uCell.WaterMassKg));
            uCell.WaterMassKg = 0.0f;
            uCell.HydrostaticHeadMeters = 0.0f;
        }

        field.SetCell(x, y, z, in uCell);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SyncLocalUnifiedCell(ref UnifiedCellState uCell, in ThermodynamicCellState state)
    {
        float safeTempK = float.IsFinite(state.TemperatureKelvin) ? MathF.Max(0.1f, state.TemperatureKelvin) : UnifiedCellState.DefaultTemperatureKelvin;
        if (state.MaterialCode == (ushort)MaterialId.LiquidWater && state.IsFluid && uCell.WaterMassKg <= 0.0f)
        {
            uCell.WaterMassKg = 1000.0f;
            uCell.HydrostaticHeadMeters = 1.0f;
        }

        float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, uCell.WaterMassKg) * 4184.0f);
        uCell.TemperatureKelvin = safeTempK;
        uCell.ThermalEnthalpyJ = (safeTempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
        uCell.ElasticStressPa = MathF.Max(0.0f, state.ExpansionStressKPa) * 1000.0f;
        uCell.FractureDamage01 = Math.Clamp(state.InternalPlasticStrain, 0.0f, 1.0f);
        if (uCell.FractureDamage01 >= 0.99f)
        {
            uCell.Flags |= (ushort)UnifiedCellFlags.Fractured;
        }
        uCell.ThermalConductivityWmk = GetThermalConductivity(state.MaterialCode, state.Phase);
        uCell.MaterialIdRaw = state.MaterialCode;
        uCell.Flags |= (ushort)UnifiedCellFlags.Active;

        if (state.IsSolid) uCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

        if (state.IsFluid) uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;

        if (state.Phase == (byte)ThermodynamicPhase.Gas)
        {
            uCell.SteamMassKg = MathF.Max(uCell.SteamMassKg, MathF.Max(1.0f, uCell.WaterMassKg));
            uCell.WaterMassKg = 0.0f;
            uCell.HydrostaticHeadMeters = 0.0f;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetThermalConductivity(ushort materialCode, byte phase) => (MaterialId)materialCode switch
    {
        MaterialId.LiquidMagma => 2.5f,
        MaterialId.LiquidWater => 0.6f,
        MaterialId.SolidIce => 2.2f,       // Ice conducts heat faster than water
        MaterialId.RockGranite => 3.0f,
        MaterialId.RockBasalt => 2.1f,
        MaterialId.RockObsidian => 1.3f,
        MaterialId.RockLimestone => 1.8f,
        MaterialId.SoilLoam => 0.4f,
        MaterialId.SoilClay => 0.9f,
        _ => 0.05f // Insulating air
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetSpecificHeatCapacity(ushort materialCode, byte phase) => (MaterialId)materialCode switch
    {
        MaterialId.LiquidWater => 4184.0f, // High thermal inertia of water
        MaterialId.SolidIce => 2090.0f,
        MaterialId.LiquidMagma => 1500.0f,
        MaterialId.RockGranite => 790.0f,
        MaterialId.RockBasalt => 840.0f,
        MaterialId.RockObsidian => 820.0f,
        MaterialId.RockLimestone => 910.0f,
        MaterialId.SoilLoam => 1200.0f,
        _ => 1005.0f // Air
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetRockShearYieldKPa(ushort materialCode) => (MaterialId)materialCode switch
    {
        MaterialId.RockGranite => 35_000.0f,   // 35 MPa
        MaterialId.RockBasalt => 40_000.0f,    // 40 MPa
        MaterialId.RockLimestone => 15_000.0f, // 15 MPa
        MaterialId.RockSandstone => 10_000.0f, // 10 MPa
        MaterialId.SoilClay => 300.0f,         // 300 kPa
        MaterialId.SoilLoam => 150.0f,         // 150 kPa
        _ => 500.0f
    };
}
