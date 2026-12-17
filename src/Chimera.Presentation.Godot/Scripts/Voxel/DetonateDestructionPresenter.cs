using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Godot;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Model-View isolated Godot 4.7.2 presenter for the Hybrid Detonate x Teardown Destruction Engine
/// and Copy-on-Write 8x8x8 (12.5cm) Micro-Voxel terrain carving.
/// - Zero banned primitives (zero BoxMesh, zero SphereMesh, zero CylinderMesh — strict Law IV &amp; X).
/// - Renders true isotropic 12.5cm micro-voxel grids (sx == sy == sz == grid.VoxelSizeMeters, zero stretched 8x8x8).
/// - Queries authoritative VoxelColorPalette.GetBaseColor for ALL materials (Oak, Pine, Redwood, TowerCap, rocks, metals).
/// </summary>
public partial class DetonateDestructionPresenter : Node3D
{
    private readonly List<MeshInstance3D> _bodyMeshes = new();
    private readonly List<int> _bodyMeshedVoxelCounts = new();
    private readonly List<uint> _bodyMeshedGenerations = new();
    private readonly List<float> _bodyMeshedMoistures = new();
    private readonly List<MeshInstance3D> _jointMarkers = new();
    private readonly Dictionary<(int X, int Y, int Z), MeshInstance3D> _damagedTerrainMeshes = new();
    private readonly Dictionary<(int X, int Y, int Z), (MaterialId Mat, MicroVoxelBrick8x8x8 Brick)> _syncedBrickStates = new();
    private readonly HashSet<(int X, int Y, int Z)> _activeBrickKeys = new();
    private readonly List<(int X, int Y, int Z)> _removeBrickKeys = new();
    private DamagedMicroBrickRecord[] _terrainBrickSnapshotBuf = new DamagedMicroBrickRecord[128];

    private MultiMeshInstance3D _debrisMultiMesh = null!;
    private MultiMesh _multiMeshResource = null!;
    private StandardMaterial3D _vertexColorMat = null!;
    private StandardMaterial3D _hingeMat = null!;
    private Label3D _barnBeaconLabel = null!;
    private MeshInstance3D _shockwaveSphere = null!;
    private StandardMaterial3D _shockwaveMat = null!;
    private MeshInstance3D _tornadoFunnel = null!;
    private ArrayMesh _hingeJointMesh = null!;
    private ArrayMesh _nailJointMesh = null!;
    private ArrayMesh _boltJointMesh = null!;
    private ArrayMesh _timberJointMesh = null!;
    private float _tornadoSpinAngle;
    private float _shockwaveTimer = -1.0f;
    private int _syncedBodyCount;
    private int _syncedJointCount;
    private int _syncedMicroRevision = -1;
    private int _syncedTerrainPoolVersion = -1;

    public void SetOverlayLabelsVisible(bool visible)
    {
        if (_barnBeaconLabel != null)
            _barnBeaconLabel.Visible = visible;
    }

    public override void _Ready()
    {
        Name = "DetonateDestructionPresenter";

        _vertexColorMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.86f,
            Metallic = 0.04f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _hingeMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.45f,
            Metallic = 0.80f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        // Procedural CW-wound discrete micro-voxel fastener meshes (zero BoxMesh primitives!)
        _hingeJointMesh = BuildJointMicroVoxelMesh(StructuralJointType.Hinge);
        _nailJointMesh = BuildJointMicroVoxelMesh(StructuralJointType.Nail);
        _boltJointMesh = BuildJointMicroVoxelMesh(StructuralJointType.SteelBolt);
        _timberJointMesh = BuildJointMicroVoxelMesh(StructuralJointType.MortiseTenonTimber);

        // Single-draw-call GPU instanced micro-voxel debris pool using procedural CW-wound ArrayMesh (zero BoxMesh!)
        _multiMeshResource = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = 2048,
            VisibleInstanceCount = 0,
            Mesh = BuildUnitVoxelArrayMesh()
        };

        _debrisMultiMesh = new MultiMeshInstance3D
        {
            Name = "MicroVoxelDebrisMultiMesh",
            Multimesh = _multiMeshResource,
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.85f
            }
        };
        AddChild(_debrisMultiMesh);

        _barnBeaconLabel = new Label3D
        {
            Name = "DetonateBarnLabel",
            Text = "DETONATE BARN + COMMANDER PLANK DECK (1x4x40)\n[T] /detonate  |  /tornado  |  /deck  |  /barn",
            FontSize = 42,
            PixelSize = 0.012f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = new Color(1.0f, 0.85f, 0.35f),
            OutlineSize = 8,
            Visible = false // Default OFF to keep courtyard vista clean; toggled via [B]
        };
        AddChild(_barnBeaconLabel);

        // Procedural faceted geodesic shockwave ArrayMesh (zero SphereMesh!)
        _shockwaveMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.62f, 0.18f, 0.55f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.55f, 0.15f),
            EmissionEnergyMultiplier = 2.5f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        _shockwaveSphere = new MeshInstance3D
        {
            Name = "BlastShockwaveShell",
            Mesh = BuildFacetedShockwaveArrayMesh(latSegs: 10, lonSegs: 16),
            MaterialOverride = _shockwaveMat,
            Visible = false
        };
        AddChild(_shockwaveSphere);

        // Procedural swirling vortex funnel ArrayMesh (zero CylinderMesh!)
        var funnelMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.68f, 0.72f, 0.78f, 0.34f),
            EmissionEnabled = true,
            Emission = new Color(0.32f, 0.38f, 0.46f),
            EmissionEnergyMultiplier = 0.45f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 0.95f
        };
        _tornadoFunnel = new MeshInstance3D
        {
            Name = "RankineTornadoFunnel",
            Mesh = BuildProceduralVortexFunnelArrayMesh(bottomRadius: 1.6f, topRadius: 6.2f, height: 24.0f, radialSegs: 20),
            MaterialOverride = funnelMat,
            Visible = false
        };
        AddChild(_tornadoFunnel);
    }

    public void TriggerShockwaveVisual(Vector3 blastOrigin)
    {
        _shockwaveSphere.Position = blastOrigin;
        _shockwaveSphere.Scale = new Vector3(0.35f, 0.35f, 0.35f);
        _shockwaveSphere.Visible = true;
        _shockwaveTimer = 0.0f;
    }

    public override void _Process(double delta)
    {
        if (_shockwaveTimer >= 0.0f)
        {
            _shockwaveTimer += (float)delta;
            float t = _shockwaveTimer / 0.28f;
            if (t >= 1.0f)
            {
                _shockwaveTimer = -1.0f;
                _shockwaveSphere.Visible = false;
            }
            else
            {
                float radius = 0.35f + t * 5.2f;
                _shockwaveSphere.Scale = new Vector3(radius, radius, radius);
                _shockwaveMat.AlbedoColor = new Color(1.0f, 0.62f, 0.18f, (1.0f - t) * 0.52f);
            }
        }

        if (_tornadoFunnel.Visible)
        {
            _tornadoSpinAngle += (float)delta * 9.5f;
            _tornadoFunnel.Rotation = new Vector3(0f, _tornadoSpinAngle, 0.06f * MathF.Sin(_tornadoSpinAngle * 0.5f));
        }
    }

    public void SyncFromEngine(DetonateStructuralJointEngine engine)
    {
        var bodies = engine.Bodies;
        bool revisionChanged = _syncedMicroRevision != engine.MicroMeshRevision;
        if (_syncedBodyCount != bodies.Length)
        {
            RebuildBodyNodes(bodies);
            _syncedMicroRevision = engine.MicroMeshRevision;
            revisionChanged = false;
        }

        _tornadoFunnel.Visible = engine.IsTornadoActive;
        if (engine.IsTornadoActive)
        {
            _tornadoFunnel.Position = new Vector3(
                engine.TornadoPosition.X,
                engine.TornadoPosition.Y,
                engine.TornadoPosition.Z);
        }

        if (bodies.Length > 0)
        {
            ref readonly var anchor = ref bodies[0];
            _barnBeaconLabel.Position = new Vector3(anchor.Position.X + 2.0f, anchor.Position.Y + 4.4f, anchor.Position.Z);
            if (engine.IsTornadoActive || engine.CenterFlexSplitCount > 0 || engine.IntactPlanksDetachedCount > 0)
            {
                _barnBeaconLabel.Text =
                    $"TORNADO VORTEX {(engine.IsTornadoActive ? "ACTIVE" : "DONE")} | Intact Planks: {engine.IntactPlanksDetachedCount} | Mid-Span Splits: {engine.CenterFlexSplitCount} | World Wood: {engine.WorldWoodBlocksDetachedCount}\n" +
                    $"Joints Snapped: {engine.BrokenJointCount} | 12.5cm Voxels Carved: {engine.TotalMicroVoxelsCarved} | [T] /tornado | /deck | /detonate";
            }
            else
            {
                _barnBeaconLabel.Text = engine.BrokenJointCount == 0
                    ? "DETONATE BARN + COMMANDER PLANK DECK (1x4x40)\n[T] /detonate  |  /tornado  |  /deck  |  /barn"
                    : $"DETONATED! Joints Snapped: {engine.BrokenJointCount} | 12.5cm Voxels: {engine.TotalMicroVoxelsCarved}\n[T] /detonate  |  /tornado  |  /deck  |  /barn";
            }
        }

        for (int i = 0; i < bodies.Length; i++)
        {
            ref readonly var b = ref bodies[i];
            var node = _bodyMeshes[i];
            node.Visible = b.IsActive && b.MicroVoxelCount > 0;
            if (!node.Visible) continue;

            bool needsRebuild =
                _bodyMeshedGenerations[i] != b.BodyGeneration ||
                (revisionChanged && _bodyMeshedVoxelCounts[i] != b.MicroVoxelCount) ||
                MathF.Abs(_bodyMeshedMoistures[i] - b.Moisture01) >= 0.05f;
            if (needsRebuild)
            {
                node.Mesh = BuildIsotropicMicroGridMesh(in b.MicroGrid, GetAuthoritativeColor(b.Material, b.Moisture01));
                _bodyMeshedVoxelCounts[i] = b.MicroVoxelCount;
                _bodyMeshedGenerations[i] = b.BodyGeneration;
                _bodyMeshedMoistures[i] = b.Moisture01;
            }

            var pos = new Vector3(b.Position.X, b.Position.Y, b.Position.Z);
            var rot = new Quaternion(b.Orientation.X, b.Orientation.Y, b.Orientation.Z, b.Orientation.W);
            node.Transform = new Transform3D(new Basis(rot), pos);
        }
        _syncedMicroRevision = engine.MicroMeshRevision;

        var joints = engine.Joints;
        if (_syncedJointCount != joints.Length)
        {
            RebuildJointNodes(joints);
        }

        for (int j = 0; j < joints.Length; j++)
        {
            ref readonly var jt = ref joints[j];
            _jointMarkers[j].Visible = !jt.IsBroken;
            if (!jt.IsBroken)
            {
                _jointMarkers[j].Position = new Vector3(jt.AnchorWorldPos.X, jt.AnchorWorldPos.Y, jt.AnchorWorldPos.Z);
            }
        }

        var debris = engine.Debris;
        int vis = 0;
        for (int d = 0; d < debris.Length && vis < _multiMeshResource.InstanceCount; d++)
        {
            ref readonly var p = ref debris[d];
            if (!p.IsActive) continue;

            var tPos = new Vector3(p.Position.X, p.Position.Y, p.Position.Z);
            float spin = p.AgeSeconds * 4.5f;
            var basis = Basis.FromEuler(new Vector3(spin, spin * 1.3f, spin * 0.7f))
                .Scaled(new Vector3(p.ScaleMeters, p.ScaleMeters, p.ScaleMeters));

            _multiMeshResource.SetInstanceTransform(vis, new Transform3D(basis, tPos));
            _multiMeshResource.SetInstanceColor(vis, GetAuthoritativeColor(p.Material, 0f));
            vis++;
        }
        _multiMeshResource.VisibleInstanceCount = vis;
    }

    public void SyncDamagedTerrainBricks(CopyOnWriteMicroBrickPool pool)
    {
        int ver = pool.Version;
        if (ver == _syncedTerrainPoolVersion) return;
        _syncedTerrainPoolVersion = ver;

        int activeTotal = pool.ActiveBrickCount;
        if (activeTotal > _terrainBrickSnapshotBuf.Length)
        {
            int newCap = Math.Max(activeTotal, _terrainBrickSnapshotBuf.Length * 2);
            _terrainBrickSnapshotBuf = new DamagedMicroBrickRecord[newCap];
        }
        int count = pool.CopyActiveBricks(_terrainBrickSnapshotBuf);
        if (count == 0)
        {
            foreach (var kv in _damagedTerrainMeshes) kv.Value.QueueFree();
            _damagedTerrainMeshes.Clear();
            _syncedBrickStates.Clear();
            return;
        }

        _activeBrickKeys.Clear();
        for (int i = 0; i < count; i++)
        {
            ref readonly var rec = ref _terrainBrickSnapshotBuf[i];
            if (rec.Brick.IsEmpty) continue;
            var key = (rec.X, rec.Y, rec.Z);
            _activeBrickKeys.Add(key);

            bool isNew = !_damagedTerrainMeshes.TryGetValue(key, out var mi);
            if (isNew)
            {
                mi = new MeshInstance3D
                {
                    Name = $"DamagedMicroBrick_{rec.X}_{rec.Y}_{rec.Z}",
                    MaterialOverride = _vertexColorMat,
                    Position = new Vector3(rec.X + 0.5f, rec.Y + 0.5f, rec.Z + 0.5f)
                };
                AddChild(mi);
                _damagedTerrainMeshes[key] = mi;
            }

            if (isNew || !_syncedBrickStates.TryGetValue(key, out var prev) || prev.Mat != rec.Material || !prev.Brick.Equals(rec.Brick))
            {
                var iso = IsotropicMicroVoxelGrid.CreateFromBrick8x8x8(in rec.Brick);
                mi!.Mesh = BuildIsotropicMicroGridMesh(in iso, GetAuthoritativeColor(rec.Material, 0f));
                _syncedBrickStates[key] = (rec.Material, rec.Brick);
            }
        }

        _removeBrickKeys.Clear();
        foreach (var kv in _damagedTerrainMeshes)
        {
            if (!_activeBrickKeys.Contains(kv.Key))
                _removeBrickKeys.Add(kv.Key);
        }
        for (int i = 0; i < _removeBrickKeys.Count; i++)
        {
            var k = _removeBrickKeys[i];
            _damagedTerrainMeshes[k].QueueFree();
            _damagedTerrainMeshes.Remove(k);
            _syncedBrickStates.Remove(k);
        }
    }

    private void RebuildBodyNodes(ReadOnlySpan<StructuralBody> bodies)
    {
        foreach (var n in _bodyMeshes) n.QueueFree();
        _bodyMeshes.Clear();
        _bodyMeshedVoxelCounts.Clear();
        _bodyMeshedGenerations.Clear();
        _bodyMeshedMoistures.Clear();

        for (int i = 0; i < bodies.Length; i++)
        {
            ref readonly var b = ref bodies[i];
            Color baseCol = GetAuthoritativeColor(b.Material, b.Moisture01);
            var mi = new MeshInstance3D
            {
                Name = $"StructuralBody_{i}",
                Mesh = BuildIsotropicMicroGridMesh(in b.MicroGrid, baseCol),
                MaterialOverride = _vertexColorMat
            };
            AddChild(mi);
            _bodyMeshes.Add(mi);
            _bodyMeshedVoxelCounts.Add(b.MicroVoxelCount);
            _bodyMeshedGenerations.Add(b.BodyGeneration);
            _bodyMeshedMoistures.Add(b.Moisture01);
        }
        _syncedBodyCount = bodies.Length;
    }

    private void RebuildJointNodes(ReadOnlySpan<StructuralJoint> joints)
    {
        foreach (var n in _jointMarkers) n.QueueFree();
        _jointMarkers.Clear();

        for (int j = 0; j < joints.Length; j++)
        {
            ref readonly var jt = ref joints[j];
            ArrayMesh jointMesh = jt.Type switch
            {
                StructuralJointType.Hinge => _hingeJointMesh,
                StructuralJointType.Nail => _nailJointMesh,
                StructuralJointType.SteelBolt => _boltJointMesh,
                _ => _timberJointMesh
            };
            var mi = new MeshInstance3D
            {
                Name = $"JointMarker_{j}",
                Mesh = jointMesh,
                MaterialOverride = _hingeMat,
                Position = new Vector3(jt.AnchorWorldPos.X, jt.AnchorWorldPos.Y, jt.AnchorWorldPos.Z)
            };
            AddChild(mi);
            _jointMarkers.Add(mi);
        }
        _syncedJointCount = joints.Length;
    }

    /// <summary>
    /// Queries authoritative VoxelColorPalette.GetBaseColor for ALL registered materials
    /// (including WoodOak, WoodPine, WoodRedwood, WoodTowerCap) and modulates wetness continuously.
    /// </summary>
    private static Color GetAuthoritativeColor(MaterialId mat, float moisture01)
    {
        var rgb = VoxelColorPalette.GetBaseColor(mat);
        Color col = new Color(rgb.X, rgb.Y, rgb.Z);
        if (moisture01 > 0.04f)
        {
            float darken = 1.0f - 0.42f * Math.Clamp(moisture01, 0.0f, 1.0f);
            col = new Color(col.R * darken, col.G * darken, col.B * (darken * 1.06f));
        }
        return col;
    }

    /// <summary>
    /// Builds a strict CW-wound, 6-neighbor face-culled TRUE ISOTROPIC micro-voxel ArrayMesh
    /// where every cell has strictly identical dimensions (s x s x s, default 0.125m = 12.5cm).
    /// Zero stretched 8x8x8 proxies!
    /// </summary>
    private static ArrayMesh BuildIsotropicMicroGridMesh(in IsotropicMicroVoxelGrid grid, Color baseColor)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float s = grid.VoxelSizeMeters; // Strictly isotropic across X, Y, Z!
        int dx = grid.DimX;
        int dy = grid.DimY;
        int dz = grid.DimZ;
        float ox = -dx * s * 0.5f;
        float oy = -dy * s * 0.5f;
        float oz = -dz * s * 0.5f;

        Color topCol = baseColor.Lightened(0.12f);
        Color sideCol = baseColor;
        Color botCol = baseColor.Darkened(0.22f);

        for (int y = 0; y < dy; y++)
        {
            float y0 = oy + y * s;
            float y1 = y0 + s;
            for (int z = 0; z < dz; z++)
            {
                float z0 = oz + z * s;
                float z1 = z0 + s;
                for (int x = 0; x < dx; x++)
                {
                    if (!grid.GetVoxel(x, y, z)) continue;

                    float x0 = ox + x * s;
                    float x1 = x0 + s;
                    float grain = (((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) & 7) * 0.014f - 0.049f;

                    if (!grid.GetVoxel(x, y + 1, z))
                        EmitQuadCw(st, new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), Vector3.Up, ShiftTone(topCol, grain));
                    if (!grid.GetVoxel(x, y - 1, z))
                        EmitQuadCw(st, new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x0, y0, z0), Vector3.Down, ShiftTone(botCol, grain));
                    if (!grid.GetVoxel(x, y, z + 1))
                        EmitQuadCw(st, new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), Vector3.Back, ShiftTone(sideCol, grain));
                    if (!grid.GetVoxel(x, y, z - 1))
                        EmitQuadCw(st, new Vector3(x1, y1, z0), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), Vector3.Forward, ShiftTone(sideCol, grain - 0.04f));
                    if (!grid.GetVoxel(x + 1, y, z))
                        EmitQuadCw(st, new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), Vector3.Right, ShiftTone(sideCol, grain - 0.02f));
                    if (!grid.GetVoxel(x - 1, y, z))
                        EmitQuadCw(st, new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), Vector3.Left, ShiftTone(sideCol, grain - 0.03f));
                }
            }
        }

        return st.Commit();
    }

    /// <summary>
    /// Procedural CW-wound 1x1x1 unit voxel ArrayMesh for MultiMeshInstance3D debris (replaces banned BoxMesh).
    /// </summary>
    private static ArrayMesh BuildUnitVoxelArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        EmitMicroCube(st, Vector3.Zero, new Vector3(1f, 1f, 1f), Colors.White);
        return st.Commit();
    }

    /// <summary>
    /// Procedural micro-voxel fastener ArrayMesh (replaces banned BoxMesh on structural joints).
    /// </summary>
    private static ArrayMesh BuildJointMicroVoxelMesh(StructuralJointType type)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        switch (type)
        {
            case StructuralJointType.Hinge:
                // Iron hinge barrel + 2 strap leaves built from discrete micro-facets
                Color ironCol = GetAuthoritativeColor(MaterialId.MetalIron, 0f);
                EmitMicroCube(st, new Vector3(0f, 0f, 0.04f), new Vector3(0.06f, 0.16f, 0.06f), ironCol.Darkened(0.18f));
                EmitMicroCube(st, new Vector3(-0.08f, 0f, 0.02f), new Vector3(0.14f, 0.08f, 0.03f), ironCol);
                EmitMicroCube(st, new Vector3(0.08f, 0f, 0.02f), new Vector3(0.14f, 0.08f, 0.03f), ironCol);
                break;
            case StructuralJointType.Nail:
                // Forged iron nail head + shank
                Color nailCol = GetAuthoritativeColor(MaterialId.MetalPigIron, 0f);
                EmitMicroCube(st, new Vector3(0f, 0.03f, 0f), new Vector3(0.05f, 0.025f, 0.05f), nailCol.Lightened(0.08f));
                EmitMicroCube(st, new Vector3(0f, -0.02f, 0f), new Vector3(0.02f, 0.08f, 0.02f), nailCol.Darkened(0.10f));
                break;
            case StructuralJointType.SteelBolt:
                // Hexagonal-profile steel bolt flange + nut
                Color steelCol = GetAuthoritativeColor(MaterialId.MetalSteel, 0f);
                EmitMicroCube(st, new Vector3(0f, 0.03f, 0f), new Vector3(0.09f, 0.04f, 0.09f), steelCol.Lightened(0.06f));
                EmitMicroCube(st, new Vector3(0f, -0.03f, 0f), new Vector3(0.07f, 0.06f, 0.07f), steelCol.Darkened(0.16f));
                break;
            default:
                // Mortise-tenon timber dowel peg
                Color timberCol = GetAuthoritativeColor(MaterialId.WoodOak, 0f);
                EmitMicroCube(st, Vector3.Zero, new Vector3(0.12f, 0.10f, 0.12f), timberCol.Darkened(0.12f));
                break;
        }
        return st.Commit();
    }

    /// <summary>
    /// Procedural faceted shockwave ArrayMesh (replaces banned SphereMesh).
    /// </summary>
    private static ArrayMesh BuildFacetedShockwaveArrayMesh(int latSegs, int lonSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int lat = 0; lat < latSegs; lat++)
        {
            float th0 = MathF.PI * lat / latSegs;
            float th1 = MathF.PI * (lat + 1) / latSegs;
            for (int lon = 0; lon < lonSegs; lon++)
            {
                float ph0 = 2f * MathF.PI * lon / lonSegs;
                float ph1 = 2f * MathF.PI * (lon + 1) / lonSegs;
                Vector3 p00 = SpherePt(th0, ph0);
                Vector3 p10 = SpherePt(th1, ph0);
                Vector3 p11 = SpherePt(th1, ph1);
                Vector3 p01 = SpherePt(th0, ph1);
                Vector3 n = (p00 + p10 + p11 + p01).Normalized();
                EmitQuadCw(st, p00, p01, p11, p10, n, Colors.White);
            }
        }
        return st.Commit();
    }

    /// <summary>
    /// Procedural tapered vortex funnel ArrayMesh (replaces banned CylinderMesh).
    /// </summary>
    private static ArrayMesh BuildProceduralVortexFunnelArrayMesh(float bottomRadius, float topRadius, float height, int radialSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int rings = 6;
        for (int r = 0; r < rings; r++)
        {
            float t0 = r / (float)rings;
            float t1 = (r + 1) / (float)rings;
            float y0 = t0 * height;
            float y1 = t1 * height;
            float rad0 = Mathf.Lerp(bottomRadius, topRadius, t0 * t0 * 0.6f + t0 * 0.4f);
            float rad1 = Mathf.Lerp(bottomRadius, topRadius, t1 * t1 * 0.6f + t1 * 0.4f);

            for (int s = 0; s < radialSegs; s++)
            {
                float a0 = 2f * MathF.PI * s / radialSegs;
                float a1 = 2f * MathF.PI * (s + 1) / radialSegs;
                Vector3 p00 = new(MathF.Cos(a0) * rad0, y0, MathF.Sin(a0) * rad0);
                Vector3 p01 = new(MathF.Cos(a1) * rad0, y0, MathF.Sin(a1) * rad0);
                Vector3 p11 = new(MathF.Cos(a1) * rad1, y1, MathF.Sin(a1) * rad1);
                Vector3 p10 = new(MathF.Cos(a0) * rad1, y1, MathF.Sin(a0) * rad1);
                Vector3 n = new Vector3(MathF.Cos((a0 + a1) * 0.5f), 0.15f, MathF.Sin((a0 + a1) * 0.5f)).Normalized();
                EmitQuadCw(st, p10, p11, p01, p00, n, Colors.White);
            }
        }
        return st.Commit();
    }

    private static Vector3 SpherePt(float theta, float phi) =>
        new(MathF.Sin(theta) * MathF.Cos(phi), MathF.Cos(theta), MathF.Sin(theta) * MathF.Sin(phi));

    private static void EmitMicroCube(SurfaceTool st, Vector3 center, Vector3 size, Color col)
    {
        Vector3 h = size * 0.5f;
        float x0 = center.X - h.X, x1 = center.X + h.X;
        float y0 = center.Y - h.Y, y1 = center.Y + h.Y;
        float z0 = center.Z - h.Z, z1 = center.Z + h.Z;
        EmitQuadCw(st, new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), Vector3.Up, col.Lightened(0.10f));
        EmitQuadCw(st, new(x0, y0, z1), new(x1, y0, z1), new(x1, y0, z0), new(x0, y0, z0), Vector3.Down, col.Darkened(0.18f));
        EmitQuadCw(st, new(x0, y1, z1), new(x1, y1, z1), new(x1, y0, z1), new(x0, y0, z1), Vector3.Back, col);
        EmitQuadCw(st, new(x1, y1, z0), new(x0, y1, z0), new(x0, y0, z0), new(x1, y0, z0), Vector3.Forward, col.Darkened(0.05f));
        EmitQuadCw(st, new(x1, y1, z1), new(x1, y1, z0), new(x1, y0, z0), new(x1, y0, z1), Vector3.Right, col.Darkened(0.03f));
        EmitQuadCw(st, new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z1), new(x0, y0, z0), Vector3.Left, col.Darkened(0.04f));
    }

    private static Color ShiftTone(Color c, float delta) =>
        new(Math.Clamp(c.R + delta, 0f, 1f), Math.Clamp(c.G + delta, 0f, 1f), Math.Clamp(c.B + delta, 0f, 1f));

    private static void EmitQuadCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color color)
    {
        st.SetNormal(normal); st.SetColor(color); st.AddVertex(a);
        st.SetNormal(normal); st.SetColor(color); st.AddVertex(b);
        st.SetNormal(normal); st.SetColor(color); st.AddVertex(c);

        st.SetNormal(normal); st.SetColor(color); st.AddVertex(a);
        st.SetNormal(normal); st.SetColor(color); st.AddVertex(c);
        st.SetNormal(normal); st.SetColor(color); st.AddVertex(d);
    }
}
