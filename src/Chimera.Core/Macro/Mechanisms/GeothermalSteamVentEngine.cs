// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Mechanisms
// File: GeothermalSteamVentEngine.cs
// Purpose: Deep Cavern Geothermal Steam Vent Kinetics, Pressure Relief Valves
//          & Impulse Turbine Power Generation.
//          Enforces the Anti-Redstone Invariant: physical fluid thermodynamics,
//          isentropic nozzle flow, enthalpy work conversion, and 0-byte steady-state
//          GC allocation across 60Hz discrete ticks.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;

namespace Chimera.Core.Macro.Mechanisms
{
    /// <summary>
    /// Blittable unmanaged record tracking a physical geothermal steam vent,
    /// reservoir steam pressure, relief valve state, and impulse turbine kinetics.
    /// Pack = 4, 44 bytes exact.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct GeothermalSteamVentState
    {
        /// <summary>3D world coordinate position of the steam vent orifice.</summary>
        public Vector3 Position;                   // 12 bytes

        /// <summary>Subterranean reservoir vapor pressure in kiloPascals (kPa).</summary>
        public float ReservoirPressureKPa;         // 4 bytes

        /// <summary>Superheated steam temperature in Kelvin (K).</summary>
        public float SteamTemperatureKelvin;       // 4 bytes

        /// <summary>Instantaneous mass flow rate through nozzle/valve in kg/s.</summary>
        public float MassFlowRateKgPerSec;         // 4 bytes

        /// <summary>Critical pressure threshold where the safety relief valve pops in kPa.</summary>
        public float ReliefValveThresholdKPa;      // 4 bytes

        /// <summary>Rotational shaft power produced by the steam turbine in Watts (W).</summary>
        public float TurbinePowerOutputWatts;      // 4 bytes

        /// <summary>Rotational velocity of the steam turbine rotor in RPM.</summary>
        public float TurbineRpm;                   // 4 bytes

        /// <summary>Supersonic steam jet velocity exiting the vent nozzle in m/s.</summary>
        public float JetVelocityMps;               // 4 bytes

        /// <summary>Construction material of the vent throat/casing (e.g. RockBasalt, MetalBronze).</summary>
        public MaterialId CasingMaterial;          // 2 bytes

        /// <summary>1 if safety relief valve is actively venting pressure, 0 if closed.</summary>
        public byte IsReliefValveOpen;             // 1 byte

        /// <summary>1 if steam flow drives an impulse turbine rotor, 0 if free vent.</summary>
        public byte IsTurbineConnected;            // 1 byte

        public readonly bool IsVenting => IsReliefValveOpen == 1;
        public readonly bool IsGenerating => IsTurbineConnected == 1 && TurbinePowerOutputWatts > 10.0f;
    }

    /// <summary>
    /// Pure C# Geothermal Steam Vent &amp; Turbine Power Adapter.
    /// Delegates vent nozzle thermodynamics, choked sonic discharge, and impulse turbine work extraction
    /// to <see cref="MagmaVentPressureWheelEngine"/> + <see cref="UnifiedPotentialField"/> with zero
    /// steady-state heap allocations.
    /// </summary>
    public static class GeothermalSteamVentEngine
    {
        public const float AmbientPressureKPa = 101.325f;
        public const float DefaultReliefThresholdKPa = 2000.0f; // 2.0 MPa safety threshold
        public const float SpecificGasConstantSteamR = 461.5f;   // J/(kg·K) for water vapor
        public const float SteamSpecificHeatRatioGamma = 1.33f;  // Adiabatic index for superheated steam
        public const float DefaultNozzleAreaM2 = 0.008f;         // 80 cm² orifice
        public const float TurbineEfficiencyEta = 0.72f;         // 72% impulse turbine blade efficiency

        private static UnifiedPotentialField? _unifiedField;

        public static UnifiedPotentialField? UnifiedField => _unifiedField;

        /// <summary>
        /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> for geothermal vent
        /// reservoir coupling and exhaust steam/enthalpy injection.
        /// </summary>
        public static void AttachUnifiedField(UnifiedPotentialField? unifiedField)
        {
            _unifiedField = unifiedField;
        }

        /// <summary>
        /// Creates a default initialized geothermal steam vent.
        /// </summary>
        public static GeothermalSteamVentState CreateVent(
            Vector3 position,
            float initialPressureKPa = 1400.0f,
            float temperatureKelvin = 480.0f,
            float reliefThresholdKPa = DefaultReliefThresholdKPa,
            MaterialId material = MaterialId.RockBasalt,
            bool connectTurbine = true)
        {
            if (initialPressureKPa < AmbientPressureKPa) initialPressureKPa = AmbientPressureKPa;
            if (temperatureKelvin < 373.15f) temperatureKelvin = 373.15f;
            if (reliefThresholdKPa <= AmbientPressureKPa) reliefThresholdKPa = DefaultReliefThresholdKPa;

            return new GeothermalSteamVentState
            {
                Position = position,
                ReservoirPressureKPa = initialPressureKPa,
                SteamTemperatureKelvin = temperatureKelvin,
                MassFlowRateKgPerSec = 0.0f,
                ReliefValveThresholdKPa = reliefThresholdKPa,
                TurbinePowerOutputWatts = 0.0f,
                TurbineRpm = 0.0f,
                JetVelocityMps = 0.0f,
                CasingMaterial = material,
                IsReliefValveOpen = 0,
                IsTurbineConnected = (byte)(connectTurbine ? 1 : 0)
            };
        }

        /// <summary>
        /// Evaluates geothermal steam recharge, choked nozzle expansion, safety valve release,
        /// and turbine work extraction across a discrete 60Hz simulation step (dt = 1/60s),
        /// delegating nozzle thermodynamics to <see cref="MagmaVentPressureWheelEngine"/> and
        /// attached <see cref="UnifiedPotentialField"/>.
        /// </summary>
        public static void StepSteamKinetics(
            ref GeothermalSteamVentState state,
            float rechargePressureRateKPaPerSec = 45.0f,
            float dtSeconds = 0.01666667f) =>
            StepSteamKinetics(ref state, rechargePressureRateKPaPerSec, dtSeconds, null);

        /// <summary>
        /// Overload allowing explicit <see cref="UnifiedPotentialField"/> coupling for vent reservoir
        /// thermal sourcing and steam/enthalpy exhaust injection (0B steady-state GC).
        /// </summary>
        public static void StepSteamKinetics(
            ref GeothermalSteamVentState state,
            float rechargePressureRateKPaPerSec,
            float dtSeconds,
            UnifiedPotentialField? unifiedField)
        {
            unifiedField ??= _unifiedField;

            float effectiveRechargeKPaPerSec = MathF.Max(0.0f, rechargePressureRateKPaPerSec);
            if (unifiedField != null)
            {
                int vx = (int)MathF.Floor(state.Position.X);
                int vy = (int)MathF.Floor(state.Position.Y);
                int vz = (int)MathF.Floor(state.Position.Z);
                if (unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState reservoirCell))
                {
                    if (reservoirCell.TemperatureKelvin > 373.15f)
                    {
                        float blend = Math.Clamp(0.5f * dtSeconds, 0.0f, 1.0f);
                        state.SteamTemperatureKelvin += (reservoirCell.TemperatureKelvin - state.SteamTemperatureKelvin) * blend;
                    }
                    if (reservoirCell.WaterMassKg > 0.0f || reservoirCell.SteamMassKg > 0.0f)
                    {
                        float fluidFactor = Math.Clamp((reservoirCell.WaterMassKg + reservoirCell.SteamMassKg) / 1000.0f, 0.0f, 1.0f);
                        effectiveRechargeKPaPerSec += fluidFactor * 15.0f;
                    }
                }
            }

            MagmaVentPressureWheelEngine.EvaluateVentNozzleThermodynamics(
                ref state.ReservoirPressureKPa,
                state.SteamTemperatureKelvin,
                state.ReliefValveThresholdKPa,
                ref state.IsReliefValveOpen,
                state.IsTurbineConnected,
                effectiveRechargeKPaPerSec,
                dtSeconds,
                DefaultNozzleAreaM2,
                SpecificGasConstantSteamR,
                SteamSpecificHeatRatioGamma,
                TurbineEfficiencyEta,
                out state.MassFlowRateKgPerSec,
                out state.JetVelocityMps,
                out state.TurbinePowerOutputWatts,
                ref state.TurbineRpm,
                out float exhaustHeatKw,
                out float exhaustSteamKg);

            if (unifiedField != null && (exhaustHeatKw > 0.0f || exhaustSteamKg > 0.0f))
            {
                float reliefOverpressureKPa = state.IsReliefValveOpen == 1
                    ? MathF.Max(0.0f, state.ReservoirPressureKPa - AmbientPressureKPa)
                    : 0.0f;
                MagmaVentPressureWheelEngine.InjectVentExhaust(
                    unifiedField,
                    state.Position,
                    exhaustHeatKw,
                    exhaustSteamKg,
                    reliefOverpressureKPa);
            }
        }

        /// <summary>
        /// Manually toggles the safety pressure relief valve bypass.
        /// </summary>
        public static void ToggleReliefValve(ref GeothermalSteamVentState state)
        {
            state.IsReliefValveOpen = (byte)(state.IsReliefValveOpen == 1 ? 0 : 1);
        }
    }
}
