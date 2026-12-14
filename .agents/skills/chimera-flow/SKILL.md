---
name: chimera-flow
description: >-
  The unified Project Chimera operating system and meta-skill ("FLOW"). Automates strategic task assessment
  (triage & isolated deep-dive chat branching), intelligent multi-model LLM tier routing (Flash vs Pro),
  continuous invariant checking, swarm dispatch with file isolation, automated test verification, gap analysis,
  atomic living-wiki synchronization, and turn/context handoff watchdogs.
---

# Project Chimera — Master Operating System ("FLOW")

The **FLOW Protocol** is the unified meta-skill that runs across every prompt, turn, and continuation in Project Chimera. It prevents human and AI fatigue, eliminates hallucinations, guarantees zero-allocation invariants, selects the most efficient model tiers, enforces isolated sandbox branching for deep-dive tasks, and ensures nothing slips through the cracks.

```mermaid
flowchart TD
    Prompt[User Prompt / Continue] --> F0[1. FLOW-Assess: Strategic Task Triage & Branching Decision]
    F0 --> F1[2. FLOW-Tier: Model Routing & Economics: Pro vs Flash]
    F1 --> F2[3. FLOW-Guard: Invariant Pre-Flight Audit: 0 Godot, 60Hz, 0-Alloc]
    F2 --> F3[4. FLOW-Swarm: Isolated Multi-Agent Dispatch with File Ownership]
    F3 --> F4[5. FLOW-Verify: Automated Toolchain & Test Gates: dotnet test]
    F4 --> F5[6. FLOW-Gap: Gap Analysis vs Baseline & PRD Coverage]
    F5 --> F6[7. FLOW-Wiki: Atomic Living Wiki Synchronization]
    F6 --> F7[8. FLOW-Watchdog: Turn Lifecycle & Progress Reporting]
    F7 --> Response[Deliver Verified Response + Summary & Next Steps]
```

---

## 1. FLOW-Assess: Strategic Task Triage & Wiki-First Grounding
*(Powered by `chimera-assessor` & `chimera-wiki-manager`)*

**The Wiki-First Invariant:**
As the codebase expands into tens of thousands of lines across 4 complex simulation pillars, LLMs cannot rely on raw conversational memory or fragmented prompts. Every conversation MUST read `wiki/README.md` (and relevant domain sub-wikis in `wiki/`) BEFORE reading or executing user prompt instructions. This anchors the LLM to ground-truth contracts, structs, and active roadmap priorities.

Before any code is modified, the agent assesses the strategic nature of the objective:
- **Local / Incremental Task:** Can be safely executed in the active chat and committed directly.
- **Deep-Dive / Multi-Pass Research Task:**
  - If a task involves mapping massive external game systems (e.g. all Dwarf Fortress geological, hydrologic, and temperature interactions, or RimWorld complex thought trees), or requires deep multi-pass refinement before hitting `Chimera.Core`, **BRANCH IT OUT via the Hub-and-Spoke Protocol**.
  - **The Mission Launch Package:** When branching, the Hub generates a dedicated launch card specifying:
    1. **Suggested Chat Title** (e.g. `[Staging] Rain World Ecology Engine`)
    2. **Single-Responsibility Purpose & Scope**
    3. **Copyable Bootstrap Prompt** with exact leaf wiki pages, staging paths (`src/Staging/<Module>`), and test gates.
  - **Staging Directory Isolation:** Code in branched chats must be written into `src/Staging/<SubsystemName>/` first.
  - **Ephemeral Lifecycle:** The user works in that worker chat for 15-25 turns until tests pass, updates `HANDOFF_STATE.md`, and archives the chat.
  - **Core Protection:** No unverified staging code enters `src/Chimera.Core/` until audited and merged by `chimera-core-integrator` (PRINCIPLE SKINNER).

---

## 2. FLOW-Tier: Adaptive Model Selection & Economics

Project Chimera optimizes token efficiency and reasoning depth by matching the cognitive demands of each stage to the correct model tier:

| Stage / Task | Cognitive Demands | Optimal Model Tier | Rationale |
|---|---|---|---|
| **Pre-planning & Brainstorming** | Breadth, fast ideation, structuring | `flash` (or Parent Flash) | Rapid synthesis without consuming heavy reasoning quotas. |
| **Deep Architecture & Invariant Math** | Flawless logic, DoD struct layout, formal proofs | `pro` | Zero tolerance for memory leaks, heap allocations in simulation loops, or race conditions. |
| **Simulation Core Codegen (`df-sim`, `slider-math`, `rainworld`, `rimworld`)** | Strict unmanaged structs, discrete 60Hz ticks, pointer/Span safety | `pro` | Complex algorithmic correctness (e.g., 3D A*, swept AABB, Kleiber's Law, yield tensors). |
| **Presentation & UI (`MainWorld*.cs`, Shaders, HUD)** | Godot node bindings, double buffer snapshot consumption | `flash` or `inherit` | Standard API glue code, high token volume, low algorithmic risk. |
| **Documentation & Reference Lookup (`reference-coordinator`, `rea-extractor`)** | Manifest extraction, markdown synthesis, wiki indexing | `flash` | Fast text processing, highly cost-efficient. |
| **Independent Peer Review (`qa-peer-auditor`)** | Skeptical scrutiny, edge-case discovery, invariant auditing | `pro` | Auditing requires equal or higher cognitive capacity than the authoring agent. |

### Subagent Invocation & Multi-Model Escalation Pipeline
1. **Intake Tier (Flash):** The primary session runs on the fast, token-efficient tier (e.g. Gemini 3.8 Flash). It triages every prompt at minimal cost.
2. **Review Tag Banner:** Every reply displays a structured status banner at the very top:
   `> 🏷️ **[FLOW-Tier Pipeline]** Evaluated by: <Model> | Status: <Ready for Execution / Escalated for Review> | Next Stage: To be processed by <Model/Role> next | Complexity: <Low / Medium / High>`
3. **Escalation Trigger:** If a prompt involves in-depth logic, unmanaged C# memory layouts, swept AABB physics, or core simulation math, Flash does not commit unreviewed code. It escalates to `Model: 'pro'` via subagent review (`qa-peer-auditor` or the relevant domain subagent).
4. **Execution Rules:**
   - Pass `Model: 'pro'` for: `qa-peer-auditor`, `df-simulation`, `slider-math-engine`, `rainworld-ecosystem`, `rimworld-psychology`.
   - Pass `Model: 'flash'` for: `reference-coordinator`, `rea-extractor`, repetitive test harness scripting, or markdown maintenance.
   - If parent session is in Flash and a massive architectural pivot is required, notify the user to toggle the top-level model selector to Pro.

---

## 3. FLOW-Guard: Unbreakable Invariants & Evidence-Before-Claims Pre-Flight

Before drafting or modifying any code, verify adherence to the 4 Immutable Pillars and Evidence Protocols:
1. **Model-View Decoupling:** `src/Chimera.Core` contains **0** references to Godot namespaces, scenes, or audio runtimes. Use `System.Numerics.Vector3`.
2. **Discrete Tick Determinism:** All state transitions advance via discrete tick integers (`microTickIndex` @ 60Hz, `simulationTickIndex` @ 1Hz). Variable float `deltaTime` is strictly forbidden in Core.
3. **Zero-Allocation Data-Oriented Design (DoD):** Inner simulation loops must operate on unmanaged structs and flat buffers (`Span<T>`). Zero heap allocations during steady-state ticks.
4. **Lock-Free Double Buffering:** Presentation reads simulation state solely through `DoubleBufferedSnapshot<T>`. No direct shared memory mutation.
5. **Evidence-Before-Claims Protocol (AGENTS.md §20):**
   - Verify repository state this turn with tools (`git status`, `git log`, file timestamps, `dotnet test`).
   - `git status` uncommitted (`M`/`??`) only means "not committed", NOT that another chat is actively editing.
   - Live activity requires an active lock, recent `LastWriteTime` (< 5m), or user confirmation.
   - Never run `git checkout`/restore/delete on files you did not create without asking the user first.
   - If unverified, state "unverified".

---

## 4. FLOW-Swarm: Safe Multi-Agent Coordination

When delegating work to the 9 swarm roles (`reference-coordinator`, `chimera-researcher`, `rea-extractor`, `df-simulation`, `rimworld-psychology`, `rainworld-ecosystem`, `slider-math-engine`, `qa-peer-auditor`, `narrator-voice-director`):
- **Strict File Isolation:** No two concurrent subagents may be assigned the same file. Each subagent prompt must list its owned file paths explicitly.
- **Anti-429 Rate Limiting:** Stagger subagent invocations or dispatch in batches of 2-3 rather than launching all simultaneously.
- **Research Delegation:** Use `chimera-researcher` (`Model: 'flash'`, L.E.A.P. protocol) to excavate large logs, git histories, or transcripts without bloating parent context.
- **Auditor Gate:** Always run `qa-peer-auditor` (`Model: 'pro'`) over modified files prior to finalizing milestone deliverables.

---

## 5. FLOW-Verify: Automated Test & Toolchain Gates

Every code modification must be verified using the local toolchain:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User");
dotnet test Chimera.sln
```
If Godot presentation files were modified:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User");
cd src\Chimera.Presentation.Godot; godot --headless --quit --verbose
```
Any test regression or non-zero exit code halts the workflow immediately until resolved.

---

## 6. FLOW-Gap: Gap Analysis Audit
*(Powered by `chimera-gap-analysis`)*

Systematically tracks what existed vs what was created in the current run:
- Assesses functional coverage delta against `docs/PRD_MASTER.md`.
- Verifies that new simulation data structures have presentation snapshot bindings.
- Logs deltas into `docs/GAP_ANALYSIS_LATEST.md` whenever major features land.

---

## 7. FLOW-Wiki: Atomic Living-Wiki Synchronization

In the exact same turn that code, structs, contracts, or systems are modified:
- Update the relevant page in `wiki/` (e.g. `wiki/architecture/`, `wiki/simulation/`, `wiki/presentation/`).
- Update `wiki/README.md` system health counters.
- Update `HANDOFF_STATE.md` to reflect new verified capabilities.
Code and documentation must never drift across conversation sessions.

---

## 8. FLOW-Watchdog: Turn Lifecycle, Standalone Prompt Counter & Retirement Checkpoints

Conversations degrade past ~25-35 turns or when context memory exceeds comfortable thresholds.
- **Standalone High-Visibility Prompt Counter (Line 1 of Every Reply):**
  Every response MUST open with a standalone, bold Prompt Counter line so it is never buried inside a dense tag banner:
  `🔢 **PROMPT COUNTER: [Prompt <CurrentTurn> / 30]** — <30 - CurrentTurn> prompts remaining before recommended handoff (<HealthStatus>)`
- **Short Chat Identity & Core Mission (Lines 3–4 of Every Reply):**
  Immediately below the FLOW-Tier banner, state `**Chat Identity:**` and `**Core Mission:**` in 2 concise lines.
- **Zero Numbered-List Collision Rule:**
  Never use numbered lists (`1, 2, 3`) for Expert Panel commentary when presenting numbered choices (`Option 1`, `Option 2`) in the same reply. Use bullets (`•` or `-`) for commentary and reserve numbers exclusively for selectable user options.
- **The "ALWAYS" & "REMEMBER" Permanent Codification Mandate:**
  Whenever the user says **"ALWAYS"** or **"REMEMBER"**, immediately write that rule into `AGENTS.md`, `HANDOFF_STATE.md`, and `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` in the same turn.
- **Retirement / Explicit-Request One-Key Checkpoint ("Press 1 to Commit & Handoff"):**
  Triggered ONLY at conversation retirement (~Prompt 25–30), epic completion archival, or when the user explicitly asks for a `CHECKPOINT`:
  1. Compile snapshot into `HANDOFF_STATE.md` and `docs/MASTER_PLAN_SYNC.json`.
  2. Issue the checkpoint banner (`Reply with 1 to commit and generate the fresh-boot handoff package`).
  3. When the user inputs `1`, run tests, stage and commit to Git, and immediately output the complete Handoff Summary and fresh-boot prompt.


---

## 9. FLOW-Improve: Continuous Optimization & Proactive Skill Discovery
*(Powered by `chimera-ideator` for Combinatorial Ideation & Idea Stacking)*

On every turn, the agent actively inspects the project environment to identify opportunities to improve efficiency, eliminate friction, and innovate across the workspace, while continuously evaluating our own research and scanning methods. When developing new gameplay mechanics, apply `chimera-ideator` to stack first-principles ideas iteratively across domain boundaries (e.g. Verlet springs + DF tissue tensors + Voxel rig severance).


### The Panel of Experts Review Protocol
No upgrade, new skill, or architectural optimization is adopted or merged into production without formal clearance across the 5 evaluation criteria:
1. 🛡️ **Breakage & Safety Guardian (`qa-peer-auditor` - Pro):** *Will it break existing code, invalidate tests, or cause subtle regressions?*
2. 🔧 **Remediation Specialist (`chimera-core-integrator` / Skinner):** *Does it fix known bugs, eliminate friction, or resolve architectural technical debt?*
3. ⚡ **Value & Performance Evaluator:** *Does it deliver measurable runtime speedups, token economy, or cognitive fidelity?*
4. 📐 **Design & Invariant Alignment Officer (`reference-coordinator`):** *Does it align 100% with the Master PRD and the 4 unbreakable invariants (zero Godot in Core, 60Hz ticks, 0-alloc DoD, lock-free double buffering)?*
5. ⚖️ **Risk vs. Reward Arbiter:** *Is the implementation overhead and complexity justified by the payoff? What are the edge failure modes?*

### Zero Silent Rejection Policy (Mandatory User Escalation)
No LLM, Panel of Experts seat, or swarm subagent may unilaterally reject, drop, or silently omit any requested feature, mechanic, or architectural proposal:
1. **Never Discard in Silence:** If an LLM or Panel identifies critical risks, invariant conflicts, or high complexity with a feature, it is strictly forbidden from silently omitting or rejecting it.
2. **Mandatory User Escalation:** The agent MUST explicitly present the concern to the user: state the exact technical friction, lay out viable engineering mitigations or alternative architectures, and ask the user for the final decision.
3. **Supreme User Authority:** The USER holds absolute executive authority over all feature inclusions and trade-offs. Agents serve as advisors, analyzers, and sparring partners—they warn and suggest, but NEVER unilaterally veto or drop features without user approval.


### Meta-Assessment: Scanning & Research Ability Self-Audit
Alongside the workspace scan, the agent audits its own cognitive and information-retrieval performance:
- Are file reads targeted to avoid context token waste? (e.g. Using AST symbol extractors vs dumping whole files)
- Are search queries discovering relevant cross-chat staging artifacts accurately?
- Are cross-conversation state handoffs reflecting true delta coverage without omissions?

### The Tri-Council Multi-Domain Expert Panels & "Challenge Me" Sparring Protocol
All conversations must actively challenge suboptimal ideas, stress-test user directions, and provide prompt optimization candidates:
1. **Council 1: First-Principles Natural Sciences:**
   - *Evolutionary Biologists:* Trophic carrying capacity, niche competition, Kleiber's metabolic scaling, natural selection, continuous trait drift.
   - *Statistical & Quantum Physicists:* Entropy, thermodynamics, Fourier heat diffusion grids, phase transitions, wave functions, Planckian thermal curves.
2. **Council 2: Specialist Game Systems Designers:**
   - *Dwarf Fortress Macro Architect:* Geological stratigraphy, fluid pressure, shear/compressive yield tensors, historical chronicle ledgers.
   - *RimWorld Micro-Psychology & Narrative Director:* Need-decay curves, mood break Poisson hazard accumulators, social fight escalation, storyteller tension.
   - *Rain World Autonomous Ecology Specialist:* Predator-prey fear/aggression memory vectors, territorial boundaries, diluvian hazard cycles, den refuge controllers.
   - *Minecraft Voxel & Spatial Engine Designer:* Greedy chunk meshing, swept AABB collision, 3D DDA raycasting, 60Hz tick budgets.
3. **Council 3: Zero-Allocation Engine & Software Architecture:**
   - *High-Performance C# / DoD Architect:* Pointer arithmetic, unmanaged struct packing, memory cache locality, zero GC heap allocation in hot loops.
   - *Model-View Separation & Thread Concurrency Guardian:* Pure C# backend, lock-free `DoubleBufferedSnapshot`, atomic swaps.

### Prompt Review & Upgraded Prompt Candidates
When reviewing user prompts or architectural decisions:
- Point out potential bugs, performance cliffs, or anti-patterns explicitly.
- Provide copyable **Upgraded Prompt Candidates** that refine specifications, add mathematical constraints, or break down massive tasks into safe staging steps.

- **Response Ending Mandate:** Every reply must conclude with:
  1. **Process & Skill Improvement Scan** (Including Tri-Council critiques & prompt upgrades)
  2. **Summary of Recent Actions**
  3. **Next Planned Run / Immediate Next Steps**
