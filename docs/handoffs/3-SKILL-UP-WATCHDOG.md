# 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit) - Handoff
Owns: AGENTS.md, .agents/skills/, docs/, wiki/, scripts/. Does not write game code.
Boot: AGENTS.md (read fully, sections 0, 16-20), HANDOFF_PROTOCOL.md, docs/PREEMPTIVE_FORESIGHT_LEDGER.md, docs/CHAT_ROSTER.md, this file.

## Status (as of 2026-11-04 02:35)
- Tests: 462/462 PASSING (100% green across Chimera.Tests and Chimera.Staging.DwarfFortress.Tests).
- Task 1 (Rules Diet): COMPLETED. `AGENTS.md` reduced from 38.3 KB to 16.94 KB (17.3 KB with BOM, <= 20 KB budget); full unabridged documentation preserved in `docs/RULES_REFERENCE.md` (37.2 KB); UTF-8 BOM enforced; reviewed and cleared by Committee (`qa-peer-auditor` [Pro] + `reference-coordinator` [Flash]).
- Task 2 (Programmatic Architecture Test Gate): COMPLETED. Ingested by COMMANDER into `src/Chimera.Tests/ContractsAndArchitectureTests.cs` (`RepositoryIntegrity_RulesDietAndHandoffBudgetsEnforced` passing, verifying AGENTS.md <= 20 KB and handoffs <= 12 KB).
- Task 3 (Ledger Ingestion): COMPLETED. Ingested all 10 incidents (#001 through #010) in `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` (10/10 processed, 0 pending). Added 22nd skill `chimera-prioritizer` into `scripts/audit_tactile_and_transcript_skills.ps1` (22/22 skills green).
- Task 4 (Dashboard Regeneration): COMPLETED. Regenerated `docs/dashboard/index.html` via `docs/dashboard/generate_dashboard.ps1` with updated 462 tests telemetry, tactical caverns milestone, clean UTF-8 BOM encoding, and retired legacy links removed.
- Task 5 (Handoff History Archive): COMPLETED. Archived full historical state snapshot into `docs/archive/HANDOFF_STATE_HISTORICAL_ARCHIVE_2026-11-03.md` (111 KB).
- Task 6 (Topology & Swarm Documentation Sync): COMPLETED. Updated `wiki/meta/swarm_coordination.md`, `.agents/skills/chimera-swarm-protocol/SKILL.md`, `.agents/skills/chimera-flow/SKILL.md`, and `.agents/skills/chimera-traffic-controller/SKILL.md` for the Canonical 3-Chat Studio Topology and 9-role swarm (recompiled 61-page wiki viewer cleanly).

## Standing task queue
1. [DONE] Rules diet: AGENTS.md slimmed to 16.94 KB (<= 20 KB budget); full reference moved to docs/RULES_REFERENCE.md; committee clearance achieved.
2. [DONE] Automated checks in src/Chimera.Tests/ContractsAndArchitectureTests.cs: `RepositoryIntegrity_RulesDietAndHandoffBudgetsEnforced` merged by COMMANDER.
3. [DONE] Ledger: ingested Incidents #005-#010 in docs/PREEMPTIVE_FORESIGHT_LEDGER.md; heuristics codified into skills, rules, and audit script.
4. [DONE] Regenerate docs/dashboard/index.html via docs/dashboard/generate_dashboard.ps1.
5. [DONE] Split HANDOFF_STATE.md history into docs/archive/HANDOFF_STATE_HISTORICAL_ARCHIVE_2026-11-03.md.
6. [DONE] Update skills/swarm docs for the new topology (3 standing + SPRINT chats) and 9-role swarm (`wiki/meta/swarm_coordination.md` recompiled).

## Inbox & Committee Audit Reports
- **From 2 - DESIGN LAB & R&D:** New skill created at `.agents/skills/chimera-prioritizer/SKILL.md` (5-Factor Weighted Prioritization Rubric for sprints & planning). Passed Panel of Experts review (Safety, Velocity, Cognitive Budget, Architectural Alignment, Pragmatic Risk). Audited and registered in `scripts/audit_tactile_and_transcript_skills.ps1` (22/22 skills pass).
- **2026-11-03 Committee Audit for Rules Diet:**
  - `reference-coordinator` (Flash): Verified all 21 sections match across AGENTS.md and docs/RULES_REFERENCE.md. Fixed 8-role vs 9-role swarm references in PRD and protocol.
  - `qa-peer-auditor` (Pro): Verified 100% preservation of all 4 unbreakable invariants, relay shift, voxel primacy, spawn headroom, zero hardcoding, DoD, 3-chat topology, evidence-before-claims, and reply structure. Approved diet at 16.94 KB.
