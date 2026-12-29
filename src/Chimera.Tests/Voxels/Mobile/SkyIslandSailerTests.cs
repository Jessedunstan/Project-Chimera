namespace Chimera.Tests.Voxels.Mobile;

using System;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Xunit;
using Xunit.Abstractions;

/// <summary>The sailing sky island: float height, sail drive, helm, obstacles, riders, determinism, zero allocation.</summary>
public class SkyIslandSailerTests
{
    private const ulong TestSeed = 0x3249654F4F44954UL;
    private const float Dt = 1f / 60f;
    private readonly ITestOutputHelper _out;

    public SkyIslandSailerTests(ITestOutputHelper output) => _out = output;

    /// <summary>Open sky over flat ground at y = 60, with an optional wall (a mountain) from x = WallX on.</summary>
    private sealed class TestSky : ISkyIslandObstacleField
    {
        public float WallX = float.MaxValue;
        public float GroundTopY(int x, int z) => x >= WallX ? 400f : 61f;
        public bool AnchoredIslandOverlaps(int x, int z, int yLo, int yHi) => false;
    }

    /// <summary>A solid floor at y &lt; 61 for riders that jump off.</summary>
    private sealed class FlatGround : IVoxelVolume
    {
        private static readonly Voxel Rock = Voxel.CreateSolid(MaterialId.RockGranite);
        public Voxel GetVoxel(int x, int y, int z) => y < 61 ? Rock : Voxel.Air;
    }

    private static SkyIslandSailer NewIsland(out SkyIslandSpawn spawn, TestSky? sky = null)
    {
        sky ??= new TestSky();
        Assert.True(SkyIslandSailer.TryFindFreeIsland(TestSeed, 0f, 0f, SkyIslandSettings.Default, MobilePlatformSettings.Default, sky, out spawn));
        return SkyIslandSailer.Create(TestSeed, in spawn, SkyIslandSettings.Default, MobilePlatformSettings.Default);
    }

    private static void Settle(SkyIslandSailer island, Vector2 wind, ISkyIslandObstacleField sky, int ticks)
    {
        for (int i = 0; i < ticks; i++) island.Step(wind, sky);
    }

    [Fact]
    public void FreeIsland_IsRealIslandVoxels_WithNoHangingRoots_AndFloatsOnItsMalachor()
    {
        SkyIslandSailer island = NewIsland(out SkyIslandSpawn spawn);
        MobileVoxelPlatform body = island.Body;
        int malachor = 0, soil = 0, rock = 0, vine = 0;
        for (int y = 0; y < body.SizeY; y++)
            for (int z = 0; z < body.SizeZ; z++)
                for (int x = 0; x < body.SizeX; x++)
                {
                    MaterialId m = body.GetVoxel(x, y, z).Material;
                    if (!body.GetVoxel(x, y, z).IsSolid) continue;
                    if (m == MaterialId.ShatteredSpireStone) malachor++;
                    else if (m == MaterialId.SoilLoam) soil++;
                    else if (m == MaterialId.RockLimestone) rock++;
                    else if (m == MaterialId.FloraVine) vine++;
                }
        _out.WriteLine($"cell ({spawn.CellX}, {spawn.CellZ}) tried {spawn.CellsTried}, grid {body.SizeX}x{body.SizeY}x{body.SizeZ}, {body.SolidVoxelCount} solids: Malachor {malachor}, soil {soil}, limestone {rock}, vine {vine}; mass {island.TotalMassKg:F0} kg, Malachor {island.MalachorKg:F0} kg, float at {island.EquilibriumAltitudeM:F1} m, hull {island.HullAreaM2} m2, sail rows {island.Layout.SailRowCount} x {island.Layout.SailWidth}");
        Assert.True(malachor > 0 && soil > 0);
        Assert.Equal(0, vine); // the sail is furled and the free island has no hanging roots
        Assert.False(SkyArchipelagoGenerator.TryGetAnchoredIsland(TestSeed, spawn.CellX, spawn.CellZ, out _));
        Assert.True(island.EquilibriumAltitudeM > 0f);
        Assert.Equal(MaterialId.MetalBronze, body.GetVoxel(island.Layout.HelmX, island.Layout.HelmY, island.Layout.HelmZ).Material);
        Assert.Equal(MaterialId.WoodOak, body.GetVoxel(island.Layout.HelmX, island.Layout.HelmY - 1, island.Layout.HelmZ).Material);
        Assert.True(body.GetVoxel(island.Layout.DeckX, island.Layout.DeckY - 1, island.Layout.DeckZ).IsSolid);
        Assert.True(body.GetVoxel(island.Layout.DeckX, island.Layout.DeckY, island.Layout.DeckZ).IsAir);
        Assert.True(body.GetVoxel(island.Layout.DeckX, island.Layout.DeckY + 1, island.Layout.DeckZ).IsAir);
        body.RecomputeMassPropertiesFull(out float mass, out _, out _);
        Assert.Equal(mass, body.MassKg, 1e-3f * mass);
    }

    [Fact]
    public void Lift_BalancesWeight_AtTheFloatHeight()
    {
        var sky = new TestSky();
        SkyIslandSailer island = NewIsland(out _, sky);
        island.Body.Position += new Vector3(0f, -6f, 0f); // start below the float height
        Settle(island, Vector2.Zero, sky, 60 * 60);
        float eq = island.EquilibriumAltitudeM;
        _out.WriteLine($"centre of mass {island.Body.CenterOfMassWorld.Y:F3} m, equilibrium {eq:F3} m, vy {island.Velocity.Y:F5}, lift-weight {island.LastVerticalForce.Y:F1} N");
        Assert.Equal(eq, island.Body.CenterOfMassWorld.Y, 0.05f);
        Assert.True(MathF.Abs(island.Velocity.Y) < 0.01f);
    }

    [Fact]
    public void MassOnDeck_LowersTheFloatHeight_ByTheModelAmount()
    {
        var sky = new TestSky();
        SkyIslandSailer island = NewIsland(out _, sky);
        Settle(island, Vector2.Zero, sky, 60 * 40);
        float before = island.Body.CenterOfMassWorld.Y;
        float eqBefore = island.EquilibriumAltitudeM;

        // A rider (load) and a 3x3 granite slab built on the deck.
        island.LoadKg = 400f;
        SkyIslandLayout l = island.Layout;
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                island.Body.SetVoxel(l.DeckX + 2 + dx, l.DeckY, l.DeckZ + dz, Voxel.CreateArchitectural(MaterialId.RockGranite));
        float eqAfter = island.EquilibriumAltitudeM;
        float expected = ShatteredSpireBuoyancyEngine.EvaluateEquilibriumAltitudeMeters(island.MalachorKg, island.Body.MassKg + 400f);
        Assert.Equal(expected, eqAfter, 1e-3f);
        Settle(island, Vector2.Zero, sky, 60 * 60);
        float after = island.Body.CenterOfMassWorld.Y;
        _out.WriteLine($"float height {before:F3} -> {after:F3} m (model {eqBefore:F3} -> {eqAfter:F3})");
        Assert.True(eqAfter < eqBefore - 0.05f);
        Assert.Equal(eqAfter - eqBefore, after - before, 0.08f);
    }

    [Fact]
    public void Sail_AcceleratesDownwind_ToTheTerminalSpeed_WhereDragEqualsThrust()
    {
        var sky = new TestSky();
        SkyIslandSailer island = NewIsland(out _, sky);
        Vector2 h = SkyIslandSailer.HeadingVector(island.HeadingRad);
        Vector2 wind = h * 10f;
        island.SetSail(1f);
        Assert.Equal(island.Layout.SailRowCount * island.Layout.SailWidth, (int)island.SailAreaM2);
        float terminal = island.TerminalSpeedAlongHeading(wind);
        float speed10 = 0f;
        for (int i = 0; i < 60 * 600; i++)
        {
            island.Step(wind, sky);
            if (i == (60 * 10) - 1) speed10 = Vector2.Dot(new Vector2(island.Velocity.X, island.Velocity.Z), h);
        }
        float speed = Vector2.Dot(new Vector2(island.Velocity.X, island.Velocity.Z), h);

        // Closed form downwind: q(CsAs + ChAh)(w - v)^2 = kAlong v.
        SkyIslandSettings s = SkyIslandSettings.Default;
        float a = 0.5f * 1.225f * ((s.SailDragCoefficient * island.SailAreaM2) + (s.HullDragCoefficient * island.HullAreaM2));
        float b = s.FieldDragAlong * island.MalachorKg;
        float w = 10f;
        float closed = (((2f * a * w) + b) - MathF.Sqrt((((2f * a * w) + b) * ((2f * a * w) + b)) - (4f * a * a * w * w))) / (2f * a);
        _out.WriteLine($"mass {island.TotalMassKg:F0} kg, sail {island.SailAreaM2} m2, hull {island.HullAreaM2} m2: speed after 10 s {speed10:F2}, after 600 s {speed:F3} m/s, terminal {terminal:F3} (closed form {closed:F3}); sail force {island.LastSailForce.Length():F0} N, field force {island.LastFieldForce.Length():F0} N");
        Assert.Equal(closed, terminal, 0.01f);
        Assert.Equal(terminal, speed, 0.02f);
        Assert.True(speed10 > 0.1f && speed10 < speed);
        Vector3 drive = island.LastSailForce + island.LastHullForce;
        Assert.Equal(drive.Length(), island.LastFieldForce.Length(), 0.01f * drive.Length());
    }

    [Fact]
    public void Helm_TurnsTheIsland_AtARateThatGrowsWithSpeed()
    {
        var sky = new TestSky();
        float RateAt(float windSpeed)
        {
            SkyIslandSailer island = NewIsland(out _, sky);
            Vector2 wind = SkyIslandSailer.HeadingVector(island.HeadingRad) * windSpeed;
            island.SetSail(1f);
            Settle(island, wind, sky, 60 * 300);
            float v = island.Velocity.Length();
            island.SetRudder(20f * MathF.PI / 180f);
            float h0 = island.HeadingRad;
            island.Step(wind, sky);
            float rate = (island.HeadingRad - h0) / Dt;
            float expected = -v * MathF.Sin(island.RudderRad) / island.Layout.KeelLengthM;
            _out.WriteLine($"wind {windSpeed} m/s: speed {v:F2} m/s, turn rate {rate * 180f / MathF.PI:F2} deg/s (rule {expected * 180f / MathF.PI:F2})");
            Assert.Equal(expected, rate, 0.02f * MathF.Abs(expected) + 1e-4f);
            return rate;
        }
        float slow = RateAt(4f), fast = RateAt(12f);
        Assert.True(slow < 0f && fast < slow * 1.5f); // starboard rudder: heading decreases; faster turns faster

        // At rest the helm does not turn the island.
        SkyIslandSailer still = NewIsland(out _, sky);
        still.SetRudder(0.5f);
        float before = still.HeadingRad;
        Settle(still, Vector2.Zero, sky, 120);
        Assert.Equal(before, still.HeadingRad, 1e-5f);
    }

    [Fact]
    public void Island_StopsAtAMountain_AndReportsAground_InsteadOfPassingThrough()
    {
        var sky = new TestSky();
        SkyIslandSailer island = NewIsland(out _, sky);
        // Sail toward +X: turn the heading to +X and blow the wind that way.
        var spawnCom = island.Body.CenterOfMassWorld;
        island = new SkyIslandSailer(island.Body, island.Layout, SkyIslandSettings.Default, spawnCom, MathF.PI / 2f);
        sky.WallX = spawnCom.X + 30f;
        island.SetSail(1f);
        bool aground = false;
        for (int i = 0; i < 60 * 400 && !aground; i++)
        {
            island.Step(new Vector2(12f, 0f), sky);
            aground = island.AgroundTicks > 0 && island.LastBlockOnTerrain;
        }
        Assert.True(aground, "the island did not reach the mountain");
        float maxX = float.MinValue;
        MobileVoxelPlatform b = island.Body;
        for (int z = 0; z < b.SizeZ; z++)
            for (int x = 0; x < b.SizeX; x++)
                for (int y = 0; y < b.SizeY; y++)
                    if (b.GetVoxel(x, y, z).IsSolid) maxX = MathF.Max(maxX, b.LocalToWorld(new Vector3(x + 0.5f, y, z + 0.5f)).X);
        Settle(island, new Vector2(12f, 0f), sky, 600);
        _out.WriteLine($"wall at x {sky.WallX}, island front column {maxX:F2}, speed {island.Velocity.Length():F3}, flags {island.LastFlags}");
        Assert.True(maxX < MathF.Ceiling(sky.WallX)); // the wall starts at the first whole cell at or past WallX
        Assert.True(MathF.Abs(island.Velocity.X) < 1e-3f);
        Assert.True((island.LastFlags & SkyIslandStepFlags.BlockedX) != 0);
    }

    [Fact]
    public void Momentum_ChangesByTheImpulseOfTheForces()
    {
        var sky = new TestSky();
        SkyIslandSailer island = NewIsland(out _, sky);
        island.SetSail(0.75f);
        island.SetRudder(0.3f);
        Vector2 wind = new(7f, -3f);
        Settle(island, wind, sky, 10); // sail edits done, mass constant from here
        float m = island.TotalMassKg;
        Vector3 p0 = m * island.Velocity;
        Vector3 impulse = Vector3.Zero;
        for (int i = 0; i < 60 * 30; i++)
        {
            island.Step(wind, sky);
            impulse += (island.LastSailForce + island.LastHullForce + island.LastFieldForce + island.LastVerticalForce) * Dt + island.LastContactImpulse;
        }
        Vector3 dp = (m * island.Velocity) - p0;
        _out.WriteLine($"momentum change {dp}, impulse {impulse}");
        Assert.True(Vector3.Distance(dp, impulse) < 1e-3f * MathF.Max(1f, impulse.Length()));
    }

    [Fact]
    public void Step_IsDeterministic_AndAllocatesNothing()
    {
        var sky = new TestSky();
        SkyIslandSailer a = NewIsland(out _, sky), b = NewIsland(out _, sky);
        a.SetSail(1f); b.SetSail(1f);
        a.SetRudder(0.2f); b.SetRudder(0.2f);
        Vector2 wind = new(5f, 8f);
        Settle(a, wind, sky, 60); // warm up (first calls of the noise caches)
        Settle(b, wind, sky, 60);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Settle(a, wind, sky, 600);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Settle(b, wind, sky, 600);
        Assert.Equal(0, allocated);
        Assert.Equal(a.Body.Position, b.Body.Position);
        Assert.Equal(a.HeadingRad, b.HeadingRad);
    }

    [Fact]
    public void ManyRiders_RideWithNoDrift_AndOneJumpsOff_WithTheIslandVelocity()
    {
        var sky = new TestSky();
        var ground = new FlatGround();
        SkyIslandSailer island = NewIsland(out _, sky);
        // Low island so the fall is short: float it 12 m above the test ground.
        island.Body.Position += new Vector3(0f, 61f + 12f - island.Body.LocalToWorld(new Vector3(0f, island.Layout.DeckY, 0f)).Y, 0f);
        island.SetSail(1f);
        Vector2 wind = SkyIslandSailer.HeadingVector(island.HeadingRad) * SkyIslandSettings.Default.SkyCurrentSpeedMs;
        SkyIslandLayout l = island.Layout;
        var half = new Vector3(0.3f, 0.9f, 0.3f);
        var gravityInput = new KinematicInput(Vector2.Zero, false, false, 0f, KinematicInput.DefaultJumpVelocity, KinematicInput.DefaultGravity, KinematicInput.DefaultTerminalVelocity);
        const int riders = 3;
        var bodies = new KinematicBodyState[riders];
        var rides = new MobilePlatformRide[riders];
        var localStart = new Vector3[riders];
        for (int r = 0; r < riders; r++)
        {
            bodies[r] = new KinematicBodyState(island.Body.LocalToWorld(new Vector3(l.DeckX + 0.5f, l.DeckY + 0.02f, l.DeckZ + 0.5f - r)), half);
        }
        // Hold the island still in the frame of the test while the riders land on the deck, then sail.
        for (int i = 0; i < 60 * 60; i++)
        {
            if (i == 60) for (int r = 0; r < riders; r++) localStart[r] = island.Body.WorldToLocal(bodies[r].Position);
            island.Step(i < 60 ? Vector2.Zero : wind, sky);
            for (int r = 0; r < riders; r++)
                if (!MobilePlatformRider.TryStepOnPlatform(island.Body, ground, ref bodies[r], in gravityInput, ref rides[r]))
                    AabbVoxelCollider.Step(ground, ref bodies[r], in gravityInput);
        }
        float speed = island.Velocity.Length();
        Assert.True(speed > 1f, $"island speed {speed}");
        for (int r = 0; r < riders; r++)
        {
            float drift = Vector3.Distance(island.Body.WorldToLocal(bodies[r].Position), localStart[r]);
            _out.WriteLine($"rider {r}: on deck {rides[r].OnDeck}, drift {drift:F4} m");
            Assert.True(rides[r].OnDeck && drift < SkyIslandSettings.Default.RideDriftBoundM);
        }

        // Rider 0 walks off the starboard side and falls; the others stay.
        Vector2 starboard = -new Vector2(MathF.Cos(island.HeadingRad), -MathF.Sin(island.HeadingRad));
        var walkOff = new KinematicInput(starboard, false, false, KinematicInput.DefaultMoveSpeed, KinematicInput.DefaultJumpVelocity, KinematicInput.DefaultGravity, KinematicInput.DefaultTerminalVelocity);
        Vector3 islandVelocity = island.Velocity;
        Vector3 leavePoint = Vector3.Zero;
        int leaveTick = -1, landTick = -1;
        for (int i = 0; i < 60 * 30 && landTick < 0; i++)
        {
            island.Step(wind, sky);
            for (int r = 0; r < riders; r++)
            {
                KinematicInput input = r == 0 && rides[0].Carried && rides[0].OnDeck ? walkOff : gravityInput;
                if (!MobilePlatformRider.TryStepOnPlatform(island.Body, ground, ref bodies[r], in input, ref rides[r]))
                    AabbVoxelCollider.Step(ground, ref bodies[r], in input);
            }
            if (leaveTick < 0 && rides[0].Left) { leaveTick = i; leavePoint = bodies[0].Position; }
            if (leaveTick >= 0 && bodies[0].IsGrounded && !rides[0].Carried) landTick = i;
        }
        Assert.True(leaveTick >= 0 && landTick > leaveTick, $"leave {leaveTick}, land {landTick}");
        float fallSeconds = (landTick - leaveTick) * Dt;
        Vector3 travelled = bodies[0].Position - leavePoint;
        float along = Vector2.Dot(new Vector2(travelled.X, travelled.Z), Vector2.Normalize(new Vector2(islandVelocity.X, islandVelocity.Z)));
        _out.WriteLine($"rider 0 fell {fallSeconds:F2} s, moved {along:F2} m along the island course (island {islandVelocity.Length():F2} m/s), lands at y {bodies[0].Position.Y:F2}; carry {rides[0].LeaveVelocity}");
        Assert.Equal(islandVelocity.Length() * fallSeconds, along, 0.15f * islandVelocity.Length() * fallSeconds + 0.3f);
        Assert.Equal(61f, bodies[0].Position.Y, 0.05f);
        for (int r = 1; r < riders; r++) Assert.True(rides[r].OnDeck);
    }

    [Fact]
    public void Carry_StopsWhenTheRiderLandsInWater()
    {
        var sky = new TestSky();
        SkyIslandSailer island = NewIsland(out _, sky);
        Vector3 far = island.Body.LocalToWorld(Vector3.Zero) + new Vector3(0f, -100f, 0f); // well clear of the island
        var body = new KinematicBodyState(far, new Vector3(0.3f, 0.9f, 0.3f));
        var ride = new MobilePlatformRide { Carried = true, Left = true, LeaveVelocity = new Vector3(2f, 0f, 0f) };
        var input = new KinematicInput(Vector2.Zero, false, false, 0f, KinematicInput.DefaultJumpVelocity, KinematicInput.DefaultGravity, KinematicInput.DefaultTerminalVelocity);

        Assert.False(MobilePlatformRider.TryStepOnPlatform(island.Body, new FlatGround(), ref body, in input, ref ride));
        Assert.True(ride.Carried); // in the air: still carried
        Assert.True(body.Position.X > far.X);

        body.Flags |= KinematicCollisionFlags.InFluid;
        Vector3 before = body.Position;
        Assert.False(MobilePlatformRider.TryStepOnPlatform(island.Body, new FlatGround(), ref body, in input, ref ride));
        Assert.False(ride.Carried); // in water: the carry ends
        Assert.Equal(before, body.Position);
    }

    [Fact]
    public void GameObstacleField_SeesTheTerrainAndTheAnchoredIslands()
    {
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var field = new SeededSkyObstacleField(strat);
        Assert.Equal(Math.Max(strat.GetSurfaceElevation(10, 20), strat.SeaLevelY) + 1, field.GroundTopY(10, 20));
        Assert.True(SkyArchipelagoGenerator.TryGetAnchoredIsland(TestSeed, 0, 0, out SkyIslandShape s) || SkyArchipelagoGenerator.TryGetAnchoredIsland(TestSeed, 1, 0, out s));
        int cx = (int)MathF.Floor(s.CenterX), cz = (int)MathF.Floor(s.CenterZ);
        Assert.True(field.AnchoredIslandOverlaps(cx, cz, (int)s.TopY - 1, (int)s.TopY));
        Assert.False(field.AnchoredIslandOverlaps(cx, cz, (int)s.TopY + 40, (int)s.TopY + 50));
    }
}
