using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>P1-I visual parity pass 2: surface look sliders, cliff vertex colours and the blocky mesher snow line.</summary>
public class SurfaceLookPass2Tests
{
    private const string TestSeed = "3249654f4f44954";

    private static (int ChunkX, int ChunkY, int ChunkZ) FindSeedSummit(GeologicalStratigraphyGenerator strata)
    {
        int bestX = 0, bestZ = 0, bestY = int.MinValue;
        for (int z = -2048; z <= 2048; z += 64)
        {
            for (int x = -2048; x <= 2048; x += 64)
            {
                int y = strata.GetSurfaceElevation(x, z);
                if (y > bestY) { bestY = y; bestX = x; bestZ = z; }
            }
        }
        return (bestX >> 4, bestY >> 4, bestZ >> 4);
    }

    private static List<ChunkMeshData> MeshSummit(IVoxelMesher mesher, GeologicalStratigraphyGenerator strata)
    {
        ulong seed = WorldConfig.HashSeed(TestSeed);
        var caverns = new DfCavernStratigraphyGenerator(seed);
        var (scx, scy, scz) = FindSeedSummit(strata);
        var world = new VoxelWorld();
        for (int dz = -2; dz <= 2; dz++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int cy = scy - 2; cy <= scy + 1; cy++)
                {
                    world.GenerateSingleChunk(strata, caverns, new ChunkCoord(scx + dx, cy, scz + dz));
                }
            }
        }

        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);
        return meshes;
    }

    [Fact]
    public void SurfaceLookSettings_FromDefaults_ReadsTheSliderBlock()
    {
        var bank = new ContinuousParameterBank();
        var look = SurfaceLookSettings.FromBank(bank);

        Assert.Equal(bank.GetSliderValue(SliderId.TerrainRockPatinaRed), look.RockPatinaColor.X);
        Assert.Equal(bank.GetSliderValue(SliderId.TerrainRockBrightness), look.RockBrightness);
        Assert.Equal(bank.GetSliderValue(SliderId.TerrainGrassDetailRange), look.GrassDetailRangeM);
        Assert.Equal(bank.GetSliderValue(SliderId.WaterSkyReflectionStrength), look.WaterSkyReflection);
        Assert.Equal(bank.GetSliderValue(SliderId.TerrainSurfaceToneVariation), look.SurfaceToneVariation);
        Assert.Equal(bank.GetSliderValue(SliderId.TerrainDampPatchShade), look.DampPatchShade);
        Assert.Equal(bank.GetSliderValue(SliderId.SurfaceShadeSkyLightShare), look.ShadeSkyLightShare);
        Assert.Equal(bank.GetSliderValue(SliderId.TerrainAerialHazeDensity), look.AerialHazeDensity);
        Assert.True(look.CloudFadeLowSin >= 0f && look.CloudFadeLowSin < look.CloudFadeHighSin && look.CloudFadeHighSin < 1f);
        // Weathered rock patina is warm (red > green > blue), as the rust-brown crags of the reference.
        Assert.True(look.RockPatinaColor.X > look.RockPatinaColor.Y && look.RockPatinaColor.Y > look.RockPatinaColor.Z);
    }

    [Fact]
    public void SurfaceLookSettings_CloudFadeBand_StaysOrderedWhenTheSlidersCross()
    {
        var look = new SurfaceLookSettings(default, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 30f, 20f, cloudFadeLowDeg: 20f, cloudFadeHighDeg: 5f, 1f, 0.35f, 0.22f, 0.45f, 0.30f, 0.0012f);

        Assert.True(look.CloudFadeHighSin > look.CloudFadeLowSin);
        Assert.Equal(MathF.Sin(5f * MathF.PI / 180f), look.CloudFadeLowSin, 5);
    }

    [Fact]
    public void DualContourMesher_SummitCliffs_HaveNoAbsoluteZeroFrostTintedVertices()
    {
        // Before pass 2, a cell that the continuous surface crossed with no solid voxel kept default(Voxel) at 0 K.
        // The cryogenic tint of VoxelColorPalette then drew saturated blue dots on the cliffs (reported as lapis ore).
        var strata = new GeologicalStratigraphyGenerator(WorldConfig.HashSeed(TestSeed));
        List<ChunkMeshData> meshes = MeshSummit(new DualContourMesher(strata), strata);

        int vertices = 0;
        int frozenBlue = 0;
        int black = 0;
        foreach (ChunkMeshData mesh in meshes)
        {
            for (int i = 0; i < mesh.VertexCount; i++)
            {
                vertices++;
                System.Numerics.Vector4 c = mesh.Colors[i];
                if (c.Z > 0.5f && c.X < 0.3f && c.Y < 0.4f) frozenBlue++;
                if (c.X + c.Y + c.Z < 0.05f) black++;
            }
        }

        Assert.True(vertices > 10_000, $"expected summit terrain, got {vertices} vertices");
        Assert.Equal(0, frozenBlue);
        Assert.Equal(0, black);
    }

    [Fact]
    public void GreedyVoxelMesher_WithStratigraphy_WritesTheFrostIndexOnOpenSkySummitFaces()
    {
        var strata = new GeologicalStratigraphyGenerator(WorldConfig.HashSeed(TestSeed));

        int frosted = 0;
        foreach (ChunkMeshData mesh in MeshSummit(new GreedyVoxelMesher(strata), strata))
        {
            for (int i = 0; i < mesh.VertexCount; i++)
            {
                if (mesh.UV2s[i].X < 0f)
                {
                    frosted++;
                    Assert.True(mesh.UV2s[i].X >= -1f);
                }
            }
        }

        int frostedWithoutClimate = 0;
        foreach (ChunkMeshData mesh in MeshSummit(new GreedyVoxelMesher(), strata))
        {
            for (int i = 0; i < mesh.VertexCount; i++)
            {
                if (mesh.UV2s[i].X < 0f) frostedWithoutClimate++;
            }
        }

        Assert.True(frosted > 0, "the summit faces of the blocky mesher got no frost index");
        Assert.Equal(0, frostedWithoutClimate);
    }

    [Fact]
    public void GreedyVoxelMesher_FrostIndex_MatchesTheDualContourMesherOnTheSameSummit()
    {
        var strata = new GeologicalStratigraphyGenerator(WorldConfig.HashSeed(TestSeed));

        static float MaxFrost(List<ChunkMeshData> meshes)
        {
            float max = 0f;
            foreach (ChunkMeshData mesh in meshes)
            {
                for (int i = 0; i < mesh.VertexCount; i++) max = MathF.Max(max, -mesh.UV2s[i].X);
            }
            return max;
        }

        float greedy = MaxFrost(MeshSummit(new GreedyVoxelMesher(strata), strata));
        float smooth = MaxFrost(MeshSummit(new DualContourMesher(strata), strata));

        // Same climate model and the same open-sky rule: the highest frost index agrees within one metre of altitude.
        Assert.True(smooth > 0f);
        Assert.InRange(greedy, smooth * 0.85f, MathF.Min(1f, smooth * 1.15f));
    }

    private sealed class OverhangVolume : IVoxelVolume
    {
        // Sandstone floor at y = -1, granite overhang at y = +2, air in the cell layers 0 and 1.
        public Voxel GetVoxel(int x, int y, int z) => y switch
        {
            -1 => Voxel.CreateSolid(MaterialId.RockSandstone),
            2 => Voxel.CreateSolid(MaterialId.RockGranite),
            _ => Voxel.Air
        };
    }

    [Fact]
    public void FindNearestNaturalSolid_PrefersTheFloorBelowOverAnOverhangAbove()
    {
        Voxel found = DualContourMesher.FindNearestNaturalSolid(new OverhangVolume(), 0, 0, 0);

        Assert.Equal(MaterialId.RockSandstone, found.Material);
    }

    [Fact]
    public void NearAndFarTerrainShaders_ShareTheSurfaceLookInclude()
    {
        // The far heightfield must use the same noise and rock colour rule as the voxel terrain (no colour change at
        // the boundary). Both shaders include one file; the include declares the rock uniforms that the C# side sets.
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
        {
            dir = System.IO.Path.GetDirectoryName(dir);
        }
        Assert.NotNull(dir);
        string shaders = System.IO.Path.Combine(dir!, "src", "Chimera.Presentation.Godot", "Shaders");
        const string include = "#include \"res://Shaders/surface_look.gdshaderinc\"";

        foreach (string shader in new[] { "voxel_terrain.gdshader", "horizon_terrain_skirt.gdshader" })
        {
            string text = System.IO.File.ReadAllText(System.IO.Path.Combine(shaders, shader));
            Assert.Contains(include, text);
            Assert.DoesNotContain("float hash2D_smooth(", text);
            Assert.Contains("weathered_rock_albedo(", text);
            Assert.Contains("apply_aerial_haze(", text);
            Assert.Contains("apply_surface_tone(", text);
        }

        string shared = System.IO.File.ReadAllText(System.IO.Path.Combine(shaders, "surface_look.gdshaderinc"));
        foreach (string uniform in new[] { "u_rock_patina_color", "u_rock_patina_coverage", "u_rock_brightness", "u_haze_sky_color", "u_surface_tone_variation", "u_damp_patch_shade" })
        {
            Assert.Contains("uniform", shared);
            Assert.Contains(uniform, shared);
        }
    }
}
