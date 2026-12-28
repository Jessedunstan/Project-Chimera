using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Simulation;

namespace Chimera.Core.Ecology.FoodWeb;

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
        public Vector3 CentroidWorld { get; set; }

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

    public const int MaxRooms = UnifiedPotentialField.DefaultMaxRooms;

    private readonly ContiguousBuffer<RoomCentroidNode> _roomCentroids = new(MaxRooms);
    private readonly MacroRoom?[] _roomHandles = new MacroRoom?[MaxRooms];
    private readonly RoomReadOnlyMap _roomsView;
    private readonly List<OffscreenCreature> _allCreatures = new();
    private readonly List<LineageTransition> _lineageTransitions = new();
    private ulong _nextCreatureId = 1000;
    private UnifiedPotentialField? _unifiedField;
    private ulong _fallbackMicroTickIndex;
    private ulong _lastSyncedUnifiedTick;

    public AutonomousOffscreenEcosystem()
    {
        _roomsView = new RoomReadOnlyMap(this);
    }

    public IReadOnlyDictionary<int, MacroRoom> Rooms => _roomsView;
    public IReadOnlyList<OffscreenCreature> Creatures => _allCreatures;
    public UnifiedPotentialField? UnifiedField => _unifiedField;
    public int RoomCount => _roomCentroids.Count;
    public ReadOnlySpan<RoomCentroidNode> RoomCentroids => _roomCentroids.AsReadOnlySpan();

    /// <summary>
    /// Attaches a <see cref="UnifiedPotentialField"/> and binds existing room topologies and biomass registers
    /// to <see cref="RoomCentroidNode"/> / <see cref="RoomFluxEdge"/> slots (0B steady-state GC).
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? field)
    {
        _unifiedField = field;
        if (field == null) return;

        for (int i = 0; i < _roomCentroids.Count; i++)
        {
            if (_roomHandles[i] is MacroRoom room)
            {
                SyncRoomToUnifiedField(room, detritusDeltaKg: 0.0f);
            }
        }

        for (int i = 0; i < _roomCentroids.Count; i++)
        {
            if (_roomHandles[i] is MacroRoom room)
            {
                for (int c = 0; c < room.ConnectedRoomIds.Count; c++)
                {
                    field.EnsureRoomEdge(room.RoomId, room.ConnectedRoomIds[c]);
                }
            }
        }

        _lastSyncedUnifiedTick = field.CurrentMicroTick;
    }

    public bool TryGetRoom(int roomId, out MacroRoom room)
    {
        int idx = FindRoomSlot(roomId);
        if (idx >= 0 && _roomHandles[idx] is MacroRoom found)
        {
            room = found;
            return true;
        }
        room = null!;
        return false;
    }

    public MacroRoom? GetRoomAt(int index)
    {
        if ((uint)index >= (uint)_roomCentroids.Count) return null;
        return _roomHandles[index];
    }

    public void AddRoom(MacroRoom room)
    {
        ArgumentNullException.ThrowIfNull(room);

        int existingIdx = FindRoomSlot(room.RoomId);
        RoomCentroidNode centroid = new()
        {
            RoomId = room.RoomId,
            CentroidWorld = room.CentroidWorld,
            CarryingCapacityKg = 100.0f,
            MeanTemperatureKelvin = UnifiedCellState.DefaultTemperatureKelvin,
            MeanMoisture01 = 0.5f,
            IsActive = 1
        };

        if (existingIdx >= 0)
        {
            _roomCentroids[existingIdx] = centroid;
            _roomHandles[existingIdx] = room;
        }
        else
        {
            if (_roomCentroids.Count >= MaxRooms)
            {
                throw new InvalidOperationException($"AutonomousOffscreenEcosystem room capacity of {MaxRooms} exceeded.");
            }
            int slot = _roomCentroids.Count;
            _roomCentroids.Add(in centroid);
            _roomHandles[slot] = room;
        }

        if (_unifiedField != null)
        {
            SyncRoomToUnifiedField(room, detritusDeltaKg: 0.0f);
        }
    }

    public void ConnectRooms(int roomA, int roomB)
    {
        if (TryGetRoom(roomA, out var a) && !a.ConnectedRoomIds.Contains(roomB))
        {
            a.ConnectedRoomIds.Add(roomB);
        }
        if (TryGetRoom(roomB, out var b) && !b.ConnectedRoomIds.Contains(roomA))
        {
            b.ConnectedRoomIds.Add(roomA);
        }

        if (_unifiedField != null)
        {
            if (TryGetRoom(roomA, out var roomObjA))
            {
                _unifiedField.EnsureRoomNode(roomA, roomObjA.CentroidWorld);
            }
            if (TryGetRoom(roomB, out var roomObjB))
            {
                _unifiedField.EnsureRoomNode(roomB, roomObjB.CentroidWorld);
            }
            _unifiedField.EnsureRoomEdge(roomA, roomB);
            _unifiedField.EnsureRoomEdge(roomB, roomA);
        }
    }

    public void AddCreature(OffscreenCreature creature)
    {
        _allCreatures.Add(creature);
        if (TryGetRoom(creature.CurrentRoomId, out var room))
        {
            room.Inhabitants.Add(creature);
        }
    }

    public void RegisterLineageTransition(byte predecessor, byte successor, float probability)
    {
        _lineageTransitions.Add(new LineageTransition(predecessor, successor, Math.Clamp(probability, 0.0f, 1.0f)));
    }

    /// <summary>
    /// Deterministic discrete macro-simulation step advancing internal tick counter (0B steady-state GC).
    /// </summary>
    public void StepMacroTick(float seasonalScarcityFactor = 0.0f)
    {
        StepMacroTick(seasonalScarcityFactor, _fallbackMicroTickIndex++);
    }

    /// <summary>
    /// Deterministic discrete macro-simulation step (0B steady-state GC):
    /// 1. Pulls inter-room centroid fluxes from <see cref="UnifiedPotentialField"/> when attached.
    /// 2. Primary producers grow logistically; consumers burn basal metabolic mass.
    /// 3. Offscreen creatures consume local room biomass according to trophic hierarchy.
    /// 4. Starvation culls undernourished creatures and deterministic lineage replacement rolls on death.
    /// 5. Wandering creatures evaluate migration to connected rooms via deterministic tick hashing.
    /// 6. Pushes updated room biomasses and detritus deltas back to <see cref="UnifiedPotentialField"/>.
    /// </summary>
    public void StepMacroTick(float seasonalScarcityFactor, ulong microTickIndex)
    {
        // 1. Pull centroid fluxes (if field stepped externally) and step biomass growth in all rooms
        for (int rIdx = 0; rIdx < _roomCentroids.Count; rIdx++)
        {
            MacroRoom? room = _roomHandles[rIdx];
            if (room == null) continue;

            Span<TrophicBiomassRegister> registers = CollectionsMarshal.AsSpan(room.BiomassRegisters);

            if (_unifiedField != null && _unifiedField.TryGetRoomNode(room.RoomId, out RoomCentroidNode uRoom))
            {
                if (uRoom.LastStepTick > _lastSyncedUnifiedTick)
                {
                    TrophicBiomassRegister.SyncFromUnifiedField(_unifiedField, room.RoomId, registers);
                }

                if (uRoom.AccumulatedTrophicFluxKg != 0.0f)
                {
                    float flux = uRoom.AccumulatedTrophicFluxKg;
                    uRoom.DetritusAndCarbonMassKg = MathF.Max(0.0f, uRoom.DetritusAndCarbonMassKg + flux);
                    uRoom.AccumulatedTrophicFluxKg = 0.0f;
                    _unifiedField.SetRoomNode(room.RoomId, in uRoom);
                }
            }

            float roomDetritusDelta = 0.0f;
            for (int i = 0; i < registers.Length; i++)
            {
                ref TrophicBiomassRegister reg = ref registers[i];
                reg.StepLogisticGrowth(seasonalScarcityFactor);
                float beforeBurn = reg.CurrentBiomass;
                reg.StepMetabolicBurn();
                if (reg.Level != TrophicLevel.PrimaryProducer)
                {
                    roomDetritusDelta += MathF.Max(0.0f, beforeBurn - reg.CurrentBiomass);
                }
            }

            UpdateRoomCentroidSummary(rIdx, registers);

            if (_unifiedField != null && roomDetritusDelta != 0.0f)
            {
                AccumulateRoomDetritus(room.RoomId, roomDetritusDelta);
            }
        }

        // 2. Creature feeding and migration
        for (int cIndex = _allCreatures.Count - 1; cIndex >= 0; cIndex--)
        {
            var creature = _allCreatures[cIndex];
            if (!creature.IsAlive) continue;

            if (!TryGetRoom(creature.CurrentRoomId, out var room)) continue;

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

                Span<TrophicBiomassRegister> registers = CollectionsMarshal.AsSpan(room.BiomassRegisters);
                for (int b = 0; b < registers.Length; b++)
                {
                    ref TrophicBiomassRegister reg = ref registers[b];
                    if (reg.Level == targetTier && reg.CurrentBiomass > 0.1f)
                    {
                        float requestedBiomass = creature.MassKg * 0.05f;
                        float harvested = reg.HarvestBiomass(requestedBiomass);

                        creature.CaloricSatisfaction = MathF.Min(1.0f, creature.CaloricSatisfaction + (harvested / requestedBiomass));
                        if (_unifiedField != null && harvested > 0.0f)
                        {
                            // Unassimilated foraging fraction (90% respiration/detritus) conserved into room detritus
                            AccumulateRoomDetritus(room.RoomId, harvested * 0.90f);
                        }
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
                    // Death & deterministic lineage roll
                    ResolveDeathAndLineage(creature, room, microTickIndex);
                    continue;
                }
            }
            else
            {
                creature.HealthRatio = MathF.Min(1.0f, creature.HealthRatio + 0.01f);
            }

            // Room migration evaluation (10% deterministic probability per tick when not in den)
            if (!creature.IsInDen && room.ConnectedRoomIds.Count > 0)
            {
                ulong migHash = HashDeterministic(microTickIndex, creature.EntityId, (ulong)(uint)room.RoomId);
                if (NextUnitFloat(migHash) < 0.10f)
                {
                    int connIdx = (int)((migHash >> 16) % (uint)room.ConnectedRoomIds.Count);
                    int targetRoomId = room.ConnectedRoomIds[connIdx];
                    if (TryGetRoom(targetRoomId, out var nextRoom))
                    {
                        room.Inhabitants.Remove(creature);
                        creature.CurrentRoomId = targetRoomId;
                        nextRoom.Inhabitants.Add(creature);
                    }
                }
            }
        }

        // 3. Push synchronized room biomass registers back to UnifiedPotentialField
        if (_unifiedField != null)
        {
            for (int rIdx = 0; rIdx < _roomCentroids.Count; rIdx++)
            {
                if (_roomHandles[rIdx] is MacroRoom room)
                {
                    SyncRoomToUnifiedField(room, detritusDeltaKg: 0.0f);
                }
            }
            _lastSyncedUnifiedTick = _unifiedField.CurrentMicroTick;
        }
    }

    private void ResolveDeathAndLineage(OffscreenCreature deadCreature, MacroRoom room, ulong microTickIndex)
    {
        room.Inhabitants.Remove(deadCreature);
        _allCreatures.Remove(deadCreature);

        float carrionMass = deadCreature.MassKg;
        // Check if lineage replacement exists
        for (int i = 0; i < _lineageTransitions.Count; i++)
        {
            var transition = _lineageTransitions[i];
            ulong linHash = HashDeterministic(microTickIndex, deadCreature.EntityId, 0xA5A5A5A5UL ^ (ulong)(uint)i);
            if (transition.PredecessorSpecies == deadCreature.SpeciesId && NextUnitFloat(linHash) < transition.TransitionProbability)
            {
                // Spawn evolved successor in the same home den
                float successorMass = deadCreature.MassKg * 1.2f;
                var successor = new OffscreenCreature(
                    _nextCreatureId++,
                    transition.SuccessorSpecies,
                    deadCreature.Level,
                    successorMass,
                    deadCreature.HomeDenId,
                    deadCreature.HomeDenId);

                AddCreature(successor);
                carrionMass = MathF.Max(0.0f, carrionMass - successorMass * 0.5f);
                break;
            }
        }

        if (_unifiedField != null && carrionMass > 0.0f)
        {
            AccumulateRoomDetritus(room.RoomId, carrionMass);
        }
    }

    private int FindRoomSlot(int roomId)
    {
        for (int i = 0; i < _roomCentroids.Count; i++)
        {
            if (_roomCentroids[i].IsActive != 0 && _roomCentroids[i].RoomId == roomId)
            {
                return i;
            }
        }
        return -1;
    }

    private void UpdateRoomCentroidSummary(int roomIndex, ReadOnlySpan<TrophicBiomassRegister> registers)
    {
        ref RoomCentroidNode node = ref _roomCentroids[roomIndex];
        float producer = 0.0f;
        float primary = 0.0f;
        float secondary = 0.0f;
        float cap = 0.0f;
        for (int i = 0; i < registers.Length; i++)
        {
            ref readonly TrophicBiomassRegister reg = ref registers[i];
            cap += MathF.Max(0.0f, reg.CarryingCapacity);
            switch (reg.Level)
            {
                case TrophicLevel.PrimaryProducer: producer += reg.CurrentBiomass; break;
                case TrophicLevel.PrimaryConsumer: primary += reg.CurrentBiomass; break;
                case TrophicLevel.SecondaryConsumer:
                case TrophicLevel.ApexPredator: secondary += reg.CurrentBiomass; break;
            }
        }

        node.PrimaryProducerBiomassKg = producer;
        node.PrimaryConsumerBiomassKg = primary;
        node.SecondaryConsumerBiomassKg = secondary;
        if (cap > 0.01f) node.CarryingCapacityKg = cap;
    }

    private void SyncRoomToUnifiedField(MacroRoom room, float detritusDeltaKg)
    {
        if (_unifiedField == null) return;
        ReadOnlySpan<TrophicBiomassRegister> registers = CollectionsMarshal.AsSpan(room.BiomassRegisters);
        TrophicBiomassRegister.SyncToUnifiedField(_unifiedField, room.RoomId, registers, room.CentroidWorld, detritusDeltaKg);
    }

    private sealed class RoomReadOnlyMap : IReadOnlyDictionary<int, MacroRoom>
    {
        private readonly AutonomousOffscreenEcosystem _owner;

        public RoomReadOnlyMap(AutonomousOffscreenEcosystem owner)
        {
            _owner = owner;
        }

        public MacroRoom this[int key]
        {
            get
            {
                if (!TryGetValue(key, out MacroRoom? value))
                {
                    throw new KeyNotFoundException($"Room '{key}' not found in AutonomousOffscreenEcosystem.");
                }
                return value;
            }
        }

        public IEnumerable<int> Keys
        {
            get
            {
                for (int i = 0; i < _owner._roomCentroids.Count; i++)
                {
                    if (_owner._roomCentroids[i].IsActive != 0)
                    {
                        yield return _owner._roomCentroids[i].RoomId;
                    }
                }
            }
        }

        public IEnumerable<MacroRoom> Values
        {
            get
            {
                for (int i = 0; i < _owner._roomCentroids.Count; i++)
                {
                    if (_owner._roomHandles[i] is MacroRoom room)
                    {
                        yield return room;
                    }
                }
            }
        }

        public int Count => _owner._roomCentroids.Count;

        public bool ContainsKey(int key) => _owner.FindRoomSlot(key) >= 0;

        public bool TryGetValue(int key, out MacroRoom value) => _owner.TryGetRoom(key, out value);

        public IEnumerator<KeyValuePair<int, MacroRoom>> GetEnumerator()
        {
            for (int i = 0; i < _owner._roomCentroids.Count; i++)
            {
                if (_owner._roomHandles[i] is MacroRoom room)
                {
                    yield return new KeyValuePair<int, MacroRoom>(room.RoomId, room);
                }
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private void AccumulateRoomDetritus(int roomId, float deltaKg)
    {
        if (_unifiedField == null || !float.IsFinite(deltaKg) || deltaKg == 0.0f) return;
        if (_unifiedField.TryGetRoomNode(roomId, out RoomCentroidNode node))
        {
            node.DetritusAndCarbonMassKg = MathF.Max(0.0f, node.DetritusAndCarbonMassKg + deltaKg);
            _unifiedField.SetRoomNode(roomId, in node);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HashDeterministic(ulong microTickIndex, ulong entityId, ulong salt)
    {
        ulong x = unchecked(microTickIndex * 0x9E3779B97F4A7C15UL ^ entityId * 0xBF58476D1CE4E5B9UL ^ salt * 0x94D049BB133111EBUL);
        x = unchecked((x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL);
        x = unchecked((x ^ (x >> 27)) * 0x94D049BB133111EBUL);
        return x ^ (x >> 31);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float NextUnitFloat(ulong hash)
    {
        return (float)((hash >> 40) * (1.0 / 16777216.0));
    }
}
