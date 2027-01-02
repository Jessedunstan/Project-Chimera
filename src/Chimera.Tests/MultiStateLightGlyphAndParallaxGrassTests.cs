namespace Chimera.Tests;

using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

/// <summary>
/// Independent Invariant VI verification suite for M2 (REQ-PRES-07):
/// Multi-State 1-Texture Light-Glyphs &amp; Ground-Projected 14-Shell Parallax Grass.
/// Pure C# source &amp; contract tests (zero Godot runtime dependency).
/// </summary>
public sealed class MultiStateLightGlyphAndParallaxGrassTests
{
    private static readonly string[] ForbiddenSciFiTerms =
    {
        "electrohydrodynamic", "ion thruster", "ionthruster", "corona", "thermogalvanic",
        "magnetorheolog", "magnetostrict", "superfluid", "cryogenic", "piezo",
        "thermoacoustic", "triboelectric", "magnetocaloric", "peltier", "thermoelectric",
        "caloritronic", "superconduct", "electrostatic", "precipitator", "spin valve",
        "plasma", "laser", "reactor", "nanotech", "cyber", "satellite", "orbital",
        "drone", "semiconductor", "transistor", "capacitor", "magnetohydrodynamic",
        "flux levitation", "maglev", "monorail", "turbine", "sonar", "telegraph",
        "hvac", "bionic", "seismic grid", "beacon relay", "hologram", "holographic",
        "monomolecular", "voltage"
    };

    private static string ResolveRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Chimera.sln")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }

        string fallback = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        Assert.True(File.Exists(Path.Combine(fallback, "Chimera.sln")),
            $"Could not locate Chimera.sln from {AppContext.BaseDirectory}");
        return fallback;
    }

    private static string ReadRepoFile(params string[] relativeParts)
    {
        string path = Path.Combine(new[] { ResolveRepoRoot() }.Concat(relativeParts).ToArray());
        Assert.True(File.Exists(path), $"Expected file to exist at {path}");
        return File.ReadAllText(path);
    }

    [Fact]
    public void Shader_Exists_Uses14Shells_SinglePackedTexture_StateWeights_CullBack_AndFantasyTheme()
    {
        string shaderPath = Path.Combine(
            ResolveRepoRoot(),
            "src", "Chimera.Presentation.Godot", "Shaders", "light_glyph_parallax_grass.gdshader");
        Assert.True(File.Exists(shaderPath), $"Shader must exist at {shaderPath}");

        string shader = File.ReadAllText(shaderPath);

        // 14-shell parallax grass invariant
        Assert.Contains("const int SHELL_COUNT = 14;", shader, StringComparison.Ordinal);
        Assert.Matches(@"for\s*\(\s*int\s+s\s*=\s*1\s*;\s*s\s*<=\s*SHELL_COUNT\s*;\s*s\+\+\s*\)", shader);

        // Single packed RGBA Light-Glyph texture (zero multi-texture bloat)
        MatchCollection samplerMatches = Regex.Matches(shader, @"uniform\s+sampler2D\s+(\w+)");
        Assert.Single(samplerMatches);
        Assert.Equal("u_glyph_tex", samplerMatches[0].Groups[1].Value);

        // 3 orthogonal states (Dormant R, Mana-Active G, Corrupted B) + Height (A)
        Assert.Contains(".r", shader, StringComparison.Ordinal);
        Assert.Contains(".g", shader, StringComparison.Ordinal);
        Assert.Contains(".b", shader, StringComparison.Ordinal);
        Assert.Contains(".a", shader, StringComparison.Ordinal);
        Assert.Contains("uniform vec3 u_state_weights", shader, StringComparison.Ordinal);
        Assert.Matches(@"w\.x\s*\*\s*g_tex\.r\s*\+\s*w\.y\s*\*\s*g_tex\.g\s*\+\s*w\.z\s*\*\s*g_tex\.b", shader);

        // Solid backface culling invariant (never cull_disabled)
        Assert.Contains("cull_back", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("cull_disabled", shader, StringComparison.Ordinal);

        // Fantasy theme parity (zero sci-fi terms)
        foreach (string term in ForbiddenSciFiTerms)
        {
            Assert.False(
                Regex.IsMatch(shader, $@"\b{Regex.Escape(term)}\b", RegexOptions.IgnoreCase),
                $"Shader violates Fantasy Realm theme (Law XIV) with sci-fi term '{term}'.");
        }
    }

    [Fact]
    public void MainWorldLightGlyphs_Under400Lines_DeterministicTexture_CwQuadMesh_DualWorldAndNoMockups()
    {
        string csPath = Path.Combine(
            ResolveRepoRoot(),
            "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.LightGlyphs.cs");
        Assert.True(File.Exists(csPath), $"MainWorld.LightGlyphs.cs must exist at {csPath}");

        string[] lines = File.ReadAllLines(csPath);
        Assert.True(lines.Length < 400,
            $"MainWorld.LightGlyphs.cs must remain < 400 lines (actual: {lines.Length}).");

        string code = string.Join('\n', lines);

        // Deterministic seeded ImageTexture builder
        Assert.Contains("BuildDeterministicLightGlyphTexture", code, StringComparison.Ordinal);
        Assert.Contains("ImageTexture BuildDeterministicLightGlyphTexture(ulong seed)", code, StringComparison.Ordinal);
        Assert.Contains("SplitMixMist64(seed", code, StringComparison.Ordinal);
        Assert.Contains("Image.Format.Rgba8", code, StringComparison.Ordinal);

        // CW-wound 1-quad ArrayMesh (two triangles, 4 vertices, Godot CW check)
        Assert.Contains("ArrayMesh BuildParallaxGrassPatchQuadMesh(float halfExtent)", code, StringComparison.Ordinal);
        Assert.Contains("EmitLightGlyphTriCw", code, StringComparison.Ordinal);
        Assert.Contains("(b - a).Cross(c - a).Dot(n) > 0.0f", code, StringComparison.Ordinal);
        Assert.Contains("st.Commit()", code, StringComparison.Ordinal);

        // Supports both Overworld and Radial Hollow Earth (body.Up)
        Assert.Contains("IsRadialHollowEarthActive", code, StringComparison.Ordinal);
        Assert.Contains("body.Up", code, StringComparison.Ordinal);
        Assert.Contains("HollowSphereGenerator.EvaluateLocalInnerRadius", code, StringComparison.Ordinal);
        Assert.Contains("GetContinuousSurfaceElevation", code, StringComparison.Ordinal);

        // Zero primitive mesh mockups (Law IV)
        Assert.DoesNotContain("BoxMesh", code, StringComparison.Ordinal);
        Assert.DoesNotContain("SphereMesh", code, StringComparison.Ordinal);
        Assert.DoesNotContain("CylinderMesh", code, StringComparison.Ordinal);

        // Fantasy theme parity (Law XIV)
        foreach (string term in ForbiddenSciFiTerms)
        {
            Assert.False(
                Regex.IsMatch(code, $@"\b{Regex.Escape(term)}\b", RegexOptions.IgnoreCase),
                $"MainWorld.LightGlyphs.cs violates Fantasy Realm theme (Law XIV) with sci-fi term '{term}'.");
        }
    }

    [Fact]
    public void MainWorldProcess_And_RadialFloraShaders_PreserveLightGlyphWiring()
    {
        string processCode = ReadRepoFile(
            "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.Process.cs");
        Assert.Contains("UpdateLightGlyphParallaxGrass((float)delta);", processCode, StringComparison.Ordinal);

        string floraShadersCode = ReadRepoFile(
            "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.RadialHollowEarth.FloraShaders.cs");
        Assert.Contains("eval_canopy_light_glyph", floraShadersCode, StringComparison.Ordinal);
    }
}
