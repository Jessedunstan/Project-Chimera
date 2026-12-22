using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Voxels.DualContouring;

/// <summary>
/// Unmanaged additive 4x4 symmetric Quadric Error Function (QEF) octree cell for
/// Phase 13.4 Adaptive Dual Contouring (ADC) waveform compression.
/// Stores upper-triangle A (6 floats), RHS b (3 floats), scalar c (1 float), mass-point sum,
/// sample count, and strict architectural non-collapse flag. Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct QefOctreeCell
{
    // Symmetric 3x3 matrix A = sum(n_i * n_i^T)
    public float A00, A01, A02;
    public float A11, A12;
    public float A22;

    // Right-hand side b = sum(n_i * (n_i . p_i))
    public float B0, B1, B2;

    // Scalar constant c = sum((n_i . p_i)^2)
    public float C;

    public Vector3 MassPointSum;
    public int SampleCount;
    public byte IsArchitectural;
    public byte IsActive;
    public byte Padding0;
    public byte Padding1;

    /// <summary>
    /// Accumulates a Hermite surface crossing plane (point, unitNormal) into this QEF.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddPlane(in Vector3 point, in Vector3 normal, bool isArchitectural = false)
    {
        float lenSq = normal.LengthSquared();
        if (lenSq < 1e-8f) return;
        Vector3 n = normal / MathF.Sqrt(lenSq);
        float d = Vector3.Dot(n, point);

        A00 += n.X * n.X;
        A01 += n.X * n.Y;
        A02 += n.X * n.Z;
        A11 += n.Y * n.Y;
        A12 += n.Y * n.Z;
        A22 += n.Z * n.Z;

        B0 += n.X * d;
        B1 += n.Y * d;
        B2 += n.Z * d;
        C += d * d;

        MassPointSum += point;
        SampleCount++;
        IsActive = 1;
        if (isArchitectural) IsArchitectural = 1;
    }

    /// <summary>
    /// Evaluates exact quadratic residual error E(v) = v^T A v - 2 b^T v + c >= 0.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float EvaluateResidualError(in Vector3 v)
    {
        float avx = A00 * v.X + A01 * v.Y + A02 * v.Z;
        float avy = A01 * v.X + A11 * v.Y + A12 * v.Z;
        float avz = A02 * v.X + A12 * v.Y + A22 * v.Z;

        float vAv = v.X * avx + v.Y * avy + v.Z * avz;
        float bTv = B0 * v.X + B1 * v.Y + B2 * v.Z;
        float err = vAv - 2.0f * bTv + C;
        return err < 0.0f ? 0.0f : err;
    }

    /// <summary>
    /// Returns the mean Hermite crossing mass-point for this cell.
    /// </summary>
    public readonly Vector3 MassPoint => SampleCount > 0 ? MassPointSum / SampleCount : Vector3.Zero;
}

/// <summary>
/// Phase 13.4: Bottom-Up Additive Octree QEF Collapser for Smooth Terrain Waveforms.
/// Merges 8 child QEF cells (Q_parent = sum Q_child) and collapses smooth hillsides whose
/// residual error e &lt;= maxResidualError into a single parent vertex (8:1 per level),
/// while strictly preserving 90-degree architectural buildings and sharp cliff ridges.
/// Pure C#, 0-byte steady-state GC allocation.
/// </summary>
public static class AdaptiveOctreeQefCollapser
{
    /// <summary>
    /// Sums up to 8 child QEF cells into a single additive parent QEF cell.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static QefOctreeCell MergeChildren(ReadOnlySpan<QefOctreeCell> children)
    {
        QefOctreeCell parent = default;
        for (int i = 0; i < children.Length; i++)
        {
            ref readonly var ch = ref children[i];
            if (ch.IsActive == 0 || ch.SampleCount == 0) continue;

            parent.A00 += ch.A00;
            parent.A01 += ch.A01;
            parent.A02 += ch.A02;
            parent.A11 += ch.A11;
            parent.A12 += ch.A12;
            parent.A22 += ch.A22;

            parent.B0 += ch.B0;
            parent.B1 += ch.B1;
            parent.B2 += ch.B2;
            parent.C += ch.C;

            parent.MassPointSum += ch.MassPointSum;
            parent.SampleCount += ch.SampleCount;
            parent.IsActive = 1;
            if (ch.IsArchitectural != 0) parent.IsArchitectural = 1;
        }
        return parent;
    }

    /// <summary>
    /// Evaluates whether a pre-merged QEF cell can collapse into 1 parent polygon vertex
    /// without exceeding <paramref name="maxResidualError"/>. Architectural cells NEVER collapse.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryCollapseCell(
        in QefOctreeCell cell,
        float maxResidualError,
        out Vector3 collapsedVertex,
        out float residualError)
    {
        if (cell.IsActive == 0 || cell.SampleCount == 0)
        {
            collapsedVertex = Vector3.Zero;
            residualError = 0f;
            return false;
        }

        // Law IV & Architectural Decoupling: never simplify architectural masonry/buildings
        if (cell.IsArchitectural != 0)
        {
            collapsedVertex = cell.MassPoint;
            residualError = float.PositiveInfinity;
            return false;
        }

        collapsedVertex = cell.MassPoint;
        residualError = cell.EvaluateResidualError(in collapsedVertex) / cell.SampleCount;
        return residualError <= MathF.Max(0f, maxResidualError);
    }

    /// <summary>
    /// Evaluates whether an octant of child QEF cells can collapse into 1 parent polygon vertex
    /// without exceeding <paramref name="maxResidualError"/>. Architectural cells NEVER collapse.
    /// </summary>
    public static bool TryCollapseOctant(
        ReadOnlySpan<QefOctreeCell> children,
        float maxResidualError,
        out QefOctreeCell parentCell,
        out Vector3 collapsedVertex,
        out float residualError)
    {
        parentCell = MergeChildren(children);
        return TryCollapseCell(in parentCell, maxResidualError, out collapsedVertex, out residualError);
    }
}
