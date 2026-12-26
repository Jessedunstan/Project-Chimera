using System;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Psychology;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation-layer bridge unifying colonist BrainBubble, MentalBreakStateMachine,
/// TriadicInnerSenate, and DF Strange Moods so there is zero split-brain disconnection.
/// </summary>
public partial class MainWorld
{
    private UnifiedMindBridgeState _mindBridgeState;
    private UnifiedMindDirective _lastMindDirective;
    private bool _mindBridgeInitialized;

    private void InitializeMindBridge()
    {
        if (!_colonistBrainInitialized)
        {
            _colonistBrainTraits = BrainBubbleGenomeTraits.FromGenomeAndTraits(in _elderGenome, in _colonistProfile);
            _colonistBrainState = BrainBubbleState.CreateDefault(in _colonistBrainTraits);
            _colonistBrainInitialized = true;
        }

        if (_colonistBreakMachine == null)
        {
            _colonistBreakMachine = new MentalBreakStateMachine();
            _colonistBreakMachine.UpdateThresholds(
                neuroticism: _colonistProfile.Neuroticism,
                ironWill: _colonistProfile.Conscientiousness,
                volatility: 0.25f);
        }

        _colonistSenate = TriadicInnerSenateState.CreateDefault(
            ambition: _colonistBrainTraits.Curiosity,
            paranoia: _colonistBrainTraits.Neuroticism,
            dogma: _colonistBrainTraits.ConformityWeight);
        _colonistBrainState.InnerSenate = _colonistSenate;

        _mindBridgeState = UnifiedMindBridgeState.CreateDefault(_colonistCurrentMood);
        _lastMindDirective = default;
        _mindBridgeInitialized = true;
    }

    private void StepMindBridge(ulong microTickIndex)
    {
        if (!_mindBridgeInitialized)
        {
            InitializeMindBridge();
        }

        if (_colonistNeeds != null)
        {
            _colonistSenate.MetabolicSatiety = _colonistNeeds.FoodSaturation;
        }

        // Mirror AdvancedMentalBreakSystem breaks into MentalBreakStateMachine if initiated externally
        if (_colonistMental != null &&
            _colonistMental.IsInMentalBreak &&
            _colonistBreakMachine != null &&
            !_colonistBreakMachine.IsInMentalBreak)
        {
            MentalBreakTier mappedTier = _colonistMental.CurrentDirective.Tier switch
            {
                StagedBreakTier.Extreme => MentalBreakTier.Extreme,
                StagedBreakTier.Major => MentalBreakTier.Major,
                _ => MentalBreakTier.Minor
            };
            _colonistBreakMachine.TriggerBreak(
                mappedTier,
                _colonistProfile.HasTrait(PawnTraitFlags.Pyromaniac),
                (long)microTickIndex);
        }

        uint entityId = (uint)(_creatureAgents.Length > 4 ? _creatureAgents[4].EntityId : 201u);
        bool is1HzTick = (microTickIndex % 60UL) == 0;

        _lastMindDirective = UnifiedMindBreakBridge.StepUnifiedMind(
            ref _colonistBrainState,
            ref _colonistSenate,
            _colonistBreakMachine,
            ref _strangeMoods[0],
            ref _mindBridgeState,
            in _colonistProfile,
            _colonistMemoryPool,
            actorEntityId: entityId,
            microTickIndex: microTickIndex,
            ref _colonistCurrentMood,
            dtSeconds: 1.0f / 60.0f,
            creativeObsessionSlider01: 0.50f,
            evaluateMentalBreakTick: is1HzTick);

        _lastSenateResult = _mindBridgeState.LastSenateResult;

        // Mirror unified mental breaks back into AdvancedMentalBreakSystem so job/visual systems agree
        if (_lastMindDirective.InMentalBreak && _colonistMental != null && !_colonistMental.IsInMentalBreak)
        {
            StagedBreakTier triggerTier = _lastMindDirective.BreakTier != StagedBreakTier.None
                ? _lastMindDirective.BreakTier
                : StagedBreakTier.Minor;
            _colonistMental.TriggerMentalBreak(triggerTier, (long)microTickIndex, in _colonistProfile);
        }

        if (_creatureAgents.Length > 4)
        {
            _creatureAgents[4].Mood = _lastMindDirective.SyncedMood01;
            _creatureAgents[4].IsInMentalBreak = _lastMindDirective.InMentalBreak || (_colonistMental != null && _colonistMental.IsInMentalBreak);
        }

        if (_lastMindDirective.TriggeredStrangeMood)
        {
            _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(
                entityId,
                $"✨ \"A {_lastMindDirective.ActiveStrangeMood} inspiration grips my soul! I must claim a workshop!\"",
                "JoyOfDeepStone",
                4.5f,
                false));
        }

        // Apply continuous 1Hz social friction delta from Triadic Senate / Breaks onto colonist-hero base opinion
        if (is1HzTick && _lastMindDirective.SocialFrictionDelta > 0.10f)
        {
            ref var heroRecord = ref _colonistSocialMatrix.GetOrCreateRecord(1UL);
            heroRecord.BaseOpinion = Math.Clamp(heroRecord.BaseOpinion - (_lastMindDirective.SocialFrictionDelta * 0.5f), -100.0f, 100.0f);
        }
    }

    private bool TryHandleMindBridgeCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;

        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !parts[0].Equals("/mindbridge", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!_mindBridgeInitialized)
        {
            InitializeMindBridge();
        }

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        ulong tick = _currentSimMicroTick;

        switch (sub)
        {
            case "obsess":
                _mindBridgeState.CreativeObsession01 = 0.95f;
                _mindBridgeState.ObsessionRefractory01 = 0.0f;
                _colonistSenate.AmbitionWeight = Math.Max(_colonistSenate.AmbitionWeight, 0.85f);
                _colonistSenate.LastDeliberationScore = 0.50f;
                _mindBridgeState.LastSenateResult.ConsensusScore = 0.50f;
                StepMindBridge(tick);
                _commandChat?.AddLogMessage(
                    $"[color=#ce93d8]🧠 /mindbridge obsess:[/color] Obsession={_lastMindDirective.CreativeObsession01:F2}, " +
                    $"StrangeMood={_lastMindDirective.ActiveStrangeMood}, ArtifactClaim={_lastMindDirective.ArtifactClaimActive}, " +
                    $"JobOverride={_lastMindDirective.JobPriorityOverride} ({_lastMindDirective.SuggestedJobKind})");
                return true;

            case "collapse":
                _colonistCurrentMood = 0.10f;
                _colonistBrainState.Mood01 = 0.10f;
                _mindBridgeState.ObsessionRefractory01 = 0.0f;
                StepMindBridge(tick - (tick % 60UL));
                _commandChat?.AddLogMessage(
                    $"[color=#ef9a9a]🧠 /mindbridge collapse:[/color] SyncedMood={_lastMindDirective.SyncedMood01:F2}, " +
                    $"BreakTier={_lastMindDirective.BreakTier}, StrangeMood={_lastMindDirective.ActiveStrangeMood}, " +
                    $"Friction={_lastMindDirective.SocialFrictionDelta:F2}");
                return true;

            case "sync":
                StepMindBridge(tick - (tick % 60UL));
                _commandChat?.AddLogMessage(
                    $"[color=#80cbc4]🧠 /mindbridge sync:[/color] Synchronized BrainBubble, BreakMachine, Senate & StrangeMoods at tick {tick}.");
                return true;

            default:
                _commandChat?.AddLogMessage(
                    $"[color=#80deea]🧠 MindBridge (/mindbridge):[/color] Mood={_lastMindDirective.SyncedMood01:F2} " +
                    $"(Brain={_colonistBrainState.Mood01:F2}) | Want={_lastMindDirective.DominantWant} | " +
                    $"Senate={_lastMindDirective.DominantSenateVoice}({_lastMindDirective.SenateConsensusScore:F2}) | " +
                    $"Break={_lastMindDirective.BreakTier}/{_lastMindDirective.MachineBreakTier} | " +
                    $"StrangeMood={_lastMindDirective.ActiveStrangeMood} (Claim={_lastMindDirective.ArtifactClaimActive}) | " +
                    $"Override={_lastMindDirective.JobPriorityOverride}->{_lastMindDirective.SuggestedJobKind} | " +
                    $"Friction={_lastMindDirective.SocialFrictionDelta:F2} | Obsession={_lastMindDirective.CreativeObsession01:F2}");
                _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /mindbridge <status|sync|obsess|collapse>[/color]");
                return true;
        }
    }
}
