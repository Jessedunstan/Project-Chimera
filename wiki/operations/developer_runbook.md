---
title: "Developer Operations & Toolchain Runbook"
category: "operations"
status: "stable"
last_updated: "2026-10-28"
owner_role: "df-simulation"
source_files:
  - "Chimera.sln"
  - "run_game.bat"
  - "open_editor.bat"
  - "AGENTS.md"
  - "HANDOFF_STATE.md"
depends_on:
  - "wiki/README.md"
  - "wiki/architecture/model_view_isolation.md"
  - "wiki/meta/swarm_coordination.md"
---

# Developer Operations & Toolchain Runbook

[Wiki Home](../README.md) > Operations > Developer Runbook

---

## 1. Toolchain & Environment Configuration

Project Chimera relies on a self-contained portable toolchain hosted locally in `C:\Users\para-\chimera_tools\`.

### Installed Components:
| Tool | Version / Flavor | Local Path | Purpose |
|---|---|---|---|
| **.NET SDK** | .NET 8.0.33 (x64) | `C:\Users\para-\chimera_tools\dotnet\` | C# Core compilation, unit testing, language runtime |
| **Godot Engine** | Godot 4.7.2 Mono (C#) | `C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\` | 3D Voxel rendering & presentation runtime |
| **Git** | 2.44+ Portable | `C:\Users\para-\chimera_tools\git\` | Distributed version control |
| **Blockbench** | Portable | `C:\Users\para-\chimera_tools\blockbench\` | Low-poly cuboid model & creature design |
| **Ollama** | Portable | `C:\Users\para-\chimera_tools\ollama\` | Local LLM narration and director intent engine |

### Environment Variable Prefix (Mandatory for Shells):
`dotnet` and `godot` reside in portable paths. Prefix terminal sessions with:
```powershell
$env:Path = "C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;" + [Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User")
```

---

## 2. Solution Build & Test Commands

### 2.1 Full Solution Unit & Concurrency Test Suite
Executes all 122 mainline xUnit tests (covering voxel raycasting, greedy meshing, swept AABB physics, 3D A* pathfinding, mood decay, social matrices, and realized ecology):
```powershell
dotnet test Chimera.sln
```

### 2.2 Dwarf Fortress Staging Test Suite
Tests candidate 6-tensor mechanical deformation, subterranean hydrology, hydrothermal phase changes, and cavern stratigraphy:
```powershell
dotnet test src/Staging/DwarfFortress/Chimera.Staging.DwarfFortress.Tests.csproj
```

### 2.3 Headless Godot Presentation Verification
Verifies that the Godot 4 presentation layer boots, loads C# scripts, compiles GLSL shaders, initializes simulation workers, and exits cleanly with **Exit Code 0**:
```powershell
cd src/Chimera.Presentation.Godot
godot --headless --quit --verbose
```

---

## 3. Launching & Debugging Options

### 3.1 One-Click Game Run Scripts
- **[`run_game.bat`](../../run_game.bat)**: Runs solution compilation via `dotnet build Chimera.sln` and starts the live Godot game window.
- **[`run_game.ps1`](../../run_game.ps1)**: PowerShell equivalent with formatted terminal logs and error trapping.

### 3.2 Visual Godot Editor
To inspect scenes (`res://Scenes/World.tscn`), edit materials, adjust sky lighting, or inspect shader uniforms in the official Godot GUI:
- Run **[`open_editor.bat`](../../open_editor.bat)**, or execute:
  ```powershell
  & "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" -e --path "src/Chimera.Presentation.Godot"
  ```

---

## 4. The 4 Unbreakable Architectural Invariants

Every code contribution or staging candidate must adhere strictly to these rules:

1. **Zero Engine Dependencies in `Chimera.Core`:**
   `Chimera.Core` contains ZERO references to `Godot`, `GodotSharp`, or graphical/audio namespaces. Use standard `System.Numerics.Vector3` for spatial math.
2. **Discrete 60 Hz Micro-Ticks:**
   No variable floating-point `deltaTime` inside `Chimera.Core`. All kinematics, physics, and state transitions advance via discrete `ulong microTickIndex` @ 60 Hz ($dt = 1/60\text{ s}$) or 1 Hz simulation ticks.
3. **Zero-Allocation Data-Oriented Hot Loops:**
   Simulation loops running in inner frames must operate over unmanaged blittable structs, pre-allocated buffers, and `Span<T>`. Steady-state heap allocations are forbidden.
4. **Lock-Free Presentation Bridge:**
   The presentation layer reads simulation data exclusively via `DoubleBufferedSnapshot<T>`, ensuring thread safety with zero lock contention and zero torn reads.

---

## 5. Staging Sandbox & Integration Protocol

New experimental features are developed inside isolated staging sandboxes before graduation to Core:
- `src/Staging/DwarfFortress/`: Macro-sim, stratigraphy, tensors, hydrology.
- `src/Staging/RimWorldPsychology/`: Micro-psychology, needs, traits, social web.
- `src/Staging/RainWorldEcology/`: Autonomous food webs, territorial scent grids, memory tensors.

Graduation into `src/Chimera.Core/` is governed exclusively by **PRINCIPLE SKINNER** (`chimera-core-integrator`) following full invariant audits and test passes.

---

## 6. The Authentic Single-Seed Whole-World Testing Standard

To uphold **Law IV (Voxel Primacy & Ground Clearance)** and **Law V (Zero Hardcoding)**, all synthetic sandbox testing environments (such as scenes bounded by `Math.Abs(x) == 16` or mockups) have been decommissioned.

### 6.1 Testing Invariants:
1. **Zero Synthetic Boxes:** All visual, mechanical, and systemic evaluations execute inside the real engine (`MainWorld.cs` via `res://Scenes/World.tscn`) on dedicated seed `3249654f4f44954` (`0x03249654F4F44954` / `226475459341404500`).
2. **Deterministic Teleportation & Testing Commands:**
   Press `[T]` or `[/]` to invoke `MinecraftCommandChat.cs` with in-world test targets:
   - `/test dam` — Warp to gorge spillway to evaluate dam breach hydrology.
   - `/test debris` — Warp to cantilever cavern overhang to evaluate cave-in scanner.
   - `/test magma` — Warp to deep basalt caldera to evaluate thermal kinetics.
   - `/test troglodytes` — Warp to subterranean lake to evaluate swept AABB troglodyte pack pathfinding.
   - `/test forge` — Warp to shelter workstation (Anvil, Forge Hearth, Sandstone Grindstone, Trough).
   - `/test brewery` — Warp to shelter brewery to evaluate crop farming & runic alembic.
   - `/test spire` — Warp to ancient obsidian necromancer spire & dark death slab.
   - `/test spawn` — Reset avatar to surface origin with guaranteed solid footing and open headroom.
3. **Dedicated Launcher & Watchdog:**
   - **Interactive Launcher:** `TESTS\Launch_TestGame_Seed_3249654f4f44954.bat`
   - **Automated Headless Watchdog:** `powershell -ExecutionPolicy Bypass -File scripts/verify_seed_3249654f4f44954.ps1`
     - Validates non-incremental build (0 errors).
     - Boots headless Godot engine for 180 ticks (`--quit-after=180`) on Seed `3249654f4f44954`.
     - Executes 1,000-tick multi-pillar chaos fuzzer and 0-byte GC delta benchmark suites.
     - Exports engine health telemetry to `docs/dashboard/seed_3249654f4f44954_health.md`.

## Token-Cheap Agent Tooling (Watchdog scripts)

- [`scripts/run_tests_compact.ps1`](../../scripts/run_tests_compact.ps1): runs `dotnet test` and prints only totals, failing tests with `file:line`, and compile errors (full log stays on disk).
- [`scripts/chimera_symbol_map.ps1`](../../scripts/chimera_symbol_map.ps1): `-Name <fragment>` finds declarations, `-Outline <file>` lists a file's declarations with line numbers (regex scanner, not a compiler).
- [`scripts/check_ai_stack.ps1`](../../scripts/check_ai_stack.ps1): hardware gate for AI tools (GPU/RAM, Ollama models, FITS/TIGHT/NO table, Antimatter config check).
- [`scripts/audit_unfinished_work.ps1`](../../scripts/audit_unfinished_work.ps1): fixed-point transitive type-reference closure over comment-stripped C# sources from Godot/Narrative/Voice into Core/Staging, generating [`docs/UNFINISHED_WORK_TRACKER.md`](../../docs/UNFINISHED_WORK_TRACKER.md) to expose unwired or forgotten systems.
- Related plans: [AI asset pipeline](../../docs/AI_ASSET_PIPELINE_BLUEPRINT.md), [workflow upgrade plan](../../docs/WORKFLOW_PRODUCTIVITY_UPGRADE_PLAN.md).
