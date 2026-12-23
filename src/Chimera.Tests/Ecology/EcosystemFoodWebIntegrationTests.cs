using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Memory;
using Chimera.Core.Ecology.Shelter;
using Xunit;

namespace Chimera.Tests.Ecology;

public sealed class EcosystemFoodWebIntegrationTests
{
    [Fact]
    public void EcosystemSimulation_StepsFoodWebAndAbstractCreaturesDeterministically()
    {
        var sim = new EcosystemSimulation(deterministicSeed: 12345);
        sim.FoodWeb.AddNode(new TrophicBiomassNode("GlowShroom", TrophicLevel.PrimaryProducer, 400f, 1000f, 0.5f, 400f, 0.08f));
        sim.FoodWeb.AddNode(new TrophicBiomassNode("CaveBeetle", TrophicLevel.PrimaryConsumer, 120f, 400f, 2.0f, 1200f, 0.04f));
        sim.FoodWeb.AddPredationLink("CaveBeetle", "GlowShroom", 1.0f, 0.05f);

        var den = new ShelterDen("DEN_1", "ROOM_1", new Vector3(0, 64, 0), maxCapacity: 4);
        var lineage = new LineageNode("DEN_1");
        lineage.AddTier("CaveBeetle", 1.0f, 0);
        sim.RegisterDen(den, lineage);
        sim.SetRoomPreference("ROOM_1", RoomPreference.Like);
        sim.RegisterTerritory(new TerritoryZone("c1", new Vector3(0, 64, 0), 20f));

        var creature = new AbstractCreature(
            "c1",
            "CaveBeetle",
            TrophicLevel.PrimaryConsumer,
            "DEN_1",
            "ROOM_1",
            new CreaturePersonality(bravery: 0.4f),
            startsInDen: false);
        sim.RegisterCreature(creature);

        for (ulong s = 1; s <= 60; s++)
        {
            sim.StepSimulationTick(s);
        }

        for (ulong m = 1; m <= 5; m++)
        {
            sim.StepMacroTick(m);
        }

        Assert.True(sim.FoodWeb.Nodes["GlowShroom"].CurrentBiomass > 0f);
        Assert.True(sim.FoodWeb.Nodes["CaveBeetle"].CurrentBiomass > 0f);
        Assert.Equal("CaveBeetle", sim.Lineages["DEN_1"].GetCurrentSpecies());
        Assert.InRange(sim.FoodWeb.CalculateStarvationPressure("CaveBeetle"), 0f, 1f);
    }
}
