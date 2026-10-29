# Project Chimera — Current Handoff State

**Current Date / Session:** Living Wiki & Multi-Agent Checkpoint System Established  
**Engine Baseline:** Godot 4.7.2 Mono (.NET C#) + Pure C# Core (.NET 8.0)  
**Current Phase:** Phase 7 Underway (Realized Creatures, Shelter Bunker Presentation, Rain Hazard Cycle Live in Godot)  
**Wiki Status:** Fully initialized living wiki in `wiki/` with master block diagram, waterfall charts, and PRD in `docs/PRD_WIKI_SYSTEM.md`.

---

## 1. Verified Architecture Status (240/240 Tests Passing)

All foundational simulation layers, presentation systems, interactive voxel editing, 3D pathfinding, dynamic ecology realization, living wiki, narrative director contracts, and agent skills are verified with zero compiler warnings, zero Godot dependencies in `Chimera.Core`, zero-allocation memory pools, and discrete tick determinism (205 tests in `Chimera.Tests` + 35 tests in `Chimera.Staging.DwarfFortress.Tests`):

1. **Workspace Skills & Operational Guardrails (`.agents/skills/`):**
   - [`chimera-flow`](.agents/skills/chimera-flow/SKILL.md): Master operating system ("FLOW") unifying task assessment, adaptive model selection (Flash vs Pro), invariant pre-flight, swarm dispatch with file isolation, test verification gates, gap analysis, atomic wiki sync, and `Initiate progress report`.
   - [`chimera-bridge-sentinel`](.agents/skills/chimera-bridge-sentinel/SKILL.md): The Contract Bridge Guardian and Feature Actualization Sentinel. Continuously audits `Chimera.Core` against `Chimera.Presentation.Godot`, validates naming compliance against `docs/NAMING_AND_CONTRACT_DICTIONARY.md`, guarantees zero Godot references leak into Core, tracks un-rendered Core capabilities in `wiki/presentation/presentation_coverage_matrix.md`, and enforces the FLOW Uncompromising Depth Gate.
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
- **Unit & Concurrency Tests (236/236 Passing: 100% Green across Chimera.Tests and Chimera.Staging.DwarfFortress.Tests):**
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
- **Current Milestone:** Options A, B, and C Completed: Bridge Sentinel Skill, GPU Spatial Shader Slicer/Cutaway & Ride-Along Possession Rig Live (240 Tests Passing).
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
  1. Phase 9 Voice Pipeline & Ollama Runner: Implement standalone streaming client in `src/Chimera.Narrative/` connecting to local Ollama (`http://localhost:11434/api/generate`) with PRD structured JSON prompt templates.
  2. Phase 9 Godot Audio Sink: Wire synthesized speech streams into Godot `AudioStreamPlayer3D` attached to pawn transforms with acoustic voxel occlusion.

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
    - `src/Staging/DwarfFortress/History/DfHistoricalLedger.cs` & `DfHistoricalChronicleTypes.cs`: Lock-free unmanaged chronicle ledger with zero-alloc event filtering and `DfFixedString64`.
    - `src/Staging/DwarfFortress/Sliders/DfSliderDefinitions.cs` & `DfUniversalSliderAdapter.cs`: Continuous slider engine adapter dynamically binding sliders to physics at runtime (`SliderId : ushort` 500-532).
  - **Local Verification:** `src/Staging/DwarfFortress/Chimera.Staging.DwarfFortress.Tests.csproj` (**35/35 unit tests passing**).
- **Status:** **COMMITTEE OF SPECIALISTS AUDIT: APPROVED (100%)**. Remediations verified (deterministic 60Hz `FixedDeltaTime`, memory safety with `ObjectDisposedException`, conservative cellular steam double-buffering, division-by-zero guards, complete ore/gem manifest, tissue wound severing, machine grids, minecart kinematics, subterranean spore ecosystem, biological syndromes, strange mood artifacts, heavy siege ballistics, evil atmospheric weather, fluvial river canyon carving, Dwarven Atom Smasher physics, and registered `SliderId` block 500-532). Ready for promotion into `src/Chimera.Core/Macro/`.

### Stream 3: Staging — RimWorld Micro-Psychology & Social Web (Audited, Verified in Core & Godot Presentation Live)
- **Focus:** `src/Chimera.Core/Micro/`, `src/Chimera.Presentation.Godot/`, `wiki/rimworld/`
- **Current Milestone:** Deep RimWorld Micro-Psychology, Creature Anatomy, 3D Blockbench Voxel Rig, Fantasy Alchemy/Grafts, 11-Article Sub-Wiki & Live Godot Presentation Complete.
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
  - `src/Chimera.Tests/Micro/RimWorldPsychologyTests.cs` (17 tests) & `src/Chimera.Tests/Micro/RimWorldFantasyAndLocomotionTests.cs` (12 tests): **29/29 RimWorld tests passing**.
- **Status:** **VERIFIED & LIVE IN GODOT ENGINE**. Full 4-pillar integration verified. Total solution tests: **211/211 passing (100% green)**. Headless Godot boot exit code 0.

### Stream 4: Staging — Rain World Autonomous Ecosystem (Audited & Verified in Core)
- **Focus:** `src/Staging/RainWorldEcology/`, `src/Chimera.Core/Ecology/`, `wiki/rain_world/`
- **Current Milestone:** Deep Rain World Autonomous Ecosystem Complete, Audited by Committee of Specialists, Remediated, and Verified in Core.
- **Candidate Submission Package:** Compiled in [`src/Staging/RainWorldEcology/CANDIDATE_SUBMISSION_PACKAGE.md`](src/Staging/RainWorldEcology/CANDIDATE_SUBMISSION_PACKAGE.md).
- **Recent Deliverables & Remediations:**
  - `wiki/rain_world/`: Complete 7-article living sub-wiki mapping all interconnected RW systems at a glance:
    - `README.md`: Master interconnectivity flowchart and system overview.
    - `creature_anatomy_and_physics.md`: Deep-dive teardown of `BodyChunk` physics, spring joints, Verlet integration, procedural IK, `TriangleMesh` skinning, 3D wall-climbing, camouflage, and jet leaps.
    - `dynamic_ai_and_relationship_matrices.md`: Static species relationships, allometric threat evaluation, persistent unmanaged memory, and community reputation.
    - `trophic_food_webs_and_spawning.md`: 5-tier trophic energy cascades, Lindeman efficiency ($\eta = 0.10$), Kleiber metabolic scaling, and categorical lineage evolution.
    - `3d_voxel_adaptation_and_presentation.md`: Technical blueprint for compound 3D voxel representations (Minecraft/Blockbench style), 3D DDA foot contact raycasting, and future procedural skinned tube mesh polish.
    - `slider_mapping_and_chimera_core.md`: Universal Slider mappings (`SliderId : ushort`), sigmoid aggression, and spring stiffness transfer curves.
    - `aquatic_and_vertical_kinematics.md`: Hydrodynamic viscous drag, Archimedean buoyancy, sinusoidal wave undulation thrust, overhead ceiling adhesion, and compound voxel rigs (`SegmentedCreatureVoxelRigNode`).
  - `Kinematics/AquaticCreatureKinematicsEngine.cs`: Discrete 60Hz aquatic physics engine simulating Archimedean buoyancy ($F_b = M \cdot (-g) \cdot \text{BuoyancyFactor}$), quadratic fluid drag, and anguilliform transverse wave undulation thrust with zero steady-state heap allocations.
  - `Kinematics/Procedural3DLocomotionEngine.cs`: Enhanced with overhead ceiling adhesion ($\vec{N} = (0, -1, 0)$), effective gravity cancellation, and dynamic 3D surface-normal foot anchor raycasting across floors, walls, and cavern ceilings.
  - `SegmentedCreatureVoxelRigNode.cs`: Godot presentation compound 3D voxel rig composed of discrete articulated cuboid boxes deriving yaw, pitch, and roll from adjacent body chunks, with procedural stepping feet and dynamic chromatic camouflage skin shaders.
  - `SliderId.cs`: Added continuous slider IDs 418–420 (`EcologyAquaticPropulsionForce`, `EcologyBuoyancyFactor`, `EcologySubmersionTolerance`).
  - `src/Chimera.Tests/RainWorldStagingTests.cs`: 20 comprehensive unit tests covering all 6 pillars + 3D kinematics + wall/ceiling climbing + sensory occlusion + tongue combat + camouflage + jet leaps + aquatic swimming & buoyancy (**20/20 passing**).
- **Status:** Staging remediations integrated and tested. Solution test suite: **228/228 passing (100% green)**. Headless Godot boot exit code 0.

### Stream 5: Archemedies — Research, Architecture & Combinatorial Ideation Hub (Active)
- **Focus:** `wiki/`, `docs/`, `.agents/skills/chimera-ideator/`, `docs/PRD_MASTER.md`
- **Current Milestone:** Enacted universal Rule 13 "Press 1 to Commit" protocol in `AGENTS.md` and `HANDOFF_PROTOCOL.md`; codified `chimera-ideator` combinatorial idea stacking skill in FLOW; formulated procedural 3D DF anatomical combat (Two-Bone Contact IK, Verlet joint wrestling, dynamic voxel rig severance) and the physical tool continuum.
- **Status:** Verified & synchronized. 240/240 tests passing (100% green). Working tree clean. Ready for continuation in a fresh research session.


### Stream 6: Progress Reporting & Gap Analysis Hub
- **Focus:** `docs/GAP_ANALYSIS_LATEST.md`, milestone reconciliation, visual progress telemetry.
- **Current Milestone:** Master 4-Pillar Gap Analysis Audit generated and synchronized.
- **Status:** Active. Initialized `docs/GAP_ANALYSIS_LATEST.md` with PRD 4-pillar coverage, bridge gap audits (VoxelPathfinder linking & pawn mood snapshot bridge), and invariant compliance matrix. Verified 99/99 unit tests passing.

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

### Option A: ARCHEMEDIES (Dedicated Research, Architecture & Idea Stacking Chat)
*(Paste this into a new chat window to continue as Archemedies)*
```text
I am continuing as ARCHEMEDIES — the dedicated Research Oracle, Architecture Specialist, and Idea Stacking Engine for Project Chimera. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, and the living wiki index wiki/README.md BEFORE processing instructions. FIRST initiate the agent swarm by defining all 8 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 8/8". Then verify the build with `dotnet test Chimera.sln` (240 tests passing). Remember: All research stays strictly isolated in wiki/ and docs/ without directly modifying src/Chimera.Core/ or src/Chimera.Presentation.Godot/. Apply chimera-ideator to iteratively stack mechanics across domain boundaries, formulate 3-tier Upgraded Prompt Candidates, and enforce the Rule 13 "Press 1 to Commit" protocol.
```

### Option B: MAINLINE IMPLEMENTATION (Step 2: Dwarf Fortress Cave-In Integration)
*(Paste this into the Mainline Integration chat to continue with Step 2)*
```text
I am continuing development on Project Chimera to implement Step 2: Dwarf Fortress Structural Cave-In Integration. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, and the living wiki index wiki/README.md (plus wiki/presentation/presentation_coverage_matrix.md and wiki/presentation/godot_voxel_rendering.md) BEFORE processing prompt instructions. FIRST initiate the agent swarm by defining all 8 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 8/8". Then verify the build with `dotnet test Chimera.sln` (240 tests passing). Then autonomously execute Step 2: Connect DfStructuralIntegrityScanner to MainWorld.cs interactive voxel mining, enforce the no-floating-blocks invariant, trigger falling debris on cave-in collapses, update the living wiki, and add comprehensive unit tests.
```


### PRINCIPLE SKINNER Integration Log
- **RimWorld Micro-Psychology: MERGED into `src/Chimera.Core/Micro/`** (Anatomy, Needs, Mental, SocialWeb, Storyteller, Thoughts). Staged social types live in namespace `Chimera.Core.Micro.SocialWeb` to avoid collision with existing `SocialRelationshipRecord`. Tests moved to `src/Chimera.Tests/Micro/RimWorldPsychologyTests.cs`. Staging project removed. BV-01..03 remediated.
- **Dwarf Fortress Macro-Simulation: GRADUATED into `src/Chimera.Core/Macro/`** (Materials, Hydrology, Thermodynamics, Geology, History, Sliders, Anatomy, Mechanisms). `DfTissueLayer`, `DfBodyPartAnatomy`, `DfAnatomicalDamageEvaluator` live in `Chimera.Core.Macro.Anatomy`. `DfMachineComponent` and `DfMechanicalPowerGrid` live in `Chimera.Core.Macro.Mechanisms`. Unit tests added to `src/Chimera.Tests/DwarfFortressMacroTests.cs`.
- **Rain World Ecology: GRADUATED into `src/Chimera.Core/Ecology/`** (`UnmanagedCreatureMemory`, `TerritoryGrid`, `DiluvianRainHazardEngine`, `Procedural3DLocomotionEngine`, `SegmentedBodyChunk3D`, `LizardGraspKineticEngine`, `VoxelChromaticCamouflageEngine`, `CyanLizardJetImpulseEngine`, `VoxelSensoryPerceptionEngine`, `AutonomousOffscreenEcosystem`, `SliderDrivenCreatureAI`). All 16 unit tests unified into `src/Chimera.Tests/RainWorldStagingTests.cs` using Core namespaces. Total tests: **187/187 passing (100% green)**.
- **Executive Tooling Hub & Shortcut Launchpad:** Transformed [`docs/dashboard/index.html`](docs/dashboard/index.html) (`open_plan.bat`) into an instant-access Command Center for users, testers, and developers:
  1. **Visualizers & Wikis:** One-click shortcuts to Living Wiki Hub (`wiki/index.html`), DF Deep-Sim sub-wiki, RimWorld Psychology sub-wiki, Rain World Ecology sub-wiki, and C4 Architecture block diagrams.
  2. **One-Click Launchers:** Direct batch shortcuts for `run_game.bat` (Godot 3D Sandbox), `open_editor.bat` (Godot Editor), `run_tests.bat` (231 tests), and `rebuild_wiki.bat`.
  3. **Architectural SSOTs:** Instant links to `PRD_MASTER.md`, `NAMING_AND_CONTRACT_DICTIONARY.md`, `STUDIO_MASTER_PLAN.md`, `MASTER_PLAN_SYNC.json`, and `GAP_ANALYSIS_LATEST.md`.
  4. **Instant CLI Copy:** One-click clipboard copy for all test, headless Godot, and compilation commands.
  5. **Desktop Shortcut Created:** Created `Project Chimera — Command Hub.lnk` on Windows Desktop pointing to `open_plan.bat`.
  6. Verified across 231/231 passing tests and headless Godot 4.7.2 boot (Exit Code 0).

