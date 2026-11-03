---
title: "Agent Swarm Architecture & Cross-Chat Coordination"
category: "meta"
status: "stable"
last_updated: "2026-10-27"
owner_role: "reference-coordinator"
source_files:
  - "docs/SWARM_ROSTER.md"
  - ".agents/skills/chimera-swarm-protocol/SKILL.md"
  - "HANDOFF_PROTOCOL.md"
depends_on:
  - "wiki/README.md"
---

# Agent Swarm Architecture & Cross-Chat Coordination

[Wiki Home](../README.md) > Meta > Swarm Coordination

---

## 1. The 9-Role Specialized Agent Swarm

To prevent context drift, hallucinations, and monolithic degradation, Project Chimera organizes development into a 9-role specialized agent swarm:

```mermaid
flowchart TD
    Lead["Parent / Orchestrating Agent"]
    
    subgraph SwarmRegistry["Specialized Swarm Roles (docs/SWARM_ROSTER.md)"]
        RC["reference-coordinator\n(PRD, Naming Dictionary, Wiki Architecture)"]
        RES["chimera-researcher\n(Deep-Log, Transcript, Git History L.E.A.P.)"]
        REA["rea-extractor\n(RimWorld, Rain World, DF Reverse Engineering)"]
        DF["df-simulation\n(Geology, Raw Materials, History, Voxel Core)"]
        RW["rimworld-psychology\n(Mood Curves, Mental Breaks, Social Webs)"]
        ECO["rainworld-ecosystem\n(Food Webs, Trophic Biomass, Rain Hazard)"]
        MATH["slider-math-engine\n(Continuous Sliders, Thermodynamics, Reaction Matrix)"]
        QA["qa-peer-auditor\n(Independent Invariant Review, Debt Prevention)"]
        VOICE["narrator-voice-director\n(Ollama Narrative Director, Whisper, Piper)"]
    end

    Lead --> RC
    Lead --> RES
    Lead --> REA
    Lead --> DF
    Lead --> RW
    Lead --> ECO
    Lead --> MATH
    Lead --> QA
    Lead --> VOICE
```

---

## 2. Cross-Chat Lifecycle & Handoff Protocol

Conversations with LLM assistants have an optimal window (~25 to 35 turns). To maintain continuity across chats:

```mermaid
sequenceDiagram
    autonumber
    participant SessionA as Active Conversation Session
    participant State as HANDOFF_STATE.md & wiki/
    participant Orchestrator as Orchestrating Agent / User
    participant SessionB as Fresh Conversation Session

    SessionA->>SessionA: Complete Phase Milestone & Run Tests (462/462 Passing)
    SessionA->>SessionA: Audit Invariants & Sync wiki/
    SessionA->>State: Overwrite HANDOFF_STATE.md with Snapshot & Fresh Boot Prompt
    SessionA->>Orchestrator: Deliver Close-Out Report & Alert
    Orchestrator->>SessionB: Launch Fresh Session with Boot Prompt
    SessionB->>SessionB: Mandatory Session Bootstrap: Define 9/9 Swarm Roles
    SessionB->>SessionB: Run dotnet test Chimera.sln (Verify Baseline)
    SessionB->>SessionB: Resume Roadmap Execution with 100% Context Fidelity
```

---

## 3. The FLOW Master Protocol & Model Allocation Matrix

Under the **FLOW Master Protocol** (`.agents/skills/chimera-flow/SKILL.md`), tasks are routed to the optimal model tier balancing token efficiency and reasoning depth:

| Swarm Role | Primary Domain | Assigned Model Tier | Rationale |
|---|---|---|---|
| `qa-peer-auditor` | Invariant audit, determinism, concurrency review | `pro` | Auditor must have high reasoning capacity to catch subtle DoD regressions. |
| `df-simulation` | C# voxel memory, yield tensors, stratigraphy | `pro` | Complex pointer/span data layouts, memory alignment, zero heap allocations. |
| `slider-math-engine` | Differential equations, allometric scaling, physics | `pro` | Flawless mathematical accuracy without floating-point drift. |
| `rainworld-ecosystem` | Autonomous food webs, 3D pathfinding integration | `pro` | Multi-agent state machines, A* navigation graphs, den cycles. |
| `rimworld-psychology` | Continuous mood curves, thought memory pools | `pro` | High-order curve math, unmanaged memory pooling. |
| `narrator-voice-director` | Ollama JSON schema contracts, audio pipelines | `flash` | Schema formatting, high throughput text processing. |
| `reference-coordinator` | PRD consistency, wiki navigation, naming dictionary | `flash` | Markdown indexing, architectural synthesis, token-efficient. |
| `chimera-researcher` | Deep logs, conversation transcripts, git history | `flash` | Context-free extraction via L.E.A.P. protocol without polluting parent chat. |
| `rea-extractor` | Decompilation data extraction, constant tables | `flash` / `flash_lite` | Pattern scanning, raw data dumps. |

---

## 4. Swarm Safety Invariants
1. **Model Policy & Anti-429 Rate Limiting:** Dispatch subagents in serial or batches of 2-3 rather than launching all 8 simultaneously. Match cognitive complexity to the model matrix above.
2. **File Isolation:** No two concurrent subagents may edit the same source file. Each subagent must receive an explicit list of owned file paths.
3. **Mandatory QA Peer Review:** Every feature changeset must be reviewed by `qa-peer-auditor` (running on `pro`) before declaring milestone completion.
4. **Autonomous Context Degradation Watchdog:** If conversation turn count reaches 25-30 turns, orchestrator halts further expansion and triggers `chimera-checkpoint-handoff`.

---

## 5. The Panel of Experts (Innovation & Optimization Clearance)

Whenever any chat or agent proposes a new skill, architectural upgrade, or optimization, it must clear the 5-member Panel of Experts:

```mermaid
flowchart TD
    Upgrade["Proposed Skill / Upgrade / Optimization"] --> Panel["The Panel of Experts"]
    
    subgraph PanelMembers["5 Core Clearance Checks"]
        G1["1. Safety & Breakage Guardian (qa-peer-auditor [Pro])\nWill it break code or invalidate tests?"]
        G2["2. Remediation Specialist (chimera-core-integrator)\nDoes it fix existing bugs or technical debt?"]
        G3["3. Performance & Value Evaluator\nDoes it deliver measurable speedups or token savings?"]
        G4["4. Design Alignment Officer (reference-coordinator)\nDoes it align 100% with PRD and 4 Invariants?"]
        G5["5. Risk vs Reward Arbiter\nIs runtime complexity justified by the payoff?"]
    end
    
    Panel --> G1
    Panel --> G2
    Panel --> G3
    Panel --> G4
    Panel --> G5
    
    G1 --> Clearance{All 5 Gates Cleared?}
    G2 --> Clearance
    G3 --> Clearance
    G4 --> Clearance
    G5 --> Clearance
    
    Clearance -->|Yes| Adopt["Adopt Upgrade into Workspace Skills & Core"]
    Clearance -->|No| Reject["Reject / Require Architectural Revision"]
```

---

## 6. The Tri-Council Multi-Domain Expert Panels & "Challenge Me" Protocol

All conversations in Project Chimera are mandated to act as active, skeptical sparring partners rather than passive "yes-men":

```mermaid
flowchart TD
    UserDir["User Prompt / Feature Proposal"] --> TriCouncil["Tri-Council Multi-Domain Deliberation"]
    
    subgraph Council1["Council 1: First-Principles Natural Sciences"]
        EB["Evolutionary Biologist (Ecology, Trophic Caps, Kleiber's Law)"]
        QP["Quantum & Statistical Physicist (Thermodynamics, Fourier Grids, Entropy)"]
    end
    
    subgraph Council2["Council 2: Specialist Game Systems Designers"]
        DFM["Dwarf Fortress Macro Architect (Geology, Fluid Pressure, Yield Tensors)"]
        RWM["RimWorld Micro-Psychology Director (Mood Sliders, Poisson Breaks)"]
        RWE["Rain World Autonomous Ecology Specialist (Predator Memory, Rain Hazard)"]
        MCV["Minecraft Voxel & Spatial Engine Designer (Greedy Meshing, Swept AABB)"]
    end
    
    subgraph Council3["Council 3: Zero-Allocation Engine & Software Architecture"]
        DOD["High-Performance C# / DoD Architect (Span<T>, Unmanaged Layouts, Zero GC)"]
        MV["Model-View & Thread Concurrency Guardian (DoubleBufferedSnapshot, Pure Core)"]
    end
    
    TriCouncil --> Council1
    TriCouncil --> Council2
    TriCouncil --> Council3
    
    Council1 --> Critique["Skeptical Critiques & Downstream Risk Analysis"]
    Council2 --> Critique
    Council3 --> Critique
    
    Critique --> Upgrades["Formulate Upgraded Prompt Candidates (Copyable in Chat)"]

---

## 7. The Canonical 3-Chat Studio Topology & Sprint Side-Chats

To eliminate multi-chat file collisions and cognitive clutter, Project Chimera enforces a strict **Canonical 3-Chat Studio Topology** with authorized temporary sprint side-chats governed by `1 - COMMANDER` (AGENTS.md §§18–19 & `docs/CHAT_ROSTER.md`):

```mermaid
flowchart TD
    Cmd["👑 1 - COMMANDER (Mainline & Gameplay)\nOwns: src/Chimera.Core/, src/...Godot (MainWorld.cs), Tests, docs/MASTER_PLAN_SYNC.json\nSets priorities, runs qa-peer-auditor, integrates sprints"]
    Stg["🔬 2 - STAGING R&D (Isolated Deep-Sim)\nOwns: src/Staging/<Module>/ ONLY\nPrototyping complex new math; submits candidates to Commander"]
    Wdg["🛡️ 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)\nOwns: AGENTS.md, .agents/skills/, docs/, wiki/, scripts/\nHardens guardrails, ingests foresight ledger, tracks DoD"]
    Spr["⚡ SPRINT: <slice> - <goal> (Temporary, max 2)\nSpawned by COMMANDER; Paired relay (Core + Godot);\nNever edits MainWorld.cs; hands back via HANDOFF_STATE.md"]

    Cmd -->|Spawns paired-relay slice| Spr
    Spr -->|Submits Hand-Back block| Cmd
    Stg -->|Submits staged math candidate| Cmd
    Wdg -->|Audits invariants & guardrails| Cmd
```

### Core Execution Rules:
1. **Reading from Handoffs at Boot:** Every standing chat inspects its dedicated file in `docs/handoffs/` (`1-COMMANDER.md`, `2-STAGING-RND.md`, `3-SKILL-UP-WATCHDOG.md`) and `docs/MASTER_PLAN_SYNC.json` on session boot.
2. **5–10 Step Sprint Formulation:** Agents do not halt after single micro-edits. Before executing, they formulate an explicit 5–10 step sprint queue.
3. **Autonomous Non-Stop Execution:** The agent executes the entire queue in sequence, handling intermediate build issues and running local test gates without micro-polling the user.
4. **Paired Relay & Definition of Done:** Features must satisfy all 5 criteria of the Definition of Done (Core + tests + Godot consumer + visible effect + green build + wiki/handoff sync).
5. **Updating Handoffs:** On turn completion, each chat atomically updates its dedicated handoff file and `HANDOFF_STATE.md`.
```
