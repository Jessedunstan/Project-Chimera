using System;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Micro.Races;

/// <summary>
/// Culture of an elven settlement, derived from the <c>Elven*</c> sliders. Replaces the literal values of
/// <see cref="DfEntityEthicProfile.CreateElvenEthics"/> for elves made by the elven module.
/// Pure value struct, zero heap allocations.
/// </summary>
public readonly struct ElvenCultureProfile
{
    /// <summary>Ethics to pass to <see cref="DfTradeAndDiplomacyEngine"/>.</summary>
    public DfEntityEthicProfile Ethics { get; }

    /// <summary>[0..1] strength of the taboo on harm to living wood (positive part of nature sanctity).</summary>
    public float WoodTabooStrength01 { get; }

    /// <summary>Settlement grief gained per unit of lost tree health (1 unit = one whole tree).</summary>
    public float GriefPerLostTreeHealth { get; }

    /// <summary>
    /// Diplomatic grievance gained per unit of lost tree health: taboo strength x grief sensitivity.
    /// A culture with no nature sanctity holds no grievance.
    /// </summary>
    public float GrievancePerLostTreeHealth { get; }

    /// <summary>[0..1] share of attention given to the state of the trees.</summary>
    public float Vigilance01 { get; }

    private ElvenCultureProfile(DfEntityEthicProfile ethics, float griefSensitivity, float vigilance01)
    {
        Ethics = ethics;
        WoodTabooStrength01 = MathF.Max(0.0f, ethics.NatureSanctity);
        GriefPerLostTreeHealth = griefSensitivity;
        GrievancePerLostTreeHealth = WoodTabooStrength01 * griefSensitivity;
        Vigilance01 = vigilance01;
    }

    public static ElvenCultureProfile FromParameterBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        var ethics = new DfEntityEthicProfile(
            natureSanctity: bank.GetSliderValue(SliderId.ElvenNatureSanctity),
            slaveryTolerance: bank.GetSliderValue(SliderId.ElvenSlaveryTolerance),
            anthropophagyAcceptance: bank.GetSliderValue(SliderId.ElvenRitualAnthropophagy),
            mercantileHonesty: bank.GetSliderValue(SliderId.ElvenMercantileHonesty));

        return new ElvenCultureProfile(
            ethics,
            bank.GetSliderValue(SliderId.ElvenGriefSensitivity),
            bank.GetSliderValue(SliderId.ElvenVigilance));
    }
}
