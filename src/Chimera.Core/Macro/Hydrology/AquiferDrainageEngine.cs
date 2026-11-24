// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Hydrology
// File: AquiferDrainageEngine.cs
// Purpose: Subterranean Cavern Water Table & Deep Aquifer Drainage Engineering.
//          Models sluice gate orifice discharge (Torricelli / Bernoulli orifice equation)
//          and inverted U-bend siphon air-traps under hydrostatic equilibrium (DF Law XI)
//          with 0-byte steady-state GC allocation across 60Hz discrete ticks.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Hydrology
{
    /// <summary>
    /// Operating state of a physical in-world sluice gate mechanism.
    /// </summary>
    public enum SluiceGateState : byte
    {
        Closed = 0,
        Opening = 1,
        Open = 2,
        Closing = 3
    }

    /// <summary>
    /// Type of fluid drainage channel or pressure relief conduit.
    /// </summary>
    public enum DrainageConduitKind : byte
    {
        OpenTrench = 0,
        CulvertPipe = 1,
        InvertedSiphonTrap = 2,
        DeepSumpSpillway = 3
    }

    /// <summary>
    /// Unmanaged blittable state tracking an in-world sluice gate mechanism.
    /// Pack = 4, 32 bytes exact.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct SluiceGateDeviceState
    {
        /// <summary>Discrete voxel world position of the gate base.</summary>
        public Vector3 Position;              // 12 bytes

        /// <summary>Physical material of the gate blade and frame.</summary>
        public MaterialId FrameMaterial;      // 2 bytes (ushort)

        /// <summary>Current mechanical actuation state.</summary>
        public SluiceGateState GateState;      // 1 byte

        /// <summary>Kind of drainage conduit this gate regulates.</summary>
        public DrainageConduitKind ConduitKind;// 1 byte

        /// <summary>Normalized gate aperture opening fraction [0.0 = fully closed, 1.0 = fully open].</summary>
        public float ApertureFraction;        // 4 bytes

        /// <summary>Physical opening width in meters (nominal 1.0m per voxel).</summary>
        public float GateWidthMeters;          // 4 bytes

        /// <summary>Physical opening height in meters (nominal 1.0m to 2.0m).</summary>
        public float GateHeightMeters;         // 4 bytes

        /// <summary>Orifice discharge coefficient Cd (typically 0.60 to 0.65 for sharp-crested sluices).</summary>
        public float DischargeCoefficient;     // 4 bytes

        public readonly bool IsFullyClosed => ApertureFraction <= 0.001f;
        public readonly bool IsFullyOpen => ApertureFraction >= 0.999f;
        public readonly float EffectiveArea => GateWidthMeters * (GateHeightMeters * ApertureFraction);
    }

    /// <summary>
    /// Unmanaged blittable state tracking a subterranean inverted U-bend siphon air-trap.
    /// In accordance with DF Law XI (Zero-Box Fluid Invariant), air pockets stay dry purely
    /// through hydrostatic equilibrium and unvented solid roofs, rather than artificial bounding boxes.
    /// Pack = 4, 32 bytes exact.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct InvertedSiphonAirTrapState
    {
        /// <summary>Anchor coordinates of the siphon crown / inverted U-bend apex.</summary>
        public Vector3 ApexPosition;           // 12 bytes

        /// <summary>Hydrostatic head height of surrounding water outside the siphon (m).</summary>
        public float ExternalWaterHead;       // 4 bytes

        /// <summary>Internal air pressure trapped within the inverted pocket (Pascals, nominal 101,325 Pa atm).</summary>
        public float TrappedAirPressurePa;    // 4 bytes

        /// <summary>Vertical water level rise inside the siphon trap lip (m).</summary>
        public float InternalWaterLevel;      // 4 bytes

        /// <summary>Flag indicating whether the unvented solid roof remains airtight (1 = airtight, 0 = breached/vented).</summary>
        public byte IsAirtight;               // 1 byte

        /// <summary>Siphon hydraulic flow state: 0 = static equilibrium, 1 = active priming, 2 = continuous siphon draw.</summary>
        public byte FlowState;                // 1 byte

        /// <summary>Alignment padding to preserve Pack = 4.</summary>
        public byte _pad0;                  // 1 byte
        public byte _pad1;                  // 1 byte

        /// <summary>Continuous volumetric flow rate through siphon discharge (m^3/s).</summary>
        public float SiphonFlowRateM3S;       // 4 bytes

        public readonly bool IsSealedAndDry => IsAirtight != 0 && InternalWaterLevel < 0.2f;
        public readonly bool IsBreached => IsAirtight == 0;
    }

    /// <summary>
    /// Pure C# Subterranean Aquifer Drainage & Siphon Kinetics Engine.
    /// Simulates Torricelli orifice discharge through sluice gates, hydrostatic head dissipation,
    /// and inverted U-bend siphon air traps with 0-byte steady-state GC allocation across 60Hz ticks.
    /// </summary>
    public static class AquiferDrainageEngine
    {
        public const float Gravity = 9.80665f;
        public const float StandardAtmosphericPressurePa = 101325.0f;
        public const float WaterDensityKgM3 = 1000.0f;
        public const float DefaultDischargeCoefficient = 0.62f;

        /// <summary>
        /// Creates a default in-world sluice gate with nominal 1m x 2m aperture.
        /// </summary>
        public static SluiceGateDeviceState CreateSluiceGate(
            Vector3 position,
            MaterialId material = MaterialId.MetalBronze,
            DrainageConduitKind conduitKind = DrainageConduitKind.DeepSumpSpillway)
        {
            return new SluiceGateDeviceState
            {
                Position = position,
                FrameMaterial = material,
                GateState = SluiceGateState.Closed,
                ConduitKind = conduitKind,
                ApertureFraction = 0.0f,
                GateWidthMeters = 1.0f,
                GateHeightMeters = 2.0f,
                DischargeCoefficient = DefaultDischargeCoefficient
            };
        }

        /// <summary>
        /// Creates an inverted U-bend siphon air trap initialized in hydrostatic equilibrium.
        /// </summary>
        public static InvertedSiphonAirTrapState CreateSiphonTrap(
            Vector3 apexPosition,
            float externalWaterHeadMeters)
        {
            float hydrostaticPressure = WaterDensityKgM3 * Gravity * Math.Max(0.0f, externalWaterHeadMeters);
            float trappedPressure = StandardAtmosphericPressurePa + hydrostaticPressure * 0.15f;

            return new InvertedSiphonAirTrapState
            {
                ApexPosition = apexPosition,
                ExternalWaterHead = externalWaterHeadMeters,
                TrappedAirPressurePa = trappedPressure,
                InternalWaterLevel = 0.05f, // dry pocket floor
                IsAirtight = 1,
                FlowState = 0,
                _pad0 = 0,
                _pad1 = 0,
                SiphonFlowRateM3S = 0.0f
            };
        }

        /// <summary>
        /// Steps sluice gate mechanical actuation at 60Hz.
        /// </summary>
        public static void StepSluiceGateMechanics(
            ref SluiceGateDeviceState gate,
            float targetAperture,
            float actuationSpeedPerSecond,
            float dtSeconds = 1.0f / 60.0f)
        {
            targetAperture = Math.Clamp(targetAperture, 0.0f, 1.0f);

            if (Math.Abs(gate.ApertureFraction - targetAperture) < 0.001f)
            {
                gate.ApertureFraction = targetAperture;
                gate.GateState = targetAperture <= 0.001f ? SluiceGateState.Closed : SluiceGateState.Open;
                return;
            }

            if (gate.ApertureFraction < targetAperture)
            {
                gate.GateState = SluiceGateState.Opening;
                gate.ApertureFraction = Math.Min(targetAperture, gate.ApertureFraction + actuationSpeedPerSecond * dtSeconds);
            }
            else
            {
                gate.GateState = SluiceGateState.Closing;
                gate.ApertureFraction = Math.Max(targetAperture, gate.ApertureFraction - actuationSpeedPerSecond * dtSeconds);
            }

            if (Math.Abs(gate.ApertureFraction - targetAperture) < 0.001f)
            {
                gate.ApertureFraction = targetAperture;
                gate.GateState = targetAperture <= 0.001f ? SluiceGateState.Closed : SluiceGateState.Open;
            }
        }

        /// <summary>
        /// Computes volumetric discharge flow rate through the sluice gate via Torricelli orifice equation:
        /// Q = C_d * A_effective * sqrt(2 * g * Delta_h)
        /// Returns volumetric flow rate in cubic meters per second (m^3/s).
        /// </summary>
        public static float ComputeOrificeDischargeFlowRate(
            in SluiceGateDeviceState gate,
            float upstreamHeadMeters,
            float downstreamHeadMeters)
        {
            if (gate.ApertureFraction <= 0.0001f)
                return 0.0f;

            float effectiveArea = gate.EffectiveArea;
            float deltaH = Math.Max(0.0f, upstreamHeadMeters - downstreamHeadMeters);

            if (deltaH <= 0.001f)
                return 0.0f;

            // Q = Cd * A * sqrt(2 * g * deltaH)
            float velocity = MathF.Sqrt(2.0f * Gravity * deltaH);
            return gate.DischargeCoefficient * effectiveArea * velocity;
        }

        /// <summary>
        /// Steps the inverted U-bend siphon air trap under hydrostatic equilibrium at 60Hz.
        /// If solid roof voxels above the apex remain intact (isSolidRoofIntact = true),
        /// Boyle's law (P1 * V1 = P2 * V2) keeps the air trap dry.
        /// If breached, trapped air vents, pressure drops to atmospheric, and water fills the siphon.
        /// </summary>
        public static void StepSiphonAirTrapEquilibrium(
            ref InvertedSiphonAirTrapState siphon,
            bool isSolidRoofIntact,
            float externalWaterHeadMeters,
            float dtSeconds = 1.0f / 60.0f)
        {
            siphon.ExternalWaterHead = Math.Max(0.0f, externalWaterHeadMeters);

            if (!isSolidRoofIntact)
            {
                // Roof breached: air vents to atmosphere, trap floods completely
                siphon.IsAirtight = 0;
                siphon.TrappedAirPressurePa = StandardAtmosphericPressurePa;
                siphon.InternalWaterLevel = Math.Min(siphon.ExternalWaterHead, siphon.InternalWaterLevel + 4.0f * dtSeconds);
                siphon.FlowState = 0;
                siphon.SiphonFlowRateM3S = 0.0f;
                return;
            }

            // Unvented solid roof intact: Hydrostatic equilibrium
            siphon.IsAirtight = 1;
            float hydrostaticPressureHead = WaterDensityKgM3 * Gravity * siphon.ExternalWaterHead;
            float targetEquilibriumPressure = StandardAtmosphericPressurePa + hydrostaticPressureHead;

            // Pressure balances external head; slight compression raises internal water level slightly
            // delta_h_internal = delta_P / (rho * g)
            float pressureDelta = targetEquilibriumPressure - siphon.TrappedAirPressurePa;
            siphon.TrappedAirPressurePa += pressureDelta * Math.Min(1.0f, 10.0f * dtSeconds);

            float waterLevelCompression = Math.Clamp(hydrostaticPressureHead / (WaterDensityKgM3 * Gravity * 40.0f), 0.0f, 0.25f);
            siphon.InternalWaterLevel = waterLevelCompression;

            // If siphon is primed (external head > apex and discharge is lower), siphon actively draws water
            if (siphon.ExternalWaterHead > 1.0f && siphon.InternalWaterLevel < 0.3f)
            {
                siphon.FlowState = 2; // active siphon draw
                float drawHead = Math.Min(4.0f, siphon.ExternalWaterHead);
                siphon.SiphonFlowRateM3S = 0.55f * 0.785f * MathF.Sqrt(2.0f * Gravity * drawHead); // 1m diameter conduit
            }
            else
            {
                siphon.FlowState = 0;
                siphon.SiphonFlowRateM3S = 0.0f;
            }
        }
    }
}
