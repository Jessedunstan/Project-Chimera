// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Mechanisms
// File: RunicMechanicalNetworkEngine.cs
// Purpose: Dwarven Runic Mechanical Networks: Pressure Plates, Gear Axles,
//          Lever Gates & Sprung Spike Traps.
//          Enforces the Anti-Redstone Law: physical continuous mechanics,
//          spring energy tensors, and 0-byte GC alloc across 60Hz discrete ticks.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Mechanisms
{
    /// <summary>
    /// Taxonomy of Dwarven mechanical network devices.
    /// </summary>
    public enum MechanicalDeviceKind : byte
    {
        None = 0,
        PressurePlate = 1,     // Mass-activated floor trigger (requires threshold weight)
        RotationalGearAxle = 2,// Rotational torque transmitter connecting power grids
        LeverActuator = 3,     // Hand-thrown mechanical linkage lever
        SprungSpikeTrap = 4,   // Kinetic steel spring-loaded ground impalement trap
        PortcullisGate = 5     // Heavy vertical bronze/iron rising gate
    }

    /// <summary>
    /// Blittable unmanaged record tracking a physical mechanical network device.
    /// Pack = 4, 32 bytes exact.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct RunicMechanismDevice
    {
        /// <summary>3D world coordinate position of the mechanism.</summary>
        public Vector3 Position;                   // 12 bytes

        /// <summary>Minimum actor mass in kg required to trigger the mechanism.</summary>
        public float ActivationMassThresholdKg;   // 4 bytes

        /// <summary>Current instantaneous actor mass resting on this device in kg.</summary>
        public float CurrentLoadMassKg;            // 4 bytes

        /// <summary>Stored kinetic spring potential energy in Joules (1/2 * k * x^2).</summary>
        public float KineticSpringEnergyJoules;    // 4 bytes

        /// <summary>Construction material of the device.</summary>
        public MaterialId Material;                // 2 bytes

        /// <summary>Index or ID of linked recipient mechanism (-1 = unlinked).</summary>
        public short TargetDeviceIndex;            // 2 bytes

        /// <summary>Device taxonomy category.</summary>
        public MechanicalDeviceKind DeviceKind;    // 1 byte

        /// <summary>1 if actively triggered this tick, 0 otherwise.</summary>
        public byte IsTriggered;                   // 1 byte

        /// <summary>1 if engaged/closed, 0 if disengaged/open.</summary>
        public byte IsEngaged;                     // 1 byte

        private byte _pad0;                        // 1 byte

        public readonly bool IsTripped => IsTriggered == 1;
        public readonly bool IsArmed => KineticSpringEnergyJoules > 10.0f;
    }

    /// <summary>
    /// Pure C# Dwarven Mechanical Networks Engine adhering strictly to the Anti-Redstone Invariant.
    /// Eliminates magical wires; forces authentic mechanical linkages, gear shafts, and kinetic springs.
    /// 0-byte steady-state GC allocation across 60Hz discrete ticks.
    /// </summary>
    public static class RunicMechanicalNetworkEngine
    {
        public const float DefaultPlateMassThresholdKg = 45.0f; // Dwarf/Human mass threshold
        public const float DefaultTrapSpringConstantK = 45000.0f; // N/m (heavy leaf spring)
        public const float DefaultTrapDisplacementM = 0.35f;      // 35cm spike stroke

        /// <summary>
        /// Creates a default initialized mechanical network device.
        /// </summary>
        public static RunicMechanismDevice CreateDevice(
            Vector3 position,
            MechanicalDeviceKind kind,
            MaterialId material,
            short linkedTargetIndex = -1,
            float thresholdMassKg = DefaultPlateMassThresholdKg)
        {
            float springJoules = kind == MechanicalDeviceKind.SprungSpikeTrap
                ? 0.5f * DefaultTrapSpringConstantK * (DefaultTrapDisplacementM * DefaultTrapDisplacementM) // ~2,756 J
                : 0.0f;

            return new RunicMechanismDevice
            {
                Position = position,
                DeviceKind = kind,
                Material = material,
                TargetDeviceIndex = linkedTargetIndex,
                ActivationMassThresholdKg = thresholdMassKg,
                CurrentLoadMassKg = 0.0f,
                KineticSpringEnergyJoules = springJoules,
                IsTriggered = 0,
                IsEngaged = 0
            };
        }

        /// <summary>
        /// Evaluates mass-based pressure plate actuation.
        /// 0-byte GC alloc.
        /// </summary>
        public static void EvaluatePressurePlate(ref RunicMechanismDevice plate, float steppingActorMassKg)
        {
            plate.CurrentLoadMassKg = steppingActorMassKg;
            if (steppingActorMassKg >= plate.ActivationMassThresholdKg)
            {
                plate.IsTriggered = 1;
                plate.IsEngaged = 1;
            }
            else
            {
                plate.IsTriggered = 0;
                plate.IsEngaged = 0;
            }
        }

        /// <summary>
        /// Toggles a manual mechanical linkage lever.
        /// 0-byte GC alloc.
        /// </summary>
        public static void ToggleLever(ref RunicMechanismDevice lever)
        {
            lever.IsEngaged = (byte)(lever.IsEngaged == 1 ? 0 : 1);
            lever.IsTriggered = lever.IsEngaged;
        }

        /// <summary>
        /// Triggers a sprung spike trap, releasing potential spring energy as kinetic puncture work.
        /// 0-byte GC alloc.
        /// </summary>
        public static bool TriggerSpikeTrap(
            ref RunicMechanismDevice trap,
            bool triggerSignal,
            out float kineticImpactJoules)
        {
            if (triggerSignal && trap.KineticSpringEnergyJoules > 10.0f)
            {
                trap.IsTriggered = 1;
                trap.IsEngaged = 1;
                kineticImpactJoules = trap.KineticSpringEnergyJoules;
                trap.KineticSpringEnergyJoules = 0.0f; // Spring discharged
                return true;
            }

            kineticImpactJoules = 0.0f;
            return false;
        }

        /// <summary>
        /// Rearms a sprung spike trap with mechanical winding work.
        /// </summary>
        public static void RearmSpikeTrap(ref RunicMechanismDevice trap)
        {
            trap.KineticSpringEnergyJoules = 0.5f * DefaultTrapSpringConstantK * (DefaultTrapDisplacementM * DefaultTrapDisplacementM);
            trap.IsTriggered = 0;
            trap.IsEngaged = 0;
        }
    }
}
