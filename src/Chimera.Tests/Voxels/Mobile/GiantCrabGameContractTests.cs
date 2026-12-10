namespace Chimera.Tests.Voxels.Mobile;

using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Chimera.Narrative;
using Xunit;

/// <summary>Contracts that the Godot crab wiring uses: the published pose copy, the deck builder and the hand-over rule.</summary>
public class GiantCrabGameContractTests
{
    private sealed class FlatGround : IVoxelVolume
    {
        private static readonly Voxel Rock = Voxel.CreateSolid(MaterialId.RockGranite);
        public Voxel GetVoxel(int x, int y, int z) => y < 50 + (x >> 4) ? Rock : Voxel.Air;
    }

    private static NomadRouteFollower NewNomad(IVoxelVolume world)
    {
        MobilePlatformSettings ps = MobilePlatformSettings.Default;
        GiantCrabSettings cs = GiantCrabSettings.Default;
        MobileVoxelPlatform deck = GiantCrabWalker.BuildDeck(16, 12, in ps);
        var crab = new GiantCrabWalker(deck, in cs, world, new Vector3(40f, 60f, 40f), 0.3f);
        return new NomadRouteFollower(crab, world, 0x3249654F4F44954UL, NomadRouteSettings.Default);
    }

    [Fact]
    public void BuildDeck_IsRealVoxels_WithRailAndBoardingGap()
    {
        MobileVoxelPlatform deck = GiantCrabWalker.BuildDeck(16, 12, MobilePlatformSettings.Default);
        Assert.Equal(MaterialId.Bone, deck.GetVoxel(5, 0, 5).Material);
        Assert.Equal(MaterialId.WoodOak, deck.GetVoxel(5, 1, 5).Material);
        Assert.True(deck.GetVoxel(0, 2, 5).IsSolid);       // side rail
        Assert.True(deck.GetVoxel(7, 2, 0).IsAir);         // boarding gap
        Assert.True(deck.GetVoxel(8, 2, 0).IsAir);
        Assert.True(deck.GetVoxel(5, 2, 5).IsAir);         // walkable floor top
        deck.RecomputeMassPropertiesFull(out float mass, out _, out _);
        Assert.Equal(mass, deck.MassKg, 1e-3f * mass);
        int version = deck.EditVersion;
        deck.SetVoxel(5, 2, 5, Voxel.CreateArchitectural(MaterialId.WoodOak));
        Assert.Equal(version + 1, deck.EditVersion);
    }

    [Fact]
    public void PublishedPose_IsAWholeCopy_OfTheCrabAndRoute()
    {
        var world = new FlatGround();
        NomadRouteFollower nomad = NewNomad(world);
        for (int i = 0; i < 200; i++) nomad.Step(world);

        var published = new PublishedValue<GiantCrabPose>();
        Assert.False(published.TryRead(out _));
        published.Publish(GiantCrabPose.Capture(nomad, 200));
        nomad.Step(world); // the live engine moves on; the copy does not

        Assert.True(published.TryRead(out GiantCrabPose pose));
        Assert.Equal(200UL, pose.Tick);
        Assert.Equal(nomad.Crab.LegCount, pose.LegCount);
        Assert.NotEqual(nomad.Crab.Deck.Position, pose.DeckPosition);
        Assert.True(pose.MassKg > 0f);
        Assert.True(pose.Speed > 0f);
        for (int i = 0; i < pose.LegCount; i++)
        {
            Assert.True(Vector3.Distance(pose.Hips[i], pose.Feet[i]) < 2f * pose.LegLength, $"leg {i} is longer than possible");
            if (pose.IsPlanted(i)) Assert.True(world.GetVoxel((int)MathF.Floor(pose.Feet[i].X), (int)pose.Feet[i].Y - 1, (int)MathF.Floor(pose.Feet[i].Z)).IsSolid);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 0; t < 300; t++)
        {
            nomad.Step(world);
            published.Publish(GiantCrabPose.Capture(nomad, t));
            published.TryRead(out _);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void HandOver_IsNearPlatform_InsideExpandedBoundsOnly()
    {
        MobileVoxelPlatform deck = GiantCrabWalker.BuildDeck(16, 12, MobilePlatformSettings.Default);
        deck.Position = new Vector3(100f, 70f, 100f);
        deck.Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.8f);
        float margin = AabbVoxelCollider.StepHeight;

        Assert.True(MobilePlatformRider.IsNearPlatform(deck, deck.LocalToWorld(new Vector3(8f, 2f, 6f)), margin));      // on the deck
        Assert.True(MobilePlatformRider.IsNearPlatform(deck, deck.LocalToWorld(new Vector3(-0.5f, 2f, 6f)), margin));   // at the edge
        Assert.False(MobilePlatformRider.IsNearPlatform(deck, deck.LocalToWorld(new Vector3(-2f, 2f, 6f)), margin));    // walked off
        Assert.False(MobilePlatformRider.IsNearPlatform(deck, deck.LocalToWorld(new Vector3(8f, -6f, 6f)), margin));    // on the ground under the crab
        Assert.True(MobilePlatformRider.IsNearPlatform(deck, deck.LocalToWorld(new Vector3(8f, 3.5f, 6f)), margin));    // jumping onto the deck

        // Walking off the deck edge: the rider leaves the bounds, then the world collider takes over (it falls).
        var body = new KinematicBodyState(deck.LocalToWorld(new Vector3(8.5f, 2.01f, 6.5f)), new Vector3(0.3f, 0.9f, 0.3f));
        deck.BeginTick();
        Vector3 dirWorld = deck.LocalDirectionToWorld(Vector3.UnitX);
        var walk = new KinematicInput(new Vector2(dirWorld.X, dirWorld.Z), false);
        int ticks = 0;
        while (MobilePlatformRider.IsNearPlatform(deck, body.Position, margin) && ticks < 600)
        {
            deck.BeginTick();
            MobilePlatformRider.Step(deck, ref body, in walk, 9.81f);
            ticks++;
        }
        Assert.True(ticks < 600, "the rider never left the deck bounds");
        Assert.False(body.IsGrounded); // past the edge there is no deck under the rider
    }
}
