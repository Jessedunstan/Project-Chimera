using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Perception;
using Chimera.Core.Micro.Physiology;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Affordance;
using Chimera.Core.Voxels;
using SVector3 = System.Numerics.Vector3;
using CoreVoxel = Chimera.Core.Voxels.Voxel;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Wires Cluster 1 Core-Orphaned Micro/Psychology/Affordance systems into MainWorld's
/// 60Hz/1Hz simulation worker and Command Chat:
/// <see cref="MentalBreakStateMachine"/>, <see cref="MentalBreakThresholds"/>,
/// <see cref="PawnSensoryPerception"/> (<see cref="PawnBeliefMask"/>),
/// <see cref="PawnToxicoKineticProfile"/>, <see cref="PawnVoxelRigDescriptor"/>,
/// <see cref="EntityPsychologyTracker"/>, <see cref="TriadicInnerSenateState"/>,
/// <see cref="ActiveInferenceCuriosityEngine"/>, <see cref="ColonyWisdomLedger"/>,
/// <see cref="AffordanceConceptClassifier"/>, <see cref="PhysicalAffordanceTarget"/>,
/// and <see cref="ProceduralAffordanceEngine"/>.
/// </summary>
public partial class MainWorld
{
    private MentalBreakStateMachine? _colonistBreakMachine;
    private EntityPsychologyTracker? _colonistPsychTracker;
    private ColonyWisdomLedger? _colonyWisdom;
    private AffordanceConceptClassifier? _colonistAffordanceClassifier;

    private PawnBeliefMask _heroBeliefs = PawnBeliefMask.Default;
    private PawnBeliefMask _colonistBeliefs = PawnBeliefMask.Default;
    private PawnToxicoKineticProfile _heroToxicoProfile = PawnToxicoKineticProfile.CreateDefault();
    private PawnToxicoKineticProfile _colonistToxicoProfile = PawnToxicoKineticProfile.CreateDefault();
    private TriadicInnerSenateState _colonistSenate = TriadicInnerSenateState.CreateDefault();
    private SenateDeliberationResult _lastSenateResult;
    private ActiveInferenceCuriosityEngine _colonistCuriosity = ActiveInferenceCuriosityEngine.CreateDefault();
    private PhysicalAffordanceTarget _shelterDoorAffordance;
    private AffordanceReachKinematics _lastAffordanceReach;
    private ulong _pawnMindLastTick;

    private void InitializePawnMind(int playerBaseX, int playerBaseZ)
    {
        _colonistBreakMachine = new MentalBreakStateMachine();
        _colonistBreakMachine.UpdateThresholds(
            neuroticism: _colonistProfile.Neuroticism,
            ironWill: _colonistProfile.Conscientiousness,
            volatility: 0.25f);
        _colonistBreakMachine.OnBreakStarted += (tier, defId, tick) =>
        {
            _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(201, $"[{tier} Break: {defId}]", "Distressed", 4.5f, false));
        };

        _colonistPsychTracker = new EntityPsychologyTracker(201, initialMood: _colonistCurrentMood)
        {
            Neuroticism = _colonistProfile.Neuroticism,
            Devotion = _colonistProfile.Conscientiousness,
            Tribalism = _colonistProfile.Agreeableness,
            IronWill = _colonistProfile.Conscientiousness,
            Volatility = 0.25f
        };

        _colonyWisdom = new ColonyWisdomLedger();
        _colonistAffordanceClassifier = new AffordanceConceptClassifier(dialectCohortId: 201, initialAgeYears: 12.0f);

        int doorY = (_stratigraphy?.GetSurfaceElevation(playerBaseX + 2, playerBaseZ + 2) ?? 64) + 1;
        _shelterDoorAffordance = new PhysicalAffordanceTarget(
            targetId: 1001,
            category: AffordanceCategory.HingedBarrier,
            material: MaterialId.WoodOak,
            hingeAnchor: new SVector3(playerBaseX + 2, doorY, playerBaseZ + 2),
            hingeAxis: SVector3.UnitY,
            leverageArmLength: 0.95f);

        _heroBeliefs = PawnBeliefMask.Default;
        _colonistBeliefs = PawnBeliefMask.Default;
        _colonistBeliefs.SetBelief(EpistemicBelief.QuartersStructurallySafe, 0);
        _heroToxicoProfile = PawnToxicoKineticProfile.CreateDefault();
        _colonistToxicoProfile = PawnToxicoKineticProfile.CreateDefault();
        _colonistSenate = TriadicInnerSenateState.CreateDefault();
        _colonistCuriosity = ActiveInferenceCuriosityEngine.CreateDefault();
    }

    private void StepPawnMind(ulong microTick, ulong simTick, List<DfCaveInEvent> activeCaveIns)
    {
        _pawnMindLastTick = microTick;
        // 60Hz zero-alloc pharmacokinetics & curiosity decay
        _heroToxicoProfile.StepSimulation(1.0f / 60.0f);
        _colonistToxicoProfile.StepSimulation(1.0f / 60.0f);
        _colonistCuriosity.StepSimulation(1.0f / 60.0f);

        // Record cave-in trauma into ColonyWisdomLedger & EpistemicBeliefs
        if (activeCaveIns.Count > 0 && _colonyWisdom != null)
        {
            for (int i = 0; i < activeCaveIns.Count; i++)
            {
                var ev = activeCaveIns[i];
                int packed = ((ev.X & 0x3FF) << 20) | ((ev.Y & 0x3FF) << 10) | (ev.Z & 0x3FF);
                _colonyWisdom.TryRecordTrauma(hazardArchetypeId: 0, invariantActionId: 0, packed, emotionalValence: 18000, scribeGeneration: 1);
            }
            _colonistBeliefs.SetBelief(EpistemicBelief.CaveInImminent, microTick);
        }

        // 1Hz psychological, sensory, and senate updates
        if (microTick % 60 == 0)
        {
            if (_colonistPsychTracker != null)
            {
                _colonistPsychTracker.Saturation = _colonistNeeds.FoodSaturation;
                _colonistPsychTracker.Rest = _colonistNeeds.RestEnergy;
                _colonistPsychTracker.Joy = _colonistNeeds.JoyLevel;
                _colonistPsychTracker.Pain = _colonistHealth.Pain;
                _colonistPsychTracker.StepSimulationTick(simTick);
            }

            _colonistBreakMachine?.TickMentalState(
                (long)microTick,
                _colonistCurrentMood,
                _colonistProfile.Neuroticism,
                isPyromaniac: false,
                _colonistMemoryPool);

            // Sample 1 sector per second in ActiveInferenceCuriosityEngine around colonist
            if (_creatureAgents.Length > 4 && _voxelWorld != null)
            {
                int sector = (int)((microTick / 60) % 32);
                int layer = sector / 8;
                int az = sector % 8;
                float angle = az * (MathF.PI * 2.0f / 8.0f);
                int sx = (int)MathF.Floor(_creatureAgents[4].Position.X + MathF.Cos(angle) * 3.0f);
                int sy = (int)MathF.Floor(_creatureAgents[4].Position.Y + layer);
                int sz = (int)MathF.Floor(_creatureAgents[4].Position.Z + MathF.Sin(angle) * 3.0f);
                bool solid = _voxelWorld.GetVoxel(sx, sy, sz).Material != CoreVoxel.Air.Material;
                _colonistCuriosity.ObserveSector(sector, solid);

                // Propagate beliefs between Hero and Colonist when co-located
                float distToHero = SVector3.Distance(_heroKinematicBody.Position, _creatureAgents[4].Position);
                if (distToHero <= 5.5f)
                {
                    PawnBeliefMask.PropagateBelief(ref _heroBeliefs, in _colonistBeliefs, relationshipTrust: 0.65f, microTick);
                }

                // Procedural affordance reach check toward shelter door
                _lastAffordanceReach = ProceduralAffordanceEngine.SolveReachKinematics(
                    in _shelterDoorAffordance,
                    _creatureAgents[4].Position,
                    actorHeight: 1.25f);
            }

            _colonistSenate.MetabolicSatiety = _colonistNeeds.FoodSaturation;
            _lastSenateResult = _colonistSenate.Deliberate(rewardPotential: 0.6f, perceivedRisk: 0.25f, tribalTraditionAlignment: 0.7f);
        }

        // Macro tick (60s): Ebbinghaus decay on ColonyWisdomLedger
        if (microTick > 0 && microTick % 3600 == 0)
        {
            _colonyWisdom?.StepEbbinghausDecay();
        }
    }

    private bool TryHandlePawnMindCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/mind":
            {
                float mood = _colonistPsychTracker?.CurrentMood ?? _colonistCurrentMood;
                string breakInfo = _colonistBreakMachine != null
                    ? $"{_colonistBreakMachine.CurrentTier} (Minor<{_colonistBreakMachine.MinorThreshold:F2})"
                    : "n/a";
                _commandChat?.AddLogMessage(
                    $"[color=#80deea]🧠 Pawn Mind (/mind):[/color] Mood={mood:F2} | Break={breakInfo} | " +
                    $"Senate={_lastSenateResult.DominantVoice}({_lastSenateResult.ConsensusScore:F2}) | " +
                    $"Curiosity={_colonistCuriosity.ObservedSectorRatio:P0} (Surprise={_colonistCuriosity.EpistemicSurpriseMetric:F2}) | " +
                    $"BrainWant={_colonistBrainState.DominantWant} (DA={_colonistBrainState.DopamineLevel01:F2}) | " +
                    $"Wisdom={_colonyWisdom?.ActiveCount ?? 0} entries");
                return true;
            }
            case "/senate":
            {
                _colonistSenate.MetabolicSatiety = _colonistNeeds.FoodSaturation;
                _lastSenateResult = _colonistSenate.Deliberate(0.75f, 0.35f, 0.65f);
                _commandChat?.AddLogMessage(
                    $"[color=#ce93d8]⚖️ Triadic Inner Senate:[/color] Dominant={_lastSenateResult.DominantVoice}, " +
                    $"Consensus={_lastSenateResult.ConsensusScore:F2}, Approved={_lastSenateResult.IsApproved == 1}, " +
                    $"HangryFriction={_lastSenateResult.NetSocialFrictionDelta:F2}");
                return true;
            }
            case "/toxico":
            {
                if (parts.Length >= 2)
                {
                    var compound = parts[1].ToLowerInvariant() switch
                    {
                        "caffeine" => PlantCompoundType.CaffeineAlkaloid,
                        "slime" => PlantCompoundType.SlimeMoldAlkaloid,
                        "spore" => PlantCompoundType.ExoticFungalSpore,
                        "sulfur" => PlantCompoundType.SwampMiasmaSulfur,
                        _ => PlantCompoundType.None
                    };
                    if (compound != PlantCompoundType.None)
                    {
                        _heroToxicoProfile.IngestCompound(compound, 0.35f);
                    }
                }
                _commandChat?.AddLogMessage(
                    $"[color=#a5d6a7]🧪 ToxicoKinetic (/toxico):[/color] Caffeine={_heroToxicoProfile.CaffeineConcentration:F2}, " +
                    $"Slime={_heroToxicoProfile.SlimeMoldAlkaloidLoad:F2}, Spore={_heroToxicoProfile.FungalSporeAerosolTiter:F2}, " +
                    $"AdrenalFatigue={_heroToxicoProfile.AdrenalFatigue:F2}");
                return true;
            }
            case "/rig":
            {
                bool hit = PawnVoxelRigDescriptor.TryRaycastPawnRig(
                    new SVector3(0f, 1.55f, -2.0f),
                    new SVector3(0f, 0f, 1f),
                    in _colonistHealth,
                    out VoxelBoneKind bone,
                    out PawnBodyPartIndex part,
                    out float dist);
                _commandChat?.AddLogMessage(
                    $"[color=#ffcc80]🦴 PawnVoxelRig (/rig):[/color] Hit={hit}, Bone={bone}, Part={part}, Dist={dist:F2}m");
                return true;
            }
            case "/wisdom":
            {
                if (_colonyWisdom != null && parts.Length >= 2 && parts[1].Equals("share", StringComparison.OrdinalIgnoreCase) && _colonyWisdom.ActiveCount > 0)
                {
                    _colonyWisdom.ShareStoryInTavern(0);
                }
                _commandChat?.AddLogMessage(
                    $"[color=#ffe082]📜 ColonyWisdomLedger (/wisdom):[/color] ActiveEntries={_colonyWisdom?.ActiveCount ?? 0}, " +
                    $"HeroBeliefs=0x{(ulong)_heroBeliefs.Beliefs:X}, ColonistBeliefs=0x{(ulong)_colonistBeliefs.Beliefs:X}");
                return true;
            }
            case "/affordance":
            {
                bool moved = ProceduralAffordanceEngine.StepInteractionTick(ref _shelterDoorAffordance, new SVector3(45f, 0f, 25f));
                _colonistAffordanceClassifier?.ProcessPlayInteraction(in _shelterDoorAffordance, 45f, _shelterDoorAffordance.AngularVelocityRadPerSec, _pawnMindLastTick);
                string lexeme = _colonistAffordanceClassifier != null &&
                                _colonistAffordanceClassifier.TryFastPerceptionLookup(AffordanceCategory.HingedBarrier, out var mem)
                    ? mem.AssociatedLexeme.ToPhoneticString()
                    : "unclassified";
                _commandChat?.AddLogMessage(
                    $"[color=#90caf9]🚪 Affordance (/affordance):[/color] Moved={moved}, Angle={_shelterDoorAffordance.CurrentAngleRad:F2}rad, " +
                    $"CanReach={_lastAffordanceReach.CanReach}, Concepts={_colonistAffordanceClassifier?.CategorizedConceptCount ?? 0}, Lexeme='{lexeme}'");
                return true;
            }
            default:
                return false;
        }
    }
}
