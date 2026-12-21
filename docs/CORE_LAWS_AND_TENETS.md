# Project Chimera — Core Laws, Tenets & Anti-Faking Constitution

> **Purpose:** The immutable, non-negotiable engineering and simulation laws of Project Chimera. Every contributor—human, Antigravity, Claude, Cline, or GitHub Copilot—must obey these laws on every change.
> **Enforcement:** Checked automatically by `scripts/audit_requirements_watchdog.ps1`, `scripts/audit_hardcoding_and_randomness.ps1`, `scripts/audit_full_job_bs_gate.ps1`, and `ContractsAndArchitectureTests.cs`.

---

## 1. The Tenets of Project Chimera

### Tenet I — Pure C# Simulation Isolation (`Chimera.Core`)
- `src/Chimera.Core/` MUST remain **100% pure C#** (`System.Numerics` only).
- **Zero** `Godot.*` references and **zero** engine rendering/audio hardware APIs (`AudioStreamPlayer3D`, `AudioServer`, etc.) inside `Chimera.Core`. *(Note: The game DOES have full sound! `Chimera.Core` simulates pure-math acoustic physics, reverb, and sound events, while `Chimera.Presentation.Godot` performs actual audio playback via snapshots.)*
- Presentation (`src/Chimera.Presentation.Godot/`) is a **read-only consumer** of simulation state via the lock-free `DoubleBufferedSnapshot<T>` boundary, sending player intents back as commands.

### Tenet II — Strict Determinism & Zero Non-Deterministic RNG
- **No `System.Random`, `Random.Shared`, `Guid.NewGuid()`, or wall-clock `DateTime.Now`** inside simulation logic (`Chimera.Core` or `Staging`).
- Every stochastic roll MUST use a **deterministic hash/PRNG** (e.g., `SplitMix64` / `HashCode`) seeded strictly by `(WorldSeed, EntityOrLineageId, microTickIndex)`.
- **Why:** Non-deterministic RNG creates a **causal singularity** that the simulation cannot see past. Chimera's simulation MUST be 100% deterministic so it can:
  1. Predict future events in advance to pre-load/stream chunks and assets cleanly.
  2. Inform the presentation layer ahead of time (predictive rendering & audio).
  3. Generate and scrub the **2,000+ year Giant Timeline (Synoptic Histomap)** reproducibly from a single world seed.

### Tenet III — Emergence Over Scripting
- Every system MUST emerge from simple, universal math, physics, and continuous `SliderId : ushort` tensors.
- Avoid hardcoded `if/else` behavior ladders, magic numbers, or scripted outcomes.
- Physics, combat, structural collapse, hydrology, thermodynamics, and psychology must arise from shared material tensors (`MaterialRegistry`), anatomical layers (`DfTissueLayer`), and continuous latent sliders.

### Tenet IV — Zero Faking (Explicit Definition of "Faking")
Any of the following is **Faking** and is strictly prohibited:
1. **Mesh Mockups:** Using `BoxMesh`, `SphereMesh`, `CylinderMesh`, or primitive placeholders for terrain, buildings, or destructible structures instead of real `VoxelWorld` / `MaterialId` voxels.
2. **Stretched Proxies:** Scaling coarse meshes (e.g., `size * 0.125f`) to pretend they are isotropic 12.5cm micro-voxels.
3. **Registry Bypass:** Hardcoding material properties (density, yield, flammability, color) in ternaries or switch statements instead of querying `MaterialRegistry` / `MicroVoxelItemCatalog`.
4. **Magic Spawning / Deletion:** Teleporting, spawning, or deleting blocks/items/creatures without physical contact, `UniversalKineticStrikerEngine` fracture, or an explicit conjuring/crafting process.
5. **Hardcoded Environmental Boxes:** Using magic coordinate boxes (e.g., `IsInsideActiveAirPocket` or fixed coordinates) instead of emergent physics (e.g., inverted U-bend siphon air traps, `GetSurfaceElevation`).
6. **Stubs & Test Theater:** Writing `NotImplementedException`, empty handlers, or source-scanning-only tests that claim a feature is `LIVE` when it has no `Chimera.Presentation.Godot` consumer or runtime behavioral test.

### Tenet V — Fixed 60Hz Ticks & 0-Byte Steady-State GC
- Simulation advances in discrete fixed ticks (`ulong microTickIndex`, 60 ticks/sec)—never variable `float deltaTime`.
- Inner simulation loops MUST allocate **0 bytes** on the managed heap in steady state (`Span<T>`, `stackalloc`, `unmanaged` structs, pre-allocated pools).
- Frame budget: `< 16.66 ms` total, `< 2.0 ms` per sub-simulation.

### Tenet VI — Paired-Relay Definition of Done & Hostile Gap Closure
No feature is complete until **all** of the following are true:
1. **Core:** Pure C# simulation + unmanaged snapshot data + deterministic xUnit runtime tests (0-byte steady-state GC).
2. **Presentation:** Godot consumer wired via `DoubleBufferedSnapshot<T>` inside `TEST SEED 3249654f4f44954` (`MainWorld*.cs`).
3. **Agency:** Player-facing control, HUD, or physical in-world interaction (keeping WASD/Space/Shift/Ctrl/LMB/RMB/1-9/`[V]`/`[F5]`/`[P]`/`[T]`/`[/]` immutable).
4. **Hostile Subagent Gap Analysis & Recursive Prerequisite Closure:** A read-only hostile auditor (`EnableWriteTools: false`) MUST compare the feature against its goals and trace every functional dependency recursively (`R0 -> R1 -> R2...` — e.g., *a bow needs an arrow -> an arrow needs a quiver -> a quiver must be equippable on the character's back*). Iterate until **zero** prerequisite or gameplay gaps remain and all tribunal seats return `SATISFIED`.
5. **Verification:** `dotnet test Chimera.sln` green, headless boot passes, and `scripts/audit_requirements_watchdog.ps1` passes.

### Tenet VII — Don't Reinvent the Wheel
- Always adopt proven, open-source industry standards (e.g., **MakeHuman / MPFB2 + Godot 4 `Humanizer`** for parametric humanoid character generation and blend shapes) rather than hand-rolling inferior custom mesh/rigging pipelines, while keeping all simulation state (genetics, anatomy, stats) in `Chimera.Core`.

---

## 2. Automated Enforcement Map

| Law / Tenet | Automated Gate |
|---|---|
| Pure C# Core (no `Godot.*`) | `scripts/audit_requirements_watchdog.ps1` + `ContractsAndArchitectureTests.cs` |
| Zero `System.Random` / `Random.Shared` | `scripts/audit_hardcoding_and_randomness.ps1` + `audit_requirements_watchdog.ps1` |
| Zero Faking (Mesh mockups, Registry bypass, Stretched proxies) | `scripts/audit_full_job_bs_gate.ps1` + `audit_requirements_watchdog.ps1` |
| Tactile Parity & Seed Sovereignty | `scripts/audit_tactile_and_transcript_skills.ps1` + `verify_seed_3249654f4f44954.ps1` |
| Per-Domain Requirement Sheets | `scripts/audit_requirements_watchdog.ps1` -> `docs/requirements/REQUIREMENTS_STATUS.json` |
