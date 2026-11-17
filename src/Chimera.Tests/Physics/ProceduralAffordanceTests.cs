using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Affordance;
using Xunit;

namespace Chimera.Tests.Physics;

public class ProceduralAffordanceTests
{
    [Fact]
    public void PhysicalAffordanceTarget_MustBeUnmanagedAndExactStructSize80()
    {
        Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<PhysicalAffordanceTarget>() == false,
            "PhysicalAffordanceTarget must be an unmanaged struct for zero-allocation DoD compliance.");
        Assert.Equal(80, Marshal.SizeOf<PhysicalAffordanceTarget>());
    }

    [Fact]
    public void MechanicalAdvantage_OppositeHingeYieldsMaximumAdvantage()
    {
        var hinge = new Vector3(10f, 0f, 10f);
        var target = new PhysicalAffordanceTarget(
            targetId: 1,
            category: AffordanceCategory.HingedBarrier,
            material: MaterialId.WoodOak,
            hingeAnchor: hinge,
            hingeAxis: Vector3.UnitY,
            leverageArmLength: 1.0f);

        // Contact point near hinge (0.1m)
        var nearPoint = hinge + new Vector3(0.1f, 1.0f, 0f);
        float maNear = target.CalculateMechanicalAdvantage(nearPoint);

        // Contact point at handle edge opposite hinge (1.0m)
        var farPoint = hinge + new Vector3(1.0f, 1.0f, 0f);
        float maFar = target.CalculateMechanicalAdvantage(farPoint);

        Assert.True(maNear <= 0.15f, $"Near contact should have low mechanical advantage, got {maNear}");
        Assert.True(maFar >= 0.95f, $"Far contact opposite hinge should have maximum mechanical advantage, got {maFar}");
        Assert.True(maFar > maNear * 6.0f, "Grabbing opposite hinge must provide at least 6x mechanical advantage over near hinge.");
    }

    [Fact]
    public void StatureAdjustedReach_ElfReachesHigherThanDwarfAndChild()
    {
        float elfHeight = 2.10f;
        float humanHeight = 1.80f;
        float dwarfHeight = 1.25f;
        float childHeight = 0.85f;

        float elfGrip = ProceduralAffordanceEngine.ComputeStatureAdjustedContactHeight(elfHeight, 0.0f, 2.2f);
        float humanGrip = ProceduralAffordanceEngine.ComputeStatureAdjustedContactHeight(humanHeight, 0.0f, 2.2f);
        float dwarfGrip = ProceduralAffordanceEngine.ComputeStatureAdjustedContactHeight(dwarfHeight, 0.0f, 2.2f);
        float childGrip = ProceduralAffordanceEngine.ComputeStatureAdjustedContactHeight(childHeight, 0.0f, 2.2f);

        Assert.True(elfGrip > humanGrip, $"Elf grip ({elfGrip:F2}m) should be higher than human ({humanGrip:F2}m)");
        Assert.True(humanGrip > dwarfGrip, $"Human grip ({humanGrip:F2}m) should be higher than dwarf ({dwarfGrip:F2}m)");
        Assert.True(dwarfGrip > childGrip, $"Dwarf grip ({dwarfGrip:F2}m) should be higher than child ({childGrip:F2}m)");

        Assert.InRange(elfGrip, 1.15f, 1.45f);
        Assert.InRange(dwarfGrip, 0.65f, 0.85f);
        Assert.InRange(childGrip, 0.40f, 0.60f);
    }

    [Fact]
    public void DoorLatch_RequiresThresholdTorqueToBreak_ThenSwingsSmoothly()
    {
        var target = new PhysicalAffordanceTarget(
            targetId: 2,
            category: AffordanceCategory.HingedBarrier,
            material: MaterialId.WoodOak,
            hingeAnchor: new Vector3(0f, 0f, 0f),
            hingeAxis: Vector3.UnitY,
            leverageArmLength: 1.0f,
            minAngleRad: 0.0f,
            maxAngleRad: MathF.PI / 2.0f,
            doorMassKg: 30.0f,
            frictionTorque: 2.0f,
            latchBreakTorque: 15.0f);

        Assert.True(target.IsLatched, "Door should initialize latched.");

        // Apply weak tangential force (5 N at 1m = 5 N*m torque < 15 N*m latch threshold)
        Vector3 weakForce = new Vector3(-5.0f, 0f, 0f);
        bool weakResult = ProceduralAffordanceEngine.StepInteractionTick(ref target, weakForce);

        Assert.False(weakResult);
        Assert.True(target.IsLatched, "Weak force must not break latch.");
        Assert.Equal(0.0f, target.CurrentAngleRad);

        // Apply strong tangential push (-25 N along X at -1m Z = +25 N*m torque > 15 N*m latch threshold)
        Vector3 strongForce = new Vector3(-25.0f, 0f, 0f);
        bool strongResult = ProceduralAffordanceEngine.StepInteractionTick(ref target, strongForce);

        Assert.True(strongResult);
        Assert.False(target.IsLatched, "Strong force must break latch.");
        Assert.True(target.CurrentAngleRad > 0.0f, "Door should begin swinging once unlatched.");
    }

    [Fact]
    public void ZeroAllocation_TickLoop_MustAllocate0BytesGC()
    {
        var target = new PhysicalAffordanceTarget(
            targetId: 3,
            category: AffordanceCategory.HingedBarrier,
            material: MaterialId.RockGranite,
            hingeAnchor: new Vector3(5f, 0f, 5f),
            hingeAxis: Vector3.UnitY,
            leverageArmLength: 1.2f,
            latchBreakTorque: 0.0f);

        Vector3 pushForce = new Vector3(0f, 0f, 15.0f);

        // Warm up JIT
        for (int i = 0; i < 10; i++)
        {
            ProceduralAffordanceEngine.StepInteractionTick(ref target, pushForce);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 1000; tick++)
        {
            ProceduralAffordanceEngine.StepInteractionTick(ref target, pushForce);
            var reach = ProceduralAffordanceEngine.SolveReachKinematics(target, new Vector3(4.8f, 0f, 5.8f), 1.75f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, afterAlloc - beforeAlloc);
    }
}
