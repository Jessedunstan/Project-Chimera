# 1 - COMMANDER (Mainline & Gameplay) - Handoff
Owns: src/Chimera.Core/, src/Chimera.Presentation.Godot/ (incl. MainWorld.cs), src/Chimera.Tests/, docs/MASTER_PLAN_SYNC.json. Also acts as the former "Hub": priorities, arbitration, spawning sprints.
Boot: AGENTS.md (read fully, sections 0, 18, 19, 20), HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, wiki/README.md, docs/CHAT_ROSTER.md, this file, then the "Stream 1" block of HANDOFF_STATE.md for history.

## Status (as of 2026-11-22, verified by dotnet test Chimera.sln)
- Tests: 100% PASSING across all 24 projects in Chimera.sln (721 tests in Chimera.Tests, 72 in DwarfFortress.Tests, 45 in VoxelTexturing, 24 in HypergraphGenetics, 23 in AssetStudio, 21 in VoxelFracture, 18 in RimWorldPsychology, 18 in ContinuousVoxelSliders, 17 in UnifiedPhysics, 17 in ProceduralInteriors, 14 in RainWorldEcology, 11 in MacroGeometry, 10 in GranularMechanics, 9 in CavernFlora, 8 in FluvialHydrology, 8 in ThermalThermodynamics, 8 in MicroSeismicAcoustics, 6 in MinecartRail, 5 in SubterraneanFauna, 5 in FogOfWar, 5 in DualContouring, 5 in AtmosphericWeather, 4 in SynopticHistomap, 3 in GeothermalGeyser). Total: 1,039 verified tests.
- Non-incremental build: 0 Errors across all 24 projects (`dotnet build Chimera.sln --no-incremental`).
- Rules Diet Compliance: `AGENTS.md` is 19,947 bytes (limit 20,480 bytes) and 115 lines (limit 120 lines).

## Completed This Shift
- **[Completed] Priority J — Cavern Layer 2 Sunken Sea Aquatic Predator AI (Giant Axolotl / Cave Olm) (Law I, IV, IX & XI):**
  - Created unmanaged `SunkenSeaAquaticPredator` struct in `Chimera.Core.Ecology` (0-byte steady-state GC alloc across 60Hz ticks).
  - Built 4-chunk segmented body chain (`SegmentedBodyChunk3D`) with anguilliform undulation and Verlet distance constraint relaxation.
  - Implemented lateral-line hydrodynamic pressure & ripple sensing detecting submerged prey within 24m.
  - Behavioral states: `CruisingSubmerged` -> `LateralLineStalking` -> `PredatoryLunge` with 2.8x propulsion surge.
  - Wired into `MainWorld.cs` Cavern Layer 2 Sunken Sea ecosystem and HUD zone telemetry.
  - Added 3 unit tests in `SunkenSeaAquaticPredatorTests.cs` (0-byte GC alloc verified over 1,000 discrete ticks).
- **[Completed] Priority I — Archimedes Screw Pump Hydraulic Fluid Lifting in MainWorld.cs (Law I, IV & VIII):**
  - Coupled `DfMechanicalPowerGrid.StepScrewPumps` to the 10Hz subterranean hydrology step in `MainWorld.cs`.
  - Configured intake canal coordinates and filled canal with water; screw pump lifts fluid +1 vertical elevation tier (+1Y) into elevated aqueduct trough.
  - Added targeting raycast and reticle telemetry for the Archimedes screw pump (`[Status: Operational / Powered (Lifting +1Y)]`).
- **[Completed] Priority G — In-World Ore Smelting Blast Furnace & Mold Casting (Law I, IV, VIII, IX & X):**
  - Landed unmanaged `DwarvenBlastFurnaceStation` in `Chimera.Core.Macro.Materials` (0-byte steady-state GC alloc across 60Hz ticks).
  - Anchored physical workstation blocks in Surface Colony Shelter: Crucible Stack (`MaterialId.RockObsidian`), Leather Bellows, Tap-Hole, and Sand Ingot Mold Bed (`MaterialId.SoilSand`).
  - Implemented thermodynamic smelting kinetics: hopper charging (12kg hematite, 6kg coal, 4kg limestone flux), bellows oxygen blast ($1,450\text{K} \to 1,850\text{K}$), flux calcination/slag separation, and decarburization to crucible steel ($0.4\%-1.8\%$ C).
  - Tapping drains liquid calcium silicate slag and pours cast steel ingots into sand molds for harvest.
  - Forward+ Vulkan proof captured (`screenshot_smelting_blast_furnace.png`).
- **[Completed] Priority H — In-World Dwarven Minecart Mounting & Kinetic Riding (Law I, IV, VIII & IX):**
  - Added `IsHeroRiding`, `GetCartWorldPosition()`, `GetCartVelocity()`, `PushCart()`, `ToggleRideState()`, and `IsTargetingMinecart()` in `MechanicalAndMinecartPresenter.cs`.
  - Wired into `MainWorld.cs`: right-clicking the minecart toggles mounting/dismounting, locking the hero avatar's kinematic body inside the minecart along the 60Hz track circuit.
  - Player controls: [W] provides forward acceleration impulse, [S] brakes, and [Space]/[Shift] dismounts adjacent to the track. Reticle telemetry surfaces `[Right-Click to Mount & Ride]` and live `Riding Minecart (X.X m/s) [Space/Shift to Dismount]`.
- **[Completed] Priority F — Physical In-World Dwarven Forge & Crafting Anvil Interaction (Law I, IV, VIII, IX & X):**
  - Created unmanaged `DwarvenForgeStation` struct in `Chimera.Core.Macro.Materials` with 0-byte steady-state GC allocation across 60Hz tick loops.
  - Placed physical in-world workstation blocks in Surface Colony Shelter: Heavy Iron Anvil, Sandstone Grindstone, Basalt Forge Hearth, and Heavy Bronze Quench Trough.
  - Live metallurgy: Hearth heating (> 1,150K FCC austenite), anvil hammer striking, water trough quenching (martensite 62 HRC), and grindstone edge honing (tip area $45\text{mm}^2 \to 12\text{mm}^2$). Verified in `screenshot_forge_workstation.png`.
- **[Completed] Priority E — Bi-directional Item Transfer & Inventory Chest Voxel Containers (Law I, IV, VIII & IX):**
  - Implemented `SimItemContainer.cs` in `Chimera.Core.Macro.Items` with 18-slot capacity, 200kg weight limit, transactional transfer (`TryTransferItem`), and 0-byte steady-state GC allocation.
  - Placed physical Oak Wood Storage Crate block inside shelter. Dual-grid tactile UI in `ContainerStorageMenu.cs`.
- **[Completed] Diluvian Downpour Presentation, Camera Trauma & Lethal Crush Force (Law I, III, VIII & XII):**
  - Resolved "Ghost Downpour" defect: `CreatureRenderProjector.ProjectEnvironment` guarantees storm precipitation during `LethalDownpour` and `WaterAccumulation`.
  - Coupled `DirectionalLight3D` dimming, dense downpour fog, camera trauma/shake, and outdoor crush damage via `VoxelWorld.IsUnderSolidRoof`.
- **[Completed] Ocean Basin Seabed Water Generation & Subterranean FoW Discovery (Law I, IV & V):**
  - Populated `MaterialId.LiquidWater` below sea level (56m) in `GeologicalStratigraphyGenerator`, eliminating dry air trenches under water planes.
- **[Completed] Archived Priorities A–D:** Tactile block damage cracking, automated vision critic 4-waypoint patrol, subterranean troglodyte climbing/swimming kinematics, and 2D colony exploration bitmap minimap are fully verified and archived in `HANDOFF_STATE.md`.
- **[Completed] Older Shift Milestones:** Fully archived in `HANDOFF_STATE.md` (Minecraft-scale occlusion, Phase 9 diplomacy radar, 3D elevation chunk streaming, Scenario 22 synoptic histomap, and tactile mining overlay).

## Prioritized Backlog
- **[Completed] Priority A — Tactile Block Mining Feedback & Progressive Crack Stages** (Landed in MainWorld.cs)
- **[Completed] Priority B — Automated Local Vision Critic & 4-Waypoint Camera Tour** (Landed with 5 GPU proof captures)
- **[Completed] Priority C — Subterranean Troglodyte Wildlife Kinematics & Tribal Barter** (Landed in MainWorld.cs)
- **[Completed] Priority D — Autonomous Cartographic 2D Minimap & Colony Exploration Bitmask** (Landed with 0-byte GC bitmask and radar overlay)
- **[Completed] Priority E — Bi-directional Item Transfer & Inventory Chest Voxel Containers** (Landed in MainWorld.cs & Scenario 24 dossier)
- **[Completed] Priority F — Physical In-World Dwarven Forge & Crafting Anvil Interaction** (Landed in MainWorld.cs & Scenario 14 proof)
- **[Completed] Priority G — In-World Ore Smelting Blast Furnace & Mold Casting** (Landed in MainWorld.cs & Scenario 16 proof)
- **[S = 4.35] Priority H — Subterranean Cavern Flora Harvesting & Physical Alembic Brewing:** In-world harvesting of Plump Helmet fungi and Cave Wheat crops with distillation at the Runic Alembic into Dwarven Ale and restorative tinctures.

## Inbox
- [Processed] Continuous Voxel Sliders, Locomotion Friction & Mud Drag landed in `UnifiedHumanoidLocomotionEngine.cs` and `VoxelPathfinder.cs`.
- [Processed] DwarfAssociativeMemory perceptron landed in `Chimera.Core.Micro.Mental`.
- [Processed] Discrete-to-Continuous Slider Refactors landed across RainWorld and RimWorld engines.
- [Processed] MultiSpeciesGenome, PleiotropicCouplingTensor, and Scenario 21 landed in `Chimera.Staging.HypergraphGenetics`.
- [Processed] Cumulative plant pharmacokinetics and atavistic junk DNA un-silencing engine landed in `Chimera.Core`.
- [Processed] Automated Git post-commit hardcoding auditor hook operational.

## Standing Refresh & Multi-Sprint Ingest Protocol (§1, §17)
- **When user inputs `refresh` or `R`:** Sweep `HANDOFF_STATE.md` (`## 0. Active Sprint Hand-Back Queue`) and `docs/handoffs/`.
- Ingest ALL pending sprints and staging modules simultaneously into `docs/MASTER_PLAN_SYNC.json`.
- Archive processed hand-backs, verify aggregate build via `dotnet test Chimera.sln`, and present a freshly synchronized master action backlog.
- **Mandatory Reply Ending:** The `👉 WHAT I EXPECT FROM YOU NEXT` block must ALWAYS conclude with option `[R]` (or type `refresh`) to sweep pending hand-backs.
