# CLAUDE.md — Project Chimera Instructions for Claude / Claude Code

Read and strictly obey `AGENTS.md`, `docs/CORE_LAWS_AND_TENETS.md`, and the relevant sheet in `docs/requirements/` before writing any code.

## Non-Negotiable Rules
1. **Pure C# Core (`src/Chimera.Core/`):** Zero `Godot.*` or engine rendering/audio hardware APIs (`System.Numerics` only; sound *physics* live in Core, audio *playback* lives in Godot). Fixed 60Hz ticks (`ulong microTickIndex`). Zero steady-state GC allocations (`Span<T>`, unmanaged structs).
2. **Strict Determinism:** Never use `System.Random`, `Random.Shared`, `Guid.NewGuid()`, or `DateTime.Now` in simulation code. Use deterministic hash/SplitMix64 seeded by `(WorldSeed, EntityId, microTickIndex)` so the sim can predict future state and build the 2,000-year timeline.
3. **Zero Faking:** No `BoxMesh`/`SphereMesh`/`CylinderMesh` mockups for terrain/buildings, no stretched 8x8x8 voxel proxies, no hardcoded `MaterialId` ternaries bypassing `MaterialRegistry`, no magic coordinate boxes.
4. **Paired-Relay Definition of Done:** Every feature requires Core + xUnit runtime tests + `DoubleBufferedSnapshot<T>` Godot consumer + player-facing control/effect + hostile read-only gap analysis (closing all recursive prerequisites like bow->arrow->quiver->equip) + requirement doc verification.
5. **Immutable Controls:** Keep WASD/Space/Shift/Ctrl/LMB/RMB/1-9/`[V]`/`[F5]`/`[P]`/`[T]`/`[/]` intact.
6. **Before Finishing:** Run `powershell -ExecutionPolicy Bypass -File scripts/audit_requirements_watchdog.ps1` and `powershell -ExecutionPolicy Bypass -File scripts/run_tests_compact.ps1`.
