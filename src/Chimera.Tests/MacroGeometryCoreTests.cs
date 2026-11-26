using System;
using Xunit;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.MacroGeometry;

namespace Chimera.Tests;

/// <summary>
/// Architecture and behavioral tests verifying the Core-promoted MacroGeometry volume generator
/// and hydrological river incision engine under Project Chimera's 12 Unbreakable Laws:
/// - Law I (Pure C# Core, 0-byte steady-state GC alloc)
/// - Law IV (Discrete authentic voxels with true MaterialId)
/// - Law V (Zero hardcoding, continuous noise & hydraulic physical derivations)
/// </summary>
public sealed class MacroGeometryCoreTests
{
    private const ulong TestSeed = 1337UL;

    [Fact]
    public void MacroGeometry_CreateAndSolveDrainageGraph_ComputesValidIncisionAndFlow()
    {
        var macroGen = new MacroGeometryVolumeGenerator(TestSeed);
        var graph = macroGen.CreateAndSolveDrainageGraph(originX: -32, originZ: -32, width: 64, length: 64);

        Assert.Equal(64, graph.Width);
        Assert.Equal(64, graph.Length);

        bool foundRiverOrDrainage = false;
        for (int lz = 0; lz < graph.Length; lz++)
        {
            for (int lx = 0; lx < graph.Width; lx++)
            {
                ref DrainageCell cell = ref graph.GetCell(lx, lz);
                if (cell.AccumulatedFlow > 1.0f || cell.IncisionDepth > 0.0f)
                {
                    foundRiverOrDrainage = true;
                    break;
                }
            }
            if (foundRiverOrDrainage) break;
        }

        Assert.True(foundRiverOrDrainage, "Hydrological graph must resolve continuous steepest-descent flow accumulation.");
    }

    [Fact]
    public void MacroGeometry_ContinuousSdfDensity_EvaluatesSmoothSurfaceDerivations()
    {
        var macroGen = new MacroGeometryVolumeGenerator(TestSeed);
        var graph = macroGen.CreateAndSolveDrainageGraph(originX: 0, originZ: 0, width: 32, length: 32);

        // Bedrock foundation (Y <= 1) is always strictly positive solid
        float deepBedrock = macroGen.SampleContinuousDensityAt(16f, 0f, 16f, graph, 0, 0);
        Assert.True(deepBedrock > 0.0f, "Bedrock base foundation must be strictly solid (positive density).");

        // High in the sky is void air (negative density)
        float highAir = macroGen.SampleContinuousDensityAt(16f, 120f, 16f, graph, 0, 0);
        Assert.True(highAir < 0.0f, "High sky must be strictly negative density.");
    }

    [Fact]
    public void MacroGeometry_VoxelWorldGenerateSingleChunk_CarvesRiverGorgesWithoutCrashing()
    {
        var world = new VoxelWorld();
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        var cavernGen = new DfCavernStratigraphyGenerator(TestSeed);
        var macroGen = new MacroGeometryVolumeGenerator(TestSeed);
        var graph = macroGen.CreateAndSolveDrainageGraph(-32, -32, 64, 64);

        var coord = new ChunkCoord(0, 0, 0);
        var chunk = world.GenerateSingleChunk(stratigraphy, cavernGen, coord, macroGen, graph, -32, -32);

        Assert.NotNull(chunk);
        Assert.Equal(coord, chunk.Coord);
        Assert.True(chunk.NonAirCount > 0, "Chunk must contain generated substrate voxels.");
    }

    [Fact]
    public void MacroGeometry_ContinuousDensity_ZeroAllocationAcrossEvaluations()
    {
        var macroGen = new MacroGeometryVolumeGenerator(TestSeed);
        var graph = macroGen.CreateAndSolveDrainageGraph(0, 0, 32, 32);

        // Pre-warm JIT
        for (int i = 0; i < 50; i++)
        {
            _ = macroGen.SampleContinuousDensityAt(10f + (i * 0.1f), 45f, 10f, graph, 0, 0);
        }

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            _ = macroGen.SampleContinuousDensityAt(5f + (i * 0.02f), 42f, 8f, graph, 0, 0);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, allocAfter - allocBefore);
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
