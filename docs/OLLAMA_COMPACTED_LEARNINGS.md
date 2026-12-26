# Watchdog-Verified Blunder & Research Digest

> **Generated:** 2026-12-26T19:12:00+13:00 | **Status:** `WATCHDOG_FLASH_VERIFIED` | **Model:** `watchdog-flash-subagents` | **Convos:** 4 | **Events:** 10 | **Compacted:** 10
> **8-Signal Totals:** negation_pivot=1, persistence=0, proxy_hardcode=1, omission=0, scope_constraint=0, redo_mismatch=0, standing_blunder=3
> **Auto-Ingest Contract:** Watchdog + `flash` subagents own root-cause forensics directly from `transcript.jsonl`; local Ollama is restricted to bounded pre-filtering.

| Convo | Step | Real Blunder | Covered | Topic | Root Cause | Tier-1 Gate / Rule Delta |
|---|---:|:---:|:---:|---|---|---|
| `b509677b` | 0 | no | no | Goal Relay Bootstrap | False positive: `/goal` Step-0 handoff matched boilerplate keywords in `harvest_chat_blunders.ps1:125`. | `scripts/harvest_chat_blunders.ps1:125` |
| `b509677b` | 415 | no | no | CI & Dashboard Hub Request | False positive: normal user bug-report/feature request (`Git has failed`) executed cleanly in S416-S469. | none |
| `7d53368b` | 106 | yes | yes | Hallucinated `--proof` Flag & 9h Hang | Agent guessed `--proof` and omitted `NotificationTimeoutSeconds`, hanging Godot 9h. | `scripts/audit_tactile_and_transcript_skills.ps1` + `chimera-toolchain/SKILL.md` (Rule: Use `--capture-<feature>-proof` + `--quit-after=<frames>` + `NotificationTimeoutSeconds`) |
| `7d53368b` | 590 | yes | yes | Roof-Sealed Obsidian Cube Arena | Agent encased `creature_bestiary` in above-ground `49x49x49` obsidian cube, hiding TEST SEED terrain/sky. | `scripts/audit_tactile_and_transcript_skills.ps1` + `chimera-visual-sentinel/SKILL.md` (Rule: Require sunken/open-top test arenas showing natural TEST SEED terrain) |
| `b509677b` | 472 | no | no | Project God Integration Prompt | False positive: normal feature integration prompt (`MUST always`) completed 10/10 tests & Tribunal. | none |
| `7d53368b` | 232 | yes | yes | Hub/Repo Mismatch & Launch UX | Directed user to playtest without 1-click launch or repo/port disambiguation; user hit wrong hub. | `chimera-prompt-router/SKILL.md` + `chimera-tactile-parity/SKILL.md` (Rule: State exact workspace/port & expose 1-click launch controls) |
| `7d53368b` | 346 | no | no | User Confirmation Check | Normal user check asking if `grill-me` questions were completed; agent verified accurately. | none |
| `c9cdbbc0` | 0 | yes | yes | Dead Code & Bare-Minimum Sampling | Sampled 35/1173 posts, unit-tested `detect_reward_hacking_signals()` without wiring into `TerminalSandbox.execute()`. | `antigravity_oracle_auditor.ps1 -CheckReachability` + Invariant V (Rule: Ban orphan helper tests; require live-entrypoint wiring) |
| `c9cdbbc0` | 100 | yes | yes | Shallow Sampling & Insufficient Subagents | Mined only 35/1173 posts with too few subagents under THRIFT, prompting `/bullshit` + `/do-all`. | `goal-packs/SKILL.md` (`RESEARCH` Parallel Fan-Out) + `do-all/SKILL.md` (Rule: Use parallel specialist fan-out for multi-source corpus dives) |
| `665d98f6` | 0 | no | no | ChimeraForge Cross-Workspace Brief | False positive: external `ChimeraForge` `/goal` prompt bypassed `harvest_chat_blunders.ps1:118`. | `scripts/harvest_chat_blunders.ps1:118` |

- **`b509677b` step 0 (flash-verified):** Fixed `harvest_chat_blunders.ps1:125` to skip `^/(goal|do-all)` Step-0 handoff prompts.
- **`b509677b` step 415 (flash-verified):** Ollama misclassified normal user report; agent fixed IPv6, 7 dashboard HTMLs, and CI workflow cleanly.
- **`7d53368b` step 106 (flash-verified):** Promoted into `audit_tactile_and_transcript_skills.ps1` (`--proof` ban) and `.agents/skills/chimera-toolchain/SKILL.md` (`MainWorld.ProofArgs.cs` flags).
- **`7d53368b` step 590 (flash-verified):** Enforced by `audit_tactile_and_transcript_skills.ps1` (DesignLab ban), `VISION_CRITIC_RUBRIC.json` (enclosed-cube `hardRejectCriteria`), and `chimera-visual-sentinel/SKILL.md`.
- **`b509677b` step 472 (flash-verified):** No blunder; agent ported systems, codified 5-Stage Creature Pipeline, and passed `verify_all.ps1`.
- **`7d53368b` step 232 (flash-verified):** Promoted into `chimera-prompt-router/SKILL.md` (workspace/port disambiguation) & `chimera-tactile-parity/SKILL.md` (1-click launch).
- **`7d53368b` step 346 (flash-verified):** No blunder.
- **`c9cdbbc0` step 0 (flash-verified):** Enforced by Invariant V & `C:\Users\para-\.gemini\config\scripts\antigravity_oracle_auditor.ps1` (`-CheckReachability` orphan-helper gate).
- **`c9cdbbc0` step 100 (flash-verified):** Enforced by `goal-packs/SKILL.md` (`RESEARCH` Parallel Fan-Out via `run_workflow` / `flash_lite`) and `do-all/SKILL.md`.
- **`665d98f6` step 0 (flash-verified):** Fixed `harvest_chat_blunders.ps1:118` to skip `ChimeraForge` and non-Chimera `**Workspace:**` briefs.
