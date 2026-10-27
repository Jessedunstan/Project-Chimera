# Project Chimera — Software Engineering Wiki System PRD
*Document Version: 1.0.0 | Date: 2026-10-27*
*Author: Reference Coordinator & Lead Software Architect*

---

## 1. Executive Summary & Problem Statement

### 1.1 Context & Problem
Project Chimera is a large-scale, ultra-high-performance 3D Voxel Simulation Engine combining the architectural depth of **Minecraft Java Core**, **Dwarf Fortress**, **RimWorld**, and **Rain World**. Development is conducted through an AI Agent Swarm across multiple sequential and parallel conversations. 

In complex, multi-agent AI software development, traditional documentation fails due to four chronic failure modes:
1. **Context Drift & Hallucination:** As conversational context windows expand and compact, LLMs lose precision on low-level contracts, structs, and file boundaries, leading to hallucinated APIs.
2. **Documentation-Code Divergence:** Code is refactored or deleted while documentation remains static, creating an outdated "ghost" specification that misleads subsequent sessions.
3. **Sprawl & Redundant Duplication:** LLMs prompted to document features often generate redundant, disconnected files without updating canonical indices, resulting in fragmented tribal knowledge.
4. **Link Rot & Broken Graphs:** Relative markdown links break when files are relocated or renamed without automated validation.

### 1.2 Objective
To engineer an autonomous, self-healing, living **Software Engineering Wiki System** in `wiki/` that:
- Acts as the definitive Single Source of Truth (SSOT) across all sessions and agent chats.
- Incorporates rigorous Docs-as-Code principles, atomic doc-code update invariants, and hierarchical navigation.
- Embeds standardized architectural diagrams (C4 model, Mermaid class block diagrams, waterfall roadmaps).
- Operates symmetrically: consumable by human developers and writable/navigable by LLM subagents through a dedicated skill (`chimera-wiki-manager`).

---

## 2. Comprehensive Research: LLM-Driven Software Wikis

### 2.1 Theoretical Framework & Best Practices
Our research synthesizes five established computer science and documentation paradigms:

1. **Docs-as-Code & Living Documentation (Martraire, 2019):** Documentation co-exists with executable source code in version control. Every change to source code must atomically commit corresponding documentation changes in the same logical changeset.
2. **The C4 Architecture Model (Brown, 2018):** Architecture is hierarchically visualized across Context (System), Containers (Assemblies/Processes), Components (Subsystems/Modules), and Code (Classes/Structs/Interfaces).
3. **Ward Cunningham’s WikiWikiWeb Principles (1995):** Open editing, universal bidirectional linkability, peer-level refactoring, and transparent provenance.
4. **Atomic Zettelkasten + Hierarchical Taxonomy:** Every page addresses a single cohesive architectural or domain concept ("Atomic Note"), nested under a deterministic directory tree with parent breadcrumb navigation.
5. **Context Window Optimization for LLMs:** LLMs process structured, dense markdown with explicit file links, typed tables, and ASCII/Mermaid block diagrams far more reliably than prose-heavy narratives.

### 2.2 LLM Failure Modes & Engineered Mitigations

| Failure Mode | Root Cause | Engineered Mitigation in Project Chimera |
|---|---|---|
| **API Hallucination** | LLM predicts method signatures from memory without grounding. | Every wiki page embeds exact C# class, struct, and method definitions verified against `dotnet build`. |
| **Silent Drift** | Code modified in `src/` without updating `wiki/`. | Mandatory Pre-Handoff Wiki Sync Invariant in `chimera-wiki-manager` skill; QA auditor checks doc freshness. |
| **File Sprawl** | Agent creates `new_notes.md` instead of updating canonical page. | Strict Category Taxonomy (`architecture/`, `simulation/`, `presentation/`, `roadmap/`, `meta/`) + `wiki/README.md` catalog hub. |
| **Broken Graph** | Relative paths changed or missing anchors. | Relative markdown links verified with forward slashes (`[File](../../src/Chimera.Core/...)`). |
| **Multi-Agent Collision** | Concurrent swarm agents overwrite each other's documentation. | Swarm file ownership protocol: only 1 agent owns a given wiki file per task. |

---

## 3. Wiki Taxonomy & Directory Structure

All wiki files reside in `wiki/` at the repository root:

```text
wiki/
├── README.md                                  # Wiki Front Door, Navigation Hub & Index
├── architecture/
│   ├── application_block_diagram.md          # Complete Class/Interface/Struct Block Diagram
│   ├── model_view_isolation.md               # Pure C# Core vs Godot 4 Presentation Decoupling
│   └── double_buffered_snapshot.md           # Lock-Free Concurrency & Memory Model
├── simulation/
│   ├── geology_and_materials.md              # Dwarf Fortress Stratigraphy & Yield Tensors
│   ├── psychology_and_social.md              # RimWorld Continuous Mood & Mental Break FSM
│   ├── ecology_and_food_webs.md              # Rain World Trophic Biomass & Hazard Cycles
│   ├── voxels_and_kinematics.md              # Sparse Voxel Chunking, DDA, & Swept AABB
│   └── slider_math_engine.md                 # Universal Slider Equations & Reaction Kinetics
├── presentation/
│   ├── godot_voxel_rendering.md              # Greedy Meshing, Shaders, & Visual Pipelines
│   └── camera_and_input.md                   # RTS/Commander & Hero First-Person Controls
├── roadmap/
│   ├── waterfall_milestones.md               # Waterfall Milestone Roadmap & Dependencies
│   └── verification_matrix.md                # Test Suites, Benchmarks, & Invariant Audits
└── meta/
    ├── wiki_guidelines.md                    # LLM & Human Guidelines for Reading & Editing
    └── swarm_coordination.md                 # 8-Role Swarm Operating Protocol & Handoffs
```

---

## 4. Metadata Standard & Page Schema

Every wiki page must begin with standard YAML frontmatter:

```yaml
---
title: "Page Title"
category: "architecture | simulation | presentation | roadmap | meta"
status: "draft | stable | deprecated"
last_updated: "YYYY-MM-DD"
owner_role: "reference-coordinator | df-simulation | rimworld-psychology | ..."
source_files:
  - "src/Chimera.Core/..."
depends_on:
  - "wiki/.../related_page.md"
---
```

### 4.1 Page Body Structure
1. **Breadcrumbs:** `[Wiki Home](../README.md) > [Category Hub](category.md) > Current Page`
2. **Executive Summary:** 2–3 sentences defining the subsystem's architectural role and invariants.
3. **Application Block Diagram / Class Hierarchy:** Mermaid `classDiagram` or `flowchart TD` showing classes, structs, methods, and relationships.
4. **Core Technical Specifications:** Invariants, mathematical formulas ($\LaTeX$), memory layout, and tick cadence.
5. **Source Code References:** Exact file links to `src/` with line-range anchors.
6. **Verification & Testing Status:** Associated unit and determinism test classes.

---

## 5. Visual Standards & Diagram Protocols

Per system capabilities:
1. **Application Block Diagrams:** Rendered using Mermaid `classDiagram` and `flowchart TD / LR`. Must display namespaces, concrete classes, unmanaged structs, contracts (`interface`), and public method signatures.
2. **Waterfall Charts:** Rendered using Gantt-style directed graphs (`flowchart LR / TD`) and structured waterfall milestone tables showing chronological phases, prerequisites, deliverables, and risk gates.
3. **Data Flow & Concurrency:** Sequence diagrams (`sequenceDiagram`) for thread boundaries (`DoubleBufferedSnapshot<T>`).

---

## 6. LLM Operational Invariants (Wiki Lifecycle Rules)

Whenever an AI agent operates in Project Chimera:
1. **Consult Wiki First:** Before writing or refactoring code, search and read relevant pages in `wiki/`.
2. **Atomic Modification Sync:** 
   - When **adding** a new class, struct, or interface in `src/`, the agent must immediately add it to `wiki/architecture/application_block_diagram.md` and the subsystem page.
   - When **modifying** signatures or semantics, the agent must update the corresponding wiki page in the same response turn.
   - When **deleting** or deprecating code, remove or mark deprecated in the wiki.
3. **Build & Test Verification:** Never update the wiki with code changes that do not pass `dotnet test Chimera.sln`.
4. **Handoff Integration:** Every milestone handoff snapshot (`HANDOFF_STATE.md`) must verify that `wiki/` is 100% synchronized.
