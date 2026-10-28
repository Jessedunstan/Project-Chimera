---
title: "Living Wiki Operating Guidelines & LLM Protocol"
category: "meta"
status: "stable"
last_updated: "2026-10-27"
owner_role: "reference-coordinator"
source_files:
  - ".agents/skills/chimera-wiki-manager/SKILL.md"
  - "docs/PRD_WIKI_SYSTEM.md"
depends_on:
  - "wiki/README.md"
---

# Living Wiki Operating Guidelines & LLM Protocol

[Wiki Home](../README.md) > Meta > Wiki Guidelines

---

## 1. Principles of the Living Wiki

The Project Chimera Living Wiki is designed for dual consumption: human software architects and autonomous LLM agent swarms. It adheres to **Ward Cunningham’s Wiki Principles** and modern **Docs-As-Code** practices.

### Core Tenets:
1. **The Wiki-First Bootstrap Invariant:** As the project scales, LLMs cannot retain sprawling multi-pillar architectures across context limits. Every LLM session in this workspace MUST read [wiki/README.md](../README.md) (and domain sub-wikis) BEFORE interpreting user instructions, anchoring against ground-truth contracts.
2. **Single Source of Truth (SSOT):** No architectural concept exists solely in conversational memory; if it is not documented in `wiki/` or `docs/`, it is not part of the system specification.
3. **Atomic Synchronization:** Any code addition, modification, or deletion in `src/` must be paired with an immediate update to the relevant wiki page in the same conversational turn.
4. **Grounding in Real Code:** Every class, struct, function signature, and formula in the wiki must match executable C# code verified by `dotnet build`.
5. **Navigability & Graph Integrity:** Every page must include breadcrumbs pointing back to [wiki/README.md](../README.md) and use valid forward-slash relative links.

---

## 2. Reading and Navigating the Wiki

### For Humans:
- Start at [wiki/README.md](../README.md) for the master index and system overview.
- Follow category hubs: `architecture/`, `simulation/`, `presentation/`, `roadmap/`, and `meta/`.
- Review [wiki/architecture/application_block_diagram.md](../architecture/application_block_diagram.md) for full system block diagrams.

### For LLMs & Subagents:
- Use the `.agents/skills/chimera-wiki-manager` skill.
- Before modifying or implementing a feature, read the corresponding wiki page to ground your context on existing contracts and invariants.
- Cite file paths with markdown links (e.g. `[VoxelWorld.cs](../../src/Chimera.Core/Voxels/VoxelWorld.cs)`).

---

## 3. The LLM Update Protocol (Preventing Failure & Drift)

```mermaid
flowchart TD
    EditCode["1. Add / Modify / Delete Code in src/"] --> VerifyBuild["2. Verify with dotnet test Chimera.sln"]
    VerifyBuild --> IdentifyDoc["3. Identify Owning Wiki Page(s)"]
    IdentifyDoc --> ApplyDoc["4. Update Page Body, Signatures & Frontmatter"]
    ApplyDoc --> UpdateBlock["5. Update application_block_diagram.md (if symbols changed)"]
    UpdateBlock --> CheckLinks["6. Verify Relative Links & Frontmatter Date"]
```

### Invariant Rules for LLMs:
- **Never fabricate APIs:** Copy signatures directly from C# source files.
- **Never leave orphan files:** If creating a new page, add it immediately to [wiki/README.md](../README.md).
- **Never break invariants:** Check that updates adhere to pure C# Core isolation (zero Godot references in `Chimera.Core`).
- **Update frontmatter:** Set `last_updated: "YYYY-MM-DD"` whenever editing a page.
