using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Real-time 2D greedy slice cap generator for Dwarf Fortress Z-level cutaways.
/// Renders authentic solid top faces for all cut solid blocks at the active Z-level boundary
/// that have solid blocks above them, eliminating hollow see-through holes and void peering (Game Mash standard).
/// </summary>
public sealed class VoxelSliceCapRenderer
{
    private readonly MeshInstance3D _meshInstance;
    private readonly ArrayMesh _arrayMesh;
    private int _lastSliceY = int.MinValue;
    private int _lastCenterX = int.MinValue;
    private int _lastCenterZ = int.MinValue;

    // Buffer capacities: 128x128 block area (64m radius) centered on camera / hero
    private const int GridRadius = 64;
    private const int GridDiameter = GridRadius * 2;
    private const int CellCount = GridDiameter * GridDiameter;

    private readonly struct CapCell : IEquatable<CapCell>
    {
        public readonly bool Active;
        public readonly MaterialId Material;
        public readonly ushort TemperatureK;
        public readonly byte Bioluminescence;
        public readonly byte MudSilt;

        public CapCell(bool active, MaterialId material, ushort temperatureK, byte bioluminescence, byte mudSilt)
        {
            Active = active;
            Material = material;
            TemperatureK = temperatureK;
            Bioluminescence = bioluminescence;
            MudSilt = mudSilt;
        }

        public bool Equals(CapCell other) =>
            Active == other.Active &&
            Material == other.Material &&
            TemperatureK == other.TemperatureK &&
            Bioluminescence == other.Bioluminescence &&
            MudSilt == other.MudSilt;
    }

    private readonly CapCell[] _grid = new CapCell[CellCount];
    private readonly bool[] _visited = new bool[CellCount];

    private readonly List<Vector3> _vertices = new(4096);
    private readonly List<Vector3> _normals = new(4096);
    private readonly List<Color> _colors = new(4096);
    private readonly List<Vector2> _uvs = new(4096);
    private readonly List<int> _indices = new(6144);

    public VoxelSliceCapRenderer(Node3D parent, ShaderMaterial terrainMaterial)
    {
        _arrayMesh = new ArrayMesh();
        _meshInstance = new MeshInstance3D
        {
            Name = "SliceCapMesh",
            Mesh = _arrayMesh,
            MaterialOverride = terrainMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        parent.AddChild(_meshInstance);
    }

    /// <summary>
    /// Forces an immediate rebuild of the cap mesh on the next update call (e.g., after block mining or placement).
    /// </summary>
    public void MarkDirty()
    {
        _lastSliceY = int.MinValue;
    }

    /// <summary>
    /// Updates the slice cap mesh for the active cut plane.
    /// When slicing is inactive (currentSliceY >= 200.0f), hides the cap mesh.
    /// </summary>
    public void UpdateCap(IVoxelVolume? volume, float currentSliceY, Vector3 centerPos)
    {
        if (volume == null || currentSliceY >= 200.0f)
        {
            if (_meshInstance.Visible)
            {
                _meshInstance.Visible = false;
                _lastSliceY = int.MinValue;
            }
            return;
        }

        // Active cut block layer: voxels at sliceY whose top face is at sliceY + 1
        int sliceY = (int)MathF.Floor(currentSliceY) - 1;
        int centerX = (int)MathF.Floor(centerPos.X);
        int centerZ = (int)MathF.Floor(centerPos.Z);

        // Avoid rebuilding if slice elevation and position haven't changed meaningfully
        if (sliceY == _lastSliceY && Math.Abs(centerX - _lastCenterX) < 4 && Math.Abs(centerZ - _lastCenterZ) < 4)
        {
            return;
        }

        _lastSliceY = sliceY;
        _lastCenterX = centerX;
        _lastCenterZ = centerZ;

        // Step 1: Populate 2D grid slice around centerPos
        int minX = centerX - GridRadius;
        int minZ = centerZ - GridRadius;

        for (int dz = 0; dz < GridDiameter; dz++)
        {
            int wz = minZ + dz;
            int rowOffset = dz * GridDiameter;

            for (int dx = 0; dx < GridDiameter; dx++)
            {
                int wx = minX + dx;
                CoreVoxel current = volume.GetVoxel(wx, sliceY, wz);

                if (current.IsSolid)
                {
                    CoreVoxel above = volume.GetVoxel(wx, sliceY + 1, wz);
                    // Only emit a cap face if the block ABOVE is ALSO solid!
                    // (If above is air, the regular chunk mesher already generated a top face for this block!)
                    if (above.IsSolid)
                    {
                        _grid[rowOffset + dx] = new CapCell(
                            active: true,
                            material: current.Material,
                            temperatureK: current.TemperatureK,
                            bioluminescence: current.Bioluminescence,
                            mudSilt: current.CustomData.MudSiltLevel
                        );
                        continue;
                    }
                }

                _grid[rowOffset + dx] = default;
            }
        }

        // Step 2: 2D Greedy Quad Merging
        Array.Clear(_visited, 0, _visited.Length);
        _vertices.Clear();
        _normals.Clear();
        _colors.Clear();
        _uvs.Clear();
        _indices.Clear();

        float capY = sliceY + 1.0f - 0.002f;

        for (int dz = 0; dz < GridDiameter; dz++)
        {
            for (int dx = 0; dx < GridDiameter; dx++)
            {
                int idx = dz * GridDiameter + dx;
                if (_visited[idx] || !_grid[idx].Active)
                {
                    continue;
                }

                CapCell cell = _grid[idx];

                // Compute width (expand in +X)
                int w = 1;
                while (dx + w < GridDiameter && !_visited[dz * GridDiameter + dx + w] && _grid[dz * GridDiameter + dx + w].Equals(cell))
                {
                    w++;
                }

                // Compute height (expand in +Z)
                int h = 1;
                bool canExpandH = true;
                while (dz + h < GridDiameter && canExpandH)
                {
                    for (int k = 0; k < w; k++)
                    {
                        int nextIdx = (dz + h) * GridDiameter + dx + k;
                        if (_visited[nextIdx] || !_grid[nextIdx].Equals(cell))
                        {
                            canExpandH = false;
                            break;
                        }
                    }
                    if (canExpandH)
                    {
                        h++;
                    }
                }

                // Mark cells as visited
                for (int r = 0; r < h; r++)
                {
                    for (int c = 0; c < w; c++)
                    {
                        _visited[(dz + r) * GridDiameter + dx + c] = true;
                    }
                }

                // Emit Quad at capY
                float x0 = minX + dx;
                float x1 = x0 + w;
                float z0 = minZ + dz;
                float z1 = z0 + h;

                int baseVert = _vertices.Count;

                // Authentic material color with Dwarf Fortress / Game Mash cutaway cap darkening (0.38)
                SVector4 vCol = VoxelColorPalette.GetVoxelVertexColor(cell.Material, cell.TemperatureK, cell.Bioluminescence, cell.MudSilt, isUpwardFacing: true);
                Color capColor = new Color(vCol.X * 0.38f, vCol.Y * 0.38f, vCol.Z * 0.38f, vCol.W);

                _vertices.Add(new Vector3(x0, capY, z0));
                _vertices.Add(new Vector3(x1, capY, z0));
                _vertices.Add(new Vector3(x1, capY, z1));
                _vertices.Add(new Vector3(x0, capY, z1));

                _normals.Add(Vector3.Up);
                _normals.Add(Vector3.Up);
                _normals.Add(Vector3.Up);
                _normals.Add(Vector3.Up);

                _colors.Add(capColor);
                _colors.Add(capColor);
                _colors.Add(capColor);
                _colors.Add(capColor);

                _uvs.Add(new Vector2(0f, 0f));
                _uvs.Add(new Vector2(w, 0f));
                _uvs.Add(new Vector2(w, h));
                _uvs.Add(new Vector2(0f, h));

                // Counter-clockwise front-facing winding for Godot ArrayMesh
                // (Matches +Y normal and cull_back rasterization)
                _indices.Add(baseVert);
                _indices.Add(baseVert + 1);
                _indices.Add(baseVert + 2);

                _indices.Add(baseVert);
                _indices.Add(baseVert + 2);
                _indices.Add(baseVert + 3);
            }
        }

        // Step 3: Update ArrayMesh
        _arrayMesh.ClearSurfaces();
        if (_vertices.Count > 0)
        {
            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _vertices.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = _uvs.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();

            _arrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            _meshInstance.Visible = true;
        }
        else
        {
            _meshInstance.Visible = false;
        }
    }
}
