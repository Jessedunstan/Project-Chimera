using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.MagicSliders;

/// <summary>
/// Specific physical and phase transmutation effects resulting from arcane voxel impacts.
/// Fully coupled to Dwarf Fortress voxel thermodynamics and material registries.
/// </summary>
public enum ArcaneVoxelImpactEffect : byte
{
    None = 0,
    FreezeWaterToIce = 1,
    QuenchMagmaToObsidian = 2,
    GlazeFrost = 3,
    MeltIceToWater = 4,
    ScourSoil = 5,
    VaporizeWater = 6,
    VitrifySoilToBasalt = 7,
    ManifestStoneBarrier = 8,
    ConjureWater = 9,
    KineticConcussion = 10,
    RadialShockwaveExcavation = 11,
    CelestialMeteorCrater = 12,
    VoidSingularityImplosion = 13,
    PlasmaThermalMeltdown = 14
}

/// <summary>
/// Unmanaged result struct returned from arcane spell voxel impacts.
/// Zero-allocation, DOD-compliant, and fully deterministic across 60Hz microticks.
/// </summary>
public readonly record struct ArcaneVoxelImpactResult(
    bool DidMutateVoxel,
    int TargetX,
    int TargetY,
    int TargetZ,
    MaterialId NewMaterial,
    ArcaneVoxelImpactEffect Effect,
    string NarrativeFeedback,
    int VoxelsMutatedCount = 1
)
{
    public ArcaneVoxelImpactResult(
        bool didMutateVoxel,
        int targetX,
        int targetY,
        int targetZ,
        MaterialId newMaterial,
        ArcaneVoxelImpactEffect effect,
        string narrativeFeedback)
        : this(didMutateVoxel, targetX, targetY, targetZ, newMaterial, effect, narrativeFeedback, didMutateVoxel ? 1 : 0)
    {
    }
}

/// <summary>
/// Evaluates and executes dynamic voxel mutations, geometry destruction, and phase transitions resulting from arcane spell raycasts.
/// Follows Law I (Zero-allocation pure C# simulation), Law IV (Voxel Primacy), and Law XI (DF Thermodynamics).
/// </summary>
public static class DynamicArcaneVoxelImpactEngine
{
    /// <summary>
    /// Computes material compressive/shear yield threshold in kPa, modulated by spell brittleness factor.
    /// </summary>
    public static float GetMaterialYieldStrengthKpa(MaterialId mat, float brittlenessMod)
    {
        float mod = Math.Clamp(brittlenessMod, 0.01f, 5.0f);
        return mat switch
        {
            MaterialId.SoilSilt => 80.0f,
            MaterialId.SoilSand => 120.0f,
            MaterialId.SoilLoam => 150.0f,
            MaterialId.SolidIce => 600.0f * mod,
            MaterialId.RockSandstone => 2200.0f * mod,
            MaterialId.RockLimestone => 3400.0f * mod,
            MaterialId.RockGranite => 4800.0f * mod,
            MaterialId.RockBasalt => 5500.0f * mod,
            MaterialId.RockObsidian => 7000.0f * mod,
            MaterialId.LiquidWater => 10.0f,
            MaterialId.LiquidMagma => 20.0f,
            _ => 1000.0f * mod
        };
    }

    /// <summary>
    /// Evaluates concussive blast overpressure in a spherical volume around (centerX, centerY, centerZ).
    /// Voxels with yield strength below the local shockwave overpressure are pulverized into air.
    /// </summary>
    public static int ApplyRadialShockwaveDestruction(
        VoxelWorld world,
        int centerX, int centerY, int centerZ,
        float blastRadiusM,
        float peakOverpressureKpa,
        float brittlenessMod,
        MagicSubstanceCore substance)
    {
        if (world == null || blastRadiusM <= 0.1f) return 0;

        int r = (int)MathF.Ceiling(blastRadiusM);
        float radiusSq = blastRadiusM * blastRadiusM;
        int destroyedCount = 0;

        for (int dz = -r; dz <= r; dz++)
        {
            int wz = centerZ + dz;
            for (int dy = -r; dy <= r; dy++)
            {
                int wy = centerY + dy;
                if (wy <= 1) continue; // Bedrock is indestructible foundation

                for (int dx = -r; dx <= r; dx++)
                {
                    int wx = centerX + dx;
                    float distSq = dx * dx + dy * dy + dz * dz;
                    if (distSq > radiusSq) continue;

                    Voxel voxel = world.GetVoxel(wx, wy, wz);
                    if (voxel.IsAir) continue;

                    float dist = MathF.Sqrt(distSq);
                    // Distance attenuation of blast overpressure: P(r) = P_0 * (1 - r/R)
                    float attenuation = MathF.Max(0.0f, 1.0f - (dist / blastRadiusM));
                    float localOverpressure = peakOverpressureKpa * attenuation;

                    float materialYieldKpa = GetMaterialYieldStrengthKpa(voxel.Material, brittlenessMod);

                    if (localOverpressure >= materialYieldKpa)
                    {
                        // Shatter geometry into Air
                        world.SetVoxel(wx, wy, wz, Voxel.Air);
                        destroyedCount++;
                    }
                    else if (dist >= blastRadiusM * 0.70f && (substance == MagicSubstanceCore.Magma || substance == MagicSubstanceCore.Plasma))
                    {
                        // Thermal rim vitrification: soil becomes igneous basalt
                        if (voxel.Material == MaterialId.SoilSilt || voxel.Material == MaterialId.SoilLoam || voxel.Material == MaterialId.SoilSand)
                        {
                            world.SetVoxel(wx, wy, wz, Voxel.CreateSolid(MaterialId.RockBasalt, 850));
                            destroyedCount++;
                        }
                    }
                }
            }
        }

        return destroyedCount;
    }

    /// <summary>
    /// Simulates a celestial meteor shower / orbital bombardment cascading down onto the target area.
    /// Deterministically calculates bolide descent trajectories and excavates multiple overlapping craters.
    /// </summary>
    public static int ApplyCelestialMeteorCascade(
        VoxelWorld world,
        int targetX, int targetY, int targetZ,
        in SpellTensorDescriptor tensor)
    {
        if (world == null) return 0;

        int totalMutated = 0;
        int cascadeCount = Math.Clamp((int)tensor.CascadeCount, 1, 16);
        float footprintRadius = Math.Clamp(tensor.AreaOfEffectRadiusM, 2.0f, 24.0f);
        float craterRadius = Math.Clamp(footprintRadius * 0.35f, 1.5f, 5.0f);

        for (int i = 0; i < cascadeCount; i++)
        {
            // Golden angle phyllotaxis spiral distribution across the AoE footprint
            float phi = i * 2.39996323f;
            float rNorm = MathF.Sqrt((i + 0.5f) / cascadeCount);
            float radiusOffset = rNorm * footprintRadius * 0.85f;

            int meteorX = targetX + (int)MathF.Round(radiusOffset * MathF.Cos(phi));
            int meteorZ = targetZ + (int)MathF.Round(radiusOffset * MathF.Sin(phi));

            // Trace downward from sky (targetY + 20) to find terrain surface impact
            int impactY = targetY;
            for (int scanY = targetY + 16; scanY >= Math.Max(2, targetY - 12); scanY--)
            {
                Voxel v = world.GetVoxel(meteorX, scanY, meteorZ);
                if (v.IsSolid || v.IsFluid)
                {
                    impactY = scanY;
                    break;
                }
            }

            // Excavate meteor crater
            int excavated = ApplyRadialShockwaveDestruction(
                world,
                meteorX, impactY, meteorZ,
                craterRadius,
                tensor.DestructiveYieldOverpressureKpa,
                tensor.BrittlenessModifier,
                tensor.SubstanceCore);

            totalMutated += excavated;

            // Form molten impact core at bottom of crater
            int floorY = Math.Max(2, impactY - (int)MathF.Ceiling(craterRadius * 0.5f));
            if (world.GetVoxel(meteorX, floorY, meteorZ).IsSolid)
            {
                if (tensor.TemperatureKelvin >= 1400.0f)
                {
                    world.SetVoxel(meteorX, floorY, meteorZ, Voxel.CreateFluid(MaterialId.LiquidMagma, (ushort)tensor.TemperatureKelvin, 7));
                    totalMutated++;
                }
                else
                {
                    world.SetVoxel(meteorX, floorY, meteorZ, Voxel.CreateSolid(MaterialId.RockObsidian, 600));
                    totalMutated++;
                }
            }
        }

        return totalMutated;
    }

    /// <summary>
    /// Simulates a gravitational void singularity implosion.
    /// Pulls all matter within the singularity event horizon inward and disintegrates geometry into the void vacuum.
    /// </summary>
    public static int ApplyVoidSingularityImplosion(
        VoxelWorld world,
        int targetX, int targetY, int targetZ,
        float singularityRadiusM)
    {
        if (world == null || singularityRadiusM <= 0.1f) return 0;

        int r = (int)MathF.Ceiling(singularityRadiusM);
        float radiusSq = singularityRadiusM * singularityRadiusM;
        int annihilatedCount = 0;

        for (int dz = -r; dz <= r; dz++)
        {
            int wz = targetZ + dz;
            for (int dy = -r; dy <= r; dy++)
            {
                int wy = targetY + dy;
                if (wy <= 1) continue;

                for (int dx = -r; dx <= r; dx++)
                {
                    int wx = targetX + dx;
                    if (dx * dx + dy * dy + dz * dz > radiusSq) continue;

                    Voxel voxel = world.GetVoxel(wx, wy, wz);
                    if (!voxel.IsAir)
                    {
                        world.SetVoxel(wx, wy, wz, Voxel.Air);
                        annihilatedCount++;
                    }
                }
            }
        }

        return annihilatedCount;
    }

    /// <summary>
    /// Evaluates spell tensor physics against targeted voxel and applies appropriate geometry destruction or phase transmutation.
    /// </summary>
    public static ArcaneVoxelImpactResult EvaluateAndApplyImpact(
        VoxelWorld world,
        int hitX, int hitY, int hitZ,
        int placeX, int placeY, int placeZ,
        in SpellTensorDescriptor tensor)
    {
        if (world == null)
        {
            return new ArcaneVoxelImpactResult(false, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.None, "No active VoxelWorld simulation.", 0);
        }

        // 1. Celestial Cascade (Meteor Shower from above)
        if (tensor.VectorShape == MagicVectorShape.CelestialCascade)
        {
            int meteorsExcavated = ApplyCelestialMeteorCascade(world, hitX, hitY, hitZ, in tensor);
            if (meteorsExcavated > 0)
            {
                return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.RockObsidian, ArcaneVoxelImpactEffect.CelestialMeteorCrater,
                    $"☄️ CELESTIAL METEOR SHOWER! {tensor.CascadeCount} incandescent bolides bombarded ({hitX}, {hitY}, {hitZ}), carving craters across {meteorsExcavated} voxels! [Yield Destruction]", meteorsExcavated);
            }
        }

        // 2. Radial Shockwave (360-degree concussive ground blast)
        if (tensor.VectorShape == MagicVectorShape.RadialShockwave)
        {
            int shockwaveDestroyed = ApplyRadialShockwaveDestruction(
                world, hitX, hitY, hitZ,
                tensor.AreaOfEffectRadiusM,
                tensor.DestructiveYieldOverpressureKpa,
                tensor.BrittlenessModifier,
                tensor.SubstanceCore);

            if (shockwaveDestroyed > 0)
            {
                return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.RadialShockwaveExcavation,
                    $"💥 RADIAL SHOCKWAVE DETONATION! Concussive overpressure ({tensor.DestructiveYieldOverpressureKpa:F0} kPa) pulverized {shockwaveDestroyed} voxels in a {tensor.AreaOfEffectRadiusM:F1}m radius!", shockwaveDestroyed);
            }
        }

        // 3. Void Singularity (Gravitational vortex implosion)
        if (tensor.VectorShape == MagicVectorShape.VortexSingularity || tensor.SubstanceCore == MagicSubstanceCore.Void)
        {
            if (tensor.DestructiveYieldOverpressureKpa >= 5000.0f || tensor.GravityTensorFactor < -0.5f)
            {
                int voidAnnihilated = ApplyVoidSingularityImplosion(world, hitX, hitY, hitZ, tensor.AreaOfEffectRadiusM);
                if (voidAnnihilated > 0)
                {
                    return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.VoidSingularityImplosion,
                        $"🌀 VOID SINGULARITY EVENT HORIZON! Gravitational implosion consumed and disintegrated {voidAnnihilated} voxels into the void!", voidAnnihilated);
                }
            }
        }

        // 4. Kinetic Blast Overpressure on Beams & Projectiles (High-explosive impact)
        if (tensor.DestructiveYieldOverpressureKpa >= 4800.0f && tensor.AreaOfEffectRadiusM >= 1.5f)
        {
            int blastExcavated = ApplyRadialShockwaveDestruction(
                world, hitX, hitY, hitZ,
                tensor.AreaOfEffectRadiusM,
                tensor.DestructiveYieldOverpressureKpa,
                tensor.BrittlenessModifier,
                tensor.SubstanceCore);

            if (blastExcavated > 0)
            {
                return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.RadialShockwaveExcavation,
                    $"💥 HIGH-EXPLOSIVE IMPACT! Kinetic overpressure blasted a crater of {blastExcavated} voxels at ({hitX}, {hitY}, {hitZ})!", blastExcavated);
            }
        }

        // 5. Elemental Substrate Transmutations (Thermodynamic & Material phase changes)
        Voxel targetVoxel = world.GetVoxel(hitX, hitY, hitZ);
        Voxel placeVoxel = world.GetVoxel(placeX, placeY, placeZ);
        float tempK = tensor.TemperatureKelvin;

        switch (tensor.SubstanceCore)
        {
            case MagicSubstanceCore.Water:
            {
                // Cryo Ice / Freezing Lance (< 273.15 K)
                if (tempK < 273.15f)
                {
                    if (targetVoxel.Material == MaterialId.LiquidWater)
                    {
                        world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateSolid(MaterialId.SolidIce, (ushort)tempK));
                        return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.SolidIce, ArcaneVoxelImpactEffect.FreezeWaterToIce,
                            $"❄️ CRYO FREEZE! Liquid water flash-frozen solid into Glacial Ice at ({hitX}, {hitY}, {hitZ})! [DF Thermodynamics]");
                    }
                    if (targetVoxel.Material == MaterialId.LiquidMagma)
                    {
                        world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateSolid(MaterialId.RockObsidian, 310));
                        return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.RockObsidian, ArcaneVoxelImpactEffect.QuenchMagmaToObsidian,
                            $"🌋 RAPID THERMAL QUENCH! Liquid Magma quenched into Volcanic Obsidian at ({hitX}, {hitY}, {hitZ})! [DF Magma/Water Law]");
                    }
                    if (placeVoxel.Material == MaterialId.LiquidWater)
                    {
                        world.SetVoxel(placeX, placeY, placeZ, Voxel.CreateSolid(MaterialId.SolidIce, (ushort)tempK));
                        return new ArcaneVoxelImpactResult(true, placeX, placeY, placeZ, MaterialId.SolidIce, ArcaneVoxelImpactEffect.FreezeWaterToIce,
                            $"❄️ CRYO FREEZE! Adjacent water frozen solid into Glacial Ice at ({placeX}, {placeY}, {placeZ})!");
                    }
                    if (placeVoxel.IsAir)
                    {
                        world.SetVoxel(placeX, placeY, placeZ, Voxel.CreateSolid(MaterialId.SolidIce, (ushort)tempK));
                        return new ArcaneVoxelImpactResult(true, placeX, placeY, placeZ, MaterialId.SolidIce, ArcaneVoxelImpactEffect.GlazeFrost,
                            $"❄️ CRYO GLAZE! Ice shelf condensed on stone at ({placeX}, {placeY}, {placeZ})!");
                    }
                }
                // Superheated Steam / Boiling Hydro Jet (>= 373.15 K)
                else if (tempK >= 373.15f)
                {
                    if (targetVoxel.Material == MaterialId.SolidIce)
                    {
                        world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateFluid(MaterialId.LiquidWater, (ushort)tempK, 7));
                        return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.LiquidWater, ArcaneVoxelImpactEffect.MeltIceToWater,
                            $"♨️ THERMAL MELT! Solid Glacial Ice flash-melted into boiling water at ({hitX}, {hitY}, {hitZ})!");
                    }
                    if (targetVoxel.Material == MaterialId.SoilSilt || targetVoxel.Material == MaterialId.SoilLoam || targetVoxel.Material == MaterialId.SoilSand)
                    {
                        world.SetVoxel(hitX, hitY, hitZ, Voxel.Air);
                        return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.ScourSoil,
                            $"🌊 HYDRO SCOUR! Pressurized scalding jet scoured loose soil at ({hitX}, {hitY}, {hitZ})!");
                    }
                    if (placeVoxel.IsAir)
                    {
                        world.SetVoxel(placeX, placeY, placeZ, Voxel.CreateFluid(MaterialId.LiquidWater, (ushort)tempK, 7));
                        return new ArcaneVoxelImpactResult(true, placeX, placeY, placeZ, MaterialId.LiquidWater, ArcaneVoxelImpactEffect.ConjureWater,
                            $"♨️ STEAM JET! Boiling hydro jet discharged 1000L water at ({placeX}, {placeY}, {placeZ})!");
                    }
                }
                // Ambient Water (273.15 K to 373.15 K)
                else
                {
                    if (targetVoxel.Material == MaterialId.LiquidMagma)
                    {
                        world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateSolid(MaterialId.RockObsidian, 320));
                        return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.RockObsidian, ArcaneVoxelImpactEffect.QuenchMagmaToObsidian,
                            $"🌋 HYDRO QUENCH! Pressurized water quenched boiling magma into Obsidian at ({hitX}, {hitY}, {hitZ})!");
                    }
                    if (placeVoxel.IsAir)
                    {
                        world.SetVoxel(placeX, placeY, placeZ, Voxel.CreateFluid(MaterialId.LiquidWater, (ushort)tempK, 7));
                        return new ArcaneVoxelImpactResult(true, placeX, placeY, placeZ, MaterialId.LiquidWater, ArcaneVoxelImpactEffect.ConjureWater,
                            $"💧 AQUA MANIFESTATION! 1000L pressurized water materialized at ({placeX}, {placeY}, {placeZ})!");
                    }
                }
                break;
            }

            case MagicSubstanceCore.Magma:
            {
                if (targetVoxel.Material == MaterialId.SolidIce)
                {
                    world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateFluid(MaterialId.LiquidWater, 350, 7));
                    return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.LiquidWater, ArcaneVoxelImpactEffect.MeltIceToWater,
                        $"🔥 PYRO MELT! Volcanic heat flash-melted ice into boiling water at ({hitX}, {hitY}, {hitZ})!");
                }
                if (targetVoxel.Material == MaterialId.LiquidWater)
                {
                    world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateSolid(MaterialId.RockBasalt, 380));
                    return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.RockBasalt, ArcaneVoxelImpactEffect.VitrifySoilToBasalt,
                        $"🌋 PYRO CLASTIC QUENCH! Magma stream flash-hardened with water into Basalt at ({hitX}, {hitY}, {hitZ})!");
                }
                if (targetVoxel.Material == MaterialId.SoilSilt || targetVoxel.Material == MaterialId.SoilLoam || targetVoxel.Material == MaterialId.RockSandstone)
                {
                    world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateSolid(MaterialId.RockBasalt, 850));
                    return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.RockBasalt, ArcaneVoxelImpactEffect.VitrifySoilToBasalt,
                        $"🔥 VITRIFACTION! Molten heat vitrified mineral earth into igneous Basalt at ({hitX}, {hitY}, {hitZ})!");
                }
                if (placeVoxel.IsAir)
                {
                    world.SetVoxel(placeX, placeY, placeZ, Voxel.CreateFluid(MaterialId.LiquidMagma, (ushort)Math.Max(1200f, tempK), 7));
                    return new ArcaneVoxelImpactResult(true, placeX, placeY, placeZ, MaterialId.LiquidMagma, ArcaneVoxelImpactEffect.None,
                        $"🌋 PYRO MANIFESTATION! 1000L incandescent magma materialized at ({placeX}, {placeY}, {placeZ})!");
                }
                break;
            }

            case MagicSubstanceCore.Granite:
            {
                if (placeVoxel.IsAir)
                {
                    world.SetVoxel(placeX, placeY, placeZ, Voxel.CreateSolid(MaterialId.RockGranite, (ushort)tempK));
                    return new ArcaneVoxelImpactResult(true, placeX, placeY, placeZ, MaterialId.RockGranite, ArcaneVoxelImpactEffect.ManifestStoneBarrier,
                        $"🗿 TERRA MANIFESTATION! Solid Granite barrier manifested at ({placeX}, {placeY}, {placeZ})!");
                }
                break;
            }

            case MagicSubstanceCore.Steam:
            {
                if (targetVoxel.Material == MaterialId.SolidIce)
                {
                    world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateFluid(MaterialId.LiquidWater, 340, 7));
                    return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.LiquidWater, ArcaneVoxelImpactEffect.MeltIceToWater,
                        $"♨️ STEAM DISSOLUTION! Pressurized thermal steam melted ice at ({hitX}, {hitY}, {hitZ})!");
                }
                if (targetVoxel.Material == MaterialId.SoilSilt || targetVoxel.Material == MaterialId.SoilSand)
                {
                    world.SetVoxel(hitX, hitY, hitZ, Voxel.Air);
                    return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.ScourSoil,
                        $"🌊 STEAM JET SCOUR! High-velocity steam vapor scoured loose silt at ({hitX}, {hitY}, {hitZ})!");
                }
                break;
            }

            case MagicSubstanceCore.Lightning:
            case MagicSubstanceCore.Plasma:
            {
                if (targetVoxel.Material == MaterialId.SoilSilt || targetVoxel.Material == MaterialId.SoilSand || targetVoxel.Material == MaterialId.RockSandstone)
                {
                    world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateSolid(MaterialId.RockBasalt, 900));
                    return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.RockBasalt, ArcaneVoxelImpactEffect.VitrifySoilToBasalt,
                        $"⚡ FULGURITE FUSION! High-energy plasma arc vitrified silica into Basalt at ({hitX}, {hitY}, {hitZ})!");
                }
                break;
            }

            case MagicSubstanceCore.Force:
            {
                if (!targetVoxel.IsAir)
                {
                    world.SetVoxel(hitX, hitY, hitZ, Voxel.Air);
                    return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.KineticConcussion,
                        $"💥 KINETIC CONCUSSION! Focused acoustic impact fractured matter at ({hitX}, {hitY}, {hitZ})!");
                }
                break;
            }
        }

        return new ArcaneVoxelImpactResult(false, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.None,
            $"[CAST {tensor.SubstanceCore}] Spell energy dissipated against {targetVoxel.Material} at ({hitX}, {hitY}, {hitZ}).", 0);
    }
}
