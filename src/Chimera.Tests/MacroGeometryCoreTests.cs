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
}
