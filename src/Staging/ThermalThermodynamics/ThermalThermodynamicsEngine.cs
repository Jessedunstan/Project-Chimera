using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.ThermalThermodynamics;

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

    private readonly ThermodynamicCellState[] _cells;
    private readonly ThermodynamicCellState[] _scratch;

    // Telemetry & Metrics
    public ulong TotalTicksExecuted { get; private set; }
    public int TotalObsidianFormed { get; private set; }
    public int TotalRockFracturesFromIce { get; private set; }
    public int TotalSteamFlashEvents { get; private set; }

    public ThermalThermodynamicsEngine(int dimX, int dimY, int dimZ)
    {
        if (dimX <= 0 || dimY <= 0 || dimZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;
        TotalCells = dimX * dimY * dimZ;

        _cells = new ThermodynamicCellState[TotalCells];
        _scratch = new ThermodynamicCellState[TotalCells];

        // Default: fill with ambient room temperature air
        for (int i = 0; i < TotalCells; i++)
        {
            _cells[i] = new ThermodynamicCellState(0, ThermodynamicCellState.RoomTempKelvin, isSolid: false);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => (y * DimZ + z) * DimX + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)DimX && (uint)y < (uint)DimY && (uint)z < (uint)DimZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref ThermodynamicCellState GetCell(int x, int y, int z) => ref _cells[GetIndex(x, y, z)];

    public void SetVoxel(int x, int y, int z, ThermodynamicCellState state)
    {
        if (!InBounds(x, y, z)) return;
        _cells[GetIndex(x, y, z)] = state;
    }

    /// <summary>
    /// Executes one 60Hz discrete thermodynamic simulation micro-tick across the 3D volume.
    /// Strictly 0 steady-state heap allocations.
    /// </summary>
    public void StepSimulationTick(ulong tickIndex)
    {
        Array.Copy(_cells, _scratch, TotalCells);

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
                    ref readonly var cur = ref _cells[curIdx];
                    ref var target = ref _scratch[curIdx];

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

                        ref readonly var nb = ref _cells[GetIndex(nx, ny, nz)];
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
                                if (InBounds(nx, ny, nz) && _cells[GetIndex(nx, ny, nz)].IsSolid)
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
                                        ref var nbTarget = ref _scratch[nbIdx];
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

        Array.Copy(_scratch, _cells, TotalCells);
        TotalTicksExecuted++;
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
