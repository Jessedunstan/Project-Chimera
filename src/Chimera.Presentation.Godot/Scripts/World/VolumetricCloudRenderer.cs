using System;
using Godot;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;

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
    private const float DefaultValleyCloudAltitudeM = 60.0f;
    private const float DefaultValleyCloudThicknessM = 24.0f;
    private const float ValleyBoxHalfSizeM = 240.0f;
    private const int ValleyTerrainMapSize = 64;
    private const float ValleyTerrainMapSpanM = 2048.0f;
    private const float ValleyTerrainResampleStepM = 96.0f;

    private MeshInstance3D? _meshInstance;
    private ShaderMaterial? _material;
    private MeshInstance3D? _cirrusMeshInstance;
    private ShaderMaterial? _cirrusMaterial;
    private MeshInstance3D? _valleyMeshInstance;
    private ShaderMaterial? _valleyMaterial;
    private GeologicalStratigraphyGenerator? _stratigraphy;
    private float _seaLevelY = 56.0f;
    private Image? _valleyTerrainImage;
    private ImageTexture? _valleyTerrainTexture;
    private readonly byte[] _valleyTerrainBytes = new byte[ValleyTerrainMapSize * ValleyTerrainMapSize * 2];
    private float _lastValleySampleX = float.NaN;
    private float _lastValleySampleZ = float.NaN;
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

        Shader valleyShader = new Shader
        {
            Code = ValleyHuggingCloudShaderCode
        };
        _valleyMaterial = new ShaderMaterial
        {
            Shader = valleyShader
        };
        _valleyMaterial.SetShaderParameter(ValleyAltitudeName, DefaultValleyCloudAltitudeM);
        _valleyMaterial.SetShaderParameter(ValleyThicknessName, DefaultValleyCloudThicknessM);
        _valleyMaterial.SetShaderParameter(ValleyDensityName, 0.72f);
        _valleyMaterial.SetShaderParameter(CloudCoverageName, FairWeatherCoverage);
        _valleyMaterial.SetShaderParameter(WindOffsetName, Vector3.Zero);
        _valleyMaterial.SetShaderParameter(SunEnergyName, 1.0f);
        _valleyMaterial.SetShaderParameter(ValleyHasMapName, 0.0f);
        _valleyMaterial.SetShaderParameter(ValleyMapSpanName, ValleyTerrainMapSpanM);

        _valleyMeshInstance = new MeshInstance3D
        {
            Name = "ValleyHuggingCloudVolume",
            Mesh = BuildClockwiseInwardBoxMesh(ValleyBoxHalfSizeM),
            MaterialOverride = _valleyMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 8192.0f
        };
        AddChild(_valleyMeshInstance);
    }

    /// <summary>
    /// Optional terrain stratigraphy hook so the low valley-hugging cloud layer tracks the seed's
    /// real winding valleys and lets tall mountains poke cleanly above the mist deck.
    /// </summary>
    public void SetTerrainSampler(GeologicalStratigraphyGenerator? stratigraphy, float seaLevelY)
    {
        _stratigraphy = stratigraphy;
        _seaLevelY = seaLevelY;
        _lastValleySampleX = float.NaN;
        if (_valleyMaterial != null)
        {
            _valleyMaterial.SetShaderParameter(ValleyAltitudeName, seaLevelY + 4.0f);
        }
    }

    /// <summary>
    /// Builds a strictly Godot CW-wound inward-facing bounding box ArrayMesh (zero BoxMesh) with cull_back
    /// so any camera inside the box renders every ray direction cleanly.
    /// </summary>
    private static ArrayMesh BuildClockwiseInwardBoxMesh(float half)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Vector3 p000 = new(-half, -half, -half);
        Vector3 p100 = new(half, -half, -half);
        Vector3 p110 = new(half, half, -half);
        Vector3 p010 = new(-half, half, -half);
        Vector3 p001 = new(-half, -half, half);
        Vector3 p101 = new(half, -half, half);
        Vector3 p111 = new(half, half, half);
        Vector3 p011 = new(-half, half, half);

        void EmitInwardQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inwardN)
        {
            st.SetNormal(inwardN);
            // Godot CW front-face: (b - a) x (c - a) points OPPOSITE inwardN
            if ((b - a).Cross(c - a).Dot(inwardN) > 0.0f)
            {
                st.AddVertex(a); st.AddVertex(c); st.AddVertex(b);
                st.AddVertex(a); st.AddVertex(d); st.AddVertex(c);
            }
            else
            {
                st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
                st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
            }
        }

        EmitInwardQuad(p010, p110, p111, p011, Vector3.Down);
        EmitInwardQuad(p000, p001, p101, p100, Vector3.Up);
        EmitInwardQuad(p000, p100, p110, p010, Vector3.Back);
        EmitInwardQuad(p101, p001, p011, p111, Vector3.Forward);
        EmitInwardQuad(p001, p000, p010, p011, Vector3.Right);
        EmitInwardQuad(p100, p101, p111, p110, Vector3.Left);

        return st.Commit();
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

        if (_valleyMeshInstance != null && _valleyMaterial != null)
        {
            _valleyMeshInstance.GlobalPosition = cameraPosition;
            UpdateValleyTerrainMapIfMoved(cameraPosition);
            float valleyDensity = Mathf.Lerp(0.56f, 1.05f, density01);
            _valleyMaterial.SetShaderParameter(ValleyDensityName, valleyDensity);
            _valleyMaterial.SetShaderParameter(CloudCoverageName, mappedCoverage);
            _valleyMaterial.SetShaderParameter(WindOffsetName, _windOffset);
            _valleyMaterial.SetShaderParameter(SunDirectionName, alignedSunDir);
            _valleyMaterial.SetShaderParameter(SunColorName, sunColor);
            _valleyMaterial.SetShaderParameter(SunEnergyName, clampedSunEnergy);
            _valleyMaterial.SetShaderParameter(AmbientColorName, ambientSkyColor);
            _valleyMaterial.SetShaderParameter(CloudBaseColorName, cloudBaseTint);
            _valleyMaterial.SetShaderParameter(CloudShadowColorName, cloudShadowTint);
        }
    }

    private void UpdateValleyTerrainMapIfMoved(Vector3 cameraPosition)
    {
        if (_stratigraphy == null || _valleyMaterial == null) return;
        float snapX = MathF.Floor(cameraPosition.X / ValleyTerrainResampleStepM) * ValleyTerrainResampleStepM;
        float snapZ = MathF.Floor(cameraPosition.Z / ValleyTerrainResampleStepM) * ValleyTerrainResampleStepM;
        if (!float.IsNaN(_lastValleySampleX) &&
            MathF.Abs(snapX - _lastValleySampleX) < ValleyTerrainResampleStepM &&
            MathF.Abs(snapZ - _lastValleySampleZ) < ValleyTerrainResampleStepM)
        {
            return;
        }
        _lastValleySampleX = snapX;
        _lastValleySampleZ = snapZ;

        ulong seed = _stratigraphy.WorldSeed;
        float cellStep = ValleyTerrainMapSpanM / ValleyTerrainMapSize;
        float halfSpan = ValleyTerrainMapSpanM * 0.5f;
        for (int z = 0; z < ValleyTerrainMapSize; z++)
        {
            float wz = snapZ - halfSpan + (z + 0.5f) * cellStep;
            for (int x = 0; x < ValleyTerrainMapSize; x++)
            {
                float wx = snapX - halfSpan + (x + 0.5f) * cellStep;
                float elev = _stratigraphy.GetContinuousSurfaceElevation(wx, wz);
                float elevNorm = Math.Clamp((elev - _seaLevelY) / 96.0f, 0.0f, 1.0f);
                float valleyFactor = ContinuousBiomeBlender.SampleWatershedValleyFactor(seed, wx, wz);
                int idx = ((z * ValleyTerrainMapSize) + x) * 2;
                _valleyTerrainBytes[idx] = (byte)Math.Clamp((int)(elevNorm * 255.0f), 0, 255);
                _valleyTerrainBytes[idx + 1] = (byte)Math.Clamp((int)(valleyFactor * 255.0f), 0, 255);
            }
        }

        if (_valleyTerrainImage == null)
        {
            _valleyTerrainImage = Image.CreateFromData(ValleyTerrainMapSize, ValleyTerrainMapSize, false, Image.Format.Rg8, _valleyTerrainBytes);
            _valleyTerrainTexture = ImageTexture.CreateFromImage(_valleyTerrainImage);
            _valleyMaterial.SetShaderParameter(ValleyTerrainMapName, _valleyTerrainTexture);
        }
        else
        {
            _valleyTerrainImage.SetData(ValleyTerrainMapSize, ValleyTerrainMapSize, false, Image.Format.Rg8, _valleyTerrainBytes);
            _valleyTerrainTexture?.Update(_valleyTerrainImage);
        }
        _valleyMaterial.SetShaderParameter(ValleyMapOriginName, new Vector3(snapX, _seaLevelY, snapZ));
        _valleyMaterial.SetShaderParameter(ValleyHasMapName, 1.0f);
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

            float sceneDepth = texture(depth_texture, SCREEN_UV).r;
            vec4 sceneView = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, sceneDepth, 1.0);
            vec3 sceneWorld = (INV_VIEW_MATRIX * vec4(sceneView.xyz / sceneView.w, 1.0)).xyz;
            float sceneDist = length(sceneWorld - rayOrigin);
            if (tNear >= sceneDist) {
                discard;
            }
            tFar = min(tFar, sceneDist);
            if (tNear >= tFar) {
                discard;
            }

            float marchLength = min(tFar - tNear, max(210.0, u_cloud_thickness * 4.6));
            const int numSteps = 22;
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
                    float shadowD1 = sampleCloudDensity(currentPos + lightAlignDir * (u_cloud_thickness * 0.18), dummyH, true);
                    float shadowD2 = sampleCloudDensity(currentPos + lightAlignDir * (u_cloud_thickness * 0.55), dummyH, false);
                    float tau = (shadowD1 * 0.58 + shadowD2 * 0.42) * 3.6;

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

    // Low valley-hugging cloud shader: clouds flow through winding valleys while tall mountains poke above
    // via scene depth reconstruction + optional watershed terrain map. Uses cull_back against CW inward box.
    private const string ValleyHuggingCloudShaderCode = """
        shader_type spatial;
        render_mode blend_mix, depth_draw_never, depth_test_disabled, cull_back, unshaded;

        uniform float u_valley_cloud_altitude : hint_range(20.0, 140.0) = 60.0;
        uniform float u_valley_cloud_thickness : hint_range(6.0, 48.0) = 24.0;
        uniform float u_valley_cloud_density : hint_range(0.0, 3.0) = 0.72;
        uniform float u_cloud_coverage : hint_range(0.0, 1.0) = 0.35;
        uniform vec3 u_wind_offset = vec3(0.0);
        uniform vec3 u_sun_direction = vec3(0.45, 0.75, 0.48);
        uniform vec4 u_sun_color : source_color = vec4(1.0, 0.95, 0.86, 1.0);
        uniform float u_sun_energy : hint_range(0.0, 3.0) = 1.0;
        uniform vec4 u_ambient_color : source_color = vec4(0.38, 0.50, 0.68, 1.0);
        uniform vec4 u_cloud_base_color : source_color = vec4(0.95, 0.96, 0.98, 1.0);
        uniform vec4 u_cloud_shadow_color : source_color = vec4(0.42, 0.50, 0.62, 1.0);
        uniform float u_valley_has_terrain_map = 0.0;
        uniform vec3 u_valley_map_origin = vec3(0.0, 56.0, 0.0);
        uniform float u_valley_map_span = 2048.0;
        uniform sampler2D u_valley_terrain_map : filter_linear, repeat_disable;
        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

        varying vec3 v_world_position;
        varying vec3 v_camera_position;

        float v_hash2D(vec2 p) {
            vec3 p3 = fract(vec3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return fract((p3.x + p3.y) * p3.z);
        }

        float v_noise2D(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(v_hash2D(i), v_hash2D(i + vec2(1.0, 0.0)), u.x),
                       mix(v_hash2D(i + vec2(0.0, 1.0)), v_hash2D(i + vec2(1.0, 1.0)), u.x), u.y);
        }

        float v_fbm2(vec2 p) {
            float v = v_noise2D(p) * 0.52;
            v += v_noise2D(p * 2.09 + vec2(4.1, 7.3)) * 0.28;
            v += v_noise2D(p * 4.21 + vec2(9.2, 1.7)) * 0.20;
            return v;
        }

        float sampleValleyCloud(vec3 p, out float hFrac) {
            float vBottom = u_valley_cloud_altitude;
            float vTop = u_valley_cloud_altitude + u_valley_cloud_thickness;
            hFrac = clamp((p.y - vBottom) / max(1.0, u_valley_cloud_thickness), 0.0, 1.0);
            if (p.y < vBottom || p.y > vTop) return 0.0;

            vec2 advXZ = p.xz + u_wind_offset.xz * 0.28;
            vec2 q = advXZ * 0.0042;
            vec2 warp = vec2(v_noise2D(q * 0.75 + vec2(3.1, 8.7)), v_noise2D(q * 0.75 + vec2(9.4, 2.3))) - 0.5;
            float winding = 1.0 - abs(v_fbm2(q + warp * 1.45) * 2.0 - 1.0);
            float valleyMask = smoothstep(0.42, 0.84, winding);

            if (u_valley_has_terrain_map > 0.5) {
                vec2 mapUV = (p.xz - u_valley_map_origin.xz) / max(1.0, u_valley_map_span) + 0.5;
                if (all(greaterThanEqual(mapUV, vec2(0.01))) && all(lessThanEqual(mapUV, vec2(0.99)))) {
                    vec2 tSample = texture(u_valley_terrain_map, mapUV).rg;
                    float terrainElevY = u_valley_map_origin.y + tSample.r * 96.0;
                    float watershedVal = tSample.g;
                    float belowPeak = 1.0 - smoothstep(p.y - 4.0, p.y + 6.0, terrainElevY);
                    valleyMask = mix(valleyMask, clamp(watershedVal * 0.75 + winding * 0.45, 0.0, 1.0), 0.70) * belowPeak;
                }
            }

            if (valleyMask <= 0.02) return 0.0;
            float vertProfile = smoothstep(0.0, 0.14, hFrac) * smoothstep(1.0, 0.34, hFrac);
            float billow = v_fbm2(advXZ * 0.032 + vec2(p.y * 0.09, -p.y * 0.07));
            return clamp(valleyMask * vertProfile * smoothstep(0.24, 0.72, billow) * u_valley_cloud_density, 0.0, 1.0);
        }

        void vertex() {
            v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            v_camera_position = CAMERA_POSITION_WORLD;
        }

        void fragment() {
            vec3 rayOrigin = v_camera_position;
            vec3 rayDir = normalize(v_world_position - rayOrigin);

            float vBottom = u_valley_cloud_altitude;
            float vTop = u_valley_cloud_altitude + u_valley_cloud_thickness;
            float tNear = 0.0;
            float tFar = 980.0;
            if (abs(rayDir.y) > 0.002) {
                float tb = (vBottom - rayOrigin.y) / rayDir.y;
                float tt = (vTop - rayOrigin.y) / rayDir.y;
                tNear = max(0.0, min(tb, tt));
                tFar = min(tFar, max(tb, tt));
            } else if (rayOrigin.y < vBottom || rayOrigin.y > vTop) {
                discard;
            }
            if (tNear >= tFar || tFar <= 0.5) {
                discard;
            }

            float sceneDepth = texture(depth_texture, SCREEN_UV).r;
            vec4 sceneView = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, sceneDepth, 1.0);
            vec3 sceneWorld = (INV_VIEW_MATRIX * vec4(sceneView.xyz / sceneView.w, 1.0)).xyz;
            float sceneDist = length(sceneWorld - rayOrigin);
            if (tNear >= sceneDist) {
                discard;
            }
            tFar = min(tFar, sceneDist);
            if (tNear >= tFar || tFar <= 0.5) {
                discard;
            }

            float marchLen = min(tFar - tNear, 280.0);
            const int numSteps = 12;
            float stepSize = marchLen / float(numSteps);
            float jitter = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
            vec3 curPos = rayOrigin + rayDir * (tNear + stepSize * jitter);

            vec3 sunDir = normalize(u_sun_direction);
            float cosTheta = dot(rayDir, sunDir);
            float sunScatter = pow(max(0.0, cosTheta), 5.0) * smoothstep(-0.1, 0.25, sunDir.y);

            vec3 accumCol = vec3(0.0);
            float accumA = 0.0;
            for (int i = 0; i < numSteps; i++) {
                float hFrac = 0.0;
                float d = sampleValleyCloud(curPos, hFrac);
                if (d > 0.01) {
                    float stepDist = tNear + stepSize * (float(i) + 0.5);
                    float mountainSoft = smoothstep(0.0, 6.5, sceneDist - stepDist);
                    float distFade = (1.0 - smoothstep(460.0, 960.0, length(curPos.xz - rayOrigin.xz))) * smoothstep(2.0, 9.0, stepDist);
                    float stepA = (1.0 - exp(-d * stepSize * 0.062)) * mountainSoft * distFade;
                    vec3 stepC = mix(mix(u_cloud_shadow_color.rgb, u_ambient_color.rgb, 0.45), mix(u_cloud_base_color.rgb, u_sun_color.rgb, 0.18), 0.35 + 0.65 * hFrac);
                    stepC += u_sun_color.rgb * sunScatter * 0.28 * clamp(u_sun_energy, 0.2, 1.5);
                    accumCol += (1.0 - accumA) * stepC * stepA;
                    accumA += (1.0 - accumA) * stepA;
                    if (accumA > 0.90) break;
                }
                curPos += rayDir * stepSize;
            }

            if (accumA < 0.008) {
                discard;
            }
            ALBEDO = clamp(accumCol / max(accumA, 0.001), vec3(0.10), vec3(1.06));
            ALPHA = clamp(accumA, 0.0, 0.82);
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
    private static readonly StringName ValleyAltitudeName = "u_valley_cloud_altitude";
    private static readonly StringName ValleyThicknessName = "u_valley_cloud_thickness";
    private static readonly StringName ValleyDensityName = "u_valley_cloud_density";
    private static readonly StringName ValleyHasMapName = "u_valley_has_terrain_map";
    private static readonly StringName ValleyMapOriginName = "u_valley_map_origin";
    private static readonly StringName ValleyMapSpanName = "u_valley_map_span";
    private static readonly StringName ValleyTerrainMapName = "u_valley_terrain_map";
}
