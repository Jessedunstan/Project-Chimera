# Workflow, Token & Productivity Upgrade Plan (Chimera + Antimatter)

> **Author:** `3 - SKILL UP & WATCHDOG` | Tags: `[MEASURED]` checked this turn | `[VENDOR]` third-party/vendor claim | `[INFER]` my reasoning, not a fact.
> **Honesty note:** I cannot see your Antigravity plan, limits or billing and I have no verified price list, so **no dollar-savings figure is claimed anywhere below**. Only measured byte/time numbers are quoted.

## 1. Implemented this turn (all in the Watchdog lane: `scripts/`, `docs/`)

| Tool | What it does | Measured result |
|---|---|---|
| `scripts/run_tests_compact.ps1` | Runs `dotnet test`, parses the TRX results, prints totals + failing test names with `file:line` + compile errors only. Full log stays on disk. Exit code mirrors dotnet. | Full solution: raw log **40,010 bytes** -> summary **~356 bytes** (~112x smaller). It also surfaced a real failure the quiet output would bury: `Cartographer_MultithreadedScanning_Scans32x32Region_Under500ms` took 716.65 ms in the full-solution run and passed (9/9) when run alone `[MEASURED]` - a wall-clock threshold test that is load-sensitive (owner: `1 - COMMANDER`, `src/Chimera.Tests/ChimeraCartographerTests.cs:66`). |
| `scripts/chimera_symbol_map.ps1` | `-Name <fragment>`: where is this type/member declared (`file:line`)? `-Outline <file>`: declaration outline with line numbers. **Regex scanner, not a compiler** - treat hits as pointers, then do a ranged `read_file`. | `DfPressurizedHydrologyEngine` -> 2 lines across 579 files; `AabbVoxelCollider.cs` -> a 15-line outline instead of the whole file (it had 595 lines when measured and 612 minutes later - another chat edited it, so quote symbols, not line numbers, for files other chats are editing) `[MEASURED]`. |
| `scripts/check_ai_stack.ps1` | Hardware gate: real GPU/RAM, installed Ollama models, `FITS/TIGHT/NO` table for model classes, context budget estimate, and a check of Antimatter's config against the hardware. | On this machine: RTX 3060 Ti 8 GB, 31 GB RAM; reports **4 Antimatter warnings** (profile `pro` on an 8 GB card, no `num_ctx`, no `keep_alive`, `num_predict` capped at 1024). It is the acceptance gate in `docs/ANTIMATTER_UPGRADE_PROMPT.md` `[MEASURED]`. |

Usage rule (cheap by default): run tests through `run_tests_compact.ps1`, find code with `chimera_symbol_map.ps1` before `read_file`, run `check_ai_stack.ps1` before recommending any model.

## 2. What the two videos actually give us (page metadata read this turn)

- `19bPFaUszM0` "This Is What \$6,528 of Claude Fable 5.2 Tokens Can Create in ONE Week": 1 week, final meter **12.66 billion tokens = \$6,528 at API prices**, Unreal Engine **5.9**, cloud PC with 24 GB VRAM, five Claude Ultra subscriptions, a second model (GPT-6.2 Astra in Codex) used for second opinions `[MEASURED]`.
  - Arithmetic: \$6,528 / 12,660 M tokens = **~\$0.52 per million tokens blended** `[INFER]`. That is far below a typical fresh-input price, which suggests most tokens were cheap cached re-reads. Lesson for us: **stable prefixes and short sessions matter more than shaving words** (we already retire chats at turn 25-30 and keep `AGENTS.md` stable).
  - "Five subscriptions for a \$6.5K API-equivalent" `[MEASURED]` implies subscription capacity is the cheaper way to buy volume than API billing - **if** your plan's limits allow it `[INFER]`; check your own plan limits.
  - A second model reviewing the first = what our read-only Tribunal does; keep it.
- `VI8JvxE0hfk` "This Cost 20x Less Than Fable 5.2 and Looks the Same?": same three games (2D slingshot, 3D lava surf, survival sandbox), about 3 hours each; Stefan's stack (Claude Fable 5.2 + paid 3D/image/audio tools) cost **\$522 more** than Max's (Gemini 4 Neon + cheaper tools) `[MEASURED]`. `[MEASURED]` Transcript details (read via the on-page transcript, host-verified): totals were **\$558 vs \$37 across the three games**, Hunyuan3D was Max's free asset generator and needed Blender/Mixamo cleanup - see `docs/AI_ASSET_PIPELINE_BLUEPRINT.md` section 5.

## 3. Items from my earlier replies that I am deliberately NOT implementing (Zero Silent Rejection)

| Earlier suggestion | Decision | Why |
|---|---|---|
| Godot MCP live-inspection server | **Deferred** | Lives in `src/Presentation.Godot` (Commander lane), real engineering cost, and the existing headless capture scripts + compact test output already cover most of the need. Revisit only if measured token logs show scene-state dumps dominating. |
| "Prefix caching / KV cache saves 80-90%" | **Dropped as a claim** | Cannot verify Antigravity internals; the only evidence is the \$0.52/M blended figure above. |
| "Retire chats at turn 25-30" | **Already in place** | `AGENTS.md` + `HANDOFF_PROTOCOL.md`. |
| "Add MCP client / context compaction to Antimatter" | **Wrong - already exist** | `agent/skills/mcp_bridge.py:18`, `agent/compactor.py:14`. The real gap is that several are unwired (see the Antimatter prompt). |
| `qwen2.5-coder:32b` "sweet spot" | **Wrong for your hardware** | 8 GB VRAM; stay on 7B and fix context settings. |
| Recipe 6 (slope walking) "coming next" in my physics summary | **Wrong - already landed** | `AabbVoxelCollider.EvaluateCoulombSlopeTraction` and `ProjectOntoSlopeTangent` exist in `src/Chimera.Core/Physics/AabbVoxelCollider.cs` (find them with `scripts/chimera_symbol_map.ps1 -Name SlopeTangent`); commit `88f8c2f` `[MEASURED]`. |

## 4. Owners for the remaining work

- `1 - COMMANDER`: decide whether to loosen/stabilise the 500 ms Cartographer timing assertion (flaky under load).
- `2 - TEST SEED & R&D`: `src/Staging/MeshVoxelizer/` per `docs/AI_ASSET_PIPELINE_BLUEPRINT.md` section 4.
- **Antimatter chat:** `docs/ANTIMATTER_UPGRADE_PROMPT.md` (acceptance gate: `check_ai_stack.ps1` prints `warnings=0`).
