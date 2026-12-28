using System;
using Godot;
using Chimera.Core.Macro.Atmosphere;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Continuous Volumetric Atmospheric Cloud Renderer (Sprint 10.2 / P1-I Pass 2).
/// Follows camera position at cloud base altitude and streams 60Hz continuous
/// atmospheric tensors (cloud density, wind velocity, Mie silver-lining colors, horizon fade)
/// to volumetric_clouds.gdshader and a high-altitude multi-octave FBM cirrus canopy.
/// Built exclusively with CW-wound ArrayMesh + cull_back (zero BoxMesh/SphereMesh/CylinderMesh)
/// and operates with 0 steady-state heap allocations.
/// </summary>
public partial class VolumetricCloudRenderer : Node3D
{
    private const float DefaultCloudAltitudeM = 114.0f;
    private const float DefaultCloudThicknessM = 44.0f;
    private const float CirrusOffsetAboveDeckM = 92.0f;
    private const float MeshSizeM = 4800.0f;
    private const int CanopySubdivisions = 8;

    private MeshInstance3D? _meshInstance;
    private ShaderMaterial? _material;
    private MeshInstance3D? _cirrusMeshInstance;
    private ShaderMaterial? _cirrusMaterial;
    private Vector3 _windOffset = Vector3.Zero;
    private float _cloudAltitude = DefaultCloudAltitudeM;
    private float _cloudThickness = DefaultCloudThicknessM;
    private float _horizonFadeLow = 0.052f;
    private float _horizonFadeHigh = 0.242f;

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
        _material.SetShaderParameter("u_horizon_fade_low", _horizonFadeLow);
        _material.SetShaderParameter("u_horizon_fade_high", _horizonFadeHigh);

        ArrayMesh canopyMesh = BuildClockwiseCanopyMesh(MeshSizeM, CanopySubdivisions);

        _meshInstance = new MeshInstance3D
        {
            Name = "CloudPlaneMesh",
            Mesh = canopyMesh,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 8192.0f,
            Position = new Vector3(0, _cloudAltitude, 0)
        };
        AddChild(_meshInstance);

        Shader cirrusShader = new Shader
        {
            Code = CirrusWispShaderCode
        };
        _cirrusMaterial = new ShaderMaterial
        {
            Shader = cirrusShader
        };
        _cirrusMaterial.SetShaderParameter("u_cloud_coverage", FairWeatherCoverage);
        _cirrusMaterial.SetShaderParameter("u_wind_offset", Vector3.Zero);
        _cirrusMaterial.SetShaderParameter("u_horizon_fade_low", _horizonFadeLow);
        _cirrusMaterial.SetShaderParameter("u_horizon_fade_high", _horizonFadeHigh);

        _cirrusMeshInstance = new MeshInstance3D
        {
            Name = "HighAltitudeCirrusMesh",
            Mesh = canopyMesh,
            MaterialOverride = _cirrusMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 8192.0f,
            Position = new Vector3(0, _cloudAltitude + _cloudThickness + CirrusOffsetAboveDeckM, 0)
        };
        AddChild(_cirrusMeshInstance);
    }

    /// <summary>
    /// Builds a downward-facing (-Y normal) subdivided canopy ArrayMesh with strict Godot CW winding
    /// (dot(cross(v1 - v0, v2 - v0), normal) &lt; 0) so cull_back renders from below and culls from above.
    /// Zero BoxMesh/SphereMesh/CylinderMesh primitives are used.
    /// </summary>
    private static ArrayMesh BuildClockwiseCanopyMesh(float sizeM, int subdivisions)
    {
        int grid = Math.Max(1, subdivisions);
        int vertSide = grid + 1;
        int vertCount = vertSide * vertSide;
        int indexCount = grid * grid * 6;

        var vertices = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var indices = new int[indexCount];

        float half = sizeM * 0.5f;
        float step = sizeM / grid;
        var downNormal = Vector3.Down;

        int vi = 0;
        for (int z = 0; z < vertSide; z++)
        {
            float vz = -half + z * step;
            float vCoord = (float)z / grid;
            for (int x = 0; x < vertSide; x++)
            {
                float vx = -half + x * step;
                vertices[vi] = new Vector3(vx, 0.0f, vz);
                normals[vi] = downNormal;
                uvs[vi] = new Vector2((float)x / grid, vCoord);
                vi++;
            }
        }

        int ii = 0;
        for (int z = 0; z < grid; z++)
        {
            for (int x = 0; x < grid; x++)
            {
                int i00 = z * vertSide + x;
                int i01 = (z + 1) * vertSide + x;
                int i11 = (z + 1) * vertSide + (x + 1);
                int i10 = z * vertSide + (x + 1);

                // (v00, v01, v11) and (v00, v11, v10) yield +Y cross product -> dot(cross, -Y) < 0 (strict Godot CW for -Y face).
                indices[ii++] = i00;
                indices[ii++] = i01;
                indices[ii++] = i11;

                indices[ii++] = i00;
                indices[ii++] = i11;
                indices[ii++] = i10;
            }
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>
    /// View elevation band (as sines) where the deck fades to the horizon sky. Low-angle rays cross hundreds of metres
    /// of the layer and draw the 3D noise as long streaks: these rays fade out.
    /// </summary>
    public void SetHorizonFade(float lowElevationSin, float highElevationSin)
    {
        _horizonFadeLow = Mathf.Clamp(MathF.Min(lowElevationSin, highElevationSin), 0.01f, 0.90f);
        _horizonFadeHigh = Mathf.Clamp(MathF.Max(highElevationSin, _horizonFadeLow + 0.02f), 0.03f, 0.98f);
        _material?.SetShaderParameter(HorizonFadeLowName, _horizonFadeLow);
        _material?.SetShaderParameter(HorizonFadeHighName, _horizonFadeHigh);
        _cirrusMaterial?.SetShaderParameter(HorizonFadeLowName, _horizonFadeLow);
        _cirrusMaterial?.SetShaderParameter(HorizonFadeHighName, _horizonFadeHigh);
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
        if (_cirrusMeshInstance != null)
        {
            var pos = _cirrusMeshInstance.Position;
            _cirrusMeshInstance.Position = new Vector3(pos.X, _cloudAltitude + _cloudThickness + CirrusOffsetAboveDeckM, pos.Z);
        }
        if (_material != null)
        {
            _material.SetShaderParameter(CloudAltitudeName, _cloudAltitude);
            _material.SetShaderParameter(CloudThicknessName, _cloudThickness);
        }
    }

    /// <summary>
    /// Synchronizes continuous simulation weather state with GPU raymarcher and high-altitude FBM wisps every tick.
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
        if (_cirrusMeshInstance != null)
        {
            _cirrusMeshInstance.GlobalPosition = new Vector3(cameraPosition.X, _cloudAltitude + _cloudThickness + CirrusOffsetAboveDeckM, cameraPosition.Z);
        }

        // 2. Accumulate continuous wind advection (minimum gentle drift so skies stay alive)
        float vx = MathF.Abs(cell.WindVelocity.X) > 0.25f ? cell.WindVelocity.X : 2.2f;
        float vz = MathF.Abs(cell.WindVelocity.Z) > 0.25f ? cell.WindVelocity.Z : 1.4f;
        _windOffset += new Vector3(vx, cell.WindVelocity.Y * 0.2f, vz) * deltaSeconds;

        // 3. Map simulation CloudDensity [0..1] into distinct sculpted cumulus coverage & extinction density
        float density01 = Mathf.Clamp(cell.CloudDensity, 0.0f, 1.0f);
        float mappedCoverage = Mathf.Lerp(FairWeatherCoverage, OvercastCoverage, density01);
        float mappedDensity = Mathf.Lerp(0.92f, 1.48f, density01);
        Coverage = mappedCoverage;

        // 4. Sun-elevation-aware cloud base & shadow tints for Mie silver-lining contrast
        float sunElev01 = Mathf.Clamp(sunDirection.Y * 1.4f, 0.0f, 1.0f);
        Color warmNoonBase = new Color(0.96f, 0.97f, 0.99f, 1.0f);
        Color goldenHorizonBase = new Color(
            Mathf.Clamp(sunColor.R * 1.04f, 0.65f, 1.05f),
            Mathf.Clamp(sunColor.G * 0.95f, 0.55f, 0.98f),
            Mathf.Clamp(sunColor.B * 0.88f, 0.45f, 0.96f),
            1.0f);
        Color cloudBaseTint = goldenHorizonBase.Lerp(warmNoonBase, sunElev01);
        Color stormShadow = new Color(0.32f, 0.39f, 0.50f, 1.0f);
        Color fairShadow = new Color(
            Mathf.Lerp(0.42f, ambientSkyColor.R * 0.92f, 0.45f),
            Mathf.Lerp(0.50f, ambientSkyColor.G * 0.95f, 0.45f),
            Mathf.Lerp(0.62f, ambientSkyColor.B * 1.04f, 0.45f),
            1.0f);
        Color cloudShadowTint = fairShadow.Lerp(stormShadow, density01 * 0.65f);

        _material.SetShaderParameter(CloudCoverageName, mappedCoverage);
        _material.SetShaderParameter(CloudDensityName, mappedDensity);
        _material.SetShaderParameter(WindOffsetName, _windOffset);
        _material.SetShaderParameter(SunDirectionName, sunDirection);
        _material.SetShaderParameter(SunColorName, sunColor);
        _material.SetShaderParameter(AmbientColorName, ambientSkyColor);
        _material.SetShaderParameter(CloudBaseColorName, cloudBaseTint);
        _material.SetShaderParameter(CloudShadowColorName, cloudShadowTint);

        if (_cirrusMaterial != null)
        {
            _cirrusMaterial.SetShaderParameter(CloudCoverageName, mappedCoverage);
            _cirrusMaterial.SetShaderParameter(WindOffsetName, _windOffset);
            _cirrusMaterial.SetShaderParameter(SunDirectionName, sunDirection);
            _cirrusMaterial.SetShaderParameter(SunColorName, sunColor);
            _cirrusMaterial.SetShaderParameter(AmbientColorName, ambientSkyColor);
        }
    }

    // High-altitude multi-octave FBM cirrus wisp shader with Henyey-Greenstein Mie silver-lining scattering,
    // smooth horizon elevation/distance fade, and strict cull_back against CW downward-facing ArrayMesh.
    private const string CirrusWispShaderCode = """
        shader_type spatial;
        render_mode blend_mix, depth_draw_never, cull_back, unshaded;

        uniform float u_cloud_coverage : hint_range(0.0, 1.0) = 0.35;
        uniform vec3 u_wind_offset = vec3(0.0);
        uniform vec3 u_sun_direction = vec3(0.45, 0.75, 0.48);
        uniform vec4 u_sun_color : source_color = vec4(1.0, 0.95, 0.86, 1.0);
        uniform vec4 u_ambient_color : source_color = vec4(0.38, 0.50, 0.68, 1.0);
        uniform float u_horizon_fade_low = 0.052;
        uniform float u_horizon_fade_high = 0.242;
        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

        varying vec3 v_world_position;
        varying vec3 v_camera_position;

        float hash2D(vec2 p) {
            vec3 p3 = fract(vec3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return fract((p3.x + p3.y) * p3.z);
        }

        float noise2D(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash2D(i), hash2D(i + vec2(1.0, 0.0)), u.x),
                       mix(hash2D(i + vec2(0.0, 1.0)), hash2D(i + vec2(1.0, 1.0)), u.x), u.y);
        }

        float fbm5(vec2 p) {
            float v = 0.0;
            float amp = 0.50;
            mat2 rot = mat2(vec2(0.80, 0.60), vec2(-0.60, 0.80));
            for (int i = 0; i < 5; i++) {
                v += amp * noise2D(p);
                p = rot * p * 2.07 + vec2(7.3, 11.1);
                amp *= 0.50;
            }
            return v;
        }

        float miePhase(float cosTheta, float g) {
            float g2 = g * g;
            return (1.0 - g2) / (4.0 * 3.14159265 * pow(max(0.001, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
        }

        void vertex() {
            v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            v_camera_position = CAMERA_POSITION_WORLD;
        }

        void fragment() {
            vec3 rayDir = normalize(v_world_position - v_camera_position);
            if (rayDir.y <= max(u_horizon_fade_low, 0.02)) {
                discard;
            }

            float sceneDepth = texture(depth_texture, SCREEN_UV).r;
            vec4 sceneView = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, sceneDepth, 1.0);
            vec3 sceneWorld = (INV_VIEW_MATRIX * vec4(sceneView.xyz / sceneView.w, 1.0)).xyz;
            float fragDist = length(v_world_position - v_camera_position);
            if (fragDist >= length(sceneWorld - v_camera_position)) {
                discard;
            }

            float horizDist = length(v_world_position.xz - v_camera_position.xz);
            float elevFade = smoothstep(u_horizon_fade_low, u_horizon_fade_high, rayDir.y);
            float horizonFade = (1.0 - smoothstep(950.0, 2250.0, horizDist)) * elevFade * elevFade;
            if (horizonFade < 0.008) {
                discard;
            }

            vec2 windXZ = v_world_position.xz + u_wind_offset.xz * 1.42;
            vec2 q = windXZ * 0.0022;
            vec2 shear = vec2(fbm5(q * 0.85 + vec2(2.1, 5.4)), fbm5(q * 0.85 + vec2(9.7, 1.8))) - 0.5;
            vec2 streakUV = vec2(q.x * 1.65 + shear.x * 1.45, q.y * 0.72 + shear.y * 1.10);
            float baseWisp = fbm5(streakUV);
            float fineFeather = fbm5(streakUV * 3.15 + vec2(4.2, 8.6));
            float wispDensity = smoothstep(0.46, 0.82, baseWisp * 0.68 + fineFeather * 0.32);

            float coverGate = 1.0 - u_cloud_coverage * 0.30;
            float alpha = wispDensity * 0.28 * coverGate * horizonFade;
            if (alpha < 0.005) {
                discard;
            }

            vec3 sunDir = normalize(u_sun_direction);
            float cosTheta = dot(rayDir, sunDir);
            float silverLining = clamp(miePhase(cosTheta, 0.78) * 0.68 + miePhase(cosTheta, 0.26) * 0.32, 0.0, 1.15);
            float thinEdge = (1.0 - wispDensity * 0.65);

            vec3 skyTint = mix(u_ambient_color.rgb * 1.35, vec3(0.95, 0.96, 0.99), 0.62);
            vec3 cirrusCol = mix(skyTint, u_sun_color.rgb * 1.08, clamp(0.18 + silverLining * thinEdge * 0.58, 0.0, 0.95));
            ALBEDO = clamp(cirrusCol, vec3(0.25), vec3(1.12));
            ALPHA = clamp(alpha, 0.0, 0.38);
        }
        """;

    // Each frame: cached names, so no StringName is made from a string in every call.
    private static readonly StringName CloudCoverageName = "u_cloud_coverage";
    private static readonly StringName CloudDensityName = "u_cloud_density";
    private static readonly StringName CloudAltitudeName = "u_cloud_altitude";
    private static readonly StringName CloudThicknessName = "u_cloud_thickness";
    private static readonly StringName WindOffsetName = "u_wind_offset";
    private static readonly StringName SunDirectionName = "u_sun_direction";
    private static readonly StringName SunColorName = "u_sun_color";
    private static readonly StringName AmbientColorName = "u_ambient_color";
    private static readonly StringName CloudBaseColorName = "u_cloud_base_color";
    private static readonly StringName CloudShadowColorName = "u_cloud_shadow_color";
    private static readonly StringName HorizonFadeLowName = "u_horizon_fade_low";
    private static readonly StringName HorizonFadeHighName = "u_horizon_fade_high";
}
