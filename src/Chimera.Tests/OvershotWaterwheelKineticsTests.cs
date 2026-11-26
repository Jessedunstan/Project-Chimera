// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: OvershotWaterwheelKineticsTests.cs
// Purpose: Unit tests and 0-byte steady-state GC allocation verification for
//          OvershotWaterwheelKineticsEngine and DfMechanicalPowerGrid coupling.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Mechanisms;
using Xunit;

namespace Chimera.Tests;

public class OvershotWaterwheelKineticsTests
{
    [Fact]
    public void OvershotWaterwheelStructs_MustBeUnmanagedAndPack4Compliant()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<OvershotWaterwheelState>());
        Assert.Equal(64, Marshal.SizeOf<OvershotWaterwheelState>());
    }

    [Fact]
    public void Waterwheel_ZeroInflow_StallsUnderBearingFriction()
    {
        var wheel = OvershotWaterwheelKineticsEngine.CreateDefault(new Vector3(-7, 10, 4));
        wheel.AngularVelocityRadS = 2.0f;

        // Step for 10 seconds (600 ticks) with zero inflow to allow 135 kg*m^2 inertia flywheel to coast to a complete stop
        for (int i = 0; i < 600; i++)
        {
            OvershotWaterwheelKineticsEngine.StepWaterwheelKinetics(ref wheel, inflowRateM3S: 0.0f, impactVelocityMps: 0.0f);
        }

        Assert.Equal(0.0f, wheel.AngularVelocityRadS);
        Assert.Equal(0.0f, wheel.MechanicalPowerWatts);
        Assert.Equal(0, wheel.DfMechanicalPowerUnits);
        Assert.Equal(0, wheel.IsOperational);
    }

    [Fact]
    public void Waterwheel_FlumeInflow_GeneratesHydrodynamicTorqueAndDrivesPowerGrid()
    {
        var wheel = OvershotWaterwheelKineticsEngine.CreateDefault(new Vector3(-7, 10, 4));

        // Step for 3 seconds (180 ticks) with active flume outflow
        for (int i = 0; i < 180; i++)
        {
            OvershotWaterwheelKineticsEngine.StepWaterwheelKinetics(
                ref wheel,
                inflowRateM3S: 1.5f,
                impactVelocityMps: 5.5f,
                loadTorqueNm: 20.0f);
        }

        Assert.True(wheel.AngularVelocityRadS > 1.0f, $"Wheel must spin under flume flow, was {wheel.AngularVelocityRadS} rad/s.");
        Assert.True(wheel.HydrodynamicTorqueNm > 50.0f, $"Hydrodynamic torque must be substantial, was {wheel.HydrodynamicTorqueNm} N*m.");
        Assert.True(wheel.MechanicalPowerWatts > 100.0f, $"Mechanical power must exceed 100W, was {wheel.MechanicalPowerWatts} W.");
        Assert.True(wheel.DfMechanicalPowerUnits >= 50, $"DF power units must be >= 50, was {wheel.DfMechanicalPowerUnits}.");
        Assert.Equal(1, wheel.IsOperational);
    }

    [Fact]
    public void Waterwheel_TorricelliFlumeCoupling_EndToEndKinetics()
    {
        var flume = TorricelliSluiceFlumeEngine.CreateDefault(new Vector3(-5, 10, 4));
        var wheel = OvershotWaterwheelKineticsEngine.CreateDefault(new Vector3(-7, 10, 4));
        Span<FlumeChuteSegmentState> segments = stackalloc FlumeChuteSegmentState[3];

        // 1. Open Sluice Gate: Water rushes down flume chute
        flume.ApertureFraction = 1.0f;
        flume.ReservoirHeadMeters = 3.0f;

        for (int i = 0; i < 120; i++)
        {
            TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref flume, segments, 1.0f / 60.0f);
            OvershotWaterwheelKineticsEngine.StepWaterwheelKinetics(
                ref wheel,
                segments[1].VolumetricFlowM3S,
                segments[1].FlowVelocityMetersPerSecond,
                loadTorqueNm: 15.0f);
        }

        Assert.True(wheel.AngularVelocityRadS > 0.8f, "Waterwheel must spin up when sluice flume is open.");
        Assert.True(wheel.DfMechanicalPowerUnits > 30, "Power grid generation must be active.");
        Assert.Equal(1, wheel.IsOperational);

        // 2. Close Sluice Gate: Flume drains, waterwheel stalls
        flume.ApertureFraction = 0.0f;

        for (int i = 0; i < 600; i++)
        {
            TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref flume, segments, 1.0f / 60.0f);
            OvershotWaterwheelKineticsEngine.StepWaterwheelKinetics(
                ref wheel,
                segments[1].VolumetricFlowM3S,
                segments[1].FlowVelocityMetersPerSecond,
                loadTorqueNm: 15.0f);
        }

        Assert.True(wheel.AngularVelocityRadS < 0.05f, "Waterwheel must spin down and halt when flume is drained.");
        Assert.Equal(0, wheel.DfMechanicalPowerUnits);
        Assert.Equal(0, wheel.IsOperational);
    }

    [Fact]
    public void OvershotWaterwheel_ZeroSteadyStateHeapAllocation_Across1000Ticks()
    {
        var wheel = OvershotWaterwheelKineticsEngine.CreateDefault(new Vector3(-7, 10, 4));

        // Warmup
        for (int i = 0; i < 50; i++)
        {
            OvershotWaterwheelKineticsEngine.StepWaterwheelKinetics(ref wheel, 1.2f, 4.8f, 15.0f);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 1000; tick++)
        {
            OvershotWaterwheelKineticsEngine.StepWaterwheelKinetics(ref wheel, 1.2f, 4.8f, 15.0f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, afterAlloc - beforeAlloc);
    }
}
