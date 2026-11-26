using System;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Unmanaged item action dispatcher for Project Chimera.
/// Evaluates item capability flags and archetypes to resolve interactive behaviors (consumption, equipment, fluid handling, block placement)
/// without hardcoded string matching or hotbar slot index branching.
/// Follows Law I (Model-View isolation) and Law V (Zero hardcoding).
/// </summary>
public static class SimItemActionDispatcher
{
    public enum ItemActionOutcomeKind : byte
    {
        None = 0,
        EquipApparel = 1,
        ConsumeIngest = 2,
        FluidHandle = 3,
        VoxelPlace = 4,
        StrikingTool = 5,
        BarterOffer = 6,
        ColonistHeal = 7
    }

    public readonly record struct ItemActionResult(
        bool Handled,
        ItemActionOutcomeKind Outcome,
        string FeedbackMessage,
        MaterialId PlacementMaterial = MaterialId.None,
        float StatDelta = 0.0f
    );

    /// <summary>
    /// Evaluates open-air item activation (right-clicking without targeting a world block or entity).
    /// Handles self-consumption, toggling respirators/gear, and runic moisture transduction.
    /// </summary>
    public static ItemActionResult EvaluateOpenAirAction(SimItemArchetypeId archetype, in FluidContainerStateRecord fluidContainer)
    {
        var def = SimItemArchetypeRegistry.GetDefinition(archetype);
        var caps = def.Capabilities;

        // 1. Wearable apparel / respiratory apparatus
        if ((caps & SimItemCapabilityFlags.RespiratoryApparatus) != 0 || (caps & SimItemCapabilityFlags.WearableApparel) != 0)
        {
            return new ItemActionResult(true, ItemActionOutcomeKind.EquipApparel, "Toggled protective respiratory apparatus.");
        }

        // 2. Alchemical consumable / ingestible drink or ration
        if ((caps & SimItemCapabilityFlags.ConsumableIngest) != 0)
        {
            return archetype switch
            {
                SimItemArchetypeId.HeartyDwarvenAle => new ItemActionResult(true, ItemActionOutcomeKind.ConsumeIngest, "Consumed Hearty Dwarven Ale. Restored morale and warmth.", StatDelta: 25.0f),
                SimItemArchetypeId.CinderTincture => new ItemActionResult(true, ItemActionOutcomeKind.ConsumeIngest, "Applied Cinder Tincture. Soothed respiratory trauma.", StatDelta: 35.0f),
                SimItemArchetypeId.HardtackDwarfBread or SimItemArchetypeId.PlumpHelmetMushroom or SimItemArchetypeId.CaveMushroomStew =>
                    new ItemActionResult(true, ItemActionOutcomeKind.ConsumeIngest, "Ingested subterranean rations. Restored nutrition.", StatDelta: 20.0f),
                _ => new ItemActionResult(true, ItemActionOutcomeKind.ConsumeIngest, "Consumed item.", StatDelta: 10.0f)
            };
        }

        // 3. Fluid container handling in open air (e.g. Runic transducer moisture harvesting)
        if ((caps & SimItemCapabilityFlags.FluidContainer) != 0)
        {
            if ((caps & SimItemCapabilityFlags.RunicTransducer) != 0)
            {
                return new ItemActionResult(true, ItemActionOutcomeKind.FluidHandle,
                    $"Runic Spring Bucket status: {fluidContainer.CurrentFluidVolumeLiters:F1}L / {FluidContainerStateRecord.MaxCapacityLiters:F1}L water (Harvests moisture from cavern air).");
            }

            return new ItemActionResult(true, ItemActionOutcomeKind.FluidHandle,
                $"Fluid Container status: {(fluidContainer.IsEmpty ? "Empty (0.0L / 12.0L)" : $"{fluidContainer.CurrentFluidVolumeLiters:F1}L of {fluidContainer.ContainedMaterial} ({fluidContainer.TotalMassKg:F1}kg gross mass)")}.");
        }

        return new ItemActionResult(false, ItemActionOutcomeKind.None, "No open-air action available for this item.");
    }

    /// <summary>
    /// Evaluates social interaction or medical treatment when targeting a pawn or troglodyte.
    /// </summary>
    public static ItemActionResult EvaluateEntityTargetAction(SimItemArchetypeId archetype, bool isTroglodyte)
    {
        var def = SimItemArchetypeRegistry.GetDefinition(archetype);
        var caps = def.Capabilities;

        if (isTroglodyte)
        {
            return new ItemActionResult(true, ItemActionOutcomeKind.BarterOffer, "Initiated tribal barter offer.");
        }

        if ((caps & SimItemCapabilityFlags.RespiratoryApparatus) != 0)
        {
            return new ItemActionResult(true, ItemActionOutcomeKind.ColonistHeal, "Equipped protective gas mask onto colonist.");
        }

        if (archetype == SimItemArchetypeId.HeartyDwarvenAle)
        {
            return new ItemActionResult(true, ItemActionOutcomeKind.ColonistHeal, "Shared Hearty Dwarven Ale with colonist.", StatDelta: 20.0f);
        }

        if (archetype == SimItemArchetypeId.CinderTincture || (caps & SimItemCapabilityFlags.ConsumableIngest) != 0)
        {
            return new ItemActionResult(true, ItemActionOutcomeKind.ColonistHeal, "Administered alchemical treatment to colonist.", StatDelta: 30.0f);
        }

        return new ItemActionResult(false, ItemActionOutcomeKind.None, "Engaged in conversation with colonist.");
    }
}
