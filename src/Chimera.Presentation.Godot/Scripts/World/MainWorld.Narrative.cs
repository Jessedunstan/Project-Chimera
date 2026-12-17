using Godot;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Storyteller;
using Chimera.Core.Director;
using Chimera.Voice;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Narrative director, speech audio and the storyteller.
/// </summary>
public partial class MainWorld
{
    private void ApplyNarrativeDirective(in NarrativeDirectiveRecord directive)
    {
        switch (directive.Kind)
        {
            case DirectiveKind.IncidentTrigger:
            {
                if (!string.IsNullOrEmpty(directive.ParameterKey))
                {
                    GD.Print($"[Chimera.Director] Executing incident directive: '{directive.ParameterKey}' (Value={directive.ParameterValue})");
                    // This method runs on the simulation worker: the banner goes through the main-thread path.
                    TriggerAlertBanner($"📜 STORYTELLER INCIDENT: {directive.ParameterKey.ToUpperInvariant()}!", StorytellerBannerSeconds, new Color(0.95f, 0.8f, 0.2f));
                    if (directive.ParameterKey == "MerchantCaravan")
                    {
                        // A real merchant of the economy sets out for the depot; with no free merchant the log says why.
                        string caravan = SummonDepotCaravan(seaGoodsOnly: false);
                        if (caravan.StartsWith("Merchant #", System.StringComparison.Ordinal)) _commandChat?.AddLogMessage($"[color=#ffd54f]🐫 Caravan:[/color] {caravan}");
                        else GD.Print($"[Chimera.Economy] Storyteller caravan: {caravan}");
                    }
                }
                break;
            }

            case DirectiveKind.MentalBreakTrigger:
            {
                if (directive.TargetEntityId == 201 && _colonistMental != null && !_colonistMental.IsInMentalBreak)
                {
                    GD.Print($"[Chimera.Director] Executing mental break directive on colonist pawn 201: {directive.ParameterKey}");
                    _colonistMental.TriggerMentalBreak(StagedBreakTier.Major, (long)directive.TargetMicroTick, in _colonistProfile);
                }
                break;
            }

            case DirectiveKind.EcologyHazardTrigger:
            {
                GD.Print($"[Chimera.Director] Executing ecology hazard directive: {directive.ParameterKey}");
                break;
            }

            case DirectiveKind.WeatherShift:
            {
                GD.Print($"[Chimera.Director] Executing weather shift directive: {directive.ParameterKey} (Target={directive.ParameterValue})");
                break;
            }

            default:
                break;
        }

        if (!string.IsNullOrWhiteSpace(directive.Performance.DialogueText))
        {
            _lastNarratorNarration = $"[{directive.Performance.SpeakerRoleOrId}] \"{directive.Performance.DialogueText}\"";
            _lastNarratorEmotion = directive.Performance.EmotionTag;
        }
    }

    private void TriggerNarrativeDirectorEvaluation(ulong microTick, ulong simTick)
    {
        if (_directorOrchestrator == null) return;

        var focalPawns = new List<FocalPawnDigest>
        {
            new FocalPawnDigest(
                pawnId: 201,
                name: "Kael",
                moodSlider: _creatureAgents.Length > 4 ? _creatureAgents[4].Mood : 0.75f,
                movingCapacity: 1.0f,
                healthPercentage: _heroHealth.GetOverallHealthFraction(),
                mentalBreakImminent: _colonistMental != null && _colonistMental.IsInMentalBreak,
                dominantThought: _colonistJobDriver?.CurrentJob.ToString() ?? "Wandering"
            )
        };

        var recentEvents = new List<string>
        {
            $"Hazard cycle phase: {_hazardCycle?.CurrentPhase}",
            $"Colonist job: {_colonistJobDriver?.CurrentJob}",
            $"Mining feedback: {_lastMiningFeedback}"
        };

        var snapshot = new SimTelemetrySnapshot(
            microTickIndex: microTick,
            aggregateTensionSlider: Math.Clamp(MathF.Max(_storyteller.CurrentTension, _hazardCycle?.CurrentPhase == RainHazardPhase.LethalDownpour ? 0.95f : 0.0f), 0.0f, 1.0f),
            currentArcName: _lastStorytellerIncident.Triggered ? _lastStorytellerIncident.IncidentId.ToString() : (_hazardCycle?.CurrentPhase.ToString() ?? "Calm"),
            threatPointsBudget: _lastStorytellerThreatPoints,
            ambientTemperatureK: 293.15f,
            weatherIntensity: _hazardCycle != null ? (_hazardCycle.KineticCrushForceNewtons / 15000.0f) : 0.0f,
            focalPawns: focalPawns,
            recentLedgerEvents: recentEvents
        );

        _ = Task.Run(async () =>
        {
            try
            {
                await _directorOrchestrator.ProcessTelemetryAsync(snapshot);
            }
            catch (Exception ex)
            {
                GD.Print($"[Chimera.Director] Telemetry processing notice: {ex.Message}");
            }
        });
    }

    private const ulong TtsBubbleGlobalCooldownMs = 3500UL;
    private const ulong TtsBubbleSamePhraseCooldownMs = 120000UL;
    private ulong _lastTtsBubbleSpokenMs;
    private readonly System.Collections.Generic.Dictionary<string, ulong> _ttsBubbleSpokenAtMs = new(StringComparer.OrdinalIgnoreCase);

    private static string CleanSpeechForTts(string raw) => SpeechNarrationFormatter.CleanSpeechForSynthesis(raw);

    private void PlaySpeechAudioForBubble(string text, string tone, bool bypassRateLimit = false)
    {
        if (!_ttsAudioEnabled) return;
        try
        {
            string clean = CleanSpeechForTts(text);
            if (string.IsNullOrWhiteSpace(clean)) return;

            if (!bypassRateLimit)
            {
                ulong nowMs = Time.GetTicksMsec();
                if (_lastTtsBubbleSpokenMs != 0 && (nowMs - _lastTtsBubbleSpokenMs) < TtsBubbleGlobalCooldownMs)
                {
                    return;
                }
                if (_ttsBubbleSpokenAtMs.TryGetValue(clean, out ulong lastSameMs) && (nowMs - lastSameMs) < TtsBubbleSamePhraseCooldownMs)
                {
                    return;
                }
                _lastTtsBubbleSpokenMs = nowMs;
                _ttsBubbleSpokenAtMs[clean] = nowMs;
            }

            float pitch = tone switch
            {
                "Teaching" => 0.92f,
                "Insult" or "BrawlInitiated" => 0.82f,
                "Flirtatious" => 1.15f,
                "DogmaAligned" => 0.96f,
                _ => 1.0f
            };

            var voices = DisplayServer.TtsGetVoices();
            if (voices.Count > 0)
            {
                string voiceId = (string)voices[0]["id"];
                DisplayServer.TtsSpeak(clean, voiceId, volume: 55, pitch: pitch, rate: 1.05f);
            }
        }
        catch
        {
            // Graceful fallback if SAPI is uninitialized
        }
    }

    private CharacterSensoryPerception GetCurrentCharacterSensory()
    {
        try
        {
            Vector3 heroPos = _cameraController != null ? _cameraController.HeroPosition : Vector3.Zero;
            bool isSubmerged = _heroSubmersion.IsSubmerged;
            float waterHead = _heroSubmersion.IsSubmerged ? 1.5f : (_heroSubmersion.IsInFluid ? 0.5f : 0.0f);
            bool isUnderground = heroPos.Y < 64.0f;
            float depth = MathF.Max(0.0f, 68.0f - heroPos.Y);
            bool skyVisible = !isUnderground;
            bool rainHitting = _hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour && skyVisible;

            string targetedBlock = _targetedBlockTelemetry ?? "None";
            string visibleCreature = string.Empty;
            float minThreatDist = float.MaxValue;
            bool inCombat = false;

            if (_cavernTroglodytes != null)
            {
                lock (_troglodyteSyncLock)
                {
                    for (int i = 0; i < _cavernTroglodytes.Count; i++)
                    {
                        var trog = _cavernTroglodytes[i];
                        float d = heroPos.DistanceTo(new Vector3(trog.Position.X, trog.Position.Y, trog.Position.Z));
                        if (d < minThreatDist)
                        {
                            minThreatDist = d;
                            visibleCreature = "Cavern Troglodyte";
                            if (d < 4.0f) inCombat = true;
                        }
                    }
                }
            }

            return new CharacterSensoryPerception(
                healthFraction: 1.0f,
                staminaFraction: 0.9f,
                temperatureKelvin: 289.15f,
                isShivering: false,
                isOverheating: false,
                isSubmerged: isSubmerged,
                waterHeadMeters: waterHead,
                isBleeding: false,
                sufferedRecentImpact: false,
                isUnderground: isUnderground,
                cavernDepthMeters: depth,
                skyVisible: skyVisible,
                rainHittingAvatar: rainHitting,
                targetedBlockMaterial: targetedBlock,
                visibleCreatureSpecies: visibleCreature,
                nearestThreatDistanceMeters: minThreatDist < 100.0f ? minThreatDist : 999.0f,
                inCombatEngagement: inCombat
            );
        }
        catch
        {
            return CharacterSensoryPerception.DefaultHealthy;
        }
    }

    private void OnDirectorPerformanceScript(PerformanceScriptRecord script)
    {
        ulong currentTick = _snapshotBuffer?.Current?.MicroTickIndex ?? 0;
        string themeKey = script.EmotionTag ?? "General";

        // User Mandate: Narrator needs a cooldown of at least 10 minutes (36,000 micro-ticks)
        // and must only be in direct reference to what your character sees or feels.
        string groundedObservation;
        bool isGrounded;
        lock (_narratorGuard)
        {
            if (!_narratorGuard.IsOffCooldown(themeKey, script.DialogueText, currentTick))
            {
                GD.Print($"[Chimera.Narrator] Suppressed narration on 10-minute cooldown: \"{script.DialogueText}\"");
                return;
            }

            var sensory = GetCurrentCharacterSensory();
            isGrounded = _narratorGuard.ValidateSensoryGrounding(themeKey, in sensory, out groundedObservation);
            if (isGrounded || !string.IsNullOrWhiteSpace(groundedObservation))
            {
                _narratorGuard.RecordSpoken(themeKey, script.DialogueText, currentTick);
            }
        }

        if (!isGrounded)
        {
            if (!string.IsNullOrWhiteSpace(groundedObservation))
            {
                script = new PerformanceScriptRecord(
                    script.SpeakerRoleOrId,
                    script.VoiceProfile,
                    groundedObservation,
                    script.EmotionTag,
                    script.SpeechRate,
                    script.PitchScale,
                    script.IsSpatial3D);
            }
            else
            {
                GD.Print($"[Chimera.Narrator] Suppressed ungrounded narration not seen or felt by avatar: \"{script.DialogueText}\"");
                return;
            }
        }

        _lastNarratorNarration = $"[{script.SpeakerRoleOrId}] \"{script.DialogueText}\"";
        _lastNarratorEmotion = script.EmotionTag;
        GD.Print($"[Chimera.Narrator] Spoken ({script.EmotionTag}): \"{script.DialogueText}\"");
        PlaySpeechAudioForBubble(script.DialogueText, script.EmotionTag, bypassRateLimit: true);
    }

    private static float DeterministicUnitFloat(ulong seed, ulong salt)
    {
        ulong z = seed ^ (salt * 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z & 0xFFFFFFUL) / (float)0x1000000UL;
    }

    private void StepStorytellerAt1Hz(ulong microTick)
    {
        float wealth = MathF.Max(0.0f, _tradeDepotState.TotalDepotValue);
        if (_heroBackpack != null)
        {
            for (int i = 0; i < _heroBackpack.Capacity; i++)
            {
                if (!_heroBackpack.IsSlotOccupied(i)) continue;
                ref readonly var item = ref _heroBackpack.GetSlot(i);
                DwarvenTradeDepotStation.ResolveCommodityFromArchetype(item.Archetype, out float val, out _, out _);
                wealth += val;
            }
        }
        for (int i = 0; i < _craftedArtifactCount; i++)
        {
            wealth += MathF.Max(150.0f, _craftedArtifacts[i].TotalValue);
        }
        _lastColonyWealth = wealth;

        string pCmd = Interlocked.Exchange(ref _storytellerCmdQueue, string.Empty);
        if (!string.IsNullOrEmpty(pCmd))
        {
            switch (pCmd)
            {
                case "cassandra": _storyteller.Personality = StorytellerPersonality.CassandraClassic; break;
                case "phoebe": _storyteller.Personality = StorytellerPersonality.PhoebeChillax; break;
                case "randy": _storyteller.Personality = StorytellerPersonality.RandyRandom; break;
                case "raid": ExecuteStorytellerIncident(new IncidentEvaluationResult { IncidentId = IncidentDefId.HostileRaid, Category = Chimera.Core.Micro.Storyteller.IncidentCategory.MajorThreat, ThreatPoints = _lastStorytellerThreatPoints, Triggered = true }, microTick); return;
                case "manhunter": ExecuteStorytellerIncident(new IncidentEvaluationResult { IncidentId = IncidentDefId.ManhunterPack, Category = Chimera.Core.Micro.Storyteller.IncidentCategory.MajorThreat, ThreatPoints = _lastStorytellerThreatPoints, Triggered = true }, microTick); return;
                case "madanimal": ExecuteStorytellerIncident(new IncidentEvaluationResult { IncidentId = IncidentDefId.MadAnimal, Category = Chimera.Core.Micro.Storyteller.IncidentCategory.MinorThreat, ThreatPoints = _lastStorytellerThreatPoints * 0.4f, Triggered = true }, microTick); return;
                case "infestation": ExecuteStorytellerIncident(new IncidentEvaluationResult { IncidentId = IncidentDefId.Infestation, Category = Chimera.Core.Micro.Storyteller.IncidentCategory.MajorThreat, ThreatPoints = _lastStorytellerThreatPoints, Triggered = true }, microTick); return;
                case "cargo": ExecuteStorytellerIncident(new IncidentEvaluationResult { IncidentId = IncidentDefId.CargoPods, Category = Chimera.Core.Micro.Storyteller.IncidentCategory.MiscPositive, ThreatPoints = _lastStorytellerThreatPoints, Triggered = true }, microTick); return;
            }
        }

        float roll = DeterministicUnitFloat(_config.Seed ^ microTick, 933);
        _lastStorytellerThreatPoints = _storyteller.ComputeThreatPoints(1, _lastColonyWealth, _colonistCurrentMood);
        var incident = _storyteller.StepStoryteller(microTick, colonistCount: 1, _lastColonyWealth, _colonistCurrentMood, elapsedTicks: 60, pseudoRandomRoll01: roll);
        if (incident.Triggered)
        {
            ExecuteStorytellerIncident(in incident, microTick);
        }
    }

    private void ExecuteStorytellerIncident(in IncidentEvaluationResult incident, ulong microTick)
    {
        _lastStorytellerIncident = incident;
        switch (incident.IncidentId)
        {
            case IncidentDefId.HostileRaid:
                ReanimateNecromanticThrallNearHero();
                _lastMiningFeedback = $"[STORYTELLER] Hostile Raid ({incident.ThreatPoints:F0} pts) — Necromantic raiders converging!";
                break;
            case IncidentDefId.ManhunterPack:
                if (_creatureAgents.Length > 0) _creatureAgents[0].Aggression = 1.0f;
                if (_creatureAgents.Length > 8) _creatureAgents[8].Aggression = 1.0f;
                if (_creatureAgents.Length > 9) _creatureAgents[9].Aggression = 1.0f;
                _cyanJetLeapRequested = true;
                _lastMiningFeedback = $"[STORYTELLER] Manhunter Pack ({incident.ThreatPoints:F0} pts) — Cavern lizards enraged!";
                break;
            case IncidentDefId.MadAnimal:
                if (_creatureAgents.Length > 0) _creatureAgents[0].Aggression = 1.0f;
                if (_creatureAgents.Length > 1) _creatureAgents[1].Aggression = 1.0f;
                _lastMiningFeedback = $"[STORYTELLER] Mad Animal ({incident.ThreatPoints:F0} pts) — Apex lizard frenzied!";
                break;
            case IncidentDefId.Infestation:
                if (_creatureAgents.Length > 5)
                {
                    _creatureAgents[5].IsAlive = true;
                    _creatureAgents[5].Aggression = 1.0f;
                    int ix = (int)MathF.Floor(_heroKinematicBody.Position.X + 8.0f);
                    int iz = (int)MathF.Floor(_heroKinematicBody.Position.Z + 6.0f);
                    float iy = (_stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ix, iz) : _heroKinematicBody.Position.Y) + 1.0f;
                    _creatureAgents[5].Position = new SVector3(ix + 0.5f, MathF.Min(iy, _heroKinematicBody.Position.Y + 2.0f), iz + 0.5f);
                }
                _lastMiningFeedback = $"[STORYTELLER] Subterranean Infestation ({incident.ThreatPoints:F0} pts) — Troglodyte swarm emerging!";
                break;
            case IncidentDefId.CargoPods:
                if (_heroBackpack != null)
                {
                    var gift = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.PlumpHelmetMushroom, quality: SimItemQuality.Fine);
                    _heroBackpack.TryInsertItem(ref gift, out _);
                }
                _lastMiningFeedback = $"[STORYTELLER] Cargo Pods ({incident.ThreatPoints:F0} pts) — Supply drop recovered (+2 Plump Helmet)!";
                break;
        }
    }

    private void HandleStorytellerCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "personality" && parts.Length >= 3)
        {
            _storytellerCmdQueue = parts[2].ToLowerInvariant();
            _commandChat?.AddLogMessage($"[color=#ffca28]📜 /storyteller:[/color] Switching storyteller personality to '{parts[2]}'.");
            return;
        }
        if (sub == "trigger" && parts.Length >= 3)
        {
            _storytellerCmdQueue = parts[2].ToLowerInvariant();
            _commandChat?.AddLogMessage($"[color=#ffca28]📜 /storyteller:[/color] Queued incident '{parts[2]}' ({_lastStorytellerThreatPoints:F0} Threat Pts).");
            return;
        }
        _commandChat?.AddLogMessage(
            $"[color=#ffca28]📜 Storyteller ({_storyteller.Personality}):[/color] Tension={_storyteller.CurrentTension * 100f:F0}% | ThreatPts={_lastStorytellerThreatPoints:F0} | Wealth={_lastColonyWealth:F0} | Mood={_colonistCurrentMood * 100f:F0}% | Opinion={_colonistOpinionOfHero:+0.0;-0.0} | Usage: /storyteller <status|personality cassandra|phoebe|randy|trigger raid|manhunter|madanimal|infestation|cargo>");
    }
}
