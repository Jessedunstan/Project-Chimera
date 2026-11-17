using System;
using Godot;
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
        for (int iz = 0; iz < n; iz++)
        {
            for (int ix = 0; ix < n; ix++)
            {
                int wx = centerX + (ix - GridHalfCells) * CellSizeMeters;
                int wz = centerZ + (iz - GridHalfCells) * CellSizeMeters;
                int h = _strat!.GetSurfaceElevation(wx, wz);
                heights[iz * n + ix] = Math.Max(h, _waterLevel) - SinkMeters;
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
                var a = new Vector3(x0, heights[iz * n + ix], z0);
                var b = new Vector3(x1, heights[iz * n + ix + 1], z0);
                var c = new Vector3(x0, heights[(iz + 1) * n + ix], z1);
                var d = new Vector3(x1, heights[(iz + 1) * n + ix + 1], z1);

                AddTri(verts, colors, normals, a, b, c);
                AddTri(verts, colors, normals, b, d, c);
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

    private void AddTri(
        System.Collections.Generic.List<Vector3> verts,
        System.Collections.Generic.List<Color> colors,
        System.Collections.Generic.List<Vector3> normals,
        Vector3 p0, Vector3 p1, Vector3 p2)
    {
        // Godot front faces are clockwise; normal from the opposite cross order points up.
        var normal = (p2 - p0).Cross(p1 - p0).Normalized();
        Vector3[] tri = { p0, p1, p2 };
        for (int i = 0; i < 3; i++)
        {
            verts.Add(tri[i]);
            normals.Add(normal);
            colors.Add(ColorForHeight(tri[i].Y + SinkMeters));
        }
    }

    private Color ColorForHeight(float y)
    {
        if (y <= _waterLevel + 0.5f)
        {
            return new Color(0.12f, 0.32f, 0.55f);          // authentic ocean water
        }
        if (y > 130.0f)
        {
            return new Color(0.85f, 0.90f, 0.95f);          // snow mountain peaks
        }
        if (y > 100.0f)
        {
            return new Color(0.48f, 0.46f, 0.44f);          // bare rock / cliffs
        }
        return new Color(0.42f, 0.65f, 0.35f);              // vibrant grass matching voxel palette
    }
}
