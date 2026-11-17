using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.ContinuousVoxelSliders;

/// <summary>
/// Unmanaged 16-byte blittable record representing a continuous transition composite between two materials.
/// Satisfies Law I (Pure C# model-view isolation, 0 heap alloc) and Continuous Slider Law.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 16)]
public readonly struct MaterialBlendRatio : IEquatable<MaterialBlendRatio>
{
    public readonly ushort PrimaryMaterialId;
    public readonly ushort SecondaryMaterialId;
    public readonly byte TransitionWeightByte; // [0..255] -> alpha in [0.0..1.0]
    public readonly sbyte RoughnessBias;
    public readonly byte Flags;
    public readonly byte Reserved;
    public readonly float EffectiveDensity;
    public readonly float EffectiveImpactYield;

    public float TransitionAlpha => TransitionWeightByte / 255.0f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public MaterialBlendRatio(
        MaterialId primary,
        MaterialId secondary,
        float transitionAlpha01,
        float effectiveDensity,
        float effectiveImpactYield,
        sbyte roughnessBias = 0)
    {
        PrimaryMaterialId = (ushort)primary;
        SecondaryMaterialId = (ushort)secondary;
        TransitionWeightByte = (byte)Math.Clamp((int)MathF.Round(transitionAlpha01 * 255.0f), 0, 255);
        RoughnessBias = roughnessBias;
        Flags = 0;
        Reserved = 0;
        EffectiveDensity = effectiveDensity;
        EffectiveImpactYield = effectiveImpactYield;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(MaterialBlendRatio other) =>
        PrimaryMaterialId == other.PrimaryMaterialId &&
        SecondaryMaterialId == other.SecondaryMaterialId &&
        TransitionWeightByte == other.TransitionWeightByte;

    public override bool Equals(object? obj) => obj is MaterialBlendRatio other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(PrimaryMaterialId, SecondaryMaterialId, TransitionWeightByte);
}

/// <summary>
/// Industry-Standard Height-Blended Contrast-Preserving Continuous Material Synthesis Engine.
/// Prevents muddy texture overlap, pillow shading, and z-fighting by deriving discrete micro-grain
/// protrusion thresholds causally from physical height relief and continuous simulation sliders.
/// </summary>
public static class ContinuousMaterialBlendEngine
{
    /// <summary>
    /// Computes contrast-preserving height blend weight between two physical substrate layers.
    /// Instead of muddy linear alpha averaging, micro-relief heights (pebbles, sand grains, crystal facets)
    /// emerge discretely through the host matrix based on physical height scores.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateHeightBlendWeight(
        float heightA,
        float heightB,
        float transitionAlpha01,
        float contrastScale = 1.20f,
        float transitionWidth = 0.12f)
    {
        float scoreA = heightA + (1.0f - transitionAlpha01) * contrastScale;
        float scoreB = heightB + transitionAlpha01 * contrastScale;
        float diff = scoreB - scoreA;
        return Math.Clamp((diff + transitionWidth) / (2.0f * transitionWidth), 0.0f, 1.0f);
    }

    /// <summary>
    /// Blends physical material tensors (density, yield strength, thermal properties)
    /// according to continuous slider transition ratio.
    /// </summary>
    public static MaterialBlendRatio CreateBlendedMaterial(
        MaterialId primary,
        MaterialId secondary,
        float transitionAlpha01)
    {
        float alpha = Math.Clamp(transitionAlpha01, 0.0f, 1.0f);

        RawMaterialProperties pA = MaterialRegistry.GetProperties(primary);
        RawMaterialProperties pB = MaterialRegistry.GetProperties(secondary);

        float blendedDensity = (1.0f - alpha) * pA.SolidDensity + alpha * pB.SolidDensity;
        float blendedYield = (1.0f - alpha) * pA.ImpactYield + alpha * pB.ImpactYield;

        return new MaterialBlendRatio(
            primary,
            secondary,
            alpha,
            blendedDensity,
            blendedYield);
    }

    /// <summary>
    /// Derives continuous composite albedo color combining two materials via height-scored non-overlapping protrusion.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 EvaluateNonOverlappingColor(
        Vector3 colorA,
        Vector3 colorB,
        float heightA,
        float heightB,
        float transitionAlpha01)
    {
        float blendWeight = CalculateHeightBlendWeight(heightA, heightB, transitionAlpha01);
        return Vector3.Lerp(colorA, colorB, blendWeight);
    }
}
