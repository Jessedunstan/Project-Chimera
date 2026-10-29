using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Brewing;

public enum DfBeverageType : byte
{
    DwarvenWine = 0,
    DwarvenBeer = 1,
    DwarvenAle = 2,
    DwarvenRum = 3
}

/// <summary>
/// Unmanaged fermentation vat tracking continuous enzyme kinetics, temperature, and drink yields.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfFermentationVat
{
    public uint VatId;
    public DfBeverageType BeverageType;
    public float CurrentTemperatureUrist;
    public float FermentationProgress; // 0.0 to 1.0
    public float BaseRatePerSecond;
    public float AlcoholByVolumePercent;
    public byte InputCropUnits;
    public byte OutputDrinkUnits;
    public byte OutputSeedUnits; // Invariant: Seeds preserved 1:1
    public byte Flags; // 0x1 = Active, 0x4 = Completed, 0x8 = SpoiledThermal

    public bool IsActive => (Flags & 0x1) != 0;
    public bool IsCompleted => (Flags & 0x4) != 0;
    public bool SpoiledThermal => (Flags & 0x8) != 0;

    public DfFermentationVat(
        uint vatId,
        DfBeverageType beverageType,
        float currentTempUrist,
        float baseRatePerSecond,
        float abvPercent,
        byte inputCropUnits,
        byte outputDrinkUnits,
        byte outputSeedUnits)
    {
        VatId = vatId;
        BeverageType = beverageType;
        CurrentTemperatureUrist = currentTempUrist;
        FermentationProgress = 0.0f;
        BaseRatePerSecond = baseRatePerSecond;
        AlcoholByVolumePercent = abvPercent;
        InputCropUnits = inputCropUnits;
        OutputDrinkUnits = outputDrinkUnits;
        OutputSeedUnits = outputSeedUnits;
        Flags = 0x1; // Active
    }
}
