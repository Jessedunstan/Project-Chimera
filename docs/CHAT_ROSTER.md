# Project Chimera - Chat Roster and Paired-Relay Operating Model
(Supersedes the earlier 8-chat draft. Authoritative rules: AGENTS.md sections 18 and 19.)

## Standing chats (max 3)
| Chat name | Role | Owns |
|---|---|---|
| `1 - COMMANDER (Mainline & Gameplay)` | Builds mainline features, sets priorities, arbitrates, spawns sprints, integrates results | `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/` (incl. `MainWorld.cs`), `src/Chimera.Tests/`, `docs/MASTER_PLAN_SYNC.json` |
| `2 - TEST SEED & R&D` (open only when needed) | Deep isolated math prototyping & TEST SEED verification | `src/Staging/<Module>/` and `TESTS/` only |
| `3 - SKILL UP & WATCHDOG` | Rules, skills, wiki, dashboard, audits | `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, `scripts/` |

## Sprint side-chats (temporary, max 2 open)
Name: `SPRINT: <slice> - <goal>`. Examples of slices: Voxel World, Hero/Fluids/Physics, Colony/Construction, Creatures/Ecology, Combat/Anatomy.
Lifecycle: COMMANDER writes the sprint prompt -> sprint chat runs the paired relay (Core -> Godot -> verify) -> writes a hand-back block in HANDOFF_STATE.md -> COMMANDER integrates -> chat is closed.

## Terms
- **Workstream:** one lane of work with its own block in HANDOFF_STATE.md and entry in `docs/MASTER_PLAN_SYNC.json` `activeWorkstreams`.
- **MainWorld.cs:** the main Godot script that boots the world, runs the 60 Hz sim thread, input and HUD. Sole owner: COMMANDER. Others file Hook Requests.

## Sprint prompt template (COMMANDER fills the brackets)
```text
You are a SPRINT chat for Project Chimera: [SLICE] - [GOAL].
Follow AGENTS.md bootstrap, then read: HANDOFF_STATE.md (all streams; your block + Hook Requests),
HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, wiki/README.md, docs/CHAT_ROSTER.md, AGENTS.md sections 18-19,
docs/MASTER_PLAN_SYNC.json, and these wiki pages: [PAGES].
You OWN only these files: [FILE LIST]. Do not edit MainWorld.cs; put Godot code in new files and file a Hook Request.
Work as a paired relay (Core contract+tests -> Godot consumer -> dotnet test + headless boot -> wiki+handoff), ready to
work in BOTH layers. Definition of Done (AGENTS.md s19.1) applies: do not stop at backend-only or visual-only.
Run a 5-10 step sprint autonomously. Finish by writing a HAND-BACK block in HANDOFF_STATE.md and tell the user to
return to 1 - COMMANDER.
```
