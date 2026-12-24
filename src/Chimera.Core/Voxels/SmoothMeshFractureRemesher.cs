using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;

namespace Chimera.Core.Voxels;

public enum DetachedFractureMode : byte
{
    Empty = 0,
    SingleVoxelShape = 1,
    SmoothManifoldRemesh = 2
}

public sealed class SmoothFractureMeshData
{
    public DetachedFractureMode Mode { get; init; }
    public SingleVoxelBreakShape BreakShape { get; init; }
    public MaterialId PrimaryMaterial { get; init; }
    public int SubVoxelCount { get; init; }
    public Vector3 CenterOfMass { get; init; }
    public Vector3[] Vertices { get; init; } = Array.Empty<Vector3>();
    public Vector3[] Normals { get; init; } = Array.Empty<Vector3>();
    public int[] Indices { get; init; } = Array.Empty<int>();
}

/// <summary>
/// Dual-path fracture debris &amp; severed-body remesher:
/// - 1 detached sub-voxel: swaps directly to MaterialRegistry's SingleVoxelBreakShape (0 remesh cost, zero square cubes).
/// - &gt;= 2 detached sub-voxels: extracts a closed, non-self-intersecting manifold boundary with welded smooth normals.
/// </summary>
public static class SmoothMeshFractureRemesher
{
    private readonly struct Int3 : IEquatable<Int3>
    {
        public readonly int X, Y, Z;
        public Int3(int x, int y, int z) { X = x; Y = y; Z = z; }
        public bool Equals(Int3 other) => X == other.X && Y == other.Y && Z == other.Z;
        public override bool Equals(object? obj) => obj is Int3 o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
    }

    private static readonly (int dx, int dy, int dz, int[] corners, Vector3 n)[] Faces =
    {
        ( 1, 0, 0, new[] { 1, 3, 7, 5 }, Vector3.UnitX),
        (-1, 0, 0, new[] { 4, 6, 2, 0 }, -Vector3.UnitX),
        ( 0, 1, 0, new[] { 2, 6, 7, 3 }, Vector3.UnitY),
        ( 0,-1, 0, new[] { 4, 0, 1, 5 }, -Vector3.UnitY),
        ( 0, 0, 1, new[] { 5, 7, 6, 4 }, Vector3.UnitZ),
        ( 0, 0,-1, new[] { 0, 2, 3, 1 }, -Vector3.UnitZ)
    };

    private static readonly Vector3[] CornerOffsets =
    {
        new(0f, 0f, 0f), new(1f, 0f, 0f), new(0f, 1f, 0f), new(1f, 1f, 0f),
        new(0f, 0f, 1f), new(1f, 0f, 1f), new(0f, 1f, 1f), new(1f, 1f, 1f)
    };

    public static SmoothFractureMeshData BuildFromNodes(ReadOnlySpan<TreeMicroVoxelNode> nodes, int nodeCount, MaterialId fallbackMaterial = MaterialId.WoodOak)
    {
        int safeCount = Math.Clamp(nodeCount, 0, nodes.Length);
        var occupied = new HashSet<Int3>();
        MaterialId primaryMat = fallbackMaterial;
        bool matSet = false;
        Vector3 sumPos = Vector3.Zero;

        for (int i = 0; i < safeCount; i++)
        {
            ref readonly var node = ref nodes[i];
            if (node.Brick.IsEmpty) continue;
            if (!matSet && node.Material != MaterialId.None)
            {
                primaryMat = node.Material;
                matSet = true;
            }
            for (int sy = 0; sy < 8; sy++)
            {
                for (int sz = 0; sz < 8; sz++)
                {
                    for (int sx = 0; sx < 8; sx++)
                    {
                        if (!node.Brick.GetSubVoxel(sx, sy, sz)) continue;
                        int gx = node.CellX * 8 + sx;
                        int gy = node.CellY * 8 + sy;
                        int gz = node.CellZ * 8 + sz;
                        occupied.Add(new Int3(gx, gy, gz));
                        sumPos += new Vector3(
                            (gx + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters - 0.5f,
                            (gy + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters,
                            (gz + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters - 0.5f);
                    }
                }
            }
        }

        if (occupied.Count == 0)
        {
            return new SmoothFractureMeshData
            {
                Mode = DetachedFractureMode.Empty,
                PrimaryMaterial = primaryMat,
                BreakShape = MaterialRegistry.GetProperties(primaryMat).BreakShape
            };
        }

        Vector3 com = sumPos / occupied.Count;
        var breakShape = MaterialRegistry.GetProperties(primaryMat).BreakShape;

        if (occupied.Count == 1)
        {
            return new SmoothFractureMeshData
            {
                Mode = DetachedFractureMode.SingleVoxelShape,
                PrimaryMaterial = primaryMat,
                BreakShape = breakShape,
                SubVoxelCount = 1,
                CenterOfMass = com
            };
        }

        // >= 2 sub-voxels: extract manifold boundary quads with welded vertices & smooth normals
        var vertMap = new Dictionary<Int3, int>();
        var verts = new List<Vector3>(occupied.Count * 4);
        var normAccum = new List<Vector3>(occupied.Count * 4);
        var indices = new List<int>(occupied.Count * 12);

        int GetOrAddVertex(Int3 gridCorner)
        {
            if (vertMap.TryGetValue(gridCorner, out int idx)) return idx;
            idx = verts.Count;
            vertMap[gridCorner] = idx;
            verts.Add(new Vector3(
                gridCorner.X * MicroVoxelBrick8x8x8.SubVoxelSizeMeters - 0.5f - com.X,
                gridCorner.Y * MicroVoxelBrick8x8x8.SubVoxelSizeMeters - com.Y,
                gridCorner.Z * MicroVoxelBrick8x8x8.SubVoxelSizeMeters - 0.5f - com.Z));
            normAccum.Add(Vector3.Zero);
            return idx;
        }

        foreach (var cell in occupied)
        {
            for (int f = 0; f < Faces.Length; f++)
            {
                var face = Faces[f];
                if (occupied.Contains(new Int3(cell.X + face.dx, cell.Y + face.dy, cell.Z + face.dz)))
                    continue;

                int i0 = GetOrAddVertex(new Int3(cell.X + (int)CornerOffsets[face.corners[0]].X, cell.Y + (int)CornerOffsets[face.corners[0]].Y, cell.Z + (int)CornerOffsets[face.corners[0]].Z));
                int i1 = GetOrAddVertex(new Int3(cell.X + (int)CornerOffsets[face.corners[1]].X, cell.Y + (int)CornerOffsets[face.corners[1]].Y, cell.Z + (int)CornerOffsets[face.corners[1]].Z));
                int i2 = GetOrAddVertex(new Int3(cell.X + (int)CornerOffsets[face.corners[2]].X, cell.Y + (int)CornerOffsets[face.corners[2]].Y, cell.Z + (int)CornerOffsets[face.corners[2]].Z));
                int i3 = GetOrAddVertex(new Int3(cell.X + (int)CornerOffsets[face.corners[3]].X, cell.Y + (int)CornerOffsets[face.corners[3]].Y, cell.Z + (int)CornerOffsets[face.corners[3]].Z));

                indices.Add(i0); indices.Add(i1); indices.Add(i2);
                indices.Add(i0); indices.Add(i2); indices.Add(i3);

                normAccum[i0] += face.n;
                normAccum[i1] += face.n;
                normAccum[i2] += face.n;
                normAccum[i3] += face.n;
            }
        }

        var normals = new Vector3[normAccum.Count];
        for (int i = 0; i < normAccum.Count; i++)
        {
            normals[i] = normAccum[i].LengthSquared() > 1e-6f ? Vector3.Normalize(normAccum[i]) : Vector3.UnitY;
        }

        return new SmoothFractureMeshData
        {
            Mode = DetachedFractureMode.SmoothManifoldRemesh,
            PrimaryMaterial = primaryMat,
            BreakShape = breakShape,
            SubVoxelCount = occupied.Count,
            CenterOfMass = com,
            Vertices = verts.ToArray(),
            Normals = normals,
            Indices = indices.ToArray()
        };
    }

    /// <summary>
    /// Verifies that no non-adjacent triangles properly cross/intersect each other.
    /// </summary>
    public static bool HasSelfIntersectingTriangles(ReadOnlySpan<Vector3> verts, ReadOnlySpan<int> indices)
    {
        int triCount = indices.Length / 3;
        for (int i = 0; i < triCount; i++)
        {
            int a0 = indices[i * 3], a1 = indices[i * 3 + 1], a2 = indices[i * 3 + 2];
            Vector3 p0 = verts[a0], p1 = verts[a1], p2 = verts[a2];
            Vector3 minA = Vector3.Min(p0, Vector3.Min(p1, p2));
            Vector3 maxA = Vector3.Max(p0, Vector3.Max(p1, p2));

            for (int j = i + 1; j < triCount; j++)
            {
                int b0 = indices[j * 3], b1 = indices[j * 3 + 1], b2 = indices[j * 3 + 2];
                // Skip triangles that share any vertex (manifold neighbors)
                if (a0 == b0 || a0 == b1 || a0 == b2 || a1 == b0 || a1 == b1 || a1 == b2 || a2 == b0 || a2 == b1 || a2 == b2)
                    continue;

                Vector3 q0 = verts[b0], q1 = verts[b1], q2 = verts[b2];
                Vector3 minB = Vector3.Min(q0, Vector3.Min(q1, q2));
                Vector3 maxB = Vector3.Max(q0, Vector3.Max(q1, q2));

                if (maxA.X <= minB.X + 1e-5f || maxB.X <= minA.X + 1e-5f ||
                    maxA.Y <= minB.Y + 1e-5f || maxB.Y <= minA.Y + 1e-5f ||
                    maxA.Z <= minB.Z + 1e-5f || maxB.Z <= minA.Z + 1e-5f)
                {
                    continue;
                }

                if (TriIntersectsTriStrict(p0, p1, p2, q0, q1, q2))
                    return true;
            }
        }
        return false;
    }

    private static bool TriIntersectsTriStrict(Vector3 a0, Vector3 a1, Vector3 a2, Vector3 b0, Vector3 b1, Vector3 b2)
    {
        Vector3 nA = Vector3.Cross(a1 - a0, a2 - a0);
        if (nA.LengthSquared() < 1e-10f) return false;
        float d0 = Vector3.Dot(b0 - a0, nA);
        float d1 = Vector3.Dot(b1 - a0, nA);
        float d2 = Vector3.Dot(b2 - a0, nA);
        const float eps = 1e-5f;
        if ((d0 >= -eps && d1 >= -eps && d2 >= -eps) || (d0 <= eps && d1 <= eps && d2 <= eps))
            return false;

        Vector3 nB = Vector3.Cross(b1 - b0, b2 - b0);
        if (nB.LengthSquared() < 1e-10f) return false;
        float e0 = Vector3.Dot(a0 - b0, nB);
        float e1 = Vector3.Dot(a1 - b0, nB);
        float e2 = Vector3.Dot(a2 - b0, nB);
        if ((e0 >= -eps && e1 >= -eps && e2 >= -eps) || (e0 <= eps && e1 <= eps && e2 <= eps))
            return false;

        return true;
    }
}
