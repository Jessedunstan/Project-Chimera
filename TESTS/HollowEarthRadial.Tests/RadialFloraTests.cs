using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Staging.HollowEarthRadial;
using Xunit;

namespace HollowEarthRadial.Tests;

public sealed class RadialFloraTests
{
    [Fact]
    public void RadialFloraField_SpawnsOnFloorWallCeilingAndFloatingPlanetoids_AlignedToMinusGDir()
    {
        Assert.True(Marshal.SizeOf<RadialTreeInstance>() > 0);
        RadialTreeInstance defaultInstance = new();
        Assert.True(defaultInstance.IsSmoothOrganic);

        HollowSphereConfig hollowConfig = HollowSphereConfig.CreateFullScale();
        FloatingPlanetoidField planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(
            hollowConfig.Seed,
            hollowConfig.SphereCenter);
        var sunConfig = new DragonSunConfig(
            seed: hollowConfig.Seed,
            sphereCenter: hollowConfig.SphereCenter,
            referenceRadius: hollowConfig.InnerRadius);
        var dragonSun = new DragonSunLighting(in sunConfig);

        RadialFloraField floraA = RadialFloraField.Generate(in hollowConfig, in planetoids, dragonSun, microTickIndex: 0UL);
        RadialFloraField floraB = RadialFloraField.Generate(in hollowConfig, in planetoids, dragonSun, microTickIndex: 0UL);

        Assert.Equal(floraA.Count, floraB.Count);
        Assert.Equal(floraA.HollowTreeCount, floraB.HollowTreeCount);
        Assert.True(floraA.HollowTreeCount > 100, $"Expected >100 Hollow Earth trees, got {floraA.HollowTreeCount}.");

        for (int i = 0; i < floraA.Count; i++)
        {
            Assert.Equal(floraA.GetTree(i), floraB.GetTree(i));
        }

        int floorCount = 0;
        int plusXWallCount = 0;
        int ceilingCount = 0;
        int planetoidTotalCount = 0;

        ReadOnlySpan<RadialTreeInstance> allTrees = floraA.AllTrees;
        for (int i = 0; i < allTrees.Length; i++)
        {
            ref readonly RadialTreeInstance tree = ref allTrees[i];

            Assert.True(tree.IsSmoothOrganic);
            Assert.True(float.IsFinite(tree.RootPosition.X) && float.IsFinite(tree.RootPosition.Y) && float.IsFinite(tree.RootPosition.Z));
            Assert.InRange(tree.UpDirection.Length(), 0.999f, 1.001f);
            Assert.InRange(tree.ForwardDirection.Length(), 0.999f, 1.001f);
            Assert.True(MathF.Abs(Vector3.Dot(tree.UpDirection, tree.ForwardDirection)) < 1e-4f,
                $"ForwardDirection must be orthogonal to UpDirection (dot={Vector3.Dot(tree.UpDirection, tree.ForwardDirection)}).");
            Assert.True(tree.HeightMeters > 2.0f && tree.CanopyRadiusMeters > 0.5f && tree.TrunkRadiusMeters > 0.05f);

            planetoids.EvaluateGravity(tree.RootPosition, out Vector3 gDir, out _, out int domPlanetoid);
            Assert.Equal(domPlanetoid, tree.PlanetoidIndex);
            Vector3 expectedUp = Vector3.Normalize(-gDir);
            Assert.True(Vector3.Dot(tree.UpDirection, expectedUp) > 0.999f,
                $"Tree UpDirection {tree.UpDirection} must equal -gDir {expectedUp} (planetoid={tree.PlanetoidIndex}).");

            if (tree.PlanetoidIndex == -1)
            {
                float sdf = HollowSphereGenerator.EvaluateSdf(tree.RootPosition, in hollowConfig);
                Assert.True(MathF.Abs(sdf) < 0.05f, $"Hollow Earth tree must be rooted on exact SDF surface, got sdf={sdf:F4}.");

                Vector3 normal = HollowSphereGenerator.EvaluateSdfNormal(tree.RootPosition, in hollowConfig);
                DragonSunSample sunSample = dragonSun.EvaluateSurface(tree.RootPosition, normal, 0UL);
                Assert.Equal(RadialSurfaceClassification.SunlitSlope, sunSample.Classification);

                Vector3 radialDir = Vector3.Normalize(tree.RootPosition - hollowConfig.SphereCenter);
                if (radialDir.Y < -0.70f)
                {
                    floorCount++;
                    Assert.True(tree.UpDirection.Y > 0.70f, $"-Y floor tree UpDirection must point inward (+Y), got {tree.UpDirection}.");
                }
                if (radialDir.X > 0.70f)
                {
                    plusXWallCount++;
                    Assert.True(tree.UpDirection.X < -0.70f, $"+X wall tree UpDirection must point inward (-X), got {tree.UpDirection}.");
                }
                if (radialDir.Y > 0.70f)
                {
                    ceilingCount++;
                    Assert.True(tree.UpDirection.Y < -0.70f, $"+Y ceiling tree UpDirection must point downward (-Y toward Dragon Sun), got {tree.UpDirection}.");
                }
            }
            else
            {
                Assert.InRange(tree.PlanetoidIndex, 0, planetoids.Count - 1);
                planetoidTotalCount++;

                FloatingPlanetoidEntry planet = planetoids.GetEntry(tree.PlanetoidIndex);
                float sdf = PlanetoidGenerator.EvaluateSdf(tree.RootPosition, in planet.Config);
                Assert.True(MathF.Abs(sdf) < 0.05f, $"Planetoid tree must be rooted on exact SDF surface, got sdf={sdf:F4}.");

                Vector3 outwardFromPlanet = Vector3.Normalize(tree.RootPosition - planet.Center);
                Assert.True(Vector3.Dot(tree.UpDirection, outwardFromPlanet) > 0.999f,
                    $"Floating planetoid tree UpDirection {tree.UpDirection} must align with +normalize(pos - planet.Center) {outwardFromPlanet}.");

                Vector3 normal = PlanetoidGenerator.EvaluateSdfNormal(tree.RootPosition, in planet.Config);
                DragonSunSample sunSample = dragonSun.EvaluateSurface(tree.RootPosition, normal, 0UL);
                Assert.Equal(RadialSurfaceClassification.SunlitSlope, sunSample.Classification);

                // Verify tree is strictly on the sunlit hemisphere facing Dragon Sun (never on shadowed back side).
                Vector3 dirToSun = Vector3.Normalize(dragonSun.SphereCenter - tree.RootPosition);
                Assert.True(Vector3.Dot(outwardFromPlanet, dirToSun) > 0.20f,
                    $"Floating planetoid tree must be on sunlit hemisphere facing Dragon Sun, dot={Vector3.Dot(outwardFromPlanet, dirToSun):F3}.");
            }
        }

        Assert.True(floorCount >= 5, $"Expected trees on -Y floor, got {floorCount}.");
        Assert.True(plusXWallCount >= 5, $"Expected trees on +X wall, got {plusXWallCount}.");
        Assert.True(ceilingCount >= 5, $"Expected trees on +Y ceiling, got {ceilingCount}.");
        Assert.True(planetoidTotalCount >= 12, $"Expected sunlit trees on floating planetoids, got {planetoidTotalCount}.");

        for (int pIdx = 0; pIdx < planetoids.Count; pIdx++)
        {
            Assert.True(floraA.GetPlanetoidTreeCount(pIdx) > 0,
                $"Expected sunlit flora on floating planetoid {pIdx}, got 0.");
        }
    }

    [Fact]
    public void RadialFloraField_CompactHollowSphere_SpawnsAcrossAllHemispheres()
    {
        HollowSphereConfig compactConfig = HollowSphereConfig.Default;
        var emptyPlanetoids = new FloatingPlanetoidField(compactConfig.SphereCenter);
        var dragonSun = new DragonSunLighting(
            seed: compactConfig.Seed,
            sphereCenter: compactConfig.SphereCenter,
            referenceRadius: compactConfig.InnerRadius);

        RadialFloraField flora = new(in compactConfig, in emptyPlanetoids, dragonSun);
        Assert.True(flora.Count > 50, $"Expected >50 trees on compact sphere, got {flora.Count}.");

        bool hasFloor = false;
        bool hasPlusXWall = false;
        bool hasCeiling = false;

        ReadOnlySpan<RadialTreeInstance> trees = flora.AllTrees;
        for (int i = 0; i < trees.Length; i++)
        {
            Vector3 dir = Vector3.Normalize(trees[i].RootPosition - compactConfig.SphereCenter);
            if (dir.Y < -0.70f && trees[i].UpDirection.Y > 0.70f) hasFloor = true;
            if (dir.X > 0.70f && trees[i].UpDirection.X < -0.70f) hasPlusXWall = true;
            if (dir.Y > 0.70f && trees[i].UpDirection.Y < -0.70f) hasCeiling = true;
        }

        Assert.True(hasFloor && hasPlusXWall && hasCeiling,
            $"Compact sphere flora must populate floor ({hasFloor}), +X wall ({hasPlusXWall}), and ceiling ({hasCeiling}).");
    }

    [Fact]
    public void RadialFloraField_SpatialQueries_AllocateZeroBytesGC()
    {
        HollowSphereConfig hollowConfig = HollowSphereConfig.CreateFullScale();
        FloatingPlanetoidField planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(
            hollowConfig.Seed,
            hollowConfig.SphereCenter);
        var dragonSun = new DragonSunLighting(
            seed: hollowConfig.Seed,
            sphereCenter: hollowConfig.SphereCenter,
            referenceRadius: hollowConfig.InnerRadius);

        RadialFloraField flora = RadialFloraField.Generate(in hollowConfig, in planetoids, dragonSun);
        Assert.True(flora.Count > 0);

        ref readonly RadialTreeInstance anchorTree = ref flora.GetTree(0);
        FloatingPlanetoidEntry planet0 = planetoids.GetEntry(0);

        Span<RadialTreeInstance> queryBuffer = stackalloc RadialTreeInstance[128];

        // Warmup JIT before GC measurement.
        int warmupCount = flora.GetTreesInRadius(anchorTree.RootPosition, 120.0f, queryBuffer, out int warmupTotal);
        int warmupPlanet = flora.GetTreesForPlanetoid(0, queryBuffer);
        int warmupNearCount = flora.CountTreesInRadius(planet0.Center, planet0.Radius + 15.0f);
        bool warmupNearest = flora.TryGetNearestTree(anchorTree.RootPosition + anchorTree.UpDirection, 25.0f, out _, out _);

        Assert.True(warmupCount > 0 && warmupTotal >= warmupCount);
        Assert.True(warmupPlanet > 0);
        Assert.True(warmupNearCount > 0);
        Assert.True(warmupNearest);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        int totalSum = 0;
        for (int iter = 0; iter < 500; iter++)
        {
            int written = flora.GetTreesInRadius(anchorTree.RootPosition, 120.0f, queryBuffer, out int totalMatched);
            int pWritten = flora.GetTreesForPlanetoid(iter % planetoids.Count, queryBuffer);
            int counted = flora.CountTreesInRadius(planet0.Center, planet0.Radius + 15.0f);
            bool foundNearest = flora.TryGetNearestTree(anchorTree.RootPosition + anchorTree.UpDirection, 25.0f, out RadialTreeInstance nearest, out float dist);

            totalSum += written + totalMatched + pWritten + counted + (foundNearest ? 1 : 0) + (dist >= 0.0f && nearest.IsSmoothOrganic ? 1 : 0);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(totalSum > 0);
    }
}
