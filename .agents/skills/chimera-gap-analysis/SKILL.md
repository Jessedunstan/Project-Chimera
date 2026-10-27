---
name: chimera-gap-analysis
description: >-
  Audits the delta between what existed and what has been created across Chimera.Core, Chimera.Presentation.Godot,
  and documentation. Produces structured gap analysis reports comparing implementation against docs/PRD_MASTER.md.
---

# Chimera Gap Analysis Skill (`chimera-gap-analysis`)

The **Gap Analysis** skill systematically evaluates progress across Project Chimera by comparing the existing baseline against newly implemented subsystems, catching regressions, missing architectural bridges, or deviations from the Master PRD.

```mermaid
flowchart LR
    Baseline["Previous State\n(HANDOFF_STATE.md & Git HEAD)"] --> DeltaEngine["Gap Analysis Engine"]
    Current["Current State\n(src/ & wiki/)"] --> DeltaEngine
    PRD["Master PRD & Dictionary\n(docs/PRD_MASTER.md)"] --> DeltaEngine
    DeltaEngine --> Report["Gap Analysis Report\n(docs/GAP_ANALYSIS_LATEST.md)"]
    Report --> ActionItems["Actionable Backlog & Integration Roadmap"]
```

---

## 1. Analysis Dimensions

Every gap audit examines four distinct axes:
1. **PRD Functional Coverage:**
   - Which specific requirements from `docs/PRD_MASTER.md` are:
     - 🟢 **Fully Implemented & Verified**
     - 🟡 **Partially Implemented / In Staging**
     - 🔴 **Unimplemented / Backlog**
2. **Simulation-to-Presentation Gap:**
   - Are simulation models in `Chimera.Core` exposed via `DoubleBufferedSnapshot<T>`?
   - Is Godot actively rendering all published simulation states (e.g., predator vision cones, hazard barometers, stress levels)?
3. **Architectural Purity & Invariants Gap:**
   - Have any rogue dependencies, float deltaTimes, or heap allocations slipped in?
   - Are all new structs registered in the Living Wiki (`wiki/architecture/application_block_diagram.md`)?
4. **Subsystem Interoperability Gap:**
   - Do the three core game simulations properly cross-feed? (e.g., Does Dwarf Fortress geology dictate Rain World biome flora? Does Rain World hazard stress trigger RimWorld mental breaks?)

---

## 2. Standard Output Format (`docs/GAP_ANALYSIS_LATEST.md`)

When triggered, generate or update `docs/GAP_ANALYSIS_LATEST.md` with:
- **Baseline Commit / Date vs Current State**
- **Newly Implemented Capabilities (The "Created" Delta)**
- **Surfaced Incompatibilities or Unwired Bridges**
- **Immediate Recommended Remediation Steps**
