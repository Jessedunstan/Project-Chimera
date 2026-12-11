using System;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Ecology;

/// <summary>
/// The food route of a possessed creature on the real TEST SEED terrain (3249654f4f44954): the voxels of the running game,
/// saved by the possession proof. The White Lizard hunts the CavernQuadruped with the player's steering (walk at the
/// waypoint, jump at a wall). After the climb from (463, 62, -352) the old cell route sent the body at a 1 m voxel edge
/// beside the smooth natural surface (455.8, 67.6, -351.6) that the collider does not climb from there, for ever.
/// </summary>
public class CreaturePossessionSeedTerrainTests
{
    private const int WhiteSlot = 1;
    private static readonly Vector3 QuadrupedSpawn = new(451.7f, 67.0f, -346.3f);   // slot 3 of the game (proof log)

    private readonly ITestOutputHelper _out;
    public CreaturePossessionSeedTerrainTests(ITestOutputHelper output) => _out = output;

    /// <summary>
    /// The voxels of the running game around the hunt (shelter, machinery and den structures included), saved by the
    /// possession proof: x 430..489, y 40..79, z -375..-320. Outside the box: rock below y 40, air above.
    /// </summary>
    private sealed class GameVoxelBox : IVoxelVolume
    {
        private readonly int _x0, _y0, _z0, _sx, _sy, _sz;
        private readonly Voxel[] _v;
        private static readonly Voxel Rock = Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.RockGranite);

        public GameVoxelBox(string path)
        {
            using var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
            using var br = new BinaryReader(gz);
            _x0 = br.ReadInt32(); _y0 = br.ReadInt32(); _z0 = br.ReadInt32();
            _sx = br.ReadInt32(); _sy = br.ReadInt32(); _sz = br.ReadInt32();
            _v = new Voxel[_sx * _sy * _sz];
            Span<byte> bytes = MemoryMarshal.AsBytes(_v.AsSpan());
            int read = 0;
            while (read < bytes.Length)
            {
                int n = br.Read(bytes[read..]);
                Assert.True(n > 0, "the voxel box fixture ends early");
                read += n;
            }
        }

        public Voxel GetVoxel(int x, int y, int z)
        {
            int lx = x - _x0, ly = y - _y0, lz = z - _z0;
            if (ly < 0) return Rock;
            if (lx < 0 || lz < 0 || lx >= _sx || ly >= _sy || lz >= _sz) return Voxel.Air;
            return _v[(((ly * _sz) + lz) * _sx) + lx];
        }
    }

    private static string FixturePath()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Chimera.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Path.Combine(dir, "src", "Chimera.Tests", "Ecology", "Fixtures", "test_seed_white_lizard_hunt_box.bin.gz");
    }

    private static CreatureAgent[] Agents(Vector3 lizardFeet) => new[]
    {
        new CreatureAgent
        {
            EntityId = 104, SpeciesId = (ushort)CreatureSpeciesId.CavernQuadruped, Trophic = TrophicLevel.SecondaryConsumer,
            Position = QuadrupedSpawn, BodySizeSlider = 0.9f, BaseMassKg = 28.0f, Hunger = 0.4f, IsAlive = true,
        },
        new CreatureAgent
        {
            EntityId = 110, SpeciesId = (ushort)CreatureSpeciesId.WhiteLizard, Trophic = TrophicLevel.ApexPredator,
            Position = lizardFeet, BodySizeSlider = 0.72f, BaseMassKg = 22.0f, Hunger = 0.4f, IsAlive = true,
        },
    };

    /// <summary>
    /// The hunt as the game plays it: the route is planned on the floor every 15 ticks (or when the guard asks), the
    /// player walks at its next waypoint and jumps at a wall. Returns the ticks to the meal, or -1 at the time limit.
    /// </summary>
    private int Hunt(IVoxelVolume world, GeologicalStratigraphyGenerator strata, Vector3 start, bool oldRoute, int maxTicks, out string trace)
    {
        CreatureAgent[] agents = Agents(start);
        var p = new CreaturePossession(CreaturePossessionSettings.Default);
        p.Begin(WhiteSlot, in agents[WhiteSlot], new PossessionLineage(0.72f, -0.053f, -0.5f, 0.5f, 77UL), new Vector3(0.85f));
        var body = new KinematicBodyState(start, new Vector3(0.35f, 0.30f, 0.35f));
        FoodRoute route = default;
        var log = new System.Text.StringBuilder();
        for (int tick = 0; tick < maxTicks; tick++)
        {
            bool onFloor = body.IsGrounded || body.InFluid;
            if (tick == 0 || p.RouteReplanRequested || (onFloor && tick % 15 == 0))
            {
                route = oldRoute ? p.FindFood(world, in body, agents, strata) : p.PlanFood(world, in body, agents, strata);
            }
            if (tick % 180 == 0) log.Append($"t{tick / 60}s ({body.Position.X:F1},{body.Position.Y:F1},{body.Position.Z:F1}) route {route.PreyIndex}/{route.PathCells}/{route.FailedPlans}; ");
            Vector2 dir = Vector2.Zero;
            if (route.PreyIndex >= 0)
            {
                var d = new Vector2(route.NextWaypoint.X - body.Position.X, route.NextWaypoint.Z - body.Position.Z);
                if (d.LengthSquared() > 0f) dir = Vector2.Normalize(d);
            }
            bool jump = (body.IsGrounded || body.InFluid) && (body.HitWallX || body.HitWallZ);
            int eaten = p.Step(world, ref body, agents, new PossessionIntent(dir, jump, false, true), strata);
            if (eaten >= 0)
            {
                trace = log.ToString();
                return tick;
            }
        }
        trace = log.ToString() + $"end ({body.Position.X:F1},{body.Position.Y:F1},{body.Position.Z:F1}) route {route.PreyIndex}/{route.PathCells}/{route.FailedPlans}";
        return -1;
    }

    [Theory]
    [InlineData(452.237f, 67.0f, -345.763f, true)] // the game proof: the box face on the wall of the next column
    [InlineData(0f, 0f, 0f, false)]                 // every standing spot of the slope around the prey
    public void AdaptSize_OnTheSlopeAroundThePrey_TheLiveBoxGrows(float gameX, float gameY, float gameZ, bool gameSpot)
    {
        // The proof eats on the natural slope around the CavernQuadruped, adapts the size and stands still: the live
        // collision box must follow the gene there (a 1 cm wider box beside a slope voxel is no growth into rock).
        var strata = new GeologicalStratigraphyGenerator(WorldConfig.HashSeed("3249654f4f44954"));
        var world = new GameVoxelBox(FixturePath());
        int spots = 0;
        var refused = new System.Text.StringBuilder();
        for (float x = 450.5f; x <= 457.0f; x += 0.25f)
        {
            for (float z = -351.0f; z <= -343.0f; z += 0.25f)
            {
                var drop = gameSpot ? new Vector3(gameX, gameY, gameZ) : new Vector3(x, 75.0f, z);
                CreatureAgent[] agents = Agents(drop);
                var p = new CreaturePossession(CreaturePossessionSettings.Default);
                p.Begin(WhiteSlot, in agents[WhiteSlot], new PossessionLineage(0.72f, -0.053f, -0.5f, 0.5f, 77UL), new Vector3(0.85f));
                agents[0].IsAlive = false; // the prey comes when the body stands
                var body = new KinematicBodyState(drop, new Vector3(0.235f, 0.2f, 0.235f));
                for (int t = 0; t < 240 && !gameSpot; t++) p.Step(world, ref body, agents, default, strata);
                if (gameSpot) body.Flags = KinematicCollisionFlags.Grounded;
                if (!body.IsGrounded || body.InFluid) continue;
                agents[0].IsAlive = true;
                agents[0].Position = body.Position;
                if (p.Step(world, ref body, agents, default, strata) < 0) continue;
                Assert.Equal(AdaptOutcome.Adapted, p.TryAdaptBodySize(+1));
                for (int t = 0; t < 10; t++) p.Step(world, ref body, agents, default, strata);
                spots++;
                if (body.HalfExtents != p.Profile.HalfExtents) refused.Append($"({body.Position.X:F2},{body.Position.Y:F2},{body.Position.Z:F2}) ");
                if (gameSpot) break;
            }
            if (gameSpot) break;
        }
        _out.WriteLine($"{spots} standing spots, growth refused at: {refused}");
        Assert.True(spots > (gameSpot ? 0 : 100), $"only {spots} standing spots");
        Assert.True(refused.Length == 0, $"the box did not grow at {refused}");
    }

    [Theory]
    [InlineData(463.0f, 58.0f, -341.0f)] // the game spawn of the White Lizard
    [InlineData(463.2f, 62.0f, -351.6f)] // the voxel edge beside the smooth surface where the old route swung
    public void PlanFood_OnTheGameTerrain_TheWhiteLizardEats_WhereTheOldRouteGotStuck(float x, float y, float z)
    {
        var strata = new GeologicalStratigraphyGenerator(WorldConfig.HashSeed("3249654f4f44954"));
        var world = new GameVoxelBox(FixturePath());
        var start = new Vector3(x, y, z);
        const int limitTicks = 150 * 60; // the proof's time limit

        int oldTicks = Hunt(world, strata, start, oldRoute: true, limitTicks, out string oldTrace);
        int newTicks = Hunt(world, strata, start, oldRoute: false, limitTicks, out string newTrace);
        _out.WriteLine($"old route: {(oldTicks >= 0 ? $"ate after {oldTicks / 60f:F1} s" : "no meal")} | {oldTrace}");
        _out.WriteLine($"new route: {(newTicks >= 0 ? $"ate after {newTicks / 60f:F1} s" : "no meal")} | {newTrace}");

        Assert.True(oldTicks < 0, "the old cell route was expected to get stuck on this terrain");
        Assert.True(newTicks >= 0, $"no meal in {limitTicks / 60} s: {newTrace}");
    }
}
