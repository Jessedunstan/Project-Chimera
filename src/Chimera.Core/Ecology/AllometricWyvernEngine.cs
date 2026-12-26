using System;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.FoodWeb;

namespace Chimera.Core.Ecology;

public enum WyvernGrowthStage : byte
{
    Hatchling = 0,
    Juvenile = 1,
    SubAdult = 2,
    RideableDragon = 3
}

/// <summary>
/// Pure C# Core CD-7 system: continuous Kleiber's-Law allometric wyvern growth (M^0.75).
/// Feeding real biomass scales body mass, wingspan, lift thrust, thermal breath energy, and saddle capacity.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct AllometricWyvernState
{
    public float BiomassKg;
    public float WingspanMeters;
    public float LiftThrustNewtons;
    public float BreathThermalEnergyKj;
    public float SaddleCapacityKg;
    public WyvernGrowthStage Stage;
    public CreatureEcologyVitality Vitality;

    public static AllometricWyvernState CreateHatchling()
    {
        var s = new AllometricWyvernState
        {
            BiomassKg = 4.5f,
            Vitality = CreatureEcologyVitality.Create(0x91FE2u, TrophicLevel.ApexPredator, isNocturnal: false, initialHunger01: 0.45f)
        };
        RecalculateAllometry(ref s);
        return s;
    }

    public void FeedBiomass(float meatKg)
    {
        if (meatKg <= 0.0f) return;
        BiomassKg = Math.Clamp(BiomassKg + meatKg * 0.45f, 4.5f, 2400.0f);
        Vitality.ConsumeMeal(Math.Clamp(meatKg * 0.08f, 0.1f, 0.85f), 0);
        RecalculateAllometry(ref this);
    }

    public static void RecalculateAllometry(ref AllometricWyvernState s)
    {
        float m = Math.Max(1.0f, s.BiomassKg);
        float kleiber = MathF.Pow(m, 0.75f);
        float linearScale = MathF.Cbrt(m / 4.5f);

        s.WingspanMeters = 0.85f * linearScale;
        s.LiftThrustNewtons = 95.0f * kleiber;
        s.BreathThermalEnergyKj = 18.0f * kleiber;
        s.SaddleCapacityKg = m >= 280.0f ? (m * 0.28f) : 0.0f;

        s.Stage = m switch
        {
            < 35.0f => WyvernGrowthStage.Hatchling,
            < 140.0f => WyvernGrowthStage.Juvenile,
            < 280.0f => WyvernGrowthStage.SubAdult,
            _ => WyvernGrowthStage.RideableDragon
        };
    }

    public readonly bool CanCarryRider(float riderMassKg) =>
        Stage == WyvernGrowthStage.RideableDragon && riderMassKg <= SaddleCapacityKg;
}
