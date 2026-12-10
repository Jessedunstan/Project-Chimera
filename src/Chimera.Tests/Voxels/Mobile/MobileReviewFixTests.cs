namespace Chimera.Tests.Voxels.Mobile;

using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Xunit;

/// <summary>Tests for the review findings 1, 2, 6 and 7 (crab travel rule, hull overlap, follow stability, nomad route).</summary>
public class MobileReviewFixTests
{
    private static readonly Voxel Oak = Voxel.CreateArchitectural(MaterialId.WoodOak);
    private static readonly Voxel Rock = Voxel.CreateSolid(MaterialId.RockGranite);
    private static readonly Voxel Water = Voxel.CreateFluid(MaterialId.LiquidWater);

    /// <summary>Flat ground at y = 30 with one obstacle band for x ≥ 60: a cliff, a chasm or deep water.</summary>
    public sealed class BandWorld : IVoxelVolume
    {
        public enum Band { Cliff, Chasm, DeepWater }
        private readonly Band _band;
        public BandWorld(Band band) => _band = band;

        public Voxel GetVoxel(int x, int y, int z)
        {
            if (x < 60) return y < 30 ? Rock : Voxel.Air;
            return _band switch
            {
                Band.Cliff => y < 80 ? Rock : Voxel.Air,                 // 50 m wall
                Band.Chasm => y < -200 ? Rock : Voxel.Air,               // no ground in reach
                _ => y < -200 ? Rock : (y < 30 ? Water : Voxel.Air),     // water 230 m deep
            };
        }
    }

    private static GiantCrabWalker CrabFacingPlusX(IVoxelVolume world, in GiantCrabSettings settings, int width = 16, int length = 12)
    {
        MobileVoxelPlatform deck = GiantCrabWalker.BuildDeck(width, length, MobilePlatformSettings.Default);
        float leg = settings.LegLengthRatio * width;
        return new GiantCrabWalker(deck, in settings, world, new Vector3(30f, 30f + leg, 40f), MathF.PI / 2f);
    }

    [Theory]
    [InlineData(BandWorld.Band.Cliff)]
    [InlineData(BandWorld.Band.Chasm)]
    [InlineData(BandWorld.Band.DeepWater)]
    public void Crab_StopsAtCliffChasmAndDeepWater_LegsInReach_DeckOutOfRock(BandWorld.Band band)
    {
        var world = new BandWorld(band);
        GiantCrabSettings s = GiantCrabSettings.Default;
        GiantCrabWalker crab = CrabFacingPlusX(world, in s);
        crab.SetGoal(new Vector3(200f, 0f, 40f));
        float reach = GiantCrabWalker.MaxLegReachRatio * crab.LegLength;

        for (int t = 0; t < 1800; t++)
        {
            crab.Step(world);
            Assert.False(MobilePlatformDynamics.HullOverlapsWorld(crab.Deck, world, crab.Deck.Position, crab.Deck.Orientation), $"{band} tick {t}: deck in rock");
            for (int i = 0; i < crab.LegCount; i++)
            {
                if (!crab.IsPlanted(i)) continue;
                Assert.True(Vector3.Distance(crab.HipWorld(i), crab.Feet[i]) <= reach * 1.05f, $"{band} tick {t}: leg {i} stretched to {Vector3.Distance(crab.HipWorld(i), crab.Feet[i]):F1} m (reach {reach:F1})");
            }
        }
        Assert.True(crab.Blocked, $"{band}: the crab must be blocked");
        Assert.True(crab.BodyCenter.X < 60f + crab.LegLength, $"{band}: body at x {crab.BodyCenter.X}");
    }

    [Fact]
    public void Nomad_SkipsABlockedWaypoint()
    {
        var world = new BandWorld(BandWorld.Band.Cliff);
        GiantCrabSettings s = GiantCrabSettings.Default;
        GiantCrabWalker crab = CrabFacingPlusX(world, in s);
        var nomad = new NomadRouteFollower(crab, world, 3, new NomadRouteSettings(4, 4f, 0.001f, 0.05f, 0.9f, 0.2f));
        crab.SetGoal(new Vector3(200f, 0f, 40f)); // straight into the cliff
        for (int t = 0; t < 1800; t++) nomad.Step(world);
        Assert.True(nomad.WaypointsSkipped >= 1 || nomad.CurrentWaypoint != 0, "the nomad never gave up the blocked goal");
    }

    [Fact]
    public void Crab_FollowIsStable_AtSliderCorners()
    {
        var world = new BandWorld(BandWorld.Band.Cliff);
        // 8-wide deck, duty 0.9, stride 0.2, Froude 0.5, leg 0.3: the case of the review.
        var corner = new GiantCrabSettings(8, 0.3f, 0.2f, 0.5f, 0.9f, 0.6f, 15f * MathF.PI / 180f, 9.81f);
        GiantCrabWalker crab = CrabFacingPlusX(world, in corner, width: 8, length: 8);
        Assert.True(crab.CycleTicks * (1f - corner.DutyFactor) >= 2f - 1e-3f, $"cycle {crab.CycleTicks} ticks has less than 2 swing ticks");
        crab.SetGoal(new Vector3(55f, 0f, 40f));
        float expected = 30f + (corner.BodyClearanceRatio * crab.LegLength);
        for (int t = 0; t < 1200; t++)
        {
            crab.Step(world);
            Assert.True(float.IsFinite(crab.BodyCenter.Y));
            Assert.True(MathF.Abs(crab.BodyCenter.Y - expected) < crab.LegLength, $"tick {t}: body height {crab.BodyCenter.Y}, expected about {expected}");
        }
    }

    [Fact]
    public void Hull_StartingInsideTerrain_StillFloatsUp()
    {
        // Water to y = 40; one rock voxel inside the hull box (as if a cave-in put it there).
        var world = new RockInWater();
        var p = new MobileVoxelPlatform(6, 3, 6, MobilePlatformSettings.Default);
        p.Fill(0, 0, 0, 5, 0, 5, in Oak);
        p.Position = new Vector3(0f, 36f, 0f); // deep: lift is more than the weight
        p.BeginTick();
        Assert.True(MobilePlatformDynamics.HullOverlapsWorld(p, world, p.Position, p.Orientation));
        float startY = p.Position.Y;
        for (int t = 0; t < 120; t++) MobilePlatformDynamics.Step(p, world, MobilePlatformSettings.Default);
        Assert.True(p.Position.Y > startY + 0.5f, $"hull did not rise: {startY} -> {p.Position.Y}");
    }

    private sealed class RockInWater : IVoxelVolume
    {
        public Voxel GetVoxel(int x, int y, int z)
        {
            if (y < 0) return Rock;
            if (x == 0 && y == 36 && z == 2) return Rock;
            return y < 40 ? Water : Voxel.Air;
        }
    }

    [Fact]
    public void Nomad_EqualThresholds_DoNotFlipEachTick_AndWaypointsAreNotLakeBeds()
    {
        var s = new NomadRouteSettings(6, 4f, 0.1f, 0.1f, 0.5f, 0.5f);
        Assert.True(s.ResumeThreshold <= s.RestThreshold - NomadRouteSettings.NeedHysteresis + 1e-6f);

        var world = new HalfLake();
        GiantCrabSettings cs = GiantCrabSettings.Default;
        MobileVoxelPlatform deck = GiantCrabWalker.BuildDeck(12, 10, MobilePlatformSettings.Default);
        var crab = new GiantCrabWalker(deck, in cs, world, new Vector3(0f, 30f + cs.LegLengthRatio * 12, 0f), 0f);
        var nomad = new NomadRouteFollower(crab, world, 99, in s);
        foreach (Vector3 w in nomad.Waypoints)
            Assert.False(world.GetVoxel((int)MathF.Floor(w.X), (int)w.Y, (int)MathF.Floor(w.Z)).IsFluid, $"waypoint {w} is under water");

        int flips = 0;
        bool resting = nomad.IsResting;
        for (int t = 0; t < 600; t++)
        {
            nomad.Step(world);
            if (nomad.IsResting != resting) flips++;
            resting = nomad.IsResting;
        }
        Assert.True(flips < 20, $"rest state changed {flips} times in 10 s");
    }

    /// <summary>Ground at y = 30 for z ≥ 0; a lake (bed at 25, water to 30) for z &lt; 0.</summary>
    private sealed class HalfLake : IVoxelVolume
    {
        public Voxel GetVoxel(int x, int y, int z)
        {
            if (z >= 0) return y < 30 ? Rock : Voxel.Air;
            if (y < 25) return Rock;
            return y < 30 ? Water : Voxel.Air;
        }
    }
}

public class MobileRiderJumpTests
{
    [Fact]
    public void Rider_JumpingOnAMovingDeck_LandsOnItsCell()
    {
        var p = new MobileVoxelPlatform(16, 2, 16, MobilePlatformSettings.Default);
        p.Fill(0, 0, 0, 15, 0, 15, Voxel.CreateArchitectural(MaterialId.WoodOak));
        var start = new Vector3(0f, 50f, 0f);
        p.MoveKinematic(start, Quaternion.Identity);
        p.MoveKinematic(start, Quaternion.Identity);
        var body = new Chimera.Core.Physics.KinematicBodyState(p.LocalToWorld(new Vector3(8.5f, 1.01f, 8.5f)), new Vector3(0.3f, 0.9f, 0.3f));
        bool carried = false;
        var idle = Chimera.Core.Physics.KinematicInput.Idle;
        for (int i = 0; i < 10; i++) { p.MoveKinematic(p.Position, Quaternion.Identity); MobilePlatformRider.Step(p, ref body, in idle, 9.81f, ref carried); }
        Assert.True(carried);

        var jump = new Chimera.Core.Physics.KinematicInput(Vector2.Zero, jump: true);
        bool wasAirborne = false;
        for (int t = 0; t < 120; t++)
        {
            p.MoveKinematic(p.Position + new Vector3(4.3f / 60f, 0f, 0f), Quaternion.Identity); // 4.3 m/s
            MobilePlatformContact c = MobilePlatformRider.Step(p, ref body, t == 0 ? jump : idle, 9.81f, ref carried);
            wasAirborne |= !c.OnDeck;
        }
        Assert.True(wasAirborne, "the rider never left the deck");
        Vector3 local = p.WorldToLocal(body.Position);
        Assert.True(MathF.Abs(local.X - 8.5f) < 0.05f, $"landed at local x {local.X}, jumped from 8.5");
        Assert.True(body.IsGrounded);
    }
}

public class MobileHullContactTests
{
    private sealed class OneBlock : IVoxelVolume
    {
        private readonly int _x, _y, _z;
        public OneBlock(int x, int y, int z) { _x = x; _y = y; _z = z; }
        public Voxel GetVoxel(int x, int y, int z) => x == _x && y == _y && z == _z ? Voxel.CreateSolid(MaterialId.RockGranite) : Voxel.Air;
    }

    [Fact]
    public void ContactPoints_AreOnRealHullFaces_NotOnEmptyGridCells()
    {
        // A 6 x 6 x 6 grid with only a floor at y = 0: the head room above the floor is empty.
        var p = new MobileVoxelPlatform(6, 6, 6, MobilePlatformSettings.Default);
        p.Fill(0, 0, 0, 5, 0, 5, Voxel.CreateArchitectural(MaterialId.WoodOak));

        // A rock in the head room does not touch the hull.
        Assert.False(MobilePlatformDynamics.HullOverlapsWorld(p, new OneBlock(3, 4, 3), Vector3.Zero, Quaternion.Identity));
        // A 1 m rock at any cell of the floor touches the hull (no gaps between points).
        for (int x = 0; x < 6; x++)
            for (int z = 0; z < 6; z++)
                Assert.True(MobilePlatformDynamics.HullOverlapsWorld(p, new OneBlock(x, 0, z), Vector3.Zero, Quaternion.Identity), $"rock at ({x}, 0, {z}) not detected");
        // A rock on the deck top face (from above) touches it too, and an edit rebuilds the points.
        int before = p.ContactPointCount;
        p.SetVoxel(2, 1, 2, Voxel.CreateArchitectural(MaterialId.WoodOak));
        Assert.NotEqual(before, p.ContactPointCount);
        Assert.True(MobilePlatformDynamics.HullOverlapsWorld(p, new OneBlock(2, 1, 2), Vector3.Zero, Quaternion.Identity));
    }
}
