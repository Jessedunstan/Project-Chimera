using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Independent Invariant VI test suite for Milestone 5:
/// - FloatingPlanetoidField + PlanetoidGenerator + RadialGravityCollider unloaded-chunk solidity &amp; collision
/// - FloatingPlanetoidField.EvaluatePlanetoidSunShadow01 umbra, open sun, rim-mist, and god-rays
/// - PlanetoidShadowAndCryoEngine phase conversion, snowpack, steep-slope avalanches, ice compression,
///   frozen shaded rivers, and 0-byte steady-state GC allocation
/// - RadialFloraField swampy lush trees, hanging vines on Hollow Earth &amp; planetoids, and Erdtree/WorldTree mega-trees.
/// </summary>
public sealed class PlanetoidsErdtreeAndCryoTests
{
    private static FloatingPlanetoidField CreateSinglePlanetoidField(
        Vector3 sunCenter,
        Vector3 planetCenter,
        float planetRadius,
        out FloatingPlanetoidEntry entry)
    {
        var cfg = PlanetoidConfig.CreateFloating(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: planetCenter,
            radius: planetRadius,
            reliefAmplitude: 2.0f,
            reliefFrequency: 2.8f,
            soilLayerThickness: 2.5f,
            cavernThreshold: 0.0f,
            hasSolidCore: true,
            coreRadius: 6.0f);

        entry = new FloatingPlanetoidEntry(
            in cfg,
            planetCenter,
            gravityInfluenceRadius: planetRadius + 40.0f,
            transitionBandWidth: 16.0f,
            surfaceGravityAccel: RadialGravityCollider.DefaultGravityAccel);

        var field = new FloatingPlanetoidField(sunCenter);
        Assert.True(field.TryAdd(in entry));
        return field;
    }

    [Fact]
    public void PlanetoidSolidityAndRadialGravityCollider_PreventFallingThroughPlanetoids_WhenVoxelChunksUnloaded()
    {
        FloatingPlanetoidField field = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            hollowCenter: Vector3.Zero);
        HollowSphereConfig hollowCfg = HollowSphereConfig.CreateFullScale(HollowEarthSeedMirror.CanonicalTestSeed);

        FloatingPlanetoidEntry planet = field.GetEntry(0);
        Vector3 outwardDir = Vector3.Normalize(new Vector3(0.45f, 0.80f, 0.39f));
        float localSurfRadius = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in planet.Config, outwardDir);

        // Pick an interior crust voxel (safely inside outer radius, outside cavern core) and an exterior air voxel.
        Vector3 interiorPoint = planet.Center + (outwardDir * (planet.Radius - 2.0f));
        int ix = (int)MathF.Floor(interiorPoint.X);
        int iy = (int)MathF.Floor(interiorPoint.Y);
        int iz = (int)MathF.Floor(interiorPoint.Z);

        // Ensure PlanetoidGenerator & FloatingPlanetoidField agree on continuous and voxel solidity.
        Assert.True(PlanetoidGenerator.EvaluatePlanetoidSolid(interiorPoint, in planet.Config, out float genSdf) && genSdf <= 0.0f,
            $"Expected interior crust point to be solid in PlanetoidGenerator, sdf={genSdf}");
        Assert.True(field.EvaluatePlanetoidSolid(interiorPoint, out float fieldSdf, out Vector3 fieldNormal, out int hitIdx),
            $"Expected interior crust point to be solid in FloatingPlanetoidField, sdf={fieldSdf}");
        Assert.Equal(0, hitIdx);
        Assert.True(fieldSdf <= 0.0f);
        Assert.InRange(fieldNormal.Length(), 0.99f, 1.01f);

        // Find a guaranteed solid voxel near the crust along outwardDir.
        bool foundSolidVoxel = false;
        int solidVx = ix, solidVy = iy, solidVz = iz;
        for (float d = planet.Radius - 1.5f; d >= planet.Radius - 6.0f; d -= 0.5f)
        {
            Vector3 probe = planet.Center + (outwardDir * d);
            int vx = (int)MathF.Floor(probe.X);
            int vy = (int)MathF.Floor(probe.Y);
            int vz = (int)MathF.Floor(probe.Z);
            if (PlanetoidGenerator.IsSolidPlanetoidVoxel(in planet.Config, vx, vy, vz))
            {
                solidVx = vx;
                solidVy = vy;
                solidVz = vz;
                foundSolidVoxel = true;
                break;
            }
        }
        Assert.True(foundSolidVoxel, "Expected to locate a solid planetoid crust voxel.");
        Assert.True(field.IsSolidPlanetoidVoxel(solidVx, solidVy, solidVz, out int voxelPlanetIdx));
        Assert.Equal(0, voxelPlanetIdx);
        Assert.True(field.EvaluatePlanetoidSolid(solidVx, solidVy, solidVz));

        Vector3 exteriorAirPoint = planet.Center + (outwardDir * (planet.EffectiveOuterRadius + 10.0f));
        Assert.False(PlanetoidGenerator.EvaluatePlanetoidSolid(exteriorAirPoint, in planet.Config, out float airSdf));
        Assert.True(airSdf > 0.0f);
        Assert.False(field.IsSolidPlanetoidVoxel(
            (int)MathF.Floor(exteriorAirPoint.X),
            (int)MathF.Floor(exteriorAirPoint.Y),
            (int)MathF.Floor(exteriorAirPoint.Z)));
        Assert.False(field.EvaluatePlanetoidSolid(exteriorAirPoint, out _, out _, out _));

        // Unloaded VoxelWorld (zero chunks created/loaded).
        var unloadedWorld = new VoxelWorld();
        Assert.True(unloadedWorld.GetVoxel(solidVx, solidVy, solidVz).IsAir);

        // 1. Smooth SDF stepping with RadialGravityCollider.Step(..., in FloatingPlanetoidField): Hero must land on surface and stay grounded.
        Vector3 dropStart = planet.Center + (outwardDir * (localSurfRadius + 4.5f));
        var smoothBody = new RadialBodyState(dropStart, planet.Center, gravitySign: -1.0f);
        for (int tick = 0; tick < 180; tick++)
        {
            RadialGravityCollider.Step(unloadedWorld, in field, ref smoothBody, RadialInput.Idle, useSmoothSdf: true);
        }

        float settledDistSmooth = Vector3.Distance(smoothBody.Position, planet.Center);
        Assert.True(smoothBody.IsGrounded, "Hero should be grounded on floating planetoid even with unloaded chunks (smooth SDF).");
        Assert.True(settledDistSmooth >= localSurfRadius - 0.35f && settledDistSmooth <= localSurfRadius + 1.5f,
            $"Hero fell through or floated off planetoid (smooth): dist={settledDistSmooth:F2}m vs surface={localSurfRadius:F2}m");

        // 2. Discrete voxel fallback stepping (useSmoothSdf: false) on unloaded world must also prevent falling through.
        var discreteBody = new RadialBodyState(dropStart, planet.Center, gravitySign: -1.0f);
        for (int tick = 0; tick < 180; tick++)
        {
            RadialGravityCollider.Step(unloadedWorld, in field, ref discreteBody, RadialInput.Idle, useSmoothSdf: false);
        }

        float settledDistDiscrete = Vector3.Distance(discreteBody.Position, planet.Center);
        Assert.True(discreteBody.IsGrounded, "Hero should be grounded on floating planetoid even with unloaded chunks (discrete fallback).");
        Assert.True(settledDistDiscrete >= localSurfRadius - 2.0f && settledDistDiscrete <= localSurfRadius + 2.0f,
            $"Hero fell through planetoid (discrete): dist={settledDistDiscrete:F2}m vs surface={localSurfRadius:F2}m");

        // 3. Composite Hollow Earth + FloatingPlanetoidField Step with unloaded chunks keeps Hero on planetoid.
        var compositeBody = new RadialBodyState(dropStart, planet.Center, gravitySign: -1.0f);
        for (int tick = 0; tick < 180; tick++)
        {
            RadialGravityCollider.Step(unloadedWorld, in hollowCfg, in field, ref compositeBody, RadialInput.Idle, useSmoothSdf: true);
        }
        float settledDistComposite = Vector3.Distance(compositeBody.Position, planet.Center);
        Assert.True(compositeBody.IsGrounded);
        Assert.True(settledDistComposite >= localSurfRadius - 0.35f,
            $"Hero fell through planetoid in composite Step: dist={settledDistComposite:F2}m vs surface={localSurfRadius:F2}m");

        // 4. ResolvePlanetoidCollision pushes an embedded/penetrating Hero back out onto the surface when chunks are unloaded.
        Vector3 embeddedPos = planet.Center + (outwardDir * (localSurfRadius - 0.55f));
        var embeddedBody = new RadialBodyState(embeddedPos, planet.Center, gravitySign: -1.0f);
        RadialGravityCollider.ResolvePlanetoidCollision(unloadedWorld, in field, ref embeddedBody, useSmoothSdf: true);
        float resolvedDist = Vector3.Distance(embeddedBody.Position, planet.Center);
        Assert.True(resolvedDist >= localSurfRadius - 0.05f,
            $"ResolvePlanetoidCollision failed to depenetrate Hero: {resolvedDist:F2}m < {localSurfRadius:F2}m");

        var embeddedCompositeBody = new RadialBodyState(embeddedPos, planet.Center, gravitySign: -1.0f);
        RadialGravityCollider.ResolvePlanetoidCollision(unloadedWorld, in hollowCfg, in field, ref embeddedCompositeBody, useSmoothSdf: true);
        Assert.True(Vector3.Distance(embeddedCompositeBody.Position, planet.Center) >= localSurfRadius - 0.05f);
    }

    [Fact]
    public void EvaluatePlanetoidSunShadow01_ProjectsDeterministicUmbraOpenSunRimMistAndGodRays()
    {
        Vector3 sunCenter = Vector3.Zero;
        Vector3 planetCenter = new(0.0f, -200.0f, 0.0f);
        const float planetRadius = 36.0f;
        FloatingPlanetoidField field = CreateSinglePlanetoidField(sunCenter, planetCenter, planetRadius, out _);

        // Directly behind the planetoid on the 420m Hollow Earth shell: deep umbra.
        Vector3 umbraPos = new(0.0f, -420.0f, 0.0f);
        float umbraShadowA = field.EvaluatePlanetoidSunShadow01(umbraPos, sunCenter, out float umbraRimA, out float umbraGodA);
        float umbraShadowB = field.EvaluatePlanetoidSunShadow01(umbraPos, sunCenter, out float umbraRimB, out float umbraGodB);

        Assert.Equal(umbraShadowA, umbraShadowB);
        Assert.Equal(umbraRimA, umbraRimB);
        Assert.Equal(umbraGodA, umbraGodB);
        Assert.True(umbraShadowA > 0.85f, $"Expected deep umbra shadow > 0.85, got {umbraShadowA}");

        // Open sun far away from the shadow cone (orthogonal to planetoid direction).
        Vector3 openSunPos = new(420.0f, 0.0f, 0.0f);
        float openShadow = field.EvaluatePlanetoidSunShadow01(openSunPos, sunCenter, out float openRim, out float openGod);
        Assert.Equal(0.0f, openShadow);
        Assert.Equal(0.0f, openRim);
        Assert.Equal(0.0f, openGod);

        // Sunward side of the planetoid (between sun and planetoid) must not self-shadow.
        Vector3 sunwardPos = planetCenter + new Vector3(0.0f, planetRadius + 0.5f, 0.0f);
        float sunwardShadow = field.EvaluatePlanetoidSunShadow01(sunwardPos, sunCenter, out _, out _);
        Assert.Equal(0.0f, sunwardShadow);

        // Near shadow edge (penumbra): perpendicular ratio u ~= 1.0 at shell distance 420m -> perp at shell ~= 420/200 * 36 = 75.6m.
        // Sweep across the penumbra edge to verify both rimMistFactor01 > 0 and godRayFactor01 > 0.
        bool sawRimMistAndGodRay = false;
        float maxEdgeRim = 0.0f;
        float maxEdgeGodRay = 0.0f;
        for (float offsetX = 55.0f; offsetX <= 105.0f; offsetX += 2.5f)
        {
            Vector3 edgePos = Vector3.Normalize(new Vector3(offsetX, -420.0f, 0.0f)) * 420.0f;
            float s = field.EvaluatePlanetoidSunShadow01(edgePos, sunCenter, sunRadius: 28.0f, out float rim, out float god);
            maxEdgeRim = MathF.Max(maxEdgeRim, rim);
            maxEdgeGodRay = MathF.Max(maxEdgeGodRay, god);
            if (rim > 0.0f && god > 0.0f)
            {
                sawRimMistAndGodRay = true;
            }
            Assert.InRange(s, 0.0f, 1.0f);
            Assert.InRange(rim, 0.0f, 1.0f);
            Assert.InRange(god, 0.0f, 1.0f);
        }

        Assert.True(sawRimMistAndGodRay,
            $"Expected rimMistFactor01 > 0 and godRayFactor01 > 0 near shadow edge; maxRim={maxEdgeRim:F4}, maxGod={maxEdgeGodRay:F4}");
    }

    [Fact]
    public void PlanetoidShadowAndCryoEngine_SimulatesPhaseConversionAvalancheCompressionFrozenRiver_AndZeroGc()
    {
        Vector3 sunCenter = Vector3.Zero;
        Vector3 planetCenter = new(0.0f, -200.0f, 0.0f);
        FloatingPlanetoidField field = CreateSinglePlanetoidField(sunCenter, planetCenter, 36.0f, out _);

        var cfg = new PlanetoidCryoConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sunCenter: sunCenter,
            sunRadius: 28.0f,
            ambientMistDensity01: 0.75f,
            ambientRainIntensity01: 0.30f,
            snowAccumulationRateMetersPerSec: 0.45f,
            snowCompressionDepthThresholdMeters: 1.00f,
            snowCompressionRatePerSec: 0.60f,
            avalancheSlopeThresholdSin: 0.48f,
            avalancheSnowShearThresholdMeters: 0.65f,
            riverFreezeShadowThreshold01: 0.45f,
            riverFreezeRateMetersPerSec: 0.30f,
            riverFrozenMinCrustMeters: 0.04f);

        var engine = PlanetoidShadowAndCryoEngine.Create(in cfg);

        // Column 0: Open sun flat ground -> mist condenses to rain, zero snow.
        Vector3 sunColPos = new(420.0f, 0.0f, 0.0f);
        int sunIdx = engine.RegisterColumn(sunColPos, -Vector3.UnitX, slopeSin01: 0.05f, downhillDir: Vector3.UnitZ, isRiverWaterway: false);

        // Column 1: Shaded flat deep-snowpack column -> mist/rain turns to snow, accumulates and compresses into ice.
        Vector3 shadeFlatPos = new(0.0f, -420.0f, 0.0f);
        int shadeFlatIdx = engine.RegisterColumn(shadeFlatPos, Vector3.UnitY, slopeSin01: 0.10f, downhillDir: Vector3.UnitX, isRiverWaterway: false);

        // Column 2: Steep shaded slope -> accumulates snow then triggers avalanche downhill toward Column 3.
        Vector3 steepShadePos = new(4.0f, -420.0f, 0.0f);
        Vector3 gentleCatchPos = new(10.0f, -420.0f, 0.0f);
        int steepIdx = engine.RegisterColumn(steepShadePos, Vector3.UnitY, slopeSin01: 0.78f, downhillDir: Vector3.UnitX, isRiverWaterway: false);
        int catchIdx = engine.RegisterColumn(gentleCatchPos, Vector3.UnitY, slopeSin01: 0.08f, downhillDir: Vector3.UnitX, isRiverWaterway: false);

        // Column 4: Shaded river waterway -> freezes into solid ice crust.
        Vector3 shadeRiverPos = new(-6.0f, -420.0f, 0.0f);
        int shadeRiverIdx = engine.RegisterColumn(shadeRiverPos, Vector3.UnitY, slopeSin01: 0.02f, downhillDir: Vector3.UnitZ, isRiverWaterway: true);

        // Column 5: Sunlit river waterway -> remains unfrozen.
        Vector3 sunRiverPos = new(420.0f, 0.0f, 12.0f);
        int sunRiverIdx = engine.RegisterColumn(sunRiverPos, -Vector3.UnitX, slopeSin01: 0.02f, downhillDir: Vector3.UnitZ, isRiverWaterway: true);

        Assert.Equal(0, sunIdx);
        Assert.Equal(1, shadeFlatIdx);
        Assert.Equal(2, steepIdx);
        Assert.Equal(3, catchIdx);
        Assert.Equal(4, shadeRiverIdx);
        Assert.Equal(5, sunRiverIdx);

        bool observedAvalanche = false;
        Vector3 observedAvalancheVelocity = Vector3.Zero;
        float steepSnowPeakBeforeAvalanche = 0.0f;
        float catchSnowBeforeAvalanche = 0.0f;
        float catchSnowAfterRunout = 0.0f;

        // Run 300 ticks (5 seconds at 60Hz).
        for (ulong tick = 1; tick <= 300; tick++)
        {
            engine.Step(tick, in field);

            CryoColumnState steepCol = engine.Columns[steepIdx];
            if (!observedAvalanche)
            {
                if (steepCol.SnowThicknessMeters > steepSnowPeakBeforeAvalanche)
                {
                    steepSnowPeakBeforeAvalanche = steepCol.SnowThicknessMeters;
                    catchSnowBeforeAvalanche = engine.Columns[catchIdx].SnowThicknessMeters;
                }

                if (steepCol.AvalancheActive != 0)
                {
                    observedAvalanche = true;
                    observedAvalancheVelocity = steepCol.AvalancheVelocity;
                }
            }
            else if (engine.Columns[catchIdx].SnowThicknessMeters > catchSnowAfterRunout)
            {
                catchSnowAfterRunout = engine.Columns[catchIdx].SnowThicknessMeters;
            }
        }

        // 1. Mist -> rain in sun vs mist/rain -> snow in shade.
        CryoColumnState sunCol = engine.Columns[sunIdx];
        Assert.Equal(0.0f, sunCol.Shadow01);
        Assert.True(sunCol.RainRate01 > 0.0f, "Expected positive rain rate in sunlit zone.");
        Assert.Equal(0.0f, sunCol.SnowRate01);
        Assert.Equal(0.0f, sunCol.SnowThicknessMeters);

        CryoColumnSample sunSample = engine.EvaluateCryoColumn(sunColPos, in field);
        Assert.Equal(CryoPrecipitationPhase.Rain, sunSample.PrecipitationPhase);

        CryoColumnState shadeCol = engine.Columns[shadeFlatIdx];
        Assert.True(shadeCol.Shadow01 > 0.85f);
        Assert.Equal(0.0f, shadeCol.RainRate01);
        Assert.True(shadeCol.SnowRate01 > 0.0f, "Expected positive snow rate in planetoid shade.");
        Assert.True(shadeCol.SnowThicknessMeters > 0.5f, $"Expected snow accumulation in shade, got {shadeCol.SnowThicknessMeters:F3}m");

        CryoColumnSample shadeSample = engine.EvaluateCryoColumn(shadeFlatPos, in field);
        Assert.Equal(CryoPrecipitationPhase.Snow, shadeSample.PrecipitationPhase);

        // 2. Avalanche on steep shaded slope + downhill mass transfer.
        Assert.True(observedAvalanche, "Expected steep shaded snowpack to trigger an avalanche.");
        Assert.True(observedAvalancheVelocity.Length() > 1.0f, "Expected non-zero avalanche velocity.");
        Assert.True(engine.TotalAvalanchesTriggered >= 1);
        Assert.True(catchSnowAfterRunout > catchSnowBeforeAvalanche + 0.15f,
            $"Expected avalanche mass transfer onto downhill gentle column: before={catchSnowBeforeAvalanche:F3}m, after={catchSnowAfterRunout:F3}m");

        // 3. Deep snow -> compressed glacial ice above compression depth.
        Assert.True(shadeCol.CompressedIceMeters > 0.05f,
            $"Expected deep snowpack to compress into glacial ice, got {shadeCol.CompressedIceMeters:F4}m");

        // 4. Frozen shaded river vs unfrozen sunlit river.
        CryoColumnState shadeRiver = engine.Columns[shadeRiverIdx];
        CryoColumnState sunRiver = engine.Columns[sunRiverIdx];
        Assert.Equal((byte)1, shadeRiver.IsRiverFrozen);
        Assert.True(shadeRiver.IceCrustThicknessMeters >= cfg.RiverFrozenMinCrustMeters);
        Assert.Equal((byte)0, sunRiver.IsRiverFrozen);
        Assert.Equal(0.0f, sunRiver.IceCrustThicknessMeters);
        Assert.True(engine.TotalFrozenRiverColumns >= 1);

        CryoColumnSample riverSample = engine.EvaluateCryoColumn(shadeRiverPos, in field, isRiverWaterway: true);
        Assert.True(riverSample.IsRiverFrozen);
        Assert.True(riverSample.IceCrustThicknessMeters > 0.0f);

        // 5. Region evaluation + steady-state 0-byte GC across 60Hz ticks.
        Span<Vector3> queryPositions = stackalloc Vector3[4];
        queryPositions[0] = sunColPos;
        queryPositions[1] = shadeFlatPos;
        queryPositions[2] = gentleCatchPos;
        queryPositions[3] = shadeRiverPos;
        Span<CryoColumnSample> samplesOut = stackalloc CryoColumnSample[4];

        // Warm up JIT before measuring GC delta.
        engine.Step(301UL, in field);
        _ = engine.EvaluateRegion(in field, queryPositions, samplesOut);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong tick = 302UL; tick < 422UL; tick++)
        {
            engine.Step(tick, in field);
        }
        CryoRegionSummary summary = engine.EvaluateRegion(in field, queryPositions, samplesOut);
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.Equal(4, summary.EvaluatedCount);
        Assert.True(summary.FrozenRiverSampleCount >= 1);
        Assert.True(summary.RainSampleCount >= 1);
        Assert.True(summary.SnowSampleCount >= 1);
        Assert.True(summary.TotalCompressedIceMeters > 0.0f);
    }

    [Fact]
    public void RadialFloraField_GeneratesSwampyHangingVineTreesOnBothHollowEarthAndPlanetoids_AndGiantErdtreeMegaTrees()
    {
        HollowSphereConfig hollowCfg = HollowSphereConfig.CreateFullScale(HollowEarthSeedMirror.CanonicalTestSeed);
        FloatingPlanetoidField planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            hollowCenter: hollowCfg.SphereCenter);
        var dragonSun = new DragonSunLighting(hollowCfg.Seed, hollowCfg.SphereCenter);

        var flora = new RadialFloraField(in hollowCfg, in planetoids, dragonSun, microTickIndex: 0);
        ReadOnlySpan<RadialTreeInstance> trees = flora.AllTrees;
        Assert.True(trees.Length > 0);

        var hollowSwampArchetypes = new HashSet<RadialFloraArchetype>();
        var planetoidSwampArchetypes = new HashSet<RadialFloraArchetype>();
        int hollowHangingVineCount = 0;
        int planetoidHangingVineCount = 0;
        int erdtreeAvatarCount = 0;
        int worldTreeMegaCount = 0;

        for (int i = 0; i < trees.Length; i++)
        {
            ref readonly RadialTreeInstance tree = ref trees[i];

            if (tree.IsOnHollowEarth)
            {
                if (tree.IsSwampyTree)
                {
                    hollowSwampArchetypes.Add(tree.Archetype);
                }
                if (tree.HasHangingVines)
                {
                    hollowHangingVineCount++;
                }
                if (tree.Archetype == RadialFloraArchetype.ErdtreeAvatar)
                {
                    erdtreeAvatarCount++;
                    Assert.True(tree.HeightMeters >= 45.0f, $"ErdtreeAvatar height {tree.HeightMeters:F2}m < 45m");
                    Assert.True(tree.IsMegaWorldTree);
                }
                else if (tree.Archetype == RadialFloraArchetype.WorldTreeMega)
                {
                    worldTreeMegaCount++;
                    Assert.True(tree.HeightMeters >= 45.0f, $"WorldTreeMega height {tree.HeightMeters:F2}m < 45m");
                    Assert.True(tree.IsMegaWorldTree);
                }
            }
            else if (tree.IsOnPlanetoid)
            {
                if (tree.IsSwampyTree)
                {
                    planetoidSwampArchetypes.Add(tree.Archetype);
                }
                if (tree.HasHangingVines)
                {
                    planetoidHangingVineCount++;
                }
            }
        }

        Assert.Contains(RadialFloraArchetype.SwampCypress, hollowSwampArchetypes);
        Assert.Contains(RadialFloraArchetype.Mangrove, hollowSwampArchetypes);
        Assert.Contains(RadialFloraArchetype.HangingVineTree, hollowSwampArchetypes);

        Assert.Contains(RadialFloraArchetype.SwampCypress, planetoidSwampArchetypes);
        Assert.Contains(RadialFloraArchetype.Mangrove, planetoidSwampArchetypes);
        Assert.Contains(RadialFloraArchetype.HangingVineTree, planetoidSwampArchetypes);

        Assert.True(hollowHangingVineCount > 0, "Expected hanging vine trees on Hollow Earth shell.");
        Assert.True(planetoidHangingVineCount > 0, "Expected hanging vine trees on floating planetoids.");
        Assert.True(erdtreeAvatarCount > 0, "Expected giant ErdtreeAvatar mega-trees (>=45m) on Hollow Earth.");
        Assert.True(worldTreeMegaCount > 0, "Expected giant WorldTreeMega trees (>=45m) on Hollow Earth.");
    }
}
