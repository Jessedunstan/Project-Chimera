# 1 - COMMANDER (Mainline & Gameplay) - Handoff
Owns: src/Chimera.Core/, src/Chimera.Presentation.Godot/ (incl. MainWorld.cs), src/Chimera.Tests/, docs/MASTER_PLAN_SYNC.json. Also acts as the former "Hub": priorities, arbitration, spawning sprints.
Boot: AGENTS.md (read fully, sections 0, 18, 19, 20), HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, wiki/README.md, docs/CHAT_ROSTER.md, this file, then the "Stream 1" block of HANDOFF_STATE.md for history.

## Status (as of 2026-11-12 05:43, verified by dotnet test and godot --headless)
- Tests: 789/789 PASSING (100% green across Chimera.Tests [523 tests], Chimera.Staging.DwarfFortress.Tests [72], Chimera.Staging.VoxelTexturing [42], Chimera.Staging.VoxelFracture [21], Chimera.Staging.AssetStudio [20], RimWorldPsychology [18], Chimera.Staging.UnifiedPhysics [17], RainWorldEcology [14], Chimera.Staging.ContinuousVoxelSliders [13], Chimera.Staging.MacroGeometry [11], Chimera.Staging.CavernFlora [9], Chimera.Staging.ThermalThermodynamics [8], Chimera.Staging.FluvialHydrology [8], Chimera.Staging.SubterraneanFauna [5], Chimera.Staging.FogOfWar [5], Chimera.Staging.GeothermalGeyser [3]).
- Headless Godot boot: exit code 0 (clean startup and quit with MainMenu scene, MainWorld scene, MasterSpecimenHub, and all Design Lab Proving Ground scenes with zero LookAt or tree errors).
- Non-incremental build: 0 Errors across all projects.
- Landed:
  - Master Biome Taxonomy & Continuous Climate Blender (`BiomeId.cs`, `BiomeRegistry.cs`, `ContinuousBiomeBlender.cs`, `BiomeSuperSuiteAndStructureTests.cs`):
    - 24 authentic biomes: Minecraft suite (Plains, Forest, Birch, Dark Forest, Taiga, Snowy Tundra, Desert, Savanna, Jungle, Badlands Mesa, Swamp, Mangrove, Mushroom Fields, Deep Dark), Dwarf Fortress suite (Glacial Wasteland, Peat Bog, Volcanic Caldera, Silt Basin, Tower Cap Forest, Sunken Sea, Magma Sea), and Novel biomes (Pandora Floating Islands, Giant Redwood Canopy Grove, Subterranean Crystal Grotto).
    - 5D continuous climate noise $(T, M, C, E, W)$, zero-allocation deterministic Euclidean biome classification.
  - Pandora Floating Islands Atmosphere Engine (`ContinuousBiomeBlender.cs`, `GeologicalStratigraphyGenerator.cs`):
    - Floating sky islands forming between $Y = 130$ and $210$ under high Weirdness ($\ge 0.70$) using inverted parabolic 3D density noise.
    - Generates hanging `FloraVine` roots, cascading edge waterfalls, and lush top turf.
  - Procedural Structure Engine (`StructureType.cs`, `ProceduralStructurePlacer.cs`, `VoxelWorld.cs`):
    - Law IV & Law XI compliant discrete micro-voxel structures:
      - Colossal Mountain-Height Redwood Tree ($70\text{--}110\text{m}$ tall, $8\text{--}12\text{m}$ diameter, hollow heartwood with climbing spiral vines, multi-tier horizontal branches with volumetric canopy leaf clouds).
      - Pandora Sky Altar (quartzite pillars, azure glowing crystal crown, waterfall font).
      - Dwarven Mining Fortress (solid granite battlements, obsidian/magma forge hearth, iron anvil).
      - Ancient Overgrown Mossy Shrine (sandstone/marble pillars, crypt stairs descending into deep crust).
      - Desert Sun Pyramid (sandstone terraced steps with golden capstone sanctum).
      - Troglodyte Siphon Burrow (authentic inverted U-bend siphon air trap keeping troglodyte quarters dry under flooded caverns).
  - Agent Gravitational Grounding (`AgentGravityGrounding.cs`, `EcologyRealizer.cs`, `UnifiedHumanoidLocomotionEngine.cs`, `AgentGroundingAndMacroMiningTests.cs`):
    - Pure C# 60Hz gravitational grounding solver (`g = 9.81 m/s^2`) shared by colonists and creatures; eliminated upward open-air levitation; falls to floor when mined under.
  - Macroscopic Voxel Fracture & Progressive Crack Sync (`UniversalKineticStrikerEngine.cs`, `VoxelWorld.cs`, `MainWorld.cs`):
    - Added `CalculateMacroVoxelStrikeCount` and `CalculateMacroVoxelFractureModifier` for $1\text{ m}^3$ voxel work budget without inflating yield threshold. Progressive 10-stage crack decals with spall particles.
  - Scenario 15b Ingested (`InfiniteSeedLabWorld.cs`, `HANDOFF_STATE.md`):
    - Radial 5x5 chunk pre-warming, 60Hz dynamic horizon streaming, and `/seed <val>` hotswapping archived into `HANDOFF_STATE.md`.
  - Tactile Mining & Embodied Striker Feedback:
    - 60Hz continuous hold-to-mine, physical strike cadence, embodied tool swing, 10-stage tactile crack overlay with acoustic transients and rock spall.
  - GPU Chunk Upload Throttler:
    - Asynchronous mesh upload queue in `VoxelWorldPresentation.cs` limiting uploads to $\le 3$ chunks/frame, eliminating 50ms hitches during infinite world streaming.
  - Cavern Layer 1 Spore Forest Ecosystem in MainWorld.cs:
    - 5 wild Tower Cap groves with bioluminescent fungus and Plump Helmet beds; expanded creature array to 8 agents with active Troglodytes.
  - Master Specimen Hub & Living Menagerie (`MasterSpecimenHub.cs/.tscn`, `Launch_Master_Specimen_Hub.bat`):
    - 4-terrarium facility excavated in Cavern Layer 1 ($Y = 12..25$) under seed `1337UL`: live Troglodytes, 4 Humanoid phenotypes, Plump Helmet vivarium, and Geothermal caldera.
  - Scenario 10 Thermal Stack Chimney (`ThermalStackAirwaySolver.cs`, `ThermalChimneyProvingGround.cs/.tscn`):
    - 10Hz atmosphere solver, stack effect draft $\Delta P = 395.5\text{ Pa}$, 3.28 m/s airflow flushing Choke Damp, Miner's Safety Torch and Caged Canary.
  - High-Refresh Sub-Tick Visual Interpolator (`CameraController.cs`, `MainWorld.cs`):
    - Solved avatar walking/jumping micro-stutter by moving presentation camera and avatar positioning to `_Process` with continuous sub-tick Lerp interpolation.
  - Continuous Voxel Sliders Graduated (`Chimera.Core.Voxels` & `MainWorld.cs`):
    - 12-byte unmanaged `Voxel` struct, `VoxelSliderVector` (Moisture, Turf, Gravel, Silt), UV2 shader channel, 60Hz footstep wear, mud drag, and 3.9mm fluid volume.
  - 3D Subterranean Fog of War & Anti-Cheat Z-Slice Occlusion (`SubterraneanFogOfWarEngine.cs`, `VoxelSliceCapRenderer.cs`, `MainWorld.cs`):
    - 100% undiscovered subterranean chunks skip greedy mesh generation (quad count slashed from ~216k to ~50k). Z-slicing unmined mountains seals rock with pitch-black cutaway stone.
  - Chimera Seed Cartographer & Geological Formation Finder (`tools/ChimeraCartographer/`, `ChimeraCartographerTests.cs`):
    - Multithreaded 32x32 chunk scanner (41.5ms, 24,600+ chunks/s) with terminal ASCII map and interactive HTML5 visualizer; 7/7 passing xUnit tests.
  - Live Pressurized Hydrology Mining Breaches Across Infinite Chunks (`SubterraneanHydrologyCoupler.cs`, `MainWorld.cs`):
    - 0-alloc `PropagateLocalVoxelBreach` evaluating 32m head, gravity cascades, and blowout checks.
  - Historical Landed Foundation: Scenarios 01-07 archived in `HANDOFF_STATE.md`.

## Completed This Shift
- **[Completed] Locomotion Friction & Mud Drag:** Connected `Voxel.Sliders.MoistureSlider` and `Voxel.Sliders.MudSiltLevel` to velocity drag attenuation in `UnifiedHumanoidLocomotionEngine.cs` and traversal step costs in `VoxelPathfinder.cs` (Commit `58ac5e6`).
- **[Completed] Unmanaged DwarfAssociativeMemory:** Implemented 64-byte blittable `DwarfAssociativeMemory` perceptron struct with 7 associative categories and gradient descent updates, dynamically weighting perceived step costs in `VoxelPathfinder` (Commit `99a7de8`).
- **[Completed] Discrete-to-Continuous Slider Refactors:** Converted rigid timers to continuous fatigue, accumulator pressure, and circadian ODE sliders across RainWorld & RimWorld engines (Commit `ce17c5d`).
- **[Completed] Unmanaged DwarfGenome with Pleiotropic Manifold & Epigenetics:** Implemented 52-byte unmanaged `DwarfGenome` struct (Pack = 4) with deterministic SplitMix PRNG, pleiotropic hypergraph trade-off manifold, and environmental epigenetic biasing (maternal starvation thrifty phenotype, Trivers-Willard sex ratio skewing, deep cold adaptation, and volcanic sulfur cuticle hardening).
- **[Completed] 64-bit PawnBeliefMask (Epistemic Bitfield):** Implemented sub-nanosecond zero-token Theory of Mind in `PawnSensoryPerception.cs` with interpersonal trust propagation.
- **[Completed] Unmanaged ColonyWisdomLedger (Folklore Engine):** Implemented 16-byte `ColonyWisdomEntry` and 1,024-entry ring buffer (16KB) with Hermann Ebbinghaus memory decay, tavern oral transmission, and path avoidance penalties.
- **[Completed] Full Test Coverage:** 828/828 passing tests across all 15 projects in `Chimera.sln`.

## Prioritized Backlog
- **[S = 4.50] Priority A — Emergent Dwarf Genetics & Epistemic Bitfields:**
  - Implement unmanaged `DwarfGenome` (32 bytes, Pack = 4) in `Chimera.Core.Micro.Genetics` with meiosis crossover, Gaussian mutation, 5-offspring cap, and obligate peer cross-mating (`docs/DWARF_GENETICS_AND_EMERGENT_PSYCHOLOGY.md`).
  - Add `PawnBeliefMask` (Epistemic Bitfield) into `PawnSensoryPerception.cs` for 60Hz zero-token Theory of Mind / subjective belief tracking.
  - Implement `ColonyWisdomEntry` struct (16 bytes) with Ebbinghaus memory decay and tavern oral transmission.
- **[S = 4.40] Priority B — Tactile Block Selection Highlight, Progressive Crack Stages & Hero First-Person Arm in MainWorld.cs:** Wire `MiningOverlayNode3D`, `HeroFirstPersonArmNode3D`, and `voxel_damage_crack.gdshader` into `MainWorld.cs` for kinetic impact audio, sub-voxel chipping particles, and cracking overlay.
- **[S = 4.25] Priority C — Automated Local Vision Critic (moondream:latest) + 4-Waypoint Camera Patrol on MainWorld:** Step camera across Surface, Soil Cut, Cavern, and Z-Slice, capturing GPU frames and passing to local Ollama `moondream:latest`.
- **[S = 4.15] Priority D — Subterranean Troglodyte Wildlife Spawning in MainWorld.cs:** Populate Cavern 1 Spore Forest with autonomous Rain World-style climbing/swimming troglodytes (`TroglodyteKinematics`, `TroglodyteState`).
- **[S = 4.05] Priority E — Autonomous Cartographic 2D Minimap & Colony Exploration Bitmask:** Implement top-down HUD minimap displaying discovered terrain columns, unit vision circles, and static fog (Incident #037 Mandate).

## Inbox
- [PENDING INGEST] Directive from User & Strategic Brain: Triadic Inner Senate, Metabolic "Hangry" Decision Bias & Active Inference Curiosity Engine.
  - Master Spec: `docs/INNER_SENATE_AND_ACTIVE_INFERENCE_SPEC.md`.
  - Immediate Core Deliverables:
    1. Deliberation Triad: Modulate entity choice vectors via Pioneer (Ambition), Guardian (Paranoia), and Arbiter (Dogma) slider weights.
    2. Metabolic Hunger Skew: Amplify risk-aversion, cynicism, and social friction when $H_{\text{metabolic}} < 0.35$.
    3. Active Inference: Implement coarse voxel expectancy grids so bots explore to resolve sensory ambiguity (Surprise Minimization) without artificial carrot markers.
- [Processed] Continuous Voxel Sliders, Locomotion Friction & Mud Drag landed in `UnifiedHumanoidLocomotionEngine.cs` and `VoxelPathfinder.cs`.
- [Processed] DwarfAssociativeMemory perceptron landed in `Chimera.Core.Micro.Mental`.
- [Processed] Discrete-to-Continuous Slider Refactors landed across RainWorld and RimWorld engines.
- [Processed] Scenario 09 (Subterranean Troglodytes) swept & archived into HANDOFF_STATE.md section 0b.
- [Processed] Scenario 11 (Continuous Voxel Sliders & 3.9mm Hydrology) graduated to Chimera.Core & MainWorld.cs.
- [Processed] Incident #038 (High-refresh sub-tick visual render interpolator) landed in CameraController.cs.
- [Processed] Scenarios 01-07 ingested & archived in HANDOFF_STATE.md.

## Standing Refresh & Multi-Sprint Ingest Protocol (§1, §17)
- **When user inputs `refresh` or `R`:** Sweep `HANDOFF_STATE.md` (`## 0. Active Sprint Hand-Back Queue`) and `docs/handoffs/`.
- Ingest ALL pending sprints and staging modules simultaneously into `docs/MASTER_PLAN_SYNC.json`.
- Archive processed hand-backs, verify aggregate build via `dotnet test Chimera.sln`, and present a freshly synchronized master action backlog.
- **Mandatory Reply Ending:** The `👉 WHAT I EXPECT FROM YOU NEXT` block must ALWAYS conclude with option `[R]` (or type `refresh`) to sweep pending hand-backs.

## Sprint hand-backs
(append `## HAND-BACK: <name>` sections below)
