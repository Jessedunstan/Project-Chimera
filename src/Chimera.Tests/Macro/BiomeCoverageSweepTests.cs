using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Biomes;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>Sprint 2 (DO ALL): biome parity + reachability sweep across a wide seeded landscape.</summary>
public sealed class BiomeCoverageSweepTests
{
    private readonly ITestOutputHelper _out;
    public BiomeCoverageSweepTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void Registry_Contains_AllRequestedBiomeFamilies()
    {
        BiomeId[] required =
        {
            BiomeId.Ocean, BiomeId.DeepOcean, BiomeId.FrozenOcean, BiomeId.Beach, BiomeId.StonyShore,
            BiomeId.WindsweptHills, BiomeId.FrozenPeaks, BiomeId.IceSpikes, BiomeId.CherryGrove,
            BiomeId.Meadow, BiomeId.FlowerForest, BiomeId.BambooJungle, BiomeId.OldGrowthTaiga,
            BiomeId.DfShrubland, BiomeId.DfGrassland, BiomeId.DfRockyWasteland, BiomeId.DfMarsh,
            BiomeId.PandoraFloatingIslands, BiomeId.GiantRedwoodCanopyGrove,
            BiomeId.SubterraneanLushCaves, BiomeId.SubterraneanDripstoneCaverns, BiomeId.SubterraneanCrystalGrotto
        };

        foreach (var id in required)
        {
            ref readonly var def = ref BiomeRegistry.Get(id);
            Assert.Equal(id, def.Id);
            Assert.False(string.IsNullOrWhiteSpace(def.Name));
        }
    }

    [Fact]
    public void SurfaceSweep_ReachesMostSurfaceBiomes_AcrossSeeds()
    {
        var seen = new HashSet<BiomeId>();
        ulong[] seeds = { 1337UL, 42UL, 9001UL };
        foreach (ulong seed in seeds)
        {
            for (int x = -40000; x <= 40000; x += 400)
            {
                for (int z = -40000; z <= 40000; z += 400)
                {
                    seen.Add(ContinuousBiomeBlender.GetBiomeAt(seed, x, z));
                }
            }
        }

        _out.WriteLine($"Distinct surface biomes reached: {seen.Count}");
        foreach (var b in seen) _out.WriteLine(b.ToString());
        foreach (var must in new[] { BiomeId.Desert, BiomeId.FrozenPeaks, BiomeId.DfMarsh, BiomeId.MangroveSwamp })
        {
            Assert.Contains(must, seen);
        }
        Assert.True(seen.Count >= 30, $"Only {seen.Count} surface biomes reachable.");
    }
}
