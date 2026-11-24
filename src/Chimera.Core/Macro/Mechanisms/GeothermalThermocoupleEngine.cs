using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Mechanisms;

/// <summary>
/// Unmanaged geothermal thermocouple state tracking hot/cold junctions, Seebeck thermoelectric coefficients,
/// Carnot limit efficiency, and electrical-to-mechanical grid conversion (52 bytes, Pack = 4, 0-byte GC alloc).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GeothermalThermocoupleState
{
    public Vector3 AnchorPosition;
    public float HotJunctionTempKelvin;
    public float ColdJunctionTempKelvin;
    public float SeebeckCoefficientMicrovolts; // e.g. 450 µV/K (Dwarven Runic Bismuth Telluride alloy)
    public float ThermalConductivityWattsPerMeterKelvin; // e.g. 35 W/(m·K)
    public float ConductorCrossSectionAreaM2; // e.g. 0.25 m²
    public float ConductorLengthMeters; // e.g. 0.50 m
    public float ThermodynamicEfficiency; // Practical fraction of Carnot limit (e.g. 0.15 to 0.20)
    public float OutputWatts;
    public int OutputGridMechanicalPower;
    public byte Flags; // 0x1 = Active, 0x2 = Overheated, 0x4 = MagmaContact
    public byte CrucibleMaterialId; // MaterialId (e.g. RockObsidian)
    public ushort GridComponentId;

    public bool IsActive => (Flags & 0x1) != 0;
    public bool IsOverheated => (Flags & 0x2) != 0;
    public bool HasMagmaContact => (Flags & 0x4) != 0;
    public float TemperatureDeltaKelvin => MathF.Max(0.0f, HotJunctionTempKelvin - ColdJunctionTempKelvin);
}

/// <summary>
/// High-throughput Data-Oriented Design (DoD) thermodynamic and thermoelectric generator engine.
/// Simulates deep-crust magma contact heat transfer, Seebeck thermoelectric potential,
/// and feeds continuous mechanical power into <see cref="DfMechanicalPowerGrid"/>.
/// Pure C#, zero steady-state heap allocations.
/// </summary>
public static class GeothermalThermocoupleEngine
{
    public const float MagmaTypicalTempKelvin = 1420.0f; // ~1150°C basaltic magma
    public const float AmbientColdDefaultKelvin = 285.0f; // ~12°C subterranean cavern water/rock
    public const float MeltingPointObsidianKelvin = 1500.0f;
    public const float WattsPerDfMechanicalPowerUnit = 25.0f; // 1 DF Power unit = 25 Watts mechanical shaft power

    public static GeothermalThermocoupleState CreateDefault(Vector3 anchorPosition, ushort gridComponentId = 100)
    {
        var state = new GeothermalThermocoupleState
        {
            AnchorPosition = anchorPosition,
            HotJunctionTempKelvin = MagmaTypicalTempKelvin,
            ColdJunctionTempKelvin = AmbientColdDefaultKelvin,
            SeebeckCoefficientMicrovolts = 450.0f,
            ThermalConductivityWattsPerMeterKelvin = 35.0f,
            ConductorCrossSectionAreaM2 = 0.25f,
            ConductorLengthMeters = 0.50f,
            ThermodynamicEfficiency = 0.16f,
            OutputWatts = 0.0f,
            OutputGridMechanicalPower = 0,
            Flags = 0x5, // Active | MagmaContact
            CrucibleMaterialId = (byte)MaterialId.RockObsidian,
            GridComponentId = gridComponentId
        };

        RecalculatePowerOutput(ref state);
        return state;
    }

    /// <summary>
    /// Computes the theoretical Carnot efficiency: η_carnot = 1 - (T_cold / T_hot).
    /// </summary>
    public static float ComputeCarnotEfficiency(float tHotKelvin, float tColdKelvin)
    {
        if (tHotKelvin <= 0.001f || tHotKelvin <= tColdKelvin) return 0.0f;
        return 1.0f - (tColdKelvin / tHotKelvin);
    }

    /// <summary>
    /// Recalculates generated watts and mechanical power units from temperature gradient and conduction physics.
    /// Q_conducted = k * A * (ΔT / L).
    /// P_electric = Q_conducted * η_carnot * 0.20 (practical thermoelectric limit).
    /// P_mechanical = P_electric / 25 Watts per DF unit.
    /// </summary>
    public static void RecalculatePowerOutput(ref GeothermalThermocoupleState state)
    {
        float deltaT = state.TemperatureDeltaKelvin;
        if (deltaT <= 1.0f || state.ConductorLengthMeters <= 0.001f)
        {
            state.OutputWatts = 0.0f;
            state.OutputGridMechanicalPower = 0;
            state.Flags &= 0xFE; // Inactive
            return;
        }

        // 1. Heat conduction through the thermocouple solid core
        float heatFluxWatts = state.ThermalConductivityWattsPerMeterKelvin *
                              state.ConductorCrossSectionAreaM2 *
                              (deltaT / state.ConductorLengthMeters);

        // 2. Thermodynamic conversion
        float carnotLimit = ComputeCarnotEfficiency(state.HotJunctionTempKelvin, state.ColdJunctionTempKelvin);
        float practicalEfficiency = carnotLimit * state.ThermodynamicEfficiency; // e.g. ~12% to 16% conversion

        float generatedWatts = heatFluxWatts * practicalEfficiency;
        state.OutputWatts = MathF.Round(generatedWatts, 2);

        // 3. Conversion to Dwarf Fortress mechanical grid power units
        int gridPower = (int)(generatedWatts / WattsPerDfMechanicalPowerUnit);
        state.OutputGridMechanicalPower = Math.Max(0, gridPower);

        // 4. Overheat check (obsidian melting point)
        if (state.HotJunctionTempKelvin >= MeltingPointObsidianKelvin)
        {
            state.Flags |= 0x2; // Overheated
        }
        else
        {
            state.Flags &= 0xFD;
        }

        state.Flags |= 0x1; // Active
    }

    /// <summary>
    /// Executes discrete 60Hz tick simulation: updates junction temperatures from ambient environment,
    /// evaluates thermal decay, and updates power generation.
    /// </summary>
    public static void StepSimulation(
        ref GeothermalThermocoupleState state, 
        float deltaSeconds, 
        float ambientHotContactTemp, 
        float ambientColdSinkTemp)
    {
        // Thermal inertia relaxation towards ambient junctions
        float thermalInertiaRate = 2.5f * deltaSeconds;
        state.HotJunctionTempKelvin += (ambientHotContactTemp - state.HotJunctionTempKelvin) * Math.Clamp(thermalInertiaRate, 0.0f, 1.0f);
        state.ColdJunctionTempKelvin += (ambientColdSinkTemp - state.ColdJunctionTempKelvin) * Math.Clamp(thermalInertiaRate, 0.0f, 1.0f);

        RecalculatePowerOutput(ref state);
    }

    /// <summary>
    /// Injects thermocouple power directly into an active <see cref="DfMechanicalPowerGrid"/>.
    /// </summary>
    public static bool TryRegisterWithGrid(in GeothermalThermocoupleState state, DfMechanicalPowerGrid grid)
    {
        if (grid == null) return false;

        var comp = new DfMachineComponent(
            state.GridComponentId,
            DfMachineComponentType.GeothermalThermocouple,
            (int)state.AnchorPosition.X,
            (int)state.AnchorPosition.Y,
            (int)state.AnchorPosition.Z,
            isMagmaSafe: true);

        comp.BasePowerProduced = state.OutputGridMechanicalPower;
        return grid.TryAddComponent(comp);
    }
}
