using Chimera.Core.Physics;
using Xunit;

namespace Chimera.Tests;

public class ActiveRagdollParryTests
{
    [Fact]
    public void BeginParryGuard_DeflectsIncomingStrike_AndEnablesFinisher()
    {
        var arm = new ActiveRagdollLimbEngine();
        arm.SetHeldItem(new HeldItemPhysicsProfile(massKg: 2.2f, leverArmMeters: 0.55f, qualityFactor: 1.25f, sharpnessRatio: 1.5f, ItemQualityTier.Fine));

        Assert.True(arm.BeginParryGuard());
        Assert.True(arm.ParryWindowRemainingSec > 0.2f);

        bool parried = arm.EvaluateIncomingStrikeParry(16.0f, out float staggerSec, out _);
        Assert.True(parried);
        Assert.True(staggerSec >= 1.1f);
        Assert.True(arm.RiposteReady);

        Assert.True(arm.TriggerFinisherStrike(targetStaggered: false));
        Assert.False(arm.RiposteReady);
        Assert.Equal(ActiveSwingPhase.Accelerating, arm.Phase);
    }

    [Fact]
    public void EvaluateIncomingStrikeParry_WithoutGuard_FailsParry()
    {
        var arm = new ActiveRagdollLimbEngine();
        bool parried = arm.EvaluateIncomingStrikeParry(16.0f, out float staggerSec, out _);

        Assert.False(parried);
        Assert.Equal(0.0f, staggerSec);
        Assert.False(arm.RiposteReady);
    }
}
