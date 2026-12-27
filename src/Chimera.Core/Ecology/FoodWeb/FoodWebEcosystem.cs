using System;
using System.Collections.Generic;

namespace Chimera.Core.Ecology.FoodWeb;

/// <summary>
/// Multi-tier ecological food web orchestrator.
/// Simulates trophic energy cascades, predatory feeding links, and population carrying capacity adjustments.
/// </summary>
public sealed class FoodWebEcosystem
{
    private readonly Dictionary<string, TrophicBiomassNode> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PredationLink> _predationLinks = new();

    public float TrophicTransferEfficiency { get; set; } = 0.10f; // 10% standard Lindeman efficiency
    public float TotalRealTimeConsumedKg { get; private set; }
    public float UnclaimedConsumptionDeltaKg { get; private set; }

    public readonly record struct PredationLink(
        string PredatorSpeciesId,
        string PreySpeciesId,
        float PreferenceWeight,
        float ConsumptionRatePerPredatorKg);

    public IReadOnlyDictionary<string, TrophicBiomassNode> Nodes => _nodes;
    public IReadOnlyList<PredationLink> Links => _predationLinks;

    public void AddNode(TrophicBiomassNode node)
    {
        _nodes[node.SpeciesId] = node;
    }

    public void Clear()
    {
        _nodes.Clear();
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
        // 1. Step growth on all nodes
        foreach (var node in _nodes.Values)
        {
            node.StepMacroGrowth(seasonalScarcityFactor);
        }

        // 2. Resolve predation links in trophic order (SecondaryConsumers, Apex, Scavengers)
        foreach (var link in _predationLinks)
        {
            if (!_nodes.TryGetValue(link.PredatorSpeciesId, out var predator) ||
                !_nodes.TryGetValue(link.PreySpeciesId, out var prey))
            {
                continue;
            }

            if (predator.CurrentBiomass <= 0.001f || prey.CurrentBiomass <= 0.001f)
            {
                continue;
            }

            // Desired biomass demand = predator biomass * consumption rate * preference weight
            float demand = predator.CurrentBiomass * link.ConsumptionRatePerPredatorKg * link.PreferenceWeight;
            float harvestedPreyBiomass = prey.HarvestBiomass(demand);

            // Energy conversion to predator biomass via trophic transfer efficiency
            float biomassGained = harvestedPreyBiomass * TrophicTransferEfficiency;
            predator.AddBiomass(biomassGained);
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
        if (!_nodes.TryGetValue(preySpeciesId, out var prey) || prey.CurrentBiomass <= 0.0001f)
        {
            return 0.0f;
        }

        float harvested = prey.HarvestBiomass(requestedPreyKg);
        if (harvested <= 0.0f) return 0.0f;

        if (!string.IsNullOrEmpty(predatorSpeciesId) && _nodes.TryGetValue(predatorSpeciesId, out var predator))
        {
            predator.AddBiomass(harvested * TrophicTransferEfficiency);
        }

        TotalRealTimeConsumedKg += harvested;
        UnclaimedConsumptionDeltaKg += harvested;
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
        foreach (var node in _nodes.Values)
        {
            if (node.Level != preyLevel || node.CurrentBiomass <= 0.0001f) continue;
            float taken = node.HarvestBiomass(remaining);
            if (taken > 0.0f)
            {
                harvestedTotal += taken;
                remaining -= taken;
                if (remaining <= 0.0001f) break;
            }
        }

        if (harvestedTotal > 0.0f)
        {
            if (!string.IsNullOrEmpty(predatorSpeciesId) && _nodes.TryGetValue(predatorSpeciesId, out var predator))
            {
                predator.AddBiomass(harvestedTotal * TrophicTransferEfficiency);
            }

            TotalRealTimeConsumedKg += harvestedTotal;
            UnclaimedConsumptionDeltaKg += harvestedTotal;
        }

        return harvestedTotal;
    }

    /// <summary>
    /// Returns total currently available biomass at a given trophic level (0-byte GC).
    /// </summary>
    public float GetAvailableBiomass(TrophicLevel level)
    {
        float sum = 0.0f;
        foreach (var node in _nodes.Values)
        {
            if (node.Level == level && node.CurrentBiomass > 0.0f)
            {
                sum += node.CurrentBiomass;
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
        if (!_nodes.TryGetValue(speciesId, out var node)) return 0.0f;
        if (node.CurrentBiomass <= 0.001f) return 1.0f;

        // Saturation below 0.3 indicates severe resource stress
        float saturation = node.BiomassSaturation;
        if (saturation >= 1.0f) return 0.0f;
        return Math.Clamp((1.0f - saturation) / 1.0f, 0.0f, 1.0f);
    }
}
