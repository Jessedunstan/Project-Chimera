---
title: "Narrative Director & Local Voice Pipeline"
category: "narrative"
status: "stable"
last_updated: "2026-11-02"
owner_role: "narrator-voice-director"
source_files:
  - "src/Chimera.Core/Director/INarrativeDirective.cs"
  - "src/Chimera.Core/Director/SimTelemetrySnapshot.cs"
  - "src/Chimera.Core/Director/NarrativeEventSink.cs"
  - "src/Chimera.Core/Director/TensionCurveModel.cs"
  - "src/Chimera.Core/Director/ProceduralIncidentGenerator.cs"
  - "src/Chimera.Voice/VoiceCommandContracts.cs"
  - "src/Chimera.Voice/VoiceCommandParser.cs"
  - "src/Chimera.Narrative/OllamaClient.cs"
  - "src/Chimera.Narrative/DirectorOrchestrator.cs"
  - "src/Chimera.Narrative/DirectorJsonContracts.cs"
  - "src/Chimera.Narrative/PromptTemplates.cs"
  - "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
  - "wiki/architecture/model_view_isolation.md"
---

# Narrative Director & Local Voice Pipeline

[Wiki Home](../README.md) > Architecture > Narrative Director & Voice Pipeline

---

## 1. Executive Summary: The Decoupled Triad

Project Chimera resolves the storytelling architecture through the **Decoupled Triad (Model-Director-View)**:

1. **Chimera.Core (Simulation Ground Truth Authority):**
   - 100% deterministic C# library stepping at discrete 60Hz micro-ticks.
   - Zero references to Godot scene nodes, neural runtimes, or audio libraries.
   - Publishes thread-safe immutable telemetry digests (`SimTelemetrySnapshot`) and drains queued directives via zero-allocation buffers (`NarrativeEventSink`).
2. **Chimera.Narrative (Asynchronous Intelligent Co-Processor):**
   - Completely asynchronous out-of-band worker service.
   - Communicates with local neural runtimes (`Ollama` at `http://localhost:11434/api/generate`) using structured Markdown prompt templates and strict JSON schemas.
   - Built-in circuit breaker: upon disconnection or timeout, seamlessly falls back to `ProceduralIncidentGenerator` with zero latency.
3. **Chimera.Presentation.Godot (Client View & Audio Sink):**
   - Subscribes to performance script events (`OnPerformanceScriptProduced`).
   - Displays dynamic typewriter subtitles and storyteller chronicle updates in the tactical HUD.
   - Drives spatial 3D audio and 2D master narrator buses.

```mermaid
flowchart TD
    subgraph Core [Chimera.Core - 60Hz Deterministic Sim]
        SimState["Simulation State (Pawns, Geology, Ecology)"]
        Tension["TensionCurveModel (Cassandra, Randy, Phoebe)"]
        EventSink["NarrativeEventSink (Thread-Safe Directive Ring)"]
    end

    subgraph Narrative [Chimera.Narrative - Asynchronous Co-Processor]
        Orchestrator["DirectorOrchestrator (Circuit Breaker & Router)"]
        Ollama["OllamaClient (http://localhost:11434)"]
        Parser["DirectorContractParser (JSON Schema Validator)"]
        Fallback["ProceduralIncidentGenerator (Deterministic Offline)"]
    end

    subgraph Presentation [Chimera.Presentation.Godot - Media & UI]
        MainWorld["MainWorld.cs (Simulation Worker Loop)"]
        HUD["Tactical HUD & Alert Banner"]
        Audio["AmbientMusicManager & Spatial Voice"]
    end

    SimState -->|SimTelemetrySnapshot| Orchestrator
    Tension -->|Pacing Phase & Threat Budget| Orchestrator
    Orchestrator -->|Background Prompt| Ollama
    Ollama -->|Completion| Parser
    Orchestrator -->|Fallback on Error| Fallback
    Parser -->|NarrativeDirectiveRecord| EventSink
    Fallback -->|NarrativeDirectiveRecord| EventSink
    EventSink -->|DrainDirectivesForTick (0-alloc)| MainWorld
    Orchestrator -->|OnPerformanceScriptProduced| HUD
    Orchestrator -->|Spoken Voice Audio| Audio
```

---

## 2. Storyteller Pacing & Tension Math (`TensionCurveModel.cs`)

Dramatic pacing follows continuous mathematical curves inspired by RimWorld and Dwarf Fortress:

### Pacing Archetypes
- **Cassandra Classic:** Predictable wave tension cycle ($T_{\text{cycle}} = 10\text{ in-game days} = 864,000\text{ ticks}$).
  - *Calm Building ($0.0 \le t < 0.45$):* Normalized tension rises linearly from $0.20$ to $0.60$.
  - *Tension Peak ($0.45 \le t < 0.70$):* Climbs from $0.60$ to $0.85$.
  - *Climax Incident ($0.70 \le t < 0.85$):* Crests between $0.85$ and $0.95$; triggers major incident if $>8$ hours since last incident.
  - *Post-Incident Grace ($0.85 \le t < 1.00$):* Cools rapidly back to $0.20$.
- **Randy Random:** Stochastic wandering tension seeded by tick chunk hash (`HashTick(tick / 36000, seed)`). Unpredictable spikes and valleys.
- **Phoebe Chillax:** Extended 16-day cycle ($1,382,400\text{ ticks}$) with $65\%$ calm duration.

### Threat Point Scaling
Threat points dynamically scale based on colony wealth and pawn count:
$$\text{WealthFactor} = 1.0 + 0.75 \log_{10}\left(1.0 + \frac{\text{ColonyWealth}}{1000}\right)$$
$$\text{ThreatPoints} = 80 \times \text{WealthFactor} \times \left(1.0 + 0.25 (N_{\text{pawns}} - 1)\right) \times (0.4 + 1.2 \times \text{Tension})$$

---

## 3. Communication Contracts & Directives

### `NarrativeDirectiveRecord`
Blittable unmanaged-compatible struct delivered into `Chimera.Core`:
```csharp
public readonly struct NarrativeDirectiveRecord
{
    public DirectiveKind Kind { get; init; }           // IncidentTrigger, TensionShift, MentalBreakTrigger, WeatherShift, EcologyHazardTrigger
    public ulong TargetMicroTick { get; init; }        // 60Hz scheduled tick
    public uint TargetEntityId { get; init; }          // e.g. Colonist pawn 201
    public float ParameterValue { get; init; }         // Threat points, weather intensity
    public string ParameterKey { get; init; }          // "HostileAmbush", "DiluvianTorrent", "BerserkOrCatatonic"
    public PerformanceScriptRecord Performance { get; init; }
}
```

### `PerformanceScriptRecord`
Performance payload directing spoken audio and subtitles:
```csharp
public readonly struct PerformanceScriptRecord
{
    public string SpeakerRoleOrId { get; init; }       // "OmniscientNarrator" or "pawn_kael_01"
    public string VoiceProfile { get; init; }          // "dark_poetic_narrator", "kael_exhausted"
    public string DialogueText { get; init; }          // Spoken dialogue or narrative prose
    public string EmotionTag { get; init; }            // "tense", "melancholic", "ominous", "hopeful"
    public float SpeechRate { get; init; }             // [0.5..2.0]
    public float PitchScale { get; init; }            // [0.5..2.0]
    public bool IsSpatial3D { get; init; }             // 3D head-attached vs 2D Master
}
```

---

## 4. Local Voice Command Parser (`Chimera.Voice`)

Step 9.4 bridges player speech into simulation directives via `Chimera.Voice.VoiceCommandParser`:
1. **Whisper STT Integration Surface:** Parses transcribed speech into structured `ParsedVoiceCommand` structs (zero heap allocation in inner dispatch).
2. **Grammar & Action Coverage:**
   - **Excavation & Mining:** `"mine at 10 5 -4"`, `"dig coords -4, 2, 10"` $\rightarrow$ `VoiceCommandAction.MineVoxelArea`.
   - **Fortress Construction:** `"build a wall at 5 1 5"`, `"fortify the bastion"` $\rightarrow$ `VoiceCommandAction.ConstructWall`.
   - **Subterranean Crops:** `"plant plump helmet seeds on the mud"` $\rightarrow$ `VoiceCommandAction.PlantCrops`.
   - **Tactical Defense:** `"retreat to shelter bunker immediately"`, `"take cover"` $\rightarrow$ `VoiceCommandAction.OrderRetreatToShelter`.
   - **Pawn Management:** `"draft colonist 2"`, `"arm pawn 101 for battle"` $\rightarrow$ `VoiceCommandAction.DraftColonist` (extracts entity ID).
   - **Soundtrack & Ambient Controls:** `"next song"`, `"mute music"` $\rightarrow$ `VoiceCommandAction.TriggerSoundtrackNext` / `ToggleMuteSoundtrack`.
   - **Tactical Reports:** `"how is the fort? tactical report"` $\rightarrow$ `VoiceCommandAction.RequestTacticalReport`.
3. **Simulation Directive Enqueue:** `TryTranslateToDirective` translates high-confidence commands into `NarrativeDirectiveRecord` payloads for instant enqueue into `NarrativeEventSink`.

---

## 5. Verification & Testing

The narrative and voice pipeline is verified by 29 comprehensive tests (19 in `VoiceCommandParserTests.cs` + 10 in `DirectorAndNarrativeTests.cs`):
1. `TensionCurveModel_CassandraClassic_CyclesSmoothlyThroughBeats`
2. `TensionCurveModel_RandyRandom_ProducesVariableTensionAndThreatPoints`
3. `TensionCurveModel_PhoebeChillax_MaintainsLongerCalmPhases`
4. `ProceduralIncidentGenerator_HighTension_ProducesHostileOrHazardDirective`
5. `ProceduralIncidentGenerator_MentalBreakImminent_PrioritizesMentalBreak`
6. `DirectorContractParser_ParsesValidOllamaJson_Correctly`
7. `DirectorContractParser_HandlesMarkdownFences_AndInvalidJsonGracefully`
8. `PromptTemplates_BuildTelemetryPrompt_FormatsAllFieldsAccurately`
9. `DirectorOrchestrator_FallbackMechanism_OperatesWhenOllamaFails`
10. `NarrativeEventSink_EnqueueAndDrain_DeterministicZeroAllocationInWorkerLoop`

All tests run in under 2 seconds with 100% green passing status.
