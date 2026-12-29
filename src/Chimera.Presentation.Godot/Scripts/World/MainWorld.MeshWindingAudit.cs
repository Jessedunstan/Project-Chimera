using System;
using System.Collections.Generic;
using Godot;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private bool _pendingMeshWindingAudit;
    private int _meshWindingAuditFramesRemaining;

    private void ScheduleMeshWindingAudit()
    {
        _pendingMeshWindingAudit = true;
        _meshWindingAuditFramesRemaining = 12;
    }

    private void TickMeshWindingAudit()
    {
        if (!_pendingMeshWindingAudit) return;
        if (_meshWindingAuditFramesRemaining > 0)
        {
            _meshWindingAuditFramesRemaining--;
            return;
        }

        _pendingMeshWindingAudit = false;
        int failedMeshes = RunLiveMeshWindingAudit();
        GetTree().Quit(failedMeshes > 0 ? 1 : 0);
    }

    /// <summary>
    /// Walks every <see cref="MeshInstance3D"/> in the live scene tree and checks whether
    /// triangle winding matches Godot 4 clockwise (CW) front-face convention relative to vertex normals
    /// on every surface using backface culling (<c>CullModeEnum.Back</c>).
    /// </summary>
    public int RunLiveMeshWindingAudit()
    {
        var failures = new List<string>();
        int inspectedInstances = 0;
        int inspectedTriangles = 0;

        AuditNodeRecursive(this, ref inspectedInstances, ref inspectedTriangles, failures);

        GD.Print($"[MESH_WINDING_AUDIT] Inspected {inspectedInstances} MeshInstance3D nodes ({inspectedTriangles} triangles). Failures={failures.Count}");
        foreach (string f in failures)
        {
            GD.PrintErr($"[MESH_WINDING_FAIL] {f}");
        }

        return failures.Count;
    }

    private static void AuditNodeRecursive(
        Node node,
        ref int inspectedInstances,
        ref int inspectedTriangles,
        List<string> failures)
    {
        if (node is MeshInstance3D mi && mi.Mesh is ArrayMesh arrayMesh)
        {
            inspectedInstances++;
            int surfaceCount = arrayMesh.GetSurfaceCount();
            for (int s = 0; s < surfaceCount; s++)
            {
                if (arrayMesh.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles)
                {
                    continue;
                }

                Material? mat = mi.MaterialOverride ?? mi.GetActiveMaterial(s);
                if (mat is StandardMaterial3D std && std.CullMode == BaseMaterial3D.CullModeEnum.Disabled)
                {
                    continue;
                }
                if (mat is BaseMaterial3D bm && bm.CullMode == BaseMaterial3D.CullModeEnum.Front)
                {
                    continue;
                }
                if (mat is ShaderMaterial sm && sm.Shader != null &&
                    sm.Shader.Code.Contains("cull_disabled", StringComparison.Ordinal))
                {
                    continue;
                }

                global::Godot.Collections.Array arrays = arrayMesh.SurfaceGetArrays(s);
                if (arrays.Count <= (int)Mesh.ArrayType.Normal) continue;
                var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var norms = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                if (verts == null || norms == null || verts.Length == 0 || norms.Length != verts.Length) continue;

                var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                int triCount = (indices != null && indices.Length >= 3) ? indices.Length / 3 : verts.Length / 3;
                int inverted = 0;
                int validTris = 0;

                for (int t = 0; t < triCount; t++)
                {
                    int i0 = (indices != null && indices.Length >= 3) ? indices[t * 3] : t * 3;
                    int i1 = (indices != null && indices.Length >= 3) ? indices[t * 3 + 1] : t * 3 + 1;
                    int i2 = (indices != null && indices.Length >= 3) ? indices[t * 3 + 2] : t * 3 + 2;
                    if ((uint)i0 >= (uint)verts.Length || (uint)i1 >= (uint)verts.Length || (uint)i2 >= (uint)verts.Length)
                    {
                        continue;
                    }

                    Vector3 v0 = verts[i0];
                    Vector3 v1 = verts[i1];
                    Vector3 v2 = verts[i2];
                    Vector3 cross = (v1 - v0).Cross(v2 - v0);
                    if (cross.LengthSquared() < 1e-12f) continue;

                    Vector3 nAvg = norms[i0] + norms[i1] + norms[i2];
                    if (nAvg.LengthSquared() < 1e-12f) continue;

                    validTris++;
                    inspectedTriangles++;
                    // Godot 4 CW front-face: (v1 - v0) x (v2 - v0) points OPPOSITE to outward normal (dot < 0).
                    if (cross.Dot(nAvg) > 0.0f)
                    {
                        inverted++;
                    }
                }

                if (validTris > 0 && inverted > validTris / 10)
                {
                    string path = mi.GetPath().ToString();
                    failures.Add($"{path} (surface {s}): {inverted}/{validTris} triangles are CCW/inside-out ({(100.0f * inverted / validTris):F1}%)");
                }
            }
        }

        foreach (Node child in node.GetChildren())
        {
            AuditNodeRecursive(child, ref inspectedInstances, ref inspectedTriangles, failures);
        }
    }
}
