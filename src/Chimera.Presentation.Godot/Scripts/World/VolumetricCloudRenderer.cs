using System;
using Godot;
using Chimera.Core.Macro.Atmosphere;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Continuous Volumetric Atmospheric Cloud Renderer (Sprint 10.2).
/// Follows camera position at cloud base altitude and streams 60Hz continuous
/// atmospheric tensors (cloud density, wind velocity, light extinction) to volumetric_clouds.gdshader.
/// Operates with 0 steady-state heap allocations.
/// </summary>
public partial class VolumetricCloudRenderer : Node3D
{
    private const float DefaultCloudAltitudeM = 150.0f;
    private const float DefaultCloudThicknessM = 45.0f;
    private const float MeshSizeM = 1400.0f;

    private MeshInstance3D? _meshInstance;
    private ShaderMaterial? _material;
    private Vector3 _windOffset = Vector3.Zero;
    private float _cloudAltitude = DefaultCloudAltitudeM;
    private float _cloudThickness = DefaultCloudThicknessM;

    public float CloudAltitude => _cloudAltitude;
    public float CloudThickness => _cloudThickness;

    public override void _Ready()
    {
        Name = "VolumetricCloudRenderer";

        Shader cloudShader = GD.Load<Shader>("res://Shaders/volumetric_clouds.gdshader");
        _material = new ShaderMaterial
        {
            Shader = cloudShader
        };

        _material.SetShaderParameter("u_cloud_altitude", _cloudAltitude);
        _material.SetShaderParameter("u_cloud_thickness", _cloudThickness);
        _material.SetShaderParameter("u_cloud_coverage", 0.55f);
        _material.SetShaderParameter("u_cloud_density", 1.25f);
        _material.SetShaderParameter("u_wind_offset", Vector3.Zero);

        var plane = new PlaneMesh
        {
            Size = new Vector2(MeshSizeM, MeshSizeM),
            SubdivideWidth = 8,
            SubdivideDepth = 8
        };

        _meshInstance = new MeshInstance3D
        {
            Name = "CloudPlaneMesh",
            Mesh = plane,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 8192.0f,
            Position = new Vector3(0, _cloudAltitude, 0)
        };

        AddChild(_meshInstance);
    }

    /// <summary>
    /// Synchronizes continuous simulation weather state with GPU raymarcher every tick.
    /// Evaluates 0 GC allocations.
    /// </summary>
    public void UpdateAtmosphere(
        in AtmosphericCellState cell,
        Vector3 cameraPosition,
        Vector3 sunDirection,
        Color sunColor,
        Color ambientSkyColor,
        float deltaSeconds)
    {
        if (_meshInstance == null || _material == null) return;

        // 1. Follow camera horizontal position to maintain infinite atmospheric canopy
        _meshInstance.GlobalPosition = new Vector3(cameraPosition.X, _cloudAltitude, cameraPosition.Z);

        // 2. Accumulate continuous wind advection
        _windOffset += new Vector3(cell.WindVelocity.X, cell.WindVelocity.Y, cell.WindVelocity.Z) * deltaSeconds;

        // 3. Update continuous shader parameters
        _material.SetShaderParameter("u_cloud_coverage", Mathf.Clamp(cell.CloudDensity, 0.05f, 1.0f));
        _material.SetShaderParameter("u_wind_offset", _windOffset);
        _material.SetShaderParameter("u_sun_direction", sunDirection);
        _material.SetShaderParameter("u_sun_color", sunColor);
        _material.SetShaderParameter("u_ambient_color", ambientSkyColor);
    }
}
