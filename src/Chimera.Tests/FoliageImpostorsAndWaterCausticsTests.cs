using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.RegularExpressions;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Independent Milestone 3 (REQ-ECO-06) verification suite (Invariant VI, pure C#, zero Godot runtime dependency):
/// (1) FoliageTurningBillboardImpostor.cs 1-quad (4 vertices, 2 CW triangles [0, 2, 1, 0, 3, 2]),
///     zero BoxMesh/SphereMesh/QuadMesh mockups, deterministic 2x2 Light-Glyph atlas;
/// (2) foliage_turning_billboard_impostor.gdshader render modes (cull_back, depth_draw_opaque),
///     view-rotated normal perturbation, cel/ink silhouette, wind sway (u_sim_time),
///     and u_sun_pulse + eval_canopy_light_glyph;
/// (3) MicroVoxelForestPresenter.cs wiring with NearMidCrossFadeStartMeters = 25.0f and 0B steady-state uniform updates;
/// (4) voxel_fluid.gdshader (eval_fourier_caustic_light_glyph, eval_underwater_light_shafts) and
///     MainWorld.RadialHollowEarth.Waterfalls.cs (&lt; 1,500 lines; wfCaustic, mistFourierCaustic,
///     mistVolumetricLightShafts, plFourierCaustic);
/// (5) Zero sci-fi vocabulary across all M3 files.
/// </summary>
public sealed class FoliageImpostorsAndWaterCausticsTests
{
    private static readonly string[] BannedSciFiPatterns =
    {
        "electrohydrodynamic", @"ion\s?thruster", "ionthruster", "corona", "thermogalvanic", "magnetorheolog",
        "magnetostrict", "superfluid", "cryogenic", "piezo", "thermoacoustic", "triboelectric", @"tribo\b",
        "magnetocaloric", "peltier", "thermoelectric", "caloritronic", "superconduct", "electrostatic",
        "precipitator", @"spin\s?valve", "plasma", "laser", "reactor", "nanotech", "cyber", "satellite",
        "orbital", "drone", "semiconductor", "transistor", "capacitor", "magnetohydrodynamic", @"\bmhd\b",
        @"flux\s?levitation", "maglev", "monorail", "turbine", @"\bsonar\b", "telegraph", "hvac", "bionic",
        @"seismic\s?grid", @"beacon\s?relay", @"fountain\s?pressure", "landau", "butler", "soret", "seebeck",
        "townsend", "bingham", "arrhenius", @"\batom\b", "voltage", @"\bvolt\b", @"bio[- ]?scanner", "malachor",
        "hologram", "holographic", "monomolecular", "atomsmash", "toe field", @"\bghz\b", @"\bkhz\b",
        "luciferin", "terfenol", "galfenol", "brayton", "ericsson", "stirling", "meissner", "pulsetube",
        "carbonyl", "cobaltferrite", "ferriferrocyanide", "ironchloride", "cryolock"
    };

    private static string FindRepoRoot()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8; i++)
        {
            if (File.Exists(Path.Combine(dir, "Chimera.sln")))
            {
                return dir;
            }
            string? parent = Directory.GetParent(dir)?.FullName;
            if (string.IsNullOrEmpty(parent))
            {
                break;
            }
            dir = parent;
        }

        string fallback = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        Assert.True(File.Exists(Path.Combine(fallback, "Chimera.sln")), $"Could not locate Chimera.sln from {AppContext.BaseDirectory}");
        return fallback;
    }

    private static string ReadM3File(string relativePath, out string fullPath)
    {
        string root = FindRepoRoot();
        fullPath = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(fullPath), $"Expected M3 file to exist at {fullPath}");
        return File.ReadAllText(fullPath);
    }

    [Fact]
    public void FoliageTurningBillboardImpostor_BuildsExactSingleQuadCwWinding_ZeroPrimitiveMockups_DeterministicAtlas()
    {
        string src = ReadM3File("src/Chimera.Presentation.Godot/Scripts/Voxel/FoliageTurningBillboardImpostor.cs", out _);

        // 1. Exact 1-quad: 4 vertices spanning X in [-0.5, +0.5], Y in [0, 1], Z = 0, facing +Z, and 2 CW triangles [0, 2, 1, 0, 3, 2]
        Assert.Contains("public static ArrayMesh BuildSingleQuadImpostorMesh()", src);
        Assert.Contains("GVector3 p0 = new(-0.5f, 0.0f, 0.0f);", src);
        Assert.Contains("GVector3 p1 = new(0.5f, 0.0f, 0.0f);", src);
        Assert.Contains("GVector3 p2 = new(0.5f, 1.0f, 0.0f);", src);
        Assert.Contains("GVector3 p3 = new(-0.5f, 1.0f, 0.0f);", src);
        Assert.Contains("GVector3[] verts = { p0, p1, p2, p3 };", src);
        Assert.Matches(new Regex(@"int\[\]\s+indices\s*=\s*\{\s*0,\s*2,\s*1,\s*0,\s*3,\s*2\s*\}\s*;", RegexOptions.Singleline), src);
        Assert.Contains("mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);", src);

        // Verify the mathematical CW winding invariant of those exact 4 vertices + [0, 2, 1, 0, 3, 2] in Godot 4 (+Z outward normal)
        Vector3[] quadVerts =
        {
            new(-0.5f, 0.0f, 0.0f),
            new(0.5f, 0.0f, 0.0f),
            new(0.5f, 1.0f, 0.0f),
            new(-0.5f, 1.0f, 0.0f)
        };
        int[] indices = { 0, 2, 1, 0, 3, 2 };
        Vector3 expectedNormal = Vector3.UnitZ;
        Assert.Equal(4, quadVerts.Length);
        Assert.Equal(6, indices.Length);

        for (int t = 0; t < indices.Length; t += 3)
        {
            Vector3 va = quadVerts[indices[t]];
            Vector3 vb = quadVerts[indices[t + 1]];
            Vector3 vc = quadVerts[indices[t + 2]];
            Vector3 cross = Vector3.Cross(vb - va, vc - va);
            Assert.True(cross.LengthSquared() > 0.25f, $"Triangle {t / 3} must be non-degenerate.");
            // Godot 4 CW front-face convention: (vb - va) x (vc - va) points opposite to outward normal (+Z -> -Z)
            Assert.True(Vector3.Dot(cross, expectedNormal) < 0.0f, $"Triangle {t / 3} must satisfy Godot 4 CW winding for +Z outward normal.");
        }

        // 2. Zero BoxMesh / SphereMesh / QuadMesh mockups in code (ignore doc comments)
        string codeOnly = Regex.Replace(src, @"///.*$", string.Empty, RegexOptions.Multiline);
        codeOnly = Regex.Replace(codeOnly, @"//.*$", string.Empty, RegexOptions.Multiline);
        Assert.DoesNotMatch(new Regex(@"\b(BoxMesh|SphereMesh|QuadMesh|CylinderMesh|PrismMesh)\b"), codeOnly);

        // 3. Deterministic 2x2 Light-Glyph atlas builder
        Assert.Contains("public const int AtlasSize = 512;", src);
        Assert.Contains("public const int AtlasTileSize = 256;", src);
        Assert.Contains("public const int AtlasCols = 2;", src);
        Assert.Contains("public const int AtlasRows = 2;", src);
        Assert.Contains("public static ImageTexture BuildFoliageLightGlyphAtlas(ulong seed = DefaultSeed)", src);
        Assert.Contains("SplitMix64(seed", src);
        Assert.DoesNotMatch(new Regex(@"\b(System\.Random|GD\.Rand|Random\.Shared)\b"), codeOnly);
        Assert.Contains("Image.CreateFromData(AtlasSize, AtlasSize, false, Image.Format.Rgba8, rgba)", src);
        Assert.Contains("ImageTexture.CreateFromImage(img)", src);
    }

    [Fact]
    public void FoliageTurningBillboardShader_HasCullBackDepthDrawOpaque_NormalPerturbation_CelInk_Wind_SunPulse_AndCanopyLightGlyph()
    {
        string shader = ReadM3File("src/Chimera.Presentation.Godot/Shaders/foliage_turning_billboard_impostor.gdshader", out _);
        string bumpInc = ReadM3File("src/Chimera.Presentation.Godot/Shaders/bump_lod.gdshaderinc", out _);

        Assert.Matches(new Regex(@"render_mode\s+[^;]*\bcull_back\b"), shader);
        Assert.Matches(new Regex(@"render_mode\s+[^;]*\bdepth_draw_opaque\b"), shader);
        Assert.Contains("#include \"res://Shaders/bump_lod.gdshaderinc\"", shader);

        // Turning billboard around local up facing camera
        Assert.Contains("CAMERA_POSITION_WORLD", shader);
        Assert.Contains("MODELVIEW_MATRIX = VIEW_MATRIX * mat_world;", shader);

        // View-rotated normal perturbation
        Assert.Contains("v_view_yaw", shader);
        Assert.Contains("rot_local_n", shader);
        Assert.Contains("bump_lod_weight(", shader);
        Assert.Contains("bump_screen_space_grad(", shader);

        // Cel / ink silhouette
        Assert.Contains("u_ink_outline_color", shader);
        Assert.Contains("u_ink_outline_strength", shader);
        Assert.Contains("cel_band", shader);
        Assert.Contains("ink_mask", shader);

        // Wind sway (u_sim_time)
        Assert.Contains("uniform float u_sim_time", shader);
        Assert.Contains("eval_billboard_wind_sway(", shader);
        Assert.Contains("u_wind_vel", shader);

        // Sun pulse & canopy Light-Glyph
        Assert.Matches(new Regex(@"uniform\s+float\s+u_sun_pulse\b"), shader);
        Assert.Contains("eval_canopy_light_glyph(", shader);
        Assert.Contains("float eval_canopy_light_glyph(", bumpInc);
    }

    [Fact]
    public void MicroVoxelForestPresenter_WiresFoliageTurningBillboardImpostor_With25mCrossFade_AndZeroByteSteadyStateUniformUpdates()
    {
        string presenter = ReadM3File("src/Chimera.Presentation.Godot/Scripts/Voxel/MicroVoxelForestPresenter.cs", out _);

        // Zero BoxMesh / SphereMesh / QuadMesh mockups anywhere in presenter code
        string codeOnly = Regex.Replace(presenter, @"///.*$", string.Empty, RegexOptions.Multiline);
        codeOnly = Regex.Replace(codeOnly, @"//.*$", string.Empty, RegexOptions.Multiline);
        Assert.DoesNotMatch(new Regex(@"\b(BoxMesh|SphereMesh|QuadMesh)\b"), codeOnly);

        // NearMidCrossFadeStartMeters = 25.0f and FoliageTurningBillboardImpostor wiring
        Assert.Matches(new Regex(@"private\s+const\s+float\s+NearMidCrossFadeStartMeters\s*=\s*25\.0f\s*;"), presenter);
        Assert.Contains("FoliageTurningBillboardImpostor.BuildSingleQuadImpostorMesh()", presenter);
        Assert.Contains("FoliageTurningBillboardImpostor.BuildFoliageLightGlyphAtlas()", presenter);
        Assert.Contains("FoliageTurningBillboardImpostor.CreateImpostorMaterial(_foliageTurningBillboardAtlas)", presenter);

        // 0B steady-state uniform update invariants:
        // 1) Preallocated StringName uniform handles in FoliageTurningBillboardImpostor
        Assert.Contains("FoliageTurningBillboardImpostor.UniformSimTime", presenter);
        Assert.Contains("FoliageTurningBillboardImpostor.UniformWindVel", presenter);
        Assert.Contains("FoliageTurningBillboardImpostor.UniformSliceY", presenter);
        Assert.Contains("FoliageTurningBillboardImpostor.UniformSunDir", presenter);
        Assert.Contains("FoliageTurningBillboardImpostor.UniformSunPulse", presenter);
        Assert.Contains("FoliageTurningBillboardImpostor.UniformSeasonShed", presenter);
        Assert.DoesNotMatch(new Regex(@"SetShaderParameter\s*\(\s*(?:""|new\s+StringName\s*\()"), presenter);

        // 2) Delta/interval caches prevent redundant uniform writes in steady state
        Assert.Contains("_lastFarLodWindTime", presenter);
        Assert.Contains("_lastFarLodWindVel", presenter);
        Assert.Contains("_lastFarLodSliceY", presenter);
        Assert.Contains("_lastFarLodSunDir", presenter);
        Assert.Contains("_lastFarLodSunPulse", presenter);
        Assert.Contains("_lastFarLodSeasonShed", presenter);
        Assert.Contains("FarLodWindUpdateIntervalSec", presenter);
        Assert.Contains("WindVelDeltaSqThreshold", presenter);
        Assert.Contains("SliceYDeltaThreshold", presenter);
        Assert.Contains("SunDirDeltaSqThreshold", presenter);

        // 3) Inspect the frame-update method body to ensure zero heap allocations in the far-LOD impostor block
        int farLodBlockStart = presenter.IndexOf("if (_farLodImpostorMultiMesh != null && _farLodImpostorMat != null && _farLodImpostorInstance != null)", StringComparison.Ordinal);
        Assert.True(farLodBlockStart > 0, "Expected far-LOD impostor uniform update block in MicroVoxelForestPresenter.cs");
        int farLodBlockEnd = presenter.IndexOf("// 4. Step wood splinter particles", farLodBlockStart, StringComparison.Ordinal);
        Assert.True(farLodBlockEnd > farLodBlockStart, "Expected end marker after far-LOD impostor uniform update block");
        string farLodBlock = presenter.Substring(farLodBlockStart, farLodBlockEnd - farLodBlockStart);

        Assert.DoesNotMatch(new Regex(@"\bnew\s+(?!Transform3D|GColor|GVector2|GVector3)"), farLodBlock);
        Assert.DoesNotContain(".ToString(", farLodBlock, StringComparison.Ordinal);
    }

    [Fact]
    public void VoxelFluidAndRadialWaterfalls_ImplementFourierCausticsAndVolumetricLightShafts_WithinLineBudget()
    {
        string fluidShader = ReadM3File("src/Chimera.Presentation.Godot/Shaders/voxel_fluid.gdshader", out _);
        string waterfallsCs = ReadM3File("src/Chimera.Presentation.Godot/Scripts/World/MainWorld.RadialHollowEarth.Waterfalls.cs", out string waterfallsPath);

        // voxel_fluid.gdshader definitions & fragment invocations
        Assert.Contains("vec3 eval_fourier_caustic_light_glyph(", fluidShader);
        Assert.Contains("vec3 fourier_glyph = eval_fourier_caustic_light_glyph(", fluidShader);
        Assert.Contains("vec3 eval_underwater_light_shafts(", fluidShader);
        Assert.Contains("underwater_shaft_col = eval_underwater_light_shafts(", fluidShader);

        // MainWorld.RadialHollowEarth.Waterfalls.cs < 1,500 lines
        string[] wfLines = File.ReadAllLines(waterfallsPath);
        Assert.True(wfLines.Length < 1500, $"MainWorld.RadialHollowEarth.Waterfalls.cs must be < 1,500 lines, found {wfLines.Length}.");

        // Waterfall curtain, mist plume, and plunge pool caustics + volumetric light shafts
        Assert.Contains("float wfCaustic(", waterfallsCs);
        Assert.Contains("= wfCaustic(", waterfallsCs);
        Assert.Contains("float mistFourierCaustic(", waterfallsCs);
        Assert.Contains("= mistFourierCaustic(", waterfallsCs);
        Assert.Contains("float mistVolumetricLightShafts(", waterfallsCs);
        Assert.Contains("= mistVolumetricLightShafts(", waterfallsCs);
        Assert.Contains("float plFourierCaustic(", waterfallsCs);
        Assert.Contains("= plFourierCaustic(", waterfallsCs);

        // Zero primitive mockups in waterfalls builder
        string wfCodeOnly = Regex.Replace(waterfallsCs, @"///.*$", string.Empty, RegexOptions.Multiline);
        wfCodeOnly = Regex.Replace(wfCodeOnly, @"//.*$", string.Empty, RegexOptions.Multiline);
        Assert.DoesNotMatch(new Regex(@"\b(BoxMesh|SphereMesh|QuadMesh|CylinderMesh)\b"), wfCodeOnly);
    }

    [Fact]
    public void AllM3Files_HaveZeroSciFiTerms()
    {
        string[] m3RelativePaths =
        {
            "src/Chimera.Presentation.Godot/Scripts/Voxel/FoliageTurningBillboardImpostor.cs",
            "src/Chimera.Presentation.Godot/Shaders/foliage_turning_billboard_impostor.gdshader",
            "src/Chimera.Presentation.Godot/Scripts/Voxel/MicroVoxelForestPresenter.cs",
            "src/Chimera.Presentation.Godot/Shaders/voxel_fluid.gdshader",
            "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.RadialHollowEarth.Waterfalls.cs"
        };

        var combinedRegex = new Regex("(?i)(" + string.Join("|", BannedSciFiPatterns) + ")", RegexOptions.Compiled);
        var violations = new List<string>();

        foreach (string rel in m3RelativePaths)
        {
            string content = ReadM3File(rel, out _);
            MatchCollection matches = combinedRegex.Matches(content);
            foreach (Match m in matches)
            {
                violations.Add($"{rel} :: '{m.Value}'");
            }
        }

        Assert.True(violations.Count == 0, "Sci-fi vocabulary detected in M3 files:\n" + string.Join("\n", violations));
    }
}
