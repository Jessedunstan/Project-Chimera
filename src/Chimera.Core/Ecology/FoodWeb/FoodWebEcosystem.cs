using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Simulation;

namespace Chimera.Core.Ecology.FoodWeb;

/// <summary>
/// Multi-tier ecological food web orchestrator.
/// Simulates trophic energy cascades, predatory feeding links, and population carrying capacity adjustments
/// backed by a fixed <see cref="ContiguousBuffer{T}"/> of <see cref="TrophicBiomassRegister"/> and <see cref="UnifiedPotentialField"/>.
/// </summary>
public sealed class FoodWebEcosystem
{
    public const int MaxSpeciesNodes = 128;

    private readonly ContiguousBuffer<TrophicBiomassRegister> _registers = new(MaxSpeciesNodes);
    private readonly TrophicBiomassNode?[] _nodeMirrors = new TrophicBiomassNode?[MaxSpeciesNodes];
    private readonly string?[] _speciesIds = new string?[MaxSpeciesNodes];
    private readonly List<PredationLink> _predationLinks = new();
    private readonly NodeReadOnlyMap _nodesView;
    private UnifiedPotentialField? _unifiedField;
    private int _unifiedRoomId = 1;

    public FoodWebEcosystem()
    {
        _nodesView = new NodeReadOnlyMap(this);
    }

    public float TrophicTransferEfficiency { get; set; } = 0.10f; // 10% standard Lindeman efficiency
    public float TotalRealTimeConsumedKg { get; private set; }
    public float UnclaimedConsumptionDeltaKg { get; private set; }
    public UnifiedPotentialField? UnifiedField => _unifiedField;
    public int UnifiedRoomId => _unifiedRoomId;
    public int NodeCount => _registers.Count;
    public ReadOnlySpan<TrophicBiomassRegister> Registers => _registers.AsReadOnlySpan();

    public void AttachUnifiedField(UnifiedPotentialField? field)
    {
        AttachUnifiedField(field, _unifiedRoomId);
    }

    public void AttachUnifiedField(UnifiedPotentialField? field, int roomId)
    {
        _unifiedField = field;
        _unifiedRoomId = roomId;
        if (field != null && _registers.Count > 0)
        {
            SyncNodesToUnifiedField(0.0f);
        }
    }

    public readonly record struct PredationLink(
        string PredatorSpeciesId,
        string PreySpeciesId,
        float PreferenceWeight,
        float ConsumptionRatePerPredatorKg);

    public IReadOnlyDictionary<string, TrophicBiomassNode> Nodes => _nodesView;
    public IReadOnlyList<PredationLink> Links => _predationLinks;

    public void AddNode(TrophicBiomassNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        int existingIdx = FindSpeciesIndex(node.SpeciesId);
        TrophicBiomassRegister reg = new(
            speciesId: (byte)((existingIdx >= 0 ? existingIdx : _registers.Count) + 1),
            level: node.Level,
            initialBiomass: node.CurrentBiomass,
            carryingCapacity: node.CarryingCapacityBiomass,
            basalGrowthRate: node.IntrinsicGrowthRate,
            caloricDemandPerKg: 0.02f,
            lindemanEfficiency: TrophicTransferEfficiency);

        if (existingIdx >= 0)
        {
            _registers[existingIdx] = reg;
            _nodeMirrors[existingIdx] = node;
            _speciesIds[existingIdx] = node.SpeciesId;
            return;
        }

        if (_registers.Count >= MaxSpeciesNodes)
        {
            throw new InvalidOperationException($"FoodWebEcosystem capacity of {MaxSpeciesNodes} species nodes exceeded.");
        }

        int slot = _registers.Count;
        _registers.Add(in reg);
        _nodeMirrors[slot] = node;
        _speciesIds[slot] = node.SpeciesId;
    }

    public bool TryGetNode(string speciesId, out TrophicBiomassNode node)
    {
        int idx = FindSpeciesIndex(speciesId);
        if (idx >= 0 && _nodeMirrors[idx] is TrophicBiomassNode found)
        {
            SyncNodeFromRegister(idx);
            node = found;
            return true;
        }
        node = null!;
        return false;
    }

    public TrophicBiomassNode? GetNodeAt(int index)
    {
        if ((uint)index >= (uint)_registers.Count) return null;
        SyncNodeFromRegister(index);
        return _nodeMirrors[index];
    }

    public void Clear()
    {
        _registers.Clear();
        Array.Clear(_nodeMirrors);
        Array.Clear(_speciesIds);
        _predationLinks.Clear();
        TotalRealTimeConsumedKg = 0.0f;
        UnclaimedConsumptionDeltaKg = 0.0f;
    }

    public void AddPredationLink(string predatorSpeciesId, string preySpeciesId, float preferenceWeight, float consumptionRatePerPredatorKg = 0.05f)
    {
        _predationLinks.Add(new PredationLink(predatorSpeciesId, preySpeciesId, preferenceWeight, consumptionRatePerPredatorKg));
    }

    /// <summary>
    /// Executes a macro-tick cycle across the food web:
    /// 1. Primary producers grow via solar/geothermal energy.
    /// 2. Consumers harvest prey according to trophic linkages and preferences.
    /// 3. Energy transfer is computed via trophic efficiency.
    /// 4. Populations update based on caloric intake vs maintenance demand.
    /// </summary>
    public void StepMacroCycle(float seasonalScarcityFactor = 0.0f)
    {
        SyncAllRegistersFromNodes();

        // 1. Step growth on all nodes
        for (int i = 0; i < _registers.Count; i++)
        {
            TrophicBiomassNode? node = _nodeMirrors[i];
            if (node != null)
            {
                node.StepMacroGrowth(seasonalScarcityFactor);
                _registers[i].CurrentBiomass = node.CurrentBiomass;
            }
            else
            {
                _registers[i].StepLogisticGrowth(seasonalScarcityFactor);
            }
        }

        // 2. Resolve predation links in trophic order (SecondaryConsumers, Apex, Scavengers)
        float detritusDeltaKg = 0.0f;
        for (int i = 0; i < _predationLinks.Count; i++)
        {
            PredationLink link = _predationLinks[i];
            int predIdx = FindSpeciesIndex(link.PredatorSpeciesId);
            int preyIdx = FindSpeciesIndex(link.PreySpeciesId);
            if (predIdx < 0 || preyIdx < 0)
            {
                continue;
            }

            ref TrophicBiomassRegister predator = ref _registers[predIdx];
            ref TrophicBiomassRegister prey = ref _registers[preyIdx];

            if (predator.CurrentBiomass <= 0.001f || prey.CurrentBiomass <= 0.001f)
            {
                continue;
            }

            // Desired biomass demand = predator biomass * consumption rate * preference weight
            float demand = predator.CurrentBiomass * link.ConsumptionRatePerPredatorKg * link.PreferenceWeight;
            float harvestedPreyBiomass = prey.HarvestBiomass(demand);

            // Energy conversion to predator biomass via trophic transfer efficiency
            float biomassGained = harvestedPreyBiomass * TrophicTransferEfficiency;
            predator.CurrentBiomass += biomassGained;
            detritusDeltaKg += MathF.Max(0.0f, harvestedPreyBiomass - biomassGained);

            _nodeMirrors[preyIdx]?.SyncBiomassFromRegister(prey.CurrentBiomass);
            _nodeMirrors[predIdx]?.SyncBiomassFromRegister(predator.CurrentBiomass);
        }

        if (_unifiedField != null)
        {
            SyncNodesToUnifiedField(detritusDeltaKg);
        }
    }

    /// <summary>
    /// Zero-allocation macro-cycle delegation over unmanaged <see cref="TrophicBiomassRegister"/> spans.
    /// Conserves unassimilated trophic transfer mass into <see cref="UnifiedPotentialField"/> when attached.
    /// </summary>
    public void StepMacroCycle(Span<TrophicBiomassRegister> registers, float seasonalScarcityFactor = 0.0f)
    {
        StepMacroCycle(registers, _unifiedRoomId, seasonalScarcityFactor);
    }

    /// <summary>
    /// Zero-allocation macro-cycle delegation over unmanaged <see cref="TrophicBiomassRegister"/> spans bound to <paramref name="roomId"/>.
    /// </summary>
    public void StepMacroCycle(Span<TrophicBiomassRegister> registers, int roomId, float seasonalScarcityFactor = 0.0f)
    {
        float detritusDeltaKg = 0.0f;

        // 1. Producer growth & basal metabolic burn
        for (int i = 0; i < registers.Length; i++)
        {
            ref TrophicBiomassRegister reg = ref registers[i];
            if (reg.Level == TrophicLevel.PrimaryProducer)
            {
                reg.StepLogisticGrowth(seasonalScarcityFactor);
            }
            else
            {
                float before = reg.CurrentBiomass;
                reg.StepMetabolicBurn();
                detritusDeltaKg += MathF.Max(0.0f, before - reg.CurrentBiomass);
            }
        }

        // 2. Conservative trophic cascade across tiers
        for (int i = 0; i < registers.Length; i++)
        {
            ref TrophicBiomassRegister consumer = ref registers[i];
            if (consumer.Level == TrophicLevel.PrimaryProducer || consumer.CurrentBiomass <= 0.001f)
            {
                continue;
            }

            TrophicLevel preyTier = consumer.Level switch
            {
                TrophicLevel.PrimaryConsumer => TrophicLevel.PrimaryProducer,
                TrophicLevel.SecondaryConsumer => TrophicLevel.PrimaryConsumer,
                TrophicLevel.ApexPredator => TrophicLevel.SecondaryConsumer,
                TrophicLevel.Scavenger => TrophicLevel.PrimaryConsumer,
                _ => TrophicLevel.PrimaryProducer
            };

            float demand = consumer.CurrentBiomass * MathF.Max(0.0f, consumer.CaloricDemandPerKg);
            if (demand <= 0.0f) continue;

            float remaining = demand;
            float harvestedTotal = 0.0f;
            for (int p = 0; p < registers.Length && remaining > 0.0001f; p++)
            {
                if (p == i || registers[p].Level != preyTier || registers[p].CurrentBiomass <= 0.0001f)
                {
                    continue;
                }

                float taken = registers[p].HarvestBiomass(remaining);
                harvestedTotal += taken;
                remaining -= taken;
            }

            if (harvestedTotal > 0.0f)
            {
                float eff = consumer.LindemanEfficiency > 0.0f
                    ? Math.Clamp(consumer.LindemanEfficiency, 0.0f, 1.0f)
                    : Math.Clamp(TrophicTransferEfficiency, 0.0f, 1.0f);
                float maxCap = consumer.CarryingCapacity * 1.5f;
                float before = consumer.CurrentBiomass;
                float converted = harvestedTotal * eff;
                consumer.CurrentBiomass = Math.Clamp(before + converted, 0.0f, maxCap);
                float actualGained = MathF.Max(0.0f, consumer.CurrentBiomass - before);
                detritusDeltaKg += MathF.Max(0.0f, harvestedTotal - actualGained);
            }
        }

        if (_unifiedField != null)
        {
            TrophicBiomassRegister.SyncToUnifiedField(_unifiedField, roomId, registers, detritusDeltaKg: detritusDeltaKg);
        }
    }

    /// <summary>
    /// Real-time predation/foraging hook for 60Hz creature engines (0-byte GC).
    /// Harvests actual prey/flora biomass from the target node, transfers trophic energy to predator if tracked,
    /// and accumulates real consumption deltas.
    /// </summary>
    public float ConsumePreyBiomass(string? predatorSpeciesId, string preySpeciesId, float requestedPreyKg)
    {
        if (requestedPreyKg <= 0.0f || string.IsNullOrEmpty(preySpeciesId)) return 0.0f;
        int preyIdx = FindSpeciesIndex(preySpeciesId);
        if (preyIdx < 0) return 0.0f;

        SyncRegisterFromNode(preyIdx);
        ref TrophicBiomassRegister prey = ref _registers[preyIdx];
        if (prey.CurrentBiomass <= 0.0001f)
        {
            return 0.0f;
        }

        float harvested = prey.HarvestBiomass(requestedPreyKg);
        if (harvested <= 0.0f) return 0.0f;
        _nodeMirrors[preyIdx]?.SyncBiomassFromRegister(prey.CurrentBiomass);

        float detritusDeltaKg = 0.0f;
        if (!string.IsNullOrEmpty(predatorSpeciesId))
        {
            int predIdx = FindSpeciesIndex(predatorSpeciesId);
            if (predIdx >= 0)
            {
                SyncRegisterFromNode(predIdx);
                float gained = harvested * TrophicTransferEfficiency;
                _registers[predIdx].CurrentBiomass += gained;
                _nodeMirrors[predIdx]?.SyncBiomassFromRegister(_registers[predIdx].CurrentBiomass);
                detritusDeltaKg = MathF.Max(0.0f, harvested - gained);
            }
        }

        TotalRealTimeConsumedKg += harvested;
        UnclaimedConsumptionDeltaKg += harvested;
        if (_unifiedField != null)
        {
            SyncNodesToUnifiedField(detritusDeltaKg);
        }
        return harvested;
    }

    /// <summary>
    /// Zero-allocation <see cref="TrophicBiomassRegister"/> span delegation for real-time predation/foraging.
    /// </summary>
    public float ConsumePreyBiomass(
        Span<TrophicBiomassRegister> registers,
        byte predatorSpeciesId,
        byte preySpeciesId,
        float requestedPreyKg)
    {
        return ConsumePreyBiomass(registers, _unifiedRoomId, predatorSpeciesId, preySpeciesId, requestedPreyKg);
    }

    /// <summary>
    /// Zero-allocation <see cref="TrophicBiomassRegister"/> span delegation for real-time predation/foraging bound to <paramref name="roomId"/>.
    /// </summary>
    public float ConsumePreyBiomass(
        Span<TrophicBiomassRegister> registers,
        int roomId,
        byte predatorSpeciesId,
        byte preySpeciesId,
        float requestedPreyKg)
    {
        if (requestedPreyKg <= 0.0f) return 0.0f;

        int preyIdx = -1;
        int predatorIdx = -1;
        for (int i = 0; i < registers.Length; i++)
        {
            if (preyIdx < 0 && registers[i].SpeciesId == preySpeciesId) preyIdx = i;
            if (predatorIdx < 0 && predatorSpeciesId != 0 && registers[i].SpeciesId == predatorSpeciesId) predatorIdx = i;
        }

        if (preyIdx < 0 || registers[preyIdx].CurrentBiomass <= 0.0001f) return 0.0f;

        float harvested = registers[preyIdx].HarvestBiomass(requestedPreyKg);
        if (harvested <= 0.0f) return 0.0f;

        float detritusDeltaKg = 0.0f;
        if (predatorIdx >= 0)
        {
            ref TrophicBiomassRegister predator = ref registers[predatorIdx];
            float eff = predator.LindemanEfficiency > 0.0f
                ? Math.Clamp(predator.LindemanEfficiency, 0.0f, 1.0f)
                : Math.Clamp(TrophicTransferEfficiency, 0.0f, 1.0f);
            float before = predator.CurrentBiomass;
            predator.CurrentBiomass = Math.Clamp(before + harvested * eff, 0.0f, predator.CarryingCapacity * 1.5f);
            float actualGained = MathF.Max(0.0f, predator.CurrentBiomass - before);
            detritusDeltaKg = MathF.Max(0.0f, harvested - actualGained);
        }

        TotalRealTimeConsumedKg += harvested;
        UnclaimedConsumptionDeltaKg += harvested;

        if (_unifiedField != null)
        {
            TrophicBiomassRegister.SyncToUnifiedField(_unifiedField, roomId, registers, detritusDeltaKg: detritusDeltaKg);
        }

        return harvested;
    }

    /// <summary>
    /// Real-time trophic-tier harvest across matching food-web nodes with zero heap allocations.
    /// </summary>
    public float ConsumeByTrophicLevel(TrophicLevel preyLevel, float requestedKg, string? predatorSpeciesId = null)
    {
        if (requestedKg <= 0.0f) return 0.0f;

        float remaining = requestedKg;
        float harvestedTotal = 0.0f;
        for (int i = 0; i < _registers.Count; i++)
        {
            SyncRegisterFromNode(i);
            ref TrophicBiomassRegister reg = ref _registers[i];
            if (reg.Level != preyLevel || reg.CurrentBiomass <= 0.0001f) continue;

            float taken = reg.HarvestBiomass(remaining);
            if (taken > 0.0f)
            {
                _nodeMirrors[i]?.SyncBiomassFromRegister(reg.CurrentBiomass);
                harvestedTotal += taken;
                remaining -= taken;
                if (remaining <= 0.0001f) break;
            }
        }

        if (harvestedTotal > 0.0f)
        {
            float detritusDeltaKg = 0.0f;
            if (!string.IsNullOrEmpty(predatorSpeciesId))
            {
                int predIdx = FindSpeciesIndex(predatorSpeciesId);
                if (predIdx >= 0)
                {
                    SyncRegisterFromNode(predIdx);
                    float gained = harvestedTotal * TrophicTransferEfficiency;
                    _registers[predIdx].CurrentBiomass += gained;
                    _nodeMirrors[predIdx]?.SyncBiomassFromRegister(_registers[predIdx].CurrentBiomass);
                    detritusDeltaKg = MathF.Max(0.0f, harvestedTotal - gained);
                }
            }

            TotalRealTimeConsumedKg += harvestedTotal;
            UnclaimedConsumptionDeltaKg += harvestedTotal;
            if (_unifiedField != null)
            {
                SyncNodesToUnifiedField(detritusDeltaKg);
            }
        }

        return harvestedTotal;
    }

    /// <summary>
    /// Zero-allocation <see cref="TrophicBiomassRegister"/> span delegation for trophic-tier harvesting.
    /// </summary>
    public float ConsumeByTrophicLevel(
        Span<TrophicBiomassRegister> registers,
        TrophicLevel preyLevel,
        float requestedKg,
        byte predatorSpeciesId = 0)
    {
        return ConsumeByTrophicLevel(registers, _unifiedRoomId, preyLevel, requestedKg, predatorSpeciesId);
    }

    /// <summary>
    /// Zero-allocation <see cref="TrophicBiomassRegister"/> span delegation for trophic-tier harvesting bound to <paramref name="roomId"/>.
    /// </summary>
    public float ConsumeByTrophicLevel(
        Span<TrophicBiomassRegister> registers,
        int roomId,
        TrophicLevel preyLevel,
        float requestedKg,
        byte predatorSpeciesId = 0)
    {
        if (requestedKg <= 0.0f) return 0.0f;

        float remaining = requestedKg;
        float harvestedTotal = 0.0f;
        int predatorIdx = -1;

        for (int i = 0; i < registers.Length; i++)
        {
            if (predatorIdx < 0 && predatorSpeciesId != 0 && registers[i].SpeciesId == predatorSpeciesId)
            {
                predatorIdx = i;
            }
            if (registers[i].Level != preyLevel || registers[i].CurrentBiomass <= 0.0001f || remaining <= 0.0001f)
            {
                continue;
            }

            float taken = registers[i].HarvestBiomass(remaining);
            if (taken > 0.0f)
            {
                harvestedTotal += taken;
                remaining -= taken;
            }
        }

        if (harvestedTotal > 0.0f)
        {
            float detritusDeltaKg = 0.0f;
            if (predatorIdx >= 0)
            {
                ref TrophicBiomassRegister predator = ref registers[predatorIdx];
                float eff = predator.LindemanEfficiency > 0.0f
                    ? Math.Clamp(predator.LindemanEfficiency, 0.0f, 1.0f)
                    : Math.Clamp(TrophicTransferEfficiency, 0.0f, 1.0f);
                float before = predator.CurrentBiomass;
                predator.CurrentBiomass = Math.Clamp(before + harvestedTotal * eff, 0.0f, predator.CarryingCapacity * 1.5f);
                float actualGained = MathF.Max(0.0f, predator.CurrentBiomass - before);
                detritusDeltaKg = MathF.Max(0.0f, harvestedTotal - actualGained);
            }

            TotalRealTimeConsumedKg += harvestedTotal;
            UnclaimedConsumptionDeltaKg += harvestedTotal;

            if (_unifiedField != null)
            {
                TrophicBiomassRegister.SyncToUnifiedField(_unifiedField, roomId, registers, detritusDeltaKg: detritusDeltaKg);
            }
        }

        return harvestedTotal;
    }

    /// <summary>
    /// Returns total currently available biomass at a given trophic level across a register span (0-byte GC).
    /// </summary>
    public static float GetAvailableBiomass(ReadOnlySpan<TrophicBiomassRegister> registers, TrophicLevel level)
    {
        float sum = 0.0f;
        for (int i = 0; i < registers.Length; i++)
        {
            if (registers[i].Level == level && registers[i].CurrentBiomass > 0.0f)
            {
                sum += registers[i].CurrentBiomass;
            }
        }
        return sum;
    }

    /// <summary>
    /// Returns total currently available biomass at a given trophic level (0-byte GC).
    /// </summary>
    public float GetAvailableBiomass(TrophicLevel level)
    {
        float sum = 0.0f;
        for (int i = 0; i < _registers.Count; i++)
        {
            SyncRegisterFromNode(i);
            if (_registers[i].Level == level && _registers[i].CurrentBiomass > 0.0f)
            {
                sum += _registers[i].CurrentBiomass;
            }
        }
        return sum;
    }

    /// <summary>
    /// Returns and resets the accumulated real-time biomass consumption delta.
    /// </summary>
    public float DrainConsumptionDeltaKg()
    {
        float delta = UnclaimedConsumptionDeltaKg;
        UnclaimedConsumptionDeltaKg = 0.0f;
        return delta;
    }

    /// <summary>
    /// Evaluates starvation pressure for a given species:
    /// Returns 0.0 (fully nourished) to 1.0 (starving to extinction).
    /// </summary>
    public float CalculateStarvationPressure(string speciesId)
    {
        int idx = FindSpeciesIndex(speciesId);
        if (idx < 0) return 0.0f;

        SyncRegisterFromNode(idx);
        ref readonly TrophicBiomassRegister reg = ref _registers[idx];
        if (reg.CurrentBiomass <= 0.001f) return 1.0f;

        // Saturation below 0.3 indicates severe resource stress
        float saturation = reg.Saturation;
        if (saturation >= 1.0f) return 0.0f;
        return Math.Clamp((1.0f - saturation) / 1.0f, 0.0f, 1.0f);
    }

    private int FindSpeciesIndex(string? speciesId)
    {
        if (string.IsNullOrEmpty(speciesId)) return -1;
        for (int i = 0; i < _registers.Count; i++)
        {
            if (string.Equals(_speciesIds[i], speciesId, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    private void SyncRegisterFromNode(int index)
    {
        TrophicBiomassNode? node = _nodeMirrors[index];
        if (node != null)
        {
            _registers[index].CurrentBiomass = node.CurrentBiomass;
            _registers[index].CarryingCapacity = MathF.Max(0.01f, node.CarryingCapacityBiomass);
        }
    }

    private void SyncNodeFromRegister(int index)
    {
        _nodeMirrors[index]?.SyncBiomassFromRegister(_registers[index].CurrentBiomass);
    }

    private void SyncAllRegistersFromNodes()
    {
        for (int i = 0; i < _registers.Count; i++)
        {
            SyncRegisterFromNode(i);
        }
    }

    private void SyncNodesToUnifiedField(float detritusDeltaKg)
    {
        if (_unifiedField == null) return;
        SyncAllRegistersFromNodes();
        TrophicBiomassRegister.SyncToUnifiedField(_unifiedField, _unifiedRoomId, _registers.AsReadOnlySpan(), detritusDeltaKg: detritusDeltaKg);
    }

    private sealed class NodeReadOnlyMap : IReadOnlyDictionary<string, TrophicBiomassNode>
    {
        private readonly FoodWebEcosystem _owner;

        public NodeReadOnlyMap(FoodWebEcosystem owner)
        {
            _owner = owner;
        }

        public TrophicBiomassNode this[string key]
        {
            get
            {
                if (!TryGetValue(key, out TrophicBiomassNode? value))
                {
                    throw new KeyNotFoundException($"Species '{key}' not found in FoodWebEcosystem.");
                }
                return value;
            }
        }

        public IEnumerable<string> Keys
        {
            get
            {
                for (int i = 0; i < _owner._registers.Count; i++)
                {
                    string? id = _owner._speciesIds[i];
                    if (id != null) yield return id;
                }
            }
        }

        public IEnumerable<TrophicBiomassNode> Values
        {
            get
            {
                for (int i = 0; i < _owner._registers.Count; i++)
                {
                    TrophicBiomassNode? node = _owner.GetNodeAt(i);
                    if (node != null) yield return node;
                }
            }
        }

        public int Count => _owner._registers.Count;

        public bool ContainsKey(string key) => _owner.FindSpeciesIndex(key) >= 0;

        public bool TryGetValue(string key, out TrophicBiomassNode value) => _owner.TryGetNode(key, out value);

        public IEnumerator<KeyValuePair<string, TrophicBiomassNode>> GetEnumerator()
        {
            for (int i = 0; i < _owner._registers.Count; i++)
            {
                string? id = _owner._speciesIds[i];
                TrophicBiomassNode? node = _owner.GetNodeAt(i);
                if (id != null && node != null)
                {
                    yield return new KeyValuePair<string, TrophicBiomassNode>(id, node);
                }
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
