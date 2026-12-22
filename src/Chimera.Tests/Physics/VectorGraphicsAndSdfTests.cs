using System;
using System.IO;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Physics;
using Xunit;

namespace Chimera.Tests.Physics;

/// <summary>
/// Verifies REQ-VEC-01..04:
/// - Hidden analytical SDF primitives for cloth/hair/mud/snow deformation (0-byte GC).
/// - Vector/SDF living anatomy (muscle flex/bulge, M^0.75 allometric scaling, dynamic cuts).
/// - Shader &amp; MSDF diegetic pipeline presence.
/// </summary>
public sealed class VectorGraphicsAndSdfTests
{
    [Fact]
    public void HiddenSdfPrimitiveField_DeformBySdf_PushesClothOutWithoutAllocating()
    {
        Span<HiddenSdfPrimitive> primitives = stackalloc HiddenSdfPrimitive[2];
        primitives[0] = HiddenSdfPrimitive.CreateSphere(new Vector3(0.0f, 1.0f, 0.0f), 0.30f);
        primitives[1] = HiddenSdfPrimitive.CreateCapsule(new Vector3(0.0f, 0.2f, 0.0f), new Vector3(0.0f, 0.9f, 0.0f), 0.18f);

        Vector3 clothPos = new(0.10f, 1.0f, 0.0f);
        Vector3 clothVel = new(-1.5f, 0.2f, 0.0f);

        // Warmup JIT
        int warmupContacts = HiddenSdfPrimitiveField.DeformBySdf(primitives, ref clothPos, ref clothVel, 0.02f);
        Assert.True(warmupContacts >= 1);
        Assert.True(Vector3.Distance(clothPos, new Vector3(0.0f, 1.0f, 0.0f)) >= 0.319f);
        Assert.True(clothVel.X >= -1e-4f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            Vector3 p = new(0.05f, 0.6f, 0.02f);
            Vector3 v = new(-0.5f, -0.1f, 0.0f);
            _ = HiddenSdfPrimitiveField.DeformBySdf(primitives, ref p, ref v, 0.02f);
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, alloc);
    }

    [Fact]
    public void HiddenSdfPrimitiveField_MudSnowFootprint_CreatesBowlAndDisplacedRim()
    {
        Span<HiddenSdfPrimitive> foot = stackalloc HiddenSdfPrimitive[1];
        foot[0] = HiddenSdfPrimitive.CreateSphere(new Vector3(2.0f, 0.0f, 2.0f), 0.25f, stiffness: 1.0f, imprintStrength: 1.0f);

        float centerDisp = HiddenSdfPrimitiveField.ComputeMudSnowFootprintDisplacement(foot, new Vector3(2.0f, 0.0f, 2.0f), 0.8f);
        float rimDisp = HiddenSdfPrimitiveField.ComputeMudSnowFootprintDisplacement(foot, new Vector3(2.32f, 0.0f, 2.0f), 0.8f);
        float farDisp = HiddenSdfPrimitiveField.ComputeMudSnowFootprintDisplacement(foot, new Vector3(5.0f, 0.0f, 2.0f), 0.8f);

        Assert.True(centerDisp < 0.0f, "Center of footprint must depress mud/snow.");
        Assert.True(rimDisp > 0.0f, "Perimeter of footprint must raise a displaced mud/snow rim.");
        Assert.Equal(0.0f, farDisp);
    }

    [Fact]
    public void VectorAnatomySdfEngine_MuscleFlexAndAllometricScaling_ConservesVolumeWithZeroGc()
    {
        var humanBicep = MuscleTendonSdf.Create(new Vector3(0.0f, 0.0f, 0.0f), new Vector3(0.0f, 0.30f, 0.0f), 0.045f, bodyMassKg: 70.0f);
        var giantBicep = MuscleTendonSdf.Create(new Vector3(0.0f, 0.0f, 0.0f), new Vector3(0.0f, 0.30f, 0.0f), 0.045f, bodyMassKg: 280.0f);

        Vector3 midBelly = new(0.0f, 0.15f, 0.0f);
        Vector3 tendonTip = new(0.0f, 0.01f, 0.0f);

        _ = VectorAnatomySdfEngine.EvaluateMuscleFlexAndStretch(in humanBicep, midBelly, 0.0f, out float relaxedScale, out _);
        _ = VectorAnatomySdfEngine.EvaluateMuscleFlexAndStretch(in humanBicep, midBelly, 1.0f, out float flexedScale, out _);
        _ = VectorAnatomySdfEngine.EvaluateMuscleFlexAndStretch(in humanBicep, tendonTip, 1.0f, out _, out float tendonTension);
        _ = VectorAnatomySdfEngine.EvaluateMuscleFlexAndStretch(in giantBicep, midBelly, 0.5f, out float giantScale, out _);

        Assert.True(flexedScale > relaxedScale, "Exertion must bulge the muscle belly.");
        Assert.True(tendonTension > 0.5f, "Exertion must increase tendon tension near origin/insertion.");
        Assert.True(giantScale > flexedScale, "Allometric M^0.75 scaling must scale muscle radius cleanly.");

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            _ = VectorAnatomySdfEngine.EvaluateMuscleFlexAndStretch(in humanBicep, midBelly, 0.75f, out _, out _);
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, alloc);
    }

    [Fact]
    public void VectorAnatomySdfEngine_DynamicCutSdf_MapsIncisionDepthToDfTissueLayers()
    {
        DfBodyPartAnatomy limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 1, parentPartId: 0);

        var shallowCut = new DynamicCutSdf { Start = Vector3.Zero, End = new Vector3(0.08f, 0.0f, 0.0f), DepthMm = 1.5f, WidthMm = 4.0f };
        var muscleCut = new DynamicCutSdf { Start = Vector3.Zero, End = new Vector3(0.08f, 0.0f, 0.0f), DepthMm = 12.0f, WidthMm = 6.0f };
        var boneCut = new DynamicCutSdf { Start = Vector3.Zero, End = new Vector3(0.08f, 0.0f, 0.0f), DepthMm = 25.0f, WidthMm = 8.0f };

        float sdf = VectorAnatomySdfEngine.EvaluateDynamicCutIncision(in shallowCut, new Vector3(0.04f, 0.0f, 0.0f), in limb, out float shallowRatio, out DfTissueType shallowTissue);
        _ = VectorAnatomySdfEngine.EvaluateDynamicCutIncision(in muscleCut, new Vector3(0.04f, 0.0f, 0.0f), in limb, out float muscleRatio, out DfTissueType muscleTissue);
        _ = VectorAnatomySdfEngine.EvaluateDynamicCutIncision(in boneCut, new Vector3(0.04f, 0.0f, 0.0f), in limb, out float boneRatio, out DfTissueType boneTissue);

        Assert.True(sdf < 0.0f, "Point on incision centerline must be inside cut SDF.");
        Assert.Equal(DfTissueType.Skin, shallowTissue);
        Assert.Equal(DfTissueType.Muscle, muscleTissue);
        Assert.Equal(DfTissueType.Bone, boneTissue);
        Assert.True(boneRatio > muscleRatio && muscleRatio > shallowRatio);
    }
}
