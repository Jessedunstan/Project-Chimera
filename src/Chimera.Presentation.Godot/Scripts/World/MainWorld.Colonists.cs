using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Construction;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Social;
using Chimera.Core.Micro.SocialWeb;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Staging.SubterraneanFauna;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Colonist and troglodyte simulation steps, dialogue and barter.
/// </summary>
public partial class MainWorld
{
    private const ulong AmbientChatterMinIntervalTicks = 3600UL;   // >= 60s between autonomous ambient bubbles
    private const ulong AmbientSameLineCooldownTicks = 18000UL;    // >= 5min before repeating identical ambient chatter
    private readonly AgentLandingDetector _colonistLandingDetector = new(); // simulation worker only
    private ulong _lastAmbientBubbleTick;
    private ulong _lastAmbientSameLineTick;
    private string _lastAmbientBubbleText = string.Empty;
    private BrainBubbleGenomeTraits _colonistBrainTraits;
    private BrainBubbleState _colonistBrainState;
    private bool _colonistBrainInitialized;
    private CreatureSomaticState _redApexLizardSomatic;
    private CreatureSomaticState _pinkClimberLizardSomatic;
    private bool _lizardSomaticsInitialized;

    private bool TryEnqueueAmbientSpeechBubble(ulong entityId, string text, string tone, float duration, ulong microTick, bool speakTts)
    {
        if (_lastAmbientBubbleTick != 0 && (microTick - _lastAmbientBubbleTick) < AmbientChatterMinIntervalTicks)
        {
            return false;
        }
        if (string.Equals(text, _lastAmbientBubbleText, StringComparison.Ordinal) &&
            _lastAmbientSameLineTick != 0 &&
            (microTick - _lastAmbientSameLineTick) < AmbientSameLineCooldownTicks)
        {
            return false;
        }

        _lastAmbientBubbleTick = microTick;
        _lastAmbientSameLineTick = microTick;
        _lastAmbientBubbleText = text;
        _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(entityId, text, tone, duration, speakTts));
        return true;
    }

    private void StepColonistMicroTick(ulong microTick, ulong simTick, List<DfCaveInEvent> activeCaveIns, Span<DfCaveInEvent> caveInScratch)
    {
        if (!_colonistBrainInitialized)
        {
            _colonistBrainTraits = BrainBubbleGenomeTraits.FromGenomeAndTraits(in _elderGenome, in _colonistProfile);
            _colonistBrainState = BrainBubbleState.CreateDefault(in _colonistBrainTraits);
            _colonistBrainInitialized = true;
        }

        // Bind live fortress dwarf sensory inputs through SensoryMembraneInput (zero telepathic bypass)
        var sensory = new SensoryMembraneInput
        {
            SightThreat01 = activeCaveIns.Count > 0 ? 1.0f : 0.0f,
            SightBeauty01 = Math.Clamp((_colonistNeeds.BeautyLevel + 1.0f) * 0.5f, 0.0f, 1.0f),
            SoundAlarm01 = _colonistMental.IsInMentalBreak ? 0.6f : 0.0f,
            TouchPain01 = Math.Clamp(_colonistHealth.Pain, 0.0f, 1.0f),
            TouchComfort01 = Math.Clamp(_colonistNeeds.ComfortLevel, 0.0f, 1.0f),
            Exertion01 = Math.Clamp(_colonistNeeds.PhysicalExertion, 0.0f, 1.0f),
            CaloricIntake01 = _colonistNeeds.FoodSaturation > 0.85f ? 0.15f : 0.0f,
            RestGain01 = _colonistNeeds.RestEnergy > 0.90f ? 0.15f : 0.0f,
            SafetyCleared01 = activeCaveIns.Count == 0 ? 0.25f : 0.0f
        };
        BrainBubbleClosedLoopEngine.StepTick(ref _colonistBrainState, in _colonistBrainTraits, in sensory, 1.0f / 60.0f);

        while (_pendingDialogueBrawlStrikes.TryDequeue(out var queuedBrawl))
        {
            ResolveSocialBrawlExchangeOnWorker(queuedBrawl.ColonistEntityId, queuedBrawl.StrikeType, queuedBrawl.Seed, heroCounterStrikes: true);
        }

        AnatomicalCombatResolver.StepBleeding(_colonistCombatAnatomy, in _combatSettings, ref _colonistHealth);
        _colonistHealth.CalculateCapacities(out _, out _, out _, out _, out _, out _, out _, out _);
        AnatomicalCombatResolver.StepHealing(_colonistCombatAnatomy, in _combatSettings, ref _colonistHealth);

        // 1. Advance needs every second (60 micro-ticks)
        if (microTick % 60 == 0)
        {
            // Continuous Spatial Enclosure Scan & Dwarf Subterranean Acclimation (Law XI)
            int colFootX = (int)MathF.Floor(_creatureAgents[4].Position.X);
            int colFootY = (int)MathF.Floor(_creatureAgents[4].Position.Y);
            int colFootZ = (int)MathF.Floor(_creatureAgents[4].Position.Z);
            var scan = SpatialEnclosureCalculator.ScanEnclosure(_voxelWorld, colFootX, colFootY, colFootZ);
            _colonistNeeds.UpdateSpatialPsychology(in scan, 60);

            _colonistNeeds.StepSimulationTicks(simTick, 1);

            if (microTick % 60 == 0)
            {
                // 1Hz Unified Psychology: Needs + ThoughtMemoryPool + TraumaAndCatharsisSystem -> ContinuousMoodModel -> AdvancedMentalBreakSystem
                _colonistNeeds.CalculateTotalNeedMoodOffset(
                    out float hOff, out float rOff, out float jOff, out float cOff, out float bOff, out float rsOff, out _);
                if (_colonistNeeds.FoodSaturation < 0.02f)
                {
                    TraumaAndCatharsisSystem.RecordTrauma(_colonistTraumas, ChronicTraumaKind.ProlongedStarvation, in _colonistProfile, (long)microTick);
                }

                float traumaPenalty = TraumaAndCatharsisSystem.CalculateNetTraumaMoodPenalty(_colonistTraumas, (long)microTick);
                float memoryMoodSum = _colonistMemoryPool.GetAggregateMoodOffset((long)microTick);
                float targetMood = ContinuousMoodModel.CalculateTargetMood(
                    hOff, rOff, jOff, cOff, bOff, rsOff,
                    painOffset: -_colonistHealth.Pain * 20.0f,
                    thermalOffset: 0.0f,
                    memoryMoodSum: memoryMoodSum - traumaPenalty);
                _colonistCurrentMood = ContinuousMoodModel.StepMoodTowardTarget(_colonistCurrentMood, targetMood, elapsedTicks: 60, isSleeping: false);

                // Pass _colonistMemoryPool so AdvancedMentalBreakSystem.RecoverFromBreak handles Catharsis cleanly (zero double-Catharsis)
                _colonistMental.StepMentalState((long)microTick, _colonistCurrentMood, in _colonistProfile, memoryPool: _colonistMemoryPool, elapsedTicks: 60);
                _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)microTick, _colonistMemoryPool, in _colonistProfile);
                _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;

                // SocialInteractionSimulator between Hero (#1) and Colonist (#201) when co-located
                float distToHero = SVector3.Distance(_heroKinematicBody.Position, _creatureAgents[4].Position);
                if (distToHero <= 5.5f && microTick >= _nextSocialInteractionTick)
                {
                    float socialRoll = DeterministicUnitFloat(_config.Seed ^ microTick, 921);
                    var socialResult = SocialInteractionSimulator.ExecuteInteraction(
                        initiatorId: 1,
                        targetId: 201,
                        initiatorMood: _colonistCurrentMood,
                        in _heroProfile,
                        in _colonistProfile,
                        _heroSocialMatrix,
                        _colonistSocialMatrix,
                        microTick,
                        socialRoll);
                    _lastSocialInteractionType = socialResult.Type;

                    ThoughtMemoryDefId memDef = socialResult.Type switch
                    {
                        SocialInteractionType.DeepTalk => ThoughtMemoryDefId.DeepTalk,
                        SocialInteractionType.KindWords => ThoughtMemoryDefId.KindWords,
                        SocialInteractionType.Slight => ThoughtMemoryDefId.Slighted,
                        SocialInteractionType.Insult => ThoughtMemoryDefId.Insulted,
                        SocialInteractionType.SocialFightTriggered => ThoughtMemoryDefId.SocialFight,
                        _ => ThoughtMemoryDefId.Chitchat
                    };
                    // Route mood solely through ThoughtMemoryPool (no double-counting with MoodDeltaTarget)
                    _colonistMemoryPool.AddMemory(
                        memDef,
                        moodOffset: socialResult.MoodDeltaTarget,
                        opinionOffset: socialResult.OpinionDelta,
                        currentTick: (long)microTick,
                        durationTicks: 18000,
                        halfLifeTicks: 9000.0f,
                        targetEntityId: 1);
                    _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)microTick, _colonistMemoryPool, in _colonistProfile);
                    _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;

                    if (socialResult.TriggeredSocialFight)
                    {
                        var strikeType = (BrawlStrikeType)(microTick % 4UL);
                        ResolveSocialBrawlExchangeOnWorker(201UL, strikeType, _config.Seed ^ microTick, heroCounterStrikes: true);
                        _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(201, "⚔️ Social Fight!", "BrawlInitiated", 3.5f));
                    }

                    ulong cooldownTicks = (ulong)Math.Clamp((1.5f - _colonistProfile.Extraversion) * 300.0f, 120.0f, 480.0f);
                    _nextSocialInteractionTick = microTick + cooldownTicks;
                }

                // StorytellerTensionEngine 1Hz pacing & real-world incident execution
                StepStorytellerAt1Hz(microTick);
            }

            _creatureAgents[4].Mood = _colonistCurrentMood;
            _creatureAgents[4].IsInMentalBreak = _colonistMental.IsInMentalBreak;
        }

        var colHead = new SVector3(_creatureAgents[4].Position.X, _creatureAgents[4].Position.Y + 1.2f, _creatureAgents[4].Position.Z);
        ColonistVisualThoughtEngine.UpdateVisualThoughtState(
            ref _colonistVisualThought,
            colHead,
            _colonistNeeds,
            _creatureAgents[4].Mood,
            _colonistMental != null ? _colonistMental.CurrentDirective.Kind : StagedBreakKind.None,
            1.0f / 60.0f);

        // Step Rain World Cavern Lizard Dynamic Ecology, Chromatic Camouflage & Cyan Jet Impulse (60Hz AabbVoxelCollider)
        float lizardDaylight01 = CavernAtmosphereBlender.EvaluateDayNight(microTick).Daylight01;
        if (!_lizardSomaticsInitialized)
        {
            _redApexLizardSomatic = CavernLizardEcologyEngine.CreateLizardSomatic(
                CavernLizardKind.RedApex,
                seed: 101u,
                initialDaylight01: lizardDaylight01);
            _pinkClimberLizardSomatic = CavernLizardEcologyEngine.CreateLizardSomatic(
                CavernLizardKind.PinkClimber,
                seed: 109u,
                initialDaylight01: lizardDaylight01);
            _lizardSomaticsInitialized = true;
        }

        if (StepPossessedBody(RedLizardSlot, ref _redLizardBody, microTick))
        {
            _redApexLizard.Position = _redLizardBody.Position; // the AI resumes from the body on release (no snap back)
        }
        else if (BodyChunkResidency.MustWait(_voxelWorld, in _redLizardBody))
        {
            // A collision chunk of the body is not loaded (far from the streaming centre): the body and its AI wait.
        }
        else if (!StepLizardDenTrip(LizardDenTripRed, ref _redLizardBody, 0, microTick, bodyDryMassKg: 38.0f) && _creatureAgents.Length > 1 && _creatureAgents[1].IsAlive)
        {
            SVector3 preyPos = _creatureAgents[1].Position;
            CavernLizardEcologyEngine.StepLizardMicroTick(
                ref _redApexLizard,
                ref _redApexLizardSomatic,
                microTick,
                in preyPos,
                hasValidPreyTarget: true,
                isNearVerticalWall: false,
                daylight01: lizardDaylight01,
                foodWeb: _ecosystemSim?.FoodWeb,
                dt: 1.0f / 60.0f);
            _redLizardBody.Velocity = (_redApexLizard.Position - _redLizardBody.Position) * 60.0f;
            var redHoriz = new System.Numerics.Vector2(_redLizardBody.Velocity.X, _redLizardBody.Velocity.Z);
            var redInput = new KinematicInput(redHoriz, jump: false, moveSpeed: redHoriz.Length(), gravity: KinematicInput.DefaultGravity);
            StepAiLizardBody(0, ref _redLizardBody, in redInput, bodyDryMassKg: 38.0f);
            _redApexLizard.Position = _redLizardBody.Position;
            _creatureAgents[0].Position = _redLizardBody.Position;
            _creatureAgents[0].HeadingRadians = _redApexLizard.HeadingRad;
        }

        if (_creatureAgents.Length > 2 && _creatureAgents[2].IsAlive && !BodyChunkResidency.MustWait(_voxelWorld, in _pinkLizardBody))
        {
            SVector3 elevatedPreyPos = new SVector3(_creatureAgents[2].Position.X, _creatureAgents[2].Position.Y + 2.5f, _creatureAgents[2].Position.Z);
            CavernLizardEcologyEngine.StepLizardMicroTick(
                ref _pinkClimberLizard,
                ref _pinkClimberLizardSomatic,
                microTick,
                in elevatedPreyPos,
                hasValidPreyTarget: true,
                isNearVerticalWall: true,
                daylight01: lizardDaylight01,
                foodWeb: _ecosystemSim?.FoodWeb,
                dt: 1.0f / 60.0f);
            _pinkLizardBody.Velocity = (_pinkClimberLizard.Position - _pinkLizardBody.Position) * 60.0f;
            var pinkHoriz = new System.Numerics.Vector2(_pinkLizardBody.Velocity.X, _pinkLizardBody.Velocity.Z);
            var pinkInput = new KinematicInput(pinkHoriz, jump: false, moveSpeed: pinkHoriz.Length(), gravity: KinematicInput.DefaultGravity);
            AabbVoxelCollider.Step(_voxelWorld, ref _pinkLizardBody, in pinkInput, _stratigraphy, bodyDryMassKg: 24.0f);
            _pinkClimberLizard.Position = _pinkLizardBody.Position;
        }

        if (_creatureAgents.Length > 8 && _creatureAgents[8].IsAlive)
        {
            if (!StepPossessedBody(WhiteLizardSlot, ref _whiteLizardBody, microTick) && !BodyChunkResidency.MustWait(_voxelWorld, in _whiteLizardBody) &&
                !StepLizardDenTrip(LizardDenTripWhite, ref _whiteLizardBody, 8, microTick, bodyDryMassKg: 22.0f))
            {
                var whiteInput = new KinematicInput(System.Numerics.Vector2.Zero, jump: false, moveSpeed: 0.0f, gravity: KinematicInput.DefaultGravity);
                StepAiLizardBody(WhiteLizardSlot, ref _whiteLizardBody, in whiteInput, bodyDryMassKg: 22.0f);
            }
            _creatureAgents[8].Position = _whiteLizardBody.Position;
            // Only a walk breaks the camouflage: the vertical speed of the grounded body (gravity each tick) is not a movement.
            var whiteWalkVelocity = new SVector3(_whiteLizardBody.Velocity.X, 0.0f, _whiteLizardBody.Velocity.Z);
            _whiteLizardCamo.StepCamouflage(microTick, _whiteLizardBody.Position, whiteWalkVelocity, _voxelWorld);
            _creatureAgents[8].BaseColorRgb = _whiteLizardCamo.CurrentSkinTintRgb;
            _creatureAgents[8].CamouflageStealth01 = _whiteLizardCamo.CamouflageStealthFactor;
            UpdateWhiteLizardConcealment();
        }

        if (_creatureAgents.Length > 9 && _creatureAgents[9].IsAlive && !StepPossessedBody(CyanLizardSlot, ref _cyanLizardBody, microTick) &&
            !BodyChunkResidency.MustWait(_voxelWorld, in _cyanLizardBody) && !StepLizardDenTrip(LizardDenTripCyan, ref _cyanLizardBody, 9, microTick, bodyDryMassKg: 20.0f))
        {
            bool leapRequested = _cyanJetLeapRequested;
            if (leapRequested)
            {
                _cyanJetLeapRequested = false;
                SVector3 targetPos = _heroKinematicBody.Position + new SVector3(0.0f, 1.0f, 0.0f);
                float distToHero = SVector3.Distance(_cyanLizardBody.Position, targetPos);
                if (distToHero > 20.0f || distToHero < 1.0f)
                {
                    targetPos = _cyanLizardBody.Position + new SVector3(6.0f, 2.0f, 4.0f);
                }
                _cyanLizardJet.TryInitiateLeap(_cyanLizardBody.Position, targetPos, microTick);
            }
            else if (_cyanLizardJet.State == JetLeapState.Ready &&
                     microTick % 300 == 0 &&
                     _creatureAgents[1].IsAlive &&
                     (!_agentSomaticReady[CyanLizardSlot] || (_agentSomatics[CyanLizardSlot].IsSleeping == 0 && _agentSomatics[CyanLizardSlot].Stamina01 >= 0.25f)))
            {
                if (_cyanLizardJet.TryInitiateLeap(_cyanLizardBody.Position, _creatureAgents[1].Position, microTick) && _agentSomaticReady[CyanLizardSlot])
                {
                    _agentSomatics[CyanLizardSlot].Stamina01 = MathF.Max(0.0f, _agentSomatics[CyanLizardSlot].Stamina01 - 0.18f);
                }
            }

            _cyanLizardJet.StepJetTick(microTick, ref _cyanLizardBody.Velocity, _cyanLizardBody.IsGrounded, out _);
            if (_cyanLizardJet.State != JetLeapState.Leaping && _cyanLizardBody.IsGrounded)
            {
                _cyanLizardBody.Velocity.X *= 0.7f;
                _cyanLizardBody.Velocity.Z *= 0.7f;
            }
            var cyanHoriz = new System.Numerics.Vector2(_cyanLizardBody.Velocity.X, _cyanLizardBody.Velocity.Z);
            var cyanInput = new KinematicInput(cyanHoriz, jump: false, moveSpeed: cyanHoriz.Length(), gravity: KinematicInput.DefaultGravity);
            StepAiLizardBody(CyanLizardSlot, ref _cyanLizardBody, in cyanInput, bodyDryMassKg: 20.0f);
            _creatureAgents[9].Position = _cyanLizardBody.Position;
            if (_cyanLizardBody.Velocity.X * _cyanLizardBody.Velocity.X + _cyanLizardBody.Velocity.Z * _cyanLizardBody.Velocity.Z > 0.05f)
            {
                _creatureAgents[9].HeadingRadians = MathF.Atan2(_cyanLizardBody.Velocity.X, _cyanLizardBody.Velocity.Z);
            }
            _creatureAgents[9].BioluminescenceSlider = (_cyanLizardJet.State == JetLeapState.Charging || _cyanLizardJet.State == JetLeapState.Leaping) ? 0.95f : 0.40f;
        }

        PublishLizardBodiesForRound5Proof(microTick);

        // Step Structural Timber Framing & Stone Arch Masonry Stress Mechanics
        StructuralTimberFramingEngine.EvaluateJointStress(ref _timberCrossBeam, 2400.0f, hasDiagonalKneeBrace: true);
        StructuralTimberFramingEngine.EvaluateJointStress(ref _kneeBraceJoint, 2400.0f, hasDiagonalKneeBrace: true);
        StructuralTimberFramingEngine.EvaluateJointStress(ref _keystoneArchJoint, 7200.0f, hasDiagonalKneeBrace: false, archRiseMeters: 1.2f);

        // Step Dwarven Runic Mechanical Networks & Perimeter Defense Traps (real entity mass, zero 70kg fallback)
        float actorWeightOnPlate = EvaluateEntityMassOnPoint(_entrancePressurePlate.Position, 1.5f);
        RunicMechanicalNetworkEngine.EvaluatePressurePlate(ref _entrancePressurePlate, actorWeightOnPlate);
        if (_entrancePressurePlate.IsTripped)
        {
            RunicMechanicalNetworkEngine.TriggerSpikeTrap(ref _perimeterSpikeTrap, triggerSignal: true, out _);
        }

        // Step Subterranean Fungal Spore Bioluminescence & Dynamic Cave Lighting Gradients (0-byte GC world-coupled)
        SVector3 heroPos = _heroKinematicBody.Position;
        float cavernHumidity = 0.65f;
        if (_cavernBiomeTensor != null)
        {
            var bioBlend = _cavernBiomeTensor.SampleBiomeBlend(heroPos.X, heroPos.Y, heroPos.Z);
            var w = bioBlend.Weights;
            cavernHumidity = Math.Clamp(w.AbyssalFungi * 0.92f + w.UpperSilt * 0.68f + w.CrystallineGeode * 0.22f + w.HydrothermalMagma * 0.55f, 0.12f, 0.98f);
        }
        _lastSporeHumidity = cavernHumidity;

        if (_voxelWorld != null && (microTick % 15UL == 0UL || _activeSporeEmitterCount == 0))
        {
            int scanned = SporeBioluminescenceEngine.ScanActiveWorldEmitters(_voxelWorld, in heroPos, 14.0f, _sporeEmitters, cavernHumidity, microTick);
            _activeSporeEmitterCount = scanned;
            if (scanned > 0)
            {
                _sporeLightAnchorPos = _sporeEmitters[0].WorldPosition;
            }
        }

        for (int i = 0; i < _activeSporeEmitterCount; i++)
        {
            SporeBioluminescenceEngine.StepEmitterMicroTick(ref _sporeEmitters[i], microTick, cavernHumidity);
        }
        if (_activeSporeEmitterCount > 0)
        {
            var sample = SporeBioluminescenceEngine.SampleCavernLightingGradient(_sporeEmitters.AsSpan(0, _activeSporeEmitterCount), in heroPos);
            _lastSporeIlluminanceLux = sample.TotalIlluminanceLux;
            _pendingSporeLightEnergy = Math.Clamp(sample.TotalIlluminanceLux * 0.45f, 0.0f, 6.0f);
            _pendingSporeLightRange = Math.Clamp(4.5f + sample.TotalIlluminanceLux * 0.65f, 4.5f, 16.0f);
            _pendingSporeLightColor = sample.TotalIlluminanceLux > 0.001f
                ? new Color(sample.CompositeColorRgb.X, sample.CompositeColorRgb.Y, sample.CompositeColorRgb.Z)
                : new Color(0.18f, 0.82f, 0.56f);
        }
        else
        {
            _lastSporeIlluminanceLux = 0.0f;
            _pendingSporeLightEnergy = 0.0f;
        }

        StepForgottenBeastsAndHeroSyndromes(microTick, heroPos);
        StepBrewingAndArtifactWorkshops(microTick);
        StepBridgeAndSiegeEngines(microTick, heroPos);
        StepTradeAndDiplomacyWorker(microTick);
        StepNecromanticThralls(microTick, heroPos);

        // 1c. Step Elder Dwarf Mentorship & Joy Habit Mechanics (Law I, XI)
        _elderTeaching.StepTeachingSession(in _elderGenome, 1.0f / 60.0f, 0.90f);
        if (_elderTeaching.IsActivelyTeaching == 1 && microTick % 30 == 0)
        {
            _colonistNeeds?.GainRecreation(RecreationKind.Social, 0.015f);
        }

        // 1d. Autonomous Colonist Ambient Social Expressions & Peer Dialogue (RimWorld / DF Standard)
        // Rate-limited with strict same-line cooldown and bubble-only output (no repetitive idle greeting TTS spam).
        if (microTick % 360 == 0 && _creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
        {
            var col = _creatureAgents[4];
            if (_colonistMental != null && _colonistMental.IsInMentalBreak)
            {
                TryEnqueueAmbientSpeechBubble(col.EntityId, "💥 \"I can't take this anymore! Leave me alone!\"", "Insult", 3.5f, microTick, speakTts: true);
            }
            else if (_colonistJobDriver.CurrentJob == PawnJobKind.SeekFood)
            {
                TryEnqueueAmbientSpeechBubble(col.EntityId, "🍲 \"Plump helmet stew tastes good after a hard shift.\"", "Friendly", 3.5f, microTick, speakTts: false);
            }
            else if (_colonistJobDriver.CurrentJob == PawnJobKind.SeekRecreation)
            {
                TryEnqueueAmbientSpeechBubble(col.EntityId, "✨ \"Praise be to the deep mountain and our ancestors.\"", "DogmaAligned", 3.5f, microTick, speakTts: false);
            }
            else if (_colonistJobDriver.CurrentJob == PawnJobKind.Idle && (microTick / 360) % 3 == 0)
            {
                if (_colonistNeeds.SpatialComfort.State == SpatialPsychologyState.DeepStoneJoy)
                {
                    TryEnqueueAmbientSpeechBubble(col.EntityId, "⛏️ \"Ah, the vast vaulted stone! The mountain's roots bring peace to my soul.\"", "JoyOfDeepStone", 3.5f, microTick, speakTts: false);
                }
                else if (_colonistNeeds.SpatialComfort.IsConfined)
                {
                    TryEnqueueAmbientSpeechBubble(col.EntityId, "⚠️ \"These walls are pressing in... not enough room to swing a pick!\"", "Confined", 3.5f, microTick, speakTts: false);
                }
                else
                {
                    const string greetingText = "💬 \"The deep caverns are calm today. Time to check the tools.\"";
                    bool offCooldown;
                    lock (_narratorGuard)
                    {
                        offCooldown = _narratorGuard.IsOffCooldown("ReservedGreeting", greetingText, microTick);
                    }
                    if (offCooldown && TryEnqueueAmbientSpeechBubble(col.EntityId, greetingText, "ReservedGreeting", 3.5f, microTick, speakTts: false))
                    {
                        lock (_narratorGuard)
                        {
                            _narratorGuard.RecordSpoken("ReservedGreeting", greetingText, microTick);
                        }
                    }
                }
            }
        }

        // 1e. Elder Mentorship Spoken Directives
        if (_elderTeaching.IsActivelyTeaching == 1 && microTick % 300 == 0 && _creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
        {
            string lesson = (_elderTeaching.TotalLessonsDelivered % 3) switch
            {
                0 => "📜 \"Watch the cleavage plane of the stone, strike along the fault.\"",
                1 => "📜 \"A dwarf who respects the rock never fears a cave-in.\"",
                _ => "📜 \"Measure twice, chisel once; the mountain remembers.\""
            };
            TryEnqueueAmbientSpeechBubble(_creatureAgents[4].EntityId, lesson, "Teaching", 4.0f, microTick, speakTts: false);
        }

        // 1b. If an Architect designation is queued while colonist is merely strolling (Idle or SeekRecreation), preempt immediately
        if (_colonistJobDriver.QueuedDesignationCount > 0 &&
            !_colonistJobDriver.IsArchitectWorkJob &&
            (_colonistJobDriver.CurrentJob == PawnJobKind.Idle || _colonistJobDriver.CurrentJob == PawnJobKind.SeekRecreation))
        {
            _colonistJobDriver.Locomotion.CancelPath();
            _colonistJobDriver.TryStartNextQueuedDesignation(_pathfinder, _voxelWorld, _creatureAgents[4].Position, microTick, out _);
        }

        // 2. Job Evaluation if idle and no active path
        float colonistDaylight01 = CavernAtmosphereBlender.EvaluateDayNight(microTick).Daylight01;
        _colonistJobDriver.Daylight01 = colonistDaylight01;
        if (_colonistJobDriver.CurrentJob == PawnJobKind.Idle && !_colonistJobDriver.Locomotion.HasActivePath)
        {
            var nextJob = _colonistJobDriver.EvaluateHighestPriorityJob(_colonistNeeds, _colonistMental, colonistDaylight01, out _);
            if (IsColonistPraying && !Chimera.Core.Micro.Fantasy.FaithPowerEngine.JobEndsPrayer(nextJob))
            {
                // The prayer goes on: idle and recreation wait. Any other job starts, and StepColonistPrayer ends the prayer.
            }
            else if (PawnJobDriver3D.IsArchitectJobKind(nextJob))
            {
                _colonistJobDriver.TryStartNextQueuedDesignation(_pathfinder, _voxelWorld, _creatureAgents[4].Position, microTick, out _);
            }
            else
            {
                SVector3 targetPos = _diningTablePos;

                switch (nextJob)
                {
                    case PawnJobKind.SeekFood:
                        targetPos = _diningTablePos;
                        break;
                    case PawnJobKind.ForageFood:
                        targetPos = new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y + 1.0f, _shelterCenterPos.Z);
                        break;
                    case PawnJobKind.SeekBed:
                        targetPos = _strawBedPos;
                        break;
                    case PawnJobKind.SeekRecreation:
                        targetPos = _shrinePos;
                        break;
                    case PawnJobKind.ExecuteBreakDirective:
                        targetPos = new SVector3(_diningTablePos.X + 2.0f, _diningTablePos.Y, _diningTablePos.Z + 2.0f);
                        break;
                    default:
                        // When idle, alternate leisurely stroll between resting area and hearth
                        targetPos = (microTick / 600) % 2 == 0 ? _diningTablePos : _strawBedPos;
                        break;
                }

                var resolvedFoot = ZeroAllocPathfinderSteering.ResolveFootBlock(_voxelWorld, targetPos);
                targetPos = new SVector3(resolvedFoot.X + 0.5f, resolvedFoot.Y + 1.0f, resolvedFoot.Z + 0.5f);
                _colonistJobDriver.StartJob(nextJob, targetPos, _pathfinder, _voxelWorld, _creatureAgents[4].Position, microTick);
            }
        }

        // 3. Step active job & locomotion (60Hz)
        var pos = _creatureAgents[4].Position;
        var priorOrder = _colonistJobDriver.ActiveOrder;
        var priorJob = _colonistJobDriver.CurrentJob;

        _colonistJobDriver.StepJobMicroTick(
            microTick,
            _voxelWorld,
            in _colonistHealth,
            _colonistNeeds,
            ref pos,
            ref _colonistVelocity,
            out float legSwing,
            out float armSwing,
            out bool worldModified,
            colonistDaylight01);

        if (worldModified)
        {
            RequestRemesh(RemeshWriter.Colonist);
            if (priorJob is PawnJobKind.MineVoxel or PawnJobKind.FellFlora)
            {
                if (priorJob == PawnJobKind.FellFlora) _treesFelledCount++;
                if (_hydrologyEngine != null)
                {
                    SubterraneanHydrologyCoupler.NotifyVoxelMined(_hydrologyEngine, priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                }
                OnVoxelMinedPressurizedHydrology(priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, _currentSimMicroTick, out _);
                SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, out _);
                int caveInCount = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, caveInScratch);
                for (int i = 0; i < caveInCount; i++)
                {
                    activeCaveIns.Add(caveInScratch[i]);
                }
                _lastMiningFeedback = $"Colonist completed [{priorJob}] at ({priorOrder.TargetX}, {priorOrder.TargetY}, {priorOrder.TargetZ})!";
            }
            else if (priorJob == PawnJobKind.ConstructStructure)
            {
                if (_hydrologyEngine != null)
                {
                    SubterraneanHydrologyCoupler.NotifySolidVoxelPlaced(_hydrologyEngine, priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                }
                OnSolidVoxelPlacedPressurizedHydrology(priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, priorOrder.BuildMaterial);
                _lastMiningFeedback = $"Colonist constructed [{priorOrder.BuildMaterial}] at ({priorOrder.TargetX}, {priorOrder.TargetY}, {priorOrder.TargetZ})!";
            }
            else if (priorJob is PawnJobKind.HarvestCrop or PawnJobKind.HaulToStockpile)
            {
                // Pick-up tick: the colonist now carries the crop or the block to the stockpile (ReportColonistHaulResults shows the delivery).
                _lastMiningFeedback = $"Colonist took the [{priorJob}] load at ({priorOrder.TargetX}, {priorOrder.TargetY}, {priorOrder.TargetZ}) and carries it to the stockpile.";
                GD.Print($"[MainWorld] {_lastMiningFeedback}");
            }
            else if (priorJob is PawnJobKind.ClearSilt or PawnJobKind.SmoothRock)
            {
                _lastMiningFeedback = $"Colonist completed [{priorJob}] at ({priorOrder.TargetX}, {priorOrder.TargetY}, {priorOrder.TargetZ})!";
            }
            _colonyRegistry.RemoveDesignation(priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, out _);
            _designationOverlayDirty = true; // simulation worker: the main thread redraws the overlay mesh
        }

        _queuedColonistOrderCount = _colonistJobDriver.QueuedDesignationCount;
        ReportColonistHaulResults();

        // 60Hz gravitational grounding: colonist falls if the ground beneath is mined away (never floats).
        // A new path only when the colonist stands again at a new height (a step or the end of a fall), measured
        // from the take-off height. A cancel on each airborne tick reset the path at every step down.
        float prevY = pos.Y; bool grounded = AgentGravityGrounding.Step(_voxelWorld, ref pos, ref _creatureAgents[4].VerticalVelocity);
        if (_colonistLandingDetector.StandsAtNewHeight(grounded, prevY, pos.Y)) { _colonistJobDriver.Locomotion.CancelPath(); }
        _creatureAgents[4].Position = pos;
        if (_colonistVelocity.LengthSquared() > 0.001f)
        {
            _creatureAgents[4].HeadingRadians = MathF.Atan2(_colonistVelocity.X, _colonistVelocity.Z);
        }
        _creatureAgents[4].LegSwingAngleRad = legSwing;
        _creatureAgents[4].ArmSwingAngleRad = armSwing;
        StepColonistPrayer(priorJob);
        PublishColonistCarryState();

        // 4. Tactical Combat Reaction & Armor Deflection against Cavern Troglodytes (Phase 9 Shift 11)
        if (_cavernTroglodytes != null && _cavernTroglodytes.Count > 0 && _creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
        {
            for (int t = 0; t < _cavernTroglodytes.Count; t++)
            {
                var trogPos = _cavernTroglodytes[t].Position;
                float distToTrog = SVector3.Distance(_creatureAgents[4].Position, trogPos);
                if (distToTrog <= Chimera.Core.Micro.Combat.ColonistTacticalCombatEngine.MeleeEngagementDistanceMeters)
                {
                    var stance = Chimera.Core.Micro.Combat.ColonistTacticalCombatEngine.EvaluateStance(
                        _creatureAgents[4].Position,
                        trogPos,
                        hasEquippedWeapon: true,
                        hasEquippedShield: true,
                        colonistHealthFraction: _colonistHealth.GetOverallHealthFraction());

                    if (stance is Chimera.Core.Micro.Combat.CombatStance.DefensiveShieldBrace or Chimera.Core.Micro.Combat.CombatStance.MeleeCounterStrike)
                    {
                        var defenseOutcome = Chimera.Core.Micro.Combat.ColonistTacticalCombatEngine.ResolveTroglodyteClawStrike(
                            isWearingArmor: true,
                            isBracingWithShield: stance == Chimera.Core.Micro.Combat.CombatStance.DefensiveShieldBrace,
                            strikingAngleRelativeYaw: 0.1f);

                        var counterStrike = Chimera.Core.Micro.Combat.ColonistTacticalCombatEngine.ResolveColonistMeleeStrike(
                            weaponMassKg: 2.4f,
                            weaponVelocityMps: 10.5f,
                            weaponSharpness: 0.95f,
                            contactAreaMm2: 18.0f);

                        _creatureAgents[4].ArmSwingAngleRad = -1.25f; // Counter-strike arm swing

                        if (!defenseOutcome.IsDeflected)
                        {
                            var clawStriker = new StrikerGeometry(massKg: 6.0f, velocityMs: 8.0f, contactAreaMm2: 35.0f, sharpnessRatio: 0.75f, Chimera.Core.Macro.Materials.MaterialId.Bone);
                            var colReport = AnatomicalCombatResolver.ResolveStrike(in clawStriker, microTick ^ (ulong)t, in _combatSettings, _colonistCombatAnatomy, ref _colonistHealth);
                            if (colReport.Severed)
                            {
                                var colPos = _creatureAgents[4].Position;
                                EmitColonistSeveredLimb(201UL, in colReport, in colPos, in trogPos, clawStriker.VelocityMs, new System.Numerics.Vector4(_creatureAgents[4].BaseColorRgb, 1.0f));
                            }
                            if (colReport.DamageApplied >= 15.0f || colReport.Severed)
                            {
                                TraumaAndCatharsisSystem.RecordTrauma(_colonistTraumas, ChronicTraumaKind.SevereMutilation, in _colonistProfile, (long)microTick);
                            }
                        }

                        if (microTick % 120 == 0) // Periodic combat feedback
                        {
                            _lastMiningFeedback = defenseOutcome.IsDeflected
                                ? $"[COMBAT] Colonist Kael: Bronze Armor/Shield DEFLECTED Troglodyte Claw! Counter-Strike dealt {counterStrike.HealthDamageDealt:F0} DMG."
                                : $"[COMBAT] Troglodyte Claw wounded Colonist: -{defenseOutcome.HealthDamageDealt:F0} HP!";
                            _commandChat?.AddLogMessage($"[color=#ff8a80]⚔️ Melee Clash:[/color] {_lastMiningFeedback}");
                        }
                    }
                    break;
                }
            }
        }
    }

    private void StepTroglodyteMicroTick(ulong microTick)
    {
        if (_voxelWorld == null) return;

        // HypergraphGenetics: Periodic genetic drift step across troglodyte population (every 10s of sim)
        if (microTick % 600 == 0 && _cavernGeneticsSim.CurrentPopulationCount > 0)
        {
            _cavernGeneticsSim.StepGeneration();
        }
        for (int i = 0; i < _cavernTroglodytes.Count && (5 + i) < _creatureAgents.Length; i++)
        {
            var trog = _cavernTroglodytes[i];

            // Evaluate dynamic local water level near troglodyte
            float localFloodWaterY = 0.0f;
            int tx = (int)MathF.Floor(trog.Position.X);
            int ty = (int)MathF.Floor(trog.Position.Y);
            int tz = (int)MathF.Floor(trog.Position.Z);

            if (_voxelWorld != null)
            {
                var atPos = _voxelWorld.GetVoxel(tx, ty, tz);
                var abovePos = _voxelWorld.GetVoxel(tx, ty + 1, tz);
                var belowPos = _voxelWorld.GetVoxel(tx, ty - 1, tz);
                if (atPos.IsFluid)
                {
                    localFloodWaterY = ty + (atPos.FluidVolume / 255.0f);
                    if (abovePos.IsFluid) localFloodWaterY += 1.0f;
                }
                else if (belowPos.IsFluid)
                {
                    localFloodWaterY = (ty - 1) + (belowPos.FluidVolume / 255.0f);
                }
            }

            bool trogResting = _agentSomaticReady[5 + i] &&
                               i < _troglodyteSomatics.Length &&
                               (_troglodyteSomatics[i].IsSleeping != 0 || _troglodyteSomatics[i].Stamina01 < 0.06f) &&
                               trog.HazardUrgency < 0.45f;
            if (trogResting)
            {
                trog.Velocity = new SVector3(trog.Velocity.X * 0.2f, trog.Velocity.Y, trog.Velocity.Z * 0.2f);
                trog.Behavior = TroglodyteBehavior.NestingInCanopy;
            }
            else
            {
                TroglodyteKinematics.StepTick(ref trog, _voxelWorld!, localFloodWaterY, microTick);
            }
            _cavernTroglodytes[i] = trog;

            _creatureAgents[5 + i].Position = trog.Position;
            _creatureAgents[5 + i].HeadingRadians = trog.Yaw;
            _creatureAgents[5 + i].Fear = trog.HazardUrgency;

            // Authentic behavioral limb kinematics
            float armSwing = 0.0f;
            float legSwing = 0.0f;
            switch (trog.Behavior)
            {
                case TroglodyteBehavior.ClimbingStem:
                    armSwing = -1.30f; // Gripping upwards
                    legSwing = MathF.Sin((float)microTick * 0.20f) * 0.35f;
                    break;
                case TroglodyteBehavior.DescendingStem:
                    armSwing = -0.70f;
                    legSwing = MathF.Sin((float)microTick * 0.16f) * 0.30f;
                    break;
                case TroglodyteBehavior.SwimmingChannel:
                    armSwing = MathF.Sin((float)microTick * 0.25f) * 0.55f;
                    legSwing = MathF.Cos((float)microTick * 0.25f) * 0.45f;
                    break;
                case TroglodyteBehavior.NestingInCanopy:
                    armSwing = 0.05f * MathF.Sin((float)microTick * 0.04f);
                    legSwing = 0.0f;
                    break;
                default:
                    if (trog.Velocity.LengthSquared() > 0.001f)
                    {
                        float speed = new Vector2(trog.Velocity.X, trog.Velocity.Z).Length();
                        float stride = MathF.Sin((float)microTick * 0.18f * MathF.Max(0.5f, speed / TroglodyteState.WalkSpeed)) * 0.45f;
                        armSwing = -stride;
                        legSwing = stride;
                    }
                    break;
            }

            _creatureAgents[5 + i].LegSwingAngleRad = legSwing;
            _creatureAgents[5 + i].ArmSwingAngleRad = armSwing;
        }
    }

    private void TriggerColonistDialogue(ulong pawnId)
    {
        ulong currentTick = _snapshotBuffer.Current?.MicroTickIndex ?? 0;
        var ctx = new DialogueEvaluationContext(
            heroId: 1,
            npcId: pawnId,
            topic: _currentDialogueTopic,
            heroCharisma: 0.75f,
            npcOpinionOfHero: _colonistOpinionOfHero,
            ideologicalCompatibility: 0.40f,
            romanceAttraction: 0.10f,
            currentTick: (long)currentTick);

        var result = TryGetLatestPublishedPeerNote((int)(pawnId % 256UL), out var recentPeerNote)
            ? AdventureSocialDialogueEngine.EvaluateDialogue(in ctx, in _colonistProfile, in recentPeerNote)
            : AdventureSocialDialogueEngine.EvaluateDialogue(in ctx, in _colonistProfile);

        _pendingChronicleCommands.Enqueue(new ChronicleSimCommand(
            ChronicleSimCommandKind.RecordHeroDialogue,
            PeerIndex: (int)(pawnId % 256UL),
            TrustDelta: Math.Clamp(result.OpinionDeltaToHero * 0.01f, -0.25f, 0.25f)));

        ref var colRel = ref _colonistSocialMatrix.GetOrCreateRecord(1);
        colRel.BaseOpinion = Math.Clamp(colRel.BaseOpinion + result.OpinionDeltaToHero, -100.0f, 100.0f);
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)currentTick, _colonistMemoryPool, in _colonistProfile);
        _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;

        string speech = result.DirectiveToken switch
        {
            DialogueDirectiveToken.WarmAgreement => "Greetings, friend! A fine day to build and thrive in the caverns.",
            DialogueDirectiveToken.ReservedGreeting => "Hail, stranger. Mind your step around the deep mine shafts.",
            DialogueDirectiveToken.InformationGranted => "Rumor has it there are rich veins of adamantine far below Y = -50.",
            DialogueDirectiveToken.AidGranted => "I will gladly lend a hand to our fellowship.",
            DialogueDirectiveToken.AidRefused => "I am busy with my duties right now, leave me be.",
            DialogueDirectiveToken.TradeOpened => "Take a look at what goods I have gathered from the mountain.",
            DialogueDirectiveToken.DogmaAligned => "Our fellowship walks the true dwarven path. Honor to the stone!",
            DialogueDirectiveToken.HeresyCondemned => "Your words border on heresy against our deep traditions!",
            DialogueDirectiveToken.FlirtAccepted => "Why thank you! It's rare to find someone with such discerning taste.",
            DialogueDirectiveToken.FlirtRebuffed => "Keep your flattering remarks to yourself.",
            DialogueDirectiveToken.BrawlInitiated => "You dare insult a dwarf of the mountain?! Have at you!",
            DialogueDirectiveToken.InsultRetaliated => "Speak to me like that again and you'll taste dwarven steel!",
            _ => "The stone endures."
        };

        _lastNarratorNarration = $"[Colonist #{pawnId} - {result.ResponseTone}] \"{speech}\" (Opinion: {_colonistOpinionOfHero:+0.0;-0.0})";
        _lastMiningFeedback = $"Dialogue ({_currentDialogueTopic}) -> {result.ResponseTone}: \"{speech}\"";
        _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(pawnId, $"💬 [{result.ResponseTone}] \"{speech}\"", result.ResponseTone.ToString(), 4.5f));
        GD.Print($"[Chimera.Social] Hero spoke to Colonist #{pawnId} ({_currentDialogueTopic}) -> {result.ResponseTone}: \"{speech}\" [Opinion: {_colonistOpinionOfHero:+0.0;-0.0}]");

        if (result.IsViolentEscalation)
        {
            _pendingDialogueBrawlStrikes.Enqueue((pawnId, BrawlStrikeType.JabPunch, _config.Seed ^ currentTick));
            _lastMiningFeedback = $"[BRAWL] Colonist #{pawnId} strikes you in retaliation!";
            _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(pawnId, $"⚔️ [BRAWL] \"{speech}\"", "BrawlInitiated", 3.5f));
        }
    }

    /// <summary>The item kind of the active hotbar slot, or None when the slot has no item kind (for example the silt block).</summary>
    private SimItemArchetypeId GetActiveHeldSimItemArchetype()
    {
        if (_tactileHotbarHud == null) return SimItemArchetypeId.None;
        return MicroVoxelItemCatalog.ResolveHotbarArchetype(_tactileHotbarHud.ActiveItem.Key);
    }

    private void TriggerTroglodyteBarter(ulong trogEntityId)
    {
        var offered = GetActiveHeldSimItemArchetype();
        if (offered == SimItemArchetypeId.None)
        {
            _lastMiningFeedback = "[BARTER] You hold nothing that the tribe can take. Hold an item to offer it.";
            return;
        }
        var requested = SimItemArchetypeId.BioluminescentSporePod;

        var result = SubterraneanBarterEngine.EvaluateBarter(
            ref _troglodyteTribeState,
            offeredItem: offered,
            offeredQuantity: 1,
            requestedItem: requested,
            requestedQuantity: 1);

        string tone = result.IsAccepted ? "Friendly" : (result.DirectiveToken == DialogueDirectiveToken.InsultRetaliated ? "Insult" : "ReservedGreeting");
        _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(trogEntityId, $"💬 [{_troglodyteTribeState.Disposition}] \"{result.TribalUtterance}\"", tone, 4.5f));

        _lastMiningFeedback = result.IsAccepted
            ? $"[BARTER ACCEPTED] Offered {offered} for {requested}! Tribe Reputation: {_troglodyteTribeState.Reputation:+0.0} ({_troglodyteTribeState.Disposition})"
            : $"[BARTER REJECTED] {result.TribalUtterance} (Tribe wanted {_troglodyteTribeState.Disposition} ratio; counter: {result.CounterOfferItem})";

        GD.Print($"[Chimera.Barter] Hero offered {offered} to Troglodyte #{trogEntityId} -> Accepted={result.IsAccepted} ({result.TribalUtterance}) [Reputation: {_troglodyteTribeState.Reputation:+0.0}]");
    }
}
