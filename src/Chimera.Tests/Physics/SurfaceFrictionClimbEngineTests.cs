using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Traversal;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public class SurfaceFrictionClimbEngineTests
{
    private static readonly ClimbSettings Settings = ClimbSettings.Default;
    private static readonly Vector3 HeroHalfExtents = new(0.3f, 0.9f, 0.3f);

    private static readonly Voxel DryGranite = Voxel.CreateSolid(MaterialId.RockGranite);
    private static readonly Voxel WetGranite = Voxel.CreateSolid(MaterialId.RockGranite, sliders: new VoxelSliderVector(255, 0, 0, 0));

    private static float Ratio(in Voxel wall, float massKg, Vector3 normal)
    {
        float mu = SurfaceFrictionClimbEngine.EvaluateFrictionCoefficient(wall.Material, SurfaceFrictionClimbEngine.EvaluateSurfaceWetness(in wall, Voxel.Air));
        return SurfaceFrictionClimbEngine.EvaluateGripRatio(mu, Settings.GripNormalForceN, massKg, normal);
    }

    /// <summary>A granite wall at x = 1 from y = 0 to y = 999, and a floor at y = 0.</summary>
    private static TraversalTestVolume TallWall(Voxel wall) =>
        new((x, y, z) => (x == 1 && y >= 0 && y < 1000) || y < 0 ? wall : Voxel.Air);

    private static KinematicBodyState BodyAtWall(float y) => new(new Vector3(1f - HeroHalfExtents.X - 0.01f, y, 0.5f), HeroHalfExtents);

    [Fact]
    public void DryGranite_Holds70Kg_WetGranite_DoesNot()
    {
        Assert.True(Ratio(DryGranite, 70f, -Vector3.UnitX) >= 1f);
        Assert.True(Ratio(WetGranite, 70f, -Vector3.UnitX) < Settings.FallGripRatio);
    }

    [Fact]
    public void HeavyPack_FlipsAMarginalHold_ToASlip()
    {
        float bare = Ratio(DryGranite, 70f, -Vector3.UnitX);
        float packed = Ratio(DryGranite, 70f + 40f, -Vector3.UnitX);
        Assert.True(bare >= 1f);
        Assert.True(packed < 1f && packed >= Settings.FallGripRatio, $"ratio with pack {packed}");

        var world = TallWall(DryGranite);
        var climber = ClimberState.Fresh;
        climber.IsClimbing = true;
        var body = BodyAtWall(20f);
        var outcome = SurfaceFrictionClimbEngine.StepClimb(ref climber, ref body, world, 110f, 0f, in Settings);
        Assert.Equal(ClimbOutcome.Slipping, outcome);
        for (int i = 0; i < 59; i++) SurfaceFrictionClimbEngine.StepClimb(ref climber, ref body, world, 110f, 0f, in Settings);
        Assert.True(body.Position.Y < 20f, "the climber slides down");
        Assert.True(body.Position.Y > 20f - 0.5f * 9.81f, "the slide is slower than a free fall");
    }

    [Fact]
    public void ClimbSpeed_FallsAsTheGripMarginFalls()
    {
        float Climbed(float massKg)
        {
            var world = TallWall(DryGranite);
            var climber = ClimberState.Fresh;
            climber.IsClimbing = true;
            var body = BodyAtWall(10f);
            for (int i = 0; i < 120; i++) SurfaceFrictionClimbEngine.StepClimb(ref climber, ref body, world, massKg, 1f, in Settings);
            return body.Position.Y - 10f;
        }

        float light = Climbed(55f), medium = Climbed(70f), heavy = Climbed(85f);
        Assert.True(light > medium && medium > heavy && heavy > 0f, $"{light} {medium} {heavy}");
    }

    [Fact]
    public void Stamina_RunsOutOnALongClimb_ThenALedgeRestoresIt()
    {
        var world = TallWall(DryGranite);
        var climber = ClimberState.Fresh;
        climber.IsClimbing = true;
        var body = BodyAtWall(10f);
        ClimbOutcome outcome = ClimbOutcome.Holding;
        int ticks = 0;
        while (outcome == ClimbOutcome.Holding && ticks < 60 * 600)
        {
            outcome = SurfaceFrictionClimbEngine.StepClimb(ref climber, ref body, world, 80f, 1f, in Settings);
            ticks++;
        }
        Assert.Equal(ClimbOutcome.Fell, outcome);
        Assert.Equal(0f, climber.Stamina01);
        Assert.True(ticks / 60f <= Settings.StaminaSeconds * 1.5f, $"fell after {ticks / 60f} s");

        // The climber lands on a ledge and rests.
        var ledge = new KinematicBodyState(new Vector3(5f, 0f, 0.5f), HeroHalfExtents) { Flags = KinematicCollisionFlags.Grounded };
        for (int i = 0; i < (int)(Settings.StaminaRecoverySeconds * 60f) + 1; i++)
            SurfaceFrictionClimbEngine.RecoverAtRest(ref climber, in ledge, in Settings);
        Assert.Equal(1f, climber.Stamina01, 3);
    }

    [Fact]
    public void Overhang_NeedsMoreGrip_ThanAVerticalWall()
    {
        float vertical = Ratio(DryGranite, 70f, -Vector3.UnitX);
        float overhang = Ratio(DryGranite, 70f, Vector3.Normalize(new Vector3(-1f, -0.5f, 0f)));
        Assert.True(overhang < vertical, $"overhang {overhang}, vertical {vertical}");
    }

    [Fact]
    public void Ceiling_GripDependsOnFriction_WetIceFails_AndGraniteNeedsMoreThanAWall()
    {
        var wetIce = Voxel.CreateSolid(MaterialId.SolidIce, sliders: new VoxelSliderVector(255, 0, 0, 0));
        Assert.True(Ratio(wetIce, 70f, -Vector3.UnitY) < Settings.FallGripRatio);
        Assert.True(Ratio(DryGranite, 70f, -Vector3.UnitY) < Ratio(DryGranite, 70f, -Vector3.UnitX));
    }

    [Fact]
    public void IceAtRoomTemperature_IsFarMoreSlipperyThanDryGranite()
    {
        float ice = SurfaceFrictionClimbEngine.EvaluateFrictionCoefficient(MaterialId.SolidIce,
            SurfaceFrictionClimbEngine.EvaluateSurfaceWetness(Voxel.CreateSolid(MaterialId.SolidIce), Voxel.Air));
        float granite = SurfaceFrictionClimbEngine.EvaluateFrictionCoefficient(MaterialId.RockGranite, 0f);
        Assert.True(ice < 0.25f * granite, $"ice {ice}, granite {granite}");
    }

    [Fact]
    public void StepClimb_DoesNotAllocate()
    {
        var world = TallWall(DryGranite);
        var climber = ClimberState.Fresh;
        climber.IsClimbing = true;
        var body = BodyAtWall(10f);
        SurfaceFrictionClimbEngine.StepClimb(ref climber, ref body, world, 70f, 1f, in Settings); // warm-up
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++) SurfaceFrictionClimbEngine.StepClimb(ref climber, ref body, world, 70f, 1f, in Settings);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
