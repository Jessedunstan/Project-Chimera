using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structures;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Far-LOD continuous terrain skirt and mega-monument silhouette renderer. Fills the gap between the streamed voxel
/// radius and the 3,840 m horizon with two concentric heightfield rings (16 m inner ring to 640 m; 64 m outer ring
/// to 3,840 m matching Camera3D.Far = 4,000 m, with a 1-cell overlap so there are zero seams) sampled from
/// <see cref="GeologicalStratigraphyGenerator.GetSurfaceElevation"/> (Law V: every height derives from the world seed),
/// plus Far-LOD silhouettes for Erdtrees and Necromancer Spires beyond the active voxel perimeter.
/// </summary>
public partial class HorizonTerrainSkirtRenderer : Node3D
{
    private const int GridHalfCells = 40;              // 80x80 cells (16 m -> 640 m radius)
    private const int CellSizeMeters = 16;             // one chunk per cell
    private const int OuterGridHalfCells = 60;         // 120x120 cells (64 m -> 3,840 m radius)
    private const int OuterCellSizeMeters = 64;        // four chunks per cell
    private const int SnapMeters = 32;                 // recentre granularity (no shimmer)
    private const float SinkMeters = 1.0f;             // sit slightly below voxel surface to avoid z-fighting
    private const float OuterSinkMeters = 1.5f;        // sit 0.5 m below inner skirt at 640 m boundary
    private const float InnerWaterSinkMeters = 0.04f;
    private const float OuterWaterSinkMeters = 0.12f;

    private GeologicalStratigraphyGenerator? _strat;
    private ulong _monumentStratSeed;
    private MeshInstance3D? _meshInstance;
    private MeshInstance3D? _outerMeshInstance;
    private ArrayMesh? _innerArrayMesh;
    private ArrayMesh? _outerArrayMesh;
    private readonly global::Godot.Collections.Array _innerGodotArrays = new();
    private readonly global::Godot.Collections.Array _outerGodotArrays = new();
    private StandardMaterial3D? _erdtreeLodMaterial;
    private ShaderMaterial? _material;
    private NecromancerSpireRecord[] _farSpires = Array.Empty<NecromancerSpireRecord>();
    private int _innerCells;
    private int _snapX = int.MinValue;
    private int _snapZ = int.MinValue;
    private int _erdtreeSnapX = int.MinValue;
    private int _erdtreeSnapZ = int.MinValue;
    private int _waterLevel = 56;

    private AlpineClimateSettings _climate = AlpineClimateSettings.Default;
    private SurfaceLookSettings _look = SurfaceLookSettings.Default;
    private Color _hazeSkyColor = new(0.58f, 0.73f, 0.92f); // default ProceduralSkyMaterial horizon of SetupEnvironment
    private Color _skyTopColor = new(0.20f, 0.42f, 0.80f);
    private Task<SkirtArrays?>? _pendingBuild; // the background rebuild in flight, if any
    private readonly ConcurrentBag<SkirtBuildScratch> _skirtScratchPool = new();

    private readonly record struct MonumentKey(bool IsSpire, int X, int Z);
    private readonly record struct MonumentBuildRequest(MonumentKey Key, bool IsSpire, ErdtreeLandmarkDescriptor Erdtree, NecromancerSpireRecord Spire);
    private readonly record struct MonumentBuildResult(MonumentKey Key, Vector3[] Vertices, Color[] Colors, Vector3[] Normals);
    private readonly record struct MonumentBatchOutput(int Generation, List<MonumentBuildResult> Built);

    private readonly Dictionary<MonumentKey, MeshInstance3D> _cachedMonuments = new(32);
    private readonly List<MonumentBuildRequest> _monumentBuildQueue = new(16);
    private Task<MonumentBatchOutput>? _pendingMonumentBuild;
    private int _monumentGeneration;

    private sealed class RingScratch
    {
        public float[] Heights = Array.Empty<float>();
        public float[] TrueHeights = Array.Empty<float>();
        public Vector3[] SmoothNormals = Array.Empty<Vector3>();
        public Color[] VertexColors = Array.Empty<Color>();
        public float[] TurfWeights = Array.Empty<float>();
        public Vector3[] OutputVertices = Array.Empty<Vector3>();
        public Color[] OutputColors = Array.Empty<Color>();
        public Vector3[] OutputNormals = Array.Empty<Vector3>();
        public Vector2[] OutputUvs = Array.Empty<Vector2>();

        public void EnsureGridCapacity(int cellCount)
        {
            if (Heights.Length < cellCount)
            {
                Heights = new float[cellCount];
                TrueHeights = new float[cellCount];
                SmoothNormals = new Vector3[cellCount];
                VertexColors = new Color[cellCount];
                TurfWeights = new float[cellCount];
            }
        }

        public void EnsureOutputCapacity(int exactVertCount)
        {
            if (OutputVertices.Length != exactVertCount)
            {
                OutputVertices = new Vector3[exactVertCount];
                OutputColors = new Color[exactVertCount];
                OutputNormals = new Vector3[exactVertCount];
                OutputUvs = new Vector2[exactVertCount];
            }
        }
    }

    private sealed class SkirtBuildScratch
    {
        public readonly RingScratch Inner = new();
        public readonly RingScratch Outer = new();
    }

    /// <summary>The vertex data of one concentric skirt ring. Built off the main thread; the mesh is created on the main thread.</summary>
    private sealed record RingArrays(Vector3[] Vertices, Color[] Colors, Vector3[] Normals, Vector2[] Uvs);

    /// <summary>Combined vertex data of both concentric skirt rings (inner 640 m + outer 3,840 m).</summary>
    private sealed record SkirtArrays(RingArrays? Inner, RingArrays? Outer, SkirtBuildScratch Scratch);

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

    public void SetSunColor(Color sunColor)
    {
        _material?.SetShaderParameter("u_sun_color", sunColor);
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

    public void Configure(
        GeologicalStratigraphyGenerator strat,
        int renderDistanceChunks,
        int seaLevelY,
        ReadOnlySpan<NecromancerSpireRecord> spires = default)
    {
        if (_strat != null && _monumentStratSeed != strat.WorldSeed)
        {
            ClearCachedMonuments();
        }
        _strat = strat;
        _monumentStratSeed = strat.WorldSeed;
        _innerCells = Math.Max(1, renderDistanceChunks - 2); // Overlap outer chunk ring to eliminate edge voids
        _waterLevel = seaLevelY;
        if (!spires.IsEmpty)
        {
            SetFarMonuments(spires);
        }
        if (_material != null)
        {
            _material.SetShaderParameter("sea_level_y", (float)seaLevelY);
        }
    }

    /// <summary>Registers macro historical monuments (Necromancer Spires) for Far-LOD silhouette rendering.</summary>
    public void SetFarMonuments(ReadOnlySpan<NecromancerSpireRecord> spires)
    {
        _farSpires = spires.IsEmpty ? Array.Empty<NecromancerSpireRecord>() : spires.ToArray();
        ClearCachedMonuments();
        _erdtreeSnapX = int.MinValue;
        _erdtreeSnapZ = int.MinValue;
    }

    private void ClearCachedMonuments()
    {
        _monumentGeneration++;
        _pendingMonumentBuild = null;
        foreach (var kvp in _cachedMonuments)
        {
            if (IsInstanceValid(kvp.Value))
            {
                kvp.Value.QueueFree();
            }
        }
        _cachedMonuments.Clear();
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

        _outerMeshInstance = new MeshInstance3D
        {
            Name = "OuterSkirtMesh",
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 4096.0f
        };
        AddChild(_outerMeshInstance);

        _erdtreeLodMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            Roughness = 0.82f,
            EmissionEnabled = false,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel
        };
        _innerGodotArrays.Resize((int)Mesh.ArrayType.Max);
        _outerGodotArrays.Resize((int)Mesh.ArrayType.Max);
    }

    /// <summary>Call every frame with the camera world position; rebuilds only on snapped-centre change.</summary>
    public void UpdateCenter(Vector3 cameraPos)
    {
        if (_strat == null || _meshInstance == null)
        {
            return;
        }

        if (_pendingMonumentBuild != null && _pendingMonumentBuild.IsCompleted)
        {
            ApplyMonumentBuildResult(_pendingMonumentBuild.Result);
            _pendingMonumentBuild = null;
        }

        int sx = (int)MathF.Floor(cameraPos.X / SnapMeters) * SnapMeters;
        int sz = (int)MathF.Floor(cameraPos.Z / SnapMeters) * SnapMeters;
        bool firstBuild = _meshInstance.Mesh == null || (_outerMeshInstance != null && _outerMeshInstance.Mesh == null);
        if (sx != _erdtreeSnapX || sz != _erdtreeSnapZ)
        {
            _erdtreeSnapX = sx;
            _erdtreeSnapZ = sz;
            UpdateFarMonuments(_strat, sx, sz, _innerCells, _farSpires, syncFirstBuild: firstBuild);
        }

        bool largeJump = !firstBuild &&
            (Math.Abs(sx - _snapX) > (GridHalfCells * CellSizeMeters) ||
             Math.Abs(sz - _snapZ) > (GridHalfCells * CellSizeMeters));

        if (firstBuild || largeJump)
        {
            if (_pendingBuild != null)
            {
                var stale = _pendingBuild;
                _pendingBuild = null;
                _ = stale.ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully && t.Result != null)
                    {
                        ReturnSkirtScratch(t.Result.Scratch);
                    }
                });
            }
            _snapX = sx;
            _snapZ = sz;
            ApplyArrays(BuildArrays(_strat, sx, sz, _waterLevel, _innerCells, in _climate, RentSkirtScratch()));
            return;
        }

        if (_pendingBuild != null)
        {
            if (!_pendingBuild.IsCompleted) return; // one build at a time; a newer centre is picked up after it
            ApplyArrays(_pendingBuild.Result); // Result rethrows a build exception here, on the main thread
            _pendingBuild = null;
        }

        if (sx == _snapX && sz == _snapZ)
        {
            return;
        }

        _snapX = sx;
        _snapZ = sz;
        var strat = _strat;
        int waterLevel = _waterLevel;
        int innerCells = _innerCells;
        var climate = _climate;
        var scratch = RentSkirtScratch();
        _pendingBuild = Task.Run(() => BuildArrays(strat, sx, sz, waterLevel, innerCells, in climate, scratch));
    }

    private SkirtBuildScratch RentSkirtScratch()
        => _skirtScratchPool.TryTake(out SkirtBuildScratch? scratch) ? scratch : new SkirtBuildScratch();

    private void ReturnSkirtScratch(SkirtBuildScratch scratch)
    {
        if (_skirtScratchPool.Count < 3)
        {
            _skirtScratchPool.Add(scratch);
        }
    }

    private void UpdateFarMonuments(
        GeologicalStratigraphyGenerator strat,
        int snapX,
        int snapZ,
        int innerCells,
        NecromancerSpireRecord[] spires,
        bool syncFirstBuild)
    {
        if (_erdtreeLodMaterial == null) return;

        Span<ErdtreeLandmarkDescriptor> landmarks = stackalloc ErdtreeLandmarkDescriptor[32];
        float maxRadius = OuterGridHalfCells * OuterCellSizeMeters;
        float maxDistSq = maxRadius * maxRadius;
        float minDistSq = (innerCells * CellSizeMeters) * (float)(innerCells * CellSizeMeters);
        int erdCount = ErdtreeLandmarkLocator.FindErdtreesNear(strat.WorldSeed, strat, snapX, snapZ, maxRadius, landmarks);

        foreach (var kvp in _cachedMonuments)
        {
            kvp.Value.Visible = false;
        }

        _monumentBuildQueue.Clear();
        for (int i = 0; i < erdCount; i++)
        {
            ref readonly var d = ref landmarks[i];
            float dx = d.OriginX - snapX;
            float dz = d.OriginZ - snapZ;
            if ((dx * dx) + (dz * dz) < minDistSq) continue;

            var key = new MonumentKey(false, d.OriginX, d.OriginZ);
            if (_cachedMonuments.TryGetValue(key, out MeshInstance3D? existing))
            {
                existing.Visible = true;
            }
            else
            {
                _monumentBuildQueue.Add(new MonumentBuildRequest(key, false, d, default));
            }
        }

        for (int i = 0; i < spires.Length; i++)
        {
            ref readonly var spire = ref spires[i];
            float dx = spire.LocationX - snapX;
            float dz = spire.LocationZ - snapZ;
            float dSq = (dx * dx) + (dz * dz);
            if (dSq < minDistSq || dSq > maxDistSq) continue;

            var key = new MonumentKey(true, spire.LocationX, spire.LocationZ);
            if (_cachedMonuments.TryGetValue(key, out MeshInstance3D? existing))
            {
                existing.Visible = true;
            }
            else
            {
                _monumentBuildQueue.Add(new MonumentBuildRequest(key, true, default, spire));
            }
        }

        if (_monumentBuildQueue.Count == 0)
        {
            return;
        }

        MonumentBuildRequest[] requests = _monumentBuildQueue.ToArray();
        int gen = _monumentGeneration;
        if (syncFirstBuild)
        {
            ApplyMonumentBuildResult(BuildMonumentBatch(requests, gen));
        }
        else if (_pendingMonumentBuild == null)
        {
            _pendingMonumentBuild = Task.Run(() => BuildMonumentBatch(requests, gen));
        }
    }

    private void ApplyMonumentBuildResult(MonumentBatchOutput output)
    {
        if (output.Generation != _monumentGeneration || _erdtreeLodMaterial == null) return;

        float maxRadius = OuterGridHalfCells * OuterCellSizeMeters;
        float maxDistSq = maxRadius * maxRadius;
        float minDistSq = (_innerCells * CellSizeMeters) * (float)(_innerCells * CellSizeMeters);
        var godotArrays = new global::Godot.Collections.Array();
        godotArrays.Resize((int)Mesh.ArrayType.Max);

        for (int i = 0; i < output.Built.Count; i++)
        {
            MonumentBuildResult res = output.Built[i];
            if (_cachedMonuments.ContainsKey(res.Key)) continue;

            godotArrays[(int)Mesh.ArrayType.Vertex] = res.Vertices;
            godotArrays[(int)Mesh.ArrayType.Color] = res.Colors;
            godotArrays[(int)Mesh.ArrayType.Normal] = res.Normals;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, godotArrays);

            float dx = res.Key.X - _erdtreeSnapX;
            float dz = res.Key.Z - _erdtreeSnapZ;
            float dSq = (dx * dx) + (dz * dz);
            bool visibleNow = _erdtreeSnapX != int.MinValue && dSq >= minDistSq && dSq <= maxDistSq;

            var inst = new MeshInstance3D
            {
                Name = res.Key.IsSpire ? $"SpireFarLod_{res.Key.X}_{res.Key.Z}" : $"ErdtreeFarLod_{res.Key.X}_{res.Key.Z}",
                Mesh = mesh,
                MaterialOverride = _erdtreeLodMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                ExtraCullMargin = 4096.0f,
                Visible = visibleNow
            };
            AddChild(inst);
            _cachedMonuments[res.Key] = inst;
        }
    }

    private static MonumentBatchOutput BuildMonumentBatch(MonumentBuildRequest[] requests, int generation)
    {
        const int trunkSides = 16;
        const int boughCount = 8;
        var built = new List<MonumentBuildResult>(requests.Length);
        var verts = new List<Vector3>(2048);
        var cols = new List<Color>(2048);
        var norms = new List<Vector3>(2048);

        for (int i = 0; i < requests.Length; i++)
        {
            verts.Clear();
            cols.Clear();
            norms.Clear();
            ref readonly MonumentBuildRequest req = ref requests[i];
            if (req.IsSpire)
            {
                NecromancerSpireRecord spire = req.Spire;
                AppendNecromancerSpireFarLodMesh(in spire, verts, cols, norms);
            }
            else
            {
                ErdtreeLandmarkDescriptor erdtree = req.Erdtree;
                AppendErdtreeFarLodMesh(in erdtree, trunkSides, boughCount, verts, cols, norms);
            }

            if (verts.Count > 0)
            {
                built.Add(new MonumentBuildResult(req.Key, verts.ToArray(), cols.ToArray(), norms.ToArray()));
            }
        }

        return new MonumentBatchOutput(generation, built);
    }

    /// <summary>
    /// Builds an organic Far-LOD Erdtree silhouette: flaring buttress roots &amp; spurs, tapered fluted trunk,
    /// golden-angle cantilevered boughs, and multi-tier sculpted canopy clusters with deep sRGB vertex-color contrast.
    /// All triangles enforce strict Godot CW front-facing winding.
    /// </summary>
    private static void AppendErdtreeFarLodMesh(
        in ErdtreeLandmarkDescriptor d,
        int trunkSides,
        int boughCount,
        System.Collections.Generic.List<Vector3> verts,
        System.Collections.Generic.List<Color> cols,
        System.Collections.Generic.List<Vector3> norms)
    {
        float height = d.HeightMeters;
        float baseR = MathF.Max(6f, d.TrunkRadiusMeters * 1.15f);
        float cr = MathF.Max(24f, d.CanopyRadiusMeters);
        float seedAngle = ((d.OriginX * 73856093 ^ d.OriginZ * 19349663) & 1023) * (MathF.Tau / 1024f);

        Color barkCrevice = d.IsGoldenErdtree ? new Color(0.16f, 0.09f, 0.04f) : new Color(0.08f, 0.04f, 0.02f);
        Color barkRidge = d.IsGoldenErdtree ? new Color(0.34f, 0.21f, 0.08f) : new Color(0.22f, 0.11f, 0.05f);
        Color barkUpper = d.IsGoldenErdtree ? new Color(0.42f, 0.27f, 0.10f) : new Color(0.28f, 0.15f, 0.07f);

        Color canopyShadow = d.IsGoldenErdtree ? new Color(0.44f, 0.26f, 0.03f) : new Color(0.02f, 0.10f, 0.03f);
        Color canopyMid = d.IsGoldenErdtree ? new Color(0.84f, 0.62f, 0.11f) : new Color(0.06f, 0.26f, 0.08f);
        Color canopyHighlight = d.IsGoldenErdtree ? new Color(1.00f, 0.87f, 0.34f) : new Color(0.18f, 0.42f, 0.13f);

        // 1. Multi-ring tapered fluted trunk with flaring buttress base
        ReadOnlySpan<float> ringT = stackalloc float[] { 0.00f, 0.06f, 0.15f, 0.32f, 0.56f, 0.78f, 0.90f };
        float trunkBaseY = d.BaseY - 10f;
        float trunkHeightSpan = (height * 0.86f) + 10f;
        const int buttressCount = 7;

        Span<Vector3> prevRingPos = stackalloc Vector3[trunkSides];
        Span<Vector3> prevRingNorm = stackalloc Vector3[trunkSides];
        Span<Color> prevRingCol = stackalloc Color[trunkSides];
        Span<Vector3> curRingPos = stackalloc Vector3[trunkSides];
        Span<Vector3> curRingNorm = stackalloc Vector3[trunkSides];
        Span<Color> curRingCol = stackalloc Color[trunkSides];

        for (int rIdx = 0; rIdx < ringT.Length; rIdx++)
        {
            float t = ringT[rIdx];
            float y = trunkBaseY + (t * trunkHeightSpan);
            float taper = MathF.Max(0.26f, 1.0f - (t * 0.64f));
            float flare = t < 0.26f ? MathF.Pow(1.0f - (t / 0.26f), 1.65f) : 0.0f;
            float crownCollar = t > 0.76f ? ((t - 0.76f) / 0.14f) * 0.16f : 0.0f;

            for (int s = 0; s < trunkSides; s++)
            {
                float a = (s / (float)trunkSides) * MathF.Tau;
                float fluteCos = MathF.Cos((a * buttressCount) + seedAngle + (t * 1.1f));
                float fluteRidge01 = 0.5f + (0.5f * fluteCos);
                float buttressBoost = flare * (0.35f + (0.90f * MathF.Pow(fluteRidge01, 1.4f)));
                float fluteDetail = 0.07f * fluteCos;
                float r = baseR * (taper + buttressBoost + crownCollar) * (1.0f + fluteDetail);

                float nx = MathF.Cos(a);
                float nz = MathF.Sin(a);
                curRingPos[s] = new Vector3(d.OriginX + (nx * r), y, d.OriginZ + (nz * r));
                curRingNorm[s] = new Vector3(nx, flare * 0.28f, nz).Normalized();

                Color baseTone = barkCrevice.Lerp(barkRidge, 0.25f + (0.75f * fluteRidge01));
                curRingCol[s] = baseTone.Lerp(barkUpper, Math.Clamp(t * 1.15f, 0f, 1f));
            }

            if (rIdx > 0)
            {
                for (int s = 0; s < trunkSides; s++)
                {
                    int sNext = (s + 1) % trunkSides;
                    AddOutwardQuad(
                        verts, cols, norms,
                        prevRingPos[s], prevRingPos[sNext], curRingPos[sNext], curRingPos[s],
                        prevRingCol[s], prevRingCol[sNext], curRingCol[sNext], curRingCol[s],
                        prevRingNorm[s], prevRingNorm[sNext], curRingNorm[sNext], curRingNorm[s]);
                }
            }

            curRingPos.CopyTo(prevRingPos);
            curRingNorm.CopyTo(prevRingNorm);
            curRingCol.CopyTo(prevRingCol);
        }

        // 2. Seven spreading buttress root spurs anchoring the base
        for (int b = 0; b < buttressCount; b++)
        {
            float a = ((b / (float)buttressCount) * MathF.Tau) - (seedAngle / buttressCount);
            float ca = MathF.Cos(a);
            float sa = MathF.Sin(a);
            Vector3 rootStart = new(d.OriginX + (ca * baseR * 0.72f), d.BaseY + (height * 0.14f), d.OriginZ + (sa * baseR * 0.72f));
            Vector3 rootEnd = new(d.OriginX + (ca * baseR * 2.35f), d.BaseY - 12f, d.OriginZ + (sa * baseR * 2.35f));
            AppendTaperedLimb(verts, cols, norms, rootStart, rootEnd, baseR * 0.34f, baseR * 0.14f, sides: 6, barkRidge, barkCrevice);
        }

        // 3. Cantilevered golden-angle primary boughs + tiered canopy clusters
        const float goldenAngle = 2.39996323f;
        float crownStartY = d.BaseY + (height * 0.65f);
        for (int b = 0; b < boughCount; b++)
        {
            float angle = (b * goldenAngle) + seedAngle;
            float ca = MathF.Cos(angle);
            float sa = MathF.Sin(angle);
            float tierFrac = (b % 3) * 0.32f;
            float boughStartY = crownStartY + (height * (0.04f + (tierFrac * 0.16f)));
            float reachFrac = 0.62f + ((b % 4) * 0.09f);
            float boughReach = cr * reachFrac;
            float boughEndY = boughStartY + (boughReach * (0.34f + ((b % 2) * 0.10f)));

            Vector3 pStart = new(d.OriginX + (ca * baseR * 0.25f), boughStartY, d.OriginZ + (sa * baseR * 0.25f));
            Vector3 pMid = new(d.OriginX + (ca * boughReach * 0.55f), MathF.Min(d.BaseY + (height * 0.92f), boughStartY + ((boughEndY - boughStartY) * 0.62f)), d.OriginZ + (sa * boughReach * 0.55f));
            Vector3 pEnd = new(d.OriginX + (ca * boughReach), MathF.Min(d.BaseY + (height * 0.95f), boughEndY), d.OriginZ + (sa * boughReach));

            float r0 = MathF.Max(2.6f, baseR * 0.32f);
            float r1 = MathF.Max(1.8f, baseR * 0.20f);
            float r2 = MathF.Max(1.1f, baseR * 0.12f);
            AppendTaperedLimb(verts, cols, norms, pStart, pMid, r0, r1, sides: 6, barkUpper, barkCrevice);
            AppendTaperedLimb(verts, cols, norms, pMid, pEnd, r1, r2, sides: 6, barkUpper, barkRidge);

            // Outer bough-tip canopy cluster
            float clusterRadiusXZ = cr * (0.36f + ((b % 3) * 0.05f));
            float clusterRadiusY = height * (0.085f + ((b % 2) * 0.02f));
            Vector3 clusterCenter = pEnd + new Vector3(0f, clusterRadiusY * 0.25f, 0f);
            AppendCanopyCluster(verts, cols, norms, clusterCenter, clusterRadiusXZ, clusterRadiusY, sides: 10, seedAngle + b, canopyShadow, canopyMid, canopyHighlight);

            // Secondary inner-mid cluster on every other bough for lush multi-tier volume
            if ((b & 1) == 0)
            {
                Vector3 innerCenter = pMid + new Vector3(0f, height * 0.055f, 0f);
                AppendCanopyCluster(verts, cols, norms, innerCenter, cr * 0.34f, height * 0.085f, sides: 10, seedAngle + (b * 1.7f), canopyShadow, canopyMid, canopyHighlight);
            }
        }

        // 4. Grand central upper crown dome uniting all bough tiers
        Vector3 crownCenter = new(d.OriginX, d.BaseY + (height * 0.89f), d.OriginZ);
        AppendCanopyCluster(verts, cols, norms, crownCenter, cr * 0.66f, height * 0.145f, sides: 12, seedAngle + 0.5f, canopyShadow, canopyMid, canopyHighlight);
    }

    private static void AppendTaperedLimb(
        System.Collections.Generic.List<Vector3> verts,
        System.Collections.Generic.List<Color> cols,
        System.Collections.Generic.List<Vector3> norms,
        Vector3 p0,
        Vector3 p1,
        float r0,
        float r1,
        int sides,
        Color topCol,
        Color bottomCol)
    {
        Vector3 delta = p1 - p0;
        if (delta.LengthSquared() < 0.001f) return;
        Vector3 axis = delta.Normalized();
        Vector3 refUp = MathF.Abs(axis.Y) > 0.92f ? Vector3.Right : Vector3.Up;
        Vector3 uAxis = axis.Cross(refUp).Normalized();
        Vector3 vAxis = uAxis.Cross(axis).Normalized();

        for (int s = 0; s < sides; s++)
        {
            float a0 = (s / (float)sides) * MathF.Tau;
            float a1 = ((s + 1) / (float)sides) * MathF.Tau;
            Vector3 d0 = (uAxis * MathF.Cos(a0)) + (vAxis * MathF.Sin(a0));
            Vector3 d1 = (uAxis * MathF.Cos(a1)) + (vAxis * MathF.Sin(a1));

            Vector3 b0 = p0 + (d0 * r0);
            Vector3 b1 = p0 + (d1 * r0);
            Vector3 t0 = p1 + (d0 * r1);
            Vector3 t1 = p1 + (d1 * r1);

            Color c0 = bottomCol.Lerp(topCol, Math.Clamp((d0.Y * 0.5f) + 0.5f, 0f, 1f));
            Color c1 = bottomCol.Lerp(topCol, Math.Clamp((d1.Y * 0.5f) + 0.5f, 0f, 1f));
            AddOutwardQuad(verts, cols, norms, b0, b1, t1, t0, c0, c1, c1, c0, d0, d1, d1, d0);
        }
    }

    private static void AppendCanopyCluster(
        System.Collections.Generic.List<Vector3> verts,
        System.Collections.Generic.List<Color> cols,
        System.Collections.Generic.List<Vector3> norms,
        Vector3 center,
        float radiusXZ,
        float radiusY,
        int sides,
        float phase,
        Color shadowCol,
        Color midCol,
        Color highlightCol)
    {
        // 4 latitude rings from underside skirt to upper crown, closed with bottom & top poles
        ReadOnlySpan<float> ringYFrac = stackalloc float[] { -0.52f, -0.10f, 0.38f, 0.78f };
        ReadOnlySpan<float> ringRFrac = stackalloc float[] { 0.68f, 1.00f, 0.86f, 0.48f };
        ReadOnlySpan<float> ringShade = stackalloc float[] { 0.08f, 0.45f, 0.78f, 0.96f };

        int ringStride = sides;
        Span<Vector3> ringPos = stackalloc Vector3[ringYFrac.Length * ringStride];
        Span<Vector3> ringNorm = stackalloc Vector3[ringYFrac.Length * ringStride];
        Span<Color> ringCol = stackalloc Color[ringYFrac.Length * ringStride];

        for (int r = 0; r < ringYFrac.Length; r++)
        {
            float yf = ringYFrac[r];
            float rf = ringRFrac[r];
            float shadeBase = ringShade[r];
            int rowBase = r * ringStride;
            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * MathF.Tau;
                float lobe = 1.0f + (0.14f * MathF.Cos((a * 5f) + phase + (r * 0.7f)));
                float nx = MathF.Cos(a);
                float nz = MathF.Sin(a);
                float px = center.X + (nx * radiusXZ * rf * lobe);
                float py = center.Y + (yf * radiusY);
                float pz = center.Z + (nz * radiusXZ * rf * lobe);

                ringPos[rowBase + s] = new Vector3(px, py, pz);
                ringNorm[rowBase + s] = new Vector3(nx * rf, yf * 1.15f, nz * rf).Normalized();

                float shade = Math.Clamp(shadeBase + (0.08f * MathF.Sin((a * 3f) + phase)), 0f, 1f);
                ringCol[rowBase + s] = shade < 0.5f
                    ? shadowCol.Lerp(midCol, shade * 2f)
                    : midCol.Lerp(highlightCol, (shade - 0.5f) * 2f);
            }
        }

        Vector3 bottomPole = center + new Vector3(0f, -0.68f * radiusY, 0f);
        Vector3 topPole = center + new Vector3(0f, 1.00f * radiusY, 0f);

        for (int s = 0; s < sides; s++)
        {
            int sNext = (s + 1) % sides;

            // Underside cap (dark shaded interior foliage)
            AddOutwardTri(
                verts, cols, norms,
                ringPos[s], bottomPole, ringPos[sNext],
                ringCol[s], shadowCol, ringCol[sNext],
                ringNorm[s], Vector3.Down, ringNorm[sNext],
                ringPos[s] - center + Vector3.Down);

            // Middle latitude bands
            for (int r = 0; r < ringYFrac.Length - 1; r++)
            {
                int r0 = r * ringStride;
                int r1 = (r + 1) * ringStride;
                AddOutwardQuad(
                    verts, cols, norms,
                    ringPos[r0 + s], ringPos[r0 + sNext], ringPos[r1 + sNext], ringPos[r1 + s],
                    ringCol[r0 + s], ringCol[r0 + sNext], ringCol[r1 + sNext], ringCol[r1 + s],
                    ringNorm[r0 + s], ringNorm[r0 + sNext], ringNorm[r1 + sNext], ringNorm[r1 + s]);
            }

            // Sunlit upper crown cap
            int lastBase = (ringYFrac.Length - 1) * ringStride;
            AddOutwardTri(
                verts, cols, norms,
                ringPos[lastBase + s], ringPos[lastBase + sNext], topPole,
                ringCol[lastBase + s], ringCol[lastBase + sNext], highlightCol,
                ringNorm[lastBase + s], ringNorm[lastBase + sNext], Vector3.Up,
                ringPos[lastBase + s] - center + Vector3.Up);
        }
    }

    /// <summary>
    /// Builds a Far-LOD Necromancer Spire silhouette matching <see cref="ProceduralStructurePlacer.GenerateNecromancerSpireTower"/>:
    /// grounded basalt plinth, fluted obsidian tower shaft, jagged parapet battlements, and central arcane pinnacle.
    /// All triangles enforce strict Godot CW front-facing winding.
    /// </summary>
    private static void AppendNecromancerSpireFarLodMesh(
        in NecromancerSpireRecord spire,
        System.Collections.Generic.List<Vector3> verts,
        System.Collections.Generic.List<Color> cols,
        System.Collections.Generic.List<Vector3> norms)
    {
        float cx = spire.LocationX;
        float baseY = spire.LocationY;
        float cz = spire.LocationZ;

        var basaltVec = VoxelColorPalette.GetBaseColor(MaterialId.RockBasalt);
        var obsidianVec = VoxelColorPalette.GetBaseColor(MaterialId.RockObsidian);
        Color basaltDark = new(basaltVec.X * 0.78f, basaltVec.Y * 0.78f, basaltVec.Z * 0.82f);
        Color basaltLight = new(basaltVec.X * 1.12f, basaltVec.Y * 1.12f, basaltVec.Z * 1.18f);
        Color obsidianShadow = new(obsidianVec.X * 0.85f, obsidianVec.Y * 0.85f, obsidianVec.Z * 0.95f);
        Color obsidianRidge = new(obsidianVec.X * 1.65f, obsidianVec.Y * 1.55f, obsidianVec.Z * 2.05f);

        // 1. Stepped basalt plinth + fluted obsidian tower shaft (grounded 6m below surfaceY)
        const int sides = 10;
        ReadOnlySpan<float> ringY = stackalloc float[] { -6.0f, 0.0f, 4.0f, 12.0f, 19.0f, 22.0f };
        ReadOnlySpan<float> ringR = stackalloc float[] { 5.8f, 5.2f, 4.4f, 3.8f, 4.1f, 4.5f };

        Span<Vector3> prevPos = stackalloc Vector3[sides];
        Span<Vector3> prevNorm = stackalloc Vector3[sides];
        Span<Color> prevCol = stackalloc Color[sides];
        Span<Vector3> curPos = stackalloc Vector3[sides];
        Span<Vector3> curNorm = stackalloc Vector3[sides];
        Span<Color> curCol = stackalloc Color[sides];

        for (int r = 0; r < ringY.Length; r++)
        {
            float y = baseY + ringY[r];
            float rad = ringR[r];
            bool isPlinth = r <= 1;
            Color darkCol = isPlinth ? basaltDark : obsidianShadow;
            Color brightCol = isPlinth ? basaltLight : obsidianRidge;

            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * MathF.Tau;
                float nx = MathF.Cos(a);
                float nz = MathF.Sin(a);
                float flute = 1.0f + (0.06f * MathF.Cos(a * 5.0f));
                curPos[s] = new Vector3(cx + (nx * rad * flute), y, cz + (nz * rad * flute));
                curNorm[s] = new Vector3(nx, r == 0 ? 0.2f : 0.05f, nz).Normalized();
                curCol[s] = darkCol.Lerp(brightCol, 0.35f + (0.65f * (0.5f + (0.5f * MathF.Cos(a * 5.0f)))));
            }

            if (r > 0)
            {
                for (int s = 0; s < sides; s++)
                {
                    int sNext = (s + 1) % sides;
                    AddOutwardQuad(
                        verts, cols, norms,
                        prevPos[s], prevPos[sNext], curPos[sNext], curPos[s],
                        prevCol[s], prevCol[sNext], curCol[sNext], curCol[s],
                        prevNorm[s], prevNorm[sNext], curNorm[sNext], curNorm[s]);
                }
            }

            curPos.CopyTo(prevPos);
            curNorm.CopyTo(prevNorm);
            curCol.CopyTo(prevCol);
        }

        // Parapet roof cap at baseY + 22m
        Vector3 roofCenter = new(cx, baseY + 22.0f, cz);
        for (int s = 0; s < sides; s++)
        {
            int sNext = (s + 1) % sides;
            AddOutwardTri(
                verts, cols, norms,
                prevPos[s], prevPos[sNext], roofCenter,
                prevCol[s], prevCol[sNext], basaltDark,
                Vector3.Up, Vector3.Up, Vector3.Up,
                Vector3.Up);
        }

        // 2. Jagged obsidian parapet crenellations around the rim
        const int merlonCount = 8;
        for (int m = 0; m < merlonCount; m++)
        {
            float a = (m / (float)merlonCount) * MathF.Tau;
            float mx = cx + (MathF.Cos(a) * 3.9f);
            float mz = cz + (MathF.Sin(a) * 3.9f);
            Vector3 mBase = new(mx, baseY + 21.5f, mz);
            Vector3 mTop = new(mx + (MathF.Cos(a) * 0.45f), baseY + 25.2f, mz + (MathF.Sin(a) * 0.45f));
            AppendTaperedLimb(verts, cols, norms, mBase, mTop, 0.85f, 0.22f, sides: 4, obsidianRidge, obsidianShadow);
        }

        // 3. Central Arcane Spire Pinnacle (basalt collar -> sharp obsidian needle)
        Vector3 pinBase = new(cx, baseY + 21.8f, cz);
        Vector3 pinMid = new(cx, baseY + 25.5f, cz);
        Vector3 pinTip = new(cx, baseY + 30.5f, cz);
        AppendTaperedLimb(verts, cols, norms, pinBase, pinMid, 1.55f, 0.95f, sides: 6, basaltLight, basaltDark);
        AppendTaperedLimb(verts, cols, norms, pinMid, pinTip, 0.95f, 0.08f, sides: 6, obsidianRidge, obsidianShadow);
    }

    private static void AddOutwardQuad(
        System.Collections.Generic.List<Vector3> verts,
        System.Collections.Generic.List<Color> cols,
        System.Collections.Generic.List<Vector3> norms,
        Vector3 b0, Vector3 b1, Vector3 t1, Vector3 t0,
        Color cb0, Color cb1, Color ct1, Color ct0,
        Vector3 nb0, Vector3 nb1, Vector3 nt1, Vector3 nt0)
    {
        Vector3 expected = nb0 + nb1 + nt1 + nt0;
        AddOutwardTri(verts, cols, norms, b0, b1, t1, cb0, cb1, ct1, nb0, nb1, nt1, expected);
        AddOutwardTri(verts, cols, norms, b0, t1, t0, cb0, ct1, ct0, nb0, nt1, nt0, expected);
    }

    private static void AddOutwardTri(
        System.Collections.Generic.List<Vector3> verts,
        System.Collections.Generic.List<Color> cols,
        System.Collections.Generic.List<Vector3> norms,
        Vector3 v0, Vector3 v1, Vector3 v2,
        Color c0, Color c1, Color c2,
        Vector3 n0, Vector3 n1, Vector3 n2,
        Vector3 expectedOutward)
    {
        // Enforce strict Godot CW front-facing winding: (v2 - v0) x (v1 - v0) must align with outward direction.
        if ((v2 - v0).Cross(v1 - v0).Dot(expectedOutward) >= 0f)
        {
            verts.Add(v0); verts.Add(v1); verts.Add(v2);
            cols.Add(c0); cols.Add(c1); cols.Add(c2);
            norms.Add(n0); norms.Add(n1); norms.Add(n2);
        }
        else
        {
            verts.Add(v0); verts.Add(v2); verts.Add(v1);
            cols.Add(c0); cols.Add(c2); cols.Add(c1);
            norms.Add(n0); norms.Add(n2); norms.Add(n1);
        }
    }

    private void ApplyArrays(SkirtArrays? built)
    {
        if (built == null)
        {
            return;
        }

        if (_meshInstance != null)
        {
            _meshInstance.Mesh = UpdateArrayMesh(ref _innerArrayMesh, built.Inner, _innerGodotArrays);
        }
        if (_outerMeshInstance != null)
        {
            _outerMeshInstance.Mesh = UpdateArrayMesh(ref _outerArrayMesh, built.Outer, _outerGodotArrays);
        }
        ReturnSkirtScratch(built.Scratch);
        RebuildCount++;
    }

    private static ArrayMesh? UpdateArrayMesh(ref ArrayMesh? mesh, RingArrays? ring, global::Godot.Collections.Array arrays)
    {
        if (ring == null)
        {
            return null;
        }

        if (arrays.Count != (int)Mesh.ArrayType.Max)
        {
            arrays.Resize((int)Mesh.ArrayType.Max);
        }
        arrays[(int)Mesh.ArrayType.Vertex] = ring.Vertices;
        arrays[(int)Mesh.ArrayType.Color] = ring.Colors;
        arrays[(int)Mesh.ArrayType.Normal] = ring.Normals;
        arrays[(int)Mesh.ArrayType.TexUV] = ring.Uvs;
        if (mesh == null)
        {
            mesh = new ArrayMesh();
        }
        else
        {
            mesh.ClearSurfaces();
        }
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>Any thread: samples the terrain around the centre for both concentric rings using pooled scratch buffers.</summary>
    private static SkirtArrays? BuildArrays(
        GeologicalStratigraphyGenerator strat,
        int centerX,
        int centerZ,
        int waterLevel,
        int innerCells,
        in AlpineClimateSettings climate,
        SkirtBuildScratch scratch)
    {
        int innerRadiusMeters = GridHalfCells * CellSizeMeters; // 640 m
        RingArrays? inner = BuildSkirtRing(
            strat,
            centerX,
            centerZ,
            waterLevel,
            in climate,
            scratch.Inner,
            gridHalfCells: GridHalfCells,
            cellSizeMeters: CellSizeMeters,
            innerSkipCells: innerCells,
            skipBoxHalfMeters: -1,
            sinkInsideMeters: (innerCells + 1) * CellSizeMeters,
            baseSinkMeters: SinkMeters,
            waterSinkMeters: InnerWaterSinkMeters,
            overlapLandSinkMeters: CellSizeMeters,
            overlapWaterSinkMeters: 0.0f);

        RingArrays? outer = BuildSkirtRing(
            strat,
            centerX,
            centerZ,
            waterLevel,
            in climate,
            scratch.Outer,
            gridHalfCells: OuterGridHalfCells,
            cellSizeMeters: OuterCellSizeMeters,
            innerSkipCells: -1,
            skipBoxHalfMeters: innerRadiusMeters - OuterCellSizeMeters, // 640 - 64 = 576 m (1-cell overlap)
            sinkInsideMeters: innerRadiusMeters - 1,                  // sink 576 m perimeter under inner skirt
            baseSinkMeters: OuterSinkMeters,
            waterSinkMeters: OuterWaterSinkMeters,
            overlapLandSinkMeters: CellSizeMeters,
            overlapWaterSinkMeters: 0.4f);

        if (inner == null && outer == null)
        {
            return new SkirtArrays(null, null, scratch);
        }

        return new SkirtArrays(inner, outer, scratch);
    }

    private static RingArrays? BuildSkirtRing(
        GeologicalStratigraphyGenerator strat,
        int centerX,
        int centerZ,
        int waterLevel,
        in AlpineClimateSettings climate,
        RingScratch ringScratch,
        int gridHalfCells,
        int cellSizeMeters,
        int innerSkipCells,
        int skipBoxHalfMeters,
        int sinkInsideMeters,
        float baseSinkMeters,
        float waterSinkMeters,
        float overlapLandSinkMeters,
        float overlapWaterSinkMeters)
    {
        int n = (gridHalfCells * 2) + 1;
        ringScratch.EnsureGridCapacity(n * n);
        float[] heights = ringScratch.Heights;
        float[] trueHeights = ringScratch.TrueHeights;
        Vector3[] smoothNormals = ringScratch.SmoothNormals;
        Color[] vertexColors = ringScratch.VertexColors;
        float[] turfWeights = ringScratch.TurfWeights;
        ulong seed = strat.WorldSeed;

        var climateCopy = climate;
        Parallel.For(0, n, iz =>
        {
            for (int ix = 0; ix < n; ix++)
            {
                int wx = centerX + ((ix - gridHalfCells) * cellSizeMeters);
                int wz = centerZ + ((iz - gridHalfCells) * cellSizeMeters);
                float h = strat.GetContinuousSurfaceElevation(wx, wz);
                trueHeights[(iz * n) + ix] = h;
                // Keep water flush just below near-chunk water (SeaLevelY) without sinking dry hollows below sea_level_y.
                heights[(iz * n) + ix] = h < waterLevel ? (waterLevel - waterSinkMeters) : (h - baseSinkMeters);
            }
        });

        // Compute smooth per-vertex central-difference normals & PBR terrain colors (eliminates low-poly faceting)
        Parallel.For(0, n, iz =>
        {
            int zPrev = Math.Max(0, iz - 1);
            int zNext = Math.Min(n - 1, iz + 1);
            for (int ix = 0; ix < n; ix++)
            {
                int xPrev = Math.Max(0, ix - 1);
                int xNext = Math.Min(n - 1, ix + 1);
                float hL = heights[(iz * n) + xPrev];
                float hR = heights[(iz * n) + xNext];
                float hD = heights[(zPrev * n) + ix];
                float hU = heights[(zNext * n) + ix];

                var norm = new Vector3(hL - hR, 2.0f * cellSizeMeters, hD - hU).Normalized();
                smoothNormals[(iz * n) + ix] = norm;

                int wx = centerX + ((ix - gridHalfCells) * cellSizeMeters);
                int wz = centerZ + ((iz - gridHalfCells) * cellSizeMeters);
                float worldY = trueHeights[(iz * n) + ix];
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
                float tempK = AlpineSurfaceClimate.SurfaceTemperatureK(seed, wx, worldY, wz, waterLevel, in climateCopy);
                ground.A = worldY < waterLevel ? 0.0f : AlpineSurfaceClimate.FrostIndex01(tempK, in climateCopy);
                vertexColors[(iz * n) + ix] = ground;
                turfWeights[(iz * n) + ix] = bedrock ? 0.0f : 1.0f;
            }
        });

        int activeCells = 0;
        for (int iz = 0; iz < n - 1; iz++)
        {
            int relZ0 = (iz - gridHalfCells) * cellSizeMeters;
            int relZ1 = relZ0 + cellSizeMeters;
            for (int ix = 0; ix < n - 1; ix++)
            {
                if (innerSkipCells > 0)
                {
                    int dx = Math.Abs(ix - gridHalfCells);
                    int dz = Math.Abs(iz - gridHalfCells);
                    if (Math.Max(dx, dz) < innerSkipCells) continue;
                }
                else if (skipBoxHalfMeters > 0)
                {
                    int relX0 = (ix - gridHalfCells) * cellSizeMeters;
                    int relX1 = relX0 + cellSizeMeters;
                    if (relX0 >= -skipBoxHalfMeters && relX1 <= skipBoxHalfMeters &&
                        relZ0 >= -skipBoxHalfMeters && relZ1 <= skipBoxHalfMeters)
                    {
                        continue;
                    }
                }
                activeCells++;
            }
        }

        if (activeCells == 0)
        {
            return null;
        }

        int totalVerts = activeCells * 6;
        ringScratch.EnsureOutputCapacity(totalVerts);
        Vector3[] verts = ringScratch.OutputVertices;
        Color[] colors = ringScratch.OutputColors;
        Vector3[] normals = ringScratch.OutputNormals;
        Vector2[] uvs = ringScratch.OutputUvs;
        int writeIdx = 0;

        for (int iz = 0; iz < n - 1; iz++)
        {
            int relZ0 = (iz - gridHalfCells) * cellSizeMeters;
            int relZ1 = relZ0 + cellSizeMeters;
            for (int ix = 0; ix < n - 1; ix++)
            {
                int relX0 = (ix - gridHalfCells) * cellSizeMeters;
                int relX1 = relX0 + cellSizeMeters;

                if (innerSkipCells > 0)
                {
                    int dx = Math.Abs(ix - gridHalfCells);
                    int dz = Math.Abs(iz - gridHalfCells);
                    if (Math.Max(dx, dz) < innerSkipCells)
                    {
                        continue; // covered by real voxel chunks
                    }
                }
                else if (skipBoxHalfMeters > 0 &&
                    relX0 >= -skipBoxHalfMeters && relX1 <= skipBoxHalfMeters &&
                    relZ0 >= -skipBoxHalfMeters && relZ1 <= skipBoxHalfMeters)
                {
                    continue; // covered by inner 16 m skirt (leaving a 1-cell overlap band)
                }

                float x0 = centerX + relX0;
                float z0 = centerZ + relZ0;
                float x1 = x0 + cellSizeMeters;
                float z1 = z0 + cellSizeMeters;

                int i00 = (iz * n) + ix;
                int i10 = (iz * n) + ix + 1;
                int i01 = ((iz + 1) * n) + ix;
                int i11 = ((iz + 1) * n) + ix + 1;

                var a = new Vector3(x0, heights[i00] - OverlapRingSink(relX0, relZ0, sinkInsideMeters, trueHeights[i00] < waterLevel, overlapLandSinkMeters, overlapWaterSinkMeters), z0);
                var b = new Vector3(x1, heights[i10] - OverlapRingSink(relX1, relZ0, sinkInsideMeters, trueHeights[i10] < waterLevel, overlapLandSinkMeters, overlapWaterSinkMeters), z0);
                var c = new Vector3(x0, heights[i01] - OverlapRingSink(relX0, relZ1, sinkInsideMeters, trueHeights[i01] < waterLevel, overlapLandSinkMeters, overlapWaterSinkMeters), z1);
                var d = new Vector3(x1, heights[i11] - OverlapRingSink(relX1, relZ1, sinkInsideMeters, trueHeights[i11] < waterLevel, overlapLandSinkMeters, overlapWaterSinkMeters), z1);

                var uv00 = new Vector2(turfWeights[i00], trueHeights[i00]);
                var uv10 = new Vector2(turfWeights[i10], trueHeights[i10]);
                var uv01 = new Vector2(turfWeights[i01], trueHeights[i01]);
                var uv11 = new Vector2(turfWeights[i11], trueHeights[i11]);

                verts[writeIdx] = a; normals[writeIdx] = smoothNormals[i00]; colors[writeIdx] = vertexColors[i00]; uvs[writeIdx] = uv00; writeIdx++;
                verts[writeIdx] = b; normals[writeIdx] = smoothNormals[i10]; colors[writeIdx] = vertexColors[i10]; uvs[writeIdx] = uv10; writeIdx++;
                verts[writeIdx] = c; normals[writeIdx] = smoothNormals[i01]; colors[writeIdx] = vertexColors[i01]; uvs[writeIdx] = uv01; writeIdx++;

                verts[writeIdx] = b; normals[writeIdx] = smoothNormals[i10]; colors[writeIdx] = vertexColors[i10]; uvs[writeIdx] = uv10; writeIdx++;
                verts[writeIdx] = d; normals[writeIdx] = smoothNormals[i11]; colors[writeIdx] = vertexColors[i11]; uvs[writeIdx] = uv11; writeIdx++;
                verts[writeIdx] = c; normals[writeIdx] = smoothNormals[i01]; colors[writeIdx] = vertexColors[i01]; uvs[writeIdx] = uv01; writeIdx++;
            }
        }

        return new RingArrays(verts, colors, normals, uvs);
    }

    /// <summary>
    /// Extra sink of the vertices in the overlap ring against the finer inner layer (voxel chunks for the 16 m ring,
    /// or the 16 m ring for the 64 m outer ring), preventing coarse triangles from poking above finer geometry while
    /// still filling any unstreamed edge.
    /// </summary>
    private static float OverlapRingSink(
        int relX,
        int relZ,
        int sinkInsideMeters,
        bool isWater,
        float overlapLandSinkMeters,
        float overlapWaterSinkMeters)
    {
        int dist = Math.Max(Math.Abs(relX), Math.Abs(relZ));
        if (dist > sinkInsideMeters)
        {
            return 0.0f;
        }
        return isWater ? overlapWaterSinkMeters : overlapLandSinkMeters;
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
