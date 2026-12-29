using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Perception;
using Chimera.Core.Psychology;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Wires graduated RimWorldPsychology and PawnSensoryPerception systems into MainWorld:
/// <see cref="AlchemicalPharmacokineticsEngine"/>, <see cref="FantasyProstheticCraftingAndSurgeryEngine"/>,
/// <see cref="IdeoligionStorytellerCoupler"/>, and <see cref="PawnSensoryPerception"/>.
/// Exposes <see cref="InitGraduatedPsychology"/>, <see cref="StepGraduatedPsychology(ulong)"/>,
/// and <see cref="RenderGraduatedPsychology"/> with 0-byte steady-state GC allocation.
/// </summary>
public partial class MainWorld
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct GraduatedPsychologyRenderSnapshot
    {
        public ColonyIdeologyCensus Census;
        public IdeologyStorytellerModifiers Modifiers;
        public PawnAlchemicalState HeroAlchemical;
        public PawnAlchemicalState ColonistAlchemical;
        public ProstheticCraftingRequirement ActiveRecipe;
        public SurgicalProcedureResult LastSurgery;
        public float PainReductionFactor;
        public float MoveSpeedMultiplier;
        public float WorkSpeedMultiplier;
        public float WithdrawalMoodPenalty;
        public int VisiblePredatorCount;
        public bool IsInitialized;
    }

    private readonly record struct GraduatedAlchemicalRequest(bool TargetHero, FantasySubstanceKind Substance, float DoseStrength);

    private readonly object _graduatedPsychPublishLock = new();
    private readonly ConcurrentQueue<GraduatedAlchemicalRequest> _pendingGraduatedDoses = new();
    private readonly ConcurrentQueue<RunicAugmentationKind> _pendingGraduatedSurgeries = new();
    private readonly PawnFaithProfile[] _faithCensusScratch = new PawnFaithProfile[2];
    private readonly ObservedEventRecord[] _sensoryEventsScratch = new ObservedEventRecord[4];

    private PawnAlchemicalState _heroAlchemicalState = PawnAlchemicalState.CreateClean();
    private PawnAlchemicalState _colonistAlchemicalState = PawnAlchemicalState.CreateClean();
    private ColonyIdeologyCensus _colonyIdeologyCensus;
    private IdeologyStorytellerModifiers _ideologyStorytellerModifiers;
    private ProstheticCraftingRequirement _activeProstheticRecipe;
    private SurgicalProcedureResult _lastGraduatedSurgeryResult;

    private float _graduatedPainFactor = 1.0f;
    private float _graduatedMoveMultiplier = 1.0f;
    private float _graduatedWorkMultiplier = 1.0f;
    private float _graduatedWithdrawalPenalty;
    private float _prevColonistTinctureLevel;
    private float _prevColonistGutAlcohol;
    private int _visiblePredatorCount;
    private bool _graduatedPsychInitialized;

    private GraduatedPsychologyRenderSnapshot _publishedGraduatedPsych;
    private GraduatedPsychologyRenderSnapshot _renderedGraduatedPsych;
    private int _prevRenderedPredatorCount;
    private bool _prevRenderedWithdrawalActive;

    /// <summary>
    /// Initializes graduated RimWorldPsychology engines (prosthetic recipes, alchemical pharmacokinetics,
    /// and ideoligion-storyteller census coupling) without heap allocations in steady state.
    /// </summary>
    public void InitGraduatedPsychology()
    {
        _heroAlchemicalState = PawnAlchemicalState.CreateClean();
        _colonistAlchemicalState = PawnAlchemicalState.CreateClean();
        _activeProstheticRecipe = FantasyProstheticCraftingAndSurgeryEngine.GetRecipe(RunicAugmentationKind.DwarvenClockworkArm);
        _lastGraduatedSurgeryResult = default;
        _prevColonistTinctureLevel = 0.0f;
        _prevColonistGutAlcohol = 0.0f;
        _visiblePredatorCount = 0;
        _prevRenderedPredatorCount = 0;
        _prevRenderedWithdrawalActive = false;

        _faithCensusScratch[0] = _heroFaith;
        _faithCensusScratch[1] = _colonistFaith;
        _colonyIdeologyCensus = IdeoligionStorytellerCoupler.ComputeCensus(_faithCensusScratch);
        _ideologyStorytellerModifiers = IdeoligionStorytellerCoupler.EvaluateStorytellerModifiers(in _colonyIdeologyCensus);

        _graduatedPainFactor = 1.0f;
        _graduatedMoveMultiplier = 1.0f;
        _graduatedWorkMultiplier = 1.0f;
        _graduatedWithdrawalPenalty = 0.0f;
        _graduatedPsychInitialized = true;

        PublishGraduatedPsychologySnapshot();
    }

    /// <summary>
    /// Steps graduated psychology, two-compartment alchemical pharmacokinetics, ideoligion-storyteller
    /// coupling, and voxel line-of-sight sensory perception at 60Hz/1Hz on the simulation worker.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void StepGraduatedPsychology(ulong microTick)
    {
        if (!_graduatedPsychInitialized)
        {
            InitGraduatedPsychology();
        }

        const float dt = 1.0f / 60.0f;

        // 1. Drain explicit alchemical dose requests
        while (_pendingGraduatedDoses.TryDequeue(out var req))
        {
            if (req.TargetHero)
            {
                AlchemicalPharmacokineticsEngine.IngestDose(ref _heroAlchemicalState, req.Substance, req.DoseStrength, (long)microTick);
            }
            else
            {
                AlchemicalPharmacokineticsEngine.IngestDose(ref _colonistAlchemicalState, req.Substance, req.DoseStrength, (long)microTick);
            }
        }

        // Mirror colonist ale / Cinder Tincture administration edges from MainWorld.Interactions
        float curTincture = _colonistPharmacokinetics.ActiveTinctureAntisepticLevel;
        if (curTincture > _prevColonistTinctureLevel + 0.15f)
        {
            AlchemicalPharmacokineticsEngine.IngestDose(ref _colonistAlchemicalState, FantasySubstanceKind.CinderTincture, 0.75f, (long)microTick);
        }
        _prevColonistTinctureLevel = curTincture;

        float curGutAle = _colonistPharmacokinetics.GutAlcoholReservoir;
        if (curGutAle > _prevColonistGutAlcohol + 0.03f)
        {
            AlchemicalPharmacokineticsEngine.IngestDose(ref _colonistAlchemicalState, FantasySubstanceKind.DwarvenAle, 0.60f, (long)microTick);
        }
        _prevColonistGutAlcohol = curGutAle;

        // 2. Drain surgical grafting requests
        while (_pendingGraduatedSurgeries.TryDequeue(out var graftKind))
        {
            _activeProstheticRecipe = FantasyProstheticCraftingAndSurgeryEngine.GetRecipe(graftKind);
            lock (_colonistHealthLock)
            {
                _colonistHealth.CalculateCapacities(out _, out _, out float manip, out float sight, out _, out _, out _, out _);
                float roll = DeterministicUnitFloat(_config.Seed ^ microTick, 955UL);
                _lastGraduatedSurgeryResult = FantasyProstheticCraftingAndSurgeryEngine.EvaluateSurgicalInstallation(
                    graftKind,
                    doctorMedicalSkill: 12.0f,
                    doctorManipulation: Math.Clamp(manip, 0.1f, 1.5f),
                    doctorSight: Math.Clamp(sight, 0.1f, 1.5f),
                    roomSanitation: 0.85f,
                    ambientLux: 0.70f,
                    isPatientSedated: _colonistAlchemicalState.TissueConcentration >= 0.15f || _colonistPharmacokinetics.ActiveTinctureAntisepticLevel >= 0.25f,
                    rollZeroToOne: roll);

                if (_lastGraduatedSurgeryResult.IsSuccess)
                {
                    PawnBodyPartIndex targetPart = RunicAugmentationRegistry.GetDef(graftKind).TargetPart;
                    if (RunicProstheticSurgeryEngine.IsPartCompatible(targetPart, graftKind))
                    {
                        _colonistHealth.SetInstalledAugmentation(targetPart, graftKind);
                        _colonistHealth.CalculateCapacities(out _, out _, out _, out _, out _, out _, out _, out _);
                    }
                }
                else if (_lastGraduatedSurgeryResult.TraumaticPainInflicted > 0.0f)
                {
                    _colonistHealth.Pain = Math.Clamp(_colonistHealth.Pain + _lastGraduatedSurgeryResult.TraumaticPainInflicted * 0.25f, 0.0f, 1.0f);
                }
            }
        }

        // 3. 60Hz two-compartment pharmacokinetics ODE & active physiological modulation
        AlchemicalPharmacokineticsEngine.Step(ref _heroAlchemicalState, dt);
        AlchemicalPharmacokineticsEngine.Step(ref _colonistAlchemicalState, dt);
        AlchemicalPharmacokineticsEngine.EvaluateActiveEffects(
            in _colonistAlchemicalState,
            out _graduatedPainFactor,
            out _,
            out _graduatedMoveMultiplier,
            out _graduatedWorkMultiplier,
            out _graduatedWithdrawalPenalty);

        if (_graduatedPainFactor < 0.99f && _colonistHealth.Pain > 0.0f)
        {
            float analgesiaRelief = (1.0f - _graduatedPainFactor) * dt * 0.35f;
            _colonistHealth.Pain = Math.Max(0.0f, _colonistHealth.Pain - analgesiaRelief);
        }

        // 4. 1Hz Ideoligion-Storyteller coupling & PawnSensoryPerception line-of-sight evaluation
        if (microTick % 60 == 0)
        {
            _faithCensusScratch[0] = _heroFaith;
            _faithCensusScratch[1] = _colonistFaith;
            _colonyIdeologyCensus = IdeoligionStorytellerCoupler.ComputeCensus(_faithCensusScratch);
            _ideologyStorytellerModifiers = IdeoligionStorytellerCoupler.EvaluateStorytellerModifiers(in _colonyIdeologyCensus);

            // Couple ideological census raid multiplier to Storyteller pacing
            if (_storyteller != null)
            {
                _storyteller.DifficultyMultiplier = Math.Clamp(_ideologyStorytellerModifiers.RaidPointsMultiplier, 0.5f, 2.0f);
            }

            StepColonistSensoryPerception(microTick);
        }

        PublishGraduatedPsychologySnapshot();
    }

    /// <summary>
    /// Consumes the latest graduated psychology snapshot on the Godot render thread.
    /// Zero steady-state heap allocations; only posts HUD alerts on discrete state transitions.
    /// </summary>
    public void RenderGraduatedPsychology()
    {
        lock (_graduatedPsychPublishLock)
        {
            _renderedGraduatedPsych = _publishedGraduatedPsych;
        }

        if (!_renderedGraduatedPsych.IsInitialized) return;

        if (_renderedGraduatedPsych.VisiblePredatorCount > 0 && _prevRenderedPredatorCount == 0)
        {
            _lastMiningFeedback = $"[PERCEPTION] Colonist spotted {_renderedGraduatedPsych.VisiblePredatorCount} cavern predator(s) in line of sight.";
        }
        _prevRenderedPredatorCount = _renderedGraduatedPsych.VisiblePredatorCount;

        bool withdrawalActive = _renderedGraduatedPsych.WithdrawalMoodPenalty < -5.0f;
        if (withdrawalActive && !_prevRenderedWithdrawalActive)
        {
            _lastMiningFeedback = $"[ALCHEMY] Colonist experiencing {_renderedGraduatedPsych.ColonistAlchemical.Substance} withdrawal (Mood {_renderedGraduatedPsych.WithdrawalMoodPenalty:F1}).";
        }
        _prevRenderedWithdrawalActive = withdrawalActive;
    }

    /// <summary>
    /// Evaluates colonist 3D voxel line-of-sight via <see cref="PawnSensoryPerception"/> against apex predators,
    /// updating <see cref="PawnBeliefMask"/> and recording witnessed lethal/combat events with zero heap allocations.
    /// </summary>
    private void StepColonistSensoryPerception(ulong microTick)
    {
        if (_voxelWorld == null || _creatureAgents == null || _creatureAgents.Length <= 4 || !_creatureAgents[4].IsAlive)
        {
            _visiblePredatorCount = 0;
            return;
        }

        ref readonly var colonist = ref _creatureAgents[4];
        SVector3 eyePos = colonist.Position + new SVector3(0.0f, 1.25f, 0.0f);
        float heading = colonist.HeadingRadians;
        SVector3 forward = new(MathF.Sin(heading), 0.0f, MathF.Cos(heading));

        int visiblePredators = 0;
        int eventCount = 0;

        ReadOnlySpan<int> predatorSlots = stackalloc int[] { 0, 8, 9 };
        for (int i = 0; i < predatorSlots.Length; i++)
        {
            int slot = predatorSlots[i];
            if (slot >= _creatureAgents.Length) continue;
            ref readonly var agent = ref _creatureAgents[slot];
            SVector3 targetEye = agent.Position + new SVector3(0.0f, 0.45f, 0.0f);

            if (!agent.IsAlive)
            {
                if (eventCount < _sensoryEventsScratch.Length)
                {
                    _sensoryEventsScratch[eventCount++] = new ObservedEventRecord(
                        ObservedEventKind.CreatureDied,
                        targetEye,
                        agent.EntityId,
                        isHostile: true);
                }
                continue;
            }

            if (PawnSensoryPerception.CanPawnSeeTarget(_voxelWorld, eyePos, forward, targetEye, in _colonistHealth, ambientLux: 0.75f))
            {
                visiblePredators++;
            }
        }

        _visiblePredatorCount = visiblePredators;
        if (visiblePredators > 0)
        {
            _colonistBeliefs.SetBelief(EpistemicBelief.HostilePredatorDetected, microTick);
            _colonistBeliefs.ClearBelief(EpistemicBelief.AllClearRelaxed);
        }
        else
        {
            _colonistBeliefs.ClearBelief(EpistemicBelief.HostilePredatorDetected);
            _colonistBeliefs.SetBelief(EpistemicBelief.AllClearRelaxed, microTick);
        }

        if (eventCount > 0 && _colonistMemoryPool != null)
        {
            PawnSensoryPerception.ObserveEvents(
                _voxelWorld,
                eyePos,
                forward,
                _sensoryEventsScratch.AsSpan(0, eventCount),
                in _colonistHealth,
                in _colonistProfile,
                _colonistMemoryPool,
                microTick,
                ambientLux: 0.75f);
        }
    }

    private void PublishGraduatedPsychologySnapshot()
    {
        var snap = new GraduatedPsychologyRenderSnapshot
        {
            Census = _colonyIdeologyCensus,
            Modifiers = _ideologyStorytellerModifiers,
            HeroAlchemical = _heroAlchemicalState,
            ColonistAlchemical = _colonistAlchemicalState,
            ActiveRecipe = _activeProstheticRecipe,
            LastSurgery = _lastGraduatedSurgeryResult,
            PainReductionFactor = _graduatedPainFactor,
            MoveSpeedMultiplier = _graduatedMoveMultiplier,
            WorkSpeedMultiplier = _graduatedWorkMultiplier,
            WithdrawalMoodPenalty = _graduatedWithdrawalPenalty,
            VisiblePredatorCount = _visiblePredatorCount,
            IsInitialized = _graduatedPsychInitialized
        };

        lock (_graduatedPsychPublishLock)
        {
            _publishedGraduatedPsych = snap;
        }
    }
}
