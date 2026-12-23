using System;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Memory;
using Chimera.Core.Ecology.Shelter;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Wires <see cref="EcosystemSimulation"/>, <see cref="FoodWebEcosystem"/>,
/// <see cref="TrophicBiomassNode"/>, <see cref="AbstractCreature"/>, <see cref="LineageNode"/>,
/// <see cref="RoomPreference"/>, and <see cref="TerritoryZone"/> into MainWorld's 1Hz/Macro loop and <c>/foodweb</c>.
/// </summary>
public partial class MainWorld
{
    private EcosystemSimulation? _ecosystemSim;

    private void InitializeEcosystemFoodWeb(int playerBaseX, int playerBaseZ)
    {
        _ecosystemSim = new EcosystemSimulation(deterministicSeed: unchecked((int)_config.Seed));

        _ecosystemSim.FoodWeb.AddNode(new TrophicBiomassNode("GlowShroom", TrophicLevel.PrimaryProducer, 500f, 1000f, 0.5f, 400f, 0.08f));
        _ecosystemSim.FoodWeb.AddNode(new TrophicBiomassNode("CaveBeetle", TrophicLevel.PrimaryConsumer, 150f, 400f, 2.0f, 1200f, 0.04f));
        _ecosystemSim.FoodWeb.AddNode(new TrophicBiomassNode("RedLizard", TrophicLevel.ApexPredator, 80f, 200f, 45.0f, 2200f, 0.02f));

        _ecosystemSim.FoodWeb.AddPredationLink("CaveBeetle", "GlowShroom", 1.0f, 0.06f);
        _ecosystemSim.FoodWeb.AddPredationLink("RedLizard", "CaveBeetle", 1.0f, 0.05f);

        int ecoY = (_stratigraphy?.GetSurfaceElevation(playerBaseX + 10, playerBaseZ - 6) ?? 64) + 1;
        var denPos = new SVector3(playerBaseX + 10, ecoY, playerBaseZ - 6);

        var den = new ShelterDen("DEN_CAVERN_ALPHA", "ROOM_CAVERN_MAIN", denPos, maxCapacity: 4);
        var lineage = new LineageNode("DEN_CAVERN_ALPHA");
        lineage.AddTier("RedLizard", 0.7f, 0);
        lineage.AddTier("CyanLizard", 0.3f, 1);

        _ecosystemSim.RegisterDen(den, lineage);
        _ecosystemSim.SetRoomPreference("ROOM_CAVERN_MAIN", RoomPreference.Like);
        _ecosystemSim.RegisterTerritory(new TerritoryZone("lizard_alpha", denPos, coreRadiusMeters: 24.0f));

        _ecosystemSim.RegisterCreature(new AbstractCreature(
            "lizard_alpha",
            "RedLizard",
            TrophicLevel.ApexPredator,
            "DEN_CAVERN_ALPHA",
            "ROOM_CAVERN_MAIN",
            new CreaturePersonality(bravery: 0.85f, dominance: 0.8f, aggression: 0.9f),
            bodySize: 1.3f,
            metabolicRate: 1.0f,
            startsInDen: false));

        _ecosystemSim.RegisterCreature(new AbstractCreature(
            "beetle_forager",
            "CaveBeetle",
            TrophicLevel.PrimaryConsumer,
            "DEN_CAVERN_ALPHA",
            "ROOM_CAVERN_MAIN",
            new CreaturePersonality(bravery: 0.25f, nervous: 0.75f, aggression: 0.1f),
            bodySize: 0.5f,
            metabolicRate: 1.1f,
            startsInDen: false));
    }

    private void StepEcosystemFoodWeb(ulong microTick)
    {
        if (_ecosystemSim == null) return;

        if (microTick % 60 == 0)
        {
            _ecosystemSim.StepSimulationTick(microTick / 60);
        }

        if (microTick > 0 && microTick % 3600 == 0)
        {
            _ecosystemSim.StepMacroTick(microTick / 3600);
        }
    }

    private bool TryHandleFoodWebCommand(string[] parts)
    {
        if (_ecosystemSim == null)
        {
            _commandChat?.AddLogMessage("[color=#ff8a65]FoodWeb ecosystem not initialized.[/color]");
            return true;
        }

        if (parts.Length >= 2 && parts[1].Equals("step", StringComparison.OrdinalIgnoreCase))
        {
            _ecosystemSim.StepMacroTick((ulong)Math.Max(1, _ecosystemSim.Creatures.Count));
        }

        _commandChat?.AddLogMessage(
            $"[color=#81c784]🌿 Ecosystem FoodWeb (/foodweb):[/color] " +
            $"Creatures={_ecosystemSim.Creatures.Count}, Dens={_ecosystemSim.Dens.Count}, " +
            $"Territories={_ecosystemSim.Territories.Count}, Phase={_ecosystemSim.HazardCycle.CurrentPhase}");

        foreach (var kvp in _ecosystemSim.FoodWeb.Nodes)
        {
            var n = kvp.Value;
            float starve = _ecosystemSim.FoodWeb.CalculateStarvationPressure(n.SpeciesId);
            _commandChat?.AddLogMessage(
                $"  [color=#a5d6a7]{n.SpeciesId}[/color] ({n.Level}): Biomass={n.CurrentBiomass:F1}/{n.CarryingCapacityBiomass:F0}kg | Pop~{n.EstimatedPopulation} | Starve={starve:P0}");
        }

        return true;
    }
}
