# 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit) - Handoff
Owns: AGENTS.md, .agents/skills/, docs/, wiki/, scripts/. Does not write game code.
Boot: AGENTS.md (read fully, sections 0, 1-5), HANDOFF_PROTOCOL.md, docs/PREEMPTIVE_FORESIGHT_LEDGER.md, docs/CHAT_ROSTER.md, this file.

## Status (as of 2026-11-09 04:55)
- Tests: 474/474 PASSING (100% green: 416/416 in Chimera.Tests, 58/58 in Chimera.Staging.DwarfFortress.Tests); Godot 4.7.2 headless boot exit code 0.
- Task 1 (Rules Budget & Invariant Density): COMPLETED. AGENTS.md maintained at 86 lines (10,212 bytes, <= 20 KB budget and < 120 lines standard); full unabridged documentation preserved in docs/RULES_REFERENCE.md; UTF-8 BOM enforced.
- Task 2 (Programmatic Architecture Test Gate): COMPLETED. RepositoryIntegrity_RulesDietAndHandoffBudgetsEnforced, WorkspaceSkills_AllSkillFrontmatters_AreSyntacticallyValidYamlAndDelimited, and VoxelTerrainShader_MustUseCullBackAndDepthDrawOpaque active in src/Chimera.Tests/ContractsAndArchitectureTests.cs.
- Task 3 (Ledger Ingestion): COMPLETED. Ingested Incident #020 (Rain World Constant-Rain Cycle & Den Mechanism Rejection) in docs/PREEMPTIVE_FORESIGHT_LEDGER.md (20/20 processed, 0 pending, 19 active invariants).
- Task 4 (Audit Script Enhancement): COMPLETED. scripts/audit_tactile_and_transcript_skills.ps1 updated to verify AGENTS.md < 120 lines, valid YAML frontmatter, and all 23 workspace skills (0 errors).
- Task 5 (Staging Queue Redirection & Inbox Hook): COMPLETED. Alerted 2 - DESIGN LAB & R&D in docs/handoffs/2-STAGING-RND.md inbox and updated Frontier A blueprint (Occasional Natural Disasters & Dynamic Hazard Sensing, e.g. Floods -> High Ground).
- Task 6 (Living Wiki Sweep & Compilation): COMPLETED. Updated wiki/rain_world/README.md and wiki/README.md with Anti-Den Mandate; recompiled 62 living wiki pages into wiki/index.html.

## Standing task queue
1. [DONE] Rules codification: AGENTS.md (86 lines, 10.2 KB); full reference in docs/RULES_REFERENCE.md §4.
2. [DONE] Ingest Incident #020 into docs/PREEMPTIVE_FORESIGHT_LEDGER.md (20/20 processed, 0 pending).
3. [DONE] Redirect Staging Frontier A in docs/handoffs/2-STAGING-RND.md (Anti-Den & Hazard Sensing).
4. [DONE] Living wiki sweep: updated Rain World sub-wiki and recompiled wiki viewer (62 pages).
5. [ACTIVE] Standing Autonomous Preemption: Proactively benchmark project architecture against external standards without waiting for user prompting.
6. [ACTIVE] Standing Better-Way Scanning & Friction Elimination: Continuously scan workflows, tooling, and developer ergonomics, maintaining a prioritized list of proactive systemic upgrades (Incident #023).

## Inbox & Committee Audit Reports
- **[PENDING ACTION] Design Lab Forensic Amalgamation & Systemic Upgrade Proposals (Incidents #024 - #027):**
  - **Source:** `2 - DESIGN LAB & R&D` (Turn 30 Retirement Checkpoint)
  - **Core Friction Vectors Identified:**
    1. *Presentation-Simulation Bypass:* Mining code in Godot scenes (`DebrisProvingGround.cs`) previously set voxels to Air without calling `DfStructuralIntegrityScanner.ScanAndExecuteCaveIns()`, creating floating blocks even though Core already simulated full DF physics.
    2. *Greedy Face-Merging on Continuous Fractions:* `GreedyVoxelMesher` merged fractional fluid quads across adjacent cells, flattening slopes and producing step artifacts instead of smooth water ramps.
    3. *Scenario Redundancy & Clutter:* Embedding cross-scenario jump buttons and duplicate testing folders (`unified_physics/` vs `02_unified_lattice_physics/`) violated strict scenario isolation.
    4. *Cold JIT & Runner Contention in Profilers:* Micro-second spatial profiler unit tests failed due to cold JIT noise evaluation under parallel multi-assembly test runner load.
    5. *PowerShell Script Execution Blocks:* Calling `.ps1` directly from Windows cmd triggers `PSSecurityException` without explicit `-ExecutionPolicy Bypass`.
  - **Actionable Upgrades Proposed for Watchdog Implementation:**
    1. *Safety Invariant:* Add an automated AST architecture test in `ContractsAndArchitectureTests.cs` verifying that presentation block removal routines hook into `DfStructuralIntegrityScanner` or structural physics events.
    2. *Performance / Test Reliability:* Enforce a 64-iteration warm-up and conservative JIT threshold standard across all spatial and performance benchmark tests in `chimera-spatial-profiler`.
    3. *Scenario Folder Linter:* Add an automated check in `scripts/audit_tactile_and_transcript_skills.ps1` verifying zero duplicate directories exist under `docs/dashboard/design_lab/testing/`.
    4. *Scaffolding Ergonomics:* Create `scripts/scaffold_mini_design_lab.ps1` to auto-generate an isolated testing directory, README spec, scenario layout JSON, and 1-click batch launcher for new mini design labs in one command.
- **[COMPLETED] Incident #022 & #023 Ingested:**
  - Codified Mandatory Root-Cause Forensic Protocol ("How Did This Happen?") and Asynchronous File-Backed Sprint Hand-Backs into AGENTS.md §4.
  - Codified Proactive Better-Way Scanning Mandate into AGENTS.md §4 and docs/PREEMPTIVE_FORESIGHT_LEDGER.md.
  - Established standing queue for 3 - SKILL UP & WATCHDOG to generate proactive workflow optimization lists on every cycle.