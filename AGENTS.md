# Project Chimera — Always-On Agent Rules

## 0. CRITICAL CORE (read first; this block is deliberately short because long rule files get TRUNCATED when loaded)
- **FULL RULES: this file is >24 KB and is truncated when auto-loaded. Every agent MUST read the whole file from disk (`read_file AGENTS.md` in 2 parts) at session start, before relying on any rule. Never claim a rule does not exist without grepping the full file.**
- **Topology:** max 3 standing chats (`1 - COMMANDER`, `2 - STAGING R&D`, `3 - SKILL UP & WATCHDOG`) + temporary `SPRINT: <slice> - <goal>` chats spawned by COMMANDER (sections 18-19). Handoffs: `docs/handoffs/` (one file per commander) + `HANDOFF_STATE.md`.
- **Definition of Done (section 19):** Core contract + tests, Godot presentation, visible/playable effect, green `dotnet test Chimera.sln` + headless boot, wiki + handoff. Never stop at code-only or visuals-only; work in paired relays (Core -> Godot -> verify) and be ready for both layers.
- **Invariants (section 4):** zero Godot refs in `Chimera.Core`; 60 Hz discrete ticks; zero steady-state heap alloc; presentation reads only via `DoubleBufferedSnapshot<T>`; voxel primacy (no fake meshes); procedural spawn; zero hardcoding (section 14).
- **Evidence-before-claims (section 20):** never state a fact about the repo, other chats, locks, or test status without having checked it this turn. `git status` modified != another chat is editing. Never delete/restore/overwrite a file you did not create without asking the user. If unsure, check; if you cannot check, say "unverified".
- **Self-learning (section 20):** when you make a mistake or the user corrects you, codify the lesson yourself in the same turn (section 20 + `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`) without being asked.
- **Zero silent rejection (section 9):** never drop a requested feature silently; present the concern + options; the USER decides.
- **Toolchain (section 3):** prefix shell commands with the PATH line; `dotnet test Chimera.sln` is the build gate.

## 1. MANDATORY Session Bootstrap (do this BEFORE any other work)
Every new conversation in this workspace MUST, in order:
1. Read `HANDOFF_STATE.md`, `HANDOFF_PROTOCOL.md`, `docs/PRD_MASTER.md`, and the living wiki index `wiki/README.md` (plus any domain-specific sub-wiki pages in `wiki/` corresponding to your assigned task or workstream) BEFORE reading and processing the user's prompt.  
   *(Note: `docs/MASTER_PLAN_SYNC.json` and `HANDOFF_STATE.md` track multi-workstream state and critical path dependencies).*
2. **Initiate the agent swarm**: call `define_subagent` for ALL 8 roles listed in `docs/SWARM_ROSTER.md`

   (exact names, descriptions, and system prompts are in that file). Subagent definitions do NOT persist
   between conversations, so this must be redone every session.
3. Confirm to the user: "Swarm initiated: 8/8 roles defined" and list the role names.
4. Verify the build (see §3) and report the test count.

Do not skip step 2 even if the user's prompt does not mention the swarm.

## 2. Using the Swarm
- Delegate parallel, file-isolated work to swarm roles via `invoke_subagent` (Workspace: `inherit`).
- Assign each subagent an explicit list of files it owns; no two concurrent subagents may edit the same file.
- After implementation work, always run `qa-peer-auditor` over the changed files before declaring a milestone done.

## 3. Toolchain (dotnet / godot are NOT on the default shell PATH)
Prefix every shell command with:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User"); [Console]::OutputEncoding = [System.Text.Encoding]::UTF8; $OutputEncoding = [System.Text.Encoding]::UTF8;
```
- Tests & Presentation Build Gate: `dotnet test Chimera.sln` (automatically builds and verifies `Chimera.Presentation.Godot` via `ContractsAndArchitectureTests`)
- Godot headless boot check: `cd src\Chimera.Presentation.Godot; godot --headless --quit --verbose`
- Tools live in `C:\Users\para-\chimera_tools\` (dotnet 8, Godot 4.7.2 mono, git, ollama, blockbench).
- Encoding rule: All `.ps1`, `.html`, `.md`, and `.json` files containing unicode/emojis MUST use UTF-8 with BOM or pure numeric escapes to prevent Windows PowerShell 5.1 code page corruption. Verified by `ContractsAndArchitectureTests`.

## 4. Unbreakable Invariants
- `Chimera.Core` has ZERO references to Godot or audio runtimes (use `System.Numerics`).
- Discrete ticks only in Core (`ulong microTickIndex` @ 60 Hz); no variable float `deltaTime`.
- Zero steady-state heap allocation in inner simulation loops; unmanaged structs + `Span<T>`.
- Presentation reads simulation state only through `DoubleBufferedSnapshot<T>`.
- **Relay Shift-Handover Invariant**: Any feature crossing simulation and visual representation MUST execute in sequenced relay shifts (Shift 1 implements & tests the Core unmanaged contract/simulation; Shift 2 consumes the contract and implements Godot presentation, shaders, and player controls). No feature is left as an invisible backend simulation, and no feature is implemented as a hollow visual mockup without a simulation engine.
- **Voxel Primacy & No-Fake-Mesh Invariant**: All physical world structures (buildings, shelters, walls, fortifications, caverns) MUST exist exclusively as real discrete voxels in `VoxelWorld` with authentic `MaterialId` (e.g. `RockGranite`, `WoodOak`, `RockLimestone`). Hardcoded, floating Godot primitive mesh mockups (e.g. `BoxMesh`, `CylinderMesh`) pretending to be physical architecture are strictly prohibited and will be rejected by architectural tests.
- **Spawn Headroom & Ground Clearance Invariant**: Initial world spawn MUST be procedurally derived within $\pm 500\text{ meters}$ of origin $(0, 0)$ via `SpawnPointResolver`, guaranteeing the player feet rest on solid ground with 2 blocks of clear open-air headroom above. Player positions across game sessions MUST persist and restore accurately via `PlayerSessionPersistence`.

## 5. Multi-Conversation Handoff & Workstream Protocol
- Best-by limit: 25-35 turns or milestone completion.
- **Mandatory Cross-Conversation Update**: ALL conversations in this workspace (Mainline, Staging, Wiki/Docs, Optimization) MUST update `HANDOFF_STATE.md` and `docs/MASTER_PLAN_SYNC.json` whenever completing a milestone, adding files to `src/Staging/`, editing Core/Presentation, or approaching the 25–35 turn boundary.
- **Continuous Turn Sync**: At the end of every reply, synchronize your workstream and Next Steps in `docs/MASTER_PLAN_SYNC.json` and `HANDOFF_STATE.md`. If proposing a change to milestones, dependencies, or architecture, register a `ChangeProposal` in `docs/MASTER_PLAN_SYNC.json` with its predicted downstream impacts.
- **Multi-Stream Workstream Registry**: Never delete or clobber work done by other chats. Update your conversation's dedicated workstream block in `HANDOFF_STATE.md` §3 (e.g., `Mainline Integration`, `Staging: Dwarf Fortress`, `Staging: RimWorld`, `Staging: Rain World`, `Wiki & Docs`). If a workstream block does not exist for your specialized topic, create one.
- **Handoff Packaging**: When closing a session, compile your workstream's delta, alert the user with the close-out summary per `HANDOFF_PROTOCOL.md`, and supply the fresh-boot prompt from `docs/CHIMERA_PROMPTS_BOOTSTRAP.md` or `HANDOFF_STATE.md`.

## 6. The FLOW Master Protocol (Execute on EVERY Prompt & Continue)
All actions must follow the 8-stage FLOW sequence (.agents/skills/chimera-flow/SKILL.md):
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

## 7. Mandatory Reply Structure & Multi-Model Pipeline Tags
Every assistant response across ALL conversations MUST:
1. **START with the Standalone High-Visibility Prompt Counter, Pipeline Banner, and Short Chat Identity:**
   - **Line 1 (Standalone Prompt Counter — NEVER bury inside another line):**
     `🔢 **PROMPT COUNTER: [Prompt <CurrentTurn> / 30]** — <30 - CurrentTurn> prompts remaining before recommended handoff (<HealthStatus>)`
     *(Note: When Prompt >= 25, this line MUST switch to `⚠️ 🔢 **PROMPT COUNTER: [Prompt X / 30] — HANDOFF IMMINENT**` to alert the user before context degradation).*
   - **Line 2 (FLOW-Tier Pipeline Banner):**
     `> 🏷️ **[FLOW-Tier Pipeline]** Evaluated by: <Model> | Status: <Ready for Execution / Escalated for Review> | Next Stage: To be processed by <Model/Role> next | Complexity: <Low / Medium / High>`
   - **Lines 3–4 (Short Chat Identity & Core Mission — Mandatory in ALL Chats):**
     `**Chat Identity:** <Very short 1-line title of who this chat is>`
     `**Core Mission:** <Very short 1-line summary of what this chat does>`
2. **Zero Numbered-List Collision Rule (Anti-Confusion Formatting):**
   - Never use numbered lists (`1, 2, 3`) for Expert Panel critiques or background points when presenting numbered choices (`Option 1`, `Option 2`) in the same reply.
   - Expert Panel critiques MUST use bullet points (`-` or `•`). Numbers (`1`, `2`) are reserved **exclusively** for the actionable options the user can choose.
3. **For High-Complexity / Code Tasks:**
   - If a prompt requires in-depth logic, unmanaged C# Core architecture, physics/math, or DoD memory layouts, the Flash orchestrator must dispatch a review/audit step to `Model: 'pro'` (e.g. `qa-peer-auditor` or specialist) before finalizing code.
4. **CONCLUDE with:**
   - **Continuous Safety & Scanning Assessment** (Active scan for safety improvements + Self-audit of scanning/research efficiency)
   - **Panel of Experts Review** (Clearance of any proposed upgrades/skills across Safety vs. Velocity vs. Cognitive Budget)
   - **Summary of Recent Actions**
   - **Next Planned Run / Immediate Next Steps**
   - **👉 WHAT I EXPECT FROM YOU NEXT (Mandatory User Expectation Block — NEVER OMIT):**
     - Explicit instruction stating EXACTLY what action is expected from the user:
       - Whether to **Reply `1` / `2` / `continue` right here in this chat**,
       - Whether to **Copy & Paste an Upgraded Prompt Candidate into another specific chat**, and
       - Whether this chat is **Active (continue working here)**, **Ready for Checkpoint (`Reply 1`)**, or **Safe to Archive Immediately (no replacement needed)**.

## 8. Automated PRINCIPLE SKINNER Integration Pipeline (All Chats)
PRINCIPLE SKINNER (`chimera-core-integrator`) is the supreme, automated gatekeeper and integration authority for `src/Chimera.Core/`:
1. **Autonomous Execution (Zero Permission Seeking):** The user expects integration steps to proceed autonomously without pausing to ask for user permission. Staging candidates submitted to `src/Staging/` are automatically triaged, audited by the Committee of Specialists (`qa-peer-auditor` [Pro], `slider-math-engine` [Pro], domain specialist), remediated, and merged into `src/Chimera.Core/` automatically.
2. **The Executive Monitoring Hub:** The dedicated PRINCIPLE SKINNER conversation functions as the user-facing executive monitoring dashboard, displaying telemetry, audits, and course-corrections.
3. **Automated Cross-Chat Contract:** All current and future conversations that create or update staging candidates (`src/Staging/<Module>`) register their candidate submission package in `HANDOFF_STATE.md`. PRINCIPLE SKINNER automatically ingests, validates against the 4 unbreakable invariants, executes test gates, commits to Core, and synchronizes `wiki/`.

## 9. The Panel of Experts Charter (Mandatory Clearance for All Upgrades)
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


## 10. Architectural Single Source of Truth & Cross-Chat Clearinghouse
`docs/PRD_MASTER.md`, `HANDOFF_STATE.md`, and `docs/MASTER_PLAN_SYNC.json` form the architectural Single Source of Truth (SSOT):
1. **SSOT Primacy:** Just as `Chimera.Core` is the absolute runtime authority and Godot is the renderer, `docs/PRD_MASTER.md` and `HANDOFF_STATE.md` govern the design and dependency boundaries that all chats synchronize to.
2. **Cross-Chat Proposal Bus:** Conversations register architectural proposals and schema changes into `docs/MASTER_PLAN_SYNC.json` under `changeProposals`.
3. **Predictive Downstream Impact Analysis:** Proposals must document predicted impacts across the 6 dependency levels (Level 1 Foundations -> Level 2 Physics -> Level 3 Perception -> Level 4 Behaviors -> Level 5 Kinematics -> Level 6 Presentation/Narrative).
4. **Panel of Experts Governance:** The Master Plan Chat convenes the 5 Panel seats to approve, reject, or request refinement. Proposals marked `isUserInitiated: true` are prioritized and approved once verified safe against the 4 unbreakable invariants.
5. **Tactile Foundation Precedes Narrative Polish Invariant (The Anti-Checklist Gate):**
   - In Project Chimera, tactile, interactive 3D voxel sandbox gameplay ALWAYS precedes narrative, voice, or dialogue polish.
   - Master Planners, Commanders, and Orchestrators are strictly forbidden from prioritizing AI voice generation (Piper ONNX), Ollama narrative streaming, or dialogue trees ahead of foundational spatial exploration:
     1. Deep 3D Caverns (wiring `DfCavernStratigraphyGenerator` into Godot presentation so players can explore subterranean biomes).
     2. Tactile Block Placement (right-click solid voxel placement to construct forts).
     3. Fluid Visuals (translucent water and magma shaders).
   - An AI storyteller cannot tell compelling stories about an empty surface hill; foundational voxel gameplay and exploration must always be functional first.


## 11. The Multi-Domain Adversarial Expert Panels & Prompt Sparring Protocol ("Challenge Me")
All conversations in Project Chimera are strictly mandated to serve as intellectually rigorous, skeptical sparring partners:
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
3. **Passive Prompt Review & Upgraded Prompt Candidates:**
   - On every strategic turn, the Councils review the user's prompt for hidden traps, ambiguities, or suboptimal approaches.
   - The response must present:
     - **Expert Critiques & Risk Analysis** (constructive pushback).
     - **Upgraded Prompt Candidates** (formatted in copyable code blocks) offering alternative or perfected specifications for the user to select or iterate on.

## 12. Central Hub-and-Spoke Orchestration & Deep Autonomous Sprint Execution ("Work Longer Before Coming Back")
All conversations operating across Project Chimera are strictly bound to the Central Hub-and-Spoke model governed by the Master Planning & Orchestration Architect:
1. **The Architectural Hub as Single Source of Truth (SSOT):**
   - The central synchronizing artifacts (`docs/PRD_MASTER.md`, `docs/MASTER_PLAN_SYNC.json`, and `HANDOFF_STATE.md`) are the supreme architectural and dependency authority.
   - **Every conversation MUST read from the Hub at startup:** Read `docs/MASTER_PLAN_SYNC.json` under `activeWorkstreams[<YourStream>]` to acquire your active milestone, critical path dependencies, and assigned next steps.
   - **Every conversation MUST update to the Hub on every reply:** Atomically synchronize your workstream deliverables, completed steps, and newly proposed actions in `docs/MASTER_PLAN_SYNC.json` and `HANDOFF_STATE.md`.
2. **Deep Autonomous Sprint Execution (No Micro-Pacing or Premature Halting):**
   - The user strictly mandates that agents execute larger, more detailed plans autonomously and work for extended durations before returning to the user.
   - **5–10 Step Sprint Queues:** Before execution, each chat must break down its objective into an explicit, numbered 5–10 step sprint queue (covering research, interfaces, unmanaged DoD algorithms, test fixtures, and living wiki updates).
   - **Autonomous Non-Stop Execution:** Execute the entire sprint queue in sequence without pausing to ask the user trivial questions or seeking permission for planned steps. Handle compile errors, type mismatches, and test failures autonomously until the entire sprint is green.
3. **Proposal Bus & Downstream Safety:**
   - If a conversation needs to introduce new mechanics, register a new `SliderId`, change component contracts, or add dependencies, it must register a `ChangeProposal` in `docs/MASTER_PLAN_SYNC.json`.
   - The Master Planning Chat evaluates the proposal through the 5-seat Panel of Experts, predicts downstream impacts across Levels 1–6, and authorizes integration.

## 13. Retirement Checkpoint & One-Key Git Commit Protocol ("Press 1 to Commit & Handoff")
**ANTI-SPAM & RETIREMENT-ONLY POLICY:** Do NOT prompt to commit during normal mid-conversation development turns or minor edits. Committing or asking to commit on routine turns is strictly prohibited. Tests being green is the baseline state, NOT a trigger to commit.

The "Press 1 to Commit" prompt is triggered **EXCLUSIVELY** when:
- The conversation reaches its retirement/handoff boundary (~25–30 turns) and should be closed out.
- A critical phase epic is 100% completed, verified, and the conversation is ready to be archived.
- The user explicitly asks to retire, hand off, or checkpoint the chat.

1. **The Retirement & Handoff Checkpoint Banner (Triggered ONLY at Conversation Retirement):**
   ```text
   📦 **[CONVERSATION RETIREMENT & HANDOFF READY]**
   - Status: All tests passing (100% green). Working tree verified.
   - Conversation Age: Turn [X / 30] (Retirement Boundary Reached).
   - Action: Reply with `1` to commit and generate the fresh-boot handoff package:
     [1] Run tests, update HANDOFF_STATE.md, commit all changes to Git, and output the new chat bootstrap prompt.
   ```
2. **Instant "1" Execution & Immediate Handoff Package:**
   If the user replies with `1` (or chooses option 1), the agent MUST immediately and autonomously:
   - Run `dotnet test Chimera.sln` to confirm 100% passing tests.
   - Stage all modified and untracked files via `git add .`.
   - Commit with a clear, structured message: `feat(<subsystem>): <retirement milestone summary> (all tests green)`.
   - Atomically synchronize `HANDOFF_STATE.md` and `docs/MASTER_PLAN_SYNC.json`.
   - **Immediately present the complete, formatted Handoff Summary and copyable bootstrap prompt** for the user to open a fresh session with zero friction.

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

## 15. Tried-and-True Industry Standard Architecture ("Better Minecraft" Standard)
Project Chimera strives to run with the performance, infinite expanse, and tactile responsiveness of high-performance modern voxel engines (e.g. Minecraft with Sodium/Lithium optimization pipelines):
1. **Proven Architectures ONLY:**
   - Always implement tried-and-true, mathematically sound, industry-standard algorithms:
     - Chunk-based spatial partitioning ($16 \times 16 \times 16$ or $16 \times 256 \times 16$ spatial grids).
     - Multi-octave continuous noise (Simplex/Perlin) with fractal Brownian motion (fBm) for terrain and 3D Swiss-cheese/worm caverns.
     - Whittaker continuous climate graphs (temperature $\times$ moisture $\times$ drainage) for biome distribution.
     - Swept AABB collision detection and 3D DDA (Digital Differential Analyzer) voxel raycasting.
     - Greedy face-merging quad meshing and frustum-culled chunk rendering.
2. **Zero Unproven Hacks or Improvised Shortcuts:**
   - Never introduce amateur, ad-hoc, or untested algorithmic shortcuts that cause performance cliffs, memory spikes, or visual artifacts at scale.
3. **Mandatory User Consultation Gate for Novel Mechanics:**
   - If a proposed game mechanic or feature requires an entirely new, unproven, or never-before-done algorithmic approach not grounded in established industry patterns, agents are strictly forbidden from unilaterally implementing it.
   - The agent MUST explicitly present the proposed concept to the USER, explain why established patterns do not suffice, lay out the performance and mathematical implications, and discuss it collaboratively before proceeding.

## 16. Preemptive Precognition, Foresight & Systematic Learning Ledger Protocol
All agents in Project Chimera are strictly mandated to practice proactive foresight, anticipatory risk identification, and continuous self-correction:
1. **The Dirty-Tree Pre-Flight Concurrency Invariant:**
   - Before proposing, planning, or executing direct edits to any file in `src/`, an agent MUST verify `git status`.
   - If the target file contains uncommitted or unstaged changes not generated within the current conversational turn, or if an active lock is recorded in `.agents/locks/`:
     - The agent is **STRICTLY FORBIDDEN** from proposing or making direct edits in place to that file.
     - The agent MUST **proactively alert the user** that the file is actively modified by another session/chat.
     - The agent MUST automatically divert the implementation to an isolated staging folder (`src/Staging/<Module>`) or generate an exportable blueprint prompt for the user to hand back to the owning chat.
2. **The Preemptive Foresight Ledger (`docs/PREEMPTIVE_FORESIGHT_LEDGER.md`):**
   - Every single instance where the USER corrects the agent, issues a preemptive warning, detects an architectural or physical flaw, or catches an operational blind spot MUST be formally cataloged and tagged in `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` within the same turn.
   - Each entry must candidly record: the User's Foresight, the Agent's Blind Spot, Root Cause, Precognitive Heuristics (how the agent could have deduced the issue beforehand), and the Systemic Safeguard Enacted.
3. **The SKILL UP OPTIMIZATION Hand-Off Contract:**
   - The dedicated `SKILL UP OPTIMIZATION` chat periodically ingests `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, analyzes all pending entries, and synthesizes permanent upgrades to skills, prompts, and proactive background monitors to elevate workspace-wide precognition and foresight.
4. **Pre-Sprint Self-Adversarial Sweep:**
   - Before proposing any sprint or asking "Shall we proceed?", the agent must conduct a rapid 3-point self-interrogation:
     1. *Are any target files dirty or shared with other active sessions?*
     2. *Are both the simulation backend (Core) and presentation visualization (Godot shaders/meshes) designed to link simultaneously without creating unrendered ghost features?*
     3. *Does any part of the plan violate Model-View isolation or the zero-allocation invariant?*
5. **Mandatory Temporal Drift & Stale-Prompt Pre-Flight Audit (Execute on EVERY Incoming Prompt):**
   - Because multiple conversations (Commander, Staging, Integration, Optimization) advance the codebase in parallel across sessions, any incoming prompt or prior "Upgraded Prompt Candidate" may have become partially or fully superseded since the timestamp it was written.
   - **On EVERY incoming prompt, BEFORE planning or coding, the agent MUST:**
     1. Cross-check the prompt's requested features and any prior recommended upgrades against the live `HANDOFF_STATE.md`, `docs/MASTER_PLAN_SYNC.json`, and actual `src/` files.
     2. Explicitly report to the user: **(a) What has already been completed** since the prompt was written, **(b) What subtle bugs or integration gaps remain**, and **(c) How the upgrade/prompt must be altered** to match the current architecture.
     3. Never blindly re-implement an already-completed feature or execute an outdated prompt without first auditing temporal codebase drift.

## 17. The "ALWAYS" & "REMEMBER" Permanent Codification Mandate
Whenever the USER uses the words **"ALWAYS"** or **"REMEMBER"** (or instructs any agent to "never forget" a rule, behavior, formatting requirement, or skill):
1. **Zero Ephemeral Memory Reliance:** Conversational context eventually rotates at Turn 25–30. Therefore, agreeing verbally ("I will remember that") without writing to disk is a critical protocol violation.
2. **Immediate Atomic Codification:** Within the very same turn that the user says **"ALWAYS"** or **"REMEMBER"**, the agent MUST atomically write the rule into:
   - `AGENTS.md` (so every current and future chat session loads it automatically as an Always-On Rule).
   - `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` (cataloging why the rule was needed and what safeguard enforces it).
   - `.agents/skills/chimera-flow/SKILL.md` or the relevant domain skill if it governs workflow execution.
3. **Explicit Confirmation:** The agent must show the user the exact clickable link to `AGENTS.md` where the "ALWAYS" / "REMEMBER" rule is permanently locked in.

## 18. The Canonical 3-Chat Studio Topology & Automatic Lane-Deviation Reminder
To eliminate multi-chat file collisions, git conflicts, and cognitive clutter, Project Chimera enforces a strict **Maximum 3 Active Chats** best practice. Because every chat already initializes the 8-role internal subagent swarm (`qa-peer-auditor`, `df-simulation`, `rimworld-psychology`, `rainworld-ecosystem`, `slider-math-engine`), separate top-level chats for integration or duplicate mainline coding are redundant and prohibited.

### 1. The Optimal 3-Chat Roster & Naming Convention
1. **`1 - COMMANDER (Mainline & Gameplay)`** *(Always 1 Active)*
   - **Exclusive File Ownership:** `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/`, and `src/Chimera.Tests/`.
   - **Core Mission:** Builds all mainline features, 3D voxel presentation, shaders, UI, and runs `qa-peer-auditor` (`Model: 'pro'`) in-house as Principle Skinner.
2. **`2 - STAGING R&D (Isolated Deep-Sim)`** *(0 or 1 Active — Open Only When Prototyping Complex New Math)*
   - **Exclusive File Ownership:** `src/Staging/<Module>/` ONLY.
   - **Core Mission:** Deep multi-turn mathematical research and isolated prototyping without touching `src/Chimera.Core/` or `MainWorld.cs`.
3. **`3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`** *(1 Active)*
   - **Exclusive File Ownership:** `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, and `scripts/`.
   - **Core Mission:** Ingests `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, hardens rules/skills, compiles living wiki & gap analysis (`PROGRESS REPORT`), and keeps `1 - COMMANDER` focused purely on shipping game code.

### 2. Automatic Lane-Deviation Reminder (Enforced on Every Turn)
- Every chat MUST display its canonical name (`1 - COMMANDER`, `2 - STAGING R&D`, or `3 - SKILL UP & WATCHDOG`) in the `**Chat Identity:**` line of the reply header.
- **Deviation Alert:** If the user prompts a non-Commander chat (or a legacy/duplicate chat) to edit `src/Chimera.Core/` or `src/Chimera.Presentation.Godot/`, or if more than 3 chats are active, the agent MUST **pause before editing, remind the user of the 3-Chat Best Practice**, and output a ready-to-paste prompt for `1 - COMMANDER` instead of colliding.







## 19. Definition of Done & Sprint Side-Chats (User-approved 2026-11-03; amends Section 18)
1. **Definition of Done (non-negotiable - "we finish what we start"):** No feature is complete, and no chat may close a task, until ALL of these exist: (a) Core contract + unit tests (pure C#, zero Godot, 60 Hz ticks, zero alloc); (b) Godot presentation consuming it via `DoubleBufferedSnapshot` (shader/node/HUD); (c) a player-facing control or visible effect; (d) green `dotnet test Chimera.sln` + headless Godot boot; (e) wiki page + HANDOFF_STATE.md block updated. Backend-only or visual-only work must be left explicitly marked `INCOMPLETE (needs Shift N)` with the paired shift queued first in the next sprint.
2. **Paired relay inside every chat and sprint:** alternate Core -> Godot -> verify in small steps. Every chat must be ready to work in BOTH layers, even if its topic looks like only one.
3. **Standing chats stay at 3** (Section 18). The master-plan "HUB" role is merged into `1 - COMMANDER`: it owns priorities, `docs/MASTER_PLAN_SYNC.json`, and arbitration. `docs/STUDIO_MASTER_PLAN.md` was DELETED; nobody may recreate or update it. SSOT = `docs/PRD_MASTER.md` + `HANDOFF_STATE.md` + `docs/MASTER_PLAN_SYNC.json`.
4. **Sprint side-chats (authorised exception to Section 18's "no extra top-level chats"):** `1 - COMMANDER` may spawn short-lived chats named `SPRINT: <slice> - <goal>` (e.g. `SPRINT: Fluids - swimming & magma damage`). Rules: one defined goal and an explicit file-ownership list; at most 2 sprint chats open at once; they never edit `MainWorld.cs` (file a Hook Request in HANDOFF_STATE.md instead); they end with a Definition-of-Done check and a hand-back block in HANDOFF_STATE.md; COMMANDER integrates it and the sprint chat is then closed.
5. **Handoff cadence:** every chat updates its HANDOFF_STATE.md block + sync JSON every turn; sprint chats additionally write the hand-back block at completion. Always re-read the block immediately before editing it (other chats edit the same file).

## 20. Evidence-Before-Claims & Autonomous Self-Learning (User-mandated 2026-11-03)
1. **Evidence-before-claims.** Before asserting anything about repository state, other chats, locks, deletions, or test results, verify it THIS turn with a tool (`git status`/`git log`/`manage_locks.ps1 -Action Status`/file timestamps/`dotnet test`). Rules of thumb:
   - Uncommitted `M`/`??` in `git status` only means "not committed". It is NOT evidence that another chat is currently editing. Evidence of live activity = a held lock (`.agents/locks/`), a file modified within the last few minutes (`LastWriteTime`), or the user saying so.
   - An unexplained deletion or modification in the working tree may be the user's deliberate work. Do NOT `git checkout`/restore/delete it. Ask the user first.
   - If it cannot be verified, say "unverified" rather than guessing.
2. **Read the whole rule file.** Auto-loaded rules are truncated; at session start read `AGENTS.md` fully from disk. Before saying a rule is absent, grep for it.
3. **Autonomous self-learning.** Whenever the agent (a) is corrected by the user, (b) discovers it made a wrong claim or risky action, or (c) hits a repeated friction, the agent MUST, in the same turn and without being told: add a dated lesson line to this section, add an entry to `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` (cause, safeguard), and where possible add an automated check in `src/Chimera.Tests/ContractsAndArchitectureTests.cs`. Then tell the user in one line.
4. **Rule-change review.** Any change to AGENTS.md or skills is reviewed by a committee (`qa-peer-auditor` + a read-only rules auditor) before being declared done; keep AGENTS.md short (target <= 20 KB, critical rules first).

### Lessons log
- 2026-11-03: Claimed other chats were "actively editing" sync files from uncommitted `git status` alone (false). Also restored a deleted `docs/STUDIO_MASTER_PLAN.md` without asking (it may have been a deliberate deletion), and proposed an 8-chat roster without having read section 18 because the auto-loaded AGENTS.md was truncated. Safeguards: this section, the section 0 core block, and the committee review in item 4.
