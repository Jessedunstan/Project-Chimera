using System;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.WorldGen.KarstChasms;

/// <summary>
/// Continuous 3D Karst Chasm & Natural Vertical Fissure Erosion Engine.
/// Generates authentic geological sinkholes, collapse shafts, and daylight fissures
/// connecting alpine surface valleys down into subterranean cavern networks.
/// Adheres to:
/// - Law I: Pure C#, zero Godot references, 0-byte GC alloc.
/// - Law IV & Law V: Real procedural voxels, continuous mathematical derivation (no synthetic box cuts).
/// </summary>
public static class KarstChasmErosionEngine
{
    /// <summary>
    /// Evaluates the 3D radius and horizontal displacement of the chasm shaft at elevation Y.
    /// Incorporates natural geological tortuosity (wobble) and structural limestone dissolution.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (float EffectiveRadius, float OffsetX, float OffsetZ) EvaluateChasmGeometryAtY(
        in KarstChasmDescriptor chasm,
        float y)
    {
        // Chasm only exists within vertical elevation interval
        if (y < chasm.CavernFloorElevation - 3.0f || y > chasm.SurfaceRimElevation + 4.0f)
        {
            return (0.0f, 0.0f, 0.0f);
        }

        float normY = (y - chasm.CavernFloorElevation) / MathF.Max(1.0f, chasm.VerticalSpanMeters);

        // Natural funnel flare at surface rim (sinkhole mouth) and bell flare at cavern ceiling
        float rimFlare = MathF.Pow(Math.Clamp((normY - 0.75f) / 0.25f, 0.0f, 1.0f), 2.0f) * 4.5f;
        float cavernFlare = MathF.Pow(Math.Clamp((0.25f - normY) / 0.25f, 0.0f, 1.0f), 2.0f) * 3.5f;

        // Harmonic tortuosity (geological joint fracture wobble)
        float freq = 0.14f;
        float phase = (chasm.Seed & 0xFF) * 0.1f;
        float wobbleX = MathF.Sin(y * freq + phase) * (chasm.RadiusMeters * chasm.Roughness * 0.45f);
        float wobbleZ = MathF.Cos(y * freq * 1.3f + phase * 0.7f) * (chasm.RadiusMeters * chasm.Roughness * 0.45f);

        // Ledge constriction at midpoint (natural climbing shelf / rest station)
        float shelfConstriction = 0.0f;
        float midDist = MathF.Abs(normY - 0.50f);
        if (midDist < 0.08f)
        {
            shelfConstriction = (1.0f - (midDist / 0.08f)) * 1.8f;
        }

        float effectiveRadius = MathF.Max(2.5f, chasm.RadiusMeters + rimFlare + cavernFlare - shelfConstriction);
        return (effectiveRadius, wobbleX, wobbleZ);
    }

    /// <summary>
    /// Samples an arbitrary point (x, y, z) against the Karst Chasm to determine wall distance and material state.
    /// Zero heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static KarstChasmSample SamplePoint(
        in KarstChasmDescriptor chasm,
        float worldX,
        float worldY,
        float worldZ)
    {
        var (effectiveRadius, offsetX, offsetZ) = EvaluateChasmGeometryAtY(in chasm, worldY);
        if (effectiveRadius <= 0.0f)
        {
            return new KarstChasmSample(10.0f, 0.0f, 0.0f, 0);
        }

        float centerX = chasm.CenterX + offsetX;
        float centerZ = chasm.CenterZ + offsetZ;

        float dx = worldX - centerX;
        float dz = worldZ - centerZ;
        float distFromCenter = MathF.Sqrt(dx * dx + dz * dz);

        // Distance to wall: Negative = inside open chasm air column, Positive = inside solid rock
        float distanceToWall = distFromCenter - effectiveRadius;
        float wallAngle = MathF.Atan2(dz, dx);

        byte matFlag = 0;
        if (distanceToWall >= 0.0f)
        {
            float normY = (worldY - chasm.CavernFloorElevation) / MathF.Max(1.0f, chasm.VerticalSpanMeters);
            bool isLedge = MathF.Abs(normY - 0.50f) < 0.06f;
            matFlag = isLedge ? (byte)2 : (byte)1; // 2 = Scree Ledge, 1 = Competent Rock Wall
        }

        return new KarstChasmSample(distanceToWall, effectiveRadius, wallAngle, matFlag);
    }

    /// <summary>
    /// Computes the continuous Signed Distance Field (SDF) density perturbation for DualContourMesher.
    /// Subtracts negative density to excavate the vertical shaft cleanly.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateChasmDensityPerturbation(
        in KarstChasmDescriptor chasm,
        float worldX,
        float worldY,
        float worldZ)
    {
        var sample = SamplePoint(in chasm, worldX, worldY, worldZ);
        if (sample.DistanceToWall >= 2.0f)
        {
            return 0.0f; // Outside chasm influence
        }

        if (sample.DistanceToWall < 0.0f)
        {
            // Inside open air shaft: strongly negative density (void)
            return sample.DistanceToWall * 3.5f;
        }

        // Near wall surface: smooth quadratic transition from 0 to +2m
        float t = sample.DistanceToWall / 2.0f;
        return (1.0f - t) * -2.5f;
    }
}
