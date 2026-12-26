using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Staging.HollowEarthRadial;
using Xunit;

namespace HollowEarthRadial.Tests;

public sealed class HollowSphereAndSunTests
{
    private static readonly Vector3[] SixCardinalDirs =
    {
        Vector3.UnitX,
        -Vector3.UnitX,
        Vector3.UnitY,
        -Vector3.UnitY,
        Vector3.UnitZ,
        -Vector3.UnitZ
    };

    [Fact]
    public void HollowSphereGenerator_CarvesInteriorAirAndSolidOuterShell_Deterministically()
    {
        var config = HollowSphereConfig.Default;
        HollowSphereWorld sphereA = HollowSphereGenerator.CreateCarvedWorld(in config);
        HollowSphereWorld sphereB = HollowSphereGenerator.CreateCarvedWorld(in config);

        Assert.Equal(HollowEarthSeedMirror.CanonicalTestSeed, sphereA.CarveReceipt.Seed);
        Assert.True(sphereA.CarveReceipt.AirCavityVoxelCount > 0);
        Assert.True(sphereA.CarveReceipt.SolidVoxelCount > 0);
        Assert.True(sphereA.CarveReceipt.SoilSurfaceVoxelCount > 0);
        Assert.True(sphereA.CarveReceipt.ManaSeaVoxelCount > 0);
        Assert.Equal(44.0f, config.ManaSeaOuterRadius);
        Assert.Equal(sphereA.CarveReceipt.AirCavityVoxelCount, sphereB.CarveReceipt.AirCavityVoxelCount);
        Assert.Equal(sphereA.CarveReceipt.SolidVoxelCount, sphereB.CarveReceipt.SolidVoxelCount);
        Assert.Equal(sphereA.CarveReceipt.MantleCavernVoxelCount, sphereB.CarveReceipt.MantleCavernVoxelCount);
        Assert.Equal(sphereA.CarveReceipt.ManaSeaVoxelCount, sphereB.CarveReceipt.ManaSeaVoxelCount);

        // Center and deep interior cavity across all 6 hemispheres must be Air.
        Assert.True(sphereA.World.GetVoxel(0, 0, 0).IsAir);
        float safeInteriorRadius = config.InnerRadius - config.ReliefAmplitude - 2.0f;
        foreach (Vector3 dir in SixCardinalDirs)
        {
            int ix = (int)MathF.Round(dir.X * safeInteriorRadius);
            int iy = (int)MathF.Round(dir.Y * safeInteriorRadius);
            int iz = (int)MathF.Round(dir.Z * safeInteriorRadius);
            Assert.True(sphereA.World.GetVoxel(ix, iy, iz).IsAir, $"Expected air in interior cavity at ({ix},{iy},{iz})");
        }

        // Outer bedrock crust near OuterRadius must be solid RockSlade across all 6 hemispheres,
        // between OuterRadius and ManaSeaOuterRadius must be the bioluminescent Blue Sea of Mana Lake,
        // and beyond ManaSeaOuterRadius must return to Air.
        float shellCrustRadius = config.OuterRadius - 1.25f;
        float manaSeaRadius = (config.OuterRadius + config.ManaSeaOuterRadius) * 0.5f;
        float exteriorAirRadius = config.ManaSeaOuterRadius + 1.5f;
        foreach (Vector3 dir in SixCardinalDirs)
        {
            int sx = (int)MathF.Round(dir.X * shellCrustRadius);
            int sy = (int)MathF.Round(dir.Y * shellCrustRadius);
            int sz = (int)MathF.Round(dir.Z * shellCrustRadius);
            Voxel shellVoxel = sphereA.World.GetVoxel(sx, sy, sz);
            Assert.True(shellVoxel.IsSolid, $"Expected solid outer shell at ({sx},{sy},{sz})");
            Assert.Equal(MaterialId.RockSlade, shellVoxel.Material);

            int mx = (int)MathF.Round(dir.X * manaSeaRadius);
            int my = (int)MathF.Round(dir.Y * manaSeaRadius);
            int mz = (int)MathF.Round(dir.Z * manaSeaRadius);
            Voxel manaVoxel = sphereA.World.GetVoxel(mx, my, mz);
            Assert.True(manaVoxel.IsFluid, $"Expected Blue Sea of Mana fluid at ({mx},{my},{mz})");
            Assert.Equal(MaterialId.LiquidWater, manaVoxel.Material);
            Assert.Equal((ushort)310, manaVoxel.TemperatureK);
            Assert.Equal((byte)220, manaVoxel.Bioluminescence);
            Assert.Equal((byte)255, manaVoxel.FluidVolume);

            int ex = (int)MathF.Round(dir.X * exteriorAirRadius);
            int ey = (int)MathF.Round(dir.Y * exteriorAirRadius);
            int ez = (int)MathF.Round(dir.Z * exteriorAirRadius);
            Assert.True(sphereA.World.GetVoxel(ex, ey, ez).IsAir, $"Expected exterior air at ({ex},{ey},{ez})");
        }

        // Procedural relief must vary across directions and vary with a different seed.
        var altConfig = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed ^ 0x123456789ABCDEF0UL,
            sphereCenter: config.SphereCenter,
            innerRadius: config.InnerRadius,
            outerRadius: config.OuterRadius,
            reliefAmplitude: config.ReliefAmplitude);

        float minR = float.MaxValue;
        float maxR = float.MinValue;
        bool anySeedDelta = false;
        foreach (Vector3 dir in SixCardinalDirs)
        {
            float r1 = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            float r2 = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            float rAlt = HollowSphereGenerator.EvaluateLocalInnerRadius(in altConfig, dir);

            Assert.Equal(r1, r2);
            minR = MathF.Min(minR, r1);
            maxR = MathF.Max(maxR, r1);
            if (MathF.Abs(r1 - rAlt) > 0.05f)
            {
                anySeedDelta = true;
            }
        }

        Assert.True(maxR - minR > 0.25f, $"Expected non-trivial procedural relief across sphere directions, got range {maxR - minR}.");
        Assert.True(anySeedDelta, "Expected procedural relief to vary with seed.");
    }

    [Fact]
    public void DualContourMesher_ExtractsValidSmoothTriangles_OnFloorWallAndCeilingHemispheres()
    {
        var config = HollowSphereConfig.Default;
        HollowSphereWorld hollow = HollowSphereGenerator.CreateCarvedWorld(in config);

        var meshes = new List<ChunkMeshData>(256);
        int remeshed = hollow.World.RemeshDirty(
            hollow.Mesher,
            meshes,
            fogOfWar: null,
            streamer: null,
            meshPool: hollow.MeshPool);

        Assert.True(remeshed > 0);
        Assert.True(meshes.Count > 0);

        int floorTriangles = 0;
        int wallTriangles = 0;
        int ceilingTriangles = 0;

        int floorSunlitGrassVerts = 0;
        int wallSunlitGrassVerts = 0;
        int ceilingSunlitGrassVerts = 0;

        float innerWallMaxR = config.InnerRadius + config.ReliefAmplitude + 2.0f;

        for (int m = 0; m < meshes.Count; m++)
        {
            ChunkMeshData mesh = meshes[m];
            if (mesh.IndexCount == 0)
            {
                mesh.ReturnToPool();
                continue;
            }

            Assert.Equal(0, mesh.IndexCount % 3);
            Assert.True(mesh.VertexCount > 0);

            // Validate every index and vertex normal/position for finiteness.
            ReadOnlySpan<int> indices = mesh.IndicesSpan;
            for (int i = 0; i < indices.Length; i++)
            {
                Assert.InRange(indices[i], 0, mesh.VertexCount - 1);
            }

            Vector3 chunkOrigin = new(
                mesh.Coord.X * VoxelChunk.SizeX,
                mesh.Coord.Y * VoxelChunk.SizeY,
                mesh.Coord.Z * VoxelChunk.SizeZ);

            ReadOnlySpan<Vector3> verts = mesh.VerticesSpan;
            ReadOnlySpan<Vector3> norms = mesh.NormalsSpan;
            for (int v = 0; v < verts.Length; v++)
            {
                Vector3 worldPos = chunkOrigin + verts[v];
                Vector3 normal = norms[v];
                Assert.True(float.IsFinite(worldPos.X) && float.IsFinite(worldPos.Y) && float.IsFinite(worldPos.Z));
                Assert.True(float.IsFinite(normal.X) && float.IsFinite(normal.Y) && float.IsFinite(normal.Z));
                Assert.True(normal.LengthSquared() > 0.5f);

                // Check inner-wall vertices against DragonSunLighting across all 3 hemispheres.
                float distFromCenter = (worldPos - config.SphereCenter).Length();
                if (distFromCenter <= innerWallMaxR)
                {
                    DragonSunSample sun = hollow.DragonSun.EvaluateSurface(worldPos, normal, microTickIndex: 0);
                    Vector3 unitFromCenter = (worldPos - config.SphereCenter) / MathF.Max(1e-4f, distFromCenter);

                    if (unitFromCenter.Y < -0.65f && sun.IsGrassEligible)
                    {
                        floorSunlitGrassVerts++;
                    }
                    else if (unitFromCenter.X > 0.65f && sun.IsGrassEligible)
                    {
                        wallSunlitGrassVerts++;
                    }
                    else if (unitFromCenter.Y > 0.65f && sun.IsGrassEligible)
                    {
                        ceilingSunlitGrassVerts++;
                    }
                }
            }

            // Classify chunk hemisphere by its center relative to SphereCenter.
            Vector3 chunkCenter = chunkOrigin + new Vector3(8f, 8f, 8f) - config.SphereCenter;
            float chunkR = chunkCenter.Length();
            if (chunkR > 1e-4f)
            {
                Vector3 chunkDir = chunkCenter / chunkR;
                if (chunkDir.Y < -0.55f)
                {
                    floorTriangles += mesh.TriangleCount;
                }
                else if (chunkDir.X > 0.55f)
                {
                    wallTriangles += mesh.TriangleCount;
                }
                else if (chunkDir.Y > 0.55f)
                {
                    ceilingTriangles += mesh.TriangleCount;
                }
            }

            mesh.ReturnToPool();
        }

        Assert.True(floorTriangles > 0, "Expected non-empty DualContourMesher triangles on -Y floor hemisphere.");
        Assert.True(wallTriangles > 0, "Expected non-empty DualContourMesher triangles on +X equatorial wall hemisphere.");
        Assert.True(ceilingTriangles > 0, "Expected non-empty DualContourMesher triangles on +Y ceiling hemisphere.");

        Assert.True(floorSunlitGrassVerts > 0, "Expected inward-facing sunlit grass-eligible vertices on -Y floor.");
        Assert.True(wallSunlitGrassVerts > 0, "Expected inward-facing sunlit grass-eligible vertices on +X wall.");
        Assert.True(ceilingSunlitGrassVerts > 0, "Expected inward-facing sunlit grass-eligible vertices on +Y ceiling.");
    }

    [Fact]
    public void DragonSunLighting_ClassifiesFloorWallCeiling360Uniformly_WithoutPlusYBias()
    {
        var sunCenter = new Vector3(12.0f, -8.0f, 4.0f);
        var config = new DragonSunConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: sunCenter,
            referenceRadius: 28.0f,
            baseIrradiance: 1.0f,
            pulseAmplitude: 0.20f,
            pulseFrequencyHz: 0.5f,
            grassThreshold: 0.55f);
        var sun = new DragonSunLighting(in config);

        // Inward-facing floor (-Y relative to sun), wall (+X), and ceiling (+Y) at identical distance.
        Vector3 floorPos = sunCenter + new Vector3(0.0f, -28.0f, 0.0f);
        Vector3 wallPos = sunCenter + new Vector3(28.0f, 0.0f, 0.0f);
        Vector3 ceilingPos = sunCenter + new Vector3(0.0f, 28.0f, 0.0f);

        DragonSunSample floorSample = sun.EvaluateSurface(floorPos, Vector3.UnitY, microTickIndex: 120);
        DragonSunSample wallSample = sun.EvaluateSurface(wallPos, -Vector3.UnitX, microTickIndex: 120);
        DragonSunSample ceilingSample = sun.EvaluateSurface(ceilingPos, -Vector3.UnitY, microTickIndex: 120);

        Assert.Equal(RadialSurfaceClassification.SunlitSlope, floorSample.Classification);
        Assert.Equal(RadialSurfaceClassification.SunlitSlope, wallSample.Classification);
        Assert.Equal(RadialSurfaceClassification.SunlitSlope, ceilingSample.Classification);

        Assert.True(floorSample.IsGrassEligible && wallSample.IsGrassEligible && ceilingSample.IsGrassEligible);
        Assert.InRange(floorSample.SunDot, 0.999f, 1.0f);
        Assert.InRange(wallSample.SunDot, 0.999f, 1.0f);
        Assert.InRange(ceilingSample.SunDot, 0.999f, 1.0f);

        // 360-degree symmetry: irradiance and grass weight must match across floor, wall, and ceiling.
        Assert.Equal(floorSample.Irradiance, wallSample.Irradiance, precision: 4);
        Assert.Equal(floorSample.Irradiance, ceilingSample.Irradiance, precision: 4);
        Assert.Equal(floorSample.GrassGrowthWeight, wallSample.GrassGrowthWeight, precision: 4);
        Assert.Equal(floorSample.GrassGrowthWeight, ceilingSample.GrassGrowthWeight, precision: 4);

        // Outward-facing normals must be shadowed and NOT grass-eligible (even if normal is +Y on the ceiling!).
        DragonSunSample outwardCeiling = sun.EvaluateSurface(ceilingPos, Vector3.UnitY, microTickIndex: 120);
        DragonSunSample outwardFloor = sun.EvaluateSurface(floorPos, -Vector3.UnitY, microTickIndex: 120);
        DragonSunSample outwardWall = sun.EvaluateSurface(wallPos, Vector3.UnitX, microTickIndex: 120);

        Assert.Equal(RadialSurfaceClassification.Shadowed, outwardCeiling.Classification);
        Assert.Equal(RadialSurfaceClassification.Shadowed, outwardFloor.Classification);
        Assert.Equal(RadialSurfaceClassification.Shadowed, outwardWall.Classification);
        Assert.False(outwardCeiling.IsSunlit);
        Assert.False(outwardCeiling.IsGrassEligible);
        Assert.Equal(0.0f, outwardCeiling.Irradiance);

        // Grazing cliff normal (0 < sunDot < grassThreshold) must be sunlit cliff, not grass-eligible.
        Vector3 grazingNormal = Vector3.Normalize(new Vector3(-0.25f, 0.968f, 0.0f));
        DragonSunSample grazingWall = sun.EvaluateSurface(wallPos, grazingNormal, microTickIndex: 120);
        Assert.Equal(RadialSurfaceClassification.GrazingCliff, grazingWall.Classification);
        Assert.True(grazingWall.IsSunlit);
        Assert.False(grazingWall.IsGrassEligible);
        Assert.Equal(0.0f, grazingWall.GrassGrowthWeight);

        // Solar pulse must deterministically vary across microTickIndex.
        float pulseT0 = sun.EvaluateSolarPulse01(0);
        float pulseT30 = sun.EvaluateSolarPulse01(30);
        Assert.InRange(pulseT0, 0.0f, 1.0f);
        Assert.InRange(pulseT30, 0.0f, 1.0f);
        Assert.NotEqual(pulseT0, pulseT30);
        Assert.Equal(pulseT30, sun.EvaluateSolarPulse01(30));
    }

    [Fact]
    public void DragonSunLighting_EvaluateSurface_AllocatesZeroBytesOver1000Calls()
    {
        var sun = new DragonSunLighting(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            referenceRadius: 28.0f,
            grassThreshold: 0.55f);

        // Warm up JIT and static paths before measuring GC delta.
        DragonSunSample warm = sun.EvaluateSurface(new Vector3(0.0f, -28.0f, 0.0f), Vector3.UnitY, 0UL);
        Assert.True(warm.IsGrassEligible);

        double irradianceSum = 0.0;
        int grassEligibleCount = 0;

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            float angle = i * 0.0062831853f;
            float cosA = MathF.Cos(angle);
            float sinA = MathF.Sin(angle);
            var pos = new Vector3(cosA * 28.0f, sinA * 28.0f, ((i % 7) - 3) * 0.5f);
            var normal = Vector3.Normalize(-pos);

            DragonSunSample sample = sun.EvaluateSurface(pos, normal, (ulong)i);
            irradianceSum += sample.Irradiance;
            if (sample.IsGrassEligible)
            {
                grassEligibleCount++;
            }
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(irradianceSum > 0.0);
        Assert.Equal(1000, grassEligibleCount);
    }

    [Fact]
    public void HollowSphereGenerator_FullScale_StreamsFloorWallCeilingDeepCrustAndOuterManaSea_Deterministically()
    {
        HollowSphereConfig config = HollowSphereConfig.CreateFullScale();
        Assert.Equal(420.0f, config.InnerRadius);
        Assert.Equal(500.0f, config.OuterRadius);
        Assert.Equal(540.0f, config.ManaSeaOuterRadius);

        // Eager Carve() must reject full-scale +/-500m to prevent allocating 1080^3 voxels.
        Assert.Throws<InvalidOperationException>(() => HollowSphereGenerator.CreateCarvedWorld(in config));

        HollowSphereWorld streamA = HollowSphereGenerator.CreateStreamingWorld(in config);
        HollowSphereWorld streamB = HollowSphereGenerator.CreateStreamingWorld(in config);
        Assert.True(streamA.World.StreamsChunks);
        Assert.Equal(0, streamA.World.ChunkCount);

        Vector3[] hemispheres =
        {
            -Vector3.UnitY, // Floor (-Y)
            Vector3.UnitX,  // Equatorial wall (+X)
            Vector3.UnitY   // Ceiling (+Y)
        };

        int expectedStreamedChunks = 0;

        foreach (Vector3 dir in hemispheres)
        {
            float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            Assert.InRange(localInnerR, config.InnerRadius - config.ReliefAmplitude, config.InnerRadius + config.ReliefAmplitude);

            // Sample 5 radial zones per hemisphere:
            // 1) Inner air cavity (r = localInnerR - 4)
            // 2) Inner living surface + deep crust (r = localInnerR + 2, 460, 496)
            // 3) Outer Blue Sea of Mana Lake (r = 520)
            // 4) Exterior air beyond Mana Sea (r = 545)
            float[] radii =
            {
                localInnerR - 4.0f,
                localInnerR + 2.0f,
                460.0f,
                496.0f,
                520.0f,
                545.0f
            };

            for (int ri = 0; ri < radii.Length; ri++)
            {
                float r = radii[ri];
                int wx = (int)MathF.Round(dir.X * r);
                int wy = (int)MathF.Round(dir.Y * r);
                int wz = (int)MathF.Round(dir.Z * r);

                ChunkCoord coord = VoxelWorld.WorldToChunk(wx, wy, wz, out _, out _, out _);
                HollowSphereCarveReceipt receiptA = HollowSphereGenerator.CarveChunk(streamA.World, in config, coord);
                HollowSphereCarveReceipt receiptB = HollowSphereGenerator.CarveChunk(streamB.World, in config, coord);
                expectedStreamedChunks++;

                Assert.Equal(1, receiptA.ChunkCount);
                Assert.Equal(receiptA.SolidVoxelCount, receiptB.SolidVoxelCount);
                Assert.Equal(receiptA.AirCavityVoxelCount, receiptB.AirCavityVoxelCount);
                Assert.Equal(receiptA.ManaSeaVoxelCount, receiptB.ManaSeaVoxelCount);

                Voxel vA = streamA.World.GetVoxel(wx, wy, wz);
                Voxel vB = streamB.World.GetVoxel(wx, wy, wz);
                Assert.Equal(vA, vB);

                if (ri == 0)
                {
                    Assert.True(vA.IsAir, $"Expected interior air at {dir} r={r:F1}");
                }
                else if (ri == 1 || ri == 2)
                {
                    // Either solid stratified crust or deterministic mantle cavern air; never Mana Sea.
                    Assert.False(vA.IsFluid, $"Expected solid/cavern crust (not fluid) at {dir} r={r:F1}");
                }
                else if (ri == 3)
                {
                    // Outer RockSlade bedrock barrier [492..500m].
                    Assert.True(vA.IsSolid, $"Expected solid RockSlade bedrock at {dir} r={r:F1}");
                    Assert.Equal(MaterialId.RockSlade, vA.Material);
                }
                else if (ri == 4)
                {
                    // Outer Blue Sea of Mana Lake [500..540m] matching AbyssalManaLayerEngine.PureManaLake.
                    Assert.True(vA.IsFluid, $"Expected outer Blue Sea of Mana Lake fluid at {dir} r={r:F1}");
                    Assert.Equal(MaterialId.LiquidWater, vA.Material);
                    Assert.Equal((ushort)310, vA.TemperatureK);
                    Assert.Equal((byte)220, vA.Bioluminescence);
                    Assert.Equal((byte)255, vA.FluidVolume);
                    Assert.True(receiptA.ManaSeaVoxelCount > 0);
                }
                else
                {
                    Assert.True(vA.IsAir, $"Expected exterior air beyond ManaSeaOuterRadius at {dir} r={r:F1}");
                }
            }

            // Continuous SDF & normal checks on inner surface across floor, wall, ceiling.
            Vector3 surfacePt = config.SphereCenter + (dir * localInnerR);
            float sdfAtSurface = HollowSphereGenerator.EvaluateSdf(surfacePt, in config);
            float sdfInCavity = HollowSphereGenerator.EvaluateSdf(config.SphereCenter + (dir * (localInnerR - 3.0f)), in config);
            float sdfInCrust = HollowSphereGenerator.EvaluateSdf(config.SphereCenter + (dir * (localInnerR + 1.5f)), in config);
            float sdfInBedrock = HollowSphereGenerator.EvaluateSdf(config.SphereCenter + (dir * (config.OuterRadius - 2.0f)), in config);
            Vector3 normalAtSurface = HollowSphereGenerator.EvaluateSdfNormal(surfacePt, in config);

            Assert.InRange(sdfAtSurface, -0.05f, 0.05f);
            Assert.True(sdfInCavity > 2.5f);
            Assert.True(sdfInCrust <= -0.95f, $"Expected solid crust SDF <= -0.95f, got {sdfInCrust}");
            Assert.True(sdfInBedrock < -1.5f);
            Assert.True(Vector3.Dot(normalAtSurface, -dir) > 0.70f,
                $"Expected EvaluateSdfNormal to point inward toward Dragon Sun on {dir}, got {normalAtSurface}");
        }

        // Only the lazily streamed chunks are resident (never 1080^3 / 4096).
        Assert.InRange(streamA.World.ChunkCount, 1, expectedStreamedChunks);
    }
}
