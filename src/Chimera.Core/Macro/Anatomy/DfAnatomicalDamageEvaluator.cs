using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Anatomy;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfWoundOutcome
{
    public int PenetratedLayerIndex { get; } // 0 = skin, 1 = fat, 2 = muscle, 3 = bone
    public int MaxPenetratedLayer => PenetratedLayerIndex;
    public bool SeveredLimb { get; }
    public bool BoneFractured { get; }
    public float BleedRateAddedMlPerTick { get; }
    public float PainInflicted { get; }
    public float RemainingMomentum { get; }

    public DfWoundOutcome(
        int penetratedLayerIndex,
        bool severedLimb,
        bool boneFractured,
        float bleedRateAddedMlPerTick,
        float painInflicted,
        float remainingMomentum)
    {
        PenetratedLayerIndex = penetratedLayerIndex;
        SeveredLimb = severedLimb;
        BoneFractured = boneFractured;
        BleedRateAddedMlPerTick = bleedRateAddedMlPerTick;
        PainInflicted = painInflicted;
        RemainingMomentum = remainingMomentum;
    }
}

/// <summary>
/// Deterministic layer-by-layer wound penetration and limb severing physics engine.
/// Exactly maps Dwarf Fortress BODY_DETAIL_PLAN mechanics. Zero heap allocations.
/// Driven by the Universal Kinetic Striker Engine.
/// </summary>
public static class DfAnatomicalDamageEvaluator
{
    /// <summary>
    /// Evaluates a physical strike against a multi-layer anatomical body part using continuous StrikerGeometry.
    /// </summary>
    public static DfWoundOutcome EvaluateStrike(
        ref DfBodyPartAnatomy bodyPart,
        in StrikerGeometry striker,
        float tissueToughnessModifier = 1.0f,
        float strikerDensityKgM3 = 7850.0f)
    {
        return UniversalKineticStrikerEngine.EvaluateAnatomicalStrike(ref bodyPart, in striker, tissueToughnessModifier, strikerDensityKgM3);
    }

    /// <summary>
    /// Evaluates a physical strike against a multi-layer anatomical body part.
    /// Traverses Skin -> Fat -> Muscle -> Bone sequentially, absorbing kinetic energy at each interface.
    /// </summary>
    public static DfWoundOutcome EvaluateStrike(
        ref DfBodyPartAnatomy bodyPart,
        in DfMaterialTensor weaponMaterial,
        float weaponMassKg,
        float velocityMs,
        float contactAreaMm2,
        bool isEdged)
    {
        float sharpness = isEdged ? (weaponMaterial.MaxEdge / 10000.0f) : 0.02f;
        var striker = new StrikerGeometry(weaponMassKg, velocityMs, contactAreaMm2, sharpness);
        return UniversalKineticStrikerEngine.EvaluateAnatomicalStrike(
            ref bodyPart,
            in striker,
            tissueToughnessModifier: 1.0f,
            strikerDensityKgM3: weaponMaterial.SolidDensity
        );
    }
}
