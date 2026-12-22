using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Physics;

public enum HiddenSdfShape : byte
{
    Sphere = 0,
    Capsule = 1,
}

/// <summary>
/// Unmanaged analytical SDF primitive wrapped inside characters, creatures, and props
/// for zero-allocation cloth, hair, water-ripple, and mud/snow footprint deformation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HiddenSdfPrimitive
{
    public Vector3 PointA;
    public Vector3 PointB;
    public float Radius;
    public float Stiffness;
    public float ImprintStrength;
    public HiddenSdfShape Shape;

    public static HiddenSdfPrimitive CreateSphere(Vector3 center, float radius, float stiffness = 1.0f, float imprintStrength = 1.0f)
    {
        return new HiddenSdfPrimitive
        {
            PointA = center,
            PointB = center,
            Radius = MathF.Max(0.001f, radius),
            Stiffness = Math.Clamp(stiffness, 0.0f, 1.0f),
            ImprintStrength = MathF.Max(0.0f, imprintStrength),
            Shape = HiddenSdfShape.Sphere,
        };
    }

    public static HiddenSdfPrimitive CreateCapsule(Vector3 pointA, Vector3 pointB, float radius, float stiffness = 1.0f, float imprintStrength = 1.0f)
    {
        return new HiddenSdfPrimitive
        {
            PointA = pointA,
            PointB = pointB,
            Radius = MathF.Max(0.001f, radius),
            Stiffness = Math.Clamp(stiffness, 0.0f, 1.0f),
            ImprintStrength = MathF.Max(0.0f, imprintStrength),
            Shape = HiddenSdfShape.Capsule,
        };
    }
}

/// <summary>
/// Deterministic, zero-allocation analytical SDF evaluator for cloth/hair collision
/// and mud/snow surface deformation (REQ-VEC-01).
/// </summary>
public static class HiddenSdfPrimitiveField
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateDistanceAndGradient(in HiddenSdfPrimitive prim, Vector3 p, out Vector3 gradient)
    {
        Vector3 closest;
        if (prim.Shape == HiddenSdfShape.Sphere)
        {
            closest = prim.PointA;
        }
        else
        {
            Vector3 ab = prim.PointB - prim.PointA;
            float abLenSq = Vector3.Dot(ab, ab);
            if (abLenSq <= 1e-8f)
            {
                closest = prim.PointA;
            }
            else
            {
                float t = Math.Clamp(Vector3.Dot(p - prim.PointA, ab) / abLenSq, 0.0f, 1.0f);
                closest = prim.PointA + ab * t;
            }
        }

        Vector3 delta = p - closest;
        float distSq = delta.LengthSquared();
        if (distSq <= 1e-10f)
        {
            gradient = Vector3.UnitY;
            return -prim.Radius;
        }

        float dist = MathF.Sqrt(distSq);
        gradient = delta / dist;
        return dist - prim.Radius;
    }

    /// <summary>
    /// Deforms a cloth or hair vertex smoothly outside all hidden SDF primitives,
    /// removing inward normal velocity while preserving tangential drape/flow.
    /// </summary>
    public static int DeformBySdf(
        ReadOnlySpan<HiddenSdfPrimitive> primitives,
        ref Vector3 vertexPos,
        ref Vector3 vertexVel,
        float thickness = 0.015f)
    {
        int contacts = 0;
        float margin = MathF.Max(0.0f, thickness);

        for (int i = 0; i < primitives.Length; i++)
        {
            ref readonly HiddenSdfPrimitive prim = ref primitives[i];
            float signedDist = EvaluateDistanceAndGradient(in prim, vertexPos, out Vector3 normal);
            float penetration = margin - signedDist;
            if (penetration > 0.0f)
            {
                vertexPos += normal * (penetration * prim.Stiffness);
                float vn = Vector3.Dot(vertexVel, normal);
                if (vn < 0.0f)
                {
                    vertexVel -= normal * (vn * prim.Stiffness);
                }
                contacts++;
            }
        }

        return contacts;
    }

    /// <summary>
    /// Computes smooth analytical mud/snow footprint displacement (negative = depression,
    /// positive = displaced rim ridge) from nearby foot/prop SDF primitives.
    /// </summary>
    public static float ComputeMudSnowFootprintDisplacement(
        ReadOnlySpan<HiddenSdfPrimitive> primitives,
        Vector3 surfacePoint,
        float surfaceYieldStrength)
    {
        float yield = Math.Clamp(surfaceYieldStrength, 0.0f, 1.0f);
        if (yield <= 1e-5f)
        {
            return 0.0f;
        }

        float totalDisplacement = 0.0f;
        for (int i = 0; i < primitives.Length; i++)
        {
            ref readonly HiddenSdfPrimitive prim = ref primitives[i];
            float d = EvaluateDistanceAndGradient(in prim, surfacePoint, out _);
            if (d < 0.0f)
            {
                // Smooth bowl depression inside primitive footprint
                float depthRatio = Math.Clamp(-d / prim.Radius, 0.0f, 1.0f);
                totalDisplacement -= prim.Radius * 0.45f * depthRatio * prim.ImprintStrength * yield;
            }
            else if (d < prim.Radius * 0.65f)
            {
                // Volume-preserving displaced mud/snow rim around the contact edge
                float rimT = 1.0f - (d / (prim.Radius * 0.65f));
                float rimBell = MathF.Sin(rimT * MathF.PI);
                totalDisplacement += prim.Radius * 0.12f * rimBell * prim.ImprintStrength * yield;
            }
        }

        return totalDisplacement;
    }
}
