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

## 5. Handoff
At milestone completion, update `HANDOFF_STATE.md` per `HANDOFF_PROTOCOL.md`, including the swarm bootstrap
reminder in the next-session prompt.
