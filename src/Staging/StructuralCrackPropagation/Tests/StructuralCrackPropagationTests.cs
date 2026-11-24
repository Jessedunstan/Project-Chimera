using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace Chimera.Staging.StructuralCrackPropagation.Tests;

public class StructuralCrackPropagationTests
{
    [Fact]
    public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
    {
        Assert.Equal(32, Marshal.SizeOf<CrackLatticeNode>());
        Assert.Equal(20, Marshal.SizeOf<CrackPropagationTelemetry>());
        Assert.Equal(32, Marshal.SizeOf<MacroFractureFaultDescriptor>());
    }

    [Fact]
    public void GriffithCriticalStress_EvaluatesAccuratelyForGranite()
    {
        float sigmaC = StructuralCrackPropagationEngine.CalculateGriffithCriticalStress(
            StructuralCrackPropagationEngine.GraniteYoungsModulusPascals,
            StructuralCrackPropagationEngine.GraniteSurfaceEnergyJoulesM2,
            StructuralCrackPropagationEngine.InitialFlawRadiusMeters);

        // For Granite, tensile strength is characteristically 3.0 to 4.0 MPa
        Assert.InRange(sigmaC, 2.5e6f, 5.0e6f);

        float rayleighSpeed = StructuralCrackPropagationEngine.CalculateRayleighCrackVelocity(
            StructuralCrackPropagationEngine.GraniteYoungsModulusPascals,
            StructuralCrackPropagationEngine.GraniteDensityKgM3);

        // Rayleigh wave limit in granite is characteristically ~1600 m/s
        Assert.InRange(rayleighSpeed, 1400.0f, 1800.0f);
    }

    [Fact]
    public void OverstressedNode_CleavesAndEmitsMicroSeismicBurstEnergy()
    {
        float sigmaC = StructuralCrackPropagationEngine.CalculateGriffithCriticalStress(
            StructuralCrackPropagationEngine.GraniteYoungsModulusPascals,
            StructuralCrackPropagationEngine.GraniteSurfaceEnergyJoulesM2,
            StructuralCrackPropagationEngine.InitialFlawRadiusMeters);

        var node = new CrackLatticeNode
        {
            VoxelPosition = new Vector3(10.0f, 20.0f, 30.0f),
            TensileStressPascals = sigmaC * 1.25f, // 25% over critical threshold
            NeighborBitmask = 0b00111111,         // 6 connected neighbors
            DamageAccumulation = 0.0f,
            CrackState = 0
        };

        StructuralCrackPropagationEngine.StepNodeFracture(
            ref node,
            sigmaC,
            1650.0f,
            dtSeconds: 1.0f / 60.0f,
            currentTick: 100,
            out bool cleaved);

        Assert.True(cleaved, "Overstressed node must cleave immediately");
        Assert.Equal(3, node.CrackState);
        Assert.Equal(0, node.NeighborBitmask); // Structural bonds severed
        Assert.True(node.AcousticBurstEnergyJoules > 0.0f, "Cleavage must release acoustic strain energy");
        Assert.Equal(100u, node.LastBurstTick);
    }

    [Fact]
    public void StressRedistribution_TriggersCascadeFractureAcrossBeam()
    {
        float sigmaC = StructuralCrackPropagationEngine.CalculateGriffithCriticalStress(
            StructuralCrackPropagationEngine.GraniteYoungsModulusPascals,
            StructuralCrackPropagationEngine.GraniteSurfaceEnergyJoulesM2,
            StructuralCrackPropagationEngine.InitialFlawRadiusMeters);

        Span<CrackLatticeNode> beam = stackalloc CrackLatticeNode[4];

        // Node 0 is overstressed; Node 1 is near threshold (90%); Node 2 is moderate (70%); Node 3 is low (40%)
        beam[0] = new CrackLatticeNode { VoxelPosition = new Vector3(0, 0, 0), TensileStressPascals = sigmaC * 1.15f };
        beam[1] = new CrackLatticeNode { VoxelPosition = new Vector3(1, 0, 0), TensileStressPascals = sigmaC * 0.90f };
        beam[2] = new CrackLatticeNode { VoxelPosition = new Vector3(2, 0, 0), TensileStressPascals = sigmaC * 0.70f };
        beam[3] = new CrackLatticeNode { VoxelPosition = new Vector3(3, 0, 0), TensileStressPascals = sigmaC * 0.40f };

        Span<MacroFractureFaultDescriptor> faults = stackalloc MacroFractureFaultDescriptor[2];

        // Tick 1: Node 0 cleaves, transferring 35% stress to Node 1 (0.90 + 0.40 > 1.0)
        StructuralCrackPropagationEngine.SimulateCrackLattice(
            beam,
            1.0f / 60.0f,
            currentTick: 1,
            faults,
            out int faultCount,
            out var telemetry);

        Assert.True(faultCount >= 1, "Cleavage must register macro fracture fault");
        Assert.True(telemetry.CleavedNodeCount >= 1);
        Assert.True(telemetry.TotalAcousticEnergyReleased > 0.0f);
        Assert.True(beam[1].TensileStressPascals > sigmaC * 0.90f, "Stress must redistribute to adjacent node");
    }

    [Fact]
    public void ZeroGcAlloc_Across1000TickCrackSimulation()
    {
        Span<CrackLatticeNode> beam = stackalloc CrackLatticeNode[8];
        for (int i = 0; i < 8; i++)
        {
            beam[i] = new CrackLatticeNode
            {
                VoxelPosition = new Vector3(i, 0, 0),
                TensileStressPascals = 1.5e6f,
                NeighborBitmask = 0b00111111
            };
        }

        Span<MacroFractureFaultDescriptor> faults = stackalloc MacroFractureFaultDescriptor[4];

        // Warmup
        for (int i = 0; i < 50; i++)
        {
            StructuralCrackPropagationEngine.SimulateCrackLattice(
                beam,
                1.0f / 60.0f,
                (uint)i,
                faults,
                out _,
                out _);
        }

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 1000; tick++)
        {
            StructuralCrackPropagationEngine.SimulateCrackLattice(
                beam,
                1.0f / 60.0f,
                (uint)(tick + 100),
                faults,
                out _,
                out _);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, allocAfter - allocBefore);
    }
}
