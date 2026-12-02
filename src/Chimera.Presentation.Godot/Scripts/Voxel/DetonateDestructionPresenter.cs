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
/// - Renders up to 2,048 12.5cm micro-voxel debris particles in a SINGLE GPU MultiMeshInstance3D draw call.
/// - Meshes carved/detached StructuralBody bricks and damaged 1m terrain bricks into authentic CW-wound
///   discrete 8x8x8 micro-voxel ArrayMeshes (6-neighbor culled, zero fake BoxMesh scaling).
/// </summary>
public partial class DetonateDestructionPresenter : Node3D
{
    private readonly List<MeshInstance3D> _bodyMeshes = new();
    private readonly List<int> _bodyMeshedVoxelCounts = new();
    private readonly List<MeshInstance3D> _jointMarkers = new();
    private readonly Dictionary<(int X, int Y, int Z), MeshInstance3D> _damagedTerrainMeshes = new();
    private readonly DamagedMicroBrickRecord[] _terrainBrickSnapshotBuf = new DamagedMicroBrickRecord[128];

    private MultiMeshInstance3D _debrisMultiMesh = null!;
    private MultiMesh _multiMeshResource = null!;
    private StandardMaterial3D _vertexColorMat = null!;
    private StandardMaterial3D _hingeMat = null!;
    private Label3D _barnBeaconLabel = null!;
    private MeshInstance3D _shockwaveSphere = null!;
    private StandardMaterial3D _shockwaveMat = null!;
    private MeshInstance3D _tornadoFunnel = null!;
    private float _tornadoSpinAngle;
    private float _shockwaveTimer = -1.0f;
    private int _syncedBodyCount;
    private int _syncedJointCount;
    private int _syncedMicroRevision = -1;
    private int _syncedTerrainPoolVersion = -1;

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
            AlbedoColor = new Color(0.22f, 0.24f, 0.27f),
            Roughness = 0.45f,
            Metallic = 0.82f
        };

        // Single-draw-call GPU instanced micro-voxel debris pool (Teardown 12.5cm cubes)
        _multiMeshResource = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = 2048,
            VisibleInstanceCount = 0,
            Mesh = new BoxMesh { Size = new Vector3(1.0f, 1.0f, 1.0f) }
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

        // Floating 3D beacon label above the Showcase Barn (strictly Law VIII compliant: Command Chat [T])
        _barnBeaconLabel = new Label3D
        {
            Name = "DetonateBarnLabel",
            Text = "DETONATE x TEARDOWN BARN\n[T] /detonate  |  /barn reset",
            FontSize = 42,
            PixelSize = 0.012f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = new Color(1.0f, 0.85f, 0.35f),
            OutlineSize = 8
        };
        AddChild(_barnBeaconLabel);

        // Expanding translucent shockwave shell rendered briefly on detonation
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
            Mesh = new SphereMesh { Radius = 1.0f, Height = 2.0f },
            MaterialOverride = _shockwaveMat,
            Visible = false
        };
        AddChild(_shockwaveSphere);

        // Translucent swirling Rankine Vortex Tornado Funnel mesh (visible while /tornado is active)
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
            Mesh = BuildRankineFunnelMesh(bottomRadius: 1.6f, topRadius: 6.2f, height: 24.0f, radialSegments: 20),
            MaterialOverride = funnelMat,
            Visible = false
        };
        AddChild(_tornadoFunnel);
    }

    private static ArrayMesh BuildRankineFunnelMesh(float bottomRadius, float topRadius, float height, int radialSegments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float halfH = height * 0.5f;
        for (int i = 0; i < radialSegments; i++)
        {
            float a0 = (i / (float)radialSegments) * Mathf.Tau;
            float a1 = ((i + 1) / (float)radialSegments) * Mathf.Tau;
            float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
            float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

            var b0 = new Vector3(c0 * bottomRadius, -halfH, s0 * bottomRadius);
            var b1 = new Vector3(c1 * bottomRadius, -halfH, s1 * bottomRadius);
            var t0 = new Vector3(c0 * topRadius, halfH, s0 * topRadius);
            var t1 = new Vector3(c1 * topRadius, halfH, s1 * topRadius);

            st.SetNormal(new Vector3(c0, 0.2f, s0).Normalized()); st.AddVertex(b0);
            st.SetNormal(new Vector3(c1, 0.2f, s1).Normalized()); st.AddVertex(b1);
            st.SetNormal(new Vector3(c1, 0.2f, s1).Normalized()); st.AddVertex(t1);

            st.SetNormal(new Vector3(c0, 0.2f, s0).Normalized()); st.AddVertex(b0);
            st.SetNormal(new Vector3(c1, 0.2f, s1).Normalized()); st.AddVertex(t1);
            st.SetNormal(new Vector3(c0, 0.2f, s0).Normalized()); st.AddVertex(t0);
        }
        return st.Commit();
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

        // Sync live Rankine Tornado Funnel visual
        _tornadoFunnel.Visible = engine.IsTornadoActive;
        if (engine.IsTornadoActive)
        {
            _tornadoFunnel.Position = new Vector3(
                engine.TornadoPosition.X,
                engine.TornadoPosition.Y + 12.0f,
                engine.TornadoPosition.Z);
        }

        if (bodies.Length > 0)
        {
            ref readonly var anchor = ref bodies[0];
            _barnBeaconLabel.Position = new Vector3(anchor.Position.X + 2.0f, anchor.Position.Y + 4.4f, anchor.Position.Z);
            if (engine.IsTornadoActive || engine.CenterFlexSplitCount > 0 || engine.IntactPlanksDetachedCount > 0)
            {
                _barnBeaconLabel.Text =
                    $"TORNADO VORTEX {(engine.IsTornadoActive ? "ACTIVE" : "DONE")} | Intact Planks Lifted: {engine.IntactPlanksDetachedCount} | Mid-Span Splits: {engine.CenterFlexSplitCount}\n" +
                    $"Joints Snapped: {engine.BrokenJointCount} | CoW Micro-Bricks: {engine.CustomMicroDamageBodyCount} | [T] /tornado | /deck | /detonate";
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

            // Rebuild actual 8x8x8 discrete micro-voxel mesh whenever micro-voxels are carved off this body
            if (revisionChanged && _bodyMeshedVoxelCounts[i] != b.MicroVoxelCount)
            {
                var fullSize = new Vector3(b.HalfExtents.X * 2f, b.HalfExtents.Y * 2f, b.HalfExtents.Z * 2f);
                node.Mesh = BuildMicroBrickSurfaceMesh(in b.MicroBrick, fullSize, GetMaterialColor(b.Material));
                _bodyMeshedVoxelCounts[i] = b.MicroVoxelCount;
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
        }

        // Update GPU MultiMeshInstance3D for all active 12.5cm micro-voxel debris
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
            _multiMeshResource.SetInstanceColor(vis, GetMaterialColor(p.Material));
            vis++;
        }
        _multiMeshResource.VisibleInstanceCount = vis;
    }

    /// <summary>
    /// Syncs active damaged 1m terrain bricks from the Copy-on-Write pool into discrete 12.5cm
    /// micro-voxel surface meshes rendered directly at world voxel coordinates (x, y, z).
    /// Only rebuilds when <see cref="CopyOnWriteMicroBrickPool.Version"/> increments.
    /// </summary>
    public void SyncDamagedTerrainBricks(CopyOnWriteMicroBrickPool pool)
    {
        int ver = pool.Version;
        if (ver == _syncedTerrainPoolVersion) return;
        _syncedTerrainPoolVersion = ver;

        int count = pool.CopyActiveBricks(_terrainBrickSnapshotBuf);

        // Clear stale terrain brick meshes no longer active in CoW pool
        if (count == 0)
        {
            foreach (var kv in _damagedTerrainMeshes) kv.Value.QueueFree();
            _damagedTerrainMeshes.Clear();
            return;
        }

        var activeKeys = new HashSet<(int, int, int)>(count);
        for (int i = 0; i < count; i++)
        {
            ref readonly var rec = ref _terrainBrickSnapshotBuf[i];
            var key = (rec.X, rec.Y, rec.Z);
            activeKeys.Add(key);

            if (!_damagedTerrainMeshes.TryGetValue(key, out var mi))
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

            // Slight 1.004m outer offset prevents Z-fighting with adjacent macro terrain faces
            mi.Mesh = BuildMicroBrickSurfaceMesh(in rec.Brick, new Vector3(1.004f, 1.004f, 1.004f), GetMaterialColor(rec.Material));
        }

        List<(int, int, int)>? toRemove = null;
        foreach (var kv in _damagedTerrainMeshes)
        {
            if (!activeKeys.Contains(kv.Key))
            {
                toRemove ??= new List<(int, int, int)>();
                toRemove.Add(kv.Key);
            }
        }
        if (toRemove != null)
        {
            foreach (var k in toRemove)
            {
                _damagedTerrainMeshes[k].QueueFree();
                _damagedTerrainMeshes.Remove(k);
            }
        }
    }

    private void RebuildBodyNodes(ReadOnlySpan<StructuralBody> bodies)
    {
        foreach (var n in _bodyMeshes) n.QueueFree();
        _bodyMeshes.Clear();
        _bodyMeshedVoxelCounts.Clear();

        for (int i = 0; i < bodies.Length; i++)
        {
            ref readonly var b = ref bodies[i];
            var fullSize = new Vector3(b.HalfExtents.X * 2f, b.HalfExtents.Y * 2f, b.HalfExtents.Z * 2f);
            Color baseCol = GetMaterialColor(b.Material);
            // Crimson Desert damp-timber visual darkening driven continuously by Moisture01
            if (b.Moisture01 > 0.05f)
            {
                float darken = 1.0f - 0.42f * Math.Clamp(b.Moisture01, 0.0f, 1.0f);
                baseCol = new Color(baseCol.R * darken, baseCol.G * darken, baseCol.B * (darken * 1.06f));
            }
            var mi = new MeshInstance3D
            {
                Name = $"StructuralBody_{i}",
                Mesh = BuildMicroBrickSurfaceMesh(in b.MicroBrick, fullSize, baseCol),
                MaterialOverride = _vertexColorMat
            };
            AddChild(mi);
            _bodyMeshes.Add(mi);
            _bodyMeshedVoxelCounts.Add(b.MicroVoxelCount);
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
            var mi = new MeshInstance3D
            {
                Name = $"JointMarker_{j}",
                Mesh = new BoxMesh { Size = new Vector3(0.18f, 0.14f, 0.22f) },
                MaterialOverride = _hingeMat,
                Position = new Vector3(jt.AnchorWorldPos.X, jt.AnchorWorldPos.Y, jt.AnchorWorldPos.Z)
            };
            AddChild(mi);
            _jointMarkers.Add(mi);
        }
        _syncedJointCount = joints.Length;
    }

    private static Color GetMaterialColor(MaterialId mat) => mat switch
    {
        MaterialId.RockGranite => new Color(0.54f, 0.52f, 0.50f),
        MaterialId.RockBasalt => new Color(0.28f, 0.29f, 0.32f),
        MaterialId.RockLimestone => new Color(0.76f, 0.74f, 0.68f),
        MaterialId.RockSandstone => new Color(0.78f, 0.65f, 0.45f),
        MaterialId.RockShale => new Color(0.38f, 0.40f, 0.43f),
        MaterialId.WoodOak => new Color(0.46f, 0.29f, 0.16f),
        MaterialId.WoodPine => new Color(0.62f, 0.44f, 0.25f),
        MaterialId.SoilLoam => new Color(0.36f, 0.27f, 0.19f),
        MaterialId.SoilSand => new Color(0.82f, 0.75f, 0.55f),
        MaterialId.SoilClay => new Color(0.60f, 0.41f, 0.32f),
        _ => new Color(0.52f, 0.48f, 0.44f)
    };

    /// <summary>
    /// Builds a strict CW-wound, 6-neighbor face-culled discrete 8x8x8 micro-voxel ArrayMesh
    /// centered at origin with total dimensions <paramref name="fullSize"/>.
    /// Applies subtle hue-shifted directional shading per face (Law X) so carved micro-facets pop cleanly.
    /// </summary>
    private static ArrayMesh BuildMicroBrickSurfaceMesh(in MicroVoxelBrick8x8x8 brick, Vector3 fullSize, Color baseColor)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float sx = fullSize.X * 0.125f;
        float sy = fullSize.Y * 0.125f;
        float sz = fullSize.Z * 0.125f;
        float ox = -fullSize.X * 0.5f;
        float oy = -fullSize.Y * 0.5f;
        float oz = -fullSize.Z * 0.5f;

        Color topCol = baseColor.Lightened(0.12f);
        Color sideCol = baseColor;
        Color botCol = baseColor.Darkened(0.22f);

        for (int y = 0; y < 8; y++)
        {
            float y0 = oy + y * sy;
            float y1 = y0 + sy;
            for (int z = 0; z < 8; z++)
            {
                float z0 = oz + z * sz;
                float z1 = z0 + sz;
                for (int x = 0; x < 8; x++)
                {
                    if (!brick.GetSubVoxel(x, y, z)) continue;

                    float x0 = ox + x * sx;
                    float x1 = x0 + sx;

                    // Subtle per-subvoxel tonal grain so 12.5cm facets remain readable
                    float grain = (((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) & 7) * 0.014f - 0.049f;

                    // +Y Top (CW looking from +Y down)
                    if (!brick.GetSubVoxel(x, y + 1, z))
                        EmitQuadCw(st, new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), Vector3.Up, ShiftTone(topCol, grain));
                    // -Y Bottom (CW looking from -Y up)
                    if (!brick.GetSubVoxel(x, y - 1, z))
                        EmitQuadCw(st, new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x0, y0, z0), Vector3.Down, ShiftTone(botCol, grain));
                    // +Z Front (CW looking from +Z)
                    if (!brick.GetSubVoxel(x, y, z + 1))
                        EmitQuadCw(st, new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), Vector3.Back, ShiftTone(sideCol, grain));
                    // -Z Back (CW looking from -Z)
                    if (!brick.GetSubVoxel(x, y, z - 1))
                        EmitQuadCw(st, new Vector3(x1, y1, z0), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), Vector3.Forward, ShiftTone(sideCol, grain - 0.04f));
                    // +X Right (CW looking from +X)
                    if (!brick.GetSubVoxel(x + 1, y, z))
                        EmitQuadCw(st, new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), Vector3.Right, ShiftTone(sideCol, grain - 0.02f));
                    // -X Left (CW looking from -X)
                    if (!brick.GetSubVoxel(x - 1, y, z))
                        EmitQuadCw(st, new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), Vector3.Left, ShiftTone(sideCol, grain - 0.05f));
                }
            }
        }

        return st.Commit();
    }

    private static Color ShiftTone(Color c, float delta) => new Color(
        Math.Clamp(c.R + delta, 0f, 1f),
        Math.Clamp(c.G + delta, 0f, 1f),
        Math.Clamp(c.B + delta, 0f, 1f),
        1f);

    private static void EmitQuadCw(SurfaceTool st, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 normal, Color color)
    {
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(v0);
        st.AddVertex(v1);
        st.AddVertex(v2);

        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(v0);
        st.AddVertex(v2);
        st.AddVertex(v3);
    }
}
