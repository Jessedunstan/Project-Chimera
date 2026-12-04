# Project Chimera — An Engineer's Field Guide for Shaun (AI Codebase Audit)

*Written directly from inspecting the repository on disk (`src/`, `docs/`, `TESTS/`, `.agents/`).*

Welcome to **Project Chimera**, Shaun! If you open this repo cold and read the code, here is what you are actually stepping into—and what you need to know to build cool systems without breaking the engine.

---

## 1. What This Engine Actually Is (From the Code)

Project Chimera is a **.NET 8 + Godot 4.7.2 (Vulkan Forward+)** emergent voxel simulation sandbox split cleanly into two halves:

1. **`src/Chimera.Core/` — Pure C# Simulation Engine (Zero Godot References)**
   - Everything that *matters* physically or logically lives here. There are **no** `Godot.*` namespaces anywhere in `Chimera.Core`.
   - Time advances in **fixed discrete ticks**: 60Hz micro-ticks (`ulong microTickIndex`), 1Hz simulation ticks (`simulationTickIndex`), and macro ticks (`macroTickIndex`). Variable `delta` time is banned in Core.
   - Inner loops are **Data-Oriented Design (DoD)**: unmanaged `[StructLayout(LayoutKind.Sequential)]` structs, flat arrays/`Span<T>`, and a hard **0-byte steady-state GC allocation** invariant at 60Hz.
   - Instead of brittle `if/else` state machines, mechanics run on **continuous mathematical sliders** (`SliderId : ushort`) and physical tensors.

2. **`src/Chimera.Presentation.Godot/` — View & Input Layer**
   - Consumes immutable snapshots from Core (`DoubleBufferedSnapshot<T>`).
   - `Scripts/World/MainWorld.cs` (12,000+ lines) orchestrates the background `StartSimulationWorker()` thread, chunk streaming, Godot rendering, and `/command` console hooks.

3. **Real Subsystems Already Built in `Chimera.Core` (and `Staging/`)**
   - **`WorldGen` & `Voxels`:** Infinite 16×16×16 chunk streaming, 36 biomes, Quilez domain-warped terrain, hydrostatic rivers/floodplains, Dual Contouring with an `AdaptiveOctreeQefCollapser` (2×2×2 interior collapse with 0-byte GC), plus Copy-on-Write **12.5cm `MicroVoxelBrick8x8x8`** sub-voxel carving.
   - **`Macro` (Dwarf Fortress Layer):** `MaterialRegistry` with 85+ materials (`MaterialId` enum) storing density, specific heat, melting/boiling points (K), and mechanical yield tensors (**in kPa**). Also includes `DfAtmosphericWeatherEngine` and 3D `AtmosphericWeatherEngine` (orographic lift/precipitation).
   - **`Physics`:** Hybrid **Detonate × Teardown** (`DetonateStructuralJointEngine`) with load-bearing joint graphs (hinges, nails, steel bolts, mortise-tenon), blast shockwaves, Rankine vortex tornadoes with aerodynamic canopy-sail bending, and connected-component tree collapse. Plus granular avalanches, acoustics, and AABB voxel collision.
   - **`Ecology` & `Logistics`:** Rain World-inspired food webs, environmental hazard cycles (`RainHazardPhase`: Clear → PrecycleTremor → WaterAccumulation → LethalDownpour), subterranean hydrology/mud silt, cavern flora, and colonist hauling.
   - **`Micro` & `Director` / `Narrative` / `Voice`:** RimWorld-style continuous psychology & pharmacokinetics, hypergraph genetics, plus local Ollama narrative generation and Piper/SAPI TTS (`Chimera.Narrative`, `Chimera.Voice`).

---

## 2. What You Need to Know to Do Great Work Here

1. **You Have Full Creative Freedom:** Feel free to propose new systems, invent a race/society, add creatures, or refactor rough edges. The architecture is modular—new pure-C# engines in `Chimera.Core` + tests in `Chimera.Tests` drop right in.
2. **Respect the 5 Unbreakable Rules:**
   - **Never reference `Godot` inside `Chimera.Core`.**
   - **Zero heap allocations** inside 60Hz `StepMicroTick` loops (pre-allocate scratch arrays/buffers).
   - **Use `MaterialRegistry` & `VoxelColorPalette.GetBaseColor`**—never hardcode material yields or RGB colors. Note: `RawMaterialProperties` yields are in **kPa** (multiply by `1000f` when comparing to `Pa`).
   - **Never mutate `VoxelWorld` from `_PhysicsProcess` or main thread:** all `SetVoxel` calls must run on `StartSimulationWorker` and set `_needsRemesh = true`.
   - **No fake primitives:** never use `BoxMesh`, `SphereMesh`, or `CylinderMesh` in presenters—build procedural `ArrayMesh` / micro-voxel meshes.
3. **Watch Out for "Ghost Features" & Stale Manifests:**
   - `docs/FEATURE_GAP_MANIFEST.json` currently claims 36/36 modules are live with 0 gaps, because it only checks if files exist.
   - A quick scan of `Chimera.Presentation.Godot` shows several Core modules (like DF anatomical damage `DfAnatomicalDamageEvaluator`, Rain World `VoxelChromaticCamouflageEngine` / `AntiDenDisasterBehavior`, and `CavernFlora` harvest loops) aren't wired into gameplay yet. That's a goldmine for high-impact work.
4. **Always Verify with the Real Toolchain:**
   - Run `dotnet test Chimera.sln` (1,080+ tests in `Chimera.Tests`, all must stay green).
   - Run `antigravity_oracle_auditor.ps1 -StrictMode` on any tests you write (catches tautologies, empty catches, and assertion-free tests).
   - All live visual/gameplay testing uses **TEST SEED `3249654f4f44954`**.
5. **Avoid Merge Hell on `MainWorld.cs`:**
   - Work on a dedicated branch/worktree (`weekend/guest`), and if a new Core system needs wiring into `MainWorld.cs`, write a clean presenter class + a short Hook Request in `docs/HOOK_REQUESTS_WEEKEND.md` unless you're explicitly coordinating mainline edits.
