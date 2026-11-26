# 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit) - Handoff
Owns: AGENTS.md, .agents/skills/, docs/, wiki/, scripts/. Does not write game code.
Boot: AGENTS.md (read fully, sections 0, 1-5), HANDOFF_PROTOCOL.md, docs/PREEMPTIVE_FORESIGHT_LEDGER.md, docs/CHAT_ROSTER.md, this file.

## Status (as of 2026-11-25 04:30)
- Tests: 100% green across all 24 projects in Chimera.sln; Godot 4.7.2 headless boot exit code 0.
- Tasks 1–36 (Foundational Governance, Incidents #001–#059, Wiki Viewer, Scenarios 01–36): COMPLETED & CODIFIED. Full historical logs in git history.
- Tasks 37–44 (Scenarios 36–42 Wiki & Proof Verification): COMPLETED. Documented Scenarios 36–42 in living wiki and presentation matrix; automated test gates active.
- Task 45 (DO ALL Relay: Scenario 37 Magma Obsidian Quenching Ingestion, Incident #063 Codification & 849/849 Tests Green): COMPLETED. Documented Thermodynamic Magma Solidification & Obsidian Glass Quenching in `thermodynamics_and_phase_changes.md`, updated `presentation_coverage_matrix.md` and `application_block_diagram.md`, codified Incident #063 in `PREEMPTIVE_FORESIGHT_LEDGER.md`, verified 849/849 tests passing green.
- Task 46 (Epistemic Neural Hypergraph Engine, Gap Auditor & Architectural Test Gate): COMPLETED. Authored foundational schema and initial topology `docs/NEURAL_HYPERGRAPH_TOPOLOGY.json` (24 core nodes, 12 hyperedges, dynamic tension equations). Deployed `scripts/audit_epistemic_hypergraph.ps1` evaluating real-time comparative gap vectors. Added regression test gate `Architecture_NeuralHypergraphTopology_MustExistAndEnforceSchemaAndZeroDrift`. All tests passing green.
- Task 47 (Interactive Neural Hypergraph Visualizer & Live Dashboard Deployment): COMPLETED. Enhanced `scripts/audit_feature_gaps.ps1` and `docs/dashboard/feature_gap_tracker.html` with an interactive Canvas force-directed topological graph engine. Automated HTML refresh wired into `audit_epistemic_hypergraph.ps1`. All 888/888 tests passing green (100%).

## Standing task queue
1. [DONE] Rules codification: AGENTS.md (86 lines, 10.2 KB); full reference in docs/RULES_REFERENCE.md §4.
2. [DONE] Ingest Incident #020 into docs/PREEMPTIVE_FORESIGHT_LEDGER.md (20/20 processed, 0 pending).
3. [DONE] Redirect Staging Frontier A in docs/handoffs/2-STAGING-RND.md (Anti-Den & Hazard Sensing).
4. [DONE] Living wiki sweep: updated Rain World sub-wiki and recompiled wiki viewer (62 pages).
5. [ACTIVE] Standing Autonomous Preemption: Proactively benchmark project architecture against external standards without waiting for user prompting.
6. [ACTIVE] Standing Better-Way Scanning & Friction Elimination: Continuously scan workflows, tooling, and developer ergonomics, maintaining a prioritized list of proactive systemic upgrades (Incident #023).
7. [DONE] Evolutionary Robot Level-Testers & Dwarf Genetics: Implemented somatic polar slider pseudo-feelings, decaying carrot (5x to 0), and population flooding for automated level traversal (see `docs/SOMATIC_SLIDER_REWARD_ARCHITECTURE.md` and `docs/DWARF_GENETICS_AND_EMERGENT_PSYCHOLOGY.md`). All 817 tests green.

## Automated Blunder & Governance Pipeline
- All cross-chat blunders, user corrections, and forensic post-mortems are automatically harvested on bootstrap via `scripts/harvest_chat_blunders.ps1` into `docs/PENDING_BLUNDERS_INGEST.md` (tracked via `docs/transcripts_watermark.json`).
- Manual peer inbox reporting is retired and deprecated; sibling chats are zero-burdened from formatting transmissions.