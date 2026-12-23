using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Thermodynamics;

/// <summary>
/// Unmanaged 16-byte struct representing thermal energy, heat transfer coefficients,
/// material state, and phase transitions for discrete 60Hz geothermal simulation.
/// Memory layout: Pack = 4, unmanaged, zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct VoxelThermalState : IEquatable<VoxelThermalState>
{
    public const ushort PhaseSolid = 0x0001;
    public const ushort PhaseLiquid = 0x0002;
    public const ushort PhaseGas = 0x0004;
    public const ushort PhaseSuperheated = 0x0008;
    public const ushort PhaseQuenched = 0x0010;
    public const ushort PhaseInsulated = 0x0020;
    public const ushort PhaseActiveConvection = 0x0040;

    /// <summary>Absolute temperature in Kelvin (0 K = Absolute Zero, 273.15 K = 0°C, 373.15 K = 100°C, ~1350 K = Magma).</summary>
    public float TemperatureKelvin;

    /// <summary>Specific heat capacity in J / (kg * K).</summary>
    public float HeatCapacity;

    /// <summary>Thermal conductivity in W / (m * K).</summary>
    public float ThermalConductivity;

    /// <summary>Bitfield representing physical phase state (Solid, Liquid, Gas, Superheated, Quenched).</summary>
    public ushort PhaseStateFlags;

    /// <summary>Underlying raw material identifier from Dwarf Fortress material tensor.</summary>
    public MaterialId Material;

    public bool IsSolid
    {
        readonly get => (PhaseStateFlags & PhaseSolid) != 0;
        set => PhaseStateFlags = value ? (ushort)(PhaseStateFlags | PhaseSolid) : (ushort)(PhaseStateFlags & ~PhaseSolid);
    }

    public bool IsLiquid
    {
        readonly get => (PhaseStateFlags & PhaseLiquid) != 0;
        set => PhaseStateFlags = value ? (ushort)(PhaseStateFlags | PhaseLiquid) : (ushort)(PhaseStateFlags & ~PhaseLiquid);
    }

    public bool IsGas
    {
        readonly get => (PhaseStateFlags & PhaseGas) != 0;
        set => PhaseStateFlags = value ? (ushort)(PhaseStateFlags | PhaseGas) : (ushort)(PhaseStateFlags & ~PhaseGas);
    }

    public bool IsSuperheated
    {
        readonly get => (PhaseStateFlags & PhaseSuperheated) != 0;
        set => PhaseStateFlags = value ? (ushort)(PhaseStateFlags | PhaseSuperheated) : (ushort)(PhaseStateFlags & ~PhaseSuperheated);
    }

    public bool IsQuenched
    {
        readonly get => (PhaseStateFlags & PhaseQuenched) != 0;
        set => PhaseStateFlags = value ? (ushort)(PhaseStateFlags | PhaseQuenched) : (ushort)(PhaseStateFlags & ~PhaseQuenched);
    }

    public bool IsInsulated
    {
        readonly get => (PhaseStateFlags & PhaseInsulated) != 0;
        set => PhaseStateFlags = value ? (ushort)(PhaseStateFlags | PhaseInsulated) : (ushort)(PhaseStateFlags & ~PhaseInsulated);
    }

    public bool IsActiveConvection
    {
        readonly get => (PhaseStateFlags & PhaseActiveConvection) != 0;
        set => PhaseStateFlags = value ? (ushort)(PhaseStateFlags | PhaseActiveConvection) : (ushort)(PhaseStateFlags & ~PhaseActiveConvection);
    }

    public readonly float TemperatureCelsius => TemperatureKelvin - 273.15f;
    public readonly float TemperatureUrist => ((TemperatureKelvin - 273.15f) * 1.8f) + 10000.0f;

    public static VoxelThermalState CreateDefault(MaterialId material, float temperatureKelvin = 293.15f)
    {
        var state = new VoxelThermalState
        {
            Material = material,
            TemperatureKelvin = temperatureKelvin,
            PhaseStateFlags = 0
        };

        switch (material)
        {
            case MaterialId.LiquidMagma:
                state.HeatCapacity = 1400.0f; // J/(kg*K)
                state.ThermalConductivity = 2.8f; // W/(m*K)
                state.IsLiquid = true;
                state.IsActiveConvection = true;
                if (temperatureKelvin > 1400.0f) state.IsSuperheated = true;
                break;

            case MaterialId.LiquidWater:
                state.HeatCapacity = 4184.0f; // High specific heat
                state.ThermalConductivity = 0.6f;
                state.IsLiquid = true;
                state.IsActiveConvection = true;
                break;

            case MaterialId.SolidIce:
                state.HeatCapacity = 2090.0f;
                state.ThermalConductivity = 2.22f;
                state.IsSolid = true;
                break;

            case MaterialId.RockObsidian:
                state.HeatCapacity = 920.0f;
                state.ThermalConductivity = 1.3f;
                state.IsSolid = true;
                state.IsQuenched = true;
                break;

            case MaterialId.RockBasalt:
                state.HeatCapacity = 840.0f;
                state.ThermalConductivity = 2.1f;
                state.IsSolid = true;
                break;

            case MaterialId.RockGranite:
                state.HeatCapacity = 790.0f;
                state.ThermalConductivity = 2.6f;
                state.IsSolid = true;
                break;

            case MaterialId.RockLimestone:
                state.HeatCapacity = 910.0f;
                state.ThermalConductivity = 1.8f;
                state.IsSolid = true;
                break;

            case MaterialId.SoilSand:
                state.HeatCapacity = 830.0f;
                state.ThermalConductivity = 0.27f;
                state.IsSolid = true;
                break;

            default:
                state.HeatCapacity = 1000.0f;
                state.ThermalConductivity = 0.05f; // Ambient air
                break;
        }

        return state;
    }

    public readonly bool Equals(VoxelThermalState other) =>
        MathF.Abs(TemperatureKelvin - other.TemperatureKelvin) < 0.001f &&
        MathF.Abs(HeatCapacity - other.HeatCapacity) < 0.001f &&
        MathF.Abs(ThermalConductivity - other.ThermalConductivity) < 0.001f &&
        PhaseStateFlags == other.PhaseStateFlags &&
        Material == other.Material;

    public override readonly bool Equals(object? obj) => obj is VoxelThermalState other && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(TemperatureKelvin, HeatCapacity, ThermalConductivity, PhaseStateFlags, (ushort)Material);
}
