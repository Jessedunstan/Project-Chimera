// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: AquiferDrainageEngineTests.cs
// Purpose: Unit and invariant test suite for Subterranean Cavern Water Table &
//          Deep Aquifer Drainage Engineering (DF Law XI, 0-byte GC alloc).
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests
{
    public class AquiferDrainageEngineTests
    {
        [Fact]
        public void StructLayout_SluiceGateDeviceState_IsUnmanagedBlittable_WithExactExpectedPacking()
        {
            Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<SluiceGateDeviceState>() == false,
                "SluiceGateDeviceState must be a pure unmanaged blittable struct with zero managed references.");

            int structSize = Marshal.SizeOf<SluiceGateDeviceState>();
            Assert.Equal(32, structSize);
        }

        [Fact]
        public void StructLayout_InvertedSiphonAirTrapState_IsUnmanagedBlittable_WithExactExpectedPacking()
        {
            Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<InvertedSiphonAirTrapState>() == false,
                "InvertedSiphonAirTrapState must be a pure unmanaged blittable struct with zero managed references.");

            int structSize = Marshal.SizeOf<InvertedSiphonAirTrapState>();
            Assert.Equal(32, structSize);
        }

        [Fact]
        public void SluiceGate_MechanicalActuation_OpensAndClosesSmoothly()
        {
            var gate = AquiferDrainageEngine.CreateSluiceGate(
                new Vector3(10f, 20f, 30f),
                MaterialId.MetalBronze,
                DrainageConduitKind.DeepSumpSpillway);

            Assert.Equal(SluiceGateState.Closed, gate.GateState);
            Assert.True(gate.IsFullyClosed);

            // Actuate toward fully open (target = 1.0) at 0.5/sec across 1 second (60 ticks)
            for (int i = 0; i < 60; i++)
            {
                AquiferDrainageEngine.StepSluiceGateMechanics(ref gate, 1.0f, 0.5f, 1f / 60f);
            }

            Assert.True(gate.ApertureFraction >= 0.49f && gate.ApertureFraction <= 0.51f);
            Assert.Equal(SluiceGateState.Opening, gate.GateState);

            // Run another 60 ticks to reach 1.0
            for (int i = 0; i < 60; i++)
            {
                AquiferDrainageEngine.StepSluiceGateMechanics(ref gate, 1.0f, 0.5f, 1f / 60f);
            }

            Assert.True(gate.IsFullyOpen);
            Assert.Equal(SluiceGateState.Open, gate.GateState);
        }

        [Fact]
        public void SluiceGate_OrificeDischarge_CalculatesTorricelliBernoulliFlowRate()
        {
            var gate = AquiferDrainageEngine.CreateSluiceGate(
                new Vector3(0f, 10f, 0f),
                MaterialId.MetalBronze,
                DrainageConduitKind.DeepSumpSpillway);

            // When closed, discharge is 0
            float closedQ = AquiferDrainageEngine.ComputeOrificeDischargeFlowRate(gate, upstreamHeadMeters: 4.0f, downstreamHeadMeters: 0.0f);
            Assert.Equal(0.0f, closedQ);

            // Open to 50% (effective area = 1m * 1m = 1.0 m^2)
            gate.ApertureFraction = 0.5f;

            // Head delta = 4.0m, g = 9.80665 m/s^2, v = sqrt(2 * 9.80665 * 4.0) = sqrt(78.4532) ≈ 8.857 m/s
            // Q = Cd * A * v = 0.62 * 1.0 * 8.857 ≈ 5.49 m^3/s
            float openQ = AquiferDrainageEngine.ComputeOrificeDischargeFlowRate(gate, upstreamHeadMeters: 4.0f, downstreamHeadMeters: 0.0f);
            Assert.InRange(openQ, 5.3f, 5.7f);

            // If downstream head equals upstream head (deltaH = 0), flow rate is 0
            float zeroDeltaQ = AquiferDrainageEngine.ComputeOrificeDischargeFlowRate(gate, upstreamHeadMeters: 4.0f, downstreamHeadMeters: 4.0f);
            Assert.Equal(0.0f, zeroDeltaQ);
        }

        [Fact]
        public void SiphonAirTrap_HydrostaticEquilibrium_MaintainsDryPocketWithUnventedRoof()
        {
            var siphon = AquiferDrainageEngine.CreateSiphonTrap(
                new Vector3(25f, -12f, 40f),
                externalWaterHeadMeters: 6.0f);

            Assert.True(siphon.IsAirtight != 0);

            // Step for 120 ticks under intact solid roof
            for (int i = 0; i < 120; i++)
            {
                AquiferDrainageEngine.StepSiphonAirTrapEquilibrium(ref siphon, isSolidRoofIntact: true, externalWaterHeadMeters: 6.0f);
            }

            // Air pocket pressure balances external head and floor remains dry (< 0.25m water)
            Assert.True(siphon.IsSealedAndDry);
            Assert.True(siphon.TrappedAirPressurePa > AquiferDrainageEngine.StandardAtmosphericPressurePa);
            Assert.InRange(siphon.InternalWaterLevel, 0.0f, 0.25f);
        }

        [Fact]
        public void SiphonAirTrap_BreachedSolidRoof_VentsAirAndFloodsTrap()
        {
            var siphon = AquiferDrainageEngine.CreateSiphonTrap(
                new Vector3(25f, -12f, 40f),
                externalWaterHeadMeters: 5.0f);

            // Breach roof voxels above apex
            for (int i = 0; i < 120; i++)
            {
                AquiferDrainageEngine.StepSiphonAirTrapEquilibrium(ref siphon, isSolidRoofIntact: false, externalWaterHeadMeters: 5.0f);
            }

            Assert.True(siphon.IsBreached);
            Assert.Equal(AquiferDrainageEngine.StandardAtmosphericPressurePa, siphon.TrappedAirPressurePa);
            Assert.True(siphon.InternalWaterLevel >= 4.0f);
        }

        [Fact]
        public void AquiferDrainageEngine_ZeroSteadyStateHeapAllocation_Across1000Ticks()
        {
            var gate = AquiferDrainageEngine.CreateSluiceGate(Vector3.Zero);
            var siphon = AquiferDrainageEngine.CreateSiphonTrap(Vector3.Zero, 4.0f);

            // Warm up
            AquiferDrainageEngine.StepSluiceGateMechanics(ref gate, 1.0f, 0.5f);
            AquiferDrainageEngine.StepSiphonAirTrapEquilibrium(ref siphon, true, 4.0f);

            long startAlloc = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 1000; i++)
            {
                AquiferDrainageEngine.StepSluiceGateMechanics(ref gate, 1.0f, 0.5f);
                float q = AquiferDrainageEngine.ComputeOrificeDischargeFlowRate(gate, 5.0f, 1.0f);
                AquiferDrainageEngine.StepSiphonAirTrapEquilibrium(ref siphon, true, 4.0f);
            }

            long deltaAlloc = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
            Assert.Equal(0, deltaAlloc);
        }
    }
}
