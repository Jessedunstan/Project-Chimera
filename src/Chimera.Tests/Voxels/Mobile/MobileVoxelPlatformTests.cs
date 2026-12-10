namespace Chimera.Tests.Voxels.Mobile;

using System;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Xunit;
using Xunit.Abstractions;

public class MobileVoxelPlatformTests
{
    private static readonly MobilePlatformSettings Settings = MobilePlatformSettings.Default;
    private static readonly Voxel Oak = Voxel.CreateArchitectural(MaterialId.WoodOak);
    private static readonly Voxel Granite = Voxel.CreateArchitectural(MaterialId.RockGranite);
    private const float WaterDensity = 1000f; // kg/m³, SI

    private readonly ITestOutputHelper _output;

    public MobileVoxelPlatformTests(ITestOutputHelper output) => _output = output;

    /// <summary>Test world: solid rock below <c>floorY</c>, water up to <c>waterTop</c>, air above, an optional cliff at x ≥ cliffX.</summary>
    private sealed class TestWorld : IVoxelVolume
    {
        private static readonly Voxel Rock = Voxel.CreateSolid(MaterialId.RockGranite);
        private static readonly Voxel Water = Voxel.CreateFluid(MaterialId.LiquidWater);
        private readonly int _floorY, _waterTop, _cliffX;

        public TestWorld(int floorY, int waterTop, int cliffX = int.MaxValue)
        {
            _floorY = floorY;
            _waterTop = waterTop;
            _cliffX = cliffX;
        }

        public Voxel GetVoxel(int x, int y, int z)
        {
            if (y < _floorY || x >= _cliffX) return Rock;
            if (y < _waterTop) return Water;
            return Voxel.Air;
        }
    }

    private static MobileVoxelPlatform SolidOakBlock(int sx, int sy, int sz)
    {
        var p = new MobileVoxelPlatform(sx, sy, sz, in Settings);
        p.Fill(0, 0, 0, sx - 1, sy - 1, sz - 1, in Oak);
        return p;
    }

    /// <summary>Open boat: a floor at y = 0 and a wall ring up to <paramref name="wallTop"/>.</summary>
    private static MobileVoxelPlatform OpenBoat(int sx, int wallTop, int sz, in Voxel material)
    {
        var p = new MobileVoxelPlatform(sx, wallTop + 1, sz, in Settings);
        p.Fill(0, 0, 0, sx - 1, 0, sz - 1, in material);
        p.Fill(0, 1, 0, sx - 1, wallTop, 0, in material);
        p.Fill(0, 1, sz - 1, sx - 1, wallTop, sz - 1, in material);
        p.Fill(0, 1, 0, 0, wallTop, sz - 1, in material);
        p.Fill(sx - 1, 1, 0, sx - 1, wallTop, sz - 1, in material);
        return p;
    }

    [Fact]
    public void Transform_WorldToLocal_RoundTrips()
    {
        var p = new MobileVoxelPlatform(16, 8, 16, in Settings)
        {
            Position = new Vector3(123.25f, -7.5f, 991.0f),
            Orientation = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(0.7f, 0.2f, -0.31f)),
        };
        for (int i = 0; i < 50; i++)
        {
            var local = new Vector3(i * 0.37f, (i % 7) * 1.1f, 15f - i * 0.29f);
            Vector3 back = p.WorldToLocal(p.LocalToWorld(local));
            Assert.True(Vector3.Distance(local, back) < 1e-3f, $"round trip error {Vector3.Distance(local, back)} at {local}");
            Vector3 dir = Vector3.Normalize(new Vector3(1f, i, -2f));
            Assert.True(Vector3.Distance(dir, p.WorldDirectionToLocal(p.LocalDirectionToWorld(dir))) < 1e-5f);
        }
    }

    [Fact]
    public void Edits_LocalGridOnly_MassComAndInertia_EqualFullRecompute()
    {
        var p = OpenBoat(10, 3, 12, in Oak);
        p.Fill(2, 1, 2, 4, 1, 5, in Granite);      // ballast on the floor
        p.SetVoxel(9, 3, 11, Voxel.Air);           // remove a wall top voxel
        p.SetVoxel(5, 0, 6, Voxel.Air);            // hull breach
        p.SetVoxel(7, 2, 3, in Granite);           // a block built on the deck

        p.RecomputeMassPropertiesFull(out float mass, out Vector3 com, out Matrix4x4 inertia);
        Assert.Equal(mass, p.MassKg, 1e-3f * mass);
        Assert.True(Vector3.Distance(com, p.CenterOfMassLocal) < 1e-4f);
        Assert.True(MathF.Abs(inertia.M11 - p.InertiaLocal.M11) < 1e-4f * inertia.M11);
        Assert.True(MathF.Abs(inertia.M22 - p.InertiaLocal.M22) < 1e-4f * inertia.M22);
        Assert.True(MathF.Abs(inertia.M33 - p.InertiaLocal.M33) < 1e-4f * inertia.M33);
        Assert.True(MathF.Abs(inertia.M12 - p.InertiaLocal.M12) < 1e-4f * inertia.M11);
        Assert.True(MathF.Abs(inertia.M13 - p.InertiaLocal.M13) < 1e-4f * inertia.M11);
        Assert.True(MathF.Abs(inertia.M23 - p.InertiaLocal.M23) < 1e-4f * inertia.M11);

        // Law X: m = Σ V·ρ with V = 1 m³ for each voxel.
        int oak = 0, granite = 0;
        for (int y = 0; y < p.SizeY; y++)
            for (int z = 0; z < p.SizeZ; z++)
                for (int x = 0; x < p.SizeX; x++)
                {
                    Voxel v = p.GetVoxel(x, y, z);
                    if (v.Material == MaterialId.WoodOak) oak++;
                    else if (v.Material == MaterialId.RockGranite) granite++;
                }
        float expected = oak * MobileVoxelPlatform.DensityOf(MaterialId.WoodOak) + granite * MobileVoxelPlatform.DensityOf(MaterialId.RockGranite);
        Assert.Equal(expected, p.MassKg, 1e-3f * expected);
        Assert.True(MobileVoxelPlatform.DensityOf(MaterialId.WoodOak) > 0f);

        // A solid box has its centre of mass at its middle and the textbook inertia m (b² + c²) / 12.
        var block = SolidOakBlock(4, 2, 6);
        Assert.True(Vector3.Distance(new Vector3(2f, 1f, 3f), block.CenterOfMassLocal) < 1e-4f);
        float m = block.MassKg;
        Assert.Equal(m * (2f * 2f + 6f * 6f) / 12f, block.InertiaLocal.M11, 1e-3f * m);
        Assert.Equal(m * (4f * 4f + 6f * 6f) / 12f, block.InertiaLocal.M22, 1e-3f * m);
    }

    private static Vector3 DeckPose(int tick, out Quaternion q)
    {
        float t = tick / 60f;
        q = Quaternion.CreateFromYawPitchRoll(0.6f * t, 0.05f * MathF.Sin(1.3f * t), 0.04f * MathF.Sin(0.9f * t));
        return new Vector3(40f + 3f * t, 20f + 0.3f * MathF.Sin(2f * t), -10f + 1.5f * t);
    }

    private static void MoveCenteredAt(MobileVoxelPlatform p, Vector3 worldCenter, Quaternion q)
    {
        var localCenter = new Vector3(p.SizeX * 0.5f, 0f, p.SizeZ * 0.5f);
        p.MoveKinematic(worldCenter - Vector3.Transform(localCenter, q), q);
    }

    [Fact]
    public void Rider_OnTranslatingAndRotatingDeck_StaysOnItsCell_For600Ticks()
    {
        var p = new MobileVoxelPlatform(16, 2, 16, in Settings);
        p.Fill(0, 0, 0, 15, 0, 15, in Oak);
        Vector3 c0 = DeckPose(0, out Quaternion q0);
        MoveCenteredAt(p, c0, q0);
        MoveCenteredAt(p, c0, q0);

        var rider = new KinematicBodyState(p.LocalToWorld(new Vector3(12.5f, 1.2f, 4.5f)), new Vector3(0.3f, 0.9f, 0.3f));
        var idle = KinematicInput.Idle;
        for (int i = 0; i < 30; i++) MobilePlatformRider.Step(p, ref rider, in idle, Settings.GravityMs2);
        Assert.True(rider.IsGrounded);

        for (int tick = 1; tick <= 600; tick++)
        {
            Vector3 c = DeckPose(tick, out Quaternion q);
            MoveCenteredAt(p, c, q);
            MobilePlatformContact contact = MobilePlatformRider.Step(p, ref rider, in idle, Settings.GravityMs2);

            Vector3 local = p.WorldToLocal(rider.Position);
            Assert.True(contact.OnDeck, $"tick {tick}: rider left the deck, local {local}");
            Assert.Equal(12, (int)MathF.Floor(local.X));
            Assert.Equal(4, (int)MathF.Floor(local.Z));
            Assert.True(MathF.Abs(local.Y - 1f) < 0.05f, $"tick {tick}: local height {local.Y}");
            Assert.True(Vector3.Dot(contact.NormalWorld, p.LocalDirectionToWorld(Vector3.UnitY)) > 0.999f);
        }
    }

    [Fact]
    public void Body_CannotPassThroughPlatformWall_FromOutsideOrInside()
    {
        // Floor 16 × 16, wall ring at x, z in {4, 11} (y = 1..3) on a yawed and tilted platform.
        var p = new MobileVoxelPlatform(16, 4, 16, in Settings);
        p.Fill(0, 0, 0, 15, 0, 15, in Oak);
        p.Fill(4, 1, 4, 11, 3, 4, in Oak);
        p.Fill(4, 1, 11, 11, 3, 11, in Oak);
        p.Fill(4, 1, 4, 4, 3, 11, in Oak);
        p.Fill(11, 1, 4, 11, 3, 11, in Oak);
        var q = Quaternion.CreateFromYawPitchRoll(0.5f, 0.03f, 0f);
        MoveCenteredAt(p, new Vector3(100f, 30f, 100f), q);
        MoveCenteredAt(p, new Vector3(100f, 30f, 100f), q);

        var half = new Vector3(0.3f, 0.9f, 0.3f);
        Vector3 localPlusX = p.LocalDirectionToWorld(Vector3.UnitX);
        var towardPlusX = new KinematicInput(new Vector2(localPlusX.X, localPlusX.Z), false);
        var towardMinusX = new KinematicInput(new Vector2(-localPlusX.X, -localPlusX.Z), false);

        var outside = new KinematicBodyState(p.LocalToWorld(new Vector3(1.5f, 1.05f, 7.5f)), half);
        var inside = new KinematicBodyState(p.LocalToWorld(new Vector3(8.0f, 1.05f, 7.5f)), half);
        bool outsideBlocked = false, insideBlocked = false;
        for (int tick = 0; tick < 180; tick++)
        {
            // The platform also yaws while the bodies push on the walls.
            Quaternion qt = Quaternion.CreateFromYawPitchRoll(0.5f + tick * 0.004f, 0.03f, 0f);
            MoveCenteredAt(p, new Vector3(100f + tick * 0.02f, 30f, 100f), qt);
            outsideBlocked |= MobilePlatformRider.Step(p, ref outside, in towardPlusX, Settings.GravityMs2).Blocked;
            insideBlocked |= MobilePlatformRider.Step(p, ref inside, in towardMinusX, Settings.GravityMs2).Blocked;

            Vector3 lo = p.WorldToLocal(outside.Position), li = p.WorldToLocal(inside.Position);
            Assert.False(AabbVoxelCollider.Overlaps(p, Aabb.FromFeetCenter(lo, half * 0.98f)), $"tick {tick}: outside body inside a wall at {lo}");
            Assert.False(AabbVoxelCollider.Overlaps(p, Aabb.FromFeetCenter(li, half * 0.98f)), $"tick {tick}: inside body inside a wall at {li}");
            Assert.True(lo.X < 4f, $"tick {tick}: outside body passed the wall, x = {lo.X}");
            Assert.True(li.X > 5f, $"tick {tick}: inside body passed the wall, x = {li.X}");
        }
        Assert.True(outsideBlocked);
        Assert.True(insideBlocked);
    }

    private static float RunToRest(MobileVoxelPlatform p, IVoxelVolume world, int ticks, Vector3 localProbe)
    {
        for (int i = 0; i < ticks; i++) MobilePlatformDynamics.Step(p, world, in Settings);
        return p.LocalToWorld(localProbe).Y;
    }

    [Fact]
    public void Platform_DroppedInWater_RestsAtArchimedesDraft()
    {
        const int waterTop = 40;
        var world = new TestWorld(floorY: 0, waterTop: waterTop);
        var p = SolidOakBlock(16, 8, 16);
        p.Position = new Vector3(-8f, waterTop + 3f, -8f);
        p.BeginTick();

        float bottom = RunToRest(p, world, 1800, new Vector3(8f, 0f, 8f));

        // Archimedes: ρ_w · A · d = m  →  d = m / (ρ_w · A).
        float draft = p.MassKg / (WaterDensity * 16f * 16f);
        float measured = waterTop - bottom;
        _output.WriteLine($"mass {p.MassKg:F0} kg, Archimedes draft {draft:F4} m, measured {measured:F4} m");
        // The model is exact at rest. 0.02 m covers the damped heave left after 30 s (ζ ≈ 0.45 → e^-17 of the
        // first 3 m drop) and float32 rounding of positions near y = 40.
        Assert.Equal(draft, measured, 0.02f);
        Assert.True(MathF.Abs(p.Orientation.W) > 0.9999f, $"block tilted: {p.Orientation}");
        Assert.True(p.LinearVelocity.Length() < 0.01f);
    }

    [Fact]
    public void Platform_HullBreachBelowWaterline_SitsLower()
    {
        const int waterTop = 30;
        var world = new TestWorld(floorY: 0, waterTop: waterTop);
        var p = OpenBoat(6, 4, 6, in Oak);
        p.Position = new Vector3(0f, waterTop + 1f, 0f);
        p.BeginTick();
        var probe = new Vector3(3f, 0f, 3f);

        float before = waterTop - RunToRest(p, world, 1800, probe);
        float expectedBefore = p.MassKg / (WaterDensity * 36f);
        Assert.Equal(expectedBefore, before, 0.03f);

        Assert.True(p.SetVoxel(2, 0, 2, Voxel.Air)); // the hole is 1 m below the 2.3 m waterline
        float after = waterTop - RunToRest(p, world, 2400, probe);
        float expectedAfter = p.MassKg / (WaterDensity * 35f);
        _output.WriteLine($"draft before {before:F4} m (Archimedes {expectedBefore:F4}), after breach {after:F4} m (Archimedes {expectedAfter:F4})");
        Assert.True(after > before + 0.02f, $"breached hull does not sit lower: {before} → {after}");
        Assert.Equal(expectedAfter, after, 0.03f);
    }

    [Fact]
    public void Platform_CannotPassThroughCliff()
    {
        const int ground = 10, cliffX = 40;
        var world = new TestWorld(floorY: ground, waterTop: ground, cliffX: cliffX);
        var p = SolidOakBlock(16, 8, 16);
        p.Position = new Vector3(2f, ground + 2f, 0f);
        p.LinearVelocity = new Vector3(12f, 0f, 0f);
        p.BeginTick();

        bool hitCliff = false, landed = false;
        for (int i = 0; i < 600; i++)
        {
            MobilePlatformStepFlags f = MobilePlatformDynamics.Step(p, world, in Settings);
            hitCliff |= (f & MobilePlatformStepFlags.TerrainContactX) != 0;
            landed |= (f & MobilePlatformStepFlags.TerrainContactY) != 0;
            Assert.False(MobilePlatformDynamics.HullOverlapsWorld(p, world, p.Position, p.Orientation));
            Assert.True(p.Position.X + 16f <= cliffX + 0.01f, $"tick {i}: hull passed the cliff, max x {p.Position.X + 16f}");
            Assert.True(p.Position.Y >= ground - 0.01f, $"tick {i}: hull passed the ground, y {p.Position.Y}");
        }
        Assert.True(hitCliff);
        Assert.True(landed);
        Assert.True(cliffX - (p.Position.X + 16f) < 0.5f, "the hull stops at the cliff face");
    }

    [Fact]
    public void Step_IsDeterministic()
    {
        static (Vector3, Quaternion, Vector3) Run()
        {
            var world = new TestWorld(floorY: 0, waterTop: 30);
            var p = OpenBoat(8, 3, 6, in Oak);
            p.SetVoxel(2, 0, 1, Voxel.Air);
            p.Position = new Vector3(1f, 33f, 2f);
            p.LinearVelocity = new Vector3(1f, 0f, -0.5f);
            p.AngularVelocity = new Vector3(0.1f, 0.2f, -0.05f);
            p.BeginTick();
            for (int i = 0; i < 900; i++) MobilePlatformDynamics.Step(p, world, in Settings);
            return (p.Position, p.Orientation, p.AngularVelocity);
        }

        var a = Run();
        var b = Run();
        Assert.Equal(a.Item1, b.Item1);
        Assert.Equal(a.Item2, b.Item2);
        Assert.Equal(a.Item3, b.Item3);
    }

    [Fact]
    public void Step_16x8x16_PlatformAndRider_DoNotAllocate()
    {
        var world = new TestWorld(floorY: 0, waterTop: 40);
        var p = SolidOakBlock(16, 8, 16);
        p.Position = new Vector3(0f, 41f, 0f);
        p.BeginTick();
        var rider = new KinematicBodyState(p.LocalToWorld(new Vector3(8.5f, 8.05f, 8.5f)), new Vector3(0.3f, 0.9f, 0.3f));
        var walk = new KinematicInput(new Vector2(0.3f, 0.1f), false);

        for (int i = 0; i < 60; i++)
        {
            MobilePlatformDynamics.Step(p, world, in Settings);
            MobilePlatformRider.Step(p, ref rider, in walk, Settings.GravityMs2);
        }

        const int ticks = 600;
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < ticks; i++)
        {
            MobilePlatformDynamics.Step(p, world, in Settings);
            MobilePlatformRider.Step(p, ref rider, in walk, Settings.GravityMs2);
        }
        long elapsed = Stopwatch.GetTimestamp() - start;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        double msPerTick = elapsed * 1000.0 / Stopwatch.Frequency / ticks;
        _output.WriteLine($"16x8x16 platform + 1 rider: {msPerTick:F4} ms per tick ({p.BuoyancySampleCount} buoyancy samples, {p.ContactPointCount} contact points)");
        Assert.Equal(0, allocated);
        Assert.InRange(p.BuoyancySampleCount, 16, 32);
    }
}
