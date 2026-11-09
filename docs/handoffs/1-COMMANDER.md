# 1 - COMMANDER (Mainline & Gameplay) - Handoff
Owns: src/Chimera.Core/, src/Chimera.Presentation.Godot/ (incl. MainWorld.cs), src/Chimera.Tests/, docs/MASTER_PLAN_SYNC.json. Also acts as the former "Hub": priorities, arbitration, spawning sprints.
Boot: AGENTS.md (read fully, sections 0, 18, 19, 20), HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, wiki/README.md, docs/CHAT_ROSTER.md, this file, then the "Stream 1" block of HANDOFF_STATE.md for history.

## Status (as of 2026-11-09 05:40, verified by dotnet test and godot --headless)
- Tests: 506/506 PASSING (100% green across Chimera.Tests [428 tests], Chimera.Staging.DwarfFortress.Tests [58], Chimera.Staging.UnifiedPhysics [14], RainWorldEcology [6]).
- Headless Godot boot: exit code 0 (clean startup and quit with MainMenu scene and DesignLabWorld scene).
- Landed:
  - Hero Diving & Submersion Kinematics (`KinematicBodyState.cs`, `AabbVoxelCollider.cs`, `CameraController.cs`, `FluidKinematicsTests.cs`):
    - Added `public readonly bool Dive` to `KinematicInput` and wired into `AabbVoxelCollider.Step` when in fluid (`-SwimUpSpeed / (1f + viscosity)`).
    - Bound `Ctrl` and `C` keys in `CameraController` for responsive player character diving underwater. Space swims up, Ctrl/C swims down.
    - Added unit test `Step_SwimDive_DescendsInWater_WhenHoldingDive` in `FluidKinematicsTests.cs`.
  - Colonist & Creature Buoyant Swimming Navigation (`VoxelPathfinder.cs`, `VoxelPathfindingTests.cs`):
    - Updated `IsValidStandPosition` in `VoxelPathfinder` to recognize buoyant fluid support (`foot.IsFluid`) with non-solid headroom.
    - Updated `TryGetTransition` to support horizontal swimming across water bodies, 1-block stepping up from water onto banks, and stepping down from banks into water canals.
    - Updated `ComputeStepCost` with fluid traversal viscosity and magma penalty.
    - Added unit tests `FindPath_AcrossWaterCanal_FindsValidSwimmingPath` and `FindPath_SunkenWaterCanal_StepsDownSwimsAndStepsUp`.
  - Dwarf Fortress Pressurized Hydrology Core Integration (`DfPressurizedFluidCell.cs`, `DfPressurizedHydrologyEngine.cs` in `Chimera.Core.Physics.Hydrology`, `VoxelWorld.cs`, `PressurizedHydrologyCoreTests.cs`):
    - Migrated verified pure C# pressurized hydrology engine from Staging into `Chimera.Core.Physics.Hydrology`.
    - Computes discrete hydrostatic head pressure ($P = \rho g h$), U-tube fountain heads, and high-velocity silt scouring/deposition with 0-byte steady-state GC allocation.
    - Wired `CalculateHydrostaticHeadPressureKPa` and `EvaluateHydrostaticBreach` directly into `VoxelWorld.cs`, querying `MaterialRegistry.GetProperties(id).ShearYield` to trigger authentic catastrophic dam blowouts under excessive head pressure.
    - Added comprehensive unit test coverage in `src/Chimera.Tests/Physics/PressurizedHydrologyCoreTests.cs` covering realistic kPa head, weak soil breach vs granite containment, and 0-byte steady-state tick allocation.
    - Decoupled `Chimera.Presentation.Godot.csproj` and `DesignLabWorld.cs` from Staging; Presentation now natively consumes pure C# Core hydrology.
  - Z-Level Slicing Solid Cap Invariant & Optical Integrity Fix (`VoxelSliceCapRenderer.cs`, `voxel_terrain.gdshader`, `CameraController.cs`, `MainWorld.cs`):
    - Fixed inverted triangle winding in `VoxelSliceCapRenderer`: quad indices updated to counter-clockwise front-facing order `(0, 1, 2)` and `(0, 2, 3)`, guaranteeing outward +Y surface normals so Godot's `cull_back` hardware rasterization does not cull top slice caps.
    - Fixed shader float-precision clipping in `voxel_terrain.gdshader`: updated `v_world_position.y > u_slice_y + 0.02` tolerance, completely preventing slice boundary top faces from disappearing.
    - Enforced discrete integer Z-level snapping in `MainWorld.StepZSlice`, eliminating fractional Z-slice elevation drift.
    - Exposed `CommanderTarget` on `CameraController` and updated `capAnchor` to center cap generation directly on the camera's focus point during Commander Orbit.
    - Expanded cap radius to 64m (128x128 block grid) for complete wide-angle Commander Orbit coverage, and added dynamic `InvalidateSliceCap` on voxel remesh.
    - Replaced artificial running bond brick mortar on natural rock cliffs with subtle geological joint striations in `voxel_terrain.gdshader`, eliminating Aztec brick mountain artifacts.
    - Centered dynamic chunk streaming (`_streamingCenterChunkX/Z`) on `CommanderTarget` during Commander Orbit, eliminating distant chunk unloading when zooming out.
    - Disabled shadow casting on `_placementPreviewBox` (`CastShadow = Off`), eliminating screen-door shadow dithering on terrain under the placement cursor.
  - Subterranean Cavern Flora & Spore Tree Generation (`MaterialId.cs`, `MaterialRegistry.cs`, `VoxelColorPalette.cs`, `CavernRegionCarver.cs`, `voxel_terrain.gdshader`, `CavernCarveIntegrationTests.cs`):
    - Added organic Dwarf Fortress materials `WoodTowerCap` (406), `FloraSporeCap` (407, bioluminescence: 220), and `FloraBioluminescentFungus` (408, bioluminescence: 230) to `MaterialId` and `MaterialRegistry`.
    - Implemented authentic 3D discrete voxel Tower Cap Spore Trees with woody stems, glowing umbrella caps, cardinal canopy branches, and crown tips in Cavern Layer 1 (Spore Forest).
    - Added clustered Plump Helmet farming patches on fertile arable spore soil silt, and glowing ceiling shelf fungi clusters hanging from natural bedrock.
  - Whole-Engine Third-Person Camera Purge (`CameraController.cs`, `MainMenu.cs`, `MainWorld.cs`): Eradicated `HeroThirdPerson` across all presentation files. Automated AST test enforces zero occurrences.
  - Earlier Landed Foundation: Infinite chunk streaming + Main Menu (`VoxelChunkStreamer.cs`), Architect designations (`PawnJobDriver3D.cs`), translucent water/magma shaders (`voxel_fluid.gdshader`), fluid immersion & breath HUD (`FluidImmersionPresenter.cs`), 3-layer Dwarf Fortress cavern streaming down to -96m (`CavernRegionCarver.cs`), and tactile block placement audio/visuals.

## Hook Requests (for MainWorld.cs & MainMenu.cs)
- **[Completed] Design Lab Proving Ground Scene Hook:**
  - Files integrated at `src/Chimera.Presentation.Godot/Scripts/Scenes/DesignLabWorld.cs` and `src/Chimera.Presentation.Godot/Scenes/DesignLabWorld.tscn`.
  - In `MainMenu.cs`, wired `[🔬 DESIGN LAB PROVING GROUND (Dual Dam Blowout)]` button switching directly to `res://Scenes/DesignLabWorld.tscn`.
  - Presentation decoupled from Staging; consumes pure C# `Chimera.Core.Physics.Hydrology` natively.
  - Full suite verified: 480/480 tests passing; Godot headless boot exit code 0.

1. **[S = 4.20] Colonist & Creature Buoyant Swimming Navigation:** Extend `PawnJobDriver3D` and `EcologyRealizer` to navigate submerged passages, surface swim across cavern water basins, and evaluate real-time breath/drowning safety.
2. **[S = 4.15] Subterranean Ecology & Troglodyte Creature Spawning:** Populate Cavern 1 Spore Forest with autonomous Rain World-style troglodyte creatures climbing Tower Cap stems and nesting in `FloraSporeCap` canopies.
3. **[S = 3.95] Mainline World Hydrostatic Simulation Relay:** Connect `DfPressurizedHydrologyEngine` into `MainWorld.cs` 60Hz worker thread for live in-game dam blowouts, U-tube fountains, and mud silt deposition when mining underground.
4. **[S = 2.85] Mainline Visual Progress Gallery:** Add screenshot pipeline in `docs/dashboard/` with thumbnail grids for visual multi-turn progress tracking.

## Inbox
- **[PROPOSAL & CANDIDATE PACKAGE] Frontier A: Emergent Natural Hazards & Animal Disaster Evacuation (Rain World Ecology — Anti-Den Mandate):**
  - **Staging Module:** `src/Staging/RainWorldEcology/` (`Hazards/NaturalDisasterEngine.cs`, `Hazards/CreatureHazardSensor.cs`, `Behavior/AntiDenDisasterBehavior.cs`, `Hazards/NaturalHazardSensingTests.cs`).
  - **Tests:** 6/6 tests passing in `RainWorldEcology.dll` (total suite 503/503 passing across solution).
  - **DoD Compliance:**
    - Strict Anti-Den Mandate: ZERO cyclic rain timers, ZERO script-locked hibernation dens.
    - Pure C# Core invariants: Pure math, discrete 60Hz micro-ticks, unmanaged 32-byte `CreatureHazardSensorState` struct.
    - Dynamic Hazard Sensing: Flash flood water level surge triggers high-ground ascent steering along $\nabla Y$ elevation gradient. Seismic acoustic tremors trigger horizontal evacuation from unsupported cantilever rock overhangs toward open sky.
    - Zero GC: 0 bytes allocated across 1,000 continuous tick steps.
  - **Design Lab Proving Ground:**
    - Testing Dossier & Artifacts: `docs/dashboard/design_lab/testing/03_natural_hazard_evacuation/` (`README.md`, `scenario_environment.json`, `thumbnail.svg`).
    - Dashboard registered in `docs/dashboard/design_lab.html` (Scenario 03).
    - Presentation Plan: When integrated into Core/Godot, creatures display panicked flight kinematics, audio-reactive distress calls, and dynamic HUD telemetry indicating flood stage and seismic tremor amplitude.

- **[PROPOSAL & CANDIDATE PACKAGE] Unified Theory of Voxel Physics — Minimalist Conservative Lattice Engine:**
  - **Staging Module:** `src/Staging/UnifiedPhysics/` (`UniversalCellState.cs`, `MaterialTensorLookup.cs`, `UniversalPhysicsEngine.cs`).
  - **Tests:** 14/14 tests passing in `Chimera.Staging.UnifiedPhysics.dll` (total suite 494/494 passing across solution).
  - **DoD Compliance:**
    - Exact 32-byte unmanaged `UniversalCellState` struct (blittable, cache-line aligned).
    - Law I (Conservation of Mass & Momentum Flux): Strict 0-loss discrete mass conservation across 1,000 ticks. Water flow, granular rubble avalanches, and mud slides obey identical flux equations with differing viscosity/friction.
    - Law II (Constitutive Yield Transition & Thermodynamics): Instant shear rupture into granular rubble when $\tau > \tau_{\text{yield}}$; Fourier heat conduction and phase transitions (Ice melts to Water, Rock melts to Magma, Liquid boils to Gas).
    - 60Hz Tick Latency: $< 0.1\text{ms}$ average per 16x16x16 chunk (measured at $\approx 0.08\text{ ms}$, well under $1.0\text{ms}$ budget).
    - Steady-state GC: 0 bytes allocated across 1,000 continuous tick steps.
  - **Design Lab Proving Ground:**
    - Testing Dossier & Artifacts: `docs/dashboard/design_lab/testing/02_unified_lattice_physics/` (`README.md`, `scenario_environment.json`, `thumbnail.svg`).
    - Godot 3D Scene: `src/Chimera.Presentation.Godot/Scenes/UnifiedPhysicsWorld.tscn` (script: `UnifiedPhysicsWorld.cs`).
    - Wired into `MainMenu.cs` (`[🔬 DESIGN LAB 02: Unified Voxel Physics]`) and desktop launcher `Launch_UnifiedPhysics_Scenario.bat`.
    - Headless Godot boot verified: exit code 0.
- [Processed] From SKILL UP & WATCHDOG: Rules Diet test added to `ContractsAndArchitectureTests.cs`.
- [Processed] From 2 - DESIGN LAB & R&D: Frontier C — DF Pressurized Hydrology merged into Core.
- [Processed] Fluid kinematics & Z-slicing landed.

## Standing Refresh & Multi-Sprint Ingest Protocol (§1, §17)
- **When user inputs `refresh` or `R`:** Sweep `HANDOFF_STATE.md` (`## 0. Active Sprint Hand-Back Queue`) and `docs/handoffs/`.
- Ingest ALL pending sprints and staging modules simultaneously into `docs/MASTER_PLAN_SYNC.json`.
- Archive processed hand-backs, verify aggregate build via `dotnet test Chimera.sln`, and present a freshly synchronized master action backlog.
- **Mandatory Reply Ending:** The `👉 WHAT I EXPECT FROM YOU NEXT` block must ALWAYS conclude with option `[R]` (or type `refresh`) to sweep pending hand-backs.

## Sprint hand-backs
(append `## HAND-BACK: <name>` sections below)
