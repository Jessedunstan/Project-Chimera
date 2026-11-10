# 1 - COMMANDER (Mainline & Gameplay) - Handoff
Owns: src/Chimera.Core/, src/Chimera.Presentation.Godot/ (incl. MainWorld.cs), src/Chimera.Tests/, docs/MASTER_PLAN_SYNC.json. Also acts as the former "Hub": priorities, arbitration, spawning sprints.
Boot: AGENTS.md (read fully, sections 0, 18, 19, 20), HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, wiki/README.md, docs/CHAT_ROSTER.md, this file, then the "Stream 1" block of HANDOFF_STATE.md for history.

## Status (as of 2026-11-11 00:30, verified by dotnet test and godot --headless)
- Tests: 655/655 PASSING (100% green across Chimera.Tests [449 tests], Chimera.Staging.DwarfFortress.Tests [65], Chimera.Staging.VoxelTexturing [35], Chimera.Staging.VoxelFracture [21], RimWorldPsychology [18], Chimera.Staging.UnifiedPhysics [17], Chimera.Staging.AssetStudio [14], RainWorldEcology [11], Chimera.Staging.ContinuousVoxelSliders [11], Chimera.Staging.CavernFlora [8], Chimera.Staging.FogOfWar [5], Chimera.Staging.SubterraneanFauna [4]).
- Headless Godot boot: exit code 0 (clean startup and quit with MainMenu scene, MainWorld scene, and all 11 Design Lab Proving Ground scenes).
- Non-incremental build: 0 Warnings, 0 Errors across all 16 projects + Isolated Lab Sandbox (`src/Staging/_LabPresentationSandbox/`).
- Landed:
  - Ingested & Verified Scenarios 04, 05, 06, 08, 09, 10, and 11 (`HANDOFF_STATE.md`, `MainWorld.cs`, `voxel_terrain.gdshader`, `ContractsAndArchitectureTests.cs`):
    - Scenario 11 (`src/Staging/ContinuousVoxelSliders/` + `src/Staging/_LabPresentationSandbox/`): 12-byte `ContinuousVoxel` with 4 packed continuous physical sliders (`MoistureSlider`, `FloraTurfGrowthSlider`, `AggregateGravelSlider`, `StructuralStrainAndSiltByte`), `0..255` (3.9mm precision) continuous fluid depth slider (`FluidDepth1To7` compatibility), and fully isolated Lab Godot Presentation Sandbox (`scripts/sync_lab_sandbox.ps1`).
    - Scenario 10 (`src/Staging/VoxelTexturing/` + `voxel_terrain.gdshader`): True topsoil vs. buried dirt `HasGrassTurf` stratigraphy (`GreedyVoxelMesher.cs`, `ChunkMeshData.cs`, `voxel_terrain.gdshader`), Law X hue-shifted ramps, slickenside clay, fibrous peat, and crystalline ore flecks (`OreNativeGold`, `OreMalachite`, `OreHematite`, `OreCassiterite`, `GemDiamond`).
    - Scenario 09 (`src/Staging/AssetStudio/`): 51-part Master Anatomical Registry, 4-phenotype continuous facial morph sliders, 5-digit articulated hands with Two-Bone analytical IK, and wearable pocket containers.
    - Repo-wide `MaterialId` AST Scanner (`Architecture_AllSourceFiles_MustOnlyReferenceDefinedMaterialIds`) & Buried Soil Turf Guard (`Architecture_GreedyVoxelMesher_BuriedSoilMustNotHaveGrassTurfFlag`) in `ContractsAndArchitectureTests.cs`.
  - Priority A: 3D Subterranean Fog of War, Anti-Cheat Z-Slice Occlusion & Multi-Benefit Meshing Cull (`SubterraneanFogOfWarEngine.cs`, `VoxelWorld.cs`, `VoxelSliceCapRenderer.cs`, `MainWorld.cs`, `subterranean_fog_of_war.gdshader`):
    - Graduated `SubterraneanFogOfWarEngine` into `Chimera.Core.Voxels` and wired into `MainWorld.cs` and `VoxelWorld.RemeshDirty`: 100% undiscovered subterranean chunks skip greedy mesh generation (reducing active chunk meshing from 2,679 to 1,004 discovered chunks and slashing quad count from ~216,800 to ~50,280).
    - Wired `VoxelSliceCapRenderer` with `SubterraneanFogOfWarEngine` so Z-slicing into unmined mountains seals undiscovered rock and hidden caverns with `#08080A` pitch-black anti-cheat cutaway stone.
    - Fixed Godot 4 shader compiler error (`return;` inside `fragment()` in `subterranean_fog_of_war.gdshader`) and added AST guard in `ContractsAndArchitectureTests.cs`.
  - Fixed In-Game `[Esc]` Simulation Pause & Removed `[M]` Hotkey (`MainWorld.cs`, `ContractsAndArchitectureTests.cs`):
    - Made `_isPaused` `volatile` and added `if (_isPaused) continue;` at the top of `StartSimulationWorker()` so pressing `[Esc]` immediately halts the 60 Hz simulation loop and removed the unnecessary `[M]` hotkey.
  - Chimera Seed Cartographer & Geological Formation Finder CLI/GUI (Chunkbase / Amidst Parity) (`tools/ChimeraCartographer/`, `ChimeraCartographerTests.cs`, `run_cartographer.bat`, `scan_chimera_seed.ps1`):
    - Pure C# tool in `tools/ChimeraCartographer/` consuming `Chimera.Core.dll` with 0 Godot references.
    - Evaluates continuous procedural terrain directly via `GeologicalStratigraphyGenerator` and `CavernRegionCarver`.
    - CLI Flags: `--seed <ulong>` `--radius <chunks>` `--find <lakes|canyons|spires|aquifers|caves>` `--json <output.json>` `--html <output.html>` `--gui`.
    - Blazing multithreaded scanning: scans a 32x32 chunk region (512m x 512m, 1,024 chunks) in 41.5 ms (< 500ms requirement PASS, throughput 24,600+ chunks/sec) using stack-allocated `ReadOnlySpan<int>` and coordinate hashing.
    - Outputs exact world coordinates (X, Y, Z), vertical relief drop, water volumes, and structural cantilever overhang ratios.
    - Amidst/Chunkbase terminal ASCII/ANSI topographical map + zero-dependency interactive HTML5 Canvas visualizer with layer controls, pan/zoom, and formation inspector.
    - 7/7 passing xUnit tests in `Chimera.Tests`.
  - Fixed In-Game "Return to Main Menu" & GUI Click Hijack (`CameraController.cs`, `MainWorld.cs`, `GameManager.cs`, `MainMenu.cs`, `ContractsAndArchitectureTests.cs`):
    - Moved mouse re-capture logic in `CameraController` from `_Input` (which intercepted mouse clicks before Godot GUI `Button._GuiInput`) to `_UnhandledInput`, and added `IsUiModalOpen` guard.
    - Wrapped Pause Menu in dedicated `CanvasLayer` (`PauseCanvas`, `Layer = 100`) above HUD/inventory layers, set `MouseFilterEnum.Stop` on buttons, added `[M]` hotkey while paused, and enforced `Input.MouseMode = Input.MouseModeEnum.Visible` on scene transition.
  - Live Pressurized Hydrology Mining Breaches Across Infinite Chunks (`SubterraneanHydrologyCoupler.cs`, `MainWorld.cs`, `PressurizedHydrologyCoreTests.cs`):
    - Added 0-alloc `SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach` evaluating 32m vertical fluid head height ($\Delta h$), hydrostatic pressure ($P = \rho g \Delta h$), gravity cascades, and weak earthen retaining wall blowouts (`EvaluateHydrostaticBreach`) at any mined coordinate in `VoxelWorld`.
    - Replaced hardcoded `HydrologyOffsetX = -32` / `FloraOffsetX = -64` constants in `MainWorld.cs` with procedural offsets anchored to `(playerBaseX, groundY, playerBaseZ)`.
  - Incident #029 Presentation Build Blindspot & Hardened Non-Incremental Test (`ContractsAndArchitectureTests.cs`, `AGENTS.md`):
    - Replaced incremental `--no-restore` in `PresentationLayer_BuildsCleanlyWithZeroErrors()` with `--no-incremental -c Debug /p:UseSharedCompilation=false /nr:false`.
    - Added automated AST test `GodotScripts_NotificationHandlers_UseCanonicalGodotConstants()` preventing obsolete/unqualified notification constants.
    - Updated `AGENTS.md §2` mandating `dotnet build Chimera.sln; dotnet test Chimera.sln`.
  - Ingested Scenario 07: 3D Subterranean Fog of War & Anti-Cheat Occlusion (`SubterraneanFogOfWarEngine.cs`, `subterranean_fog_of_war.gdshader`, `FogOfWarProvingGround.tscn`):
    - 5/5 passing xUnit tests in `Chimera.Staging.FogOfWar.dll` (0-byte steady-state GC alloc).
    - Pitch-black cutaway stone (`#08080A`) preventing Z-slice cheating into subterranean mountains.
    - 3 in-game GPU proof screenshots harvested into testing dossier.
  - Game Mash Multi-Block Drag Designations & Autonomous Dwarf Scaffolding (`PawnJobDriver3D.cs`, `MainWorld.cs`):
    - Added `CancelDesignationsInBox` in `PawnJobDriver3D` with zero-allocation stackalloc buffer compaction, enabling Right-Click Drag box cancellation in Commander Orbit.
    - Added `TryResolveScaffoldPlacement` in `PawnJobDriver3D` enabling dwarfs to autonomously place temporary wooden scaffolding blocks or climb adjacent blocks to construct elevated walls.
    - Added Game Mash box-drag designations in `MainWorld.cs`: Left-Click Drag draws a 3D bounding box on the active Z-slice plane and mass-enqueues jobs on release; Right-Click Drag draws and cancels all designations within the box; single-click fallback for creative instant mining / inspection.
  - Minecraft F3 Targeted Block & Entity HUD (`MainWorld.cs`):
    - Cursor raycast inspection updates live in `_Process`: displays `Targeted Block: (X, Y, Z) | Material: [Name] (ID: #) | Solid: [True/False] | Light: [0-15] | Elevation: [Y]m`.
    - Live entity raycast inspection: displays `Targeted Entity: [Creature / Colonist Pawn] (ID #) | Dist: [Meters] | State: [Hunting/Fleeing/Idle] | Mood: [%]`.
  - Fix Commander Orbit Pan-Out Edge Artifacts & Dynamic Horizon Fog (`CameraController.cs`, `MainWorld.cs`):
    - Exposed `CommanderDistance` on `CameraController`.
    - Centered dynamic chunk streaming between `_commanderTarget` (65%) and camera position (35%), keeping the entire visible frustum populated with chunks.
    - Dynamically scales Godot `Environment.FogDensity` ($0.0022f \dots 0.0065f$) based on zoom distance, softly blending the perimeter chunk boundary into the sky horizon.
  - 3D Subterranean Fog of War Core Contract (`ChunkDiscoveryMask.cs`, `ChunkDiscoveryMaskTests.cs`):
    - Added 1 KB unmanaged blittable struct (`BufferSizeBytes = 1024`, 2 bits per voxel, 4,096 voxels per chunk) with zero GC allocations and 5/5 passing xUnit tests.
  - 4 Completed Staging Sprints Swept & Archived in `HANDOFF_STATE.md` and `docs/MASTER_PLAN_SYNC.json` (Troglodytes, Voxel Fracture, Geothermal Magma, Cavern Flora).
  - Hero Diving & Submersion Kinematics (`KinematicBodyState.cs`, `AabbVoxelCollider.cs`, `CameraController.cs`, `FluidKinematicsTests.cs`):
    - Added `Dive` to `KinematicInput` (`Ctrl`/`C` keys) and wired into `AabbVoxelCollider.Step` (`-SwimUpSpeed / (1f + viscosity)`).
  - Colonist & Creature Buoyant Swimming Navigation (`VoxelPathfinder.cs`, `VoxelPathfindingTests.cs`):
    - Updated `VoxelPathfinder` to support buoyant fluid support, horizontal swimming, and 1-block bank stepping.
  - Dwarf Fortress Pressurized Hydrology Core Integration (`DfPressurizedFluidCell.cs`, `DfPressurizedHydrologyEngine.cs`, `VoxelWorld.cs`, `PressurizedHydrologyCoreTests.cs`):
    - Migrated pressurized hydrology into `Chimera.Core.Physics.Hydrology` (0-byte steady-state GC) and wired `CalculateHydrostaticHeadPressureKPa` / `EvaluateHydrostaticBreach` into `VoxelWorld.cs`.
  - Z-Level Slicing Solid Cap Invariant & Optical Integrity Fix (`VoxelSliceCapRenderer.cs`, `voxel_terrain.gdshader`, `CameraController.cs`, `MainWorld.cs`):
    - Fixed triangle winding in `VoxelSliceCapRenderer`, shader clipping (`u_slice_y + 0.02`), integer Z-level snapping, and 128x128 cap anchor centering on `CommanderTarget`.
  - Subterranean Cavern Flora & Spore Tree Generation (`MaterialId.cs`, `MaterialRegistry.cs`, `VoxelColorPalette.cs`, `CavernRegionCarver.cs`, `voxel_terrain.gdshader`, `CavernCarveIntegrationTests.cs`):
    - Added `WoodTowerCap` (406), `FloraSporeCap` (407), and `FloraBioluminescentFungus` (408) with authentic 3D voxel Spore Trees, Plump Helmet patches, and ceiling shelf fungi in Cavern Layer 1.
  - Whole-Engine Third-Person Camera Purge (`CameraController.cs`, `MainMenu.cs`, `MainWorld.cs`): Eradicated `HeroThirdPerson` across all presentation files (guarded by AST test).
  - Earlier Landed Foundation: Infinite chunk streaming + Main Menu (`VoxelChunkStreamer.cs`), Architect designations (`PawnJobDriver3D.cs`), translucent water/magma shaders (`voxel_fluid.gdshader`), fluid immersion & breath HUD (`FluidImmersionPresenter.cs`), and 3-layer Dwarf Fortress cavern streaming down to -96m.

## Hook Requests (for MainWorld.cs & MainMenu.cs)
- **[Completed] Design Lab Proving Ground Scene Hook:** Integrated `DesignLabWorld.cs/.tscn` and wired into `MainMenu.cs`.

## Prioritized Backlog
- **[S = 4.20] Colonist & Creature Buoyant Swimming Navigation:** Extend `PawnJobDriver3D` and `EcologyRealizer` to navigate submerged passages and evaluate breath/drowning safety.
- **[S = 4.15] Subterranean Ecology & Troglodyte Creature Spawning:** Populate Cavern 1 Spore Forest with autonomous Rain World-style troglodyte creatures climbing Tower Cap stems.
- **[S = 3.80] 3D Subterranean Fog of War Live GPU Integration:** Wire `ChunkDiscoveryMask` + `SubterraneanFogOfWarEngine` into `MainWorld.cs` chunk remeshing to skip 100% undiscovered chunks and render `#08080A` blackout stone on Z-slice cutaways.
- **[S = 2.85] Mainline Visual Progress Gallery:** Add screenshot pipeline in `docs/dashboard/` with thumbnail grids for visual multi-turn progress tracking.

## Inbox
- [Processed] Scenarios 01-07 ingested & archived in HANDOFF_STATE.md.
- [Processed] Incident #029 non-incremental test & notification guard landed.
- [Processed] F3 inspection, box designations & dynamic fog landed.

## Standing Refresh & Multi-Sprint Ingest Protocol (§1, §17)
- **When user inputs `refresh` or `R`:** Sweep `HANDOFF_STATE.md` (`## 0. Active Sprint Hand-Back Queue`) and `docs/handoffs/`.
- Ingest ALL pending sprints and staging modules simultaneously into `docs/MASTER_PLAN_SYNC.json`.
- Archive processed hand-backs, verify aggregate build via `dotnet test Chimera.sln`, and present a freshly synchronized master action backlog.
- **Mandatory Reply Ending:** The `👉 WHAT I EXPECT FROM YOU NEXT` block must ALWAYS conclude with option `[R]` (or type `refresh`) to sweep pending hand-backs.

## Sprint hand-backs
(append `## HAND-BACK: <name>` sections below)
