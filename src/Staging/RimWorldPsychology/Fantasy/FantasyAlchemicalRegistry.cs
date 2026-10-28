using System;
using Chimera.Core.Micro.Needs;

namespace Chimera.Staging.RimWorldPsychology.Fantasy;

/// <summary>
/// High-fantasy alchemical substances, herbal brews, and spirit dusts.
/// Adapts RimWorld's modern/futuristic drug dependencies into deep medieval-fantasy alchemy.
/// </summary>
public enum FantasySubstanceKind : byte
{
    None = 0,
    DwarvenAle = 1,          // Hearty malt ale (Alcohol)
    Dreamweed = 2,           // Euphoric pipe tobacco/herb (Smokeleaf)
    MoonDust = 3,            // Refined spirit lotus pollen (Psychite)
    CinderTincture = 4,      // Elemental fire-essence wakefulness draught (WakeUp)
    BerserkerDraught = 5     // Primal rage draught (GoJuice)
}

public readonly struct FantasyAlchemicalDef
{
    public FantasySubstanceKind Kind { get; init; }
    public string Name { get; init; }
    public float ImmediateJoyBoost { get; init; }
    public float ImmediateRestBoost { get; init; }
    public float PainReductionFactor { get; init; } // Multiplier reducing felt pain
    public float MoveSpeedMultiplier { get; init; }
    public float WorkSpeedMultiplier { get; init; }
    public float Addictiveness { get; init; }
    public float WithdrawalSeverityFactor { get; init; }

    public FantasyAlchemicalDef(
        FantasySubstanceKind kind,
        string name,
        float joyBoost,
        float restBoost,
        float painReductionFactor,
        float moveSpeedMultiplier,
        float workSpeedMultiplier,
        float addictiveness,
        float withdrawalSeverityFactor = 1.0f)
    {
        Kind = kind;
        Name = name;
        ImmediateJoyBoost = joyBoost;
        ImmediateRestBoost = restBoost;
        PainReductionFactor = painReductionFactor;
        MoveSpeedMultiplier = moveSpeedMultiplier;
        WorkSpeedMultiplier = workSpeedMultiplier;
        Addictiveness = addictiveness;
        WithdrawalSeverityFactor = withdrawalSeverityFactor;
    }
}

public static class FantasyAlchemicalRegistry
{
    public static FantasyAlchemicalDef GetDef(FantasySubstanceKind kind) => kind switch
    {
        FantasySubstanceKind.DwarvenAle => new(
            kind,
            "Dwarven Malt Ale",
            joyBoost: 0.18f,
            restBoost: 0.0f,
            painReductionFactor: 0.75f, // 25% pain reduction
            moveSpeedMultiplier: 0.90f,
            workSpeedMultiplier: 0.90f,
            addictiveness: 0.015f),

        FantasySubstanceKind.Dreamweed => new(
            kind,
            "Dreamweed Leaf",
            joyBoost: 0.25f,
            restBoost: -0.10f,
            painReductionFactor: 0.80f,
            moveSpeedMultiplier: 0.85f,
            workSpeedMultiplier: 0.80f,
            addictiveness: 0.02f),

        FantasySubstanceKind.MoonDust => new(
            kind,
            "Refined Moon-Dust",
            joyBoost: 0.40f,
            restBoost: 0.20f,
            painReductionFactor: 0.60f,
            moveSpeedMultiplier: 1.10f,
            workSpeedMultiplier: 1.20f,
            addictiveness: 0.08f,
            withdrawalSeverityFactor: 1.5f),

        FantasySubstanceKind.CinderTincture => new(
            kind,
            "Cinder Tincture",
            joyBoost: 0.10f,
            restBoost: 0.60f, // Greatly restores wakefulness
            painReductionFactor: 1.0f,
            moveSpeedMultiplier: 1.10f,
            workSpeedMultiplier: 1.25f,
            addictiveness: 0.05f),

        FantasySubstanceKind.BerserkerDraught => new(
            kind,
            "Berserker Draught",
            joyBoost: 0.15f,
            restBoost: 0.40f,
            painReductionFactor: 0.10f, // 90% pain reduction!
            moveSpeedMultiplier: 1.35f,
            workSpeedMultiplier: 1.00f,
            addictiveness: 0.12f,
            withdrawalSeverityFactor: 2.0f),

        _ => new(FantasySubstanceKind.None, "None", 0, 0, 1, 1, 1, 0)
    };
}
