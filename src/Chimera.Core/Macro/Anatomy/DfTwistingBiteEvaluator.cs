using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Anatomy;

/// <summary>
/// Deterministic twisting bite torque and shear stress evaluator.
/// Calculates polar shear stress from neck/jaw twisting and direct transverse compressive shear
/// through concentric tissue layers (Skin -> Fat -> Muscle -> Cartilage/Bone).
/// Adheres strictly to Zero Heap Allocations and discrete 60Hz physics.
/// </summary>
public static class DfTwistingBiteEvaluator
{
    /// <summary>
    /// Evaluates bite force and torsional neck twist against an anatomical extremity.
    /// Traverses concentric layers sequentially, fracturing layers whose shear threshold is exceeded.
    /// </summary>
    public static DfWoundOutcome EvaluateBiteTorque(
        ref DfBodyPartAnatomy bodyPart,
        float biteForceNewtons,
        float twistTorqueNm,
        float extremityRadiusMeters = 0.025f,
        float tissueToughnessModifier = 1.0f)
    {
        if (bodyPart.IsAmputated)
        {
            return new DfWoundOutcome(-1, severedLimb: false, boneFractured: false, 0f, 0f, 0f);
        }

        float r = MathF.Max(0.005f, extremityRadiusMeters);
        float toughnessMod = MathF.Max(0.1f, tissueToughnessModifier);

        // Cylindrical polar moment of inertia J = (pi * r^4) / 2
        float polarJ = 0.5f * MathF.PI * MathF.Pow(r, 4.0f);
        float area = MathF.PI * r * r;

        // Polar torsional shear stress: tau_polar = (T * r) / J = (2 * T) / (pi * r^3) [Pa]
        float tauPolarPa = (MathF.Abs(twistTorqueNm) * r) / polarJ;

        // Transverse compressive bite shear stress: tau_direct = F_bite / Area [Pa]
        float tauDirectPa = MathF.Abs(biteForceNewtons) / area;

        // Combined shear stress (vector sum) converted to kPa for DF mechanical tensors
        float totalShearPa = MathF.Sqrt((tauPolarPa * tauPolarPa) + (tauDirectPa * tauDirectPa));
        float totalShearKpa = totalShearPa * 0.001f;

        float totalBleedAdded = 0.0f;
        float totalPain = 0.0f;
        int maxPenetratedLayer = -1;
        bool boneFractured = false;
        bool allLayersFractured = true;

        for (int i = 0; i < bodyPart.LayerCount; i++)
        {
            var layer = bodyPart.GetLayer(i);
            var tensor = layer.GetTensor();

            float effectiveYield = tensor.ShearYield * toughnessMod;
            float effectiveFracture = tensor.ShearFracture * toughnessMod;

            if (totalShearKpa >= effectiveYield)
            {
                maxPenetratedLayer = i;
                float strain = totalShearKpa / MathF.Max(1.0f, effectiveFracture);

                // Vascular blood loss scaling with layer vascularity
                float layerBleed = layer.Vascularity * (strain * 0.12f);
                totalBleedAdded += layerBleed;
                totalPain += strain * 25.0f;

                if (totalShearKpa >= effectiveFracture)
                {
                    if (layer.TissueType == DfTissueType.Bone || layer.TissueType == DfTissueType.Cartilage)
                    {
                        boneFractured = true;
                    }
                }
                else
                {
                    // Layer deformed plastically but did not fracture through; stopping penetration
                    allLayersFractured = false;
                    break;
                }
            }
            else
            {
                // Shear stress insufficient to yield this layer
                allLayersFractured = false;
                break;
            }
        }

        bool severed = allLayersFractured && maxPenetratedLayer >= (bodyPart.LayerCount - 1);
        if (severed)
        {
            bodyPart.IsAmputated = true;
            totalBleedAdded *= 2.5f; // Traumatic stump hemorrhage
            totalPain *= 1.5f;
        }

        bodyPart.CurrentBleedRateMlPerTick += totalBleedAdded;
        bodyPart.AccumulatedDamage += totalShearKpa * 0.01f;
        bodyPart.PainLevel = Math.Clamp(bodyPart.PainLevel + totalPain, 0.0f, 100.0f);

        return new DfWoundOutcome(
            maxPenetratedLayer,
            severedLimb: severed,
            boneFractured: boneFractured,
            bleedRateAddedMlPerTick: totalBleedAdded,
            painInflicted: totalPain,
            remainingMomentum: 0f);
    }
}
