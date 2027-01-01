---
name: chimera-do-all
description: Autonomous Multi-Sprint Relay Pipeline for Project Chimera. Triggered whenever the user says "DO ALL". Sequentially plans, executes, verifies, and confirms each milestone in the ordered backlog before automatically advancing to the next.
---

# Chimera Autonomous Multi-Sprint Relay ("DO ALL")

When the user says **"DO ALL"**, Antigravity executes an autonomous sprint relay across the prioritized backlog of milestones without stalling or requiring redundant prompt confirmation between completed tasks.

## The DO ALL Operational Protocol

1. **Active Milestone Identification:**
   - Read the current backlog order and determine the currently active milestone $N$.
2. **Sprint Formulation & Execution (TEST SEED `3249654f4f44954` Exclusive — Incident #067):**
   - Define a clear, scoped vertical sprint for Milestone $N$ targeting the real **TEST SEED (`3249654f4f44954`)** world (Design Labs are permanently eradicated and banned).
   - **Requirements-First & Bi-Directional Sim ↔ 3D Model Parity:** Before creating ANY 3D item, feature, or placeholder, run `/gap-analysis` and register its full interaction contract in `docs/requirements/REQUIREMENTS_LATTICE.json` + `REQ_*.md`. Building a sim feature MUST include its detailed 3D voxel/micro-voxel models; building a 3D model MUST include its Core sim.
   - Implement the Core contract + unit tests (pure C#, 0 alloc).
   - Implement the Godot presentation / consumer + accurate 3D models (`MainWorld*.cs` per `docs/MAINWORLD_FILE_MAP.md` + `MicroVoxelItemCatalog.cs` + `/test <id>` waypoint if applicable).
   - Run tests (`dotnet test Chimera.sln`) and **ALWAYS** run a real-interaction automated bot (`scripts/capture_scene_proof.ps1` / `scripts/patrol_moondream_vision_critic.ps1`) that **physically presses keys, clicks UI/buttons, types real commands, and moves/collides** in `TEST SEED 3249654f4f44954` (no direct internal handler shortcuts), captures fresh screenshots to `TESTS/proofs/<feature>/` in the same pass, inspects them via `read_file`, and passes a **Hostile Anti-Cheat Monitor Subagent** (`EnableWriteTools: false`) auditing the bot script, logs, and screenshots for shortcuts or cheating before declaring Milestone $N$ done.
3. **Completion & Convergence Audit:**
   - Audit whether Milestone $N$ is 100% complete and satisfies its Definition of Done.
   - Confirm explicitly: *"Sprint for Milestone N complete. No additional sprint required for Milestone N."*
4. **Autonomous Advancement (Anti-Premature-Halt Invariant):**
   - **CRITICAL:** Never terminate your turn after completing Milestone $N$ to print a summary or `👉 WHAT I EXPECT FROM YOU NEXT` while backlog milestones remain. Outputting final text with zero tool calls **halts execution** and forces the user to manually nudge you.
   - Instead, commit verified Milestone $N$ atomically, update `update_steps` / `docs/STUDIO_RADAR.json`, and **immediately invoke the first tool calls of Milestone $N+1$ in the same continuous execution chain**.
   - Continue chaining milestones autonomously until all prioritized backlog items in the batch are complete, a hard unresolvable blocker is hit, or a retirement checkpoint is required.

## Identity Resolution Rule
- Specialized chats must strictly declare their canonical identity from `docs/CHAT_ROSTER.md` (e.g., `2 - TEST SEED & R&D`, `3 - SKILL UP & WATCHDOG`, `4 - LANDSCAPE & WORLDGEN`). Legacy `LAB: *` identities are retired per Incident #067.
- Only the root mainline chat pinned as `1 - COMMANDER` may use the identity `1 - COMMANDER`.
