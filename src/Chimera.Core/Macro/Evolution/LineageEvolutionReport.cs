using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Chimera.Core.Micro.Genetics;

namespace Chimera.Core.Macro.Evolution;

/// <summary>Builds the text of the <c>/evolution</c> chat command: ancestral and evolved trait means per population.</summary>
public static class LineageEvolutionReport
{
    /// <summary>Atavism frequency at or above which the report names the atavism (1 percent).</summary>
    public const float ReportedAtavismFrequency = 0.01f;

    // The traits that the report shows: the genes that the environment moves.
    private static readonly int[] DwarfTraits = { 1, 3, 2, 0, 5 };              // MetabolicRate, ThermalToleranceWidth, CaloricEfficiency, PainSensitivity, ConformityWeight
    private static readonly int[] ElfTraits = { 1, 2, 0, 7, 4 };                // BodyMassIndex, LegLengthRatio, Stature, Vigilance, LifespanYears
    private static readonly int[] LizardTraits = { 0 };                         // BodySize (factor on the spawn value)

    /// <summary>
    /// One header line, then one line per population. Plain text, no markup. <paramref name="populationUse"/> (optional,
    /// one entry per population) tells the player what the game does with each population, for example which
    /// individuals spawn from it.
    /// </summary>
    public static string[] BuildLines(LineageEvolutionEngine engine, string[]? populationUse = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        var lines = new List<string>(engine.PopulationCount + 1)
        {
            string.Create(CultureInfo.InvariantCulture,
                $"Evolution over {engine.YearsEvolved:F0} years, {engine.PopulationCount} populations (trait: ancestral -> evolved)")
        };

        var sb = new StringBuilder();
        for (int p = 0; p < engine.PopulationCount; p++)
        {
            LineagePopulationSpec spec = engine.GetSpec(p);
            int[] traits = spec.Species switch
            {
                LineageSpecies.Dwarf => DwarfTraits,
                LineageSpecies.Elf => ElfTraits,
                _ => LizardTraits
            };
            string[] names = LineageEvolutionEngine.GeneNames[(int)spec.Species];
            sb.Clear();
            sb.Append(CultureInfo.InvariantCulture,
                $"{spec.Name} ({spec.Environment.TemperatureK - 273.15f:F1} C, {spec.Environment.AltitudeM:F0} m, N {engine.GetEffectiveSize(p)}): {engine.GetGenerations(p)} generations of {engine.GenerationYears(p):F0} years |");
            foreach (int g in traits)
            {
                float ancestral = engine.ExpressTrait(spec.Species, g, engine.GetAncestralMean(spec.Species, g));
                float evolved = engine.ExpressTrait(spec.Species, g, engine.GetMean(p, g));
                sb.Append(CultureInfo.InvariantCulture, $" {names[g]} {ancestral:0.###} -> {evolved:0.###} ({Percent(ancestral, evolved)});");
            }

            int shown = 0;
            for (int l = 0; l < LineageEvolutionEngine.AtavismLoci; l++)
            {
                float f = engine.GetAtavismFrequency(p, l);
                if (f < ReportedAtavismFrequency) continue;
                sb.Append(shown == 0 ? " atavisms:" : ",");
                sb.Append(CultureInfo.InvariantCulture, $" {(AtavisticPhenotypeFlags)(1UL << l)} {f * 100.0f:F1}%");
                shown++;
            }
            if (shown == 0) sb.Append(" no atavism above 1%");
            if (populationUse != null && p < populationUse.Length && !string.IsNullOrEmpty(populationUse[p]))
            {
                sb.Append(" | ").Append(populationUse[p]);
            }
            lines.Add(sb.ToString());
        }

        return lines.ToArray();
    }

    private static string Percent(float ancestral, float evolved)
    {
        if (MathF.Abs(ancestral) < 1e-6f) return "n/a";
        float change = (evolved - ancestral) / MathF.Abs(ancestral) * 100.0f;
        return string.Create(CultureInfo.InvariantCulture, $"{change:+0.0;-0.0;0.0}%");
    }
}
