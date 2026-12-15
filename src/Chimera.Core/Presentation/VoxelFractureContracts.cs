using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Presentation;

/// <summary>
/// Unmanaged snapshot state representing active or recent voxel mining strike and progressive fracture
/// streamed from the 60 Hz simulation worker thread to the Godot presentation layer via <see cref="WorldRenderSnapshot"/>.
/// Adheres strictly to zero-allocation Data-Oriented Design (DoD) and Model-View separation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct VoxelMiningOverlayState(
    int TargetX,
    int TargetY,
    int TargetZ,
    float ExcavationProgress,
    byte ResidualStrain6Bit,
    MaterialId TargetMaterial,
    DfStrikeResultType StrikeResult,
    float AppliedShearStressKpa,
    float AcousticSpeedMs,
    Vector3 HitNormal,
    uint StrikeSequenceNumber,
    bool HasActiveTarget)
{
    public static readonly VoxelMiningOverlayState Inactive = default;

    /// <summary>
    /// Computes the discrete Minecraft-style crack stage [0..9] from continuous <see cref="ExcavationProgress"/> [0.0..1.0].
    /// Returns -1 when no damage is present.
    /// </summary>
    public int DamageStage => VoxelMiningCrackMath.CalculateDamageStage(ExcavationProgress);

    /// <summary>
    /// Computes acoustic strike pitch multiplier based on wave velocity.
    /// </summary>
    public float StrikePitch => VoxelMiningCrackMath.CalculateStrikePitchMultiplier(AcousticSpeedMs);

    /// <summary>
    /// Calculates the number of rock chips / spall fragments for this strike.
    /// </summary>
    public int ParticleChipCount => VoxelMiningCrackMath.CalculateRockChipParticleCount(StrikeResult, ExcavationProgress);
}

/// <summary>
/// Pure C# mathematical formulas bridging Dwarf Fortress material mechanics (<c>c = sqrt(E / rho)</c>,
/// <c>tau = (p * s) / (A * dt)</c>, 6-bit micro-fissure strain) to Minecraft-style 10-stage crack overlays,
/// acoustic strike pitch synthesis, directional spall ejection kinematics, and tactile audio feedback.
/// Zero Godot references; deterministic across all platforms.
/// </summary>
public static class VoxelMiningCrackMath
{
    /// <summary>
    /// Reference longitudinal wave speed in medium-hard crustal rock (e.g., limestone/sandstone ~ 4,000 m/s).
    /// Used to normalize acoustic strike pitch around 1.0x.
    /// </summary>
    public const float ReferenceRockAcousticSpeedMs = 4000.0f;

    /// <summary>
    /// Minimum clamped acoustic speed (soft soils, peat, mud ~ 400 m/s).
    /// </summary>
    public const float MinAcousticSpeedMs = 400.0f;

    /// <summary>
    /// Maximum clamped acoustic speed (dense crystalline rock / adamantine ~ 7,500 m/s).
    /// </summary>
    public const float MaxAcousticSpeedMs = 7500.0f;

    /// <summary>
    /// Maps continuous excavation progress (0.0 to 1.0) to Minecraft's discrete destroy_stage_0..9 integer uniform:
    /// <c>u_damage_stage = clamp(int(progress * 10.0), 0, 9)</c>.
    /// Returns -1 if progress is less than or equal to 0.0f.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int CalculateDamageStage(float excavationProgress)
    {
        if (excavationProgress <= 0.0f)
        {
            return -1;
        }

        return Math.Clamp((int)(excavationProgress * 10.0f), 0, 9);
    }

    /// <summary>
    /// Calculates the longitudinal acoustic wave speed <c>c = sqrt(E / rho)</c> in meters per second (m/s)
    /// from Dwarf Fortress raw material properties.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateAcousticSpeedMs(in RawMaterialProperties props)
    {
        float rho = MathF.Max(100.0f, props.SolidDensity);
        float ePa = props.TensileYoungsModulusPa;
        if (ePa <= 1e-4f)
        {
            // Fallback from compressive yield (kPa -> Pa with typical rock stiffness ratio)
            ePa = MathF.Max(1e6f, props.CompressiveYield * 1e5f);
        }

        float c = MathF.Sqrt(ePa / rho);
        return Math.Clamp(c, MinAcousticSpeedMs, MaxAcousticSpeedMs);
    }

    /// <summary>
    /// Calculates the longitudinal acoustic wave speed <c>c = sqrt(E / rho)</c> in m/s for a given <see cref="MaterialId"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateAcousticSpeedMs(MaterialId materialId)
    {
        if (materialId == MaterialId.None)
        {
            return ReferenceRockAcousticSpeedMs;
        }

        var props = MaterialRegistry.GetProperties(materialId);
        return CalculateAcousticSpeedMs(in props);
    }

    /// <summary>
    /// Calculates acoustic specific impedance <c>Z = rho * c</c> in Rayls (kg / (m^2 * s)).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateAcousticImpedance(float acousticSpeedMs, float densityKgM3)
    {
        float rho = MathF.Max(100.0f, densityKgM3);
        return rho * acousticSpeedMs;
    }

    /// <summary>
    /// Maps material acoustic wave speed <c>c = sqrt(E / rho)</c> to a continuous audio pitch multiplier [0.55 .. 1.85].
    /// Soft soils (low E/rho) produce low, dull thuds (~0.60x); dense rocks and ores (high E/rho) produce
    /// high, crystalline metallic rings (~1.25x - 1.80x).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateStrikePitchMultiplier(float acousticSpeedMs)
    {
        float clampedSpeed = Math.Clamp(acousticSpeedMs, MinAcousticSpeedMs, MaxAcousticSpeedMs);
        // Square-root perceptual frequency scaling around ReferenceRockAcousticSpeedMs (4000 m/s -> 1.0x)
        float ratio = MathF.Sqrt(clampedSpeed / ReferenceRockAcousticSpeedMs);
        return Math.Clamp(ratio, 0.55f, 1.85f);
    }

    /// <summary>
    /// Calculates the fundamental strike resonance frequency in Hz for procedural audio synthesis:
    /// <c>f0 = 280 Hz * PitchMultiplier</c> (boosted by 1.35x on deflected elastic pings).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateStrikeFundamentalHz(float acousticSpeedMs, DfStrikeResultType strikeType)
    {
        float baseHz = 280.0f * CalculateStrikePitchMultiplier(acousticSpeedMs);
        if (strikeType == DfStrikeResultType.Deflected)
        {
            // Elastic tool bounce produces a higher-pitched metallic ring
            return baseHz * 1.35f;
        }
        if (strikeType == DfStrikeResultType.Shattered)
        {
            // Catastrophic block fracture shifts energy into lower broadband rubble collapse
            return baseHz * 0.82f;
        }
        return baseHz;
    }

    /// <summary>
    /// Computes the resonant quality factor (Q) of the material.
    /// Dense crystalline rocks and metals have high Q (~12 - 25, long ringdown);
    /// loose granular soils have low Q (~2 - 4, heavy acoustic damping).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float GetMaterialAcousticQFactor(MaterialId materialId)
    {
        return materialId switch
        {
            MaterialId.MetalAdamantine => 28.0f,
            MaterialId.MetalSteel => 22.0f,
            MaterialId.MetalBronze or MaterialId.MetalIron or MaterialId.MetalCopper => 18.0f,
            MaterialId.RockBasalt or MaterialId.RockObsidian => 15.0f,
            MaterialId.RockGranite => 12.0f,
            MaterialId.RockLimestone => 9.0f,
            MaterialId.SoilClay => 4.5f,
            MaterialId.SoilLoam or MaterialId.SoilSand => 2.5f,
            _ => 8.0f
        };
    }

    /// <summary>
    /// Calculates the number of rock-chip debris particles to emit on a strike based on outcome type and progress.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int CalculateRockChipParticleCount(DfStrikeResultType strikeType, float excavationProgress)
    {
        return strikeType switch
        {
            DfStrikeResultType.Deflected => 5,
            DfStrikeResultType.PlasticDeformation => 12 + (int)(Math.Clamp(excavationProgress, 0.0f, 1.0f) * 16.0f),
            DfStrikeResultType.Shattered => 48,
            _ => 0
        };
    }

    /// <summary>
    /// Computes directional rock spall ejection velocity in world space.
    /// Ejection directs outward along the surface normal <paramref name="hitNormal"/>
    /// with tangent random scattering based on <paramref name="spreadAngleRad"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 CalculateSpallEjectionVelocity(
        Vector3 hitNormal,
        Vector3 tangentScatter,
        float baseSpeed = 4.0f,
        float normalBias = 0.75f)
    {
        Vector3 n = Vector3.Normalize(hitNormal);
        if (n == Vector3.Zero)
        {
            n = Vector3.UnitY;
        }

        Vector3 dir = Vector3.Normalize(n * normalBias + tangentScatter * (1.0f - normalBias));
        return dir * baseSpeed;
    }

    /// <summary>
    /// Maps a <see cref="MaterialId"/> to its authoritative Dwarf Fortress physical yield tensor
    /// directly via <see cref="MaterialRegistry.TryGetProperties"/> (zero hardcoded material switch).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static DfMaterialTensor GetMaterialTensor(MaterialId materialId)
    {
        if (MaterialRegistry.TryGetProperties(materialId, out var props))
        {
            return props.ToDfMaterialTensor();
        }
        return MaterialRegistry.GetProperties(MaterialId.RockGranite).ToDfMaterialTensor();
    }

    /// <summary>
    /// Evaluates incremental progressive block excavation damage [0.0..1.0] for a 1-meter voxel.
    /// Bridges micro-tip contact mechanics with macro-voxel volumetric excavation resistance:
    /// - Evaluates tip contact shear stress (<c>tau = F / A_tip</c>) against material yield.
    /// - If deflected (bare hands or blunt tool on hard rock), returns 0 progress and <see cref="DfStrikeResultType.Deflected"/>.
    /// - If shear exceeds yield, chipping work accumulates toward block destruction using volumetric fracture
    ///   energy derived directly from <see cref="MaterialRegistry"/> mechanical fracture tensors.
    /// </summary>
    public static float CalculateIncrementalExcavationDamage(
        in StrikerGeometry striker,
        in DfMaterialTensor targetMaterial,
        MaterialId targetMaterialId,
        out DfStrikeResultType strikeType,
        out float appliedShearKpa)
    {
        float dt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in striker, in targetMaterial);
        appliedShearKpa = UniversalKineticStrikerEngine.CalculateShearStressKpa(in striker, dt);

        // 1. Deflection check: tip pressure must exceed shear yield to initiate micro-cracking
        if (appliedShearKpa < targetMaterial.ShearYield)
        {
            strikeType = DfStrikeResultType.Deflected;
            return 0.0f;
        }

        // 2. Volumetric fracture capacity in Joules (scaled to 1 cubic meter voxel) derived directly
        // from MaterialRegistry shear & impact fracture tensors (zero hardcoded material switch).
        float shearFractureKpa = targetMaterial.ShearFracture;
        float impactFractureKpa = targetMaterial.ImpactFracture;
        if (MaterialRegistry.TryGetProperties(targetMaterialId, out var registryProps))
        {
            shearFractureKpa = registryProps.ShearFracture;
            impactFractureKpa = registryProps.ImpactFracture;
        }

        float blockExcavationJoules = MathF.Max(
            180.0f,
            240.0f + shearFractureKpa * 0.19f + impactFractureKpa * 0.0016f);

        // Striker effective chipping energy: sharper tips concentrate fracture energy more efficiently
        float effectiveChippingWork = striker.KineticEnergyJoules * MathF.Sqrt(Math.Clamp(striker.SharpnessRatio, 0.1f, 4.0f));

        strikeType = DfStrikeResultType.PlasticDeformation;
        float progressDelta = Math.Clamp(effectiveChippingWork / blockExcavationJoules, 0.02f, 0.50f);
        return progressDelta;
    }
}

/// <summary>
/// Authoritative contract anchor for Voxel Fracture & Progressive Damage module.
/// </summary>
public static class VoxelFractureContracts
{
    public const string ModuleVersion = "1.0.0-Live";

    /// <summary>
    /// Evaluates a kinetic mining strike against a target voxel material and builds an unmanaged
    /// <see cref="VoxelMiningOverlayState"/> snapshot for presentation and acoustic synthesis.
    /// Zero steady-state heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static VoxelMiningOverlayState EvaluateStrikeOverlay(
        int targetX,
        int targetY,
        int targetZ,
        in StrikerGeometry striker,
        MaterialId targetMaterial,
        float priorProgress01,
        Vector3 hitNormal,
        uint strikeSequenceNumber,
        out float progressDelta01)
    {
        var tensor = VoxelMiningCrackMath.GetMaterialTensor(targetMaterial);
        progressDelta01 = VoxelMiningCrackMath.CalculateIncrementalExcavationDamage(
            in striker,
            in tensor,
            targetMaterial,
            out var strikeResult,
            out float appliedShearKpa);

        float nextProgress = Math.Clamp(priorProgress01 + progressDelta01, 0.0f, 1.0f);
        if (strikeResult != DfStrikeResultType.Deflected && nextProgress >= 1.0f)
        {
            strikeResult = DfStrikeResultType.Shattered;
        }

        byte residualStrain6Bit = (byte)Math.Clamp((int)(nextProgress * 63.0f), 0, 63);
        float acousticSpeedMs = VoxelMiningCrackMath.CalculateAcousticSpeedMs(targetMaterial);

        return new VoxelMiningOverlayState(
            TargetX: targetX,
            TargetY: targetY,
            TargetZ: targetZ,
            ExcavationProgress: nextProgress,
            ResidualStrain6Bit: residualStrain6Bit,
            TargetMaterial: targetMaterial,
            StrikeResult: strikeResult,
            AppliedShearStressKpa: appliedShearKpa,
            AcousticSpeedMs: acousticSpeedMs,
            HitNormal: hitNormal,
            StrikeSequenceNumber: strikeSequenceNumber,
            HasActiveTarget: true);
    }
}
