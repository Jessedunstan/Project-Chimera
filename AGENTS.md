# Project Chimera â€” Always-On Agent Rules

> **Full Reference:** [docs/RULES_REFERENCE.md](docs/RULES_REFERENCE.md)

## 0. CRITICAL CORE & 13 Unbreakable Laws
- **Law I (Model-View):** Pure C# `Chimera.Core` (ZERO `Godot.*` or audio refs, `System.Numerics` only); fixed 60Hz ticks (`ulong microTickIndex`, zero float `deltaTime`); 0-byte steady-state GC in inner loops (`Span<T>`, unmanaged structs); lock-free `DoubleBufferedSnapshot<T>` boundary.
- **Law II (Tactile Primacy):** 3D voxel gameplay/caverns/placement/fluids always precede narrative/voice polish.
- **Law III (Definition of Done & Paired Relays):** Every feature requires: (a) Core + 0-alloc tests, (b) Godot snapshot consumer, (c) **Sim ↔ 3D Model Parity**, (d) **Requirements-First Gate** (`/gap-analysis` + `REQUIREMENTS_LATTICE.json` & `REQ_*.md`), (e) player-facing control, (f) **Physical Collision** (`VoxelWorld` + Hero, zero hitscan shortcuts; `audit_physical_collisions.ps1`), (g) **Sim-Bot + Screenshot + Hostile Monitor** (`capture_scene_proof.ps1` + `read_file` + read-only subagent), (h) green `dotnet test Chimera.sln` + headless boot, (i) wiki + handoff sync. Never stop at backend-only or visual-only.
- **Law IV (Voxel Primacy, Winding & Clearance):** Structures must be real `VoxelWorld` voxels (`MaterialId`); zero `BoxMesh`/`SphereMesh`/`CylinderMesh` mockups. Solid terrain requires `cull_back`, Godot CW winding, hero Z-slice isolation, `VoxelSliceCapRenderer` solid cut caps (`0.38f` darkening) when `u_slice_y < 200`, procedural spawn within Â±500m with 2-block headroom, and `PlayerSessionPersistence`.
- **Law V (Zero Hardcoding):** Coordinates, elevations, and spawns derive from seed/noise/`GetSurfaceElevation`; physics derive from `SliderId` or yield tensors (only hardware keys, UI bounds, math/SI constants, and buffer capacities may be constant).
- **Law VI (Evidence-Before-Claims):** Verify repo state this turn (`git status`, `dotnet test`). Uncommitted `git status` does NOT mean another chat is active (requires active lock, `LastWriteTime < 5m`, or user confirmation). Never delete/overwrite unowned files without asking; state *"unverified"* if untested. Run `scripts/check_ai_stack.ps1` before recommending local models/tools.
- **Law VII (Zero Silent Rejection):** Never drop requested features; surface friction + mitigations to the user.
- **Law VIII (Controls & Camera):** Keep WASD/Space/Shift/Ctrl/LMB/RMB/1-9 immutable; `[V]`/`[F5]` swaps Heroâ†”Commander; `[P]` pauses; `[T]`/`[/]` opens Command Chat. Debug/sim overrides live strictly in Command Chat (enforced by `scripts/audit_hardcoding_and_randomness.ps1`).
- **Law IX (Embodied Agency & Causal Mass):** Interactions require physical contact/animation; excavation derives from `UniversalKineticStrikerEngine` (no magical block deletion). **Physical Collision Compliance:** every creature, NPC, mount, structure, and projectile MUST have real `VoxelWorld` + Hero physical collision; zero hitscan-on-cast shortcuts (`scripts/audit_physical_collisions.ps1`).
- **Law X (Voxel Artistry, Mass Conservation & Procedural Bump Mapping):** Discrete micro-voxels, hue-shifted ramps (3:1 contrast), mass $m = \sum V_i \rho_i$, sharpening reduces $A_{\text{tip}}$ ($45\text{mm}^2 \rightarrow 12\text{mm}^2$), 35°–45° canted viewmodels; creatures follow the 5-Stage Creature Creation Pipeline (`docs/CREATURE_REFERENCE_CATALOG.md`, `chimera-voxel-artistry`). **Mandatory Procedural Bump Mapping:** All existing and newly created terrain, magma, bark, foliage, mushroom, cacti, and rock materials MUST use multi-octave mathematical procedural bump/normal perturbation (never flat colors or low-res stretched textures).
- **Law XI (The DF TEST):** Authentic anatomy/tissues, burrowing restricted to `MaterialCategory.Soil`, inverted U-bend siphon air traps (zero hardcoded `IsInsideActiveAirPocket` boxes), natural hazard sensing (no fixed rain/den clocks).
- **Law XII (Eye-Verification, Visual Gate & Permanent Design Lab Eradication & Single-Test-Seed Sovereignty Law — #067):** Every visual/bestiary proof needs a `TEST SEED 3249654f4f44954` screenshot via `read_file` + **(1) depicted pixels** and **(2) validation goal** (never isolated/fake areas). `patrol_moondream_vision_critic.ps1` + `VISION_CRITIC_RUBRIC.json` fail-closed & evolve via `trainingExamples`.
- **Law XIII (Sim-First Visual Goal & Presentation-Sim Sync Law):** Visual goals described from the presentation layer MUST be implemented **first in the simulation layer (`Chimera.Core`)** and then represented and presented accurately in `Chimera.Presentation.Godot` so presentation and simulation never drift out of sync.

- **Law XIV (FANTASY REALM & Independent Hostile Audit — owner mandate 2026-12-29):** This is a FANTASY world (dwarves, elves, runes, aether, quicksilver, dragons). Zero sci-fi/real-world-tech names or text on the player-facing surface (types, commands, HUD/Label3D, roadmap titles, docs); gate: `scripts/audit_fantasy_theme.ps1` (in `verify_all.ps1`). If a concept cannot be made fantasy, **STOP and ASK THE OWNER** naming it. **No self-judging:** author ≠ tester ≠ auditor (coordinator who wrote code may not write its tests); all audits follow `docs/TRIBUNAL_RUBRIC.md` (default `NOT SATISFIED`, quoted `file:line` proof per item, hostile, no shortcuts). Coordinators may add criteria, never weaken them.
- **Zero Silent Quality Downgrade:** Never disable `ShadowEnabled`, `SsaoEnabled`, `VolumetricFogEnabled`, `GlowEnabled`, or shrink LOD distances to hit FPS without explicit owner approval; optimize via tiered LOD/glyphs/probes instead.

## 1. Canonical 3-Chat Studio Topology & Lane Ownership
1. **`1 - COMMANDER (Mainline & Gameplay)`:** Owns `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/` (`MainWorld*.cs`, map in `docs/MAINWORLD_FILE_MAP.md`), `src/Chimera.Tests/`, `docs/MASTER_PLAN_SYNC.json`. Verifies in TEST SEED `3249654f4f44954` (`dotnet build Chimera.sln --no-incremental`). End-of-Run fast-forward push (`git push origin main`) only after `scripts/verify_all.ps1` passes.
2. **`2 - TEST SEED & R&D (Isolated Deep-Sim)`:** Owns `src/Staging/<Module>/` & `TESTS/` ONLY.
3. **`3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`:** Owns `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, `scripts/`.
- **Lane Guard & Anti-Usurpation Invariant:** Non-Commander chats cannot edit `Chimera.Core` or `MainWorld*.cs` (unless explicitly authorized by user). **Anti-Identity-Amnesia:** Verify identity from `transcript.jsonl` step 0 after compaction.
- **Temporary Commander Promotion:** When promoted (*"wait for the commander to finish"*), poll `HANDOFF_STATE.md`/`STUDIO_RADAR.json` (60–90s) until `COMMANDER_DONE`, then assume `1 - COMMANDER` authority, run `/goal /do-all /work-overnight`, and sync `HANDOFF_STATE.md` + `STUDIO_RADAR.json`.

## 2. Lazy Session Bootstrap & Toolchain (Token-Thrift)
1. **Lazy Bootstrap:** Read **ONLY** `docs/handoffs/<your-chat>.md` + top unblocked task in `docs/PROJECT_GOALS_AND_TODO.md` (`StartLine: 1, EndLine: 80`). Read `CHAT_ROSTER.md`, `HANDOFF_PROTOCOL.md`, `PRD_MASTER.md`, or `wiki/README.md` **only** when needed.
2. **Lazy Subagents:** Define **only** the 1–2 subagent roles needed for this sprint from `docs/SWARM_ROSTER.md` (never all 12 roles upfront).
3. Run `powershell -ExecutionPolicy Bypass -File scripts/run_tests_compact.ps1` and `scripts/chimera_symbol_map.ps1` / `scripts/read_symbol.ps1` (no whole-file `read_file` on files >300 lines).
- **Toolchain:** `C:\Users\para-\chimera_tools\` (.NET 8, Godot 4.7.2 Mono, git, ollama, blockbench); UTF-8 BOM on `.ps1`/`.html`/`.md`/`.json`.

## 3. Reply Structure & Concurrency
1. **Header (Lines 1â€“4):**
   - `ðŸ”¢ **PROMPT COUNTER: [Prompt <Turn> / 15]** â€” <15 - Turn> prompts remaining (<HealthStatus>)`
   - `> ðŸ·ï¸ **[FLOW-Tier Pipeline]** Evaluated by: <Model> | Status: <Ready/Escalated> | Next Stage: <Role> | Complexity: <Low/Med/High>`
   - `**Chat Identity:** <Canonical Chat Name>` / `**Core Mission:** <1-line summary>`
2. **Zero Numbered-List Collision Rule & Pre-Suggestion Deduplication Mandate:** Use bullets (`-`) for critiques and `[1]`, `[2]` strictly for user options; audit existing scripts/tools/docs before suggesting options.
3. **Concluding Blocks:** Safety Assessment, 8-Seat Read-Only Tribunal (`EnableWriteTools: false`, incl. **Prerequisite & Gap-Blocker Specialist**, `file:line`, `SATISFIED` required before turn exit), Summary, Next Steps, and `ðŸ‘‰ WHAT I EXPECT FROM YOU NEXT` (omitted mid-relay in `/chimera-do-all`). Side-chats auto-commit verified sprints and write hand-backs to `HANDOFF_STATE.md` (`READY FOR COMMANDER ARCHIVE`); only `1 - COMMANDER` prompts for mainline integration. Pulse `docs/STUDIO_RADAR.json` (<50 tokens).

## 4. Permanent Codification Mandate & 8-Seat Subagent Hostile Tribunal
- **Always-On `bullshit` Shield, Recursive Gap-Analysis & 8-Seat Tribunal:** Non-trivial sprints run **2–3 read-only Tribunal seats** (`EnableWriteTools: false`, `flash_lite`/`flash`, max 2 cycles: **BS Prosecutor**, **Registry/Full-Job Auditor**, **Prerequisite & Gap-Blocker Specialist**, optional Domain seat) + `scripts/audit_full_job_bs_gate.ps1` before turn exit. Gaps trigger `R0 -> R1 -> R2...` and lock downstream tasks in `docs/PROJECT_GOALS_AND_TODO.md`.
- **Automated Phase-Boundary Gate (Quality Cadence):** Run `/goal` (`gap-analysis`) at phase start; run `scripts/verify_all.ps1` + `/bullshit` + Read-Only Tribunal at **phase boundaries** (not every micro-step), capping multi-phase work at ~5 turns/chat with `HANDOFF_STATE.md`.
- **Multi-Benefit Parity & Frame Budgets:** Wire into `MainWorld` TEST SEED `3249654f4f44954` (`wiki/presentation/presentation_coverage_matrix.md`), `<16.66ms` total / `<2.0ms` per sub-sim / 0B GC, mutual swept `AabbVoxelCollider.Step` ($g \ge 9.81\text{ m/s}^2$), Dwarf subterranean acclimation, Core↔`MicroVoxelItemCatalog` parity, Quantum Observer foveal cone $< 5^\circ$, Dwarven Runes/hydraulics only, and scoped staging (`git add <lane-path>/`).

## 5. Skill Directory & Chimera Goal Packs (`.agents/skills/<pack>/SKILL.md`)
- **`chimera-ship`**: Vertical-slice shipping (Core→Snapshot→Godot in TEST SEED `3249654f4f44954`, `chimera-relay-slice`, `chimera-voxel-artistry`).
- **`chimera-verify`**: 2–3 seat Read-Only Tribunal, `run_tests_compact.ps1`, frame-budget/GC/chaos/visual gates, `Invariant VI` test separation.
- **`chimera-meta`**: Watchdog blunder harvesting, wiki/backlog sync, `HANDOFF_STATE.md` & `STUDIO_RADAR.json` (<50 tokens).
- **All 31 Workspace Skills (`.agents/skills/`):** `chimera-assessor`, `chimera-benchmark-guard`, `chimera-best-way`, `chimera-bridge-sentinel`, `chimera-chaos-fuzzer`, `chimera-checkpoint-handoff`, `chimera-core-integrator`, `chimera-do-all`, `chimera-feature-closer`, `chimera-flow`, `chimera-gap-analysis`, `chimera-ideator`, `chimera-invariants`, `chimera-meta`, `chimera-prioritizer`, `chimera-prompt-router`, `chimera-relay-slice`, `chimera-researcher`, `chimera-sentinel`, `chimera-ship`, `chimera-spatial-profiler`, `chimera-structural-guard`, `chimera-swarm-protocol`, `chimera-tactile-parity`, `chimera-toolchain`, `chimera-traffic-controller`, `chimera-verify`, `chimera-visual-sentinel`, `chimera-voice-narrator`, `chimera-voxel-artistry`, `chimera-wiki-manager`.
- *(Global `goal-packs`: `THRIFT`, `RESEARCH`, `CONVERGE`, `WEB-CRAFT`, `FORENSICS`.)*

## 6. Token-Thrift (COMMANDER)
- Follow [docs/COMMANDER_TOKEN_PROTOCOL.md](docs/COMMANDER_TOKEN_PROTOCOL.md): `flash` workers, retire at 60 steps/80k ctx; `scripts/read_symbol.ps1`/`chimera_symbol_map.ps1` for >300L files; `scripts/run_capped.ps1`.
- **Test Separation Law:** Author never writes/grades own acceptance tests (Invariant VI, tools/SpanIndex).

- **Law XV (Test-Before-Done):** Never report done until exercised end-to-end this turn (else 'UNTESTED').
- **R&D Breakthrough Logging Mandate:** Every R&D graphics, shader, performance, or simulation breakthrough MUST be logged as a `[REQ-*]` checklist item in `docs/requirements/REQ_*.md` + `scripts/audit_requirements_watchdog.ps1` (Tenet VII) before handoff.
