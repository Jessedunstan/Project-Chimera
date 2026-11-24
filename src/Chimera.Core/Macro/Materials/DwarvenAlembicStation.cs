using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Items;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Operating lifecycle stage of the in-world physical Dwarven Runic Alembic.
/// </summary>
public enum AlembicStage : byte
{
    Idle = 0,
    Fermenting = 1,
    Distilling = 2,
    ReadyToDraw = 3,
    Spoiled = 4
}

/// <summary>
/// Authoritative simulation state of an in-world Dwarven Runic Alembic Station.
/// Conforms to Law I (Pure C#, zero Godot references, 0-byte steady-state GC alloc, discrete 60Hz tick determinism)
/// and Law IV (Voxel Primacy: anchored to discrete in-world voxels).
/// Models authentic Dwarf Fortress fermentation kinetics, 1:1 seed preservation invariant,
/// and distillation of restorative tinctures.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct DwarvenAlembicStation
{
    public const float CellarAmbientTempUrist = 10040.0f; // ~16 C cellar temperature
    public const float DistillationTempUrist = 10400.0f;   // ~78 C distillation boiling point
    public const float BaseFermentRatePerSecond = 0.08f;  // ~12.5 seconds to complete at 1x
    public const float BaseDistillRatePerSecond = 0.15f;  // ~6.6 seconds to complete at 1x

    // 1. Anchored Voxel Coordinates (Colony Shelter Main Interior & Brewery Wing)
    public int RetortX;
    public int RetortY;
    public int RetortZ;

    public int BronzeRetortX;
    public int BronzeRetortY;
    public int BronzeRetortZ;

    public int CondenserX;
    public int CondenserY;
    public int CondenserZ;

    public int FermentVatX;
    public int FermentVatY;
    public int FermentVatZ;

    public int HearthX;
    public int HearthY;
    public int HearthZ;

    // 2. Thermodynamic & Fermentation State
    public float TemperatureUrist;
    public float FuelSecondsRemaining;
    public float FermentationProgress; // 0.0f to 1.0f
    public float DistillationProgress; // 0.0f to 1.0f

    // 3. Batch Inventory & Yields
    public SimItemArchetypeId InputCrop;
    public int InputCropUnits;
    public SimItemArchetypeId OutputDrink;
    public int OutputDrinkUnits;
    public int OutputSeedUnits; // Invariant: 1:1 seed conservation

    public AlembicStage Stage;
    public byte RunicEmpowerment; // 1 if empowered by runic heat hearth, 0 otherwise

    /// <summary>
    /// Creates a default Alembic station layout mapped to the Colony Shelter Brewery Wing coordinates.
    /// </summary>
    public static DwarvenAlembicStation CreateDefault(int shelterX, int shelterY, int shelterZ)
    {
        return new DwarvenAlembicStation
        {
            // Copper Alembic Boiler Retort in Brewery West Wing
            RetortX = shelterX - 3,
            RetortY = shelterY + 1,
            RetortZ = shelterZ + 1,

            // Physical Bronze Runic Alembic Workstation in Colony Shelter (Priority H: ox+1, oy+1, oz+3)
            BronzeRetortX = shelterX + 1,
            BronzeRetortY = shelterY + 1,
            BronzeRetortZ = shelterZ + 3,

            // Granite Condenser Coil & Chilling Basin adjacent to Retort
            CondenserX = shelterX - 2,
            CondenserY = shelterY + 1,
            CondenserZ = shelterZ + 1,

            // Oak Aging Barrel / Fermentation Vat
            FermentVatX = shelterX - 1,
            FermentVatY = shelterY + 1,
            FermentVatZ = shelterZ + 1,

            // Obsidian Runic Heat Hearth beneath/adjacent to retort
            HearthX = shelterX - 3,
            HearthY = shelterY + 1,
            HearthZ = shelterZ + 2,

            TemperatureUrist = CellarAmbientTempUrist,
            FuelSecondsRemaining = 0.0f,
            FermentationProgress = 0.0f,
            DistillationProgress = 0.0f,
            InputCrop = SimItemArchetypeId.None,
            InputCropUnits = 0,
            OutputDrink = SimItemArchetypeId.None,
            OutputDrinkUnits = 0,
            OutputSeedUnits = 0,
            Stage = AlembicStage.Idle,
            RunicEmpowerment = 0
        };
    }

    /// <summary>
    /// Checks if the given voxel coordinates target the Copper or Bronze Alembic Retort.
    /// </summary>
    public readonly bool IsTargetingRetort(int vx, int vy, int vz) =>
        (vx == RetortX && vy == RetortY && vz == RetortZ) ||
        (vx == BronzeRetortX && vy == BronzeRetortY && vz == BronzeRetortZ);

    /// <summary>
    /// Checks if the given voxel coordinates target the Condenser Coil.
    /// </summary>
    public readonly bool IsTargetingCondenser(int vx, int vy, int vz) =>
        vx == CondenserX && vy == CondenserY && vz == CondenserZ;

    /// <summary>
    /// Checks if the given voxel coordinates target the Fermentation Vat / Aging Barrel.
    /// </summary>
    public readonly bool IsTargetingFermentVat(int vx, int vy, int vz) =>
        vx == FermentVatX && vy == FermentVatY && vz == FermentVatZ;

    /// <summary>
    /// Checks if the given voxel coordinates target the Runic Heat Hearth.
    /// </summary>
    public readonly bool IsTargetingHearth(int vx, int vy, int vz) =>
        vx == HearthX && vy == HearthY && vz == HearthZ;

    /// <summary>
    /// Adds crop mash into the Alembic Retort to begin fermentation or distillation.
    /// </summary>
    public bool TryAddMash(SimItemArchetypeId crop, int units = 1)
    {
        if (Stage != AlembicStage.Idle && Stage != AlembicStage.ReadyToDraw)
        {
            return false;
        }

        if (units <= 0) return false;

        InputCrop = crop;
        InputCropUnits = units;
        FermentationProgress = 0.0f;
        DistillationProgress = 0.0f;
        OutputDrinkUnits = 0;
        OutputSeedUnits = 0;

        // Recipe determination
        if (crop == SimItemArchetypeId.CaveWheatSheaf)
        {
            // Cave Wheat -> Hearty Dwarven Ale
            OutputDrink = SimItemArchetypeId.HeartyDwarvenAle;
            Stage = AlembicStage.Fermenting;
            return true;
        }
        else if (crop == SimItemArchetypeId.PlumpHelmetMushroom)
        {
            // Plump Helmet -> Cinder Tincture if heated, else Hearty Dwarven Ale / Dwarven Wine
            if (TemperatureUrist >= 10200.0f)
            {
                OutputDrink = SimItemArchetypeId.CinderTincture;
                Stage = AlembicStage.Distilling;
            }
            else
            {
                OutputDrink = SimItemArchetypeId.HeartyDwarvenAle;
                Stage = AlembicStage.Fermenting;
            }
            return true;
        }

        // Default fermentation into ale
        OutputDrink = SimItemArchetypeId.HeartyDwarvenAle;
        Stage = AlembicStage.Fermenting;
        return true;
    }

    /// <summary>
    /// Stokes the Runic Heat Hearth with thermal embers to raise temperature for distillation.
    /// </summary>
    public void StokeRunicHearth(float fuelSeconds = 600.0f)
    {
        FuelSecondsRemaining += fuelSeconds;
        RunicEmpowerment = 1;
        TemperatureUrist = MathF.Min(DistillationTempUrist + 50.0f, TemperatureUrist + 180.0f);

        // If currently fermenting plump helmets and stoking hot hearth, elevate to distillation
        if (Stage == AlembicStage.Fermenting && InputCrop == SimItemArchetypeId.PlumpHelmetMushroom && TemperatureUrist >= 10200.0f)
        {
            Stage = AlembicStage.Distilling;
            OutputDrink = SimItemArchetypeId.CinderTincture;
        }
    }

    /// <summary>
    /// Discrete 60Hz tick simulation of thermal cooling, yeast kinetics, and distillation.
    /// 0-byte steady-state GC allocation (Law I).
    /// </summary>
    public void StepTick(float dtSeconds)
    {
        // 1. Thermal management
        if (FuelSecondsRemaining > 0.0f)
        {
            FuelSecondsRemaining = MathF.Max(0.0f, FuelSecondsRemaining - dtSeconds);
            // Drive temperature toward distillation point
            TemperatureUrist += (DistillationTempUrist - TemperatureUrist) * MathF.Min(1.0f, 0.25f * dtSeconds);
        }
        else
        {
            RunicEmpowerment = 0;
            // Dissipate heat back to cellar ambient
            TemperatureUrist += (CellarAmbientTempUrist - TemperatureUrist) * MathF.Min(1.0f, 0.05f * dtSeconds);
        }

        // 2. Fermentation kinetics
        if (Stage == AlembicStage.Fermenting)
        {
            // Thermal bell curve around optimal cellar temperature (10040 Urist)
            float tempDelta = MathF.Abs(TemperatureUrist - CellarAmbientTempUrist);
            float thermalEfficiency = MathF.Max(0.10f, 1.0f - (tempDelta / 600.0f));

            FermentationProgress += BaseFermentRatePerSecond * thermalEfficiency * dtSeconds;
            if (FermentationProgress >= 1.0f)
            {
                FermentationProgress = 1.0f;
                Stage = AlembicStage.ReadyToDraw;
                OutputDrinkUnits = InputCropUnits * 2;
                OutputSeedUnits = InputCropUnits; // 1:1 seed conservation invariant
            }
        }
        // 3. Distillation kinetics
        else if (Stage == AlembicStage.Distilling)
        {
            if (TemperatureUrist >= 10200.0f)
            {
                float distillEfficiency = Math.Clamp((TemperatureUrist - 10200.0f) / 200.0f, 0.2f, 1.5f);
                DistillationProgress += BaseDistillRatePerSecond * distillEfficiency * dtSeconds;

                if (DistillationProgress >= 1.0f)
                {
                    DistillationProgress = 1.0f;
                    Stage = AlembicStage.ReadyToDraw;
                    OutputDrinkUnits = InputCropUnits * 2;
                    OutputSeedUnits = InputCropUnits; // 1:1 seed conservation invariant
                }
            }
        }
    }

    /// <summary>
    /// Draws completed brew and returns conserved seeds.
    /// </summary>
    public bool TryDrawDrink(out SimItemArchetypeId drink, out int drinkUnits, out int seedUnits)
    {
        if (Stage != AlembicStage.ReadyToDraw || OutputDrinkUnits <= 0)
        {
            drink = SimItemArchetypeId.None;
            drinkUnits = 0;
            seedUnits = 0;
            return false;
        }

        drink = OutputDrink;
        drinkUnits = OutputDrinkUnits;
        seedUnits = OutputSeedUnits;

        // Reset batch
        Stage = AlembicStage.Idle;
        InputCrop = SimItemArchetypeId.None;
        InputCropUnits = 0;
        OutputDrink = SimItemArchetypeId.None;
        OutputDrinkUnits = 0;
        OutputSeedUnits = 0;
        FermentationProgress = 0.0f;
        DistillationProgress = 0.0f;

        return true;
    }
}
