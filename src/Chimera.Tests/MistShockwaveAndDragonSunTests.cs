using System;
using System.IO;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Biomes;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Independent Milestone 4 verification suite (Invariant VI):
/// - <see cref="DragonSunLighting"/> moving sunspots, differential 60Hz rotation, umbra/penumbra darkening, and 0B steady-state GC.
/// - <see cref="DragonSunLighting"/> aetheric solar flares (Swelling, Warping, Detaching, DriftingWisp), proximity boost, and 0B steady-state GC.
/// - <see cref="LowlandMistShockwaveEngine"/> / <see cref="LowlandMistShockwaveState"/> basin/swamp mist density, outward shockwave ring emission,
///   mist clearance along the expanding ring, and 0B steady-state GC.
/// - Architectural wiring across MainWorld.RadialHollowEarth.Step.cs, VisualMeshes.cs, and VisualMeshes.Shaders.cs.
/// </summary>
public sealed class MistShockwaveAndDragonSunTests
{
    private static string FindRepoRoot()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8; i++)
        {
            if (File.Exists(Path.Combine(dir, "Chimera.sln")))
            {
                return dir;
            }

            DirectoryInfo? parent = Directory.GetParent(dir);
            if (parent == null)
            {
                break;
            }

            dir = parent.FullName;
        }

        throw new DirectoryNotFoundException("Could not locate Chimera.sln from test base directory.");
    }

    [Fact]
    public void DragonSunLighting_Sunspots_Deterministic60HzDrift_AndValidUmbraPenumbraRadii()
    {
        var config = DragonSunConfig.CreateForHollowScale(innerRadius: 5000.0f);
        var sunA = new DragonSunLighting(in config);
        var sunB = new DragonSunLighting(in config);

        Span<SunspotSample> spotsT0A = stackalloc SunspotSample[DragonSunLighting.MaxSunspots];
        Span<SunspotSample> spotsT0B = stackalloc SunspotSample[DragonSunLighting.MaxSunspots];
        Span<SunspotSample> spotsT600 = stackalloc SunspotSample[DragonSunLighting.MaxSunspots];

        int countA = sunA.EvaluateSunspots(microTickIndex: 120UL, spotsT0A);
        int countB = sunB.EvaluateSunspots(microTickIndex: 120UL, spotsT0B);
        int countLater = sunA.EvaluateSunspots(microTickIndex: 720UL, spotsT600);

        Assert.Equal(DragonSunLighting.MaxSunspots, countA);
        Assert.Equal(countA, countB);
        Assert.Equal(countA, countLater);

        for (int i = 0; i < countA; i++)
        {
            SunspotSample a = spotsT0A[i];
            SunspotSample b = spotsT0B[i];
            SunspotSample later = spotsT600[i];

            Assert.Equal(a, b);
            Assert.Equal(i, a.SpotId);
            Assert.True(a.IsActive);
            Assert.True(a.UmbraAngularRadiusRad > 0.0f);
            Assert.True(a.PenumbraAngularRadiusRad > a.UmbraAngularRadiusRad);
            Assert.InRange(a.DarknessIntensity01, 0.01f, 1.0f);
            Assert.InRange(MathF.Abs(a.UnitDirection.Length() - 1.0f), 0.0f, 1e-4f);

            float surfaceDist = Vector3.Distance(a.SurfaceWorldPos, config.SphereCenter);
            Assert.InRange(MathF.Abs(surfaceDist - config.ReferenceRadius), 0.0f, 1e-2f);

            // Over 10 seconds (600 ticks at 60Hz), deterministic differential rotation shifts spot direction/longitude.
            float angleMoved = MathF.Acos(Math.Clamp(Vector3.Dot(a.UnitDirection, later.UnitDirection), -1.0f, 1.0f));
            Assert.True(angleMoved > 0.1f, $"Expected sunspot {i} to drift across photosphere, moved {angleMoved:F4} rad.");
            Assert.NotEqual(a.LongitudeRad, later.LongitudeRad);
        }

        // Verify umbra > penumbra > outside darkening falloff along spot center and antipode.
        SunspotSample spot0 = sunA.EvaluateSunspot(0, microTickIndex: 120UL);
        Vector3 spotDir = spot0.UnitDirection;
        Vector3 perp = MathF.Abs(spotDir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 tangent = Vector3.Normalize(Vector3.Cross(spotDir, perp));

        float midUmbraAngle = spot0.UmbraAngularRadiusRad * 0.5f;
        float midPenumbraAngle = (spot0.UmbraAngularRadiusRad + spot0.PenumbraAngularRadiusRad) * 0.5f;
        float outsideAngle = MathF.Min(MathF.PI * 0.95f, spot0.PenumbraAngularRadiusRad * 1.35f);

        Vector3 umbraDir = Vector3.Normalize(spotDir * MathF.Cos(midUmbraAngle) + tangent * MathF.Sin(midUmbraAngle));
        Vector3 penumbraDir = Vector3.Normalize(spotDir * MathF.Cos(midPenumbraAngle) + tangent * MathF.Sin(midPenumbraAngle));
        Vector3 outsideDir = Vector3.Normalize(spotDir * MathF.Cos(outsideAngle) + tangent * MathF.Sin(outsideAngle));

        float centerDark = spot0.EvaluateDarkeningAtDirection(spotDir);
        float umbraDark = spot0.EvaluateDarkeningAtDirection(umbraDir);
        float penumbraDark = spot0.EvaluateDarkeningAtDirection(penumbraDir);
        float outsideDark = spot0.EvaluateDarkeningAtDirection(outsideDir);

        Assert.True(centerDark >= umbraDark && umbraDark > penumbraDark);
        Assert.True(penumbraDark > 0.0f);
        Assert.Equal(0.0f, outsideDark);

        // Combined darkening at spot center must match strong umbra darkening; zero/NaN vectors are safe.
        float combinedAtSpot = sunA.EvaluateSunspotDarkeningAtDirection(spotDir, microTickIndex: 120UL);
        Assert.True(combinedAtSpot >= centerDark - 1e-4f);
        Assert.InRange(combinedAtSpot, 0.0f, 1.0f);
        Assert.Equal(0.0f, sunA.EvaluateSunspotDarkeningAtDirection(Vector3.Zero, 120UL));
        Assert.Equal(0.0f, sunA.EvaluateSunspotDarkeningAtDirection(new Vector3(float.NaN, 0.0f, 0.0f), 120UL));
    }

    [Fact]
    public void DragonSunLighting_Sunspots_ZeroByteSteadyStateGc()
    {
        var sun = new DragonSunLighting(DragonSunConfig.CreateForHollowScale(innerRadius: 5000.0f));
        Span<SunspotSample> buffer = stackalloc SunspotSample[DragonSunLighting.MaxSunspots];

        // Warm up JIT
        for (ulong t = 0; t < 20; t++)
        {
            _ = sun.EvaluateSunspots(t, buffer);
            _ = sun.EvaluateSunspot(0, t);
            _ = sun.EvaluateSunspotDarkeningAtDirection(Vector3.UnitX, t);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        float accum = 0.0f;
        for (ulong t = 100; t < 1100; t++)
        {
            int n = sun.EvaluateSunspots(t, buffer);
            accum += buffer[0].EvaluateDarkeningAtDirection(Vector3.UnitX);
            accum += sun.EvaluateSunspotDarkeningAtDirection(Vector3.UnitZ, t);
            accum += n;
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(float.IsFinite(accum));
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void DragonSunLighting_SolarFlares_LifecyclePhases_AndProximityBoost()
    {
        var config = DragonSunConfig.CreateForHollowScale(innerRadius: 5000.0f);
        var sun = new DragonSunLighting(in config);

        bool sawSwelling = false;
        bool sawWarping = false;
        bool sawDetaching = false;
        bool sawDriftingWisp = false;
        float maxArchSwelling = 0.0f;
        float maxArchDrifting = 0.0f;

        // Sweep 1,200 ticks (20s at 60Hz) to cover the full flare cycle (10..17.5s).
        for (ulong tick = 0; tick < 1200; tick += 3)
        {
            SolarFlareArc flare = sun.EvaluateSolarFlare(flareIndex: 0, microTickIndex: tick, playerDistToSun: 2500.0f);
            Assert.True(float.IsFinite(flare.ApexWorldPos.X) && float.IsFinite(flare.ApexWorldPos.Y) && float.IsFinite(flare.ApexWorldPos.Z));
            Assert.True(float.IsFinite(flare.AethericIntensity));

            Vector3 pMid = flare.EvaluateArcPoint(0.5f);
            Assert.True(float.IsFinite(pMid.X) && float.IsFinite(pMid.Y) && float.IsFinite(pMid.Z));

            switch (flare.Phase)
            {
                case AethericSolarFlarePhase.Swelling:
                    sawSwelling = true;
                    Assert.Equal(0, flare.IsDetachedWisp);
                    Assert.Equal(0.0f, flare.DetachFraction01);
                    maxArchSwelling = MathF.Max(maxArchSwelling, flare.ArchHeightMeters);
                    break;
                case AethericSolarFlarePhase.Warping:
                    sawWarping = true;
                    Assert.Equal(0, flare.IsDetachedWisp);
                    Assert.True(flare.WarpDisplacementMeters > 0.0f);
                    break;
                case AethericSolarFlarePhase.Detaching:
                    sawDetaching = true;
                    Assert.InRange(flare.DetachFraction01, 0.0f, 1.0f);
                    break;
                case AethericSolarFlarePhase.DriftingWisp:
                    sawDriftingWisp = true;
                    Assert.Equal(1, flare.IsDetachedWisp);
                    Assert.Equal(1.0f, flare.DetachFraction01);
                    Assert.True(flare.WispVelocity.LengthSquared() > 0.0f);
                    maxArchDrifting = MathF.Max(maxArchDrifting, flare.ArchHeightMeters);
                    break;
            }
        }

        Assert.True(sawSwelling, "Expected Swelling phase during 20s solar flare sweep.");
        Assert.True(sawWarping, "Expected Warping phase during 20s solar flare sweep.");
        Assert.True(sawDetaching, "Expected Detaching phase during 20s solar flare sweep.");
        Assert.True(sawDriftingWisp, "Expected DriftingWisp phase during 20s solar flare sweep.");
        Assert.True(maxArchDrifting > maxArchSwelling, $"Expected detached wisp altitude ({maxArchDrifting:F1}) > swelling ({maxArchSwelling:F1}).");

        // Verify proximity boost when playerDistToSun decreases toward photosphere.
        Span<SunspotSample> spotsFar = stackalloc SunspotSample[DragonSunLighting.MaxSunspots];
        Span<SunspotSample> spotsClose = stackalloc SunspotSample[DragonSunLighting.MaxSunspots];
        Span<SolarFlareArc> flaresFar = stackalloc SolarFlareArc[DragonSunLighting.MaxSolarFlares];
        Span<SolarFlareArc> flaresClose = stackalloc SolarFlareArc[DragonSunLighting.MaxSolarFlares];

        const ulong probeTick = 360UL;
        DragonSunPhenomenaSummary farSummary = sun.EvaluateSolarPhenomena(
            probeTick, playerDistToSun: 9000.0f, spotsFar, flaresFar, out int sFar, out int fFar);
        DragonSunPhenomenaSummary closeSummary = sun.EvaluateSolarPhenomena(
            probeTick, playerDistToSun: 1150.0f, spotsClose, flaresClose, out int sClose, out int fClose);

        Assert.Equal(DragonSunLighting.MaxSunspots, sFar);
        Assert.Equal(DragonSunLighting.MaxSolarFlares, fFar);
        Assert.Equal(sFar, sClose);
        Assert.Equal(fFar, fClose);

        Assert.True(closeSummary.ProximityBoostFactor > farSummary.ProximityBoostFactor);
        Assert.True(closeSummary.PeakFlareIntensity > farSummary.PeakFlareIntensity);

        // Find an active flare and verify radiance at its apex increases with proximity.
        int activeIdx = -1;
        for (int i = 0; i < fClose; i++)
        {
            if (flaresClose[i].IsActive)
            {
                activeIdx = i;
                break;
            }
        }
        Assert.True(activeIdx >= 0, "Expected at least one active flare at probe tick.");
        Assert.True(flaresClose[activeIdx].AethericIntensity > flaresFar[activeIdx].AethericIntensity);

        float farRadiance = sun.EvaluateSolarFlareRadianceAtPoint(flaresFar[activeIdx].ApexWorldPos, probeTick, playerDistToSun: 9000.0f);
        float closeRadiance = sun.EvaluateSolarFlareRadianceAtPoint(flaresClose[activeIdx].ApexWorldPos, probeTick, playerDistToSun: 1150.0f);
        Assert.True(closeRadiance > farRadiance);
    }

    [Fact]
    public void DragonSunLighting_SolarFlares_ZeroByteSteadyStateGc()
    {
        var sun = new DragonSunLighting(DragonSunConfig.CreateForHollowScale(innerRadius: 5000.0f));
        Span<SunspotSample> spots = stackalloc SunspotSample[DragonSunLighting.MaxSunspots];
        Span<SolarFlareArc> flares = stackalloc SolarFlareArc[DragonSunLighting.MaxSolarFlares];

        // Warm up JIT
        for (ulong t = 0; t < 20; t++)
        {
            _ = sun.EvaluateSolarPhenomena(t, 1500.0f, spots, flares, out _, out _);
            _ = sun.EvaluateSolarFlares(t, 1500.0f, flares);
            _ = sun.EvaluateSolarFlare(0, t, 1500.0f);
            _ = sun.EvaluateSolarFlareRadianceAtPoint(new Vector3(1200.0f, 0.0f, 0.0f), t, 1500.0f);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        float accum = 0.0f;
        for (ulong t = 100; t < 600; t++)
        {
            DragonSunPhenomenaSummary summary = sun.EvaluateSolarPhenomena(t, 1400.0f, spots, flares, out _, out int fc);
            accum += summary.PeakFlareIntensity;
            accum += sun.EvaluateSolarFlareRadianceAtPoint(flares[0].ApexWorldPos, t, 1400.0f);
            accum += fc;
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(float.IsFinite(accum));
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void LowlandMistShockwaveEngine_HigherMistDensityInLowlandSwampBasins()
    {
        var engine = new LowlandMistShockwaveEngine(LowlandMistConfig.Default);

        float swampBasinDensity = engine.EvaluateAmbientMistDensity01(
            worldPos: new Vector3(12.0f, 2.0f, -18.0f),
            surfaceElevation: 0.5f,
            moisture01: 0.92f,
            riverValleyFactor01: 0.85f,
            biomeId: BiomeId.Swamp,
            microTickIndex: 120UL);

        float meadowMidlandDensity = engine.EvaluateAmbientMistDensity01(
            worldPos: new Vector3(12.0f, 18.0f, -18.0f),
            surfaceElevation: 16.5f,
            moisture01: 0.50f,
            riverValleyFactor01: 0.15f,
            biomeId: BiomeId.Meadow,
            microTickIndex: 120UL);

        float desertHighRidgeDensity = engine.EvaluateAmbientMistDensity01(
            worldPos: new Vector3(12.0f, 45.0f, -18.0f),
            surfaceElevation: 43.5f,
            moisture01: 0.08f,
            riverValleyFactor01: 0.0f,
            biomeId: BiomeId.Desert,
            microTickIndex: 120UL);

        float aboveCeilingDensity = engine.EvaluateAmbientMistDensity01(
            worldPos: new Vector3(12.0f, 30.0f, -18.0f),
            surfaceElevation: 0.5f,
            moisture01: 0.95f,
            riverValleyFactor01: 0.90f,
            biomeId: BiomeId.MangroveSwamp,
            microTickIndex: 120UL);

        Assert.True(swampBasinDensity > 0.25f, $"Expected thick swamp basin mist, got {swampBasinDensity:F4}");
        Assert.True(swampBasinDensity > meadowMidlandDensity * 1.8f, $"Swamp {swampBasinDensity:F4} should far exceed midland {meadowMidlandDensity:F4}");
        Assert.True(meadowMidlandDensity > desertHighRidgeDensity, $"Midland {meadowMidlandDensity:F4} should exceed arid ridge {desertHighRidgeDensity:F4}");
        Assert.Equal(0.0f, aboveCeilingDensity);

        // World-pos query against ContinuousBiomeBlender returns finite normalized density.
        float worldDensity = engine.EvaluateAmbientMistDensityAtWorldPos01(new Vector3(0.0f, 2.0f, 0.0f), 120UL);
        Assert.InRange(worldDensity, 0.0f, 1.0f);
    }

    [Fact]
    public void LowlandMistShockwaveEngine_EmitsExpandingRingOnMovementAndBurst_AndClearsMist()
    {
        var engine = new LowlandMistShockwaveEngine(LowlandMistConfig.Default);
        Vector3 origin = new(10.0f, 1.5f, -10.0f);
        Span<MistShockwaveRing> rings = stackalloc MistShockwaveRing[LowlandMistShockwaveState.MaxShockwaveRings];

        // Baseline: stationary slow player produces no shockwave rings and zero clearance.
        engine.Step(1UL, origin, new Vector3(0.5f, 0.0f, 0.0f), forceShockwaveBurst: false);
        Assert.Equal(0, engine.ActiveRingCount);
        Assert.Equal(0.0f, engine.EvaluateMistClearance01(origin + new Vector3(4.0f, 0.0f, 0.0f)));

        // Fast movement above ShockwaveTriggerSpeedMs emits an expanding shockwave ring.
        engine.Step(2UL, origin, new Vector3(12.0f, 0.0f, 0.0f), forceShockwaveBurst: false);
        Assert.True(engine.ActiveRingCount >= 1);
        int written = engine.CopyActiveRings(rings);
        Assert.Equal(engine.ActiveRingCount, written);
        float rStart = rings[0].CurrentRadiusMeters;

        // Advance 20 ticks (1/3 second at 60Hz) without re-triggering fast movement so ring 0 expands cleanly.
        for (ulong t = 3; t <= 22; t++)
        {
            engine.Step(t, origin, Vector3.Zero, forceShockwaveBurst: false);
        }

        written = engine.CopyActiveRings(rings);
        Assert.Equal(1, written);
        float rExpanded = rings[0].CurrentRadiusMeters;
        Assert.True(rExpanded > rStart + 4.0f, $"Expected expanding ring radius, {rStart:F2} -> {rExpanded:F2}");

        // Mist clearance must peak along the expanding wavefront and drop outside the ring.
        Vector3 onWavefront = origin + new Vector3(rExpanded, 0.0f, 0.0f);
        Vector3 farOutside = origin + new Vector3(rExpanded + rings[0].BandHalfWidthMeters * 3.0f, 0.0f, 0.0f);

        float clearanceOnRing = engine.EvaluateMistClearance01(onWavefront, out float ringEdgeOnWave);
        float clearanceOutside = engine.EvaluateMistClearance01(farOutside, out float ringEdgeOutside);

        Assert.True(clearanceOnRing > 0.35f, $"Expected strong mist parting along ring wavefront, got {clearanceOnRing:F4}");
        Assert.True(ringEdgeOnWave > 0.35f, $"Expected strong ring edge crest along wavefront, got {ringEdgeOnWave:F4}");
        Assert.Equal(0.0f, clearanceOutside);
        Assert.Equal(0.0f, ringEdgeOutside);

        // Effective mist density drops sharply where shockwave clearance is high.
        LowlandMistSample mistSample = engine.EvaluateMist(
            onWavefront,
            surfaceElevation: 0.5f,
            moisture01: 0.95f,
            riverValleyFactor01: 0.90f,
            biomeId: BiomeId.Swamp,
            microTickIndex: 22UL);
        Assert.True(mistSample.IsMistParted);
        Assert.True(mistSample.EffectiveDensity01 < mistSample.BaseDensity01 * 0.65f);

        // Burst trigger emits immediately and supports arbitrary 360-degree radial surface normals.
        Vector3 radialUp = Vector3.Normalize(new Vector3(-1.0f, -0.5f, 0.5f));
        engine.Step(23UL, origin, Vector3.Zero, radialUp, forceShockwaveBurst: true);
        Assert.Equal(2, engine.ActiveRingCount);

        // Verify FIFO capacity cap (MaxShockwaveRings == 16) when continuously emitting bursts.
        for (ulong t = 24; t < 60; t++)
        {
            engine.Step(t, origin + new Vector3(t * 0.1f, 0.0f, 0.0f), new Vector3(20.0f, 0.0f, 0.0f), forceShockwaveBurst: true);
        }
        Assert.Equal(LowlandMistShockwaveState.MaxShockwaveRings, engine.ActiveRingCount);
    }

    [Fact]
    public void LowlandMistShockwaveEngine_ZeroByteSteadyStateGc()
    {
        var engine = new LowlandMistShockwaveEngine(LowlandMistConfig.Default);
        Span<Vector3> queryPositions = stackalloc Vector3[8];
        for (int i = 0; i < queryPositions.Length; i++)
        {
            queryPositions[i] = new Vector3(i * 3.0f, 1.5f, -i * 2.0f);
        }

        Span<LowlandMistSample> samples = stackalloc LowlandMistSample[8];
        Span<MistShockwaveRing> activeRings = stackalloc MistShockwaveRing[LowlandMistShockwaveState.MaxShockwaveRings];

        // Warm up JIT and fill active ring buffer
        for (ulong t = 1; t <= 30; t++)
        {
            engine.Step(t, new Vector3(t * 0.25f, 1.5f, 0.0f), new Vector3(14.0f, 0.0f, 0.0f), Vector3.UnitY, forceShockwaveBurst: false);
            engine.EvaluateMistBatch(queryPositions, t, samples);
            _ = engine.EvaluateMist(queryPositions[0], 0.5f, 0.85f, 0.80f, BiomeId.Swamp, t);
            _ = engine.EvaluateMistClearance01(queryPositions[2], out _);
            _ = engine.CopyActiveRings(activeRings);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        float accum = 0.0f;
        for (ulong t = 100; t < 600; t++)
        {
            engine.Step(t, new Vector3(t * 0.25f, 1.5f, 0.0f), new Vector3(14.0f, 0.0f, 0.0f), Vector3.UnitY, forceShockwaveBurst: false);
            engine.EvaluateMistBatch(queryPositions, t, samples);
            LowlandMistSample s = engine.EvaluateMist(queryPositions[0], 0.5f, 0.85f, 0.80f, BiomeId.Swamp, t);
            accum += s.EffectiveDensity01 + samples[0].ShockwaveClearance01;
            accum += engine.EvaluateMistClearance01(queryPositions[2], out float edge) + edge;
            accum += engine.CopyActiveRings(activeRings);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(float.IsFinite(accum));
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void Architecture_DragonSunPhenomenaAndLowlandMistShockwave_AreWiredAcrossPresentation()
    {
        string root = FindRepoRoot();
        string worldDir = Path.Combine(root, "src", "Chimera.Presentation.Godot", "Scripts", "World");

        string stepCode = File.ReadAllText(Path.Combine(worldDir, "MainWorld.RadialHollowEarth.Step.cs"));
        string meshesCode = File.ReadAllText(Path.Combine(worldDir, "MainWorld.RadialHollowEarth.VisualMeshes.cs"));
        string shadersCode = File.ReadAllText(Path.Combine(worldDir, "MainWorld.RadialHollowEarth.VisualMeshes.Shaders.cs"));

        // 1. MainWorld.RadialHollowEarth.Step.cs: Core DragonSunLighting + LowlandMistShockwaveEngine integration and shader uniform sync
        Assert.Contains("DragonSunLighting", stepCode);
        Assert.Contains("EvaluateSolarPhenomena(", stepCode);
        Assert.Contains("LowlandMistShockwaveEngine", stepCode);
        Assert.Contains("_radialLowlandMistEngine.Step(", stepCode);
        Assert.Contains("CopyActiveRings(", stepCode);
        Assert.Contains("StepRadialSunAndLowlandMistOnWorkerUnsafe", stepCode);
        Assert.Contains("SyncRadialDragonSunAndLowlandMistPresentationUnsafe", stepCode);
        Assert.Contains("UniformSunspotDrift", stepCode);
        Assert.Contains("UniformFlareReach", stepCode);
        Assert.Contains("UniformFlareActivity", stepCode);
        Assert.Contains("UniformMistTimeSec", stepCode);
        Assert.Contains("UniformShockwaveRing0", stepCode);
        Assert.Contains("UniformShockwaveMeta0", stepCode);

        // 2. MainWorld.RadialHollowEarth.VisualMeshes.cs: procedural solar flare loops/wisps + lowland mist blanket quadrants
        Assert.Contains("BuildProceduralRadialDragonSunFlareMesh", meshesCode);
        Assert.Contains("BuildProceduralRadialLowlandMistBlanketQuadrants", meshesCode);

        // 3. MainWorld.RadialHollowEarth.VisualMeshes.Shaders.cs: sunspots, detaching flares, and mist shockwave ring dispersion shaders
        Assert.Contains("CreateRadialDragonSunPhotosphereShaderMaterial", shadersCode);
        Assert.Contains("CreateRadialDragonSunSolarFlareShaderMaterial", shadersCode);
        Assert.Contains("CreateRadialLowlandMistBlanketShaderMaterial", shadersCode);
        Assert.Contains("u_sunspot_drift", shadersCode);
        Assert.Contains("u_flare_reach", shadersCode);
        Assert.Contains("u_flare_activity", shadersCode);
        Assert.Contains("u_mist_time_sec", shadersCode);
        Assert.Contains("u_shockwave_ring0", shadersCode);
        Assert.Contains("u_shockwave_meta0", shadersCode);
        Assert.Contains("eval_sunspot_cluster", shadersCode);
        Assert.Contains("eval_mist_shockwave_ring", shadersCode);
    }
}
