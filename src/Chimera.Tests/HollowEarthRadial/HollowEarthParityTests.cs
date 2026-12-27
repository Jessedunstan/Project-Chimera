using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.HollowEarthRadial;

public sealed class HollowEarthParityTests
{
    [Fact]
    public void SimulationLoop_SetPlayerStriker_AndRaycastSolidVoxel_WorkTogether()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 26.0f,
            outerRadius: 34.0f);

        var loop = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: -Vector3.UnitY)
        {
            UseSmoothSdf = true
        };

        var customStriker = new StrikerGeometry(
            massKg: 4.2f,
            velocityMs: 12.0f,
            contactAreaMm2: 12.0f,
            sharpnessRatio: 0.85f,
            strikerMaterial: MaterialId.MetalSteel);

        loop.SetPlayerStriker(in customStriker);
        Assert.Equal(4.2f, loop.PlayerStriker.MassKg);
        Assert.Equal(0.85f, loop.PlayerStriker.SharpnessRatio);

        Vector3 eye = loop.PlayerBody.Position + (loop.PlayerBody.Up * 1.3f);
        Vector3 downwardAim = -loop.PlayerBody.Up;
        bool hit = loop.RaycastSolidVoxel(eye, downwardAim, 8.0f, out int hx, out int hy, out int hz, out _, out _, out _);

        Assert.True(hit);
        Assert.True(loop.World.GetVoxel(hx, hy, hz).IsSolid);
    }

    [Fact]
    public void StepPredator_HuntsManaTitanGrazer_AndReducesHungerOnStrike()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 26.0f,
            outerRadius: 34.0f);

        var loop = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: -Vector3.UnitY);
        int grazerIdx = loop.SpawnEntity(HollowEarthEntityRole.ManaTitanGrazer, -Vector3.UnitY, health: 40.0f, massKg: 350.0f);
        int predIdx = loop.SpawnEntity(HollowEarthEntityRole.Predator, Vector3.Normalize(new Vector3(0.04f, -1.0f, 0.0f)), health: 140.0f, massKg: 95.0f);

        Assert.True(grazerIdx >= 0);
        Assert.True(predIdx >= 0);

        // Advance ticks so predator hunger rises and it closes in to strike the ManaTitanGrazer
        for (ulong t = 1; t <= 120; t++)
        {
            loop.Tick(t, HollowEarthPlayerInput.Idle);
        }

        var entities = loop.Entities;
        Assert.True(entities[grazerIdx].Health < 40.0f || entities[grazerIdx].Alive == 0);
    }

    [Fact]
    public void RadialFluidSimulator_DiagonalSlopeSeeking_MovesWaterDownRadialGradient()
    {
        var fluid = new RadialFluidSimulator(
            sphereCenter: Vector3.Zero,
            originX: -8,
            originY: -24,
            originZ: -8,
            sizeX: 17,
            sizeY: 17,
            sizeZ: 17,
            gravitySign: 1.0f);

        // Place solid barrier on cardinal neighbors at (0, -16, 0) so only diagonal (1, -16, 1) is open and higher radius
        fluid.SetSolid(1, -16, 0, MaterialId.RockGranite);
        fluid.SetSolid(-1, -16, 0, MaterialId.RockGranite);
        fluid.SetSolid(0, -16, 1, MaterialId.RockGranite);
        fluid.SetSolid(0, -16, -1, MaterialId.RockGranite);
        fluid.SetSolid(0, -17, 0, MaterialId.RockGranite);

        fluid.AddWater(0, -16, 0, depth: 5);
        int initialVol = fluid.TotalWaterVolume;

        for (ulong t = 1; t <= 10; t++)
        {
            fluid.Step(t);
        }

        Assert.Equal(initialVol, fluid.TotalWaterVolume);
        // Water should have flowed diagonally to (1, -16, 1) or (-1, -16, 1) etc. instead of staying stuck at (0, -16, 0)
        Assert.True(fluid.GetCell(0, -16, 0).WaterDepth < 5);
    }

    [Fact]
    public void FullScaleHollowEarth_GeneratesWaterfallAnchors_AndMultiTierAlienFlora()
    {
        var config = HollowSphereConfig.CreateFullScale(HollowEarthSeedMirror.CanonicalTestSeed);

        var anchors = new HollowWaterfallAnchor[96];
        int wfCount = HollowSphereGenerator.GenerateWaterfallAnchors(in config, anchors);
        Assert.True(wfCount > 0);
        for (int i = 0; i < wfCount; i++)
        {
            Assert.True(anchors[i].DropHeightMeters >= 4.2f);
            Assert.True(anchors[i].WidthMeters >= 2.8f);
        }

        var planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(config.Seed);
        var dragonSun = new DragonSunLighting(config.Seed, config.SphereCenter);
        var flora = new RadialFloraField(in config, in planetoids, dragonSun, microTickIndex: 0);

        Assert.True(flora.Count > 0);
        bool hasHomeTree = false, hasPalm = false, hasMushroom = false, hasFern = false;
        var trees = flora.AllTrees;
        for (int i = 0; i < trees.Length; i++)
        {
            switch (trees[i].Archetype)
            {
                case RadialFloraArchetype.MegafaunaHomeTree: hasHomeTree = true; break;
                case RadialFloraArchetype.SpiralJunglePalm: hasPalm = true; break;
                case RadialFloraArchetype.BioluminescentMushroom: hasMushroom = true; break;
                case RadialFloraArchetype.TropicalFernCluster: hasFern = true; break;
            }
        }

        Assert.True(hasHomeTree && hasPalm && hasMushroom && hasFern);
    }
}
