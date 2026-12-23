using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Metallurgy;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Authoritative simulation state of an in-world Dwarven Blast Furnace & Mold Casting Station.
/// Conforms to Law I (Pure C#, 0 Godot references, 0-byte steady-state GC alloc, discrete 60Hz tick determinism)
/// and Law IV (Voxel Primacy: anchored to discrete in-world voxels).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct DwarvenBlastFurnaceStation
{
    public int CrucibleX;
    public int CrucibleY;
    public int CrucibleZ;

    public int BellowsX;
    public int BellowsY;
    public int BellowsZ;

    public int TapHoleX;
    public int TapHoleY;
    public int TapHoleZ;

    public int MoldBedX;
    public int MoldBedY;
    public int MoldBedZ;

    public BlastFurnaceState State;
    public DfSmeltingCrucible AlloyCrucible;
    private uint _nextCrucibleId;
    public int CastIngotsAvailable;
    public MaterialId CastIngotMetal;

    /// <summary>
    /// Creates a default blast furnace station layout mapped to the Surface Colony Shelter coordinates.
    /// </summary>
    public static DwarvenBlastFurnaceStation CreateDefault(int shelterX, int shelterY, int shelterZ)
    {
        var initialFurnace = new BlastFurnaceState
        {
            TemperatureKelvin = SmeltingThermodynamicsEngine.AmbientTemperatureK,
            FuelMassKg = 0.0f,
            OreMassKg = 0.0f,
            FluxMassKg = 0.0f,
            MoltenMetalMassKg = 0.0f,
            MoltenSlagMassKg = 0.0f,
            CarbonPercentage = 0.0f,
            BellowsAirflowM3S = 0.0f,
            OreType = MaterialId.OreHematite,
            FluxType = MaterialId.RockLimestone,
            ResultingMetalType = MaterialId.None,
            Stage = SmeltingStage.Cold,
            SlagTapped = 0,
            MetalTapped = 0
        };

        return new DwarvenBlastFurnaceStation
        {
            // Chimney & Crucible stack embedded in north wall center
            CrucibleX = shelterX + 2,
            CrucibleY = shelterY + 1,
            CrucibleZ = shelterZ,

            // Bellows adjacent to crucible
            BellowsX = shelterX + 3,
            BellowsY = shelterY + 1,
            BellowsZ = shelterZ,

            // Tap hole leading into mold bed
            TapHoleX = shelterX + 2,
            TapHoleY = shelterY + 1,
            TapHoleZ = shelterZ + 1,

            // Sand mold casting bed along west wall center
            MoldBedX = shelterX + 1,
            MoldBedY = shelterY + 1,
            MoldBedZ = shelterZ + 2,

            State = initialFurnace,
            CastIngotsAvailable = 0,
            CastIngotMetal = MaterialId.None
        };
    }

    public readonly bool IsTargetingCrucible(int vx, int vy, int vz) =>
        vx == CrucibleX && vy == CrucibleY && vz == CrucibleZ;

    public readonly bool IsTargetingBellows(int vx, int vy, int vz) =>
        vx == BellowsX && vy == BellowsY && vz == BellowsZ;

    public readonly bool IsTargetingTapHole(int vx, int vy, int vz) =>
        vx == TapHoleX && vy == TapHoleY && vz == TapHoleZ;

    public readonly bool IsTargetingMoldBed(int vx, int vy, int vz) =>
        vx == MoldBedX && vy == MoldBedY && vz == MoldBedZ;

    /// <summary>
    /// Charges the blast furnace hopper with fuel, iron ore, and limestone flux.
    /// </summary>
    public bool TryChargeHopper(float fuelKg = 6.0f, float oreKg = 12.0f, float fluxKg = 4.0f, MaterialId ore = MaterialId.OreHematite, MaterialId flux = MaterialId.RockLimestone)
    {
        if (State.OreMassKg > 0.5f && State.FuelMassKg > 0.5f)
            return false; // Already loaded and burning

        State.FuelMassKg += fuelKg;
        State.OreMassKg += oreKg;
        State.FluxMassKg += fluxKg;
        State.OreType = ore;
        State.FluxType = flux;
        State.Stage = SmeltingStage.CombustionActive;
        if (State.TemperatureKelvin < 650.0f)
            State.TemperatureKelvin = 650.0f; // Ignition threshold

        return true;
    }

    /// <summary>
    /// Pumps the leather air blast bellows, forcing oxygen into the combustion zone.
    /// </summary>
    public void PumpBellows(float effort = 1.0f)
    {
        SmeltingThermodynamicsEngine.PumpBellows(ref State, effort);
    }

    /// <summary>
    /// Taps the upper slag notch, draining liquid glassy calcium silicate.
    /// </summary>
    public float TapSlag()
    {
        return SmeltingThermodynamicsEngine.TapSlag(ref State);
    }

    /// <summary>
    /// Taps the bottom iron tap-hole, pouring clean molten metal into sand ingot casting molds.
    /// </summary>
    public int TapMetalToMolds()
    {
        var (metal, massKg) = SmeltingThermodynamicsEngine.TapMetal(ref State);
        if (metal == MaterialId.None || massKg <= 0.0f)
            return 0;

        // Each ingot weighs approximately 3.0 kg
        int ingots = Math.Max(1, (int)MathF.Floor(massKg / 3.0f));
        CastIngotsAvailable += ingots;
        CastIngotMetal = metal;
        return ingots;
    }

    /// <summary>
    /// Collects a solidified cast metal ingot from the sand mold bed.
    /// </summary>
    public bool TryCollectCastIngot(out MaterialId metal)
    {
        if (CastIngotsAvailable <= 0)
        {
            metal = MaterialId.None;
            return false;
        }

        metal = CastIngotMetal;
        CastIngotsAvailable--;
        if (CastIngotsAvailable == 0)
        {
            CastIngotMetal = MaterialId.None;
        }
        return true;
    }

    /// <summary>
    /// Charges the secondary DF alloy smelting crucible inside the blast furnace hearth.
    /// </summary>
    public bool TryChargeAlloyCrucible(DfAlloyType alloy, float fluxPurity = 1.0f, float baseRatePerSecond = 0.08f)
    {
        if (AlloyCrucible.IsActive && !AlloyCrucible.IsCompleted)
            return false;

        if (State.FuelMassKg < 1.0f)
        {
            State.FuelMassKg += 4.0f;
            State.Stage = SmeltingStage.CombustionActive;
            if (State.TemperatureKelvin < 650.0f)
                State.TemperatureKelvin = 650.0f;
        }

        _nextCrucibleId++;
        AlloyCrucible = DfMetallurgyEngine.CreateCrucible(
            _nextCrucibleId,
            alloy,
            DfMetallurgyEngine.KelvinToUrist(State.TemperatureKelvin),
            fluxPurity,
            baseRatePerSecond);
        return true;
    }

    /// <summary>
    /// Steps furnace combustion kinetics, flux calcination, slag separation, and decarburization across 60Hz micro-ticks.
    /// </summary>
    public void StepTick(float dt = 1.0f / 60.0f)
    {
        SmeltingThermodynamicsEngine.StepTick(ref State, dt);

        if (AlloyCrucible.IsActive && !AlloyCrucible.IsCompleted)
        {
            AlloyCrucible.CurrentTemperatureUrist = DfMetallurgyEngine.KelvinToUrist(State.TemperatureKelvin);
            DfMetallurgyEngine.StepCrucible(ref AlloyCrucible, dt);
            if (AlloyCrucible.IsCompleted)
            {
                CastIngotsAvailable += AlloyCrucible.OutputBarYield;
                CastIngotMetal = DfMetallurgyEngine.GetOutputMaterial(AlloyCrucible.TargetAlloy);
            }
        }
    }
}
