# Project Chimera — Current Handoff State

**Current Date / Session:** Phase 5 Milestone Completed & Fully Verified  
**Engine Baseline:** Godot 4.7.2 Mono (.NET C#) + Pure C# Core (.NET 8.0)  
**Current Phase:** Phase 5 Complete (Voxel World, Interactive Mining/Placing, AABB Physics, Creature Projection, Workspace Skills)

---

## 1. Verified Architecture Status (74/74 Tests Passing)

All foundational simulation layers, presentation systems, and interactive voxel editing are implemented with zero compiler warnings, zero Godot dependencies in `Chimera.Core`, zero-allocation memory pools, and discrete tick determinism:

1. **Workspace Skills & Guardrails (`.agents/skills/`):**
   - [`chimera-invariants`](.agents/skills/chimera-invariants/SKILL.md): Enforces zero Godot references in Core, discrete 60Hz ticks, zero steady-state heap allocations, and lock-free `DoubleBufferedSnapshot`.
   - [`chimera-swarm-protocol`](.agents/skills/chimera-swarm-protocol/SKILL.md): Standard operating runbook for defining and coordinating the 8-role swarm safely without triggering 429 quota exhaustion.
   - [`chimera-toolchain`](.agents/skills/chimera-toolchain/SKILL.md): Portable .NET 8 SDK, Godot 4.7.2 Mono, and test execution procedures.
   - [`AGENTS.md`](AGENTS.md) & [`docs/SWARM_ROSTER.md`](docs/SWARM_ROSTER.md): Always-on workspace rule guaranteeing mandatory session bootstrap.

2. **Sparse Voxel World & Dynamic Raycasting (`src/Chimera.Core/Voxels/`):**
   - [`VoxelWorld.cs`](src/Chimera.Core/Voxels/VoxelWorld.cs): Sparse chunk manager with floor-division world-to-chunk coordinate translation, dirty neighbor boundary propagation, and deterministic `RemeshDirty`.
   - [`VoxelRaycast.cs`](src/Chimera.Core/Voxels/VoxelRaycast.cs): Zero-allocation Amanatides & Woo 3D DDA raycaster computing exact hit voxel and adjacent placement cells.
   - [`Voxel.cs`](src/Chimera.Core/Voxels/Voxel.cs), [`VoxelChunk.cs`](src/Chimera.Core/Voxels/VoxelChunk.cs), [`GreedyVoxelMesher.cs`](src/Chimera.Core/Voxels/GreedyVoxelMesher.cs), [`ChunkMeshData.cs`](src/Chimera.Core/Voxels/ChunkMeshData.cs).

3. **Deterministic Kinematics & AABB Collision (`src/Chimera.Core/Physics/`):**
   - [`Aabb.cs`](src/Chimera.Core/Physics/Aabb.cs): Immutable AABB value type with intersection and containment tests.
   - [`KinematicBodyState.cs`](src/Chimera.Core/Physics/KinematicBodyState.cs): Unmanaged feet-center state and collision flags.
   - [`AabbVoxelCollider.cs`](src/Chimera.Core/Physics/AabbVoxelCollider.cs): Swept integer-cell voxel collision stepping at fixed 60Hz ($\Delta t = \frac{1}{60}\text{ s}$) with automatic 1-block step-up and anti-tunnelling guarantees.

4. **Creature Presentation Bridge (`src/Chimera.Core/Ecology/Agents/`):**
   - [`CreatureAgent.cs`](src/Chimera.Core/Ecology/Agents/CreatureAgent.cs): Unmanaged blittable 3D creature and RimWorld pawn state.
   - [`CreatureRenderProjector.cs`](src/Chimera.Core/Ecology/Agents/CreatureRenderProjector.cs): Zero-allocation projection of live simulation agents into [`PawnRenderState`](src/Chimera.Core/Presentation/WorldRenderSnapshot.cs) and [`EnvironmentalRenderState`](src/Chimera.Core/Presentation/WorldRenderSnapshot.cs).

5. **Presentation Layer & Interactive Controls (`src/Chimera.Presentation.Godot/`):**
   - [`voxel_terrain.gdshader`](src/Chimera.Presentation.Godot/Shaders/voxel_terrain.gdshader): Shader with thermal emission, bioluminescence, and chromatic adaptation.
   - [`VoxelWorldPresentation.cs`](src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelWorldPresentation.cs): Subscribes to [`DoubleBufferedSnapshot<WorldRenderSnapshot>`](src/Chimera.Core/Presentation/WorldRenderSnapshot.cs), rendering greedy-meshed chunks and dynamic pawn capsule nodes.
   - [`CameraController.cs`](src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs): DF Commander Orbit / RTS Mode + 1st/3rd Person Hero Mode.
   - [`MainWorld.cs`](src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs): Interactive 3D voxel mining (Left-Click) and placing (Right-Click) streaming directly into the 60Hz simulation worker thread.

---

## 2. Invariants & Guardrails
- **Model-View Decoupling:** `Chimera.Core` contains ZERO references to Godot classes or audio runtimes.
- **Deterministic 60 Hz Micro-Ticks:** Discrete tick indexing (`ulong microTickIndex`), no variable floating-point `deltaTime`.
- **Zero-Allocation Data-Oriented Design:** Inner loops operate over unmanaged structs and flat buffers (`Span<T>`).

---

## 3. Verification Commands
- **Unit & Concurrency Tests (74/74 Passing):**
  ```powershell
  $env:Path = [Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User")
  dotnet test Chimera.sln
  ```
- **Headless Godot Engine Verification:**
  ```powershell
  $env:Path = [Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User")
  cd src\Chimera.Presentation.Godot; godot --headless --quit --verbose
  ```

---

## 4. Next Immediate Roadmap (Phase 6 Execution)
1. **Pawn Navigation & Pathfinding on Voxel Grid:**
   - 3D jump-point / A* pathfinder navigating uneven voxel terrain and 1-block steps.
2. **Food Web Realization:**
   - Realized creature agents executing foraging, batfly hunting, and predator evasion behaviors in the 3D voxel space.
3. **Shelter Doors & Hazard Sheltering:**
   - Shelter entrances locking at $T-30s$, forcing creatures and pawns to seek shelter before lethal crushing rain onset.

---

## 5. Fresh Conversation Bootstrapping Prompt
*(Whenever opening a new chat session to continue)*
```
I am continuing development on Project Chimera. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, and docs/PRD_MASTER.md to sync your context. FIRST initiate the agent swarm by defining all 8 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 8/8". Then verify the build with `dotnet test Chimera.sln` and continue the roadmap in HANDOFF_STATE.md §4.
```
