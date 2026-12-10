using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Micro.Races;

namespace Chimera.Core.Macro.Evolution;

/// <summary>
/// Places the lineage populations of a world from the seed and reads their environment from the Core climate:
/// the dwarf holds on a seeded ring around the shelter (the first hold is the shelter), and the elves at the heart
/// tree of their grove. Positions come from the seed and <c>GetSurfaceElevation</c>; nothing is a fixed place.
/// </summary>
public static class LineagePopulationPlanner
{
    private const ulong HoldSalt = 0x484F4C4453454544UL; // "HOLDSEED": separates the hold positions from other seeded streams
    private const float TwoPi = 2.0f * MathF.PI;

    /// <summary>Environment of a surface point from the Core climate models.</summary>
    public static LineageEnvironment SampleEnvironment(ulong worldSeed, float x, float surfaceY, float z, float seaLevelY, in AlpineClimateSettings climate)
    {
        float temperature = AlpineSurfaceClimate.SurfaceTemperatureK(worldSeed, x, surfaceY, z, seaLevelY, in climate);
        float altitude = MathF.Max(surfaceY - seaLevelY, 0.0f) * climate.AltitudeExaggeration;
        float frostHazard = AlpineSurfaceClimate.FrostIndex01(temperature, in climate);
        float food = 1.0f - AlpineSurfaceClimate.SteppeAridity01(worldSeed, x, z);
        return new LineageEnvironment(temperature, altitude, frostHazard, food);
    }

    /// <summary>
    /// Builds the population list. Pass <paramref name="elfGroveX"/> as NaN when the world has no elf grove, and
    /// <paramref name="lizardX"/> as NaN when the world has no cavern lizard.
    /// </summary>
    public static LineagePopulationSpec[] Plan(
        ulong worldSeed,
        GeologicalStratigraphyGenerator stratigraphy,
        float seaLevelY,
        in AlpineClimateSettings climate,
        in LineageEvolutionSettings settings,
        float shelterX,
        float shelterZ,
        float elfGroveX,
        float elfGroveZ,
        float lizardX = float.NaN,
        float lizardZ = float.NaN)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        var list = new List<LineagePopulationSpec>();
        int size = Math.Max(1, (int)MathF.Round(settings.EffectivePopulation));
        int holds = Math.Max(1, settings.DwarfHoldCount);

        for (int h = 0; h < holds; h++)
        {
            float x = shelterX;
            float z = shelterZ;
            if (h > 0)
            {
                ulong prng = ElvenGenome.Mix(worldSeed ^ HoldSalt, (ulong)h);
                float angle = ((h - 1) + ElvenGenome.NextFloat01(ref prng)) * TwoPi / (holds - 1);
                float radius = settings.DwarfHoldRingRadiusM * (0.5f + (0.5f * ElvenGenome.NextFloat01(ref prng)));
                x += radius * MathF.Cos(angle);
                z += radius * MathF.Sin(angle);
            }

            float y = stratigraphy.GetSurfaceElevation((int)MathF.Round(x), (int)MathF.Round(z));
            string name = h == 0 ? "Dwarves of the shelter" : $"Dwarf hold {h}";
            list.Add(new LineagePopulationSpec(name, LineageSpecies.Dwarf, SampleEnvironment(worldSeed, x, y, z, seaLevelY, in climate), x, z, size));
        }

        if (!float.IsNaN(elfGroveX))
        {
            float y = stratigraphy.GetSurfaceElevation((int)MathF.Round(elfGroveX), (int)MathF.Round(elfGroveZ));
            list.Add(new LineagePopulationSpec("Elves of the redwood grove", LineageSpecies.Elf,
                SampleEnvironment(worldSeed, elfGroveX, y, elfGroveZ, seaLevelY, in climate), elfGroveX, elfGroveZ, size));
        }

        if (!float.IsNaN(lizardX))
        {
            float y = stratigraphy.GetSurfaceElevation((int)MathF.Round(lizardX), (int)MathF.Round(lizardZ));
            list.Add(new LineagePopulationSpec("White Lizards", LineageSpecies.CavernLizard,
                SampleEnvironment(worldSeed, lizardX, y, lizardZ, seaLevelY, in climate), lizardX, lizardZ, size));
        }

        return list.ToArray();
    }

    /// <summary>Index of the first population of a species, or -1.</summary>
    public static int FindFirst(LineagePopulationSpec[] populations, LineageSpecies species)
    {
        ArgumentNullException.ThrowIfNull(populations);
        for (int i = 0; i < populations.Length; i++)
        {
            if (populations[i].Species == species) return i;
        }
        return -1;
    }
}
