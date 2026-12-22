using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Unmanaged 32-byte Recipe 2 Universal Kinetic Striker &amp; Strain Energy Yield Tensor.
/// Evaluates continuous Cauchy stress (sigma = m * v / (dt * A)) and elastic strain energy
/// density (U = sigma^2 / (2 * E)) against material fracture toughness G_c without any discrete
/// tool/material hardness lookup tables. Zero steady-state GC allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 32)]
public readonly struct KineticStrainYieldTensor
{
    public readonly float AppliedCauchyStressPa;        // 4 bytes
    public readonly float StrainEnergyDensityJm3;       // 4 bytes
    public readonly float CriticalFractureToughnessJm3; // 4 bytes
    public readonly float YieldMarginRatio;             // 4 bytes (U / G_c; >= 1.0 => fracture)
    public readonly float ContactDurationSeconds;       // 4 bytes
    public readonly float ContactAreaM2;                // 4 bytes
    public readonly float ImpactMomentumNs;             // 4 bytes
    public readonly byte FracturesMaterial;             // 1 byte (+ 3 bytes struct pad = 32 bytes)

    public KineticStrainYieldTensor(
        float appliedCauchyStressPa,
        float strainEnergyDensityJm3,
        float criticalFractureToughnessJm3,
        float yieldMarginRatio,
        float contactDurationSeconds,
        float contactAreaM2,
        float impactMomentumNs,
        byte fracturesMaterial)
    {
        AppliedCauchyStressPa = appliedCauchyStressPa;
        StrainEnergyDensityJm3 = strainEnergyDensityJm3;
        CriticalFractureToughnessJm3 = criticalFractureToughnessJm3;
        YieldMarginRatio = yieldMarginRatio;
        ContactDurationSeconds = contactDurationSeconds;
        ContactAreaM2 = contactAreaM2;
        ImpactMomentumNs = impactMomentumNs;
        FracturesMaterial = fracturesMaterial;
    }

    public bool DoesFracture => FracturesMaterial != 0;
}

/// <summary>
/// Unmanaged outcome of a voxel kinetic strike and excavation attempt. Blittable, 0 GC allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct VoxelExcavationOutcome
{
    public bool IsExcavated { get; }
    public DfStrikeResultType StrikeType { get; }
    public float AppliedShearStressKpa { get; }
    public float EffectiveShearFractureKpa { get; }
    public float ExcavationProgress { get; } // 0.0 to 1.0 (1.0 = fractured and extracted)
    public float DamageDealt { get; }
    public float TransferredMomentum { get; }
    public float KineticEnergyJoules { get; }

    public VoxelExcavationOutcome(
        bool isExcavated,
        DfStrikeResultType strikeType,
        float appliedShearStressKpa,
        float effectiveShearFractureKpa,
        float excavationProgress,
        float damageDealt,
        float transferredMomentum,
        float kineticEnergyJoules)
    {
        IsExcavated = isExcavated;
        StrikeType = strikeType;
        AppliedShearStressKpa = appliedShearStressKpa;
        EffectiveShearFractureKpa = effectiveShearFractureKpa;
        ExcavationProgress = Math.Clamp(excavationProgress, 0.0f, 1.0f);
        DamageDealt = damageDealt;
        TransferredMomentum = transferredMomentum;
        KineticEnergyJoules = kineticEnergyJoules;
    }

    /// <summary>
    /// Residual micro-fissure plastic strain normalized to [0.0..1.0] (accumulated work-hardening fatigue).
    /// </summary>
    public float ResidualMicroFissureStrain => ExcavationProgress;

    /// <summary>
    /// Residual micro-fissure strain mapped to 6-bit quantum [0..63] for bit-packed storage in VoxelCustomData bits 0..5.
    /// </summary>
    public byte ResidualStrain6Bit => (byte)Math.Clamp((int)MathF.Round(ExcavationProgress * 63.0f), 0, 63);

    /// <summary>
    /// Residual micro-fissure strain mapped to byte [0..255] for direct storage in Voxel.CustomData.
    /// </summary>
    public byte ResidualStrainByte => (byte)Math.Clamp((int)MathF.Round(ExcavationProgress * 255.0f), 0, 255);
}

/// <summary>
/// The Universal Kinetic Striker Engine for Project Chimera.
/// Unifies voxel excavation (mining) and anatomical flesh/bone striking under the exact same
/// shear stress equation: tau = (momentum * sharpness) / (area * dt).
/// Adheres strictly to Zero Steady-State Heap Allocation and pure Model-View isolation.
/// </summary>
public static class UniversalKineticStrikerEngine
{
    /// <summary>
    /// Default impact deceleration duration: 1 millisecond (0.001 s).
    /// </summary>
    public const float DefaultImpactDurationSeconds = 0.001f;

    /// <summary>
    /// Minimum physical acoustic contact duration: 0.2 milliseconds (0.0002 s).
    /// </summary>
    public const float MinContactDurationSeconds = 0.0002f;

    /// <summary>
    /// Maximum physical acoustic contact duration: 3.0 milliseconds (0.0030 s).
    /// </summary>
    public const float MaxContactDurationSeconds = 0.0030f;

    /// <summary>
    /// Base work-hardening dulling coefficient per N·s of transferred impulse.
    /// </summary>
    public const float DefaultDullingCoefficient = 0.002f;

    /// <summary>
    /// Base physiological hemorrhage rate per tick per damaged tissue layer.
    /// </summary>
    private const float BaseBleedConstant = 0.05f;

    /// <summary>
    /// Calculates contact duration dt as a function of target acoustic speed:
    /// dt = 2.0 * R_tip / sqrt(E_target / rho_target), clamped to [0.2ms..3.0ms].
    /// </summary>
    /// <param name="tipRadiusM">Striker tip radius in meters.</param>
    /// <param name="youngsModulusPa">Target Young's Modulus in Pascals (N/m²).</param>
    /// <param name="densityKgM3">Target solid density in kg/m³.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateContactDurationSeconds(float tipRadiusM, float youngsModulusPa, float densityKgM3)
    {
        if (youngsModulusPa <= 1e-4f || densityKgM3 <= 1e-4f)
        {
            return DefaultImpactDurationSeconds;
        }

        float acousticSpeed = MathF.Sqrt(youngsModulusPa / densityKgM3);
        if (acousticSpeed <= 1e-4f)
        {
            return DefaultImpactDurationSeconds;
        }

        float dt = (2.0f * MathF.Max(1e-7f, tipRadiusM)) / acousticSpeed;
        return Math.Clamp(dt, MinContactDurationSeconds, MaxContactDurationSeconds);
    }

    /// <summary>
    /// Calculates contact duration dt from striker geometry and target tensor acoustic speed:
    /// dt = 2.0 * R_tip / sqrt(E_target / rho_target), clamped to [0.2ms..3.0ms].
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateContactDurationSeconds(in StrikerGeometry striker, in DfMaterialTensor targetMaterial)
    {
        float e = targetMaterial.TensileYoungsModulusPa;
        if (e <= 1e-4f) e = targetMaterial.CompressiveYield * 1e5f;
        return CalculateContactDurationSeconds(striker.TipRadiusM, e, targetMaterial.SolidDensity);
    }

    /// <summary>
    /// Calculates contact duration dt from striker geometry and raw target material acoustic speed:
    /// dt = 2.0 * R_tip / sqrt(E_target / rho_target), clamped to [0.2ms..3.0ms].
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateContactDurationSeconds(in StrikerGeometry striker, in RawMaterialProperties targetMaterial)
    {
        float e = targetMaterial.TensileYoungsModulusPa;
        if (e <= 1e-4f) e = targetMaterial.CompressiveYield * 1e5f;
        return CalculateContactDurationSeconds(striker.TipRadiusM, e, targetMaterial.SolidDensity);
    }

    /// <summary>
    /// Calculates striker sharpness dulling via Newton's third law:
    /// Striking rock with hardness exceeding striker material hardness dulls SharpnessRatio
    /// proportionally to transferred impulse.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateSharpnessDulling(
        float targetHardnessKpa,
        float strikerHardnessKpa,
        float transferredImpulseNs,
        float dullingCoefficient = DefaultDullingCoefficient)
    {
        if (targetHardnessKpa <= strikerHardnessKpa || transferredImpulseNs <= 0.0f)
        {
            return 0.0f;
        }

        float excessHardnessFactor = (targetHardnessKpa - strikerHardnessKpa) / MathF.Max(1.0f, targetHardnessKpa);
        return dullingCoefficient * transferredImpulseNs * excessHardnessFactor;
    }

    /// <summary>
    /// Applies Newton's third law dulling to a striker geometry, blunting the tip if target hardness exceeds striker hardness.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StrikerGeometry ApplyNewtonThirdLawDulling(
        in StrikerGeometry striker,
        float targetHardnessKpa,
        float transferredImpulseNs,
        float dullingCoefficient = DefaultDullingCoefficient)
    {
        float strikerHardness = MaterialRegistry.GetProperties(striker.StrikerMaterial).Hardness;
        float deltaSharpness = CalculateSharpnessDulling(targetHardnessKpa, strikerHardness, transferredImpulseNs, dullingCoefficient);
        return striker.WithDulling(deltaSharpness);
    }

    /// <summary>
    /// Applies Newton's third law dulling to a striker geometry using target material tensor.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StrikerGeometry ApplyNewtonThirdLawDulling(
        in StrikerGeometry striker,
        in DfMaterialTensor targetMaterial,
        float transferredImpulseNs,
        float dullingCoefficient = DefaultDullingCoefficient) =>
        ApplyNewtonThirdLawDulling(in striker, targetMaterial.Hardness, transferredImpulseNs, dullingCoefficient);

    /// <summary>
    /// Applies Newton's third law dulling to a striker geometry using target raw material properties.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StrikerGeometry ApplyNewtonThirdLawDulling(
        in StrikerGeometry striker,
        in RawMaterialProperties targetMaterial,
        float transferredImpulseNs,
        float dullingCoefficient = DefaultDullingCoefficient) =>
        ApplyNewtonThirdLawDulling(in striker, targetMaterial.Hardness, transferredImpulseNs, dullingCoefficient);

    /// <summary>
    /// Calculates applied shear stress (in kPa) generated by a striker geometry upon contact:
    /// tau_Pa = (momentum * sharpness) / (area_m2 * dt)
    /// tau_kPa = tau_Pa / 1000.0
    /// </summary>
    /// <param name="striker">Continuous striker geometry.</param>
    /// <param name="dt">Impact duration in seconds (default 1ms = 0.001s).</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateShearStressKpa(in StrikerGeometry striker, float dt = DefaultImpactDurationSeconds)
    {
        float validDt = MathF.Max(1e-5f, dt);
        float momentum = striker.Momentum;
        float sharpness = striker.SharpnessRatio;
        float areaM2 = MathF.Max(1e-10f, striker.ContactAreaM2);

        // Peak contact force: F = (momentum * sharpness) / dt
        float peakForceNewtons = (momentum * sharpness) / validDt;

        // Shear stress tau in Pascals (N / m²)
        float tauPascals = peakForceNewtons / areaM2;

        // Convert to kPa (matches Dwarf Fortress shear yield/fracture tensors)
        return tauPascals / 1000.0f;
    }

    /// <summary>
    /// Number of tool strikes required to excavate a full 1 m^3 voxel, derived continuously from the target
    /// shear fracture strength: N = 1 + log2(1 + tau_fracture / 100 kPa). Soil ~2.6, granite ~6.6, iron ~13.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateMacroVoxelStrikeCount(in RawMaterialProperties target)
    {
        float fracture = MathF.Max(1.0f, target.ShearFracture);
        return 1.0f + MathF.Log2(1.0f + fracture / 100.0f);
    }

    /// <summary>
    /// Shear-threshold modifier that scales a material's point-contact fracture tensor up to the macroscopic
    /// 1 m^3 block scale, so that a striker tip shattering a few mm^2 of rock only removes the full voxel after
    /// <see cref="CalculateMacroVoxelStrikeCount"/> plastic strikes (each dealing 0.5 * tau_applied).
    /// Feed the result into <c>VoxelWorld.MineVoxelWithStriker(..., shearThresholdModifier)</c>.
    /// </summary>
    public static float CalculateMacroVoxelFractureModifier(in StrikerGeometry striker, in RawMaterialProperties target)
    {
        var referencePickaxe = StrikerGeometry.CreatePickaxe();
        float dt = CalculateContactDurationSeconds(in referencePickaxe, in target);
        float refApplied = CalculateShearStressKpa(in referencePickaxe, dt);
        float strikes = CalculateMacroVoxelStrikeCount(in target);
        float fracture = MathF.Max(1.0f, target.ShearFracture);
        // effectiveFracture = strikes * perStrikeDamage of reference pickaxe, so sharper/faster tools mine faster
        return MathF.Max(1.0f, (strikes * 0.5f * refApplied) / fracture);
    }

    /// <summary>
    /// Evaluates mining voxel excavation against a target material using the universal shear stress equation:
    /// tau = (momentum * sharpness) / (area * dt).
    /// If tau >= ShearFracture, the voxel fractures and is cleanly excavated.
    /// If ShearYield <= tau < ShearFracture, plastic chipping and partial damage occurs.
    /// If tau < ShearYield, the tool deflects with zero excavation progress.
    /// Incorporates stress-corrosion cracking: moisture in subterranean mud silt (>= MoistSilt) lowers effective shear fracture stress.
    /// </summary>
    public static VoxelExcavationOutcome EvaluateVoxelExcavation(
        in StrikerGeometry striker,
        in DfMaterialTensor targetMaterial,
        float priorAccumulatedDamage = 0.0f,
        float shearThresholdModifier = 1.0f,
        float dt = 0.0f,
        byte mudSiltLevel = 0,
        float macroWorkScale = 1.0f)
    {
        float effectiveDt = dt > 0.0f ? dt : CalculateContactDurationSeconds(in striker, in targetMaterial);
        float appliedShearKpa = CalculateShearStressKpa(in striker, effectiveDt);
        float kineticEnergy = striker.KineticEnergyJoules;
        float momentum = striker.Momentum;

        float fractureMod = MathF.Max(0.1f, shearThresholdModifier);

        // Stress-corrosion cracking: moisture in micro-fissures and subterranean silt reduces rock surface energy
        // MoistSilt (2) -> 10% reduction; ArableSporeSoil (3) -> 15% reduction
        if (mudSiltLevel >= 2)
        {
            float corrosionReduction = mudSiltLevel == 2 ? 0.90f : 0.85f;
            fractureMod *= corrosionReduction;
        }

        float effectiveFracture = MathF.Max(1.0f, targetMaterial.ShearFracture * fractureMod);

        // In rock mechanics, micro-crack fatigue initiation occurs at ~50% of fracture stress if DF yield equals fracture
        float rawYield = targetMaterial.ShearYield < targetMaterial.ShearFracture
            ? targetMaterial.ShearYield
            : targetMaterial.ShearFracture * 0.5f;
        float maxYieldBound = MathF.Max(1.0f, effectiveFracture - 0.1f);
        float yieldScale = MathF.Min(1.0f, fractureMod);
        float effectiveYield = Math.Clamp(rawYield * yieldScale, 1.0f, maxYieldBound);

        if (appliedShearKpa < effectiveYield)
        {
            // Tool/striker bounces off rock face; insufficient shear to induce plastic deformation
            return new VoxelExcavationOutcome(
                isExcavated: false,
                strikeType: DfStrikeResultType.Deflected,
                appliedShearStressKpa: appliedShearKpa,
                effectiveShearFractureKpa: effectiveFracture,
                excavationProgress: Math.Clamp(priorAccumulatedDamage / (effectiveFracture * MathF.Max(1.0f, macroWorkScale)), 0.0f, 0.99f),
                damageDealt: kineticEnergy * 0.05f,
                transferredMomentum: momentum * 0.15f,
                kineticEnergyJoules: kineticEnergy
            );
        }

        if (appliedShearKpa < effectiveFracture || macroWorkScale > 1.0f)
        {
            // Plastic deformation: chisel/pick chipped rock surface; progress accumulates.
            // macroWorkScale > 1 enlarges the fracture work budget to the full 1 m^3 voxel (yield is NOT scaled),
            // so even a point-contact shatter only removes a chip per strike.
            float workBudget = effectiveFracture * MathF.Max(1.0f, macroWorkScale);
            float strikeDamage = appliedShearKpa * 0.5f;
            float totalDamage = priorAccumulatedDamage + strikeDamage;
            float overallProgress = totalDamage / workBudget;

            bool reachedFracture = overallProgress >= 1.0f;
            return new VoxelExcavationOutcome(
                isExcavated: reachedFracture,
                strikeType: reachedFracture ? DfStrikeResultType.Shattered : DfStrikeResultType.PlasticDeformation,
                appliedShearStressKpa: appliedShearKpa,
                effectiveShearFractureKpa: effectiveFracture,
                excavationProgress: Math.Clamp(overallProgress, 0.0f, 1.0f),
                damageDealt: strikeDamage,
                transferredMomentum: momentum * 0.6f,
                kineticEnergyJoules: kineticEnergy
            );
        }

        // Catastrophic shear fracture: pickaxe tip instantly shatters the rock matrix!
        return new VoxelExcavationOutcome(
            isExcavated: true,
            strikeType: DfStrikeResultType.Shattered,
            appliedShearStressKpa: appliedShearKpa,
            effectiveShearFractureKpa: effectiveFracture,
            excavationProgress: 1.0f,
            damageDealt: appliedShearKpa,
            transferredMomentum: momentum,
            kineticEnergyJoules: kineticEnergy
        );
    }

    /// <summary>
    /// Overload evaluating voxel excavation using <see cref="RawMaterialProperties"/>.
    /// </summary>
    public static VoxelExcavationOutcome EvaluateVoxelExcavation(
        in StrikerGeometry striker,
        in RawMaterialProperties targetMaterial,
        float priorAccumulatedDamage = 0.0f,
        float shearThresholdModifier = 1.0f,
        float dt = 0.0f,
        byte mudSiltLevel = 0,
        float macroWorkScale = 1.0f)
    {
        var tensor = targetMaterial.ToDfMaterialTensor();
        return EvaluateVoxelExcavation(in striker, in tensor, priorAccumulatedDamage, shearThresholdModifier, dt, mudSiltLevel, macroWorkScale);
    }

    /// <summary>
    /// Overload evaluating voxel excavation directly from <see cref="MaterialId"/>.
    /// </summary>
    public static VoxelExcavationOutcome EvaluateVoxelExcavation(
        in StrikerGeometry striker,
        MaterialId materialId,
        float priorAccumulatedDamage = 0.0f,
        float shearThresholdModifier = 1.0f,
        float dt = 0.0f,
        byte mudSiltLevel = 0,
        float macroWorkScale = 1.0f)
    {
        if (materialId == MaterialId.None)
        {
            return new VoxelExcavationOutcome(true, DfStrikeResultType.Shattered, 0f, 0f, 1f, 0f, 0f, 0f);
        }

        var props = MaterialRegistry.GetProperties(materialId);
        return EvaluateVoxelExcavation(in striker, in props, priorAccumulatedDamage, shearThresholdModifier, dt, mudSiltLevel, macroWorkScale);
    }

    /// <summary>
    /// Zero-allocation batch evaluator for multiple simultaneous voxel strikes.
    /// Operates over flat contiguous unmanaged buffers via Span and ReadOnlySpan.
    /// </summary>
    public static int EvaluateVoxelExcavationBatch(
        ReadOnlySpan<StrikerGeometry> strikers,
        ReadOnlySpan<DfMaterialTensor> targets,
        Span<VoxelExcavationOutcome> outcomes,
        float shearThresholdModifier = 1.0f,
        float dt = DefaultImpactDurationSeconds)
    {
        int count = Math.Min(strikers.Length, Math.Min(targets.Length, outcomes.Length));
        for (int i = 0; i < count; i++)
        {
            outcomes[i] = EvaluateVoxelExcavation(strikers[i], targets[i], 0.0f, shearThresholdModifier, dt);
        }
        return count;
    }

    /// <summary>
    /// Evaluates anatomical flesh, muscle, and bone wound penetration under the exact same
    /// universal shear stress equation: tau = (momentum * sharpness) / (area * dt).
    /// Traverses concentric anatomical tissue layers (Skin -> Fat -> Muscle -> Bone) sequentially.
    /// </summary>
    public static DfWoundOutcome EvaluateAnatomicalStrike(
        ref DfBodyPartAnatomy bodyPart,
        in StrikerGeometry striker,
        float tissueToughnessModifier = 1.0f,
        float strikerDensityKgM3 = 7850.0f,
        float dt = DefaultImpactDurationSeconds)
    {
        if (bodyPart.IsAmputated)
        {
            return new DfWoundOutcome(-1, severedLimb: false, boneFractured: false, 0f, 0f, 0f);
        }

        float currentMomentum = striker.Momentum;
        float currentEnergy = striker.KineticEnergyJoules;
        float mass = striker.MassKg;
        float sharpness = striker.SharpnessRatio;
        float areaMm2 = striker.ContactAreaMm2;
        float areaM2 = MathF.Max(1e-10f, striker.ContactAreaM2);
        float toughnessMod = MathF.Max(0.1f, tissueToughnessModifier);

        float totalBleedAdded = 0.0f;
        float totalPain = 0.0f;
        int maxPenetratedLayer = -1;
        bool limbSevered = false;
        bool boneFractured = false;

        // Is this an edged/acute strike or a blunt compressive strike?
        bool isEdged = sharpness >= 0.15f;

        // Sequential traversal of concentric tissue layers: 0: Skin, 1: Fat, 2: Muscle, 3: Bone
        for (int i = 0; i < 4 && currentEnergy > 0.01f; i++)
        {
            DfTissueLayer layer = i switch
            {
                0 => bodyPart.Layer0,
                1 => bodyPart.Layer1,
                2 => bodyPart.Layer2,
                _ => bodyPart.Layer3
            };

            DfMaterialTensor tissueTensor = layer.GetTensor();

            if (isEdged)
            {
                // Universal Shear Stress Equation: tau = (momentum * sharpness) / (area * dt)
                float validDt = MathF.Max(1e-5f, dt);
                float appliedShearKpa = ((currentMomentum * sharpness) / validDt / areaM2) / 1000.0f;
                float effectiveYield = tissueTensor.ShearYield * toughnessMod;
                float effectiveFracture = tissueTensor.ShearFracture * toughnessMod;

                if (appliedShearKpa < effectiveYield)
                {
                    // Deflected by tissue toughness/armor
                    totalPain += currentEnergy * 0.1f;
                    break;
                }

                maxPenetratedLayer = i;

                // Energy required to cut through this tissue layer thickness (stress * volume = Joules)
                float layerVolumeM3 = (areaMm2 * 1e-6f) * (layer.ThicknessMm * 1e-3f);
                float energyCost = effectiveFracture * 1000.0f * layerVolumeM3;

                currentEnergy = MathF.Max(0.0f, currentEnergy - energyCost);
                currentMomentum = MathF.Sqrt(MathF.Max(0.0f, 2.0f * mass * currentEnergy));

                // Bleeding and pain contribution
                totalBleedAdded += layer.Vascularity * (areaMm2 * 0.1f) * BaseBleedConstant;
                totalPain += energyCost * 0.5f;

                // Check for Bone Severing
                if (layer.TissueType == DfTissueType.Bone)
                {
                    float boneStructuralAreaM2 = 800e-6f;
                    float severEnergyCost = effectiveFracture * 1000.0f * (boneStructuralAreaM2 * layer.ThicknessMm * 1e-3f);

                    if (appliedShearKpa >= effectiveFracture && currentEnergy >= severEnergyCost && mass >= 1.0f)
                    {
                        limbSevered = true;
                        boneFractured = true;
                        bodyPart.IsAmputated = true;
                        totalBleedAdded += 5.0f; // Arterial hemorrhage from amputation
                        totalPain += 100.0f;
                    }
                    else
                    {
                        boneFractured = true; // Chipped / notched bone
                        currentEnergy = 0.0f;
                    }
                    break;
                }
            }
            else
            {
                // Blunt Impact Crush: sigma = F / A
                const float dtBlunt = 0.002f;
                float peakForce = currentMomentum / dtBlunt;
                float appliedImpactKpa = (peakForce / areaM2) / 1000.0f;
                float densityMult = Math.Clamp(strikerDensityKgM3 / 7850.0f, 0.2f, 3.0f);
                float effectiveStressKpa = appliedImpactKpa * densityMult;

                float effectiveYield = tissueTensor.ImpactYield * toughnessMod;
                float effectiveFracture = tissueTensor.ImpactFracture * toughnessMod;

                if (effectiveStressKpa < effectiveYield)
                {
                    totalPain += currentEnergy * 0.15f;
                    break;
                }

                maxPenetratedLayer = i;

                float layerVolumeM3 = (areaMm2 * 1e-6f) * (layer.ThicknessMm * 1e-3f);
                float energyCost = effectiveFracture * 1000.0f * layerVolumeM3 * 0.7f;

                currentEnergy = MathF.Max(0.0f, currentEnergy - energyCost);
                currentMomentum = MathF.Sqrt(MathF.Max(0.0f, 2.0f * mass * currentEnergy));

                totalBleedAdded += layer.Vascularity * (areaMm2 * 0.05f) * BaseBleedConstant;
                totalPain += energyCost * 0.8f;

                if (layer.TissueType == DfTissueType.Bone)
                {
                    if (effectiveStressKpa >= effectiveFracture)
                    {
                        boneFractured = true;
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

    /// <summary>
    /// Generates unmanaged secondary shrapnel fragments when a high-kinetic projectile or falling boulder
    /// shatters against solid rock (tau >= ShearFracture). Fragments carry the remaining kinetic energy
    /// after rock fracture energy expenditure, ejecting along the hemispherical bounce cone of the rock face.
    /// Zero heap allocations, populating caller-supplied buffer.
    /// </summary>
    public static int GenerateRockShatterShrapnel(
        in StrikerGeometry impactStriker,
        in DfMaterialTensor rockMaterial,
        in System.Numerics.Vector3 impactPoint,
        in System.Numerics.Vector3 impactNormal,
        Span<ShrapnelFragment> outFragments,
        ushort sourceMaterialCode = 0,
        float energyRetentionFraction = 0.65f,
        float dt = DefaultImpactDurationSeconds)
    {
        float appliedShearKpa = CalculateShearStressKpa(in impactStriker, dt);
        if (appliedShearKpa < rockMaterial.ShearFracture)
        {
            return 0; // Did not reach catastrophic shear fracture; no shrapnel produced
        }

        float initialKineticEnergy = impactStriker.KineticEnergyJoules;
        // Energy expended fracturing the rock contact volume (shear fracture * contact area * depth)
        const float fractureCraterDepthM = 0.05f; // ~5 cm crater depth
        float fractureEnergyCost = rockMaterial.ShearFracture * 1000.0f * (impactStriker.ContactAreaM2 * fractureCraterDepthM);
        float remainingEnergy = MathF.Max(0.0f, (initialKineticEnergy - fractureEnergyCost) * energyRetentionFraction);

        if (remainingEnergy < 5.0f || outFragments.Length == 0)
        {
            return 0;
        }

        int count = Math.Min(outFragments.Length, 16);
        // Total shrapnel mass combines ejected rock fragments and fractured projectile mass
        float shrapnelMass = (impactStriker.MassKg * 0.40f) + 0.50f;
        float fragmentMass = MathF.Max(0.005f, shrapnelMass / count);
        float fragmentEnergy = remainingEnergy / count;
        float fragmentSpeed = MathF.Sqrt(2.0f * fragmentEnergy / fragmentMass);

        // Compute local orthonormal tangent basis around impactNormal
        System.Numerics.Vector3 norm = impactNormal.LengthSquared() > 1e-6f
            ? System.Numerics.Vector3.Normalize(impactNormal)
            : System.Numerics.Vector3.UnitY;
        System.Numerics.Vector3 tangent = MathF.Abs(norm.Y) < 0.99f
            ? System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(norm, System.Numerics.Vector3.UnitY))
            : System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(norm, System.Numerics.Vector3.UnitZ));
        System.Numerics.Vector3 bitangent = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(norm, tangent));

        for (int i = 0; i < count; i++)
        {
            // Deterministic distribution over hemispherical reflection cone
            float theta = (2.0f * MathF.PI * i) / count;
            float phi = 0.20f + 0.60f * ((float)i / count); // 11° to 45° from surface normal

            System.Numerics.Vector3 radial = tangent * MathF.Cos(theta) + bitangent * MathF.Sin(theta);
            System.Numerics.Vector3 dir = System.Numerics.Vector3.Normalize(norm * MathF.Cos(phi) + radial * MathF.Sin(phi));
            System.Numerics.Vector3 fragmentVel = dir * fragmentSpeed;

            // Fractured stone/metal shards have razor-sharp jagged edges and small contact area
            float shardSharpness = 1.30f + 0.10f * (i % 5);
            float shardContactMm2 = 1.5f + 0.5f * (i % 4);
            float shardDrag = 0.75f;

            outFragments[i] = new ShrapnelFragment(
                position: impactPoint + norm * 0.05f,
                velocity: fragmentVel,
                massKg: fragmentMass,
                contactAreaMm2: shardContactMm2,
                sharpnessRatio: shardSharpness,
                ballisticDragCoefficient: shardDrag,
                sectionalDensity: 0.0f,
                sourceMaterialId: sourceMaterialCode
            );
        }

        return count;
    }

    /// <summary>
    /// Evaluates impact of a shrapnel fragment upon a pawn body part at a given 3D distance.
    /// Accounts for ballistic drag attenuation over distance before evaluating anatomical tissue wound penetration.
    /// </summary>
    public static DfWoundOutcome EvaluateShrapnelAnatomicalStrike(
        ref DfBodyPartAnatomy bodyPart,
        in ShrapnelFragment fragment,
        float distanceMeters,
        float tissueToughnessModifier = 1.0f)
    {
        if (bodyPart.IsAmputated || distanceMeters < 0.0f)
        {
            return new DfWoundOutcome(-1, false, false, 0f, 0f, 0f);
        }

        // Ballistic drag velocity decay over distance:
        // v(d) = v0 * exp(-0.5 * rho * (Cd / SD) * d)
        const float airDensity = 1.225f;
        float decayExponent = -0.5f * airDensity * (fragment.BallisticDragCoefficient / MathF.Max(1.0f, fragment.SectionalDensity)) * distanceMeters;
        float attenuatedVelocity = fragment.Speed * MathF.Exp(Math.Clamp(decayExponent, -10.0f, 0.0f));

        if (attenuatedVelocity < 2.0f)
        {
            // Shrapnel has lost lethal velocity due to air drag
            return new DfWoundOutcome(-1, false, false, 0f, 0f, 0f);
        }

        var impactStriker = new StrikerGeometry(
            massKg: fragment.MassKg,
            velocityMs: attenuatedVelocity,
            contactAreaMm2: fragment.ContactAreaMm2,
            sharpnessRatio: fragment.SharpnessRatio,
            strikerMaterial: MaterialId.None,
            ballisticDragCoefficient: fragment.BallisticDragCoefficient,
            sectionalDensity: fragment.SectionalDensity
        );

        return EvaluateAnatomicalStrike(
            ref bodyPart,
            in impactStriker,
            tissueToughnessModifier: tissueToughnessModifier,
            strikerDensityKgM3: 2700.0f, // Typical fractured rock density
            dt: DefaultImpactDurationSeconds
        );
    }

    /// <summary>
    /// Evaluates a batch of shrapnel fragments impacting individual pawn body parts at specified distances.
    /// Zero heap allocations, mutating bodyParts in-place and returning number of wounds recorded.
    /// </summary>
    public static int EvaluateShrapnelStrikeBatch(
        ReadOnlySpan<ShrapnelFragment> fragments,
        Span<DfBodyPartAnatomy> pawnParts,
        ReadOnlySpan<float> distancesMeters,
        Span<DfWoundOutcome> outWounds,
        float tissueToughnessModifier = 1.0f)
    {
        int count = Math.Min(fragments.Length, Math.Min(pawnParts.Length, Math.Min(distancesMeters.Length, outWounds.Length)));
        for (int i = 0; i < count; i++)
        {
            outWounds[i] = EvaluateShrapnelAnatomicalStrike(
                ref pawnParts[i],
                fragments[i],
                distancesMeters[i],
                tissueToughnessModifier
            );
        }
        return count;
    }

    /// <summary>
    /// Executes a complete high-kinetic projectile rock impact:
    /// 1. Evaluates rock excavation via universal shear equation: tau = (momentum * sharpness) / (area * dt).
    /// 2. If tau >= ShearFracture, generates unmanaged secondary shrapnel fragments carrying remaining kinetic energy.
    /// 3. Propagates shrapnel into nearby pawn anatomies, inflicts wounds, and returns total wound count.
    /// Zero heap allocations, pure unmanaged Spans.
    /// </summary>
    public static int EvaluateHighKineticRockImpactWithShrapnel(
        in StrikerGeometry projectileStriker,
        in DfMaterialTensor rockMaterial,
        in System.Numerics.Vector3 impactPoint,
        in System.Numerics.Vector3 impactNormal,
        Span<ShrapnelFragment> fragmentBuffer,
        Span<DfBodyPartAnatomy> nearbyPawnParts,
        ReadOnlySpan<System.Numerics.Vector3> pawnPartPositions,
        Span<DfWoundOutcome> outWoundOutcomes,
        out VoxelExcavationOutcome excavationOutcome,
        ushort sourceMaterialCode = 0,
        float maxShrapnelRange = 12.0f,
        float tissueToughnessModifier = 1.0f,
        float dt = DefaultImpactDurationSeconds)
    {
        excavationOutcome = EvaluateVoxelExcavation(
            in projectileStriker,
            in rockMaterial,
            priorAccumulatedDamage: 0.0f,
            shearThresholdModifier: 1.0f,
            dt: dt
        );

        if (excavationOutcome.StrikeType != DfStrikeResultType.Shattered)
        {
            return 0; // Rock did not fracture; no secondary shrapnel produced
        }

        int fragmentCount = GenerateRockShatterShrapnel(
            in projectileStriker,
            in rockMaterial,
            impactPoint,
            impactNormal,
            fragmentBuffer,
            sourceMaterialCode: sourceMaterialCode,
            energyRetentionFraction: 0.65f,
            dt: dt
        );

        if (fragmentCount == 0 || nearbyPawnParts.Length == 0)
        {
            return 0;
        }

        int woundCount = 0;
        int maxWounds = outWoundOutcomes.Length;

        // Disperse generated fragments against nearby pawn anatomical body parts
        for (int f = 0; f < fragmentCount && woundCount < maxWounds; f++)
        {
            ref readonly var fragment = ref fragmentBuffer[f];
            System.Numerics.Vector3 fragDir = System.Numerics.Vector3.Normalize(fragment.Velocity);

            int bestPawnIdx = -1;
            float bestDistance = float.MaxValue;

            for (int p = 0; p < nearbyPawnParts.Length && p < pawnPartPositions.Length; p++)
            {
                if (nearbyPawnParts[p].IsAmputated) continue;

                System.Numerics.Vector3 toPawn = pawnPartPositions[p] - impactPoint;
                float distance = toPawn.Length();

                if (distance > maxShrapnelRange || distance < 0.05f) continue;

                System.Numerics.Vector3 toPawnDir = toPawn / distance;
                float alignment = System.Numerics.Vector3.Dot(fragDir, toPawnDir);

                // Fragment trajectory cone matches pawn direction within ~60 degree angle
                if (alignment >= 0.50f && distance < bestDistance)
                {
                    bestDistance = distance;
                    bestPawnIdx = p;
                }
            }

            if (bestPawnIdx >= 0)
            {
                var wound = EvaluateShrapnelAnatomicalStrike(
                    ref nearbyPawnParts[bestPawnIdx],
                    fragment,
                    bestDistance,
                    tissueToughnessModifier
                );

                if (wound.PenetratedLayerIndex >= 0)
                {
                    outWoundOutcomes[woundCount++] = wound;
                }
            }
        }

        return woundCount;
    }

    /// <summary>
    /// Recipe 2: Unified continuous Cauchy stress &amp; strain energy density yield evaluation.
    /// sigma_applied = (m * v * sharpness) / (dt * A_contact); U_strain = sigma^2 / (2 * E_target).
    /// Zero switch/case hardness tables, 0-byte steady-state GC allocation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static KineticStrainYieldTensor EvaluateKineticStrainYieldTensor(
        in StrikerGeometry striker,
        in RawMaterialProperties target)
    {
        float dt = CalculateContactDurationSeconds(in striker, in target);
        float areaM2 = MathF.Max(1e-7f, striker.ContactAreaMm2 * 1e-6f);
        float momentumNs = MathF.Max(0.0f, striker.MassKg * striker.VelocityMs);
        float sharpnessScale = MathF.Max(0.15f, striker.SharpnessRatio);

        // Continuous Cauchy impact stress (Pa)
        float sigmaAppliedPa = (momentumNs * sharpnessScale) / (dt * areaM2);

        // Target Young's Modulus (Pa) and fracture shear stress (Pa, converted from kPa)
        float youngsPa = MathF.Max(1e6f, target.TensileYoungsModulusPa);
        float fracturePa = MathF.Max(1e3f, target.ShearFracture * 1000.0f);

        // Elastic strain energy density U = sigma^2 / (2 * E) vs critical fracture toughness G_c = tau_f^2 / (2 * E)
        float invTwoE = 0.5f / youngsPa;
        float uStrain = sigmaAppliedPa * sigmaAppliedPa * invTwoE;
        float gCritical = fracturePa * fracturePa * invTwoE;
        float margin = gCritical > 1e-9f ? uStrain / gCritical : 0.0f;

        return new KineticStrainYieldTensor(
            sigmaAppliedPa,
            uStrain,
            gCritical,
            margin,
            dt,
            areaM2,
            momentumNs,
            (byte)(margin >= 1.0f ? 1 : 0));
    }

    /// <summary>
    /// Evaluates wall-slam voxel fracture when a grappled entity is thrown into a voxel face (7A.R1 / CD-3).
    /// Uses the continuous Cauchy strain-energy yield tensor with zero hardcoded material switches.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static KineticStrainYieldTensor EvaluateGrappleThrowWallImpact(
        float thrownMassKg,
        float impactSpeedMs,
        float bodyContactAreaMm2,
        in RawMaterialProperties wallMaterial)
    {
        var bodyStriker = new StrikerGeometry(
            massKg: MathF.Max(1.0f, thrownMassKg),
            velocityMs: MathF.Max(0.0f, impactSpeedMs),
            contactAreaMm2: MathF.Max(100.0f, bodyContactAreaMm2),
            sharpnessRatio: 0.25f);

        return EvaluateKineticStrainYieldTensor(in bodyStriker, in wallMaterial);
    }
}
