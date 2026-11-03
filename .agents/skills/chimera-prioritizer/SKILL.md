---
name: chimera-prioritizer
description: >-
  Deterministic 5-factor scoring rubric and prioritization engine for Project Chimera. Evaluates candidate
  features, mechanics, and sprint proposals against tactile sandbox primacy, invariant compliance, emergent
  cross-pillar synergy, and implementation readiness to guide Commander and sprint queue planning.
---

# Chimera Prioritizer Skill (`chimera-prioritizer`)

The **Chimera Prioritizer** is the objective, mathematical scoring engine and sprint queue selector for Project Chimera. It eliminates subjective whim and prevent "ghost features" or premature narrative polish by scoring candidate tasks against the **Project Chimera Laws and Architectural Invariants**.

```mermaid
flowchart TD
    Candidates["Candidate Backlog & Ideas\n(Staging Ideas, PRD Features, New Mechanics)"] --> RubricCalc["5-Factor Weighted Rubric\n(Tactile, Invariant, Synergy, Readiness, Friction)"]
    
    RubricCalc --> ScoreEval{Calculated Score S (1.0 - 5.0)}
    
    ScoreEval -->|S >= 4.0| Greenlit["Greenlit for Immediate Sprint\n(Add to 1-COMMANDER.md Sprint Queue)"]
    ScoreEval -->|3.0 <= S < 4.0| StagePrototype["Stage in src/Staging/<Module>/\n(Prototype Math & DoD Structs First)"]
    ScoreEval -->|S < 3.0| Backlog["Hold in Backlog\n(Prerequisites or Tactile Depth Missing)"]
```

---

## 1. The 5-Factor Weighted Prioritization Rubric

Every candidate feature is evaluated across five quantitative factors on a 1–5 scale:

$$S = (0.30 \times T) + (0.25 \times I) + (0.20 \times E) + (0.15 \times R) - (0.10 \times F)$$

Where the final score $S \in [1.0, 5.0]$:

| Factor | Name | Weight ($w$) | Description & Scoring Standard |
|---|---|:---:|---|
| **$T$** | **Tactile Sandbox Primacy** | **0.30** | **Mandatory Law (§10.5):** Interactive 3D voxel sandbox gameplay ALWAYS precedes narrative/voice. 5 = Direct 3D physical manipulation (mining, placing, fluid swimming, climbing). 3 = Entity reaction or AI pathfinding. 1 = Abstract menu or background narrative stat. |
| **$I$** | **Invariant & DoD Compliance** | **0.25** | 5 = Pure C# unmanaged structs, 60Hz discrete tick determinism, zero steady-state heap alloc, clean `DoubleBufferedSnapshot` presentation path. 1 = High GC risk, variable float delta times, or Godot leaks into Core. |
| **$E$** | **Emergent Cross-Pillar Synergy** | **0.20** | Bridges the 4 pillars (Minecraft voxels, Dwarf Fortress geology/physics, RimWorld psychology, Rain World ecology). 5 = Bridges 3 or 4 pillars simultaneously. 3 = Bridges 2 pillars. 1 = Isolated single-pillar tweak. |
| **$R$** | **Implementation Readiness** | **0.15** | 5 = All prerequisites landed; can ship in 1 sprint relay (Core + Godot presentation). 3 = Requires 1 minor staging prototype. 1 = Deep unbuilt dependencies. |
| **$F$** | **Friction & Architectural Risk** | **-0.10** | *Negative penalty factor.* 5 = High risk of threading contention, performance cliffs, or large merge collisions. 1 = Zero risk, clean isolated file lanes. |

---

## 2. Execution Timing & Operating Protocol

To balance rigorous prioritization with cognitive context preservation, the engine operates across three distinct triggers:

### Mode 1: On-Demand Invocation (`/prioritize` or Direct Prompt)
Run the full comparative scoring matrix when:
- The user asks to prioritize upcoming work or compare conflicting feature requests.
- Evaluating a batch of candidate ideas from `docs/handoffs/2-STAGING-RND.md` or PRD backlog.
- Outputs the complete markdown table, radar breakdown, and immediate sprint queue recommendations.

### Mode 2: Sprint Boundary & Planning Checkpoint
Executed by `1 - COMMANDER` or `2 - DESIGN LAB & R&D` when:
- Opening a fresh `SPRINT: <slice>` side-chat.
- Refilling the `Next sprint queue` in `docs/handoffs/1-COMMANDER.md`.
- Promoting a staging package from `src/Staging/` to mainline Core.

### Mode 3: Lightweight End-of-Turn Compass Badge (Preserves Context)
> [!IMPORTANT]
> **Anti-Token-Fatigue Invariant:** Do **NOT** print the entire multi-page comparative matrix on routine conversational turns. Doing so bloats conversational context and accelerates token exhaustion.  
> Instead, append a single-line compass badge at the conclusion of development turns:  
> `🧭 **Sprint Priority Radar:** [Top-Scored Next Action] (Score: X.XX/5.0 | Next Relay: Shift N)`

---

## 3. Score Action Gates

- **$S \ge 4.0$ — GREENLIT IMMEDIATE SPRINT:** File directly into `1-COMMANDER.md` under `## Next sprint queue` or spawn a paired-relay sprint chat (`SPRINT: <slice> - <goal>`).
- **$3.0 \le S < 4.0$ — STAGING PROTOTYPE REQUIRED:** Route to `2 - DESIGN LAB & R&D` to build unmanaged memory layouts, algorithms, and tests in `src/Staging/<Module>/`.
- **$S < 3.0$ — BACKLOG HOLD:** Keep in PRD backlog or handoff notes until foundational voxel/tactile systems are ready.
