# Project Chimera — The Panel of Experts & Continuous Improvement Protocol

This document defines the formal charter, evaluation criteria, and review mechanism for all upgrades, new skills, optimizations, and quality safeguards in Project Chimera.

---

## 1. Executive Mandate

Project Chimera prioritizes **Safety First** without sacrificing agent velocity or cognitive bandwidth. To prevent code corruption, regressions, token fatigue, and hallucinations, every proposed upgrade, skill addition, or workflow automation must be reviewed and cleared through the **Panel of Experts**.

Additionally, on **every prompt and turn**, the orchestrating agent executes:
1. An active **Safety Improvement Scan** of the workspace.
2. A **Self-Assessment of Scanning & Research Abilities** to ensure information retrieval remains sharp, targeted, fast, and token-efficient.

---

## 2. The Panel of Experts Charter

The Panel consists of 5 dedicated perspectives, each with distinct evaluative priorities:

### Seat 1: Safety & Invariant Officer (Safety First)
* **Charter:** Veto authority on any change that creates data corruption, memory leaks, encoding regressions, or breaks build integrity.
* **Evaluation Standard:** Must verify 0 Godot references in Core, 60Hz discrete tick determinism, zero heap allocations in DoD loops, and robust character encoding across all scripts and documents.

### Seat 2: Agent Velocity & Ergonomics Specialist
* **Charter:** Protects agent throughput and developer experience.
* **Evaluation Standard:** Ensures safeguards are **automated and passive** (such as automated xUnit assertions and silent linters) rather than adding multi-turn manual verification checklists that slow down execution or cause loop stalls.

### Seat 3: Cognitive Budget & Anti-Hallucination Auditor
* **Charter:** Defends against context bloat, prompt token fatigue, and model hallucination.
* **Evaluation Standard:** Evaluates whether an upgrade adds token bloat or bloats context. Prefers deterministic scripts, compact diffs, and bounded line-range reads over conversational guessing.

### Seat 4: Architectural & Design Aligner
* **Charter:** Protects the integrity of the 4 Pillars (Minecraft Voxel Engine, Dwarf Fortress Physical Sim, RimWorld Social/Psychology, Rain World Dynamic Ecosystem) and the Universal Slider invariant.
* **Evaluation Standard:** Rejects hardcoded discrete if-else cliffs where continuous normalized sliders belong. Ensures clean Model-View separation.

### Seat 5: Pragmatic Risk-Reward Evaluator
* **Charter:** Prevents over-engineering and premature optimization.
* **Evaluation Standard:** Evaluates whether the proposed upgrade delivers tangible architectural or safety value relative to the maintenance cost of introducing it.

---

## 3. The Continuous Improvement & Self-Assessment Loop

```mermaid
flowchart TD
    TurnStart[Prompt Received] --> ScanWorkspace[1. Workspace Safety Improvement Scan]
    TurnStart --> SelfAudit[2. Scanning & Research Self-Assessment]
    
    ScanWorkspace --> ProposeFix[Identify Opportunities / Guardrails]
    SelfAudit --> RefineTechniques[Targeted Reads, Bounded Queries, Low Churn]
    
    ProposeFix --> ConvenePanel{3. Convene Panel of Experts}
    ConvenePanel -->|Approved| Implement[Implement Guardrail / Skill]
    ConvenePanel -->|Vetoed / Friction Too High| RejectOrRefine[Refine to be Automated & Passive]
    
    Implement --> TestGate[4. Verify with Full Test Suite]
    TestGate --> LivingSync[5. Sync Wiki & Handoff State]
```

---

## 4. Active Safeguard Precedents Cleared by the Panel

| Guardrail / Skill | Safety Verdict | Velocity Verdict | Cognitive Budget Verdict | Decision |
|---|---|---|---|---|
| **`RepositoryIntegrity_NoMojibake...` Test** | Pass (Eliminates Mojibake corruption) | Pass (Runs in 8ms in test suite) | Pass (Zero prompt overhead) | **Approved & Active** |
| **`ModelViewIsolation_CoreAssembly...` Test** | Pass (Guarantees pure C# Core) | Pass (Runs in 1ms via reflection) | Pass (Zero prompt overhead) | **Approved & Active** |
| **`chimera-sentinel` Skill** | Pass (Dynamically provisions safeguards) | Pass (Automated assessment) | Pass (Compact structured cards) | **Approved & Active** |
| **Pure ASCII / HTML Entities in `build_viewer.ps1`** | Pass (Immune to all code pages) | Pass (No runtime overhead) | Pass (Compact clean source) | **Approved & Active** |
