using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class MalachorMagneticBuoyancyTests
{
    [Fact]
    public void MalachorV_IsRegisteredInMaterialRegistryAndPalette_AsPaleWhiteMagneticRock()
    {
        var props = MaterialRegistry.GetProperties(MaterialId.ShatteredSpireStone);
        Assert.Equal(MaterialCategory.MetamorphicRock, MaterialRegistry.GetCategory(MaterialId.ShatteredSpireStone));
        Assert.True(props.SolidDensity > 1500f);
        Assert.True(props.ShearYield > 10000f);

        Vector4 col = VoxelColorPalette.GetVoxelVertexColor(MaterialId.ShatteredSpireStone, 293, 0, 0, true);
        Assert.True(col.X > 0.85f && col.Y > 0.85f && col.Z > 0.85f, $"Malachor V must be pale white rock, got {col}.");
        Assert.Equal(32, Marshal.SizeOf<ShatteredSpireBuoyancyState>());
    }

    [Fact]
    public void PlanetaryMagneticField_TapersRapidlyAboveCriticalAltitude()
    {
        float low = ShatteredSpireBuoyancyEngine.EvaluateMagneticFieldStrength01(60f);
        float mid = ShatteredSpireBuoyancyEngine.EvaluateMagneticFieldStrength01(160f);
        float high = ShatteredSpireBuoyancyEngine.EvaluateMagneticFieldStrength01(200f);
        float ceiling = ShatteredSpireBuoyancyEngine.EvaluateMagneticFieldStrength01(220f);

        Assert.Equal(1.0f, low, precision: 4);
        Assert.True(mid < low && mid > high, $"Magnetic field must taper monotonically above critical altitude ({mid:F3}).");
        Assert.True(high < 0.10f);
        Assert.Equal(0.0f, ceiling, precision: 4);
    }

    [Fact]
    public void FloatingIslandEquilibrium_HeavyOverburdenSitsLowerThanPureMalachorCore()
    {
        // Island A: 30% Malachor V, 70% dirt/rock overburden
        float eqHeavyOverburden = ShatteredSpireBuoyancyEngine.EvaluateEquilibriumAltitudeMeters(30_000f, 100_000f);
        // Island B: 85% Malachor V, light overburden
        float eqLightOverburden = ShatteredSpireBuoyancyEngine.EvaluateEquilibriumAltitudeMeters(85_000f, 100_000f);

        Assert.True(eqHeavyOverburden > ShatteredSpireBuoyancyEngine.CriticalTaperAltitudeM);
        Assert.True(eqLightOverburden > eqHeavyOverburden + 15.0f,
            $"Low-overburden Malachor V island ({eqLightOverburden:F1}m) must float higher than heavy-overburden island ({eqHeavyOverburden:F1}m).");
    }

    [Fact]
    public void CarriedMalachorV_ReducesWeight_FloatsOrShootsUpwardToEquilibrium_InAabbVoxelCollider()
    {
        var world = new VoxelWorld();
        // Flat floor at y = 50
        for (int z = 0; z < 8; z++)
            for (int x = 0; x < 8; x++)
                world.SetVoxel(x, 50, z, Voxel.CreateSolid(MaterialId.RockGranite));

        // 1. Small amount (5 kg on 75 kg hero): reduces effective weight, still grounded
        var lightState = ShatteredSpireBuoyancyEngine.EvaluateCarriedBuoyancy(75f, 5f, 51f);
        Assert.True(lightState.EffectiveGravityScale > 0.30f && lightState.EffectiveGravityScale < 0.80f,
            $"Small Malachor V shard must reduce effective gravity (got {lightState.EffectiveGravityScale:F3}).");

        // 2. Large amount (25 kg on 75 kg hero): shoots hero upward from y=51 until stabilizing near EquilibriumAltitudeM!
        var body = new KinematicBodyState(new Vector3(4f, 51.0f, 4f), new Vector3(0.29f, 0.775f, 0.29f));
        var input = new KinematicInput(Vector2.Zero, jump: false);

        for (int t = 0; t < 1800; t++)
        {
            AabbVoxelCollider.Step(world, ref body, in input, stratigraphy: null, carriedMalachorMassKg: 25f, bodyDryMassKg: 75f);
        }

        float expectedEq = ShatteredSpireBuoyancyEngine.EvaluateEquilibriumAltitudeMeters(25f, 100f);
        Assert.True(expectedEq > 140f);
        Assert.True(MathF.Abs(body.Position.Y - expectedEq) < 5.0f,
            $"Hero carrying 25 kg Malachor V must shoot upward and stabilize near {expectedEq:F1}m (got {body.Position.Y:F1}m).");
    }

    [Fact]
    public void MalachorBuoyancy_600TicksInAabbCollider_ZeroSteadyStateGcAllocations()
    {
        var world = new VoxelWorld();
        var body = new KinematicBodyState(new Vector3(4f, 120f, 4f), new Vector3(0.29f, 0.775f, 0.29f));
        var input = new KinematicInput(Vector2.Zero, jump: false);

        for (int t = 0; t < 30; t++)
            AabbVoxelCollider.Step(world, ref body, in input, null, 20f, 75f);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 600; t++)
            AabbVoxelCollider.Step(world, ref body, in input, null, 20f, 75f);
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
    }
}
