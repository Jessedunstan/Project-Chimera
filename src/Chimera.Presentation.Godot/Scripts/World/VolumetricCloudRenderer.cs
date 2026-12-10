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
    private const float DefaultCloudAltitudeM = 108.0f;
    private const float DefaultCloudThicknessM = 38.0f;
    private const float MeshSizeM = 2400.0f;

    private MeshInstance3D? _meshInstance;
    private ShaderMaterial? _material;
    private Vector3 _windOffset = Vector3.Zero;
    private float _cloudAltitude = DefaultCloudAltitudeM;
    private float _cloudThickness = DefaultCloudThicknessM;

    public float CloudAltitude => _cloudAltitude;
    public float CloudThickness => _cloudThickness;

    /// <summary>Accumulated wind advection of the cloud field (terrain shaders use it for cloud shadows).</summary>
    public Vector3 WindOffset => _windOffset;

    /// <summary>Cloud coverage [0..1] sent to the cloud shader in the last update.</summary>
    public float Coverage { get; private set; } = FairWeatherCoverage;

    // Coverage of the cloud shader for a simulation CloudDensity of 0 (fair-weather cumulus) and of 1 (heavy cumulus
    // with sun gaps). The deck never becomes a solid white wall: storm darkness comes from the fog and the sun energy.
    private const float FairWeatherCoverage = 0.30f;
    private const float OvercastCoverage = 0.62f;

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
        _material.SetShaderParameter("u_cloud_coverage", FairWeatherCoverage);
        _material.SetShaderParameter("u_cloud_density", 1.15f);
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
    /// View elevation band (as sines) where the deck fades to the horizon sky. Low-angle rays cross hundreds of metres
    /// of the layer and draw the 3D noise as long streaks: these rays fade out.
    /// </summary>
    public void SetHorizonFade(float lowElevationSin, float highElevationSin)
    {
        _material?.SetShaderParameter("u_horizon_fade_low", lowElevationSin);
        _material?.SetShaderParameter("u_horizon_fade_high", highElevationSin);
    }

    public void SetCloudLayer(float altitudeMeters, float thicknessMeters)
    {
        _cloudAltitude = altitudeMeters;
        _cloudThickness = thicknessMeters;
        if (_meshInstance != null)
        {
            var pos = _meshInstance.Position;
            _meshInstance.Position = new Vector3(pos.X, _cloudAltitude, pos.Z);
        }
        if (_material != null)
        {
            _material.SetShaderParameter("u_cloud_altitude", _cloudAltitude);
            _material.SetShaderParameter("u_cloud_thickness", _cloudThickness);
        }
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

        // 2. Accumulate continuous wind advection (minimum gentle drift so skies stay alive)
        float vx = MathF.Abs(cell.WindVelocity.X) > 0.25f ? cell.WindVelocity.X : 2.2f;
        float vz = MathF.Abs(cell.WindVelocity.Z) > 0.25f ? cell.WindVelocity.Z : 1.4f;
        _windOffset += new Vector3(vx, cell.WindVelocity.Y * 0.2f, vz) * deltaSeconds;

        // 3. Map simulation CloudDensity [0..1] into distinct sculpted cumulus coverage [0.28..0.72]
        // Prevents solid white overcast wall while clearly reflecting fair vs storm fronts
        float mappedCoverage = Mathf.Lerp(FairWeatherCoverage, OvercastCoverage, Mathf.Clamp(cell.CloudDensity, 0.0f, 1.0f));
        Coverage = mappedCoverage;
        _material.SetShaderParameter(CloudCoverageName, mappedCoverage);
        _material.SetShaderParameter(WindOffsetName, _windOffset);
        _material.SetShaderParameter(SunDirectionName, sunDirection);
        _material.SetShaderParameter(SunColorName, sunColor);
        _material.SetShaderParameter(AmbientColorName, ambientSkyColor);
    }

    // Each frame: cached names, so no StringName is made from a string in every call.
    private static readonly StringName CloudCoverageName = "u_cloud_coverage";
    private static readonly StringName WindOffsetName = "u_wind_offset";
    private static readonly StringName SunDirectionName = "u_sun_direction";
    private static readonly StringName SunColorName = "u_sun_color";
    private static readonly StringName AmbientColorName = "u_ambient_color";
}
