# Project Chimera â€” Always-On Agent Rules

> **Full Reference:** [docs/RULES_REFERENCE.md](docs/RULES_REFERENCE.md)

## 0. CRITICAL CORE & 12 Unbreakable Laws
- **Law I (Model-View):** Pure C# `Chimera.Core` (ZERO `Godot.*` or audio refs, `System.Numerics` only); fixed 60Hz ticks (`ulong microTickIndex`, zero float `deltaTime`); 0-byte steady-state GC in inner loops (`Span<T>`, unmanaged structs); lock-free `DoubleBufferedSnapshot<T>` boundary.
- **Law II (Tactile Primacy):** 3D voxel gameplay/caverns/placement/fluids always precede narrative/voice polish.
- **Law III (Definition of Done & Paired Relays):** Every feature requires: (a) Core + unit tests (0 alloc), (b) Godot consumer via snapshot, (c) player-facing control/effect, (d) green `dotnet test Chimera.sln` + headless boot, (e) wiki + handoff sync. Never stop at backend-only or visual-only.
- **Law IV (Voxel Primacy, Winding & Clearance):** Structures must be real `VoxelWorld` voxels (`MaterialId`); zero `BoxMesh`/`SphereMesh`/`CylinderMesh` mockups. Solid terrain requires `cull_back`, Godot CW winding, hero Z-slice isolation, `VoxelSliceCapRenderer` solid cut caps (`0.38f` darkening) when `u_slice_y < 200`, procedural spawn within Â±500m with 2-block headroom, and `PlayerSessionPersistence`.
- **Law V (Zero Hardcoding):** Coordinates, elevations, and spawns derive from seed/noise/`GetSurfaceElevation`; physics derive from `SliderId` or yield tensors (only hardware keys, UI bounds, math/SI constants, and buffer capacities may be constant).
- **Law VI (Evidence-Before-Claims):** Verify repo state this turn (`git status`, `dotnet test`). Uncommitted `git status` does NOT mean another chat is active (requires active lock, `LastWriteTime < 5m`, or user confirmation). Never delete/overwrite unowned files without asking; state *"unverified"* if untested. Run `scripts/check_ai_stack.ps1` before recommending local models/tools.
- **Law VII (Zero Silent Rejection):** Never drop requested features; surface friction + mitigations to the user.
- **Law VIII (Controls & Camera):** Keep WASD/Space/Shift/Ctrl/LMB/RMB/1-9 immutable; `[V]`/`[F5]` swaps Heroâ†”Commander; `[P]` pauses; `[T]`/`[/]` opens Command Chat. Debug/sim overrides live strictly in Command Chat (enforced by `scripts/audit_hardcoding_and_randomness.ps1`).
- **Law IX (Embodied Agency & Causal Mass):** Interactions require physical contact/animation; excavation derives from `UniversalKineticStrikerEngine` (no magical block deletion).
- **Law X (Voxel Artistry & Mass Conservation):** Discrete micro-voxels, hue-shifted ramps (3:1 contrast), mass $m = \sum V_i \rho_i$, sharpening reduces $A_{\text{tip}}$ ($45\text{mm}^2 \rightarrow 12\text{mm}^2$), 35Â°â€“45Â° canted viewmodels.
- **Law XI (The DF TEST):** Authentic anatomy/tissues, burrowing restricted to `MaterialCategory.Soil`, inverted U-bend siphon air traps (zero hardcoded `IsInsideActiveAirPocket` boxes), natural hazard sensing (no fixed rain/den clocks).
- **Law XII (Eye-Verification & Permanent Design Lab Eradication & Single-Test-Seed Sovereignty Law â€” Incident #067):** Visually inspect shader/render captures via `read_file` at 100% production fidelity inside **TEST SEED `3249654f4f44954`** (`MainWorld*.cs` `/test <id>`). Design Labs (`LAB: *`, `design_lab.html`, `DesignLabWorld`, `Launch_DesignLab_*`) are eradicated and machine-blocked by `audit_tactile_and_transcript_skills.ps1` and `ContractsAndArchitectureTests`.

## 1. Canonical 3-Chat Studio Topology & Lane Ownership
1. **`1 - COMMANDER (Mainline & Gameplay)`:** Owns `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/` (`MainWorld*.cs`: one partial class in many files, map in `docs/MAINWORLD_FILE_MAP.md`), `src/Chimera.Tests/`, `docs/MASTER_PLAN_SYNC.json`. Integrates & verifies in TEST SEED `3249654f4f44954` (`dotnet build Chimera.sln --no-incremental`).
2. **`2 - TEST SEED & R&D (Isolated Deep-Sim)`:** Owns `src/Staging/<Module>/` & `TESTS/` ONLY.
3. **`3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`:** Owns `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, `scripts/`.
- **Lane Guard & Anti-Usurpation Invariant:** Non-Commander chats cannot edit `Chimera.Core` or `MainWorld*.cs` (unless explicitly authorized by user). **Anti-Identity-Amnesia:** Verify identity from `transcript.jsonl` step 0 after compaction.

## 2. Session Bootstrap & Toolchain
1. Read `docs/handoffs/<your-chat>.md`, `docs/CHAT_ROSTER.md`, `HANDOFF_PROTOCOL.md`, `docs/PRD_MASTER.md`, `docs/PROJECT_GOALS_AND_TODO.md`, `wiki/README.md`.
2. Call `define_subagent` for all 12 roles in `docs/SWARM_ROSTER.md` ("Swarm initiated: 12/12 roles defined").
3. Run `powershell -ExecutionPolicy Bypass -File scripts/run_tests_compact.ps1` (instead of raw `dotnet test` output) and `scripts/chimera_symbol_map.ps1` for symbol lookups; Watchdog chats run `scripts/harvest_chat_blunders.ps1`.
- **Toolchain:** Tools in `C:\Users\para-\chimera_tools\` (.NET 8, Godot 4.7.2 Mono, git, ollama, blockbench); UTF-8 BOM on `.ps1`/`.html`/`.md`/`.json`.

## 3. Reply Structure & Concurrency
1. **Header (Lines 1â€“4):**
   - `ðŸ”¢ **PROMPT COUNTER: [Prompt <Turn> / 30]** â€” <30 - Turn> prompts remaining (<HealthStatus>)`
   - `> ðŸ·ï¸ **[FLOW-Tier Pipeline]** Evaluated by: <Model> | Status: <Ready/Escalated> | Next Stage: <Role> | Complexity: <Low/Med/High>`
   - `**Chat Identity:** <Canonical Chat Name>` / `**Core Mission:** <1-line summary>`
2. **Zero Numbered-List Collision Rule & Pre-Suggestion Deduplication Mandate:** Use bullets (`-`) for critiques and `[1]`, `[2]` strictly for user options; audit existing scripts/tools/docs before suggesting options.
3. **Concluding Blocks:** Safety Assessment, 8-Seat Read-Only Tribunal (`EnableWriteTools: false`, incl. **Prerequisite & Gap-Blocker Specialist**, `file:line`, `SATISFIED` required before turn exit), Summary, Next Steps, and `ðŸ‘‰ WHAT I EXPECT FROM YOU NEXT` (omitted mid-relay in `/chimera-do-all`). Side-chats auto-commit verified sprints and write hand-backs to `HANDOFF_STATE.md` (`READY FOR COMMANDER ARCHIVE`); only `1 - COMMANDER` prompts for mainline integration. Pulse `docs/STUDIO_RADAR.json` (<50 tokens).

## 4. Permanent Codification Mandate & System Invariants
- **Always-On `bullshit` Shield, Recursive Gap-Analysis & 8-Seat Subagent Hostile Tribunal:** Non-trivial sprints run read-only Tribunal seats (**BS Prosecutor**, **Registry/Full-Job Auditor**, **Prerequisite & Gap-Blocker Specialist**) + `scripts/audit_full_job_bs_gate.ps1` before turn exit. Whenever the Panel of Experts / Tribunal flags a gap or issue, it MUST run **Always-On Recursive Prerequisite Gap-Analysis** (`R0 -> R1 -> R2...` until zero holes remain) and lock downstream tasks in `docs/PROJECT_GOALS_AND_TODO.md` behind their prerequisites so `1 - COMMANDER` only reads and executes one unblocked task at a time.
- **Root-Cause Forensics ("How Did This Happen?"):** Deliver Exact Chronology, Root Cause, and Permanent Prevention on disk.
- **"Best Way" & Tri-Council:** Live SOTA search, repo cross-check, 8-Seat Tribunal sign-off, zero hardcoding.
- **Multi-Benefit Parity & Frame Budgets:** Every feature wires into `MainWorld` TEST SEED `3249654f4f44954` (`wiki/presentation/presentation_coverage_matrix.md`), enforces `<16.66ms` total / `<2.0ms` per sub-sim / 0B GC, mutual swept `AabbVoxelCollider.Step` ($g \ge 9.81\text{ m/s}^2$), Dwarf subterranean acclimation (no claustrophobia in vaulted caverns), and exact Coreâ†”`MicroVoxelItemCatalog` bidirectional parity.
- **Quantum Observer Perception:** Keep simulation state as compact continuous tensors; instantiate high-frequency micro-detail/POM/QEF collapse within the observer's foveal cone ($< 5^\circ$, low velocity) without mutating simulation ground truth.
- **Anti-Redstone & Scoped Staging:** Automation uses Dwarven Runes/hydraulics exclusively (anti-Redstone enforced in `ContractsAndArchitectureTests` & `audit_hardcoding_and_randomness.ps1`). Stage strictly by sprint lane path (`git add <lane-path>/`) rather than root wildcards, committing code/assets/docs atomically (`audit_studio_concurrency.ps1`).

## 5. Skill Directory (`.agents/skills/<skill>/SKILL.md`)
- **Gates:** `chimera-invariants`, `chimera-bridge-sentinel`, `chimera-benchmark-guard`, `chimera-spatial-profiler`, `chimera-structural-guard`, `chimera-chaos-fuzzer`, `chimera-prioritizer`, `chimera-visual-sentinel`, `chimera-voxel-artistry`.
- **Lifecycle:** `chimera-flow`, `chimera-do-all`, `chimera-feature-closer`, `chimera-prompt-router`, `chimera-traffic-controller`, `chimera-relay-slice`, `chimera-swarm-protocol`, `chimera-checkpoint-handoff`, `chimera-wiki-manager`, `chimera-best-way`, `chimera-assessor`, `chimera-ideator`, `chimera-researcher`, `chimera-core-integrator`, `chimera-tactile-parity`, `chimera-sentinel`, `chimera-toolchain`, `chimera-gap-analysis`, `chimera-voice-narrator`.

## 6. Token-Thrift (COMMANDER)
- Follow [docs/COMMANDER_TOKEN_PROTOCOL.md](docs/COMMANDER_TOKEN_PROTOCOL.md): Commander is a dispatcher (ledger + lash workers, retire at 60 steps/80k ctx); no whole-file `read_file` on `MainWorld*.cs` or `Chimera.Core` files >300 lines (use `scripts/read_symbol.ps1` / `chimera_symbol_map.ps1` / `symbol-reader` flash_lite subagent); run long commands via `scripts/run_capped.ps1`.
- **Test Separation Law:** Whoever designs a test/canary never runs or is graded by it; workers never author their own acceptance checks (see global Invariant VI, tools/SpanIndex).
