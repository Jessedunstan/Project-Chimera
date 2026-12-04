---
name: chimera-swarm-protocol
description: >-
  Standard operating procedure for initializing, coordinating, and delegating work to the 12-role
  agent swarm (9 builders + 3 read-only Tribunal auditors) in Project Chimera without triggering 429 quota exhaustion or file collisions.
  Use when starting a session, planning multi-file tasks, or delegating parallel work.
---

# Project Chimera — Swarm Coordination Protocol

To maintain architectural purity and avoid context degradation, Project Chimera employs a 12-role agent swarm (9 builders + 3 read-only Tribunal auditors).

---

## 1. Mandatory Session Bootstrap
Every new conversation session starts with a clean subagent registry. As required by `AGENTS.md`:
1. Call `define_subagent` for all 12 roles documented in `docs/SWARM_ROSTER.md` (9 builders with `EnableWriteTools: true` + 3 read-only Tribunal auditors with `EnableWriteTools: false`):
   * `reference-coordinator`
   * `chimera-researcher`
   * `rea-extractor`
   * `df-simulation`
   * `rimworld-psychology`
   * `rainworld-ecosystem`
   * `slider-math-engine`
   * `qa-peer-auditor`
   * `narrator-voice-director`
   * `tribunal-bs-prosecutor` (`EnableWriteTools: false`)
   * `tribunal-registry-auditor` (`EnableWriteTools: false`)
   * `tribunal-prerequisite-gap-specialist` (`EnableWriteTools: false`)
2. Confirm to the user: "Swarm initiated: 12/12 roles defined".
3. Verify the build with `dotnet test Chimera.sln`.

---

## 2. Preventing Rate-Limit (429) Quota Exhaustion
* **Never invoke subagents with heavy models (`inherit` or `pro`) concurrently:**
  Spawning 4+ heavy model sessions simultaneously will trigger `RESOURCE_EXHAUSTED (code 429)`.
* **Subagent Model Policy (FLOW-Tier):**
  - Use `Model: "pro"` for deep algorithmic verification and peer auditing: `qa-peer-auditor`, `df-simulation`, `slider-math-engine`, `rainworld-ecosystem`, `rimworld-psychology`.
  - Use `Model: "flash"` or `Model: "flash_lite"` for reference, extraction, docs, and boilerplate: `reference-coordinator`, `chimera-researcher`, `rea-extractor`.
* **Staged / Controlled Concurrency:**
  Limit concurrent active subagents to 1–2 at any given time. Wait for a subagent to report its completed diff and verified unit tests before launching the next role.

---

## 3. Strict File Ownership Rules
* Every subagent task must explicitly state which files the subagent owns and may create/edit.
* **No two concurrent subagents may edit the same file.**
* If a subagent discovers a needed change in a file it does not own, it must report the finding back to the parent agent rather than modifying the file.

---

## 4. Mandatory QA Peer Review
* After implementation work is completed by domain subagents (`df-simulation`, `slider-math-engine`, `rainworld-ecosystem`, etc.):
* Always invoke `qa-peer-auditor` as a read-only auditor to review changed files for:
  - Strict compliance with `chimera-invariants`.
  - Zero compiler warnings (`dotnet build`).
  - 100% test pass rate (`dotnet test Chimera.sln`).
