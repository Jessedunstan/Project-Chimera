using System;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Memory;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.WorldGen;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Wires <see cref="EcosystemSimulation"/>, <see cref="FoodWebEcosystem"/>,
/// <see cref="TrophicBiomassNode"/>, <see cref="AbstractCreature"/>, <see cref="LineageNode"/>,
/// <see cref="RoomPreference"/>, <see cref="TerritoryZone"/>,
/// <see cref="AutonomousOffscreenEcosystem"/>, <see cref="SwarmDepletionTracker"/>,
/// <see cref="TrophicBiomassRegister"/>, <see cref="TerritoryDisputeResolver"/>,
/// and <see cref="LandmarkDeClusteringEngine"/> into MainWorld's 1Hz/Macro loop and <c>/foodweb</c>.
/// </summary>
public partial class MainWorld
{
    private EcosystemSimulation? _ecosystemSim;
    private AutonomousOffscreenEcosystem? _offscreenEcosystem;
    private SwarmDepletionTracker? _cavernSwarmTracker;
    private Random? _offscreenEcoRng;
    private TerritoryZone? _alphaLizardTerritory;
    private TerritoryDisputeResolver.DisputeResult _lastTerritoryDispute;
    private int _landmarkRelaxAdjustments;

    private void InitializeEcosystemFoodWeb(int playerBaseX, int playerBaseZ)
    {
        _ecosystemSim = new EcosystemSimulation(deterministicSeed: unchecked((int)_config.Seed));
        _offscreenEcoRng = new(unchecked((int)_config.Seed ^ 0x4E11));

        _ecosystemSim.FoodWeb.AddNode(new TrophicBiomassNode("GlowShroom", TrophicLevel.PrimaryProducer, 500f, 1000f, 0.5f, 400f, 0.08f));
        _ecosystemSim.FoodWeb.AddNode(new TrophicBiomassNode("CaveBeetle", TrophicLevel.PrimaryConsumer, 150f, 400f, 2.0f, 1200f, 0.04f));
        _ecosystemSim.FoodWeb.AddNode(new TrophicBiomassNode("RedLizard", TrophicLevel.ApexPredator, 80f, 200f, 45.0f, 2200f, 0.02f));

        _ecosystemSim.FoodWeb.AddPredationLink("CaveBeetle", "GlowShroom", 1.0f, 0.06f);
        _ecosystemSim.FoodWeb.AddPredationLink("RedLizard", "CaveBeetle", 1.0f, 0.05f);

        int ecoY = (_stratigraphy?.GetSurfaceElevation(playerBaseX + 10, playerBaseZ - 6) ?? 64) + 1;
        Span<LandmarkAnchorRecord> anchors = stackalloc LandmarkAnchorRecord[3];
        anchors[0] = new LandmarkAnchorRecord { Position = new SVector3(playerBaseX, ecoY, playerBaseZ), MinRadiusM = 8f, LayerIndex = 0, IsPinned = 1 };
        anchors[1] = new LandmarkAnchorRecord { Position = new SVector3(playerBaseX + 10, ecoY, playerBaseZ - 6), MinRadiusM = 14f, LayerIndex = 0, IsPinned = 0 };
        anchors[2] = new LandmarkAnchorRecord { Position = new SVector3(playerBaseX - 10, ecoY, playerBaseZ + 8), MinRadiusM = 14f, LayerIndex = 0, IsPinned = 0 };
        _landmarkRelaxAdjustments = LandmarkDeClusteringEngine.RelaxLandmarkAnchors(anchors, minSeparationMeters: 14.0f);

        var denPos = anchors[1].Position;

        var den = new ShelterDen("DEN_CAVERN_ALPHA", "ROOM_CAVERN_MAIN", denPos, maxCapacity: 4);
        var lineage = new LineageNode("DEN_CAVERN_ALPHA");
        lineage.AddTier("RedLizard", 0.7f, 0);
        lineage.AddTier("CyanLizard", 0.3f, 1);

        _ecosystemSim.RegisterDen(den, lineage);
        _ecosystemSim.SetRoomPreference("ROOM_CAVERN_MAIN", RoomPreference.Like);
        _alphaLizardTerritory = new TerritoryZone("lizard_alpha", denPos, coreRadiusMeters: 24.0f);
        _ecosystemSim.RegisterTerritory(_alphaLizardTerritory);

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

        // AutonomousOffscreenEcosystem + TrophicBiomassRegister + SwarmDepletionTracker
        _offscreenEcosystem = new AutonomousOffscreenEcosystem();
        var mainRoom = new AutonomousOffscreenEcosystem.MacroRoom(1, "ROOM_CAVERN_MAIN");
        mainRoom.BiomassRegisters.Add(new TrophicBiomassRegister(1, TrophicLevel.PrimaryProducer, 450f, 900f));
        mainRoom.BiomassRegisters.Add(new TrophicBiomassRegister(2, TrophicLevel.PrimaryConsumer, 120f, 350f));
        var deepRoom = new AutonomousOffscreenEcosystem.MacroRoom(2, "ROOM_SUNKEN_SEA");
        deepRoom.BiomassRegisters.Add(new TrophicBiomassRegister(1, TrophicLevel.PrimaryProducer, 300f, 800f));
        _offscreenEcosystem.AddRoom(mainRoom);
        _offscreenEcosystem.AddRoom(deepRoom);
        _offscreenEcosystem.ConnectRooms(1, 2);
        _offscreenEcosystem.RegisterLineageTransition(2, 3, 0.15f);
        _offscreenEcosystem.AddCreature(new AutonomousOffscreenEcosystem.OffscreenCreature(1001, 2, TrophicLevel.PrimaryConsumer, 8.0f, 1, 1));
        _offscreenEcosystem.AddCreature(new AutonomousOffscreenEcosystem.OffscreenCreature(1002, 3, TrophicLevel.ApexPredator, 42.0f, 1, 1));

        _cavernSwarmTracker = new SwarmDepletionTracker(maxCapacity: 7);
    }

    private void StepEcosystemFoodWeb(ulong microTick)
    {
        if (_ecosystemSim == null) return;

        if (microTick % 60 == 0)
        {
            _ecosystemSim.StepSimulationTick(microTick / 60);

            if (_alphaLizardTerritory != null)
            {
                var disputeInput = new TerritoryDisputeResolver.DisputeInput(
                    ResidentMassKg: 45f,
                    IntruderMassKg: 70f,
                    ResidentPersonality: new CreaturePersonality(bravery: 0.85f, dominance: 0.8f, aggression: 0.9f),
                    IntruderPersonality: new CreaturePersonality(bravery: 0.7f, dominance: 0.6f, aggression: 0.4f),
                    ResidentFamiliarity: 0.9f,
                    ResidentHealthRatio: 1.0f,
                    IntruderHealthRatio: 1.0f,
                    IntruderFearOfResident: 0.25f);
                _lastTerritoryDispute = TerritoryDisputeResolver.ResolveDispute(_alphaLizardTerritory, _heroKinematicBody.Position, in disputeInput);
            }
        }

        if (microTick > 0 && microTick % 3600 == 0)
        {
            ulong macroTick = microTick / 3600;
            _ecosystemSim.StepMacroTick(macroTick);
            if (_offscreenEcosystem != null)
            {
                _offscreenEcosystem.StepMacroTick(seasonalScarcityFactor: 0.1f, macroTick);
            }
            _cavernSwarmTracker?.StepCycleRecovery();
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
            ulong macroTick = (ulong)Math.Max(1, _ecosystemSim.Creatures.Count);
            _ecosystemSim.StepMacroTick(macroTick);
            if (_offscreenEcosystem != null)
            {
                _offscreenEcosystem.StepMacroTick(0.1f, macroTick);
            }
            _cavernSwarmTracker?.StepCycleRecovery();
        }
        else if (parts.Length >= 2 && parts[1].Equals("harvest", StringComparison.OrdinalIgnoreCase) && _cavernSwarmTracker != null && _offscreenEcoRng != null)
        {
            int taken = _cavernSwarmTracker.Harvest(2, _offscreenEcoRng);
            _commandChat?.AddLogMessage($"[color=#a5d6a7]🦇 Harvested {taken} from cavern swarm (Remaining={_cavernSwarmTracker.CurrentCount}/{_cavernSwarmTracker.MaxSwarmCapacity}, Depleted={_cavernSwarmTracker.IsDepleted}).[/color]");
        }

        _commandChat?.AddLogMessage(
            $"[color=#81c784]🌿 Ecosystem FoodWeb (/foodweb):[/color] " +
            $"Creatures={_ecosystemSim.Creatures.Count}, Dens={_ecosystemSim.Dens.Count}, " +
            $"Territories={_ecosystemSim.Territories.Count}, Phase={_ecosystemSim.HazardCycle.CurrentPhase}, " +
            $"OffscreenRooms={_offscreenEcosystem?.Rooms.Count ?? 0}, Swarm={_cavernSwarmTracker?.CurrentCount ?? 0}/{_cavernSwarmTracker?.MaxSwarmCapacity ?? 0}, " +
            $"Dispute={_lastTerritoryDispute.Outcome}, LandmarkRelax={_landmarkRelaxAdjustments}");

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
