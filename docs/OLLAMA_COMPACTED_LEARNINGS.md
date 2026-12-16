# Local Ollama Compacted Blunder & Research Digest

> **Generated:** 2026-12-16T20:04:45+13:00 | **Status:** `OK` | **Model:** `qwen2.5-coder:7b` | **Convos:** 245 | **Events:** 781 | **Compacted:** 15
> **8-Signal Totals:** negation_pivot=28, persistence=1, proxy_hardcode=14, omission=0, scope_constraint=23, redo_mismatch=5, standing_blunder=132
> **Auto-Ingest Contract:** Next Watchdog/agent run reads this compact digest first instead of raw `transcript.jsonl` files.

| Convo | Step | Real Blunder | Covered | Topic | Root Cause | Tier-1 Gate / Rule Delta |
|---|---:|:---:|:---:|---|---|---|
| `b61dbcb3` | 1061 | yes | no | Godot Engine Upgrade | Unclear communication on upgrade status | Verify upgrade status and document |
| `7c45f4f4` | 471 | yes | no | GitHub CLI Command Error | gh CLI not installed | Install GitHub CLI |
| `606587dd` | 98 | no | no | Chapter Audit and Management | Lack of clear instructions on how to handle completed chapters. | Implement a system to mark chapters as completed and skip them in future workflows. |
| `b61dbcb3` | 0 | no | no | Project God Frontiers | None | none |
| `8ac74de0` | 0 | no | no | Git repository error | Git command executed outside a git repository | Ensure the command is run in a valid git repository directory |
| `8ac74de0` | 200 | yes | no | Launch Studio | User confusion about launching the studio | Develop a GUI or a simple script to launch the studio |
| `7c45f4f4` | 473 | yes | no | Git Push Error | GitHub CLI not installed | Install GitHub CLI and try again |
| `7c45f4f4` | 483 | yes | no | Git Authentication | Command 'gh' not recognized | Install GitHub CLI or ensure it's in the PATH |
| `403a1c24` | 33 | yes | no | Script Template Design | Lack of hostile canary checks and oversight | Implement a hostile canary check in the script template design process. (Rule: Add a rule for including a hostile canary check in script templates.) |
| `f43d3590` | 0 | yes | no | Understanding diverse minds | Lack of clear scope and boundaries | Refine the scope and ensure ethical guidelines |
| `96f13775` | 0 | no | no | File Writing Command | Incorrect file path or command | None |
| `74d83624` | 0 | no | no | File Writing Command | Incorrect file path or command | none |
| `6844b7f1` | 0 | yes | no | Rule-Bloat Purge | Script execution policy bypass and script file path | Review script execution policy and file paths |
| `6844b7f1` | 173 | yes | no | AI task automation | Incorrect model selection for the task | Revert model selection to Gemini 4 Neon (XHigh) for this task |
| `6844b7f1` | 220 | yes | no | Script Compilation for Stale Books | Lack of default script execution and hook intercepts | Add run_tests_compact.ps1 to default scripts and ensure hook intercepts are in place |

- **`b61dbcb3` step 1061 (offline):** Unclear if upgrades were purged from GitHub
- **`7c45f4f4` step 471 (offline):** The user attempted to use the 'gh' command for GitHub authentication, but it was not recognized because the GitHub CLI was not installed on the system.
- **`606587dd` step 98 (skipped):** The user needs guidance on how to identify and manage chapters that are already completed to avoid redoing work.
- **`8ac74de0` step 0 (offline):** The error occurred because the git command was run in a directory that is not part of a git repository. This is a common error when trying to use git commands in the wrong directory.
- **`8ac74de0` step 200 (offline):** User wants a user-friendly way to launch the studio without using terminals.
- **`7c45f4f4` step 473 (offline):** The user attempted to push to GitHub using the `git push` command, but encountered an error because the GitHub CLI (`gh`) is not installed on the machine.
- **`7c45f4f4` step 483 (offline):** The 'gh' command is not recognized, indicating it's not installed or not in the system's PATH.
- **`403a1c24` step 33 (offline):** The current script template design lacks a hostile canary check to ensure sub-agents are not cheating or being lazy. This can lead to missed issues.
- **`f43d3590` step 0 (skipped):** The request is too broad and lacks specific focus, leading to potential misinformation and ethical concerns.
- **`96f13775` step 0 (offline):** The user attempted to write a file using a command that was not recognized or was incorrectly formatted.
- **`74d83624` step 0 (offline):** The command appears to be a file writing command, but the path and file name are not specified correctly.
- **`6844b7f1` step 0 (offline):** The script path and execution policy bypass are not standard and could pose security risks.
- **`6844b7f1` step 173 (offline):** The user changed the model to Claude Sonnet 5.5 (Low) for a task that requires high computational resources, leading to inefficiency.
- **`6844b7f1` step 220 (offline):** The user attempted to rebuild audiobooks and PDFs using each book's own compile script but encountered issues due to missing default script execution and lack of hook intercepts.
