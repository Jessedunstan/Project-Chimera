using System;
using System.Numerics;
using Chimera.Core.Ecology.Appearance;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Ecology;

public sealed class CamouflageConcealmentTests
{
    private static readonly CamouflageConcealmentSettings Settings = CamouflageConcealmentSettings.FromBank(new ContinuousParameterBank());

    private static VoxelWorld TwoMaterialFloor()
    {
        // Granite floor for x < 8, limestone floor for x >= 8, both at y = 0
        var world = new VoxelWorld();
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 4; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(x < 8 ? MaterialId.RockGranite : MaterialId.RockLimestone));
            }
        }
        return world;
    }

    [Fact]
    public void Camouflage_FollowsTheRealVoxelMaterial_OnTwoFloors_AndConcealsOnlyWhenStill()
    {
        var world = TwoMaterialFloor();
        var camo = new VoxelChromaticCamouflageEngine();
        var onGranite = new Vector3(2.5f, 1.0f, 1.5f);
        var onLimestone = new Vector3(12.5f, 1.0f, 1.5f);
        Vector3 granite = VoxelColorPalette.GetBaseColor(MaterialId.RockGranite);
        Vector3 limestone = VoxelColorPalette.GetBaseColor(MaterialId.RockLimestone);
        Assert.True(Vector3.Distance(granite, limestone) > 0.05f, "The test needs two different material colours.");

        ulong tick = 0;
        for (; tick < 600; tick++) camo.StepCamouflage(tick, onGranite, Vector3.Zero, world);
        Assert.True(Vector3.Distance(camo.CurrentSkinTintRgb, granite) < 0.05f, $"Tint {camo.CurrentSkinTintRgb} must follow granite {granite}.");
        Assert.True(CamouflageConcealment.IsConcealed(camo.CamouflageStealthFactor, Vector3.Zero, grounded: true, in Settings));

        // The lizard walks to the limestone floor: movement breaks the camouflage
        var walk = new Vector3(2.0f, 0.0f, 0.0f);
        for (int i = 0; i < 60; i++, tick++) camo.StepCamouflage(tick, onLimestone, walk, world);
        Assert.False(CamouflageConcealment.IsConcealed(camo.CamouflageStealthFactor, walk, grounded: true, in Settings));
        Assert.True(camo.CamouflageStealthFactor < Settings.ConcealThreshold, $"Stealth {camo.CamouflageStealthFactor} must fall while the lizard moves.");

        for (int i = 0; i < 600; i++, tick++) camo.StepCamouflage(tick, onLimestone, Vector3.Zero, world);
        Assert.True(Vector3.Distance(camo.CurrentSkinTintRgb, limestone) < 0.05f, $"Tint {camo.CurrentSkinTintRgb} must follow limestone {limestone}.");
        Assert.True(CamouflageConcealment.IsConcealed(camo.CamouflageStealthFactor, Vector3.Zero, grounded: true, in Settings));
    }

    [Fact]
    public void IsConcealed_NeedsStealthAboveTheThreshold_AndAGroundedStillBody()
    {
        var settings = new CamouflageConcealmentSettings(concealThreshold: 0.6f, stillSpeedMs: 0.1f);

        Assert.True(CamouflageConcealment.IsConcealed(0.9f, Vector3.Zero, grounded: true, in settings));
        Assert.False(CamouflageConcealment.IsConcealed(0.5f, Vector3.Zero, grounded: true, in settings));
        Assert.False(CamouflageConcealment.IsConcealed(0.9f, new Vector3(0.5f, 0.0f, 0.0f), grounded: true, in settings));
        // A body that falls, jumps or swims straight up is not grounded: it is not concealed
        Assert.False(CamouflageConcealment.IsConcealed(0.9f, new Vector3(0.0f, -3.0f, 0.0f), grounded: false, in settings));
        Assert.False(CamouflageConcealment.IsConcealed(0.9f, Vector3.Zero, grounded: false, in settings));
    }

    [Fact]
    public void CamouflageStepAndConcealment_DoNotAllocate()
    {
        var world = TwoMaterialFloor();
        var camo = new VoxelChromaticCamouflageEngine();
        var position = new Vector3(2.5f, 1.0f, 1.5f);
        bool concealed = false;

        for (ulong t = 0; t < 120; t++)
        {
            camo.StepCamouflage(t, position, Vector3.Zero, world);
            concealed ^= CamouflageConcealment.IsConcealed(camo.CamouflageStealthFactor, Vector3.Zero, grounded: true, in Settings);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 120; t < 1320; t++)
        {
            camo.StepCamouflage(t, position, Vector3.Zero, world);
            concealed ^= CamouflageConcealment.IsConcealed(camo.CamouflageStealthFactor, Vector3.Zero, grounded: true, in Settings);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
        GC.KeepAlive(concealed);
    }
}
