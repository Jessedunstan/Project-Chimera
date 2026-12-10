using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Traversal;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

/// <summary>Test volume: a voxel function. No heap allocation on read.</summary>
internal sealed class TraversalTestVolume : IVoxelVolume
{
    private readonly Func<int, int, int, Voxel> _voxelAt;
    public TraversalTestVolume(Func<int, int, int, Voxel> voxelAt) => _voxelAt = voxelAt;
    public Voxel GetVoxel(int x, int y, int z) => _voxelAt(x, y, z);

    public static readonly TraversalTestVolume Empty = new((_, _, _) => Voxel.Air);
}

public class GrappleHookEngineTests
{
    private static readonly GrappleSettings Settings = GrappleSettings.Default;
    private static readonly Vector3 HeroHalfExtents = new(0.3f, 0.9f, 0.3f);
    private const float HeroMassKg = 70f;

    /// <summary>Granite ceiling layers at y = 100 and y = 200: the voxels that hold the anchors of these tests.</summary>
    private static bool IsCeiling(int y) => y == 100 || y == 200;
    private static readonly Voxel Granite = Voxel.CreateSolid(MaterialId.RockGranite);
    private static readonly TraversalTestVolume Ceilings = new((x, y, z) => IsCeiling(y) ? Granite : Voxel.Air);

    private static GrappleHookState AnchoredAt(Vector3 anchor, float ropeLength, float holdN, Vector3 normal)
    {
        var state = default(GrappleHookState);
        state.Rope = new PhysicalGrappleJoint(0, 0, 0, 0, restDistanceMeters: ropeLength, maxTensionBreakForce: Settings.RopeBreakingStrengthN);
        state.Phase = GrapplePhase.Anchored;
        state.Anchor = anchor;
        state.AnchorNormal = normal;
        state.HoldStrengthN = holdN;
        return state;
    }

    private static KinematicBodyState BodyWithCenterAt(Vector3 center) => new(center - new Vector3(0f, HeroHalfExtents.Y, 0f), HeroHalfExtents);

    private static KinematicInput Gravity(float g = 9.81f) => new(Vector2.Zero, false, false, gravity: g, terminalVelocity: 200f);

    [Fact]
    public void Bite_GraniteAtShallowAngle_Bounces_ButWoodHeadOnBites()
    {
        float s = Settings.LaunchSpeedMs;
        Vector3 shallow = new(s * MathF.Cos(0.35f), -s * MathF.Sin(0.35f), 0f); // 20 degrees to the floor
        Assert.False(GrappleHookEngine.EvaluateBite(MaterialId.RockGranite, shallow, Vector3.UnitY, in Settings, out _, out _));
        Assert.True(GrappleHookEngine.EvaluateBite(MaterialId.WoodOak, new Vector3(s, 0, 0), -Vector3.UnitX, in Settings, out float depth, out float hold));
        Assert.True(depth >= Settings.MinBiteDepthM);
        Assert.True(hold > 0f);
    }

    [Fact]
    public void Bite_SoilHoldsLessThanRock_AtTheSameImpact()
    {
        var v = new Vector3(30f, 0f, 0f); // fast enough to bite granite
        Assert.True(GrappleHookEngine.EvaluateBite(MaterialId.SoilLoam, v, -Vector3.UnitX, in Settings, out _, out float soilHold));
        Assert.True(GrappleHookEngine.EvaluateBite(MaterialId.RockGranite, v, -Vector3.UnitX, in Settings, out _, out float rockHold));
        Assert.True(soilHold < rockHold, $"soil {soilHold} N, rock {rockHold} N");
    }

    [Fact]
    public void Hook_CannotPassThroughAThinWall()
    {
        // One voxel thick granite wall at x = 8.
        var world = new TraversalTestVolume((x, y, z) => x == 8 ? Voxel.CreateSolid(MaterialId.RockGranite) : Voxel.Air);
        var state = default(GrappleHookState);
        var hand = new Vector3(0.5f, 50.5f, 0.5f);
        GrappleHookEngine.Throw(ref state, hand, Vector3.UnitX, Vector3.Zero, in Settings);
        bool hit = false;
        for (int i = 0; i < 600 && state.Phase == GrapplePhase.InFlight; i++)
        {
            var evt = GrappleHookEngine.StepHook(ref state, world, hand, in Settings);
            hit |= evt is GrappleEvent.Bit or GrappleEvent.Bounced;
            Assert.True(state.Hook.Position.X <= 8.0001f, $"hook passed the wall: x = {state.Hook.Position.X}");
        }
        Assert.True(hit);
    }

    [Fact]
    public void Hook_FliesUnderGravity_AndStopsAtFullRopeLength_ThenFalls()
    {
        var state = default(GrappleHookState);
        var hand = new Vector3(0f, 100f, 0f);
        var settings = Settings with { MaxRopeLengthM = 10f, LaunchSpeedMs = 30f };
        GrappleHookEngine.Throw(ref state, hand, new Vector3(1f, 1f, 0f), Vector3.Zero, in settings);
        bool fullLength = false;
        float vyBefore = state.Hook.Velocity.Y;
        GrappleHookEngine.StepHook(ref state, TraversalTestVolume.Empty, hand, in settings);
        Assert.True(state.Hook.Velocity.Y < vyBefore, "gravity and drag slow the climb of the hook");
        for (int i = 0; i < 120; i++)
        {
            fullLength |= GrappleHookEngine.StepHook(ref state, TraversalTestVolume.Empty, hand, in settings) == GrappleEvent.RopeAtFullLength;
            Assert.True(Vector3.Distance(state.Hook.Position, hand) <= 10.001f);
        }
        Assert.True(fullLength);
        Assert.True(state.Hook.Velocity.Y < 0f, "the hook falls after the rope stops it");
    }

    [Fact]
    public void Pendulum_From60Degrees_NeverRisesAboveStart_Over60Seconds()
    {
        var anchor = new Vector3(0.5f, 200f, 0.5f);
        const float length = 10f;
        var state = AnchoredAt(anchor, length, holdN: 1e9f, -Vector3.UnitY);
        var body = BodyWithCenterAt(anchor + length * new Vector3(MathF.Sin(MathF.PI / 3f), -MathF.Cos(MathF.PI / 3f), 0f));
        float startY = GrappleHookEngine.BodyRopePoint(in body).Y;
        float maxY = float.MinValue, minY = float.MaxValue, lastApex = float.MinValue;

        for (int i = 0; i < 3600; i++)
        {
            var evt = GrappleHookEngine.StepRopedBody(ref state, ref body, Ceilings, HeroMassKg, in Settings, Gravity());
            Assert.NotEqual(GrappleEvent.AnchorTornOut, evt);
            float y = GrappleHookEngine.BodyRopePoint(in body).Y;
            if (i > 30) maxY = MathF.Max(maxY, y);
            minY = MathF.Min(minY, y);
            if (i >= 3000) lastApex = MathF.Max(lastApex, y);
        }

        Assert.True(maxY <= startY + 1e-3f, $"rose to {maxY}, start {startY}");
        Assert.True(minY < startY - 4f, "the body swings through the bottom");
        Assert.True(state.IsAnchored);
        // No body drag is modelled and the rope does no work: after 60 s the swing still reaches its start height.
        Assert.True(lastApex > startY - 0.25f, $"apex after 60 s {lastApex}, start {startY}");
    }

    [Fact]
    public void HeavyHero_OnSoilAnchor_TearsOut_ButLightHeroHangs()
    {
        Assert.True(GrappleHookEngine.EvaluateBite(MaterialId.SoilLoam, new Vector3(Settings.LaunchSpeedMs, 0, 0), -Vector3.UnitX, in Settings, out _, out float hold));
        var anchor = new Vector3(0.5f, 100f, 0.5f);

        GrappleEvent RunHanging(float massKg)
        {
            var state = AnchoredAt(anchor, 5f, hold, -Vector3.UnitY);
            var body = BodyWithCenterAt(anchor - new Vector3(0, 5f, 0));
            for (int i = 0; i < 120; i++)
            {
                var evt = GrappleHookEngine.StepRopedBody(ref state, ref body, Ceilings, massKg, in Settings, Gravity());
                if (evt == GrappleEvent.AnchorTornOut) return evt;
            }
            return GrappleEvent.None;
        }

        Assert.True(hold > HeroMassKg * 9.81f && hold < 130f * 9.81f, $"loam hold {hold} N");
        Assert.Equal(GrappleEvent.None, RunHanging(HeroMassKg));
        Assert.Equal(GrappleEvent.AnchorTornOut, RunHanging(130f));
    }

    [Fact]
    public void Rope_BreaksWhenTensionExceedsRopeStrength()
    {
        var anchor = new Vector3(0.5f, 100f, 0.5f);
        var state = AnchoredAt(anchor, 5f, 1e9f, -Vector3.UnitY);
        state.Rope.MaxTensionBreakForce = 500f;
        var body = BodyWithCenterAt(anchor - new Vector3(0, 5f, 0));
        GrappleEvent last = GrappleEvent.None;
        for (int i = 0; i < 60 && last != GrappleEvent.RopeBroke; i++)
            last = GrappleHookEngine.StepRopedBody(ref state, ref body, Ceilings, HeroMassKg, in Settings, Gravity());
        Assert.Equal(GrappleEvent.RopeBroke, last);
        Assert.False(state.IsAnchored);
    }

    [Fact]
    public void ReelIn_SpeedIsLimitedByArmPowerAgainstTheWeight()
    {
        var anchor = new Vector3(0.5f, 100f, 0.5f);
        var state = AnchoredAt(anchor, 8f, 1e9f, -Vector3.UnitY);
        var body = BodyWithCenterAt(anchor - new Vector3(0, 8f, 0));
        for (int i = 0; i < 30; i++) GrappleHookEngine.StepRopedBody(ref state, ref body, Ceilings, HeroMassKg, in Settings, Gravity());
        state.Command = RopeCommand.ReelIn;
        float startLength = state.Rope.RestDistanceMeters;
        float startY = body.Position.Y;
        for (int i = 0; i < 120; i++) GrappleHookEngine.StepRopedBody(ref state, ref body, Ceilings, HeroMassKg, in Settings, Gravity());

        float reeled = startLength - state.Rope.RestDistanceMeters;
        float powerLimit = Settings.ArmPowerW / (HeroMassKg * 9.81f) * 2f; // 2 s of reel
        Assert.True(reeled > 0.5f * powerLimit, $"reeled {reeled} m");
        Assert.True(reeled <= powerLimit * 1.05f, $"reeled {reeled} m, power limit {powerLimit} m");
        Assert.True(reeled < Settings.MaxHandSpeedMs * 2f);
        Assert.True(body.Position.Y > startY + 0.5f * reeled, "the body rises");
    }

    [Fact]
    public void SwingingBody_HitsAWall_AndDoesNotTunnel()
    {
        // Granite wall at x = 3 (the bottom of the swing is x = 0.5).
        var world = new TraversalTestVolume((x, y, z) => x == 3 || IsCeiling(y) ? Granite : Voxel.Air);
        var anchor = new Vector3(0.5f, 200f, 0.5f);
        var state = AnchoredAt(anchor, 10f, 1e9f, -Vector3.UnitY);
        var body = BodyWithCenterAt(anchor + 10f * new Vector3(-MathF.Sin(MathF.PI / 3f), -MathF.Cos(MathF.PI / 3f), 0f));
        bool hitWall = false;
        for (int i = 0; i < 600; i++)
        {
            GrappleHookEngine.StepRopedBody(ref state, ref body, world, HeroMassKg, in Settings, Gravity());
            hitWall |= body.HitWallX;
            Assert.True(body.Position.X + body.HalfExtents.X <= 3.0001f, $"body entered the wall: x = {body.Position.X}");
        }
        Assert.True(hitWall);
    }

    [Fact]
    public void Rope_ThroughTerrain_JerksTheHookFree()
    {
        // A granite slab at y = 95 lies between the anchor (y = 100) and the body (y = 90).
        var world = new TraversalTestVolume((x, y, z) => y == 95 || IsCeiling(y) ? Granite : Voxel.Air);
        var anchor = new Vector3(0.5f, 100f, 0.5f);
        var state = AnchoredAt(anchor, 10f, 1e9f, -Vector3.UnitY);
        var body = BodyWithCenterAt(anchor - new Vector3(0, 10f, 0));
        var evt = GrappleHookEngine.StepRopedBody(ref state, ref body, world, HeroMassKg, in Settings, Gravity());
        Assert.Equal(GrappleEvent.RopeSnaggedOnTerrain, evt);
        Assert.False(state.IsAnchored);
    }

    [Fact]
    public void Hook_LandingOnALedgeTop_CatchesTheLip_AndHoldsTheHeroBelow()
    {
        // A granite ledge: solid for x >= 5 and y < 20. The Hero hangs below the edge in the open (x < 5).
        var world = new TraversalTestVolume((x, y, z) => x >= 5 && y < 20 ? Voxel.CreateSolid(MaterialId.RockGranite) : Voxel.Air);
        var hand = new Vector3(3.5f, 18f, 0.5f);
        var state = default(GrappleHookState);
        // Drop the hook almost straight down onto the top of the edge voxel (x = 5).
        GrappleHookEngine.Throw(ref state, new Vector3(5.6f, 20.4f, 0.5f), new Vector3(-0.05f, -1f, 0f), Vector3.Zero, Settings with { LaunchSpeedMs = 2f });
        GrappleEvent evt = GrappleEvent.None;
        for (int i = 0; i < 120 && state.Phase == GrapplePhase.InFlight; i++)
            evt = GrappleHookEngine.StepHook(ref state, world, hand, Settings with { LaunchSpeedMs = 2f });
        Assert.Equal(GrappleEvent.Bit, evt);
        Assert.Equal(5f, state.Anchor.X, 3);
        Assert.Equal(20f, state.Anchor.Y, 3);
        Assert.True(state.HoldStrengthN > Settings.RopeBreakingStrengthN, $"lip hold {state.HoldStrengthN} N");

        var body = BodyWithCenterAt(hand);
        for (int i = 0; i < 120; i++)
        {
            var e = GrappleHookEngine.StepRopedBody(ref state, ref body, world, HeroMassKg, in Settings, Gravity());
            Assert.NotEqual(GrappleEvent.RopeSnaggedOnTerrain, e);
        }
        Assert.True(state.IsAnchored);
    }

    /// <summary>A cliff top: solid granite for x &lt; 5 and y &lt;= 100. The top face is y = 101.</summary>
    private static readonly TraversalTestVolume Cliff = new((x, y, z) => x < 5 && y <= 100 ? Voxel.CreateSolid(MaterialId.RockGranite) : Voxel.Air);

    [Fact]
    public void HookBitOnACliffTop_HoldsAHeroWhoHangsBelowTheEdge()
    {
        // The hook bit the top 1 m back from the edge. The Hero hangs 5 m below the edge, out from the face.
        var anchor = new Vector3(4.0f, 101f, 0.5f);
        var center = new Vector3(5.5f, 96f, 0.5f);
        var edge = new Vector3(5.02f, 101.02f, 0.5f);
        var state = AnchoredAt(anchor, Vector3.Distance(anchor, edge) + Vector3.Distance(edge, center) + 0.01f, 1e9f, Vector3.UnitY);
        var body = BodyWithCenterAt(center);
        for (int i = 0; i < 180; i++)
        {
            var evt = GrappleHookEngine.StepRopedBody(ref state, ref body, Cliff, HeroMassKg, in Settings, Gravity());
            Assert.NotEqual(GrappleEvent.RopeSnaggedOnTerrain, evt);
            Assert.NotEqual(GrappleEvent.AnchorTornOut, evt);
            Assert.NotEqual(GrappleEvent.RopeBroke, evt);
        }
        Assert.True(state.IsAnchored);
        Assert.True(state.HasWrap);
        Assert.Equal(5f, state.WrapPoint.X, 1);
        Assert.Equal(101f, state.WrapPoint.Y, 1);
        float y = GrappleHookEngine.BodyRopePoint(in body).Y;
        Assert.True(y > 101f - 5.1f - 0.3f, $"the Hero hangs from the edge, center y = {y}");
    }

    [Fact]
    public void Pendulum_AboutTheWrapPoint_NeverRisesAboveStart()
    {
        // The Hero swings along the cliff edge (z) below the wrap point at the top edge.
        var anchor = new Vector3(4.0f, 101f, 0.5f);
        const float swing = 6f;
        var edge = new Vector3(5.02f, 101.02f, 0.5f);
        var center = new Vector3(5.35f, 0f, 0.5f) + new Vector3(0f, 101.02f - swing * MathF.Cos(MathF.PI / 4f), swing * MathF.Sin(MathF.PI / 4f));
        var state = AnchoredAt(anchor, Vector3.Distance(anchor, edge) + Vector3.Distance(edge, center), 1e9f, Vector3.UnitY);
        var body = BodyWithCenterAt(center);
        float startY = GrappleHookEngine.BodyRopePoint(in body).Y;
        float maxY = float.MinValue, minY = float.MaxValue;
        for (int i = 0; i < 1200; i++)
        {
            var evt = GrappleHookEngine.StepRopedBody(ref state, ref body, Cliff, HeroMassKg, in Settings, Gravity());
            Assert.Equal(GrappleEvent.None, evt is GrappleEvent.RopeTaut ? GrappleEvent.None : evt);
            float y = GrappleHookEngine.BodyRopePoint(in body).Y;
            if (i > 30) maxY = MathF.Max(maxY, y);
            minY = MathF.Min(minY, y);
        }
        Assert.True(state.IsAnchored && state.HasWrap);
        Assert.True(maxY <= startY + 1e-2f, $"rose to {maxY}, start {startY}");
        Assert.True(minY < startY - 1f, "the body swings through the bottom");
    }

    [Fact]
    public void RopeGoingTaut_RemovesTheRadialSpeed_AndKeepsOnlyTheTangentialPart()
    {
        var anchor = new Vector3(0.5f, 100f, 0.5f);
        var state = AnchoredAt(anchor, 5f, 1e9f, -Vector3.UnitY);
        state.Rope.MaxTensionBreakForce = 1e9f;
        Vector3 dir = Vector3.Normalize(new Vector3(0.2f, -1f, 0f));
        var body = BodyWithCenterAt(anchor + dir * 5.05f);
        body.Velocity = new Vector3(0.5f, -6f, 0f); // a slack fall with a small sideways speed
        Vector3 expected = body.Velocity - Vector3.Dot(body.Velocity, dir) * dir;
        var input = Gravity();
        GrappleHookEngine.PrepareBodyForStep(ref state, ref body, Ceilings, HeroMassKg, in Settings, ref input);
        Assert.True(Vector3.Distance(expected, body.Velocity) < 1e-3f, $"velocity {body.Velocity}, expected {expected}");
    }

    [Fact]
    public void RopeThatBreaksOnTheCatch_LeavesTheVelocityUnchanged()
    {
        var anchor = new Vector3(0.5f, 100f, 0.5f);
        var state = AnchoredAt(anchor, 5f, 1e9f, -Vector3.UnitY);
        state.Rope.MaxTensionBreakForce = 500f;
        var body = BodyWithCenterAt(anchor + new Vector3(0.2f, -5.05f, 0f));
        body.Velocity = new Vector3(0.5f, -6f, 0f);
        Vector3 before = body.Velocity;
        var input = Gravity();
        var evt = GrappleHookEngine.PrepareBodyForStep(ref state, ref body, Ceilings, HeroMassKg, in Settings, ref input);
        Assert.Equal(GrappleEvent.RopeBroke, evt);
        Assert.Equal(before, body.Velocity);
    }

    [Fact]
    public void SlackFall_BreaksTheDefaultRope_AtTheHeightFromTheRopeStiffness()
    {
        const float length = 10f, g = 9.81f;
        float k = Settings.RopeBreakingStrengthN / (Settings.RopeStretchAtBreak * length);
        float vrBreak = (Settings.RopeBreakingStrengthN - HeroMassKg * g) / MathF.Sqrt(k * HeroMassKg);
        float hBreak = vrBreak * vrBreak / (2f * g); // no tick length in the formula

        GrappleEvent Drop(float slackHeight)
        {
            var anchor = new Vector3(0.5f, 200f, 0.5f);
            var state = AnchoredAt(anchor, length, 1e9f, -Vector3.UnitY);
            var body = BodyWithCenterAt(anchor - new Vector3(0f, length - slackHeight, 0f));
            for (int i = 0; i < 600; i++)
            {
                var evt = GrappleHookEngine.StepRopedBody(ref state, ref body, Ceilings, HeroMassKg, in Settings, Gravity(g));
                if (evt == GrappleEvent.RopeBroke) return evt;
            }
            return GrappleEvent.None;
        }

        Assert.True(hBreak > 1f, $"break height {hBreak} m");
        Assert.Equal(GrappleEvent.None, Drop(0.5f));
        Assert.Equal(GrappleEvent.None, Drop(0.9f * hBreak));
        Assert.Equal(GrappleEvent.RopeBroke, Drop(1.1f * hBreak));
    }

    [Fact]
    public void ReelInDuringASwing_AddsSpeed_AndAtMostArmPowerTimesTime()
    {
        var anchor = new Vector3(0.5f, 200f, 0.5f);
        float Energy(in KinematicBodyState b) => 0.5f * HeroMassKg * b.Velocity.LengthSquared() + HeroMassKg * 9.81f * GrappleHookEngine.BodyRopePoint(in b).Y;

        (float Speed, float EnergyGain) Swing(bool reel)
        {
            var state = AnchoredAt(anchor, 10f, 1e9f, -Vector3.UnitY);
            state.RopeTaut = true; // already in the swing
            state.Command = reel ? RopeCommand.ReelIn : RopeCommand.Hold;
            var body = BodyWithCenterAt(anchor - new Vector3(0f, 10f, 0f));
            body.Velocity = new Vector3(5f, 0f, 0f);
            float e0 = Energy(in body);
            for (int i = 0; i < 60; i++) GrappleHookEngine.StepRopedBody(ref state, ref body, Ceilings, HeroMassKg, in Settings, Gravity());
            return (body.Velocity.Length(), Energy(in body) - e0);
        }

        var held = Swing(false);
        var reeled = Swing(true);
        Assert.True(reeled.Speed > held.Speed, $"reel {reeled.Speed} m/s, hold {held.Speed} m/s");
        Assert.True(reeled.EnergyGain > 0.5f * Settings.ArmPowerW, $"energy gain {reeled.EnergyGain} J");
        Assert.True(reeled.EnergyGain <= Settings.ArmPowerW * 1f + 5f, $"energy gain {reeled.EnergyGain} J > {Settings.ArmPowerW} J");
    }

    [Fact]
    public void MinedAnchorVoxel_ReleasesTheHook()
    {
        var anchor = new Vector3(0.5f, 100f, 0.5f);
        bool mined = false;
        var world = new TraversalTestVolume((x, y, z) => y == 100 && !(mined && x == 0 && z == 0) ? Granite : Voxel.Air);
        var state = AnchoredAt(anchor, 5f, 1e9f, -Vector3.UnitY);
        var body = BodyWithCenterAt(anchor - new Vector3(0f, 5f, 0f));
        for (int i = 0; i < 30; i++)
            Assert.NotEqual(GrappleEvent.AnchorLost, GrappleHookEngine.StepRopedBody(ref state, ref body, world, HeroMassKg, in Settings, Gravity()));
        mined = true; // the Hero mines the anchor voxel
        Assert.Equal(GrappleEvent.AnchorLost, GrappleHookEngine.StepRopedBody(ref state, ref body, world, HeroMassKg, in Settings, Gravity()));
        Assert.False(state.IsAnchored);
    }

    [Fact]
    public void HookFlight_AndRopeStep_DoNotAllocate()
    {
        var world = new TraversalTestVolume((x, y, z) => x == 40 ? Voxel.CreateSolid(MaterialId.WoodOak) : IsCeiling(y) ? Granite : Voxel.Air);
        var hand = new Vector3(0.5f, 50f, 0.5f);
        var state = default(GrappleHookState);
        var anchored = AnchoredAt(new Vector3(0.5f, 100f, 0.5f), 10f, 1e9f, -Vector3.UnitY);
        var body = BodyWithCenterAt(new Vector3(8f, 94f, 0.5f));
        GrappleHookEngine.Throw(ref state, hand, Vector3.UnitX, Vector3.Zero, in Settings);
        GrappleHookEngine.StepHook(ref state, world, hand, in Settings); // warm-up
        GrappleHookEngine.StepRopedBody(ref anchored, ref body, world, HeroMassKg, in Settings, Gravity());

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++)
        {
            GrappleHookEngine.StepHook(ref state, world, hand, in Settings);
            GrappleHookEngine.StepRopedBody(ref anchored, ref body, world, HeroMassKg, in Settings, Gravity());
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
