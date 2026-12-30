using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class StarlightPrismaticBeaconEngineTests
{
    private static void SeedShadowSporeCell(UnifiedPotentialField field, Vector3 pos, float carbonKg, float mycelialCharge01)
    {
        int wx = (int)MathF.Floor(pos.X);
        int wy = (int)MathF.Floor(pos.Y);
        int wz = (int)MathF.Floor(pos.Z);
        field.SetCell(wx, wy, wz, new UnifiedCellState
        {
            TemperatureKelvin = 285.0f,
            NutrientCarbonMassKg = carbonKg,
            MycelialCharge01 = mycelialCharge01,
            Flags = (ushort)UnifiedCellFlags.Active
        });
    }

    [Fact]
    public void AnalyticalPhysicsScaling_AndInvalidInputGuards_AreDeterministicAndSafe()
    {
        // 1. Moonstone phase & quadrant transitions across the 120s cycle
        ulong quarterTicks = (ulong)(StarlightPrismaticBeaconEngine.MoonstoneCycleSeconds * 0.25f * 60.0f);
        ulong halfTicks = quarterTicks * 2UL;
        ulong threeQuarterTicks = quarterTicks * 3UL;

        float p0 = StarlightPrismaticBeaconEngine.ComputeMoonstonePhase(0UL, 0.0f, out MoonstonePhaseBand b0, out float r0);
        float p1 = StarlightPrismaticBeaconEngine.ComputeMoonstonePhase(quarterTicks, 0.0f, out MoonstonePhaseBand b1, out float r1);
        float p2 = StarlightPrismaticBeaconEngine.ComputeMoonstonePhase(halfTicks, 0.0f, out MoonstonePhaseBand b2, out float r2);
        float p3 = StarlightPrismaticBeaconEngine.ComputeMoonstonePhase(threeQuarterTicks, 0.0f, out MoonstonePhaseBand b3, out float r3);

        Assert.Equal(MoonstonePhaseBand.WaxingCrescent, b0);
        Assert.Equal(MoonstonePhaseBand.FullRadiance, b1);
        Assert.Equal(MoonstonePhaseBand.WaningDusk, b2);
        Assert.Equal(MoonstonePhaseBand.NewShadow, b3);
        Assert.InRange(p0, 0.0f, MathF.Tau);
        Assert.True(p1 > p0 && p2 > p1 && p3 > p2);
        Assert.True(r2 > r0, "Expected opposite moonstone phase radiance to peak near pi radians.");
        Assert.InRange(r1, 0.08f, 1.0f);
        Assert.InRange(r3, 0.08f, 1.0f);

        // 2. Moonstone lens alignment scaling & NaN guards
        float phase = 0.0f;
        float optimalAlign = StarlightPrismaticBeaconEngine.ComputeMoonstoneAlignment(0.24f, 1.8f, phase, seismicJitter: 0.0f);
        float offCutAlign = StarlightPrismaticBeaconEngine.ComputeMoonstoneAlignment(0.62f, 1.8f, phase, seismicJitter: 0.0f);
        float narrowApAlign = StarlightPrismaticBeaconEngine.ComputeMoonstoneAlignment(0.24f, 0.3f, phase, seismicJitter: 0.0f);
        float jitterAlign = StarlightPrismaticBeaconEngine.ComputeMoonstoneAlignment(0.24f, 1.8f, phase, seismicJitter: 10.0f);

        Assert.True(optimalAlign > offCutAlign);
        Assert.True(optimalAlign > narrowApAlign);
        Assert.True(optimalAlign > jitterAlign);
        Assert.Equal(0.0f, StarlightPrismaticBeaconEngine.ComputeMoonstoneAlignment(float.NaN, 1.0f, 0.0f, 0.0f));
        Assert.Equal(0.0f, StarlightPrismaticBeaconEngine.ComputeMoonstoneAlignment(0.24f, float.PositiveInfinity, 0.0f, 0.0f));
        Assert.Equal(0.0f, StarlightPrismaticBeaconEngine.ComputeMoonstoneAlignment(0.24f, 1.0f, float.NaN, 0.0f));

        // 3. Dusk attenuation scaling with bias, subterranean depth, sky cover, and haze
        float clearSurface = StarlightPrismaticBeaconEngine.ComputeDuskAttenuation(0UL, 0.0f, 5.0f, hasSkyShaftClearance: true, hazeFlux: 0.0f);
        float biasedDusk = StarlightPrismaticBeaconEngine.ComputeDuskAttenuation(0UL, 0.8f, 5.0f, hasSkyShaftClearance: true, hazeFlux: 0.0f);
        float deepDusk = StarlightPrismaticBeaconEngine.ComputeDuskAttenuation(0UL, 0.0f, -36.0f, hasSkyShaftClearance: true, hazeFlux: 0.0f);
        float coveredDusk = StarlightPrismaticBeaconEngine.ComputeDuskAttenuation(0UL, 0.0f, 5.0f, hasSkyShaftClearance: false, hazeFlux: 0.0f);
        float hazyDusk = StarlightPrismaticBeaconEngine.ComputeDuskAttenuation(0UL, 0.0f, 5.0f, hasSkyShaftClearance: true, hazeFlux: 12.0f);

        Assert.True(biasedDusk > clearSurface);
        Assert.True(deepDusk > clearSurface);
        Assert.True(coveredDusk > clearSurface);
        Assert.True(hazyDusk > clearSurface);

        float nanDusk = StarlightPrismaticBeaconEngine.ComputeDuskAttenuation(0UL, float.NaN, 0.0f, true, float.NaN);
        Assert.InRange(nanDusk, 0.02f, 0.95f);

        // 4. Facet beam direction splitting & symmetry
        Vector3 singleDir = StarlightPrismaticBeaconEngine.ComputeFacetDirection(Vector3.UnitX, 0.35f, 0, 1);
        Assert.Equal(Vector3.UnitX, singleDir);

        Vector3 leftFacet = StarlightPrismaticBeaconEngine.ComputeFacetDirection(Vector3.UnitX, 0.35f, 0, 3);
        Vector3 centerFacet = StarlightPrismaticBeaconEngine.ComputeFacetDirection(Vector3.UnitX, 0.35f, 1, 3);
        Vector3 rightFacet = StarlightPrismaticBeaconEngine.ComputeFacetDirection(Vector3.UnitX, 0.35f, 2, 3);
        Vector3 wideFacet = StarlightPrismaticBeaconEngine.ComputeFacetDirection(Vector3.UnitX, 0.60f, 0, 3);

        Assert.Equal(1.0f, leftFacet.Length(), precision: 4);
        Assert.Equal(Vector3.UnitX, centerFacet);
        Assert.Equal(leftFacet.X, rightFacet.X, precision: 4);
        Assert.True(Vector3.Dot(Vector3.UnitX, wideFacet) < Vector3.Dot(Vector3.UnitX, leftFacet));

        // 5. Engine registration, invalid-input guards, and MaxBeacons capacity
        var engine = new StarlightPrismaticBeaconEngine();
        engine.SetDuskBias(float.NaN);
        Assert.Equal(0.0f, engine.GlobalDuskBias01);
        engine.SetDuskBias(3.0f);
        Assert.Equal(1.0f, engine.GlobalDuskBias01);
        engine.SetDuskBias(0.0f);

        engine.SetMoonstonePhaseOffset(float.NaN);
        Assert.Equal(0.0f, engine.MoonstonePhaseOffsetRad);
        engine.SetMoonstonePhaseOffset(-0.5f);
        Assert.InRange(engine.MoonstonePhaseOffsetRad, MathF.Tau - 0.51f, MathF.Tau - 0.49f);
        engine.SetMoonstonePhaseOffset(0.0f);

        Assert.Equal(0u, engine.RegisterBeacon(new Vector3(float.NaN, 0.0f, 0.0f), Vector3.UnitX));
        uint id = engine.RegisterBeacon(
            new Vector3(4.0f, 8.0f, 4.0f),
            aimDirection: Vector3.Zero,
            lensApertureMeters: 10.0f,
            crystalCutAngleRad: float.NaN,
            facetCount: 99);

        Assert.NotEqual(0u, id);
        Assert.True(engine.TryGetBeacon(id, out StarlightPrismaticBeaconNode sanitized));
        Assert.Equal(StarlightPrismaticBeaconEngine.MaxLensApertureMeters, sanitized.LensApertureMeters);
        Assert.Equal(StarlightPrismaticBeaconEngine.DefaultCrystalCutAngleRad, sanitized.CrystalCutAngleRad);
        Assert.Equal(StarlightPrismaticBeaconEngine.MaxFacetsPerBeacon, sanitized.FacetCount);
        Assert.Equal(1.0f, sanitized.PrimaryAimDirection.Length(), precision: 4);

        Assert.False(engine.TryGetBeacon(0u, out _));
        Assert.False(engine.TryTuneBeacon(0u, 0.25f));
        Assert.False(engine.TryTuneBeacon(id, float.NaN));
        Assert.False(engine.TryRotateBeacon(id, Vector3.Zero));
        Assert.False(engine.TryRotateBeacon(id, new Vector3(float.NaN, 0.0f, 0.0f)));
        Assert.False(engine.TryRotateBeacon(999u, Vector3.UnitZ));
        Assert.False(engine.TryPulseMoonstoneLens(0u));
        Assert.False(engine.TryPulseMoonstoneLens(id, float.NaN));

        for (int i = 1; i < StarlightPrismaticBeaconEngine.MaxBeacons; i++)
        {
            Assert.NotEqual(0u, engine.RegisterBeacon(new Vector3(i * 5.0f, 8.0f, 0.0f), Vector3.UnitX));
        }
        Assert.Equal(StarlightPrismaticBeaconEngine.MaxBeacons, engine.BeaconCount);
        Assert.Equal(0u, engine.RegisterBeacon(new Vector3(99.0f, 8.0f, 0.0f), Vector3.UnitX));
    }

    [Fact]
    public void Step_EvaluatesSkyShaftVoxelRaycastOcclusion_AndDispersesShadowSpores()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new StarlightPrismaticBeaconEngine();

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        // Beacon 1: clear sky shaft + unoccluded rays sweeping a shadow-spore pocket in UnifiedPotentialField
        Vector3 clearPos = new(6.5f, 6.5f, 6.5f);
        uint clearId = engine.RegisterBeacon(
            clearPos,
            Vector3.UnitX,
            lensApertureMeters: 1.5f,
            crystalCutAngleRad: 0.24f,
            facetCount: 3);

        // Seed shadow-spore carbon along clearBeacon's ray midpoint and terminal
        float clearReach = engine.TryGetBeacon(clearId, out StarlightPrismaticBeaconNode preClear)
            ? preClear.BeamReachMeters
            : StarlightPrismaticBeaconEngine.DefaultBeamRangeMeters;
        Vector3 emitterOrigin = clearPos + new Vector3(0.0f, 0.95f, 0.0f);
        Vector3 centerMid = emitterOrigin + (Vector3.UnitX * (clearReach * 0.5f));
        Vector3 centerTerm = emitterOrigin + (Vector3.UnitX * clearReach);
        SeedShadowSporeCell(unifiedField, centerMid, carbonKg: 1.2f, mycelialCharge01: 0.85f);
        SeedShadowSporeCell(unifiedField, centerTerm, carbonKg: 0.8f, mycelialCharge01: 0.65f);

        // Beacon 2: enclosed beneath solid granite roof (blocked sky shaft) and facing solid granite wall (full ray occlusion)
        Vector3 occludedPos = new(6.5f, 6.5f, 22.5f);
        for (int z = 20; z <= 25; z++)
        {
            for (int x = 5; x <= 9; x++)
            {
                world.SetVoxel(x, 10, z, Voxel.CreateSolid(MaterialId.RockGranite, 285));
            }
        }
        for (int z = 18; z <= 27; z++)
        {
            for (int y = 4; y <= 10; y++)
            {
                world.SetVoxel(10, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 285));
            }
        }

        uint occludedId = engine.RegisterBeacon(
            occludedPos,
            Vector3.UnitX,
            lensApertureMeters: 1.0f,
            crystalCutAngleRad: 0.22f,
            facetCount: 3);

        // Beacon 3: clear sky shaft, no spores, facing translucent quartzite wall at x = 10 -> partial crystal transmission
        Vector3 crystalPos = new(6.5f, 6.5f, 40.5f);
        for (int z = 36; z <= 45; z++)
        {
            for (int y = 4; y <= 10; y++)
            {
                world.SetVoxel(10, y, z, Voxel.CreateSolid(MaterialId.RockQuartzite, 288));
            }
        }
        uint crystalId = engine.RegisterBeacon(
            crystalPos,
            Vector3.UnitX,
            lensApertureMeters: 1.0f,
            crystalCutAngleRad: 0.22f,
            facetCount: 2);

        for (ulong t = 1; t <= 45; t++)
        {
            engine.Step(t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetBeacon(clearId, out StarlightPrismaticBeaconNode clearNode));
        Assert.True(engine.TryGetBeacon(occludedId, out StarlightPrismaticBeaconNode occludedNode));
        Assert.True(engine.TryGetBeacon(crystalId, out StarlightPrismaticBeaconNode crystalNode));

        Assert.Equal(1, clearNode.HasSkyShaftClearance);
        Assert.Equal(0, occludedNode.HasSkyShaftClearance);
        Assert.Equal(0.0f, clearNode.OcclusionRatio01);
        Assert.Equal(1.0f, occludedNode.OcclusionRatio01);
        Assert.Equal(StarlightBeaconStatus.Occluded, occludedNode.Status);
        Assert.Equal(StarlightBeaconStatus.SporePurge, clearNode.Status);
        Assert.True(clearNode.IsPurgingSpores);
        Assert.True(clearNode.SporesDispersedKg > 0.05f);
        Assert.True(clearNode.LocalShadowSporeDensityKg > 0.5f);
        Assert.True(clearNode.TransmittedWardFlux > occludedNode.TransmittedWardFlux);
        Assert.True(crystalNode.TransmittedWardFlux > occludedNode.TransmittedWardFlux);
        Assert.Equal(8, engine.RayCount);
        Assert.True(engine.LatestFrame.OccludedRayCount >= 5);
        Assert.Equal(1, engine.LatestFrame.SporePurgeBeaconCount);

        // Verify UnifiedPotentialField received negative trophic flux (dispersal) and positive thermal ward flux
        int mx = (int)MathF.Floor(centerMid.X);
        int my = (int)MathF.Floor(centerMid.Y);
        int mz = (int)MathF.Floor(centerMid.Z);
        Assert.True(unifiedField.TryGetCell(mx, my, mz, out UnifiedCellState postSporeCell));
        Assert.True(postSporeCell.AccumulatedTrophicFluxKg < 0.0f,
            "Expected prismatic beam to disperse shadow-spore trophic mass in UnifiedPotentialField.");

        int tx = (int)MathF.Floor(centerTerm.X);
        int ty = (int)MathF.Floor(centerTerm.Y);
        int tz = (int)MathF.Floor(centerTerm.Z);
        Assert.True(unifiedField.TryGetCell(tx, ty, tz, out UnifiedCellState postWardCell));
        Assert.True(postWardCell.AccumulatedThermalFluxJ > 0.0f,
            "Expected prismatic beam terminal focus to accumulate radiant thermal flux.");

        // Verify CausalFluxBus received BioElectricSomatic ward pulse emitted on t % 15 == 0 (tick 45)
        float somaticWard = fluxBus.Sample(clearPos, CausalFluxKind.BioElectricSomatic, 45UL);
        Assert.True(somaticWard > 0.0f, "Expected StarlightPrismaticBeaconEngine to emit BioElectricSomatic ward flux.");
    }

    [Fact]
    public void InteractiveControls_TuneRotateAndPulseMoonstoneLens_UpdateRaysAndAlignment()
    {
        var engine = new StarlightPrismaticBeaconEngine();
        engine.SetDuskBias(0.85f);

        uint id = engine.RegisterBeacon(
            new Vector3(10.0f, 12.0f, 10.0f),
            Vector3.UnitX,
            lensApertureMeters: 0.40f,
            crystalCutAngleRad: 0.58f,
            facetCount: 1);

        engine.Step(1UL, voxelWorld: null);
        Assert.True(engine.TryGetBeacon(id, out StarlightPrismaticBeaconNode initial));
        Assert.Equal(1, engine.RayCount);
        Assert.Equal(StarlightBeaconStatus.DuskAttenuated, initial.Status);
        float initialReach = initial.BeamReachMeters;

        // Tune aperture, cut angle, and facet count
        Assert.True(engine.TryTuneBeacon(id, crystalCutAngleRad: 0.24f, lensApertureMeters: 1.75f, facetCount: 4));
        // Rotate beam toward +Z
        Assert.True(engine.TryRotateBeacon(id, Vector3.UnitZ));

        engine.SetDuskBias(0.0f);
        engine.Step(2UL, voxelWorld: null);

        Assert.True(engine.TryGetBeacon(id, out StarlightPrismaticBeaconNode tuned));
        Assert.Equal(0.24f, tuned.CrystalCutAngleRad, precision: 4);
        Assert.Equal(1.75f, tuned.LensApertureMeters, precision: 4);
        Assert.Equal(4, tuned.FacetCount);
        Assert.Equal(4, engine.RayCount);
        Assert.True(tuned.BeamReachMeters > initialReach);
        Assert.Equal(Vector3.UnitZ, tuned.PrimaryAimDirection);

        // Verify all 4 split rays point forward into +Z hemisphere and carry sequential facet bands
        for (int r = 0; r < engine.RayCount; r++)
        {
            ref readonly StarlightPrismaticRay ray = ref engine.Rays[r];
            Assert.Equal((PrismaticFacetBand)r, ray.FacetBand);
            Assert.True(ray.Direction.Z > 0.7f);
            Assert.Equal(1, ray.IsActive);
        }

        // Pulse moonstone lens boosts alignment and halves dusk attenuation immediately
        float prePulseDusk = tuned.DuskAttenuation01;
        Assert.True(engine.TryPulseMoonstoneLens(id, alignmentBoost01: 0.45f));
        Assert.True(engine.TryGetBeacon(id, out StarlightPrismaticBeaconNode pulsed));
        Assert.True(pulsed.MoonstoneAlignment01 >= tuned.MoonstoneAlignment01);
        Assert.Equal(prePulseDusk * 0.5f, pulsed.DuskAttenuation01, precision: 5);

        engine.Step(3UL, voxelWorld: null);
        Assert.True(engine.TryGetBeacon(id, out StarlightPrismaticBeaconNode split));
        Assert.True(split.IsMoonstoneAligned);
        Assert.Equal(StarlightBeaconStatus.PrismaticSplit, split.Status);

        var buffer = new StarlightPrismaticBeaconSnapshotBuffer();
        engine.CaptureSnapshot(buffer);
        Assert.Equal(1, buffer.BeaconCount);
        Assert.Equal(4, buffer.RayCount);
        Assert.Equal(3UL, buffer.Frame.MicroTickIndex);
        Assert.Equal(id, buffer.Beacons[0].NodeId);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytesAndProducesFiniteTelemetry()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new StarlightPrismaticBeaconEngine();
        var snapshotBuffer = new StarlightPrismaticBeaconSnapshotBuffer();

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        Vector3 p1 = new(6.5f, 8.5f, 6.5f);
        Vector3 p2 = new(24.5f, 8.5f, 6.5f);
        Vector3 p3 = new(6.5f, 8.5f, 24.5f);
        Vector3 p4 = new(24.5f, 8.5f, 24.5f);

        // Place granite occlusion wall near p2 and translucent quartzite near p4
        for (int z = 3; z <= 10; z++)
        {
            for (int y = 6; y <= 11; y++)
            {
                world.SetVoxel(30, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 286));
                world.SetVoxel(30, y, z + 18, Voxel.CreateSolid(MaterialId.RockQuartzite, 286));
            }
        }

        uint id1 = engine.RegisterBeacon(p1, Vector3.UnitX, 1.2f, 0.24f, 4);
        uint id2 = engine.RegisterBeacon(p2, Vector3.UnitX, 0.8f, 0.35f, 3);
        uint id3 = engine.RegisterBeacon(p3, Vector3.UnitZ, 1.5f, 0.20f, 2);
        uint id4 = engine.RegisterBeacon(p4, Vector3.UnitX, 0.6f, 0.45f, 1);

        // Pre-materialize UnifiedPotentialField chunks around every beacon's ray path & rotation targets
        Vector3[] aimOptions = [Vector3.UnitX, Vector3.UnitZ];
        for (int b = 0; b < engine.BeaconCount; b++)
        {
            StarlightPrismaticBeaconNode beacon = engine.Beacons[b];
            Vector3 origin = beacon.Position + new Vector3(0.0f, 0.95f, 0.0f);
            for (int a = 0; a < aimOptions.Length; a++)
            {
                for (int f = 0; f < beacon.FacetCount; f++)
                {
                    Vector3 dir = StarlightPrismaticBeaconEngine.ComputeFacetDirection(
                        aimOptions[a], beacon.CrystalCutAngleRad, f, beacon.FacetCount);
                    Vector3 mid = origin + (dir * (beacon.BeamReachMeters * 0.5f));
                    Vector3 end = origin + (dir * beacon.BeamReachMeters);
                    SeedShadowSporeCell(unifiedField, mid, 0.25f, 0.5f);
                    SeedShadowSporeCell(unifiedField, end, 0.25f, 0.5f);
                    // Also seed near potential occluded hit points
                    for (float d = 1.0f; d <= 10.0f; d += 3.0f)
                    {
                        Vector3 hitCheck = origin + (dir * d);
                        unifiedField.AccumulateThermalFlux(
                            (int)MathF.Floor(hitCheck.X),
                            (int)MathF.Floor(hitCheck.Y),
                            (int)MathF.Floor(hitCheck.Z),
                            0.01f);
                    }
                }
            }
        }

        // Warmup ticks to ensure all chunks/caches are materialized before zero-GC measurement
        for (ulong t = 1; t <= 60; t++)
        {
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x57A41170U;
        for (ulong t = 61; t <= 1060; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 43UL) == 0UL)
            {
                float dusk = (rng & 3U) switch
                {
                    0U => 0.0f,
                    1U => 0.35f,
                    2U => 0.70f,
                    _ => 1.0f
                };
                engine.SetDuskBias(dusk);
            }

            if ((t % 71UL) == 0UL)
            {
                engine.TryPulseMoonstoneLens(id1, 0.25f);
                engine.TryRotateBeacon(id3, (rng & 1U) == 0U ? Vector3.UnitZ : Vector3.UnitX);
                engine.TryTuneBeacon(id4, 0.15f + ((rng & 3U) * 0.10f));
            }

            if ((t % 31UL) == 0UL)
            {
                float mag = 1.0f + ((rng >> 8) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 6.0f, t, CausalFluxKind.SeismicStrain, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, mag * 0.5f, 6.0f, t, CausalFluxKind.Thermal, 2));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);

            ref readonly StarlightPrismaticBeaconSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActiveBeaconCount == 4);
            Assert.True(frame.ActiveRayCount > 0);
            Assert.True(float.IsFinite(frame.MeanMoonstoneAlignment01) && frame.MeanMoonstoneAlignment01 >= 0.0f && frame.MeanMoonstoneAlignment01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanDuskAttenuation01) && frame.MeanDuskAttenuation01 >= 0.0f && frame.MeanDuskAttenuation01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanOcclusionRatio01) && frame.MeanOcclusionRatio01 >= 0.0f && frame.MeanOcclusionRatio01 <= 1.0f);
            Assert.True(float.IsFinite(frame.TotalTransmittedWardFlux) && frame.TotalTransmittedWardFlux >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalSporesDispersedKg) && frame.TotalSporesDispersedKg >= 0.0f);
            Assert.True(float.IsFinite(frame.GlobalMoonstonePhaseRad));
            Assert.True(snapshotBuffer.BeaconCount == 4);

            for (int b = 0; b < snapshotBuffer.BeaconCount; b++)
            {
                ref readonly StarlightPrismaticBeaconNode beacon = ref snapshotBuffer.Beacons[b];
                Assert.True(beacon.MoonstoneAlignment01 >= 0.0f && beacon.MoonstoneAlignment01 <= 1.0f);
                Assert.True(beacon.DuskAttenuation01 >= 0.0f && beacon.DuskAttenuation01 <= 1.0f);
                Assert.True(beacon.OcclusionRatio01 >= 0.0f && beacon.OcclusionRatio01 <= 1.0f);
                Assert.True(float.IsFinite(beacon.IncidentStarlightLumens) && beacon.IncidentStarlightLumens >= 0.0f);
                Assert.True(float.IsFinite(beacon.TransmittedWardFlux) && beacon.TransmittedWardFlux >= 0.0f);
                Assert.True(float.IsFinite(beacon.SporesDispersedKg) && beacon.SporesDispersedKg >= 0.0f);
            }

            for (int r = 0; r < snapshotBuffer.RayCount; r++)
            {
                ref readonly StarlightPrismaticRay ray = ref snapshotBuffer.Rays[r];
                Assert.True(ray.Intensity01 >= 0.0f && ray.Intensity01 <= 1.0f);
                Assert.True(float.IsFinite(ray.HitDistanceMeters) && ray.HitDistanceMeters >= 0.0f);
                Assert.True(float.IsFinite(ray.TerminalPoint.X) && float.IsFinite(ray.TerminalPoint.Y) && float.IsFinite(ray.TerminalPoint.Z));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(engine.TryGetBeacon(id1, out _));
        Assert.True(engine.TryGetBeacon(id4, out _));
    }
}
