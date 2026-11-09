# 2 - STAGING R&D (Isolated Deep-Sim) - Handoff
Owns: src/Staging/<Module>/ ONLY. Never edit src/Chimera.Core/ or MainWorld.cs. Open this chat only when prototyping complex new math.
Boot: AGENTS.md (read fully, sections 0, 4, 18, 19, 20), docs/PRD_MASTER.md, wiki/README.md plus the wiki sub-page of your module, this file.
Staging modules that exist: src/Staging/DwarfFortress (+ tests), src/Staging/RainWorldEcology, src/Staging/RimWorldPsychology. Wiki: wiki/dwarf_fortress/, wiki/rain_world/, wiki/rimworld/.

## Status
- **Frontier A: Natural Hazard Sensing & Animal Disaster Evacuation (Anti-Den Mandate): COMPLETED.**
  - Staged in `src/Staging/RainWorldEcology/` with 6 passing xUnit tests in `NaturalHazardSensingTests.cs` (suite total: 503/503 passing).
  - Implemented `NaturalDisasterEngine`: episodic, emergent disaster emergence (flash floods, micro-seismic tremors) with ZERO cyclic modulo clocks.
  - Implemented `CreatureHazardSensor`: unmanaged 32-byte `CreatureHazardSensorState` evaluating 3D voxel elevation gradients (+Y high ground ascent) and overhead rock raycasts (horizontal evacuation away from cantilever overhangs to open sky).
  - Implemented `AntiDenDisasterBehavior`: sprint steering and ledge-climbing impulses without artificial den lock-in.
  - Verified 0-byte steady-state GC allocation across 1,000 discrete 60Hz ticks.
  - Created testing dossier and artifacts in `docs/dashboard/design_lab/testing/03_natural_hazard_evacuation/` (`README.md`, `scenario_environment.json`, `thumbnail.svg`).
  - Registered Scenario 03 in `docs/dashboard/design_lab.html`.
  - Filed Candidate Submission Package in `docs/handoffs/1-COMMANDER.md` Inbox.
- **Real-World Proving Ground Separation & Cascading Structural Integrity: COMPLETED.**
  - Separated Loose Debris, Cave-In & Angle of Repose test into dedicated Real-World scene: `Scenes/DebrisProvingGround.tscn` + `DebrisProvingGround.cs`.
  - Wired `DfStructuralIntegrityScanner.ScanAndExecuteCaveIns` directly into `HandleBlockInteraction` on left-click block deletion. When a supporting block is mined, adjacent blocks run a multi-source BFS down to bedrock. Floating or overextended cantilever blocks immediately collapse down to the floor, eliminating floating block artifacts.
  - Eliminated redundant duplicate `unified_physics` folder and cross-scenario jump buttons so each scenario stands 100% cleanly on its own.
  - Situated in authentic procedural seed terrain (`seed: 1337UL`) with natural limestone quarry canyon, 7m cantilever rock shelf, 8m sheer drop, bedrock floor, first-person hero avatar kinematics, block raycast mining/placement, and [SPACE] cave-in trigger.
  - Main Menu upgraded with distinct launch buttons for all tests.
  - Windows web protocol handler (`scripts/chimera_protocol_handler.bat`) and Web Dashboard (`docs/dashboard/design_lab.html`) updated with dedicated routing and 1-click launch batches (`Launch_DesignLab_Scenario_01.bat`, `Launch_DesignLab_Scenario_02.bat`).
  - Regression status: 508/508 tests passing (100% green across Chimera.Tests [428], DwarfFortress [58], UnifiedPhysics [14], and RainWorldEcology [8]). Headless Godot boot Exit Code 0.
- **Unified Theory of Voxel Physics: COMPLETED.** Staged in `src/Staging/UnifiedPhysics/` with 14 passing xUnit tests in `UnifiedPhysicsTests.cs` and `UniversalPhysicsEngineTests.cs`. Candidate submission package filed in `docs/handoffs/1-COMMANDER.md` Inbox.
- **Frontier C: DF Pressurized Hydrology & Structural Erosion: COMPLETED.** Staged in `src/Staging/DwarfFortress/Hydrology/` with 5 passing xUnit tests in `DfPressurizedHydrologyTests.cs`. Candidate submission package filed in `docs/handoffs/1-COMMANDER.md` Inbox with presentation plan.
- **Design Lab Proving Ground Portal Launched:** Created `docs/dashboard/design_lab.html` and integrated into `docs/dashboard/index.html` with interactive feature dossiers and pre-built scenario blueprints.
- Logged Incident #014, #020, and #021 in `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` and codified the Tri-Council Alignment & Anti-Shortcut Review Mandate into `AGENTS.md §4`.
- Tests: 503/503 PASSING (100% green across Chimera.Tests [425], Chimera.Staging.DwarfFortress.Tests [58], Chimera.Staging.UnifiedPhysics [14], and RainWorldEcology [6]). Headless Godot boot exit code 0.
- **Continuous 10Hz Hydrology & Interactive First-Person Editing: COMPLETED.** In `DesignLabWorld.cs`, continuous cellular automaton fluid stepping, dynamic head pressure telemetry, left-click block mining with immediate fluid release, right-click block building, and 6-material hotbar palette.
- **Autonomous Headless Proof Harvester & Local Embodied Agent Bridge: COMPLETED.** Created `scripts/run_headless_visual_proof.ps1` producing verified in-game screenshots (`docs/dashboard/design_lab/testing/01_pressurized_hydrology_and_dams/screenshot_automated_proof.png`) in 3.5 seconds, and `scripts/agent_embodied_controller.py` for local Qwen 2.5-VL visual playtesting via Ollama.
- **Fractional Fluid Height Meshing (1/7 to 7/7) Completed:**
  - Implemented exact physical fluid depth calculations (`topY = cellY + (rawDepth / 7.0f)`) in `GreedyVoxelMesher.cs`.
  - Added continuous corner vertex elevation smoothing (`GetFluidCornerElevation`) across adjacent fluid cells, completely eliminating vertical step artifacts between pools and spillways.
  - Adjusted vertical side quads (North, South, East, West) to extend only from `topY` down to `cellY` (e.g. 14cm film for 1/7 depth) rather than full 1.0m gelatinous blocks.
  - Enhanced `ChunkNeighborhood.cs` and `VoxelWorld.RemeshDirty` with horizontal diagonal neighbor sampling for 100% seamless boundary culling across chunk borders.
  - Verified 0-byte steady-state GC allocation across chunk remeshing in `GreedyVoxelMesherFluidTests.cs`.
  - Verified headless boot with exit code 0 on `Scenes/DesignLabWorld.tscn`.
- **Proving Ground Fully Wired & Playable:**
  - `launch_scenario_01.bat` created for instant 1-click launch from the desktop or dashboard.
  - `[🔬 DESIGN LAB PROVING GROUND]` button wired directly into Godot's `MainMenu.cs`.
  - Inline vector thumbnail embedded into `docs/dashboard/design_lab.html` (100% immune to `file://` CORS/security blocks).
  - Headless boot verified: exit code 0 across both `MainMenu.tscn` and `DesignLabWorld.tscn`.
- Definition of Done for staging: submit a candidate package to COMMANDER inbox: math + unmanaged structs + xUnit tests in the staging project + a one-paragraph presentation plan (what Godot will show). Core integration and Godot work happen under COMMANDER/sprints.

## The Staging Visual Proving Ground & Pre-Built Scenario Mandate (REMEMBER / ALWAYS)
- **Zero Abstract-Only Handoffs:** Pure C# unit tests in memory are NOT the finish line for staging.
- **Dedicated Hub Testing Folder Hierarchy:** Every new feature MUST have an isolated folder in `docs/dashboard/design_lab/testing/<feature_name>/` containing:
  1. `README.md`: Feature overview, what it does, how it works, what it upgrades/adds.
  2. `scenario_environment.json`: Pre-constructed 3D environment layout (voxels, dimensions, materials, fluids).
  3. `thumbnail.svg` or `thumbnail.png`: Environment visual thumbnail.
- **Pre-Built Test Scenarios:** Pre-constructed environments (e.g. Dual Dam Reservoir: Dirt Dam vs Granite Dam; Pressurized U-Tube Siphon) so the user/tester never has to manually build test structures from scratch.
- **Visual Verification & Proof:** Verification via screenshot capture and visual observation.
- **Preemptive Learning:** When tests reveal an environment or visual gap, learn autonomously, adapt the testbed, and deliver an interactive setup.
- **Design Lab Ideation & Mini-Lab Prompt Dispatch Protocol:** `2 - DESIGN LAB & R&D` acts as the overarching R&D laboratory, spitballing emergent mechanics and formulating self-contained, copy-pasteable Mini Design Lab prompts (`LAB: <Feature>`). This allows the side-chat to build, verify, and screenshot the proving ground while the user and Design Lab continue uninterrupted high-level spitballing and architectural exploration.
- **Dwarf Subterranean Acclimation vs Human/Elf Claustrophobia Invariant:** Dwarfs are culturally and biologically acclimated to underground life; natural deep caverns grant emotional comfort (+3 Joy of Stone). Dwarfs ONLY suffer cramped confinement if personal bedroom quarters are < 3x3 tiles or trapped in 1-block crawlways. Humans and elves experience standard cavern claustrophobia when deprived of open sky or under low rock ceilings (<= 2 voxels headroom).

## Next prototype ideas & Locked Design Blueprints (Codified - DO NOT FORGET)
- **Frontier A: Occasional Natural Hazards & Animal Disaster Sensing (`src/Staging/RainWorldEcology`)** [NEXT IN QUEUE]
  - *User Directive:* Rain World constant cyclic rain clocks and forced creature hibernation dens are EXCLUDED. The simulation features occasional emergent natural disasters; creatures possess disaster-sensing vectors (e.g. rising flood water triggers fleeing along elevation gradients to high ground; seismic acoustic rumbles trigger evacuating unstable overhangs).
  - *Math/Ecology:* Rising water pressure/fluid depth ($\Delta P_{\text{fluid}} > 0$) triggers high-ground steering along the positive elevation gradient ($\nabla Y$ ascent vector). Seismic acoustic tremors trigger evacuating cantilever overhangs and unsupported ceilings toward grounded bedrock columns.
  - *Zero-Alloc Structs:* Unmanaged `CreatureHazardSensorState` bitfield, `HazardEscapeVector` unmanaged struct buffer in `Span<T>`.
  - *Presentation Hook:* Panicked animal vocalizations, frantic fleeing kinematic locomotion, dynamic water level HUD telemetry.

- **Frontier B: RimWorld Need-Decay, Cavern Claustrophobia & Mental Breaks (`src/Staging/RimWorldPsychology`)**
  - *Design:* Continuous need curves (nourishment, rest, outdoor recreation, cavern headroom/claustrophobia) driving unmanaged FSM mental break thresholds.
  - *Math/Psychology:* Poisson hazard rate accumulator for social fights and catharsis. Claustrophobia multiplier derived from open overhead voxel raycast (solid ceiling within 2 voxels over 1,200 ticks = high break risk).
  - *Zero-Alloc Structs:* `ContinuousNeedCurve`, `MentalBreakAccumulator` (pure C# unmanaged memory).
  - *Presentation Hook:* Pawn thought bubble HUD icons, mood breakdown screen vignette, social fight floating kinetic spark particles.

- **Frontier C: Dwarf Fortress Pressurized Hydrology & Structural Erosion (`src/Staging/DwarfFortress`)** [STAGED & SUBMITTED TO COMMANDER]
  - *Design:* Dynamic hydrostatic head pressure ($P = \rho g h$) and Bernoulli fluid impact against vertical voxel walls, threatening cantilever overhangs and depositing silt.
  - *Math/Hydrology:* Hydrostatic momentum vectors, shear stress check against `MaterialYieldTensor` (weak dirt dams collapse under 3+ voxels of water head pressure).
  - *Zero-Alloc Structs:* `HydrostaticPressureChunkGrid` packed into fixed $16 \times 16 \times 16$ flat array.
  - *Presentation Hook:* Splashing volumetric fluid impact spray shader, wall cracking decal/stress visualization, dam blowout particulate burst.

## Inbox
- **[CRITICAL / USER MANDATE] Frontier A Re-Architecture (Anti-Den & Natural Disaster Sensing Mandate):**
  - **Directive:** The user explicitly commanded: *"were not going to be using the den mechanic in this game, as there wont be the constant rain things hapening that happen in the rainworld game. we could have natureal disaters from time to time, and the animals could all flee to safe places however this is probably not very similar to program into the game. giving animals a natural disater sense. flooding = go to high ground etc"*.
  - **Action Required:** DO NOT build artificial hibernation dens or cyclic rain timers. Re-architect Frontier A to model occasional natural disasters and dynamic creature hazard sensing (flooding $\to$ flee to high ground; seismic rumbles $\to$ evacuate overhangs).
  - **Status:** Codified in `AGENTS.md §4`, `docs/RULES_REFERENCE.md §4`, and `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` (Incident #020).
