// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Mechanisms
// File: DwarvenGearAssemblyEngine.cs
// Purpose: Dwarven Mechanical Gear Assemblies, Interlocking Brass Teeth &
//          Axle Torque Transmission.
//          Adheres to the Anti-Redstone Law: physical continuous mechanics,
//          involute gear ratio kinetics, torsional shear stress limits,
//          and 0-byte steady-state GC alloc across 60Hz discrete ticks.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Mechanisms
{
    /// <summary>
    /// Blittable unmanaged record tracking a physical Dwarven gear assembly,
    /// interlocking teeth kinetics, mechanical clutch, and axle torque transmission.
    /// Pack = 4, 52 bytes exact.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct DwarvenGearAssemblyState
    {
        /// <summary>3D world coordinate position of the gear assembly housing.</summary>
        public Vector3 Position;                   // 12 bytes

        /// <summary>Drive input rotation speed in Revolutions Per Minute (RPM).</summary>
        public float InputRpm;                     // 4 bytes

        /// <summary>Drive input torque in Newton-meters (N·m).</summary>
        public float InputTorqueNm;                // 4 bytes

        /// <summary>Driven output rotation speed in RPM (OutputRpm = InputRpm / GearRatio).</summary>
        public float OutputRpm;                    // 4 bytes

        /// <summary>Driven output torque in N·m (OutputTorque = InputTorque * GearRatio * Efficiency).</summary>
        public float OutputTorqueNm;               // 4 bytes

        /// <summary>Gear reduction ratio R = N2 / N1 (Driven Teeth / Drive Teeth).</summary>
        public float GearRatio;                    // 4 bytes

        /// <summary>Involute tooth meshing efficiency factor (0.0 to 1.0, typically 0.98 for precision brass).</summary>
        public float MeshingEfficiency;            // 4 bytes

        /// <summary>Output drive shaft axle diameter in meters (e.g. 0.05m = 50mm).</summary>
        public float AxleDiameterM;                // 4 bytes

        /// <summary>Calculated torsional shear stress on the output axle in Pascals (Pa).</summary>
        public float TorsionalStressPa;            // 4 bytes

        /// <summary>Rate of mechanical energy dissipation into heat in Watts (W).</summary>
        public float FrictionalLossWatts;          // 4 bytes

        /// <summary>Construction material of the gears (e.g. MetalBronze, MetalIron).</summary>
        public MaterialId GearMaterial;            // 2 bytes

        /// <summary>1 if clutch dog is locked/engaged, 0 if disengaged (free-spinning neutral).</summary>
        public byte IsClutchEngaged;               // 1 byte

        private byte _pad0;                        // 1 byte (Total = 52 bytes)

        public readonly bool IsEngaged => IsClutchEngaged == 1;
        public readonly bool IsRotating => IsEngaged && OutputRpm > 0.01f;
    }

    /// <summary>
    /// Pure C# Dwarven Gear Assemblies & Axle Torque Transmission Engine.
    /// Evaluates mechanical advantage, involute tooth friction, torsional shaft stress,
    /// and clutch state with zero steady-state heap allocations.
    /// </summary>
    public static class DwarvenGearAssemblyEngine
    {
        public const float DefaultPrecisionEfficiency = 0.98f; // 98% efficiency for precision lubricated brass gears
        public const float DefaultAxleDiameterM = 0.05f;       // 50mm solid drive shaft
        public const float BronzeShearYieldLimitPa = 120_000_000.0f; // 120 MPa shear yield for cast bronze
        public const float IronShearYieldLimitPa = 210_000_000.0f;   // 210 MPa shear yield for forged iron

        /// <summary>
        /// Creates a default initialized Dwarven gear assembly.
        /// </summary>
        public static DwarvenGearAssemblyState CreateAssembly(
            Vector3 position,
            float gearRatio = 2.5f,
            MaterialId material = MaterialId.MetalBronze,
            float axleDiameterM = DefaultAxleDiameterM,
            float efficiency = DefaultPrecisionEfficiency,
            bool startEngaged = true)
        {
            if (gearRatio <= 0.01f) gearRatio = 1.0f;
            if (axleDiameterM <= 0.005f) axleDiameterM = 0.01f;
            if (efficiency <= 0.1f) efficiency = 0.90f;

            return new DwarvenGearAssemblyState
            {
                Position = position,
                InputRpm = 0.0f,
                InputTorqueNm = 0.0f,
                OutputRpm = 0.0f,
                OutputTorqueNm = 0.0f,
                GearRatio = gearRatio,
                MeshingEfficiency = efficiency,
                AxleDiameterM = axleDiameterM,
                TorsionalStressPa = 0.0f,
                FrictionalLossWatts = 0.0f,
                GearMaterial = material,
                IsClutchEngaged = (byte)(startEngaged ? 1 : 0)
            };
        }

        /// <summary>
        /// Evaluates gear kinetics, torque multiplication/reduction, frictional losses,
        /// and axle torsional shear stress across a discrete 60Hz simulation step.
        /// </summary>
        public static void StepGearKinetics(
            ref DwarvenGearAssemblyState state,
            float driveInputRpm,
            float driveInputTorqueNm)
        {
            state.InputRpm = MathF.Max(0.0f, driveInputRpm);
            state.InputTorqueNm = MathF.Max(0.0f, driveInputTorqueNm);

            if (state.IsClutchEngaged == 0 || state.InputRpm <= 0.001f || state.InputTorqueNm <= 0.001f)
            {
                state.OutputRpm = 0.0f;
                state.OutputTorqueNm = 0.0f;
                state.FrictionalLossWatts = 0.0f;
                state.TorsionalStressPa = 0.0f;
                return;
            }

            // Angular velocity kinematics: w_out = w_in / R
            state.OutputRpm = state.InputRpm / state.GearRatio;

            // Torque transmission with tooth meshing friction loss: tau_out = tau_in * R * eta
            state.OutputTorqueNm = state.InputTorqueNm * state.GearRatio * state.MeshingEfficiency;

            // Power in Watts: P = tau * omega = tau * (2 * PI * RPM / 60)
            float inputOmegaRadPerSec = (2.0f * MathF.PI * state.InputRpm) / 60.0f;
            float inputPowerWatts = state.InputTorqueNm * inputOmegaRadPerSec;
            state.FrictionalLossWatts = inputPowerWatts * (1.0f - state.MeshingEfficiency);

            // Torsional shear stress on solid circular axle: tau = 16 * T / (PI * d^3)
            float d = state.AxleDiameterM;
            float polarModulus = (MathF.PI * d * d * d) / 16.0f;
            state.TorsionalStressPa = state.OutputTorqueNm / polarModulus;
        }

        /// <summary>
        /// Toggles the mechanical clutch dog between engaged and disengaged.
        /// </summary>
        public static void ToggleClutch(ref DwarvenGearAssemblyState state)
        {
            state.IsClutchEngaged = (byte)(state.IsClutchEngaged == 1 ? 0 : 1);
            if (state.IsClutchEngaged == 0)
            {
                state.OutputRpm = 0.0f;
                state.OutputTorqueNm = 0.0f;
                state.FrictionalLossWatts = 0.0f;
                state.TorsionalStressPa = 0.0f;
            }
        }

        /// <summary>
        /// Calculates the safety factor against torsional shear yield for the axle material.
        /// </summary>
        public static float CalculateAxleSafetyFactor(in DwarvenGearAssemblyState state)
        {
            if (state.TorsionalStressPa <= 1.0f) return 999.0f;

            float yieldLimit = state.GearMaterial == MaterialId.MetalIron
                ? IronShearYieldLimitPa
                : BronzeShearYieldLimitPa;

            return yieldLimit / state.TorsionalStressPa;
        }
    }
}
