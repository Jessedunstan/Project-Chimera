using System;

namespace Chimera.Staging.DwarfFortress.Metallurgy;

/// <summary>
/// Unmanaged metallurgical smelting and alloy stoichiometry engine for Dwarf Fortress.
/// Evaluates continuous thermal kinetics, flux catalysis, and ingot production.
/// Zero heap allocations in DoD loops.
/// </summary>
public static class DfMetallurgyEngine
{
    public static void GetAlloySpecs(DfAlloyType alloy, out float minTempUrist, out byte barYield, out bool requiresFlux)
    {
        switch (alloy)
        {
            case DfAlloyType.Steel:
                minTempUrist = 12718.0f; // Steel melting point
                barYield = 2;
                requiresFlux = true;
                break;
            case DfAlloyType.PigIron:
                minTempUrist = 12500.0f;
                barYield = 1;
                requiresFlux = true;
                break;
            case DfAlloyType.RawIronSmelt:
                minTempUrist = 12718.0f;
                barYield = 1;
                requiresFlux = false;
                break;
            case DfAlloyType.Bronze:
                minTempUrist = 11950.0f; // Copper-Tin eutectic
                barYield = 2;
                requiresFlux = false;
                break;
            case DfAlloyType.BismuthBronze:
                minTempUrist = 11800.0f;
                barYield = 4;
                requiresFlux = false;
                break;
            case DfAlloyType.Brass:
                minTempUrist = 11700.0f;
                barYield = 2;
                requiresFlux = false;
                break;
            case DfAlloyType.Electrum:
                minTempUrist = 11900.0f;
                barYield = 2;
                requiresFlux = false;
                break;
            case DfAlloyType.RoseGold:
                minTempUrist = 11950.0f;
                barYield = 4;
                requiresFlux = false;
                break;
            case DfAlloyType.SterlingSilver:
                minTempUrist = 11850.0f;
                barYield = 4;
                requiresFlux = false;
                break;
            case DfAlloyType.RawCopperSmelt:
            default:
                minTempUrist = 11953.0f;
                barYield = 1;
                requiresFlux = false;
                break;
        }
    }

    public static DfSmeltingCrucible CreateCrucible(
        uint id,
        DfAlloyType alloy,
        float currentTempUrist,
        float fluxPurity = 1.0f,
        float baseRatePerSecond = 0.05f)
    {
        GetAlloySpecs(alloy, out float minTemp, out byte yieldBars, out bool reqFlux);
        return new DfSmeltingCrucible(
            crucibleId: id,
            targetAlloy: alloy,
            currentTempUrist: currentTempUrist,
            requiredTempUrist: minTemp,
            reactionRatePerSecond: baseRatePerSecond,
            fluxPurity: fluxPurity,
            outputBarYield: yieldBars,
            requiresFlux: reqFlux
        );
    }

    /// <summary>
    /// Discrete 60Hz evaluation of smelting progress.
    /// Advance reaction when Crucible Temp >= Required Temp and flux conditions are met.
    /// </summary>
    public static void StepCrucible(ref DfSmeltingCrucible crucible, float dtSeconds, float sliderMultiplier = 1.0f)
    {
        if (!crucible.IsActive || crucible.IsCompleted)
            return;

        // Check thermal gate
        if (crucible.CurrentTemperatureUrist < crucible.RequiredTemperatureUrist)
        {
            crucible.Flags |= 0x8; // Insufficient heat
            return;
        }

        crucible.Flags &= unchecked((byte)~0x8); // Clear insufficient heat flag

        // Thermal drive: rate increases as temperature exceeds melting point
        float thermalExcess = (crucible.CurrentTemperatureUrist - crucible.RequiredTemperatureUrist) / 1000.0f;
        float thermalDrive = 1.0f + MathF.Max(0.0f, thermalExcess);

        // Flux catalysis
        float fluxMultiplier = 1.0f;
        if (crucible.RequiresFlux)
        {
            if (crucible.FluxPurity <= 0.001f)
            {
                // Cannot react without flux
                return;
            }
            fluxMultiplier = crucible.FluxPurity;
        }

        float effectiveRate = crucible.ReactionRatePerSecond * thermalDrive * fluxMultiplier * MathF.Max(0.1f, sliderMultiplier);
        crucible.ReactionProgress += effectiveRate * dtSeconds;

        if (crucible.ReactionProgress >= 1.0f)
        {
            crucible.ReactionProgress = 1.0f;
            crucible.Flags |= 0x4; // Completed
            crucible.Flags &= unchecked((byte)~0x1); // Clear active
        }
    }
}
