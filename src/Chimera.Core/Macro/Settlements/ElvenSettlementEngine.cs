using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Common;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Races;
using Chimera.Core.Voxels;
using Chimera.Core.Macro.Evolution;

namespace Chimera.Core.Macro.Settlements;

public enum ElvenActivity : byte
{
    /// <summary>Sleep or reverie in the home chamber. Restores the rest need.</summary>
    Rest = 0,

    /// <summary>Gather food among the leaves at a talan. Yield follows the real foliage of that tree.</summary>
    Forage = 1,

    /// <summary>Sing living wood into shape: advances the nearest growth job, or a choir at home when no job is open.</summary>
    SongShape = 2,

    /// <summary>Regrow missing trunk and leaf voxels of a wounded tree.</summary>
    Tend = 3,

    /// <summary>Stand sentry at a talan and watch the trees with full attention.</summary>
    Watch = 4,

    /// <summary>Lament at the most wounded tree. Mourners make grief fade faster once the trees are healed.</summary>
    Mourn = 5
}

/// <summary>Commander [V] unified follower directive for Elven canopy inhabitants.</summary>
public enum ElvenCommanderDirective : byte
{
    None = 0,
    SongShape = 1,
    Tend = 2,
    Forage = 3,
    BuildCanopy = 4
}

/// <summary>The latest birth or death in a settlement (for speech and the HUD).</summary>
public enum ElvenLifeEvent : byte
{
    None = 0,
    Birth = 1,

    /// <summary>An elf reached the end of its lifespan (the <c>ElvenLifespanYears</c> trait of its genome).</summary>
    DeathOfAge = 2,

    /// <summary>An elf had no food or no rest for longer than <c>ElvenStarvationDeathHours</c>.</summary>
    DeathOfNeglect = 3
}

/// <summary>
/// Blittable render state of one elf for the presentation layer (copy it through a DoubleBufferedSnapshot).
/// </summary>
public readonly record struct ElfRenderState(
    int ElfId,
    Vector3 Position,
    float YawRad,
    byte Activity,
    float Mood01,
    bool IsSinging,
    bool IsClimbing,
    float StatureM,
    bool IsChild = false,
    int StairCell = -1);

/// <summary>Blittable summary of the settlement for a HUD or chat line.</summary>
public readonly record struct ElvenSettlementTelemetry(
    int Population,
    float MeanMood01,
    float Grief01,
    int GrowthJobsDone,
    int GrowthJobsTotal,
    int BridgesComplete,
    int BridgesTotal,
    int VoxelsGrown,
    int TreeCount,
    float MeanTreeHealth01,
    float MinTreeHealth01,
    int KnownMissingVoxels,
    float DiplomaticGrievance,
    int Resting,
    int Foraging,
    int SongShaping,
    int Tending,
    int Watching,
    int Mourning,
    int Births,
    int Deaths,
    int HousingCapacity);

/// <summary>
/// Fixed-tick (60 Hz) simulation of the elves of one canopy settlement.
/// Small rules, no scripted outcomes: each elf has needs, a mood and a utility choice among six activities.
/// The world closes the loop. Missing tree voxels lower tree health; lost health raises grief; grief moves elves
/// from singing and foraging to tending, watching and mourning; fewer happy singers means slower growth of the
/// settlement; tending regrows the voxels; grief fades when the trees are whole again.
/// All state is pre-allocated. <see cref="StepMicroTick"/> and <see cref="ProjectRenderStates"/> allocate nothing.
/// </summary>
public sealed class ElvenSettlementEngine
{
    /// <summary>Buffer capacity. The live count comes from the <c>ElvenSettlementPopulation</c> slider.</summary>
    public const int MaxElves = 64;

    public const int ActivityCount = 6;

    /// <summary>Anthropometry: shoulder breadth is about one quarter of stature. Used only to keep elves that share a nav node apart.</summary>
    private const float ShoulderBreadthPerStature = 0.25f;

    private const ulong ElfLineageSalt = 0x454C56454E4C494EUL; // "ELVENLIN"
    private const ulong ElfBirthSalt = 0x454C564E42495254UL;   // "ELVNBIRT"
    private const float FounderMaxAgeFraction = 0.8f;

    private struct ElfState
    {
        public int Id; // stable for the life of the elf (an index moves when another elf dies)
        public ElvenGenome Genome;
        public ElvenPhenotype Phenotype;
        public long AgeTicks;
        public long LifespanTicks;
        public long NeglectTicks;
        public ulong Lineage;
        public Vector3 Position;
        public float YawRad;
        public int Node;
        public int TargetNode;
        public int HomeNode;
        public int EdgeIndex;
        public float EdgeDistance;
        public int TargetJob;
        public int TargetTree;
        public ElvenActivity Activity;
        public float Rest01;
        public float Satiety01;
        public float Communion01;
        public float Mood01;
        public float Comfort01;
        public float Perception;
        public float Work;
        public ulong NextDecisionTick;
        public bool IsSinging;
        public bool IsClimbing;
    }

    private readonly ElvenCanopySettlement _settlement;
    private readonly ElvenGroveWarden _warden;
    private readonly ElfState[] _elves = new ElfState[MaxElves];
    private readonly int[] _activityCounts = new int[ActivityCount];
    private readonly bool[] _treeLoaded = new bool[ElvenCanopySettlement.MaxTrees];
    private readonly bool[] _treeReachable = new bool[ElvenCanopySettlement.MaxTrees];
    private readonly int[] _residents = new int[ElvenCanopySettlement.MaxNodes];

    private readonly ContinuousParameterBank _bank;
    private readonly float _traitVariation;
    private readonly double _yearsPerTick;
    private readonly long _neglectDeathTicks;
    private readonly double _birthIntervalTicks;
    private readonly float _birthMinSatiety01;
    private readonly float _groundForageYield;
    private readonly float _needUrgencyFloor01;
    private readonly float _nightSongDrainRatio;  // song drain in full darkness, as a share of the day drain
    private readonly float _birthFoodMealsPerElf; // stored meals for each elf (the newborn too) before a birth   // below this level a need grows urgent and comes before other work
    private readonly float[] _canopyFood;          // leaf food store of each tree, in full meals (one meal = satiety 0 to 1)
    private readonly float _canopyFoodCapacity;
    private readonly float _canopyRegrowPerTick;   // share of the store that grows back each tick (full leaves, full light)
    private float _groundFood;                     // fruit, nuts and fungi on the forest floor, in full meals
    private readonly float _groundFoodCapacity;
    private readonly float _groundRegrowPerTick;
    private float _meanFoliage01 = 1.0f;
    private readonly long _maturityTicks;
    private readonly float _newbornStatureFraction;
    private int _population;
    private int _housingCapacity;
    private double _birthProgress;
    private ulong _birthSerial;
    private int _nextElfId;
    private readonly float _needDecayPerTick;
    private readonly float _needRecoveryRatio;
    private readonly ulong _decisionPeriodTicks;
    private readonly float _natureSanctity01;

    private int _availableJobs;
    private int _reachableMissing;
    private int _mournersAtSite;
    private int _seenCompletionSerial = -1;
    private uint _observeCounter;
    private float _grievanceDrained;
    private bool _elvesPlaced;

    private readonly ElvenCommanderDirective[] _elfDirectives = new ElvenCommanderDirective[MaxElves];
    private readonly ulong[] _elfDirectiveExpiryTicks = new ulong[MaxElves];
    private readonly bool[] _elfHasRegistryOrder = new bool[MaxElves];
    private readonly ColonyDesignationEntry[] _elfRegistryOrders = new ColonyDesignationEntry[MaxElves];
    private ulong _colonyDirectiveExpiryTick;
    private Vector3 _colonyDirectiveTarget;
    private bool _hasColonyDirectiveTarget;

    /// <summary>Optional multi-settlement designation registry wired for Commander [V] ElvenCanopy orders.</summary>
    public ColonyDesignationRegistry? DesignationRegistry { get; set; }

    /// <summary>Active settlement-wide Commander [V] directive for Elven followers.</summary>
    public ElvenCommanderDirective ActiveColonyDirective { get; private set; }

    /// <summary>Unified Commander [V] ElvenCanopy designation orders completed by elves.</summary>
    public int CommanderOrdersCompleted { get; private set; }

    private float _daylight01 = 1.0f;

    /// <summary>
    /// Daylight, 0 = night, 1 = full day. Set directly by callers/tests, passed via
    /// <see cref="StepMicroTick(ulong, VoxelWorld, float)"/>, or driven automatically from
    /// <see cref="WorldDaylightCycle.ComputeDaylight01"/> when <see cref="UseWorldDaylightCycle"/> is true.
    /// Elves rest and watch at night, forage by day, and sing most at dusk and dawn (values near 0.5).
    /// </summary>
    public float Daylight01
    {
        get => _daylight01;
        set
        {
            _daylight01 = Math.Clamp(value, 0.0f, 1.0f);
            UseWorldDaylightCycle = false;
        }
    }

    /// <summary>When true, <see cref="StepMicroTick(ulong, VoxelWorld)"/> computes <see cref="Daylight01"/> from <see cref="WorldDaylightCycle"/>.</summary>
    public bool UseWorldDaylightCycle { get; set; }

    /// <summary>Enables automatic <see cref="WorldDaylightCycle.ComputeDaylight01"/> tracking on each tick.</summary>
    public void ClearDaylightOverride() => UseWorldDaylightCycle = true;

    public ElvenCanopySettlement Settlement => _settlement;
    public ElvenGroveWarden Warden => _warden;
    public ElvenCultureProfile Culture { get; }
    public int Population => _population;

    /// <summary>Resting places in the open chambers. A child is born only while the population is below it.</summary>
    public int HousingCapacity => _housingCapacity;

    /// <summary>Arrivals of elves on the forest floor by the stair, and returns from it to the heart talan.</summary>
    public int GroundTrips { get; private set; }
    public int StairReturns { get; private set; }

    public int Births { get; private set; }
    public int Deaths { get; private set; }
    public int DeathsOfAge { get; private set; }
    public int DeathsOfNeglect { get; private set; }

    /// <summary>Caravan exchange counters linked with <c>DfTradeAndDiplomacyEngine</c>.</summary>
    public int CaravanTradesCompleted { get; private set; }
    public float CaravanTradeValueTotal { get; private set; }
    public int CaravanOffenses { get; private set; }

    /// <summary>The latest birth or death, and the tick when it happened.</summary>
    public ElvenLifeEvent LastLifeEvent { get; private set; }
    public ulong LastLifeEventTick { get; private set; }

    /// <summary>[0..1] shared grief of the settlement over harm to its trees.</summary>
    public float Grief01 { get; private set; }

    /// <summary>
    /// Running total of grievance against whoever harms the trees: lost tree health x grief sensitivity x nature
    /// sanctity. It never falls. The unit is the same as the friction of <c>DfTradeAndDiplomacyEngine</c>.
    /// </summary>
    public float DiplomaticGrievance { get; private set; }

    /// <summary>True when the last <see cref="StepMicroTick"/> changed at least one world voxel.</summary>
    public bool WorldModifiedThisTick { get; private set; }

    /// <summary>False until the heart tree is loaded and the foundation dwelling is grown. A dormant engine does nothing.</summary>
    public bool IsAwake => _elvesPlaced;

    /// <param name="evolvedLineages">Optional. When given, each elf draws its genome from population
    /// <paramref name="lineagePopulationId"/> after the evolved span, in place of a founder genome.</param>
    public ElvenSettlementEngine(
        ElvenCanopySettlement settlement,
        ContinuousParameterBank bank,
        LineageEvolutionEngine? evolvedLineages = null,
        int lineagePopulationId = -1)
    {
        ArgumentNullException.ThrowIfNull(settlement);
        ArgumentNullException.ThrowIfNull(bank);

        _settlement = settlement;
        _warden = new ElvenGroveWarden(settlement);
        Culture = ElvenCultureProfile.FromParameterBank(bank);
        _natureSanctity01 = Culture.WoodTabooStrength01;

        _population = Math.Clamp((int)MathF.Round(bank.GetSliderValue(SliderId.ElvenSettlementPopulation)), 1, MaxElves);
        _bank = bank;
        _traitVariation = bank.GetSliderValue(SliderId.ElvenTraitVariation);
        double ticksPerHour = SimulationConstants.MicroTicksPerSecond * 3600.0; // seconds in one hour
        _yearsPerTick = bank.GetSliderValue(SliderId.ElvenYearsPerHour) / ticksPerHour;
        _neglectDeathTicks = Math.Max(1L, (long)(bank.GetSliderValue(SliderId.ElvenStarvationDeathHours) * ticksPerHour));
        _birthIntervalTicks = Math.Max(1.0, bank.GetSliderValue(SliderId.ElvenBirthIntervalYears) / _yearsPerTick);
        _birthMinSatiety01 = bank.GetSliderValue(SliderId.ElvenBirthMinSatiety);
        _canopyFood = new float[settlement.TreeCount];
        _canopyFoodCapacity = bank.GetSliderValue(SliderId.ElvenCanopyFoodPerTree);
        _canopyRegrowPerTick = 1.0f / (bank.GetSliderValue(SliderId.ElvenCanopyFoodRegrowHours) * (float)ticksPerHour);
        _groundFoodCapacity = _canopyFoodCapacity * bank.GetSliderValue(SliderId.ElvenGroundFoodRatio);
        _groundRegrowPerTick = 1.0f / (bank.GetSliderValue(SliderId.ElvenGroundFoodRegrowHours) * (float)ticksPerHour);
        Array.Fill(_canopyFood, _canopyFoodCapacity);
        _groundFood = _groundFoodCapacity;
        _groundForageYield = bank.GetSliderValue(SliderId.ElvenGroundForageYield);
        _maturityTicks = (long)(bank.GetSliderValue(SliderId.ElvenMaturityYears) / _yearsPerTick);
        _newbornStatureFraction = bank.GetSliderValue(SliderId.ElvenNewbornStatureFraction);
        float cycleTicks = MathF.Max(1.0f, bank.GetSliderValue(SliderId.ElvenNeedCycleSeconds) * SimulationConstants.MicroTicksPerSecond);
        _needRecoveryRatio = MathF.Max(1.0f, bank.GetSliderValue(SliderId.ElvenNeedRecoveryRatio));
        _needDecayPerTick = 1.0f / cycleTicks;
        _needUrgencyFloor01 = bank.GetSliderValue(SliderId.ElvenNeedUrgencyFloor);
        _nightSongDrainRatio = bank.GetSliderValue(SliderId.ElvenNightSongDrainRatio);
        _birthFoodMealsPerElf = bank.GetSliderValue(SliderId.ElvenBirthFoodMealsPerElf);

        // An elf thinks again about what to do once in the time that a need takes to refill.
        _decisionPeriodTicks = Math.Max(1UL, (ulong)(cycleTicks / _needRecoveryRatio));

        for (int i = 0; i < _population; i++)
        {
            ulong lineage = ElvenGenome.Mix(settlement.WorldSeed ^ ElfLineageSalt, (ulong)i);
            ulong needs = lineage;
            ref ElfState elf = ref _elves[i];
            elf.Lineage = lineage;
            elf.Id = _nextElfId++;
            // With evolved lineages, a founder draws its genome from its population after the evolved span.
            elf.Genome = evolvedLineages != null && lineagePopulationId >= 0
                ? evolvedLineages.SampleElvenGenome(lineagePopulationId, lineage)
                : ElvenGenome.CreateFounder(lineage, _traitVariation);
            elf.Phenotype = ElvenPhenotype.FromGenome(bank, in elf.Genome);
            elf.LifespanTicks = LifespanTicks(in elf.Phenotype);

            // Founders are adults of all ages: from maturity to four fifths of their lifespan.
            ulong ageSeed = ElvenGenome.Mix(lineage, ElfBirthSalt);
            long adultSpan = Math.Max(0L, (long)(FounderMaxAgeFraction * elf.LifespanTicks) - _maturityTicks);
            elf.AgeTicks = Math.Min(_maturityTicks, elf.LifespanTicks - 1) + (long)(ElvenGenome.NextFloat01(ref ageSeed) * adultSpan);

            // Needs start between half and full so that the elves do not all act in step.
            elf.Rest01 = 1.0f - (0.5f * ElvenGenome.NextFloat01(ref needs));
            elf.Satiety01 = 1.0f - (0.5f * ElvenGenome.NextFloat01(ref needs));
            elf.Communion01 = 1.0f - (0.5f * ElvenGenome.NextFloat01(ref needs));
            elf.Comfort01 = 1.0f;
            elf.Mood01 = (elf.Rest01 + elf.Satiety01 + elf.Communion01) / 3.0f;
            elf.Activity = ElvenActivity.Watch;
            elf.EdgeIndex = -1;
            elf.TargetJob = -1;
            elf.TargetTree = -1;
            elf.NextDecisionTick = ElvenGenome.NextPrng(ref needs) % _decisionPeriodTicks;
        }

        _activityCounts[(int)ElvenActivity.Watch] = _population;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Step
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Advances the settlement by one 60 Hz micro-tick using <see cref="WorldDaylightCycle.ComputeDaylight01"/>.
    /// </summary>
    public void StepMicroTickWithWorldDaylight(ulong microTickIndex, VoxelWorld world)
    {
        UseWorldDaylightCycle = true;
        StepMicroTick(microTickIndex, world);
    }

    /// <summary>
    /// Advances the settlement by one 60 Hz micro-tick using an explicit <paramref name="daylight01"/> value.
    /// </summary>
    public void StepMicroTick(ulong microTickIndex, VoxelWorld world, float daylight01)
    {
        Daylight01 = daylight01;
        StepMicroTick(microTickIndex, world);
    }

    /// <summary>
    /// Advances the settlement by one 60 Hz micro-tick. Reads and writes real voxels of <paramref name="world"/>.
    /// Zero heap allocations in steady state (a write into a chunk that does not exist yet makes the world create
    /// that chunk once).
    /// </summary>
    public void StepMicroTick(ulong microTickIndex, VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (UseWorldDaylightCycle)
        {
            _daylight01 = WorldDaylightCycle.ComputeDaylight01(microTickIndex);
        }
        ulong modificationsBefore = _settlement.ModificationCount;

        if (!_elvesPlaced)
        {
            if (!_settlement.GrowFoundation(world))
            {
                WorldModifiedThisTick = false;
                return;
            }

            PlaceElvesAtHome(microTickIndex, world);
        }

        _settlement.MaintainGrownVoxels(world, verifyBudget: 1);

        for (int t = 0; t < _settlement.TreeCount; t++)
        {
            _treeLoaded[t] = _settlement.IsTreeLoaded(world, t);
        }

        RegrowFood();

        if (_settlement.CompletionSerial != _seenCompletionSerial)
        {
            _seenCompletionSerial = _settlement.CompletionSerial;
            RefreshReachability();
            RebalanceHomes();
            _housingCapacity = CountHousingCapacity();
        }

        _availableJobs = CountAvailableJobs();
        _reachableMissing = 0;
        for (int t = 0; t < _settlement.TreeCount; t++)
        {
            if (_treeReachable[t] && _treeLoaded[t])
            {
                _reachableMissing += _warden.GetKnownMissing(t);
            }
        }

        // Grief follows the harm that is known now. It rises at once and fades only after the trees heal.
        float justifiedGrief = Math.Clamp(Culture.GriefPerLostTreeHealth * _warden.TotalDeficit, 0.0f, 1.0f);
        if (Grief01 < justifiedGrief)
        {
            Grief01 = justifiedGrief;
        }
        else
        {
            Grief01 = MathF.Max(justifiedGrief, Grief01 - (_needDecayPerTick * (1 + _mournersAtSite)));
        }

        int mourners = 0;
        for (int i = 0; i < _population; i++)
        {
            StepElf(ref _elves[i], i, microTickIndex, world, ref mourners);
        }
        _mournersAtSite = mourners;

        StepLifeCycle(microTickIndex);

        // One elf each tick senses its surroundings again (amortised voxel sampling).
        if (_population > 0)
        {
            int senseIndex = (int)(microTickIndex % (ulong)_population);
            SenseComfort(ref _elves[senseIndex], world);
        }

        WorldModifiedThisTick = _settlement.ModificationCount != modificationsBefore;
    }

    private void PlaceElvesAtHome(ulong microTickIndex, VoxelWorld world)
    {
        const int baseTier = 0;
        int ring = _settlement.GetTalanFirstNode(_settlement.HeartTreeIndex, baseTier);
        for (int i = 0; i < _population; i++)
        {
            ref ElfState elf = ref _elves[i];
            elf.Node = ring + (i % ElvenCanopySettlement.RingNodeCount);
            elf.TargetNode = elf.Node;
            elf.HomeNode = _settlement.HeartDwellingNode;
            elf.Position = StandPosition(in elf, elf.Node);
            elf.NextDecisionTick += microTickIndex;
            SenseComfort(ref elf, world);
        }

        // The spawn is the one moment for a full look at the grove: it sets the baseline of every loaded tree.
        _warden.ObserveAll(world);
        _housingCapacity = CountHousingCapacity();
        _elvesPlaced = true;
    }

    private void StepElf(ref ElfState elf, int index, ulong tick, VoxelWorld world, ref int mourners)
    {
        bool arrived = elf.EdgeIndex < 0 && elf.Node == elf.TargetNode;

        // 1. Needs drain. Hunger follows Kleiber's law through the phenotype.
        elf.Satiety01 = MathF.Max(0.0f, elf.Satiety01 - (_needDecayPerTick * elf.Phenotype.MetabolicPaceScale));
        if (!(arrived && elf.Activity == ElvenActivity.Rest))
        {
            elf.Rest01 = MathF.Max(0.0f, elf.Rest01 - _needDecayPerTick);
        }

        // A child does not sing yet, so it has no song need to lose: its communion stays where it was at birth.
        bool singing = arrived && (elf.Activity == ElvenActivity.SongShape || elf.Activity == ElvenActivity.Mourn);
        if (!singing && !IsChild(in elf))
        {
            // The wish for song follows the light in which elves sing: in darkness it grows more slowly.
            float day = Math.Clamp(Daylight01, 0.0f, 1.0f);
            float songLight = MathF.Min(1.0f, day + (4.0f * day * (1.0f - day)));
            float songDrain = _needDecayPerTick * (_nightSongDrainRatio + ((1.0f - _nightSongDrainRatio) * songLight));
            elf.Communion01 = MathF.Max(0.0f, elf.Communion01 - songDrain);
        }
        elf.IsSinging = singing;

        // 2. Perception: each look checks one real voxel of a tree. Sentries and tenders look every tick,
        //    other waking elves for the share of ticks given by their vigilance, sleepers not at all.
        bool asleep = arrived && elf.Activity == ElvenActivity.Rest;
        if (!asleep)
        {
            bool focused = arrived && (elf.Activity == ElvenActivity.Watch || elf.Activity == ElvenActivity.Tend);
            elf.Perception += focused ? 1.0f : elf.Phenotype.Vigilance01;
            while (elf.Perception >= 1.0f)
            {
                elf.Perception -= 1.0f;
                Observe(in elf, focused, world);
            }
        }

        // 3. Choice (interrupt idle/watching work immediately below effectiveFloor; interrupt active recovery
        //    only when another need drops to a critical/travel-safe level and is strictly worse or current is safe,
        //    so an elf never starves mid-rest/mid-meal without ping-ponging across canopy bridges).
        if (arrived && tick < elf.NextDecisionTick && ShouldInterruptActivity(in elf, tick))
        {
            elf.NextDecisionTick = tick;
        }
        if (tick >= elf.NextDecisionTick)
        {
            Decide(ref elf, index, tick);
            arrived = elf.EdgeIndex < 0 && elf.Node == elf.TargetNode;
        }

        // 4. Travel or act.
        if (!arrived)
        {
            Travel(ref elf, tick, world);
        }
        else
        {
            Act(ref elf, index, tick, world, ref mourners);
        }

        // 5. Mood relaxes toward what needs, surroundings and grief justify.
        float needs = (elf.Rest01 + elf.Satiety01 + elf.Communion01) / 3.0f;
        float moodTarget = needs * elf.Comfort01 * (1.0f - FeltGrief(in elf));
        float moodRate = MathF.Min(1.0f, _needDecayPerTick * _needRecoveryRatio);
        elf.Mood01 = Math.Clamp(elf.Mood01 + ((moodTarget - elf.Mood01) * moodRate), 0.0f, 1.0f);
    }

    /// <summary>Settlement grief scaled by how the elf's own sensitivity compares with the culture's.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float FeltGrief(in ElfState elf)
    {
        float cultural = Culture.GriefPerLostTreeHealth;
        return cultural > 0.0f ? Math.Clamp(Grief01 * (elf.Phenotype.GriefSensitivity / cultural), 0.0f, 1.0f) : 0.0f;
    }

    private void Observe(in ElfState elf, bool focused, VoxelWorld world)
    {
        uint counter = _observeCounter++;
        int tree;
        if (focused && elf.Activity == ElvenActivity.Tend && elf.TargetTree >= 0)
        {
            tree = elf.TargetTree;
        }
        else if ((counter & 1u) == 0u)
        {
            tree = _settlement.Nodes[elf.Node].Tree;
        }
        else
        {
            tree = (int)((counter >> 2) % (uint)_settlement.TreeCount);
        }

        if (!_treeLoaded[tree])
        {
            return;
        }

        bool leafPass = (counter & 2u) != 0u;
        NoteDeficitChange(_warden.ObserveNext(world, tree, leafPass));
    }

    private void NoteDeficitChange(float deficitDelta)
    {
        if (deficitDelta > 0.0f)
        {
            DiplomaticGrievance += Culture.GrievancePerLostTreeHealth * deficitDelta;
        }
    }

    /// <summary>
    /// Tells the elves to look at one world position now (for example the voxel the player just struck), instead
    /// of waiting for the sweep to reach it. The engine still reads the real voxel. Returns true when the position
    /// belongs to a tree of the grove.
    /// </summary>
    public bool ReportDisturbance(VoxelWorld world, int x, int y, int z)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!_warden.ObserveAt(world, x, y, z, out float delta))
        {
            return false;
        }

        NoteDeficitChange(delta);
        return true;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Utility choice
    // ---------------------------------------------------------------------------------------------------------

    private void Decide(ref ElfState elf, int index, ulong tick)
    {
        float grief = FeltGrief(in elf);
        float day = Math.Clamp(Daylight01, 0.0f, 1.0f);
        float night = 1.0f - day;
        float twilight = 4.0f * day * night;
        ref readonly ElvenPhenotype phenotype = ref elf.Phenotype;

        int tenders = _activityCounts[(int)ElvenActivity.Tend] - (elf.Activity == ElvenActivity.Tend ? 1 : 0);
        int watchers = _activityCounts[(int)ElvenActivity.Watch] - (elf.Activity == ElvenActivity.Watch ? 1 : 0);
        float tendShare = _reachableMissing > 0 ? (float)_reachableMissing / (_reachableMissing + tenders) : 0.0f;

        float songDrive = MathF.Max(1.0f - elf.Communion01, _availableJobs > 0 ? phenotype.CanopyAffinity01 * elf.Mood01 : 0.0f);
        float lightForSong = day + twilight;

        // A need below the urgency floor comes first, whatever the hour: its weight grows without bound as it empties.
        // In twilight (lightForSong > 0), urgent communion keeps full urgency so fast-decaying elves do not starve for song;
        // in full darkness (lightForSong == 0), elves do not sing at all.
        float effectiveFloor = EffectiveUrgencyFloor();
        float walkPerTickUtil = MathF.Max(phenotype.WalkSpeedMps, float.Epsilon) / SimulationConstants.MicroTicksPerSecond;
        float toHomeTicksUtil;
        if (elf.Node == _settlement.StairGroundNode && _settlement.StairEdge >= 0)
        {
            ref readonly ElvenNavEdge stairUtil = ref _settlement.Edges[_settlement.StairEdge];
            toHomeTicksUtil = (stairUtil.Length / walkPerTickUtil) + EstimateTravelTicks(_settlement.Nodes[stairUtil.NodeB].Position, _settlement.Nodes[elf.HomeNode].Position, in phenotype);
        }
        else
        {
            toHomeTicksUtil = EstimateTravelTicks(elf.Position, _settlement.Nodes[elf.HomeNode].Position, in phenotype);
        }
        float restAtHome = MathF.Max(0.0f, elf.Rest01 - (toHomeTicksUtil * _needDecayPerTick));
        float restUrgency = MathF.Max(Urgency(elf.Rest01, effectiveFloor), Urgency(restAtHome, _needUrgencyFloor01));

        float foodUrgency = Urgency(elf.Satiety01, effectiveFloor);
        if (elf.Satiety01 < 0.55f)
        {
            int canopyProbe = PickForageNode(ElvenGenome.Mix(elf.Lineage, tick), in elf);
            if (IsForestFloorFaster(in elf, canopyProbe, out _, out float oneWayFoodTicks))
            {
                float foodAtFloor = MathF.Max(0.0f, elf.Satiety01 - (oneWayFoodTicks * _needDecayPerTick * phenotype.MetabolicPaceScale));
                foodUrgency = MathF.Max(foodUrgency, Urgency(foodAtFloor, _needUrgencyFloor01 * 0.75f));
            }
        }

        Span<float> utility = stackalloc float[ActivityCount];
        utility[(int)ElvenActivity.Rest] = (1.0f - elf.Rest01) * ((1.0f + night) + restUrgency);
        utility[(int)ElvenActivity.Forage] = (1.0f - elf.Satiety01) * (((1.0f + day) * (1.0f - (grief * phenotype.Vigilance01))) + foodUrgency);
        float urgentSong = lightForSong > 0.0f ? (1.0f - elf.Communion01) * Urgency(elf.Communion01, effectiveFloor) : 0.0f;
        utility[(int)ElvenActivity.SongShape] = (songDrive * (1.0f - grief) * lightForSong) + urgentSong; // no song in full darkness
        utility[(int)ElvenActivity.Tend] = _natureSanctity01 * (1.0f + grief) * tendShare;
        utility[(int)ElvenActivity.Watch] = phenotype.Vigilance01 * (grief + (night * (1.0f - grief))) / (1 + watchers);
        utility[(int)ElvenActivity.Mourn] = grief * (1.0f - tendShare);

        // Phase-desynchronize Rest and Satiety before they drain in lockstep to the floor together.
        if (elf.Rest01 >= effectiveFloor && elf.Satiety01 >= effectiveFloor + 0.12f
            && (lightForSong <= 0.0f || elf.Communion01 >= 0.55f)
            && MathF.Abs(elf.Rest01 - elf.Satiety01) < 0.22f
            && MathF.Min(elf.Rest01, elf.Satiety01) < 0.58f)
        {
            utility[(int)ElvenActivity.Rest] += 1.0f;
        }

        // A child does no adult work (no song-shaping, tending or sentry duty). It eats, rests and mourns.
        bool child = IsChild(in elf);
        if (child)
        {
            utility[(int)ElvenActivity.SongShape] = 0.0f;
            utility[(int)ElvenActivity.Tend] = 0.0f;
            utility[(int)ElvenActivity.Watch] = 0.0f;
        }

        // When nothing calls, an elf keeps watch; a child rests.
        var choice = child ? ElvenActivity.Rest : ElvenActivity.Watch;
        float best = 0.0f;
        for (int a = 0; a < ActivityCount; a++)
        {
            if (utility[a] > best)
            {
                best = utility[a];
                choice = (ElvenActivity)a;
            }
        }

        int targetNode = -1;
        int targetJob = -1;
        int targetTree = -1;
        ulong pick = ElvenGenome.Mix(elf.Lineage, tick);

        // Commander [V] unified directive override (never overrides critical survival needs below urgency floor).
        ElvenCommanderDirective directive = ResolveElfDirective(index, tick);
        bool criticalSurvival = elf.Rest01 < _needUrgencyFloor01 || elf.Satiety01 < _needUrgencyFloor01;
        if (!criticalSurvival && directive != ElvenCommanderDirective.None && (!child || directive == ElvenCommanderDirective.Forage))
        {
            if (TryApplyCommanderDirective(ref elf, index, directive, pick, out choice, out targetNode, out targetJob, out targetTree))
            {
                goto ApplyDecision;
            }
        }
        else if (_elfHasRegistryOrder[index])
        {
            DesignationRegistry?.ReleaseClaim(in _elfRegistryOrders[index].Order);
            _elfHasRegistryOrder[index] = false;
            _elfRegistryOrders[index] = default;
        }

        switch (choice)
        {
            case ElvenActivity.Rest:
                targetNode = elf.HomeNode;
                break;

            case ElvenActivity.Forage:
                // The canopy near the elf, or the forest floor down the stair: the elf goes where it is fed soonest.
                targetNode = PickForageNode(pick, in elf);
                if (IsForestFloorFaster(in elf, targetNode, out float floorTripTicksForage, out _))
                {
                    targetNode = _settlement.StairGroundNode;

                    // Trip guard: a floor trip is long. When rest or song would fall below the urgency floor before the elf
                    // is back and satiety can survive walking to that recovery node, topping it off, and walking down
                    // the stair to the forest floor, serve that need first.
                    float walkPerTick = MathF.Max(phenotype.WalkSpeedMps, float.Epsilon) / SimulationConstants.MicroTicksPerSecond;
                    ref readonly ElvenNavEdge stair = ref _settlement.Edges[_settlement.StairEdge];
                    Vector3 stairTopPos = _settlement.Nodes[stair.NodeB].Position;
                    float stairWalkTicks = stair.Length / walkPerTick;
                    float homeToStairTicks = EstimateTravelTicks(_settlement.Nodes[elf.HomeNode].Position, stairTopPos, in phenotype);
                    float tripDrain = (floorTripTicksForage + homeToStairTicks) * _needDecayPerTick;
                    float songTripDrain = lightForSong > 0.0f ? tripDrain : tripDrain * _nightSongDrainRatio;

                    float toHomeTicks = EstimateTravelTicks(elf.Position, _settlement.Nodes[elf.HomeNode].Position, in phenotype);
                    float oneWayAfterRestFood = (toHomeTicks + homeToStairTicks + stairWalkTicks) * _needDecayPerTick * phenotype.MetabolicPaceScale;
                    float restTopOffFood = ((1.0f - elf.Rest01) / (_needRecoveryRatio * MathF.Max(0.25f, elf.Comfort01))) * phenotype.MetabolicPaceScale;

                    int songJobCandidate = !child && lightForSong > 0.0f ? FindNearestAvailableJob(elf.Position) : -1;
                    int songNodeCandidate = songJobCandidate >= 0 ? _settlement.Jobs[songJobCandidate].AnchorNode : SongNode(index, in elf, pick);
                    float toSongTicks = songNodeCandidate >= 0 ? EstimateTravelTicks(elf.Position, _settlement.Nodes[songNodeCandidate].Position, in phenotype) : 0.0f;
                    float songToStairTicks = songNodeCandidate >= 0 ? EstimateTravelTicks(_settlement.Nodes[songNodeCandidate].Position, stairTopPos, in phenotype) : 0.0f;
                    float oneWayAfterSongFood = (toSongTicks + songToStairTicks + stairWalkTicks) * _needDecayPerTick * phenotype.MetabolicPaceScale;
                    float songTopOffFood = ((1.0f - elf.Communion01) / _needRecoveryRatio) * phenotype.MetabolicPaceScale;

                    bool canWaitForRest = elf.Satiety01 > oneWayAfterRestFood + restTopOffFood + 0.05f;
                    bool canWaitForSong = elf.Satiety01 > oneWayAfterSongFood + songTopOffFood + 0.05f;
                    bool needRestFirst = canWaitForRest && (elf.Rest01 < elf.Satiety01 || elf.Rest01 < 0.71f) && elf.Rest01 - tripDrain < effectiveFloor;
                    bool needSongFirst = canWaitForSong && !child && lightForSong > 0.0f && (elf.Communion01 < elf.Satiety01 || elf.Communion01 < 0.71f) && elf.Communion01 - songTripDrain < effectiveFloor;
                    if (needRestFirst && (!needSongFirst || elf.Rest01 <= elf.Communion01))
                    {
                        choice = ElvenActivity.Rest;
                        targetJob = -1;
                        targetNode = elf.HomeNode;
                    }
                    else if (needSongFirst)
                    {
                        choice = ElvenActivity.SongShape;
                        targetJob = songJobCandidate;
                        targetNode = songNodeCandidate;
                    }
                }
                break;

            case ElvenActivity.SongShape:
                targetJob = FindNearestAvailableJob(elf.Position);
                targetNode = targetJob >= 0 ? _settlement.Jobs[targetJob].AnchorNode : SongNode(index, in elf, pick);
                break;

            case ElvenActivity.Tend:
            case ElvenActivity.Mourn:
                targetTree = FindMostWoundedReachableTree();
                targetNode = targetTree >= 0 ? FindNearestOpenNodeOnTree(targetTree, elf.Position) : GatherNode(index);
                break;

            default:
                targetNode = PickTalanNode(pick, elf.Position, grief > 0.0f ? float.MaxValue : 16.0f);
                break;
        }

    ApplyDecision:
        if ((choice == ElvenActivity.Tend && targetTree < 0) || (choice == ElvenActivity.Forage && targetNode < 0))
        {
            // Nothing in reach to tend, or no forage ground in range: keep watch here (a child rests).
            choice = child ? ElvenActivity.Rest : ElvenActivity.Watch;
            targetNode = child ? elf.HomeNode : targetNode;
        }

        if (targetNode < 0)
        {
            targetNode = elf.Node;
        }

        SetActivity(ref elf, choice);
        elf.TargetJob = targetJob;
        elf.TargetTree = targetTree;
        elf.Work = 0.0f;

        // An elf on an edge finishes the edge first. The new target takes effect at the next node.
        elf.TargetNode = targetNode;

        // Commitment: an elf on its way does not change its mind. The time to think again starts on arrival.
        bool mustTravel = elf.EdgeIndex >= 0 || elf.Node != targetNode;
        elf.NextDecisionTick = mustTravel ? ulong.MaxValue : tick + _decisionPeriodTicks;
    }

    /// <summary>Proactive urgency floor scaled up by travel-time decay budget (~27s stair/climb margin).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float EffectiveUrgencyFloor() =>
        Math.Clamp(_needUrgencyFloor01 + (1620.0f * _needDecayPerTick), _needUrgencyFloor01, 0.45f);

    /// <summary>Extra weight of a need below the urgency floor: 0 at the floor, without bound toward empty.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float Urgency(float need01, float floor) =>
        need01 >= floor ? 0.0f : (floor / (need01 + _needDecayPerTick)) - 1.0f; // decay step keeps the division finite

    /// <summary>Local singing talan on the elf's current (or home) tree when no growth job calls.</summary>
    private int SongNode(int elfIndex, in ElfState elf, ulong pick)
    {
        int currentTree = elf.Node >= 0 ? _settlement.Nodes[elf.Node].Tree : -1;
        if (currentTree >= 0)
        {
            int here = FindNearestOpenNodeOnTree(currentTree, elf.Position);
            if (here >= 0)
            {
                return here;
            }
        }
        int homeTree = _settlement.Nodes[elf.HomeNode].Tree;
        int local = FindNearestOpenNodeOnTree(homeTree, elf.Position);
        return local >= 0 ? local : GatherNode(elfIndex);
    }

    private bool ShouldInterruptActivity(in ElfState elf, ulong tick)
    {
        float effectiveFloor = EffectiveUrgencyFloor();
        float day = Math.Clamp(Daylight01, 0.0f, 1.0f);
        float lightForSong = day + (4.0f * day * (1.0f - day));
        bool child = IsChild(in elf);
        bool urgentRest = elf.Rest01 < effectiveFloor;
        bool floorFoodUrgent = false;
        if (elf.Satiety01 < 0.55f && elf.Node != _settlement.StairGroundNode)
        {
            int canopyProbe = PickForageNode(ElvenGenome.Mix(elf.Lineage, tick), in elf);
            if (IsForestFloorFaster(in elf, canopyProbe, out _, out float oneWayFoodTicks))
            {
                float foodAtFloor = elf.Satiety01 - (oneWayFoodTicks * _needDecayPerTick * elf.Phenotype.MetabolicPaceScale);
                floorFoodUrgent = foodAtFloor < _needUrgencyFloor01 * 0.65f;
            }
        }
        bool urgentFood = elf.Satiety01 < effectiveFloor;
        bool urgentSong = !child && lightForSong > 0.0f && elf.Communion01 < effectiveFloor;

        bool desyncRestFood = elf.Rest01 >= effectiveFloor && elf.Satiety01 >= effectiveFloor + 0.12f
            && MathF.Abs(elf.Rest01 - elf.Satiety01) < 0.22f
            && MathF.Min(elf.Rest01, elf.Satiety01) < 0.58f;

        switch (elf.Activity)
        {
            case ElvenActivity.Watch:
            case ElvenActivity.Tend:
            case ElvenActivity.Mourn:
                return urgentRest || urgentFood || floorFoodUrgent || urgentSong || desyncRestFood;

            case ElvenActivity.Rest:
            {
                bool foodCrit = urgentFood && elf.Rest01 >= 0.72f;
                bool songCrit = !child && lightForSong > 0.0f && elf.Communion01 < _needUrgencyFloor01 * 0.90f && elf.Rest01 >= effectiveFloor + 0.08f;
                return foodCrit || songCrit;
            }

            case ElvenActivity.Forage:
            {
                if (elf.Node == _settlement.StairGroundNode)
                {
                    return false;
                }
                float critical = _needUrgencyFloor01 * 0.60f;
                bool restCrit = elf.Rest01 < critical && elf.Satiety01 >= effectiveFloor;
                bool songCrit = !child && lightForSong > 0.0f && elf.Communion01 < critical && elf.Satiety01 >= effectiveFloor;
                return restCrit || songCrit;
            }

            case ElvenActivity.SongShape:
            {
                bool restCrit = (elf.Rest01 < effectiveFloor && elf.Communion01 >= 0.75f)
                             || (elf.Rest01 < effectiveFloor * 0.90f && elf.Communion01 >= effectiveFloor);
                bool foodCrit = (urgentFood && elf.Communion01 >= 0.75f)
                             || (elf.Satiety01 < effectiveFloor * 0.90f && elf.Communion01 >= effectiveFloor);
                bool staggerNeeds = (elf.TargetJob < 0 && elf.Communion01 >= 0.75f && (elf.Rest01 < 0.50f || elf.Satiety01 < 0.50f))
                                 || (elf.Communion01 >= 0.90f && desyncRestFood);
                return restCrit || foodCrit || staggerNeeds;
            }

            default:
                return false;
        }
    }

    /// <summary>Place of an elf in the circle on the heart tree's lowest talan (choir and lament without a wounded tree).</summary>
    private int GatherNode(int elfIndex)
    {
        const int baseTier = 0;
        return _settlement.GetTalanFirstNode(_settlement.HeartTreeIndex, baseTier) + (elfIndex % ElvenCanopySettlement.RingNodeCount);
    }

    private int CountAvailableJobs()
    {
        int count = 0;
        ReadOnlySpan<ElvenGrowthJob> jobs = _settlement.Jobs;
        for (int j = 0; j < jobs.Length; j++)
        {
            if (IsJobAvailable(in jobs[j]))
            {
                count++;
            }
        }
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsJobAvailable(in ElvenGrowthJob job) =>
        !job.IsDone &&
        job.AnchorNode >= 0 &&
        _settlement.Nodes[job.AnchorNode].IsOpen &&
        _treeLoaded[job.TreeA] &&
        (job.TreeB < 0 || _treeLoaded[job.TreeB]);

    private int FindNearestAvailableJob(Vector3 from)
    {
        ReadOnlySpan<ElvenGrowthJob> jobs = _settlement.Jobs;
        ReadOnlySpan<ElvenNavNode> nodes = _settlement.Nodes;
        int best = -1;
        float bestDistSq = float.MaxValue;
        for (int j = 0; j < jobs.Length; j++)
        {
            if (!IsJobAvailable(in jobs[j]))
            {
                continue;
            }

            float distSq = Vector3.DistanceSquared(from, nodes[jobs[j].AnchorNode].Position);
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = j;
            }
        }
        return best;
    }

    private int FindMostWoundedReachableTree()
    {
        int best = -1;
        int bestMissing = 0;
        for (int t = 0; t < _settlement.TreeCount; t++)
        {
            if (!_treeReachable[t] || !_treeLoaded[t])
            {
                continue;
            }

            int missing = _warden.GetKnownMissing(t);
            if (missing > bestMissing)
            {
                bestMissing = missing;
                best = t;
            }
        }
        return best;
    }

    private int FindNearestOpenNodeOnTree(int tree, Vector3 from)
    {
        ReadOnlySpan<ElvenNavNode> nodes = _settlement.Nodes;
        int best = -1;
        float bestDistSq = float.MaxValue;
        for (int n = 0; n < nodes.Length; n++)
        {
            if (!nodes[n].IsOpen || nodes[n].Tree != tree)
            {
                continue;
            }

            float distSq = Vector3.DistanceSquared(from, nodes[n].Position);
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = n;
            }
        }
        return best;
    }

    /// <summary>
    /// Forage spot: the open talan nearest to the elf that lies within the elf's forage range of its home and whose
    /// tree has enough leaf food for the elf's hunger. When every tree in range is short, the nearest talan.
    /// The hash picks one of the eight places on that talan. Returns -1 when no talan is in range.
    /// </summary>
    private int PickForageNode(ulong pick, in ElfState elf)
    {
        ReadOnlySpan<ElvenNavNode> nodes = _settlement.Nodes;
        Vector3 home = nodes[elf.HomeNode].Position;
        float rangeSq = elf.Phenotype.ForageRangeM * elf.Phenotype.ForageRangeM;
        float hunger = 1.0f - elf.Satiety01;
        int currentTree = elf.Node >= 0 ? nodes[elf.Node].Tree : -1;
        float quickBite = MathF.Min(hunger, 0.25f);
        int nearest = -1;
        int nearestStocked = -1;
        int nearestLocal = -1;
        float nearestDistSq = float.MaxValue;
        float nearestStockedDistSq = float.MaxValue;
        float nearestLocalDistSq = float.MaxValue;
        for (int n = 0; n < nodes.Length; n++)
        {
            if (!nodes[n].IsOpen || nodes[n].Kind != ElvenNavNodeKind.Talan || Vector3.DistanceSquared(home, nodes[n].Position) > rangeSq)
            {
                continue;
            }

            float distSq = Vector3.DistanceSquared(elf.Position, nodes[n].Position);
            if (distSq < nearestDistSq)
            {
                nearestDistSq = distSq;
                nearest = n;
            }

            if (nodes[n].Tree == currentTree && distSq < nearestLocalDistSq && FoodLeft(currentTree) >= quickBite)
            {
                nearestLocalDistSq = distSq;
                nearestLocal = n;
            }

            if (distSq < nearestStockedDistSq && FoodLeft(nodes[n].Tree) >= hunger)
            {
                nearestStockedDistSq = distSq;
                nearestStocked = n;
            }
        }

        nearest = nearestLocal >= 0 ? nearestLocal : (nearestStocked >= 0 ? nearestStocked : nearest);
        if (nearest < 0)
        {
            return -1;
        }

        int ring = _settlement.GetTalanFirstNode(nodes[nearest].Tree, nodes[nearest].Tier);
        return ring + (int)(pick % ElvenCanopySettlement.RingNodeCount);
    }

    /// <summary>Picks one open talan node within <paramref name="range"/> of <paramref name="center"/> by hash.</summary>
    private int PickTalanNode(ulong pick, Vector3 center, float range)
    {
        ReadOnlySpan<ElvenNavNode> nodes = _settlement.Nodes;
        float rangeSq = range >= float.MaxValue ? float.MaxValue : range * range;
        int candidates = 0;
        for (int n = 0; n < nodes.Length; n++)
        {
            if (nodes[n].IsOpen && nodes[n].Kind == ElvenNavNodeKind.Talan && Vector3.DistanceSquared(center, nodes[n].Position) <= rangeSq)
            {
                candidates++;
            }
        }

        if (candidates == 0)
        {
            return _settlement.HeartTalanNode;
        }

        int wanted = (int)(pick % (ulong)candidates);
        for (int n = 0; n < nodes.Length; n++)
        {
            if (nodes[n].IsOpen && nodes[n].Kind == ElvenNavNodeKind.Talan && Vector3.DistanceSquared(center, nodes[n].Position) <= rangeSq)
            {
                if (wanted-- == 0)
                {
                    return n;
                }
            }
        }

        return _settlement.HeartTalanNode;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Travel and activities
    // ---------------------------------------------------------------------------------------------------------

    private void SetActivity(ref ElfState elf, ElvenActivity activity)
    {
        _activityCounts[(int)elf.Activity]--;
        _activityCounts[(int)activity]++;
        elf.Activity = activity;
    }

    private void Travel(ref ElfState elf, ulong tick, VoxelWorld world)
    {
        if (elf.EdgeIndex < 0)
        {
            int next = _settlement.FindNextHop(elf.Node, elf.TargetNode);
            bool cannotClimb = next >= 0 && _settlement.Edges[next].Kind == ElvenNavEdgeKind.Climb && elf.Phenotype.ClimbSpeedMps <= 0.0f;
            bool stairBroken = next >= 0 && next == _settlement.StairEdge && !IsStairWhole();
            if (next < 0 || cannotClimb || stairBroken)
            {
                // No open way, or the elf is too weak to climb it. Stay here and keep watch until the next choice.
                elf.TargetNode = elf.Node;
                elf.TargetJob = -1;
                elf.TargetTree = -1;
                elf.NextDecisionTick = tick + _decisionPeriodTicks;
                SetActivity(ref elf, ElvenActivity.Watch);
                return;
            }

            elf.EdgeIndex = next;
            elf.EdgeDistance = 0.0f;
        }

        if (elf.EdgeIndex == _settlement.StairEdge && !TurnOnBrokenStair(ref elf, world))
        {
            return; // no intact way off the stair: the elf waits on its step
        }

        ref readonly ElvenNavEdge edge = ref _settlement.Edges[elf.EdgeIndex];
        elf.IsClimbing = edge.Kind == ElvenNavEdgeKind.Climb;
        float speed = elf.IsClimbing ? elf.Phenotype.ClimbSpeedMps : elf.Phenotype.WalkSpeedMps;
        elf.EdgeDistance += speed * SimulationConstants.FixedMicroDeltaTime;

        Vector3 previous = elf.Position;
        if (elf.EdgeDistance >= edge.Length)
        {
            elf.Node = _settlement.GetOtherNode(elf.EdgeIndex, elf.Node);
            if (edge.Kind == ElvenNavEdgeKind.Stair)
            {
                if (elf.Node == _settlement.StairGroundNode)
                {
                    GroundTrips++;
                }
                else
                {
                    StairReturns++;
                }
            }
            elf.EdgeIndex = -1;
            elf.EdgeDistance = 0.0f;
            elf.IsClimbing = false;
            elf.Position = StandPosition(in elf, elf.Node);
            if (elf.Node == elf.TargetNode)
            {
                elf.NextDecisionTick = ShouldInterruptActivity(in elf, tick) ? tick + 1 : tick + _decisionPeriodTicks;
            }
        }
        else
        {
            elf.Position = _settlement.EvaluateEdgePosition(elf.EdgeIndex, elf.Node, elf.EdgeDistance);
        }

        Vector3 delta = elf.Position - previous;
        if ((delta.X * delta.X) + (delta.Z * delta.Z) > float.Epsilon)
        {
            elf.YawRad = MathF.Atan2(delta.X, delta.Z);
        }
    }

    private void Act(ref ElfState elf, int index, ulong tick, VoxelWorld world, ref int mourners)
    {
        float recovery = _needDecayPerTick * _needRecoveryRatio;
        float songWork = elf.Phenotype.SongShapingVoxelsPerSecond * SimulationConstants.FixedMicroDeltaTime * elf.Mood01;
        switch (elf.Activity)
        {
            case ElvenActivity.Rest:
            {
                // Rest is as good as the place and hour: an elf at home in living wood rests deeper at night.
                elf.Position = RestPosition(in elf);
                float circadianRestWeight = 1.0f + ((1.0f - Math.Clamp(_daylight01, 0.0f, 1.0f)) * 0.25f);
                elf.Rest01 = MathF.Min(1.0f, elf.Rest01 + (recovery * elf.Comfort01 * circadianRestWeight));
                if (elf.Rest01 >= 1.0f)
                {
                    elf.NextDecisionTick = tick + 1;
                }
                break;
            }

            case ElvenActivity.Forage:
            {
                // The elf eats from a store: the leaf food of this tree, or the forest floor. An empty store feeds
                // nothing, and the elf chooses again (another tree, or the forest floor).
                bool onFloor = elf.Node == _settlement.StairGroundNode;
                int tree = _settlement.Nodes[elf.Node].Tree;
                float gain = MathF.Min(MathF.Min(recovery * ForageYield(onFloor ? -1 : tree), 1.0f - elf.Satiety01), FoodLeft(onFloor ? -1 : tree));
                if (onFloor)
                {
                    _groundFood = MathF.Max(0.0f, _groundFood - gain);
                }
                else
                {
                    _canopyFood[tree] = MathF.Max(0.0f, _canopyFood[tree] - gain);
                }
                elf.Satiety01 = MathF.Min(1.0f, elf.Satiety01 + gain);
                if (FoodLeft(onFloor ? -1 : tree) <= 0.0f)
                {
                    elf.NextDecisionTick = tick + 1;
                }
                if (elf.Satiety01 >= 1.0f)
                {
                    elf.NextDecisionTick = tick + 1;
                }
                break;
            }

            case ElvenActivity.SongShape:
                elf.Communion01 = MathF.Min(1.0f, elf.Communion01 + recovery);
                if (_elfHasRegistryOrder[index])
                {
                    float directiveWork = elf.Phenotype.SongShapingVoxelsPerSecond * SimulationConstants.FixedMicroDeltaTime * MathF.Max(0.25f, elf.Mood01);
                    elf.Work += directiveWork;
                    if (elf.Work >= 1.0f)
                    {
                        elf.Work -= 1.0f;
                        ExecuteClaimedRegistryOrder(index, world);
                        elf.NextDecisionTick = tick + 1;
                    }
                }
                else if (elf.TargetJob >= 0)
                {
                    if (IsJobAvailable(in _settlement.Jobs[elf.TargetJob]))
                    {
                        // Growth = singers at the job x song power x mood.
                        _settlement.AdvanceJob(elf.TargetJob, songWork, world);
                    }
                    else
                    {
                        elf.TargetJob = -1;
                        elf.NextDecisionTick = tick + 1;
                    }
                }
                else if (elf.Communion01 >= 1.0f)
                {
                    elf.NextDecisionTick = tick + 1;
                }
                break;

            case ElvenActivity.Tend:
                if (elf.TargetTree < 0 || _warden.GetKnownMissing(elf.TargetTree) == 0 || !_treeLoaded[elf.TargetTree])
                {
                    elf.NextDecisionTick = tick + 1;
                    break;
                }

                // The healing song draws on sorrow as well as on joy. Without this rule a deep grief would
                // silence the elves and the tree would never heal.
                float healingDrive = MathF.Max(elf.Mood01, FeltGrief(in elf));
                elf.Work = MathF.Min(1.0f, elf.Work + (elf.Phenotype.SongShapingVoxelsPerSecond * SimulationConstants.FixedMicroDeltaTime * healingDrive));
                if (elf.Work >= 1.0f && _warden.TryRegrowNext(world, elf.TargetTree, out ElvenVoxelChange change))
                {
                    elf.Work -= 1.0f;
                    _settlement.RecordModification(change.X, change.Y, change.Z, change.Material);
                }
                break;

            case ElvenActivity.Mourn:
                elf.Communion01 = MathF.Min(1.0f, elf.Communion01 + recovery);
                mourners++;
                break;

            default:
                break;
        }
    }

    private void SenseComfort(ref ElfState elf, VoxelWorld world)
    {
        int tree = _settlement.Nodes[elf.Node].Tree;
        if (!_settlement.IsTreeLoaded(world, tree))
        {
            return; // Unloaded space reads as air. Keep the last reading.
        }

        elf.Comfort01 = ElvenArborealComfort.Evaluate(world, elf.Position, in elf.Phenotype).Comfort01;
    }

    /// <summary>Position at a node, shifted inside the voxel so that elves that share a node do not overlap.</summary>
    private Vector3 StandPosition(in ElfState elf, int node)
    {
        Vector3 position = _settlement.Nodes[node].Position;
        float room = MathF.Max(0.0f, SimulationConstants.VoxelSizeMeters - (elf.Phenotype.StatureM * ShoulderBreadthPerStature)) * 0.5f;
        ulong scatter = elf.Lineage;
        position.X += ((ElvenGenome.NextFloat01(ref scatter) * 2.0f) - 1.0f) * room;
        position.Z += ((ElvenGenome.NextFloat01(ref scatter) * 2.0f) - 1.0f) * room;
        return position;
    }

    /// <summary>Resting place in the home chamber: one of the chamber floor cells around the vine.</summary>
    private Vector3 RestPosition(in ElfState elf)
    {
        ref readonly ElvenNavNode node = ref _settlement.Nodes[elf.Node];
        if (node.Kind != ElvenNavNodeKind.Landing || node.ChamberRadius == 0)
        {
            return elf.Position;
        }

        GiantRedwoodSite site = _settlement.GetTree(node.Tree);
        int slot = (int)(elf.Lineage % ElvenCanopySettlement.RingNodeCount);
        int diagonal = Math.Max(1, (int)MathF.Floor(node.ChamberRadius * MathF.Sqrt(0.5f)));
        ElvenCanopySettlement.GetRingOffset(slot, node.ChamberRadius, diagonal, out int dx, out int dz);
        return new Vector3(site.OriginX + dx + 0.5f, node.Position.Y, site.OriginZ + dz + 0.5f);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Births and deaths
    // ---------------------------------------------------------------------------------------------------------

    private long LifespanTicks(in ElvenPhenotype phenotype) => (long)(phenotype.LifespanYears / _yearsPerTick);

    /// <summary>
    /// Leaf food grows back from the foliage of each tree and the daylight. The forest floor gets the litter of the
    /// whole grove, by day and by night.
    /// </summary>
    private void RegrowFood()
    {
        float day = Math.Clamp(Daylight01, 0.0f, 1.0f);
        float foliageSum = 0.0f;
        for (int t = 0; t < _canopyFood.Length; t++)
        {
            float foliage = _warden.GetFoliage01(t);
            foliageSum += foliage;
            _canopyFood[t] = MathF.Min(_canopyFoodCapacity, _canopyFood[t] + (_canopyFoodCapacity * _canopyRegrowPerTick * foliage * day));
        }

        _meanFoliage01 = _canopyFood.Length > 0 ? foliageSum / _canopyFood.Length : 0.0f;
        _groundFood = MathF.Min(_groundFoodCapacity, _groundFood + (_groundFoodCapacity * _groundRegrowPerTick * _meanFoliage01));
    }

    /// <summary>Satiety gained per unit of recovery: the leaves of the tree, or (tree -1) the litter of the forest floor.</summary>
    private float ForageYield(int tree) => tree < 0 ? _groundForageYield * _meanFoliage01 : _warden.GetFoliage01(tree);

    /// <summary>Food left in the store of a tree, or (tree -1) of the forest floor, in full meals.</summary>
    /// <summary>All stored food of the grove in meals: the leaf stores of the trees and the forest floor.</summary>
    private float StoredMeals()
    {
        float meals = _groundFood;
        for (int t = 0; t < _canopyFood.Length; t++)
        {
            meals += _canopyFood[t];
        }
        return meals;
    }

    private float FoodLeft(int tree) => tree < 0 ? _groundFood : _canopyFood[tree];

    private float EstimateTravelTicks(int fromNode, int toNode, in ElvenPhenotype phenotype)
    {
        if (fromNode < 0 || toNode < 0 || fromNode == toNode)
        {
            return 0.0f;
        }

        Vector3 a = _settlement.Nodes[fromNode].Position;
        Vector3 b = _settlement.Nodes[toNode].Position;
        return EstimateTravelTicks(a, b, in phenotype);
    }

    private float EstimateTravelTicks(Vector3 a, Vector3 b, in ElvenPhenotype phenotype)
    {
        float walkPerTick = MathF.Max(phenotype.WalkSpeedMps, float.Epsilon) / SimulationConstants.MicroTicksPerSecond;
        float climbPerTick = MathF.Max(phenotype.ClimbSpeedMps, float.Epsilon) / SimulationConstants.MicroTicksPerSecond;
        Vector3 delta = b - a;
        float horiz = MathF.Sqrt((delta.X * delta.X) + (delta.Z * delta.Z));
        float vert = MathF.Abs(delta.Y);
        float laneDetour = vert > 0.5f ? 10.0f : 0.0f; // horizontal offset to/from the climbing lane
        return ((horiz + laneDetour) / walkPerTick) + (vert / climbPerTick);
    }

    /// <summary>
    /// True when the forest floor feeds the elf sooner than the canopy node: the walk down the stair and back up plus
    /// the time to eat its fill there, against the walk to the canopy node plus the time to eat its fill there.
    /// </summary>
    private bool IsForestFloorFaster(in ElfState elf, int canopyNode, out float floorTripTicks, out float oneWayFloorTicks)
    {
        floorTripTicks = 0.0f;
        oneWayFloorTicks = 0.0f;
        int ground = _settlement.StairGroundNode;
        if (ground < 0 || !_settlement.Nodes[ground].IsOpen || !IsStairWhole() || elf.Node == ground)
        {
            return false;
        }

        float recovery = _needDecayPerTick * _needRecoveryRatio;
        float need = MathF.Max(1.0f - elf.Satiety01, recovery);
        float metresPerTick = MathF.Max(elf.Phenotype.WalkSpeedMps, float.Epsilon) / SimulationConstants.MicroTicksPerSecond;
        float groundRate = recovery * ForageYield(-1);
        if (groundRate <= 0.0f || FoodLeft(-1) < need)
        {
            return false; // not enough food on the forest floor for this meal
        }

        ref readonly ElvenNavEdge stair = ref _settlement.Edges[_settlement.StairEdge];
        Vector3 stairTop = _settlement.Nodes[stair.NodeB].Position;
        Vector3 delta = stairTop - elf.Position;
        float horizToStair = MathF.Sqrt((delta.X * delta.X) + (delta.Z * delta.Z));
        float vertToStair = MathF.Abs(delta.Y);
        float climbPerTick = MathF.Max(elf.Phenotype.ClimbSpeedMps, float.Epsilon) / SimulationConstants.MicroTicksPerSecond;
        float toStairTicks = (horizToStair / metresPerTick) + (vertToStair / climbPerTick);
        oneWayFloorTicks = toStairTicks + (stair.Length / metresPerTick);
        float groundTicks = toStairTicks + ((2.0f * stair.Length) / metresPerTick) + (need / groundRate);
        floorTripTicks = groundTicks;
        if (canopyNode < 0)
        {
            return true;
        }

        int canopyTree = _settlement.Nodes[canopyNode].Tree;
        float canopyRate = recovery * ForageYield(canopyTree);
        int currentTree = elf.Node >= 0 ? _settlement.Nodes[elf.Node].Tree : -1;
        float canopyMeal = MathF.Min(need, currentTree == canopyTree ? 0.20f : 0.25f);
        if (canopyRate <= 0.0f || FoodLeft(canopyTree) < canopyMeal)
        {
            return true; // the canopy near the elf has too little food left for even a quick bite
        }

        float canopyTicks = (Vector3.Distance(elf.Position, _settlement.Nodes[canopyNode].Position) / metresPerTick) + (need / canopyRate);
        return groundTicks < canopyTicks;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsChild(in ElfState elf) => elf.AgeTicks < _maturityTicks;

    /// <summary>
    /// Body scale from age: the newborn fraction of the adult stature at birth, then a growth curve that is fast in
    /// early childhood and slows to the adult size at maturity (t (2 - t), t = age / maturity).
    /// </summary>
    private float GrowthScale(in ElfState elf)
    {
        if (!IsChild(in elf))
        {
            return 1.0f;
        }

        float t = Math.Clamp((float)elf.AgeTicks / _maturityTicks, 0.0f, 1.0f);
        return _newbornStatureFraction + ((1.0f - _newbornStatureFraction) * t * (2.0f - t));
    }

    /// <summary>Stair cell under the elf while it walks the stair, or -1.</summary>
    private int StairCellOf(in ElfState elf)
    {
        if (elf.EdgeIndex < 0 || elf.EdgeIndex != _settlement.StairEdge)
        {
            return -1;
        }

        float fromGround = elf.Node == _settlement.StairGroundNode
            ? elf.EdgeDistance
            : _settlement.Edges[elf.EdgeIndex].Length - elf.EdgeDistance;
        return _settlement.GetStairCellAt(fromGround);
    }

    /// <summary>The stair is grown and no voxel of it is known to be missing.</summary>
    private bool IsStairWhole() => _settlement.StairJob >= 0 && _settlement.Jobs[_settlement.StairJob].IsDone;

    /// <summary>
    /// An elf on the stair checks the real step voxels. When a step ahead is missing, it turns back to the end behind it
    /// (if those steps are intact). Returns false when no intact way leads off the stair: the elf waits on its step.
    /// </summary>
    private bool TurnOnBrokenStair(ref ElfState elf, VoxelWorld world)
    {
        int cell = StairCellOf(in elf);
        bool goingDown = elf.Node != _settlement.StairGroundNode;
        int last = _settlement.StairStepCount - 1;
        if (AreStairStepsSolid(world, cell, goingDown ? 0 : last))
        {
            return true;
        }

        if (!AreStairStepsSolid(world, cell, goingDown ? last : 0))
        {
            return false;
        }

        // Turn back: the elf now walks from the other end, at the same place on the edge.
        elf.Node = _settlement.GetOtherNode(elf.EdgeIndex, elf.Node);
        elf.EdgeDistance = _settlement.Edges[elf.EdgeIndex].Length - elf.EdgeDistance;
        elf.TargetNode = _settlement.GetOtherNode(elf.EdgeIndex, elf.Node);
        return true;
    }

    private bool AreStairStepsSolid(VoxelWorld world, int from, int to)
    {
        int step = to >= from ? 1 : -1;
        for (int i = from; i != to + step; i += step)
        {
            (int x, int y, int z) = _settlement.GetStairStep(i);
            if (!world.GetVoxel(x, y, z).IsSolid)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Ages every elf by one tick. An elf dies at the end of its lifespan, or when it had no food or no rest for
    /// longer than <c>ElvenStarvationDeathHours</c>. A child is born from two elves when the open chambers have a
    /// free resting place and the elves are fed (mean satiety at least <c>ElvenBirthMinSatiety</c>). Births come at
    /// one for each pair of elves in <c>ElvenBirthIntervalYears</c>. No random rolls: the times follow from the state.
    /// </summary>
    private void StepLifeCycle(ulong tick)
    {
        float satietySum = 0.0f;
        for (int i = _population - 1; i >= 0; i--)
        {
            ref ElfState elf = ref _elves[i];
            elf.AgeTicks++;
            elf.NeglectTicks = elf.Satiety01 <= 0.0f || elf.Rest01 <= 0.0f ? elf.NeglectTicks + 1 : 0;
            if (elf.AgeTicks >= elf.LifespanTicks)
            {
                RemoveElf(i, ElvenLifeEvent.DeathOfAge, tick);
                continue;
            }

            if (elf.NeglectTicks >= _neglectDeathTicks)
            {
                RemoveElf(i, ElvenLifeEvent.DeathOfNeglect, tick);
                continue;
            }

            satietySum += elf.Satiety01;
        }

        // A child needs two parents, a free resting place, fed parents and stored food for one more mouth: the stores
        // must carry every elf through a night, when the leaves do not grow food.
        bool canBear = _population >= 2 &&
                       _population < Math.Min(_housingCapacity, MaxElves) &&
                       satietySum >= _birthMinSatiety01 * _population &&
                       StoredMeals() >= _birthFoodMealsPerElf * (_population + 1);
        if (!canBear)
        {
            return;
        }

        _birthProgress += (_population / 2) / _birthIntervalTicks;
        if (_birthProgress >= 1.0)
        {
            _birthProgress -= 1.0;
            BearChild(tick);
        }
    }

    private void RemoveElf(int index, ElvenLifeEvent cause, ulong tick)
    {
        if (_elfHasRegistryOrder[index])
        {
            DesignationRegistry?.ReleaseClaim(in _elfRegistryOrders[index].Order);
        }

        _activityCounts[(int)_elves[index].Activity]--;
        _population--;
        _elves[index] = _elves[_population];
        _elves[_population] = default;
        _elfDirectives[index] = _elfDirectives[_population];
        _elfDirectives[_population] = ElvenCommanderDirective.None;
        _elfDirectiveExpiryTicks[index] = _elfDirectiveExpiryTicks[_population];
        _elfDirectiveExpiryTicks[_population] = 0;
        _elfHasRegistryOrder[index] = _elfHasRegistryOrder[_population];
        _elfHasRegistryOrder[_population] = false;
        _elfRegistryOrders[index] = _elfRegistryOrders[_population];
        _elfRegistryOrders[_population] = default;

        Deaths++;
        if (cause == ElvenLifeEvent.DeathOfAge)
        {
            DeathsOfAge++;
        }
        else
        {
            DeathsOfNeglect++;
        }

        LastLifeEvent = cause;
        LastLifeEventTick = tick;
    }

    private void BearChild(ulong tick)
    {
        ulong pick = ElvenGenome.Mix(_settlement.WorldSeed ^ ElfBirthSalt, _birthSerial++);
        int a = (int)(pick % (ulong)_population);
        int b = (a + 1 + (int)((pick >> 32) % (ulong)(_population - 1))) % _population;
        ref ElfState mother = ref _elves[a];
        if (IsChild(in mother) || IsChild(in _elves[b]))
        {
            return; // Only two adults have a child.
        }

        ref ElfState child = ref _elves[_population];
        child = default;
        child.Genome = ElvenGenome.Recombine(in mother.Genome, in _elves[b].Genome, pick, _traitVariation);
        child.Lineage = child.Genome.LineageHash;
        child.Id = _nextElfId++;
        child.Phenotype = ElvenPhenotype.FromGenome(_bank, in child.Genome);
        child.LifespanTicks = LifespanTicks(in child.Phenotype);
        child.HomeNode = FindHomeWithRoom(mother.HomeNode);
        child.Node = mother.EdgeIndex < 0 ? mother.Node : child.HomeNode;
        child.TargetNode = child.Node;
        child.Position = StandPosition(in child, child.Node);
        child.YawRad = mother.YawRad;
        child.Rest01 = 1.0f;
        child.Satiety01 = 1.0f;
        child.Communion01 = 1.0f;
        child.Mood01 = 1.0f;
        child.Comfort01 = mother.Comfort01;
        child.Activity = ElvenActivity.Rest; // a newborn rests at home
        child.EdgeIndex = -1;
        child.TargetJob = -1;
        child.TargetTree = -1;
        child.NextDecisionTick = tick + 1;
        _activityCounts[(int)ElvenActivity.Rest]++;
        _population++;

        Births++;
        LastLifeEvent = ElvenLifeEvent.Birth;
        LastLifeEventTick = tick;
    }

    /// <summary>Resting places in the open chambers (each chamber sleeps <see cref="ElvenCanopySettlement.RingNodeCount"/> elves).</summary>
    private int CountHousingCapacity()
    {
        int capacity = 0;
        ReadOnlySpan<ElvenNavNode> nodes = _settlement.Nodes;
        for (int n = 0; n < nodes.Length; n++)
        {
            if (nodes[n].IsOpen && nodes[n].Kind == ElvenNavNodeKind.Landing && nodes[n].ChamberRadius > 0)
            {
                capacity += ElvenCanopySettlement.RingNodeCount;
            }
        }
        return capacity;
    }

    /// <summary>The open chamber nearest to <paramref name="near"/> with a free resting place, or <paramref name="near"/>.</summary>
    private int FindHomeWithRoom(int near)
    {
        ReadOnlySpan<ElvenNavNode> nodes = _settlement.Nodes;
        Vector3 from = nodes[near].Position;
        int best = near;
        float bestDistSq = float.MaxValue;
        for (int n = 0; n < nodes.Length; n++)
        {
            if (!nodes[n].IsOpen || nodes[n].Kind != ElvenNavNodeKind.Landing || nodes[n].ChamberRadius == 0)
            {
                continue;
            }

            int residents = 0;
            for (int i = 0; i < _population; i++)
            {
                if (_elves[i].HomeNode == n)
                {
                    residents++;
                }
            }

            float distSq = Vector3.DistanceSquared(from, nodes[n].Position);
            if (residents < ElvenCanopySettlement.RingNodeCount && distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = n;
            }
        }
        return best;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Homes
    // ---------------------------------------------------------------------------------------------------------

    private void RefreshReachability()
    {
        Array.Clear(_treeReachable);
        ReadOnlySpan<ElvenNavNode> nodes = _settlement.Nodes;
        for (int n = 0; n < nodes.Length; n++)
        {
            if (nodes[n].IsOpen)
            {
                _treeReachable[nodes[n].Tree] = true;
            }
        }
    }

    /// <summary>
    /// A chamber sleeps as many elves as it has resting places. When a chamber opens, elves from a dwelling that
    /// is over that count move to the nearest chamber with room, so the settlement spreads as it grows.
    /// </summary>
    private void RebalanceHomes()
    {
        ReadOnlySpan<ElvenNavNode> nodes = _settlement.Nodes;
        Array.Clear(_residents, 0, nodes.Length);
        for (int i = 0; i < _population; i++)
        {
            _residents[_elves[i].HomeNode]++;
        }

        const int restingPlaces = ElvenCanopySettlement.RingNodeCount;
        for (int i = 0; i < _population; i++)
        {
            ref ElfState elf = ref _elves[i];
            if (_residents[elf.HomeNode] <= restingPlaces)
            {
                continue;
            }

            Vector3 home = nodes[elf.HomeNode].Position;
            int best = -1;
            float bestDistSq = float.MaxValue;
            for (int n = 0; n < nodes.Length; n++)
            {
                if (!nodes[n].IsOpen || nodes[n].Kind != ElvenNavNodeKind.Landing || nodes[n].ChamberRadius == 0 || _residents[n] >= restingPlaces)
                {
                    continue;
                }

                float distSq = Vector3.DistanceSquared(home, nodes[n].Position);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = n;
                }
            }

            if (best >= 0)
            {
                _residents[elf.HomeNode]--;
                _residents[best]++;
                elf.HomeNode = best;
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Outputs
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Copies the render state of every elf into <paramref name="dest"/> and returns the count written.
    /// Zero heap allocations. Returns 0 while the engine is dormant.
    /// </summary>
    public int ProjectRenderStates(Span<ElfRenderState> dest)
    {
        if (!_elvesPlaced)
        {
            return 0;
        }

        int n = Math.Min(_population, dest.Length);
        for (int i = 0; i < n; i++)
        {
            ref readonly ElfState elf = ref _elves[i];
            dest[i] = new ElfRenderState(
                ElfId: elf.Id,
                Position: elf.Position,
                YawRad: elf.YawRad,
                Activity: (byte)elf.Activity,
                Mood01: elf.Mood01,
                IsSinging: elf.IsSinging,
                IsClimbing: elf.IsClimbing,
                StatureM: elf.Phenotype.StatureM * GrowthScale(in elf),
                IsChild: IsChild(in elf),
                StairCell: StairCellOf(in elf));
        }

        return n;
    }

    /// <summary>Moves queued world voxel changes into <paramref name="dest"/> (see <see cref="ElvenCanopySettlement.DrainModifiedVoxels"/>).</summary>
    public int DrainModifiedVoxels(Span<ElvenVoxelChange> dest) => _settlement.DrainModifiedVoxels(dest);

    /// <summary>Returns the grievance gained since the last call. Add it to the diplomatic friction of the offender.</summary>
    public float DrainDiplomaticGrievance()
    {
        float delta = DiplomaticGrievance - _grievanceDrained;
        _grievanceDrained = DiplomaticGrievance;
        return delta;
    }

    /// <summary>
    /// Applies the outcome of a <c>DfTradeAndDiplomacyEngine</c> caravan exchange to the grove:
    /// an offended caravan (e.g. wooden taboo) adds diplomatic grievance and grief; peaceful trade
    /// raises communion and eases lingering grief once trees are healthy.
    /// </summary>
    public void ApplyCaravanDiplomacyExchange(bool accepted, bool offended, float tradeValue)
    {
        if (offended)
        {
            CaravanOffenses++;
            float spike = MathF.Max(10.0f, Culture.WoodTabooStrength01 * 45.0f);
            DiplomaticGrievance += spike;
            Grief01 = MathF.Min(1.0f, Grief01 + (0.15f * Culture.WoodTabooStrength01));
            return;
        }

        if (accepted && tradeValue > 0.0f)
        {
            CaravanTradesCompleted++;
            CaravanTradeValueTotal += tradeValue;
            float justifiedGrief = Math.Clamp(Culture.GriefPerLostTreeHealth * _warden.TotalDeficit, 0.0f, 1.0f);
            Grief01 = MathF.Max(justifiedGrief, Grief01 - 0.05f);
            for (int i = 0; i < _population; i++)
            {
                _elves[i].Communion01 = MathF.Min(1.0f, _elves[i].Communion01 + 0.04f);
            }
        }
    }

    public float GetTreeHealth01(int treeIndex) => _warden.GetHealth01(treeIndex);

    public float GetTreeFoliage01(int treeIndex) => _warden.GetFoliage01(treeIndex);

    /// <summary>Copies the health of each tree into <paramref name="dest"/> and returns the count written.</summary>
    public int CopyTreeHealth(Span<float> dest)
    {
        int n = Math.Min(_settlement.TreeCount, dest.Length);
        for (int t = 0; t < n; t++)
        {
            dest[t] = _warden.GetHealth01(t);
        }
        return n;
    }

    /// <summary>Count of elves whose current activity is <paramref name="activity"/>.</summary>
    public int GetActivityCount(ElvenActivity activity) => _activityCounts[(int)activity];

    public ElvenPhenotype GetElfPhenotype(int elfIndex) => _elves[elfIndex].Phenotype;

    /// <summary>Age of one elf in elf years (the <c>ElvenYearsPerHour</c> slider sets the pace).</summary>
    public float GetElfAgeYears(int elfIndex) => (float)(_elves[elfIndex].AgeTicks * _yearsPerTick);

    /// <summary>Stable id of the elf at <paramref name="elfIndex"/>. The index of an elf moves when another elf dies.</summary>
    public int GetElfId(int elfIndex) => _elves[elfIndex].Id;

    /// <summary>Index of the living elf with <paramref name="elfId"/>, or -1.</summary>
    public int FindElfIndex(int elfId)
    {
        for (int i = 0; i < _population; i++)
        {
            if (_elves[i].Id == elfId)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Leaf food of a tree as a share of its full store.</summary>
    public float GetCanopyFood01(int treeIndex) => _canopyFoodCapacity > 0.0f ? _canopyFood[treeIndex] / _canopyFoodCapacity : 0.0f;

    /// <summary>Food on the forest floor as a share of its full store.</summary>
    public float GroundFood01 => _groundFoodCapacity > 0.0f ? _groundFood / _groundFoodCapacity : 0.0f;

    public bool IsElfChild(int elfIndex) => IsChild(in _elves[elfIndex]);

    /// <summary>Body scale of the elf from its age (1 for an adult).</summary>
    public float GetElfGrowthScale(int elfIndex) => GrowthScale(in _elves[elfIndex]);

    /// <summary>Stair cell under the elf while it walks the stair, or -1.</summary>
    public int GetElfStairCell(int elfIndex) => StairCellOf(in _elves[elfIndex]);

    /// <summary>Growth job the elf sings, or -1.</summary>
    public int GetElfTargetJob(int elfIndex) => _elves[elfIndex].TargetJob;
    public ElvenActivity GetElfActivity(int elfIndex) => _elves[elfIndex].Activity;
    public Vector3 GetElfPosition(int elfIndex) => _elves[elfIndex].Position;
    public float GetElfMood01(int elfIndex) => _elves[elfIndex].Mood01;
    public float GetElfComfort01(int elfIndex) => _elves[elfIndex].Comfort01;

    /// <summary>Needs of one elf, each [0..1] with 1 = satisfied: X = rest, Y = satiety, Z = communion (song).</summary>
    public Vector3 GetElfNeeds(int elfIndex) => new(_elves[elfIndex].Rest01, _elves[elfIndex].Satiety01, _elves[elfIndex].Communion01);

    /// <summary>True when the elf stands at the place of its current activity (not on the way).</summary>
    public bool IsElfAtTarget(int elfIndex) => _elves[elfIndex].EdgeIndex < 0 && _elves[elfIndex].Node == _elves[elfIndex].TargetNode;

    /// <summary>Nav node the elf stands on or left last.</summary>
    public int GetElfNode(int elfIndex) => _elves[elfIndex].Node;

    /// <summary>Nav edge the elf is on, or -1 when it stands on a node.</summary>
    public int GetElfEdge(int elfIndex) => _elves[elfIndex].EdgeIndex;

    public int GetElfHomeNode(int elfIndex) => _elves[elfIndex].HomeNode;

    /// <summary>Summary for a HUD or chat line. Zero heap allocations.</summary>
    /// <summary>Issues a Commander [V] settlement-wide directive to Elven canopy followers.</summary>
    public void IssueCommanderDirective(
        ElvenCommanderDirective directive,
        ulong currentTick,
        ulong durationTicks = 1800,
        Vector3? targetPosition = null)
    {
        ActiveColonyDirective = directive;
        _colonyDirectiveExpiryTick = durationTicks == 0 ? 0 : currentTick + durationTicks;
        _hasColonyDirectiveTarget = targetPosition.HasValue;
        _colonyDirectiveTarget = targetPosition ?? default;

        for (int i = 0; i < _population; i++)
        {
            _elfDirectives[i] = directive;
            _elfDirectiveExpiryTicks[i] = _colonyDirectiveExpiryTick;
            if (_elves[i].NextDecisionTick > currentTick + 1)
            {
                _elves[i].NextDecisionTick = currentTick;
            }
        }
    }

    /// <summary>Issues a Commander [V] directive to a specific elf by stable <see cref="GetElfId"/>.</summary>
    public bool IssueElfDirective(int elfId, ElvenCommanderDirective directive, ulong currentTick, ulong durationTicks = 1800)
    {
        int idx = FindElfIndex(elfId);
        if (idx < 0) return false;

        _elfDirectives[idx] = directive;
        _elfDirectiveExpiryTicks[idx] = durationTicks == 0 ? 0 : currentTick + durationTicks;
        if (_elves[idx].NextDecisionTick > currentTick + 1)
        {
            _elves[idx].NextDecisionTick = currentTick;
        }
        return true;
    }

    /// <summary>Clears all active Commander [V] directives across the settlement.</summary>
    public void ClearCommanderDirectives()
    {
        ActiveColonyDirective = ElvenCommanderDirective.None;
        _colonyDirectiveExpiryTick = 0;
        _hasColonyDirectiveTarget = false;
        Array.Clear(_elfDirectives, 0, _elfDirectives.Length);
        Array.Clear(_elfDirectiveExpiryTicks, 0, _elfDirectiveExpiryTicks.Length);
    }

    /// <summary>
    /// Routes a <see cref="UnifiedCommanderOrderKind"/> from Commander [V] to Elven canopy followers.
    /// Returns the number of living adult elves instructed.
    /// </summary>
    public int IssueUnifiedOrder(
        UnifiedCommanderOrderKind orderKind,
        ulong currentTick,
        Vector3? targetPosition = null,
        ulong durationTicks = 1800)
    {
        ElvenCommanderDirective directive = orderKind switch
        {
            UnifiedCommanderOrderKind.SongShape => ElvenCommanderDirective.SongShape,
            UnifiedCommanderOrderKind.Tend => ElvenCommanderDirective.Tend,
            UnifiedCommanderOrderKind.Harvest => ElvenCommanderDirective.Forage,
            UnifiedCommanderOrderKind.Build => ElvenCommanderDirective.BuildCanopy,
            _ => ElvenCommanderDirective.None
        };

        IssueCommanderDirective(directive, currentTick, durationTicks, targetPosition);

        int count = 0;
        for (int i = 0; i < _population; i++)
        {
            if (directive == ElvenCommanderDirective.Forage || !IsChild(in _elves[i]))
            {
                count++;
            }
        }
        return count;
    }

    public ElvenCommanderDirective GetElfDirective(int elfIndex) => _elfDirectives[elfIndex];

    private ElvenCommanderDirective ResolveElfDirective(int index, ulong tick)
    {
        ElvenCommanderDirective local = _elfDirectives[index];
        if (local != ElvenCommanderDirective.None)
        {
            if (_elfDirectiveExpiryTicks[index] != 0 && tick >= _elfDirectiveExpiryTicks[index])
            {
                _elfDirectives[index] = ElvenCommanderDirective.None;
                _elfDirectiveExpiryTicks[index] = 0;
            }
            else
            {
                return local;
            }
        }

        if (ActiveColonyDirective != ElvenCommanderDirective.None &&
            _colonyDirectiveExpiryTick != 0 &&
            tick >= _colonyDirectiveExpiryTick)
        {
            ActiveColonyDirective = ElvenCommanderDirective.None;
            _hasColonyDirectiveTarget = false;
        }

        return ActiveColonyDirective;
    }

    private bool TryApplyCommanderDirective(
        ref ElfState elf,
        int index,
        ElvenCommanderDirective directive,
        ulong pick,
        out ElvenActivity choice,
        out int targetNode,
        out int targetJob,
        out int targetTree)
    {
        targetNode = -1;
        targetJob = -1;
        targetTree = -1;

        switch (directive)
        {
            case ElvenCommanderDirective.SongShape:
            case ElvenCommanderDirective.BuildCanopy:
            {
                choice = ElvenActivity.SongShape;
                if (directive == ElvenCommanderDirective.BuildCanopy && DesignationRegistry != null)
                {
                    if (!_elfHasRegistryOrder[index] &&
                        DesignationRegistry.TryClaimNearestUnifiedOrder(
                            elf.Position,
                            (byte)Math.Clamp(elf.Id, 0, 255),
                            64f,
                            SettlementDomain.ElvenCanopy,
                            UnifiedCommanderOrderKind.None,
                            out var claimed))
                    {
                        _elfHasRegistryOrder[index] = true;
                        _elfRegistryOrders[index] = claimed;
                    }

                    if (_elfHasRegistryOrder[index])
                    {
                        Vector3 targetPos = _elfRegistryOrders[index].Order.TargetCenter;
                        targetNode = FindNearestOpenNodeToPoint(targetPos);
                        return targetNode >= 0;
                    }
                }

                Vector3 anchorRef = _hasColonyDirectiveTarget ? _colonyDirectiveTarget : elf.Position;
                targetJob = FindNearestAvailableJob(anchorRef);
                targetNode = targetJob >= 0 ? _settlement.Jobs[targetJob].AnchorNode : SongNode(index, in elf, pick);
                return targetNode >= 0;
            }

            case ElvenCommanderDirective.Tend:
            {
                targetTree = FindMostWoundedReachableTree();
                if (targetTree >= 0)
                {
                    choice = ElvenActivity.Tend;
                    targetNode = FindNearestOpenNodeOnTree(targetTree, elf.Position);
                    return targetNode >= 0;
                }
                choice = ElvenActivity.Watch;
                return false;
            }

            case ElvenCommanderDirective.Forage:
            {
                choice = ElvenActivity.Forage;
                targetNode = PickForageNode(pick, in elf);
                if (IsForestFloorFaster(in elf, targetNode, out _, out _))
                {
                    targetNode = _settlement.StairGroundNode;
                }
                return targetNode >= 0;
            }

            default:
                choice = ElvenActivity.Watch;
                return false;
        }
    }

    private int FindNearestOpenNodeToPoint(Vector3 point)
    {
        ReadOnlySpan<ElvenNavNode> nodes = _settlement.Nodes;
        int best = -1;
        float bestDistSq = float.MaxValue;
        for (int n = 0; n < nodes.Length; n++)
        {
            if (!nodes[n].IsOpen) continue;
            float d = Vector3.DistanceSquared(nodes[n].Position, point);
            if (d < bestDistSq)
            {
                bestDistSq = d;
                best = n;
            }
        }
        return best;
    }

    private void ExecuteClaimedRegistryOrder(int index, VoxelWorld world)
    {
        if (!_elfHasRegistryOrder[index]) return;
        ref readonly var order = ref _elfRegistryOrders[index].Order;
        var unified = _elfRegistryOrders[index].UnifiedKind;

        if (unified == UnifiedCommanderOrderKind.Dig || unified == UnifiedCommanderOrderKind.FellFlora)
        {
            if (!world.GetVoxel(order.TargetX, order.TargetY, order.TargetZ).IsAir)
            {
                world.SetVoxel(order.TargetX, order.TargetY, order.TargetZ, Voxel.Air);
                _settlement.RecordModification(order.TargetX, order.TargetY, order.TargetZ, 0);
            }
        }
        else
        {
            MaterialId mat = order.BuildMaterial != MaterialId.None ? order.BuildMaterial : MaterialId.WoodRedwood;
            if (world.GetVoxel(order.TargetX, order.TargetY, order.TargetZ).IsAir &&
                world.PlaceOrSealVoxel(order.TargetX, order.TargetY, order.TargetZ, mat, out _, playerBuilt: true))
            {
                _settlement.RecordModification(order.TargetX, order.TargetY, order.TargetZ, (ushort)mat);
            }
        }

        DesignationRegistry?.RemoveDesignation(order.TargetX, order.TargetY, order.TargetZ, out _);
        _elfHasRegistryOrder[index] = false;
        _elfRegistryOrders[index] = default;
        CommanderOrdersCompleted++;
    }

    public ElvenSettlementTelemetry GetTelemetry()
    {
        float moodSum = 0.0f;
        for (int i = 0; i < _population; i++)
        {
            moodSum += _elves[i].Mood01;
        }

        float healthSum = 0.0f;
        float healthMin = 1.0f;
        for (int t = 0; t < _settlement.TreeCount; t++)
        {
            float health = _warden.GetHealth01(t);
            healthSum += health;
            healthMin = MathF.Min(healthMin, health);
        }

        return new ElvenSettlementTelemetry(
            Population: _population,
            MeanMood01: _population > 0 ? moodSum / _population : 0.0f,
            Grief01: Grief01,
            GrowthJobsDone: _settlement.JobsDone,
            GrowthJobsTotal: _settlement.JobCount,
            BridgesComplete: _settlement.BridgesDone,
            BridgesTotal: _settlement.BridgesTotal,
            VoxelsGrown: _settlement.VoxelsGrown,
            TreeCount: _settlement.TreeCount,
            MeanTreeHealth01: healthSum / _settlement.TreeCount,
            MinTreeHealth01: healthMin,
            KnownMissingVoxels: _warden.TotalKnownMissing,
            DiplomaticGrievance: DiplomaticGrievance,
            Resting: _activityCounts[(int)ElvenActivity.Rest],
            Foraging: _activityCounts[(int)ElvenActivity.Forage],
            SongShaping: _activityCounts[(int)ElvenActivity.SongShape],
            Tending: _activityCounts[(int)ElvenActivity.Tend],
            Watching: _activityCounts[(int)ElvenActivity.Watch],
            Mourning: _activityCounts[(int)ElvenActivity.Mourn],
            Births: Births,
            Deaths: Deaths,
            HousingCapacity: _housingCapacity);
    }
}
