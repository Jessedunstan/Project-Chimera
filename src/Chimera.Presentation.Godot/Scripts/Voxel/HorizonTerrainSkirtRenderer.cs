using System;
using Godot;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Far-LOD continuous terrain skirt. Fills the gap between the streamed voxel radius and the horizon
/// with a coarse heightfield sampled from <see cref="GeologicalStratigraphyGenerator.GetSurfaceElevation"/>
/// (Law V: every height derives from the world seed). Rebuilt only when the snapped centre changes.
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

    public int RebuildCount { get; private set; }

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

        int sx = (int)MathF.Floor(cameraPos.X / SnapMeters) * SnapMeters;
        int sz = (int)MathF.Floor(cameraPos.Z / SnapMeters) * SnapMeters;
        if (sx == _snapX && sz == _snapZ)
        {
            return;
        }

        _snapX = sx;
        _snapZ = sz;
        Rebuild(sx, sz);
    }

    private void Rebuild(int centerX, int centerZ)
    {
        int n = GridHalfCells * 2 + 1;
        var heights = new float[n * n];
        var smoothNormals = new Vector3[n * n];
        var vertexColors = new Color[n * n];
        ulong seed = _strat!.WorldSeed;

        for (int iz = 0; iz < n; iz++)
        {
            for (int ix = 0; ix < n; ix++)
            {
                int wx = centerX + (ix - GridHalfCells) * CellSizeMeters;
                int wz = centerZ + (iz - GridHalfCells) * CellSizeMeters;
                float h = _strat.GetContinuousSurfaceElevation(wx, wz);
                heights[iz * n + ix] = MathF.Max(h, _waterLevel) - SinkMeters;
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
                float worldY = heights[iz * n + ix] + SinkMeters;
                float slope = 1.0f - Math.Clamp(norm.Y, 0.0f, 1.0f);
                float rocky = ContinuousBiomeBlender.SampleRockyOutcropIntensity(seed, wx, wz);
                vertexColors[iz * n + ix] = ColorForTerrain(worldY, slope, rocky);
            }
        }

        var verts = new System.Collections.Generic.List<Vector3>(n * n * 4);
        var colors = new System.Collections.Generic.List<Color>(n * n * 4);
        var normals = new System.Collections.Generic.List<Vector3>(n * n * 4);

        for (int iz = 0; iz < n - 1; iz++)
        {
            for (int ix = 0; ix < n - 1; ix++)
            {
                int dx = Math.Abs(ix - GridHalfCells);
                int dz = Math.Abs(iz - GridHalfCells);
                if (Math.Max(dx, dz) < _innerCells)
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

                var a = new Vector3(x0, heights[i00], z0);
                var b = new Vector3(x1, heights[i10], z0);
                var c = new Vector3(x0, heights[i01], z1);
                var d = new Vector3(x1, heights[i11], z1);

                AddSmoothTri(verts, colors, normals, a, b, c, smoothNormals[i00], smoothNormals[i10], smoothNormals[i01], vertexColors[i00], vertexColors[i10], vertexColors[i01]);
                AddSmoothTri(verts, colors, normals, b, d, c, smoothNormals[i10], smoothNormals[i11], smoothNormals[i01], vertexColors[i10], vertexColors[i11], vertexColors[i01]);
            }
        }

        if (verts.Count == 0)
        {
            return;
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        _meshInstance!.Mesh = mesh;
        RebuildCount++;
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

    private Color ColorForTerrain(float y, float slope, float rockyOutcrop)
    {
        if (y <= _waterLevel + 0.45f)
        {
            return new Color(0.11f, 0.30f, 0.52f);          // authentic ocean water
        }
        if (y <= _waterLevel + 2.6f && slope < 0.25f)
        {
            return new Color(0.66f, 0.62f, 0.50f);          // coastal sandy shore matching SoilSand
        }
        if (y > 128.0f && slope < 0.32f)
        {
            return new Color(0.84f, 0.88f, 0.92f);          // alpine snow peaks
        }
        if (slope > 0.22f || rockyOutcrop > 0.50f || y > 105.0f)
        {
            return new Color(0.32f, 0.33f, 0.35f);          // craggy dark slate/granite cliffs
        }
        return new Color(0.24f, 0.46f, 0.19f);              // smooth meadow emerald matching DualContour shader
    }
}
