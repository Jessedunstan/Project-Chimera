using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Ecology.Territory;
using Chimera.Core.Genetics;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology;

/// <summary>
/// Unmanaged telemetry snapshot unifying macro food-web biomass, off-screen room populations,
/// realized creature behavior/hunger, shelter refuge admissions, hibernation, scent gradients,
/// deterministic <see cref="Daylight01"/>, flora/prey consumption, and 10-category somatic homeostasis.
/// Blittable for lock-free <see cref="Chimera.Core.Presentation.DoubleBufferedSnapshot{T}"/> exchange.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct EcologyRealizationSnapshot
{
    public ulong MicroTickIndex;
    public float ActiveBiomassKg;
    public int OffscreenCreatureCount;
    public int HibernatingCount;
    public int RefugeAdmissions;
    public float DiluvianHazardLevel;
    public float ScentGradientPeak;
    public int RealizedCreatureCount;
    public int StarvingCount;
    public int StarvationDeaths;
    public byte CycleClosed;
    public float Daylight01;
    public float FloraBiomassConsumedKg;
    public int RegisteredSomaticCount;
    public int SleepingSomaticCount;
    public int DiurnalForagingCount;
    public int NocturnalPredatorActiveCount;
    public float MeanSomaticHunger01;
    public float MeanSomaticFatigue01;
    public float MeanSomaticFear01;
    public float MeanSomaticStamina01;
}

/// <summary>
/// Pure C# bridge synchronizing <see cref="FoodWebEcosystem"/>, <see cref="CavernFloraSimEngine"/>,
/// <see cref="TrophicBiomassRegister"/>, <see cref="AutonomousOffscreenEcosystem"/>,
/// <see cref="ShelterDenRefugeController"/>, realized <see cref="DynamicCreatureStateMachine"/> instances,
/// and all 10 <see cref="EcologyCreatureCategory"/> somatic/genomic cohorts with zero steady-state GC allocations.
/// </summary>
public sealed class UnifiedEcologyRealizationBridge
{
    private const int TrophicLevelCount = 5;
    private const int MaxTrackedEntities = 256;

    private readonly ulong[] _trackedEntityIds = new ulong[MaxTrackedEntities];
    private readonly byte[] _previouslyStarving = new byte[MaxTrackedEntities];
    private int _trackedEntityCount;

    private readonly ulong[] _admittedEntityIds = new ulong[MaxTrackedEntities];
    private int _admittedEntityCount;

    private readonly UnifiedCreatureSomaticRecord[] _somaticRecords = new UnifiedCreatureSomaticRecord[MaxTrackedEntities];
    private int _somaticCount;

    private TerritoryGrid? _territoryGrid;
    private CavernFloraSimEngine? _floraEngine;
    private VoxelWorld? _voxelWorld;
    private bool _cycleActive;
    private bool _hibernationEvaluatedThisCycle;
    private int _lastCycleHibernatingCount;
    private int _totalStarvationDeaths;

    /// <summary>Normalized surface daylight [0, 1] computed deterministically from <c>microTickIndex</c>.</summary>
    public float CurrentDaylight01 { get; private set; } = 1.0f;

    /// <summary>Period in 60Hz ticks for one full 24h day/night cycle.</summary>
    public ulong DayLengthTicks { get; set; } = WorldDaylightCycle.DefaultDayLengthTicks;

    /// <summary>Optional test override for <see cref="CurrentDaylight01"/>. When null, computed from <c>microTickIndex</c>.</summary>
    public float? Daylight01Override { get; set; }

    public float TotalFloraBiomassConsumedKg { get; private set; }
    public float TotalPreyBiomassConsumedKg { get; private set; }
    public int RegisteredSomaticCount => _somaticCount;
    public ReadOnlySpan<UnifiedCreatureSomaticRecord> SomaticRecords => _somaticRecords.AsSpan(0, _somaticCount);

    /// <summary>
    /// Optionally binds a <see cref="TerritoryGrid"/> so <see cref="SyncAndStep"/> samples
    /// real 3D pheromone/blood scent gradients around active creatures with 0B GC.
    /// </summary>
    public void BindTerritoryGrid(TerritoryGrid? territoryGrid)
    {
        _territoryGrid = territoryGrid;
    }

    /// <summary>
    /// Optionally binds a <see cref="CavernFloraSimEngine"/> and <see cref="VoxelWorld"/> so herbivores
    /// and foragers consume real mature crops and fungal canopies with 0B GC.
    /// </summary>
    public void BindFloraEngine(CavernFloraSimEngine? floraEngine, VoxelWorld? voxelWorld = null)
    {
        _floraEngine = floraEngine;
        _voxelWorld = voxelWorld;
    }

    /// <summary>
    /// Registers or updates a creature in the unified 10-category somatic &amp; <see cref="MultiSpeciesGenome"/> pool (0B GC).
    /// </summary>
    public int RegisterOrUpdateCreature(
        ulong entityId,
        EcologyCreatureCategory category,
        in MultiSpeciesGenome genome,
        Vector3 position,
        float massKg,
        float initialHunger01 = 0.25f)
    {
        UnifiedEcologySomaticRoster.ResolveDefaultProfile(
            category,
            out TrophicLevel defaultTrophic,
            out bool defaultNocturnal,
            out bool defaultCarnivore,
            out _);

        return RegisterOrUpdateCreature(
            entityId,
            category,
            in genome,
            position,
            massKg,
            defaultTrophic,
            defaultNocturnal,
            defaultCarnivore,
            initialHunger01);
    }

    /// <summary>
    /// Registers or updates a creature with explicit trophic and circadian flags (0B GC).
    /// </summary>
    public int RegisterOrUpdateCreature(
        ulong entityId,
        EcologyCreatureCategory category,
        in MultiSpeciesGenome genome,
        Vector3 position,
        float massKg,
        TrophicLevel trophic,
        bool isNocturnal,
        bool isCarnivore,
        float initialHunger01 = 0.25f)
    {
        int idx = FindSomaticIndex(entityId, category);
        if (idx >= 0)
        {
            ref var existing = ref _somaticRecords[idx];
            existing.Genome = genome;
            existing.Somatic.ApplyGenome(in genome);
            existing.Somatic.IsNocturnal = isNocturnal ? (byte)1 : (byte)0;
            existing.Somatic.IsCarnivore = isCarnivore ? (byte)1 : (byte)0;
            existing.Trophic = trophic;
            existing.Position = position;
            existing.MassKg = MathF.Max(0.25f, massKg);
            existing.IsAlive = 1;
            return idx;
        }

        if (_somaticCount >= MaxTrackedEntities)
        {
            return -1;
        }

        idx = _somaticCount++;
        _somaticRecords[idx] = new UnifiedCreatureSomaticRecord
        {
            EntityId = entityId,
            Category = category,
            Trophic = trophic,
            IsAlive = 1,
            IsExerting = 0,
            Genome = genome,
            Somatic = CreatureSomaticState.FromMultiSpeciesGenome(in genome, isNocturnal, isCarnivore, initialHunger01, CurrentDaylight01),
            Position = position,
            MassKg = MathF.Max(0.25f, massKg),
            ThreatLevel01 = 0.0f
        };
        return idx;
    }

    public bool TryGetCreatureSomatic(ulong entityId, out UnifiedCreatureSomaticRecord record)
    {
        for (int i = 0; i < _somaticCount; i++)
        {
            if (_somaticRecords[i].EntityId == entityId)
            {
                record = _somaticRecords[i];
                return true;
            }
        }
        record = default;
        return false;
    }

    public bool TryGetCreatureSomatic(ulong entityId, EcologyCreatureCategory category, out UnifiedCreatureSomaticRecord record)
    {
        int idx = FindSomaticIndex(entityId, category);
        if (idx >= 0)
        {
            record = _somaticRecords[idx];
            return true;
        }
        record = default;
        return false;
    }

    public bool TrySetCreatureThreat(ulong entityId, float threatLevel01, bool isExerting = false)
    {
        for (int i = 0; i < _somaticCount; i++)
        {
            if (_somaticRecords[i].EntityId == entityId)
            {
                _somaticRecords[i].ThreatLevel01 = Math.Clamp(threatLevel01, 0.0f, 1.0f);
                _somaticRecords[i].IsExerting = isExerting ? (byte)1 : (byte)0;
                return true;
            }
        }
        return false;
    }

    public void SyncCentipede(ulong entityId, CentipedeKinematicsEngine engine, in MultiSpeciesGenome genome, Vector3 position)
    {
        engine.ApplyGenome(in genome);
        int idx = RegisterOrUpdateCreature(entityId, EcologyCreatureCategory.Centipede, in genome, position, engine.SegmentCount * 4.0f, TrophicLevel.SecondaryConsumer, isNocturnal: true, isCarnivore: true, engine.Somatic.Hunger01);
        if (idx >= 0)
        {
            _somaticRecords[idx].Somatic = engine.Somatic;
            _somaticRecords[idx].Somatic.ApplyGenome(in genome);
        }
    }

    public void SyncDropbug(ulong entityId, DropbugAmbushEngine engine, in MultiSpeciesGenome genome)
    {
        engine.ApplyGenome(in genome);
        int idx = RegisterOrUpdateCreature(entityId, EcologyCreatureCategory.Dropbug, in genome, engine.Position, engine.MassKg, TrophicLevel.SecondaryConsumer, isNocturnal: true, isCarnivore: true, engine.Somatic.Hunger01);
        if (idx >= 0)
        {
            _somaticRecords[idx].Somatic = engine.Somatic;
            _somaticRecords[idx].Somatic.ApplyGenome(in genome);
        }
    }

    public void SyncVulture(ulong entityId, VultureKinematicsAndHarpoonEngine engine, in MultiSpeciesGenome genome)
    {
        engine.ApplyGenome(in genome);
        int idx = RegisterOrUpdateCreature(entityId, EcologyCreatureCategory.Vulture, in genome, engine.TorsoPosition, VultureKinematicsAndHarpoonEngine.TotalMassKg, TrophicLevel.ApexPredator, isNocturnal: false, isCarnivore: true, engine.Somatic.Hunger01);
        if (idx >= 0)
        {
            _somaticRecords[idx].Somatic = engine.Somatic;
            _somaticRecords[idx].Somatic.ApplyGenome(in genome);
        }
    }

    public void SyncScavenger(ulong entityId, ScavengerTribeAndBallisticsEngine engine, in MultiSpeciesGenome genome, Vector3 position)
    {
        engine.ApplyGenome(in genome);
        int idx = RegisterOrUpdateCreature(entityId, EcologyCreatureCategory.Scavenger, in genome, position, engine.BodyMassKg, TrophicLevel.PrimaryConsumer, isNocturnal: false, isCarnivore: false, engine.Somatic.Hunger01);
        if (idx >= 0)
        {
            _somaticRecords[idx].Somatic = engine.Somatic;
            _somaticRecords[idx].Somatic.ApplyGenome(in genome);
        }
    }

    public void SyncLizard(ulong entityId, ref CavernLizardState lizard, ref CreatureSomaticState somatic, in MultiSpeciesGenome genome)
    {
        somatic.ApplyGenome(in genome);
        int idx = RegisterOrUpdateCreature(entityId, EcologyCreatureCategory.Lizards, in genome, lizard.Position, 35.0f, TrophicLevel.SecondaryConsumer, isNocturnal: true, isCarnivore: true, somatic.Hunger01);
        if (idx >= 0)
        {
            _somaticRecords[idx].Somatic = somatic;
        }
    }

    public void SyncMarine(ulong entityId, MarineEcologyEngine engine, int index, in MultiSpeciesGenome genome, Vector3 position, bool isNocturnal = false, bool isCarnivore = false)
    {
        engine.ApplyGenome(index, in genome);
        int idx = RegisterOrUpdateCreature(entityId, EcologyCreatureCategory.Marine, in genome, position, 60.0f, isCarnivore ? TrophicLevel.SecondaryConsumer : TrophicLevel.PrimaryConsumer, isNocturnal, isCarnivore);
        if (idx >= 0 && engine.TryGetSomaticState(index, out var som))
        {
            _somaticRecords[idx].Somatic = som;
            _somaticRecords[idx].Somatic.ApplyGenome(in genome);
        }
    }

    public void SyncSky(ulong entityId, SkyCreatureEcologyEngine engine, int index, in MultiSpeciesGenome genome)
    {
        engine.ApplyGenome(index, in genome);
        Vector3 pos = (uint)index < (uint)engine.CreatureCount ? engine.Creatures[index].Position : Vector3.Zero;
        float mass = (uint)index < (uint)engine.CreatureCount ? engine.Creatures[index].DryMassKg : 320.0f;
        int idx = RegisterOrUpdateCreature(entityId, EcologyCreatureCategory.Sky, in genome, pos, mass, TrophicLevel.PrimaryConsumer, isNocturnal: false, isCarnivore: false);
        if (idx >= 0 && (uint)index < (uint)engine.Somatics.Length)
        {
            _somaticRecords[idx].Somatic = engine.Somatics[index];
            _somaticRecords[idx].Somatic.ApplyGenome(in genome);
        }
    }

    public void SyncForgottenBeast(ref DfBeastInstance beast, in MultiSpeciesGenome genome)
    {
        bool isNocturnal = true;
        bool isCarnivore = true;
        int idx = RegisterOrUpdateCreature(beast.EntityId, EcologyCreatureCategory.ForgottenBeasts, in genome, beast.Position, beast.Descriptor.MassKg, TrophicLevel.ApexPredator, isNocturnal, isCarnivore, beast.Vitality.Hunger01);
        if (idx >= 0)
        {
            ref var rec = ref _somaticRecords[idx];
            rec.IsAlive = beast.IsAlive;
            rec.IsExerting = beast.Velocity.LengthSquared() > 1.0f ? (byte)1 : (byte)0;
            beast.Vitality.MetabolicRate = rec.Somatic.MetabolismScale;
            beast.Vitality.BodyScale = rec.Somatic.SizeScale;
            beast.Vitality.Hunger01 = rec.Somatic.Hunger01;
            beast.Vitality.RestEnergy01 = 1.0f - rec.Somatic.Fatigue01;
            beast.Vitality.Fear01 = rec.Somatic.Fear01;
            beast.Vitality.Stamina01 = rec.Somatic.Stamina01;
        }
    }

    public void SyncTroglodyte(ulong entityId, ref CreatureSomaticState somatic, in MultiSpeciesGenome genome, Vector3 position, float massKg = 65.0f)
    {
        somatic.ApplyGenome(in genome);
        int idx = RegisterOrUpdateCreature(entityId, EcologyCreatureCategory.Troglodytes, in genome, position, massKg, TrophicLevel.SecondaryConsumer, isNocturnal: true, isCarnivore: true, somatic.Hunger01);
        if (idx >= 0)
        {
            _somaticRecords[idx].Somatic = somatic;
        }
    }

    public void SyncGraduatedGenetics(EvolutionaryPhenotypeCreatureAI ai)
    {
        bool isNocturnal = ai.Genome.Species is SpeciesArchetype.Troglodyte or SpeciesArchetype.SubterraneanLizard;
        bool isCarnivore = ai.Genome.Species is SpeciesArchetype.SubterraneanLizard or SpeciesArchetype.Troglodyte;
        int idx = RegisterOrUpdateCreature(
            ai.EntityId,
            EcologyCreatureCategory.GraduatedGenetics,
            in ai.Genome,
            ai.Position,
            ai.BaseMassKg,
            isCarnivore ? TrophicLevel.SecondaryConsumer : TrophicLevel.PrimaryConsumer,
            isNocturnal,
            isCarnivore,
            ai.HungerRatio);
        if (idx >= 0)
        {
            ref var rec = ref _somaticRecords[idx];
            rec.IsAlive = ai.HealthRatio > 0.0f ? (byte)1 : (byte)0;
            rec.IsExerting = ai.State is RealizedBehaviorState.Hunting or RealizedBehaviorState.Fleeing ? (byte)1 : (byte)0;
            ai.HungerRatio = rec.Somatic.Hunger01;
        }
    }

    /// <summary>
    /// Resets cycle tracking state (admissions, hibernation latch, starvation history, 10-category somatic pool).
    /// </summary>
    public void Reset()
    {
        Array.Clear(_trackedEntityIds, 0, _trackedEntityIds.Length);
        Array.Clear(_previouslyStarving, 0, _previouslyStarving.Length);
        Array.Clear(_admittedEntityIds, 0, _admittedEntityIds.Length);
        Array.Clear(_somaticRecords, 0, _somaticCount);
        _trackedEntityCount = 0;
        _admittedEntityCount = 0;
        _somaticCount = 0;
        _cycleActive = false;
        _hibernationEvaluatedThisCycle = false;
        _lastCycleHibernatingCount = 0;
        _totalStarvationDeaths = 0;
        CurrentDaylight01 = 1.0f;
        TotalFloraBiomassConsumedKg = 0.0f;
        TotalPreyBiomassConsumedKg = 0.0f;
    }

    /// <summary>
    /// Synchronizes food-web biomass, off-screen macro rooms, shelter refuge hibernation,
    /// deterministic <c>Daylight01</c>, and realized creature hunger/vitality across a single deterministic 60Hz tick (0B steady-state GC).
    /// </summary>
    public void SyncAndStep(
        ulong microTickIndex,
        FoodWebEcosystem foodWeb,
        AutonomousOffscreenEcosystem offscreen,
        TrophicBiomassRegister biomass,
        ref ShelterDenRefugeController refuge,
        Span<DynamicCreatureStateMachine> stateMachines,
        float diluvianHazard01,
        out EcologyRealizationSnapshot snapshot)
        => SyncAndStep(
            microTickIndex,
            foodWeb,
            offscreen,
            biomass,
            ref refuge,
            stateMachines,
            diluvianHazard01,
            _floraEngine,
            _voxelWorld,
            out snapshot);

    /// <summary>
    /// Synchronizes food-web biomass, <see cref="CavernFloraSimEngine"/> crops, off-screen macro rooms,
    /// shelter refuge hibernation, deterministic <c>Daylight01</c>, realized creatures, and all 10-category
    /// somatic records across a single deterministic 60Hz tick (0B steady-state GC).
    /// </summary>
    public void SyncAndStep(
        ulong microTickIndex,
        FoodWebEcosystem foodWeb,
        AutonomousOffscreenEcosystem offscreen,
        TrophicBiomassRegister biomass,
        ref ShelterDenRefugeController refuge,
        Span<DynamicCreatureStateMachine> stateMachines,
        float diluvianHazard01,
        CavernFloraSimEngine? floraEngine,
        VoxelWorld? voxelWorld,
        out EcologyRealizationSnapshot snapshot)
    {
        float hazard01 = Math.Clamp(diluvianHazard01, 0.0f, 1.0f);
        float daylight01 = Daylight01Override.HasValue
            ? Math.Clamp(Daylight01Override.Value, 0.0f, 1.0f)
            : WorldDaylightCycle.ComputeDaylight01(microTickIndex, DayLengthTicks);
        CurrentDaylight01 = daylight01;

        Span<float> foodWebBiomassByLevel = stackalloc float[TrophicLevelCount];
        Span<float> foodWebCapByLevel = stackalloc float[TrophicLevelCount];
        Span<float> offscreenBiomassByLevel = stackalloc float[TrophicLevelCount];
        Span<float> offscreenCapByLevel = stackalloc float[TrophicLevelCount];

        float foodWebTotalBiomass = GatherFoodWebBiomass(foodWeb, foodWebBiomassByLevel, foodWebCapByLevel);

        int biomassLvl = Math.Clamp((int)biomass.Level, 0, TrophicLevelCount - 1);
        foodWebBiomassByLevel[biomassLvl] += MathF.Max(0.0f, biomass.CurrentBiomass);
        foodWebCapByLevel[biomassLvl] += MathF.Max(0.01f, biomass.CarryingCapacity);

        float offscreenRegisterBiomass = SynchronizeOffscreenRooms(
            offscreen,
            foodWebBiomassByLevel,
            foodWebCapByLevel,
            offscreenBiomassByLevel,
            offscreenCapByLevel);

        int offscreenAliveCount = 0;
        int offscreenInDenCount = 0;
        float offscreenCreatureBiomass = SynchronizeOffscreenCreatures(
            offscreen,
            stateMachines,
            foodWebBiomassByLevel,
            foodWebCapByLevel,
            daylight01,
            out offscreenAliveCount,
            out offscreenInDenCount);

        float realizedBiomass = 0.0f;
        int realizedAliveCount = 0;
        int starvingCount = 0;
        int inShelterCount = 0;
        float scentPeak = 0.0f;
        int diurnalForagingCount = 0;
        int nocturnalPredatorActiveCount = 0;
        float floraConsumedThisTickKg = 0.0f;

        for (int i = 0; i < stateMachines.Length; i++)
        {
            var sm = stateMachines[i];
            if (sm == null || sm.HealthRatio <= 0.0f)
            {
                continue;
            }

            realizedAliveCount++;
            realizedBiomass += MathF.Max(0.0f, sm.MassKg);

            TrophicLevel preyTier = ResolveTargetPreyTier(sm.SpeciesId);
            float preySaturation = ComputeCombinedSaturation(
                preyTier,
                foodWebBiomassByLevel,
                foodWebCapByLevel,
                offscreenBiomassByLevel,
                offscreenCapByLevel);

            if (sm.State == RealizedBehaviorState.InShelter)
            {
                inShelterCount++;
                if (hazard01 >= 0.35f && refuge != null)
                {
                    refuge.TryAdmitCreature(sm.EntityId, sm.Position, maxAdmitDistance: 3.0f);
                }
            }
            else
            {
                if (sm.State == RealizedBehaviorState.ShelterSeeking && hazard01 >= 0.35f && refuge != null)
                {
                    if (refuge.TryAdmitCreature(sm.EntityId, sm.Position, maxAdmitDistance: 2.5f))
                    {
                        inShelterCount++;
                    }
                }

                StepRealizedHungerAndVitality(
                    sm,
                    preyTier,
                    preySaturation,
                    daylight01,
                    foodWeb,
                    offscreen,
                    floraEngine,
                    voxelWorld,
                    out bool activeForager,
                    out bool activeNocturnalPredator,
                    out float floraTakenKg);
                if (activeForager) diurnalForagingCount++;
                if (activeNocturnalPredator) nocturnalPredatorActiveCount++;
                floraConsumedThisTickKg += floraTakenKg;
            }

            if (sm.HungerRatio >= 0.80f)
            {
                starvingCount++;
            }

            float localScent = EvaluateCreatureScentPeak(sm);
            if (localScent > scentPeak)
            {
                scentPeak = localScent;
            }
        }

        // Step unified 10-category somatic & MultiSpeciesGenome roster
        int sleepingSomaticCount = 0;
        float sumHunger = 0.0f;
        float sumFatigue = 0.0f;
        float sumFear = 0.0f;
        float sumStamina = 0.0f;
        int aliveSomaticCount = 0;

        for (int i = 0; i < _somaticCount; i++)
        {
            ref var rec = ref _somaticRecords[i];
            if (rec.IsAlive == 0) continue;

            UnifiedEcologySomaticRoster.StepRecord(
                ref rec,
                microTickIndex,
                daylight01,
                hazard01,
                foodWeb,
                offscreen,
                floraEngine,
                voxelWorld,
                out float recFloraKg,
                out float recPreyKg);

            floraConsumedThisTickKg += recFloraKg;
            TotalFloraBiomassConsumedKg += recFloraKg;
            TotalPreyBiomassConsumedKg += recPreyKg;

            aliveSomaticCount++;
            if (rec.Somatic.IsSleeping != 0) sleepingSomaticCount++;
            else if (rec.Somatic.IsNocturnal != 0 && rec.Somatic.IsCarnivore != 0 && WorldDaylightCycle.IsNocturnalActiveWindow(daylight01))
                nocturnalPredatorActiveCount++;
            else if (rec.Somatic.IsNocturnal == 0 && WorldDaylightCycle.IsDiurnalActiveWindow(daylight01))
                diurnalForagingCount++;

            sumHunger += rec.Somatic.Hunger01;
            sumFatigue += rec.Somatic.Fatigue01;
            sumFear += rec.Somatic.Fear01;
            sumStamina += rec.Somatic.Stamina01;
        }

        TotalFloraBiomassConsumedKg += floraConsumedThisTickKg;

        int currentRefugeOccupants = CountAndTrackRefugeAdmissions(refuge);

        if (hazard01 >= 0.35f)
        {
            _cycleActive = true;
        }

        bool cycleClosedThisTick = false;
        bool shouldEvaluateHibernation =
            !_hibernationEvaluatedThisCycle &&
            (hazard01 >= 0.95f || (_cycleActive && hazard01 < 0.20f));

        if (shouldEvaluateHibernation && refuge != null)
        {
            _hibernationEvaluatedThisCycle = true;
            cycleClosedThisTick = true;
            _lastCycleHibernatingCount = EvaluateCycleHibernation(
                refuge,
                stateMachines,
                offscreen,
                hazard01);
        }

        int hibernatingCount;
        if (_hibernationEvaluatedThisCycle)
        {
            hibernatingCount = Math.Max(_lastCycleHibernatingCount, inShelterCount);
        }
        else if (hazard01 >= 0.70f)
        {
            hibernatingCount = Math.Max(currentRefugeOccupants, inShelterCount + offscreenInDenCount);
        }
        else
        {
            hibernatingCount = 0;
        }

        if (_cycleActive && hazard01 < 0.20f)
        {
            _cycleActive = false;
            _hibernationEvaluatedThisCycle = false;
            _admittedEntityCount = 0;
            Array.Clear(_admittedEntityIds, 0, _admittedEntityIds.Length);
        }

        float totalActiveBiomass =
            foodWebTotalBiomass +
            (offscreen != null ? offscreenRegisterBiomass : MathF.Max(0.0f, biomass.CurrentBiomass)) +
            offscreenCreatureBiomass +
            realizedBiomass;

        float invSomatic = aliveSomaticCount > 0 ? 1.0f / aliveSomaticCount : 0.0f;

        snapshot = new EcologyRealizationSnapshot
        {
            MicroTickIndex = microTickIndex,
            ActiveBiomassKg = totalActiveBiomass,
            OffscreenCreatureCount = offscreenAliveCount,
            HibernatingCount = hibernatingCount,
            RefugeAdmissions = Math.Max(_admittedEntityCount, currentRefugeOccupants),
            DiluvianHazardLevel = hazard01,
            ScentGradientPeak = scentPeak,
            RealizedCreatureCount = realizedAliveCount,
            StarvingCount = starvingCount,
            StarvationDeaths = _totalStarvationDeaths,
            CycleClosed = cycleClosedThisTick ? (byte)1 : (byte)0,
            Daylight01 = daylight01,
            FloraBiomassConsumedKg = TotalFloraBiomassConsumedKg,
            RegisteredSomaticCount = aliveSomaticCount,
            SleepingSomaticCount = sleepingSomaticCount,
            DiurnalForagingCount = diurnalForagingCount,
            NocturnalPredatorActiveCount = nocturnalPredatorActiveCount,
            MeanSomaticHunger01 = sumHunger * invSomatic,
            MeanSomaticFatigue01 = sumFatigue * invSomatic,
            MeanSomaticFear01 = sumFear * invSomatic,
            MeanSomaticStamina01 = sumStamina * invSomatic
        };
    }

    private int FindSomaticIndex(ulong entityId, EcologyCreatureCategory category)
    {
        for (int i = 0; i < _somaticCount; i++)
        {
            if (_somaticRecords[i].EntityId == entityId && _somaticRecords[i].Category == category)
            {
                return i;
            }
        }
        return -1;
    }

    private static float GatherFoodWebBiomass(
        FoodWebEcosystem? foodWeb,
        Span<float> biomassByLevel,
        Span<float> capByLevel)
    {
        if (foodWeb == null) return 0.0f;

        float total = 0.0f;
        if (foodWeb.Nodes is Dictionary<string, TrophicBiomassNode> dict)
        {
            foreach (var kvp in dict)
            {
                var node = kvp.Value;
                int idx = Math.Clamp((int)node.Level, 0, TrophicLevelCount - 1);
                biomassByLevel[idx] += MathF.Max(0.0f, node.CurrentBiomass);
                capByLevel[idx] += MathF.Max(1.0f, node.CarryingCapacityBiomass);
                total += MathF.Max(0.0f, node.CurrentBiomass);
            }
        }
        return total;
    }

    private static float SynchronizeOffscreenRooms(
        AutonomousOffscreenEcosystem? offscreen,
        ReadOnlySpan<float> foodWebBiomassByLevel,
        ReadOnlySpan<float> foodWebCapByLevel,
        Span<float> offscreenBiomassByLevel,
        Span<float> offscreenCapByLevel)
    {
        if (offscreen == null) return 0.0f;

        float totalRoomBiomass = 0.0f;
        if (offscreen.Rooms is Dictionary<int, AutonomousOffscreenEcosystem.MacroRoom> roomDict)
        {
            foreach (var kvp in roomDict)
            {
                var room = kvp.Value;
                var registers = room.BiomassRegisters;
                for (int i = 0; i < registers.Count; i++)
                {
                    var reg = registers[i];
                    int idx = Math.Clamp((int)reg.Level, 0, TrophicLevelCount - 1);

                    // Gently equilibrate regional register towards macro food-web trophic saturation
                    float webCap = foodWebCapByLevel[idx];
                    if (webCap > 0.01f && reg.CarryingCapacity > 0.01f)
                    {
                        float webSat = Math.Clamp(foodWebBiomassByLevel[idx] / webCap, 0.0f, 1.5f);
                        float regSat = reg.Saturation;
                        float deltaSat = (webSat - regSat) * 0.002f;
                        float deltaMass = deltaSat * reg.CarryingCapacity;
                        if (deltaMass > 0.0f)
                        {
                            reg.CurrentBiomass = Math.Clamp(reg.CurrentBiomass + deltaMass, 0.0f, reg.CarryingCapacity * 1.5f);
                        }
                        else if (deltaMass < 0.0f)
                        {
                            reg.HarvestBiomass(-deltaMass);
                        }
                        registers[i] = reg;
                    }

                    offscreenBiomassByLevel[idx] += MathF.Max(0.0f, reg.CurrentBiomass);
                    offscreenCapByLevel[idx] += MathF.Max(0.01f, reg.CarryingCapacity);
                    totalRoomBiomass += MathF.Max(0.0f, reg.CurrentBiomass);
                }
            }
        }
        return totalRoomBiomass;
    }

    private static float SynchronizeOffscreenCreatures(
        AutonomousOffscreenEcosystem? offscreen,
        Span<DynamicCreatureStateMachine> stateMachines,
        ReadOnlySpan<float> foodWebBiomassByLevel,
        ReadOnlySpan<float> foodWebCapByLevel,
        float daylight01,
        out int aliveCount,
        out int inDenCount)
    {
        aliveCount = 0;
        inDenCount = 0;
        if (offscreen == null) return 0.0f;

        float totalMass = 0.0f;
        var creatures = offscreen.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            var creature = creatures[i];
            if (!creature.IsAlive) continue;

            aliveCount++;
            if (creature.IsInDen) inDenCount++;
            totalMass += MathF.Max(0.0f, creature.MassKg);

            // Sync paired realized state machine if same EntityId exists
            bool matched = false;
            for (int s = 0; s < stateMachines.Length; s++)
            {
                var sm = stateMachines[s];
                if (sm != null && sm.EntityId == creature.EntityId)
                {
                    float avgSatisfaction = 0.5f * (creature.CaloricSatisfaction + (1.0f - sm.HungerRatio));
                    creature.CaloricSatisfaction = Math.Clamp(avgSatisfaction, 0.0f, 1.0f);
                    sm.HungerRatio = Math.Clamp(1.0f - avgSatisfaction, 0.0f, 1.0f);
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                int preyIdx = Math.Clamp((int)ResolveOffscreenPreyTier(creature.Level), 0, TrophicLevelCount - 1);
                float cap = foodWebCapByLevel[preyIdx];
                if (cap > 0.01f)
                {
                    bool isNocturnalPred = creature.Level is TrophicLevel.SecondaryConsumer or TrophicLevel.ApexPredator;
                    float circadianActivity = isNocturnalPred
                        ? 0.35f + (0.65f * WorldDaylightCycle.ComputeNocturnalActivity01(daylight01))
                        : 0.35f + (0.65f * Math.Clamp(daylight01, 0.0f, 1.0f));
                    float sat = Math.Clamp(foodWebBiomassByLevel[preyIdx] / cap, 0.0f, 1.0f);
                    float targetCal = Math.Clamp((0.35f + 0.65f * sat) * (0.75f + 0.25f * circadianActivity), 0.0f, 1.0f);
                    creature.CaloricSatisfaction = Math.Clamp(
                        creature.CaloricSatisfaction + (targetCal - creature.CaloricSatisfaction) * 0.005f,
                        0.0f,
                        1.0f);
                }
            }
        }

        return totalMass;
    }

    private static void StepRealizedHungerAndVitality(
        DynamicCreatureStateMachine sm,
        TrophicLevel preyTier,
        float preySaturation,
        float daylight01,
        FoodWebEcosystem? foodWeb,
        AutonomousOffscreenEcosystem? offscreen,
        CavernFloraSimEngine? floraEngine,
        VoxelWorld? voxelWorld,
        out bool activeDiurnalForager,
        out bool activeNocturnalPredator,
        out float floraHarvestedKg)
    {
        activeDiurnalForager = false;
        activeNocturnalPredator = false;
        floraHarvestedKg = 0.0f;

        bool isNocturnalPredator = sm.SpeciesId >= 2;
        bool isOffCycle = isNocturnalPredator ? (daylight01 > 0.72f) : (daylight01 < 0.35f);
        bool circadianRest = isOffCycle && sm.HungerRatio < 0.80f &&
                             sm.State != RealizedBehaviorState.Hunting &&
                             sm.State != RealizedBehaviorState.Fleeing;

        if (circadianRest)
        {
            // Circadian rest slows caloric burn and gently restores vitality
            sm.HungerRatio = MathF.Min(1.0f, sm.HungerRatio + 0.00020f);
            sm.HealthRatio = MathF.Min(1.0f, sm.HealthRatio + 0.00015f);
            return;
        }

        // Active metabolic burn
        float circadianActivity = isNocturnalPredator
            ? 0.65f + (0.75f * WorldDaylightCycle.ComputeNocturnalActivity01(daylight01))
            : 0.65f + (0.75f * Math.Clamp(daylight01, 0.0f, 1.0f));
        sm.HungerRatio = MathF.Min(1.0f, sm.HungerRatio + (0.00038f * circadianActivity));

        if (!isNocturnalPredator && WorldDaylightCycle.IsDiurnalActiveWindow(daylight01))
        {
            activeDiurnalForager = true;
        }
        else if (isNocturnalPredator && WorldDaylightCycle.IsNocturnalActiveWindow(daylight01))
        {
            activeNocturnalPredator = true;
        }

        bool isActivelyForaging = sm.State == RealizedBehaviorState.Hunting ||
                                  (sm.State == RealizedBehaviorState.Idle && sm.HungerRatio > 0.40f);

        if (isActivelyForaging && (preySaturation > 0.05f || (preyTier == TrophicLevel.PrimaryProducer && floraEngine != null)))
        {
            float huntMul = (sm.State == RealizedBehaviorState.Hunting ? 1.5f : 0.65f) * circadianActivity;
            float demandKg = MathF.Max(0.005f, sm.MassKg * 0.0005f * huntMul);
            float harvested = 0.0f;

            if (preyTier == TrophicLevel.PrimaryProducer && floraEngine != null && voxelWorld != null)
            {
                var crops = floraEngine.Crops;
                for (int i = 0; i < crops.Length; i++)
                {
                    ref readonly var crop = ref crops[i];
                    if (!crop.Active || crop.Stage != FungalGrowthStage.Mature) continue;
                    float dx = (crop.WorldX + 0.5f) - sm.Position.X;
                    float dz = (crop.WorldZ + 0.5f) - sm.Position.Z;
                    if ((dx * dx) + (dz * dz) <= 36.0f * 36.0f &&
                        floraEngine.HarvestCrop(crop.WorldX, crop.WorldY, crop.WorldZ, voxelWorld, out var yield) &&
                        yield.PlumpHelmets > 0)
                    {
                        float kg = yield.PlumpHelmets * 2.5f;
                        harvested += kg;
                        floraHarvestedKg += kg;
                        break;
                    }
                }
            }

            if (harvested < demandKg)
            {
                float taken = HarvestTrophicBiomass(preyTier, demandKg - harvested, foodWeb, offscreen);
                harvested += taken;
                if (preyTier == TrophicLevel.PrimaryProducer)
                {
                    floraHarvestedKg += taken;
                }
            }

            if (harvested > 0.0f)
            {
                float relief = Math.Clamp((harvested / demandKg) * 0.012f * huntMul, 0.0f, 0.05f);
                sm.HungerRatio = MathF.Max(0.0f, sm.HungerRatio - relief);
                sm.HealthRatio = MathF.Min(1.0f, sm.HealthRatio + 0.0003f);
            }
        }
        else if (preySaturation < 0.20f)
        {
            float scarcity = 1.0f - (preySaturation / 0.20f);
            sm.HungerRatio = MathF.Min(1.0f, sm.HungerRatio + 0.0012f * scarcity);
            if (sm.HungerRatio >= 0.98f)
            {
                sm.HealthRatio = MathF.Max(0.05f, sm.HealthRatio - 0.0004f);
            }
        }
    }

    private static float HarvestTrophicBiomass(
        TrophicLevel targetLevel,
        float demandKg,
        FoodWebEcosystem? foodWeb,
        AutonomousOffscreenEcosystem? offscreen)
    {
        float harvested = 0.0f;

        if (foodWeb != null && foodWeb.Nodes is Dictionary<string, TrophicBiomassNode> dict)
        {
            foreach (var kvp in dict)
            {
                var node = kvp.Value;
                if (node.Level == targetLevel && node.CurrentBiomass > 0.01f)
                {
                    harvested += node.HarvestBiomass(demandKg - harvested);
                    if (harvested >= demandKg) return harvested;
                }
            }
        }

        if (offscreen != null && offscreen.Rooms is Dictionary<int, AutonomousOffscreenEcosystem.MacroRoom> roomDict)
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

    private float EvaluateCreatureScentPeak(DynamicCreatureStateMachine sm)
    {
        float gridGrad = 0.0f;
        if (_territoryGrid != null)
        {
            int bx = (int)MathF.Floor(sm.Position.X);
            int by = (int)MathF.Floor(sm.Position.Y);
            int bz = (int)MathF.Floor(sm.Position.Z);
            if (_territoryGrid.EvaluateScentGradient(bx, by, bz, out Vector3 grad))
            {
                gridGrad = grad.Length();
            }
            else if (_territoryGrid.TryGetScent(bx, by, bz, out _, out float cellScent))
            {
                gridGrad = cellScent * 0.5f;
            }
        }

        // Physical scent emission fallback (territorial marking + wound/hunger scent)
        float woundOrPredatorScent =
            (sm.SpeciesId >= 2 ? 0.18f : 0.06f) +
            MathF.Max(0.0f, 1.0f - sm.HealthRatio) * 0.45f +
            (sm.State == RealizedBehaviorState.Hunting ? 0.15f : 0.0f);

        return MathF.Max(gridGrad, woundOrPredatorScent);
    }

    private int CountAndTrackRefugeAdmissions(ShelterDenRefugeController? refuge)
    {
        if (refuge == null) return 0;

        int activeOccupants = 0;
        if (refuge.Dens is Dictionary<int, ShelterDenRefugeController.StagedShelterDen> denDict)
        {
            foreach (var kvp in denDict)
            {
                var occupants = kvp.Value.OccupantIds;
                activeOccupants += occupants.Count;
                for (int i = 0; i < occupants.Count; i++)
                {
                    RecordCycleAdmission(occupants[i]);
                }
            }
        }
        return activeOccupants;
    }

    private int EvaluateCycleHibernation(
        ShelterDenRefugeController refuge,
        Span<DynamicCreatureStateMachine> stateMachines,
        AutonomousOffscreenEcosystem? offscreen,
        float hazard01)
    {
        int hibernators = 0;

        for (int i = 0; i < stateMachines.Length; i++)
        {
            var sm = stateMachines[i];
            if (sm == null || sm.HealthRatio <= 0.0f) continue;

            int foodPips = (int)MathF.Round((1.0f - Math.Clamp(sm.HungerRatio, 0.0f, 1.0f)) * 6.0f);
            int minSurvivePips = sm.SpeciesId >= 2 ? 3 : 2;
            bool wasStarving = GetWasStarving(sm.EntityId);

            HibernationResult result = refuge.EvaluateHibernation(
                sm.EntityId,
                foodPips,
                minSurvivePips,
                wasStarving,
                out int remainingPips);

            switch (result)
            {
                case HibernationResult.SuccessFull:
                    hibernators++;
                    SetWasStarving(sm.EntityId, false);
                    sm.HungerRatio = Math.Clamp(1.0f - (remainingPips / 6.0f), 0.0f, 1.0f);
                    break;

                case HibernationResult.SuccessStarvationPenalty:
                    hibernators++;
                    SetWasStarving(sm.EntityId, true);
                    sm.HungerRatio = 0.85f;
                    break;

                case HibernationResult.FailedStarvationDeath:
                    SetWasStarving(sm.EntityId, true);
                    _totalStarvationDeaths++;
                    sm.HealthRatio = 0.0f;
                    break;

                case HibernationResult.FailedLockedOut:
                    if (hazard01 >= 0.95f)
                    {
                        sm.HealthRatio = MathF.Max(0.0f, sm.HealthRatio - 0.25f);
                    }
                    break;
            }
        }

        if (offscreen != null)
        {
            var creatures = offscreen.Creatures;
            for (int i = 0; i < creatures.Count; i++)
            {
                var oc = creatures[i];
                if (!oc.IsAlive || !oc.IsInDen) continue;

                int foodPips = (int)MathF.Round(Math.Clamp(oc.CaloricSatisfaction, 0.0f, 1.0f) * 6.0f);
                bool wasStarving = GetWasStarving(oc.EntityId);
                var result = refuge.EvaluateHibernation(oc.EntityId, foodPips, 2, wasStarving, out int remainingPips);

                if (result == HibernationResult.SuccessFull)
                {
                    hibernators++;
                    SetWasStarving(oc.EntityId, false);
                    oc.CaloricSatisfaction = Math.Clamp(remainingPips / 6.0f, 0.0f, 1.0f);
                }
                else if (result == HibernationResult.SuccessStarvationPenalty)
                {
                    hibernators++;
                    SetWasStarving(oc.EntityId, true);
                    oc.CaloricSatisfaction = 0.15f;
                }
                else if (result == HibernationResult.FailedStarvationDeath)
                {
                    SetWasStarving(oc.EntityId, true);
                    _totalStarvationDeaths++;
                    oc.HealthRatio = 0.0f;
                }
                else
                {
                    // Offscreen creature is inside its abstract home den (not registered in physical StagedShelterDen)
                    hibernators++;
                }
            }
        }

        return hibernators;
    }

    private void RecordCycleAdmission(ulong entityId)
    {
        for (int i = 0; i < _admittedEntityCount; i++)
        {
            if (_admittedEntityIds[i] == entityId) return;
        }
        if (_admittedEntityCount < MaxTrackedEntities)
        {
            _admittedEntityIds[_admittedEntityCount++] = entityId;
        }
    }

    private bool GetWasStarving(ulong entityId)
    {
        for (int i = 0; i < _trackedEntityCount; i++)
        {
            if (_trackedEntityIds[i] == entityId)
            {
                return _previouslyStarving[i] != 0;
            }
        }
        return false;
    }

    private void SetWasStarving(ulong entityId, bool starving)
    {
        for (int i = 0; i < _trackedEntityCount; i++)
        {
            if (_trackedEntityIds[i] == entityId)
            {
                _previouslyStarving[i] = starving ? (byte)1 : (byte)0;
                return;
            }
        }
        if (_trackedEntityCount < MaxTrackedEntities)
        {
            _trackedEntityIds[_trackedEntityCount] = entityId;
            _previouslyStarving[_trackedEntityCount] = starving ? (byte)1 : (byte)0;
            _trackedEntityCount++;
        }
    }

    private static TrophicLevel ResolveTargetPreyTier(byte speciesId) => speciesId switch
    {
        <= 1 => TrophicLevel.PrimaryProducer,
        2 => TrophicLevel.PrimaryConsumer,
        _ => TrophicLevel.SecondaryConsumer
    };

    private static TrophicLevel ResolveOffscreenPreyTier(TrophicLevel consumerLevel) => consumerLevel switch
    {
        TrophicLevel.PrimaryConsumer => TrophicLevel.PrimaryProducer,
        TrophicLevel.SecondaryConsumer => TrophicLevel.PrimaryConsumer,
        TrophicLevel.ApexPredator => TrophicLevel.SecondaryConsumer,
        TrophicLevel.Scavenger => TrophicLevel.PrimaryConsumer,
        _ => TrophicLevel.PrimaryProducer
    };

    private static float ComputeCombinedSaturation(
        TrophicLevel level,
        ReadOnlySpan<float> webBio,
        ReadOnlySpan<float> webCap,
        ReadOnlySpan<float> offBio,
        ReadOnlySpan<float> offCap)
    {
        int idx = Math.Clamp((int)level, 0, TrophicLevelCount - 1);
        float totalBio = webBio[idx] + offBio[idx];
        float totalCap = webCap[idx] + offCap[idx];
        if (totalCap <= 0.01f)
        {
            // Fallback to PrimaryProducer if intermediate tier has no capacity registered
            totalBio = webBio[0] + offBio[0];
            totalCap = webCap[0] + offCap[0];
        }
        return totalCap > 0.01f ? Math.Clamp(totalBio / totalCap, 0.0f, 1.5f) : 0.0f;
    }
}
