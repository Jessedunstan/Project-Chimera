using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Ecology;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AllometricMountGrowthState
{
    public ulong CreatureId;
    public float BaseHatchlingMassKg;
    public float BiomassKg;
    public float WingspanMeters;
    public float MaxLiftThrustNewtons;
    public float SaddleCapacityKg;
    public byte GrowthStage; // 0=Hatchling, 1=Juvenile, 2=SubAdult, 3=RideableAdult

    public bool IsRideable => SaddleCapacityKg >= 90.0f;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DwarvenClockworkAutomatonState
{
    public int AutomatonId;
    public float GearRatio;
    public float SoulStoneCharge01;
    public float MaxSoulStoneEnergyJ;
    public float OutputTorqueNm;
    public float MechanicalWear01;
    public byte IsActive;
}

/// <summary>
/// Pure C# Allometric Wyvern/Mount Kleiber (M^0.75) Growth &amp; Dwarven Gear-Train /
/// Runic Soul-Stone Automaton Torque Engine (Pillar 7B.R1 / CD-6).
/// Zero sci-fi mechs; zero Godot references; zero steady-state GC allocations.
/// </summary>
public static class AllometricMountAndAutomataEngine
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void FeedAndGrowAllometricMount(
        ref AllometricMountGrowthState mount,
        float consumedBiomassKg)
    {
        float baseMass = MathF.Max(5.0f, mount.BaseHatchlingMassKg);
        mount.BiomassKg = MathF.Max(baseMass, mount.BiomassKg + MathF.Max(0.0f, consumedBiomassKg));

        float massRatio = mount.BiomassKg / baseMass;
        float kleiberScale = MathF.Pow(mount.BiomassKg / 70.0f, 0.75f);

        mount.WingspanMeters = 1.4f * MathF.Pow(massRatio, 0.333f);
        mount.MaxLiftThrustNewtons = 920.0f * kleiberScale;
        mount.SaddleCapacityKg = 24.0f * kleiberScale;

        mount.GrowthStage = mount.SaddleCapacityKg switch
        {
            >= 90.0f => 3,
            >= 55.0f => 2,
            >= 32.0f => 1,
            _ => 0,
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StepDwarvenClockworkAutomaton(
        ref DwarvenClockworkAutomatonState automaton,
        float requestedTorqueNm,
        float dt)
    {
        float safeDt = Math.Clamp(dt, 1e-4f, 0.05f);
        if (automaton.SoulStoneCharge01 <= 1e-4f || automaton.MechanicalWear01 >= 0.99f)
        {
            automaton.IsActive = 0;
            automaton.OutputTorqueNm = 0.0f;
            return;
        }

        float ratio = Math.Clamp(automaton.GearRatio, 0.5f, 12.0f);
        float maxTorque = 180.0f * ratio * (1.0f - automaton.MechanicalWear01 * 0.6f);
        float actualTorque = Math.Clamp(requestedTorqueNm, 0.0f, maxTorque);

        float workJoules = actualTorque * 2.5f * safeDt;
        float maxEnergy = MathF.Max(1000.0f, automaton.MaxSoulStoneEnergyJ);
        automaton.SoulStoneCharge01 = MathF.Max(0.0f, automaton.SoulStoneCharge01 - (workJoules / maxEnergy));
        automaton.MechanicalWear01 = MathF.Min(1.0f, automaton.MechanicalWear01 + (actualTorque * 1e-6f * safeDt));
        automaton.OutputTorqueNm = actualTorque;
        automaton.IsActive = automaton.SoulStoneCharge01 > 1e-4f ? (byte)1 : (byte)0;
    }
}
