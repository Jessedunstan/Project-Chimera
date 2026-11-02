# Project Chimera — Always-On Agent Rules

## 1. MANDATORY Session Bootstrap (do this BEFORE any other work)
Every new conversation in this workspace MUST, in order:
1. Read `HANDOFF_STATE.md`, `HANDOFF_PROTOCOL.md`, `docs/PRD_MASTER.md`, and the living wiki index `wiki/README.md` (plus any domain-specific sub-wiki pages in `wiki/` corresponding to your assigned task or workstream) BEFORE reading and processing the user's prompt.  
   *(Note: `docs/STUDIO_MASTER_PLAN.md` and `docs/MASTER_PLAN_SYNC.json` are reserved strictly for the Master Planning Hub, PRINCIPLE SKINNER, and Archemedies. Domain specialist chats like DF Sim, RimWorld, and Rain World MUST NOT read the full master plan to avoid context bloat and role drift).*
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
4. **FLOW-Swarm (Isolation & Concurrency Locks):** Enforce strict file ownership per subagent; no concurrent file collisions. When editing shared `src/Chimera.Core/` or `src/Chimera.Presentation.Godot/`, verify/acquire the resource lock via `powershell -ExecutionPolicy Bypass -File .\scripts\manage_locks.ps1 -Action Acquire -Resource "core" -Owner "<ChatRole>"`. Isolated work in `src/Staging/<Module>` does not require a core lock.
5. **FLOW-Verify (Test Gates):** Run `dotnet test Chimera.sln` on any code change. Run headless Godot if presentation changed.
6. **FLOW-Gap (Delta Audit):** Assess delta between existed and created via `chimera-gap-analysis`.
7. **FLOW-Wiki & Handoff (Atomic Multi-Stream Sync):** Synchronize `wiki/` and your workstream section in `HANDOFF_STATE.md` atomically within the same turn as code or research changes.
8. **FLOW-Watchdog (Lifecycle & Progress Reporting):** Actively monitor turn count, trigger `Initiate progress report` when milestones or deltas are reached, and proactively issue handoff alerts before context degrades.
9. **FLOW-Improve (Continuous Optimization & Proactive Skill Discovery):** Actively scan workspace, code, tests, and workflows on every turn for safety improvements, friction points, repeated manual steps, and candidate skills to automate. Evaluate all proposed upgrades, new skills, and process changes through the **Panel of Experts** (Safety-First, Agent Velocity, Cognitive Budget/Anti-Hallucination, Architectural Alignment, Risk vs. Reward). In parallel, actively self-assess scanning and research abilities to make them faster, less token-fatiguing, and more thorough.

## 7. Mandatory Reply Structure & Multi-Model Pipeline Tags
Every assistant response MUST:
1. **START with the Model Review Tag Banner:**
   `> 🏷️ **[FLOW-Tier Pipeline]** Evaluated by: <Model> | Status: <Ready for Execution / Escalated for Review> | Next Stage: To be processed by <Model/Role> next | Complexity: <Low / Medium / High>`
2. **For High-Complexity / Code Tasks:**
   - If a prompt requires in-depth logic, unmanaged C# Core architecture, physics/math, or DoD memory layouts, the Flash orchestrator must dispatch a review/audit step to `Model: 'pro'` (e.g. `qa-peer-auditor` or specialist) before finalizing code.
3. **CONCLUDE with:**
   - **Continuous Safety & Scanning Assessment** (Active scan for safety improvements + Self-audit of scanning/research efficiency)
   - **Panel of Experts Review** (Clearance of any proposed upgrades/skills across Safety vs. Velocity vs. Cognitive Budget)
   - **Summary of Recent Actions**
   - **Next Planned Run / Immediate Next Steps**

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


## 10. Master Plan Architecture & Cross-Chat Clearinghouse
The Studio Master Plan (`docs/STUDIO_MASTER_PLAN.md` and `docs/MASTER_PLAN_SYNC.json`) is the supreme architectural Single Source of Truth (SSOT):
1. **SSOT Primacy:** Just as `Chimera.Core` is the absolute runtime authority and Godot is the renderer, the Master Plan is the design and dependency authority that all chats synchronize to.
2. **Cross-Chat Proposal Bus:** Conversations do not mutate the Master Plan directly. They register proposals into `docs/MASTER_PLAN_SYNC.json` under `changeProposals`.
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
1. **The Master Planning Hub as Single Source of Truth (SSOT):**
   - The Master Planning Chat and its synchronizing artifacts (`docs/STUDIO_MASTER_PLAN.md`, `docs/MASTER_PLAN_SYNC.json`, and `HANDOFF_STATE.md`) are the supreme architectural and dependency authority.
   - **Every conversation MUST read from the Hub at startup:** Read `docs/MASTER_PLAN_SYNC.json` under `activeWorkstreams[<YourStream>]` to acquire your active milestone, critical path dependencies, and assigned next steps.
   - **Every conversation MUST update to the Hub on every reply:** Atomically synchronize your workstream deliverables, completed steps, and newly proposed actions in `docs/MASTER_PLAN_SYNC.json` and `HANDOFF_STATE.md`.
2. **Deep Autonomous Sprint Execution (No Micro-Pacing or Premature Halting):**
   - The user strictly mandates that agents execute larger, more detailed plans autonomously and work for extended durations before returning to the user.
   - **5–10 Step Sprint Queues:** Before execution, each chat must break down its objective into an explicit, numbered 5–10 step sprint queue (covering research, interfaces, unmanaged DoD algorithms, test fixtures, and living wiki updates).
   - **Autonomous Non-Stop Execution:** Execute the entire sprint queue in sequence without pausing to ask the user trivial questions or seeking permission for planned steps. Handle compile errors, type mismatches, and test failures autonomously until the entire sprint is green.
3. **Proposal Bus & Downstream Safety:**
   - If a conversation needs to introduce new mechanics, register a new `SliderId`, change component contracts, or add dependencies, it must register a `ChangeProposal` in `docs/MASTER_PLAN_SYNC.json`.
   - The Master Planning Chat evaluates the proposal through the 5-seat Panel of Experts, predicts downstream impacts across Levels 1–6, and authorizes integration.

## 13. Proactive Milestone Checkpoint & One-Key Git Commit Protocol ("Press 1 to Commit")
**ANTI-SPAM & ANTI-NAG POLICY:** Do NOT ask to commit after every single prompt or minor edit. Committing or asking to commit on every turn is strictly prohibited. Tests being green is the standard baseline, NOT an automatic trigger to commit.

A Milestone Checkpoint is triggered **ONLY** when:
- An entire multi-step implementation sprint (e.g. 5–10 steps) is fully finished and verified.
- A major roadmap phase feature is completed (e.g. Step 2 Cave-Ins, Phase 9 Voice Pipeline).
- The conversation reaches its handoff boundary (~25–35 turns) or the user explicitly asks for a checkpoint.

1. **The Milestone Checkpoint Banner (Triggered RARELY at True Milestones Only):**
   When a genuine milestone is reached:
   ```text
   📦 **[MILESTONE CHECKPOINT READY]**
   - Status: All tests passing (100% green).
   - Milestone: <Summary of completed multi-step sprint/feature>.
   - Action: Reply with `1` to execute the Git checkpoint immediately, or continue:
     [1] Run tests, update HANDOFF_STATE.md, and commit all changes to Git now.
   ```
2. **Instant "1" Execution:**
   If the user replies with `1` (or chooses option 1), the agent MUST immediately and autonomously:
   - Run `dotnet test Chimera.sln` to confirm 100% passing tests.
   - Stage all modified and untracked files via `git add .`.
   - Commit with a clear, structured message: `feat(<subsystem>): <milestone summary> (all tests green)`.
   - Atomically synchronize `HANDOFF_STATE.md` and `docs/MASTER_PLAN_SYNC.json`.
   - Confirm to the user: "✅ Checkpoint committed: <commit hash> | Tests verified: X/X passing | Working tree clean."


