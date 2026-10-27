---
name: chimera-wiki-manager
description: >-
  Standard operating procedure for reading, navigating, and updating the Project Chimera living wiki
  in wiki/. Enforces atomic doc-code synchronization on add, modify, or delete, eliminating hallucination
  and architectural drift across conversational sessions.
---

# Chimera Wiki Manager — Operational Protocol

The Project Chimera Living Wiki (`wiki/`) is the definitive Single Source of Truth (SSOT) across all AI sessions and human developers. Every agent working in this workspace must use and update the wiki continuously.

---

## 1. The Core Wiki Invariant: Atomic Doc-Code Synchronization

> [!IMPORTANT]
> **Code and Wiki changes are atomic.**  
> Whenever you add, modify, or delete a class, struct, interface, algorithm, or invariant in `src/`, you MUST update the corresponding page(s) in `wiki/` within the SAME task or conversational turn.

### Failure Modes Mitigated:
- **API Drift:** Forgetting to record changed parameter signatures or method names.
- **Ghost Code:** Referencing deleted structs or obsolete classes in prompts or subsequent sessions.
- **Orphan Pages:** Creating standalone notes without registering them in `wiki/README.md`.
- **Hallucinated Invariants:** Assuming Godot dependencies exist where pure C# is mandated.

---

## 2. Navigating the Wiki as an LLM

Before implementing any feature or diagnosing an issue:
1. **Check the Index:** Read [wiki/README.md](../../wiki/README.md) to locate the relevant subsystem.
2. **Review Subsystem Architecture:** Read the category page (e.g., `wiki/simulation/voxels_and_kinematics.md`).
3. **Verify the Block Diagram:** Consult [wiki/architecture/application_block_diagram.md](../../wiki/architecture/application_block_diagram.md) to understand dependencies, data flow, and contracts.

---

## 3. The 3-Step Update Protocol (Add, Modify, Delete)

### 3.1 Adding Code
When creating a new file or subsystem in `src/`:
1. Implement the code adhering to `chimera-invariants`.
2. Verify with `dotnet test Chimera.sln`.
3. Locate the corresponding markdown file in `wiki/` (or create a new page if introducing a new subsystem).
4. Update:
   - Frontmatter `source_files` list.
   - Subsystem page with new class/struct breakdown, method signatures, and invariants.
   - [wiki/architecture/application_block_diagram.md](../../wiki/architecture/application_block_diagram.md) with Mermaid class/flowchart nodes.
   - [wiki/README.md](../../wiki/README.md) table of contents if a new page was created.

### 3.2 Modifying Code
When refactoring or extending existing methods/structs:
1. Modify code and run `dotnet test Chimera.sln`.
2. Open the matching wiki page in `wiki/`.
3. Update the method signature, contract, or mathematical formula to match the exact code.
4. Update the `last_updated` date in the page's YAML frontmatter.

### 3.3 Deleting Code
When deprecating or removing code:
1. Delete the code in `src/` and verify compilation.
2. Search `wiki/` for mentions of the deleted identifier.
3. Remove the symbol or mark it `[DEPRECATED]` with migration instructions.
4. Remove obsolete classes from the Mermaid block diagrams in `wiki/architecture/application_block_diagram.md`.

---

## 4. Frontmatter & Markdown Schema Standards

Every wiki page MUST include:
```markdown
---
title: "Subsystem Title"
category: "architecture | simulation | presentation | roadmap | meta"
status: "draft | stable | deprecated"
last_updated: "YYYY-MM-DD"
owner_role: "reference-coordinator | df-simulation | ..."
source_files:
  - "src/Chimera.Core/Path/ToFile.cs"
depends_on:
  - "wiki/category/related_page.md"
---

[Wiki Home](../README.md) > [Category Hub](hub.md) > Subsystem Title
```

---

## 5. Peer Review Audit Check

Before marking any task complete or running a handoff, the agent must confirm:
- [ ] Did `dotnet test Chimera.sln` pass 100%?
- [ ] Were all modified C# types and interfaces updated in `wiki/`?
- [ ] Was [wiki/architecture/application_block_diagram.md](../../wiki/architecture/application_block_diagram.md) kept consistent with actual code?
- [ ] Are all markdown relative links valid?
