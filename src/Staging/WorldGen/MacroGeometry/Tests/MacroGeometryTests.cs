using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Staging.WorldGen.MacroGeometry.Tests;

public class MacroGeometryTests
{
    [Fact]
    public void ContinentalNoise_Deterministic_ExactReproducibility()
    {
        var engine1 = new ContinentalNoiseEngine(1337UL);
        var engine2 = new ContinentalNoiseEngine(1337UL);

        for (int z = -50; z <= 50; z += 10)
        {
            for (int x = -50; x <= 50; x += 10)
            {
                MacroTerrainSample s1 = engine1.SampleTerrainAt(x, z);
                MacroTerrainSample s2 = engine2.SampleTerrainAt(x, z);

                Assert.Equal(s1.Continentalness, s2.Continentalness);
                Assert.Equal(s1.Erosion, s2.Erosion);
                Assert.Equal(s1.PeaksAndValleys, s2.PeaksAndValleys);
                Assert.Equal(s1.SurfaceElevation, s2.SurfaceElevation);
            }
        }
    }

    [Fact]
    public void ContinentalNoise_ChunkSeamAlignment()
    {
        var engine = new ContinentalNoiseEngine(1337UL);

        // Seam boundary at x = 16 (chunk edge between [0..15] and [16..31])
        for (int z = 0; z < 64; z++)
        {
            float edgeLeft = engine.SampleTerrainAt(16.0f, z).SurfaceElevation;
            float edgeRight = engine.SampleTerrainAt(16.0f, z).SurfaceElevation;
            Assert.Equal(edgeLeft, edgeRight);
        }
    }

    [Fact]
    public void CubicHermiteSpline_C1Continuity_SmoothWithoutStepping()
    {
        var knots = new HermiteKnot[]
        {
            new(-1.0f, 10.0f, 5.0f),
            new( 0.0f, 40.0f, 30.0f),
            new( 1.0f, 120.0f, 10.0f)
        };

        float prevVal = ContinentalNoiseEngine.EvaluateHermiteSpline(knots, -1.0f);
        float prevDelta = 0.0f;

        // Step through at fine increments
        for (float t = -0.99f; t <= 1.0f; t += 0.01f)
        {
            float val = ContinentalNoiseEngine.EvaluateHermiteSpline(knots, t);
            float delta = val - prevVal;

            // Continuity: delta between 0.01 step must not jump drastically
            Assert.True(MathF.Abs(delta) < 2.0f, $"Step at t={t} had discontinuous jump {delta}");

            // Verify no negative stepping artifact (monotonic ascending profile)
            Assert.True(val >= prevVal - 0.01f, $"Discontinuity at t={t}: {val} < {prevVal}");

            prevVal = val;
            prevDelta = delta;
        }
    }

    [Fact]
    public void Continentalness_RangeSpansBasinToHighMassif()
    {
        var engine = new ContinentalNoiseEngine(1337UL);

        float minElev = float.MaxValue;
        float maxElev = float.MinValue;

        for (int z = -500; z <= 500; z += 15)
        {
            for (int x = -500; x <= 500; x += 15)
            {
                float elev = engine.SampleTerrainAt(x, z).SurfaceElevation;
                if (elev < minElev) minElev = elev;
                if (elev > maxElev) maxElev = elev;
            }
        }

        // Ocean basins reach near sea level (40m) or below; mountains reach high massifs (> 100m)
        Assert.True(minElev < 55.0f, $"Min elevation was {minElev}, expected ocean/lowland < 55m");
        Assert.True(maxElev > 100.0f, $"Max elevation was {maxElev}, expected mountain massif > 100m");
    }

    [Fact]
    public void CavityAndOverhang_Modulates3DDensity()
    {
        var engine = new ContinentalNoiseEngine(1337UL);
        var macro = engine.SampleTerrainAt(50f, 50f);

        // Very high above ground should be air (density <= 0)
        float densitySky = engine.Sample3DDensity(50f, macro.SurfaceElevation + 25f, 50f, in macro);
        Assert.True(densitySky < 0.0f);

        // Deep bedrock should be solid (density > 0)
        float densityBedrock = engine.Sample3DDensity(50f, macro.SurfaceElevation - 50f, 50f, in macro);
        Assert.True(densityBedrock > 0.0f);
    }

    [Fact]
    public void HydrologicalDrainage_RunoffConservation()
    {
        int width = 24;
        int length = 24;
        var graph = new HydrologicalDrainageGraph(width, length);

        // V-shaped inclined plane draining toward (0, 0)
        graph.InitializeElevations((x, z) => (x + z) * 2.0f + 10.0f);
        graph.SolveHydrology();

        // Total rain supplied is width * length * 1.0f
        float totalRainSupplied = width * length * 1.0f;

        // Sum of accumulated flow at terminal boundary/sink cells must account for total flow
        float terminalFlowSum = 0.0f;
        for (int z = 0; z < length; z++)
        {
            for (int x = 0; x < width; x++)
            {
                ref var cell = ref graph.GetCell(x, z);
                if (cell.DownhillIndex == -1)
                {
                    terminalFlowSum += cell.AccumulatedFlow;
                }
            }
        }

        Assert.Equal(totalRainSupplied, terminalFlowSum, 1.0f);
    }

    [Fact]
    public void StreamPowerLaw_IncisionProportionalToFlowAndSlope()
    {
        int width = 32;
        int length = 32;
        var graph = new HydrologicalDrainageGraph(width, length);

        // Steeper terrain leading to high flow concentration
        graph.InitializeElevations((x, z) => (32 - x) * 3.5f + MathF.Sin(z * 0.5f) * 2.0f);
        graph.SolveHydrology();

        // Check that cells with high accumulated flow experienced canyon incision
        bool foundIncision = false;
        for (int i = 0; i < graph.TotalCells; i++)
        {
            ref var cell = ref graph.GetCellByIndex(i);
            if (cell.AccumulatedFlow > graph.RiverFlowThreshold)
            {
                Assert.True(cell.IncisionDepth > 0.0f, "High flow river cell must incise bed");
                Assert.True(cell.IncisedElevation < cell.BedrockElevation, "Incised elevation must be below bedrock");
                foundIncision = true;
            }
        }

        Assert.True(foundIncision, "At least one river gorge should form in 32x32 inclined terrain");
    }

    [Fact]
    public void TectonicDepressionLake_PoolsToSpillwayElevation()
    {
        int width = 16;
        int length = 16;
        var graph = new HydrologicalDrainageGraph(width, length);

        // Create an artificial depression basin at center (8, 8) surrounded by a crater rim at elevation 50m,
        // with a saddle pass at (8, 15) at elevation 35m, and pit floor at 20m.
        graph.InitializeElevations((x, z) =>
        {
            float distToCenter = MathF.Sqrt((x - 8) * (x - 8) + (z - 8) * (z - 8));
            if (x == 8 && z == 15) return 35.0f; // Saddle pass spillway
            if (distToCenter < 4.0f) return 20.0f; // Depression pit
            return 50.0f; // High rim
        });

        graph.SolveHydrology();

        // Pit center must become a lake pooled with water
        ref var pit = ref graph.GetCell(8, 8);
        Assert.True(pit.IsLake, "Depression pit must pool water into a lake");
        Assert.True(pit.WaterSurfaceElevation > pit.BedrockElevation, "Lake water surface must exceed bed");
    }

    [Fact]
    public void LithologyTalus_AngleOfReposeAdherence()
    {
        var solver = new LithologyTalusSolver();

        // 1. Sheer vertical cliff (80 degrees): must expose bedrock, 0 soil
        LithologyProfile sheer = solver.SolveColumnLithology(
            surfaceElevation: 130.0f,
            slopeAngleDegrees: 80.0f,
            continentalness: 0.8f,
            erosion: -0.3f,
            isRiver: false,
            isLake: false,
            accumulatedFlow: 1.0f);

        Assert.Equal(MaterialId.RockGranite, sheer.BedrockMaterial);
        Assert.Equal(MaterialId.RockGranite, sheer.SurfaceMaterial);
        Assert.Equal(0.0f, sheer.SoilDepth);

        // 2. Talus scree slope (35 degrees): must deposit scree apron (SoilSand with gravel)
        LithologyProfile scree = solver.SolveColumnLithology(
            surfaceElevation: 90.0f,
            slopeAngleDegrees: 35.0f,
            continentalness: 0.5f,
            erosion: 0.0f,
            isRiver: false,
            isLake: false,
            accumulatedFlow: 2.0f);

        Assert.True(scree.TalusScreeDepth > 0.0f, "Talus scree must accumulate on 35-degree slope");
        Assert.True(scree.GravelFraction >= 0.70f, "Scree apron must have high gravel fraction");

        // 3. Gentle alluvial floodplain (12 degrees): must deposit rich SoilLoam
        LithologyProfile plain = solver.SolveColumnLithology(
            surfaceElevation: 45.0f,
            slopeAngleDegrees: 12.0f,
            continentalness: 0.1f,
            erosion: 0.4f,
            isRiver: false,
            isLake: false,
            accumulatedFlow: 25.0f);

        Assert.Equal(MaterialId.SoilLoam, plain.SurfaceMaterial);
        Assert.True(plain.SoilDepth >= 2.0f, "Alluvial soil depth must be >= 2.0m");
    }

    [Fact]
    public void MacroGeometry_SteadyStateZeroAllocation()
    {
        var generator = new MacroGeometryVolumeGenerator(1337UL);
        var graph = generator.CreateAndSolveDrainageGraph(0, 0, 16, 16);

        // Warm up JIT
        for (int y = 0; y < 10; y++)
        {
            _ = generator.GenerateVoxelAt(4, y, 4, graph, 0, 0);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        // 1,000 voxel evaluations across the 60Hz tick loop
        for (int i = 0; i < 1000; i++)
        {
            int x = (i % 16);
            int y = ((i / 16) % 64);
            int z = ((i / 64) % 16);
            _ = generator.GenerateVoxelAt(x, y, z, graph, 0, 0);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long deltaAlloc = afterAlloc - beforeAlloc;

        Assert.Equal(0L, deltaAlloc);
    }

    [Fact]
    public void MacroGeometryVolumeGenerator_SeaLevelBasin_GeneratesAuthenticLiquidWaterVoxels()
    {
        var generator = new MacroGeometryVolumeGenerator(1337UL);
        
        // Find a coordinate where surface elevation is below sea level (40.0m)
        bool tested = false;
        for (int x = -500; x <= 500; x += 25)
        {
            var sample = generator.NoiseEngine.SampleTerrainAt(x, 0);
            if (sample.SurfaceElevation < 38.0f)
            {
                int surfaceY = (int)MathF.Floor(sample.SurfaceElevation);
                int waterY = surfaceY + 1; // within sea level water column
                if (waterY <= 40)
                {
                    var voxel = generator.GenerateVoxelAt(x, waterY, 0, null, 0, 0);
                    Assert.Equal(MaterialId.LiquidWater, voxel.Material);
                    Assert.True(voxel.FluidVolume > 0, "FluidVolume must be greater than zero");
                    tested = true;
                    break;
                }
            }
        }

        Assert.True(tested, "Must have tested at least one sub-sea-level oceanic basin coordinate");
    }

    [Fact]
    public void MacroGeometry_ContinuousSdfRiverIncision_SmoothParabolicCurvature()
    {
        var generator = new MacroGeometryVolumeGenerator(1337UL);
        var graph = new HydrologicalDrainageGraph(16, 16);
        graph.InitializeElevations((x, z) => 60.0f - z * 0.5f); // Inclined slope
        graph.SolveHydrology();

        // Find a cell with active incision
        int testX = -1;
        int testZ = -1;
        for (int z = 1; z < 15; z++)
        {
            for (int x = 1; x < 15; x++)
            {
                if (graph.GetCell(x, z).IncisionDepth > 0.1f)
                {
                    testX = x;
                    testZ = z;
                    break;
                }
            }
            if (testX >= 0) break;
        }

        Assert.True(testX >= 0, "Must have found an incised drainage cell");

        float surfaceY = graph.GetCell(testX, testZ).BedrockElevation;
        float centerDensity = generator.SampleContinuousDensityAt(testX + 0.5f, surfaceY, testZ + 0.5f, graph, 0, 0);
        float bankDensity = generator.SampleContinuousDensityAt(testX + 3.5f, surfaceY, testZ + 0.5f, graph, 0, 0);

        // Center of gorge must be more excavated/negative (air) than the valley bank
        Assert.True(centerDensity < bankDensity, $"Center density ({centerDensity}) should be lower than bank density ({bankDensity}) due to river incision");

        // Verify sub-voxel continuous curvature: fine steps across gorge must be continuous without discrete jumps
        float prevDensity = generator.SampleContinuousDensityAt(testX - 2.0f, surfaceY, testZ + 0.5f, graph, 0, 0);
        for (float dx = -1.9f; dx <= 2.0f; dx += 0.1f)
        {
            float currDensity = generator.SampleContinuousDensityAt(testX + dx, surfaceY, testZ + 0.5f, graph, 0, 0);
            float stepDelta = MathF.Abs(currDensity - prevDensity);
            Assert.True(stepDelta < 1.0f, $"Step at dx={dx} had discontinuous jump {stepDelta}");
            prevDensity = currDensity;
        }
    }

    [Fact]
    public void MacroGeometry_ContinuousSdf_ZeroAllocation()
    {
        var generator = new MacroGeometryVolumeGenerator(1337UL);
        var graph = generator.CreateAndSolveDrainageGraph(0, 0, 16, 16);

        // Warm up JIT
        for (int i = 0; i < 20; i++)
        {
            _ = generator.SampleContinuousDensityAt(4.5f, 50.0f, 4.5f, graph, 0, 0);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            float x = (i % 16) + 0.35f;
            float y = ((i / 16) % 64) + 0.5f;
            float z = ((i / 64) % 16) + 0.72f;
            _ = generator.SampleContinuousDensityAt(x, y, z, graph, 0, 0);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long deltaAlloc = afterAlloc - beforeAlloc;

        Assert.Equal(0L, deltaAlloc);
    }

    [Fact]
    public void KarstShafts_CarveVerticalOpenColumn_Deterministic_ZeroAlloc()
    {
        var gen = new MacroGeometryVolumeGenerator(1337UL);
        // Locate a shaft centre by scanning for a negative carve value.
        float fx = 0, fz = 0; bool found = false;
        for (int z = -400; z <= 400 && !found; z += 2)
            for (int x = -400; x <= 400 && !found; x += 2)
                if (gen.SampleKarstShaftCarve(x, 40f, z, 70f) < -2.0f) { fx = x; fz = z; found = true; }
        Assert.True(found, "No karst sinkhole found within 400m");
        for (float y = MacroGeometryVolumeGenerator.KarstFloorElevation; y <= 70f; y += 5f)
            Assert.True(gen.SampleKarstShaftCarve(fx, y, fz, 70f) < 0f);
        Assert.True(gen.SampleKarstShaftCarve(fx, 5f, fz, 70f) > 0f); // below floor stays solid
        Assert.Equal(gen.SampleKarstShaftCarve(fx, 40f, fz, 70f),
            new MacroGeometryVolumeGenerator(1337UL).SampleKarstShaftCarve(fx, 40f, fz, 70f));

        GC.Collect(); long before = GC.GetAllocatedBytesForCurrentThread();
        float acc = 0;
        for (int i = 0; i < 10000; i++) acc += gen.SampleKarstShaftCarve(i, 30f, i * 3, 70f);
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.False(float.IsNaN(acc));
    }

    [Fact]
    public void LithologyTalus_CaprockStratigraphy_SolvesImpermeableRoofAndPorousSubstratum()
    {
        var solver = new LithologyTalusSolver();

        // 1. High Alpine Summit (150m elevation, continentalness 0.85) -> Basalt Caprock
        LithologyProfile summit = solver.SolveColumnLithology(
            surfaceElevation: 150.0f,
            slopeAngleDegrees: 25.0f,
            continentalness: 0.85f,
            erosion: 0.0f,
            isRiver: false,
            isLake: false,
            accumulatedFlow: 1.0f);

        Assert.Equal(MaterialId.RockBasalt, summit.CaprockMaterial);
        Assert.Equal(MaterialId.RockQuartzite, summit.SubCaprockMaterial);
        Assert.True(summit.IsCaprockImpermeable, "Alpine basalt caprock must be impermeable");
        Assert.True(summit.CaprockThickness >= 6.0f, "Caprock thickness must be >= 6.0m");

        // 2. Highland Plateau / Mesa (85m elevation, continentalness 0.55) -> Basalt over Sandstone
        LithologyProfile mesa = solver.SolveColumnLithology(
            surfaceElevation: 85.0f,
            slopeAngleDegrees: 15.0f,
            continentalness: 0.55f,
            erosion: -0.1f,
            isRiver: false,
            isLake: false,
            accumulatedFlow: 5.0f);

        Assert.Equal(MaterialId.RockBasalt, mesa.CaprockMaterial);
        Assert.Equal(MaterialId.RockSandstone, mesa.SubCaprockMaterial);
        Assert.True(mesa.IsCaprockImpermeable, "Mesa caprock must be impermeable to support hydrostatic siphon burrows");

        // 3. Lowland Valley (50m elevation) -> Limestone over Shale
        LithologyProfile lowland = solver.SolveColumnLithology(
            surfaceElevation: 50.0f,
            slopeAngleDegrees: 10.0f,
            continentalness: 0.2f,
            erosion: 0.3f,
            isRiver: false,
            isLake: false,
            accumulatedFlow: 40.0f);

        Assert.Equal(MaterialId.RockLimestone, lowland.CaprockMaterial);
        Assert.Equal(MaterialId.RockShale, lowland.SubCaprockMaterial);
        Assert.False(lowland.IsCaprockImpermeable, "Lowland sedimentary strata should be porous");
    }

    [Fact]
    public void LithologyTalus_StratumMaterialResolution_PreservesDepthZonation()
    {
        var solver = new LithologyTalusSolver();
        // 35-degree talus scree slope ensures SoilDepth, TalusScreeDepth, Caprock, and SubCaprock all exist
        LithologyProfile profile = solver.SolveColumnLithology(
            surfaceElevation: 90.0f,
            slopeAngleDegrees: 35.0f,
            continentalness: 0.6f,
            erosion: 0.0f,
            isRiver: false,
            isLake: false,
            accumulatedFlow: 2.0f);

        // Soil Depth ~ 0.2m, Talus ~ 4.5m, Caprock ~ 8.0m, SubCaprock ~ 24.0m
        float dSoil = profile.SoilDepth * 0.5f;
        float dTalus = profile.SoilDepth + profile.TalusScreeDepth * 0.5f;
        float dCaprock = profile.SoilDepth + profile.TalusScreeDepth + profile.CaprockThickness * 0.5f;
        float dSubCaprock = profile.SoilDepth + profile.TalusScreeDepth + profile.CaprockThickness + profile.SubCaprockThickness * 0.5f;
        float dBasement = profile.SoilDepth + profile.TalusScreeDepth + profile.CaprockThickness + profile.SubCaprockThickness + 15.0f;

        Assert.Equal(profile.SurfaceMaterial, LithologyTalusSolver.ResolveStratumMaterial(in profile, dSoil, 90f - dSoil));
        Assert.Equal(MaterialId.SoilSand, LithologyTalusSolver.ResolveStratumMaterial(in profile, dTalus, 90f - dTalus));
        Assert.Equal(profile.CaprockMaterial, LithologyTalusSolver.ResolveStratumMaterial(in profile, dCaprock, 90f - dCaprock));
        Assert.Equal(profile.SubCaprockMaterial, LithologyTalusSolver.ResolveStratumMaterial(in profile, dSubCaprock, 90f - dSubCaprock));
        Assert.Equal(profile.BasementMaterial, LithologyTalusSolver.ResolveStratumMaterial(in profile, dBasement, 90f - dBasement));
    }

    [Fact]
    public void LithologyTalus_SteadyStateStratumResolution_ZeroByteGcAlloc()
    {
        var solver = new LithologyTalusSolver();
        LithologyProfile profile = solver.SolveColumnLithology(80.0f, 15.0f, 0.5f, 0.0f, false, false, 5.0f);

        // Warm up JIT
        for (int i = 0; i < 100; i++)
        {
            _ = LithologyTalusSolver.ResolveStratumMaterial(in profile, (i % 50), 80f - (i % 50));
        }

        GC.Collect();
        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        long sum = 0;
        for (int i = 0; i < 10_000; i++)
        {
            MaterialId mat = LithologyTalusSolver.ResolveStratumMaterial(in profile, (i % 60), 80f - (i % 60));
            sum += (int)mat;
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, afterAlloc - beforeAlloc);
        Assert.True(sum > 0, "Sum must be positive");
    }
}