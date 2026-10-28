using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology.Cycle;

namespace Chimera.Staging.RainWorldEcology.Shelter;

/// <summary>
/// Hibernation evaluation result for a creature attempting cycle survival in a shelter den.
/// </summary>
public enum HibernationResult : byte
{
    SuccessFull = 0,
    SuccessStarvationPenalty = 1,
    FailedStarvationDeath = 2,
    FailedLockedOut = 3
}

/// <summary>
/// Staged Shelter Den Refuge Controller.
/// Manages blast door hydraulic sealing, occupant capacity, food pip quota verification,
/// and cycle transition state machines with zero steady-state heap allocations.
/// </summary>
public sealed class ShelterDenRefugeController
{
    public sealed class StagedShelterDen
    {
        public int DenId { get; }
        public Vector3 Position { get; }
        public int Capacity { get; }
        public float DoorSealProgress { get; set; } // 0.0f = Open, 1.0f = Hermetically Sealed
        public List<ulong> OccupantIds { get; } = new();

        public bool IsFull => OccupantIds.Count >= Capacity;
        public bool IsSealed => DoorSealProgress >= 0.99f;

        public StagedShelterDen(int denId, Vector3 position, int capacity = 4)
        {
            DenId = denId;
            Position = position;
            Capacity = Math.Max(1, capacity);
            DoorSealProgress = 0.0f;
        }
    }

    private readonly Dictionary<int, StagedShelterDen> _dens = new();

    public IReadOnlyDictionary<int, StagedShelterDen> Dens => _dens;

    public void RegisterDen(int denId, Vector3 position, int capacity = 4)
    {
        _dens[denId] = new StagedShelterDen(denId, position, capacity);
    }

    /// <summary>
    /// Updates hydraulic blast door seal progress based on whether emergency lockdown is active.
    /// </summary>
    public void StepDoors(bool emergencyLockdownActive, float doorCloseSpeedPerSec = 0.5f)
    {
        float delta = doorCloseSpeedPerSec * (1.0f / 60.0f);

        foreach (var den in _dens.Values)
        {
            if (emergencyLockdownActive)
            {
                den.DoorSealProgress = MathF.Min(1.0f, den.DoorSealProgress + delta);
            }
            else
            {
                den.DoorSealProgress = MathF.Max(0.0f, den.DoorSealProgress - delta);
            }
        }
    }

    /// <summary>
    /// Attempts creature entry into the closest available den.
    /// Returns true if successfully admitted into refuge.
    /// </summary>
    public bool TryAdmitCreature(ulong entityId, Vector3 creaturePos, float maxAdmitDistance = 2.5f, int preferredDenId = -1)
    {
        if (preferredDenId >= 0 && _dens.TryGetValue(preferredDenId, out var preferred))
        {
            if (!preferred.IsFull && !preferred.IsSealed)
            {
                float distSq = Vector3.DistanceSquared(creaturePos, preferred.Position);
                if (distSq <= maxAdmitDistance * maxAdmitDistance)
                {
                    if (!preferred.OccupantIds.Contains(entityId))
                    {
                        preferred.OccupantIds.Add(entityId);
                    }
                    return true;
                }
            }
        }

        // Find nearest open den
        StagedShelterDen? bestDen = null;
        float bestDistSq = float.MaxValue;

        foreach (var den in _dens.Values)
        {
            if (den.IsFull || den.IsSealed) continue;

            float distSq = Vector3.DistanceSquared(creaturePos, den.Position);
            if (distSq < bestDistSq && distSq <= maxAdmitDistance * maxAdmitDistance)
            {
                bestDistSq = distSq;
                bestDen = den;
            }
        }

        if (bestDen != null)
        {
            if (!bestDen.OccupantIds.Contains(entityId))
            {
                bestDen.OccupantIds.Add(entityId);
            }
            return true;
        }

        return false;
    }

    /// <summary>
    /// Evaluates food pip satisfaction for creature hibernation at cycle close.
    /// In Rain World, missing required food pips triggers starvation penalty; double starvation triggers death.
    /// </summary>
    public HibernationResult EvaluateHibernation(
        ulong entityId,
        int currentFoodPips,
        int minSurvivePips,
        bool wasPreviouslyStarving,
        out int remainingPips)
    {
        bool isInAnyDen = false;
        foreach (var den in _dens.Values)
        {
            if (den.OccupantIds.Contains(entityId))
            {
                isInAnyDen = true;
                break;
            }
        }

        if (!isInAnyDen)
        {
            remainingPips = currentFoodPips;
            return HibernationResult.FailedLockedOut;
        }

        if (currentFoodPips >= minSurvivePips)
        {
            // Fully fed
            remainingPips = currentFoodPips - minSurvivePips;
            return HibernationResult.SuccessFull;
        }

        // Underfed
        if (wasPreviouslyStarving)
        {
            // Second consecutive cycle starving -> Death
            remainingPips = 0;
            return HibernationResult.FailedStarvationDeath;
        }

        // Starvation hibernation penalty
        remainingPips = 0;
        return HibernationResult.SuccessStarvationPenalty;
    }

    public void EvictAllOccupants()
    {
        foreach (var den in _dens.Values)
        {
            den.OccupantIds.Clear();
            den.DoorSealProgress = 0.0f;
        }
    }
}
