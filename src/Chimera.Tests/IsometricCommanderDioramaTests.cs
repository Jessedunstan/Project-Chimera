using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Independent verification tests (Invariant VI) for M1: Stylized 2.5D Isometric Commander View.
/// Pure C# with zero Godot runtime dependency.
/// </summary>
public sealed class IsometricCommanderDioramaTests
{
    private static string GetSolutionRoot()
    {
        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    }

    private static float ComputeOrthographicSize(float orbitDistance)
    {
        return Math.Clamp(orbitDistance * 0.85f, 10.0f, 120.0f);
    }

    [Fact]
    public void TrueIsometricAngle_And_EqualAxisProjection_AreMathematicallyExact()
    {
        // True isometric elevation: -arctan(1 / sqrt(2)) == -arcsin(tan(30 deg)) == -35.26439 deg
        float atanPitchRad = -MathF.Atan(1.0f / MathF.Sqrt(2.0f));
        float atanPitchDeg = atanPitchRad * (180.0f / MathF.PI);

        float asinTan30Rad = -MathF.Asin(MathF.Tan(30.0f * (MathF.PI / 180.0f)));
        float asinTan30Deg = asinTan30Rad * (180.0f / MathF.PI);

        Assert.InRange(atanPitchDeg, -35.2645f, -35.2643f);
        Assert.InRange(MathF.Abs(atanPitchDeg - (-35.26439f)), 0.0f, 1e-4f);
        Assert.InRange(MathF.Abs(atanPitchDeg - asinTan30Deg), 0.0f, 1e-5f);

        // At pitch = -35.26439 deg and yaw = 45 deg, camera unit vector projects equally onto X, Y, Z (1 / sqrt(3))
        float yawRad = 45.0f * (MathF.PI / 180.0f);
        float cosPitch = MathF.Cos(atanPitchRad);
        float vx = cosPitch * MathF.Cos(yawRad);
        float vy = -MathF.Sin(atanPitchRad);
        float vz = cosPitch * MathF.Sin(yawRad);

        float expectedComponent = 1.0f / MathF.Sqrt(3.0f);
        Assert.InRange(MathF.Abs(vx - expectedComponent), 0.0f, 1e-5f);
        Assert.InRange(MathF.Abs(vy - expectedComponent), 0.0f, 1e-5f);
        Assert.InRange(MathF.Abs(vz - expectedComponent), 0.0f, 1e-5f);
        Assert.InRange(MathF.Abs((vx * vx + vy * vy + vz * vz) - 1.0f), 0.0f, 1e-5f);
    }

    [Theory]
    [InlineData(0.0f, 10.0f)]
    [InlineData(5.0f, 10.0f)]
    [InlineData(10.0f, 10.0f)]
    [InlineData(11.76f, 10.0f)]
    [InlineData(45.0f, 38.25f)]
    [InlineData(100.0f, 85.0f)]
    [InlineData(141.1765f, 120.0f)]
    [InlineData(160.0f, 120.0f)]
    [InlineData(500.0f, 120.0f)]
    public void OrthographicProjectionSize_ClampingInvariant_IsBounded10To120(float orbitDistance, float expectedSize)
    {
        float actual = ComputeOrthographicSize(orbitDistance);
        Assert.InRange(actual, 10.0f, 120.0f);
        Assert.InRange(MathF.Abs(actual - expectedSize), 0.0f, 1e-3f);
    }

    [Fact]
    public void CameraController_IsometricDiorama_ArchitecturalWiring_IsComplete()
    {
        string root = GetSolutionRoot();
        string cameraPath = Path.Combine(root, "src", "Chimera.Presentation.Godot", "Scripts", "Camera", "CameraController.cs");
        Assert.True(File.Exists(cameraPath), $"Missing CameraController.cs at {cameraPath}");

        string src = File.ReadAllText(cameraPath);

        // Constants & angle formula
        Assert.Contains("IsometricDioramaPitchDeg", src, StringComparison.Ordinal);
        Assert.Contains("Mathf.Asin(Mathf.Tan(Mathf.DegToRad(30.0f)))", src, StringComparison.Ordinal);
        Assert.Contains("public const float IsometricDioramaYawDeg = 45.0f;", src, StringComparison.Ordinal);

        // State, toggle API & projections
        Assert.Contains("public bool IsIsometricDioramaActive => Mode == CameraMode.CommanderOrbit && _isometricDioramaEnabled;", src, StringComparison.Ordinal);
        Assert.Contains("public void SetIsometricDioramaMode(bool enabled)", src, StringComparison.Ordinal);
        Assert.Contains("Camera3D.ProjectionType.Orthogonal", src, StringComparison.Ordinal);
        Assert.Contains("Camera3D.ProjectionType.Perspective", src, StringComparison.Ordinal);

        // Orthographic size clamp [10.0f, 120.0f]
        Assert.Matches(new Regex(@"Mathf\.Clamp\s*\(\s*_orbitDistance\s*\*\s*0\.85f\s*,\s*10\.0f\s*,\s*120\.0f\s*\)"), src);

        // Input bindings: [V], [F5], and [L]
        Assert.Contains("Key.V", src, StringComparison.Ordinal);
        Assert.Contains("Key.F5", src, StringComparison.Ordinal);
        Assert.Contains("Key.L", src, StringComparison.Ordinal);
        Assert.Contains("SetIsometricDioramaMode(!_isometricDioramaEnabled)", src, StringComparison.Ordinal);

        // Zero camera swing lock while isometric diorama is active
        Assert.Contains("!IsIsometricDioramaActive", src, StringComparison.Ordinal);
    }

    [Fact]
    public void IsometricCelInkShader_And_MainWorldOverlayWiring_AreComplete()
    {
        string root = GetSolutionRoot();
        string shaderPath = Path.Combine(root, "src", "Chimera.Presentation.Godot", "Shaders", "isometric_cel_ink.gdshader");
        string turnModePath = Path.Combine(root, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.IsometricTurnMode.cs");
        string processPath = Path.Combine(root, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.Process.cs");

        Assert.True(File.Exists(shaderPath), $"Missing shader at {shaderPath}");
        Assert.True(File.Exists(turnModePath), $"Missing MainWorld.IsometricTurnMode.cs at {turnModePath}");
        Assert.True(File.Exists(processPath), $"Missing MainWorld.Process.cs at {processPath}");

        string shaderSrc = File.ReadAllText(shaderPath);
        Assert.Contains("shader_type canvas_item;", shaderSrc, StringComparison.Ordinal);
        Assert.Contains("hint_screen_texture", shaderSrc, StringComparison.Ordinal);
        // 3x3 Sobel luminance + chroma ink outline
        Assert.Contains("gx_lum", shaderSrc, StringComparison.Ordinal);
        Assert.Contains("gy_lum", shaderSrc, StringComparison.Ordinal);
        Assert.Contains("gx_col", shaderSrc, StringComparison.Ordinal);
        Assert.Contains("gy_col", shaderSrc, StringComparison.Ordinal);
        Assert.Contains("u_outline_threshold", shaderSrc, StringComparison.Ordinal);
        Assert.Contains("u_ink_color", shaderSrc, StringComparison.Ordinal);
        // 3-band cel quantization
        Assert.Contains("u_cel_strength", shaderSrc, StringComparison.Ordinal);
        Assert.Contains("u_band_shadow", shaderSrc, StringComparison.Ordinal);
        Assert.Contains("u_band_mid", shaderSrc, StringComparison.Ordinal);
        Assert.Contains("u_shadow_tint", shaderSrc, StringComparison.Ordinal);
        Assert.Contains("u_highlight_tint", shaderSrc, StringComparison.Ordinal);
        // Law IV: zero BoxMesh / SphereMesh mockups
        Assert.DoesNotContain("BoxMesh", shaderSrc, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SphereMesh", shaderSrc, StringComparison.OrdinalIgnoreCase);

        string turnModeSrc = File.ReadAllText(turnModePath);
        Assert.Contains("public void UpdateIsometricCelInkOverlay()", turnModeSrc, StringComparison.Ordinal);
        Assert.Contains("_cameraController?.IsIsometricDioramaActive == true", turnModeSrc, StringComparison.Ordinal);
        Assert.Contains("res://Shaders/isometric_cel_ink.gdshader", turnModeSrc, StringComparison.Ordinal);
        Assert.Contains("Layer = 0", turnModeSrc, StringComparison.Ordinal);
        Assert.Contains("Control.MouseFilterEnum.Ignore", turnModeSrc, StringComparison.Ordinal);
        Assert.DoesNotContain("BoxMesh", turnModeSrc, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SphereMesh", turnModeSrc, StringComparison.OrdinalIgnoreCase);

        string processSrc = File.ReadAllText(processPath);
        Assert.Contains("UpdateIsometricCelInkOverlay();", processSrc, StringComparison.Ordinal);
    }

    [Fact]
    public void RequirementsSpecs_ContainM1ThroughM6Entries()
    {
        string root = GetSolutionRoot();
        string reqTurnPath = Path.Combine(root, "docs", "requirements", "REQ_ISOMETRIC_TURN_AND_COOP_PAUSE.md");
        string reqItemsPath = Path.Combine(root, "docs", "requirements", "REQ_ITEMS_AND_MODELS.md");
        string reqVecPath = Path.Combine(root, "docs", "requirements", "REQ_VECTOR_GRAPHICS_AND_SDF.md");

        Assert.True(File.Exists(reqTurnPath), $"Missing {reqTurnPath}");
        Assert.True(File.Exists(reqItemsPath), $"Missing {reqItemsPath}");
        Assert.True(File.Exists(reqVecPath), $"Missing {reqVecPath}");

        string reqTurn = File.ReadAllText(reqTurnPath);
        Assert.Contains("M1", reqTurn, StringComparison.Ordinal);
        Assert.Contains("[REQ-TURN-06]", reqTurn, StringComparison.Ordinal);
        Assert.Contains("35.264", reqTurn, StringComparison.Ordinal);
        Assert.Contains("45", reqTurn, StringComparison.Ordinal);

        string reqItems = File.ReadAllText(reqItemsPath);
        Assert.Contains("(M4)", reqItems, StringComparison.Ordinal);
        Assert.Contains("Gaussian-Splat", reqItems, StringComparison.Ordinal);
        Assert.Contains("AabbVoxelCollider", reqItems, StringComparison.Ordinal);
        Assert.Contains("MaterialId", reqItems, StringComparison.Ordinal);

        string reqVec = File.ReadAllText(reqVecPath);
        Assert.Contains("(M2)", reqVec, StringComparison.Ordinal);
        Assert.Contains("14-Shell Parallax Grass", reqVec, StringComparison.Ordinal);
        Assert.Contains("(M5)", reqVec, StringComparison.Ordinal);
        Assert.Contains("Sphere-Triangulation Distance Lattice", reqVec, StringComparison.Ordinal);
        Assert.Contains("(M5 & M6)", reqVec, StringComparison.Ordinal);
        Assert.Contains("Forward Cone Splatting", reqVec, StringComparison.Ordinal);
    }
}
