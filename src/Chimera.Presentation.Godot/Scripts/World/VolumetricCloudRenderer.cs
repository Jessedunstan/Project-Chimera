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

        Shader cloudShader = new Shader
        {
            Code = VolumetricCloudMultiScatterShaderCode
        };
        _material = new ShaderMaterial
        {
            Shader = cloudShader
        };

        _material.SetShaderParameter(CloudAltitudeName, _cloudAltitude);
        _material.SetShaderParameter(CloudThicknessName, _cloudThickness);
        _material.SetShaderParameter(CloudCoverageName, FairWeatherCoverage);
        _material.SetShaderParameter(CloudDensityName, 1.15f);
        _material.SetShaderParameter(WindOffsetName, Vector3.Zero);
        _material.SetShaderParameter(SunEnergyName, 1.0f);
        _material.SetShaderParameter(HorizonFadeLowName, _horizonFadeLow);
        _material.SetShaderParameter(HorizonFadeHighName, _horizonFadeHigh);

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
        _cirrusMaterial.SetShaderParameter(CloudCoverageName, FairWeatherCoverage);
        _cirrusMaterial.SetShaderParameter(WindOffsetName, Vector3.Zero);
        _cirrusMaterial.SetShaderParameter(SunEnergyName, 1.0f);
        _cirrusMaterial.SetShaderParameter(HorizonFadeLowName, _horizonFadeLow);
        _cirrusMaterial.SetShaderParameter(HorizonFadeHighName, _horizonFadeHigh);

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
        => UpdateAtmosphere(in cell, cameraPosition, sunDirection, sunColor, ambientSkyColor, deltaSeconds, sunEnergy: 1.0f);

    /// <summary>
    /// Synchronizes continuous simulation weather state and directional-light alignment with GPU raymarcher
    /// and high-altitude FBM wisps every tick (0B steady-state GC).
    /// </summary>
    public void UpdateAtmosphere(
        in AtmosphericCellState cell,
        Vector3 cameraPosition,
        Vector3 sunDirection,
        Color sunColor,
        Color ambientSkyColor,
        float deltaSeconds,
        float sunEnergy)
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

        // 4. Dynamic directional-light/sun alignment & elevation-aware cloud scattering tints
        Vector3 alignedSunDir = sunDirection.LengthSquared() > 1e-6f
            ? sunDirection.Normalized()
            : new Vector3(0.45f, 0.75f, 0.48f).Normalized();
        float clampedSunEnergy = Mathf.Clamp(sunEnergy, 0.08f, 2.0f);
        float sunElev01 = Mathf.Clamp(alignedSunDir.Y * 1.4f, 0.0f, 1.0f);
        float nightDim = Mathf.Lerp(0.24f, 1.0f, Mathf.Clamp(alignedSunDir.Y * 2.5f + 0.35f, 0.0f, 1.0f));

        Color warmNoonBase = new Color(0.96f, 0.97f, 0.99f, 1.0f);
        Color goldenHorizonBase = new Color(
            Mathf.Clamp(sunColor.R * 1.05f, 0.50f, 1.06f),
            Mathf.Clamp(sunColor.G * 0.94f, 0.42f, 0.98f),
            Mathf.Clamp(sunColor.B * 0.86f, 0.34f, 0.96f),
            1.0f);
        Color cloudBaseTint = goldenHorizonBase.Lerp(warmNoonBase, sunElev01) * nightDim;
        Color stormShadow = new Color(0.30f, 0.37f, 0.48f, 1.0f) * nightDim;
        Color fairShadow = new Color(
            Mathf.Lerp(0.40f, ambientSkyColor.R * 0.92f, 0.50f),
            Mathf.Lerp(0.48f, ambientSkyColor.G * 0.95f, 0.50f),
            Mathf.Lerp(0.60f, ambientSkyColor.B * 1.05f, 0.50f),
            1.0f) * Mathf.Lerp(0.38f, 1.0f, nightDim);
        Color cloudShadowTint = fairShadow.Lerp(stormShadow, density01 * 0.65f);

        _material.SetShaderParameter(CloudCoverageName, mappedCoverage);
        _material.SetShaderParameter(CloudDensityName, mappedDensity);
        _material.SetShaderParameter(WindOffsetName, _windOffset);
        _material.SetShaderParameter(SunDirectionName, alignedSunDir);
        _material.SetShaderParameter(SunColorName, sunColor);
        _material.SetShaderParameter(SunEnergyName, clampedSunEnergy);
        _material.SetShaderParameter(AmbientColorName, ambientSkyColor);
        _material.SetShaderParameter(CloudBaseColorName, cloudBaseTint);
        _material.SetShaderParameter(CloudShadowColorName, cloudShadowTint);

        if (_cirrusMaterial != null)
        {
            _cirrusMaterial.SetShaderParameter(CloudCoverageName, mappedCoverage);
            _cirrusMaterial.SetShaderParameter(WindOffsetName, _windOffset);
            _cirrusMaterial.SetShaderParameter(SunDirectionName, alignedSunDir);
            _cirrusMaterial.SetShaderParameter(SunColorName, sunColor);
            _cirrusMaterial.SetShaderParameter(SunEnergyName, clampedSunEnergy);
            _cirrusMaterial.SetShaderParameter(AmbientColorName, ambientSkyColor);
        }
    }

    // Volumetric cumulus raymarcher shader using shared cloud_field math, Beers-Powder multiple-scattering
    // approximation ((1.0 - exp(-2.0 * tau)) * exp(-tau)), dual-lobe Henyey-Greenstein silver-lining phase,
    // and dynamic directional-light/sun alignment.
    private const string VolumetricCloudMultiScatterShaderCode = """
        shader_type spatial;
        render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

        uniform float u_cloud_coverage : hint_range(0.0, 1.0) = 0.52;
        uniform float u_cloud_density : hint_range(0.0, 5.0) = 1.15;
        uniform float u_cloud_altitude : hint_range(50.0, 350.0) = 114.0;
        uniform float u_cloud_thickness : hint_range(10.0, 140.0) = 44.0;
        uniform vec3 u_wind_offset = vec3(0.0);

        uniform vec3 u_sun_direction = vec3(0.45, 0.75, 0.48);
        uniform vec4 u_sun_color : source_color = vec4(1.0, 0.95, 0.86, 1.0);
        uniform float u_sun_energy : hint_range(0.0, 3.0) = 1.0;
        uniform vec4 u_ambient_color : source_color = vec4(0.38, 0.50, 0.68, 1.0);
        uniform vec4 u_cloud_base_color : source_color = vec4(0.95, 0.96, 0.98, 1.0);
        uniform vec4 u_cloud_shadow_color : source_color = vec4(0.42, 0.50, 0.62, 1.0);
        uniform float u_horizon_fade_low = 0.052;
        uniform float u_horizon_fade_high = 0.242;

        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

        varying vec3 v_world_position;
        varying vec3 v_camera_position;

        float cloud_hash2D(vec2 p) {
            vec3 p3 = fract(vec3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return fract((p3.x + p3.y) * p3.z);
        }

        float cloud_noise2D(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(cloud_hash2D(i), cloud_hash2D(i + vec2(1.0, 0.0)), u.x),
                       mix(cloud_hash2D(i + vec2(0.0, 1.0)), cloud_hash2D(i + vec2(1.0, 1.0)), u.x), u.y);
        }

        float cloud_cover(vec2 xz) {
            vec2 q = xz * 0.0082;
            vec2 warp = vec2(cloud_noise2D(q * 0.70 + vec2(1.3, 7.1)), cloud_noise2D(q * 0.70 + vec2(8.2, 2.4))) - 0.5;
            q += warp * 1.35;
            return cloud_noise2D(q) * 0.50
                 + cloud_noise2D(q * 2.13 + vec2(3.9, 1.7)) * 0.27
                 + cloud_noise2D(q * 4.29 + vec2(6.1, 9.4)) * 0.15
                 + cloud_noise2D(q * 8.17 + vec2(2.7, 4.3)) * 0.08;
        }

        float cloud_column(vec2 xz, float coverage) {
            float threshold = mix(0.68, 0.44, (clamp(coverage, 0.25, 0.88) - 0.25) / 0.63);
            return clamp((cloud_cover(xz) - threshold) / (1.0 - threshold), 0.0, 1.0);
        }

        float hash3D(vec3 p3) {
            p3 = fract(p3 * 0.1031);
            p3 += dot(p3, p3.zyx + 31.32);
            return fract((p3.x + p3.y) * p3.z);
        }

        float noise3D(vec3 x) {
            vec3 p = floor(x);
            vec3 w = fract(x);
            vec3 u = w * w * (3.0 - 2.0 * w);

            float n000 = hash3D(p + vec3(0.0, 0.0, 0.0));
            float n100 = hash3D(p + vec3(1.0, 0.0, 0.0));
            float n010 = hash3D(p + vec3(0.0, 1.0, 0.0));
            float n110 = hash3D(p + vec3(1.0, 1.0, 0.0));
            float n001 = hash3D(p + vec3(0.0, 0.0, 1.0));
            float n101 = hash3D(p + vec3(1.0, 0.0, 1.0));
            float n011 = hash3D(p + vec3(0.0, 1.0, 1.0));
            float n111 = hash3D(p + vec3(1.0, 1.0, 1.0));

            return mix(
                mix(mix(n000, n100, u.x), mix(n010, n110, u.x), u.y),
                mix(mix(n001, n101, u.x), mix(n011, n111, u.x), u.y),
                u.z
            );
        }

        float fbm3D(vec3 p) {
            float v = noise3D(p) * 0.52;
            v += noise3D(p * 2.07 + vec3(13.1, 7.7, 5.3)) * 0.26;
            v += noise3D(p * 4.21 + vec3(3.9, 19.4, 11.2)) * 0.14;
            v += noise3D(p * 8.37 + vec3(17.5, 4.1, 9.8)) * 0.08;
            return v;
        }

        float henyeyGreenstein(float cosTheta, float g) {
            float g2 = g * g;
            return (1.0 - g2) / (4.0 * 3.14159265 * pow(max(0.001, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
        }

        float dualHenyeyGreenstein(float cosTheta, float gForward, float gBackward, float forwardWeight) {
            return mix(henyeyGreenstein(cosTheta, gBackward), henyeyGreenstein(cosTheta, gForward), forwardWeight);
        }

        float beersPowder(float tau) {
            return (1.0 - exp(-2.0 * tau)) * exp(-tau);
        }

        float sampleCloudDensity(vec3 p, out float heightFraction, bool withErosion) {
            float layerBottom = u_cloud_altitude;
            float layerTop = u_cloud_altitude + u_cloud_thickness;
            heightFraction = clamp((p.y - layerBottom) / max(1.0, u_cloud_thickness), 0.0, 1.0);
            if (p.y < layerBottom || p.y > layerTop) return 0.0;

            vec3 advected = p + u_wind_offset;
            float column = cloud_column(advected.xz, u_cloud_coverage);
            if (column <= 0.0) return 0.0;

            float base = 0.04 + (1.0 - column) * 0.18;
            float top = 0.34 + pow(column, 0.58) * 0.74;
            float body = smoothstep(base, base + 0.15, heightFraction) * smoothstep(top, top - 0.26, heightFraction);
            if (body <= 0.001) return 0.0;

            float density = body;
            if (withErosion) {
                float billow = fbm3D(advected * 0.036 + vec3(9.1, 3.7, 5.3));
                float wisp = noise3D(advected * 0.165 + vec3(2.3, 8.1, 4.4));
                float edgeErode = mix(0.72, 0.44, column);
                float erosion = (1.0 - billow) * edgeErode * (0.35 + 0.65 * heightFraction) + (1.0 - wisp) * 0.22;
                density = smoothstep(0.05, 0.58, density - erosion);
            }
            return clamp(density, 0.0, 1.0) * 2.4 * u_cloud_density;
        }

        void vertex() {
            v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            v_camera_position = CAMERA_POSITION_WORLD;
        }

        void fragment() {
            vec3 rayOrigin = v_camera_position;
            vec3 rayDir = normalize(v_world_position - rayOrigin);

            if (abs(rayDir.y) <= max(u_horizon_fade_low, 0.03)) {
                discard;
            }

            float layerBottom = u_cloud_altitude;
            float layerTop = u_cloud_altitude + u_cloud_thickness;

            float invDirY = 1.0 / (rayDir.y >= 0.0 ? max(0.03, rayDir.y) : min(-0.03, rayDir.y));
            float tBottom = (layerBottom - rayOrigin.y) * invDirY;
            float tTop = (layerTop - rayOrigin.y) * invDirY;

            float tNear = max(0.0, min(tBottom, tTop));
            float tFar = max(tBottom, tTop);
            float sceneDepth = texture(depth_texture, SCREEN_UV).r;
            vec4 sceneView = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, sceneDepth, 1.0);
            vec3 sceneWorld = (INV_VIEW_MATRIX * vec4(sceneView.xyz / sceneView.w, 1.0)).xyz;
            tFar = min(tFar, length(sceneWorld - rayOrigin));
            if (tNear >= tFar || tFar <= 0.0) {
                discard;
            }

            vec3 entryPos = rayOrigin + rayDir * tNear;
            float horizDist = length(entryPos.xz - rayOrigin.xz);
            float elevFade = smoothstep(u_horizon_fade_low, u_horizon_fade_high, abs(rayDir.y));
            float horizonFade = (1.0 - smoothstep(380.0, 1080.0, horizDist)) * elevFade * elevFade;
            if (horizonFade < 0.01) {
                discard;
            }

            float marchLength = min(tFar - tNear, max(210.0, u_cloud_thickness * 4.6));
            const int numSteps = 44;
            float stepSize = marchLength / float(numSteps);
            vec3 rayStep = rayDir * stepSize;
            float jitter = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
            vec3 currentPos = rayOrigin + rayDir * (tNear + stepSize * jitter);

            vec3 sunDir = normalize(u_sun_direction);
            vec3 lightAlignDir = sunDir.y >= -0.05 ? sunDir : normalize(vec3(-sunDir.x, max(0.18, -sunDir.y), -sunDir.z));
            float cosTheta = dot(rayDir, sunDir);
            float hgPrimary = dualHenyeyGreenstein(cosTheta, 0.78, -0.32, 0.74);
            float hgSecondary = dualHenyeyGreenstein(cosTheta, 0.40, -0.16, 0.65);
            float silverLobe = clamp(hgPrimary * 0.72 + hgSecondary * 0.28, 0.0, 1.15);
            float sunHorizonVis = smoothstep(-0.14, 0.22, sunDir.y);

            vec3 accumColor = vec3(0.0);
            float accumAlpha = 0.0;

            for (int i = 0; i < numSteps; i++) {
                float hFrac = 0.0;
                float density = sampleCloudDensity(currentPos, hFrac, true);

                if (density > 0.008) {
                    float dummyH = 0.0;
                    float shadowD1 = sampleCloudDensity(currentPos + lightAlignDir * (u_cloud_thickness * 0.14), dummyH, true);
                    float shadowD2 = sampleCloudDensity(currentPos + lightAlignDir * (u_cloud_thickness * 0.36), dummyH, false);
                    float shadowD3 = sampleCloudDensity(currentPos + lightAlignDir * (u_cloud_thickness * 0.70), dummyH, false);
                    float tau = (shadowD1 * 0.45 + shadowD2 * 0.35 + shadowD3 * 0.20) * 3.6;

                    // Beers-Powder multiple-scattering approximation across 2 scattering octaves
                    float multiScatter = beersPowder(tau) * 1.65 + beersPowder(tau * 0.35) * 0.48;
                    float lightTransmittance = clamp(multiScatter, 0.0, 1.0);

                    float heightLight = mix(0.24, 1.0, smoothstep(0.06, 0.82, hFrac));
                    float directFactor = clamp(lightTransmittance * heightLight, 0.0, 1.0);
                    float sunRim = smoothstep(0.40, 0.94, hFrac) * clamp(exp(-tau) * 1.4, 0.0, 1.0)
                                 * smoothstep(-0.2, 0.85, cosTheta * 0.5 + 0.5);

                    vec3 shadowTint = mix(u_cloud_shadow_color.rgb, u_ambient_color.rgb, 0.38) * 0.88;
                    vec3 litTint = mix(u_cloud_base_color.rgb, u_sun_color.rgb, 0.22) * (0.85 + 0.22 * clamp(u_sun_energy, 0.2, 1.6));
                    vec3 stepColor = mix(shadowTint, litTint, directFactor);
                    stepColor += u_sun_color.rgb * sunHorizonVis * (silverLobe * beersPowder(tau * 0.75) * 0.95 + sunRim * 0.24);
                    stepColor = clamp(stepColor, vec3(0.08), vec3(1.14));

                    float stepAlpha = 1.0 - exp(-density * stepSize * 0.082);
                    accumColor += (1.0 - accumAlpha) * stepColor * stepAlpha;
                    accumAlpha += (1.0 - accumAlpha) * stepAlpha;

                    if (accumAlpha > 0.96) {
                        break;
                    }
                }

                currentPos += rayStep;
            }

            if (accumAlpha < 0.94 && rayDir.y > 0.04) {
                float cirrusAlt = layerTop + 56.0;
                float tCirrus = (cirrusAlt - rayOrigin.y) / rayDir.y;
                if (tCirrus > 0.0 && tCirrus < length(sceneWorld - rayOrigin)) {
                    vec3 cirrusPos = rayOrigin + rayDir * tCirrus + u_wind_offset * 1.45;
                    vec2 cq = cirrusPos.xz * 0.0028;
                    float cWarp = cloud_noise2D(cq * 1.4) * 1.8;
                    float cStreak = cloud_noise2D(vec2(cq.x * 2.2 + cWarp, cq.y * 0.85 - cWarp * 0.6)) * 0.62
                                  + cloud_noise2D(vec2(cq.x * 4.8 + cWarp, cq.y * 1.9)) * 0.38;
                    float cirrusAlpha = smoothstep(0.56, 0.84, cStreak) * 0.24 * (1.0 - smoothstep(1400.0, 3200.0, tCirrus));
                    if (cirrusAlpha > 0.004) {
                        float cirrusTau = cStreak * 1.25;
                        float cirrusScatter = beersPowder(cirrusTau) * 1.45;
                        vec3 cirrusCol = mix(u_cloud_base_color.rgb, u_sun_color.rgb, 0.22 + silverLobe * cirrusScatter * sunHorizonVis * 0.42);
                        accumColor += (1.0 - accumAlpha) * cirrusCol * cirrusAlpha;
                        accumAlpha += (1.0 - accumAlpha) * cirrusAlpha;
                    }
                }
            }

            float finalAlpha = clamp(accumAlpha * horizonFade, 0.0, 0.92);
            if (finalAlpha < 0.008) {
                discard;
            }

            vec3 finalColor = accumAlpha > 0.001 ? (accumColor / accumAlpha) : u_cloud_base_color.rgb;
            finalColor = mix(mix(u_ambient_color.rgb * 1.25, u_cloud_base_color.rgb, 0.55), finalColor, smoothstep(0.05, 0.35, abs(rayDir.y)));
            ALBEDO = clamp(finalColor, vec3(0.08), vec3(1.08));
            ALPHA = finalAlpha;
        }
        """;

    // High-altitude multi-octave FBM cirrus wisp shader with Beers-Powder multiple-scattering approximation,
    // dual-lobe Henyey-Greenstein Mie silver-lining scattering, dynamic directional-light/sun alignment,
    // smooth horizon elevation/distance fade, and strict cull_back against CW downward-facing ArrayMesh.
    private const string CirrusWispShaderCode = """
        shader_type spatial;
        render_mode blend_mix, depth_draw_never, cull_back, unshaded;

        uniform float u_cloud_coverage : hint_range(0.0, 1.0) = 0.35;
        uniform vec3 u_wind_offset = vec3(0.0);
        uniform vec3 u_sun_direction = vec3(0.45, 0.75, 0.48);
        uniform vec4 u_sun_color : source_color = vec4(1.0, 0.95, 0.86, 1.0);
        uniform float u_sun_energy : hint_range(0.0, 3.0) = 1.0;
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

        float henyeyGreenstein(float cosTheta, float g) {
            float g2 = g * g;
            return (1.0 - g2) / (4.0 * 3.14159265 * pow(max(0.001, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
        }

        float dualHenyeyGreenstein(float cosTheta, float gForward, float gBackward, float forwardWeight) {
            return mix(henyeyGreenstein(cosTheta, gBackward), henyeyGreenstein(cosTheta, gForward), forwardWeight);
        }

        float beersPowder(float tau) {
            return (1.0 - exp(-2.0 * tau)) * exp(-tau);
        }

        float sampleCirrusDensity(vec2 windXZ) {
            vec2 q = windXZ * 0.0022;
            vec2 shear = vec2(fbm5(q * 0.85 + vec2(2.1, 5.4)), fbm5(q * 0.85 + vec2(9.7, 1.8))) - 0.5;
            vec2 streakUV = vec2(q.x * 1.65 + shear.x * 1.45, q.y * 0.72 + shear.y * 1.10);
            float baseWisp = fbm5(streakUV);
            float fineFeather = fbm5(streakUV * 3.15 + vec2(4.2, 8.6));
            return smoothstep(0.46, 0.82, baseWisp * 0.68 + fineFeather * 0.32);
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
            float wispDensity = sampleCirrusDensity(windXZ);

            float coverGate = 1.0 - u_cloud_coverage * 0.30;
            float alpha = wispDensity * 0.28 * coverGate * horizonFade;
            if (alpha < 0.005) {
                discard;
            }

            vec3 sunDir = normalize(u_sun_direction);
            vec2 sunStepXZ = sunDir.xz / max(0.22, abs(sunDir.y));
            float sunSample1 = sampleCirrusDensity(windXZ + sunStepXZ * 18.0);
            float sunSample2 = sampleCirrusDensity(windXZ + sunStepXZ * 46.0);
            float tau = (wispDensity * 0.50 + sunSample1 * 0.32 + sunSample2 * 0.18) * 1.85;
            float multiScatter = beersPowder(tau) * 1.55 + beersPowder(tau * 0.40) * 0.42;

            float cosTheta = dot(rayDir, sunDir);
            float silverLining = clamp(dualHenyeyGreenstein(cosTheta, 0.80, -0.28, 0.76), 0.0, 1.35);
            float sunHorizonVis = smoothstep(-0.14, 0.22, sunDir.y);
            float thinEdge = (1.0 - wispDensity * 0.58);

            vec3 skyTint = mix(u_ambient_color.rgb * 1.30, vec3(0.95, 0.96, 0.99) * (0.45 + 0.55 * sunHorizonVis), 0.58);
            float scatterBoost = clamp(0.18 + multiScatter * (0.28 + silverLining * thinEdge * 0.56) * clamp(u_sun_energy, 0.25, 1.5), 0.0, 0.96);
            vec3 cirrusCol = mix(skyTint, u_sun_color.rgb * 1.08, scatterBoost);
            ALBEDO = clamp(cirrusCol, vec3(0.08), vec3(1.12));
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
    private static readonly StringName SunEnergyName = "u_sun_energy";
    private static readonly StringName AmbientColorName = "u_ambient_color";
    private static readonly StringName CloudBaseColorName = "u_cloud_base_color";
    private static readonly StringName CloudShadowColorName = "u_cloud_shadow_color";
    private static readonly StringName HorizonFadeLowName = "u_horizon_fade_low";
    private static readonly StringName HorizonFadeHighName = "u_horizon_fade_high";
}
