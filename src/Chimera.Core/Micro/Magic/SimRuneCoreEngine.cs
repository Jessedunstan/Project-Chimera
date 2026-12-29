using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Physics;

namespace Chimera.Core.Micro.Magic;

public enum RuneDeliveryShape : byte
{
    Projectile = 0,
    Arc = 1,
    Nova = 2,
    Touch = 3,
}

public enum RuneSynergyKind : byte
{
    Amplified = 0,
    SteamShock = 1,
    StormfireArc = 2,
    ShrapnelFreeze = 3,
}

/// <summary>
/// Unmanaged combinatorial rune-core record (Pillar 7A.CD-4).
/// Zero Godot references; zero steady-state GC allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SimRuneCoreRecord
{
    public ushort RuneCoreId;
    public ElementalInjectionKind Element;
    public RuneDeliveryShape DeliveryShape;
    public float BasePower;
    public float EnergyCost;
    public float RangeMeters;
    public int CastDurationTicks;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MergedRuneAbility
{
    public ushort PrimaryRuneId;
    public ushort ModifierRuneId;
    public ElementalInjectionKind PrimaryElement;
    public ElementalInjectionKind SecondaryElement;
    public RuneDeliveryShape DeliveryShape;
    public RuneSynergyKind Synergy;
    public float CombinedPower;
    public float CombinedEnergyCost;
    public float RangeMeters;
    public int CombinedCastTicks;
}

public static class SimRuneCoreEngine
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MergeRuneCores(
        in SimRuneCoreRecord primary,
        in SimRuneCoreRecord modifier,
        out MergedRuneAbility merged)
    {
        RuneSynergyKind synergy = ResolveSynergy(primary.Element, modifier.Element);
        float synergyMult = synergy == RuneSynergyKind.Amplified ? 1.15f : 1.42f;

        RuneDeliveryShape effectiveShape = modifier.DeliveryShape == RuneDeliveryShape.Nova
            ? RuneDeliveryShape.Nova
            : primary.DeliveryShape;

        merged = new MergedRuneAbility
        {
            PrimaryRuneId = primary.RuneCoreId,
            ModifierRuneId = modifier.RuneCoreId,
            PrimaryElement = primary.Element,
            SecondaryElement = modifier.Element,
            DeliveryShape = effectiveShape,
            Synergy = synergy,
            CombinedPower = (primary.BasePower + modifier.BasePower * 0.65f) * synergyMult,
            CombinedEnergyCost = primary.EnergyCost + modifier.EnergyCost * 0.70f,
            RangeMeters = MathF.Max(primary.RangeMeters, modifier.RangeMeters * 0.85f),
            CombinedCastTicks = Math.Max(12, primary.CastDurationTicks + (modifier.CastDurationTicks / 2)),
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static RuneSynergyKind ResolveSynergy(ElementalInjectionKind a, ElementalInjectionKind b)
    {
        if ((a == ElementalInjectionKind.Fire && b == ElementalInjectionKind.Cryo) ||
            (a == ElementalInjectionKind.Cryo && b == ElementalInjectionKind.Fire))
        {
            return RuneSynergyKind.SteamShock;
        }

        if ((a == ElementalInjectionKind.Lightning && b == ElementalInjectionKind.Fire) ||
            (a == ElementalInjectionKind.Fire && b == ElementalInjectionKind.Lightning))
        {
            return RuneSynergyKind.StormfireArc;
        }

        if ((a == ElementalInjectionKind.Cryo && b == ElementalInjectionKind.Earth) ||
            (a == ElementalInjectionKind.Earth && b == ElementalInjectionKind.Cryo))
        {
            return RuneSynergyKind.ShrapnelFreeze;
        }

        return RuneSynergyKind.Amplified;
    }
}
