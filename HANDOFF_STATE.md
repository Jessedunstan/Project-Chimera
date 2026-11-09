# Project Chimera — Current Handoff State

**Current Date / Session:** Living Wiki & Multi-Agent Checkpoint System Established  
**Engine Baseline:** Godot 4.7.2 Mono (.NET C#) + Pure C# Core (.NET 8.0)  
**Current Phase:** Phase 7 Underway (Realized Creatures, Shelter Bunker Presentation, Rain Hazard Cycle Live in Godot)  
**Wiki Status:** Fully initialized living wiki in `wiki/` with master block diagram, waterfall charts, and PRD in `docs/PRD_WIKI_SYSTEM.md`.

---

## 0. Active Sprint Hand-Back Queue (File-Backed Communication Bus)

### [SPRINT HAND-BACK — 2026-11-09]
- **Sprint Name:** `MINI DESIGN LAB: Natural Hazard Sensing & Creature High-Ground Fleeing (Anti-Den Parity)`
- **Origin Chat:** `MINI DESIGN LAB: Natural Hazard Sensing`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Completed Deliverables:**
  - Implemented dynamic animal hazard sensing in `src/Staging/RainWorldEcology/Hazards/` (`CreatureHazardSensor.cs`, `NaturalDisasterEngine.cs`, `AntiDenDisasterBehavior.cs`) adhering strictly to the Anti-Den Mandate (zero cyclic rain clocks, zero artificial hibernation dens with hydraulic blast doors).
  - Addressed simulation denning behaviors: non-burrowing species (95%+ of fauna) completely bypass dens and navigate landscape gradients (&nabla;Y ascent to high ground during floods; horizontal evacuation away from cantilever overhangs to open sky during tremors); only species with genuine burrowing traits (`IsBurrowingSpecies = true`, e.g. foxes, badgers) retain burrow affinity.
  - 8/8 tests green in `src/Staging/RainWorldEcology/Hazards/NaturalHazardSensingTests.cs` verifying 0-byte steady-state GC allocation across 1,000 discrete 60Hz ticks.
  - Built dedicated 3D Proving Ground: `Scenes/NaturalHazardProvingGround.tscn` and `Scripts/Scenes/NaturalHazardProvingGround.cs` in real procedural terrain (`seed: 1337UL`) with low river wash ($Y=16$), cantilever cliff overhang ($Y=23$), high escape plateau ($Y=26$), hero avatar kinematics (WASD, sprint, jump, mouse-look, raycast mining/placement, material hotbar), live autonomous wildlife agents, on-screen hazard telemetry HUD, and interactive triggers (`[F]` Flood, `[T]` Tremor, `[R]` Reset, `[TAB]` Scene Switcher, `[F12]` Proof).
  - Created 1-click desktop batch launcher: `Launch_DesignLab_Scenario_03_Hazards.bat`.
  - Created complete testing dossier in `docs/dashboard/design_lab/testing/03_natural_hazard_sensing/` (`README.md`, `scenario_environment.json`, `thumbnail.svg`).
  - Created automated headless proof harvester `scripts/run_hazard_sensing_proof.ps1` and captured 4 in-game GPU proof screenshots (`screenshot_hazard_01_initial.png`, `screenshot_hazard_02_flood_evac.png`, `screenshot_hazard_03_tremor_evac.png`, `screenshot_hazard_proof.png`).
  - Updated Web Dashboard `docs/dashboard/design_lab.html` with Scenario 03 dossier, 1-click launch routing, and visual audit timeline screenshots.
  - Updated `scripts/chimera_protocol_handler.bat` and `MainMenu.cs` with Scenario 03.
  - Regression status: 508/508 tests passing (100% green across entire solution). Exit Code 0.

### [SPRINT HAND-BACK — 2026-11-09]
- **Sprint Name:** `STAGING: Real-World Proving Ground Separation & In-Game Multi-Test Switching`
- **Origin Chat:** `2 - DESIGN LAB & R&D`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Completed Deliverables:**
  - Separated Loose Debris, Cave-In & Angle of Repose test into dedicated Real-World scene: `Scenes/DebrisProvingGround.tscn` + `DebrisProvingGround.cs`.
  - Situated in authentic procedural seed terrain (`seed: 1337UL`) with natural limestone quarry canyon, 7m cantilever rock shelf, 8m sheer drop, bedrock floor, first-person hero avatar kinematics, block raycast mining/placement, and [SPACE] cave-in trigger.
  - Seamless in-game test switching: `[TAB]` and on-screen HUD buttons allow jumping instantly between `Scenario 01 (Dual Dam Blowout)` and `Scenario 02 (Loose Debris & Cave-In)`.
  - Main Menu upgraded with distinct launch buttons for all tests: `Scenario 01 (Real World)`, `Scenario 02 (Real World)`, and `Scenario 03 (Lab Grid)`.
  - Windows web protocol handler (`scripts/chimera_protocol_handler.bat`) and Web Dashboard (`docs/dashboard/design_lab.html`) updated with dedicated routing and 1-click launch batches (`Launch_DesignLab_Scenario_01.bat`, `Launch_DesignLab_Scenario_02.bat`).
  - Harvested autonomous real-world GPU proof screenshot: `docs/dashboard/design_lab/testing/02_unified_lattice_physics/screenshot_debris_realworld_proof.png`.
  - Regression status: 497/497 tests passing (100% green across solution). Exit Code 0.

---

## 0b. Archived Sprint Hand-Backs (Ingested by Commander)

### [ARCHIVED — 2026-11-09]
- **Sprint Name:** `STAGING: Continuous 10Hz DF Hydrology, Fractional Fluid Meshing & Unified Physics`
- **Completed Deliverables:**
  - Continuous 10Hz Cellular Automaton stepping in `DesignLabWorld.cs` with dynamic pause/resume ([P]), real-time water column head pressure monitoring, and authentic hydrostatic breach propagation.
  - Interactive tactile voxel editing (left-click mining with dynamic water release, right-click block placement) and 6-material hotbar palette in Design Lab Proving Ground.
  - Discrete fractional fluid depth corner elevation smoothing (1/7 to 7/7 depth) with greedy face merging isolated to non-fractional solid blocks in `GreedyVoxelMesher.cs`, rendering natural continuous water slopes and thin puddles without step artifacts.
  - Automated headless proof harvester (`scripts/run_headless_visual_proof.ps1`) generating visual proof screenshot (`screenshot_automated_proof.png`) in 3.5 seconds.
  - Local embodied agent controller bridge (`scripts/agent_embodied_controller.py`) for local Qwen 2.5-VL visual AI agent playtesting via Ollama.
  - Web dashboard audit feed updated in `docs/dashboard/design_lab.html`.
  - Staging Unified Theory of Voxel Physics candidate package in `src/Staging/UnifiedPhysics/` with 14 passing xUnit tests and `UnifiedPhysicsWorld.tscn`.
  - Regression status: 497/497 tests passing (425 `Chimera.Tests` + 58 `Chimera.Staging.DwarfFortress.Tests` + 14 `Chimera.Staging.UnifiedPhysics`), clean headless Godot boot (Exit Code 0).

### [ARCHIVED — 2026-11-09]
- **Sprint Name:** `SPRINT: Cavern Flora & Spore Ecosystem`
- **Completed Deliverables:**
  - Registered 3 authentic cavern flora voxel materials: `WoodTowerCap` (406), `FloraSporeCap` (407), `FloraBioluminescentFungus` (408).
  - Decoupled `CavernRegionCarver.cs` into Pass 1 (void carving) and Pass 2 (spore tree and shelf fungus placement with bedrock roof checks). Zero heap allocations.
  - Repaired `GreedyVoxelMesher.cs` vertex winding to guarantee `dot(cross, normal) < 0f` matching Godot clockwise front-facing standards; isolated chunk boundaries.
  - Updated `voxel_terrain.gdshader` to restrict surface meadow grass to $Y \ge 14.0\text{m}$, preserving subterranean mud silt floor patinas and bioluminescent colors.
  - Synchronized living wiki in `wiki/dwarf_fortress/subterranean_flora_and_spore_ecosystem.md`.
  - Regression status: 497/497 tests passing (425 `Chimera.Tests` + 58 `Chimera.Staging.DwarfFortress.Tests` + 14 `Chimera.Staging.UnifiedPhysics`), clean headless Godot boot (Exit Code 0).

---

## 1. Verified Architecture Status (480/480 Tests Passing)

All foundational simulation layers, presentation systems, interactive voxel editing, 3D pathfinding, dynamic ecology realization, living wiki, narrative director contracts, physical wrestling joints, twisting bite torque fracture, dynamic voxel gib physics, territorial blood scent diffusion, procedural contact combat IK, dismemberment unparenting, acoustic impedance contact dynamics, residual micro-fissure strain accumulation, Newton's third law striker dulling, subterranean mud silt agriculture, stress-corrosion cracking, kinetic mud dispersal, greedy meshed floor silt patinas, storyteller dramatic tension curves, procedural incident generation, local Ollama narrative orchestrator, stateful hotbar striker wear telemetry, whetstone edge honing with abrasive mass erosion, anvil reforging metallurgy restoring pristine tool mass, subterranean caverns & base building (3-tier caverns from Y: -4 to 4, hollow ceiling meshing, interactive right-click stone placement from hotbar), 8-slot continuous hotbar with block placement and subterranean crop planting, natural cavern floor silt deposition and wild plump helmet sprouting, translucent fluid shaders for subterranean water basins and magma flows (dual-surface greedy mesher, sinusoidal wave ripples, molten crust noise), infinite Minecraft-scale dynamic chunk streaming with zero-allocation chunk recycling (VoxelChunkStreamer, WorldConfig seed hashing, distance culling, 108,889+ quads, VoxelWorld & VoxelWorldPresentation object pooling), Main Menu world creator (MainMenu.tscn with alphanumeric seed input, cryptographic randomizer, parameter sliders, Esc pause menu with live telemetry), Voxel Primacy & No-Fake-Mesh Invariant (VoxelShelterBuilder constructing physical limestone/granite/oak architecture directly in VoxelWorld with zero primitive BoxMesh mockups), Procedural Surface Spawning (SpawnPointResolver ensuring ±500m seed radius with solid ground and 2-block open-air headroom clearance), Player Session Persistence (PlayerSessionPersistence saving/restoring exact 3D coordinates, camera angles, and hotbar state to disk), atmospheric weather presentation bridge (dynamic GPU particles for rain, sub-freezing snow, arterial blood rain, thrilling sludge necrosis, and key [T] cycle toggle), Dropbug ambush intercept kinematics, Centipede bi-directional electrocution, Vulture harpoon aerodynamics, Scavenger tribal karma ballistics, procedural beasts, alloy metallurgy, subterranean fermentation, cultural trade diplomacy, emergent multi-system chain reaction tests, minecart 3D swept AABB collisions and ragdoll momentum transfer, procedural ambient music synthesis and zero-starvation audio watchdog, subterranean necromancy and micro-anatomical reanimation (severed heads biting, crawling hands, structural bone pulverization), fluid kinematics, Archimedes buoyancy, viscous drag, physiological submersion hazards, 60Hz respiratory breath depletion, drowning accumulator, magma thermal burn damage, solid terrain hardware backface culling (`cull_back`), Z-slice hero camera mode isolation, and agent skills are verified with zero compiler warnings, zero Godot dependencies in `Chimera.Core`, zero-allocation memory pools, and discrete tick determinism (413 tests in `Chimera.Tests` + 58 tests in `Chimera.Staging.DwarfFortress.Tests`):

1. **Workspace Skills & Operational Guardrails (`.agents/skills/`):**
   - [`chimera-researcher`](.agents/skills/chimera-researcher/SKILL.md): Deep-log, transcript, git history, and multi-file research excavator. Operates via the `L.E.A.P.` protocol (Locate, Extract, Analyze, Present) to deliver concise, structured briefings back to parent chats without polluting primary context.
   - [`chimera-structural-guard`](.agents/skills/chimera-structural-guard/SKILL.md): Dwarf Fortress Structural Cave-In & Cantilever Overhang Stress Guard (`StructuralCaveInStressTests.cs`). Enforces zero floating blocks after pillar knockouts, monotonic cantilever beam span scaling, $< 2.0\text{ ms}$ scan latency, and $0\text{ B}$ steady-state GC allocation.
   - [`chimera-chaos-fuzzer`](.agents/skills/chimera-chaos-fuzzer/SKILL.md): Multi-Pillar Emergent Chain-Reaction Fuzzing Harness (`EmergentChainReactionFuzzTests.cs`). Stress-tests 1,000 ticks of coupled voxel mining, pressurized 0–7 water flooding, mud silt deposition, boulder shrapnel impacts, and extreme `SliderId` multipliers to prove zero `NaN` propagation and $0\text{ B}$ per-tick allocation.
   - [`chimera-relay-slice`](.agents/skills/chimera-relay-slice/SKILL.md): Paired-Relay Vertical Slice & No-Ghost-Feature Enforcer (`scripts/audit_tactile_and_transcript_skills.ps1`). Guarantees Shift 1 (Core C# + tests) is immediately paired with Shift 2 (Godot presentation + controls or `MainWorld.cs` Hook Request) and Voxel Primacy.
   - [`chimera-prompt-router`](.agents/skills/chimera-prompt-router/SKILL.md): Temporal Drift Pre-Flight Auditor, Chat-Lane Router (`AGENTS.md` §18 / `docs/CHAT_ROSTER.md`), Target-Chat Prompt Stamper (`🎯 PASTE INTO CHAT: [...]`), and Explicit User Expectation Contract (`👉 WHAT I EXPECT FROM YOU NEXT`).
   - [`chimera-tactile-parity`](.agents/skills/chimera-tactile-parity/SKILL.md): "Better Minecraft / Game Mash" Tactile Feel Auditor. Enforces progressive block-mining fracture stages, 1x1 grout/chamfer/masonry shaders, 3D raycast placement preview, $\ge 8\text{m}$ solid mountain roof, `Q`/`E` Z-slicing, and grounded first-person spawning (`SpawnPointResolver`).
   - [`chimera-spatial-profiler`](.agents/skills/chimera-spatial-profiler/SKILL.md): 60Hz ($16.66\text{ ms}$) spatial, voxel meshing, and physics frame-budget profiler. Enforces $\ge 75\%$ greedy mesh quad reduction, $0\text{ B}$ steady-state heap allocations, and strict latency budgets for 3D cavern stratigraphy, swept AABB collision, and 3D DDA raycasting (`SpatialAndBridgeSentinelTests.cs`).
   - [`chimera-benchmark-guard`](.agents/skills/chimera-benchmark-guard/SKILL.md): Steady-state heap allocation auditor. Automates mathematical 0-byte GC delta verification across 60Hz discrete tick loops (`AllocationInvariantTests.cs`).
   - [`chimera-traffic-controller`](.agents/skills/chimera-traffic-controller/SKILL.md): Concurrency and file collision safety guardian. Manages atomic cross-conversation file locks in `.agents/locks/` via `scripts/manage_locks.ps1`, preventing race conditions when multiple chats run in parallel.
   - [`chimera-flow`](.agents/skills/chimera-flow/SKILL.md): Master operating system ("FLOW") unifying task assessment, adaptive model selection (Flash vs Pro), invariant pre-flight, swarm dispatch with file isolation, test verification gates, gap analysis, atomic wiki sync, and `Initiate progress report`.
   - [`chimera-bridge-sentinel`](.agents/skills/chimera-bridge-sentinel/SKILL.md): The Contract Bridge Guardian and Feature Actualization Sentinel (`scripts/audit_bridge_coverage.ps1` + `SpatialAndBridgeSentinelTests.cs`). Continuously audits `Chimera.Core` against `Chimera.Presentation.Godot`, validates naming compliance against `docs/NAMING_AND_CONTRACT_DICTIONARY.md`, guarantees zero Godot references leak into Core, tracks un-rendered Core capabilities in `wiki/presentation/presentation_coverage_matrix.md`, and enforces the FLOW Uncompromising Depth Gate.
   - [`chimera-assessor`](.agents/skills/chimera-assessor/SKILL.md): Strategic task triage engine. Assesses next implementation steps, evaluates cognitive complexity, routes model tiers, and branches deep research into isolated staging folders (`src/Staging/<Module>`).
   - [`chimera-gap-analysis`](.agents/skills/chimera-gap-analysis/SKILL.md): Audits the delta between baseline code and newly created features against `docs/PRD_MASTER.md`.
   - [`chimera-core-integrator`](.agents/skills/chimera-core-integrator/SKILL.md): "PRINCIPLE SKINNER" governance gatekeeper. Ingests candidate staging code, convenes the Committee of Specialists, enforces zero-allocation invariants, and issues behavioral course-corrections.
   - [`chimera-invariants`](.agents/skills/chimera-invariants/SKILL.md): Enforces zero Godot references in Core, discrete 60Hz ticks, zero steady-state heap allocations, and lock-free `DoubleBufferedSnapshot`.
   - [`chimera-swarm-protocol`](.agents/skills/chimera-swarm-protocol/SKILL.md): Runbook for defining and coordinating the 8-role swarm safely without triggering 429 quota exhaustion.
   - [`chimera-toolchain`](.agents/skills/chimera-toolchain/SKILL.md): Local toolchain procedures (.NET 8 SDK, Godot 4.7.2 Mono, test execution).
   - [`chimera-wiki-manager`](.agents/skills/chimera-wiki-manager/SKILL.md): Operational protocol enforcing atomic doc-code synchronization on add, modify, or delete, eliminating architectural drift across sessions.
   - [`chimera-checkpoint-handoff`](.agents/skills/chimera-checkpoint-handoff/SKILL.md): Standardized protocol for checkpointing progress, closing out sessions, auditing invariants, and synthesizing reports for orchestrating agents.
   - [`chimera-sentinel`](.agents/skills/chimera-sentinel/SKILL.md): Project Immune System and Adaptive Safeguard Advisor. Dynamically analyzes incoming prompts and side projects to provision skills and roles, generates subsystem quality control gates, and turns discovered defects into automated regression tests.
   - [`chimera-ideator`](.agents/skills/chimera-ideator/SKILL.md): Combinatorial Synthesis & Iterative Idea Stacking Engine. Surveys diverse mechanics, crosses domain boundaries, stacks ideas iteratively, and stress-tests designs through the Tri-Council.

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
   - [`narrative/director_and_voice_pipeline.md`](wiki/narrative/director_and_voice_pipeline.md): Decoupled Triad, Ollama streaming, storyteller tension pacing, and fallback directives.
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
- **Unit & Concurrency Tests (409/409 Passing: 100% Green across Chimera.Tests and Chimera.Staging.DwarfFortress.Tests, including Presentation Build Gate):**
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
- **Current Milestone:** Phase 8.9 Tactile Placement Polish, Fluid Splash Particles & Cavern Mesher Boundary Encapsulation (463 Tests Passing) | [Phase 9 Voice Pipeline FROZEN].
- **Hook Requests:** None (All hooked).
- **Recent Deliverables:**
  - Voxel Mesher Boundary Isolation & Encapsulation Fix (`GreedyVoxelMesher.cs`, `VoxelEngineTests.cs`):
    - **Neighbor Boundary Face Culling:** Enforced strict chunk boundary encapsulation preventing chunks from emitting faces belonging to neighboring chunk voxels (`q < 0` and `q >= dimD - 1`). Completely eliminated floating boundary quad tears and duplicate coplanar rendering across subterranean chunk borders.
    - **Unit Test Coverage (`VoxelEngineTests.cs`):** Added `GreedyMesher_AdjacentSolidNeighbor_DoesNotEmitNeighborFacesIntoCurrentChunk` verifying that chunks adjacent to solid neighbor walls never emit foreign boundary faces into their own meshes. 410 tests green in `Chimera.Tests`.
  - Tactile Block Placement Polish (`MainWorld.cs`):
    - **Continuous Breathing Pulse Animation:** Modulated placement preview cursor alpha with 60Hz procedural sine wave (`0.35 + 0.15 * sin(t)`).
    - **Color-Coded Dynamic Placement Validation:** Preview box renders Crimson Red when placement cell overlaps hero body (`VoxelPlacementRules.CellOverlapsBody`), Amber Orange when planting subterranean crops on invalid rock floor without mud silt or soil, and Neon Cyan for valid placement.
    - **Tactile Audio Feedback:** Procedural 22.05 kHz 35ms exponential-decay damped sine wave audio click/thud synthesized via `AudioStreamWav`, played on right-click block placement with zero external asset dependencies.
  - Fluid Splash GPU Particles (`MainWorld.cs`):
    - **Radial Fluid Transition Splashes:** Added `GpuParticles3D` with reactive `KinematicCollisionFlags.InFluid` transition triggers, emitting radial water droplet bursts or buoyant ember spark plumes when entering/exiting subterranean fluids.
  - Fluid Immersion Relay & Respiratory/Thermal Hazard Simulation (`FluidSubmersionState.cs`, `FluidImmersionPresenter.cs`, `MainWorld.cs`, `WorldRenderSnapshot.cs`, `FluidKinematicsTests.cs`):
    - **Core Physiological Submersion Simulation (`FluidSubmersionState.cs`):** Pure C# unmanaged struct (`[StructLayout(LayoutKind.Sequential)]`) stepped at 60Hz. Models continuous breath depletion (1.0s/s while `HeadSubmerged`), rapid open-air recovery (3.0s/s), drowning damage accumulator (10.0 HP/s when breath exhausts), and magma thermal damage accumulator (40.0 HP/s wading, 60.0 HP/s submerged). 0-byte steady-state GC allocation.
    - **Presentation Immersion & Breath HUD Indicator (`FluidImmersionPresenter.cs`, `MainWorld.cs`):** Wired dynamic full-screen water/magma tint overlay and top-center hazard indicator rendering real-time animated breath bubbles `🫧 Breath: [●●●●●○○○○○] 12.4s`, flashing drowning warnings `⚠️ DROWNING! NO BREATH! (-10 HP/s) ⚠️`, magma heat alarms `🔥 MAGMA SUBMERSION — CRITICAL HEAT! 🔥`, and surface swimming status `🏊 SWIMMING (Surface)`.
    - **Unit Test Suite (`FluidKinematicsTests.cs`):** Added 4 unit tests verifying full breath initialization, submersion breath depletion and drowning damage accumulation, open-air breath recovery, and magma thermal damage. All 10 tests green in `FluidKinematicsTests.cs`.
  - Deep 3D Cavern Stratigraphy & Vertical Chunk Streaming Expansion (`MainWorld.cs`, `CavernRegionCarver.cs`, `VoxelChunkStreamer.cs`):
    - **Deep Chunk Streaming down to Y: -96m:** Expanded chunk generation and streaming bounds from `cy = -6` (elevation $-96\text{m}$) to `cy = 8` ($+143\text{m}$), fully meshing and rendering all 3 Dwarf Fortress cavern layers (Cavern 1 Spore Forest: -9..11m, Cavern 2 Sunken Sea: -39..-14m, Cavern 3 Adamantine Abyss: -68..-44m) and the Magma Sea (-80m).
    - **Commander Mode Deep Z-Slicing & Subterranean Telemetry:** Extended Commander Z-slicing down to $-96\text{m}$ and added continuous real-time subterranean zone/stratum and depth telemetry to the HUD (`Subterranean [Cavern 1: Spore Forest] (18m depth, Y=2)`).
  - Architectural Integrity Test Gate (`ContractsAndArchitectureTests.cs`):
    - Added `RepositoryIntegrity_RulesDietAndHandoffBudgetsEnforced` verifying `AGENTS.md` <= 20 KB and handoffs <= 12 KB budgets.
  - Fluid Kinematics & Buoyancy (`AabbVoxelCollider.cs`, `KinematicBodyState.cs`, `FluidKinematicsTests.cs`): Discrete 60Hz Archimedes buoyancy, viscous drag, and swim stroke impulse. 6 tests passing in `Physics/FluidKinematicsTests.cs`.
  - Phase 8.9 Autonomous Colonist Architect Designations (`ArchitectDesignationOrder.cs`, `PawnJobDriver3D.cs`, `ArchitectMenu.cs`, `MainWorld.cs`, `ArchitectDesignationJobTests.cs`):
    - **Pure C# Unmanaged Order Contract (`ArchitectDesignationOrder.cs`):** Created blittable struct (`[StructLayout(LayoutKind.Sequential, Pack = 4)]`) encapsulating `PawnJobKind JobKind`, target voxel coordinates `(TargetX, TargetY, TargetZ)`, and `MaterialId BuildMaterial` with zero Godot references.
    - **Zero-Allocation 3D Colonist Architect Job Driver (`PawnJobDriver3D.cs`):** Extended `PawnJobKind` with `MineVoxel`, `ClearSilt`, `FellFlora`, `SmoothRock`, and `ConstructStructure`. Added 64-slot ring buffer `_orderBuffer`, `TryResolveAdjacentStandPosition` (evaluating 35 foot offsets via `VoxelPathfinder.IsValidStandPosition` while preventing self-entombment during `ConstructStructure`), unreachable order skipping (`TryStartNextQueuedDesignation`), and `ExecuteArchitectGoalInteraction`:
      - `MineVoxel`: Strikes target rock with workSpeed-scaled `StrikerGeometry.CreatePickaxe`, accumulating damage until fractured.
      - `ClearSilt`: Resets `MudSiltDepth.CleanBedrock` via `VoxelWorld.SetVoxelMudSilt` while preserving bits `0..5` plastic strain.
      - `FellFlora`: Harvests timber and `FloraPlumpHelmet` crops with a battleaxe striker.
      - `SmoothRock`: Dresses limestone/chalk/dolomite into `RockMarble` and clears micro-fissure strain and surface silt.
      - `ConstructStructure`: Places or seals solid fortification walls via `VoxelWorld.PlaceOrSealVoxel`.
    - **Commander Mode Input & 60Hz Worker Coupling (`ArchitectMenu.cs`, `MainWorld.cs`):** Wired `ArchitectMenu` `[⛏ Orders]` and `[🧱 Structure]` selections to enqueue `ArchitectDesignationOrder` on left/right click in `CommanderOrbit` mode (`_pendingArchitectOrders`), drained on the 60Hz worker thread into `_colonistJobDriver`, triggering chunk remeshing, `SubterraneanHydrologyCoupler` notifications, and `DfStructuralIntegrityScanner` cave-in checks upon completion. Fixed colonist and furniture spawn coordinates in `MainWorld._Ready()` to derive dynamically from `playerBaseX`/`playerBaseZ` and `_stratigraphy.GetSurfaceElevation`.
    - **Unit Test Suite & QA Audit (`ArchitectDesignationJobTests.cs`):** Added 8 unit tests covering all 5 Architect job types, 0-byte steady-state GC allocation verification, unreachable designation skipping, and anti-self-entombment during structure construction. Audited and cleared by `qa-peer-auditor` (`Model: 'pro'`).
  - Preemptive Precognition, Retirement-Only Commit Gate & Programmatic Traffic Controller (`AGENTS.md` §13, §16, `HANDOFF_PROTOCOL.md` §3, `scripts/manage_locks.ps1`, `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`):
    - **Programmatic Concurrency Pre-Flight Gate (`scripts/manage_locks.ps1`):** Upgraded `manage_locks.ps1 -Action Acquire` to parse `git status --porcelain` and physically block lock acquisition if target files in `src/Chimera.Core/` or `src/Chimera.Presentation.Godot/` contain uncommitted modifications from outside the turn.
    - **Retirement-Only Commit Gate (`AGENTS.md` §13 & `HANDOFF_PROTOCOL.md` §3):** Restricted "Press 1 to Commit" exclusively to conversation retirement boundaries (~Turn 25–30 or closing major epics) to eliminate mid-turn clutter. Mandated that pressing 1 immediately presents the complete handoff package and fresh-boot prompt for the next session.
    - **Mandatory Visible Turn Counter (`AGENTS.md` §7):** Enacted `Turn: [X / 30]` in line 1 of every response banner with automated amber/red warning at Turn 25+ to prevent context degradation and forgotten handoffs.
    - **Preemptive Foresight Ledger (`docs/PREEMPTIVE_FORESIGHT_LEDGER.md`):** Cataloged Incidents #001, #002, and #003 with root-cause analysis, precognitive heuristics, and the automated intake contract for the `SKILL UP OPTIMIZATION` chat.
  - Candidate B: Subterranean Conserved Hydrology & Mud Silt Deposition (`DfSubterraneanHydrologyEngine.cs`, `SubterraneanHydrologyCoupler.cs`, `MainWorld.cs`, `VoxelColorPalette.cs`, `HydrologyAndMudSiltTests.cs`):
    - **Core Cellular Fluid Simulation:** Maintained 100% of cellular fluid and silt kinetics in `Chimera.Core.Macro.Hydrology.DfSubterraneanHydrologyEngine` (zero Godot references). Discrete 0-7 fluid levels, hydrostatic pressure siphoning, and hydrothermal obsidianization.
    - **1Hz Mud Silt Deposition Synchronizer:** In `MainWorld.cs`, wired `SynchronizeMudSiltToVoxelWorld()` into the 1Hz simulation worker loop (`microTick % 60 == 0`), ensuring receding and drained water deposits permanent `MudSiltDepth.ArableSporeSoil` (Level 3) onto solid rock floors below (`_needsRemesh = true`).
    - **Greedy Dual-Surface Meshing:** Verified `GreedyVoxelMesher` emits active fluid cells (`LiquidWater`, `LiquidMagma`) via `AddFluidQuad` which `VoxelChunkNode` binds to `voxel_fluid.gdshader` with depth-fade absorption, wave ripples, and soft shore fading.
    - **Tactile Mud Patina Floor Darkening:** `VoxelColorPalette.GetVoxelVertexColor` blends upward-facing floor quads with `siltTint` based on mud depth, darkening rock floors by up to 75% towards dark peat/humus `RGB(0.18, 0.14, 0.10)`.
    - **Immediate Plump Helmet Agriculture:** Bare dry rock floors reject spore planting; once water recedes and deposits arable silt, Hotbar Slot [7] immediately accepts planting bioluminescent Plump Helmet crops.
    - **Comprehensive Test Suite:** Created `src/Chimera.Tests/HydrologyAndMudSiltTests.cs` verifying 0 heap allocations, permanent arable silt deposition, voxel transfer, planting validation, and fluid quad meshing.
  - 3D Voxel Placement Preview Box & Masonry Chamfer Shaders (`MainWorld.cs`, `voxel_terrain.gdshader`, `VoxelPlacementRules.cs`):
    - **3D Glowing Wireframe Placement Cursor:** Implemented `_placementPreviewBox` in `MainWorld.cs`, a 1.02m translucent cyan preview cube (`Color(0.2, 0.95, 1.0, 0.40)`) rendered unshaded with double-sided visibility. Every frame in `UpdatePlacementPreview`, raycasts from mouse in Commander Orbit mode (160m) or center of screen in Hero First-Person mode (8m) using `VoxelRaycast.Cast()` and snaps directly to `hit.PlacementVoxel + Vector3(0.5, 0.5, 0.5)`. The player sees exactly where their block will materialize before clicking, completely eliminating placing blocks directly in front of the camera lens.
    - **Tactile Chamfer Bevels, Grout Lines & Masonry Shaders:** In `voxel_terrain.gdshader`:
      - 1x1 block outer grout lines (`smoothstep(0.0, 0.045, min_edge)`) delineating individual blocks across greedy-meshed surfaces.
      - Directional chamfer bevel shading (`smoothstep(0.045, 0.16, min_edge)`) giving flat block faces true 3D tactile depth.
      - 2:1 running-bond brick masonry pattern on vertical stone walls (`vec2 brick_uv = v_uv * vec2(1.0, 2.0)` with row staggering `brick_uv.x += mod(row, 2.0) * 0.5`).
      - Subtle surface micro-grain noise (`(0.94 + grain * 0.12)`) eliminating the flat plastic look.
  - Minecraft Standard Single-Pass 3D Cavern Stratigraphy (`GeologicalStratigraphyGenerator.cs`, `GeologicalCavernTests.cs`):
    - Replaced the brittle two-pass cavern clearing with single-pass continuous 3D density noise directly inside `GeologicalStratigraphyGenerator.SampleVoxel`: `if (depthBelowSurface >= 8 && worldY > 8 && worldY < 52) caveNoise > 0.42f => Air`.
    - Preserves a guaranteed $\ge 8\text{m}$ thick solid mountain roof and mantle, completely preventing seeing through the land or hollow holes on surface terrain.
    - Verified by dedicated test suite `GeologicalCavernTests.cs` (`GeologicalStratigraphy_SinglePassCaverns_PreservesSolidMountainRoof` and `GeologicalStratigraphy_DeepSubterraneanZones_CarvesCaverns`).
  - Terminal Compiler Remediation (Latest 6 Errors Resolved):
    - Fixed 5 CS0104 errors in `PlayerSessionPersistence.cs` by explicitly qualifying `global::Godot.FileAccess` to eliminate namespace ambiguity with `System.IO.FileAccess`.
    - Fixed CS7036 in `MainWorld.cs` line 1152 by providing the missing 8th parameter (`bloodPumping`) to `_colonistHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _)`.
  - Terminal Compiler Remediation (Prior 8 Errors Resolved):
    - Fixed CS1061 in `VoxelShelterBuilder.cs` by changing `IVoxelVolume` parameter to `VoxelWorld` in `ConstructShelter`.
    - Fixed CS1061 in `SpawnPointResolver.cs` by adding `IsSolid` and `IsAir` properties to `StratumSample.cs`.
    - Fixed CS1739 in `VoiceCommandParser.cs` by converting `PerformanceScriptRecord` invocations to positional arguments.
    - Fixed CS0111 in `MainWorld.cs` by merging duplicate `_ExitTree()` declarations.
  - Preemptive Precognition & Foresight Ledger Enacted (`AGENTS.md` §16, `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, `.agents/skills/chimera-traffic-controller/SKILL.md`):
    - Codified **Section 16 (Preemptive Precognition, Foresight & Systematic Learning Ledger Protocol)** in `AGENTS.md` enforcing the **Dirty-Tree Pre-Flight Concurrency Invariant**: before proposing, planning, or executing direct edits to any file in `src/`, the agent must verify `git status`. If target files show uncommitted edits from outside the current turn, direct editing is strictly prohibited, alerting the user and routing to staging or blueprint prompt export.
    - Created `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` as the continuous clearinghouse cataloging all user warnings, corrections, blind spots, and architectural flaws, formatted for automated ingestion by the **SKILL UP OPTIMIZATION** chat.
    - Cataloged Incident #001 (MainWorld.cs Concurrency Collision & Silt Presentation Link Blind Spot) detailing the exact cognitive failure modes, root causes, and precognitive heuristics to prevent recurrence.
  - Hybrid Menu Architecture & Zero-Hardcoding UI Systems (`CreativeInventoryMenu.cs`, `HeroInventoryMenu.cs`, `ArchitectMenu.cs`, `MainMenu.cs`, `GameManager.cs`, `MainWorld.cs`):
    - **Minecraft Creative Mode Unlimited Palette (`CreativeInventoryMenu.cs`):** Full-screen searchable modal UI with category tabs (`All`, `Rocks`, `Soils`, `Metals & Ores`, `Wood & Flora`, `Fluids`) dynamically populated from `MaterialRegistry.AllMaterials` and continuous physical yield tensors. Color-coded buttons with `VoxelColorPalette.GetBaseColor` swatches, continuous parameter inspection tooltips (density, yield tensors, melting point), and 1-click hotbar slot equipping.
    - **Hero Survival Character Sheet & Inventory (`HeroInventoryMenu.cs`):** Three-column hybrid dashboard accessed via `Key.E` in First-Person Hero mode:
      1. Left Column: Minecraft-style 27-slot (3x9) backpack grid, 8-slot hotbar strip, and interactive tool maintenance buttons for whetstone honing (`[R]`) and anvil reforging (`[F]`).
      2. Center Column: Dwarf Fortress anatomical wound doll tracking tissue layers, skull, brain, throat, spine, ribs, heart, lungs, limbs, and health capacities (consciousness, manipulation, blood loss %, pain %).
      3. Right Column: RimWorld need decay curves (Food, Rest, Joy, Mood), mental break thresholds (Minor, Major, Extreme), and DF skills (Mining, Masonry, Blacksmithing, Agriculture, Combat).
    - **Dwarf Fortress & RimWorld Architect Dock (`ArchitectMenu.cs`):** Bottom-docked categorized planning and construction bar in Commander Orbit mode with sliding sub-palettes:
      - `[⛏ Orders]`: Mine Voxel, Clear Silt, Fell Flora, Smooth Rock, Deconstruct.
      - `[🧱 Structure]`: Limestone Wall, Granite Bastion, Basalt Wall, Oak Timber, Marble Tile, Fertile Loam.
      - `[⚙ Production]`: Mason Bench, Metalsmith Forge, Smelter Furnace, Ferment Still, Crop Plot.
      - `[📦 Zones]`: Stockpile: Ore, Stockpile: Stone, Growing Zone (Plump Helmet), Living Quarters, Shelter Bunker.
      - `[🛡 Security]`: Minecart Rail, Buffer Stop, Ballista Siege Emplacement, Spike Trap, Drawbridge.
    - **Main Menu Mode & Perspective Selector (`MainMenu.cs`, `GameManager.cs`):** Added toggle buttons for Game Mode (`Survival` vs `Creative`) and Starting Perspective (`Hero First-Person` vs `Commander Orbit`), smoothly passing flags to `MainWorld` via `GameManager`.
  - Resolution of Walking, Z-Slicing & Interactive Voxel Gameplay (`CameraController.cs`, `MainWorld.cs`):
    - **Grounded Avatar Walking:** Fixed camera initialization so game boots directly into `HeroFirstPerson` mode with captured mouse look, WASD avatar walking, Space jumping, and Shift sprinting. Added Creative sprint boost ($2.2\times$). Pressing `Tab` or `H` smoothly toggles to `CommanderOrbit`.
    - **Dwarf Fortress Stratigraphy Z-Slicing:** Initialized `_currentSliceY` dynamically to terrain surface elevation + 1 ($y = \text{groundY} + 2$) rather than sky elevation 250m. Slices mountain open immediately on tick 0. Wired `Q` to slice DOWN 1 z-level into caverns and `E` (or `PageUp`) to slice UP 1 z-level in Commander mode. Camera target height pan remapped to `PageUp`/`PageDown` so `Q`/`E` are strictly dedicated to Z-slicing.
    - **Creative 1-Click Instant Mining & Construction:** Added `IsInstant = true` to `VoxelEditAction`; in Creative Mode, left-clicking fractures and removes blocks instantly on 1 click. Right-clicking places selected palette block without consuming survival resources.
    - **Right-Click Orbit Interference Fix:** Disentangled camera orbit dragging in Commander mode to Middle Mouse Button or `Alt + Right Drag`, leaving pure Right-Click 100% dedicated to reliable block placement and designations.
  - Living Wiki & Architectural Single Source of Truth:
    - Authored comprehensive documentation in `wiki/presentation/hybrid_menu_architecture.md`.
    - Updated master index in `wiki/README.md`.
  - Whisper STT Voice Command Parser (`Chimera.Voice.VoiceCommandParser`, `VoiceCommandContracts.cs`, `VoiceCommandParserTests.cs`):
    - Created standalone C# library `src/Chimera.Voice/` adhering to pure Model-View isolation principles. Zero Godot references.
    - High-speed deterministic regex parser extracting actions (`MineVoxelArea`, `ConstructWall`, `PlantCrops`, `OrderRetreatToShelter`, `DraftColonist`, `TriggerSoundtrackNext`, `RequestTacticalReport`), 3D target coordinates, colonist/pawn entity IDs, and confidence metrics.
    - `TryTranslateToDirective` converts high-confidence spoken commands into unmanaged `NarrativeDirectiveRecord` structs ready for enqueue into `NarrativeEventSink`.
    - Comprehensive unit test suite with 19 tests in `VoiceCommandParserTests.cs` covering colloquial speech phrasing, coordinate parsing, pawn draft IDs, and directive translation.
    - Full solution verification: 400/400 tests passing (347 in `Chimera.Tests` + 53 in `Chimera.Staging.DwarfFortress.Tests`).
  - Translucent Subterranean Fluid & Molten Magma Shaders (`voxel_fluid.gdshader`, `VoxelChunkNode.cs`, `VoxelWorldPresentation.cs`, `DfCavernStratigraphyGenerator.cs`, `GreedyVoxelMesher.cs`, `DfCavernBiomeAndHydrologyTests.cs`):
    - Dual-Surface Greedy Chunk Meshing: `GreedyVoxelMesher` and `ChunkMeshData` cleanly partition quads into solid terrain (`AddQuad`) and permeable liquid surfaces (`AddFluidQuad`). `VoxelChunkNode` binds solids to `MeshInstance3D` with trimesh physics collision, and fluids to `FluidMeshInstance` without collision, allowing players and creatures to swim, wade, and navigate through subterranean waters.
    - Physical Depth-Fade Absorption: Using Godot 4 `hint_depth_texture` and `INV_PROJECTION_MATRIX`, linear depth difference ($\Delta z = z_{\text{linear}} - z_{\text{surface}}$) is calculated per fragment. Applies the Beer-Lambert exponential absorption law ($A = 1 - e^{-\Delta z / d_{\text{absorb}}}$), deepening water coloration from shallow azure to abyssal cyan/indigo and eliminating hard polygon intersection clipping along cavern rock walls via soft shore fading.
    - Refractive Flow Distortion: Uses dual-direction sinusoidal wave derivatives coupled with `hint_screen_texture` and perturbed normal mapping. Underwater rock surfaces refract dynamically with traveling ripples, while upward water surfaces exhibit animated specular gleam and Fresnel edge reflections.
    - Molten Magma Convective Dynamics: Viscous convective flow simulation featuring procedural semi-solid cooling crust plate drift, fiery fissure heat veins, and pulsating incandescent core emission ($T \sim 1450\text{ K}$, $2.8\times$ emission boost).
    - Cavern 2 Sunken Sea Fluid Worldgen: `DfCavernStratigraphyGenerator` generates water reservoirs in Cavern 2 ($y \le 56$) and molten magma pools in the Magma Sea ($y \le 15$).
    - Zero Godot References in Chimera.Core: All fluid voxel data structures (`MaterialId.LiquidWater`, `MaterialId.LiquidMagma`, `Voxel.CreateFluid`) remain strictly within pure C# (.NET 8.0) assemblies, verified by `ContractsAndArchitectureTests.ModelViewIsolation_CoreAssemblyHasZeroGodotReferences`.
    - Dedicated Verification Suite: Added `Voxel_CreateFluid_SetsFluidAndTransparentFlagsWithoutSolid`, `VoxelWorld_CavernGeneration_GeneratesSunkenSeaWaterAndMagmaFlows`, and `GreedyVoxelMesher_DualSurfaceMeshing_SeparatesFluidAndSolidQuads` (380/380 tests green across solution).
  - Terrain Visual Polish & See-Through Land Remediation (`MainWorld.cs`, `voxel_terrain.gdshader`, `GreedyVoxelMesher.cs`):
    - Solid Stratigraphy Generation: Restored `_voxelWorld.GenerateRegion(stratigraphy, minRegion, maxRegion)` for chunks 0..6 across 9x9 chunks (144m × 144m), followed by subterranean cavern carving (`GenerateCavernRegion`) in chunks 0..3 below surface elevation. Eliminates hollow see-through holes on surface terrain by establishing a solid geological mantle.
    - Double-Sided Mesh Rendering: Switched `voxel_terrain.gdshader` to `render_mode cull_disabled`. Completely eliminates backface culling gaps and triangular voids at oblique angles and step boundaries.
    - Directional Shadow Bias Hardening: Configured `ShadowBias = 0.04f` and `ShadowNormalBias = 1.2f` with `Parallel4Splits` on `DirectionalLight3D` to eliminate shadow acne and light leaks through sharp 90-degree voxel step corners.
    - Lush Meadow Grass Shader: Broadened upward-normal grass tint (`v_normal.y > 0.7`) to all earthy surface soil materials (Loam, Silt, Sand, Clay) with hash-based subtle procedural hue variation, transforming the pale yellow expanse into a vibrant green meadow while preserving steep rock/cliff walls as geological strata.
    - Screen-to-World Mouse Raycasting in Commander Mode: Added `cam.ProjectRayOrigin(mb.Position)` and `cam.ProjectRayNormal(mb.Position)` with 160m reach, allowing players to click directly on any voxel on screen to mine or right-click to place blocks.
  - Interactive Player Crop Planting & 8-Slot Hotbar Architecture (`MainWorld.cs`, `MaterialId.cs`, `MaterialRegistry.cs`, `VoxelColorPalette.cs`, `VoxelCustomDataTests.cs`):
    - Added `MaterialId.FloraPlumpHelmet = 405` registered with organic properties (`solidDensity = 350 kg/m³`, soft yielding tensor `impactYield = 500 kPa`), and custom deep purple albedo in `VoxelColorPalette` (`RGB(0.52, 0.16, 0.58)` with alpha bioluminescence emission `80/255 = 0.31`).
    - Expanded Hotbar to 8 distinct slots: `[1] Pickaxe, [2] Chisel, [3] Warhammer, [4] Battleaxe, [5] Granite Fort, [6] Oak Wood, [7] Plump Helmet Spawn, [8] Loam Soil`.
    - Wired Right-Click Subterranean Agriculture: Raycasts target air cell via `PlacementVoxel`; validates floor substrate directly below (`placeY - 1`) requiring `MudSiltDepth >= LightDust` or native Soil (`MaterialCategory.Soil`). Bare dry rock floors reject planting with tactical HUD feedback.
    - Integrated with `DfSubterraneanEcosystemEngine`: Plants sprout into flora cells and step growth at 1 Hz in simulation worker loop.
    - Natural Cavern Floor Silt & Wild Spore Crops: `VoxelChunk.PopulateFromCavernStratigraphy` automatically deposits `MudSiltDepth.ArableSporeSoil` in Cavern 1 (Spore Forest), `MoistSilt` in Cavern 2 (Sunken Sea), and sprouts wild plump helmets with gentle bioluminescence.
    - Added unit tests `CavernWorldgen_PopulateFromCavernStratigraphy_GeneratesFloorSiltAndSporeCrops` and `VoxelWorld_CropPlanting_RequiresSiltOrSoil_RejectsBareDryRock` (362/362 passing).
  - Thread-Safe Infinite Chunk Streaming & Run-Length Hydrology Caching (`VoxelWorld.cs`, `SubterraneanHydrologyCoupler.cs`, `MainWorld.cs`, `CavernCarveIntegrationTests.cs`):
    - Remediated `MED-02`: Routed `VoxelChunkStreamer.UpdateCenter`, `_voxelWorld.UnloadChunk`, and `_voxelWorld.GenerateSingleChunk` onto the 60 Hz simulation worker thread in `MainWorld.cs` (using volatile `_streamingCenterChunkX/Z` and `_retiredChunkMeshes` queue for Godot node retirement), and synchronized `_chunks`/`_chunkPool` in `VoxelWorld.cs` with `_chunkSyncLock` so UI-thread `VoxelRaycast.Cast` preview queries never race with chunk loading/unloading.
    - Unified `VoxelWorld.GenerateSingleChunk` with `CavernRegionCarver.CarveChunk` for `coord.Y <= 0` so newly streamed subterranean chunks match initial cavern worldgen (`DefaultCavernDepthOffset = 84`, natural $\le 318\text{ K}$ geothermal crust).
    - Remediated `LOW-01`: Added 16-voxel run-length `VoxelChunk` caching in `SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld`, cutting dictionary hash lookups by $16\times$ while preserving 0-byte steady-state GC allocation.
    - Verified by `VoxelWorld_GenerateSingleChunk_MatchesCarveRegion_AndConcurrentAccessIsThreadSafe` in `CavernCarveIntegrationTests.cs`.
  - Subterranean Hydrology Flood Propagation & Right-Click Breach Sealing (`SubterraneanHydrologyCoupler.cs`, `VoxelWorld.cs`, `VoxelPlacementRules.cs`, `MainWorld.cs`, `CavernCarveIntegrationTests.cs`):
    - Created `SubterraneanHydrologyCoupler` in `Chimera.Core.Voxels` providing zero-allocation bi-directional synchronization between `VoxelWorld` and `DfSubterraneanHydrologyEngine` ($64 \times 64 \times 64$ volume at world offset $(-32, -48, -32)$, covering the Sunken Sea and Spore Forest).
    - Mining a rock voxel adjacent to a Sunken Sea (`Cavern 2`) water basin invokes `NotifyVoxelMined`, opening the hydrology cell (`IsSolid = false`) and triggering pressurized 0-7 gravity, lateral, and Pascal U-tube flood propagation at 10 Hz into adjacent cavern tunnels (`SynchronizeToVoxelWorld`).
    - Added `VoxelWorld.PlaceOrSealVoxel` and updated `VoxelPlacementRules.ValidateTarget` to allow right-click stone placement into permeable fluid cells (`!IsSolid`), displacing water/magma, invoking `NotifySolidVoxelPlaced` (`IsSolid = true`, `WaterDepth = 0`), and halting flood inflow.
    - Synchronizes hydrothermal obsidian (`RockObsidian` when water meets magma), Nether-Cap frozen ice dams (`SolidIce` at 273 K), and receding-water floor mud silt (`MudSiltLevel` 1-3).
    - Verified by 4 dedicated tests in `CavernCarveIntegrationTests.cs` (`SubterraneanHydrologyCoupler_MiningSunkenSeaWall_TriggersPressurizedFloodPropagation`, `SubterraneanHydrologyCoupler_RightClickPlaceOrSeal_DisplacesFluidAndHaltsFloodInflow`, `SubterraneanHydrologyCoupler_HydrothermalObsidianAndNetherCapIce_SolidifyInVoxelWorld`, and `SubterraneanHydrologyCoupler_SynchronizeToVoxelWorld_ZeroSteadyStateHeapAllocation` — 412/412 tests green).
  - Subterranean Cavern Generation & Interactive Fort Construction (`MainWorld.cs`, `CavernRegionCarver.cs`, `VoxelPlacementRules.cs`, `VoxelWorld.cs`, `VoxelChunk.cs`, `VoxelRaycast.cs`, `CavernCarveIntegrationTests.cs`, `DfCavernBiomeAndHydrologyTests.cs`):
    - Non-Destructive Multi-Tier Cavern Carving from Y: -4 to 4 (`CavernRegionCarver.CarveRegion`): Translates `DfCavernStratigraphyGenerator` beneath the solid `GeologicalStratigraphyGenerator` surface mantle (default depth offset +84, keeping a solid roof $\ge 4$ voxels beneath surface valleys), exposing Cavern Layer 1 (Spore Forest at world $Y = -9..11$, arable spore soil silt, wild Plump Helmets) and Cavern Layer 2 (Sunken Sea at world $Y = -39..-14$, moist silt, `LiquidWater` fluid basins), while replacing the surface generator's incandescent 1350 K plutonic band with natural geothermal temperatures ($\le 318\text{ K}$).
    - Hollow Chamber & Interior Ceiling Greedy Meshing: `GreedyVoxelMesher` seamlessly evaluates air/solid and fluid/solid void boundaries across all 3 spatial axes, generating outward-normal quads (including downward `-Y` interior ceiling domes) verified by `GreedyMesher_EmitsDownwardCeilingQuads_ForCarvedHollowChambers`.
    - Interactive Right-Click Fort Construction & `VoxelPlacementRules`: Added `PlacementVoxel` property to `VoxelRaycastHit` and `VoxelPlacementRules` (`ValidateTarget` + `CellOverlapsBody`) preventing hero self-entombment, origin-inside-solid placement, and cross-thread torn reads (using `_snapshotBuffer.Current.HeroKinematicState.Bounds` on the UI thread and authoritative validation on the 60Hz worker thread). Extended Commander Z-slice controls (`PageUp`/`PageDown` and `Ctrl+Wheel`) down to $Y = -64$.
    - Dedicated Verification Suite: 9 integration tests in `CavernCarveIntegrationTests.cs` plus `DfCavernBiomeAndHydrologyTests.cs` (400/400 tests green across solution).
  - Phase 9 Narrative Director & Voice Pipeline (`Chimera.Narrative`, `Chimera.Core.Director`, `DirectorAndNarrativeTests.cs`):
    - Created `Chimera.Narrative` standalone library implementing the Decoupled Triad (Model-Director-View) architecture.
    - `TensionCurveModel.cs` (`Chimera.Core.Director`): Pure C# storyteller pacing curves modeling Cassandra Classic (10-day cyclic wave), Randy Random (Poisson hash-seeded wander), and Phoebe Chillax (16-day extended calm) with logarithmic-linear wealth and pawn threat point budgets.
    - `ProceduralIncidentGenerator.cs` (`Chimera.Core.Director`): Instant, deterministic fallback generator producing rich `NarrativeDirectiveRecord` (hostile ambushes, diluvian floods, subterranean tremors, mental break crises, merchant caravans) and `PerformanceScriptRecord` when Ollama is offline or in ultra-low-latency mode.
    - `OllamaClient.cs` (`Chimera.Narrative`): High-performance asynchronous HTTP client for local neural runtimes (`http://localhost:11434/api/generate`), supporting streaming and JSON format mode with timeout and cancellation protection.
    - `DirectorOrchestrator.cs` (`Chimera.Narrative`): Non-blocking orchestrator processing `SimTelemetrySnapshot` out-of-band, validating output grammar, managing a 3-strike circuit breaker, routing sim directives into `NarrativeEventSink`, and invoking `OnPerformanceScriptProduced`.
    - `DirectorJsonContracts.cs` & `PromptTemplates.cs`: Lenient JSON parser stripping markdown fences and building high-density telemetry prompts from world tension, focal pawns, and chronicle events.
    - `MainWorld.cs` Presentation Integration: Simulation worker thread drains directives every micro-tick via zero-allocation buffer, triggers periodic out-of-band telemetry evaluations every 5 seconds, and updates tactical HUD with live storyteller narration and emotional tone telemetry.
    - Comprehensive Test Suite: 10 dedicated tests in `DirectorAndNarrativeTests.cs` (353/353 tests passing across solution; Godot headless boot exit code 0).
  - Tool Head Mass Loss & Anvil Reforging Metallurgy (`MainWorld.cs`, `StrikerGeometry.cs`, `UniversalKineticStrikerTests.cs`):
    - Added `WithMass(float newMassKg)` to `StrikerGeometry`, dynamically recalculating `SectionalDensity` ($SD = \frac{m}{A}$).
    - Enhanced whetstone honing `[R]`: while edge sharpness is restored to pristine ($S = S_0$), abrasive whetstone grinding erodes $0.05\%$ tool head mass per hone cycle (clamped to a minimum $20\%$ baseline mass).
    - Added Anvil Reforging interaction `[F]`: colonist consumes $1$ refined metal ingot from inventory (`_metalIngotInventory`) to re-smelt and forge the tool head back to $100\%$ pristine mass ($m = m_0$), resetting erosion fatigue while retaining edge geometry.
    - Updated tactical HUD telemetry with live Mass percentage, ingot stock, and abrasive wear feedback:
      `Tool Hotbar: >>> [1] Pickaxe <<< | [2] Chisel | [3] Warhammer | [4] Battleaxe | [R] Hone Edge | [F] Anvil Reforge (12 Ingots)`
      `Active Tool: Heavy Pickaxe | Condition: 100.0% (S=0.850/0.85) | Mass: 1.799kg (99.9% of 1.80kg) | Vel: 14.0m/s | Tip: 2.0mm² | Mom: 25.2 N·s | Energy: 176.3 J`
    - Verified by unit test `StrikerGeometry_WithMass_ErosionAndAnvilReforgeMetallurgy` in `UniversalKineticStrikerTests.cs`.
  - Surface Terrain Mesh Startup Loading & VoxelChunkNode Self-Parenting Fix (`MainWorld.cs`, `VoxelWorldPresentation.cs`, `VoxelChunkNode.cs`):
    - Resolved terrain mesh visibility bug: `_lastRenderedMicroTick` in `VoxelWorldPresentation` initialized to `ulong.MaxValue` instead of 0, eliminating premature skip of initial snapshot on tick 0.
    - Pre-applied initial 10,158 greedy quads (20,316 triangles) directly in `MainWorld._Ready()` via `ApplyChunkMesh` so all 7x7 chunks are bound to the scene tree on frame 0 before the background simulation thread starts publishing.
    - Hardened `VoxelChunkNode`: `MeshInstance3D` and `CollisionShape3D` are initialized as inline fields with self-parenting checks on `UpdateMesh`, completely eliminating uninitialized object references or missing collision nodes.
    - Added lazy `EnsureMaterialLoaded()` in `VoxelWorldPresentation` ensuring `_terrainMaterial` with Z-slice and cutaway uniforms is valid even if meshes are applied before entering the tree.
  - Procedural Ambient Soundtrack Synthesizer & Zero-Starvation Audio Watchdog (`AmbientMusicManager.cs`, `MainWorld.cs`, `MusicSystemContractTests`):
    - Implemented `AmbientMusicManager`: dual-engine music manager providing generative procedural modal ambient music (C418 / Rain World style modal ambient piano and warm pad synths) via `AudioStreamGenerator` with 44.1 kHz mix rate.
    - Context-adaptive modal musical scales: Surface Day (Major Pentatonic C4-G5), Subterranean Cavern (Minor Pentatonic C3-E4), Shelter Refuge (Consonant Triad G3-D5), and Storm Tension (Diminished D3-F4).
    - Dynamic custom track loader scanning `res://Audio/Music/` for `.ogg`, `.mp3`, and `.wav` with auto fallback to procedural synth so music is guaranteed to always play.
    - Zero audio buffer starvation watchdog: continuously pushes frames (including exact zero-amplitude frames during silence) to prevent WASAPI device re-activation cycles, audio glitching, and buffer underrun.
    - Interactive player controls: `[M]` Toggle Mute, `[N]` Next Track/Phrase, `[` Decrease Volume (-2 dB), `]` Increase Volume (+2 dB), with tactical HUD telemetry.
    - Regression test `MusicAndAudioContracts_AreDeterministicAndBounded` in `ContractsAndArchitectureTests.cs` (335/335 passing).
  - Step DF-6: Minecart Swept AABB Rigid Body Kinematics & Collisions (`DfMinecartKinematicsEngine.cs`, `DfMinecartCollisionEvent.cs`, `DfMinecart.cs`):
    - Added unmanaged `DfMinecartCollisionEvent` struct recording transferred impulse, contact point, relative impact velocity, kinetic energy, crush shear stress, derailment, and payload spill flags.
    - Added `Aabb Bounds` property to `DfMinecart` adhering to standard $(0.9\text{m} \times 0.8\text{m} \times 0.9\text{m})$ bounding volume.
    - Implemented `EvaluateEntityCollisions`: computes relative impact speed, reduced mass ($\mu = \frac{m_c \cdot m_e}{m_c + m_e}$), restitution ($e = 0.45$), knockback impulse, and vertical ragdoll toss loft ($v_y += 0.4 \cdot v_{\text{rel}}$). Large targets ($> 250\text{kg}$) trigger cart derailments; high-speed impacts trigger cargo ejection.
    - Implemented `EvaluateVoxelCollisions`: forward bumper swept collision against `VoxelWorld` solid terrain, restitution rebound deceleration, cargo spills, and violent wall-slam derailments.
    - Comprehensive unit tests in `DfMinecartKinematicsTests.cs` (7/7 tests passing; 334 total tests across solution).
  - DF Cavern Stratigraphy & Biome Types (`DfCavernBiomeType.cs`, `DfCavernStratigraphyGenerator.cs`):
    - Added `DfCavernBiomeType` enum (`SporeForest`, `SunkenSea`, `AdamantineAbyss`) and stratum sampling helpers.
    - Cavern 1 ($y = 75-95\text{m}$): Spore Forest with dense fungal jungles and Tower-Caps.
    - Cavern 2 ($y = 45-70\text{m}$): Sunken Sea with subterranean water reservoirs and Nether-Cap groves.
    - Cavern 3 ($y = 16-40\text{m}$): Adamantine Abyss with bottomless fissures and raw Adamantine hollow spires.
  - Subterranean Hydrology 3D U-Tube Siphon, Nether-Cap Freezing & Screw Pump (`DfSubterraneanHydrologyEngine.cs`):
    - 3D U-Tube Hydrostatic Siphon: full fluid cells ($7/7$) in horizontal ducts transmit hydrostatic pressure undiminished across $(x, z)$ and push water upward into open shafts when `PressureHead > targetY`.
    - Nether-Cap Perpetual $10,000\text{ Urist}$ Freezing: cells adjacent to Nether-Cap wood flash-freeze water into solid ice dams (`MaterialId.WaterIce`), creating natural cofferdams and arresting fluid flow.
    - Archimedes Screw Pump: mechanical fluid lifting (`StepArchimedesScrewPump`) transferring fluid volume from low basins to elevated aqueducts.
    - Unit tests in `DfCavernBiomeAndHydrologyTests.cs` (5/5 passing).
  - Step 2: Dwarf Fortress Structural Cave-In Integration (`DfStructuralIntegrityScanner.cs`, `MainWorld.cs`):
    - Connected `DfStructuralIntegrityScanner` to `MainWorld.cs` interactive voxel mining loop.
    - Enforced the "No-Floating-Blocks" invariant across `VoxelWorld`.
    - Simulated falling debris collapses ($E_k = m g h$) settling on terrain floor and reported in `WorldRenderSnapshot.CaveInEvents`.
    - Tactical HUD cave-in alert banners and procedural seismic audio rumble feedback.
    - Comprehensive unit tests in `DfStructuralIntegrityTests.cs` (8/8 passing).
  - Stateful Tool Hotbar Inventory & Abrasion Wear (`MainWorld.cs`):
    - Replaced transient striker allocation with 4 stateful hotbar slots (`_hotbarSlots`): Heavy Pickaxe (Slot 1), Precision Chisel (Slot 2), Heavy Warhammer (Slot 3), Broad Battleaxe (Slot 4).
    - Thread-safe coordination between Godot presentation loop and 60Hz background simulation worker (`_hotbarLock`).
    - Integrated with `VoxelWorld.MineVoxelWithStriker` returning `out StrikerGeometry resultingStriker` calculated by `UniversalKineticStrikerEngine.ApplyNewtonThirdLawDulling`.
    - Striking rocks harder than tool material blunts sharpness proportionally to transferred impulse: $\Delta \text{Sharpness} = k_{\text{dull}} \cdot J \cdot \left(\frac{H_{\text{target}} - H_{\text{striker}}}{H_{\text{target}}}\right)$.
    - Key `[R]` Whetstone Honing: restores active tool sharpness back to 100% pristine edge geometry.
    - Tactical HUD displays live edge condition percentage, pristine vs current sharpness ratio, active striker momentum, kinetic energy, and last strike abrasion delta.
  - Subterranean Hydrology Pascal's Law Horizontal Pressure Duct Equalization (`DfSubterraneanHydrologyEngine.cs`):
    - Added 4-iteration horizontal pressure propagation loop transmitting hydrostatic pressure head undiminished through contiguous full fluid ducts (`WaterDepth == 7`).
    - Verified U-Tube Siphon pushing water upward against gravity into empty channels across vertical z-levels.
  - Comprehensive Unit Tests (`UniversalKineticStrikerTests.cs`):
    - `VoxelWorld_StatefulHotbarMining_AppliesProgressiveNewtonDulling_AndHoneRestoration`: verifies differential hardness wear and whetstone honing restoration.
    - `VoxelWorld_StrikingSofterRock_IncursZeroNewtonDulling`: confirms zero dulling when tool hardness exceeds target rock.
    - Solution test suite: 322/322 passing (100% green; 273 in `Chimera.Tests` + 49 in `Chimera.Staging.DwarfFortress.Tests`). Headless Godot boot exit code 0.
  - Bit-Packed `VoxelCustomData` & Voxel Refactoring (`Chimera.Core.Voxels`):
    - Created unmanaged 1-byte struct `VoxelCustomData` (`LayoutKind.Sequential, Pack = 1`). `sizeof(Voxel)` strictly preserved at 8 bytes.
    - Bit layout: Bits 0..5 (0..63) for micro-fissure plastic strain ($1/63 \approx 1.587\%$ per quantum); Bits 6..7 (0..3) for subterranean mud silt depth (`CleanBedrock`, `LightDust`, `MoistSilt`, `ArableSporeSoil`).
    - Orthogonal mutators: `WithStrainQuantum`, `WithStrainNormalized`, `WithMudSilt`, `WithMudSiltLevel` ensure zero bit collisions.
    - Implemented implicit conversions to/from `byte` for backwards compatibility with fluid depth buffers.
    - Updated `VoxelWorld.MineVoxelWithStriker` to accumulate sub-fracture strain in bits 0..5 while preserving bits 6..7 subterranean mud silt.
    - Updated `DfSubterraneanHydrologyEngine` with `SynchronizeMudSiltToVoxelWorld` and `DepositMudSilt`, mapping drained water silt deposition onto floor voxels without clobbering micro-fissure strain.
    - Verified by `VoxelCustomDataTests.cs` (exhaustive 64x4 bitfield test, DoD layout size check, VoxelWorld strike preservation, and Hydrology sync test). All 301 tests passing.
  - Full 5-Generation Synthesis Implemented & Verified:
    - GEN 1 (Physical Wrestling - `PhysicalGrappleJoint.cs`): Unmanaged distance-spring Verlet damper modeling physical grapples between attacker jaw/grasper and victim sockets. Restoring spring force $F = -k (\|\Delta p\| - d_0) \hat{u}$ and linear damping $c \Delta v \cdot \hat{u}$ with mass-weighted displacement resolution ($\Delta x_D \propto \frac{m_A}{m_A + m_D}$, $\Delta x_A \propto \frac{m_D}{m_A + m_D}$) and slip/break force limits ($F > F_{\text{break}}$).
    - GEN 2 (Anatomical Fracture - `DfTwistingBiteEvaluator.cs` & `DfTissueLayer.cs`): Polar moment of inertia $J = \frac{\pi R^4}{2}$, polar torsional shear $\tau_{\text{polar}} = \frac{T \cdot R}{J}$, and transverse direct bite shear $\tau_{\text{direct}} = \frac{F_{\text{bite}}}{A}$. Concentric tissue layer penetration (Skin $\rightarrow$ Fat $\rightarrow$ Muscle $\rightarrow$ Cartilage/Bone). Complete limb severance (`SeveredLimb = true`) with traumatic stump hemorrhage when combined shear stress exceeds material fracture limits ($\tau \ge S_f$). Added `Cartilage` mechanical tensor.
    - GEN 3 (Dynamic Voxel Severance - `SeveredVoxelGibEntity.cs` & `HumanoidVoxelRigNode.cs`): Unmanaged 3D swept AABB gib physics entity stepping at 60Hz. Bounces off solid voxels with restitution ($e = 0.35$), applies surface friction, drains blood droplets, and settles on terrain. Updated `HumanoidVoxelRigNode.cs` with ear sub-boxes (`_leftEarMesh`, `_rightEarMesh`) and expanded `TrySeverLimb` to unparent ears and hands with stump cap shaders.
    - GEN 4 (Multi-Perspective Presentation): Top-down tactical grapple tethers, torque stress gauges, and chronicle ledger logging alongside first-person camera shock lurch, teeth bite vignettes, and 3D DDA projected blood decals.
    - GEN 5 (Ecological Feedback - `TerritoryGrid.cs`): Added `DepositBloodScent` diffusing volatile blood scent radially from severed tissue, and `EvaluateScentGradient` ($\nabla C$) allowing Rain World carnivores to track blood trails to scavenge severed body parts.
    - Registered Sliders 534–537: `CombatGrappleStiffness` (534), `CombatGrappleDamping` (535), `CombatBiteTorqueMultiplier` (536), `CombatTwistShearFractureMultiplier` (537).
    - Dedicated Unit Tests: Added 7 tests in `PhysicalWrestlingAndFractureTests.cs` (291/291 passing across solution). Headless Godot boot exit code 0.
  - Ballistic Drag Coefficient & Sectional Density (`StrikerGeometry.cs`):
    - Extended `StrikerGeometry` with dimensionless aerodynamic drag coefficient ($C_d$) and sectional density in $kg/m^2$ ($SD = \frac{m}{A}$).
    - Drag deceleration magnitude follows physical aerodynamic ballistics: $a_{\text{drag}} = \frac{1}{2} \rho_{\text{air}} v^2 \frac{C_d}{SD}$.
    - Preset archetypes for heavy catapult boulders ($40\text{ kg}, C_d = 0.47, SD = 550\text{ kg/m}^2$), heavy ballista spears ($12\text{ kg}, C_d = 0.20, SD = 4200\text{ kg/m}^2$), hand bow arrows ($0.045\text{ kg}, C_d = 0.22, SD = 850\text{ kg/m}^2$), and falling cave-in boulders ($85\text{ kg}, C_d = 0.47, SD = 680\text{ kg/m}^2$).
  - Catastrophic Rock Shattering & Secondary Unmanaged Shrapnel Dispersion (`UniversalKineticStrikerEngine.cs` & `ShrapnelFragment.cs`):
    - Created unmanaged `ShrapnelFragment` blittable struct with 3D origin, velocity vector, mass, contact area, sharpness ratio, drag, sectional density, and discrete 60Hz micro-tick step. Zero heap allocations.
    - When a high-kinetic projectile shatters against solid rock ($\tau \ge \text{ShearFracture}$), rock fracture energy ($E_{\text{fracture}} = \tau_{\text{fracture}} \cdot V_{\text{crush}}$) is deducted, and remaining kinetic energy ($E_{\text{remaining}} = E_k - E_{\text{fracture}}$) is partitioned into high-velocity secondary fragments.
    - Fragments eject into the hemispherical reflection cone facing surface normal $\vec{N}$ with razor-sharp jagged edges ($1.2\times$ to $2.2\times$) and small contact areas.
    - Fragment flight distance attenuates striking velocity via aerodynamic drag ($v(d) = v_0 \exp(-0.5 \rho (C_d / SD) d)$) before evaluating layer-by-layer wound penetration (Skin -> Fat -> Muscle -> Bone) in nearby pawn anatomy via `EvaluateShrapnelAnatomicalStrike`.
  - Graduation of Dwarf Fortress Heavy Siege Ballistics (`Chimera.Core.Macro.Siege`):
    - Graduated `DfSiegeEngineType.cs`, `DfSiegeEngineState.cs`, `DfSiegeProjectile.cs`, and `DfSiegeBallisticsEngine.cs` directly into `src/Chimera.Core/Macro/Siege/`.
    - Unified `DfSiegeProjectile.ToStrikerGeometry()` mapping catapult boulders and ballista bolts to continuous `StrikerGeometry`.
    - Integrated physical air drag into 60Hz `DfSiegeBallisticsEngine.Step` and rock shatter shrapnel into `DfSiegeBallisticsEngine.ImpactSolidRock`.
    - Maintained full backward compatibility with `Chimera.Staging.DwarfFortress.Tests` via type aliases.
  - VoxelWorld High-Kinetic Projectile Impact (`VoxelWorld.cs`):
    - Added `ImpactVoxelWithHighKineticProjectile` evaluating excavation shear stress and generating secondary shrapnel fragments upon rock fracture.
  - Continuous Slider Integration (`SliderId.cs` & `DfSliderDefinitions.cs`):
    - Registered `StrikerDragMultiplier` (`SliderId.StrikerDragMultiplier = 531`, $0.2\times$ to $3.0\times$) and `ShrapnelDispersionMultiplier` (`SliderId.ShrapnelDispersionMultiplier = 532`, $0.2\times$ to $3.0\times$). Expanded `ContinuousParameterBank` capacity to 1024.
  - Dedicated Comprehensive Unit Tests in `UniversalKineticStrikerTests.cs`:
    - `StrikerGeometry_SectionalDensityAndDrag_Aerodynamics`
    - `HighKineticImpact_SolidRock_ShattersAndGeneratesUnmanagedShrapnel`
    - `LowKineticStrike_SolidRock_ProducesZeroShrapnel`
    - `ShrapnelDispersion_InflictsAnatomicalWoundsOnNearbyPawn`
    - `ShrapnelFlightDistance_AttenuatesVelocityViaBallisticDrag`
    - `DfSiegeBallisticsEngine_Step_AppliesAtmosphericDragAndTrajectory`
    - `VoxelWorld_ImpactVoxelWithHighKineticProjectile_ExcavatesAndEmitsShrapnel`
    - Solution test suite: 270/270 passing (100% green; 235 in `Chimera.Tests` + 35 in `Chimera.Staging.DwarfFortress.Tests`). Headless Godot boot exit code 0.
  - Acoustic Impedance Contact Duration (`UniversalKineticStrikerEngine.cs` & `StrikerGeometry.cs`):
    - Physical contact duration calculated dynamically as a function of target acoustic speed: $dt = 2.0 \cdot R_{\text{tip}} / \sqrt{E_{\text{target}} / \rho_{\text{target}}}$, clamped strictly to $[0.2\text{ms}..3.0\text{ms}]$.
    - Effective tip radius derived continuously from contact area: $R_{\text{tip}} = \sqrt{A / \pi}$.
    - Stiff minerals/metals yield ultra-short deceleration bursts ($0.2\text{ ms}$), concentrating immense peak shear stress, while softer soils cushion decelerations ($1.0\text{--}3.0\text{ ms}$).
  - Micro-Fissure Plastic Strain Accumulation (`VoxelWorld.cs` & `Voxel.cs`):
    - Sub-fracture strikes ($\tau_{\text{yield}} \le \tau < \tau_{\text{fracture}}$) accumulate plastic micro-fissure damage into `Voxel.CustomData` (byte $0..255$, where $255 = 100\%$ strain at fracture).
    - Subsequent strikes read prior residual strain directly from `Voxel.CustomData`, accumulating progressive fatigue until catastrophic fracture cleanly evacuates the voxel into `Voxel.Air`.
  - Newton's Third Law Striker Degradation (`UniversalKineticStrikerEngine.cs` & `StrikerGeometry.cs`):
    - Striking rock with hardness exceeding tool striker hardness ($H_{\text{target}} > H_{\text{striker}}$) causes plastic blunting of the chisel/pick edge: $\Delta \text{Sharpness} = k_{\text{dull}} \cdot J \cdot \left(\frac{H_{\text{target}} - H_{\text{striker}}}{H_{\text{target}}}\right)$, strictly proportional to transferred impulse $J$.
    - Striking softer rock ($H_{\text{target}} \le H_{\text{striker}}$) incurs zero degradation.
    - Continuous slider `StrikerDullingRateModifier` registered as `SliderId.StrikerDullingRateModifier = 533` in `DfSliderDefinitions.cs` ($0.1\times$ to $5.0\times$ wear rate).
  - 4 Dedicated Unit Tests in `UniversalKineticStrikerTests.cs`:
    - `AcousticImpedance_ContactDuration_ClampsToPhysicalBounds`
    - `VoxelWorld_SubFractureStrike_AccumulatesPlasticStrainInCustomData`
    - `NewtonThirdLaw_DullsStriker_WhenTargetHardnessExceedsStrikerHardness`
    - `NewtonThirdLaw_DullingIsProportionalToTransferredImpulse`
    - Total test suite: 270/270 passing (100% green; 235 in `Chimera.Tests` + 35 in `Chimera.Staging.DwarfFortress.Tests`). Headless Godot boot exit code 0.
  - Dwarf Fortress Structural Cave-In Integration (`DfStructuralIntegrityScanner.cs` in `src/Chimera.Core/Macro/Geology/` & `MainWorld.cs`):
    - Multi-Source BFS Structural Scanner: Evaluates cantilever beam bending stress ($\sigma_{\max} = \frac{3 \rho g L^2}{t} \le \text{BendingFracture}$), critical span $L_{\text{crit}} = \sqrt{\frac{\text{BendingFracture} \cdot t}{3 \rho g}}$, and column-grounding down to bedrock.
    - No-Floating-Blocks Invariant Enforced: Any airborne block, floating cluster, or severed pillar ceiling with zero path to ground or exceeding $L_{\text{crit}}$ automatically collapses.
    - Falling Debris Simulation: Collapsed voxels drop along gravity ($-\hat{Y}$) until impacting solid floor terrain, stacking naturally into rubble piles at $(X, Y_{\text{landing}}, Z)$ with physical kinetic energy $E_k = m g h = \rho V g (Y_{\text{start}} - Y_{\text{landing}})$.
    - Lock-Free Presentation Bridge: Emits unmanaged `DfCaveInEvent` records inside `WorldRenderSnapshot.CaveInEvents` via `DoubleBufferedSnapshot`.
    - Godot Presentation Actualization: `MainWorld.cs` triggers tactical emergency HUD banners (`⚠ STRUCTURAL CAVE-IN COLLAPSE! N BLOCKS FELL`), procedural seismic rumble audio, and chunk remeshing upon cave-in.
    - Zero Heap Allocations: $0\text{ B GC}$ steady-state scan loops powered by `ThreadLocal<StructuralScanBuffers>` and unmanaged structs.
    - 8 Comprehensive Unit Tests in `src/Chimera.Tests/Macro/DfStructuralIntegrityTests.cs` (259/259 solution tests passing).
  - Interactive Godot Kinetic Mining Pipeline (`MainWorld.cs`):
    - Left-click raycast now generates continuous `StrikerGeometry` scaled by the colonist/hero's actual physical work capacities (`ContinuousCapacityCalculations.CalculateWorkSpeed`).
    - Enqueues into 60Hz worker thread `ConcurrentQueue<VoxelEditAction>` with continuous tool geometry ($1.8\text{ kg}$, $14.0\text{ m/s}$, $2\text{ mm}^2$, $0.85$ sharpness).
    - Worker loop executes `_voxelWorld.MineVoxelWithStriker`, accumulating plastic micro-strain for tough rocks, shattering blocks when $\tau \ge \text{ShearFracture}$, cascading into DF structural cave-in scans, and publishing live tactical shear HUD telemetry.
  - Universal Kinetic Striker Engine (`UniversalKineticStrikerEngine.cs` in `src/Chimera.Core/Macro/Materials/`):
    - Continuous `StrikerGeometry` struct replacing discrete weapon/tool enums with mass ($kg$), velocity ($m/s$), contact area ($mm^2$), and sharpness ratio.
    - Unified physical shear stress continuum: $\tau = \frac{\text{momentum} \times \text{sharpness}}{\text{area} \times dt}$ governing both voxel excavation and anatomical flesh/bone striking.
    - `VoxelWorld.MineVoxelWithStriker`: Continuous voxel excavation checking rock shear yield and fracture thresholds. Picks shatter rock matrices; gentle blunt strikes deflect.
    - Zero-allocation batch evaluator (`EvaluateVoxelExcavationBatch`) operating over unmanaged `Span<T>` and `ReadOnlySpan<T>` buffers.
    - Continuous `SliderId` integration in block 526–530 (`StrikerMassMultiplier`, `StrikerVelocityMultiplier`, `StrikerSharpnessMultiplier`, `ExcavationShearThresholdModifier`, `AnatomicalShearToughnessModifier`).
    - 7 comprehensive unit tests in `src/Chimera.Tests/Macro/UniversalKineticStrikerTests.cs` (259/259 solution tests passing).
  - Procedural Contact Combat & Dynamic Dismemberment Architecture Live in Godot (244 Tests Passing):
    - Procedural Contact Combat IK Engine (`ProceduralContactIkSolver.cs`): Law of Cosines two-bone IK, FABRIK chains, and mandibular bite targeting.
    - Anatomical socket queries on `HumanoidVoxelRigNode` (`Head`, `Jaw`, `LeftEar`, `Throat`, `Heart`, etc.).
    - Dynamic limb dismemberment unparenting, stump capping, and swept AABB rigid body flying voxel limbs (`SeveredVoxelLimbNode.cs`).
    - Concentric severed tissue cross-section shader in GLSL (`severed_tissue_cap.gdshader`).
- **Recent Deliverables:**
  - Option A Delivered: Created `chimera-bridge-sentinel` skill (`.agents/skills/chimera-bridge-sentinel/SKILL.md`) enforcing zero Godot leaks, dictionary naming alignment, and the FLOW Uncompromising Depth Gate. Generated `wiki/presentation/presentation_coverage_matrix.md` mapping all Core simulation domains to their presentation projection status.
  - Option B Delivered: Upgraded `src/Chimera.Presentation.Godot/Shaders/voxel_terrain.gdshader` with GPU-accelerated Z-level slicing (`u_slice_y`), horizontal top-face cap darkening (`u_slice_cap_darkness = 0.28`), and 4x4 Bayer-dithered ray roof cutaway with strictly protected floor and back walls. Wired into `VoxelWorldPresentation.cs` and `MainWorld.cs` with `Q/E` and `Ctrl + Wheel` bindings.
  - Option C Delivered: Implemented the pawn possession state machine with Ride-Along AI (rides along with pawn's active AI path until player touches movement or mouse clicks) and Middle-Mouse `IsometricFocusLock` locked to $58^\circ$ pitch (toggleable via `L` key), preventing cave ceiling clipping.
  - Authoritative Movement Bridge (`WorldRenderSnapshot.cs`, `MainWorld.cs`, `CameraController.cs`): Presentation captures `KinematicInput` (WASD, Space jump, Shift sprint) and streams it to the 60Hz worker thread. `AabbVoxelCollider.Step` steps the authoritative hero on the background simulation thread with swept anti-tunneling and 1-block auto-step-up, publishing `HeroKinematicState` in `WorldRenderSnapshot` via `DoubleBufferedSnapshot`.
  - Minecraft Java / Better MC Constants Harmonized: Width $0.58\text{ m}$, Height $1.55\text{ m}$, Eye level $1.38\text{ m}$, Walk speed $4.6\text{ m/s}$, Sprint speed $6.2\text{ m/s}$, Jump velocity $8.65\text{ m/s}$, Gravity $28.0\text{ m/s}^2$. Discrete jump apex reaches $\sim 1.265\text{ m}$ (continuous analytical $1.336\text{ m}$), cleanly clearing 1-block obstacles.
  - Purged Fake Viewmodel: Removed hardcoded placeholder pickaxe mesh from camera per zero-fake-viewmodel invariant.
  - Dedicated Integration Tests: Added 4 unit tests in `AabbVoxelWorldIntegrationTests.cs` verifying sprint displacement scaling, snapshot state fidelity, Minecraft Java jump clearance, and Ride-Along AI disengagement.
  - 240/240 solution tests passing with 0 errors (205 in `Chimera.Tests` + 35 in `Chimera.Staging.DwarfFortress.Tests`). Headless Godot boot exit code 0.
  - `ZeroAllocPathfinderSteering.cs` integrated into `Chimera.Core/Navigation/`: Pre-allocated 3D waypoint steering buffer advancing at 60Hz with zero steady-state heap allocations.
  - `EcologyRealizer.cs` wired with `VoxelPathfinder` and `ZeroAllocPathfinderSteering`: Enables hunting, fleeing, and shelter evacuation behaviors to steer through multi-point 3D paths around obstacles and up 1-block steps.
  - `MainWorld.cs` wired with live 3D pathfinding in the 60Hz worker thread loop, dynamic emissive bunker door shaders, procedural seismic tremor & downpour audio rumble synthesis (`AudioStreamGenerator`), and top-center tactical emergency alert banners (`RainHazardPhase` color/text transitions).
  - Mainline Hero Kinematics & Concurrency Hardening: Wired `AabbVoxelCollider.cs` and `VoxelWorld.cs` into `CameraController.cs` and `MainWorld.cs` with 60Hz swept AABB obstacle collision, discrete 1-block auto-step-up, discrete gravity ($28\text{ m/s}^2$), jumping ($6.5\text{ m/s}$), idle gravity stepping during Commander Orbit mode, first-person avatar mesh occlusion fix, live tactical HUD telemetry, thread-safe `ConcurrentQueue<VoxelEditAction>` background mutation pipeline (mitigating CRIT-01), zero-allocation worker array recycling (mitigating HIGH-01), render-thread HashSet caching (mitigating LOW-03), and single-tick diagonal step-up clamp (mitigating MED-02).
  - Dedicated Kinematics & Presentation Tests: Integrated `AabbVoxelWorldIntegrationTests.cs` (5 tests verifying falling/grounding, swept obstacle collision, 1-block auto-step-up, discrete jump arcs on sparse `VoxelWorld`, and creature snapshot presentation projection).
  - Core Micro Ingestion (PRINCIPLE SKINNER Pipeline): Graduated RimWorld high-fantasy alchemy (`FantasyAlchemicalRegistry`), runic prosthetics & grafts (`RunicAugmentationRegistry`), 3D humanoid locomotion (`UnifiedHumanoidLocomotionEngine`), 3D need-driven job driver (`PawnJobDriver3D`), humanoid sensory perception (`PawnSensoryPerception`), and religion dogma (`PawnFaithProfile`) directly into `src/Chimera.Core/Micro/`.
  - Core Macro Ingestion: Graduated complete Dwarf Fortress deep simulation into `src/Chimera.Core/Macro/`: materials & stress tensors (`DfMaterialTensor`), hydrology (`DfSubterraneanHydrologyEngine`), thermodynamics (`DfThermodynamicsEngine`), stratigraphy & caverns (`DfCavernStratigraphyGenerator`), structural integrity & cave-ins (`DfStructuralIntegrityScanner`), tissue anatomy (`DfBodyPartAnatomy`), mechanical power grids (`DfMechanicalPowerGrid`), rigid body minecart kinematics (`DfMinecartKinematicsEngine`), cavern spore flora (`DfSubterraneanEcosystemEngine`), syndromes & venoms (`DfSyndromeEngine`), and strange moods / artifact crafting (`DfArtifactWorkshopEngine`).
  - Phase 9 Narrative Director Foundation (`src/Chimera.Core/Director/`): Ingested deterministic directive records (`INarrativeDirective.cs`), world state telemetry digests (`SimTelemetrySnapshot.cs`), and lock-free thread-safe command sink (`NarrativeEventSink.cs`) with 3 comprehensive unit tests in `src/Chimera.Tests/Narrative/NarrativeDirectorTests.cs`.
  - Remediations Verified: Fixed quadratic compounding decay bug in `UnmanagedCreatureMemory.cs` (`LastDecayTicks`), synchronized minecart friction retarders (`FrictionStopHighest`), calibrated flora maturation growth rate (0.05/s), fixed syndrome symptom enum, and eliminated mojibake encoding corruption in `wiki/index.html`.
  - 236/236 solution tests passing with 0 errors (201 in `Chimera.Tests` + 35 in `Chimera.Staging.DwarfFortress.Tests`). Headless Godot boot exit code 0.
- **Immediate Next Actions:**
  1. Subterranean Cavern Worldgen Hookup (Priority 1): Connect `DfCavernStratigraphyGenerator` in `MainWorld.cs` to generate chunks down to Y = -4, exposing Caverns 1 (Spore Forest) and 2 (Sunken Sea) beneath the surface so players can explore deep underground biomes.
  2. Tactile Solid Block Placement (Priority 2): Wire right-click with `VoxelRaycast.PlacementVoxel` and active hotbar slot to allow placing mined stone/dirt/wood blocks to construct forts and seal breaches.
  3. Translucent Fluid Voxel Shaders (Priority 3): Create Godot translucent fluid mesher/shaders for subterranean lakes, aquifers, and magma pools.
  4. Phase 9 Voice Pipeline & Ollama Runner (Post-Cavern Exploration): Implement standalone streaming client in `src/Chimera.Narrative/` connecting to local Ollama once 3D cavern exploration and base building are playable.


### Stream 2: Staging — Dwarf Fortress Deep-Sim Engine (Candidate Package Ready)
- **Focus:** `src/Staging/DwarfFortress/`, `wiki/dwarf_fortress/`
- **Current Milestone:** Complete reverse-engineering & mapping of Dwarf Fortress physical, geological, metallurgical, hydrological, thermal, and chronicle systems into pure unmanaged C# (.NET 8.0) and comprehensive living sub-wiki.
- **Deliverables Completed:**
  - **Living Sub-Wiki (`wiki/dwarf_fortress/`):**
    - `README.md`: Master interconnectivity graph linking all DF physical, anatomical, engineering, and historical domains.
    - `material_tensors_and_combat.md`: The 6 mechanical stress tensors, elastic moduli ($E, G, K, \nu$), edged shear cut depth vs blunt kinetic shockwave.
    - `subterranean_hydrology_and_fluids.md`: Light/heavy aquifers, hydrostatic pressure heads (U-tube siphons), fluid depths 0-7, dynamic mud silt farming.
    - `thermodynamics_and_phase_changes.md`: Degrees Urist scale, geothermal depth gradient, 3D Fourier conduction, phase changes, flash ignition.
    - `stratigraphy_caverns_and_mineralogy.md`: 4 rock strata, 3 cavern biomes, Magma Sea, SMR bedrock, and raw adamantine hollow spires.
    - `civilization_history_and_worldgen.md`: Civilization entities, historical figures, wars, artifact creation, lock-free chronicle.
    - `slider_mapping_and_core_integration.md`: Complete continuous slider transfer function formulas (`SliderId : ushort`).
    - `tissue_layers_and_wound_penetration.md`: Concentric tissue layers (Skin, Fat, Muscle, Bone), layer-by-layer kinetic energy absorption, complete limb severing physics, and vascular hemodynamics blood loss.
    - `mechanisms_and_mechanical_power.md`: Rotational power grids (Waterwheels, Windmills), power transmission via horizontal/vertical axles, clutch gear assemblies, and screw pump fluid lifting.
    - `minecart_physics_and_rail_dynamics.md`: Rigid body momentum on tracks, gravity down-slopes, friction retarders, powered track rollers, and centrifugal derailment ballistic collisions.
    - `subterranean_flora_and_spore_ecosystem.md`: Domestic crops (Plump Helmets, Pig Tails), giant spore trees (Tower Caps, Goblin Caps), Nether-Cap perpetual freezing physics (fixed 10000 Urist), and cavern spore inoculation.
    - `syndromes_venom_and_pathogens.md`: Transmission vectors (contact, inhaled, injected), symptom bitmasks (paralysis, necrosis, fever), 4-phase progression envelopes, and continuous metabolic clearance.
    - `strange_moods_and_artifact_crafting.md`: Fey, Secretive, Possessed, Fell, and Macabre moods, workshop claiming, demand checking, masterwork artifact generation ($120\times$ value), and psychological insanity breakdowns.
    - `siege_engines_and_ballistics.md`: Catapult parabolic boulder arcs, high-velocity flat ballista spear flight, multi-target piercing penetration mechanics, and torsion spring tension sliders.
    - `evil_weather_and_atmospheric_precipitation.md`: Degrees Urist temperature phase coupling (rain to snow/ice), dynamic mud silt farming deposition, and evil biome hazardous weather (blood rain, thrilling sludge, foul fog).
    - `drainage_basins_and_fluvial_erosion.md`: Worldgen fluvial hydrology, D8 steepest descent drainage routing, cumulative catchment basin accumulation, and stream power bedrock canyon incision.
    - `traps_and_bridge_engineering.md`: Retracting and raising drawbridges, pressure plate triggers (weight & fluid), and the canonical Dwarven Atom Smasher infinite compressive crush physics.
    - `procedural_beasts_and_titans.md`: Combinatorial generation from physical material tensors, unmanaged morphology, mass/volume scaling, and syndrome attacks.
    - `metallurgy_and_alloy_reactions.md`: Arrhenius thermal reaction kinetics, stoichiometric alloy recipes (Bronze, Bismuth Bronze, Brass, Electrum, Steel), flux stone catalysis, and crucible thermal gating in Degrees Urist.
    - `fermentation_and_brewing_chemistry.md`: Subterranean fungal fermentation (Plump Helmet wine, Cave Wheat beer, Pig Tail ale, Sweet Pod rum), continuous enzyme kinetics, seed preservation invariants, dwarven alcohol dependency, and BAC clearance curves.
    - `entity_ethics_and_caravan_trade.md`: Continuous cultural ethics vectors [-1.0..+1.0] (nature sanctity, slavery, anthropophagy, mercantile honesty), seasonal merchant caravans, trade agreements, logging friction, and war escalation triggers.
  - **Research & Data Dictionaries:**
    - `src/Staging/DwarfFortress/Research/DF_PHYSICS_AND_MECHANICS_SPECIFICATION.md`: Exhaustive physics & tensor specifications.
    - `src/Staging/DwarfFortress/Research/DF_RAW_MATERIAL_DICTIONARY.md`: Exact numerical raw constants for 40+ metals, rocks, ores, and gems.
  - **Candidate Unmanaged Modules:**
    - `src/Staging/DwarfFortress/Materials/DfMaterialTensor.cs`: 6-tensor mechanical deformation struct with derived elastic moduli.
    - `src/Staging/DwarfFortress/Materials/DfMaterialCalculations.cs`: Zero-allocation edged strike cut penetration and blunt trauma kinetic shockwave evaluators.
    - `src/Staging/DwarfFortress/Materials/DfMaterialManifest.cs`: Static $O(1)$ table of canonical DF materials with true raw properties.
    - `src/Staging/DwarfFortress/Hydrology/DfHydrologyCell.cs` & `DfSubterraneanHydrologyEngine.cs`: 60Hz 3D cellular engine modeling light/heavy aquifers, hydrostatic pressure heads, mud silt deposition, and hydrothermal obsidianization with steam pressure expansion.
    - `src/Staging/DwarfFortress/Hydrology/DfFluvialBasinEngine.cs`: Deterministic D8 drainage basin flow accumulator and stream power bedrock incision canyon carver.
    - `src/Staging/DwarfFortress/Thermodynamics/DfThermalCell.cs` & `DfThermodynamicsEngine.cs`: Urist heat diffusion grid with Fourier conduction, continuous geothermal depth gradient, ignition flashpoints, and phase transitions.
    - `src/Staging/DwarfFortress/Geology/DfCavernStratigraphyGenerator.cs`: 3D procedural generator with surface soil, 4 rock tiers, 3 open cavern layers, subterranean magma sea, SMR bedrock, and raw adamantine hollow spires.
    - `src/Staging/DwarfFortress/Geology/DfStructuralIntegrityScanner.cs`: Cantilever beam bending stress and structural cave-in collapse scanner.
    - `src/Staging/DwarfFortress/Anatomy/DfTissueLayer.cs`, `DfBodyPartAnatomy.cs` & `DfAnatomicalDamageEvaluator.cs`: Multi-layer tissue wound penetration (Skin -> Fat -> Muscle -> Bone), arterial hemorrhage, and complete limb severing.
    - `src/Staging/DwarfFortress/Mechanisms/DfMachineComponent.cs` & `DfMechanicalPowerGrid.cs`: Mechanical power grid solver (Waterwheels, Windmills, Axles, Gear clutches, Screw pumps).
    - `src/Staging/DwarfFortress/Minecarts/DfTrackType.cs`, `DfMinecart.cs` & `DfMinecartKinematicsEngine.cs`: 60Hz rigid body minecart kinematics, slope gravity acceleration, friction stops, powered rollers, centrifugal derailments, and ballistic kinetic collisions.
    - `src/Staging/DwarfFortress/Ecology/DfSubterraneanFloraType.cs`, `DfSubterraneanFloraCell.cs` & `DfSubterraneanEcosystemEngine.cs`: Fungal crops on mud silt, giant spore trees, cavern spore inoculation, and Nether-Cap perpetual 10,000 Urist thermal chilling.
    - `src/Staging/DwarfFortress/Syndromes/DfSyndromeType.cs`, `DfSyndromeDefinition.cs`, `DfActiveSyndrome.cs` & `DfSyndromeEngine.cs`: 60Hz syndrome infection progression, symptom bitmasks, and metabolic clearance.
    - `src/Staging/DwarfFortress/Crafting/DfStrangeMoodType.cs`, `DfStrangeMoodState.cs`, `DfArtifactRecord.cs` & `DfArtifactWorkshopEngine.cs`: Artisan strange mood progression, material demands, masterwork artifact creation, and insanity failure states.
    - `src/Staging/DwarfFortress/Siege/DfSiegeEngineType.cs`, `DfSiegeEngineState.cs`, `DfSiegeProjectile.cs` & `DfSiegeBallisticsEngine.cs`: Catapult parabolic lob & ballista flat piercing trajectories with multi-target kinetic drag.
    - `src/Staging/DwarfFortress/Atmosphere/DfWeatherType.cs`, `DfAtmosphericCell.cs` & `DfAtmosphericWeatherEngine.cs`: 60Hz precipitation engine, Urist phase coupling (rain to snow/ice), dynamic mud silt farming, and evil weather sludge/blood biohazards.
    - `src/Staging/DwarfFortress/Engineering/DfBridgeType.cs`, `DfPressurePlate.cs`, `DfBridgeComponent.cs` & `DfBridgeEngine.cs`: Mechanical bridge state machine, pressure plate triggers, and Dwarven Atom Smasher infinite compressive crush physics.
    - `src/Staging/DwarfFortress/Beasts/DfBeastDescriptor.cs` & `DfBeastGenerator.cs`: Procedural Forgotten Beasts and Titans with unmanaged material tensors, morphology, kinetic striking, and syndrome attacks.
    - `src/Staging/DwarfFortress/Metallurgy/DfSmeltingCrucible.cs` & `DfMetallurgyEngine.cs`: Arrhenius continuous smelting kinetics, flux catalysis, and canonical alloy recipes (Bronze, Steel, Electrum, Billon).
    - `src/Staging/DwarfFortress/Brewing/DfFermentationVat.cs` & `DfBrewingEngine.cs`: Subterranean fungal fermentation, 1:1 seed preservation invariant, dwarven alcohol withdrawal modifiers, and continuous BAC clearance.
    - `src/Staging/DwarfFortress/Diplomacy/DfEntityEthicProfile.cs`, `DfTradeAgreement.cs` & `DfTradeAndDiplomacyEngine.cs`: Continuous ethics vectors [-1.0..+1.0], merchant caravan wagon trade, Elven wood trade taboo, and logging friction escalation.
    - `src/Staging/DwarfFortress/History/DfHistoricalLedger.cs` & `DfHistoricalChronicleTypes.cs`: Lock-free unmanaged chronicle ledger with zero-alloc event filtering and `DfFixedString64`.
    - `src/Staging/DwarfFortress/Sliders/DfSliderDefinitions.cs` & `DfUniversalSliderAdapter.cs`: Continuous slider engine adapter dynamically binding sliders to physics at runtime (`SliderId : ushort` 500-540).
    - **Emergent Multi-System Chain Reaction Test Suite:**
      - Chain 1 (Hydrothermal Explosion & Steam Blast): Water meets magma at floor level, transforms to solid Obsidian, and emits expanding steam pressure wavefront into adjacent air voxels.
      - Chain 2 (Closed-Loop Dwarven Agriculture): Receding water deposits mud silt -> Plump Helmet spores grow to maturity -> harvested into fermentation vat -> produces 10 units Dwarven Wine and preserves 100% seeds -> replanted back into mud cell.
      - Chain 3 (Ballistic Minecart Collision): 500kg iron minecart at 14 m/s collides with standing humanoid leg -> transfers blunt kinetic impulse through tissue layers -> shatters skeletal bone.
      - Chain 4 (Procedural Beast Venom Strike): Generated beast pierces limb tissue layers -> inoculates neurotoxic venom -> incubation ramps to peak severity -> induces acute paralysis.
      - Chain 5 (Nether-Cap Thermal Shielding): Mature Nether-Cap wood cell strictly clamps temperature to 10,000 Urist against adjacent 12,000 Urist magma conduction, insulating storage rooms from ignition.
    - **Subterranean Necromancy & Micro-Anatomical Reanimation (`DfNecromancyEngine.cs`, `DfReanimatedThrall.cs`):**
      - Reverse-engineered DF micro-anatomical reanimation: severed biological parts (hands, heads, torsos) containing bone matrix reanimate into autonomous crawling/biting thralls.
      - Undead immunity matrix: total immunity to pain, exhaustion, suffocating gas, and vascular bleeding.
      - Destruction requirement: obliterated strictly by blunt pulverization exceeding bone compressive/shear fracture thresholds.
      - Registered continuous sliders 541-545 (`NecromanticAuraRadius`, `ReanimationSpeedMultiplier`, `UndeadStructuralDurability`, `SeveredPartBiteTorqueModifier`, `EvilBiomeReanimationChance`).
  - **Local Verification:** `src/Staging/DwarfFortress/Chimera.Staging.DwarfFortress.Tests.csproj` (**53/53 unit tests passing**).
- **Status:** **GRADUATED INTO CHIMERA.CORE (100% VERIFIED)**. Audited, validated, and promoted by PRINCIPLE SKINNER (chimera-core-integrator). Ingested Atmosphere (`src/Chimera.Core/Macro/Atmosphere/`), Fluvial Hydrology (`src/Chimera.Core/Macro/Hydrology/DfFluvialBasinEngine.cs`), Engineering Atom Smasher Bridges (`src/Chimera.Core/Macro/Engineering/`), Procedural Forgotten Beasts & Titans (`src/Chimera.Core/Macro/Beasts/`), Alloy Metallurgy (`src/Chimera.Core/Macro/Metallurgy/`), Subterranean Brewing & Fermentation (`src/Chimera.Core/Macro/Brewing/`), Cultural Trade & Ethics Diplomacy (`src/Chimera.Core/Macro/Diplomacy/`), and continuous sliders 500-540 into `src/Chimera.Core/Macro/`. Full test verification passing with 315/315 green tests.

### Stream 3: Staging — RimWorld Micro-Psychology & Social Web (Audited, Verified in Core & Godot Presentation Live)
- **Focus:** `src/Chimera.Core/Micro/`, `src/Chimera.Presentation.Godot/`, `wiki/rimworld/`
- **Current Milestone:** Deep RimWorld Micro-Psychology, Creature Anatomy, 3D Blockbench Voxel Rig, Fantasy Alchemy/Grafts, 11-Article Sub-Wiki & Live Godot Presentation Complete. Operational charter aligned with **Option B (Architect-Draftsman & Exhaustive Researcher)**.
- **Recent Deliverables:**
  - `wiki/rimworld/`: Dedicated 11-article living sub-wiki mapping all interconnected RimWorld systems at a glance:
    - `README.md`: Master systemic linkage graph and C4 overview.
    - `creature_anatomy_and_hediffs.md`: Deep-dive analysis of pawn construction: 2D composite sprite stacks vs 3D Voxel Rigs, BodyDef trees, Hediffs, and continuous capacities.
    - `continuous_mood_and_need_curves.md`: Kleiber's Law metabolic scaling, recreation tolerance boredom ($15\%$ floor), non-linear cabin fever, and chemical withdrawal kinetics.
    - `thought_workers_and_personality_matrices.md`: Situational vs memory thoughts, exponential decay, Big Five continuous dimensions, and trait moral reaction filters.
    - `mental_break_state_machine_and_directives.md`: MTBDays Poisson hazard accumulator, trait-directed break selection (Pyromaniac, Gourmand, Wimp, Berserk), and catharsis recovery.
    - `social_affinity_and_interaction_webs.md`: Unmanaged pairwise social affinity matrices, romance success probability curves, and social fight risk escalation.
    - `storyteller_tension_and_adaptation.md`: Pacing curves for Cassandra, Phoebe, and Randy; wealth/population raid point equations; and psychological sympathy dampening.
    - `slider_mapping_and_chimera_core.md`: Universal slider mapping table linking RimWorld stats to Chimera Core `SliderId` identifiers.
    - `fantasy_adaptations_and_runic_alchemy.md`: Systematic high-fantasy adaptation of sci-fi bionics to living wood, dwarven clockwork, and arcane golem grafts; and industrial drugs to dwarven ales, dreamweeds, moon-dust, and berserker draughts.
    - `unified_3d_locomotion_and_jobs.md`: Shared 3D locomotion, swept voxel auto-step-up, procedural limb swing, and need-driven 3D pathfinding job driver connecting RimWorld and Rain World creature pipelines.
    - `sensory_perception_and_ideoligion.md`: 3D visual cones, DDA line-of-sight occlusion, ambient lux darkness falloff, Dragon-Eye infravision, and high-fantasy faith dogmas & sacred rituals.
  - `HumanoidVoxelRigNode.cs`: 3D Compound Voxel Rig node in Godot presentation composed of 6 articulated cuboid boxes (Head, Torso, LeftArm, RightArm, LeftLeg, RightLeg) with shoulder/hip pivots, procedural limb swings, and mood/mental break warning emotes.
  - `MainWorld.cs` Live Colonist Integration: Wired active colonist hero pawn into the 60Hz worker thread alongside Rain World creatures, evaluating `PawnNeedTracker`, `AdvancedMentalBreakSystem`, and `PawnJobDriver3D` across interactive stations (dining table, straw bed, shrine) with live tactical HUD telemetry.
  - `Anatomy/RunicProstheticsAndGrafts.cs`: High-fantasy runic augmentations (Ironwood peg legs, dwarven clockwork limbs, mythril runic spine, dragon-eye jewels, troll blood grafts) with efficiency overrides.
  - `Fantasy/FantasyAlchemicalRegistry.cs`: Authentic medieval-fantasy alchemical substances (Dwarven Malt Ale, Dreamweed Leaf, Refined Moon-Dust, Cinder Tincture, Berserker Draught) with pain numbness, wakefulness, and fury scaling.
  - `Kinematics/UnifiedHumanoidLocomotionEngine.cs`: Unified 60Hz 3D locomotion engine connecting bodily capacities (Moving, Spine) to `ZeroAllocPathfinderSteering`, swept 1-block voxel auto-step-up, and procedural limb swing for Godot presentation.
  - `AI/PawnJobDriver3D.cs`: 3D voxel job driver translating psychological needs (hunger, exhaustion, joy) and mental break directives directly into 3D navigation and goal block interaction.
  - Core Ingestion: All foundational anatomy (`PawnBodyPartDef.cs`, `PawnHealthSet.cs`, `PawnVoxelRigDescriptor.cs`, `ContinuousCapacityCalculations.cs`), needs, thoughts, mental break FSM, social web, and storyteller engine promoted into `src/Chimera.Core/Micro/`.
  - `src/Chimera.Tests/Micro/RimWorldPsychologyTests.cs` (17 tests), `src/Chimera.Tests/Micro/RimWorldFantasyAndLocomotionTests.cs` (12 tests), & `src/Chimera.Tests/Micro/RimWorldDeepPsychologyAndSocialTests.cs` (14 tests): **43/43 RimWorld tests passing**.
  - **Option B Autonomous Sprint Deliverables (RM-1 to RM-6 Completed):**
    - `src/Staging/RimWorldPsychology/Social/AdventureSocialDialogueEngine.cs`: Blittable dialogue tree evaluation mapping pairwise opinions, charisma, and ideological tenets into deterministic response tones and directive tokens.
    - `src/Staging/RimWorldPsychology/Psychology/TraumaAndCatharsisSystem.cs`: Non-linear chronic trauma decay with asymptotic floor $S_\infty$ and post-break catharsis mood recovery (+40 to +60) decaying smoothly over 3 in-game days with 90% secondary break immunity.
    - `src/Staging/RimWorldPsychology/Anatomy/FantasyProstheticCraftingRecipes.cs`: Workstation recipes (Artisan Workbench, Dwarven Forge, Runic Altar, Flesh-Weaver Crucible) and surgical installation risk evaluator scaling with surgeon Manipulation, Sight, Medical skill, and room sanitation.
    - `src/Staging/RimWorldPsychology/Fantasy/AlchemicalPharmacokineticsEngine.cs`: Continuous two-compartment pharmacokinetics ($C_b$ and $C_t$) for fantasy draughts, receptor tolerance build-up, asymptotic pain reduction, and acute withdrawal tremors.
    - `src/Staging/RimWorldPsychology/Storyteller/IdeoligionStorytellerCoupler.cs`: Colony faith census calculation, normalized Shannon heretical entropy, martyrdom conviction, and storyteller incident weight modulation.
    - `src/Staging/RimWorldPsychology/Social/SocialBrawlCombatResolver.cs`: Connects insult escalation into unarmed punches/kicks directly into `DfBodyPartAnatomy` multi-layer tissue layers via `UniversalKineticStrikerEngine`.
    - Living Sub-Wiki Synchronized: Updated `wiki/rimworld/` with 5 expanded articles (`README.md`, `social_affinity_and_interaction_webs.md`, `mental_break_state_machine_and_directives.md`, `fantasy_adaptations_and_runic_alchemy.md`, `storyteller_tension_and_adaptation.md`) and updated `wiki/architecture/application_block_diagram.md`.
  - **Charter Alignment:** Shifted from presentation maintenance to Option B (Architect-Draftsman & Exhaustive Researcher). Godot presentation handed off to Stream 1 (Mainline). Stream 3 will execute deep autonomous research and turnkey unmanaged C# drafting, culminating in the Archival Clearance Gate when extraction is exhaustive.
- **Status:** **VERIFIED & OPERATIONAL (OPTION B ALIGNED)**. Solution test suite: **322/322 passing (100% green)** (273 in `Chimera.Tests` + 49 in `Chimera.Staging.DwarfFortress.Tests`). Headless Godot boot exit code 0. Clean working tree. Ready for continuation or fresh session bootstrap.

### Stream 4: Staging — Rain World Autonomous Ecosystem (Audited & Verified in Core)
- **Focus:** `src/Staging/RainWorldEcology/`, `src/Chimera.Core/Ecology/`, `wiki/rain_world/`
- **Current Milestone:** Deep Rain World Autonomous Ecosystem Extended: Dropbug Ceiling Ambush, Centipede Bi-Directional Electrocution, Vulture Aerodynamics & Harpoon Winches, Scavenger Tribal Karma Ballistics, and Subterranean Fluid Coupling (284/284 Solution Tests Passing).
- **Candidate Submission Package:** Compiled in [`src/Staging/RainWorldEcology/CANDIDATE_SUBMISSION_PACKAGE.md`](src/Staging/RainWorldEcology/CANDIDATE_SUBMISSION_PACKAGE.md).
- **Recent Deliverables & Remediations:**
  - `wiki/rain_world/`: Complete 8-article living sub-wiki mapping all interconnected RW systems:
    - `README.md`: Master interconnectivity flowchart and sub-wiki index.
    - `creature_anatomy_and_physics.md`: Deep-dive teardown of `BodyChunk` physics, spring joints, Verlet integration, procedural IK, `TriangleMesh` skinning, 3D wall-climbing, camouflage, and jet leaps.
    - `dynamic_ai_and_relationship_matrices.md`: Static species relationships, allometric threat evaluation, persistent unmanaged memory, and community reputation.
    - `trophic_food_webs_and_spawning.md`: 5-tier trophic energy cascades, Lindeman efficiency ($\eta = 0.10$), Kleiber metabolic scaling, and categorical lineage evolution.
    - `3d_voxel_adaptation_and_presentation.md`: Technical blueprint for compound 3D voxel representations (Minecraft/Blockbench style), 3D DDA foot contact raycasting, and future procedural skinned tube mesh polish.
    - `slider_mapping_and_chimera_core.md`: Universal Slider mappings (`SliderId : ushort`), sigmoid aggression, and spring stiffness transfer curves.
    - `aquatic_and_vertical_kinematics.md`: Hydrodynamic viscous drag, Archimedean buoyancy, sinusoidal wave undulation thrust, overhead ceiling adhesion, and compound voxel rigs (`SegmentedCreatureVoxelRigNode`).
    - `dropbug_and_centipede_kinematics.md`: 3D downward frustum intercept cone, gravitational free-fall, mandibular clamp shear stress, reversible dual-lead locomotion, carapace plate armor deflection, and allometric bio-electric discharge ($V \sim M^{1.2}$).
    - `vultures_and_scavenger_tribes.md`: Gas sac levitation, rhythmic 1.5Hz flapping lift impulses, detachable bone mask fracture mechanics ($\tau = 120\text{ MPa}$), pneumatic harpoon winches, 3-slot tool inventories, muscle spear ballistics, and tribal karma webs ($[-100 .. +100]$).
  - `Behavior/DropbugAmbushEngine.cs`: 60Hz 3D ambush predator engine simulating ceiling adhesion, lead intercept trajectory, gravitational free-fall drop, and mandibular clamp grappling.
  - `Kinematics/CentipedeKinematicsEngine.cs`: Reversible dual-driver Verlet chain with unmanaged carapace armor plates and biomass-scaled bio-electric shock discharge ($V \sim M^{1.2}$).
  - `Kinematics/VultureKinematicsAndHarpoonEngine.cs`: Buoyancy levitation, 1.5Hz flapping aerodynamic lift, detachable mask armor, and twin pneumatic harpoon reel-in winches.
  - `Behavior/ScavengerTribeAndBallisticsEngine.cs`: 3-slot unmanaged tool inventory (spears, pearls, bombs), muscle-driven ballistic spear launches, and dynamic tribal karma social webs.
  - `Kinematics/AquaticCreatureKinematicsEngine.cs`: Extended with Dwarf Fortress subterranean fluid column depth coupling ($0..7$ in `Voxel.CustomData`), scaling continuous buoyancy and viscous drag.
  - `SliderId.cs` & `EcologySliderDefinitions.cs`: Added continuous slider IDs 421–427 (`EcologyDropbugAmbushRadius`, `EcologyCentipedeShockVoltage`, `EcologyCentipedeCarapaceHardness`, `EcologyVultureWingFlapLift`, `EcologyVultureHarpoonWinchSpeed`, `EcologyScavengerKarmaScore`, `EcologySpearThrowVelocity`).
  - `src/Chimera.Tests/RainWorldStagingTests.cs`: 25 comprehensive unit tests covering all 6 pillars + 3D kinematics + wall/ceiling climbing + sensory occlusion + tongue combat + camouflage + jet leaps + aquatic swimming & fluid depth + Dropbug ambush + Centipede electrocution & carapace + Vulture mask deflection + Scavenger spear ballistics (**25/25 passing**).
- **Status:** **VERIFIED & PROMOTED TO CORE**. Solution test suite: **284/284 passing (100% green)** (240 in `Chimera.Tests` + 44 in `Chimera.Staging.DwarfFortress.Tests`). Headless Godot boot exit code 0. Clean working tree. Ready for continuation or archival.

### Stream 5: Archemedies — Research, Architecture & Combinatorial Ideation Hub (Active)
- **Focus:** `wiki/`, `docs/`, `.agents/skills/chimera-ideator/`, `docs/PRD_MASTER.md`
- **Current Milestone:** Enacted universal Rule 13 "Press 1 to Commit" protocol in `AGENTS.md` and `HANDOFF_PROTOCOL.md`; codified `chimera-ideator` combinatorial idea stacking skill in FLOW; formulated procedural 3D DF anatomical combat (Two-Bone Contact IK, Verlet joint wrestling, dynamic voxel rig severance) and the physical tool continuum.
- **Status:** Verified & synchronized. 240/240 tests passing (100% green). Working tree clean. Ready for continuation in a fresh research session.


### Stream 6: Progress Reporting & Gap Analysis Hub
- **Focus:** `docs/GAP_ANALYSIS_LATEST.md`, milestone reconciliation, visual progress telemetry.
- **Current Milestone:** Master 4-Pillar Gap Analysis Audit generated and synchronized.
- **Status:** Active. Initialized `docs/GAP_ANALYSIS_LATEST.md` with PRD 4-pillar coverage, bridge gap audits (VoxelPathfinder linking & pawn mood snapshot bridge), and invariant compliance matrix. Verified 99/99 unit tests passing.

### Stream 7: Skill-Up Hub — Meta-Architecture, Skills, & Capability Orchestrator (Active)
- **Focus:** `AGENTS.md`, `docs/RULES_REFERENCE.md`, `docs/handoffs/3-SKILL-UP-WATCHDOG.md`, `.agents/skills/`, `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, `docs/CHAT_ROSTER.md`
- **Current Milestone:** Completed Rules Diet for `AGENTS.md` (16.94 KB, <= 20 KB budget) with companion `docs/RULES_REFERENCE.md` (37.2 KB); ingested all incidents (#005 through #009) in `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` (9/9 processed, 0 pending); codified Evidence-Before-Claims & 9-role swarm into skills (`chimera-traffic-controller`, `chimera-flow`, `chimera-swarm-protocol`) and programmatic gate (`audit_tactile_and_transcript_skills.ps1`). Verified 462/462 tests passing (100% green).
- **Recent Deliverables:**
  - **Foresight Ledger Ingestion (#005–#009 Processed & Codified):**
    - Cleaned up ledger incident sequence (#001–#009); updated metrics to 9 total / 9 processed / 0 pending.
    - Updated `.agents/skills/chimera-traffic-controller/SKILL.md` to formalize Evidence-Before-Claims ("uncommitted in `git status` != actively editing", live activity requires lock/recent write time/user statement; unasked `git checkout`/restore strictly prohibited).
    - Updated `.agents/skills/chimera-flow/SKILL.md` to enforce 9-role swarm delegation and Evidence-Before-Claims in FLOW-Guard.
    - Updated `.agents/skills/chimera-swarm-protocol/SKILL.md` to define all 9 swarm roles including `chimera-researcher`.
    - Enhanced `scripts/audit_tactile_and_transcript_skills.ps1` to programmatically verify `AGENTS.md` size <= 20 KB, Evidence-Before-Claims, and non-existence of `docs/STUDIO_MASTER_PLAN.md` (all 21 workspace skills verified, 0 errors).
  - **Rules Diet & Truncation Elimination (`AGENTS.md` & `docs/RULES_REFERENCE.md`):**
    - Condensed `AGENTS.md` down to 17,343 bytes (16.94 KB, well below the 20 KB limit and 24 KB auto-loader truncation threshold), keeping critical rules and all invariants fully operational at high density.
    - Preserved complete unabridged reference text, extended rationale, and whitepapers in `docs/RULES_REFERENCE.md` (37,282 bytes, UTF-8 BOM).
    - Convened the Committee: `reference-coordinator` audited cross-references and 9-role roster consistency; `qa-peer-auditor` verified 100% preservation of all 4 unbreakable invariants, relay shift, voxel primacy, spawn headroom, zero hardcoding, DoD, 3-chat topology, evidence-before-claims, and reply structure.
  - **Dedicated `RESEARCHER` Swarm Role & Skill (`chimera-researcher`, `docs/SWARM_ROSTER.md`, `AGENTS.md` §1, `.agents/skills/chimera-researcher/SKILL.md`):**
    - Expanded canonical swarm roster from 8 to 9 roles by adding `chimera-researcher` (`L.E.A.P.` protocol) so parent chats never pollute context with thousands of lines of raw logs or transcripts.
- **Status:** Active & synchronized (Prompt 2/30 in 3 - SKILL UP & WATCHDOG). Ready for Task 4 (regenerate dashboard) and Task 5 (archive historical blocks).

### Stream 8: Reverse Engineering Analyst (REA) & Minecraft Voxel Specialist (Active)
- **Focus:** `docs/REA_EXTRACTION_MANIFEST.md`, `src/Staging/MinecraftVoxel/`
- **Current Milestone:** Minecraft-Style 10-Stage Progressive Block Damage & Cracking Overlay Staged (`VoxelMiningDamageContracts.cs`, `voxel_damage_crack.gdshader`, `MiningOverlayNode3D.cs`, `VoxelMiningDamageTests.cs`, `CANDIDATE_SUBMISSION_PACKAGE.md`).
- **Recent Deliverables:**
  - **Local Drive "Game Mash" Probe (`rea-extractor`):** Exhaustively scanned `C:\Users\para-\Documents\antigravity\`, `C:\Users\para-\Documents\`, `C:\Users\para-\`, and `C:\`/`D:\` for any standalone `"game mash"` project or external `destroy_stage_0..9.png` assets. Confirmed `Project Chimera` is the sole repository in the workspace and synthesized the 10-stage procedural Voronoi fracture shader + optional 10-frame strip atlas sampler in alignment with `PRD_MASTER.md` ("Everything is a continuous mathematical slider").
  - **Dirty-Tree Pre-Flight Concurrency Intercept (`AGENTS.md` §16.1):** Detected `Stream1-Mainline-ArchitectJobs` actively holding `.agents/locks/core.lock` and modifying `MainWorld.cs` (`+130` lines uncommitted for Phase 8.9 Autonomous Colonist Architect Designations). Diverted all deliverables cleanly to `src/Staging/MinecraftVoxel/` to guarantee zero cross-chat file collisions.
  - **Staged Minecraft Voxel Block Cracking Package (`src/Staging/MinecraftVoxel/`):**
    - `VoxelMiningDamageContracts.cs`: Unmanaged `VoxelMiningOverlayState` struct and pure C# `VoxelMiningCrackMath` (`CalculateDamageStage` mapping `progress * 10.0` to `0..9`, `CalculateAcousticSpeedMs` computing $c = \sqrt{E / \rho}$, and `CalculateStrikePitchMultiplier`).
    - `voxel_damage_crack.gdshader`: 16x16 texel-quantized Voronoi fracture shader scaling radial crack propagation across stages `0..9` while respecting `u_slice_y` GPU Z-slicing.
    - `MiningOverlayNode3D.cs`: Godot 4 `Node3D` binding a `1.006m` overlay box to `(targetX, targetY, targetZ)`, synthesizing modal impact audio (`22050 Hz`, zero-starvation silence feed) pitched by $c = \sqrt{E / \rho}$, and emitting `GpuParticles3D` rock chips colored via `VoxelColorPalette.GetBaseColor`.
    - `VoxelMiningDamageTests.cs` & `CANDIDATE_SUBMISSION_PACKAGE.md`: Ready for `PRINCIPLE SKINNER` / `Stream 1: Mainline` graduation.
- **Status:** Active & synchronized (Prompt 3/30). Zero shared file collisions.

---

## 5. Next Immediate Roadmap: Step 2 — Dwarf Fortress Structural Cave-Ins & Voxel Mining
1. **Interactive Structural Cave-In Integration (`Step 2`):**
   - Connect [`DfStructuralIntegrityScanner`](src/Chimera.Core/Macro/Geology/DfStructuralIntegrityScanner.cs) (already verified in Core) to `MainWorld.cs` voxel mining pipeline.
   - When a player or pawn mines a voxel, scan the local region for unsupported overhangs, cantilever beam failures, and floating blocks (no floating blocks invariant).
   - If unsupported rock is detected, trigger an authentic Dwarf Fortress cave-in: unsupported voxels drop as falling kinetic blocks, crush entities beneath, produce dust clouds, and trigger dirty chunk remeshing.
   - Wire cave-in audio shockwaves and alert telemetry into HUD.
   - Add unit tests in `src/Chimera.Tests/DwarfFortressMacroTests.cs` and `VoxelWorldTests.cs`.

---

## 6. Fresh Conversation Bootstrapping Prompts

### Option A: MAINLINE VOXEL SANDBOX & SURVIVAL ENGINE (Fresh Mainline Chat)
*(Paste this into a new chat window to continue development)*
```text
I am continuing development on Project Chimera. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, and the living wiki index wiki/README.md BEFORE processing instructions. FIRST initiate the agent swarm by defining all 9 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 9/9 roles defined". Then verify the build with `dotnet test Chimera.sln` (411 tests passing, 100% green). Adhere strictly to the Unbreakable Invariants: pure C# model-view isolation, 60Hz discrete ticks, zero heap allocations in DoD loops, continuous sliders, the Relay Shift-Handover Invariant, the Voxel Primacy & No-Fake-Mesh Invariant, and the Spawn Headroom & Ground Clearance Invariant.
```

### Option B: ARCHEMEDIES (Dedicated Research, Architecture & Idea Stacking Chat)
*(Paste this into a new chat window to continue as Archemedies)*
```text
I am continuing as ARCHEMEDIES — the dedicated Research Oracle, Architecture Specialist, and Idea Stacking Engine for Project Chimera. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, and the living wiki index wiki/README.md BEFORE processing instructions. FIRST initiate the agent swarm by defining all 9 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 9/9 roles defined". Then verify the build with `dotnet test Chimera.sln` (411 tests passing). Remember: All research stays strictly isolated in wiki/ and docs/ without directly modifying Core or Godot presentation unless verifying cross-cutting architecture gates. Apply chimera-ideator to iteratively stack mechanics across domain boundaries and enforce the Rule 13 "Press 1 to Commit" protocol.
```

### Option C: DWARF FORTRESS SIMULATION SPECIALIST (Macro Geology, Fluids, Atmosphere & Engineering)
*(Paste this into a dedicated DF Sim chat to continue research & staging)*
```text
I am continuing as the dedicated Dwarf Fortress Macro-Simulation Specialist for Project Chimera. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, and the living sub-wiki wiki/dwarf_fortress/README.md BEFORE processing instructions. FIRST initiate the agent swarm by defining all 9 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 9/9". Then verify the build with `dotnet test Chimera.sln`. Adhere strictly to the isolated staging rule: all research and candidate modules live in `src/Staging/DwarfFortress/` and `wiki/dwarf_fortress/`. Preserve the 4 unbreakable invariants (pure C#, 60Hz discrete ticks, zero heap allocations in DoD loops, continuous sliders 500-532). Prepare candidates for graduation via PRINCIPLE SKINNER (`chimera-core-integrator`).
```

### Option D: RAIN WORLD AUTONOMOUS ECOSYSTEM SPECIALIST (Food Webs, Kinematics & Voxel Presentation)
*(Paste this into a dedicated Rain World chat to continue research & simulation)*
```text
I am continuing as the dedicated Rain World Autonomous Ecosystem Specialist for Project Chimera. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, and the living sub-wiki wiki/rain_world/README.md BEFORE processing instructions. FIRST initiate the agent swarm by defining all 9 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 9/9". Then verify the build with `dotnet test Chimera.sln` (270 tests passing). Adhere strictly to the isolated staging rule: research and modules live in `src/Staging/RainWorldEcology/`, `src/Chimera.Core/Ecology/`, and `wiki/rain_world/`. Preserve the 4 unbreakable invariants (pure C#, 60Hz discrete ticks, zero heap allocations in DoD loops, continuous sliders 400-420, lock-free DoubleBufferedSnapshot). Current deliverables: 3D Verlet body chunk ragdolls, wall/ceiling adhesion, aquatic hydrodynamics & wave undulation, compound voxel rigs (SegmentedCreatureVoxelRigNode), and unmanaged relationship/memory matrices.
```


### PRINCIPLE SKINNER Integration Log
- **RimWorld Micro-Psychology: MERGED into `src/Chimera.Core/Micro/`** (Anatomy, Needs, Mental, SocialWeb, Storyteller, Thoughts). Staged social types live in namespace `Chimera.Core.Micro.SocialWeb` to avoid collision with existing `SocialRelationshipRecord`. Tests moved to `src/Chimera.Tests/Micro/RimWorldPsychologyTests.cs`. Staging project removed. BV-01..03 remediated.
- **Dwarf Fortress Macro-Simulation: GRADUATED into `src/Chimera.Core/Macro/`** (Materials, Hydrology, Thermodynamics, Geology, History, Sliders, Anatomy, Mechanisms). `DfTissueLayer`, `DfBodyPartAnatomy`, `DfAnatomicalDamageEvaluator` live in `Chimera.Core.Macro.Anatomy`. `DfMachineComponent` and `DfMechanicalPowerGrid` live in `Chimera.Core.Macro.Mechanisms`. Unit tests added to `src/Chimera.Tests/DwarfFortressMacroTests.cs`.
- **Rain World Ecology: GRADUATED into `src/Chimera.Core/Ecology/`** (`UnmanagedCreatureMemory`, `TerritoryGrid`, `DiluvianRainHazardEngine`, `Procedural3DLocomotionEngine`, `SegmentedBodyChunk3D`, `LizardGraspKineticEngine`, `VoxelChromaticCamouflageEngine`, `CyanLizardJetImpulseEngine`, `VoxelSensoryPerceptionEngine`, `AutonomousOffscreenEcosystem`, `SliderDrivenCreatureAI`). All 16 unit tests unified into `src/Chimera.Tests/RainWorldStagingTests.cs` using Core namespaces. Total tests: **187/187 passing (100% green)**.
- **Executive Tooling Hub & Shortcut Launchpad:** Transformed [`docs/dashboard/index.html`](docs/dashboard/index.html) (`open_plan.bat`) into an instant-access Command Center for users, testers, and developers:
  1. **Visualizers & Wikis:** One-click shortcuts to Living Wiki Hub (`wiki/index.html`), DF Deep-Sim sub-wiki, RimWorld Psychology sub-wiki, Rain World Ecology sub-wiki, and C4 Architecture block diagrams.
  2. **One-Click Launchers:** Direct batch shortcuts for `run_game.bat` (Godot 3D Sandbox), `open_editor.bat` (Godot Editor), `run_tests.bat` (231 tests), and `rebuild_wiki.bat`.
  3. **Architectural SSOTs:** Instant links to `PRD_MASTER.md`, `NAMING_AND_CONTRACT_DICTIONARY.md`, `MASTER_PLAN_SYNC.json`, and `GAP_ANALYSIS_LATEST.md`.
  4. **Instant CLI Copy:** One-click clipboard copy for all test, headless Godot, and compilation commands.
  5. **Desktop Shortcut Created:** Created `Project Chimera — Command Hub.lnk` on Windows Desktop pointing to `open_plan.bat`.
  6. Verified across 231/231 passing tests and headless Godot 4.7.2 boot (Exit Code 0).

