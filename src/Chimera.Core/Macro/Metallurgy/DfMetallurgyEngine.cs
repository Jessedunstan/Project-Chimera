using System;

namespace Chimera.Core.Macro.Metallurgy;

using Chimera.Core.Macro.Materials;

/// <summary>
/// Unmanaged metallurgical smelting and alloy stoichiometry engine for Dwarf Fortress.
/// Evaluates continuous thermal kinetics, flux catalysis, and ingot production.
/// Zero heap allocations in DoD loops.
/// </summary>
public static class DfMetallurgyEngine
{
    /// <summary>Converts SI Kelvin temperature to Dwarf Fortress Urist scale (273.15K = 10,000°U).</summary>
    public static float KelvinToUrist(float kelvin) => 10000.0f + (kelvin - 273.15f) * 1.8f;

    /// <summary>Maps a smelted DF alloy type to its authoritative MaterialId.</summary>
    public static MaterialId GetOutputMaterial(DfAlloyType alloy) => alloy switch
    {
        DfAlloyType.RawCopperSmelt => MaterialId.MetalCopper,
        DfAlloyType.RawIronSmelt => MaterialId.MetalIron,
        DfAlloyType.Bronze => MaterialId.MetalBronze,
        DfAlloyType.BismuthBronze => MaterialId.MetalBismuthBronze,
        DfAlloyType.Brass => MaterialId.MetalBrass,
        DfAlloyType.Electrum => MaterialId.MetalElectrum,
        DfAlloyType.PigIron => MaterialId.MetalPigIron,
        DfAlloyType.Steel => MaterialId.MetalSteel,
        DfAlloyType.RoseGold => MaterialId.MetalGold,
        DfAlloyType.SterlingSilver => MaterialId.MetalSilver,
        _ => MaterialId.MetalCopper
    };

    /// <summary>Parses a chat/CLI alloy token without heap allocations.</summary>
    public static bool TryParseAlloy(ReadOnlySpan<char> token, out DfAlloyType alloy)
    {
        if (token.Equals("copper", StringComparison.OrdinalIgnoreCase) || token.Equals("rawcoppersmelt", StringComparison.OrdinalIgnoreCase))
        { alloy = DfAlloyType.RawCopperSmelt; return true; }
        if (token.Equals("iron", StringComparison.OrdinalIgnoreCase) || token.Equals("rawironsmelt", StringComparison.OrdinalIgnoreCase))
        { alloy = DfAlloyType.RawIronSmelt; return true; }
        if (token.Equals("bronze", StringComparison.OrdinalIgnoreCase))
        { alloy = DfAlloyType.Bronze; return true; }
        if (token.Equals("bismuthbronze", StringComparison.OrdinalIgnoreCase) || token.Equals("bismuth", StringComparison.OrdinalIgnoreCase))
        { alloy = DfAlloyType.BismuthBronze; return true; }
        if (token.Equals("brass", StringComparison.OrdinalIgnoreCase))
        { alloy = DfAlloyType.Brass; return true; }
        if (token.Equals("electrum", StringComparison.OrdinalIgnoreCase))
        { alloy = DfAlloyType.Electrum; return true; }
        if (token.Equals("pigiron", StringComparison.OrdinalIgnoreCase) || token.Equals("pig", StringComparison.OrdinalIgnoreCase))
        { alloy = DfAlloyType.PigIron; return true; }
        if (token.Equals("steel", StringComparison.OrdinalIgnoreCase))
        { alloy = DfAlloyType.Steel; return true; }
        if (token.Equals("rosegold", StringComparison.OrdinalIgnoreCase))
        { alloy = DfAlloyType.RoseGold; return true; }
        if (token.Equals("sterlingsilver", StringComparison.OrdinalIgnoreCase) || token.Equals("silver", StringComparison.OrdinalIgnoreCase))
        { alloy = DfAlloyType.SterlingSilver; return true; }

        alloy = default;
        return false;
    }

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
