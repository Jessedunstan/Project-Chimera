using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Thermodynamics;

/// <summary>
/// Unmanaged 16-byte continuous thermodynamic phase state evaluated via Recipe 4
/// (Continuous Enthalpy &amp; Phase Fraction Tensor) — zero step-function cutoffs, zero GC allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 16)]
public readonly struct ContinuousPhaseTensor
{
    public readonly float LiquidFraction;        // [0.0 solid .. 1.0 molten] sigmoid across mushy zone
    public readonly float EffectiveViscosityPaS; // Smooth log-interpolated shear viscosity (Pa*s)
    public readonly float OpticalEmissivity;     // [0.0 dark glass .. 1.0 incandescent magma]
    public readonly float EnthalpyJoulesPerKg;   // H(T) = c_p*(T - T_0) + L_f * f_liquid(T)

    public ContinuousPhaseTensor(float liquidFraction, float effectiveViscosityPaS, float opticalEmissivity, float enthalpyJoulesPerKg)
    {
        LiquidFraction = liquidFraction;
        EffectiveViscosityPaS = effectiveViscosityPaS;
        OpticalEmissivity = opticalEmissivity;
        EnthalpyJoulesPerKg = enthalpyJoulesPerKg;
    }
}

/// <summary>
/// Discrete 60Hz thermodynamics engine simulating magma-water contact quenching,
/// flash-steam phase change, glass-transition kinetics, continuous mushy-zone enthalpy tensors,
/// and obsidian vs basalt crystallization.
/// Follows Law I (0-byte steady-state GC allocation) and Law V (deterministic derivations).
/// </summary>
public static class MagmaObsidianQuenchingEngine
{
    // Thermodynamic constants
    public const float MagmaDensityKgM3 = 2700.0f;
    public const float WaterDensityKgM3 = 1000.0f;
    public const float MagmaSpecificHeatJoulesPerKgK = 1400.0f;
    public const float WaterSpecificHeatJoulesPerKgK = 4184.0f;
    public const float WaterLatentHeatVaporizationJoulesKg = 2.26e6f; // 2.26 MJ/kg
    public const float MagmaLatentHeatFusionJoulesKg = 400.0e3f;       // 400 kJ/kg
    public const float MagmaMeltingPointKelvin = 1350.0f;             // ~1077 deg C
    public const float GlassTransitionTemperatureKelvin = 1023.0f;    // ~750 deg C
    public const float MushyZoneMidpointKelvin = 1186.5f;             // 0.5 * (T_melt + T_glass)
    public const float PhaseSigmoidSteepnessPerK = 0.025f;            // Smooth mushy-zone transition width (~160 K)
    public const float ReferenceTemperatureKelvin = 293.15f;
    public const float SteamExpansionRatio = 1600.0f;                // 1m^3 liquid water -> 1600m^3 steam at 1 atm
    public const float CriticalQuenchRateKelvinPerSec = 45.0f;       // dT/dt threshold for glass formation

    /// <summary>
    /// Recipe 4 Continuous Mushy-Zone Liquid Phase Fraction:
    /// f_liquid(T) = 1 / (1 + exp(-k * (T - T_mushy))).
    /// Eliminates discontinuous temperature cutoffs with strictly smooth C-infinity phase transitions.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateLiquidPhaseFraction(float temperatureKelvin)
    {
        float exponent = Math.Clamp(-PhaseSigmoidSteepnessPerK * (temperatureKelvin - MushyZoneMidpointKelvin), -40.0f, 40.0f);
        return 1.0f / (1.0f + MathF.Exp(exponent));
    }

    /// <summary>
    /// Recipe 4 Continuous Glassiness Sigmoid as a function of cooling rate dT/dt (K/s).
    /// Smoothly bridges slow crystalline basalt (0.0) to rapid amorphous obsidian glass (1.0).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateGlassinessFraction(float coolingRateKelvinPerSec)
    {
        float exponent = Math.Clamp(-0.12f * (coolingRateKelvinPerSec - CriticalQuenchRateKelvinPerSec), -40.0f, 40.0f);
        return 1.0f / (1.0f + MathF.Exp(exponent));
    }

    /// <summary>
    /// Evaluates the unified Recipe 4 Continuous Enthalpy &amp; Phase Fraction Tensor at <paramref name="temperatureKelvin"/>.
    /// Smoothly derives specific enthalpy H(T) = c_p*(T - T_0) + L_f * f_liquid(T), log-space viscosity,
    /// and incandescent optical emissivity with zero branching cutoffs and 0-byte GC allocation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ContinuousPhaseTensor EvaluateContinuousPhaseTensor(float temperatureKelvin)
    {
        float clampedT = Math.Clamp(temperatureKelvin, 0.0f, 6000.0f);
        float fLiq = EvaluateLiquidPhaseFraction(clampedT);
        float enthalpy = MagmaSpecificHeatJoulesPerKgK * (clampedT - ReferenceTemperatureKelvin) + (MagmaLatentHeatFusionJoulesKg * fLiq);

        // Log-space continuous shear viscosity: 10^2 Pa*s (molten magma) -> 10^10 Pa*s (solid glassy rock)
        float log10Viscosity = 10.0f - (8.0f * fLiq);
        float viscosityPaS = MathF.Pow(10.0f, log10Viscosity);

        // Continuous Planckian optical emissivity glow ramping smoothly above ~780 K
        float glowExp = Math.Clamp(-0.015f * (clampedT - 980.0f), -40.0f, 40.0f);
        float emissivity = 1.0f / (1.0f + MathF.Exp(glowExp));

        return new ContinuousPhaseTensor(fLiq, viscosityPaS, emissivity, enthalpy);
    }

    /// <summary>
    /// Evaluates thermal exchange when a molten magma cell contacts an adjacent water body.
    /// Derives instantaneous heat transfer, steam vaporization, and quench cooling rate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StepThermalContact(
        ref MagmaThermalCellState magmaCell,
        float waterVolumeM3,
        float waterTemperatureKelvin,
        float contactAreaM2,
        float dtSeconds,
        out float heatTransferredJoules,
        out float steamCreatedM3)
    {
        heatTransferredJoules = 0.0f;
        steamCreatedM3 = 0.0f;

        if (magmaCell.PhaseState >= 2 || magmaCell.FluidVolumeM3 <= 0.001f)
        {
            // Already solidified
            return;
        }

        float deltaT = Math.Max(0.0f, magmaCell.TemperatureKelvin - waterTemperatureKelvin);
        if (deltaT <= 1.0f)
        {
            return;
        }

        // Boiling heat transfer coefficient for water-magma contact: h ~ 15,000 W/(m^2*K)
        const float BoilingHeatTransferCoeff = 15000.0f;
        float heatFluxWatts = BoilingHeatTransferCoeff * contactAreaM2 * deltaT;
        heatTransferredJoules = heatFluxWatts * dtSeconds;

        float magmaMass = magmaCell.FluidVolumeM3 * MagmaDensityKgM3;
        float magmaHeatCapacity = magmaMass * MagmaSpecificHeatJoulesPerKgK;

        // Temperature drop in magma
        float deltaTMagma = heatTransferredJoules / Math.Max(1.0f, magmaHeatCapacity);
        magmaCell.CoolingRateKelvinPerSec = deltaTMagma / dtSeconds;
        magmaCell.TemperatureKelvin = Math.Max(waterTemperatureKelvin, magmaCell.TemperatureKelvin - deltaTMagma);
        magmaCell.DissipatedEnergyJoules += heatTransferredJoules;

        // Flash steam generation from water absorption
        float vaporizedWaterMassKg = heatTransferredJoules / WaterLatentHeatVaporizationJoulesKg;
        float vaporizedWaterVolumeM3 = vaporizedWaterMassKg / WaterDensityKgM3;
        steamCreatedM3 = vaporizedWaterVolumeM3 * SteamExpansionRatio;
        magmaCell.SteamVaporVolumeM3 += steamCreatedM3;

        // Solidification check
        if (magmaCell.TemperatureKelvin <= MagmaMeltingPointKelvin)
        {
            if (magmaCell.CoolingRateKelvinPerSec >= CriticalQuenchRateKelvinPerSec)
            {
                // Rapid quench: crystal nucleation suppressed -> Amorphous Obsidian Glass
                magmaCell.PhaseState = 2; // GlassyObsidian
                magmaCell.SolidificationMaterial = (ushort)MaterialId.RockObsidian;
            }
            else
            {
                // Slow cooling: crystal grains nucleate -> Fine-grained Basalt
                magmaCell.PhaseState = 3; // CrystallineBasalt
                magmaCell.SolidificationMaterial = (ushort)MaterialId.RockBasalt;
            }
        }
    }

    /// <summary>
    /// Processes a front of magma cells interacting with water across discrete 60Hz ticks.
    /// Populates newly solidified rock descriptors and tracks aggregate telemetry with 0 GC alloc.
    /// </summary>
    public static void SimulateQuenchFront(
        Span<MagmaThermalCellState> magmaFront,
        float waterVolumePerCellM3,
        float waterTemperatureKelvin,
        float contactAreaM2,
        float dtSeconds,
        Span<SolidifiedRockDescriptor> outSolidifiedRocks,
        out int rocksFormedCount,
        out QuenchTelemetry telemetry)
    {
        telemetry = default;
        rocksFormedCount = 0;

        float maxCoolingRate = 0.0f;
        float totalEnergy = 0.0f;
        float totalSteam = 0.0f;
        ushort obsidianCount = 0;
        ushort basaltCount = 0;

        for (int i = 0; i < magmaFront.Length; i++)
        {
            ref var cell = ref magmaFront[i];
            byte prevPhase = cell.PhaseState;

            StepThermalContact(
                ref cell,
                waterVolumePerCellM3,
                waterTemperatureKelvin,
                contactAreaM2,
                dtSeconds,
                out float qExchanged,
                out float steamProduced);

            totalEnergy += qExchanged;
            totalSteam += steamProduced;

            if (cell.CoolingRateKelvinPerSec > maxCoolingRate)
            {
                maxCoolingRate = cell.CoolingRateKelvinPerSec;
            }

            // Detect newly solidified rock this tick
            if (prevPhase < 2 && cell.PhaseState >= 2)
            {
                if (rocksFormedCount < outSolidifiedRocks.Length)
                {
                    ref var rock = ref outSolidifiedRocks[rocksFormedCount];
                    rock.VoxelX = (ushort)i;
                    rock.VoxelY = 0;
                    rock.VoxelZ = 0;
                    rock.ResultingMaterialId = cell.SolidificationMaterial;

                    if (cell.PhaseState == 2) // Obsidian
                    {
                        rock.GlassinessIndex = 1.0f;
                        rock.ConchoidalSharpnessNm = 4.2f;    // 4.2 nanometer cutting edge (atomic scalpel sharpness)
                        rock.FractureToughnessMpaM = 0.85f;   // Brittle glass
                        obsidianCount++;
                    }
                    else // Basalt
                    {
                        rock.GlassinessIndex = 0.05f;
                        rock.ConchoidalSharpnessNm = 450.0f;  // Crystalline grain boundaries (duller)
                        rock.FractureToughnessMpaM = 2.45f;   // High impact toughness
                        basaltCount++;
                    }

                    rocksFormedCount++;
                }
            }
        }

        telemetry.TotalHeatEnergyExchangedJoules = totalEnergy;
        telemetry.TotalSteamGeneratedM3 = totalSteam;
        telemetry.PeakCoolingRateKelvinPerSec = maxCoolingRate;
        telemetry.ObsidianVoxelsFormed = obsidianCount;
        telemetry.BasaltVoxelsFormed = basaltCount;
    }
}
