using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class StarIronAstrolabeEngineTests
{
    private static void SeedStonePlinth(VoxelWorld world, int bx, int by, int bz, MaterialId plinthMaterial = MaterialId.RockMarble)
    {
        for (int ox = -1; ox <= 1; ox++)
        {
            for (int oz = -1; oz <= 1; oz++)
            {
                world.SetVoxel(bx + ox, by - 1, bz + oz, Voxel.CreateSolid(plinthMaterial, 290));
            }
        }
    }

    private static void SeedDeepOreVein(
        VoxelWorld world,
        int minX,
        int maxX,
        int minY,
        int maxY,
        int minZ,
        int maxZ,
        MaterialId oreMaterial)
    {
        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(oreMaterial, 288));
                }
            }
        }
    }

    private static void SeedUnifiedLeyCell(
        UnifiedPotentialField field,
        int wx,
        int wy,
        int wz,
        float elasticStressPa,
        float seismicWaveVelocity,
        float mycelialCharge01)
    {
        field.SetCell(wx, wy, wz, new UnifiedCellState
        {
            TemperatureKelvin = 290.0f,
            ElasticStressPa = elasticStressPa,
            SeismicWaveVelocity = seismicWaveVelocity,
            MycelialCharge01 = mycelialCharge01,
            Flags = (ushort)UnifiedCellFlags.Active
        });
    }

    [Fact]
    public void AnalyticalHelpers_RegistrationBounds_AndReset_AreDeterministicAndClamped()
    {
        // 1. Global ley precession wraps over the 36s cycle and handles negative phase offsets
        ulong quarterCycleTicks = (ulong)(StarIronAstrolabeEngine.LeyPrecessionCycleSeconds * 0.25f * 60.0f);
        float p0 = StarIronAstrolabeEngine.ComputeGlobalLeyPrecession(0UL, 0.0f);
        float pQuarter = StarIronAstrolabeEngine.ComputeGlobalLeyPrecession(quarterCycleTicks, 0.0f);
        float pHalf = StarIronAstrolabeEngine.ComputeGlobalLeyPrecession(quarterCycleTicks * 2UL, 0.0f);
        float pFull = StarIronAstrolabeEngine.ComputeGlobalLeyPrecession(quarterCycleTicks * 4UL, 0.0f);

        Assert.InRange(p0, 0.0f, 0.001f);
        Assert.InRange(pQuarter, MathF.PI * 0.5f - 0.01f, MathF.PI * 0.5f + 0.01f);
        Assert.InRange(pHalf, MathF.PI - 0.01f, MathF.PI + 0.01f);
        Assert.True(pFull < 0.01f || MathF.Abs(pFull - MathF.Tau) < 0.01f);

        float negOffsetPrecession = StarIronAstrolabeEngine.ComputeGlobalLeyPrecession(0UL, -0.5f);
        Assert.InRange(negOffsetPrecession, MathF.Tau - 0.51f, MathF.Tau - 0.49f);

        // 2. Angle wrapping helpers guard non-finite inputs and preserve canonical intervals
        Assert.Equal(0.0f, StarIronAstrolabeEngine.WrapAngleSigned(float.NaN));
        Assert.Equal(0.0f, StarIronAstrolabeEngine.WrapAngleSigned(float.PositiveInfinity));
        Assert.InRange(StarIronAstrolabeEngine.WrapAngleSigned(MathF.PI * 1.5f), -MathF.PI * 0.5f - 0.001f, -MathF.PI * 0.5f + 0.001f);
        Assert.InRange(StarIronAstrolabeEngine.WrapAngleSigned(-MathF.PI * 1.5f), MathF.PI * 0.5f - 0.001f, MathF.PI * 0.5f + 0.001f);

        Assert.Equal(0.0f, StarIronAstrolabeEngine.WrapAnglePositive(float.NaN));
        Assert.Equal(0.0f, StarIronAstrolabeEngine.WrapAnglePositive(float.NegativeInfinity));
        Assert.InRange(StarIronAstrolabeEngine.WrapAnglePositive(-0.5f), MathF.Tau - 0.51f, MathF.Tau - 0.49f);
        Assert.InRange(StarIronAstrolabeEngine.WrapAnglePositive(MathF.Tau + 0.5f), 0.49f, 0.51f);

        // 3. Material vein resonance matches survey band tuning and rejects non-mineral hosts
        Assert.Equal(0.0f, StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.None, AstrolabeSurveyBand.MagnetiteLodestone));
        Assert.Equal(0.0f, StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.RockGranite, AstrolabeSurveyBand.MagnetiteLodestone));
        Assert.Equal(0.0f, StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.SoilLoam, AstrolabeSurveyBand.IronHematite));
        Assert.Equal(0.0f, StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.LiquidWater, AstrolabeSurveyBand.SkyStoneAether));

        float magMatched = StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.OreMagnetite, AstrolabeSurveyBand.MagnetiteLodestone);
        float magMismatched = StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.OreMagnetite, AstrolabeSurveyBand.IronHematite);
        Assert.True(magMatched > magMismatched);

        float hemMatched = StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.OreHematite, AstrolabeSurveyBand.IronHematite);
        float hemMismatched = StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.OreHematite, AstrolabeSurveyBand.MagnetiteLodestone);
        Assert.True(hemMatched > hemMismatched);

        float goldMatched = StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.OreNativeGold, AstrolabeSurveyBand.PreciousGoldSilver);
        float goldMismatched = StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.OreNativeGold, AstrolabeSurveyBand.IronHematite);
        Assert.True(goldMatched > goldMismatched);

        float skyMatched = StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.OreSkyStone, AstrolabeSurveyBand.SkyStoneAether);
        float skyMismatched = StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.OreSkyStone, AstrolabeSurveyBand.PreciousGoldSilver);
        Assert.True(skyMatched > skyMismatched);
        Assert.InRange(skyMatched, 1.0f, 1.35f);

        float gemMatched = StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.GemDiamond, AstrolabeSurveyBand.PreciousGoldSilver);
        float gemMismatched = StarIronAstrolabeEngine.ComputeMaterialVeinResonance(MaterialId.GemDiamond, AstrolabeSurveyBand.SkyStoneAether);
        Assert.True(gemMatched > gemMismatched);

        // 4. Plinth grounding factor orders dense metamorphic/igneous rock above sedimentary, ore, and soil
        float metaFactor = StarIronAstrolabeEngine.ComputePlinthGroundingFactor(MaterialCategory.MetamorphicRock);
        float intrusiveFactor = StarIronAstrolabeEngine.ComputePlinthGroundingFactor(MaterialCategory.IgneousIntrusiveRock);
        float extrusiveFactor = StarIronAstrolabeEngine.ComputePlinthGroundingFactor(MaterialCategory.IgneousExtrusiveRock);
        float sedimentaryFactor = StarIronAstrolabeEngine.ComputePlinthGroundingFactor(MaterialCategory.SedimentaryRock);
        float metalFactor = StarIronAstrolabeEngine.ComputePlinthGroundingFactor(MaterialCategory.Metal);
        float oreFactor = StarIronAstrolabeEngine.ComputePlinthGroundingFactor(MaterialCategory.Ore);
        float soilFactor = StarIronAstrolabeEngine.ComputePlinthGroundingFactor(MaterialCategory.Soil);
        float organicFactor = StarIronAstrolabeEngine.ComputePlinthGroundingFactor(MaterialCategory.Organic);

        Assert.True(metaFactor > intrusiveFactor);
        Assert.True(intrusiveFactor > extrusiveFactor);
        Assert.True(extrusiveFactor > sedimentaryFactor);
        Assert.True(sedimentaryFactor > metalFactor);
        Assert.True(metalFactor > oreFactor);
        Assert.True(oreFactor > soilFactor);
        Assert.True(soilFactor > organicFactor);

        // 5. Registration clamping, NaN/Infinity rejection, MaxAstrolabes cap, SetPrecessionPhaseOffset, and Reset()
        var engine = new StarIronAstrolabeEngine();
        engine.SetPrecessionPhaseOffset(float.NaN);
        Assert.Equal(0.0f, engine.GlobalPrecessionPhaseOffsetRad);
        engine.SetPrecessionPhaseOffset(-0.5f);
        Assert.InRange(engine.GlobalPrecessionPhaseOffsetRad, MathF.Tau - 0.51f, MathF.Tau - 0.49f);

        Assert.Equal(0u, engine.RegisterAstrolabe(new Vector3(float.NaN, 6.0f, 6.0f)));
        Assert.Equal(0u, engine.RegisterAstrolabe(new Vector3(6.0f, float.PositiveInfinity, 6.0f)));
        Assert.False(engine.TryGetAstrolabe(999u, out _));

        uint id1 = engine.RegisterAstrolabe(
            new Vector3(8.5f, 6.0f, 8.5f),
            vernierTargetBearingRad: float.NaN,
            surveyRadiusMeters: 1.0f,
            surveyBand: AstrolabeSurveyBand.PreciousGoldSilver,
            initialCalibration01: 4.5f);
        Assert.Equal(1u, id1);
        Assert.True(engine.TryGetAstrolabe(id1, out StarIronAstrolabeNode node1));
        Assert.Equal(0.0f, node1.VernierTargetBearingRad);
        Assert.Equal(StarIronAstrolabeEngine.MinSurveyRadiusMeters, node1.SurveyRadiusMeters);
        Assert.Equal(1.0f, node1.CalibrationIntegrity01);
        Assert.Equal((byte)1, node1.IsCalibrated);
        Assert.Equal(StarIronAstrolabeState.VernierTracking, node1.OperationalState);
        Assert.Equal(AstrolabeSurveyBand.PreciousGoldSilver, node1.SurveyBand);

        uint id2 = engine.RegisterAstrolabe(
            new Vector3(16.5f, 6.0f, 8.5f),
            vernierTargetBearingRad: 4.0f,
            surveyRadiusMeters: 999.0f,
            surveyBand: AstrolabeSurveyBand.SkyStoneAether,
            initialCalibration01: -1.0f);
        Assert.Equal(2u, id2);
        Assert.True(engine.TryGetAstrolabe(id2, out StarIronAstrolabeNode node2));
        Assert.InRange(node2.VernierTargetBearingRad, -MathF.PI, MathF.PI);
        Assert.Equal(StarIronAstrolabeEngine.MaxSurveyRadiusMeters, node2.SurveyRadiusMeters);
        Assert.Equal(0.0f, node2.CalibrationIntegrity01);
        Assert.Equal((byte)0, node2.IsCalibrated);
        Assert.Equal(StarIronAstrolabeState.CalibratingGimbal, node2.OperationalState);

        for (int i = 2; i < StarIronAstrolabeEngine.MaxAstrolabes; i++)
        {
            uint extra = engine.RegisterAstrolabe(new Vector3(20.0f + i * 2.0f, 6.0f, 8.5f));
            Assert.NotEqual(0u, extra);
        }
        Assert.Equal(StarIronAstrolabeEngine.MaxAstrolabes, engine.AstrolabeCount);
        Assert.Equal(0u, engine.RegisterAstrolabe(new Vector3(80.0f, 6.0f, 80.0f)));

        engine.Reset();
        Assert.Equal(0, engine.AstrolabeCount);
        Assert.Equal(0, engine.ChordCount);
        Assert.Equal(0.0f, engine.GlobalPrecessionPhaseOffsetRad);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.AstrolabeCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.ChordCount);

        uint postResetId = engine.RegisterAstrolabe(new Vector3(4.5f, 6.0f, 4.5f));
        Assert.Equal(1u, postResetId);
    }

    [Fact]
    public void GimbalNeedleTorque_VernierPrecession_Calibration_AndSurveyPulse_BehavePhysically()
    {
        var world = new VoxelWorld();
        SeedStonePlinth(world, 8, 6, 8, MaterialId.RockMarble);
        SeedStonePlinth(world, 28, 6, 8, MaterialId.RockMarble);

        var engine = new StarIronAstrolabeEngine();

        // Guard invalid IDs and non-finite inputs
        Assert.False(engine.SetVernierTargetBearing(999u, 0.5f));
        Assert.False(engine.CalibrateGimbal(999u, 0.5f));
        Assert.False(engine.PulseSurveyPing(999u, 0.5f));
        Assert.False(engine.SetSurveyBand(999u, AstrolabeSurveyBand.SkyStoneAether));

        uint calibratedId = engine.RegisterAstrolabe(
            new Vector3(8.5f, 6.0f, 8.5f),
            vernierTargetBearingRad: 0.0f,
            surveyRadiusMeters: 18.0f,
            surveyBand: AstrolabeSurveyBand.MagnetiteLodestone,
            initialCalibration01: 0.92f);

        uint uncalibratedId = engine.RegisterAstrolabe(
            new Vector3(28.5f, 6.0f, 8.5f),
            vernierTargetBearingRad: 0.0f,
            surveyRadiusMeters: 18.0f,
            surveyBand: AstrolabeSurveyBand.IronHematite,
            initialCalibration01: 0.20f);

        Assert.False(engine.SetVernierTargetBearing(calibratedId, float.NaN));
        Assert.False(engine.CalibrateGimbal(calibratedId, float.PositiveInfinity));
        Assert.False(engine.PulseSurveyPing(calibratedId, float.NaN));

        // 1. Retarget vernier ring and verify restoring torque + gimbal slew + needle convergence
        Assert.True(engine.SetVernierTargetBearing(calibratedId, 1.35f));
        Assert.True(engine.SetSurveyBand(calibratedId, AstrolabeSurveyBand.PreciousGoldSilver));

        engine.Step(1UL, world);
        Assert.True(engine.TryGetAstrolabe(calibratedId, out StarIronAstrolabeNode earlyNode));
        Assert.True(earlyNode.NeedleTorqueNm > 1.0f);
        Assert.True(earlyNode.NeedleAngularVelocityRadPerSec > 0.0f);
        Assert.True(earlyNode.GimbalOuterYawRad > 0.0f);
        Assert.Equal(AstrolabeSurveyBand.PreciousGoldSilver, earlyNode.SurveyBand);

        Assert.True(engine.TryGetAstrolabe(uncalibratedId, out StarIronAstrolabeNode uncalNode));
        Assert.Equal((byte)0, uncalNode.IsCalibrated);
        Assert.Equal(StarIronAstrolabeState.CalibratingGimbal, uncalNode.OperationalState);

        for (ulong t = 2; t <= 120; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetAstrolabe(calibratedId, out StarIronAstrolabeNode convergedNode));
        float needleError = MathF.Abs(StarIronAstrolabeEngine.WrapAngleSigned(1.35f - convergedNode.NeedleBearingRad));
        float vernierError = MathF.Abs(StarIronAstrolabeEngine.WrapAngleSigned(1.35f - convergedNode.GimbalOuterYawRad));
        Assert.True(needleError < 0.12f, $"Expected needle to converge near 1.35 rad, error={needleError}");
        Assert.True(vernierError < 0.10f, $"Expected vernier ring to slew near 1.35 rad, error={vernierError}");

        // 2. CalibrateGimbal transitions uncalibrated astrolabe into VernierTracking and damps angular velocity
        Assert.True(engine.SetVernierTargetBearing(uncalibratedId, 1.0f));
        engine.Step(121UL, world);
        Assert.True(engine.TryGetAstrolabe(uncalibratedId, out StarIronAstrolabeNode preCalNode));
        float preCalVel = MathF.Abs(preCalNode.NeedleAngularVelocityRadPerSec);
        Assert.True(preCalVel > 0.01f);

        Assert.True(engine.CalibrateGimbal(uncalibratedId, 0.50f));
        Assert.True(engine.TryGetAstrolabe(uncalibratedId, out StarIronAstrolabeNode postCalNode));
        Assert.InRange(postCalNode.CalibrationIntegrity01, 0.69f, 0.71f);
        Assert.Equal((byte)1, postCalNode.IsCalibrated);
        Assert.InRange(MathF.Abs(postCalNode.NeedleAngularVelocityRadPerSec), preCalVel * 0.24f, preCalVel * 0.26f);

        engine.Step(122UL, world);
        Assert.True(engine.TryGetAstrolabe(uncalibratedId, out postCalNode));
        Assert.NotEqual(StarIronAstrolabeState.CalibratingGimbal, postCalNode.OperationalState);

        // 3. PulseSurveyPing enters SurveyPulsing and decays cleanly back to VernierTracking
        Assert.True(engine.PulseSurveyPing(calibratedId, 0.95f));
        engine.Step(123UL, world);
        Assert.True(engine.TryGetAstrolabe(calibratedId, out StarIronAstrolabeNode pulsingNode));
        Assert.True(pulsingNode.SurveyPulseEnergy01 > 0.85f);
        Assert.Equal(StarIronAstrolabeState.SurveyPulsing, pulsingNode.OperationalState);

        for (ulong t = 124; t <= 260; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetAstrolabe(calibratedId, out StarIronAstrolabeNode decayedNode));
        Assert.True(decayedNode.SurveyPulseEnergy01 < 0.15f);
        Assert.Equal(StarIronAstrolabeState.VernierTracking, decayedNode.OperationalState);
    }

    [Fact]
    public void VoxelWorld_OreVeinTriangulation_PlinthGrounding_AndInterAstrolabeChords_CoupleAccurately()
    {
        // 1. Stone plinth grounding vs ungrounded placement affects grounding flag and restoring torque
        var groundingWorld = new VoxelWorld();
        SeedStonePlinth(groundingWorld, 8, 6, 8, MaterialId.RockMarble);

        var groundingEngine = new StarIronAstrolabeEngine();
        uint groundedId = groundingEngine.RegisterAstrolabe(new Vector3(8.5f, 6.0f, 8.5f), vernierTargetBearingRad: 1.2f);
        uint floatingId = groundingEngine.RegisterAstrolabe(new Vector3(48.5f, 6.0f, 8.5f), vernierTargetBearingRad: 1.2f);

        groundingEngine.Step(1UL, groundingWorld);
        Assert.True(groundingEngine.TryGetAstrolabe(groundedId, out StarIronAstrolabeNode groundedNode));
        Assert.True(groundingEngine.TryGetAstrolabe(floatingId, out StarIronAstrolabeNode floatingNode));
        Assert.Equal((byte)1, groundedNode.HasStonePlinthGrounding);
        Assert.Equal((byte)0, floatingNode.HasStonePlinthGrounding);
        Assert.True(groundedNode.NeedleTorqueNm > floatingNode.NeedleTorqueNm * 1.4f);

        // 2. Deep-delve VoxelWorld magnetite vein triangulation locks onto +X deposit and emits vein sightline chord
        var veinWorld = new VoxelWorld();
        SeedStonePlinth(veinWorld, 8, 6, 8, MaterialId.RockMarble);
        SeedStonePlinth(veinWorld, 16, 6, 8, MaterialId.RockGranite);
        SeedDeepOreVein(veinWorld, minX: 11, maxX: 20, minY: -10, maxY: 5, minZ: 5, maxZ: 11, MaterialId.OreMagnetite);

        var veinEngine = new StarIronAstrolabeEngine();
        uint scoutA = veinEngine.RegisterAstrolabe(
            new Vector3(8.5f, 6.0f, 8.5f),
            vernierTargetBearingRad: 0.0f,
            surveyRadiusMeters: 22.0f,
            surveyBand: AstrolabeSurveyBand.MagnetiteLodestone,
            initialCalibration01: 0.95f);
        uint scoutB = veinEngine.RegisterAstrolabe(
            new Vector3(16.5f, 6.0f, 8.5f),
            vernierTargetBearingRad: 0.0f,
            surveyRadiusMeters: 22.0f,
            surveyBand: AstrolabeSurveyBand.MagnetiteLodestone,
            initialCalibration01: 0.95f);

        for (ulong t = 1; t <= 60; t++)
        {
            veinEngine.Step(t, veinWorld);
        }

        Assert.True(veinEngine.TryGetAstrolabe(scoutA, out StarIronAstrolabeNode nodeA));
        Assert.True(veinEngine.TryGetAstrolabe(scoutB, out StarIronAstrolabeNode nodeB));
        Assert.Equal((byte)1, nodeA.HasVeinLock);
        Assert.True(nodeA.IsVeinLocked);
        Assert.True(nodeA.TriangulatedVeinRichness01 >= StarIronAstrolabeEngine.MinVeinLockRichness01);
        Assert.True(nodeA.TriangulatedVeinPos.X > nodeA.Position.X + 1.0f);
        Assert.True(nodeA.TriangulatedVeinDistanceMeters > 1.5f);
        Assert.True(nodeA.SampledVoxelsCount >= 12);
        Assert.True(nodeA.CoupledChordCount >= 2);
        Assert.True(nodeA.NeedleBearingRad > 0.35f);

        bool foundVeinChord = false;
        bool foundPairChord = false;
        foreach (ref readonly AstrolabeTriangulationChord chord in veinEngine.Chords)
        {
            if (chord.IsActive == 0) continue;
            if (chord.TargetsOreVein && chord.SourceAstrolabeId == scoutA && chord.TargetAstrolabeId == 0u)
            {
                foundVeinChord = true;
                Assert.True(chord.TriangulationConfidence01 > 0.0f);
                Assert.True(chord.VeinResonanceFlux > 0.0f);
                Assert.True(chord.RangeMeters > 0.25f);
            }
            if (!chord.TargetsOreVein && chord.SourceAstrolabeId == scoutA && chord.TargetAstrolabeId == scoutB)
            {
                foundPairChord = true;
                Assert.InRange(chord.RangeMeters, 7.9f, 8.1f);
            }
        }
        Assert.True(foundVeinChord);
        Assert.True(foundPairChord);
        Assert.True(veinEngine.LatestFrame.VeinLockedCount >= 1 || veinEngine.LatestFrame.LodestoneDampedCount >= 1);

        // 3. Survey band selectivity: PreciousGoldSilver yields stronger vein lock on OreNativeGold than IronHematite
        var goldWorld = new VoxelWorld();
        SeedStonePlinth(goldWorld, 8, 6, 8, MaterialId.RockMarble);
        SeedDeepOreVein(goldWorld, minX: 11, maxX: 19, minY: -8, maxY: 4, minZ: 5, maxZ: 11, MaterialId.OreNativeGold);

        var goldBandEngine = new StarIronAstrolabeEngine();
        var ironBandEngine = new StarIronAstrolabeEngine();
        uint goldScout = goldBandEngine.RegisterAstrolabe(new Vector3(8.5f, 6.0f, 8.5f), surveyBand: AstrolabeSurveyBand.PreciousGoldSilver);
        uint ironScout = ironBandEngine.RegisterAstrolabe(new Vector3(8.5f, 6.0f, 8.5f), surveyBand: AstrolabeSurveyBand.IronHematite);

        for (ulong t = 1; t <= 45; t++)
        {
            goldBandEngine.Step(t, goldWorld);
            ironBandEngine.Step(t, goldWorld);
        }

        Assert.True(goldBandEngine.TryGetAstrolabe(goldScout, out StarIronAstrolabeNode goldNode));
        Assert.True(ironBandEngine.TryGetAstrolabe(ironScout, out StarIronAstrolabeNode ironNode));
        Assert.True(goldNode.TriangulatedVeinRichness01 > ironNode.TriangulatedVeinRichness01);
    }

    [Fact]
    public void UnifiedPotentialField_AndCausalFluxBus_DriveLeyDriftWarnings_AndEmitFlux()
    {
        var world = new VoxelWorld();
        SeedStonePlinth(world, 8, 6, 8, MaterialId.RockBasalt);

        var unifiedField = new UnifiedPotentialField();
        for (int cy = -1; cy <= 1; cy++)
        {
            for (int cx = -1; cx <= 2; cx++)
            {
                for (int cz = -1; cz <= 2; cz++)
                {
                    unifiedField.EnsureChunkSlot(cx, cy, cz);
                }
            }
        }

        // Seed severe subterranean elastic stress, seismic wave velocity, and asymmetric ley-gradient
        SeedUnifiedLeyCell(unifiedField, 8, 6, 8, elasticStressPa: 95.0f, seismicWaveVelocity: 0.45f, mycelialCharge01: 0.90f);
        SeedUnifiedLeyCell(unifiedField, 11, 4, 8, elasticStressPa: 120.0f, seismicWaveVelocity: 0.30f, mycelialCharge01: 0.95f);

        var fluxBus = new CausalFluxBus();
        var engine = new StarIronAstrolabeEngine();
        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        uint id = engine.RegisterAstrolabe(
            new Vector3(8.5f, 6.0f, 8.5f),
            vernierTargetBearingRad: 0.0f,
            surveyRadiusMeters: 20.0f,
            surveyBand: AstrolabeSurveyBand.SkyStoneAether,
            initialCalibration01: 0.90f);

        Assert.True(engine.PulseSurveyPing(id, 0.95f));

        // Step across ticks including % 10 and % 30 emission cadences
        for (ulong t = 1; t <= 35; t++)
        {
            if ((t % 5UL) == 1UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    new Vector3(14.5f, 5.0f, 8.5f),
                    magnitude: 5.5f,
                    radiusMeters: 16.0f,
                    emittedTick: t,
                    kind: CausalFluxKind.SeismicStrain,
                    sourcePillarId: 3));
            }

            engine.Step(t, world, unifiedField, fluxBus);
        }

        Assert.True(engine.TryGetAstrolabe(id, out StarIronAstrolabeNode node));
        Assert.True(node.LodestoneAnomalyStrength01 > 0.35f);
        Assert.True(node.LodestoneDampingCoeff > StarIronAstrolabeEngine.BaseLodestoneDamping + 0.5f);
        Assert.True(node.IsDriftWarningActive);
        Assert.Equal((byte)1, node.HasLeyDriftWarning);
        Assert.Equal(StarIronAstrolabeState.LeyDriftWarning, node.OperationalState);
        Assert.Equal(1, engine.LatestFrame.LeyDriftWarningCount);

        // Verify engine emitted BioElectricSomatic flux onto CausalFluxBus
        float emittedBioFlux = fluxBus.Sample(new Vector3(8.5f, 7.3f, 8.5f), CausalFluxKind.BioElectricSomatic, 35UL);
        Assert.True(emittedBioFlux > 0.1f);

        // Verify engine accumulated trophic ley flux into UnifiedPotentialField at astrolabe cell (8, 6, 8)
        Assert.True(unifiedField.TryGetCell(8, 6, 8, out UnifiedCellState updatedCell));
        Assert.True(updatedCell.AccumulatedTrophicFluxKg > 0.0f);
    }

    [Fact]
    public void DoubleBufferedSnapshot_LockFreePingPong_AndCustomCapture_PreserveFrameData()
    {
        var world = new VoxelWorld();
        SeedStonePlinth(world, 8, 6, 8, MaterialId.RockMarble);
        SeedDeepOreVein(world, minX: 11, maxX: 16, minY: -6, maxY: 4, minZ: 6, maxZ: 10, MaterialId.OreMagnetite);

        var engine = new StarIronAstrolabeEngine();
        uint id1 = engine.RegisterAstrolabe(new Vector3(8.5f, 6.0f, 8.5f), vernierTargetBearingRad: 0.4f);
        uint id2 = engine.RegisterAstrolabe(new Vector3(16.5f, 6.0f, 8.5f), vernierTargetBearingRad: -0.6f);

        engine.Step(1UL, world);
        StarIronAstrolabeSnapshot snap1 = engine.SnapshotBuffer.Current;
        Assert.True(snap1.Initialized);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);
        Assert.Equal(2, snap1.AstrolabeCount);
        Assert.Equal(id1, snap1.Astrolabes[0].AstrolabeId);
        Assert.Equal(id2, snap1.Astrolabes[1].AstrolabeId);
        Assert.Equal(engine.ChordCount, snap1.ChordCount);

        engine.Step(2UL, world);
        StarIronAstrolabeSnapshot snap2 = engine.SnapshotBuffer.Current;
        Assert.False(ReferenceEquals(snap1, snap2));
        Assert.Equal(2UL, snap2.Frame.MicroTickIndex);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);

        engine.Step(3UL, world);
        StarIronAstrolabeSnapshot snap3 = engine.SnapshotBuffer.Current;
        Assert.True(ReferenceEquals(snap1, snap3));
        Assert.Equal(3UL, snap3.Frame.MicroTickIndex);

        var customSnapshot = new StarIronAstrolabeSnapshot();
        engine.CaptureSnapshot(customSnapshot);
        Assert.True(customSnapshot.Initialized);
        Assert.Equal(3UL, customSnapshot.Frame.MicroTickIndex);
        Assert.Equal(2, customSnapshot.AstrolabeCount);
        Assert.Equal(engine.ChordCount, customSnapshot.ChordCount);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var engine = new StarIronAstrolabeEngine();
        var manualSnapshot = new StarIronAstrolabeSnapshot();

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(14.5f, 6.0f, 6.5f);
        Vector3 p3 = new(6.5f, 6.0f, 14.5f);
        Vector3 p4 = new(24.5f, 6.0f, 24.5f);

        SeedStonePlinth(world, 6, 6, 6, MaterialId.RockMarble);
        SeedStonePlinth(world, 14, 6, 6, MaterialId.RockGranite);
        SeedStonePlinth(world, 6, 6, 14, MaterialId.RockBasalt);
        SeedStonePlinth(world, 24, 6, 24, MaterialId.RockMarble);

        SeedDeepOreVein(world, 9, 13, -10, 4, 4, 8, MaterialId.OreMagnetite);
        SeedDeepOreVein(world, 16, 21, -12, 3, 4, 9, MaterialId.OreNativeGold);
        SeedDeepOreVein(world, 4, 9, -8, 4, 16, 21, MaterialId.OreHematite);
        SeedDeepOreVein(world, 26, 31, -14, 2, 22, 28, MaterialId.OreSkyStone);

        // Pre-materialize UnifiedPotentialField chunk slots covering all sampling and emission coordinates
        for (int cy = -2; cy <= 2; cy++)
        {
            for (int cx = -2; cx <= 4; cx++)
            {
                for (int cz = -2; cz <= 4; cz++)
                {
                    unifiedField.EnsureChunkSlot(cx, cy, cz);
                }
            }
        }

        SeedUnifiedLeyCell(unifiedField, 6, 6, 6, 42.0f, 0.25f, 0.72f);
        SeedUnifiedLeyCell(unifiedField, 14, 6, 6, 18.0f, 0.12f, 0.45f);
        SeedUnifiedLeyCell(unifiedField, 24, 6, 24, 85.0f, 0.40f, 0.88f);

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        uint id1 = engine.RegisterAstrolabe(p1, 0.0f, 22.0f, AstrolabeSurveyBand.MagnetiteLodestone, 0.90f);
        uint id2 = engine.RegisterAstrolabe(p2, 0.7f, 26.0f, AstrolabeSurveyBand.PreciousGoldSilver, 0.85f);
        uint id3 = engine.RegisterAstrolabe(p3, -1.1f, 20.0f, AstrolabeSurveyBand.IronHematite, 0.65f);
        uint id4 = engine.RegisterAstrolabe(p4, 2.2f, 34.0f, AstrolabeSurveyBand.SkyStoneAether, 0.95f);

        // Warmup ticks prior to zero-allocation measurement
        for (ulong t = 1; t <= 20; t++)
        {
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, fluxBus);
            engine.CaptureSnapshot(manualSnapshot);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long before = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x9E3779B9U;
        for (ulong t = 21; t <= 1020; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 13UL) == 0UL)
            {
                uint targetId = (rng & 3U) switch
                {
                    0U => id1,
                    1U => id2,
                    2U => id3,
                    _ => id4
                };

                float targetBearing = -MathF.PI + (((rng >> 4) & 0x3FFU) / 1023.0f) * MathF.Tau;
                engine.SetVernierTargetBearing(targetId, targetBearing);

                AstrolabeSurveyBand band = (AstrolabeSurveyBand)((rng >> 14) & 3U);
                engine.SetSurveyBand(targetId, band);
            }

            if ((t % 23UL) == 0UL)
            {
                uint targetId = ((rng >> 2) & 1U) == 0U ? id1 : id3;
                float boost = 0.15f + (((rng >> 8) & 15U) * 0.04f);
                engine.CalibrateGimbal(targetId, boost);
            }

            if ((t % 29UL) == 0UL)
            {
                uint pulseId = ((rng >> 3) & 1U) == 0U ? id2 : id4;
                float strength = 0.45f + (((rng >> 12) & 15U) * 0.035f);
                engine.PulseSurveyPing(pulseId, strength);
            }

            if ((t % 37UL) == 0UL)
            {
                float mag = 1.5f + ((rng >> 10) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 14.0f, t, CausalFluxKind.SeismicStrain, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p4, mag * 0.8f, 16.0f, t, CausalFluxKind.Thermal, 2));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, fluxBus);
            engine.CaptureSnapshot(manualSnapshot);
            StarIronAstrolabeSnapshot published = engine.SnapshotBuffer.Current;

            ref readonly StarIronAstrolabeSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActiveAstrolabeCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.AstrolabeCount == 4);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(float.IsFinite(frame.MeanNeedleTorqueNm));
            Assert.True(float.IsFinite(frame.MeanLeyDriftWarning01) && frame.MeanLeyDriftWarning01 >= 0.0f && frame.MeanLeyDriftWarning01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanVeinRichness01) && frame.MeanVeinRichness01 >= 0.0f && frame.MeanVeinRichness01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanCalibration01) && frame.MeanCalibration01 >= 0.0f && frame.MeanCalibration01 <= 1.0f);
            Assert.True(float.IsFinite(frame.GlobalLeyPrecessionRad) && frame.GlobalLeyPrecessionRad >= 0.0f && frame.GlobalLeyPrecessionRad <= MathF.Tau);

            for (int i = 0; i < published.AstrolabeCount; i++)
            {
                ref readonly StarIronAstrolabeNode node = ref published.Astrolabes[i];
                Assert.True(float.IsFinite(node.Position.X) && float.IsFinite(node.Position.Y) && float.IsFinite(node.Position.Z));
                Assert.True(float.IsFinite(node.TriangulatedVeinPos.X) && float.IsFinite(node.TriangulatedVeinPos.Y) && float.IsFinite(node.TriangulatedVeinPos.Z));
                Assert.True(float.IsFinite(node.GimbalOuterYawRad) && node.GimbalOuterYawRad >= -MathF.PI && node.GimbalOuterYawRad <= MathF.PI);
                Assert.True(float.IsFinite(node.GimbalInnerPitchRad) && node.GimbalInnerPitchRad >= -0.80f && node.GimbalInnerPitchRad <= 0.80f);
                Assert.True(float.IsFinite(node.NeedleBearingRad) && node.NeedleBearingRad >= -MathF.PI && node.NeedleBearingRad <= MathF.PI);
                Assert.True(float.IsFinite(node.NeedleAngularVelocityRadPerSec) && node.NeedleAngularVelocityRadPerSec >= -12.0f && node.NeedleAngularVelocityRadPerSec <= 12.0f);
                Assert.True(float.IsFinite(node.VernierTargetBearingRad) && node.VernierTargetBearingRad >= -MathF.PI && node.VernierTargetBearingRad <= MathF.PI);
                Assert.True(float.IsFinite(node.NeedleTorqueNm));
                Assert.True(float.IsFinite(node.LodestoneDampingCoeff) && node.LodestoneDampingCoeff >= StarIronAstrolabeEngine.BaseLodestoneDamping && node.LodestoneDampingCoeff <= StarIronAstrolabeEngine.MaxLodestoneDamping);
                Assert.True(float.IsFinite(node.LodestoneAnomalyStrength01) && node.LodestoneAnomalyStrength01 >= 0.0f && node.LodestoneAnomalyStrength01 <= 1.0f);
                Assert.True(float.IsFinite(node.LeyDriftDeviationRad) && node.LeyDriftDeviationRad >= 0.0f);
                Assert.True(float.IsFinite(node.LeyDriftWarning01) && node.LeyDriftWarning01 >= 0.0f && node.LeyDriftWarning01 <= 1.0f);
                Assert.True(float.IsFinite(node.TriangulatedBearingRad));
                Assert.True(float.IsFinite(node.TriangulatedVeinDistanceMeters) && node.TriangulatedVeinDistanceMeters >= 0.0f);
                Assert.True(float.IsFinite(node.TriangulatedVeinRichness01) && node.TriangulatedVeinRichness01 >= 0.0f && node.TriangulatedVeinRichness01 <= 1.0f);
                Assert.True(float.IsFinite(node.CalibrationIntegrity01) && node.CalibrationIntegrity01 >= 0.0f && node.CalibrationIntegrity01 <= 1.0f);
                Assert.True(float.IsFinite(node.SurveyPulseEnergy01) && node.SurveyPulseEnergy01 >= 0.0f && node.SurveyPulseEnergy01 <= 1.0f);
            }

            for (int c = 0; c < published.ChordCount; c++)
            {
                ref readonly AstrolabeTriangulationChord chord = ref published.Chords[c];
                Assert.True(float.IsFinite(chord.Origin.X) && float.IsFinite(chord.Origin.Y) && float.IsFinite(chord.Origin.Z));
                Assert.True(float.IsFinite(chord.TerminalPoint.X) && float.IsFinite(chord.TerminalPoint.Y) && float.IsFinite(chord.TerminalPoint.Z));
                Assert.True(float.IsFinite(chord.TriangulationConfidence01) && chord.TriangulationConfidence01 >= 0.0f && chord.TriangulationConfidence01 <= 1.0f);
                Assert.True(float.IsFinite(chord.VeinResonanceFlux) && chord.VeinResonanceFlux >= 0.0f);
                Assert.True(float.IsFinite(chord.RangeMeters) && chord.RangeMeters >= 0.0f);
                Assert.True(float.IsFinite(chord.PhaseOffsetRad));
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(before, after);
        Assert.True(engine.TryGetAstrolabe(id1, out _));
        Assert.True(engine.TryGetAstrolabe(id4, out _));
    }
}
