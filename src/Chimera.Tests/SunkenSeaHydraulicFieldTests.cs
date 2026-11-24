using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Hydrology;
using Xunit;

namespace Chimera.Tests;

public class SunkenSeaHydraulicFieldTests
{
    [Fact]
    public void SunkenSeaHydraulicField_StructIsUnmanagedAndBlittable()
    {
        // Enforces Law I (Pure C#, zero heap references, 0-byte GC alloc)
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<SunkenSeaHydraulicField>(),
            "SunkenSeaHydraulicField must be an unmanaged struct with zero managed references!");
    }

    [Fact]
    public void SunkenSeaHydraulicField_ZeroHeapAlloc_Across1000Ticks()
    {
        var field = SunkenSeaHydraulicField.CreateDefault();
        var samplePos = new Vector3(-240, 45, 475);
        var bodyVel = new Vector3(0.5f, 0, 0);

        // Warm up JIT
        field.SampleCurrentVelocity(samplePos);
        field.ComputeHydrodynamicDrag(samplePos, bodyVel);
        field.StepSimulation(0.016f, out _, out _);

        long memBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            var current = field.SampleCurrentVelocity(samplePos);
            var drag = field.ComputeHydrodynamicDrag(samplePos, bodyVel);
            field.StepSimulation(0.016f, out _, out _);
        }

        long memAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, memAfter - memBefore);
    }

    [Fact]
    public void SampleCurrentVelocity_EvaluatesCyclonicSwirl_AndThermalUpwelling()
    {
        var field = SunkenSeaHydraulicField.CreateDefault(centerX: 0, centerZ: 0, lakeFloorY: 30, lakeSurfaceY: 60, radius: 50.0f);

        // Outside lake vertically -> zero velocity
        var aboveSurface = field.SampleCurrentVelocity(new Vector3(0, 65, 0));
        Assert.Equal(Vector3.Zero, aboveSurface);

        // Inside lake, offset along X axis -> cyclonic swirl must push along Z axis
        var eastOfCenter = field.SampleCurrentVelocity(new Vector3(20, 45, 0));
        Assert.True(eastOfCenter.Z > 0.05f, $"Cyclonic current at (+20, 0) should have positive Z swirl, got {eastOfCenter.Z}");

        // Directly above thermal vent -> vertical upwelling (positive Y)
        var atThermalVent = field.SampleCurrentVelocity(new Vector3(field.ThermalVentX, 35, field.ThermalVentZ));
        Assert.True(atThermalVent.Y > 0.10f, $"Thermal vent plume should have upward velocity, got {atThermalVent.Y}");
    }

    [Fact]
    public void ComputeHydrodynamicDrag_AppliesResistiveForce_AgainstCurrent()
    {
        var field = SunkenSeaHydraulicField.CreateDefault(centerX: 0, centerZ: 0, lakeFloorY: 30, lakeSurfaceY: 60, radius: 50.0f);
        var pos = new Vector3(20, 45, 0);
        var current = field.SampleCurrentVelocity(pos);

        // Body moving against current should experience strong resisting drag force in direction of current
        var swimmingAgainst = new Vector3(0, 0, -2.0f);
        var drag = field.ComputeHydrodynamicDrag(pos, swimmingAgainst);

        Assert.True(drag.Length() > 50.0f, $"Hydrodynamic drag against 2m/s flow should exceed 50 N, got {drag.Length()} N");
        Assert.True(drag.Z > 0, "Drag from swimming against +Z current must act in +Z direction");
    }

    [Fact]
    public void StepSimulation_AccumulatesFloorSilt_OverTime()
    {
        var field = SunkenSeaHydraulicField.CreateDefault();
        float initialFloorSilt = field.AccumulatedFloorSiltKg;

        // Step simulation for 60 seconds (60 ticks at 1.0s)
        for (int i = 0; i < 60; i++)
        {
            field.StepSimulation(1.0f, out float dep, out float err);
            Assert.True(dep > 0, "Silt should progressively precipitate onto lake floor");
        }

        Assert.True(field.AccumulatedFloorSiltKg > initialFloorSilt,
            $"Lake floor silt should increase from {initialFloorSilt}kg, got {field.AccumulatedFloorSiltKg}kg");
    }
}
