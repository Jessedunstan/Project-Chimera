using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Evolution;

/// <summary>
/// Joins the evolution to a population history (for example the century samples of the historical chronicle).
/// Each century, each population gets an effective size from the census of its people, so a realm that collapses to a
/// few hundred people goes through a genetic bottleneck: drift rises and variance falls.
/// </summary>
public static class LineagePopulationHistory
{
    /// <summary>
    /// Evolves <paramref name="engine"/> over <paramref name="spanYears"/> in <paramref name="centuries"/> equal steps.
    /// <paramref name="censusByCentury"/> holds the census of population p in century c (0-based) at
    /// [p * centuries + c]. A value of 0 or less keeps the size of the step before.
    /// Effective size = census x <paramref name="effectiveToCensusRatio"/> (slider 972; Frankham 1995 finds about 0.1).
    /// Zero heap allocation.
    /// </summary>
    public static void EvolveWithPopulationHistory(
        LineageEvolutionEngine engine,
        ReadOnlySpan<int> censusByCentury,
        int centuries,
        double spanYears,
        float effectiveToCensusRatio)
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (centuries <= 0 || spanYears <= 0.0) return;
        if (censusByCentury.Length < engine.PopulationCount * centuries)
        {
            throw new ArgumentException(
                $"The census table has {censusByCentury.Length} values. It must have population count x centuries = {engine.PopulationCount * centuries}.",
                nameof(censusByCentury));
        }

        double step = spanYears / centuries;
        for (int c = 0; c < centuries; c++)
        {
            for (int p = 0; p < engine.PopulationCount; p++)
            {
                int census = censusByCentury[(p * centuries) + c];
                if (census > 0) engine.SetEffectiveSize(p, (int)MathF.Round(census * effectiveToCensusRatio));
            }
            engine.EvolveYears(step);
        }
    }

    /// <summary>The slider value of the Ne / N ratio.</summary>
    public static float EffectiveToCensusRatio(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return bank.GetSliderValue(SliderId.EvolutionEffectiveToCensusRatio);
    }
}
