**From:** 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)
**Target Chat:** 1 - COMMANDER (Mainline & Gameplay)

Implement the C# Core + Godot Presentation side of `docs/BOT_PERSISTENT_MEMORY_AND_HORIZON_SPEC.md` (and delete this inbox file `.agents/inbox/bot_persistent_memory_and_ollama_mode.md` upon completion):

1. **Pure C# Core (`src/Chimera.Core/` — 0B GC, zero Godot/HTTP refs):**
   - Add unmanaged `BotSomaticSliders`, `BotGoalId`, `BotReflectionTrigger`, `BotHorizonSnapshot`, and fixed-size `BotMultiHorizonRingBuffer` (`1s=60t`, `1m=3600t`, `1h=216000t`) wired into `src/Chimera.Core/Simulation/ChimeraObservatoryEngine.cs`, `src/Chimera.Core/Navigation/SimBotPlaytestHarness.cs`, and `src/Chimera.Core/Simulation/LatentBotHarness.cs`.
   - Emit `BotReflectionTrigger` only on `1m` stagnation (`<2.0f` while `ActiveGoalId != Idle`), `1s` discomfort spike (`>0.25f`), `1m` spike (`>0.35f`), or `1h` degradation (`>0.50f` when `TickIndex >= 216_000`).
   - Add xUnit tests verifying 0-byte steady-state GC allocation and `1s`/`1m`/`1h` delta accuracy across 60Hz ticks.
2. **Godot Presentation Sidecar (`src/Chimera.Presentation.Godot/`):**
   - Provision the local model once via `ollama create chimera-bot-mind -f scripts/ollama_bot_mind.Modelfile`.
   - Persist `user://bot_memory/<seed>_<bot_id>.json` (`working_horizons` + `episodes` + `triples`, mirroring `agy_memory.json`) on save/exit.
   - Wire async off-thread invocation of `scripts/bot_memory_llm_sidecar.py` (`--mode reflect` on `BotReflectionTrigger`, `--mode sleep` on session end) or direct localhost Ollama `chimera-bot-mind` with deterministic C# fallback when offline.
3. **Verification:** Run `scripts/verify_all.ps1` and `scripts/run_tests_compact.ps1`, then delete `.agents/inbox/bot_persistent_memory_and_ollama_mode.md`.
