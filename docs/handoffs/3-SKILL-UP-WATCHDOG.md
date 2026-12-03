# 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit) - Handoff
Owns: AGENTS.md, .agents/skills/, docs/, wiki/, scripts/. Does not write game code.
Boot: AGENTS.md (read fully, sections 0, 1-5), HANDOFF_PROTOCOL.md, docs/PREEMPTIVE_FORESIGHT_LEDGER.md, docs/CHAT_ROSTER.md, this file.

## Status (as of 2026-11-25 04:30)
- Tests: 100% green across all 24 projects in Chimera.sln; Godot 4.7.2 headless boot exit code 0.
- Tasks 1–53 (Foundational Governance, Incidents #001–#066, Wiki Viewer, Scenarios 01–43, Epistemic Hypergraph, Anti-Branching Wave 1 Recipes 1–5, Scoped Staging Invariant & Innovation Scanner): COMPLETED & CODIFIED. Full logs preserved in git history & `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`.
- Task 54 (Continuous Latent Action Sliders & Autonomous SimBot Blueprint): COMPLETED (`docs/LATENT_ACTION_SLIDERS_BLUEPRINT.md`).
- Task 55 (SimBot Continuous Potential Field Navigation Heuristic Blueprint): COMPLETED (`docs/SIMBOT_NAVIGATION_HEURISTIC_BLUEPRINT.md`).
- Task 56 (Phase 10 Roadmap Sprint Brief): COMPLETED (`docs/PHASE_10_ROADMAP_SPRINT_BRIEF.md`).
- Task 57 (Permanent Design Lab Eradication & Single-Test-Seed Sovereignty Law — Incident #067): COMPLETED (Commit `6366435`). Eradicated legacy design-lab testing folders, `design_lab.html`, lab launchers, and 7 lab scripts; codified Incident #067 in `AGENTS.md`, `PREEMPTIVE_FORESIGHT_LEDGER.md`, `audit_tactile_and_transcript_skills.ps1`, and `ContractsAndArchitectureTests.cs`.
- Task 58 (`/chimera-do-all` Multi-Sprint Watchdog Relay & Turn 25 Retirement Checkpoint — 2026-12-03): COMPLETED.
  1. **W1 (Blunder Harvest & Skill Zombie-Lab Purge):** Swept 4 transcripts via `harvest_chat_blunders.ps1`; purged residual legacy lab rules & `sync_lab_sandbox.ps1` references from `chimera-do-all`, `chimera-gap-analysis`, and `chimera-visual-sentinel` skills; hardened `Architecture_DesignLabs_MustBePermanentlyEradicated_AllTestsRunInTestSeedWorld` with automated `.agents/skills/*/SKILL.md` CI linter.
  2. **W2 (Wave 2 Anti-Branching & Innovation Sweep):** Audited 635 C# source files (`audit_anti_branching_simplification.ps1` & `audit_autonomous_innovations.ps1`); upgraded generator script and `docs/EMERGENT_UNIFICATION_MANIFEST.md` marking Recipes 1–5 LIVE IN MAINLINE and formulating Wave 2 Recipes 6–8 (Phase 13.3 Slope-Tangent Surface Walking, Blue-Noise Landmark De-Clustering, and AVX2/SSE2 SIMD Colonist Logistics); flagged zombie `src/Staging/WorldGen/MacroGeometry/Scenes/InfiniteSeedLabWorld.cs` (Friction Score 98) for deletion.
  3. **W3 (Living Wiki & Epistemic Hypergraph Phase 13 Sync):** Added Phase 10.4–13.2 entries (`ColonistLogisticsEngine`, `SimBotPotentialNavigator`, `DetonateStructuralJointEngine`, `ContinuousBiomeBlender`) to `wiki/presentation/presentation_coverage_matrix.md` and `docs/NEURAL_HYPERGRAPH_TOPOLOGY.json` (42 nodes, 25 hyperedges, 22 equilibrium bridges, mean tension 0.132, 65 wiki pages / 179 links verified 0 errors).
  4. **W4 (Handoff Bus Sync & Retirement Ready):** Refreshed `HANDOFF_STATE.md` (61 lines, <150 limit) with Wave 2 Recipes 6–8 for `1 - COMMANDER`; verified all architectural & contract tests green; committed atomically via path-scoped staging. **Successor Chat Boot:** Open a fresh `3 - SKILL UP & WATCHDOG` chat on Turn 1, read this file + `AGENTS.md`, and run `harvest_chat_blunders.ps1` once Commander lands Phase 13.3.
- Task 59 (Global `bullshit` Skill, 8-Seat Subagent Hostile Tribunal, Prerequisite Gap-Blocker & Machine BS-Detector — Incident #068): COMPLETED. Authored universal `C:\Users\para-\.gemini\config\skills\bullshit\SKILL.md` + Global Invariant V in `GEMINI.md`; upgraded `AGENTS.md` to 8-Seat Subagent Hostile Tribunal (adding read-only subagent seats `tribunal-bs-prosecutor`, `tribunal-registry-auditor`, and `tribunal-prerequisite-gap-specialist` in `docs/SWARM_ROSTER.md` with zero-skip turn-exit lock) + 2-Tier Always-On `bullshit` Shield; deployed `scripts/audit_full_job_bs_gate.ps1` and CI gate `Architecture_HostileTribunalAndAlwaysOnBullshitShield_MustBeEnforced`.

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