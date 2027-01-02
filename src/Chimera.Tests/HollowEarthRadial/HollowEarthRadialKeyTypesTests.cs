using System;
using System.Numerics;
using Chimera.Core.Abyssal;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.HollowEarthRadial;

/// <summary>
/// Runtime behavioral tests covering all four key types of the HollowEarthRadial module:
/// <see cref="DragonSunLighting"/>, <see cref="FloatingPlanetoidField"/>,
/// <see cref="HollowEarthPortalBridge"/>, and <see cref="HollowEarthSeedMirror"/>.
/// </summary>
public sealed class HollowEarthRadialKeyTypesTests
{
    private static void AssertFiniteVector(Vector3 v)
    {
        Assert.True(float.IsFinite(v.X), $"Expected finite X, got {v.X}");
        Assert.True(float.IsFinite(v.Y), $"Expected finite Y, got {v.Y}");
        Assert.True(float.IsFinite(v.Z), $"Expected finite Z, got {v.Z}");
    }

    [Fact]
    public void DragonSunLighting_IsIsotropicAcross360Degrees_Deterministic_AndFinite()
    {
        DragonSunConfig config = DragonSunConfig.CreateForHollowScale(
            innerRadius: 420.0f,
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero);
        var sunA = new DragonSunLighting(in config);
        var sunB = new DragonSunLighting(in config);

        ReadOnlySpan<Vector3> radialDirs =
        [
            Vector3.UnitX,
            -Vector3.UnitX,
            Vector3.UnitY,
            -Vector3.UnitY,
            Vector3.UnitZ,
            -Vector3.UnitZ,
            Vector3.Normalize(new Vector3(1.0f, 1.0f, 1.0f)),
            Vector3.Normalize(new Vector3(-1.0f, -1.0f, 1.0f))
        ];

        const float shellRadius = 400.0f;
        const ulong tick = 360UL;

        float firstIrradiance = -1.0f;
        for (int i = 0; i < radialDirs.Length; i++)
        {
            Vector3 dir = radialDirs[i];
            Vector3 worldPos = dir * shellRadius;
            // Inward-facing floor normal points directly toward the central Dragon Sun.
            Vector3 inwardNormal = -dir;

            DragonSunSample sampleA = sunA.EvaluateSurface(worldPos, inwardNormal, tick);
            DragonSunSample sampleB = sunB.EvaluateSurface(worldPos, inwardNormal, tick);

            Assert.Equal(sampleA, sampleB);
            AssertFiniteVector(sampleA.DirectionToSun);
            Assert.True(float.IsFinite(sampleA.DistanceToSun));
            Assert.True(float.IsFinite(sampleA.SunDot));
            Assert.True(float.IsFinite(sampleA.SolarPulse01));
            Assert.True(float.IsFinite(sampleA.Irradiance));
            Assert.True(float.IsFinite(sampleA.GrassGrowthWeight));

            Assert.InRange(sampleA.SolarPulse01, 0.0f, 1.0f);
            Assert.Equal(shellRadius, sampleA.DistanceToSun, precision: 2);
            Assert.True(sampleA.SunDot > 0.999f);
            Assert.True(sampleA.IsSunlit);
            Assert.True(sampleA.IsGrassEligible);
            Assert.Equal(RadialSurfaceClassification.SunlitSlope, sampleA.Classification);
            Assert.Equal(1.0f, sampleA.GrassGrowthWeight, precision: 4);

            if (firstIrradiance < 0.0f)
            {
                firstIrradiance = sampleA.Irradiance;
            }
            else
            {
                Assert.Equal(firstIrradiance, sampleA.Irradiance, precision: 4);
            }

            // Back-facing normal away from the Dragon Sun must be shadowed with zero irradiance.
            DragonSunSample shadowed = sunA.EvaluateSurface(worldPos, dir, tick);
            Assert.Equal(RadialSurfaceClassification.Shadowed, shadowed.Classification);
            Assert.False(shadowed.IsSunlit);
            Assert.False(shadowed.IsGrassEligible);
            Assert.Equal(0.0f, shadowed.Irradiance);
            Assert.Equal(0.0f, shadowed.GrassGrowthWeight);

            // Grazing angle (0 < sunDot < GrassThreshold) must classify as GrazingCliff.
            Vector3 tangent = MathF.Abs(dir.Y) < 0.9f
                ? Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY))
                : Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitX));
            Vector3 grazingNormal = Vector3.Normalize((inwardNormal * 0.25f) + (tangent * 0.968f));
            DragonSunSample grazing = sunA.EvaluateSurface(worldPos, grazingNormal, tick);
            Assert.Equal(RadialSurfaceClassification.GrazingCliff, grazing.Classification);
            Assert.True(grazing.IsSunlit);
            Assert.False(grazing.IsGrassEligible);
            Assert.Equal(0.0f, grazing.GrassGrowthWeight);
        }

        // Batch evaluation must match per-sample evaluation with zero NaNs even for degenerate inputs.
        Span<Vector3> batchPos = [Vector3.Zero, new Vector3(100.0f, 0.0f, 0.0f)];
        Span<Vector3> batchNorm = [Vector3.Zero, -Vector3.UnitX];
        Span<DragonSunSample> batchOut = stackalloc DragonSunSample[2];
        sunA.EvaluateBatch(batchPos, batchNorm, tick, batchOut);

        Assert.Equal(RadialSurfaceClassification.Shadowed, batchOut[0].Classification);
        Assert.Equal(0.0f, batchOut[0].Irradiance);
        Assert.Equal(RadialSurfaceClassification.SunlitSlope, batchOut[1].Classification);
        Assert.True(batchOut[1].Irradiance > 0.0f);
    }

    [Fact]
    public void FloatingPlanetoidField_ClusterGravitySdfAndChunkCarve_AreDeterministicAndFinite()
    {
        FloatingPlanetoidField fieldA = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            hollowCenter: Vector3.Zero);
        FloatingPlanetoidField fieldB = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            hollowCenter: Vector3.Zero);

        Assert.Equal(4, fieldA.Count);
        Assert.Equal(4, fieldB.Count);

        FloatingPlanetoidField largeField = FloatingPlanetoidField.CreateLargeScaleHollowEarthCluster(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            innerRadius: 2000.0f,
            sphereCenter: Vector3.Zero);
        Assert.Equal(18, largeField.Count);

        HollowSphereConfig hollowCfg = HollowSphereConfig.CreateFullScale(HollowEarthSeedMirror.CanonicalTestSeed);

        for (int i = 0; i < fieldA.Count; i++)
        {
            FloatingPlanetoidEntry entryA = fieldA.GetEntry(i);
            FloatingPlanetoidEntry entryB = fieldB.GetEntry(i);
            Assert.Equal(entryA, entryB);
            AssertFiniteVector(entryA.Center);
            Assert.InRange(entryA.Radius, 26.0f, 42.0f);
            Assert.InRange(entryA.Center.Length(), 170.0f, 250.0f);

            // Near the planetoid surface, gravity must pull inward toward planetoid center.
            Vector3 radialFromPlanet = Vector3.Normalize(Vector3.UnitX + new Vector3(0.0f, 0.25f, 0.0f));
            Vector3 nearSurface = entryA.Center + (radialFromPlanet * (entryA.Radius + 1.0f));
            fieldA.EvaluateGravity(nearSurface, out Vector3 gNear, out float accelNear, out int domIdxNear);

            AssertFiniteVector(gNear);
            Assert.True(float.IsFinite(accelNear) && accelNear > 0.0f);
            Assert.Equal(i, domIdxNear);
            Assert.True(Vector3.Dot(gNear, -radialFromPlanet) > 0.999f,
                $"Expected inward gravity toward planetoid {i}, got {gNear}");

            // Inside transition band, gravity remains unit-length and finite.
            float midBandR = entryA.GravityInfluenceRadius - (entryA.TransitionBandWidth * 0.5f);
            Vector3 midBandPos = entryA.Center + (radialFromPlanet * midBandR);
            fieldA.EvaluateGravity(midBandPos, out Vector3 gMid, out float accelMid, out _);
            AssertFiniteVector(gMid);
            Assert.Equal(1.0f, gMid.Length(), precision: 3);
            Assert.True(float.IsFinite(accelMid) && accelMid >= 0.0f);

            // Composite SDF: negative deep inside planetoid core, positive well outside outer radius.
            float coreSdf = fieldA.EvaluateCompositeSdf(entryA.Center, in hollowCfg);
            float airSdf = fieldA.EvaluateCompositeSdf(entryA.Center + (radialFromPlanet * (entryA.EffectiveOuterRadius + 6.0f)), in hollowCfg);
            Assert.True(coreSdf < 0.0f, $"Expected solid negative SDF inside planetoid {i}, got {coreSdf}");
            Assert.True(airSdf > 0.0f, $"Expected positive air SDF outside planetoid {i}, got {airSdf}");

            Vector3 normal = fieldA.EvaluateCompositeNormal(nearSurface, in hollowCfg);
            AssertFiniteVector(normal);
            Assert.Equal(1.0f, normal.Length(), precision: 3);
        }

        // Far from all planetoids (near the Hollow Earth shell), outward Hollow Earth gravity dominates.
        Vector3 nearShellPos = new Vector3(0.0f, -380.0f, 0.0f);
        fieldA.EvaluateGravity(nearShellPos, out Vector3 gShell, out float accelShell, out int domShell);
        AssertFiniteVector(gShell);
        Assert.True(accelShell > 0.0f);
        Assert.Equal(-1, domShell);
        Assert.True(Vector3.Dot(gShell, -Vector3.UnitY) > 0.999f);

        // Carve a chunk intersecting planetoid 0 and verify non-empty planetoid solid voxels.
        FloatingPlanetoidEntry p0 = fieldA.GetEntry(0);
        ChunkCoord p0CenterChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(p0.Center.X),
            (int)MathF.Floor(p0.Center.Y),
            (int)MathF.Floor(p0.Center.Z),
            out _, out _, out _);
        Assert.True(fieldA.ChunkIntersectsAnyGeometry(in hollowCfg, p0CenterChunk));

        var chunk = new VoxelChunk(p0CenterChunk);
        CompositeChunkCarveReceipt carveReceipt = fieldA.CarveDetachedChunkWithPlanetoids(chunk, in hollowCfg);
        Assert.True(carveReceipt.IntersectingPlanetoidCount >= 1);
        Assert.True(carveReceipt.PlanetoidSolidVoxelCount > 0);
        Assert.Equal(carveReceipt.HollowSolidVoxelCount + carveReceipt.PlanetoidSolidVoxelCount, carveReceipt.TotalSolidVoxelCount);

        // Verify ComputePlanetoidSpawnPoint finds solid footing + 2-block headroom clearance on a compact planetoid.
        var smallCfg = PlanetoidConfig.CreateFloating(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            radius: 10.0f,
            reliefAmplitude: 1.0f,
            reliefFrequency: 2.0f,
            soilLayerThickness: 2.0f,
            cavernThreshold: 0.08f,
            hasSolidCore: true);
        var smallField = new FloatingPlanetoidField(new Vector3(0.0f, -200.0f, 0.0f));
        smallField.TryAdd(new FloatingPlanetoidEntry(in smallCfg, Vector3.Zero, gravityInfluenceRadius: 30.0f));
        var smallWorld = new VoxelWorld();
        int carvedChunks = smallField.CarvePlanetoidChunks(smallWorld, in hollowCfg, planetoidIndex: 0);
        Assert.True(carvedChunks > 0);

        bool spawnOk = smallField.ComputePlanetoidSpawnPoint(
            smallWorld,
            planetoidIndex: 0,
            preferredDirFromPlanetCenter: Vector3.UnitY,
            out Vector3 spawnPos,
            out Vector3 localUp,
            out RadialBodyState groundedBody);

        Assert.True(spawnOk);
        AssertFiniteVector(spawnPos);
        AssertFiniteVector(localUp);
        Assert.Equal(1.0f, localUp.Length(), precision: 3);
        Assert.True(Vector3.Dot(groundedBody.Up, localUp) > 0.999f);
        Assert.True(groundedBody.IsGrounded);
        Assert.False(smallWorld.GetVoxel(
            (int)MathF.Floor(spawnPos.X + (localUp.X * 1.5f)),
            (int)MathF.Floor(spawnPos.Y + (localUp.Y * 1.5f)),
            (int)MathF.Floor(spawnPos.Z + (localUp.Z * 1.5f))).IsSolid);
    }

    [Fact]
    public void HollowEarthPortalBridge_EvaluatesBidirectionalPortalAndManaLakeCrossings()
    {
        HollowEarthPortalBeacon beacon = HollowEarthPortalBeacon.CreateFullScale(
            seed: HollowEarthSeedMirror.CanonicalTestSeed);

        AssertFiniteVector(beacon.OverworldAnchor.Position);
        AssertFiniteVector(beacon.HollowEarthAnchor.Position);
        Assert.True(HollowEarthPortalBridge.IsInsidePortalTrigger(beacon.OverworldAnchor.Position, in beacon.OverworldAnchor));
        Assert.False(HollowEarthPortalBridge.IsInsidePortalTrigger(
            beacon.OverworldAnchor.Position + new Vector3(beacon.PortalRadiusMeters + 10.0f, 0.0f, 0.0f),
            in beacon.OverworldAnchor));

        HollowEarthPortalTravelerState traveler = HollowEarthPortalTravelerState.CreateInOverworld();
        var body = new RadialBodyState(
            beacon.OverworldAnchor.Position,
            beacon.HollowConfig.SphereCenter,
            gravitySign: 1.0f);

        // 1. Overworld -> Hollow Earth interior via TryEvaluateCrossing.
        bool crossedToHollow = HollowEarthPortalBridge.TryEvaluateCrossing(
            in beacon,
            microTickIndex: 100UL,
            ref traveler,
            ref body,
            out HollowEarthPortalTransition toHollow);

        Assert.True(crossedToHollow);
        Assert.True(toHollow.Teleported);
        Assert.Equal(HollowEarthCrossingKind.OverworldToHollowPortal, toHollow.Kind);
        Assert.Equal(HollowEarthRealmDomain.HollowEarthInterior, traveler.Domain);
        Assert.Equal(1.0f, toHollow.GravitySign);
        Assert.Equal(1, traveler.TotalCrossings);
        AssertFiniteVector(body.Position);
        AssertFiniteVector(toHollow.LocalUp);

        // 2. Cooldown blocks immediate re-trigger.
        bool cooldownBlocked = HollowEarthPortalBridge.TryEvaluatePortalCrossing(
            in beacon,
            microTickIndex: 110UL,
            ref traveler,
            ref body,
            out _);
        Assert.False(cooldownBlocked);

        // 3. Return trip Hollow Earth -> Overworld after cooldown expires.
        bool crossedToOverworld = HollowEarthPortalBridge.TryEvaluatePortalCrossing(
            in beacon,
            microTickIndex: 100UL + beacon.CooldownTicks,
            ref traveler,
            ref body,
            out HollowEarthPortalTransition toOverworld);

        Assert.True(crossedToOverworld);
        Assert.Equal(HollowEarthCrossingKind.HollowToOverworldPortal, toOverworld.Kind);
        Assert.Equal(HollowEarthRealmDomain.Overworld, traveler.Domain);
        Assert.Equal(2, traveler.TotalCrossings);

        // 4. Abyssal Pure Blue Mana Lake -> Outer Blue Sea of Mana crossing & outer rim exit.
        int surfaceY = (int)MathF.Round(beacon.OverworldSurfaceY);
        float lakeTopY = AbyssalManaLayerEngine.GetPureManaLakeTopWorldY(surfaceY, in beacon.AbyssalSettings);
        float barrierTopY = AbyssalManaLayerEngine.GetTripleBarrierTopWorldY(surfaceY, in beacon.AbyssalSettings);
        int lakeSampleY = (int)MathF.Floor(0.5f * (lakeTopY + barrierTopY));

        AbyssalStratumZone zone = HollowEarthPortalBridge.ClassifyOverworldAbyssalZone(
            beacon.Seed,
            worldX: 12,
            worldY: lakeSampleY,
            worldZ: -8,
            surfaceY: surfaceY,
            in beacon.AbyssalSettings);
        Assert.Equal(AbyssalStratumZone.PureManaLake, zone);

        HollowEarthPortalBridge.ComputeOuterManaSeaArrivalBand(
            in beacon.HollowConfig,
            out float minBandR,
            out float maxBandR);
        Assert.True(minBandR >= beacon.HollowConfig.OuterRadius);
        Assert.True(maxBandR <= beacon.HollowConfig.ManaSeaOuterRadius);

        body.Position = new Vector3(12.0f, lakeSampleY + 0.5f, -8.0f);
        ulong manaEnterTick = 100UL + (beacon.CooldownTicks * 2UL);
        bool enteredManaSea = HollowEarthPortalBridge.TryEvaluateManaLakeCrossing(
            in beacon,
            microTickIndex: manaEnterTick,
            ref traveler,
            ref body,
            out HollowEarthPortalTransition toManaSea);

        Assert.True(enteredManaSea);
        Assert.Equal(HollowEarthCrossingKind.AbyssalManaLakeToOuterManaSea, toManaSea.Kind);
        Assert.Equal(HollowEarthRealmDomain.HollowEarthOuterManaSea, traveler.Domain);
        float arrivalRadius = Vector3.Distance(body.Position, beacon.HollowConfig.SphereCenter);
        Assert.InRange(arrivalRadius, minBandR - 0.01f, maxBandR + 0.01f);
        AssertFiniteVector(body.Position);

        // Swim to outer rim of the outer Blue Sea of Mana to exit back to Overworld.
        Vector3 radialOut = Vector3.Normalize(body.Position - beacon.HollowConfig.SphereCenter);
        body.Position = beacon.HollowConfig.SphereCenter + (radialOut * (beacon.HollowConfig.ManaSeaOuterRadius - 1.0f));
        bool exitedManaSea = HollowEarthPortalBridge.TryEvaluateManaLakeCrossing(
            in beacon,
            microTickIndex: manaEnterTick + beacon.CooldownTicks,
            ref traveler,
            ref body,
            out HollowEarthPortalTransition exitManaSea);

        Assert.True(exitedManaSea);
        Assert.Equal(HollowEarthCrossingKind.OuterManaSeaToOverworldExit, exitManaSea.Kind);
        Assert.Equal(HollowEarthRealmDomain.Overworld, traveler.Domain);
        Assert.Equal(4, traveler.TotalCrossings);
    }

    [Fact]
    public void HollowEarthSeedMirror_ParsesCanonicalSeed_DerivesSubSeeds_AndProducesDeterministicTicks()
    {
        ulong parsedHex = HollowEarthSeedMirror.ParseOrHashSeed(HollowEarthSeedMirror.TestSeedText);
        Assert.Equal(HollowEarthSeedMirror.CanonicalTestSeed, parsedHex);

        ulong hashedLabelA = HollowEarthSeedMirror.ParseOrHashSeed("chimera_radial_domain");
        ulong hashedLabelB = HollowEarthSeedMirror.ParseOrHashSeed("chimera_radial_domain");
        ulong hashedOther = HollowEarthSeedMirror.ParseOrHashSeed("chimera_other_domain");
        Assert.Equal(hashedLabelA, hashedLabelB);
        Assert.NotEqual(hashedLabelA, hashedOther);

        ulong subA1 = HollowEarthSeedMirror.DeriveSubSeed(HollowEarthSeedMirror.CanonicalTestSeed, "dragon_sun"u8);
        ulong subA2 = HollowEarthSeedMirror.DeriveSubSeed(HollowEarthSeedMirror.CanonicalTestSeed, "dragon_sun"u8);
        ulong subB = HollowEarthSeedMirror.DeriveSubSeed(HollowEarthSeedMirror.CanonicalTestSeed, "planetoids"u8);
        Assert.Equal(subA1, subA2);
        Assert.NotEqual(subA1, subB);
        Assert.Equal(HollowEarthSeedMirror.SplitMix64(42UL), HollowEarthSeedMirror.SplitMix64(42UL));

        float surfaceY = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(
            HollowEarthSeedMirror.CanonicalTestSeed, 0.0f, 0.0f);
        int surfaceChunkY = (int)MathF.Floor(surfaceY / VoxelChunk.SizeY);
        var minChunk = new ChunkCoord(0, surfaceChunkY - 1, 0);
        var maxChunk = new ChunkCoord(0, surfaceChunkY + 1, 0);

        var mirrorA = new HollowEarthSeedMirror(HollowEarthSeedMirror.CanonicalTestSeed);
        var mirrorB = new HollowEarthSeedMirror(HollowEarthSeedMirror.CanonicalTestSeed);

        HollowEarthBaselineWorld baselineA = mirrorA.CreateBaselineWorld(minChunk, maxChunk);
        HollowEarthBaselineWorld baselineB = mirrorB.CreateBaselineWorld(minChunk, maxChunk);

        BaselineTickReceipt tick1A = mirrorA.VerifyBaselineTick(1UL);
        BaselineTickReceipt tick1B = mirrorB.VerifyBaselineTick(1UL);

        Assert.Equal(tick1A, tick1B);
        Assert.Equal(HollowEarthSeedMirror.CanonicalTestSeed, tick1A.Seed);
        Assert.Equal(3, tick1A.ChunkCount);
        Assert.True(tick1A.RemeshedChunks >= 0);
        Assert.True(tick1A.SolidProbeCount >= 0);
        AssertFiniteVector(tick1A.FirstProbePosition);

        BaselineTickReceipt tick2A = HollowEarthSeedMirror.VerifyBaselineTick(baselineA, 2UL);
        BaselineTickReceipt tick2B = HollowEarthSeedMirror.VerifyBaselineTick(baselineB, 2UL);
        Assert.Equal(tick2A, tick2B);
        Assert.NotEqual(tick1A.StateHash, tick2A.StateHash);
    }
}
