namespace Chimera.Tests.Voxels.Mobile;

using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Xunit;
using Xunit.Abstractions;

public class GiantCrabWalkerTests
{
    private static readonly MobilePlatformSettings PlatformSettings = MobilePlatformSettings.Default;
    private static readonly GiantCrabSettings CrabSettings = GiantCrabSettings.Default;
    private static readonly Voxel Oak = Voxel.CreateArchitectural(MaterialId.WoodOak);

    private readonly ITestOutputHelper _output;

    public GiantCrabWalkerTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// Generated sloped voxel terrain: a ramp along X with two seeded sine swells. Solid below the height, air above.
    /// </summary>
    private sealed class SlopedTerrain : IVoxelVolume
    {
        private static readonly Voxel Rock = Voxel.CreateSolid(MaterialId.RockGranite);
        private readonly float _phaseX, _phaseZ;

        public SlopedTerrain(ulong seed)
        {
            // SplitMix64 step: two phases from the seed.
            ulong z = seed + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            _phaseX = (z & 0xFFFF) / 65535f * MathF.Tau;
            _phaseZ = ((z >> 16) & 0xFFFF) / 65535f * MathF.Tau;
        }

        public int Height(int x, int z) => 20 + (int)MathF.Floor(0.2f * x + 2f * MathF.Sin(0.11f * x + _phaseX) + 1.5f * MathF.Sin(0.13f * z + _phaseZ));

        public Voxel GetVoxel(int x, int y, int z) => y < Height(x, z) ? Rock : Voxel.Air;
    }

    private static GiantCrabWalker NewCrab(SlopedTerrain world, Vector2 startXZ, Vector2 goalXZ)
    {
        var deck = new MobileVoxelPlatform(16, 2, 12, in PlatformSettings);
        deck.Fill(0, 0, 0, 15, 0, 11, in Oak);
        float legLength = CrabSettings.LegLengthRatio * deck.SizeX;
        var startHip = new Vector3(startXZ.X, world.Height((int)startXZ.X, (int)startXZ.Y) + legLength, startXZ.Y);
        float heading = MathF.Atan2(goalXZ.X - startXZ.X, goalXZ.Y - startXZ.Y);
        return new GiantCrabWalker(deck, in CrabSettings, world, startHip, heading);
    }

    [Fact]
    public void Crab_WalksAtoB_OnSlope_FeetOnSolidTops_TiltBounded_RiderArrives()
    {
        var world = new SlopedTerrain(seed: 0x3249654F4F44954UL);
        var a = new Vector2(20f, 20f);
        var b = new Vector2(70f, 60f);
        GiantCrabWalker crab = NewCrab(world, a, b);
        MobileVoxelPlatform deck = crab.Deck;

        var rider = new KinematicBodyState(deck.LocalToWorld(new Vector3(8.5f, 1.05f, 6.5f)), new Vector3(0.3f, 0.9f, 0.3f));
        var idle = KinematicInput.Idle;
        for (int i = 0; i < 30; i++)
        {
            crab.Step(world);
            MobilePlatformRider.Step(deck, ref rider, in idle, CrabSettings.GravityMs2);
        }
        Assert.True(rider.IsGrounded);

        crab.SetGoal(new Vector3(b.X, 0f, b.Y));
        int ticks = 0, plantedChecks = 0;
        float maxTilt = 0f;
        while (!crab.Arrived && ticks < 3600)
        {
            crab.Step(world);
            MobilePlatformContact contact = MobilePlatformRider.Step(deck, ref rider, in idle, CrabSettings.GravityMs2);
            ticks++;

            Assert.True(contact.OnDeck, $"tick {ticks}: the rider left the deck");
            Assert.False(MobilePlatformDynamics.HullOverlapsWorld(deck, world, deck.Position, deck.Orientation), $"tick {ticks}: the deck is inside the terrain");
            maxTilt = MathF.Max(maxTilt, crab.DeckTiltRadians);
            Assert.True(crab.DeckTiltRadians <= CrabSettings.MaxDeckTiltRadians + 1e-3f, $"tick {ticks}: deck tilt {crab.DeckTiltRadians}");

            ReadOnlySpan<Vector3> feet = crab.Feet;
            int planted = 0;
            for (int i = 0; i < feet.Length; i++)
            {
                if (!crab.IsPlanted(i)) continue;
                planted++;
                plantedChecks++;
                Vector3 f = feet[i];
                int fx = (int)MathF.Floor(f.X), fy = (int)MathF.Round(f.Y), fz = (int)MathF.Floor(f.Z);
                Assert.Equal(fy, f.Y, 1e-4f);
                Assert.True(world.GetVoxel(fx, fy - 1, fz).IsSolid, $"tick {ticks}: foot {i} is not on a solid voxel at {f}");
                Assert.False(world.GetVoxel(fx, fy, fz).IsSolid, $"tick {ticks}: foot {i} is inside a solid voxel at {f}");
            }
            Assert.True(planted >= 3, $"tick {ticks}: only {planted} feet planted");
        }

        var end = new Vector2(crab.BodyCenter.X, crab.BodyCenter.Z);
        Vector3 riderLocal = deck.WorldToLocal(rider.Position);
        _output.WriteLine($"arrived after {ticks} ticks, leg {crab.LegLength:F2} m, stride {crab.StrideLength:F2} m, speed {crab.Speed:F2} m/s, max tilt {maxTilt * 180f / MathF.PI:F1} deg, {plantedChecks} planted-foot checks, rider local {riderLocal}");
        Assert.True(crab.Arrived, $"crab did not arrive in {ticks} ticks, at {end}");
        Assert.True(Vector2.Distance(end, b) <= crab.ArrivalRadius + 1e-3f);
        Assert.True(world.Height(70, 60) != world.Height(20, 20), "the route must climb or descend");
        Assert.Equal(8, (int)MathF.Floor(riderLocal.X));
        Assert.Equal(6, (int)MathF.Floor(riderLocal.Z));
        Assert.True(Vector2.Distance(new Vector2(rider.Position.X, rider.Position.Z), b) < crab.ArrivalRadius + 10f, "the rider arrives with the crab");
    }

    [Fact]
    public void Crab_GaitScalesWithDeckSize()
    {
        var world = new SlopedTerrain(seed: 7);
        var small = new MobileVoxelPlatform(8, 2, 8, in PlatformSettings);
        small.Fill(0, 0, 0, 7, 0, 7, in Oak);
        var large = new MobileVoxelPlatform(32, 2, 16, in PlatformSettings);
        large.Fill(0, 0, 0, 31, 0, 15, in Oak);
        var s = new GiantCrabWalker(small, in CrabSettings, world, new Vector3(30f, 40f, 30f), 0f);
        var l = new GiantCrabWalker(large, in CrabSettings, world, new Vector3(30f, 40f, 30f), 0f);

        Assert.Equal(4f * s.LegLength, l.LegLength, 1e-3f);
        Assert.Equal(2f * s.Speed, l.Speed, 1e-3f);                // v = √(Fr g L): 4 × L gives 2 × v
        Assert.Equal(4f * s.StrideLength, l.StrideLength, 1e-3f);
    }

    [Fact]
    public void Crab_IsDeterministic_AndDoesNotAllocate()
    {
        static (Vector3 Body, Vector3 Foot0, Quaternion Q) Run(int ticks)
        {
            var world = new SlopedTerrain(seed: 11);
            GiantCrabWalker crab = NewCrab(world, new Vector2(10f, 10f), new Vector2(60f, 30f));
            crab.SetGoal(new Vector3(60f, 0f, 30f));
            for (int i = 0; i < ticks; i++) crab.Step(world);
            return (crab.BodyCenter, crab.Feet[0], crab.Deck.Orientation);
        }

        var r1 = Run(500);
        var r2 = Run(500);
        Assert.Equal(r1.Body, r2.Body);
        Assert.Equal(r1.Foot0, r2.Foot0);
        Assert.Equal(r1.Q, r2.Q);

        var w = new SlopedTerrain(seed: 11);
        GiantCrabWalker c = NewCrab(w, new Vector2(10f, 10f), new Vector2(90f, 30f));
        c.SetGoal(new Vector3(90f, 0f, 30f));
        for (int i = 0; i < 60; i++) c.Step(w);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 600; i++) c.Step(w);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
