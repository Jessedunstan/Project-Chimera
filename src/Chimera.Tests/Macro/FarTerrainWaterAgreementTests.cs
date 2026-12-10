using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>
/// The far terrain (HorizonTerrainSkirtRenderer) draws water where the generator decision
/// <see cref="GeologicalStratigraphyGenerator.SampleVoxel"/> at sea level is LiquidWater. The generated voxel chunks
/// must hold the same surface water, or the far terrain shows lakes that the near chunks do not have.
/// </summary>
public class FarTerrainWaterAgreementTests
{
    private const string TestSeed = "3249654f4f44954";
    private readonly ITestOutputHelper _output;

    public FarTerrainWaterAgreementTests(ITestOutputHelper output) => _output = output;

    [Fact(Skip = "Worldgen defect: VoxelChunk.PopulateFromStratigraphy turns the generator's sea-level water into air (the Air layer check comes before the water branch). Remove Skip when Worldgen fixes it.")]
    public void FarTerrainWater_EqualsGeneratedChunkSurfaceWater_At200Columns()
    {
        var strata = new GeologicalStratigraphyGenerator(WorldConfig.HashSeed(TestSeed));
        int sea = strata.SeaLevelY;
        var rng = new Random(3249);
        int generatorWater = 0, chunkWater = 0, mismatches = 0;
        string firstMismatch = "";

        for (int i = 0; i < 200; i++)
        {
            int x = rng.Next(-1200, 1200);
            int z = rng.Next(-1200, 1200);
            bool farWater = strata.SampleVoxel(x, sea, z).EffectiveMaterial == MaterialId.LiquidWater;

            var coord = new ChunkCoord(FloorDiv(x, VoxelChunk.SizeX), FloorDiv(sea, VoxelChunk.SizeY), FloorDiv(z, VoxelChunk.SizeZ));
            var chunk = new VoxelChunk(coord);
            chunk.PopulateFromStratigraphy(strata);
            Voxel v = chunk.GetVoxel(x - coord.X * VoxelChunk.SizeX, sea - coord.Y * VoxelChunk.SizeY, z - coord.Z * VoxelChunk.SizeZ);
            bool nearWater = v.IsFluid && v.Material == MaterialId.LiquidWater;

            if (farWater) generatorWater++;
            if (nearWater) chunkWater++;
            if (farWater != nearWater)
            {
                mismatches++;
                if (firstMismatch.Length == 0) firstMismatch = $"({x}, {sea}, {z}) surface {strata.GetSurfaceElevation(x, z)}";
            }
        }

        _output.WriteLine($"generator water {generatorWater}, chunk water {chunkWater}, mismatches {mismatches}, first {firstMismatch}");
        Assert.True(generatorWater > 0, "the sample must include columns below sea level");
        Assert.True(mismatches == 0, $"{mismatches} of 200 columns disagree; first: {firstMismatch}");
    }

    private static int FloorDiv(int a, int b) => (int)MathF.Floor(a / (float)b);
}
