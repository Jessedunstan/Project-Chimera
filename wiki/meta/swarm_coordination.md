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

## 1. The 8-Role Specialized Agent Swarm

To prevent context drift, hallucinations, and monolithic degradation, Project Chimera organizes development into an 8-role specialized agent swarm:

```mermaid
flowchart TD
    Lead["Parent / Orchestrating Agent"]
    
    subgraph SwarmRegistry["Specialized Swarm Roles (docs/SWARM_ROSTER.md)"]
        RC["reference-coordinator\n(PRD, Naming Dictionary, Wiki Architecture)"]
        REA["rea-extractor\n(RimWorld, Rain World, DF Reverse Engineering)"]
        DF["df-simulation\n(Geology, Raw Materials, History, Voxel Core)"]
        RW["rimworld-psychology\n(Mood Curves, Mental Breaks, Social Webs)"]
        ECO["rainworld-ecosystem\n(Food Webs, Trophic Biomass, Rain Hazard)"]
        MATH["slider-math-engine\n(Continuous Sliders, Thermodynamics, Reaction Matrix)"]
        QA["qa-peer-auditor\n(Independent Invariant Review, Debt Prevention)"]
        VOICE["narrator-voice-director\n(Ollama Narrative Director, Whisper, Piper)"]
    end

    Lead --> RC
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

    SessionA->>SessionA: Complete Phase Milestone & Run Tests (99/99 Passing)
    SessionA->>SessionA: Audit Invariants & Sync wiki/
    SessionA->>State: Overwrite HANDOFF_STATE.md with Snapshot & Fresh Boot Prompt
    SessionA->>Orchestrator: Deliver Close-Out Report & Alert
    Orchestrator->>SessionB: Launch Fresh Session with Boot Prompt
    SessionB->>SessionB: Mandatory Session Bootstrap: Define 8/8 Swarm Roles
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
| `rea-extractor` | Decompilation data extraction, constant tables | `flash` / `flash_lite` | Pattern scanning, raw data dumps. |

---

## 4. Swarm Safety Invariants
1. **Model Policy & Anti-429 Rate Limiting:** Dispatch subagents in serial or batches of 2-3 rather than launching all 8 simultaneously. Match cognitive complexity to the model matrix above.
2. **File Isolation:** No two concurrent subagents may edit the same source file. Each subagent must receive an explicit list of owned file paths.
3. **Mandatory QA Peer Review:** Every feature changeset must be reviewed by `qa-peer-auditor` (running on `pro`) before declaring milestone completion.
4. **Autonomous Context Degradation Watchdog:** If conversation turn count reaches 25-30 turns, orchestrator halts further expansion and triggers `chimera-checkpoint-handoff`.
