using System;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfTwistingBiteAndVectorSdfTests
{
    [Fact]
    public void EvaluateBiteTorque_HighForceAndTorque_FracturesBoneAndSevers()
    {
        var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(1, 0);
        var weak = DfTwistingBiteEvaluator.EvaluateBiteTorque(ref limb, biteForceNewtons: 50f, twistTorqueNm: 1f);
        Assert.False(weak.SeveredLimb);
        Assert.False(weak.BoneFractured);

        var lethal = DfTwistingBiteEvaluator.EvaluateBiteTorque(ref limb, biteForceNewtons: 50000f, twistTorqueNm: 3500f);
        Assert.True(lethal.BoneFractured);
        Assert.True(lethal.SeveredLimb);
        Assert.True(limb.IsAmputated);
        Assert.True(lethal.BleedRateAddedMlPerTick > 0f);
    }

    [Fact]
    public void VectorAnatomySdf_FlexAndCutIncision_AreAccurateAndZeroAlloc()
    {
        var muscle = MuscleTendonSdf.Create(Vector3.Zero, new Vector3(0f, 0.30f, 0f), 0.03f, 80f);
        VectorAnatomySdfEngine.EvaluateMuscleFlexAndStretch(in muscle, new Vector3(0f, 0.15f, 0f), 0.0f, out float restScale, out _);
        VectorAnatomySdfEngine.EvaluateMuscleFlexAndStretch(in muscle, new Vector3(0f, 0.15f, 0f), 1.0f, out float flexScale, out _);
        Assert.True(flexScale > restScale);

        var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(1, 0);
        var shallowCut = new DynamicCutSdf { Start = Vector3.Zero, End = new Vector3(0.05f, 0f, 0f), DepthMm = 1.0f, WidthMm = 4.0f };
        var deepCut = new DynamicCutSdf { Start = Vector3.Zero, End = new Vector3(0.05f, 0f, 0f), DepthMm = limb.TotalThicknessMm, WidthMm = 4.0f };

        VectorAnatomySdfEngine.EvaluateDynamicCutIncision(in shallowCut, new Vector3(0.025f, 0f, 0f), in limb, out _, out var shallowTissue);
        VectorAnatomySdfEngine.EvaluateDynamicCutIncision(in deepCut, new Vector3(0.025f, 0f, 0f), in limb, out float ratio, out var deepTissue);

        Assert.Equal(DfTissueType.Skin, shallowTissue);
        Assert.Equal(1.0f, ratio);
        Assert.NotEqual(DfTissueType.Skin, deepTissue);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
        {
            VectorAnatomySdfEngine.EvaluateMuscleFlexAndStretch(in muscle, new Vector3(0f, 0.15f, 0f), 0.5f, out _, out _);
            VectorAnatomySdfEngine.EvaluateDynamicCutIncision(in deepCut, new Vector3(0.025f, 0f, 0f), in limb, out _, out _);
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }
}
