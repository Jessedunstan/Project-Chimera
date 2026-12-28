using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Simulation;

namespace Chimera.Core.Ecology.FoodWeb;

/// <summary>
/// Unmanaged record tracking regional trophic biomass state, capacity, and caloric flux.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TrophicBiomassRegister
{
    public byte SpeciesId;
    public TrophicLevel Level;
    public float CurrentBiomass;
    public float CarryingCapacity;
    public float BasalGrowthRate;
    public float CaloricDemandPerKg;
    public float LindemanEfficiency;

    public readonly float Saturation => CarryingCapacity > 0.001f ? CurrentBiomass / CarryingCapacity : 0.0f;

    public TrophicBiomassRegister(
        byte speciesId,
        TrophicLevel level,
        float initialBiomass,
        float carryingCapacity,
        float basalGrowthRate = 0.05f,
        float caloricDemandPerKg = 0.02f,
        float lindemanEfficiency = 0.10f)
    {
        SpeciesId = speciesId;
        Level = level;
        CurrentBiomass = MathF.Max(0.0f, initialBiomass);
        CarryingCapacity = MathF.Max(0.01f, carryingCapacity);
        BasalGrowthRate = basalGrowthRate;
        CaloricDemandPerKg = caloricDemandPerKg;
        LindemanEfficiency = lindemanEfficiency;
    }

    /// <summary>
    /// Steps natural logistic growth for primary producers.
    /// </summary>
    public void StepLogisticGrowth(float seasonalScarcityFactor = 0.0f)
    {
        if (Level != TrophicLevel.PrimaryProducer) return;

        float effectiveRate = BasalGrowthRate * (1.0f - Math.Clamp(seasonalScarcityFactor, 0.0f, 0.9f));
        float growth = effectiveRate * CurrentBiomass * (1.0f - (CurrentBiomass / CarryingCapacity));
        CurrentBiomass = Math.Clamp(CurrentBiomass + growth, 0.0f, CarryingCapacity);
    }

    /// <summary>
    /// Harvests biomass requested by a consumer, clamped to available biomass.
    /// </summary>
    public float HarvestBiomass(float demandedBiomass)
    {
        float available = MathF.Max(0.0f, CurrentBiomass);
        float harvested = MathF.Min(available, demandedBiomass);
        CurrentBiomass -= harvested;
        return harvested;
    }

    /// <summary>
    /// Ingests prey biomass with Lindeman efficiency conversion.
    /// </summary>
    public void IngestBiomass(float preyBiomass)
    {
        float converted = preyBiomass * LindemanEfficiency;
        CurrentBiomass = Math.Clamp(CurrentBiomass + converted, 0.0f, CarryingCapacity * 1.5f);
    }

    /// <summary>
    /// Applies metabolic burn (Kleiber's law / basal demand).
    /// </summary>
    public void StepMetabolicBurn()
    {
        float burn = CurrentBiomass * CaloricDemandPerKg;
        CurrentBiomass = MathF.Max(0.0f, CurrentBiomass - burn);
    }

    /// <summary>
    /// Synchronizes this register's trophic biomass into the target <see cref="UnifiedPotentialField"/> room centroid node (0B GC).
    /// </summary>
    public readonly bool SyncToUnifiedField(UnifiedPotentialField? field, int roomId, Vector3 centroidWorld = default)
    {
        if (field == null) return false;

        float safeCap = float.IsFinite(CarryingCapacity) ? MathF.Max(0.01f, CarryingCapacity) : 0.01f;
        int idx = field.EnsureRoomNode(roomId, centroidWorld, safeCap);
        if (idx < 0 || !field.TryGetRoomNode(roomId, out RoomCentroidNode room)) return false;

        float bio = float.IsFinite(CurrentBiomass) ? MathF.Max(0.0f, CurrentBiomass) : 0.0f;
        switch (Level)
        {
            case TrophicLevel.PrimaryProducer:
                room.PrimaryProducerBiomassKg = bio;
                break;
            case TrophicLevel.PrimaryConsumer:
                room.PrimaryConsumerBiomassKg = bio;
                break;
            case TrophicLevel.SecondaryConsumer:
            case TrophicLevel.ApexPredator:
                room.SecondaryConsumerBiomassKg = bio;
                break;
            case TrophicLevel.Scavenger:
                room.DetritusAndCarbonMassKg = bio;
                break;
        }

        if (safeCap > room.CarryingCapacityKg)
        {
            room.CarryingCapacityKg = safeCap;
        }

        return field.SetRoomNode(roomId, in room);
    }

    /// <summary>
    /// Synchronizes this register's <see cref="CurrentBiomass"/> from the matching trophic tier in <see cref="UnifiedPotentialField"/> (0B GC).
    /// </summary>
    public bool SyncFromUnifiedField(UnifiedPotentialField? field, int roomId)
    {
        if (field == null || !field.TryGetRoomNode(roomId, out RoomCentroidNode room))
        {
            return false;
        }

        float fieldBio = Level switch
        {
            TrophicLevel.PrimaryProducer => room.PrimaryProducerBiomassKg,
            TrophicLevel.PrimaryConsumer => room.PrimaryConsumerBiomassKg,
            TrophicLevel.SecondaryConsumer or TrophicLevel.ApexPredator => room.SecondaryConsumerBiomassKg,
            TrophicLevel.Scavenger => room.DetritusAndCarbonMassKg,
            _ => CurrentBiomass
        };

        CurrentBiomass = float.IsFinite(fieldBio) ? MathF.Max(0.0f, fieldBio) : 0.0f;
        return true;
    }

    /// <summary>
    /// Aggregates a contiguous span of trophic registers into a <see cref="UnifiedPotentialField"/> room centroid node (0B GC).
    /// </summary>
    public static bool SyncToUnifiedField(
        UnifiedPotentialField? field,
        int roomId,
        ReadOnlySpan<TrophicBiomassRegister> registers,
        Vector3 centroidWorld = default,
        float detritusDeltaKg = 0.0f)
    {
        if (field == null) return false;

        float producerSum = 0.0f;
        float primaryConsumerSum = 0.0f;
        float secondaryConsumerSum = 0.0f;
        float scavengerSum = 0.0f;
        float capacitySum = 0.0f;
        bool hasScavenger = false;

        for (int i = 0; i < registers.Length; i++)
        {
            ref readonly TrophicBiomassRegister reg = ref registers[i];
            float bio = float.IsFinite(reg.CurrentBiomass) ? MathF.Max(0.0f, reg.CurrentBiomass) : 0.0f;
            float cap = float.IsFinite(reg.CarryingCapacity) ? MathF.Max(0.0f, reg.CarryingCapacity) : 0.0f;
            capacitySum += cap;

            switch (reg.Level)
            {
                case TrophicLevel.PrimaryProducer:
                    producerSum += bio;
                    break;
                case TrophicLevel.PrimaryConsumer:
                    primaryConsumerSum += bio;
                    break;
                case TrophicLevel.SecondaryConsumer:
                case TrophicLevel.ApexPredator:
                    secondaryConsumerSum += bio;
                    break;
                case TrophicLevel.Scavenger:
                    scavengerSum += bio;
                    hasScavenger = true;
                    break;
            }
        }

        int idx = field.EnsureRoomNode(roomId, centroidWorld, MathF.Max(0.01f, capacitySum));
        if (idx < 0 || !field.TryGetRoomNode(roomId, out RoomCentroidNode room)) return false;

        room.PrimaryProducerBiomassKg = producerSum;
        room.PrimaryConsumerBiomassKg = primaryConsumerSum;
        room.SecondaryConsumerBiomassKg = secondaryConsumerSum;
        if (hasScavenger)
        {
            float safeDelta = float.IsFinite(detritusDeltaKg) ? detritusDeltaKg : 0.0f;
            room.DetritusAndCarbonMassKg = MathF.Max(0.0f, scavengerSum + safeDelta);
        }
        else if (float.IsFinite(detritusDeltaKg) && detritusDeltaKg != 0.0f)
        {
            room.DetritusAndCarbonMassKg = MathF.Max(0.0f, room.DetritusAndCarbonMassKg + detritusDeltaKg);
        }

        if (capacitySum > 0.01f)
        {
            room.CarryingCapacityKg = capacitySum;
        }

        return field.SetRoomNode(roomId, in room);
    }

    /// <summary>
    /// Distributes room-centroid biomass from <see cref="UnifiedPotentialField"/> back into <paramref name="registers"/>
    /// while conserving tier totals (0B GC).
    /// </summary>
    public static bool SyncFromUnifiedField(
        UnifiedPotentialField? field,
        int roomId,
        Span<TrophicBiomassRegister> registers)
    {
        if (field == null || !field.TryGetRoomNode(roomId, out RoomCentroidNode room))
        {
            return false;
        }

        DistributeTier(registers, TrophicLevel.PrimaryProducer, room.PrimaryProducerBiomassKg);
        DistributeTier(registers, TrophicLevel.PrimaryConsumer, room.PrimaryConsumerBiomassKg);
        DistributeSecondaryAndApexTier(registers, room.SecondaryConsumerBiomassKg);
        DistributeTier(registers, TrophicLevel.Scavenger, room.DetritusAndCarbonMassKg);
        return true;
    }

    private static void DistributeTier(Span<TrophicBiomassRegister> registers, TrophicLevel level, float targetTotalKg)
    {
        float safeTarget = float.IsFinite(targetTotalKg) ? MathF.Max(0.0f, targetTotalKg) : 0.0f;
        float currentSum = 0.0f;
        float capacitySum = 0.0f;
        int matchCount = 0;

        for (int i = 0; i < registers.Length; i++)
        {
            if (registers[i].Level != level) continue;
            matchCount++;
            currentSum += MathF.Max(0.0f, registers[i].CurrentBiomass);
            capacitySum += MathF.Max(0.0f, registers[i].CarryingCapacity);
        }

        if (matchCount == 0) return;

        for (int i = 0; i < registers.Length; i++)
        {
            ref TrophicBiomassRegister reg = ref registers[i];
            if (reg.Level != level) continue;

            if (currentSum > 1e-5f)
            {
                reg.CurrentBiomass = safeTarget * (MathF.Max(0.0f, reg.CurrentBiomass) / currentSum);
            }
            else if (capacitySum > 1e-5f)
            {
                reg.CurrentBiomass = safeTarget * (MathF.Max(0.0f, reg.CarryingCapacity) / capacitySum);
            }
            else
            {
                reg.CurrentBiomass = safeTarget / matchCount;
            }
        }
    }

    private static void DistributeSecondaryAndApexTier(Span<TrophicBiomassRegister> registers, float targetTotalKg)
    {
        float safeTarget = float.IsFinite(targetTotalKg) ? MathF.Max(0.0f, targetTotalKg) : 0.0f;
        float currentSum = 0.0f;
        float capacitySum = 0.0f;
        int matchCount = 0;

        for (int i = 0; i < registers.Length; i++)
        {
            TrophicLevel lvl = registers[i].Level;
            if (lvl != TrophicLevel.SecondaryConsumer && lvl != TrophicLevel.ApexPredator) continue;
            matchCount++;
            currentSum += MathF.Max(0.0f, registers[i].CurrentBiomass);
            capacitySum += MathF.Max(0.0f, registers[i].CarryingCapacity);
        }

        if (matchCount == 0) return;

        for (int i = 0; i < registers.Length; i++)
        {
            ref TrophicBiomassRegister reg = ref registers[i];
            if (reg.Level != TrophicLevel.SecondaryConsumer && reg.Level != TrophicLevel.ApexPredator) continue;

            if (currentSum > 1e-5f)
            {
                reg.CurrentBiomass = safeTarget * (MathF.Max(0.0f, reg.CurrentBiomass) / currentSum);
            }
            else if (capacitySum > 1e-5f)
            {
                reg.CurrentBiomass = safeTarget * (MathF.Max(0.0f, reg.CarryingCapacity) / capacitySum);
            }
            else
            {
                reg.CurrentBiomass = safeTarget / matchCount;
            }
        }
    }
}
