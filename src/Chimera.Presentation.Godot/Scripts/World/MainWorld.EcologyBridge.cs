using System;
using System.Collections.Generic;
using System.Threading;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Genetics;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Presentation;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Staging.SubterraneanFauna;
using Godot;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Unifies <see cref="FoodWebEcosystem"/>, <see cref="CavernFloraSimEngine"/>,
/// <see cref="MultiSpeciesGenome"/>, <see cref="CavernAtmosphereBlender"/> (<c>Daylight01</c>),
/// <see cref="AutonomousOffscreenEcosystem"/>, <see cref="TrophicBiomassRegister"/>,
/// <see cref="ShelterDenRefugeController"/>, and <see cref="DynamicCreatureStateMachine"/> via
/// <see cref="UnifiedEcologyRealizationBridge"/>, connecting somatic needs (hunger, eating/prey consumption,
/// sleep, fear, stamina) to all 10 live 3D creature presenters through a lock-free
/// <see cref="DoubleBufferedSnapshot{T}"/> and <c>/ecobridge</c>.
/// </summary>
public partial class MainWorld
{
    private sealed class EcologyBridgeSnapshotFrame
    {
        public EcologyRealizationSnapshot Data;
        public float Daylight01 = 1.0f;
        public float FloraBiomassKg;
        public int ActiveCropCount;
        public int MatureCropCount;
        public SVector3 NearestMatureFloraPos;
        public bool HasMatureFlora;
        public float PredatorThreatPeak01;
        public int SleepingCreatureCount;
        public int HuntingCreatureCount;
        public int ForagingCreatureCount;
        public int FleeingCreatureCount;
        public MultiSpeciesGenome LizardGenome;
        public MultiSpeciesGenome TroglodyteGenome;
        public MultiSpeciesGenome MarineGenome;
        public MultiSpeciesGenome SkyGenome;
        public DwarfGenome DwarfGenome;
        public readonly CreatureSomaticState[] SkySomatics = new CreatureSomaticState[32];
        public int SkySomaticCount;
        public readonly CreatureSomaticState[] MarineSomatics = new CreatureSomaticState[64];
        public int MarineSomaticCount;
    }

    private const float EcologyFixedDt = 1.0f / 60.0f;
    private const int TroglodyteAgentStartSlot = 5;
    private const int TroglodyteAgentSlotCount = 3;

    private readonly UnifiedEcologyRealizationBridge _ecologyBridge = new();
    private readonly EcologyBridgeSnapshotFrame[] _ecologySnapshotBuffers =
    {
        new EcologyBridgeSnapshotFrame(),
        new EcologyBridgeSnapshotFrame()
    };
    private DoubleBufferedSnapshot<EcologyBridgeSnapshotFrame>? _ecologySnapshotBuffer;
    private int _ecologySnapshotBufIdx;
    private bool _ecologyBridgeInitialized;
    private Label3D? _ecologyBridgeHudLabel3D;

    // Preallocated 0B-GC somatic trackers for CreatureAgent slots (Green/Batfly/Quadruped/White/Cyan) and Troglodytes
    private readonly CreatureSomaticState[] _agentSomatics = new CreatureSomaticState[10];
    private readonly CreatureSomaticState[] _troglodyteSomatics = new CreatureSomaticState[TroglodyteAgentSlotCount];
    private readonly bool[] _agentSomaticReady = new bool[10];

    private MultiSpeciesGenome _bridgeLizardGenome;
    private MultiSpeciesGenome _bridgeTroglodyteGenome;
    private MultiSpeciesGenome _bridgeMarineGenome;
    private MultiSpeciesGenome _bridgeSkyGenome;
    private MultiSpeciesGenome _bridgeBeastGenome;
    private bool _bridgeGenomesInitialized;
    private bool _workerGenomesAppliedToLizards;
    private int _appliedMarineGenomeCount;
    private int _appliedSkyGenomeCount;
    private bool _presenterGenomesAppliedToApex;

    // Thread-safe fixed-point (milligrams) consumption deltas from main-thread Apex presenters -> Worker FoodWeb/Flora
    private int _pendingApexCarnivoreMg;
    private int _pendingApexHerbivoreMg;

    /// <summary>Latest telemetry snapshot produced by <see cref="UnifiedEcologyRealizationBridge"/>.</summary>
    public EcologyRealizationSnapshot LatestEcologySnapshot { get; private set; }

    /// <summary>Lock-free double-buffered ecology snapshot safe for main-thread HUD/presentation reads.</summary>
    public EcologyRealizationSnapshot PublishedEcologySnapshot =>
        _ecologySnapshotBuffer != null ? _ecologySnapshotBuffer.Current.Data : LatestEcologySnapshot;

    private void InitializeEcologyBridge()
    {
        _ecologyBridge.Reset();
        _ecologyBridge.BindTerritoryGrid(_dynamicTerritoryGrid);

        Array.Clear(_agentSomaticReady, 0, _agentSomaticReady.Length);
        _bridgeGenomesInitialized = false;
        _workerGenomesAppliedToLizards = false;
        _appliedMarineGenomeCount = 0;
        _appliedSkyGenomeCount = 0;
        _presenterGenomesAppliedToApex = false;
        Interlocked.Exchange(ref _pendingApexCarnivoreMg, 0);
        Interlocked.Exchange(ref _pendingApexHerbivoreMg, 0);

        _ecologySnapshotBuffers[0].Data = default;
        _ecologySnapshotBuffers[1].Data = default;
        _ecologySnapshotBuffer ??= new DoubleBufferedSnapshot<EcologyBridgeSnapshotFrame>(_ecologySnapshotBuffers[0]);
        _ecologySnapshotBuffer.Publish(_ecologySnapshotBuffers[0]);

        LatestEcologySnapshot = default;
        _ecologyBridgeInitialized = true;
    }

    private void StepEcologyBridge(ulong microTickIndex)
    {
        if (!_ecologyBridgeInitialized)
        {
            InitializeEcologyBridge();
        }

        if (_ecosystemSim == null || _offscreenEcosystem == null)
        {
            return;
        }

        float daylight01 = CavernAtmosphereBlender.EvaluateDayNight(microTickIndex).Daylight01;
        EnsureBridgeGenomesInitialized();

        // 1. Synchronize CavernFloraSimEngine crops <-> FoodWebEcosystem (PrimaryProducer biomass) & drain Apex consumption
        SyncFloraAndFoodWebOnWorker(
            microTickIndex,
            _ecosystemSim.FoodWeb,
            out float floraBiomassKg,
            out int activeCrops,
            out int matureCrops,
            out SVector3 nearestFloraPos,
            out bool hasMatureFlora);

        TrophicBiomassRegister regionalBiomass = ResolveRegionalBiomassRegister(_offscreenEcosystem);
        float diluvianHazard01 = ComputeNormalizedDiluvianHazard();
        ShelterDenRefugeController refuge = _denRefugeController;

        _ecologyBridge.SyncAndStep(
            microTickIndex,
            _ecosystemSim.FoodWeb,
            _offscreenEcosystem,
            regionalBiomass,
            ref refuge,
            _dynamicStateMachines.AsSpan(),
            diluvianHazard01,
            out EcologyRealizationSnapshot snapshot);

        // 2. Apply MultiSpeciesGenome & somatic needs across worker-owned 3D creature simulations
        ApplyWorkerGenomesIfNeeded();

        int sleepingCount = 0;
        int huntingCount = 0;
        int foragingCount = 0;
        int fleeingCount = 0;

        StepLizardsAndPreySomatics(
            microTickIndex,
            daylight01,
            diluvianHazard01,
            _ecosystemSim.FoodWeb,
            hasMatureFlora,
            in nearestFloraPos,
            ref sleepingCount,
            ref huntingCount,
            ref foragingCount,
            ref fleeingCount);

        StepTroglodytesSomatics(
            microTickIndex,
            daylight01,
            diluvianHazard01,
            _ecosystemSim.FoodWeb,
            hasMatureFlora,
            in nearestFloraPos,
            ref sleepingCount,
            ref huntingCount,
            ref foragingCount,
            ref fleeingCount);

        StepForgottenBeastsVitality(
            microTickIndex,
            daylight01,
            diluvianHazard01,
            _ecosystemSim.FoodWeb,
            ref sleepingCount,
            ref huntingCount,
            ref fleeingCount);

        StepGraduatedGeneticsEcologyLink(
            microTickIndex,
            diluvianHazard01,
            snapshot.ScentGradientPeak,
            _ecosystemSim.FoodWeb,
            hasMatureFlora,
            in nearestFloraPos);

        // 3. Publish lock-free snapshot frame for main-thread 3D presenters & HUD
        _ecologySnapshotBufIdx ^= 1;
        var frame = _ecologySnapshotBuffers[_ecologySnapshotBufIdx];

        // Copy Sky & Marine somatic arrays (0B GC) and fold their phase counts into telemetry
        lock (_skyCreatureSyncLock)
        {
            var skySomatics = _skyCreatureEngine.Somatics;
            int sn = Math.Min(skySomatics.Length, frame.SkySomatics.Length);
            frame.SkySomaticCount = sn;
            for (int i = 0; i < sn; i++)
            {
                frame.SkySomatics[i] = skySomatics[i];
                CountBehaviorPhase(skySomatics[i].BehaviorMode, ref sleepingCount, ref huntingCount, ref foragingCount, ref fleeingCount);
            }
            _ = _skyCreatureEngine.DrainConsumedBiomassDeltaKg();
        }

        int mn = Math.Min(_marineEcology.CreatureCount, frame.MarineSomatics.Length);
        frame.MarineSomaticCount = mn;
        for (int i = 0; i < mn; i++)
        {
            if (_marineEcology.TryGetSomaticState(i, out var ms))
            {
                frame.MarineSomatics[i] = ms;
                CountBehaviorPhase(ms.BehaviorMode, ref sleepingCount, ref huntingCount, ref foragingCount, ref fleeingCount);
            }
        }
        _ = _marineEcology.DrainConsumedBiomassDeltaKg();

        if (_cd5To10Initialized)
        {
            CountBehaviorPhase(_wyvernSomatic.BehaviorMode, ref sleepingCount, ref huntingCount, ref foragingCount, ref fleeingCount);
        }

        frame.Data = snapshot;
        frame.Daylight01 = daylight01;
        frame.FloraBiomassKg = floraBiomassKg;
        frame.ActiveCropCount = activeCrops;
        frame.MatureCropCount = matureCrops;
        frame.NearestMatureFloraPos = nearestFloraPos;
        frame.HasMatureFlora = hasMatureFlora;
        frame.PredatorThreatPeak01 = Math.Clamp(MathF.Max(diluvianHazard01, snapshot.ScentGradientPeak * 0.65f), 0.0f, 1.0f);
        frame.SleepingCreatureCount = sleepingCount;
        frame.HuntingCreatureCount = huntingCount;
        frame.ForagingCreatureCount = foragingCount;
        frame.FleeingCreatureCount = fleeingCount;
        frame.LizardGenome = _bridgeLizardGenome;
        frame.TroglodyteGenome = _bridgeTroglodyteGenome;
        frame.MarineGenome = _bridgeMarineGenome;
        frame.SkyGenome = _bridgeSkyGenome;
        frame.DwarfGenome = _elderGenome;

        _ecologySnapshotBuffer?.Publish(frame);
        LatestEcologySnapshot = snapshot;
    }

    private void EnsureBridgeGenomesInitialized()
    {
        if (_bridgeGenomesInitialized) return;

        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654f4f44954UL;
        _bridgeLizardGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.SubterraneanLizard, seed ^ 0xA11B22C3UL);
        _bridgeTroglodyteGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Troglodyte, seed ^ 0xB22C33D4UL);
        _bridgeMarineGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.SubterraneanLizard, seed ^ 0xC33D44E5UL);
        _bridgeSkyGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Dwarf, seed ^ 0xD44E55F6UL);
        _bridgeBeastGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.SubterraneanLizard, seed ^ 0xE55F6607UL);

        // Adopt live GraduatedGenetics genomes when available
        if (_graduatedGeneticsInitialized && _graduatedGeneticsAgents != null)
        {
            for (int i = 0; i < _graduatedGeneticsAgents.Length; i++)
            {
                var g = _graduatedGeneticsAgents[i].Genome;
                if (g.Species == SpeciesArchetype.SubterraneanLizard) _bridgeLizardGenome = g;
                else if (g.Species == SpeciesArchetype.Troglodyte) _bridgeTroglodyteGenome = g;
            }
        }

        _bridgeGenomesInitialized = true;
    }

    private void ApplyWorkerGenomesIfNeeded()
    {
        if (!_workerGenomesAppliedToLizards && _lizardSomaticsInitialized)
        {
            _redApexLizardSomatic.ApplyGenome(in _bridgeLizardGenome);
            _pinkClimberLizardSomatic.ApplyGenome(in _bridgeLizardGenome);
            _workerGenomesAppliedToLizards = true;
        }

        int marineCount = _marineEcology.CreatureCount;
        for (int i = _appliedMarineGenomeCount; i < marineCount; i++)
        {
            _marineEcology.ApplyGenome(i, in _bridgeMarineGenome);
        }
        _appliedMarineGenomeCount = marineCount;

        lock (_skyCreatureSyncLock)
        {
            int skyCount = _skyCreatureEngine.CreatureCount;
            for (int i = _appliedSkyGenomeCount; i < skyCount; i++)
            {
                _skyCreatureEngine.ApplyGenome(i, in _bridgeSkyGenome);
            }
            _appliedSkyGenomeCount = skyCount;
        }
    }

    private void SyncFloraAndFoodWebOnWorker(
        ulong microTickIndex,
        FoodWebEcosystem foodWeb,
        out float floraBiomassKg,
        out int activeCrops,
        out int matureCrops,
        out SVector3 nearestMatureFloraPos,
        out bool hasMatureFlora)
    {
        var crops = _cavernFloraEngine.Crops;
        activeCrops = 0;
        matureCrops = 0;
        float totalBiomass = 0.0f;
        float bestDistSq = float.MaxValue;
        nearestMatureFloraPos = _shelterCenterPosNumericsFallback();
        hasMatureFlora = false;

        SVector3 heroPos = _heroKinematicBody.Position;
        for (int i = 0; i < crops.Length; i++)
        {
            ref readonly PlumpHelmetCrop c = ref crops[i];
            if (!c.Active) continue;
            activeCrops++;

            float cropMass = 0.15f + 0.65f * Math.Clamp(c.GrowthProgress, 0.0f, 1.0f);
            totalBiomass += cropMass;

            if (c.Stage == FungalGrowthStage.Mature)
            {
                matureCrops++;
                SVector3 cropPos = new(c.WorldX + 0.5f, c.WorldY + 0.5f, c.WorldZ + 0.5f);
                float d2 = SVector3.DistanceSquared(cropPos, heroPos);
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    nearestMatureFloraPos = cropPos;
                    hasMatureFlora = true;
                }
            }
        }

        floraBiomassKg = totalBiomass;

        // 1Hz Flora -> FoodWeb replenishment & atomic drain of main-thread Apex presenter consumption
        if ((microTickIndex % 60UL) == 0UL)
        {
            if (activeCrops > 0 && foodWeb.Nodes.TryGetValue("GlowShroom", out var shroomNode))
            {
                float floraProductionKg = (activeCrops * 0.04f) + (matureCrops * 0.12f);
                shroomNode.AddBiomass(floraProductionKg);
            }

            int carnMg = Interlocked.Exchange(ref _pendingApexCarnivoreMg, 0);
            if (carnMg > 0)
            {
                foodWeb.ConsumeByTrophicLevel(TrophicLevel.PrimaryConsumer, carnMg * 0.001f);
            }

            int herbMg = Interlocked.Exchange(ref _pendingApexHerbivoreMg, 0);
            if (herbMg > 0)
            {
                float reqKg = herbMg * 0.001f;
                float taken = foodWeb.ConsumeByTrophicLevel(TrophicLevel.PrimaryProducer, reqKg);
                if (taken < reqKg && hasMatureFlora && _voxelWorld != null)
                {
                    int fx = (int)MathF.Floor(nearestMatureFloraPos.X);
                    int fy = (int)MathF.Floor(nearestMatureFloraPos.Y);
                    int fz = (int)MathF.Floor(nearestMatureFloraPos.Z);
                    if (_cavernFloraEngine.HarvestCrop(fx, fy, fz, _voxelWorld, out _))
                    {
                        _needsRemesh = true;
                    }
                }
            }
        }
    }

    private void StepLizardsAndPreySomatics(
        ulong microTickIndex,
        float daylight01,
        float diluvianHazard01,
        FoodWebEcosystem foodWeb,
        bool hasMatureFlora,
        in SVector3 nearestFloraPos,
        ref int sleepingCount,
        ref int huntingCount,
        ref int foragingCount,
        ref int fleeingCount)
    {
        if (_creatureAgents == null || _creatureAgents.Length == 0) return;

        // Drain delta trackers from RedApex and PinkClimber (already deducted from FoodWeb in CavernLizardEcologyEngine)
        _ = _redApexLizardSomatic.DrainBiomassDeltaKg();
        _ = _pinkClimberLizardSomatic.DrainBiomassDeltaKg();

        // Reflect RedApex [0] somatic state onto CreatureAgent & kinematic body
        if (_lizardSomaticsInitialized && _creatureAgents.Length > 0 && _creatureAgents[0].IsAlive)
        {
            if (diluvianHazard01 >= 0.45f)
            {
                _redApexLizardSomatic.Fear01 = MathF.Max(_redApexLizardSomatic.Fear01, diluvianHazard01 * 0.75f);
            }
            ApplySomaticToCreatureAgent(ref _creatureAgents[0], in _redApexLizardSomatic, baseScale: 1.6f, baseBiolum: 0.8f);
            if (_redApexLizardSomatic.IsSleeping != 0)
            {
                _redLizardBody.Velocity = new SVector3(_redLizardBody.Velocity.X * 0.25f, _redLizardBody.Velocity.Y, _redLizardBody.Velocity.Z * 0.25f);
            }
            CountBehaviorPhase(_redApexLizardSomatic.BehaviorMode, ref sleepingCount, ref huntingCount, ref foragingCount, ref fleeingCount);
        }

        // Step GreenLizard [1], Batfly [2], Quadruped [3], WhiteLizard [8], CyanLizard [9]
        Span<int> lizardAndPreySlots = stackalloc int[] { 1, 2, 3, 8, 9 };
        for (int s = 0; s < lizardAndPreySlots.Length; s++)
        {
            int idx = lizardAndPreySlots[s];
            if (idx >= _creatureAgents.Length || !_creatureAgents[idx].IsAlive) continue;

            bool isCarnivore = idx == 8 || idx == 9;
            bool isNocturnal = idx != 2; // Batflies are crepuscular/diurnal; lizards are nocturnal
            if (!_agentSomaticReady[idx])
            {
                _agentSomatics[idx] = CreatureSomaticState.FromMultiSpeciesGenome(
                    in _bridgeLizardGenome,
                    isNocturnal: isNocturnal,
                    isCarnivore: isCarnivore,
                    initialHunger01: _creatureAgents[idx].Hunger,
                    initialDaylight01: daylight01);
                _agentSomaticReady[idx] = true;
            }

            ref var agent = ref _creatureAgents[idx];
            ref var somatic = ref _agentSomatics[idx];

            // Compute real predator proximity fear (from RedApex [0] or ForgottenBeasts)
            float fearThreat = diluvianHazard01;
            if (!isCarnivore && _creatureAgents[0].IsAlive)
            {
                float distToApex = SVector3.Distance(agent.Position, _creatureAgents[0].Position);
                if (distToApex < 14.0f)
                {
                    fearThreat = MathF.Max(fearThreat, Math.Clamp(1.0f - (distToApex / 14.0f), 0.15f, 0.95f));
                }
            }

            bool isExerting = idx == 9 && _cyanLizardJet.State == JetLeapState.Leaping;
            bool hasTarget = isCarnivore && _creatureAgents[1].IsAlive;
            somatic.StepSomatic(microTickIndex, EcologyFixedDt, daylight01, isExerting, hasTarget, fearThreat);

            // Real foraging / hunting biomass consumption at 1Hz staggered cadence
            if ((microTickIndex % 60UL) == (ulong)(idx % 60) && somatic.Hunger01 > 0.35f)
            {
                if (!isCarnivore && (somatic.BehaviorMode == CreatureBehaviorMode.Foraging || somatic.BehaviorMode == CreatureBehaviorMode.Patrolling))
                {
                    float consumed = somatic.ConsumePreyBiomass(
                        MathF.Max(0.15f, agent.BaseMassKg * 0.03f),
                        agent.BaseMassKg,
                        foodWeb,
                        null,
                        "GlowShroom",
                        TrophicLevel.PrimaryProducer,
                        microTickIndex);
                    if (consumed <= 0.0f && hasMatureFlora && _voxelWorld != null &&
                        SVector3.DistanceSquared(agent.Position, nearestFloraPos) <= 144.0f)
                    {
                        int fx = (int)MathF.Floor(nearestFloraPos.X);
                        int fy = (int)MathF.Floor(nearestFloraPos.Y);
                        int fz = (int)MathF.Floor(nearestFloraPos.Z);
                        if (_cavernFloraEngine.HarvestCrop(fx, fy, fz, _voxelWorld, out _))
                        {
                            _needsRemesh = true;
                            somatic.ConsumePreyBiomass(0.55f, agent.BaseMassKg, null, null, null, TrophicLevel.PrimaryProducer, microTickIndex);
                        }
                    }
                }
                else if (isCarnivore && somatic.BehaviorMode == CreatureBehaviorMode.Hunting && _creatureAgents[1].IsAlive)
                {
                    float distPrey = SVector3.Distance(agent.Position, _creatureAgents[1].Position);
                    if (distPrey < 8.0f)
                    {
                        somatic.ConsumePreyBiomass(
                            MathF.Max(0.35f, agent.BaseMassKg * 0.04f),
                            agent.BaseMassKg,
                            foodWeb,
                            "RedLizard",
                            "CaveBeetle",
                            TrophicLevel.PrimaryConsumer,
                            microTickIndex);
                    }
                }
            }

            // Apply rest/sleep damping to White/Cyan lizard bodies when sleeping or exhausted
            if (somatic.IsSleeping != 0 || somatic.Stamina01 < 0.15f)
            {
                if (idx == WhiteLizardSlot)
                    _whiteLizardBody.Velocity = new SVector3(_whiteLizardBody.Velocity.X * 0.25f, _whiteLizardBody.Velocity.Y, _whiteLizardBody.Velocity.Z * 0.25f);
                else if (idx == CyanLizardSlot)
                    _cyanLizardBody.Velocity = new SVector3(_cyanLizardBody.Velocity.X * 0.25f, _cyanLizardBody.Velocity.Y, _cyanLizardBody.Velocity.Z * 0.25f);
            }

            float baseScale = idx switch { 1 => 0.6f, 2 => 0.5f, 3 => 0.9f, 8 => 0.72f, _ => 0.70f };
            float baseBiolum = idx switch { 1 => 0.3f, 2 => 0.4f, 3 => 0.5f, 8 => 0.0f, _ => 0.45f };
            ApplySomaticToCreatureAgent(ref agent, in somatic, baseScale, baseBiolum);
            CountBehaviorPhase(somatic.BehaviorMode, ref sleepingCount, ref huntingCount, ref foragingCount, ref fleeingCount);
        }
    }

    private void StepTroglodytesSomatics(
        ulong microTickIndex,
        float daylight01,
        float diluvianHazard01,
        FoodWebEcosystem foodWeb,
        bool hasMatureFlora,
        in SVector3 nearestFloraPos,
        ref int sleepingCount,
        ref int huntingCount,
        ref int foragingCount,
        ref int fleeingCount)
    {
        if (_creatureAgents == null) return;

        int count;
        lock (_troglodyteSyncLock)
        {
            count = Math.Min(_cavernTroglodytes.Count, TroglodyteAgentSlotCount);
            for (int i = 0; i < count; i++)
            {
                int slot = TroglodyteAgentStartSlot + i;
                if (slot >= _creatureAgents.Length || !_creatureAgents[slot].IsAlive) continue;

                if (!_agentSomaticReady[slot])
                {
                    _troglodyteSomatics[i] = CreatureSomaticState.FromMultiSpeciesGenome(
                        in _bridgeTroglodyteGenome,
                        isNocturnal: true,
                        isCarnivore: false,
                        initialHunger01: _creatureAgents[slot].Hunger,
                        initialDaylight01: daylight01);
                    _agentSomaticReady[slot] = true;
                }

                var trog = _cavernTroglodytes[i];
                ref var somatic = ref _troglodyteSomatics[i];

                float threat = MathF.Max(diluvianHazard01, trog.HazardUrgency);
                for (int b = 0; b < _activeBeastCount; b++)
                {
                    if (_forgottenBeasts[b].IsAlive == 1)
                    {
                        float d = SVector3.Distance(trog.Position, _forgottenBeasts[b].Position);
                        if (d < 18.0f)
                        {
                            threat = MathF.Max(threat, Math.Clamp(1.0f - (d / 18.0f), 0.20f, 0.95f));
                        }
                    }
                }

                bool isExerting = trog.Velocity.LengthSquared() > 0.5f ||
                                  trog.Behavior == TroglodyteBehavior.ClimbingStem ||
                                  trog.Behavior == TroglodyteBehavior.SwimmingChannel;
                somatic.StepSomatic(microTickIndex, EcologyFixedDt, daylight01, isExerting, hasTarget: false, threat);

                if (somatic.BehaviorMode == CreatureBehaviorMode.Foraging &&
                    somatic.Hunger01 > 0.30f &&
                    (microTickIndex % 60UL) == (ulong)((i + 15) % 60))
                {
                    float fed = somatic.ConsumePreyBiomass(
                        0.45f,
                        TroglodyteState.TroglodyteMassKg,
                        foodWeb,
                        null,
                        "GlowShroom",
                        TrophicLevel.PrimaryProducer,
                        microTickIndex);
                    if (fed <= 0.0f && hasMatureFlora && _voxelWorld != null &&
                        SVector3.DistanceSquared(trog.Position, nearestFloraPos) <= 225.0f)
                    {
                        int fx = (int)MathF.Floor(nearestFloraPos.X);
                        int fy = (int)MathF.Floor(nearestFloraPos.Y);
                        int fz = (int)MathF.Floor(nearestFloraPos.Z);
                        if (_cavernFloraEngine.HarvestCrop(fx, fy, fz, _voxelWorld, out _))
                        {
                            _needsRemesh = true;
                            somatic.ConsumePreyBiomass(0.55f, TroglodyteState.TroglodyteMassKg, null, null, null, TrophicLevel.PrimaryProducer, microTickIndex);
                        }
                    }
                }

                if (somatic.IsSleeping != 0)
                {
                    trog.Velocity = new SVector3(trog.Velocity.X * 0.2f, trog.Velocity.Y, trog.Velocity.Z * 0.2f);
                    _cavernTroglodytes[i] = trog;
                }

                ref var agent = ref _creatureAgents[slot];
                ApplySomaticToCreatureAgent(ref agent, in somatic, baseScale: 0.95f, baseBiolum: 0.70f);
                if (somatic.IsSleeping != 0)
                {
                    agent.LegSwingAngleRad = 0.0f;
                    agent.ArmSwingAngleRad = 0.05f * MathF.Sin((float)microTickIndex * 0.03f);
                }
                else if (somatic.BehaviorMode == CreatureBehaviorMode.Fleeing)
                {
                    agent.LegSwingAngleRad *= 1.35f;
                    agent.ArmSwingAngleRad = -0.85f;
                }

                CountBehaviorPhase(somatic.BehaviorMode, ref sleepingCount, ref huntingCount, ref foragingCount, ref fleeingCount);
            }
        }
    }

    private void StepForgottenBeastsVitality(
        ulong microTickIndex,
        float daylight01,
        float diluvianHazard01,
        FoodWebEcosystem foodWeb,
        ref int sleepingCount,
        ref int huntingCount,
        ref int fleeingCount)
    {
        for (int i = 0; i < _activeBeastCount; i++)
        {
            ref var beast = ref _forgottenBeasts[i];
            if (beast.IsAlive == 0) continue;

            if (beast.Vitality.GenomeSeed == 0)
            {
                beast.Vitality = CreatureEcologyVitality.Create(
                    beast.EntityId ^ (uint)_config.Seed,
                    TrophicLevel.ApexPredator,
                    isNocturnal: true,
                    initialHunger01: 0.35f);
                float gScale = Math.Clamp(_bridgeBeastGenome.Stature * MathF.Cbrt(MathF.Max(0.2f, _bridgeBeastGenome.BoneDensity)), 0.7f, 1.8f);
                beast.Vitality.BodyScale = gScale;
                beast.Vitality.MetabolicRate = Math.Clamp(_bridgeBeastGenome.MetabolicRate, 0.4f, 2.5f);
            }

            // Fear spikes when severely fractured or under deep diluvian crush
            float damageFear = beast.StructuralIntegrity01 < 0.40f ? (1.0f - beast.StructuralIntegrity01) : 0.0f;
            float envFear = diluvianHazard01 >= 0.65f ? diluvianHazard01 * 0.75f : 0.0f;
            beast.Vitality.Fear01 = MathF.Max(beast.Vitality.Fear01, MathF.Max(damageFear, envFear));

            bool isExerting = beast.Velocity.LengthSquared() > 0.25f || beast.LastAttackVector != DfBeastAttackVector.None;
            beast.Vitality.Step(EcologyFixedDt, daylight01, isExerting);

            if (beast.Vitality.ActivityPhase == CreatureVitalityPhase.Hunting &&
                beast.Vitality.Hunger01 > 0.35f &&
                (microTickIndex % 60UL) == (ulong)((i + 30) % 60))
            {
                float consumed = foodWeb.ConsumeByTrophicLevel(TrophicLevel.PrimaryConsumer, 1.8f, "RedLizard");
                if (consumed > 0.0f)
                {
                    beast.Vitality.ConsumeMeal(Math.Clamp(consumed / 4.0f, 0.08f, 0.45f), microTickIndex);
                }
            }

            if (beast.Vitality.ActivityPhase == CreatureVitalityPhase.Resting)
            {
                beast.Velocity = new SVector3(beast.Velocity.X * 0.35f, beast.Velocity.Y, beast.Velocity.Z * 0.35f);
                sleepingCount++;
            }
            else if (beast.Vitality.ActivityPhase == CreatureVitalityPhase.Fleeing)
            {
                fleeingCount++;
            }
            else if (beast.Vitality.ActivityPhase == CreatureVitalityPhase.Hunting)
            {
                huntingCount++;
            }

            // Mirror beast vitality (sleep posture, genetic scale, fear stress, bioluminescence) onto projected PawnRenderState
            for (int p = 0; p < _publishedPawnsScratch.Length; p++)
            {
                if (_publishedPawnsScratch[p].EntityId != beast.EntityId) continue;
                var ps = _publishedPawnsScratch[p];
                float phaseScale = beast.Vitality.ActivityPhase == CreatureVitalityPhase.Resting ? 0.85f : 1.0f;
                float scaleMul = Math.Clamp(beast.Vitality.BodyScale * phaseScale, 0.65f, 1.85f);
                float biolumMul = beast.Vitality.ActivityPhase == CreatureVitalityPhase.Resting
                    ? 0.25f
                    : (beast.Vitality.ActivityPhase == CreatureVitalityPhase.Hunting ? 1.35f : 1.0f);
                _publishedPawnsScratch[p] = ps with
                {
                    Scale = ps.Scale * scaleMul,
                    BioluminescenceIntensity = Math.Clamp(ps.BioluminescenceIntensity * biolumMul, 0.0f, 1.0f),
                    StressLevel = Math.Clamp(MathF.Max(ps.StressLevel, beast.Vitality.Fear01), 0.0f, 1.0f)
                };
                break;
            }
        }
    }

    private void StepGraduatedGeneticsEcologyLink(
        ulong microTickIndex,
        float diluvianHazard01,
        float scentPeak,
        FoodWebEcosystem foodWeb,
        bool hasMatureFlora,
        in SVector3 nearestFloraPos)
    {
        if (!_graduatedGeneticsInitialized || _graduatedGeneticsAgents == null || _graduatedGeneticsAgents.Length == 0)
        {
            return;
        }

        for (int i = 0; i < _graduatedGeneticsAgents.Length; i++)
        {
            var agent = _graduatedGeneticsAgents[i];
            if (agent == null || agent.HealthRatio <= 0.0f) continue;

            // Couple environmental diluvian/predator threat into epigenetic chronic stress
            if (i < _graduatedEpigeneticStates.Length && (diluvianHazard01 > 0.35f || scentPeak > 0.70f))
            {
                float threatStress = MathF.Max(diluvianHazard01 * 0.35f, scentPeak * 0.25f);
                _graduatedEpigeneticStates[i].ChronicStressIndex = Math.Clamp(
                    MathF.Max(_graduatedEpigeneticStates[i].ChronicStressIndex, threatStress),
                    0.0f,
                    1.0f);
            }

            // 1Hz staggered FoodWeb / CavernFloraSimEngine meal consumption
            if ((microTickIndex % 60UL) == (ulong)((i + 45) % 60) && agent.HungerRatio > 0.30f)
            {
                bool isCarnivore = agent.Genome.Species == SpeciesArchetype.SubterraneanLizard;
                TrophicLevel tier = isCarnivore ? TrophicLevel.PrimaryConsumer : TrophicLevel.PrimaryProducer;
                float biteKg = isCarnivore ? 0.65f : 0.45f;
                float harvested = foodWeb.ConsumeByTrophicLevel(tier, biteKg, isCarnivore ? "RedLizard" : null);

                if (harvested <= 0.0f && !isCarnivore && hasMatureFlora && _voxelWorld != null &&
                    SVector3.DistanceSquared(agent.Position, nearestFloraPos) <= 256.0f)
                {
                    int fx = (int)MathF.Floor(nearestFloraPos.X);
                    int fy = (int)MathF.Floor(nearestFloraPos.Y);
                    int fz = (int)MathF.Floor(nearestFloraPos.Z);
                    if (_cavernFloraEngine.HarvestCrop(fx, fy, fz, _voxelWorld, out _))
                    {
                        _needsRemesh = true;
                        harvested = 0.55f;
                    }
                }

                if (harvested > 0.0f)
                {
                    float relief = Math.Clamp(harvested / MathF.Max(0.5f, agent.BaseMassKg * 0.04f), 0.05f, 0.40f);
                    agent.HungerRatio = Math.Clamp(agent.HungerRatio - relief, 0.0f, 1.0f);
                }
            }
        }
    }

    /// <summary>
    /// Synchronizes all live 3D presenters on the Godot main thread from the lock-free
    /// <see cref="EcologyBridgeSnapshotFrame"/> and updates the world-space telemetry readout.
    /// </summary>
    public void RenderEcologyBridgeHud()
    {
        EcologyBridgeSnapshotFrame frame = _ecologySnapshotBuffer != null
            ? _ecologySnapshotBuffer.Current
            : new EcologyBridgeSnapshotFrame { Data = LatestEcologySnapshot, Daylight01 = _worldDaylight01 };

        SyncMainThreadPresenters(in frame);

        EcologyRealizationSnapshot snap = frame.Data;
        bool show = _debugOverlayVisible || snap.DiluvianHazardLevel >= 0.35f || snap.HibernatingCount > 0;
        if (!show)
        {
            if (_ecologyBridgeHudLabel3D != null)
            {
                _ecologyBridgeHudLabel3D.Visible = false;
            }
            return;
        }

        if (_ecologyBridgeHudLabel3D == null && IsInsideTree())
        {
            _ecologyBridgeHudLabel3D = new Label3D
            {
                Name = "EcologyBridgeHudLabel",
                PixelSize = 0.008f,
                FontSize = 24,
                OutlineSize = 5,
                Modulate = new Color(0.65f, 0.95f, 0.85f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled
            };
            AddChild(_ecologyBridgeHudLabel3D);
        }

        if (_ecologyBridgeHudLabel3D != null)
        {
            _ecologyBridgeHudLabel3D.Position = new Vector3(_shelterCenterPos.X, _shelterCenterPos.Y + 4.2f, _shelterCenterPos.Z);
            _ecologyBridgeHudLabel3D.Text = FormatEcologyBridgeSummary(in frame);
            _ecologyBridgeHudLabel3D.Visible = true;
        }
    }

    private void SyncMainThreadPresenters(in EcologyBridgeSnapshotFrame frame)
    {
        // Marine & Sky presenters: ensure live VoxelWorld terrain clearance + snapshot & somatic/genetic wiring
        if (_marineCreaturePresenter != null)
        {
            _marineCreaturePresenter.VoxelWorld ??= _voxelWorld;
            _marineCreaturePresenter.SnapshotBuffer ??= _snapshotBuffer;
            _marineCreaturePresenter.SetSomaticContext(
                frame.MarineSomatics.AsSpan(0, Math.Clamp(frame.MarineSomaticCount, 0, frame.MarineSomatics.Length)),
                in frame.MarineGenome,
                frame.Daylight01);
        }

        if (_skyCreaturePresenter != null)
        {
            _skyCreaturePresenter.VoxelWorld ??= _voxelWorld;
            _skyCreaturePresenter.SetSomaticContext(
                frame.SkySomatics.AsSpan(0, Math.Clamp(frame.SkySomaticCount, 0, frame.SkySomatics.Length)),
                in frame.SkyGenome,
                frame.Daylight01);
        }

        // Creature Bestiary Site (11-species arena): sync Daylight01, MultiSpeciesGenome/DwarfGenome & real FoodWeb/Flora consumption
        if (_creatureBestiarySite != null)
        {
            _creatureBestiarySite.SetEnvironmentContext(frame.Daylight01, in frame.LizardGenome, in frame.DwarfGenome);
            _creatureBestiarySite.DrainPendingConsumption(out float bestiaryCarnKg, out float bestiaryHerbKg);
            if (bestiaryCarnKg > 0.0f)
            {
                Interlocked.Add(ref _pendingApexCarnivoreMg, (int)MathF.Round(bestiaryCarnKg * 1000.0f));
            }
            if (bestiaryHerbKg > 0.0f)
            {
                Interlocked.Add(ref _pendingApexHerbivoreMg, (int)MathF.Round(bestiaryHerbKg * 1000.0f));
            }
        }

        // Apex presenter (Centipede, Dropbug, Vulture, Scavenger)
        if (_apexEcologyPresenter != null)
        {
            if (!_presenterGenomesAppliedToApex && _apexEcologyPresenter.Dropbug != null && frame.LizardGenome.Stature > 0.0f)
            {
                _apexEcologyPresenter.Dropbug.ApplyGenome(in frame.LizardGenome);
                _apexEcologyPresenter.Centipede.ApplyGenome(in frame.LizardGenome);
                _apexEcologyPresenter.Vulture.ApplyGenome(in frame.LizardGenome);
                _apexEcologyPresenter.Scavenger.ApplyGenome(in frame.TroglodyteGenome);
                _presenterGenomesAppliedToApex = true;
            }

            _apexEcologyPresenter.SetEnvironmentContext(
                frame.Data.MicroTickIndex,
                frame.Daylight01,
                availableFloraBiomassKg: frame.FloraBiomassKg);

            if (_apexEcologyPresenter.Dropbug != null)
            {
                float fear = frame.PredatorThreatPeak01;
                if (fear > 0.15f)
                {
                    _apexEcologyPresenter.Dropbug.Somatic.Fear01 = MathF.Max(_apexEcologyPresenter.Dropbug.Somatic.Fear01, fear);
                    _apexEcologyPresenter.Centipede.Somatic.Fear01 = MathF.Max(_apexEcologyPresenter.Centipede.Somatic.Fear01, fear);
                    _apexEcologyPresenter.Vulture.Somatic.Fear01 = MathF.Max(_apexEcologyPresenter.Vulture.Somatic.Fear01, fear);
                    _apexEcologyPresenter.Scavenger.Somatic.Fear01 = MathF.Max(_apexEcologyPresenter.Scavenger.Somatic.Fear01, fear);
                }

                // Drain main-thread prey/flora consumption back to Worker FoodWebEcosystem & CavernFloraSimEngine
                float carnConsumedKg =
                    _apexEcologyPresenter.Dropbug.DrainConsumedBiomassDeltaKg() +
                    _apexEcologyPresenter.Centipede.DrainConsumedBiomassDeltaKg() +
                    _apexEcologyPresenter.Vulture.DrainConsumedBiomassDeltaKg();
                if (carnConsumedKg > 0.0f)
                {
                    Interlocked.Add(ref _pendingApexCarnivoreMg, (int)MathF.Round(carnConsumedKg * 1000.0f));
                }

                float herbConsumedKg = _apexEcologyPresenter.Scavenger.DrainConsumedBiomassDeltaKg();
                if (herbConsumedKg > 0.0f)
                {
                    Interlocked.Add(ref _pendingApexHerbivoreMg, (int)MathF.Round(herbConsumedKg * 1000.0f));
                }
            }
        }
    }

    private static void ApplySomaticToCreatureAgent(
        ref CreatureAgent agent,
        in CreatureSomaticState somatic,
        float baseScale,
        float baseBiolum)
    {
        agent.Hunger = Math.Clamp(somatic.Hunger01, 0.0f, 1.0f);
        agent.Fear = Math.Clamp(somatic.Fear01, 0.0f, 1.0f);
        agent.Mood = Math.Clamp(1.0f - (somatic.Fatigue01 * 0.45f + somatic.Fear01 * 0.55f), 0.05f, 1.0f);

        float postureScale = somatic.IsSleeping != 0
            ? 0.84f
            : (somatic.BehaviorMode == CreatureBehaviorMode.Hunting ? 1.08f : 1.0f);
        agent.BodySizeSlider = Math.Clamp(baseScale * somatic.SizeScale * postureScale, 0.25f, 4.0f);

        float biolumScale = somatic.IsSleeping != 0
            ? 0.25f
            : (somatic.BehaviorMode == CreatureBehaviorMode.Hunting ? 1.35f : (0.65f + 0.35f * somatic.Stamina01));
        agent.BioluminescenceSlider = Math.Clamp(baseBiolum * biolumScale, 0.0f, 1.0f);
    }

    private static void CountBehaviorPhase(
        CreatureBehaviorMode mode,
        ref int sleeping,
        ref int hunting,
        ref int foraging,
        ref int fleeing)
    {
        switch (mode)
        {
            case CreatureBehaviorMode.Resting: sleeping++; break;
            case CreatureBehaviorMode.Hunting: hunting++; break;
            case CreatureBehaviorMode.Foraging: foraging++; break;
            case CreatureBehaviorMode.Fleeing: fleeing++; break;
        }
    }

    private SVector3 _shelterCenterPosNumericsFallback() =>
        new(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z);

    private bool TryHandleEcologyBridgeCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd))
        {
            return false;
        }

        string trimmed = cmd.Trim();
        string[] parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/ecobridge" && verb != "ecobridge")
        {
            return false;
        }

        if (parts.Length >= 2 && parts[1].Equals("step", StringComparison.OrdinalIgnoreCase))
        {
            ulong nextTick = LatestEcologySnapshot.MicroTickIndex + 1UL;
            StepEcologyBridge(nextTick);
        }
        else if (parts.Length >= 2 && parts[1].Equals("reset", StringComparison.OrdinalIgnoreCase))
        {
            InitializeEcologyBridge();
        }

        EcologyBridgeSnapshotFrame frame = _ecologySnapshotBuffer != null
            ? _ecologySnapshotBuffer.Current
            : new EcologyBridgeSnapshotFrame { Data = PublishedEcologySnapshot, Daylight01 = _worldDaylight01 };
        _commandChat?.AddLogMessage($"[color=#64ffda]🌿 /ecobridge:[/color] {FormatEcologyBridgeSummary(in frame)}");
        return true;
    }

    private float ComputeNormalizedDiluvianHazard()
    {
        if (_diluvianHazardEngine == null)
        {
            return 0.0f;
        }

        return _diluvianHazardEngine.CurrentPhase switch
        {
            RainHazardPhase.Clear => 0.0f,
            RainHazardPhase.PrecycleTremor => 0.25f + (0.25f * Math.Clamp(_diluvianHazardEngine.TremorIntensity, 0.0f, 1.0f)),
            RainHazardPhase.WaterAccumulation => 0.50f + (0.35f * Math.Clamp(_diluvianHazardEngine.RainIntensity * 2.0f, 0.0f, 1.0f)),
            RainHazardPhase.LethalDownpour => 0.85f + (0.15f * Math.Clamp(_diluvianHazardEngine.RainIntensity, 0.0f, 1.0f)),
            RainHazardPhase.ShelterHibernation => 1.0f,
            _ => 0.0f
        };
    }

    private static TrophicBiomassRegister ResolveRegionalBiomassRegister(AutonomousOffscreenEcosystem offscreen)
    {
        if (offscreen.Rooms.TryGetValue(1, out var room) && room.BiomassRegisters.Count > 0)
        {
            return room.BiomassRegisters[0];
        }

        if (offscreen.Rooms is Dictionary<int, AutonomousOffscreenEcosystem.MacroRoom> roomDict)
        {
            foreach (var kvp in roomDict)
            {
                if (kvp.Value.BiomassRegisters.Count > 0)
                {
                    return kvp.Value.BiomassRegisters[0];
                }
            }
        }

        return new TrophicBiomassRegister(1, TrophicLevel.PrimaryProducer, 100.0f, 500.0f);
    }

    private static string FormatEcologyBridgeSummary(in EcologyBridgeSnapshotFrame frame)
    {
        ref readonly var snap = ref frame.Data;
        return $"Tick={snap.MicroTickIndex} | Day={frame.Daylight01:F2} | Biomass={snap.ActiveBiomassKg:F1}kg | " +
               $"Flora={frame.ActiveCropCount}({frame.MatureCropCount}mat, {frame.FloraBiomassKg:F1}kg) | " +
               $"Realized={snap.RealizedCreatureCount} (Starving={snap.StarvingCount}, Deaths={snap.StarvationDeaths}) | " +
               $"Phases[Sleep={frame.SleepingCreatureCount}, Hunt={frame.HuntingCreatureCount}, Forage={frame.ForagingCreatureCount}, Flee={frame.FleeingCreatureCount}] | " +
               $"Offscreen={snap.OffscreenCreatureCount} | RefugeAdmissions={snap.RefugeAdmissions} | " +
               $"Hibernating={snap.HibernatingCount} | Hazard={snap.DiluvianHazardLevel:P0} | " +
               $"ScentPeak={snap.ScentGradientPeak:F3}";
    }
}
