namespace Chimera.Tests.Voxels.Mobile;

using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Xunit;

public class NomadRouteFollowerTests
{
    private static readonly Voxel Oak = Voxel.CreateArchitectural(MaterialId.WoodOak);

    /// <summary>Rolling voxel terrain from a seed phase.</summary>
    private sealed class RollingTerrain : IVoxelVolume
    {
        private static readonly Voxel Rock = Voxel.CreateSolid(MaterialId.RockGranite);
        public int Height(int x, int z) => 30 + (int)MathF.Floor(3f * MathF.Sin(0.05f * x + 1.3f) + 2f * MathF.Sin(0.07f * z + 0.4f));
        public Voxel GetVoxel(int x, int y, int z) => y < Height(x, z) ? Rock : Voxel.Air;
    }

    private static NomadRouteFollower NewNomad(RollingTerrain world, ulong seed, in NomadRouteSettings settings)
    {
        var deck = new MobileVoxelPlatform(12, 2, 10, MobilePlatformSettings.Default);
        deck.Fill(0, 0, 0, 11, 0, 9, in Oak);
        GiantCrabSettings crabSettings = GiantCrabSettings.Default;
        float leg = crabSettings.LegLengthRatio * deck.SizeX;
        var crab = new GiantCrabWalker(deck, in crabSettings, world, new Vector3(100f, world.Height(100, 100) + leg, 100f), 0f);
        return new NomadRouteFollower(crab, world, seed, in settings);
    }

    [Fact]
    public void Route_FromSeedAndTerrain_IsDeterministic_AndOnSolidGround()
    {
        var world = new RollingTerrain();
        NomadRouteSettings settings = NomadRouteSettings.Default;
        NomadRouteFollower a = NewNomad(world, 42, in settings);
        NomadRouteFollower b = NewNomad(world, 42, in settings);
        NomadRouteFollower c = NewNomad(world, 43, in settings);

        Assert.Equal(settings.WaypointCount, a.WaypointCount);
        Assert.True(a.Waypoints.SequenceEqual(b.Waypoints));
        Assert.False(a.Waypoints.SequenceEqual(c.Waypoints));
        foreach (Vector3 w in a.Waypoints)
        {
            int x = (int)MathF.Floor(w.X), z = (int)MathF.Floor(w.Z), y = (int)w.Y;
            Assert.Equal(world.Height(x, z), y);
            Assert.True(world.GetVoxel(x, y - 1, z).IsSolid);
        }
    }

    [Fact]
    public void Nomad_WalksBetweenWaypoints_AndStopsToRest_ByNeed()
    {
        var world = new RollingTerrain();
        // Fast fatigue so that a rest stop comes inside the test time.
        var settings = new NomadRouteSettings(waypointCount: 4, legDistanceStrides: 4f, fatiguePerSecond: 0.1f,
            recoveryPerSecond: 0.2f, restThreshold: 0.8f, resumeThreshold: 0.2f);
        NomadRouteFollower nomad = NewNomad(world, 7, in settings);

        bool sawRestWithoutTravel = false;
        for (int tick = 0; tick < 60 * 90; tick++)
        {
            bool wasResting = nomad.IsResting;
            Vector3 before = nomad.Crab.BodyCenter;
            nomad.Step(world);
            Assert.InRange(nomad.Need, 0f, 1f);
            if (wasResting && nomad.IsResting)
            {
                Assert.Equal(before.X, nomad.Crab.BodyCenter.X);
                Assert.Equal(before.Z, nomad.Crab.BodyCenter.Z);
                sawRestWithoutTravel = true;
            }
        }

        Assert.True(nomad.RestStops >= 2, $"rest stops {nomad.RestStops}");
        Assert.True(sawRestWithoutTravel);
        Assert.True(nomad.WaypointsReached >= 2, $"waypoints reached {nomad.WaypointsReached}, skipped {nomad.WaypointsSkipped}, blocked {nomad.Crab.BlockedTicks}, reason {nomad.Crab.LastBlockReason}");
    }

    [Fact]
    public void Nomad_Step_DoesNotAllocate()
    {
        var world = new RollingTerrain();
        NomadRouteFollower nomad = NewNomad(world, 5, NomadRouteSettings.Default);
        for (int i = 0; i < 60; i++) nomad.Step(world);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 600; i++) nomad.Step(world);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
