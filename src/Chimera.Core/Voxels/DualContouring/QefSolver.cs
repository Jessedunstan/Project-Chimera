using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Voxels.DualContouring;

/// <summary>
/// Unmanaged Quadric Error Function (QEF) solver for Dual Contouring.
/// Solves for the optimal vertex position within a voxel cell that minimizes
/// squared distances to tangent planes at edge-surface intersection points:
/// E[v] = sum_i (n_i . (v - p_i))^2
/// Uses regularized damped least squares towards the mass centroid,
/// guaranteeing non-singular solutions, sharp feature preservation (90-degree corners), and 0 GC allocations.
/// </summary>
public static class QefSolver
{
    public const float DampingLambda = 0.005f;

    /// <summary>
    /// Accumulates plane constraints and computes the optimal dual vertex position.
    /// </summary>
    /// <param name="intersectionPoints">Hermite edge intersection points p_i.</param>
    /// <param name="surfaceNormals">Surface normal vectors n_i at each intersection point.</param>
    /// <param name="count">Number of intersection constraints on this cell (typically 3..12).</param>
    /// <param name="cellMin">Minimum corner of the voxel cell (for bounding).</param>
    /// <param name="cellSize">Cell width/height (typically 1.0m).</param>
    /// <returns>Optimal dual vertex position bounded within the voxel cell.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 Solve(
        ReadOnlySpan<Vector3> intersectionPoints,
        ReadOnlySpan<Vector3> surfaceNormals,
        int count,
        Vector3 cellMin,
        float cellSize = 1.0f,
        bool isArchitectural = false,
        float dampingScale = 1.0f)
    {
        if (count <= 0)
        {
            return cellMin + new Vector3(cellSize * 0.5f);
        }

        if (count == 1)
        {
            return Vector3.Clamp(intersectionPoints[0], cellMin, cellMin + new Vector3(cellSize));
        }

        // 1. Compute mass centroid v_mass
        Vector3 massCentroid = Vector3.Zero;
        for (int i = 0; i < count; i++)
        {
            massCentroid += intersectionPoints[i];
        }
        massCentroid /= count;

        // 2. Accumulate symmetric matrix M = A^T * A and vector r = A^T * b
        // M is 3x3:
        // [ m00, m01, m02 ]
        // [ m01, m11, m12 ]
        // [ m02, m12, m22 ]
        float m00 = 0f, m01 = 0f, m02 = 0f;
        float m11 = 0f, m12 = 0f;
        float m22 = 0f;

        float r0 = 0f, r1 = 0f, r2 = 0f;

        for (int i = 0; i < count; i++)
        {
            Vector3 n = surfaceNormals[i];
            Vector3 p = intersectionPoints[i];
            float d = Vector3.Dot(n, p); // b_i = n_i . p_i

            m00 += n.X * n.X;
            m01 += n.X * n.Y;
            m02 += n.X * n.Z;

            m11 += n.Y * n.Y;
            m12 += n.Y * n.Z;

            m22 += n.Z * n.Z;

            r0 += n.X * d;
            r1 += n.Y * d;
            r2 += n.Z * d;
        }

        // 3. Regularize with mass centroid damping: (M + lambda * I) * v = r + lambda * v_mass
        // For architectural features (masonry, timber), lambda is set near zero to recover exact 90-degree corners.
        // Scale damping with cellSize so coarse collapsed octants remain well-conditioned.
        float lambda = isArchitectural
            ? 0.0001f
            : (DampingLambda * Math.Clamp(dampingScale, 0.05f, 2.0f) * MathF.Max(1.0f, cellSize));
        m00 += lambda;
        m11 += lambda;
        m22 += lambda;

        r0 += lambda * massCentroid.X;
        r1 += lambda * massCentroid.Y;
        r2 += lambda * massCentroid.Z;

        // 4. Invert 3x3 symmetric matrix analytically via Cramer's Rule / Adjugate
        float det = m00 * (m11 * m22 - m12 * m12)
                  - m01 * (m01 * m22 - m12 * m02)
                  + m02 * (m01 * m12 - m11 * m02);

        Vector3 solution;

        if (MathF.Abs(det) < 1e-7f)
        {
            // Degenerate fallback: use centroid
            solution = massCentroid;
        }
        else
        {
            float invDet = 1.0f / det;

            // Compute adjugate matrix elements
            float a00 = (m11 * m22 - m12 * m12) * invDet;
            float a01 = (m02 * m12 - m01 * m22) * invDet;
            float a02 = (m01 * m12 - m02 * m11) * invDet;

            float a11 = (m00 * m22 - m02 * m02) * invDet;
            float a12 = (m02 * m01 - m00 * m12) * invDet;

            float a22 = (m00 * m11 - m01 * m01) * invDet;

            // v = M^-1 * r
            float x = a00 * r0 + a01 * r1 + a02 * r2;
            float y = a01 * r0 + a11 * r1 + a12 * r2;
            float z = a02 * r0 + a12 * r1 + a22 * r2;

            solution = new Vector3(x, y, z);
        }

        // 5. Constrain solution strictly within cell bounds (with slight 5% margin to prevent self-intersection)
        Vector3 margin = new(cellSize * 0.02f);
        Vector3 minBound = cellMin - margin;
        Vector3 maxBound = cellMin + new Vector3(cellSize) + margin;

        return Vector3.Clamp(solution, minBound, maxBound);
    }
}
