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
    private readonly ShaderMaterial _capMaterial;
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
        public readonly DiscoveryState Discovery;

        public CapCell(bool active, MaterialId material, ushort temperatureK, byte bioluminescence, byte mudSilt, DiscoveryState discovery = DiscoveryState.ActiveLineOfSight)
        {
            Active = active;
            Material = material;
            TemperatureK = temperatureK;
            Bioluminescence = bioluminescence;
            MudSilt = mudSilt;
            Discovery = discovery;
        }

        public bool Equals(CapCell other) =>
            Active == other.Active &&
            Discovery == other.Discovery &&
            (Discovery == DiscoveryState.Undiscovered ||
             (Material == other.Material &&
              TemperatureK == other.TemperatureK &&
              Bioluminescence == other.Bioluminescence &&
              MudSilt == other.MudSilt));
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
        _capMaterial = (ShaderMaterial)terrainMaterial.Duplicate();
        _capMaterial.SetShaderParameter("u_slice_cap_darkness", 1.0f);
        _capMaterial.SetShaderParameter("u_slice_y", SliceDisabledSentinel);

        _arrayMesh = new ArrayMesh();
        _meshInstance = new MeshInstance3D
        {
            Name = "SliceCapMesh",
            Mesh = _arrayMesh,
            MaterialOverride = _capMaterial,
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

    /// <summary>Explicit sentinel indicating Z-slicing is disabled (allows slicing up through 500m+ mega-trees).</summary>
    public const float SliceDisabledSentinel = 1e6f;

    /// <summary>
    /// Updates the slice cap mesh for the active cut plane.
    /// When slicing is inactive (currentSliceY >= SliceDisabledSentinel), hides the cap mesh.
    /// When <paramref name="fogOfWar"/> is provided, undiscovered interior mountain &amp; subterranean voxels
    /// render as solid pitch-black (#08080A) anti-cheat cutaway stone, preventing players from Z-slicing into
    /// unmined mountains to scout hidden caverns or ore veins!
    /// </summary>
    public void UpdateCap(IVoxelVolume? volume, float currentSliceY, Vector3 centerPos, SubterraneanFogOfWarEngine? fogOfWar = null)
    {
        if (volume == null || currentSliceY >= SliceDisabledSentinel)
        {
            if (_meshInstance.Visible)
            {
                _meshInstance.Visible = false;
                _lastSliceY = int.MinValue;
            }
            return;
        }

        // Active cut block layer: voxels at sliceY whose top face is at sliceY + 1
        float flooredSliceY = MathF.Floor(currentSliceY);
        _capMaterial.SetShaderParameter("u_slice_y", flooredSliceY);
        int sliceY = (int)flooredSliceY - 1;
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
                DiscoveryState discovery = fogOfWar != null
                    ? fogOfWar.GetDiscoveryState(wx, sliceY, wz)
                    : DiscoveryState.ActiveLineOfSight;

                // Anti-Cheat Z-Slice Occlusion: if this voxel inside a mountain or underground is Undiscovered,
                // seal the slice plane with pitch-black cutaway stone (#08080A) even if a hidden cavern void lies here!
                if (discovery == DiscoveryState.Undiscovered)
                {
                    CoreVoxel currentUnseen = volume.GetVoxel(wx, sliceY, wz);
                    CoreVoxel aboveUnseen = volume.GetVoxel(wx, sliceY + 1, wz);
                    // Seal both solid mountain rock and hidden subterranean cavern voids underneath solid overburden
                    if (currentUnseen.IsSolid || aboveUnseen.IsSolid || sliceY < 56)
                    {
                        _grid[rowOffset + dx] = new CapCell(
                            active: true,
                            material: MaterialId.RockObsidian,
                            temperatureK: CoreVoxel.StandardRoomTemperatureK,
                            bioluminescence: 0,
                            mudSilt: 0,
                            discovery: DiscoveryState.Undiscovered
                        );
                        continue;
                    }
                }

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
                            mudSilt: current.CustomData.MudSiltLevel,
                            discovery: discovery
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

                // Authentic material color with Dwarf Fortress / Game Mash cutaway cap darkening (0.38),
                // or pitch-black (#08080A) anti-cheat blackout stone for Undiscovered mountain/cavern interiors!
                Color capColor;
                if (cell.Discovery == DiscoveryState.Undiscovered)
                {
                    capColor = new Color(0.03137f, 0.03137f, 0.03922f, 0.0f); // #08080A Pitch-Black Cutaway Stone
                }
                else
                {
                    SVector4 vCol = VoxelColorPalette.GetVoxelVertexColor(cell.Material, cell.TemperatureK, cell.Bioluminescence, cell.MudSilt, isUpwardFacing: true);
                    float dimFactor = cell.Discovery == DiscoveryState.ExploredFog ? 0.24f : 0.38f;
                    capColor = new Color(vCol.X * dimFactor, vCol.Y * dimFactor, vCol.Z * dimFactor, vCol.W);
                }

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
