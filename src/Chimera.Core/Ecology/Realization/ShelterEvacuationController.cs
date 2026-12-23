using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Cycle;

namespace Chimera.Core.Ecology.Realization;

/// <summary>
/// Manages shelter dens, creature evacuation routing, emergency lockdown sealing,
/// and physical shielding calculations against lethal crushing rain (>15,000 N).
/// Pure C# Core with zero heap allocation in steady-state evaluation.
/// </summary>
public sealed class ShelterEvacuationController
{
    public const float DefaultEntryDistanceThreshold = 2.0f;
    public const float LethalCrushThresholdNewtons = 15000.0f;

    private readonly List<ShelterDen> _dens = new();
    private readonly List<ulong> _shelteredEntitiesList = new();
    private readonly HashSet<ulong> _shelteredEntityIds = new();
    private readonly HashSet<ulong> _shieldedEntityIds = new();
    private readonly Dictionary<ulong, string> _entityIdStrings = new();

    public float EntryDistanceThreshold { get; set; } = DefaultEntryDistanceThreshold;
    public float EntryDistanceThresholdSquared => EntryDistanceThreshold * EntryDistanceThreshold;

    public IReadOnlyList<ShelterDen> Dens => _dens;

    public void RegisterDen(ShelterDen den)
    {
        if (!_dens.Contains(den))
        {
            _dens.Add(den);
        }
    }

    public void RegisterDens(IEnumerable<ShelterDen> dens)
    {
        foreach (var den in dens)
        {
            RegisterDen(den);
        }
    }

    public void ClearDens()
    {
        _dens.Clear();
        _shelteredEntitiesList.Clear();
        _shelteredEntityIds.Clear();
        _shieldedEntityIds.Clear();
    }

    public bool TryGetNearestDen(Vector3 position, out ShelterDen nearestDen)
    {
        nearestDen = null!;
        if (_dens.Count == 0) return false;

        float minDistanceSq = float.MaxValue;
        for (int i = 0; i < _dens.Count; i++)
        {
            var den = _dens[i];
            float distSq = Vector3.DistanceSquared(position, den.Position);
            if (distSq < minDistanceSq)
            {
                minDistanceSq = distSq;
                nearestDen = den;
            }
        }
        return nearestDen != null;
    }

    /// <summary>
    /// Recipe 8 (SIMD Acceleration): Evaluates squared 3D distances from a batch of SoA entity
    /// coordinates to a target shelter anchor using AVX2/SSE2 Vector&lt;float&gt; (0-byte steady-state GC).
    /// </summary>
    public static void EvaluateShelterDistancesSqSimd(
        ReadOnlySpan<float> entityX,
        ReadOnlySpan<float> entityY,
        ReadOnlySpan<float> entityZ,
        Vector3 shelterAnchor,
        Span<float> outDistSq)
    {
        int n = Math.Min(Math.Min(entityX.Length, entityY.Length), Math.Min(entityZ.Length, outDistSq.Length));
        int vecWidth = Vector<float>.Count;
        int i = 0;

        if (Vector.IsHardwareAccelerated && n >= vecWidth)
        {
            var vSx = new Vector<float>(shelterAnchor.X);
            var vSy = new Vector<float>(shelterAnchor.Y);
            var vSz = new Vector<float>(shelterAnchor.Z);

            for (; i <= n - vecWidth; i += vecWidth)
            {
                var dx = new Vector<float>(entityX.Slice(i, vecWidth)) - vSx;
                var dy = new Vector<float>(entityY.Slice(i, vecWidth)) - vSy;
                var dz = new Vector<float>(entityZ.Slice(i, vecWidth)) - vSz;
                var d2 = (dx * dx) + (dy * dy) + (dz * dz);
                d2.CopyTo(outDistSq.Slice(i, vecWidth));
            }
        }

        for (; i < n; i++)
        {
            float dx = entityX[i] - shelterAnchor.X;
            float dy = entityY[i] - shelterAnchor.Y;
            float dz = entityZ[i] - shelterAnchor.Z;
            outDistSq[i] = (dx * dx) + (dy * dy) + (dz * dz);
        }
    }

    public bool TryGetNearestOpenDen(Vector3 position, out ShelterDen nearestDen)
    {
        nearestDen = null!;
        if (_dens.Count == 0) return false;

        float minDistanceSq = float.MaxValue;
        for (int i = 0; i < _dens.Count; i++)
        {
            var den = _dens[i];
            if (den.IsSealed || den.IsFull) continue;

            float distSq = Vector3.DistanceSquared(position, den.Position);
            if (distSq < minDistanceSq)
            {
                minDistanceSq = distSq;
                nearestDen = den;
            }
        }

        // Fallback to nearest den if all open are occupied or sealed
        if (nearestDen == null)
        {
            return TryGetNearestDen(position, out nearestDen);
        }

        return true;
    }

    public string GetOrCreateEntityString(ulong entityId)
    {
        if (!_entityIdStrings.TryGetValue(entityId, out var idStr))
        {
            idStr = entityId.ToString();
            _entityIdStrings[entityId] = idStr;
        }
        return idStr;
    }

    public bool TryEvacuate(ShelterDen den, ulong entityId)
    {
        if (_shelteredEntityIds.Contains(entityId)) return true;
        if (den.IsSealed || den.IsFull) return false;

        string idStr = GetOrCreateEntityString(entityId);
        if (den.TryEnter(idStr))
        {
            _shelteredEntityIds.Add(entityId);
            _shelteredEntitiesList.Add(entityId);
            if (den.IsSealed)
            {
                _shieldedEntityIds.Add(entityId);
            }
            return true;
        }
        return false;
    }

    public bool TryEvacuate(ShelterDen den, string creatureId)
    {
        if (den.IsSealed || den.IsFull) return false;
        if (den.TryEnter(creatureId))
        {
            if (ulong.TryParse(creatureId, out ulong entityId))
            {
                _shelteredEntityIds.Add(entityId);
                _shelteredEntitiesList.Add(entityId);
                if (den.IsSealed)
                {
                    _shieldedEntityIds.Add(entityId);
                }
            }
            return true;
        }
        return false;
    }

    /// <summary>
    /// Attempts to exit a specific creature from whatever den it is currently occupying.
    /// Fails if the den is sealed in emergency lockdown.
    /// </summary>
    public bool TryExit(ulong entityId)
    {
        if (!_shelteredEntityIds.Contains(entityId)) return false;

        string idStr = GetOrCreateEntityString(entityId);
        bool exited = false;
        for (int i = 0; i < _dens.Count; i++)
        {
            var den = _dens[i];
            if (!den.IsSealed && den.Occupants.Contains(idStr))
            {
                den.Exit(idStr);
                exited = true;
            }
        }

        if (exited)
        {
            _shelteredEntityIds.Remove(entityId);
            _shelteredEntitiesList.Remove(entityId);
            _shieldedEntityIds.Remove(entityId);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Attempts to exit a creature by string ID.
    /// </summary>
    public bool TryExit(string creatureId)
    {
        if (ulong.TryParse(creatureId, out ulong entityId))
        {
            return TryExit(entityId);
        }

        bool exited = false;
        for (int i = 0; i < _dens.Count; i++)
        {
            var den = _dens[i];
            if (!den.IsSealed && den.Occupants.Contains(creatureId))
            {
                den.Exit(creatureId);
                exited = true;
            }
        }
        return exited;
    }

    public bool IsCreatureInShelter(ulong entityId)
    {
        if (_shelteredEntityIds.Contains(entityId)) return true;

        string idStr = GetOrCreateEntityString(entityId);
        for (int i = 0; i < _dens.Count; i++)
        {
            var den = _dens[i];
            for (int j = 0; j < den.Occupants.Count; j++)
            {
                if (string.Equals(den.Occupants[j], idStr, StringComparison.Ordinal))
                {
                    _shelteredEntityIds.Add(entityId);
                    _shelteredEntitiesList.Add(entityId);
                    return true;
                }
            }
        }
        return false;
    }

    public bool IsCreatureInShelter(string creatureId)
    {
        for (int i = 0; i < _dens.Count; i++)
        {
            var den = _dens[i];
            for (int j = 0; j < den.Occupants.Count; j++)
            {
                if (string.Equals(den.Occupants[j], creatureId, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }
        return false;
    }

    public bool IsCreatureShielded(ulong entityId)
    {
        if (_shieldedEntityIds.Contains(entityId)) return true;

        string idStr = GetOrCreateEntityString(entityId);
        for (int i = 0; i < _dens.Count; i++)
        {
            var den = _dens[i];
            if (den.IsSealed)
            {
                for (int j = 0; j < den.Occupants.Count; j++)
                {
                    if (string.Equals(den.Occupants[j], idStr, StringComparison.Ordinal))
                    {
                        _shieldedEntityIds.Add(entityId);
                        return true;
                    }
                }
            }
        }
        return false;
    }

    public bool IsCreatureShielded(string creatureId)
    {
        for (int i = 0; i < _dens.Count; i++)
        {
            var den = _dens[i];
            if (den.IsSealed)
            {
                for (int j = 0; j < den.Occupants.Count; j++)
                {
                    if (string.Equals(den.Occupants[j], creatureId, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    public float CalculateExposureCrushForce(ulong entityId, in EnvironmentalHazardCycle cycle)
    {
        if (IsCreatureShielded(entityId))
        {
            return 0.0f;
        }

        float force = cycle.KineticCrushForceNewtons;
        if (cycle.CurrentPhase == RainHazardPhase.LethalDownpour && force < LethalCrushThresholdNewtons)
        {
            force = LethalCrushThresholdNewtons;
        }
        return force;
    }

    public float CalculateExposureCrushForce(string creatureId, in EnvironmentalHazardCycle cycle)
    {
        if (IsCreatureShielded(creatureId))
        {
            return 0.0f;
        }

        float force = cycle.KineticCrushForceNewtons;
        if (cycle.CurrentPhase == RainHazardPhase.LethalDownpour && force < LethalCrushThresholdNewtons)
        {
            force = LethalCrushThresholdNewtons;
        }
        return force;
    }

    /// <summary>
    /// Shields a creature that rests at its own den, or removes that shield when it leaves. A natural rock den is not a
    /// registered shelter den, so the lethal downpour killed a creature that rested there. A creature that is in a
    /// registered den keeps the shield of that den.
    /// </summary>
    public void SetShieldedAtOwnDen(ulong entityId, bool atDen)
    {
        if (atDen) _shieldedEntityIds.Add(entityId);
        else if (!_shelteredEntityIds.Contains(entityId)) _shieldedEntityIds.Remove(entityId);
    }

    public void LockdownAllDens()
    {
        for (int i = 0; i < _dens.Count; i++)
        {
            if (!_dens[i].IsSealed)
            {
                _dens[i].Lockdown();
            }
        }

        for (int i = 0; i < _shelteredEntitiesList.Count; i++)
        {
            _shieldedEntityIds.Add(_shelteredEntitiesList[i]);
        }
    }

    public void OpenAllDens()
    {
        for (int i = 0; i < _dens.Count; i++)
        {
            _dens[i].Open();
        }
        _shieldedEntityIds.Clear();
    }

    public void Reset()
    {
        OpenAllDens();
        for (int i = 0; i < _dens.Count; i++)
        {
            _dens[i].ClearOccupants();
        }
        _shelteredEntitiesList.Clear();
        _shelteredEntityIds.Clear();
        _shieldedEntityIds.Clear();
    }

    public void EvaluateEvacuation(Span<CreatureAgent> agents, in EnvironmentalHazardCycle cycle)
    {
        bool shouldSeal = cycle.SheltersLocked || cycle.CurrentPhase == RainHazardPhase.LethalDownpour;
        if (shouldSeal)
        {
            LockdownAllDens();
        }
        else if (cycle.CurrentPhase == RainHazardPhase.Clear && cycle.TremorIntensity <= 0.05f)
        {
            // Natural hazard cycle end: unlock sealed dens and allow sheltered creatures to exit and roam again.
            bool anySealed = false;
            for (int i = 0; i < _dens.Count; i++)
            {
                if (_dens[i].IsSealed)
                {
                    anySealed = true;
                    break;
                }
            }
            if (anySealed)
            {
                OpenAllDens();
            }
            for (int i = _shelteredEntitiesList.Count - 1; i >= 0; i--)
            {
                TryExit(_shelteredEntitiesList[i]);
            }
        }

        bool hazardSeeking = EcologyRealizer.IsShelterSeekingPhase(cycle);
        bool isLethalDownpour = cycle.CurrentPhase == RainHazardPhase.LethalDownpour 
            || cycle.KineticCrushForceNewtons >= LethalCrushThresholdNewtons;

        float entryDistSq = EntryDistanceThresholdSquared;

        for (int i = 0; i < agents.Length; i++)
        {
            ref var agent = ref agents[i];
            if (!agent.IsAlive) continue;

            ulong entityId = agent.EntityId;
            bool inShelter = IsCreatureInShelter(entityId);

            if (hazardSeeking && !inShelter && !shouldSeal)
            {
                for (int d = 0; d < _dens.Count; d++)
                {
                    var den = _dens[d];
                    if (den.IsSealed || den.IsFull) continue;

                    float distSq = Vector3.DistanceSquared(agent.Position, den.Position);
                    if (distSq <= entryDistSq)
                    {
                        if (TryEvacuate(den, entityId))
                        {
                            inShelter = true;
                            break;
                        }
                    }
                }
            }

            if (isLethalDownpour)
            {
                if (!IsCreatureShielded(entityId))
                {
                    // Unshielded outside suffers catastrophic crush damage (>15,000 N)
                    agent.IsAlive = false;
                }
            }
        }
    }

    public void StepSimulation(Span<CreatureAgent> agents, in EnvironmentalHazardCycle cycle)
        => EvaluateEvacuation(agents, cycle);

    public void Step(Span<CreatureAgent> agents, in EnvironmentalHazardCycle cycle)
        => EvaluateEvacuation(agents, cycle);
}
