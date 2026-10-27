---
name: chimera-assessor
description: >-
  Assesses next implementation steps, evaluates cognitive complexity and token demands, determines
  whether a task must be branched into an isolated deep-dive conversation with a dedicated staging folder
  (e.g., DF macro-sim, RimWorld psychology, Rain World ecology), and pairs with FLOW-Tier to route optimal LLM models.
---

# Chimera Assessor Skill (`chimera-assessor`)

The **Assessor** is executed at the very start of every FLOW iteration. It acts as the strategic triage engine for Project Chimera, determining whether an objective can be solved safely within the current conversational context or whether it must be branched into an isolated conversation with a dedicated staging directory.

```mermaid
flowchart TD
    TaskIn[Incoming Goal / Prompt] --> AssessComplexity{Cognitive Scope & Research Depth?}
    
    AssessComplexity -->|Localized / Incremental| InChat[Execute In Active Chat via FLOW-Swarm]
    AssessComplexity -->|Exhaustive / Multi-Pass Research| BranchOut[Branch Out to Dedicated Conversation]
    
    InChat --> TierSelect[Assign Subagent Model Tiers: Pro vs Flash]
    BranchOut --> StageSetup[1. Create Staging Directory in src/Staging/<Module>]
    StageSetup --> PromptGen[2. Select Dedicated Chat Persona & Bootstrap Prompt]
    PromptGen --> Sandbox[3. Implement & Perfect in Isolation]
    Sandbox --> Gatekeeper[4. Pass to chimera-core-integrator Before Core Commit]
```

---

## 1. Branching Assessment Criteria

A task **MUST** be branched into a dedicated conversation when ANY of the following criteria are met:
1. **Exhaustive Reverse-Engineering / Math Mapping:** Requires analyzing deep mechanics from source games (e.g., mapping all Dwarf Fortress geological, hydrologic, and thermodynamic interaction matrices).
2. **Multi-Pass Iterative Prototyping:** Requires more than 3-4 iterative passes to achieve mathematical or unmanaged memory perfection before code touches `Chimera.Core`.
3. **Risk of Core Contamination:** Code involves experimental algorithms, unverified memory layouts, or new physics that have not yet been proven zero-allocation or 60Hz deterministic.
4. **Context Budget Protection:** The work will generate extensive research manifests, decompilation dumps, or multi-thousand line data tables that would bloat the main conversation context.

---

## 2. Staging Folder Protocol

When a task branches off, it **MUST NOT** directly edit `src/Chimera.Core`. Instead:
1. Work is developed inside an isolated staging directory: `src/Staging/<SubsystemName>/` (e.g., `src/Staging/DwarfFortressGeology/`, `src/Staging/RainWorldCreatureMemory/`).
2. All research notes, data dictionaries, unit tests, and candidate structs remain in the staging folder.
3. Only when the subsystem passes all invariant gates, achieves 100% test coverage, and is audited by [`chimera-core-integrator`](../chimera-core-integrator/SKILL.md) is it compiled and moved into `src/Chimera.Core/`.

---

## 3. Model Tier Routing Matrix (Integrated with FLOW-Tier)

Every assessed task is paired with the optimal model tier:
- **`pro`**: Complex unmanaged memory layouts, differential equation math, multi-body kinematics, independent QA peer auditing, Core integration gating.
- **`flash`**: Rapid prototyping, staging folder boilerplate, manifest collation, test runner scripting, living wiki sync.
- **`flash_lite`**: File searches, regex scans, raw token dumps.
