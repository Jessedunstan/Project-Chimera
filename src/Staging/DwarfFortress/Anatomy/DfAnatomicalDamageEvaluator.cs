using System;
using System.Runtime.InteropServices;
using Chimera.Staging.DwarfFortress.Materials;

namespace Chimera.Staging.DwarfFortress.Anatomy;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfWoundOutcome
{
    public int PenetratedLayerIndex { get; } // 0 = skin, 1 = fat, 2 = muscle, 3 = bone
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
/// </summary>
public static class DfAnatomicalDamageEvaluator
{
    private const float BaseBleedConstant = 0.05f;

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
        if (bodyPart.IsAmputated)
        {
            return new DfWoundOutcome(-1, severedLimb: false, boneFractured: false, 0f, 0f, 0f);
        }

        float mass = MathF.Max(0.01f, weaponMassKg);
        float vel = MathF.Max(0.1f, velocityMs);
        float area = MathF.Max(0.1f, contactAreaMm2);

        float currentMomentum = mass * vel;
        float currentEnergy = 0.5f * mass * vel * vel;

        float totalBleedAdded = 0.0f;
        float totalPain = 0.0f;
        int maxPenetratedLayer = -1;
        bool limbSevered = false;
        bool boneFractured = false;

        // Traverse concentric tissue layers: 0: Skin, 1: Fat, 2: Muscle, 3: Bone
        for (int i = 0; i < 4 && currentEnergy > 0.01f; i++)
        {
            DfTissueLayer layer = i switch
            {
                0 => bodyPart.Layer0,
                1 => bodyPart.Layer1,
                2 => bodyPart.Layer2,
                _ => bodyPart.Layer3
            };

            var tissueTensor = layer.GetTensor();

            if (isEdged)
            {
                // Edged Shear Penetration: tau = (momentum * sharpness) / (area * dt)
                float sharpnessRatio = weaponMaterial.MaxEdge / 10000.0f;
                float peakForce = (currentMomentum / 0.001f) * sharpnessRatio;
                float appliedShearKpa = (peakForce / (area * 1e-6f)) / 1000.0f;

                if (appliedShearKpa < tissueTensor.ShearYield)
                {
                    // Deflected by this layer's toughness
                    totalPain += currentEnergy * 0.1f;
                    break;
                }

                maxPenetratedLayer = i;
                float fractureStress = tissueTensor.ShearFracture;

                // Energy required to cut through this tissue layer thickness (Joules)
                float layerVolumeM3 = (area * 1e-6f) * (layer.ThicknessMm * 1e-3f);
                float energyCost = fractureStress * 1000.0f * layerVolumeM3; // stress * volume = Joules

                currentEnergy = MathF.Max(0.0f, currentEnergy - energyCost);
                currentMomentum = MathF.Sqrt(2.0f * mass * currentEnergy);

                // Bleeding and pain contribution
                totalBleedAdded += layer.Vascularity * (area * 0.1f) * BaseBleedConstant;
                totalPain += energyCost * 0.5f;

                // Check for Bone Severing
                if (layer.TissueType == DfTissueType.Bone)
                {
                    // In Dwarf Fortress, complete limb severing requires:
                    // 1. Blade shear stress exceeding bone shear fracture
                    // 2. Weapon mass >= 1.0 kg (preventing daggers/arrows from amputating limbs)
                    // 3. Sufficient kinetic energy to overcome full structural bone cross-section (800 mm^2)
                    float boneStructuralAreaM2 = 800e-6f;
                    float severEnergyCost = fractureStress * 1000.0f * (boneStructuralAreaM2 * layer.ThicknessMm * 1e-3f);

                    if (appliedShearKpa >= fractureStress && currentEnergy >= severEnergyCost && mass >= 1.0f)
                    {
                        limbSevered = true;
                        boneFractured = true;
                        bodyPart.IsAmputated = true;
                        totalBleedAdded += 5.0f; // Catastrophic arterial hemorrhage from amputation
                        totalPain += 100.0f;
                    }
                    else
                    {
                        boneFractured = true; // Chipped / notched bone; blade halted by bone resistance
                        currentEnergy = 0.0f;
                    }
                    break;
                }
            }
            else
            {
                // Blunt Impact Crush: sigma = F / A
                float peakForce = currentMomentum / 0.002f;
                float appliedImpactKpa = (peakForce / (area * 1e-6f)) / 1000.0f;
                float densityMult = Math.Clamp(weaponMaterial.SolidDensity / 7850.0f, 0.2f, 3.0f);
                float effectiveStressKpa = appliedImpactKpa * densityMult;

                if (effectiveStressKpa < tissueTensor.ImpactYield)
                {
                    totalPain += currentEnergy * 0.15f;
                    break;
                }

                maxPenetratedLayer = i;
                float impactFracture = tissueTensor.ImpactFracture;

                float layerVolumeM3 = (area * 1e-6f) * (layer.ThicknessMm * 1e-3f);
                float energyCost = impactFracture * 1000.0f * layerVolumeM3 * 0.7f;

                currentEnergy = MathF.Max(0.0f, currentEnergy - energyCost);
                currentMomentum = MathF.Sqrt(2.0f * mass * currentEnergy);

                totalBleedAdded += layer.Vascularity * (area * 0.05f) * BaseBleedConstant;
                totalPain += energyCost * 0.8f;

                if (layer.TissueType == DfTissueType.Bone)
                {
                    if (effectiveStressKpa >= impactFracture)
                    {
                        boneFractured = true; // Shattered / compound fracture
                        totalPain += 80.0f;
                        totalBleedAdded += 2.0f;
                    }
                    break;
                }
            }
        }

        bodyPart.CurrentBleedRateMlPerTick += totalBleedAdded;
        bodyPart.PainLevel += totalPain;
        bodyPart.AccumulatedDamage += totalPain;

        return new DfWoundOutcome(
            maxPenetratedLayer,
            limbSevered,
            boneFractured,
            totalBleedAdded,
            totalPain,
            currentMomentum
        );
    }
}
