using System;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Far-LOD continuous terrain skirt. Fills the gap between the streamed voxel radius and the horizon
/// with a coarse heightfield sampled from <see cref="GeologicalStratigraphyGenerator.GetSurfaceElevation"/>
/// (Law V: every height derives from the world seed). Rebuilt only when the snapped centre changes.
/// The first build runs on the main thread; later rebuilds sample the terrain on a thread-pool task (6561 columns
/// took up to 172 ms, a stall every 32 m of travel) and the main thread only creates the mesh from the result.
/// </summary>
public partial class HorizonTerrainSkirtRenderer : Node3D
{
    private const int GridHalfCells = 40;          // 80x80 cells
    private const int CellSizeMeters = 16;         // one chunk per cell
    private const int SnapMeters = 32;             // recentre granularity (no shimmer)
    private const float SinkMeters = 1.0f;         // sit slightly below voxel surface to avoid z-fighting

    private GeologicalStratigraphyGenerator? _strat;
    private MeshInstance3D? _meshInstance;
    private ShaderMaterial? _material;
    private int _innerCells;
    private int _snapX = int.MinValue;
    private int _snapZ = int.MinValue;
    private int _waterLevel = 56;

    private AlpineClimateSettings _climate = AlpineClimateSettings.Default;
    private SurfaceLookSettings _look = SurfaceLookSettings.Default;
    private Color _hazeSkyColor = new(0.58f, 0.73f, 0.92f); // default ProceduralSkyMaterial horizon of SetupEnvironment
    private Color _skyTopColor = new(0.20f, 0.42f, 0.80f);
    private Task<SkirtArrays?>? _pendingBuild; // the background rebuild in flight, if any

    /// <summary>The vertex data of one skirt build. Built off the main thread; the mesh is created on the main thread.</summary>
    private sealed record SkirtArrays(Vector3[] Vertices, Color[] Colors, Vector3[] Normals, Vector2[] Uvs);

    public int RebuildCount { get; private set; }

    /// <summary>Core surface climate thresholds for snow (same values as the voxel terrain material).</summary>
    public void SetSurfaceClimate(in AlpineClimateSettings settings)
    {
        _climate = settings;
        if (_material != null) SurfaceClimateShaderUniforms.ApplyClimate(_material, in settings);
        _snapX = int.MinValue; // the frost index is baked into the vertex colours: rebuild
    }

    /// <summary>Regional grass dryness and the cloud deck state for cloud shadows (each frame).</summary>
    /// <summary>Rock look sliders (680 - 684), sky horizon haze, and sky colours for far-LOD water Fresnel reflection.</summary>
    public void SetSurfaceLook(in SurfaceLookSettings look, Color skyHorizon, Color? skyTop = null)
    {
        _look = look;
        _hazeSkyColor = skyHorizon;
        if (skyTop.HasValue) _skyTopColor = skyTop.Value;
        if (_material == null) return;
        SurfaceClimateShaderUniforms.ApplyTerrainLook(_material, in look);
        _material.SetShaderParameter("u_haze_sky_color", skyHorizon);
        _material.SetShaderParameter("u_sky_horizon_color", skyHorizon);
        _material.SetShaderParameter("u_sky_top_color", _skyTopColor);
        _material.SetShaderParameter("u_sky_reflection_strength", look.WaterSkyReflection);
    }

    public void SetSurfaceAtmosphere(float steppeAridity01, Vector3 cloudWindOffset, float cloudCoverage, float cloudAltitude, float cloudThickness, Vector3 sunDirection)
    {
        if (_material != null) SurfaceClimateShaderUniforms.ApplyAtmosphere(_material, steppeAridity01, cloudWindOffset, cloudCoverage, cloudAltitude, cloudThickness, sunDirection);
    }

    public void SetOceanWaveUniforms(float simTimeSeconds, Vector2 windDir, float swellAmp, float steepness, float rogueAmp, float stormWetness01 = 0f)
    {
        if (_material == null) return;
        _material.SetShaderParameter("u_sim_time", simTimeSeconds);
        _material.SetShaderParameter("u_wind_dir", windDir);
        _material.SetShaderParameter("u_ocean_swell_amp", swellAmp);
        _material.SetShaderParameter("u_ocean_steepness", steepness);
        _material.SetShaderParameter("u_ocean_rogue_amp", rogueAmp);
        _material.SetShaderParameter("u_storm_wetness", Math.Clamp(stormWetness01, 0f, 1f));
    }

    public void Configure(GeologicalStratigraphyGenerator strat, int renderDistanceChunks, int seaLevelY)
    {
        _strat = strat;
        _innerCells = Math.Max(1, renderDistanceChunks - 2); // Overlap outer chunk ring to eliminate edge voids
        _waterLevel = seaLevelY;
        if (_material != null)
        {
            _material.SetShaderParameter("sea_level_y", (float)seaLevelY);
        }
    }

    public override void _Ready()
    {
        Name = "HorizonTerrainSkirtRenderer";
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/horizon_terrain_skirt.gdshader") };
        _material.SetShaderParameter("sea_level_y", (float)_waterLevel);
        SurfaceClimateShaderUniforms.ApplyClimate(_material, in _climate);
        SetSurfaceLook(in _look, _hazeSkyColor);
        _meshInstance = new MeshInstance3D
        {
            Name = "SkirtMesh",
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 4096.0f
        };
        AddChild(_meshInstance);
    }

    /// <summary>Call every frame with the camera world position; rebuilds only on snapped-centre change.</summary>
    public void UpdateCenter(Vector3 cameraPos)
    {
        if (_strat == null || _meshInstance == null)
        {
            return;
        }

        if (_pendingBuild != null)
        {
            if (!_pendingBuild.IsCompleted) return; // one build at a time; a newer centre is picked up after it
            ApplyArrays(_pendingBuild.Result); // Result rethrows a build exception here, on the main thread
            _pendingBuild = null;
        }

        int sx = (int)MathF.Floor(cameraPos.X / SnapMeters) * SnapMeters;
        int sz = (int)MathF.Floor(cameraPos.Z / SnapMeters) * SnapMeters;
        if (sx == _snapX && sz == _snapZ)
        {
            return;
        }

        bool firstBuild = _meshInstance.Mesh == null;
        _snapX = sx;
        _snapZ = sz;
        var strat = _strat;
        int waterLevel = _waterLevel;
        int innerCells = _innerCells;
        var climate = _climate;
        if (firstBuild)
        {
            ApplyArrays(BuildArrays(strat, sx, sz, waterLevel, innerCells, in climate)); // the horizon is there in the first frame
            return;
        }
        _pendingBuild = Task.Run(() => BuildArrays(strat, sx, sz, waterLevel, innerCells, in climate));
    }

    private void ApplyArrays(SkirtArrays? built)
    {
        if (built == null)
        {
            return;
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = built.Vertices;
        arrays[(int)Mesh.ArrayType.Color] = built.Colors;
        arrays[(int)Mesh.ArrayType.Normal] = built.Normals;
        arrays[(int)Mesh.ArrayType.TexUV] = built.Uvs;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        _meshInstance!.Mesh = mesh;
        RebuildCount++;
    }

    /// <summary>Any thread: samples the terrain around the centre and builds the skirt vertex data. Reads no field.</summary>
    private static SkirtArrays? BuildArrays(GeologicalStratigraphyGenerator strat, int centerX, int centerZ, int waterLevel, int innerCells, in AlpineClimateSettings climate)
    {
        int n = GridHalfCells * 2 + 1;
        var heights = new float[n * n];
        var trueHeights = new float[n * n];
        var smoothNormals = new Vector3[n * n];
        var vertexColors = new Color[n * n];
        var turfWeights = new float[n * n];
        ulong seed = strat.WorldSeed;

        for (int iz = 0; iz < n; iz++)
        {
            for (int ix = 0; ix < n; ix++)
            {
                int wx = centerX + (ix - GridHalfCells) * CellSizeMeters;
                int wz = centerZ + (iz - GridHalfCells) * CellSizeMeters;
                float h = strat.GetContinuousSurfaceElevation(wx, wz);
                trueHeights[iz * n + ix] = h;
                // Keep water flush just below near-chunk water (SeaLevelY) without sinking dry hollows below sea_level_y.
                heights[iz * n + ix] = h < waterLevel ? (waterLevel - 0.04f) : (h - SinkMeters);
            }
        }

        // Compute smooth per-vertex central-difference normals & PBR terrain colors (eliminates low-poly faceting)
        for (int iz = 0; iz < n; iz++)
        {
            int zPrev = Math.Max(0, iz - 1);
            int zNext = Math.Min(n - 1, iz + 1);
            for (int ix = 0; ix < n; ix++)
            {
                int xPrev = Math.Max(0, ix - 1);
                int xNext = Math.Min(n - 1, ix + 1);
                float hL = heights[iz * n + xPrev];
                float hR = heights[iz * n + xNext];
                float hD = heights[zPrev * n + ix];
                float hU = heights[zNext * n + ix];

                var norm = new Vector3(hL - hR, 2.0f * CellSizeMeters, hD - hU).Normalized();
                smoothNormals[iz * n + ix] = norm;

                int wx = centerX + (ix - GridHalfCells) * CellSizeMeters;
                int wz = centerZ + (iz - GridHalfCells) * CellSizeMeters;
                float worldY = trueHeights[iz * n + ix];
                float slope = 1.0f - Math.Clamp(norm.Y, 0.0f, 1.0f);
                // Core-authoritative ground class: bedrock shows where the soil layer is stripped (cliffs, outcrops, peaks).
                int surfaceY = strat.GetSurfaceElevation(wx, wz);
                int soilThickness = strat.GetSoilThickness(wx, wz, surfaceY);
                bool bedrock = soilThickness <= 0;
                // The rock colour is the Core palette colour of the bedrock material under the soil (same rule as near rock).
                MaterialId rockMaterial = strat.SampleVoxel(wx, surfaceY - Math.Max(soilThickness, 0) - 1, wz).EffectiveMaterial;
                System.Numerics.Vector3 rockRgb = VoxelColorPalette.GetBaseColor(rockMaterial);
                Color ground = ColorForTerrain(worldY, slope, new Color(rockRgb.X, rockRgb.Y, rockRgb.Z), waterLevel);
                // Core frost index (air temperature from climate and altitude) in the alpha channel: the shader
                // derives cured alpine grass and slope-coupled snow from it. No fixed snow altitude.
                float tempK = AlpineSurfaceClimate.SurfaceTemperatureK(seed, wx, worldY, wz, waterLevel, in climate);
                ground.A = worldY < waterLevel ? 0.0f : AlpineSurfaceClimate.FrostIndex01(tempK, in climate);
                vertexColors[iz * n + ix] = ground;
                turfWeights[iz * n + ix] = bedrock ? 0.0f : 1.0f;
            }
        }

        var verts = new System.Collections.Generic.List<Vector3>(n * n * 4);
        var colors = new System.Collections.Generic.List<Color>(n * n * 4);
        var normals = new System.Collections.Generic.List<Vector3>(n * n * 4);
        var uvs = new System.Collections.Generic.List<Vector2>(n * n * 4);

        for (int iz = 0; iz < n - 1; iz++)
        {
            for (int ix = 0; ix < n - 1; ix++)
            {
                int dx = Math.Abs(ix - GridHalfCells);
                int dz = Math.Abs(iz - GridHalfCells);
                if (Math.Max(dx, dz) < innerCells)
                {
                    continue; // covered by real voxel chunks
                }

                float x0 = centerX + (ix - GridHalfCells) * CellSizeMeters;
                float z0 = centerZ + (iz - GridHalfCells) * CellSizeMeters;
                float x1 = x0 + CellSizeMeters;
                float z1 = z0 + CellSizeMeters;

                int i00 = iz * n + ix;
                int i10 = iz * n + ix + 1;
                int i01 = (iz + 1) * n + ix;
                int i11 = (iz + 1) * n + ix + 1;

                var a = new Vector3(x0, heights[i00] - (trueHeights[i00] < waterLevel ? 0f : OverlapRingSink(ix, iz, innerCells)), z0);
                var b = new Vector3(x1, heights[i10] - (trueHeights[i10] < waterLevel ? 0f : OverlapRingSink(ix + 1, iz, innerCells)), z0);
                var c = new Vector3(x0, heights[i01] - (trueHeights[i01] < waterLevel ? 0f : OverlapRingSink(ix, iz + 1, innerCells)), z1);
                var d = new Vector3(x1, heights[i11] - (trueHeights[i11] < waterLevel ? 0f : OverlapRingSink(ix + 1, iz + 1, innerCells)), z1);

                AddSmoothTri(verts, colors, normals, a, b, c, smoothNormals[i00], smoothNormals[i10], smoothNormals[i01], vertexColors[i00], vertexColors[i10], vertexColors[i01]);
                uvs.Add(new Vector2(turfWeights[i00], trueHeights[i00])); uvs.Add(new Vector2(turfWeights[i10], trueHeights[i10])); uvs.Add(new Vector2(turfWeights[i01], trueHeights[i01]));
                AddSmoothTri(verts, colors, normals, b, d, c, smoothNormals[i10], smoothNormals[i11], smoothNormals[i01], vertexColors[i10], vertexColors[i11], vertexColors[i01]);
                uvs.Add(new Vector2(turfWeights[i10], trueHeights[i10])); uvs.Add(new Vector2(turfWeights[i11], trueHeights[i11])); uvs.Add(new Vector2(turfWeights[i01], trueHeights[i01]));
            }
        }

        if (verts.Count == 0)
        {
            return null;
        }

        return new SkirtArrays(verts.ToArray(), colors.ToArray(), normals.ToArray(), uvs.ToArray());
    }

    private static void AddSmoothTri(
        System.Collections.Generic.List<Vector3> verts,
        System.Collections.Generic.List<Color> colors,
        System.Collections.Generic.List<Vector3> normals,
        Vector3 p0, Vector3 p1, Vector3 p2,
        Vector3 n0, Vector3 n1, Vector3 n2,
        Color c0, Color c1, Color c2)
    {
        verts.Add(p0); normals.Add(n0); colors.Add(c0);
        verts.Add(p1); normals.Add(n1); colors.Add(c1);
        verts.Add(p2); normals.Add(n2); colors.Add(c2);
    }

    /// <summary>
    /// Extra sink of the vertices in the ring that overlaps the voxel chunks. A 16 m cell cannot follow a gorge, an arch
    /// or a lake bowl: there the coarse surface stood above the real terrain and showed as flat triangles. One cell of
    /// sink hides it under the voxel terrain; where a chunk is not loaded yet, the lower skirt still fills the gap.
    /// </summary>
    private static float OverlapRingSink(int ix, int iz, int innerCells)
    {
        int ring = Math.Max(Math.Abs(ix - GridHalfCells), Math.Abs(iz - GridHalfCells));
        return ring <= innerCells + 1 ? CellSizeMeters : 0.0f;
    }

    private static Color ColorForTerrain(float y, float slope, Color rockMaterial, int waterLevel)
    {
        if (y < waterLevel)
        {
            return new Color(0.04f, 0.22f, 0.36f);          // lake and ocean water (matches voxel_fluid water_deep_color)
        }
        if (y <= waterLevel + 2.6f && slope < 0.25f)
        {
            return new Color(0.66f, 0.62f, 0.50f);          // coastal sandy shore matching SoilSand
        }
        // Land: the bedrock material colour. The shader draws grass from the turf weight and rock from this colour.
        return rockMaterial;
    }
}
