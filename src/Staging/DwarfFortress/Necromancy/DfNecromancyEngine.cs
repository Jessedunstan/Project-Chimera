using System;
using System.Numerics;
using Chimera.Staging.DwarfFortress.Anatomy;
using Chimera.Staging.DwarfFortress.Materials;

namespace Chimera.Staging.DwarfFortress.Necromancy;

/// <summary>
/// Deterministic 60Hz evaluation engine for Dwarf Fortress necromantic reanimation,
/// severed appendage locomotion, bite/grasp attacks, and structural pulverization.
/// Zero heap allocations.
/// </summary>
public static class DfNecromancyEngine
{
    public const float MinReanimationVolumeM3 = 0.0004f; // 400 cm3 (hand or rat threshold)
    public const float HumanBoneFractureKPa = 130000.0f; // 130 MPa

    /// <summary>
    /// Evaluates whether a fallen severed anatomical body part can reanimate.
    /// Requires structural matrix (Bone, Chitin, or Cartilage) and sufficient volume.
    /// </summary>
    public static bool CanReanimateLimb(in DfBodyPartAnatomy bodyPart, float volumeM3)
    {
        if (volumeM3 < MinReanimationVolumeM3) return false;
        // Requires that the body part actually has bone tissue and is flagged with bone
        bool hasBoneLayer = bodyPart.Layer0.TissueType == DfTissueType.Bone ||
                            bodyPart.Layer1.TissueType == DfTissueType.Bone ||
                            bodyPart.Layer2.TissueType == DfTissueType.Bone ||
                            bodyPart.Layer3.TissueType == DfTissueType.Bone;
        return bodyPart.HasBone && hasBoneLayer;
    }

    /// <summary>
    /// Reanimates a severed limb into an autonomous crawling thrall.
    /// </summary>
    public static DfReanimatedThrall ReanimateLimb(
        uint thrallId,
        uint sourcePawnId,
        in DfBodyPartAnatomy bodyPart,
        Vector3 position,
        float massKg = 2.5f,
        float volumeM3 = 0.002f,
        float speedMultiplier = 1.0f,
        float durabilityMultiplier = 1.0f)
    {
        DfThrallKind kind = DfThrallKind.SeveredLimb;
        DfUndeadFlags flags = DfUndeadFlags.HasBoneMatrix;

        // Head vs Hand/Foot vs General Limb identification by PartId convention
        // (Part 1 = Head, Part 4/5 = Hand/Foot)
        if (bodyPart.PartId == 1)
        {
            kind = DfThrallKind.SeveredHead;
            flags |= DfUndeadFlags.HasBiteAttack;
        }
        else if (bodyPart.PartId >= 4)
        {
            kind = DfThrallKind.SeveredHandOrFoot;
            flags |= DfUndeadFlags.HasGraspAttack;
        }

        float baseSpeed = kind switch
        {
            DfThrallKind.SeveredHandOrFoot => 1.8f, // Fast skittering
            DfThrallKind.SeveredHead => 0.5f,       // Rolling/dragging along ground
            _ => 1.2f                              // Flailing limb locomotion
        };

        float fractureThreshold = HumanBoneFractureKPa * Math.Clamp(durabilityMultiplier, 0.5f, 5.0f);
        float contactArea = kind == DfThrallKind.SeveredHead ? 400.0f : 150.0f;
        float sharpness = kind == DfThrallKind.SeveredHead ? 0.90f : 0.40f;
        float torque = kind == DfThrallKind.SeveredHead ? 85.0f : 45.0f; // Human bite is ~70-90 Nm

        return new DfReanimatedThrall(
            thrallId: thrallId,
            sourceCreatureId: sourcePawnId,
            kind: kind,
            flags: flags,
            position: position,
            massKg: massKg,
            volumeM3: volumeM3,
            speedMps: baseSpeed * Math.Clamp(speedMultiplier, 0.2f, 3.0f),
            boneFractureKPa: fractureThreshold,
            contactAreaMm2: contactArea,
            sharpnessRatio: sharpness,
            torqueNm: torque
        );
    }

    /// <summary>
    /// Discrete 60Hz tick update for active reanimated thralls.
    /// Steers towards target position and evaluates attack distance.
    /// </summary>
    public static void StepThrall(
        ref DfReanimatedThrall thrall,
        Vector3 targetPos,
        float dtSeconds = 0.0166667f)
    {
        if (!thrall.IsActive || thrall.IsDestroyed) return;

        thrall.TargetPosition = targetPos;
        Vector3 toTarget = targetPos - thrall.Position;
        float distSq = toTarget.LengthSquared();

        if (distSq > 0.04f) // Greater than 20cm away
        {
            Vector3 dir = Vector3.Normalize(toTarget);
            thrall.Velocity = dir * thrall.MovementSpeedMps;
            thrall.Position += thrall.Velocity * dtSeconds;
        }
        else
        {
            thrall.Velocity = Vector3.Zero; // In melee contact range!
        }
    }

    /// <summary>
    /// Executes an attack by a reanimated appendage against living target anatomy.
    /// Severed heads deliver biting mandibular torque; crawling hands deliver crushing grasps.
    /// </summary>
    public static DfWoundOutcome ExecuteThrallStrike(
        in DfReanimatedThrall thrall,
        ref DfBodyPartAnatomy targetPart)
    {
        var boneMat = new DfMaterialTensor(
            materialCode: 204, category: 7, flags: 0,
            solidDensity: 1850f, specificHeat: 1300f, meltingPointK: 1400f, boilingPointK: 2000f,
            ignitePointK: 800f, heatDamagePointK: 450f, coldDamagePointK: 200f,
            impactYield: 150000f, impactFracture: 200000f, impactStrainAtYield: 150f,
            compressiveYield: 150000f, compressiveFracture: 200000f, compressiveStrainAtYield: 150f,
            tensileYield: 100000f, tensileFracture: 140000f, tensileStrainAtYield: 180f,
            torsionYield: 80000f, torsionFracture: 120000f, torsionStrainAtYield: 200f,
            shearYield: 80000f, shearFracture: 120000f, shearStrainAtYield: 200f,
            bendingYield: 120000f, bendingFracture: 160000f, bendingStrainAtYield: 160f,
            maxEdge: 10000f);

        bool isEdged = thrall.HasBiteAttack; // Teeth are edged; hands are blunt grasp
        float strikingVelocity = MathF.Max(6.0f, thrall.MovementSpeedMps * 4.0f);
        float area = MathF.Min(thrall.NaturalContactAreaMm2, 25.0f);

        return DfAnatomicalDamageEvaluator.EvaluateStrike(
            bodyPart: ref targetPart,
            weaponMaterial: in boneMat,
            weaponMassKg: thrall.MassKg,
            velocityMs: strikingVelocity,
            contactAreaMm2: area,
            isEdged: isEdged
        );
    }
}
