using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Geology;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Far-LOD Horizon Mountain Impostor Renderer for Project Chimera.
/// Renders distant towering mountain spires and high-relief peaks outside the 8-chunk (128m) active voxel streaming radius.
/// Consumes Cartographer landmark formations, rendering low-poly mountain silhouettes via a single MultiMeshInstance3D draw call.
/// In accordance with Law I (Snapshot isolation), Law II (Tactile primacy), and Law V (Zero hardcoding).
/// </summary>
public partial class HorizonMountainImpostorRenderer : Node3D
{
    private MultiMeshInstance3D? _multiMeshInstance;
    private ShaderMaterial? _material;
    private int _impostorCount;

    public int ImpostorCount => _impostorCount;

    public override void _Ready()
    {
        Name = "HorizonMountainImpostorRenderer";

        var shader = GD.Load<Shader>("res://Shaders/horizon_mountain.gdshader");
        _material = new ShaderMaterial
        {
            Shader = shader
        };

        var mesh = BuildMountainPeakMesh();

        var multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            InstanceCount = 0
        };

        _multiMeshInstance = new MultiMeshInstance3D
        {
            Name = "MountainMultiMesh",
            Multimesh = multiMesh,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off // Horizon mountains rely on atmospheric haze; off for peak 60fps
        };

        AddChild(_multiMeshInstance);
    }

    /// <summary>
    /// Computes the 3D world transform for an impostor mountain instance based on formation metrics.
    /// Anchors the base at the geological foundation elevation so the peak reaches exact WorldY.
    /// </summary>
    public static Transform3D ComputeInstanceTransform(int worldX, int worldY, int worldZ, float verticalReliefDrop)
    {
        HorizonMountainEvaluator.ComputeImpostorBounds(worldY, verticalReliefDrop, out float baseY, out float height, out float halfWidth);
        var origin = new Vector3(worldX, baseY, worldZ);

        // Deterministic pseudo-random rotation around Y based on world coordinates
        float angleRad = ((worldX * 37 + worldZ * 53) % 360) * (MathF.PI / 180.0f);
        var basis = new Basis(Vector3.Up, angleRad);
        basis = basis.Scaled(new Vector3(halfWidth, height, halfWidth));

        return new Transform3D(basis, origin);
    }

    /// <summary>
    /// Populates the MultiMesh with distant mountain formations discovered by the GeologicalFormationScanner.
    /// </summary>
    public void PopulateImpostors(IReadOnlyList<GeologicalFormation> formations)
    {
        if (_multiMeshInstance == null || formations == null)
        {
            return;
        }

        var candidates = new List<Transform3D>(formations.Count);
        for (int i = 0; i < formations.Count; i++)
        {
            var f = formations[i];
            if (HorizonMountainEvaluator.IsHorizonImpostorCandidate(f.Type, f.WorldY, f.VerticalReliefDrop))
            {
                var xform = ComputeInstanceTransform(f.WorldX, f.WorldY, f.WorldZ, f.VerticalReliefDrop);
                candidates.Add(xform);
            }
        }

        _impostorCount = candidates.Count;
        var multiMesh = _multiMeshInstance.Multimesh;
        multiMesh.InstanceCount = _impostorCount;

        for (int i = 0; i < _impostorCount; i++)
        {
            multiMesh.SetInstanceTransform(i, candidates[i]);
        }

        GD.Print($"[Chimera] Horizon Mountain Impostor Renderer: Spawned {_impostorCount} Far-LOD mountain silhouettes.");
    }

    /// <summary>
    /// Constructs a low-poly faceted mountain peak mesh (octagonal pyramid with craggy ridgelines).
    /// Unit dimensions: Base centered at (0, 0, 0), apex peak at (0, 1.0, 0).
    /// </summary>
    private static ArrayMesh BuildMountainPeakMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 8-sided base perimeter (Unit radius 0.5)
        int segments = 8;
        var baseVertices = new Vector3[segments];
        for (int i = 0; i < segments; i++)
        {
            float theta = i * (MathF.PI * 2.0f / segments);
            // Slight jitter on alternate vertices to simulate natural geological ridge unevenness
            float r = (i % 2 == 0) ? 0.50f : 0.44f;
            baseVertices[i] = new Vector3(MathF.Cos(theta) * r, 0.0f, MathF.Sin(theta) * r);
        }

        var apex = new Vector3(0.0f, 1.0f, 0.0f);

        // Craggy side facets with CCW winding (facing outward)
        for (int i = 0; i < segments; i++)
        {
            int next = (i + 1) % segments;
            var v0 = baseVertices[i];
            var v1 = baseVertices[next];

            var normal = (v1 - v0).Cross(apex - v0).Normalized();

            st.SetNormal(normal);
            st.SetUV(new Vector2(0.5f, 1.0f));
            st.AddVertex(apex);

            st.SetNormal(normal);
            st.SetUV(new Vector2(0.0f, 0.0f));
            st.AddVertex(v0);

            st.SetNormal(normal);
            st.SetUV(new Vector2(1.0f, 0.0f));
            st.AddVertex(v1);
        }

        // Base quads/triangles closing the bottom
        var bottomNormal = Vector3.Down;
        var baseCenter = Vector3.Zero;
        for (int i = 0; i < segments; i++)
        {
            int next = (i + 1) % segments;
            st.SetNormal(bottomNormal);
            st.SetUV(new Vector2(0.5f, 0.5f));
            st.AddVertex(baseCenter);

            st.SetNormal(bottomNormal);
            st.SetUV(new Vector2(0.0f, 0.0f));
            st.AddVertex(baseVertices[next]);

            st.SetNormal(bottomNormal);
            st.SetUV(new Vector2(1.0f, 0.0f));
            st.AddVertex(baseVertices[i]);
        }

        st.GenerateNormals();
        return st.Commit();
    }
}
