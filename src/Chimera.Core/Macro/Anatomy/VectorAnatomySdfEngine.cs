using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Anatomy;

/// <summary>
/// Parametric vector/SDF muscle-tendon segment that flexes, bulges, and scales
/// with allometric body mass (M^0.75) without static bitmaps.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MuscleTendonSdf
{
    public Vector3 Origin;
    public Vector3 Insertion;
    public float RestLength;
    public float RestRadius;
    public float AllometricMassScale;

    public static MuscleTendonSdf Create(Vector3 origin, Vector3 insertion, float restRadius, float bodyMassKg = 70.0f)
    {
        float restLen = MathF.Max(0.01f, Vector3.Distance(origin, insertion));
        float safeMass = MathF.Max(1.0f, bodyMassKg);
        float allometric = MathF.Pow(safeMass / 70.0f, 0.75f);
        return new MuscleTendonSdf
        {
            Origin = origin,
            Insertion = insertion,
            RestLength = restLen,
            RestRadius = MathF.Max(0.002f, restRadius),
            AllometricMassScale = allometric,
        };
    }
}

/// <summary>
/// Parametric vector/SDF incision for combat lacerations and tree axe gouges
/// that deforms with underlying tissue and maps to concentric DfBodyPartAnatomy layers.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DynamicCutSdf
{
    public Vector3 Start;
    public Vector3 End;
    public float DepthMm;
    public float WidthMm;
    public float AgeTicks;
}

/// <summary>
/// Zero-allocation parametric vector/SDF evaluator for living muscles, tendons,
/// and dynamic anatomical cuts (REQ-VEC-04).
/// </summary>
public static class VectorAnatomySdfEngine
{
    /// <summary>
    /// Evaluates volume-preserving muscle belly bulge and tendon tension along a posed muscle-tendon segment.
    /// </summary>
    public static float EvaluateMuscleFlexAndStretch(
        in MuscleTendonSdf muscle,
        Vector3 localPos,
        float exertion01,
        out float radiusScale,
        out float tendonTension)
    {
        Vector3 ab = muscle.Insertion - muscle.Origin;
        float currentLen = MathF.Max(0.01f, ab.Length());
        float stretchRatio = currentLen / muscle.RestLength;

        // Volume conservation: V ~ L * r^2 => r_scale ~ sqrt(L_rest / L_curr)
        float volumeScale = MathF.Sqrt(Math.Clamp(1.0f / stretchRatio, 0.55f, 1.65f));
        float flex = Math.Clamp(exertion01, 0.0f, 1.0f);

        float t = Math.Clamp(Vector3.Dot(localPos - muscle.Origin, ab) / (currentLen * currentLen), 0.0f, 1.0f);
        // Tendons occupy [0..0.18] and [0.82..1.0]; muscle belly peaks at t=0.5
        float bellyMask = MathF.Sin(t * MathF.PI);
        float tendonMask = 1.0f - bellyMask;

        radiusScale = muscle.AllometricMassScale * (volumeScale + flex * 0.24f * bellyMask);
        tendonTension = Math.Clamp(flex * 0.7f + MathF.Max(0.0f, stretchRatio - 1.0f) * 0.8f, 0.0f, 1.0f) * tendonMask;

        Vector3 closest = muscle.Origin + ab * t;
        float effectiveRadius = muscle.RestRadius * radiusScale * (0.45f + 0.55f * bellyMask);
        return Vector3.Distance(localPos, closest) - effectiveRadius;
    }

    /// <summary>
    /// Evaluates a parametric vector/SDF cut against a concentric DfBodyPartAnatomy
    /// and returns the signed distance to the incision plus the deepest exposed tissue layer (0=Skin..3=Bone).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateDynamicCutIncision(
        in DynamicCutSdf cut,
        Vector3 localPos,
        in DfBodyPartAnatomy anatomy,
        out float incisionDepthRatio,
        out DfTissueType exposedTissue)
    {
        Vector3 ab = cut.End - cut.Start;
        float abLenSq = Vector3.Dot(ab, ab);
        float t = abLenSq <= 1e-8f ? 0.0f : Math.Clamp(Vector3.Dot(localPos - cut.Start, ab) / abLenSq, 0.0f, 1.0f);
        Vector3 closest = cut.Start + ab * t;

        // Taper width cleanly at both ends of the vector incision
        float taper = MathF.Sin(t * MathF.PI);
        float halfWidthMeters = MathF.Max(0.0005f, cut.WidthMm * 0.0005f * (0.25f + 0.75f * taper));
        float sdf = Vector3.Distance(localPos, closest) - halfWidthMeters;

        float totalMm = MathF.Max(0.1f, anatomy.TotalThicknessMm);
        incisionDepthRatio = Math.Clamp(cut.DepthMm / totalMm, 0.0f, 1.0f);

        float accumMm = anatomy.Layer0.ThicknessMm;
        if (cut.DepthMm <= accumMm)
        {
            exposedTissue = anatomy.Layer0.TissueType;
        }
        else if (cut.DepthMm <= (accumMm += anatomy.Layer1.ThicknessMm))
        {
            exposedTissue = anatomy.Layer1.TissueType;
        }
        else if (cut.DepthMm <= (accumMm += anatomy.Layer2.ThicknessMm))
        {
            exposedTissue = anatomy.Layer2.TissueType;
        }
        else
        {
            exposedTissue = anatomy.Layer3.TissueType;
        }

        return sdf;
    }
}
