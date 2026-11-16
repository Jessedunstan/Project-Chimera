---
title: "Professional Game Studio Development Standards"
category: "operations"
---

# Project Chimera — Professional Game Studio Development Standards

> **Document Version:** 1.0.0  
> **Status:** RATIFIED & ACTIVE  
> **Audience:** All Studio Agents, Engineers, Technical Artists, Systems Designers, and Leads  
> **Authority:** `3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)` & `1 - COMMANDER`  
> **Unabridged Reference:** [docs/RULES_REFERENCE.md](../../docs/RULES_REFERENCE.md) | [wiki/index.html](../index.html)

---

## 1. Executive Summary & Studio Philosophy

Project Chimera operates as an elite, high-velocity autonomous game development studio combining AAA technical rigor with deep indie simulation craft (inspired by *Dwarf Fortress*, *Rain World*, and *RimWorld*). To maintain professional studio velocity without architectural decay, technical debt, or context drift, all development conforms to five core pillars:

1. **Tactile Sandbox Primacy:** Playable, interactive 3D voxel sandbox exploration always precedes narrative, audio, or dialogue polish. If an avatar cannot walk, mine, place, and interact with authentic physics in the world, peripheral systems are blocked.
2. **Data-Oriented Design (DoD):** Cache-coherent contiguous memory layouts, unmanaged structs, and pure functions operating on flat buffers replace deep OOP inheritance hierarchies.
3. **Discrete 60Hz Determinism & Zero GC Delta:** Simulation state progresses in discrete fixed micro-ticks (`ulong microTickIndex`) with zero variable float `deltaTime` and zero steady-state heap allocations in inner loops.
4. **Causal & Physical Grounding:** Ghost actions, magical teleports, artificial bounding-box floods, and primitive mesh mockups are prohibited. Interactions are causally modeled across Code, Sim, and Presentation.
5. **Evidence-Before-Claims & Automated Verification:** No feature is completed based on assertion; every pull-request, sprint, or hand-back requires green test runs, headless engine verification, and hardware proof captures.

```
+---------------------------------------------------------------------------------------------------+
|                                  CHIMERA STUDIO LAYERED ARCHITECTURE                              |
+---------------------------------------------------------------------------------------------------+
|  PRESENTATION LAYER (Godot 4.7.2 Mono, C#)                                                        |
|  - Headless/GPU Renderers, PBR Shaders, Micro-Voxel Viewmodels, Audio, UI/HUD, Input Mapping     |
|  - Consumes sim state SOLELY via read-only DoubleBufferedSnapshot<T>                              |
+---------------------------------------------------------------------------------------------------+
                                            | (Lock-free Read Snapshot)
                                            v
+---------------------------------------------------------------------------------------------------+
|  CORE SIMULATION LAYER (Pure C# .NET 8.0, System.Numerics ONLY)                                  |
|  - 60Hz Fixed Micro-Ticks, Zero Steady-State Heap Allocation (Span<T>, unmanaged structs)         |
|  - DfPressurizedHydrology, DfStructuralIntegrity, UniversalKineticStriker, ContinuousSliders      |
+---------------------------------------------------------------------------------------------------+
                                            | (Procedural Derivation)
                                            v
+---------------------------------------------------------------------------------------------------+
|  WORLD & VOXEL STORAGE (Infinite Procedural Streamer)                                             |
|  - VoxelWorld, VoxelChunkStreamer (Seed 1337UL, 68 million km open terrain, zero synthetic boxes) |
+---------------------------------------------------------------------------------------------------+
```

---

## 2. Production Framework & Studio Topology

### 2.1 The Canonical 3-Chat Studio Topology
To prevent merge conflicts, file collision, and cognitive drift across conversational agents, development is structured into a strict three-lane topology:

```
+---------------------+        Dispatches Mini-Labs        +---------------------+
|    1 - COMMANDER    | ---------------------------------> |   2 - DESIGN LAB    |
| (Mainline & Ingest) | <--------------------------------- | (Isolated Deep-Sim) |
+---------------------+         Verified Hand-Backs        +---------------------+
           ^                                                          ^
           |                                                          |
           +--------------------+                +--------------------+
                                |                |
                                v                v
                      +------------------------------------+
                      |       3 - SKILL UP & WATCHDOG      |
                      |   (Meta, Governance, Audit, Wiki)  |
                      +------------------------------------+
```

1. **`1 - COMMANDER (Mainline & Gameplay)`:**
   - **Ownership:** `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/` (including `MainWorld.cs`), `src/Chimera.Tests/`, `docs/MASTER_PLAN_SYNC.json`.
   - **Mission:** Sovereign Dispatcher, Skeptical Integrator & Gatekeeper. Formulates isolated Mini Design Lab prompts for experimental features. Independently builds and verifies hand-backs with non-incremental builds (`dotnet build Chimera.sln --no-incremental`) before committing to mainline.
2. **`2 - DESIGN LAB & R&D (Isolated Deep-Sim)`:**
   - **Ownership:** Strictly sandboxed in `src/Staging/<Module>/`.
   - **Mission:** Prototypes complex math, multi-system frontiers, and prioritization rubrics without touching Core. Validates with isolated xUnit suites.
3. **`3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`:**
   - **Ownership:** `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, `scripts/`.
   - **Mission:** Hardens studio rules, runs automated blunder harvesting across transcript watermarks, enforces Definition of Done gates, tracks living wiki parity, and guards rules size budgets.
4. **Mini Design Lab Side-Chats (`LAB: <Feature>`):**
   - Maximum 2 concurrently active. Sandboxed to `src/Staging/<Feature>/` and dedicated testing dossiers in `docs/dashboard/design_lab/testing/<feature>/`. Concludes by writing structured hand-backs to `HANDOFF_STATE.md`.

### 2.2 Paired Relay Vertical Slices
Professional feature implementation requires end-to-end realization across both pillars. Backend-only or frontend-only implementations are prohibited:

- **Shift 1 (Core Invariant Contract):** Pure C# .NET 8 contract, unmanaged structs, 60Hz discrete tick loop, zero heap allocations, and comprehensive xUnit tests.
- **Shift 2 (Godot Presentation Consumer):** Godot node/presenter consuming the simulation via `DoubleBufferedSnapshot`, custom shaders, micro-voxel viewmodel assets, and player input controls.
- **Shift 3 (Verification & Living Sync):** In-engine GPU proof screenshot, batch test runner, and atomic update of `wiki/presentation/presentation_coverage_matrix.md` and `wiki/index.html`.

### 2.3 Definition of Done (DoD)
No feature or sprint is considered complete until all five criteria are fulfilled:

1. **Pure C# Core Contract:** 60Hz deterministic tick method, zero steady-state GC allocation (`GC.GetAllocatedBytesForCurrentThread() == 0`).
2. **Presentation Consumer:** Godot presentation scene or HUD node reading simulation state via double-buffered snapshot.
3. **Tactile Interaction:** Avatar-facing controls (WASD locomotion, LMB strike, RMB place, 1-9 hotbar) with visible visual feedback.
4. **Green Test Baseline:** 100% green test execution across all solution projects and Godot headless engine boot (exit code 0).
5. **Documentation & Handoff:** Dossier in `docs/dashboard/design_lab/testing/<feature>/` (README, JSON spec, thumbnail, proof screenshot) and hand-back logged in `HANDOFF_STATE.md`.

---

## 3. Data-Oriented Design (DoD) & High-Performance Engineering

### 3.1 Model-View Isolation (Law I)
- `Chimera.Core` contains **zero references** to `Godot`, `GodotSharp`, or rendering/audio namespaces.
- All spatial math in Core uses `System.Numerics.Vector3` and unmanaged primitives.
- Presentation communicates with Core strictly via thread-safe `DoubleBufferedSnapshot<T>`, preventing race conditions and eliminating lock contention across 60Hz simulation ticks and variable-rate display renders.

### 3.2 Discrete 60Hz Determinism & Frame Budgets
- Simulation updates evaluate on discrete integer micro-ticks (`ulong microTickIndex`). Variable floating-point `deltaTime` is strictly forbidden in simulation calculations to prevent non-deterministic physics drift.
- **Frame Budget Target (60Hz = 16.66ms total frame budget):**
  - Core Simulation Budget: `< 2.0ms` per sub-simulation (Hydrology, Cave-In Scanner, Thermal Grid, Acoustics).
  - Voxel Meshing Budget: `< 3.0ms` (using `GreedyVoxelMesher` with 60–80% quad reduction).
  - Presentation & Render Budget: `< 8.0ms`.
  - Margin & Headroom: `> 3.66ms`.

### 3.3 Zero Steady-State Heap Allocation Standard
- Inner simulation loops, raycasts, meshing passes, and collision detection must execute with **0-byte heap allocations** per frame.
- **Implementation Rules:**
  - Prefer `Span<T>` and `ReadOnlySpan<T>` for contiguous buffer slicing.
  - Use `stackalloc` for small temporary scratch buffers (`<= 1024` bytes) within method scopes.
  - Use unmanaged `struct` types with fixed-size buffers (`fixed byte _data[64]`) rather than reference objects or arrays.
  - Employ pre-allocated reusable object pools or static chunk scratch buffers (`ChunkMeshData`) for geometry generation.

### 3.4 Infinite Whole-World Streaming (Law IV & V)
- A "seed" in Project Chimera is never a 32x32 static array or a synthetic bounded box (`Math.Abs(x) == 16`).
- All proving grounds and mainline gameplay run in the infinite continuous streaming world (`VoxelChunkStreamer` + `VoxelWorld` Seed `1337UL`), spanning up to 32-bit coordinate space ($\sim 68\text{ million km}$).
- Fluids flow down natural carved spillways and aquifers into authentic sinks; artificial coordinate boundary clamps are prohibited.

---

## 4. Content & Asset Pipeline Standards

### 4.1 Machine-Readable Naming Conventions
All assets, scripts, dossiers, and tools must follow strict machine-readable naming standards:

| Asset Type | Convention | Example |
| :--- | :--- | :--- |
| **Voxel Blockbench Models** | `snake_case.bbmodel` | `docs/dashboard/design_lab/assets/iron_pickaxe.bbmodel` |
| **PBR & Voxel Shaders** | `snake_case.gdshader` | `src/Chimera.Presentation.Godot/Shaders/horizon_mountain.gdshader` |
| **Godot Scenes** | `PascalCase.tscn` | `src/Chimera.Presentation.Godot/Scenes/MasterSpecimenHub.tscn` |
| **C# Core Contracts** | `PascalCase.cs` | `src/Chimera.Core/Physics/UniversalKineticStrikerEngine.cs` |
| **Design Lab Sprints** | `XX_snake_case` | `docs/dashboard/design_lab/testing/18_micro_seismic_acoustics/` |
| **Canonical Showcase Hubs**| `snake_case` | `docs/dashboard/design_lab/testing/master_specimen_hub/` |
| **Automated Batch Launchers**| `Launch_DesignLab_Scenario_XX_Name.bat` | `Launch_DesignLab_Scenario_18_MicroSeismicAcoustics.bat` |

### 4.2 Authentic Micro-Voxel Artistry (Law X)
- Primitive Godot meshes (`BoxMesh`, `CylinderMesh`) masquerading as in-game items, weapons, or architecture are strictly prohibited.
- Items, weapons, tools, and creatures are authored as authentic discrete micro-voxels.
- **Color Theory & Palette Discipline:**
  - Strictly enforce hue-shifted ramps: warm highlights ($+H$) and cool ambient shadows ($-H$).
  - Maintain at least 3:1 edge-to-plane contrast to ensure crisp readability in dynamic voxel lighting. Zero pillow-shading.
- **Physical Mass Conservation & Wear:**
  - Physical tool mass derives causally from micro-voxel count and material density: $m = \sum V_i \rho_i$.
  - Sharpening on a grindstone grinds tip voxels inward, reducing mass while concentrating contact area $A_{\text{tip}}$ ($45\text{mm}^2 \to 12\text{mm}^2$) in `UniversalKineticStrikerEngine`.

### 4.3 Viewmodel Kinematics & Canted Ergonomics
- First-person viewmodels are rigged with a natural 35°–45° canted grip angle.
- Rendered via a dedicated no-clip depth layer to prevent viewmodels from clipping into nearby voxel walls.
- Striker kinematics evaluate authentic kinetic deflection: bare hands striking granite reflect flesh impact mechanics (high deflection, zero fracture, avatar recoil).

### 4.4 Bidirectional Parity Invariant
- 100% bidirectional parity is enforced between Core simulation registries and Godot presentation catalogs:
  - Every `SimItemArchetypeId` in Core must possess discrete micro-voxel topology in `MicroVoxelItemCatalog`.
  - Every visual item maps to an unmanaged `SimItemInstanceRecord` tracking 64-bit `InstanceId`, entity ownership, and wear.
  - Verified automatically on CI via `Architecture_ItemSimAndPresentation_MustHaveExactBidirectionalParity`.

---

## 5. Automated Quality Assurance & Verification Pyramids

Project Chimera employs an automated multi-tier QA pyramid to eliminate regressions before code merges into mainline:

```
                  +--------------------------------+
                  |   Headless Engine Boots (GPU)  |
                  |  - Godot 4.7.2 Headless Check  |
                  |  - Automated Proof Harvester   |
                  +--------------------------------+
                  |  Frame-Budget Benchmarks & GC  |
                  |  - 0-byte GC Delta Auditor     |
                  |  - < 2.0ms Sub-Sim Budget Test |
                  +--------------------------------+
                  |  Contract & Architecture Tests |
                  |  - Invariant Linters & AST     |
                  |  - Multi-Chat Blunder Ingest   |
                  +--------------------------------+
                  |   Fast Pure C# Unit Tests      |
                  |  - 800+ Discrete xUnit Tests   |
                  +--------------------------------+
```

### 5.1 Automated Quality Gates
1. **Compilation Gate:** `dotnet build Chimera.sln --no-incremental` must pass with 0 errors and 0 warnings.
2. **Unit & Integration Test Gate:** `dotnet test Chimera.sln --no-build` must achieve 100% green pass rate across all assemblies.
3. **Invariant & Linter Gate:** `powershell -ExecutionPolicy Bypass -File scripts/audit_tactile_and_transcript_skills.ps1` must pass all 5 audit stages (frontmatters, tactile components, rules budget, transcript harvest, scenario dossiers).
4. **Optical Integrity & Shader Gate:** Terrain shaders must enforce `cull_back`, strict CCW vertex winding, and top-cap quad generation (`VoxelSliceCapRenderer`) when sliced via `u_slice_y`.
5. **Headless Engine Boot Gate:** Godot Mono console must boot in headless mode with exit code 0 (`Godot_v4.7.2-stable_mono_win64_console.exe --headless --quit`).

---

## 6. Living Documentation & Continuous Foresight

### 6.1 Atomic Code-Doc Synchronization
- Documentation is a living software artifact, not an afterthought. Any change to contracts, schemas, or systems requires an atomic update to the living wiki in `wiki/`.
- Recompilation of `wiki/index.html` via `wiki/build_viewer.ps1` packages all markdown documentation into a zero-CORS offline viewer for instantaneous reference.

### 6.2 Preemptive Foresight Ledger
- The studio tracks all corrections, failure modes, and user directives in [docs/PREEMPTIVE_FORESIGHT_LEDGER.md](../../docs/PREEMPTIVE_FORESIGHT_LEDGER.md).
- Whenever an unexpected failure occurs, agents follow the **Mandatory Root-Cause Forensic Protocol**:
  1. *Exact Forensic Narrative:* Documenting chronology, false assumptions, and drift.
  2. *Key Lessons Learned:* Distilling core engineering principles.
  3. *Permanent Prevention System:* Implementing programmatic invariants and regression tests in `ContractsAndArchitectureTests.cs`.

### 6.3 Pre-Suggestion Deduplication Mandate (Incident #053)
- Agents must never offer menu options or suggest work without first auditing disk (`scripts/`, `docs/`, `src/`).
- Prohibits proposing features that already exist, and prohibits inventing administrative filler tasks. If only 1–2 actionable tasks remain, agents present only those real tasks.

---

## 7. Studio Operational Runbook & Quick Reference

### Standard Verification Sequence
```powershell
# 1. Non-incremental clean solution build
dotnet build Chimera.sln --no-incremental

# 2. Run full solution test suite
dotnet test Chimera.sln --no-build -m:1

# 3. Run Tactile & Scenario Dossier Linter
powershell -ExecutionPolicy Bypass -File scripts/audit_tactile_and_transcript_skills.ps1

# 4. Sweep Transcripts for Blunders & Directives
powershell -ExecutionPolicy Bypass -File scripts/harvest_chat_blunders.ps1

# 5. Recompile Living Wiki Viewer
powershell -ExecutionPolicy Bypass -File wiki/build_viewer.ps1
```

### Protocol Handler Testing Scenario Launch
```cmd
:: Launch any verified Design Lab scenario directly via protocol handler
chimera://launch/18_acoustics
chimera://launch/horizon_impostors
chimera://launch/hotbar_items
chimera://launch/minimap_hud
```
