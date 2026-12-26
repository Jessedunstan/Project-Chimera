using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Genetics;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology;

/// <summary>
/// Canonical 10 creature ecosystem categories tracked by <see cref="UnifiedEcologyRealizationBridge"/>.
/// </summary>
public enum EcologyCreatureCategory : byte
{
    Centipede = 0,
    Dropbug = 1,
    Vulture = 2,
    Scavenger = 3,
    Lizards = 4,
    Marine = 5,
    Sky = 6,
    ForgottenBeasts = 7,
    Troglodytes = 8,
    GraduatedGenetics = 9
}

/// <summary>
/// Unmanaged 0-byte GC per-creature somatic, circadian, genomic, and trophic consumption record
/// unified across all 10 <see cref="EcologyCreatureCategory"/> cohorts.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct UnifiedCreatureSomaticRecord
{
    public ulong EntityId;
    public EcologyCreatureCategory Category;
    public TrophicLevel Trophic;
    public byte IsAlive;
    public byte IsExerting;
    public MultiSpeciesGenome Genome;
    public CreatureSomaticState Somatic;
    public Vector3 Position;
    public float MassKg;
    public float ThreatLevel01;
    public float FloraBiomassConsumedKg;
    public float PreyBiomassConsumedKg;
}

/// <summary>
/// Pure C# zero-allocation somatic, circadian, <see cref="MultiSpeciesGenome"/>,
/// <see cref="FoodWebEcosystem"/>, and <see cref="CavernFloraSimEngine"/> consumption helper
/// across all 10 creature categories.
/// </summary>
public static class UnifiedEcologySomaticRoster
{
    public const int CategoryCount = 10;

    public static void ResolveDefaultProfile(
        EcologyCreatureCategory category,
        out TrophicLevel trophic,
        out bool isNocturnal,
        out bool isCarnivore,
        out SpeciesArchetype archetype)
    {
        switch (category)
        {
            case EcologyCreatureCategory.Centipede:
                trophic = TrophicLevel.SecondaryConsumer;
                isNocturnal = true;
                isCarnivore = true;
                archetype = SpeciesArchetype.SubterraneanLizard;
                break;

            case EcologyCreatureCategory.Dropbug:
                trophic = TrophicLevel.SecondaryConsumer;
                isNocturnal = true;
                isCarnivore = true;
                archetype = SpeciesArchetype.SubterraneanLizard;
                break;

            case EcologyCreatureCategory.Vulture:
                trophic = TrophicLevel.ApexPredator;
                isNocturnal = false;
                isCarnivore = true;
                archetype = SpeciesArchetype.SubterraneanLizard;
                break;

            case EcologyCreatureCategory.Scavenger:
                trophic = TrophicLevel.PrimaryConsumer;
                isNocturnal = false;
                isCarnivore = false;
                archetype = SpeciesArchetype.Troglodyte;
                break;

            case EcologyCreatureCategory.Lizards:
                trophic = TrophicLevel.SecondaryConsumer;
                isNocturnal = true;
                isCarnivore = true;
                archetype = SpeciesArchetype.SubterraneanLizard;
                break;

            case EcologyCreatureCategory.Marine:
                trophic = TrophicLevel.PrimaryConsumer;
                isNocturnal = false;
                isCarnivore = false;
                archetype = SpeciesArchetype.SubterraneanLizard;
                break;

            case EcologyCreatureCategory.Sky:
                trophic = TrophicLevel.PrimaryConsumer;
                isNocturnal = false;
                isCarnivore = false;
                archetype = SpeciesArchetype.Elf;
                break;

            case EcologyCreatureCategory.ForgottenBeasts:
                trophic = TrophicLevel.ApexPredator;
                isNocturnal = true;
                isCarnivore = true;
                archetype = SpeciesArchetype.SubterraneanLizard;
                break;

            case EcologyCreatureCategory.Troglodytes:
                trophic = TrophicLevel.SecondaryConsumer;
                isNocturnal = true;
                isCarnivore = true;
                archetype = SpeciesArchetype.Troglodyte;
                break;

            case EcologyCreatureCategory.GraduatedGenetics:
            default:
                trophic = TrophicLevel.SecondaryConsumer;
                isNocturnal = true;
                isCarnivore = true;
                archetype = SpeciesArchetype.Troglodyte;
                break;
        }
    }

    public static TrophicLevel ResolvePreyTrophicLevel(TrophicLevel consumerTrophic, bool isCarnivore)
    {
        if (!isCarnivore)
        {
            return TrophicLevel.PrimaryProducer;
        }

        return consumerTrophic switch
        {
            TrophicLevel.ApexPredator => TrophicLevel.SecondaryConsumer,
            TrophicLevel.SecondaryConsumer => TrophicLevel.PrimaryConsumer,
            TrophicLevel.Scavenger => TrophicLevel.PrimaryConsumer,
            _ => TrophicLevel.PrimaryProducer
        };
    }

    /// <summary>
    /// Steps one <see cref="UnifiedCreatureSomaticRecord"/> across a 60Hz tick:
    /// updates hunger burn, circadian sleep/rest, fear, stamina, and consumes real flora/prey biomass
    /// from <see cref="CavernFloraSimEngine"/>, <see cref="VoxelWorld"/>, <see cref="FoodWebEcosystem"/>,
    /// and <see cref="AutonomousOffscreenEcosystem"/> with 0B steady-state GC.
    /// </summary>
    public static void StepRecord(
        ref UnifiedCreatureSomaticRecord rec,
        ulong microTickIndex,
        float daylight01,
        float hazard01,
        FoodWebEcosystem? foodWeb,
        AutonomousOffscreenEcosystem? offscreen,
        CavernFloraSimEngine? floraEngine,
        VoxelWorld? voxelWorld,
        out float floraConsumedKg,
        out float preyConsumedKg)
    {
        floraConsumedKg = 0.0f;
        preyConsumedKg = 0.0f;
        if (rec.IsAlive == 0)
        {
            return;
        }

        const float dt = SimulationConstants.FixedMicroDeltaTime;
        float effectiveThreat = MathF.Max(rec.ThreatLevel01, hazard01 > 0.25f ? hazard01 : 0.0f);
        bool wantsFood = rec.Somatic.Hunger01 > 0.35f;

        rec.Somatic.StepSomatic(
            microTickIndex,
            dt,
            daylight01,
            rec.IsExerting != 0,
            hasTarget: wantsFood,
            threatLevel01: effectiveThreat);

        // Decay external threat stimulus smoothly after step
        rec.ThreatLevel01 = MathF.Max(0.0f, rec.ThreatLevel01 - (0.04f * dt));

        if (rec.Somatic.IsSleeping != 0 || rec.Somatic.BehaviorMode == CreatureBehaviorMode.Fleeing)
        {
            return;
        }

        bool isNocturnal = rec.Somatic.IsNocturnal != 0;
        float circadianDrive = isNocturnal
            ? 0.45f + (0.95f * WorldDaylightCycle.ComputeNocturnalActivity01(daylight01))
            : 0.45f + (0.95f * Math.Clamp(daylight01, 0.0f, 1.0f));

        // Attempt real eating when hungry or actively foraging/hunting
        if (rec.Somatic.Hunger01 >= 0.40f && (rec.Somatic.Stamina01 > 0.08f || rec.Somatic.Hunger01 >= 0.80f))
        {
            float safeMass = MathF.Max(1.0f, rec.MassKg * MathF.Max(0.35f, rec.Somatic.SizeScale));
            float demandKg = MathF.Max(0.01f, safeMass * 0.0012f * circadianDrive);

            if (rec.Somatic.IsCarnivore == 0)
            {
                floraConsumedKg = TryConsumeFlora(
                    ref rec,
                    demandKg,
                    safeMass,
                    microTickIndex,
                    floraEngine,
                    voxelWorld,
                    foodWeb,
                    offscreen);
            }
            else
            {
                TrophicLevel preyTier = ResolvePreyTrophicLevel(rec.Trophic, isCarnivore: true);
                preyConsumedKg = TryConsumePrey(
                    ref rec,
                    preyTier,
                    demandKg,
                    safeMass,
                    microTickIndex,
                    foodWeb,
                    offscreen);
            }
        }
    }

    public static float TryConsumeFlora(
        ref UnifiedCreatureSomaticRecord rec,
        float demandKg,
        float consumerMassKg,
        ulong microTickIndex,
        CavernFloraSimEngine? floraEngine,
        VoxelWorld? voxelWorld,
        FoodWebEcosystem? foodWeb,
        AutonomousOffscreenEcosystem? offscreen)
    {
        float consumed = 0.0f;

        // 1. Real voxel / CavernFloraSimEngine mature crop or canopy harvest near creature
        if (floraEngine != null && voxelWorld != null)
        {
            var crops = floraEngine.Crops;
            const float forageReachSq = 36.0f * 36.0f;
            for (int i = 0; i < crops.Length; i++)
            {
                ref readonly var crop = ref crops[i];
                if (!crop.Active || crop.Stage != FungalGrowthStage.Mature)
                {
                    continue;
                }

                float dx = (crop.WorldX + 0.5f) - rec.Position.X;
                float dy = crop.WorldY - rec.Position.Y;
                float dz = (crop.WorldZ + 0.5f) - rec.Position.Z;
                if ((dx * dx) + (dy * dy) + (dz * dz) > forageReachSq)
                {
                    continue;
                }

                if (floraEngine.HarvestCrop(crop.WorldX, crop.WorldY, crop.WorldZ, voxelWorld, out var yield) && yield.PlumpHelmets > 0)
                {
                    float cropKg = yield.PlumpHelmets * 2.5f;
                    rec.Somatic.ConsumePreyBiomass(cropKg, consumerMassKg, foodWeb: null, microTickIndex: microTickIndex);
                    consumed += cropKg;
                    break;
                }
            }

            if (consumed <= 0.0f)
            {
                int cx = (int)MathF.Floor(rec.Position.X);
                int cy = (int)MathF.Floor(rec.Position.Y);
                int cz = (int)MathF.Floor(rec.Position.Z);
                for (int dx = -2; dx <= 2 && consumed <= 0.0f; dx++)
                {
                    for (int dz = -2; dz <= 2 && consumed <= 0.0f; dz++)
                    {
                        for (int dy = -1; dy <= 2; dy++)
                        {
                            MaterialId mat = voxelWorld.GetVoxel(cx + dx, cy + dy, cz + dz).Material;
                            if (mat == MaterialId.FloraSporeCap &&
                                floraEngine.HarvestCanopy(cx + dx, cy + dy, cz + dz, voxelWorld, out var canopy) &&
                                canopy.ForagedCaps > 0)
                            {
                                float capKg = canopy.ForagedCaps * 2.0f;
                                rec.Somatic.ConsumePreyBiomass(capKg, consumerMassKg, foodWeb: null, microTickIndex: microTickIndex);
                                consumed += capKg;
                                break;
                            }
                        }
                    }
                }
            }
        }

        // 2. Macro FoodWebEcosystem primary producer biomass harvest
        if (consumed < demandKg && foodWeb != null)
        {
            float taken = rec.Somatic.ConsumePreyBiomass(
                demandKg - consumed,
                consumerMassKg,
                foodWeb,
                predatorSpeciesId: null,
                preySpeciesId: null,
                fallbackPreyLevel: TrophicLevel.PrimaryProducer,
                microTickIndex: microTickIndex);
            consumed += taken;
        }

        // 3. Offscreen macro room primary producer register fallback
        if (consumed < demandKg && offscreen != null)
        {
            float takenOff = HarvestOffscreenRegister(offscreen, TrophicLevel.PrimaryProducer, demandKg - consumed);
            if (takenOff > 0.0f)
            {
                rec.Somatic.ConsumePreyBiomass(takenOff, consumerMassKg, foodWeb: null, microTickIndex: microTickIndex);
                consumed += takenOff;
            }
        }

        rec.FloraBiomassConsumedKg += consumed;
        return consumed;
    }

    public static float TryConsumePrey(
        ref UnifiedCreatureSomaticRecord rec,
        TrophicLevel preyTier,
        float demandKg,
        float consumerMassKg,
        ulong microTickIndex,
        FoodWebEcosystem? foodWeb,
        AutonomousOffscreenEcosystem? offscreen)
    {
        float consumed = 0.0f;
        if (foodWeb != null)
        {
            consumed += rec.Somatic.ConsumePreyBiomass(
                demandKg,
                consumerMassKg,
                foodWeb,
                predatorSpeciesId: null,
                preySpeciesId: null,
                fallbackPreyLevel: preyTier,
                microTickIndex: microTickIndex);
        }

        if (consumed < demandKg && offscreen != null)
        {
            float takenOff = HarvestOffscreenRegister(offscreen, preyTier, demandKg - consumed);
            if (takenOff > 0.0f)
            {
                rec.Somatic.ConsumePreyBiomass(takenOff, consumerMassKg, foodWeb: null, microTickIndex: microTickIndex);
                consumed += takenOff;
            }
        }

        rec.PreyBiomassConsumedKg += consumed;
        return consumed;
    }

    private static float HarvestOffscreenRegister(
        AutonomousOffscreenEcosystem offscreen,
        TrophicLevel targetLevel,
        float demandKg)
    {
        if (demandKg <= 0.0f) return 0.0f;
        float harvested = 0.0f;

        if (offscreen.Rooms is System.Collections.Generic.Dictionary<int, AutonomousOffscreenEcosystem.MacroRoom> roomDict)
        {
            foreach (var kvp in roomDict)
            {
                var registers = kvp.Value.BiomassRegisters;
                for (int i = 0; i < registers.Count; i++)
                {
                    var reg = registers[i];
                    if (reg.Level == targetLevel && reg.CurrentBiomass > 0.01f)
                    {
                        float taken = reg.HarvestBiomass(demandKg - harvested);
                        registers[i] = reg;
                        harvested += taken;
                        if (harvested >= demandKg) return harvested;
                    }
                }
            }
        }

        return harvested;
    }
}
