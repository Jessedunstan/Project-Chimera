# Project Chimera — Current Handoff State

**Current Date / Session:** Phase 6 Completed & Audited; Phase 7 Realized Ecology Presentation Wired  
**Engine Baseline:** Godot 4.7.2 Mono (.NET C#) + Pure C# Core (.NET 8.0)  
**Current Phase:** Phase 7 Underway (Realized Creatures, Shelter Bunker Presentation, Rain Hazard Cycle Live in Godot)

---

## 1. Verified Architecture Status (99/99 Tests Passing)

All foundational simulation layers, presentation systems, interactive voxel editing, 3D pathfinding, and dynamic ecology realization are implemented with zero compiler warnings, zero Godot dependencies in `Chimera.Core`, zero-allocation memory pools, and discrete tick determinism:

1. **Workspace Skills & Guardrails (`.agents/skills/`):**
   - [`chimera-invariants`](.agents/skills/chimera-invariants/SKILL.md): Enforces zero Godot references in Core, discrete 60Hz ticks, zero steady-state heap allocations, and lock-free `DoubleBufferedSnapshot`.
   - [`chimera-swarm-protocol`](.agents/skills/chimera-swarm-protocol/SKILL.md): Standard operating runbook for defining and coordinating the 8-role swarm safely without triggering 429 quota exhaustion.
   - [`chimera-toolchain`](.agents/skills/chimera-toolchain/SKILL.md): Portable .NET 8 SDK, Godot 4.7.2 Mono, and test execution procedures.
   - [`AGENTS.md`](AGENTS.md) & [`docs/SWARM_ROSTER.md`](docs/SWARM_ROSTER.md): Always-on workspace rule guaranteeing mandatory session bootstrap.

2. **3D Voxel Grid Pathfinder (`src/Chimera.Core/Navigation/`):**
   - [`VoxelPathfinder.cs`](src/Chimera.Core/Navigation/VoxelPathfinder.cs): Fast 3D A* search with Euclidean heuristic, pre-allocated node/heap/hash pools (up to 1024 steps), zero steady-state heap allocations, 1-block step-up ascent with vertical ceiling clearance checks, and 1-to-3 block gravity drops.

3. **Ecology Realization & Shelter Evacuation (`src/Chimera.Core/Ecology/Realization/`):**
   - [`EcologyRealizer.cs`](src/Chimera.Core/Ecology/Realization/EcologyRealizer.cs): Evaluates on-screen 3D creature behaviors (`Idle`, `Hunting`, `Fleeing`, `ShelterSeeking`, `InShelter`, `Dead`) against trophic levels, continuous fear/aggression math, and environmental hazards with zero per-tick allocations. Includes proximity overshoot clamping.
   - [`ShelterEvacuationController.cs`](src/Chimera.Core/Ecology/Realization/ShelterEvacuationController.cs): Manages shelter dens, entry thresholds, early exit (`TryExit`), emergency lockdown sealing, and lethal crush protection (>15,000 N).

4. **Sparse Voxel World & Dynamic Raycasting (`src/Chimera.Core/Voxels/`):**
   - [`VoxelWorld.cs`](src/Chimera.Core/Voxels/VoxelWorld.cs): Sparse chunk manager with floor-division world-to-chunk coordinate translation, dirty neighbor boundary propagation, and deterministic `RemeshDirty`.
   - [`VoxelRaycast.cs`](src/Chimera.Core/Voxels/VoxelRaycast.cs): Zero-allocation Amanatides & Woo 3D DDA raycaster computing exact hit voxel and adjacent placement cells.
   - [`Voxel.cs`](src/Chimera.Core/Voxels/Voxel.cs), [`VoxelChunk.cs`](src/Chimera.Core/Voxels/VoxelChunk.cs), [`GreedyVoxelMesher.cs`](src/Chimera.Core/Voxels/GreedyVoxelMesher.cs), [`ChunkMeshData.cs`](src/Chimera.Core/Voxels/ChunkMeshData.cs).

5. **Deterministic Kinematics & AABB Collision (`src/Chimera.Core/Physics/`):**
   - [`Aabb.cs`](src/Chimera.Core/Physics/Aabb.cs), [`KinematicBodyState.cs`](src/Chimera.Core/Physics/KinematicBodyState.cs), [`AabbVoxelCollider.cs`](src/Chimera.Core/Physics/AabbVoxelCollider.cs): Swept integer-cell voxel collision stepping at fixed 60Hz ($\Delta t = \frac{1}{60}\text{ s}$) with automatic 1-block step-up and anti-tunnelling guarantees.

6. **Presentation Layer & Interactive Controls (`src/Chimera.Presentation.Godot/`):**
   - [`voxel_terrain.gdshader`](src/Chimera.Presentation.Godot/Shaders/voxel_terrain.gdshader): Shader with thermal emission, bioluminescence, and chromatic adaptation.
   - [`VoxelWorldPresentation.cs`](src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelWorldPresentation.cs): Subscribes to [`DoubleBufferedSnapshot<WorldRenderSnapshot>`](src/Chimera.Core/Presentation/WorldRenderSnapshot.cs), rendering greedy-meshed chunks and dynamic pawn capsule nodes.
   - [`CameraController.cs`](src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs): DF Commander Orbit / RTS Mode + 1st/3rd Person Hero Mode.
   - [`MainWorld.cs`](src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs): Interactive 3D voxel mining (Left-Click) and placing (Right-Click) streaming directly into the 60Hz simulation worker thread.

---

## 2. Invariants & Guardrails
- **Model-View Decoupling:** `Chimera.Core` contains ZERO references to Godot classes or audio runtimes.
- **Deterministic 60 Hz Micro-Ticks:** Discrete tick indexing (`ulong microTickIndex`), no variable floating-point `deltaTime`.
- **Zero-Allocation Data-Oriented Design:** Inner loops operate over unmanaged structs and flat buffers (`Span<T>`).
- **Lock-Free Presentation Bridge:** Godot renders snapshots published via `DoubleBufferedSnapshot<T>`.

---

## 3. Verification Commands
- **Unit & Concurrency Tests (99/99 Passing):**
  ```powershell
  $env:Path = [Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User")
  dotnet test Chimera.sln
  ```
- **Headless Godot Engine Verification (Exit Code 0):**
  ```powershell
  $env:Path = [Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User")
  cd src\Chimera.Presentation.Godot; godot --headless --quit --verbose
  ```

---

## 4. Next Immediate Roadmap (Phase 7 Execution)
1. **Presentation Hookup for Realized Creatures & Shelters:**
   - Update `MainWorld.cs` to spawn active `CreatureAgent` instances (Predators, Prey, Scavengers) and a sample `ShelterDen`.
   - Wire `EcologyRealizer` and `ShelterEvacuationController` into the 60 Hz background simulation thread loop.
2. **Visual Shelter Den Presentation:**
   - Render physical shelter den entrance blocks and doors in Godot that visibly transition to sealed/locked when `hazardCycle.SheltersLocked` is active.
3. **AI Navigation Integration:**
   - Connect realized creature agents to `VoxelPathfinder` so that when hunting, fleeing, or seeking shelter, creatures follow multi-point paths over 3D terrain and around obstacles instead of simple line-of-sight steering.

---

## 5. Fresh Conversation Bootstrapping Prompt
*(Whenever opening a new chat session to continue)*
```
I am continuing development on Project Chimera. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, and docs/PRD_MASTER.md to sync your context. FIRST initiate the agent swarm by defining all 8 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 8/8". Then verify the build with `dotnet test Chimera.sln` and continue the roadmap in HANDOFF_STATE.md §4.
```
