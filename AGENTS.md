# Project Chimera — Always-On Agent Rules

## 1. MANDATORY Session Bootstrap (do this BEFORE any other work)
Every new conversation in this workspace MUST, in order:
1. Read `HANDOFF_STATE.md`, `HANDOFF_PROTOCOL.md`, and `docs/PRD_MASTER.md`.
2. **Initiate the agent swarm**: call `define_subagent` for ALL 8 roles listed in `docs/SWARM_ROSTER.md`
   (exact names, descriptions, and system prompts are in that file). Subagent definitions do NOT persist
   between conversations, so this must be redone every session.
3. Confirm to the user: "Swarm initiated: 8/8 roles defined" and list the role names.
4. Verify the build (see §3) and report the test count.

Do not skip step 2 even if the user's prompt does not mention the swarm.

## 2. Using the Swarm
- Delegate parallel, file-isolated work to swarm roles via `invoke_subagent` (Workspace: `inherit`).
- Assign each subagent an explicit list of files it owns; no two concurrent subagents may edit the same file.
- After implementation work, always run `qa-peer-auditor` over the changed files before declaring a milestone done.

## 3. Toolchain (dotnet / godot are NOT on the default shell PATH)
Prefix every shell command with:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User");
```
- Tests: `dotnet test Chimera.sln`
- Godot headless boot check: `cd src\Chimera.Presentation.Godot; godot --headless --quit --verbose`
- Tools live in `C:\Users\para-\chimera_tools\` (dotnet 8, Godot 4.7.2 mono, git, ollama, blockbench).

## 4. Unbreakable Invariants
- `Chimera.Core` has ZERO references to Godot or audio runtimes (use `System.Numerics`).
- Discrete ticks only in Core (`ulong microTickIndex` @ 60 Hz); no variable float `deltaTime`.
- Zero steady-state heap allocation in inner simulation loops; unmanaged structs + `Span<T>`.
- Presentation reads simulation state only through `DoubleBufferedSnapshot<T>`.

## 5. Multi-Conversation Handoff & Workstream Protocol
- Best-by limit: 25-35 turns or milestone completion.
- **Mandatory Cross-Conversation Update**: ALL conversations in this workspace (Mainline, Staging, Wiki/Docs, Optimization) MUST update `HANDOFF_STATE.md` whenever completing a milestone, adding files to `src/Staging/`, editing Core/Presentation, or approaching the 25–35 turn boundary.
- **Multi-Stream Workstream Registry**: Never delete or clobber work done by other chats. Update your conversation's dedicated workstream block in `HANDOFF_STATE.md` §3 (e.g., `Mainline Integration`, `Staging: Dwarf Fortress`, `Staging: RimWorld`, `Staging: Rain World`, `Wiki & Docs`). If a workstream block does not exist for your specialized topic, create one.
- **Handoff Packaging**: When closing a session, compile your workstream's delta, alert the user with the close-out summary per `HANDOFF_PROTOCOL.md`, and supply the fresh-boot prompt from `docs/CHIMERA_PROMPTS_BOOTSTRAP.md` or `HANDOFF_STATE.md`.

## 6. The FLOW Master Protocol (Execute on EVERY Prompt & Continue)
All actions must follow the 8-stage FLOW sequence (.agents/skills/chimera-flow/SKILL.md):
1. **FLOW-Assess (Triage & Isolation):** Assess next steps via `chimera-assessor`. If research/refinement is exhaustive or multi-pass, branch to an isolated chat and staging folder (`src/Staging/<Module>`); never commit unverified code to Core.
2. **FLOW-Tier (Model Economics):** Select optimal model tiers for subagents:
   - `Model: 'pro'` for: `qa-peer-auditor`, `df-simulation`, `slider-math-engine`, `rainworld-ecosystem`, `rimworld-psychology`.
   - `Model: 'flash'` for: `reference-coordinator`, `rea-extractor`, docs, and boilerplate.
   - Advise the user if switching the top-level session model to Pro is needed for major architectural decisions.
3. **FLOW-Guard (Invariants):** Verify 0 Godot references in Core, 60Hz discrete ticks, 0 heap allocs in DoD loops, and lock-free snapshots.
4. **FLOW-Swarm (Isolation):** Enforce strict file ownership per subagent; no concurrent file collisions.
5. **FLOW-Verify (Test Gates):** Run `dotnet test Chimera.sln` on any code change. Run headless Godot if presentation changed.
6. **FLOW-Gap (Delta Audit):** Assess delta between existed and created via `chimera-gap-analysis`.
7. **FLOW-Wiki & Handoff (Atomic Multi-Stream Sync):** Synchronize `wiki/` and your workstream section in `HANDOFF_STATE.md` atomically within the same turn as code or research changes.
8. **FLOW-Watchdog (Lifecycle & Progress Reporting):** Actively monitor turn count, trigger `Initiate progress report` when milestones or deltas are reached, and proactively issue handoff alerts before context degrades.

## 7. Mandatory Reply Structure
Every assistant response MUST conclude with:
- **Summary of Recent Actions**
- **Next Planned Run / Immediate Next Steps**
