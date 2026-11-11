---
name: chimera-invariants
description: >-
  Enforce and audit Project Chimera's core architectural invariants: pure C# model-view isolation,
  zero-allocation DoD loops, discrete 60Hz tick determinism, and lock-free DoubleBufferedSnapshot.
  Use when writing, auditing, or refactoring code in src/Chimera.Core or src/Chimera.Presentation.Godot.
---

# Project Chimera — Architectural Invariants & Verification Runbook

All code in Project Chimera must adhere to four unbreakable invariants. Any pull request, subagent submission, or refactor violating these must be rejected.

---

## 1. Zero Godot References in `Chimera.Core` (Strict Model-View Isolation)
* `Chimera.Core` must compile as a pure .NET 8 library with zero references to Godot assemblies, Godot nodes, Godot math types, or audio backends.
* Use `System.Numerics.Vector2`, `System.Numerics.Vector3`, `System.Numerics.Vector4`, and standard unmanaged primitives.
* Presentation classes in `src/Chimera.Presentation.Godot` may reference `Chimera.Core`, but the reverse is strictly prohibited.
* **Verification Check:**
  Run `dotnet build src/Chimera.Core/Chimera.Core.csproj` and inspect dependencies. Search for `using Godot` in `src/Chimera.Core/` — must return 0 results.

---

## 2. Discrete Fixed Timestep Determinism (No Variable Delta Time)
* Continuous float/double `deltaTime` accumulation inside `Chimera.Core` simulation loops is strictly forbidden.
* Simulation progresses exclusively via discrete integer tick indices:
  - Micro-ticks: `ulong microTickIndex` at fixed 60 Hz ($\Delta t = \frac{1}{60}\text{ s} \approx 0.016667\text{ s}$).
  - Simulation-ticks: `ulong simulationTickIndex` at fixed 1 Hz (metabolism, weather, needs).
  - Macro-ticks: `ulong macroTickIndex` (history ledger, off-screen ecology, stratigraphy).
* **Verification Check:**
  Ensure interfaces implement `ISimulationTickable` with discrete tick indices, not variable float delta times.

---

## 3. Zero Steady-State Heap Allocation in Inner Loops (Data-Oriented Design)
* Per-tick update loops, raycasts, AABB swept collisions, and meshing passes must NOT allocate on the managed heap.
* Use unmanaged structs (`readonly struct`, `struct`), fixed-size buffers, `Span<T>`, `ReadOnlySpan<T>`, and pre-allocated arrays.
* Continuous sliders are identified by strongly-typed 16-bit enum IDs (`SliderId : ushort`), avoiding string hash table lookups or boxing.
* **Verification Check:**
  Run `dotnet test Chimera.sln` to ensure memory buffer and allocation tests pass.

---

## 4. Lock-Free Snapshot Thread Decoupling
* Simulation worker threads step independently of the presentation/rendering thread.
* Communication is strictly one-way: `DoubleBufferedSnapshot<T>.Publish()` atomically swaps the immutable or isolated render snapshot via `Interlocked.Exchange`.
* The Godot presentation thread reads `DoubleBufferedSnapshot<T>.Current` lock-free.
* The presentation layer never writes to simulation memory, and the simulation layer never blocks on Godot frame rendering.

---

## 5. Mandatory Real-Seed Whole-World Testbed Invariant (No Fake Worlds)
* **Zero Artificial Boxed Rooms:** No proving ground, scenario testbed, or simulation test is permitted to exist inside an artificial boxed room (`Math.Abs(x) == 16`) or flat synthetic floor.
* **Whole-World Procedural Grounding:** Every test MUST be situated in an appropriate procedural location within a continuous world seed (`VoxelWorld` generated via `GeologicalStratigraphyGenerator` and `CavernRegionCarver` with `DfCavernStratigraphyGenerator`).
* **Causal Hydraulic Drainage:** If a test requires water, magma, or fluid flows, agents must carve natural drainage channels, canyons, riverbeds, spillways, or subterranean aquifers through the continuous terrain so fluids flow causally to natural hydraulic sinks, basins, or lower strata rather than pooling in artificial closed boxes.
