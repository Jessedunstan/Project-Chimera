# Project Chimera — Current Handoff State

**Current Date / Session:** Living Wiki & Multi-Agent Checkpoint System Established  
**Engine Baseline:** Godot 4.7.2 Mono (.NET C#) + Pure C# Core (.NET 8.0)  
**Current Phase:** Phase 7 Underway (Realized Creatures, Shelter Bunker Presentation, Rain Hazard Cycle Live in Godot)  
**Wiki Status:** Fully initialized living wiki in `wiki/` with master block diagram, waterfall charts, and PRD in `docs/PRD_WIKI_SYSTEM.md`.

---

## 1. Verified Architecture Status (99/99 Tests Passing)

All foundational simulation layers, presentation systems, interactive voxel editing, 3D pathfinding, dynamic ecology realization, living wiki, and agent skills are verified with zero compiler warnings, zero Godot dependencies in `Chimera.Core`, zero-allocation memory pools, and discrete tick determinism:

1. **Workspace Skills & Operational Guardrails (`.agents/skills/`):**
   - [`chimera-flow`](.agents/skills/chimera-flow/SKILL.md): Master operating system ("FLOW") unifying task assessment, adaptive model selection (Flash vs Pro), invariant pre-flight, swarm dispatch with file isolation, test verification gates, gap analysis, atomic wiki sync, and `Initiate progress report`.
   - [`chimera-assessor`](.agents/skills/chimera-assessor/SKILL.md): Strategic task triage engine. Assesses next implementation steps, evaluates cognitive complexity, routes model tiers, and branches deep research into isolated staging folders (`src/Staging/<Module>`).
   - [`chimera-gap-analysis`](.agents/skills/chimera-gap-analysis/SKILL.md): Audits the delta between baseline code and newly created features against `docs/PRD_MASTER.md`.
   - [`chimera-core-integrator`](.agents/skills/chimera-core-integrator/SKILL.md): "PRINCIPLE SKINNER" governance gatekeeper. Ingests candidate staging code, convenes the Committee of Specialists, enforces zero-allocation invariants, and issues behavioral course-corrections.
   - [`chimera-invariants`](.agents/skills/chimera-invariants/SKILL.md): Enforces zero Godot references in Core, discrete 60Hz ticks, zero steady-state heap allocations, and lock-free `DoubleBufferedSnapshot`.
   - [`chimera-swarm-protocol`](.agents/skills/chimera-swarm-protocol/SKILL.md): Runbook for defining and coordinating the 8-role swarm safely without triggering 429 quota exhaustion.
   - [`chimera-toolchain`](.agents/skills/chimera-toolchain/SKILL.md): Local toolchain procedures (.NET 8 SDK, Godot 4.7.2 Mono, test execution).
   - [`chimera-wiki-manager`](.agents/skills/chimera-wiki-manager/SKILL.md): Operational protocol enforcing atomic doc-code synchronization on add, modify, or delete, eliminating architectural drift across sessions.
   - [`chimera-checkpoint-handoff`](.agents/skills/chimera-checkpoint-handoff/SKILL.md): Standardized protocol for checkpointing progress, closing out sessions, auditing invariants, and synthesizing reports for orchestrating agents.

2. **Living Software Engineering Wiki (`wiki/`):**
   - [`README.md`](wiki/README.md): Master navigation hub, C4 preview, waterfall overview, and system health status.
   - [`architecture/application_block_diagram.md`](wiki/architecture/application_block_diagram.md): Complete C4 Level 2 Container and Level 3 Component diagrams detailing classes, structs, contracts, and data-flow across Core and Godot.
   - [`architecture/model_view_isolation.md`](wiki/architecture/model_view_isolation.md): Model-View isolation patterns, `DoubleBufferedSnapshot<T>`, and threading guarantees.
   - [`simulation/geology_and_materials.md`](wiki/simulation/geology_and_materials.md): Dwarf Fortress 4-tier stratigraphy and unmanaged mechanical yield tensors.
   - [`simulation/psychology_and_social.md`](wiki/simulation/psychology_and_social.md): RimWorld continuous mood curves, mental break state machine, and thought memory pools.
   - [`simulation/ecology_and_food_webs.md`](wiki/simulation/ecology_and_food_webs.md): Rain World food webs, trophic biomass, shelter dens, and rain hazard cycles.
   - [`simulation/voxels_and_kinematics.md`](wiki/simulation/voxels_and_kinematics.md): Minecraft Java Core sparse chunk manager, 3D DDA raycasting, swept AABB physics, and 3D A* pathfinder.
   - [`simulation/slider_math_engine.md`](wiki/simulation/slider_math_engine.md): Universal slider math, thermodynamics, reaction kinetics, and Kleiber's Law.
   - [`presentation/godot_voxel_rendering.md`](wiki/presentation/godot_voxel_rendering.md): Godot 4 presentation, greedy chunk meshing, and custom multi-spectrum shaders.
   - [`roadmap/waterfall_milestones.md`](wiki/roadmap/waterfall_milestones.md): Comprehensive waterfall lifecycle roadmap, phase dependencies, deliverables, and risk gates.
   - [`meta/wiki_guidelines.md`](wiki/meta/wiki_guidelines.md): Living wiki rules, page schemas, and LLM atomic update protocol.
   - [`meta/swarm_coordination.md`](wiki/meta/swarm_coordination.md): 8-role swarm roster, anti-429 policies, and cross-chat lifecycle.

3. **Core Simulation & Presentation Components:**
   - [`VoxelWorld.cs`](src/Chimera.Core/Voxels/VoxelWorld.cs) & [`VoxelChunk.cs`](src/Chimera.Core/Voxels/VoxelChunk.cs): Sparse 16x16x16 chunk grid with floor-division world coordinate conversions.
   - [`VoxelRaycast.cs`](src/Chimera.Core/Voxels/VoxelRaycast.cs): Amanatides & Woo Fast 3D DDA raycaster.
   - [`AabbVoxelCollider.cs`](src/Chimera.Core/Physics/AabbVoxelCollider.cs): Fixed 60Hz swept AABB collision with 1-block auto-step-up.
   - [`VoxelPathfinder.cs`](src/Chimera.Core/Navigation/VoxelPathfinder.cs): 3D A* search with Euclidean heuristic, pre-allocated pools, step-up ascent, and gravity drops.
   - [`EcologyRealizer.cs`](src/Chimera.Core/Ecology/Realization/EcologyRealizer.cs): 60Hz evaluation of realized creature behaviors (Apex Predator, Prey, Scavenger).
   - [`ShelterEvacuationController.cs`](src/Chimera.Core/Ecology/Realization/ShelterEvacuationController.cs): Shelter den refuge management and emergency lockdown sealing.
   - [`MainWorld.cs`](src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs): Interactive 3D voxel sandbox, live simulation thread loop, greedy mesh rendering, and tactical HUD.

---

## 2. Invariants & Guardrails
- **Model-View Decoupling:** `Chimera.Core` contains ZERO references to Godot classes or audio runtimes.
- **Deterministic 60 Hz Micro-Ticks:** Discrete tick indexing (`ulong microTickIndex`), no variable floating-point `deltaTime`.
- **Zero-Allocation Data-Oriented Design:** Inner loops operate over unmanaged structs and flat buffers (`Span<T>`).
- **Lock-Free Presentation Bridge:** Godot renders snapshots published via `DoubleBufferedSnapshot<T>`.
- **Atomic Wiki Synchronization:** Any change to classes, structs, or algorithms in `src/` must be atomically updated in `wiki/` within the same turn.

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

## 4. Multi-Conversation Workstream Registry

All conversations operating within this workspace share this state file. Each conversation updates its dedicated workstream section below without overwriting other streams:

### Stream 1: Mainline Core & Godot Presentation (Active)
- **Focus:** `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/`, `Chimera.Tests/`
- **Current Milestone:** Phase 7 Realized Ecology Presentation (Active).
- **Recent Deliverables:**
  - Phase 6 completed: `VoxelPathfinder.cs`, `EcologyRealizer.cs`, `ShelterEvacuationController.cs` (99/99 tests passing).
  - Phase 7 initial wiring: `MainWorld.cs` connects live 60Hz creature agents, physical bunker door with dynamic emissive shader, and tactical HUD feedback.
- **Immediate Next Actions:**
  1. Wire `VoxelPathfinder` into `MainWorld.cs` creature update loop for 3D multi-point obstacle avoidance.
  2. Implement audio/tactical alert banners for tremor warnings and flood accumulation.

### Stream 2: Staging — Dwarf Fortress Deep-Sim Engine
- **Focus:** `src/Staging/DwarfFortress/`
- **Current Milestone:** Geological stratigraphy, unmanaged yield tensors, mineral veins, and underground hydrology.
- **Status:** Initialized staging workspace; awaiting candidate submission package for PRINCIPLE SKINNER.

### Stream 3: Staging — RimWorld Micro-Psychology & Social Web
- **Focus:** `src/Staging/RimWorldPsychology/`
- **Current Milestone:** Continuous mood decay curves, thought memory pool structs, mental break state machines, and storyteller tension curves.
- **Status:** Initialized staging workspace; awaiting candidate submission package for PRINCIPLE SKINNER.

### Stream 4: Staging — Rain World Autonomous Ecosystem
- **Focus:** `src/Staging/RainWorldEcology/`
- **Current Milestone:** Autonomous off-screen food web simulation, dynamic trophic biomass, persistent creature relationship matrices.
- **Status:** Baseline realizer integrated into mainline (`EcologyRealizer.cs`); deep off-screen simulation staging ready for expansion.

### Stream 5: Living Wiki & Architecture Documentation
- **Focus:** `wiki/`, `docs/PRD_WIKI_SYSTEM.md`
- **Current Milestone:** Complete living wiki baseline established across 12 articles, C4 diagrams, and waterfall roadmap.
- **Status:** Fully synchronized with current build and invariants. Atomic doc-sync active on every code modification.

### Stream 6: Progress Reporting & Gap Analysis Hub
- **Focus:** `docs/GAP_ANALYSIS_LATEST.md`, milestone reconciliation.
- **Status:** Master PRD coverage tracking active; monitoring 4 pillars against `docs/PRD_MASTER.md`.

---

## 5. Next Immediate Roadmap (Phase 7 Realized Ecology)
1. **AI Navigation Integration:**
   - Connect realized creature agents in `MainWorld.cs` to `VoxelPathfinder` so that hunting, fleeing, and shelter evacuation behaviors navigate multi-point 3D paths around obstacles and up 1-block steps.
2. **Audio/Tactical Alert Hookup:**
   - Trigger tremor audio rumbles and HUD alert banners when `EnvironmentalHazardCycle` enters `PrecycleTremor` and `WaterAccumulation`.

---

## 6. Fresh Conversation Bootstrapping Prompt
*(Whenever opening a new chat session to continue)*
```
I am continuing development on Project Chimera. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, and docs/PRD_MASTER.md to sync your context. FIRST initiate the agent swarm by defining all 8 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 8/8". Then verify the build with `dotnet test Chimera.sln` and continue the roadmap in HANDOFF_STATE.md §4 (or specialized staging stream from docs/CHIMERA_PROMPTS_BOOTSTRAP.md).
```
