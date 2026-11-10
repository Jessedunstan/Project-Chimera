using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.DwarfFortress.Thermal;

/// <summary>
/// Unmanaged result of a thermodynamic phase transition evaluation.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PhaseTransitionResult
{
    public MaterialId TargetMaterial;
    public ushort NewPhaseFlags;
    public bool TransitionOccurred;
    public byte PhaseTransitionType; // 0 = None, 1 = Freezing, 2 = Melting, 3 = Boiling, 4 = Quenching
    public float LatentHeatJoules;
}

/// <summary>
/// Deterministic physical phase transition rules based on Dwarf Fortress thermodynamic properties
/// and geological physics. Governs melting, boiling, flash-steam, and obsidian quenching.
/// </summary>
public static class PhaseChangeRule
{
    // Temperature Thresholds (Kelvin)
    public const float WaterFreezingPointK = 273.15f;      // 0 °C
    public const float WaterBoilingPointK = 373.15f;       // 100 °C
    public const float MagmaQuenchThresholdK = 950.0f;     // Subcooling point for magma -> obsidian
    public const float MagmaFlashSteamThresholdK = 1100.0f; // Magma contact temperature that triggers flash steam
    public const float BasaltMeltingPointK = 1473.15f;     // 1,200 °C
    public const float GraniteMeltingPointK = 1488.15f;    // ~1,215 °C
    public const float ObsidianMeltingPointK = 1420.0f;    // ~1,147 °C

    // Steam Expansion Ratio
    public const float WaterToSteamVolumeExpansion = 1600.0f; // 1 liter water expands to 1,600 liters steam

    /// <summary>
    /// Evaluates whether a voxel thermal state undergoes a phase transition at its current temperature.
    /// Pure function, zero allocations.
    /// </summary>
    public static bool EvaluatePhaseChange(in VoxelThermalState current, out PhaseTransitionResult result)
    {
        result = default;

        switch (current.Material)
        {
            case MaterialId.LiquidWater:
                // Water freezes to Ice
                if (current.TemperatureKelvin <= WaterFreezingPointK)
                {
                    result.TargetMaterial = MaterialId.SolidIce;
                    result.NewPhaseFlags = VoxelThermalState.PhaseSolid;
                    result.TransitionOccurred = true;
                    result.PhaseTransitionType = 1;
                    result.LatentHeatJoules = 334_000.0f; // Latent heat of fusion J/kg
                    return true;
                }
                // Water boils to Steam
                if (current.TemperatureKelvin >= WaterBoilingPointK)
                {
                    result.TargetMaterial = MaterialId.None; // Air/Steam void
                    result.NewPhaseFlags = VoxelThermalState.PhaseGas | VoxelThermalState.PhaseSuperheated;
                    result.TransitionOccurred = true;
                    result.PhaseTransitionType = 3;
                    result.LatentHeatJoules = 2_260_000.0f; // Latent heat of vaporization J/kg
                    return true;
                }
                break;

            case MaterialId.SolidIce:
                // Ice melts to Water
                if (current.TemperatureKelvin > WaterFreezingPointK)
                {
                    result.TargetMaterial = MaterialId.LiquidWater;
                    result.NewPhaseFlags = VoxelThermalState.PhaseLiquid | VoxelThermalState.PhaseActiveConvection;
                    result.TransitionOccurred = true;
                    result.PhaseTransitionType = 2;
                    result.LatentHeatJoules = -334_000.0f;
                    return true;
                }
                break;

            case MaterialId.LiquidMagma:
                // Magma cools and quenches to Obsidian
                if (current.TemperatureKelvin <= MagmaQuenchThresholdK)
                {
                    result.TargetMaterial = MaterialId.RockObsidian;
                    result.NewPhaseFlags = VoxelThermalState.PhaseSolid | VoxelThermalState.PhaseQuenched;
                    result.TransitionOccurred = true;
                    result.PhaseTransitionType = 4;
                    result.LatentHeatJoules = 400_000.0f;
                    return true;
                }
                break;

            case MaterialId.RockBasalt:
                // Basalt melts into Magma
                if (current.TemperatureKelvin >= BasaltMeltingPointK)
                {
                    result.TargetMaterial = MaterialId.LiquidMagma;
                    result.NewPhaseFlags = VoxelThermalState.PhaseLiquid | VoxelThermalState.PhaseActiveConvection | VoxelThermalState.PhaseSuperheated;
                    result.TransitionOccurred = true;
                    result.PhaseTransitionType = 2;
                    result.LatentHeatJoules = -420_000.0f;
                    return true;
                }
                break;

            case MaterialId.RockGranite:
                // Granite melts into Magma
                if (current.TemperatureKelvin >= GraniteMeltingPointK)
                {
                    result.TargetMaterial = MaterialId.LiquidMagma;
                    result.NewPhaseFlags = VoxelThermalState.PhaseLiquid | VoxelThermalState.PhaseActiveConvection | VoxelThermalState.PhaseSuperheated;
                    result.TransitionOccurred = true;
                    result.PhaseTransitionType = 2;
                    result.LatentHeatJoules = -400_000.0f;
                    return true;
                }
                break;

            case MaterialId.RockObsidian:
                // Obsidian remelts into Magma
                if (current.TemperatureKelvin >= ObsidianMeltingPointK)
                {
                    result.TargetMaterial = MaterialId.LiquidMagma;
                    result.NewPhaseFlags = VoxelThermalState.PhaseLiquid | VoxelThermalState.PhaseActiveConvection | VoxelThermalState.PhaseSuperheated;
                    result.TransitionOccurred = true;
                    result.PhaseTransitionType = 2;
                    result.LatentHeatJoules = -400_000.0f;
                    return true;
                }
                break;
        }

        return false;
    }
}
