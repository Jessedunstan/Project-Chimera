# 1 - COMMANDER (Mainline & Gameplay) - Handoff
Owns: src/Chimera.Core/, src/Chimera.Presentation.Godot/ (incl. MainWorld.cs), src/Chimera.Tests/, docs/MASTER_PLAN_SYNC.json. Also acts as the former "Hub": priorities, arbitration, spawning sprints.
Boot: AGENTS.md (read fully, sections 0, 18, 19, 20), HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, wiki/README.md, docs/CHAT_ROSTER.md, this file, then the "Stream 1" block of HANDOFF_STATE.md for history.

## Status (as of 2026-11-21, verified by dotnet test Chimera.sln)
- Tests: 100% PASSING across all 24 projects in Chimera.sln (713 tests in Chimera.Tests, 72 in DwarfFortress.Tests, 45 in VoxelTexturing, 24 in HypergraphGenetics, 23 in AssetStudio, 21 in VoxelFracture, 18 in RimWorldPsychology, 18 in ContinuousVoxelSliders, 17 in UnifiedPhysics, 17 in ProceduralInteriors, 14 in RainWorldEcology, 11 in MacroGeometry, 10 in GranularMechanics, 9 in CavernFlora, 8 in FluvialHydrology, 8 in ThermalThermodynamics, 8 in MicroSeismicAcoustics, 6 in MinecartRail, 5 in SubterraneanFauna, 5 in FogOfWar, 5 in DualContouring, 5 in AtmosphericWeather, 4 in SynopticHistomap, 3 in GeothermalGeyser). Total: 1,031 verified tests.
- Non-incremental build: 0 Errors across all 24 projects (`dotnet build Chimera.sln --no-incremental`).
- Rules Diet Compliance: `AGENTS.md` is 19,947 bytes (limit 20,480 bytes) and 109 lines (limit 120 lines).

## Completed This Shift
- **[Completed] Priority F — Physical In-World Dwarven Forge & Crafting Anvil Interaction (Law I, IV, VIII, IX & X):**
  - Created unmanaged `DwarvenForgeStation` struct in `Chimera.Core.Macro.Materials` with 0-byte steady-state GC allocation across 60Hz tick loops.
  - Placed physical in-world workstation blocks in Surface Colony Shelter: Heavy Iron Anvil (`MaterialId.MetalIron`), Sandstone Grindstone (`MaterialId.RockSandstone`), Basalt Forge Hearth (`MaterialId.RockBasalt`), and Heavy Bronze Quench Trough (`MaterialId.MetalBronze`).
  - Wired live physical metallurgy: Hearth heating (> 1,150K FCC austenite), anvil hammer striking with plastic deformation progress, water trough quenching (martensite 62 HRC + steam plume), and grindstone edge honing (tip area $45\text{mm}^2 \to 12\text{mm}^2$).
  - Left-clicking anvil with hammer strikes hot metal to forge blanks instead of mining the anvil.
  - Added 4 unit tests in `DwarvenForgeStationTests.cs` (713/713 green in `Chimera.Tests`).
  - Verified in-engine GPU proof screenshot `screenshot_forge_workstation.png` on RTX 3060 Ti Forward+ Vulkan.
- **[Completed] Priority E — Bi-directional Item Transfer & Inventory Chest Voxel Containers (Law I, IV, VIII & IX):**
  - Implemented `SimItemContainer.cs` in `Chimera.Core.Macro.Items` with 18-slot capacity, 200kg weight limit, transactional transfer (`TryTransferItem`), and 0-byte steady-state GC allocation.
  - Placed physical `MaterialId.WoodOak` Storage Crate block inside the Surface Colony shelter at `(ox + 1, oy + 1, oz + 3)`.
  - Authored `ContainerStorageMenu.cs` dual-grid tactile UI (Crate vs Hero Backpack) with single-click transfer, "Stow All", "Retrieve All", quality tints, and mouse-look release.
  - Wired in-world raycast interaction in `MainWorld.cs`: surfaces `[Right-Click Oak Storage Crate to Open Container (X/18 Slots)]` within 3.5m.
  - Added 6 unit tests in `SimItemContainerTests.cs` and established Scenario 24 dossier in `docs/dashboard/design_lab/testing/24_container_storage_and_item_transfer/`.
- **[Completed] Diluvian Downpour Presentation, Camera Trauma & Lethal Crush Force (Law I, III, VIII & XII):**
  - Resolved "Ghost Downpour" defect: `CreatureRenderProjector.ProjectEnvironment` now guarantees `PrecipitationType = Rain` and `RainIntensity = 1.0f` during `LethalDownpour` and `0.45f` during `WaterAccumulation`, eliminating calm-weather overrides.
  - Coupled `DirectionalLight3D` sunlight dimming (energy drops to 0.10f with ominous slate-gray tint) and dense atmospheric downpour fog (0.038f density, 18-24m visibility) in `MainWorld.cs`.
  - Added continuous polynomial camera trauma and screen shake (`CameraController.AddTrauma`) reacting to explosive downpour impact.
  - Implemented `VoxelWorld.IsUnderSolidRoof`: if the player avatar is unsheltered outdoors during `LethalDownpour`, they suffer severe camera shake, downward kinetic crush velocity (-14 m/s), and bodily blunt impact damage to Head and Torso via `PawnHealthSet.InflictDamage`.
  - Verified with 2 new unit tests in `CreatureRenderProjectionTests.cs` and `VoxelWorldTests.cs` (100% green).
- **[Completed] Ocean Basin Seabed Water Generation & Subterranean FoW Discovery (Law I, IV & V):**
  - Upgraded `GeologicalStratigraphyGenerator` to populate `MaterialId.LiquidWater` for natural ocean basins and lakes where `worldY > surfY` and `worldY <= SeaLevelY` (56m).
  - Eliminates dry air trenches under water planes, seamlessly uniting voxel fluid meshes with distant `HorizonTerrainSkirtRenderer`.
  - Ensured `SubterraneanFogOfWarEngine.SeedSurfaceVisibilityForChunk` reveals ocean columns down to `surfY - 1`, preventing floating ore pinnacles on un-meshed seabeds.
  - Verified with unit test `GeologicalStratigraphyGenerator_OceansFillWithLiquidWaterBelowSeaLevel`.
- **[Completed] Priority D — Autonomous Cartographic 2D Minimap & Colony Exploration Bitmask (Law I, IV, VIII & Incident #037):**
  - Landed `ColonyExplorationBitmask.cs` and `UnitVisionCircle` in `Chimera.Core.Voxels` (pure C#, 0 Godot references, 2 bits per cell, 16KB for 256x256 columns).
  - Implemented 0-byte steady-state GC allocation circular vision revealing (`RevealVisionCircle`), batch illumination (`RevealVisionCircles`), and active index caching for demoting to explored fog (`DemoteActiveToExplored`).
  - Upgraded `MiniMapElevationSampler.cs` to integrate `ColonyExplorationBitmask`: unmapped terrain columns display static fog shroud and chunk grid lines, explored memory columns display dimmed historical terrain, and active vision circles display crisp full-luminance biomes.
  - Upgraded `MiniMapHudNode2D.cs`: added unit vision circle rings, colonist pawn radar blips (emerald dot with 'P'), torch blips (amber dot with 'T'), keybinding toggle ([C] toggles Colony Vision overlay), and updated tactical footer.
  - Fully wired into `MainWorld.cs` across 60Hz ticks for player hero avatar (16m sight) and colonist pawn 201 (14m sight).
  - Added 8 unit tests in `ColonyExplorationBitmaskTests.cs` (100% passing, 0-byte steady-state GC allocation verified across 500 demotions).
  - In-engine GPU proof captured on RTX 3060 Ti Forward+ (`screenshot_minimap_hud.png`) showing pawn vision circle, static fog, and tactical radar telemetry.
- **[Completed] Priority B — Automated Local Vision Critic & 4-Waypoint Camera Patrol on MainWorld (Law VI & XII):**
  - Stepped hardware camera tour across Surface Colony, Cavern Layer 1, Magma Caldera, and Necromancer Spire, capturing 5 high-resolution proof frames in `docs/dashboard/design_lab/testing/phase9_living_history/`.
  - Executed automated vision critic pipeline `scripts/patrol_moondream_vision_critic.ps1` evaluating all 5 images with 100% PASS and exported `vision_critic_report.json`.
- **[Completed] Priority C — Subterranean Troglodyte Wildlife Spawning & Behavioral Kinematics in MainWorld.cs (Law I, IV, IX & XI):**
  - Fully integrated `TroglodyteKinematics.StepTick` and unmanaged 64-byte `TroglodyteState` into `MainWorld.cs` Cavern Layer 1 Spore Forest.
  - Linked Tower Cap groves with cached `CanopyTopY` and `TrunkBase` for seamless arboreal stem climbing, canopy nesting, and floor descending.
  - Coupled subterranean fluid detection to drive Archimedes water swimming and bank-climbing traction.
  - Implemented dynamic behavioral limb articulation (gripping climbing pose, cyclic swimming breaststrokes, relaxed breathing canopy sway, locomotion strides).
  - Added right-click Tribal Barter prompt with troglodytes within 4m.
- **[Completed] Priority A — Tactile Block Selection Highlight, Progressive Crack Stages & Hero First-Person Arm in MainWorld.cs (Law I, IV, VIII, IX & X):**
  - Fully wired `HeroFirstPersonArmNode3D`, `MiningOverlayNode3D`, and `voxel_damage_crack.gdshader` into `MainWorld.cs`.
  - Embodied first-person viewmodel arm with micro-voxel knuckle fist, tool canted grip (35°-45°), locomotion bobbing, and no-clip depth isolation.
  - Progressive 10-stage damage cracking with sub-surface optical parallax, anti-bleed face masking (`CalculateExposedFacesMask`), and Z-slice discard (`u_slice_y`).
  - Dynamic physics strike results via `UniversalKineticStrikerEngine` contact shear against `MaterialRegistry` shear yields for deflection, chipping, or shattering.
  - Tactile acoustic strike synthesizer ($c = \sqrt{E / \rho}$) and directional rock chip spall particles active.
- **[Completed] Older Shift Milestones:** Fully archived in `HANDOFF_STATE.md` (Minecraft-scale occlusion, Phase 9 diplomacy radar, 3D elevation chunk streaming, Scenario 22 synoptic histomap, and tactile mining overlay).

## Prioritized Backlog
- **[Completed] Priority A — Tactile Block Mining Feedback & Progressive Crack Stages** (Landed in MainWorld.cs)
- **[Completed] Priority B — Automated Local Vision Critic & 4-Waypoint Camera Tour** (Landed with 5 GPU proof captures)
- **[Completed] Priority C — Subterranean Troglodyte Wildlife Kinematics & Tribal Barter** (Landed in MainWorld.cs)
- **[Completed] Priority D — Autonomous Cartographic 2D Minimap & Colony Exploration Bitmask** (Landed with 0-byte GC bitmask and radar overlay)
- **[Completed] Priority E — Bi-directional Item Transfer & Inventory Chest Voxel Containers** (Landed in MainWorld.cs & Scenario 24 dossier)
- **[Completed] Priority F — Physical In-World Dwarven Forge & Crafting Anvil Interaction** (Landed in MainWorld.cs & Scenario 14 proof)
- **[S = 4.20] Priority G — In-World Ore Smelting Blast Furnace & Mold Casting:** Add physical blast furnace crucible to melt excavated raw hematite/malachite ores into liquid metals and pour cast ingots directly into in-world molds.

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
