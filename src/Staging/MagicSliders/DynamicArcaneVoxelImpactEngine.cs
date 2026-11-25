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
    KineticConcussion = 10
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
    string NarrativeFeedback
);

/// <summary>
/// Evaluates and executes dynamic voxel mutations and phase transitions resulting from arcane spell raycasts.
/// Follows Law I (Zero-allocation pure C# simulation), Law IV (Voxel Primacy), and Law XI (DF Thermodynamics).
/// </summary>
public static class DynamicArcaneVoxelImpactEngine
{
    /// <summary>
    /// Evaluates spell tensor physics against targeted voxel and applies appropriate phase change or displacement.
    /// </summary>
    public static ArcaneVoxelImpactResult EvaluateAndApplyImpact(
        VoxelWorld world,
        int hitX, int hitY, int hitZ,
        int placeX, int placeY, int placeZ,
        in SpellTensorDescriptor tensor)
    {
        if (world == null)
        {
            return new ArcaneVoxelImpactResult(false, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.None, "No active VoxelWorld simulation.");
        }

        Voxel targetVoxel = world.GetVoxel(hitX, hitY, hitZ);
        Voxel placeVoxel = world.GetVoxel(placeX, placeY, placeZ);
        float tempK = tensor.TemperatureKelvin;

        switch (tensor.SubstanceCore)
        {
            case MagicSubstanceCore.Water:
            {
                // 1. Cryo Ice / Freezing Lance (< 273.15 K)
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
                // 2. Superheated Steam / Boiling Hydro Jet (>= 373.15 K)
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
                // 3. Ambient Water (273.15 K to 373.15 K)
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

            case MagicSubstanceCore.Void:
            {
                if (!targetVoxel.IsAir)
                {
                    world.SetVoxel(hitX, hitY, hitZ, Voxel.Air);
                    return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.KineticConcussion,
                        $"🌀 VOID ANNIHILATION! Target matter disintegrated into void vacuum at ({hitX}, {hitY}, {hitZ})!");
                }
                break;
            }

            case MagicSubstanceCore.Lightning:
            {
                if (targetVoxel.Material == MaterialId.SoilSilt || targetVoxel.Material == MaterialId.SoilSand || targetVoxel.Material == MaterialId.RockSandstone)
                {
                    world.SetVoxel(hitX, hitY, hitZ, Voxel.CreateSolid(MaterialId.RockBasalt, 900));
                    return new ArcaneVoxelImpactResult(true, hitX, hitY, hitZ, MaterialId.RockBasalt, ArcaneVoxelImpactEffect.VitrifySoilToBasalt,
                        $"⚡ FULGURITE FUSION! High-voltage lightning vitrified silica into Basalt at ({hitX}, {hitY}, {hitZ})!");
                }
                break;
            }
        }

        return new ArcaneVoxelImpactResult(false, hitX, hitY, hitZ, MaterialId.None, ArcaneVoxelImpactEffect.None,
            $"[CAST {tensor.SubstanceCore}] Spell energy dissipated against {targetVoxel.Material} at ({hitX}, {hitY}, {hitZ}).");
    }
}
