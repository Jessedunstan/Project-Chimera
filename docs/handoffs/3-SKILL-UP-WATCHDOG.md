# 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit) - Handoff
Owns: AGENTS.md, .agents/skills/, docs/, wiki/, scripts/. Does not write game code.
Boot: AGENTS.md (read fully, sections 0, 1-5), HANDOFF_PROTOCOL.md, docs/PREEMPTIVE_FORESIGHT_LEDGER.md, docs/CHAT_ROSTER.md, this file.

## Status (as of 2026-12-16)
- Tests: Watchdog offline audits green (`audit_rule_conflicts`, `audit_rule_bloat`, `audit_full_job_bs_gate`, `audit_tactile_and_transcript_skills`, `consolidate_learning`).
- Tasks 1–67 (Foundational Governance, Incidents #001–#076, Design Lab Eradication [Incident #067], Living Wiki/Hypergraph, 8-Seat Tribunal + BS Gate, 31-Skill Consolidation, CI/verify_all, and Unfinished Work Tracker): COMPLETED & CODIFIED. Full logs preserved in git history (`722b06e`, `00c1677`, `dc0ffb7`) & `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`.
- Task 68 (15-Prompt Cap Migration, Local Ollama Blunder Researcher/Compactor & Assembly vs. C#/GPU Architecture Debate — 2026-12-16): COMPLETED (`722b06e`). Shrunk max prompt cap `30 -> 15` (`1–9` Healthy, `10–12` Elevated, `13–15` Handoff Imminent) across `GEMINI.md`, `AGENTS.md`, `HANDOFF_PROTOCOL.md`, `docs/RULES_REFERENCE.md`, and skills (enforced via `scripts/rule_canon.json`). Built `scripts/ollama_blunder_researcher.py` (`qwen2.5-coder:7b` / `llama3.2:1b`) + wired into `harvest_chat_blunders.ps1` / `consolidate_learning.ps1` / `auto-learner` / `chimera-meta`. Specialist debate rejected hand-written Assembly in favor of Phase 1 flat `18^3` slab + `.NET 8` intrinsics/bitboards + multi-threaded `DualContourMesher` + `RenderingServer` RID reuse.
- Task 69 (Full-History 8-Signal Correction Sweep, Ollama Compaction & Inbox Cleanup — 2026-12-16): COMPLETED (`5435b30`).
- Task 70 (Chimera-Scoped Harvester, Fail-Closed `REQ_VECTOR_GRAPHICS_AND_SDF`, Full-Tree BS Gate & Hostile Audit — 2026-12-21): COMPLETED (`8975ad0`, plus `REQ-TURN-01..05` in `c393e03`).
- Task 71 (Full Watchdog Sweep, Blunder Re-Ingest & `-File` Param Hardening — 2026-12-22): COMPLETED. Re-ingested `44` transcripts (`9` flagged, `15` Ollama items), verified `audit_requirements_watchdog.ps1` (`51/51 PASS, GAPS=0`), `audit_full_job_bs_gate.ps1` (`0` violations), `audit_hardcoding_and_randomness.ps1` (`0` violations), `audit_tactile_and_transcript_skills.ps1` (`0` errors), `audit_rule_conflicts.ps1` (`PASS`), and `antigravity_gate.ps1 -StrictMode` (`2,162` tests, `96.5%` runtime, `0` Critical Cheats, `3` `[Fact(Skip = ...)]` warnings in `FeatureGapHonestAudit*`). Hardened `audit_requirements_watchdog.ps1` (`[object]$UpdateDocs` for `-File`), tightened `harvest_chat_blunders.ps1` Step-0 filter, and added `c88e2363:280` full-movement-on-unpause to `REQ_ISOMETRIC_TURN_AND_COOP_PAUSE.md`. **Successor Chat Boot:** Read `AGENTS.md` + this file + `docs/OLLAMA_COMPACTED_LEARNINGS.md` first.

## Standing task queue
1. [DONE] Rules codification: AGENTS.md (originally 86 lines, 10.2 KB; compressed to 49 lines / 7.6 KB in `57a52d5`); full reference in docs/RULES_REFERENCE.md §4.
2. [DONE] Ingest Incident #020 into docs/PREEMPTIVE_FORESIGHT_LEDGER.md (20/20 processed, 0 pending).
3. [DONE] Redirect Staging Frontier A in docs/handoffs/2-STAGING-RND.md (Anti-Den & Hazard Sensing).
4. [DONE] Living wiki sweep: updated Rain World sub-wiki and recompiled wiki viewer (62 pages).
5. [ACTIVE] Standing Autonomous Preemption: Proactively benchmark project architecture against external standards without waiting for user prompting.
6. [ACTIVE] Standing Better-Way Scanning & Friction Elimination: Continuously scan workflows, tooling, and developer ergonomics, maintaining a prioritized list of proactive systemic upgrades (Incident #023).
7. [DONE] Evolutionary Robot Level-Testers & Dwarf Genetics: Implemented somatic polar slider pseudo-feelings, decaying carrot (5x to 0), and population flooding for automated level traversal (see `docs/SOMATIC_SLIDER_REWARD_ARCHITECTURE.md` and `docs/DWARF_GENETICS_AND_EMERGENT_PSYCHOLOGY.md`). All 817 tests green.

## Automated Blunder & Governance Pipeline
- All cross-chat blunders, user corrections, and forensic post-mortems are automatically harvested on bootstrap via `scripts/harvest_chat_blunders.ps1` into `docs/PENDING_BLUNDERS_INGEST.md` (tracked via `docs/transcripts_watermark.json`).
- Manual peer inbox reporting is retired and deprecated; sibling chats are zero-burdened from formatting transmissions.