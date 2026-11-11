using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Status of an active in-world Dwarven Blast Furnace charge.
/// </summary>
public enum SmeltingStage : byte
{
    Cold = 0,
    Warming = 1,
    CombustionActive = 2,
    FluxDecarbonation = 3,
    SlagSeparation = 4,
    ReadyToTap = 5,
    BurnedOut = 6
}

/// <summary>
/// Unmanaged blittable snapshot of a physical in-world blast furnace state.
/// Satisfies Law I (0 GC alloc, 60Hz discrete tick determinism, pure C#).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct BlastFurnaceState
{
    public float TemperatureKelvin;
    public float FuelMassKg;
    public float OreMassKg;
    public float FluxMassKg;
    public float MoltenMetalMassKg;
    public float MoltenSlagMassKg;
    public float CarbonPercentage;
    public float BellowsAirflowM3S;
    public MaterialId OreType;
    public MaterialId FluxType;
    public MaterialId ResultingMetalType;
    public SmeltingStage Stage;
    public byte SlagTapped;
    public byte MetalTapped;

    public readonly bool IsMolten => TemperatureKelvin >= 1473.15f; // >= 1200°C
    public readonly bool HasUsableFlux => FluxType is MaterialId.RockLimestone or MaterialId.RockChalk or MaterialId.RockDolomite or MaterialId.RockMarble;
}

/// <summary>
/// High-performance physical thermodynamics and slag separation engine for Dwarf Fortress blast furnaces.
/// Simulates combustion chemistry, gangue silica scavenging, and steel decarburization in discrete 60Hz micro-ticks.
/// </summary>
public static class SmeltingThermodynamicsEngine
{
    public const float AmbientTemperatureK = 293.15f; // 20°C
    public const float CokeFlameMaxTempK = 1850.0f; // Max coke + forced air temperature
    public const float NaturalDraftTempK = 1500.0f; // Tall chimney natural draft temperature
    public const float IronMeltingPointK = 1811.0f;
    public const float PigIronMeltingPointK = 1450.0f; // High carbon drops melting point to ~1180°C
    public const float SlagMeltingPointK = 1450.0f; // Calcium silicate floats liquid at ~1180°C

    /// <summary>
    /// Steps the blast furnace simulation deterministically by 1 discrete 60Hz micro-tick (1/60th second).
    /// </summary>
    public static void StepTick(ref BlastFurnaceState state, float dt = 1.0f / 60.0f)
    {
        if (state.FuelMassKg <= 0.001f && state.TemperatureKelvin <= AmbientTemperatureK + 1.0f)
        {
            state.Stage = SmeltingStage.Cold;
            state.BellowsAirflowM3S = MathF.Max(0.0f, state.BellowsAirflowM3S - dt * 2.0f);
            return;
        }

        // 1. Combustion Kinetics
        float targetTemp = state.FuelMassKg > 0.0f
            ? MathF.Min(CokeFlameMaxTempK, NaturalDraftTempK + state.BellowsAirflowM3S * 350.0f)
            : AmbientTemperatureK;

        // Exponential thermal inertia approach
        float thermalRate = state.FuelMassKg > 0.0f ? 0.35f : 0.08f;
        state.TemperatureKelvin += (targetTemp - state.TemperatureKelvin) * (thermalRate * dt);

        // Fuel consumption scales with temperature and airflow
        if (state.FuelMassKg > 0.0f && state.TemperatureKelvin > 500.0f)
        {
            float burnRate = (0.015f + state.BellowsAirflowM3S * 0.04f) * dt;
            state.FuelMassKg = MathF.Max(0.0f, state.FuelMassKg - burnRate);
        }

        // Bellows airflow decay
        state.BellowsAirflowM3S = MathF.Max(0.0f, state.BellowsAirflowM3S - dt * 0.5f);

        // 2. Stage Progression & Chemistry
        if (state.TemperatureKelvin < 800.0f)
        {
            state.Stage = SmeltingStage.Warming;
            return;
        }

        if (state.TemperatureKelvin < 1100.0f)
        {
            state.Stage = SmeltingStage.CombustionActive;
            return;
        }

        // Endothermic limestone calcination (CaCO3 -> CaO + CO2) begins above ~1100 K
        if (state.FluxMassKg > 0.0f && state.TemperatureKelvin >= 1100.0f && state.TemperatureKelvin < 1450.0f)
        {
            state.Stage = SmeltingStage.FluxDecarbonation;
        }

        // Smelting & Slag Reduction begins when furnace reaches molten pig iron / slag temperatures (>= 1450 K)
        if (state.TemperatureKelvin >= 1450.0f && state.OreMassKg > 0.0f)
        {
            state.Stage = SmeltingStage.SlagSeparation;

            // Smelt ore into molten metal and slag
            float reductionRate = 0.85f * dt; // kg per second
            float oreSmelted = MathF.Min(state.OreMassKg, reductionRate);

            if (oreSmelted > 0.0f)
            {
                state.OreMassKg -= oreSmelted;

                if (state.HasUsableFlux && state.FluxMassKg > 0.0f)
                {
                    // Clean separation: 65% metal, 35% glassy slag
                    float fluxUsed = MathF.Min(state.FluxMassKg, oreSmelted * 0.30f);
                    state.FluxMassKg -= fluxUsed;

                    state.MoltenMetalMassKg += oreSmelted * 0.65f;
                    state.MoltenSlagMassKg += (oreSmelted * 0.35f) + fluxUsed;

                    // Pig Iron default carbon is ~4.0%
                    state.CarbonPercentage = 4.0f;
                    state.ResultingMetalType = MaterialId.MetalPigIron;
                }
                else
                {
                    // Ruined bloomery: slag cannot separate cleanly, forming brittle, dirty sponge iron
                    state.MoltenMetalMassKg += oreSmelted * 0.40f;
                    state.MoltenSlagMassKg += oreSmelted * 0.60f;
                    state.CarbonPercentage = 0.10f;
                    state.ResultingMetalType = MaterialId.MetalIron;
                }
            }
        }

        // 3. Decarburization of Pig Iron into Steel via Bellows Oxygen Blast
        if (state.ResultingMetalType == MaterialId.MetalPigIron && state.MoltenMetalMassKg > 0.5f && state.BellowsAirflowM3S > 0.1f)
        {
            // Decarburize: burn excess carbon (4.0% -> 0.8% is optimal high-carbon crucible steel)
            float decarbRate = 0.55f * state.BellowsAirflowM3S * dt;
            state.CarbonPercentage = MathF.Max(0.2f, state.CarbonPercentage - decarbRate);

            if (state.CarbonPercentage is >= 0.4f and <= 1.8f)
            {
                state.ResultingMetalType = MaterialId.MetalSteel;
            }
        }

        if (state.OreMassKg <= 0.01f && (state.MoltenMetalMassKg > 0.1f || state.MoltenSlagMassKg > 0.1f))
        {
            state.Stage = SmeltingStage.ReadyToTap;
        }
    }

    /// <summary>
    /// Simulates avatar or waterwheel pumping of the furnace air blast bellows.
    /// </summary>
    public static void PumpBellows(ref BlastFurnaceState state, float effort = 1.0f)
    {
        state.BellowsAirflowM3S = MathF.Min(2.5f, state.BellowsAirflowM3S + effort * 0.65f);
    }

    /// <summary>
    /// Taps the upper slag notch, draining low-density liquid calcium silicate slag into disposal troughs.
    /// </summary>
    public static float TapSlag(ref BlastFurnaceState state)
    {
        if (state.TemperatureKelvin < SlagMeltingPointK || state.MoltenSlagMassKg <= 0.01f)
            return 0.0f;

        float drained = state.MoltenSlagMassKg;
        state.MoltenSlagMassKg = 0.0f;
        state.SlagTapped = 1;
        return drained;
    }

    /// <summary>
    /// Taps the bottom iron tap-hole, pouring clean molten metal into ingot casting molds.
    /// </summary>
    public static (MaterialId metal, float massKg) TapMetal(ref BlastFurnaceState state)
    {
        if (state.TemperatureKelvin < PigIronMeltingPointK || state.MoltenMetalMassKg <= 0.01f)
            return (MaterialId.None, 0.0f);

        float mass = state.MoltenMetalMassKg;
        var metal = state.ResultingMetalType;

        state.MoltenMetalMassKg = 0.0f;
        state.MetalTapped = 1;
        return (metal, mass);
    }
}
