# Project Chimera — `@Tristen_OBrien` 48-Video Research Directive

> **Source:** Extracted from all 48 videos on `https://www.youtube.com/@Tristen_OBrien` (newest to oldest).  
> **Target Lanes:** `1 - COMMANDER` (Core + `MainWorld.cs` wiring), `2 - TEST SEED & R&D` (Staging prototypes), `3 - SKILL UP & WATCHDOG` (Audits & Telemetry).  
> **Dependency Alignment:** Mapped directly to `docs/PROJECT_GOALS_AND_TODO.md` Pillars 1–6 and `AGENTS.md` Laws I–XII.

---

## Priority 1 — Voice-to-Sim & Ollama NPCs (Pillar 3)

1. **Pre-Parser Voice Cleanup & Domain Dictionary** *(Source: `#22` Wispr Flow / 30-Second Rule)*
   - **What:** Before `VoiceCommandParser` resolves intent, strip conversational fillers (`"um"`, `"uh"`), resolve mid-sentence self-corrections (*"build a wall—no, a door"* -> `"build a door"`), and normalize against a pure-C# domain dictionary indexing `MaterialId`, `SimItemArchetypeRegistry`, and `DfBodyPartAnatomy`.
   - **Why:** Spoken commands are ~3x faster than typing (`~70` words vs `~20` words in 30s) but noisy without deterministic cleanup.
   - **Compliance:** Pure C# in `Chimera.Core` / `Chimera.Voice`, zero steady-state GC (`Span<char>` / preallocated buffers).

2. **30-Second Voice-to-Profile & Multi-Voice Narration** *(Source: `#32`)*
   - **What:** Extend `chimera-voice-narrator` with distinct speaker/personality profiles weighted by `TraitPsychologyProfile` sliders, keeping deterministic fallback when Ollama/TTS is offline.

---

## Priority 2 — Commander `[V]` Mode & Swarm UX (Pillar 2)

3. **Chore Barn & Town Hall Council Summon** *(Source: `#06`, `#12`, `#25`)*
   - **What:**
     - **Chore Barn Designation Board:** Drag-and-drop / queue-based companion job assignment panel in `[V]` Commander Mode wired to `ColonyDesignationRegistry` and `ColonistLogisticsEngine`.
     - **Town Hall / Council Summon:** Single action in `[V]` mode to gather/seat the 7 pledged companions for status briefings and queued approval decisions (never auto-executing destructive/external actions without Commander sign-off).
   - **Why:** Replaces scattered per-entity clicking with one diegetic command surface.

4. **Spatial Swarm Status Lights & Blind A/B Evaluation** *(Source: `#01`, `#17`)*
   - **What:** Visualize active swarm/companion task states (idle/working/blocked/done) cleanly, and use anonymized A/B rubric judging on a separate verifier seat when comparing competing NPC dialogue or architecture outputs.

---

## Priority 3 — Living History & Emergent NPC Social Sim (Pillars 4 & 5)

5. **Daily Peer Note-Exchange & Emergent Morale Meter** *(Source: `#12`, `#25`)*
   - **What:**
     - **Peer Observation / Gossip:** When two NPCs/companions cross paths (`<= 1/day`), exchange compact status/trust notes into fixed-capacity ring buffers (feeding `ProceduralHistoricalChronicleGenerator` and `AdventureSocialDialogueEngine`).
     - **Productivity vs. Isolation Morale Coupling:** High task output paired with zero social interaction decays morale (triggering emergent social/culture seeking rather than silent burnout).
   - **Compliance:** Unmanaged structs / fixed ring buffers in `Chimera.Core`; 0-byte GC at 60Hz.

6. **Diegetic In-World Chronicle / Newspaper** *(Source: `#06`)*
   - **What:** Readable in-world chronicle/broadsheet summarizing real `ProceduralHistoricalChronicleGenerator` and recent colony events inside `TEST SEED 3249654f4f44954`.

---

## Priority 4 — Presentation, Audio & QA Tooling (Law XII & Pillar 1)

7. **Coprime / Non-Repeating Ambient Loops** *(Source: `#09`)*
   - **What:** Pair mismatched prime/coprime loop durations (e.g., `97s` procedural foley audio over `44s` flame/water particle/shader cycles) for torches, campfires, waterfalls, and cavern ambience so audio and visuals never sync identically.

8. **Visual Walkability Debug Overlay** *(Source: `#12`)*
   - **What:** Export a 2D/slice green/red passability map from `VoxelPathfinder` / `AabbVoxelCollider` in `TEST SEED 3249654f4f44954` for screenshot inspection (`read_file`) to catch trapped spawns or broken nav seams immediately.

9. **Godot HUD / `[V]` Overlay Design System** *(Source: `#24`, `#26`, `#31`, `#42`)*
   - **What:** Enforce an **8px spacing grid**, single display font + readable body font, and reserve bold accent colors strictly for interactive/alert states across `ArchitectMenu` and `[V]` overlays.

10. **"Software for One" Telemetry & Anomaly Sweeps** *(Source: `#03`, `#45`)*
    - **What:** Lightweight always-on-top 60Hz tick / GC delta / `STUDIO_RADAR.json` monitor, plus Watchdog cross-source sweeps (`git` + test results + perf + radar) with an explicit *"flag anything unusual"* check.
