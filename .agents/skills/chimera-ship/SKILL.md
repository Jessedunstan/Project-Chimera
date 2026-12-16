---
name: chimera-ship
description: >-
  Project Chimera vertical-slice shipping pack. Combines Core-to-Snapshot-to-Godot
  relay slices, tactile/voxel parity, and toolchain execution in TEST SEED 3249654f4f44954.
---

# Chimera Ship — Vertical Slice Goal Pack

Use this pack for building, wiring, or fixing gameplay features in Project Chimera.

## 1. Lazy Sprint Bootstrap (Replaces 6-File Stampede)
1. Read **ONLY** your active lane handoff (`docs/handoffs/<your-chat>.md`) and the **top unblocked task** in `docs/PROJECT_GOALS_AND_TODO.md` (`StartLine: 1, EndLine: 80`).
2. Lookup symbols with `scripts/chimera_symbol_map.ps1` and `scripts/read_symbol.ps1` (never whole-file `read_file` on `MainWorld*.cs` or `Chimera.Core` files >300 lines).
3. Define **only** the 1–2 subagents needed for this sprint (never 12 upfront).

## 2. Paired-Relay Vertical Slice (Law III & Law IV)
1. **Core + Unit Tests (`Chimera.Core` / `Chimera.Tests`):** Pure C# (`System.Numerics` only, zero `Godot.*`, fixed 60Hz `ulong microTickIndex`, 0-byte steady-state GC, lock-free `DoubleBufferedSnapshot<T>`).
2. **Godot Consumer (`MainWorld*.cs`):** Wire into authoritative registries and TEST SEED `3249654f4f44954` (`/test <id>`). Real `VoxelWorld` voxels (`MaterialId`)—zero `BoxMesh`/`SphereMesh`/`CylinderMesh` mockups.
3. **Verification:** Run `powershell -ExecutionPolicy Bypass -File scripts/run_tests_compact.ps1` and `dotnet build Chimera.sln --no-incremental` via `scripts/run_capped.ps1`.
4. **Handoff & Wiki Sync:** Stage strictly by sprint lane path (`git add <lane-path>/`), update `HANDOFF_STATE.md`, and pulse `docs/STUDIO_RADAR.json` (<50 tokens).
