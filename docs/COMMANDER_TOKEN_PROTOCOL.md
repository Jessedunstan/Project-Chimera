# COMMANDER Token-Thrift Protocol (Dispatcher Mode)

Baseline (10 runs, Nov 26 - Dec 10): ~1.3B cache-read tokens, ~63M fresh input, avg context ~160k, 2,000+ steps/run.
Cost ~ steps x context, so long chats are quadratic. Targets: runs <= 60 steps / <= 80k context; read_file+run_command output share down from ~90%.

## 1. Dispatcher loop (Issue 1 — Zero-Source-Read Commander + Lazy Swarm)
- **Zero-Source-Read Commander:** Commander holds ONLY `docs/handoffs/commander_ledger.md` (goal, current milestone, verdicts, commit hashes, file paths). Commander NEVER reads `src/` source files or raw logs directly; it dispatches `flash` / `flash_lite` workers and reads `<= 300`-token verdicts.
- **Lazy Swarm:** Define swarm roles ONLY when needed or at session bootstrap, and spawn workers ONLY for the active milestone (never spawn idle or speculative workers in parallel).
- Per milestone: write a self-contained brief -> `invoke_subagent` worker (`Model: "flash"`, write tools) -> worker reads/edits/tests/commits and returns <= 300 tokens: PASS/FAIL, commit hash, touched files, first failing `file:line`.
- Hard stop: at 60 steps or ~80k context, update the ledger and retire the chat (replaces the old 150k threshold).
- **Composite Gate:** Use `scripts/verify_all.ps1 [-Filter <expr>]` (or `scripts/run_capped.ps1`) so all builds, tests, `SimRunner`, `verify_seed_3249654f4f44954.ps1`, and audits run in one capped call (`scratch/logs/`).

## 2. Symbol-addressed reads (Issue 2-A)
- Discover: `scripts/chimera_symbol_map.ps1 -Name X` / `-Outline file.cs`. Read: `scripts/read_symbol.ps1 -Name X [-File f]` (body + signature, file:line).
- Fuzzy discovery ("where is X applied?"): invoke subagent `symbol-reader` with `Model: "flash_lite"`; it returns `path:start-end symbol`, never raw files.
- RULE: no whole-file `read_file` on `MainWorld*.cs` or any `src/Chimera.Core/**` file > 300 lines. Use `read_file` with StartLine/EndLine from the tools above.

## 3. Capped command output (Issue 3-A)
- Run builds/tests/long commands via `scripts/run_capped.ps1 -Cmd "<command>"`: full log -> `scratch/logs/*.log`, agent sees exit code + first error matches + 15-line tail (<= 2k chars). Open the log only if the tail is insufficient.
- Do not poll `manage_task`; wait for the completion notification.

## Measure
Re-run the transcript analysis after 3 runs; compare against the baseline above.
## 4. Extractor workflow (SpanIndex, Roslyn-exact)
Tool: `C:\Users\para-\chimera_tools\dotnet\dotnet.exe tools\SpanIndex\bin\out\SpanIndex.dll <cmd>` (rebuild: `dotnet build -c Release -o bin/out` in tools/SpanIndex).
- Worker commands: `index <f>` (exact partition), `query <f> [--ident X|--name RX|--kind K]`, `read <f> <member>`, `refs <dir> <ident>`, `coverage <f> <ranges.json>`.
- Commander-only (workers never run or see these): `inject` (hidden random sentinels, secret manifest), `grade` (sentinels + Roslyn truth), `challenge` (post-hoc random symbols), `verify`.
- Flow: Commander states the predicate -> worker writes/uses an extractor emitting `{"ranges":[{"start":N,"end":M}]}` -> Commander injects sentinels into a copy, runs the extractor on the copy, grades. REJECT = rerun worker with failures in the brief. Every real miss found later is added as a permanent canary.
- Test Separation: the suite in `scratch/spanindex_tests/` was designed by a separate agent and run unmodified by the executor (40/40 verdicts matched after fixes).
- Known weakness: a whole-file range cheat is ACCEPTED (no over-claim penalty). Mitigate by rejecting reports whose claimed lines exceed ~50% of the file unless the predicate matches that much.
- Known limits: `refs` is name-based, not semantic; inactive `#if` regions are indexed as `InactiveRegion`.

## 5. Overnight Pure-Dispatcher Relay (`/work-overnight`)
Reference: `C:\Users\para-\.gemini\config\skills\work-overnight\SKILL.md`. When running `/work-overnight` or an overnight `/goal` relay, Commander stays in **Strict Pure-Dispatcher Mode** (`Model: "flash"` builders/integrators/testers, `Model: "flash_lite"` scouts/Tribunal, `manage_subagents(kill_all)` after each milestone):
1. **Single-Writer File Ownership:** Parallel builders edit disjoint `MainWorld.<Feature>.cs` partials only; shared hubs (`SliderId.cs`, `SliderDefinition.cs`, `.csproj`, `MainWorld.{Startup,SimulationWorker,Process,Commands}.cs`) are wired sequentially by a single dedicated Integrator.
2. **`<1,500`-Line `MainWorld` Partials:** Keep every `MainWorld.<Feature>.cs` partial under `1,500` lines (`MainWorldStructureTests`); split catalogs/commands into a second partial near `1,200` lines.
3. **Sequential Verification + Invariant VI:** Feature implementers never author or grade their own acceptance checks; run `run_tests_compact.ps1` and `verify_all.ps1` sequentially only after all builders/integrators finish.
4. **`HANDOFF_STATE.md` & `docs/archive/` Persistence:** Overwrite `HANDOFF_STATE.md` after every completed phase while always retaining a `docs/archive/` reference (`ContractsAndArchitectureTests`).
5. **429 & Prompt 13–15 Circuit Breakers:** On `429 RESOURCE_EXHAUSTED`, persist `HANDOFF_STATE.md` and halt cleanly with the reset timer (no retry loops); at Prompt 13–15 (or ~120k ctx), update `HANDOFF_STATE.md`, archive a snapshot, and emit a drop-in successor prompt.

