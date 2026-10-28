using System;
using System.Collections.Generic;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;

namespace Chimera.Staging.RainWorldEcology.FoodWeb;

/// <summary>
/// Autonomous off-screen food web ecosystem orchestrator.
/// Simulates room topologies, macro-migration probabilities, Lindeman energy transfer cascades,
/// and lineage evolution across cycles in discrete steps.
/// </summary>
public sealed class AutonomousOffscreenEcosystem
{
    public sealed class MacroRoom
    {
        public int RoomId { get; }
        public string Name { get; }
        public List<int> ConnectedRoomIds { get; } = new();
        public List<TrophicBiomassRegister> BiomassRegisters { get; } = new();
        public List<OffscreenCreature> Inhabitants { get; } = new();

        public MacroRoom(int roomId, string name)
        {
            RoomId = roomId;
            Name = name;
        }
    }

    public sealed class OffscreenCreature
    {
        public ulong EntityId { get; }
        public byte SpeciesId { get; }
        public TrophicLevel Level { get; }
        public float MassKg { get; set; }
        public float CaloricSatisfaction { get; set; } = 1.0f;
        public float HealthRatio { get; set; } = 1.0f;
        public int CurrentRoomId { get; set; }
        public int HomeDenId { get; set; }
        public bool IsInDen { get; set; }
        public bool IsAlive => HealthRatio > 0.0f;

        public OffscreenCreature(ulong entityId, byte speciesId, TrophicLevel level, float massKg, int startingRoomId, int homeDenId)
        {
            EntityId = entityId;
            SpeciesId = speciesId;
            Level = level;
            MassKg = MathF.Max(0.5f, massKg);
            CurrentRoomId = startingRoomId;
            HomeDenId = homeDenId;
            IsInDen = true;
        }
    }

    public readonly record struct LineageTransition(byte PredecessorSpecies, byte SuccessorSpecies, float TransitionProbability);

    private readonly Dictionary<int, MacroRoom> _rooms = new();
    private readonly List<OffscreenCreature> _allCreatures = new();
    private readonly List<LineageTransition> _lineageTransitions = new();
    private ulong _nextCreatureId = 1000;

    public IReadOnlyDictionary<int, MacroRoom> Rooms => _rooms;
    public IReadOnlyList<OffscreenCreature> Creatures => _allCreatures;

    public void AddRoom(MacroRoom room)
    {
        _rooms[room.RoomId] = room;
    }

    public void ConnectRooms(int roomA, int roomB)
    {
        if (_rooms.TryGetValue(roomA, out var a) && !a.ConnectedRoomIds.Contains(roomB))
        {
            a.ConnectedRoomIds.Add(roomB);
        }
        if (_rooms.TryGetValue(roomB, out var b) && !b.ConnectedRoomIds.Contains(roomA))
        {
            b.ConnectedRoomIds.Add(roomA);
        }
    }

    public void AddCreature(OffscreenCreature creature)
    {
        _allCreatures.Add(creature);
        if (_rooms.TryGetValue(creature.CurrentRoomId, out var room))
        {
            room.Inhabitants.Add(creature);
        }
    }

    public void RegisterLineageTransition(byte predecessor, byte successor, float probability)
    {
        _lineageTransitions.Add(new LineageTransition(predecessor, successor, Math.Clamp(probability, 0.0f, 1.0f)));
    }

    /// <summary>
    /// Discrete 1 Hz macro-simulation step:
    /// 1. Primary producers grow logistically.
    /// 2. Offscreen creatures consume local room biomass according to trophic hierarchy.
    /// 3. Starvation culls undernourished creatures.
    /// 4. Lineage engine triggers evolutionary replacement on death.
    /// 5. Wandering creatures evaluate migration to connected rooms.
    /// </summary>
    public void StepMacroTick(float seasonalScarcityFactor, Random rng)
    {
        // 1. Step biomass growth in all rooms
        foreach (var room in _rooms.Values)
        {
            for (int i = 0; i < room.BiomassRegisters.Count; i++)
            {
                var reg = room.BiomassRegisters[i];
                reg.StepLogisticGrowth(seasonalScarcityFactor);
                reg.StepMetabolicBurn();
                room.BiomassRegisters[i] = reg;
            }
        }

        // 2. Creature feeding and migration
        for (int cIndex = _allCreatures.Count - 1; cIndex >= 0; cIndex--)
        {
            var creature = _allCreatures[cIndex];
            if (!creature.IsAlive) continue;

            if (!_rooms.TryGetValue(creature.CurrentRoomId, out var room)) continue;

            // Metabolic consumption (Kleiber's 3/4 power)
            float metabolicBurn = 0.005f * MathF.Pow(creature.MassKg, 0.75f);
            creature.CaloricSatisfaction = MathF.Max(0.0f, creature.CaloricSatisfaction - metabolicBurn);

            // Attempt feeding in local room
            if (creature.CaloricSatisfaction < 0.8f && !creature.IsInDen)
            {
                TrophicLevel targetTier = creature.Level switch
                {
                    TrophicLevel.PrimaryConsumer => TrophicLevel.PrimaryProducer,
                    TrophicLevel.SecondaryConsumer => TrophicLevel.PrimaryConsumer,
                    TrophicLevel.ApexPredator => TrophicLevel.SecondaryConsumer,
                    TrophicLevel.Scavenger => TrophicLevel.PrimaryConsumer,
                    _ => TrophicLevel.PrimaryProducer
                };

                for (int b = 0; b < room.BiomassRegisters.Count; b++)
                {
                    var reg = room.BiomassRegisters[b];
                    if (reg.Level == targetTier && reg.CurrentBiomass > 0.1f)
                    {
                        float requestedBiomass = creature.MassKg * 0.05f;
                        float harvested = reg.HarvestBiomass(requestedBiomass);
                        room.BiomassRegisters[b] = reg;

                        creature.CaloricSatisfaction = MathF.Min(1.0f, creature.CaloricSatisfaction + (harvested / requestedBiomass));
                        break;
                    }
                }
            }

            // Starvation damage
            if (creature.CaloricSatisfaction <= 0.0f)
            {
                creature.HealthRatio = MathF.Max(0.0f, creature.HealthRatio - 0.05f);
                if (creature.HealthRatio <= 0.0f)
                {
                    // Death & Lineage roll
                    ResolveDeathAndLineage(creature, room, rng);
                    continue;
                }
            }
            else
            {
                creature.HealthRatio = MathF.Min(1.0f, creature.HealthRatio + 0.01f);
            }

            // Room migration evaluation (10% chance per second when not in den)
            if (!creature.IsInDen && room.ConnectedRoomIds.Count > 0 && rng.NextDouble() < 0.10)
            {
                int targetRoomId = room.ConnectedRoomIds[rng.Next(room.ConnectedRoomIds.Count)];
                if (_rooms.TryGetValue(targetRoomId, out var nextRoom))
                {
                    room.Inhabitants.Remove(creature);
                    creature.CurrentRoomId = targetRoomId;
                    nextRoom.Inhabitants.Add(creature);
                }
            }
        }
    }

    private void ResolveDeathAndLineage(OffscreenCreature deadCreature, MacroRoom room, Random rng)
    {
        room.Inhabitants.Remove(deadCreature);
        _allCreatures.Remove(deadCreature);

        // Check if lineage replacement exists
        for (int i = 0; i < _lineageTransitions.Count; i++)
        {
            var transition = _lineageTransitions[i];
            if (transition.PredecessorSpecies == deadCreature.SpeciesId && rng.NextDouble() < transition.TransitionProbability)
            {
                // Spawn evolved successor in the same home den
                var successor = new OffscreenCreature(
                    _nextCreatureId++,
                    transition.SuccessorSpecies,
                    deadCreature.Level,
                    deadCreature.MassKg * 1.2f,
                    deadCreature.HomeDenId,
                    deadCreature.HomeDenId);

                AddCreature(successor);
                break;
            }
        }
    }
}
