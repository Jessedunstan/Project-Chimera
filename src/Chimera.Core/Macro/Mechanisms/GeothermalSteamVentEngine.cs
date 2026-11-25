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
    /// Pure C# Geothermal Steam Vent & Turbine Power Engine.
    /// Computes steam expansion, choked sonic nozzle discharge, turbine kinetic work extraction,
    /// and pressure relief safety pops with zero steady-state heap allocations.
    /// </summary>
    public static class GeothermalSteamVentEngine
    {
        public const float AmbientPressureKPa = 101.325f;
        public const float DefaultReliefThresholdKPa = 2000.0f; // 2.0 MPa safety threshold
        public const float SpecificGasConstantSteamR = 461.5f;   // J/(kg·K) for water vapor
        public const float SteamSpecificHeatRatioGamma = 1.33f;  // Adiabatic index for superheated steam
        public const float DefaultNozzleAreaM2 = 0.008f;         // 80 cm² orifice
        public const float TurbineEfficiencyEta = 0.72f;         // 72% impulse turbine blade efficiency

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
        /// and turbine work extraction across a discrete 60Hz simulation step (dt = 1/60s).
        /// </summary>
        public static void StepSteamKinetics(
            ref GeothermalSteamVentState state,
            float rechargePressureRateKPaPerSec = 45.0f,
            float dtSeconds = 0.01666667f)
        {
            // Continuous deep-crust geothermal steam accumulation
            state.ReservoirPressureKPa += MathF.Max(0.0f, rechargePressureRateKPaPerSec) * dtSeconds;

            // Automatic safety pressure relief valve trigger
            if (state.ReservoirPressureKPa >= state.ReliefValveThresholdKPa)
            {
                state.IsReliefValveOpen = 1;
            }
            else if (state.IsReliefValveOpen == 1 && state.ReservoirPressureKPa < state.ReliefValveThresholdKPa * 0.75f)
            {
                // Reseat safety valve when pressure drops below 75% threshold
                state.IsReliefValveOpen = 0;
            }

            // Determine effective discharge orifice area
            float effectiveAreaM2 = 0.0f;
            if (state.IsTurbineConnected == 1)
            {
                effectiveAreaM2 += DefaultNozzleAreaM2;
            }
            if (state.IsReliefValveOpen == 1)
            {
                effectiveAreaM2 += DefaultNozzleAreaM2 * 1.5f; // Wide-bore bypass relief valve
            }

            if (effectiveAreaM2 <= 0.0f || state.ReservoirPressureKPa <= AmbientPressureKPa)
            {
                state.MassFlowRateKgPerSec = 0.0f;
                state.JetVelocityMps = 0.0f;
                state.TurbinePowerOutputWatts = 0.0f;
                state.TurbineRpm = MathF.Max(0.0f, state.TurbineRpm - 20.0f * dtSeconds);
                return;
            }

            // Ideal gas density of superheated steam: rho = P / (R * T)
            float pressurePa = state.ReservoirPressureKPa * 1000.0f;
            float steamDensityKgPerM3 = pressurePa / (SpecificGasConstantSteamR * state.SteamTemperatureKelvin);

            // Choked sonic flow velocity: v_sonic = sqrt(gamma * R * T)
            float sonicVelocityMps = MathF.Sqrt(SteamSpecificHeatRatioGamma * SpecificGasConstantSteamR * state.SteamTemperatureKelvin);
            state.JetVelocityMps = sonicVelocityMps;

            // Choked mass flow rate: m_dot = C_d * A * P * sqrt(gamma / (R * T)) * (2 / (gamma + 1))^((gamma + 1) / (2 * (gamma - 1)))
            float chokedCoefficient = MathF.Pow(2.0f / (SteamSpecificHeatRatioGamma + 1.0f), (SteamSpecificHeatRatioGamma + 1.0f) / (2.0f * (SteamSpecificHeatRatioGamma - 1.0f)));
            state.MassFlowRateKgPerSec = 0.85f * effectiveAreaM2 * pressurePa * MathF.Sqrt(SteamSpecificHeatRatioGamma / (SpecificGasConstantSteamR * state.SteamTemperatureKelvin)) * chokedCoefficient;

            // Pressure drawdown from mass evacuation
            float pressureDrawdownRateKPa = (state.MassFlowRateKgPerSec * 12.5f) * dtSeconds;
            state.ReservoirPressureKPa = MathF.Max(AmbientPressureKPa, state.ReservoirPressureKPa - pressureDrawdownRateKPa);

            // Turbine power extraction from kinetic steam jet
            if (state.IsTurbineConnected == 1)
            {
                // Kinetic jet power: P_jet = 0.5 * m_dot * v^2
                float turbineSteamPortion = DefaultNozzleAreaM2 / effectiveAreaM2;
                float turbineMassFlow = state.MassFlowRateKgPerSec * turbineSteamPortion;
                float jetPowerWatts = 0.5f * turbineMassFlow * (state.JetVelocityMps * state.JetVelocityMps);

                state.TurbinePowerOutputWatts = jetPowerWatts * TurbineEfficiencyEta;

                // Turbine rotor RPM kinetics: target RPM proportional to steam jet velocity
                float targetRpm = (state.JetVelocityMps / (MathF.PI * 0.40f)) * 60.0f; // 400mm turbine rotor
                state.TurbineRpm = float.Lerp(state.TurbineRpm, targetRpm, 4.0f * dtSeconds);
            }
            else
            {
                state.TurbinePowerOutputWatts = 0.0f;
                state.TurbineRpm = MathF.Max(0.0f, state.TurbineRpm - 25.0f * dtSeconds);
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
