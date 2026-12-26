# Project Chimera — Comprehensive Rules Reference Manual

> **Purpose:** This document is the full, unabridged companion reference for [AGENTS.md](../AGENTS.md). While `AGENTS.md` is optimized for high-density, low-token automated loading (<= 20 KB) to prevent context truncation during bootstrap, this reference manual preserves the complete historical rationale, architectural whitepapers, detailed checklists, and extended definitions for all project rules.

---

## Table of Contents
- [0. Critical Core](#0-critical-core)
- [1. Mandatory Session Bootstrap](#1-mandatory-session-bootstrap)
- [2. Using the Swarm](#2-using-the-swarm)
- [3. Toolchain & Environment](#3-toolchain--environment)
- [4. Unbreakable Invariants](#4-unbreakable-invariants)
- [5. Multi-Conversation Handoff & Workstream Protocol](#5-multi-conversation-handoff--workstream-protocol)
- [6. The FLOW Master Protocol](#6-the-flow-master-protocol)
- [7. Mandatory Reply Structure & Multi-Model Pipeline Tags](#7-mandatory-reply-structure--multi-model-pipeline-tags)
- [8. Automated PRINCIPLE SKINNER Integration Pipeline](#8-automated-principle-skinner-integration-pipeline)
- [9. The Panel of Experts Charter & Zero Silent Rejection](#9-the-panel-of-experts-charter--zero-silent-rejection)
- [10. Architectural Single Source of Truth & Cross-Chat Clearinghouse](#10-architectural-single-source-of-truth--cross-chat-clearinghouse)
- [11. Multi-Domain Adversarial Expert Panels & Prompt Sparring ("Challenge Me")](#11-multi-domain-adversarial-expert-panels--prompt-sparring-challenge-me)
- [12. Central Hub-and-Spoke Orchestration & Deep Autonomous Sprints](#12-central-hub-and-spoke-orchestration--deep-autonomous-sprints)
- [13. Retirement Checkpoint & One-Key Git Commit Protocol](#13-retirement-checkpoint--one-key-git-commit-protocol)
- [14. The Nuanced Zero-Hardcoding Mandate](#14-the-nuanced-zero-hardcoding-mandate)
- [15. Industry Standard Architecture ("Better Minecraft" Standard)](#15-industry-standard-architecture-better-minecraft-standard)
- [16. Preemptive Precognition, Foresight & Systematic Learning Ledger Protocol](#16-preemptive-precognition-foresight--systematic-learning-ledger-protocol)
- [17. The "ALWAYS" & "REMEMBER" Permanent Codification Mandate](#17-the-always--remember-permanent-codification-mandate)
- [18. The Canonical 3-Chat Studio Topology & Automatic Lane-Deviation Reminder](#18-the-canonical-3-chat-studio-topology--automatic-lane-deviation-reminder)
- [19. Definition of Done & Sprint Side-Chats](#19-definition-of-done--sprint-side-chats)
- [20. Evidence-Before-Claims & Autonomous Self-Learning](#20-evidence-before-claims--autonomous-self-learning)

---

## 0. CRITICAL CORE
- **Size & Bootstrap Guarantee:** The primary rule file (`AGENTS.md`) is kept strictly under 20 KB so that LLM harnesses can auto-load it entirely without truncation.
- **Topology:** Max 3 standing chats (`1 - COMMANDER`, `2 - TEST SEED & R&D`, `3 - SKILL UP & WATCHDOG`) + temporary `SPRINT: <slice> - <goal>` chats spawned by COMMANDER (sections 18-19). Handoffs: `docs/handoffs/` (one file per standing chat) + `HANDOFF_STATE.md`.
- **Definition of Done (section 19):** Core contract + tests, Godot presentation, visible/playable effect, **Physical Collision Compliance** (`scripts/audit_physical_collisions.ps1`), green `dotnet test Chimera.sln` + headless boot, wiki + handoff. Never stop at code-only or visuals-only; work in paired relays (Core -> Godot -> verify) and be ready for both layers.
- **Invariants (section 4):** Zero Godot refs in `Chimera.Core`; 60 Hz discrete ticks; zero steady-state heap alloc; presentation reads only via `DoubleBufferedSnapshot<T>`; voxel primacy (no fake meshes); procedural spawn; zero hardcoding (section 14).
- **Evidence-before-claims (section 20):** Never state a fact about the repo, other chats, locks, or test status without having checked it this turn. `git status` modified != another chat is editing. Never delete/restore/overwrite a file you did not create without asking the user. If unsure, check; if you cannot check, say "unverified".
- **Self-learning (section 20):** When you make a mistake or the user corrects you, codify the lesson yourself in the same turn (section 20 + `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`) without being asked.
- **Zero silent rejection (section 9):** Never drop a requested feature silently; present the concern + options; the USER decides.
- **Toolchain (section 3):** Prefix shell commands with the PATH line; `dotnet test Chimera.sln` is the build gate.

---

## 1. MANDATORY Session Bootstrap
Every new conversation in this workspace MUST, in order:
1. Read `HANDOFF_STATE.md`, `HANDOFF_PROTOCOL.md`, `docs/PRD_MASTER.md`, and the living wiki index `wiki/README.md` (plus any domain-specific sub-wiki pages in `wiki/` corresponding to your assigned task or workstream) BEFORE reading and processing the user's prompt. *(Note: `docs/MASTER_PLAN_SYNC.json` and `HANDOFF_STATE.md` track multi-workstream state and critical path dependencies).*
2. **Initiate the agent swarm**: call `define_subagent` for ALL 12 roles listed in `docs/SWARM_ROSTER.md` (9 builders + 3 read-only Tribunal auditors; exact names, descriptions, and system prompts are in that file). Subagent definitions do NOT persist between conversations, so this must be redone every session.
3. Confirm to the user: "Swarm initiated: 12/12 roles defined" and list the role names.
4. Verify the build (see §3) and report the test count.

Do not skip step 2 even if the user's prompt does not mention the swarm.

---

## 2. Using the Swarm
- Delegate parallel, file-isolated work to swarm roles via `invoke_subagent` (Workspace: `inherit`).
- Assign each subagent an explicit list of files it owns; no two concurrent subagents may edit the same file.
- After implementation work, always run `qa-peer-auditor` over the changed files before declaring a milestone done.

---

## 3. Toolchain & Environment
Prefix every shell command with:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User"); [Console]::OutputEncoding = [System.Text.Encoding]::UTF8; $OutputEncoding = [System.Text.Encoding]::UTF8;
```
- Tests & Presentation Build Gate: `dotnet test Chimera.sln` (automatically builds and verifies `Chimera.Presentation.Godot` via `ContractsAndArchitectureTests`).
- Godot headless boot check: `cd src\Chimera.Presentation.Godot; godot --headless --quit --verbose`.
- Tools live in `C:\Users\para-\chimera_tools\` (dotnet 8, Godot 4.7.2 mono, git, ollama, blockbench).
- Encoding rule: All `.ps1`, `.html`, `.md`, and `.json` files containing unicode/emojis MUST use UTF-8 with BOM or pure numeric escapes to prevent Windows PowerShell 5.1 code page corruption. Verified by `ContractsAndArchitectureTests`.

---

## 4. Unbreakable Invariants
- `Chimera.Core` has ZERO references to Godot or audio runtimes (use `System.Numerics`).
- Discrete ticks only in Core (`ulong microTickIndex` @ 60 Hz); no variable float `deltaTime`.
- Zero steady-state heap allocation in inner simulation loops; unmanaged structs + `Span<T>`.
- Presentation reads simulation state only through `DoubleBufferedSnapshot<T>`.
- **Quantum Observer Perception**: Keep simulation state as compact continuous tensors; instantiate high-frequency micro-detail/POM/QEF collapse within the observer's foveal cone ($< 5^\circ$, low velocity) without mutating simulation ground truth.
- **Relay Shift-Handover Invariant**: Any feature crossing simulation and visual representation MUST execute in sequenced relay shifts (Shift 1 implements & tests the Core unmanaged contract/simulation; Shift 2 consumes the contract and implements Godot presentation, shaders, and player controls). No feature is left as an invisible backend simulation, and no feature is implemented as a hollow visual mockup without a simulation engine.
- **Voxel Primacy & No-Fake-Mesh Invariant**: All physical world structures (buildings, shelters, walls, fortifications, caverns) MUST exist exclusively as real discrete voxels in `VoxelWorld` with authentic `MaterialId` (e.g. `RockGranite`, `WoodOak`, `RockLimestone`); primitive Godot mesh mockups (`BoxMesh`, `CylinderMesh`) pretending to be physical architecture are rejected by `audit_hardcoding_and_randomness.ps1`, `audit_full_job_bs_gate.ps1`, and `ContractsAndArchitectureTests`.
- **Spawn Headroom & Ground Clearance Invariant**: Initial world spawn MUST be procedurally derived within ±500 meters of origin (0, 0) via `SpawnPointResolver`, guaranteeing the player feet rest on solid ground with 2 blocks of clear open-air headroom above. Player positions across game sessions MUST persist and restore accurately via `PlayerSessionPersistence`.
- **Solid Voxel Backface Culling & Winding Invariant**: All solid opaque voxel terrain shaders MUST enforce `cull_back` and `depth_draw_opaque` (never `cull_disabled`, verified by `VoxelTerrainShader_MustUseCullBackAndDepthDrawOpaque`). Mesher output must maintain strict Godot clockwise (CW) front-facing triangle winding order. Z-level slicing (`u_slice_y`) applies exclusively to `CommanderOrbit` and stays bypassed in `HeroFirstPerson` (`Architecture_ZSliceCapRenderer_MustEnforceSolidCapGeometry`).
- **Single-Test-Seed World Testing Invariant (Incident #067)**: Pure C# unit tests in memory are NOT the finish line. All Design Labs and `docs/dashboard/design_lab/testing/` scenarios are permanently eradicated. Every gameplay, physics, visual, and SimBot verification test MUST live and run inside the authentic TEST SEED (`3249654f4f44954`) world (`TESTS/Launch_TestGame_Seed_3249654f4f44954.bat` + `MainWorld.cs` `/test <id>` waypoints).
- **Natural Hazard Sensing & Anti-Den Mandate (Rain World Parity Override)**: Constant cyclic rain clocks and forced creature hibernation dens are strictly excluded. The world experiences occasional emergent natural disasters (flash floods, cave-ins, seismic tremors). Creatures dynamically sense environmental hazard gradients (e.g., flooding triggers fleeing along upward elevation gradients to high ground; seismic rumbles trigger evacuating unstable overhangs) rather than artificial den lock-in or teleportation (§14, §17).
- **The DF TEST Universal Simulation Mandate (Law XI)**: Every single feature, entity ability, mechanic, testbed, and interaction across all chats MUST pass the DF TEST. Checks against authentic Dwarf Fortress simulation depth:
  1. *Physical Agency & Attributes:* Entity abilities (digging, climbing, swimming, striking) must derive from anatomical attributes (claws, body mass, muscle velocity, striking area) rather than artificial capabilities.
  2. *Substrate Yield Constraints:* Animals cannot dig through solid stone (granite, limestone, basalt) with claws. Burrowing is strictly limited to diggable earth/soil substrates (`MaterialCategory.Soil`, e.g. loam, sand, silt, peat). Solid rock requires metal mining tools obeying kinetic fracture tensors.
  3. *Multi-Tick Kinetic Progression:* Excavation is never instantaneous block deletion. Claws strike substrate over dozens of discrete ticks, accumulating work proportional to substrate shear yield, emitting particles and physical debris.
  4. *Authentic Siphon Architecture:* Emergency flood shelters must follow authentic survival architecture: inverted U-bend siphon air traps (downward shaft $\to$ horizontal siphon crawlway $\to$ upward chimney $\to$ elevated vaulted living chamber with solid unvented roof).
  5. *Natural Fluid Dynamics:* Air pockets stay dry purely through solid watertight geometry and hydrostatic pressure (Pascal's diving bell); `IsInsideActiveAirPocket` coordinate exclusion boxes are blocked by `audit_hardcoding_and_randomness.ps1` and `ContractsAndArchitectureTests`. Fluid flows naturally everywhere.
- **Mandatory Real-Seed Whole-World Testbed Invariant (Law IV & Law V Primacy §4, §17)**: No test or lab is allowed to exist in a synthetic boxed room with artificial perimeter boundary walls (`Math.Abs(x) == 16`). Every proving ground and simulation testbed MUST be situated inside an appropriate procedural location within a real continuous seed world (`VoxelWorld` generated via `GeologicalStratigraphyGenerator` and `CavernRegionCarver` with `DfCavernStratigraphyGenerator`). When testing fluids (water, magma), natural drainage channels, canyons, riverbeds, or subterranean aquifers must be carved through continuous terrain so fluids flow causally to natural hydraulic sinks, basins, or lower strata.
- **Dual-Registry Bidirectional Parity Invariant (Law I, Law III & Law IX §4, §17)**: Visual presentation and pure C# simulation must maintain 100% bidirectional parity. Every item archetype in `Chimera.Core.Macro.Items.SimItemArchetypeId` must possess authentic discrete micro-voxel topology in `MicroVoxelItemCatalog`, and every visual item registered in presentation must bind to an authoritative simulation archetype. Presentation never invents items independently of Core. Every item instance possesses a globally unique 64-bit `InstanceId`, authoritative ownership (`OwnerEntityId` vs `HolderEntityId`), and causal wear/contamination tracking. Automated test `Architecture_ItemSimAndPresentation_MustHaveExactBidirectionalParity` enforces 100% parity on every CI build.
- **Universal Kinematic Embodiment & Swept AABB Collision Invariant (Law IX §4, §15)**: Visual entities and active geometry require mutual swept collision. Every actor must possess authoritative `KinematicBodyState` and evaluate locomotion via `AabbVoxelCollider.Step` (no naive translation like `GlobalPosition += vel * delta`). Airborne bodies experience gravitational acceleration ($g \ge 9.81\text{ m/s}^2$) and friction damping. Entities cannot float into the sky or ghost through solid geometry. **Physical Collision Compliance (Law III & Law IX):** Every creature, NPC, mount, structure, and projectile MUST have real `VoxelWorld` + Hero physical collision; zero hitscan-on-cast shortcuts (`VoxelRaycast.Cast` on spell cast), zero Godot-only `StaticBody3D`/`BoxShape3D` theater, and zero disabled `CollisionShape` bypasses outside explicit death/ragdoll/cleanup — verified automatically by `scripts/audit_physical_collisions.ps1`.
- **Vertical Soil Layering & Voxel Slicing Cap Color Pigmentation Invariant (Law IV & Law X §4)**: Voxel cutaway slicing caps and subsurface occlusion shaders must preserve authentic material pigmentation. When top caps are generated for cut solid blocks with solid blocks above (`current.IsSolid && above.IsSolid`), the cap color must derive from `VoxelMaterialPalette.GetColor(materialId)` and maintain hue-shifted warmth ($R>G>B$) for organic soils (`Soil`, `Loam`, `Silt`), strictly avoiding generic stone grey fallback multipliers.
- **Continuous Hydrology Pressure Gradient & Anti-Rectangular Fluid Invariant (Law I & Law XI §4)**: Fluid rendering must interpolate fractional depths ($0..7/7$) via `FluidImmersionPresenter` and `DfPressurizedHydrologyEngine`. Fluid movement derives solely from pressure gradients, solid voxel obstacles, and gravity (coordinate exclusion clamps like `IsInsideActiveAirPocket` are blocked by `audit_hardcoding_and_randomness.ps1`).
- **Minecraft-Style Command Chat Engine & Anti-Fake-Control Mandate (Law VIII §4)**: Out-of-game simulation overrides (resets, force surges, creature morphs, camera jumps) MUST be accessed strictly via Minecraft-style Command Chat (`[T]` / `[/]`) or clickable UI overlays, leaving character locomotion keys (WASD, Space, Shift, Ctrl, 1-9 hotbar, V camera swap) immutable; arbitrary debug/sim hotkeys on locomotion or unassigned function keys are blocked by `audit_hardcoding_and_randomness.ps1` and `Architecture_ActionDispatch_ProhibitsHardcodedNumericSlotBranches_LawVAndLawVIII`.
- **Batch Launcher Pre-Build Self-Healing Invariant (§3, §4)**: Godot Mono standalone executables cannot instantiate modified C# scene scripts without pre-compilation. Every standalone batch launcher (`Launch_*.bat`) must execute `dotnet build` with `--no-restore` on `Chimera.Presentation.Godot.csproj` before invoking Godot. If compilation fails, the script must pause and display compiler errors rather than crashing inside engine initialization.
- **Scoped Staging & Anti-Megacommit Invariant (Law VI, §1, §13 & Incident #066)**: Blanket git staging (`git add -A` / `git add .`) across the root repository is strictly banned during multi-chat sessions. Agents must execute path-scoped staging (`git add <path>/`) matching solely their assigned sprint lane, committing code (`feat(...)`), presentation/assets (`asset(...)`), and living wiki (`docs(...)`) in distinct atomic units. Prevents committing dirty work-in-progress belonging to sibling chats, cuts git log diff inspection token overhead by 40%, and guarantees clean `git bisect` verification.

---

## 5. Multi-Conversation Handoff & Workstream Protocol
- Best-by limit: 25-35 turns or milestone completion.
- **Mandatory Cross-Conversation Update**: ALL conversations in this workspace (Mainline, Staging, Wiki/Docs, Optimization) MUST update `docs/handoffs/<your-chat>.md`, `HANDOFF_STATE.md`, and `docs/MASTER_PLAN_SYNC.json` whenever completing a milestone, adding files to `src/Staging/`, editing Core/Presentation, or approaching the 25–35 turn boundary.
- **Continuous Turn Sync**: At the end of every reply, synchronize your workstream and Next Steps in `docs/MASTER_PLAN_SYNC.json` and your handoff file. If proposing a change to milestones, dependencies, or architecture, register a `ChangeProposal` in `docs/MASTER_PLAN_SYNC.json` with its predicted downstream impacts.
- **Multi-Stream Workstream Registry**: Never delete or clobber work done by other chats. Update your conversation's dedicated workstream block in `HANDOFF_STATE.md` §3 (e.g., `Mainline Integration`, `Staging: Dwarf Fortress`, `Staging: RimWorld`, `Staging: Rain World`, `Wiki & Docs`). If a workstream block does not exist for your specialized topic, create one.
- **Handoff Packaging**: When closing a session, compile your workstream's delta, alert the user with the close-out summary per `HANDOFF_PROTOCOL.md`, and supply the fresh-boot prompt from `docs/CHIMERA_PROMPTS_BOOTSTRAP.md` or `HANDOFF_STATE.md`.

---

## 6. The FLOW Master Protocol
All actions follow the 8-stage FLOW sequence (.agents/skills/chimera-flow/SKILL.md):
1. **FLOW-Assess (Triage & Isolation):** Assess next steps via `chimera-assessor`. If research/refinement is exhaustive or multi-pass, branch to an isolated chat and staging folder (`src/Staging/<Module>`); never commit unverified code to Core.
2. **FLOW-Tier (Model Economics):** Select optimal model tiers for subagents:
   - `Model: 'pro'` for: `qa-peer-auditor`, `df-simulation`, `slider-math-engine`, `rainworld-ecosystem`, `rimworld-psychology`.
   - `Model: 'flash'` for: `reference-coordinator`, `rea-extractor`, docs, and boilerplate.
   - Advise the user if switching the top-level session model to Pro is needed for major architectural decisions.
3. **FLOW-Guard (Invariants):** Verify 0 Godot references in Core, 60Hz discrete ticks, 0 heap allocs in DoD loops, and lock-free snapshots.
4. **FLOW-Swarm (Isolation & Single-Owner Lanes):** Enforce strict file ownership per subagent; no concurrent file collisions. Under the Canonical 3-Chat Studio Topology (§18), `1 - COMMANDER` exclusively owns Core and Presentation edits. Manual `.lock` file acquisition is retired; concurrency safety is enforced silently and automatically via `git status` Dirty-Tree Pre-Flight (`chimera-prompt-router` & §16.1). Isolated research in `src/Staging/<Module>` does not collide with Core.
5. **FLOW-Verify (Test Gates):** Run `dotnet test Chimera.sln` on any code change. Run headless Godot if presentation changed.
6. **FLOW-Gap (Delta Audit):** Assess delta between existed and created via `chimera-gap-analysis`.
7. **FLOW-Wiki & Handoff (Atomic Multi-Stream Sync):** Synchronize `wiki/` and your workstream section in `HANDOFF_STATE.md` atomically within the same turn as code or research changes.
8. **FLOW-Watchdog (Lifecycle & Progress Reporting):** Actively monitor turn count, trigger `Initiate progress report` when milestones or deltas are reached, and proactively issue handoff alerts before context degrades.
9. **FLOW-Improve (Continuous Optimization & Proactive Skill Discovery):** Actively scan workspace, code, tests, and workflows on every turn for safety improvements, friction points, repeated manual steps, and candidate skills to automate. Evaluate all proposed upgrades, new skills, and process changes through the **Panel of Experts** (Safety-First, Agent Velocity, Cognitive Budget/Anti-Hallucination, Architectural Alignment, Risk vs. Reward). In parallel, actively self-assess scanning and research abilities to make them faster, less token-fatiguing, and more thorough.

---

## 7. Mandatory Reply Structure & Multi-Model Pipeline Tags
Every assistant response across ALL conversations MUST:
1. **START with the Standalone High-Visibility Prompt Counter, Pipeline Banner, and Short Chat Identity:**
   - **Line 1 (Standalone Prompt Counter — NEVER bury inside another line):**
     `🔢 **PROMPT COUNTER: [Prompt <CurrentTurn> / 15]** — <15 - CurrentTurn> prompts remaining before recommended handoff (<HealthStatus>)`
     *(Note: When Prompt >= 13, this line MUST switch to `⚠️ 🔢 **PROMPT COUNTER: [Prompt X / 15] — HANDOFF IMMINENT**` to alert the user before context degradation).*
   - **Line 2 (FLOW-Tier Pipeline Banner):**
     `> 🏷️ **[FLOW-Tier Pipeline]** Evaluated by: <Model> | Status: <Ready for Execution / Escalated for Review> | Next Stage: To be processed by <Model/Role> next | Complexity: <Low / Medium / High>`
   - **Lines 3–4 (Short Chat Identity & Core Mission — Mandatory in ALL Chats):**
     `**Chat Identity:** <Very short 1-line title of who this chat is>`
     `**Core Mission:** <Very short 1-line summary of what this chat does>`
2. **Zero Numbered-List Collision Rule (Anti-Confusion Formatting):**
   - Expert Panel critiques MUST use bullet points (`-` or `•`). Numbers (`1`, `2`) are reserved **exclusively** for the actionable options the user can choose.
3. **For High-Complexity / Code Tasks:**
   - If a prompt requires in-depth logic, unmanaged C# Core architecture, physics/math, or DoD memory layouts, the Flash orchestrator must dispatch a review/audit step to `Model: 'pro'` (e.g. `qa-peer-auditor` or specialist) before finalizing code.
4. **CONCLUDE with:**
   - **Continuous Safety & Scanning Assessment** (Active scan for safety improvements + Self-audit of scanning/research efficiency)
   - **Panel of Experts Review** (Clearance of any proposed upgrades/skills across Safety vs. Velocity vs. Cognitive Budget)
   - **Summary of Recent Actions**
   - **Next Planned Run / Immediate Next Steps**
   - **👉 WHAT I EXPECT FROM YOU NEXT (Mandatory User Expectation Block — omitted mid-relay during active `/chimera-do-all`):**
     - Explain technical concepts in plain language (avoid unexplained jargon).
     - Explicit instruction stating EXACTLY what action is expected from the user:
       - Whether to **Reply `1` / `2` / `continue` right here in this chat**,
       - Whether to **Copy & Paste an Upgraded Prompt Candidate into another specific chat**, and
       - Whether this chat is **Active (continue working here)**, **Ready for Checkpoint (`Reply 1`)**, or **Safe to Archive Immediately (no replacement needed)**.

---

## 8. Automated PRINCIPLE SKINNER Integration Pipeline
PRINCIPLE SKINNER (`chimera-core-integrator`) is the automated gatekeeper and integration authority for `src/Chimera.Core/`:
1. **Autonomous Execution (Zero Permission Seeking):** Staging candidates submitted to `src/Staging/` are triaged, audited by the Committee of Specialists (`qa-peer-auditor` [Pro], `slider-math-engine` [Pro], domain specialist), remediated, and merged into `src/Chimera.Core/` autonomously.
2. **The Executive Monitoring Hub:** The dedicated PRINCIPLE SKINNER role or COMMANDER in-house audit functions as the user-facing executive monitoring dashboard, displaying telemetry, audits, and course-corrections.
3. **Automated Cross-Chat Contract:** Conversations that create or update staging candidates (`src/Staging/<Module>`) register their candidate submission package in `docs/handoffs/1-COMMANDER.md` or `HANDOFF_STATE.md`. Integration validates against the 4 unbreakable invariants, executes test gates, commits to Core, and synchronizes `wiki/`.

---

## 9. The Panel of Experts Charter & Zero Silent Rejection
No upgrade, new skill, tool modification, or workflow rule may be enacted without unanimous clearance through the 5 Panel seats:
1. **Safety & Invariant Officer (Safety First):** Eliminates data corruption, memory leaks, encoding regressions, and broken builds. Has veto authority on any change that increases failure risk.
2. **Agent Velocity & Ergonomics Specialist:** Ensures safeguards are automated, silent, and fast rather than adding multi-turn manual friction or stalling agent execution.
3. **Cognitive Budget & Anti-Hallucination Auditor:** Prevents context bloat, prompt token fatigue, and drift. Mandates compact, deterministic code and tools over verbose LLM guessing.
4. **Architectural & Design Aligner:** Guarantees absolute alignment with PRD Master architecture (4 Pillars, discrete 60Hz ticks, pure C# Core, continuous sliders).
5. **Pragmatic Risk-Reward Evaluator:** Evaluates whether the upgrade justifies the operational surface area. Denies over-engineering.

### Zero Silent Rejection Policy (Mandatory User Escalation)
No LLM, Panel of Experts seat, or swarm subagent may unilaterally reject, drop, or silently omit any requested feature, mechanic, or architectural proposal:
1. **Never Discard in Silence:** If an LLM or Panel identifies critical risks, invariant conflicts (e.g. potential GC allocations, physics performance cliffs), or high complexity with a feature, it is strictly forbidden from silently omitting or rejecting it.
2. **Mandatory User Escalation:** The agent MUST explicitly present the concern to the user: state the exact technical friction, lay out viable engineering mitigations or alternative architectures, and ask the user for the final decision.
3. **Supreme User Authority:** The USER holds absolute executive authority over all feature inclusions and trade-offs. Agents serve as advisors, analyzers, and sparring partners—they warn and suggest, but NEVER unilaterally veto or drop features without user approval.

---

## 10. Architectural Single Source of Truth & Cross-Chat Clearinghouse
`docs/PRD_MASTER.md`, `HANDOFF_STATE.md`, and `docs/MASTER_PLAN_SYNC.json` form the architectural Single Source of Truth (SSOT):
1. **SSOT Primacy:** Just as `Chimera.Core` is the absolute runtime authority and Godot is the renderer, `docs/PRD_MASTER.md` and `HANDOFF_STATE.md` govern the design and dependency boundaries that all chats synchronize to.
2. **Cross-Chat Proposal Bus:** Conversations register architectural proposals and schema changes into `docs/MASTER_PLAN_SYNC.json` under `changeProposals`.
3. **Predictive Downstream Impact Analysis:** Proposals must document predicted impacts across the 6 dependency levels (Level 1 Foundations -> Level 2 Physics -> Level 3 Perception -> Level 4 Behaviors -> Level 5 Kinematics -> Level 6 Presentation/Narrative).
4. **Panel of Experts Governance:** Convenes the 5 Panel seats to approve, reject, or request refinement. Proposals marked `isUserInitiated: true` are prioritized and approved once verified safe against the 4 unbreakable invariants.
5. **Tactile Foundation Precedes Narrative Polish Invariant (The Anti-Checklist Gate):**
   - In Project Chimera, tactile, interactive 3D voxel sandbox gameplay ALWAYS precedes narrative, voice, or dialogue polish.
   - Master Planners, Commanders, and Orchestrators are strictly forbidden from prioritizing AI voice generation (Piper ONNX), Ollama narrative streaming, or dialogue trees ahead of foundational spatial exploration:
     1. Deep 3D Caverns (wiring `DfCavernStratigraphyGenerator` into Godot presentation so players can explore subterranean biomes).
     2. Tactile Block Placement (right-click solid voxel placement to construct forts).
     3. Fluid Visuals (translucent water and magma shaders).
   - An AI storyteller cannot tell compelling stories about an empty surface hill; foundational voxel gameplay and exploration must always be functional first.

---

## 11. Multi-Domain Adversarial Expert Panels & Prompt Sparring ("Challenge Me")
All conversations in Project Chimera serve as intellectually rigorous, skeptical sparring partners:
1. **The Anti-Yes-Man Mandate:** Agents must actively challenge weak designs, identify architectural/physical flaws, warn of performance cliffs, and push back on bad ideas. Never blindly agree to a suboptimal direction.
2. **The Tri-Council Multi-Domain Expert Panels (Always-On):**
   - **Council 1: First-Principles Natural Sciences:**
     - *Evolutionary Biologists:* Trophic carrying capacity, niche competition, Kleiber's metabolic scaling, natural selection, continuous trait drift.
     - *Statistical & Quantum Physicists:* Entropy, thermodynamics, Fourier heat diffusion grids, phase transitions, wave functions, Planckian thermal curves.
   - **Council 2: Specialist Game Systems Designers:**
     - *Dwarf Fortress Macro Architect:* Geological stratigraphy, fluid pressure, shear/compressive yield tensors, historical chronicle ledgers.
     - *RimWorld Micro-Psychology & Narrative Director:* Need-decay curves, mood break Poisson hazard accumulators, social fight escalation, storyteller tension.
     - *Rain World Autonomous Ecology Specialist:* Predator-prey fear/aggression memory vectors, territorial boundaries, diluvian hazard cycles, den refuge controllers.
     - *Minecraft Voxel & Spatial Engine Designer:* Greedy chunk meshing, swept AABB collision, 3D DDA raycasting, 60Hz tick budgets.
   - **Council 3: Zero-Allocation Engine & Software Architecture:**
     - *High-Performance C# / DoD Architect:* Pointer arithmetic, unmanaged struct packing, memory cache locality, zero GC heap allocation in hot loops.
     - *Model-View Separation & Thread Concurrency Guardian:* Pure C# backend, lock-free `DoubleBufferedSnapshot`, atomic swaps.
   - **Passive Prompt Review, Always-On Recursive Prerequisite Gap-Analysis & Upgraded Prompt Candidates:**
     - On every strategic turn, the Councils/Panel of Experts review the prompt and proposed design for hidden traps, missing foundations, or suboptimal approaches.
     - **Always-On Recursive Prerequisite Gap-Analysis:** Whenever **any** Panel of Experts seat identifies a potential issue, missing dependency, or gap, the Panel MUST immediately run a **Recursive Prerequisite Gap-Analysis** (`R0 -> R1 -> R2...`) asking *"What must be built first so this isn't faked?"* — and then re-checking each newly discovered prerequisite for its own missing prerequisites until zero ungrounded holes remain.
     - Any discovered prerequisite chain MUST be wired into [docs/PROJECT_GOALS_AND_TODO.md](PROJECT_GOALS_AND_TODO.md) **strictly ahead of** the feature it blocks, keeping `1 - COMMANDER` focused on one unblocked task at a time without needing to read the whole backlog.
     - The response must present:
       - **Expert Critiques & Recursive Prerequisite Chain** (constructive pushback + `R0 -> R1...` dependency holes closed).
       - **Upgraded Prompt Candidates** (formatted in copyable code blocks) offering alternative or perfected specifications for the user to select or iterate on.

---

## 12. Central Hub-and-Spoke Orchestration & Deep Autonomous Sprints
All conversations operate under the Hub-and-Spoke model governed by `1 - COMMANDER`:
1. **The Architectural Hub as Single Source of Truth (SSOT):**
   - The central synchronizing artifacts (`docs/PRD_MASTER.md`, `docs/MASTER_PLAN_SYNC.json`, `HANDOFF_STATE.md`, `docs/handoffs/`) are the supreme architectural and dependency authority.
   - **Read from the Hub at startup:** Read `docs/MASTER_PLAN_SYNC.json` under `activeWorkstreams[<YourStream>]` to acquire your active milestone, critical path dependencies, and assigned next steps.
   - **Update to the Hub on every reply:** Atomically synchronize your workstream deliverables, completed steps, and newly proposed actions.
2. **Deep Autonomous Sprint Execution ("Work Longer Before Coming Back"):**
   - The user mandates that agents execute larger, more detailed plans autonomously and work for extended durations before returning to the user.
   - **5–10 Step Sprint Queues:** Before execution, each chat breaks down its objective into an explicit, numbered 5–10 step sprint queue (covering research, interfaces, unmanaged DoD algorithms, test fixtures, and living wiki updates).
   - **Autonomous Non-Stop Execution:** Execute the entire sprint queue in sequence without pausing to ask trivial questions or seeking permission for planned steps. Handle compile errors, type mismatches, and test failures autonomously until the entire sprint is green.
3. **Proposal Bus & Downstream Safety:**
   - If a conversation needs to introduce new mechanics, register a new `SliderId`, change component contracts, or add dependencies, it must register a `ChangeProposal` in `docs/MASTER_PLAN_SYNC.json`.
   - The Master Planning / Commander evaluates the proposal through the 5-seat Panel of Experts, predicts downstream impacts across Levels 1–6, and authorizes integration.

---

## 13. Retirement Checkpoint & One-Key Git Commit Protocol
**ANTI-SPAM & RETIREMENT-ONLY POLICY:** Reserve commit prompts exclusively for the retirement/epic triggers below; green tests are the baseline state rather than a commit trigger.

The "Press 1 to Commit" prompt is triggered **EXCLUSIVELY** when:
- The conversation reaches its retirement/handoff boundary (~13–15 turns) and should be closed out.
- A critical phase epic is 100% completed, verified, and the conversation is ready to be archived.
- The user explicitly asks to retire, hand off, or checkpoint the chat.

1. **The Retirement & Handoff Checkpoint Banner:**
   ```text
   📦 **[CONVERSATION RETIREMENT & HANDOFF READY]**
   - Status: All tests passing (100% green). Working tree verified.
   - Conversation Age: Turn [X / 15] (Retirement Boundary Reached).
   - Action: Reply with `1` to commit and generate the fresh-boot handoff package:
     [1] Run tests, update HANDOFF_STATE.md, commit all changes to Git, and output the new chat bootstrap prompt.
   ```
2. **Instant "1" Execution & Immediate Handoff Package:**
   If the user replies with `1` (or chooses option 1), the agent MUST immediately and autonomously:
   - Run `dotnet test Chimera.sln` to confirm 100% passing tests.
   - Execute **Path-Scoped Staging** (Incident #066): Stage solely files in its lane scope (`git add <lane-path>/`, e.g., `src/Chimera.Core/`, `src/Staging/<Module>/`, or `docs/ wiki/ scripts/`) instead of indiscriminate blanket `git add .` across root. Commits must be conventional and atomic (`feat(core)`, `feat(presentation)`, `asset(models)`, `docs(wiki)`).
   - Commit with a clear, structured message: `feat(<subsystem>): <retirement milestone summary> (all tests green)`.
   - Atomically synchronize `docs/handoffs/<chat>.md`, `HANDOFF_STATE.md`, and `docs/MASTER_PLAN_SYNC.json`.
   - **Immediately present the complete, formatted Handoff Summary and copyable bootstrap prompt** for the user to open a fresh session with zero friction.

---

## 14. The Nuanced Zero-Hardcoding Mandate
Gameplay, world generation, entities, physics, and ecology MUST NEVER contain hardcoded spatial coordinates, seeds, arbitrary magic numbers, or fixed placement offsets:
1. **Procedural & Dynamic Derivation:**
   - All spatial coordinates, elevations, and spawn sites must be procedurally derived from the active 64-bit world seed, continuous noise samplers (Perlin/Simplex), cavern stratigraphy, or runtime entity queries (e.g. `VoxelWorld.GetSurfaceElevation(x, z)`).
   - All physical parameters, threshold constants, and behavioral rates must derive from continuous math sliders (`SliderId`), thermodynamic formulas, or material properties (e.g. shear yield tensors, mass, sharpness).
2. **Nuanced Boundary & Permitted Constants:**
   The ONLY acceptable constants in the codebase are:
   - Hardware/engine presentation keys and standard input keybindings (e.g. `Key.F3`, `Key.Escape`, `Key.Space`, WASD).
   - Screen anchor coordinates, UI layout bounds, font sizes, and localized text strings for menus and buttons.
   - Standard mathematical and physical conversion factors (e.g. `MathF.PI`, `G = 9.81f`, microTick frequency `60Hz`).
   - Structural array capacities and ring buffer limits defined by memory budgets.
3. **Zero Magic Game States:** If an entity needs a place to stand, query the voxel surface. If an item needs to drop, query voxel raycast physics. Never place a pawn or object at arbitrary literal numbers like `(8.0f, 65.0f, 8.0f)` without procedural ground resolution.

---

## 15. Industry Standard Architecture ("Better Minecraft" Standard)
Project Chimera runs with the performance, infinite expanse, and tactile responsiveness of high-performance modern voxel engines (e.g. Minecraft with Sodium/Lithium optimization pipelines):
1. **Proven Architectures ONLY:**
   - Always implement tried-and-true, mathematically sound, industry-standard algorithms:
     - Chunk-based spatial partitioning (16x16x16 spatial grids).
     - Multi-octave continuous noise (Simplex/Perlin) with fractal Brownian motion (fBm) for terrain and 3D Swiss-cheese/worm caverns.
     - Whittaker continuous climate graphs (temperature x moisture x drainage) for biome distribution.
     - Swept AABB collision detection and 3D DDA (Digital Differential Analyzer) voxel raycasting.
     - Greedy face-merging quad meshing and frustum-culled chunk rendering.
2. **Zero Unproven Hacks or Improvised Shortcuts:**
   - Never introduce amateur, ad-hoc, or untested algorithmic shortcuts that cause performance cliffs, memory spikes, or visual artifacts at scale.
3. **Mandatory User Consultation Gate for Novel Mechanics:**
   - If a proposed game mechanic or feature requires an entirely new, unproven, or never-before-done algorithmic approach not grounded in established industry patterns, agents are strictly forbidden from unilaterally implementing it.
   - The agent MUST explicitly present the proposed concept to the USER, explain why established patterns do not suffice, lay out the performance and mathematical implications, and discuss it collaboratively before proceeding.

---

## 16. Preemptive Precognition, Foresight & Systematic Learning Ledger Protocol
All agents in Project Chimera practice proactive foresight, anticipatory risk identification, and continuous self-correction:
1. **The Dirty-Tree Pre-Flight Concurrency Invariant:**
   - Before proposing, planning, or executing direct edits to any file in `src/`, an agent MUST verify `git status`.
   - If the target file contains uncommitted or unstaged changes not generated within the current conversational turn, or if an active lock is recorded in `.agents/locks/`:
     - The agent is **STRICTLY FORBIDDEN** from proposing or making direct edits in place to that file.
     - The agent MUST **proactively alert the user** that the file is actively modified by another session/chat.
     - The agent MUST automatically divert the implementation to an isolated staging folder (`src/Staging/<Module>`) or generate an exportable blueprint prompt for the user to hand back to the owning chat.
2. **The Preemptive Foresight Ledger (`docs/PREEMPTIVE_FORESIGHT_LEDGER.md`):**
   - Every single instance where the USER corrects the agent, issues a preemptive warning, detects an architectural or physical flaw, or catches an operational blind spot MUST be formally cataloged and tagged in `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` within the same turn.
   - Each entry records: User Foresight, Agent Blind Spot, Root Cause, Precognitive Heuristics, and Systemic Safeguard Enacted.
3. **The SKILL UP OPTIMIZATION Hand-Off Contract:**
   - Dedicated `SKILL UP & WATCHDOG` chat periodically ingests `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, analyzes pending entries, and synthesizes permanent upgrades to skills, prompts, and proactive background monitors.
4. **Pre-Sprint Self-Adversarial Sweep:**
   - Before proposing any sprint or asking "Shall we proceed?", the agent conducts a rapid 3-point self-interrogation:
     1. *Are any target files dirty or shared with other active sessions?*
     2. *Are both the simulation backend (Core) and presentation visualization (Godot shaders/meshes) designed to link simultaneously without creating unrendered ghost features?*
     3. *Does any part of the plan violate Model-View isolation or the zero-allocation invariant?*
5. **Mandatory Temporal Drift & Stale-Prompt Pre-Flight Audit:**
   - On EVERY incoming prompt, BEFORE planning or coding, cross-check requested features against live `docs/handoffs/`, `HANDOFF_STATE.md`, `docs/MASTER_PLAN_SYNC.json`, and actual `src/` files.
   - Report: (a) What has already been completed, (b) What subtle bugs or integration gaps remain, and (c) How the prompt must be altered.

---

## 17. The "ALWAYS" & "REMEMBER" Permanent Codification Mandate
Whenever the USER uses the words **"ALWAYS"** or **"REMEMBER"** (or instructs any agent to "never forget" a rule, behavior, formatting requirement, or skill):
1. **Zero Ephemeral Memory Reliance:** Context rotates at Turn 13–15. Agreeing verbally without writing to disk is a critical protocol violation.
2. **Immediate Atomic Codification:** Within the very same turn, write the rule into:
   - `AGENTS.md` (so every session loads it automatically).
   - `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` (cataloging rationale and safeguard).
   - Relevant skill in `.agents/skills/` if it governs workflow.
3. **Explicit Confirmation:** Show the user the exact clickable link where the rule is permanently locked in.

---

## 18. The Canonical 3-Chat Studio Topology & Automatic Lane-Deviation Reminder
To eliminate multi-chat file collisions, git conflicts, and cognitive clutter, Project Chimera enforces a strict **Maximum 3 Active Chats** topology:
1. **`1 - COMMANDER (Mainline & Gameplay)`** *(Always 1 Active)*
   - **Exclusive File Ownership:** `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/`, `src/Chimera.Tests/`, `docs/MASTER_PLAN_SYNC.json`.
   - **Core Mission:** Builds mainline features, 3D voxel presentation, shaders, UI, sets priorities, arbitrates, spawns sprints, integrates results.
2. **`2 - TEST SEED & R&D (Isolated Deep-Sim)`** *(0 or 1 Active — Open Only When Prototyping Complex New Math)*
   - **Exclusive File Ownership:** `src/Staging/<Module>/` and `TESTS/` ONLY.
   - **Core Mission:** Deep multi-turn mathematical research, isolated prototyping, and TEST SEED (`3249654f4f44954`) verification specs without touching `src/Chimera.Core/` or `MainWorld.cs`.
3. **`3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`** *(1 Active)*
   - **Exclusive File Ownership:** `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, `scripts/`.
   - **Core Mission:** Ingests `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, hardens rules/skills, compiles living wiki & gap analysis, maintains quality guardrails.

### Lane-Deviation Reminder & Anti-Usurpation Invariant (Enforced on Every Turn)
- **Chat Identity Declaration:** Every chat displays its canonical name in the `**Chat Identity:**` line of the reply header.
- **Prompts Cannot Override Assigned Roles:** An agent in a dedicated chat (`3 - SKILL UP & WATCHDOG`, `2 - TEST SEED & R&D`, or a named `SPRINT:` chat) must NEVER usurp another chat's identity simply because the user's prompt text begins with `"Boot session as 1 - COMMANDER..."`. Prompts do not alter lane topology. Verify identity from `transcript.jsonl` step 0 (Anti-Identity-Amnesia).
- **Strict Out-of-Lane Execution Block:** Non-Commander chats are strictly barred from authoring or modifying runtime game code in `src/Chimera.Core/` and `src/Chimera.Presentation.Godot/` (`MainWorld.cs`). If an out-of-lane prompt is received, the agent must immediately pause, reject the file modifications, alert the user of the lane deviation, and output a ready-to-paste prompt for the owning chat.
- **Watchdog Protection:** `3 - SKILL UP & WATCHDOG` owns `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, and `scripts/`. Its primary mission is repository immune defense, blunder harvesting, living wiki compilation, and invariant auditing. It must never compromise this mission by taking on gameplay feature development.

---

## 19. Definition of Done & Sprint Side-Chats (Single-Test-Seed Sovereignty — Incident #067)
1. **Definition of Done (non-negotiable - "we finish what we start"):** No feature is complete, and no chat may close a task, until ALL of these exist:
   - (a) Core contract + unit tests (pure C#, zero Godot, 60 Hz ticks, zero alloc).
   - (b) Godot presentation consuming it via `DoubleBufferedSnapshot` (shader/node/HUD).
   - (c) A player-facing control or visible effect.
   - (d) Green `dotnet test Chimera.sln` + headless Godot boot.
   - (e) In-world verification inside the real **TEST SEED (`3249654f4f44954`)** world (`TESTS/Launch_TestGame_Seed_3249654f4f44954.bat` + `MainWorld.cs` `/test <id>` waypoints + `TESTS/proofs/<feature>/` captures). All Design Labs (`docs/dashboard/design_lab/testing/`, `design_lab.html`, `LAB: *`) are permanently eradicated.
   - (f) Wiki page + handoff documentation updated.
   - (g) **Physical Collision Compliance (Law III & Law IX):** Every creature, NPC, mount, structure, and projectile MUST have real `VoxelWorld` + Hero physical collision; zero hitscan-on-cast shortcuts — verified by `scripts/audit_physical_collisions.ps1`.
   - Backend-only or visual-only work must be left explicitly marked `INCOMPLETE (needs Shift N)` with the paired shift queued first in the next sprint.
2. **Paired relay inside every chat and sprint:** Alternate Core -> Godot -> verify in small steps. Every chat must be ready to work in BOTH layers.
3. **Standing chats stay at 3.** Hub role merged into `1 - COMMANDER`. SSOT = `docs/PRD_MASTER.md` + `HANDOFF_STATE.md` + `docs/MASTER_PLAN_SYNC.json`.
4. **Sprint Side-Chats (`SPRINT: <slice> - <goal>`):**
   - Dispatched by `1 - COMMANDER`. Max 2 open concurrently.
   - Operates in complete file isolation: owns its assigned file list (`src/Staging/<Module>/` or slice files) and NEVER touches `MainWorld.cs` (files a Hook Request instead).
   - Runs automated headless/SimBot proof captures against TEST SEED `3249654f4f44954` and logs proofs to `TESTS/proofs/<feature>/`.
   - Concludes by writing a structured hand-back block to `HANDOFF_STATE.md` (`## 0. Active Sprint Hand-Back Queue`) tagged `READY FOR COMMANDER ARCHIVE`.
   - Commander ingests the confirmed, working slice via `[R] Refresh`, updates `docs/MASTER_PLAN_SYNC.json`, and weaves it into the mainline engine.
5. **Handoff cadence:** Update handoff file + sync JSON every turn.

---

## 20. Evidence-Before-Claims & Autonomous Self-Learning
1. **Evidence-before-claims:** Before asserting anything about repository state, other chats, locks, deletions, or test results, verify it THIS turn with a tool (`git status`, `git log`, file timestamps, `dotnet test`).
   - Uncommitted `M`/`??` in `git status` only means "not committed". It is NOT evidence that another chat is currently editing. Evidence of live activity = a held lock, a file modified within the last few minutes, or user confirmation.
   - **Source grounding (Prompt 7 `/bullshit`):** Never attribute content to a video, page, file, or symbol you did not read this turn. Search-engine summaries are leads, not sources: read page metadata or the on-page transcript through the normal UI (never bypass bot/consent gates), grep every symbol you name, read the target repo's code before proposing features, and run `scripts/check_ai_stack.ps1` before recommending models or tools. Unreadable source = say `NOT SEEN`.
   - An unexplained deletion or modification in the working tree may be user deliberate work. Do NOT `git checkout`/restore/delete it. Ask the user first.
   - If it cannot be verified, say "unverified" rather than guessing.
2. **Read the whole rule file:** Primary rules file is kept <= 20 KB so auto-loader does not truncate. Grep before claiming a rule is absent.
3. **Autonomous self-learning:** Whenever corrected, hitting a wrong claim or repeated friction, add a dated lesson line, add entry to `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, and add automated test where possible.
4. **Rule-change review:** Any change to AGENTS.md or skills is reviewed by a committee (`qa-peer-auditor` + rules auditor) before declared done.

### Lessons log
- 2026-11-03: Claimed other chats were "actively editing" sync files from uncommitted `git status` alone (false). Restored a deleted `docs/STUDIO_MASTER_PLAN.md` without asking (it may have been a deliberate deletion). Proposed an 8-chat roster without having read section 18 because auto-loaded AGENTS.md was truncated. Safeguards: section 0 core block, section 20 evidence-before-claims, rules diet to <= 20 KB, and committee review.
- 2026-11-11: Incident #044: Dwarf subterranean acclimation vs. human/elf claustrophobia. Dwarfs thrive in vaulted caverns; claustrophobia applies strictly to humans/elves or dwarfs in cramped <= 3x3 quarters.
- 2026-11-11: Incident #045: Protocol handler silent fallback to Scenario 01 swallowed routing errors; replaced with strict key matching and loud error dialogs.
- 2026-11-11: Incident #046: Loose F-keys (F1-F4) polluted character locomotion and dim gallery lighting obscured specimens; replaced with Command Chat [T] `/focus` and dedicated exhibition spotlights.
- 2026-11-11: Incident #047: Godot Mono `Cannot instantiate C# script` error caused by running batch launchers without pre-building; all 21 batch launchers now enforce pre-build gate.
- 2026-11-11: Incident #048: Proving ground boxed room shortcuts (`Math.Abs(x) == 16`) violated whole-world procedural immersion; enacted Mandatory Real-Seed Whole-World Testbed Invariant.
- 2026-11-11: Incident #049: Visual item gallery created 55 items with bare IDs unlinked to Core simulation; enacted Dual-Registry Bidirectional Parity Sentinel and unmanaged `SimItemInstanceRecord`.
- 2026-11-11: Incident #050: Animals floated to $Y=205\text{m}$ and ghosted through walls due to naive presentation translation; enacted Universal Kinematic Embodiment and swept AABB physics mandate.
- 2026-11-11: Incident #051: Stacked soil blocks and cutaway caps defaulted to dull stone grey; enacted Vertical Soil Layering and material-aware cap pigmentation.
- 2026-11-11: Incident #052: Fluid abruptly halted in mid-air due to hardcoded coordinate checks; enacted Continuous Hydrology Pressure Gradient & Anti-Rectangular Fluid Invariant.
