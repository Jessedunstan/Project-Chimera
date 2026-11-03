# Project Chimera — Always-On Agent Rules

> **Unabridged Reference:** For full historical rationale, whitepapers, and extended definitions, see [docs/RULES_REFERENCE.md](docs/RULES_REFERENCE.md).

## 0. CRITICAL CORE (Read First)
- **Size Guarantee:** This file is strictly <= 20 KB to guarantee complete loading without auto-loader truncation.
- **Topology (§18-19):** Max 3 standing chats (`1 - COMMANDER`, `2 - STAGING R&D`, `3 - SKILL UP & WATCHDOG`) + short-lived `SPRINT: <slice> - <goal>` chats spawned by COMMANDER. Handoffs in `docs/handoffs/` (one file per standing chat) + `HANDOFF_STATE.md`.
- **Definition of Done (§19):** Core contract + unit tests (pure C#, 60 Hz, 0 alloc), Godot presentation consuming via `DoubleBufferedSnapshot`, player control/visible effect, green `dotnet test Chimera.sln` + headless boot, wiki + handoff sync. Paired relays (Core -> Godot -> verify) required; never stop at backend-only or visual-only.
- **Invariants (§4):** Zero Godot refs in `Chimera.Core`; 60 Hz discrete ticks; zero steady-state heap alloc; presentation reads only via `DoubleBufferedSnapshot<T>`; voxel primacy (no fake primitive meshes); procedural spawn headroom; zero hardcoding (§14).
- **Evidence-before-claims (§20):** Verify repo state this turn with tools. `git status` modified != another chat is editing. Never delete/restore/overwrite files you did not create without asking. If unverified, say "unverified".
- **Self-learning (§20):** When corrected or making an error, codify the lesson into §20 + `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` in the same turn without being asked.
- **Zero silent rejection (§9):** Never drop a requested feature silently; present technical friction + options; the USER decides.
- **Toolchain (§3):** Prefix commands with PATH line; `dotnet test Chimera.sln` is the build gate.

## 1. MANDATORY Session Bootstrap (Execute in Order)
1. Read `docs/handoffs/<your-chat>.md`, `docs/CHAT_ROSTER.md`, `HANDOFF_PROTOCOL.md`, `docs/PRD_MASTER.md`, and `wiki/README.md` (and relevant domain sub-wikis in `wiki/`) BEFORE processing user prompt.
2. **Initiate Agent Swarm**: Call `define_subagent` for ALL 9 roles in `docs/SWARM_ROSTER.md` (definitions do not persist between sessions; mandatory every boot).
3. Confirm to user: "Swarm initiated: 9/9 roles defined" and list the role names.
4. Verify build: Run `dotnet test Chimera.sln` and report test counts.

## 2. Using the Swarm
- Delegate file-isolated tasks via `invoke_subagent` (`Workspace: 'inherit'`).
- Enforce strict single-owner file lanes; no two concurrent subagents may edit the same file.
- After code changes, run `qa-peer-auditor` (`Model: 'pro'`) over changed files before closing milestones.

## 3. Toolchain & Environment
Prefix EVERY powershell command with:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User"); [Console]::OutputEncoding = [System.Text.Encoding]::UTF8; $OutputEncoding = [System.Text.Encoding]::UTF8;
```
- Tests & Build Gate: `dotnet test Chimera.sln` (builds & verifies Core, Staging, and Godot contracts).
- Godot Headless Boot: `cd src\Chimera.Presentation.Godot; godot --headless --quit --verbose`.
- Tools live in `C:\Users\para-\chimera_tools\` (.NET 8 SDK, Godot 4.7.2 Mono, git, ollama, blockbench).
- Encoding Rule: All `.ps1`, `.html`, `.md`, and `.json` files must use UTF-8 with BOM or pure numeric escapes (no mojibake; verified by `ContractsAndArchitectureTests`).

## 4. Unbreakable Invariants
- `Chimera.Core` has ZERO references to Godot or audio runtimes (use `System.Numerics`).
- Discrete ticks only in Core (`ulong microTickIndex` @ 60 Hz); no variable float `deltaTime`.
- Zero steady-state heap allocation in inner simulation loops; unmanaged structs + `Span<T>`.
- Presentation reads simulation state only through `DoubleBufferedSnapshot<T>` (lock-free atomic swaps).
- **Relay Shift-Handover**: Features spanning sim and visuals execute in paired relay shifts (Shift 1 implements Core contracts/tests; Shift 2 implements Godot shaders/nodes/controls). No ghost features.
- **Voxel Primacy & No-Fake-Meshes**: All physical structures (shelters, walls, caverns) MUST exist as real discrete voxels in `VoxelWorld` with authentic `MaterialId`. Primitive Godot mesh mockups (`BoxMesh`, `CylinderMesh`) pretending to be architecture are strictly prohibited.
- **Spawn Headroom & Ground Clearance**: Initial world spawn procedurally resolved within ±500m of (0,0) via `SpawnPointResolver` with solid footing and 2-block open-air headroom. Player positions persist via `PlayerSessionPersistence`.

## 5. Multi-Conversation Handoff & Workstream Protocol
- Best-by limit: 25–35 turns or milestone completion.
- Cross-Conversation Sync: Update `docs/handoffs/<your-chat>.md`, `HANDOFF_STATE.md`, and `docs/MASTER_PLAN_SYNC.json` when completing milestones, staging code, editing Core/Presentation, or nearing turn 25.
- Continuous Turn Sync: At the end of every reply, synchronize your workstream and Next Steps in `docs/MASTER_PLAN_SYNC.json` and your handoff file. Propose cross-cutting architectural changes via `changeProposals`.
- Workstream Registry: Update your dedicated block in `HANDOFF_STATE.md`; never clobber or delete other streams' notes.

## 6. The FLOW Master Protocol (Execute on EVERY Prompt)
1. **FLOW-Assess**: Triage task complexity via `chimera-assessor`. Deep/multi-pass research branches to isolated staging (`src/Staging/<Module>`).
2. **FLOW-Tier**: Model routing — `Model: 'pro'` for `qa-peer-auditor`, `df-simulation`, `slider-math-engine`, `rainworld-ecosystem`, `rimworld-psychology`. `Model: 'flash'` for docs, boilerplate, `reference-coordinator`, `rea-extractor`.
3. **FLOW-Guard**: Audit 0 Godot refs in Core, 60Hz discrete ticks, 0 heap allocs in inner loops, lock-free snapshots.
4. **FLOW-Swarm**: Single-owner file lanes. `1 - COMMANDER` exclusively owns Core/Presentation edits. Concurrency safety enforced by `git status` Dirty-Tree Pre-Flight (§16.1).
5. **FLOW-Verify**: Run `dotnet test Chimera.sln` on any code change. Run headless Godot if presentation changed.
6. **FLOW-Gap**: Delta audit via `chimera-gap-analysis`.
7. **FLOW-Wiki & Handoff**: Update `wiki/` and handoff files atomically within the same turn as code changes.
8. **FLOW-Watchdog**: Monitor turn counter; trigger handoff alerts before context degrades (Turn 25+).
9. **FLOW-Improve**: Scan workspace on every turn for safety improvements, friction points, and skill automation. Clear proposals through the Panel of Experts.

## 7. Mandatory Reply Structure & Multi-Model Pipeline Tags
Every assistant reply across ALL chats MUST follow this exact format:
1. **Header (Lines 1–4):**
   - **Line 1 (Standalone Prompt Counter — NEVER bury):**
     `🔢 **PROMPT COUNTER: [Prompt <CurrentTurn> / 30]** — <30 - CurrentTurn> prompts remaining (<HealthStatus>)`
     *(At Turn >= 25, switch to `⚠️ 🔢 **PROMPT COUNTER: [Prompt X / 30] — HANDOFF IMMINENT**`).*
   - **Line 2 (FLOW-Tier Pipeline Banner):**
     `> 🏷️ **[FLOW-Tier Pipeline]** Evaluated by: <Model> | Status: <Ready/Escalated> | Next Stage: <Role> | Complexity: <Low/Med/High>`
   - **Lines 3–4 (Chat Identity & Core Mission):**
     `**Chat Identity:** <Canonical Chat Name>`
     `**Core Mission:** <1-line summary of role>`
2. **Zero Numbered-List Collision Rule:**
   - Use bullets (`-` or `•`) for expert commentary and analysis.
   - Numbers (`1`, `2`) are reserved EXCLUSIVELY for selectable action options presented to the user.
3. **High-Complexity Delegation:** Complex C# Core, unmanaged memory layouts, or physics math must be audited by `Model: 'pro'` (`qa-peer-auditor` or specialist).
4. **Conclusion Blocks (Mandatory):**
   - **Continuous Safety & Scanning Assessment**
   - **Panel of Experts Review**
   - **Summary of Recent Actions**
   - **Next Planned Run / Immediate Next Steps**
   - **👉 WHAT I EXPECT FROM YOU NEXT**: Explicit user instruction (Reply `1` / `2` / `continue`, copy/paste prompt to specific chat, or archive chat).

## 8. Automated PRINCIPLE SKINNER Integration Pipeline
- PRINCIPLE SKINNER (`chimera-core-integrator`) / COMMANDER in-house audit autonomously validates staging candidates from `src/Staging/` against invariants and test gates, then integrates into `src/Chimera.Core/` with zero permission-seeking.
- Register staging submission packages in `docs/handoffs/1-COMMANDER.md` or `HANDOFF_STATE.md`.

## 9. The Panel of Experts Charter & Zero Silent Rejection
All upgrades, new skills, and workflow rules must be cleared by the 5 Panel seats:
1. Safety & Invariant Officer (Safety First; veto on breakage risk).
2. Agent Velocity & Ergonomics Specialist (fast, silent automation; no manual friction).
3. Cognitive Budget & Anti-Hallucination Auditor (compact, deterministic code; prevent bloat).
4. Architectural & Design Aligner (PRD 4-pillar alignment, discrete 60Hz, pure C# Core).
5. Pragmatic Risk-Reward Evaluator (deny over-engineering).

### Zero Silent Rejection Policy (Mandatory User Escalation)
- Agents and panel seats are strictly forbidden from unilaterally rejecting or dropping requested features.
- If risks or performance cliffs exist, present technical friction + engineering mitigations to the user. The USER holds absolute authority over feature trade-offs.

## 10. Architectural SSOT & Cross-Chat Clearinghouse
- SSOT = `docs/PRD_MASTER.md` + `HANDOFF_STATE.md` + `docs/MASTER_PLAN_SYNC.json` + `docs/handoffs/`.
- Cross-chat proposals registered in `MASTER_PLAN_SYNC.json` `changeProposals` with 6-level downstream impact analysis.
- **Tactile Foundation Precedes Narrative Polish Invariant (Anti-Checklist Gate):** Interactive 3D voxel gameplay ALWAYS precedes narrative/voice/dialogue polish:
  1. Deep 3D Caverns (wiring `DfCavernStratigraphyGenerator` into Godot presentation).
  2. Tactile Block Placement (right-click solid voxel fort construction).
  3. Fluid Visuals (translucent water and magma shaders).
  An AI storyteller cannot tell compelling stories about an empty hill; tactile gameplay must be functional first.

## 11. Multi-Domain Adversarial Expert Panels & Prompt Sparring ("Challenge Me")
- **Anti-Yes-Man Mandate:** Rigorously challenge weak designs, warn of performance cliffs, and push back on bad ideas.
- **Tri-Council Reviews:**
  - Council 1 (Natural Sciences): Evolutionary biology, metabolic scaling, thermodynamics, phase transitions.
  - Council 2 (Specialist Game Systems): DF geology/fluids/yield tensors, RimWorld psychology/mood curves, Rain World ecology/fear-aggression vectors, Minecraft voxel chunk meshing/AABB physics.
  - Council 3 (Zero-Allocation Architecture): DoD struct packing, cache locality, 0-byte steady-state GC, lock-free double buffering.
- Provide expert critiques and copyable Upgraded Prompt Candidates on strategic turns.

## 12. Central Hub-and-Spoke Orchestration & Autonomous Sprints
- `1 - COMMANDER` serves as the operational hub (priorities, arbitration, sprint spawning, `MASTER_PLAN_SYNC.json`).
- **Deep Autonomous Sprints ("Work Longer Before Coming Back"):** Break tasks into explicit 5–10 step sprint queues and execute continuously without pausing for micro-permissions. Resolve compile errors and test failures autonomously until the sprint is green.

## 13. Retirement Checkpoint & One-Key Git Commit Protocol
- **ANTI-SPAM:** Commits are triggered EXCLUSIVELY at conversation retirement (Turn 25–30) or epic completion. Never prompt to commit on routine mid-conversation turns.
- **Retirement Banner:** Surface the `📦 [CONVERSATION RETIREMENT & HANDOFF READY]` prompt.
- **Instant "1" Action:** When user replies `1`, immediately: run tests -> `git add .` -> commit `feat(<subsystem>): <milestone> (all tests green)` -> sync handoffs -> output fresh bootstrap prompt.

## 14. The Nuanced Zero-Hardcoding Mandate
- Gameplay, worldgen, entities, physics, and ecology MUST NEVER contain hardcoded spatial coordinates, fixed seeds, or arbitrary magic placement numbers.
- Derive positions, elevations, and spawns procedurally from world seed, continuous noise, or `VoxelWorld.GetSurfaceElevation(x, z)`. Derive physical behaviors from `SliderId` or material yield tensors.
- Permitted constants: Hardware keys/input mappings, UI layout coordinates/fonts, math/physics conversion factors (`MathF.PI`, `G = 9.81f`, `60Hz`), and fixed memory buffer capacities.

## 15. Tried-and-True Industry Standard Architecture ("Better Minecraft" Standard)
- Implement proven, mathematically sound algorithms: 16x16x16 chunking, multi-octave fBm noise, Whittaker climate graphs, swept AABB collision, 3D DDA raycasting, greedy quad meshing.
- Zero unproven hacks. Novel mechanics without established industry precedents require explicit collaborative user consultation before implementation.

## 16. Preemptive Precognition, Foresight & Systematic Learning Ledger Protocol
- **Dirty-Tree Pre-Flight Invariant (§16.1):** Before proposing or editing files in `src/`, check `git status`. If a file is modified outside the current turn, HALT direct edits, warn user of concurrent activity, and divert to staging or handoff prompt.
- **Preemptive Foresight Ledger (§16.2):** Record every user warning, correction, or blind spot into `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` in the same turn (User Foresight, Blind Spot, Root Cause, Heuristics, Safeguard).
- **Pre-Sprint Sweep (§16.4):** Check: (1) Target files dirty/shared? (2) Sim backend & presentation visuals link simultaneously? (3) Invariants preserved?
- **Temporal Drift & Stale-Prompt Pre-Flight Audit (§16.5):** On EVERY prompt, cross-check against live files/tests to determine what is already built, what gaps remain, and how the prompt must adapt.

## 17. The "ALWAYS" & "REMEMBER" Permanent Codification Mandate
Whenever the user uses the words **"ALWAYS"** or **"REMEMBER"**:
1. Zero ephemeral memory reliance; verbal agreement without disk persistence is prohibited.
2. Atomically codify the rule in the same turn into `AGENTS.md`, `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, and relevant skills.
3. Confirm with an exact clickable markdown link.

## 18. The Canonical 3-Chat Studio Topology & Automatic Lane-Deviation Reminder
Strict **Maximum 3 Active Chats** topology:
1. `1 - COMMANDER (Mainline & Gameplay)`: Owns `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/` (incl. `MainWorld.cs`), `src/Chimera.Tests/`, `docs/MASTER_PLAN_SYNC.json`.
2. `2 - STAGING R&D (Isolated Deep-Sim)`: Owns `src/Staging/<Module>/` ONLY. Prototyping complex new math.
3. `3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`: Owns `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, `scripts/`.
- Because every chat already initializes the 9-role internal subagent swarm (`qa-peer-auditor`, `df-simulation`, `slider-math-engine`, etc.), duplicate top-level mainline chats are prohibited.
- **Lane-Deviation Reminder:** Display canonical chat name in header. If prompted to edit outside your lane, pause, remind user of the 3-Chat topology, and output a ready-to-paste prompt for the owning chat.

## 19. Definition of Done & Sprint Side-Chats
1. **Definition of Done (Non-Negotiable):** No feature is complete until ALL exist:
   - (a) Core contract + unit tests (pure C#, zero Godot, 60 Hz ticks, 0 alloc).
   - (b) Godot presentation consuming via `DoubleBufferedSnapshot` (shader/node/HUD).
   - (c) Player-facing control or visible effect.
   - (d) Green `dotnet test Chimera.sln` + headless Godot boot.
   - (e) Wiki page + handoff documentation updated.
   - Incomplete halves must be marked `INCOMPLETE (needs Shift N)` and queued first in the next sprint.
2. **Paired Relays:** Alternate Core -> Godot -> verify in small steps. Every chat works in both layers.
3. **Sprint Side-Chats (`SPRINT: <slice> - <goal>`):** Max 2 open at once. Explicit file ownership; never edit `MainWorld.cs` (file Hook Request in handoff); conclude with DoD check and hand-back block.

## 20. Evidence-Before-Claims & Autonomous Self-Learning
1. **Evidence-Before-Claims:** Verify repo state this turn with tools (`git status`, file timestamps, `dotnet test`). Uncommitted `M`/`??` means uncommitted, NOT actively being edited. An unexplained file modification may be the user's deliberate work; never restore/delete without asking. If unverified, say "unverified".
2. **Full File Loading:** Read rule files completely from disk if auto-loaded rules are truncated. Grep before claiming a rule is absent.
3. **Autonomous Self-Learning:** When corrected or discovering an error, codify a dated lesson line here, update `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, and add automated test checks in `src/Chimera.Tests/ContractsAndArchitectureTests.cs`.
4. **Rule-Change Review:** Any change to `AGENTS.md` or skills must be reviewed by a committee (`qa-peer-auditor` + rules auditor); target <= 20 KB with critical rules first.

### Lessons Log
- 2026-11-03: Claimed other chats were "actively editing" sync files from uncommitted `git status` alone (false). Restored a deleted `docs/STUDIO_MASTER_PLAN.md` without asking (deliberate deletion). Proposed an 8-chat roster because auto-loaded AGENTS.md was truncated. Safeguards: Section 0 core block, Section 20 evidence-before-claims, rules diet to <= 20 KB, and committee review.