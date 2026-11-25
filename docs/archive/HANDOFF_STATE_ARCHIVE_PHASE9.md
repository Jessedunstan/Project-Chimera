# Project Chimera - Current Handoff State

**Current Date / Session:** Living Wiki & Multi-Agent Checkpoint System Established  
**Engine Baseline:** Godot 4.7.2 Mono (.NET C#) + Pure C# Core (.NET 8.0)  
**Current Phase:** Phase 7 Underway (Realized Creatures, Shelter Bunker Presentation, Rain Hazard Cycle Live in Godot)  
**Wiki Status:** Fully initialized living wiki in `wiki/` with master block diagram, waterfall charts, and PRD in `docs/PRD_WIKI_SYSTEM.md`.

---

## 0. Active Sprint Hand-Back Queue & Strategic Directives (File-Backed Bus)

*Queue Status: Idle. All active sprint hand-backs have been swept, audited, and ingested into mainline (1,046 / 1,046 tests green).*

---

## 1. Completed & Archived Sprints (Ingested by Commander)

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Frontier Sprint 7 (Scenario 33): Minecart Cable Hoist, Incline Winch & Emergency Arresting Dog Physics`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Frontiers & Deep-Sim)`
- **Staging Directory:** `src/Staging/MinecartCableHoist/`
- **Showcase Dossier:** `docs/dashboard/design_lab/testing/33_minecart_cable_hoist_and_winch_physics/`
- **Verification Summary:**
  1. **Dynamic Cable Tension & Elastic Stretch:** Unmanaged structs (`CableHoistDescriptor` 32B, `CableHoistRuntimeState` 44B, `CableHoistTickTelemetry` 20B) evaluating $T = M_{\text{net}}(g\sin\theta + a) + F_{\text{fric}}$ and Hookean stretch $\Delta L = \frac{TL}{AE}$.
  2. **Tensile Yield Snapping & Runaway Physics:** Simulates snap when $T \ge T_{\text{yield}}$ with runaway downhill acceleration ($a = g(\sin\theta - \mu\cos\theta)$).
  3. **Emergency Mechanical Arresting Dogs:** Deploys spring-loaded ratchet dogs exerting 18,000 N counter-force to halt runaway minecarts safely on steep 45° inclines.
  4. **100% Green Tests:** 5/5 tests passing in `MinecartCableHoistTests.cs` (0-byte steady-state GC alloc).

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Frontier Sprint 8 (Scenario 34): Stochastic Cavern Acoustic Raytracer & Binaural Audio Profile`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Frontiers & Deep-Sim)`
- **Staging Directory:** `src/Staging/GpuCavernAcoustics/`
- **Showcase Dossier:** `docs/dashboard/design_lab/testing/34_stochastic_cavern_acoustic_raytracer/`
- **Verification Summary:**
  1. **Deterministic Fibonacci Sphere Rays (Law V):** Generates uniform acoustic rays via trigonometric bitboard spiral, avoiding magic lookup tables.
  2. **Monte Carlo Cavern Reflection & Boundary Absorption:** Traces 3D specular bounces against geological boundaries (granite $\alpha = 0.05$) with atmospheric damping.
  3. **Woodworth-Schlosser Binaural Profiling:** Derives ITD ($\pm 0.7\text{ms}$), ILD ear gains, dominant azimuth angle, and early-to-late clarity ratio ($C_{80}\text{ dB}$) for presentation audio bus.
  4. **100% Green Tests:** 4/4 tests passing in `GpuCavernAcousticsTests.cs` (0-byte steady-state GC alloc).

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Frontier Sprint 5 (Scenario 31): Multi-Level Vertical Shaft Portal Navigation & Transit Dynamics`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Frontiers & Deep-Sim)`
- **Staging Directory:** `src/Staging/VerticalShaftNavigation/`
- **Showcase Dossier:** `docs/dashboard/design_lab/testing/31_multi_level_vertical_shaft_portal_navigation/`
- **Verification Summary:**
  1. **Two-Tier Vertical Portal Routing (Take-Two US11684855B2):** Evaluates multi-level vertical transit apertures connecting surface to deep cavern layers in <0.05ms with 0-byte steady-state GC allocation.
  2. **Hydrodynamic Gravity Chute & Water Cushion:** Resolves freefall kinematics ($v = \sqrt{2gh}, t = \sqrt{2h/g}$) with safe water cushion deceleration ($d \ge 2\text{m}, a \le 4.5\text{g}$). Enforces strict downward unidirectional travel.
  3. **Metabolic Incline & Ladder Energetics:** Derives continuous climbing work and stair pitch traversal.
  4. **100% Green Tests:** 7/7 tests passing in `VerticalShaftNavigationTests.cs`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Frontier Sprint 6 (Scenario 32): Continuous Cavern Reverberation & RT60 Impulse Profiling`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Frontiers & Deep-Sim)`
- **Staging Directory:** `src/Staging/CavernAcousticReverb/`
- **Showcase Dossier:** `docs/dashboard/design_lab/testing/32_cavern_acoustic_reverberation_and_rt60/`
- **Verification Summary:**
  1. **Continuous Sabine & Eyring RT60 Profiling:** Evaluates chamber reverberation decay time (0.08s to 12.0s) directly from discrete 3D voxel volume and surface absorption coefficients with 0 GC delta.
  2. **Early Reflection Delay & HF Damping:** Derives initial time delay gap (ITDG ms) and low-pass filter cutoff based on temperature-dependent speed of sound.
  3. **100% Green Tests:** 4/4 tests passing in `CavernReverbTests.cs`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Priority H: Subterranean Cavern Flora Harvesting & Physical Alembic Brewing`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Commander Autonomous Relay Checkpoint (100% Green / 1,046 Tests across all 24 projects)
- **Summary of Verification & Breakthroughs:**
  1. **DwarvenAlembicStation In-World Architecture (Law I, IV & VIII):** Pure C# unmanaged blittable workstation struct in `Chimera.Core.Macro.Materials` anchoring Copper Alembic Retort (`RetortX, RetortY, RetortZ`), Granite Condenser Coil (`CondenserX, CondenserY, CondenserZ`), Oak Fermentation Aging Cask (`FermentVatX, FermentVatY, FermentVatZ`), and Obsidian Runic Heat Hearth (`HearthX, HearthY, HearthZ`) into discrete shelter voxels with 0-byte steady-state GC allocation.
  2. **Subterranean Cavern Flora & Planter Beds (Law IV, IX & XI):** Registered `MaterialId.FloraCaveWheat` (409) in `MaterialRegistry` and `VoxelColorPalette`. Constructed attached Western Brewery & Herbarium Annex in `VoxelShelterBuilder.cs` with arable mud silt beds (`MudSiltDepth.ArableSporeSoil`) populated with living `FloraPlumpHelmet` and `FloraCaveWheat` crops.
  3. **Tactile In-World Controls & 1:1 Seed Conservation Invariant (Law VIII, IX & XI):** Left-clicking crops harvests them, stashing physical `PlumpHelmetMushroom` and `CaveWheatSheaf` items directly into `_heroBackpack`. Right-clicking Alembic components loads mash, stokes runic hearth ($10,400^\circ\text{U}$), and draws flagons of `HeartyDwarvenAle` or vials of `CinderTincture` while strictly preserving and returning crop seeds/spores 1:1.
  4. **Hardware Eye-Verification (Law XII):** Forward+ Vulkan proof captured and eye-verified on RTX 3060 Ti ([screenshot_alembic_brewing.png](file:///c:/Users/para-/Documents/antigravity/Project%20Chimera/docs/dashboard/design_lab/testing/runic_alchemy/screenshot_alembic_brewing.png), 1,018,718 bytes), confirming first-person viewmodel, glowing purple crop beds, and live telemetry.
  5. **100% Green Solution Tests:** 1,046 tests passing across all 24 projects in `Chimera.sln` (5 new tests in `DwarvenAlembicStationTests.cs`), 0 build errors, and 5/5 passed in `audit_tactile_and_transcript_skills.ps1`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Decommission & Purge Legacy Synthetic Labs; Enforce Single-Seed Authentic Test Engine (Seed 3249654f4f44954)`
- **Origin Chat:** `2 - TEST & R&D (Single-Seed Proving Grounds)`
- **Ingested In:** Commander Autonomous Multi-Sprint Ingest Sweep (1,046 / 1,046 Tests Green)
- **Summary of Verification & Breakthroughs:**
  1. **Purged All 22 Legacy Scene Scripts:** Deleted all synthetic proving grounds in `src/Chimera.Presentation.Godot/Scripts/Scenes/` (including `TroglodyteProvingGround.cs` with `Math.Abs(x) == 16` synthetic box, `InfiniteSeedLabWorld.cs`, `DesignLabWorld.cs`, `FogOfWarProvingGround.cs`, etc.).
  2. **Purged All 20 Legacy `.tscn` Files:** Cleaned `src/Chimera.Presentation.Godot/Scenes/` down to strictly canonical production scenes: `MainMenu.tscn` and `World.tscn` (`MainWorld.cs`).
  3. **Purged Orphaned Staging Subproject:** Deleted `src/Staging/_LabPresentationSandbox/` (`Chimera.LabSandbox.csproj`, duplicate shaders, redundant scripts).
  4. **Purged 44 Dead Root Batch Launchers:** Removed all root `Launch_DesignLab_Scenario_*.bat`, `Launch_Asset_Gallery_Viewer.bat`, etc., keeping canonical runners: `run_game.bat`, `open_editor.bat`, and `TESTS\Launch_TestGame_Seed_3249654f4f44954.bat`.
  5. **Updated Main Engine & Protocol Router:**
     - `GameManager.cs`: `LaunchScenario` now directly invokes `LaunchWorld` on Seed `0x03249654F4F44954` (`3249654f4f44954`).
     - `scripts/chimera_protocol_handler.bat`: Routed all scenario launches directly to `TESTS\Launch_TestGame_Seed_3249654f4f44954.bat`.
  6. **Automated Architectural Test Gate (Gates Over Guidelines):**
     - Updated `src/Chimera.Tests/ContractsAndArchitectureTests.cs` with `Architecture_SyntheticProvingGrounds_AreDecommissioned_AndAuthenticSingleSeedStandardEnforced` asserting zero synthetic scenes, zero sandbox directories, presence of canonical test runner, and procedural world generation on `MainWorld.cs`.
     - Updated Law XII and Viewmodel/Kinetic Striker tests to assert production fidelity on `VoxelWorldPresentation.cs` and `MainWorld.cs`.
  7. **Full Solution Test Pass:** `dotnet build Chimera.sln` (0 errors), `dotnet test Chimera.sln` (100% green across all 24 projects).
  8. **Headless Engine Verification:** Godot headless execution confirmed clean zero-crash exit on `--seed 3249654f4f44954`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Priority G: In-World Ore Smelting Blast Furnace & Mold Casting`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 29 Commander Autonomous Relay Checkpoint (100% Green / 1,036 Tests across all 24 projects)
- **Summary of Verification & Breakthroughs:**
  1. **DwarvenBlastFurnaceStation In-World Architecture (Law I, IV & VIII):** Pure C# unmanaged workstation struct anchoring Blast Furnace Crucible Stack (`CrucibleX, CrucibleY, CrucibleZ`), Leather Bellows (`BellowsX, BellowsY, BellowsZ`), Tap-Hole (`TapHoleX, TapHoleY, TapHoleZ`), and Sand Ingot Mold Bed (`MoldBedX, MoldBedY, MoldBedZ`) into discrete shelter voxels.
  2. **Embodied Thermodynamics & Continuous Smelting Kinetics (Law I, IX & XI):** Wraps `SmeltingThermodynamicsEngine` across 60Hz discrete ticks:
     - Hopper charging with hematite ore (`MaterialId.OreHematite`), bituminous coal fuel, and limestone flux (`MaterialId.RockLimestone`).
     - Leather bellows pumping forcing oxygen blast and boosting temperatures ($1,450\text{K} \to 1,850\text{K}$).
     - High-temperature flux calcination ($\text{CaCO}_3 \to \text{CaO} + \text{CO}_2$), gangue reaction, and slag separation ($\text{CaSiO}_3$).
     - Smelting of raw iron into liquid pig iron with continuous decarburization to crucible steel ($0.4\%-1.8\%$ C).
     - Slag tapping draining liquid calcium silicate, and metal tapping pouring liquid metal into sand ingot molds.
  3. **MainWorld First-Person Controls & Hardware Eye-Verification (Law XII):** Contextual telemetry for crucible, bellows, tap-hole, and mold bed. Right-click actions for loading, pumping blast, tapping slag/metal, and harvesting cast ingots. Captured in-engine Forward+ Vulkan proof [screenshot_smelting_blast_furnace.png](file:///c:/Users/para-/Documents/antigravity/Project%20Chimera/docs/dashboard/design_lab/testing/16_dwarven_foundry/screenshot_smelting_blast_furnace.png) verifying live telemetry, chat notifications, hotbar inventory, and first-person tool rigging.
  4. **100% Green Solution Tests:** 1,036 tests passing across all 24 projects in `Chimera.sln` (5 new tests in `SmeltingThermodynamicsEngineTests`), 0 build errors, and 5/5 passed in `audit_tactile_and_transcript_skills.ps1`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Priority F: Physical In-World Dwarven Forge & Crafting Anvil Interaction`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 28 Commander Autonomous Relay Checkpoint (100% Green / 1,031 Tests across all 24 projects)
- **Summary of Verification & Breakthroughs:**
  1. **DwarvenForgeStation In-World Architecture (Law I, IV & VIII):** Pure C# unmanaged workstation struct anchoring Heavy Iron Anvil (`MaterialId.MetalIron`), Sandstone Grindstone (`MaterialId.RockSandstone`), Basalt Forge Hearth (`MaterialId.RockBasalt`), and Heavy Bronze Quenching Trough (`MaterialId.MetalBronze`) into discrete shelter voxels.
  2. **Embodied Metallurgy & Striker Shaping (Law IX & X):** Replaces abstract crafting menus with physical in-world physics:
     - Heat raw steel ingot in Forge Hearth to FCC austenite (> 1,150K).
     - Deliver hammer strikes on Iron Anvil via `UniversalKineticStrikerEngine` contact shear stress, shaping malleable steel into blanks (cold strikes rebound/deflect).
     - Submerge in water trough for rapid martensitic hardening (62 HRC) and vaporized steam plumes.
     - Hone on Sandstone Grindstone, concentrating tip contact area ($45\text{mm}^2 \to 12\text{mm}^2$) and boosting sharpness ratio to 1.85 with mass conservation.
  3. **MainWorld First-Person Controls & Hardware Eye-Verification (Law XII):** Left-click hammer strikes trigger forge shaping without breaking the anvil block. Captured in-engine Forward+ Vulkan proof [screenshot_forge_workstation.png](file:///c:/Users/para-/Documents/antigravity/Project%20Chimera/docs/dashboard/design_lab/testing/14_dwarven_forge/screenshot_forge_workstation.png) verifying live telemetry, chat log, and first-person tool swing.
  4. **100% Green Solution Tests:** 1,031 tests passing across all 24 projects in `Chimera.sln` (4 new tests in `DwarvenForgeStationTests`), 0 build errors, and 5/5 passed in `audit_tactile_and_transcript_skills.ps1`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Priority E: Bi-directional Item Transfer & Inventory Chest Voxel Containers`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 27 Commander Autonomous Relay Checkpoint (100% Green / 1,027 Tests across all 24 projects)
- **Summary of Verification & Breakthroughs:**
  1. **SimItemContainer In-World Crate Storage (Law I & IV):** Pure C# unmanaged item container supporting both in-world voxel anchoring (`MaterialId.WoodOak` at southwest shelter interior `(ox + 1, oy + 1, oz + 3)`) and mobile carriers (`Backpack`). Enforces volume capacities (18 slots), weight limits (200kg), and atomic transactional transfer (`TryTransferItem`) with 0 steady-state heap allocations. Added `ItemSpatialLocationKind.StoredInWorldContainer`.
  2. **Dual-Grid ContainerStorageMenu UI (Law VIII & IX):** Tactile presentation menu displaying Colony Oak Storage Crate (18 slots) above Hero Backpack (18 slots) with single-click transfer, "Stow All", "Retrieve All", mass/slot capacity meters, quality color tinting, and camera mouse-look pause.
  3. **In-World Raycast Targeting:** Direct raycast detection against storage crate within 3.5m range surfaces HUD prompt `[Right-Click Oak Storage Crate to Open Container (X/18 Slots)]`; right-clicking opens the dual container menu.
  4. **Scenario 24 Proving Ground Dossier:** Established `docs/dashboard/design_lab/testing/24_container_storage_and_item_transfer/` with complete specification, environment JSON, thumbnail, and hardware screenshot proof.
  5. **100% Green Solution Tests:** Verified 1,027 tests passing across all 24 projects in `Chimera.sln` with 0 failures, and 5/5 stages passed in `scripts/audit_tactile_and_transcript_skills.ps1`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Priority A, B, C & D Autonomous Relay: Tactile Mining, Troglodytes, Vision Critic & Cartographic Minimap`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 26 Commander Autonomous Relay Checkpoint (100% Green / 1,018 Tests across all 24 projects)
- **Summary of Verification & Breakthroughs:**
  1. **Priority A (Tactile Mining & Progressive Voronoi Cracks):** Wired `HeroFirstPersonArmNode3D`, `MiningOverlayNode3D`, and `voxel_damage_crack.gdshader` into `MainWorld.cs`. Added physics-driven deflection (`Deflected`), chipping (`PlasticDeformation`), or block destruction (`Shattered`) based on `UniversalKineticStrikerEngine` contact shear stress vs `MaterialRegistry` shear yields, with directional spall particles and acoustic synthesis ($c = \sqrt{E/\rho}$).
  2. **Priority C (Subterranean Troglodyte Wildlife Kinematics):** Integrated `TroglodyteKinematics.StepTick` across 60Hz discrete ticks in `MainWorld.cs`. Connected Tower Cap groves with cached `CanopyTopY` and `TrunkBase` for stem climbing, canopy nesting, and descending. Added Archimedes fluid swimming and bank-climbing traction, dynamic behavioral limb articulation, and right-click Tribal Barter prompt with troglodytes within 4m.
  3. **Priority B (Automated Local Vision Critic & 4-Waypoint Tour):** Captured 5 high-resolution proof frames on NVIDIA GeForce RTX 3060 Ti Forward+ Vulkan across Surface Colony, Cavern Layer 1, Magma Caldera, and Necromancer Spire. Executed `scripts/patrol_moondream_vision_critic.ps1` evaluating all 5 images with 100% PASS and exported `vision_critic_report.json`.
  4. **Priority D (Autonomous Cartographic 2D Minimap & Colony Exploration Bitmask):** Formulated unmanaged `ColonyExplorationBitmask` and `UnitVisionCircle` in `Chimera.Core.Voxels` (2 bits per cell, 16KB for 256x256 columns, 0-byte steady-state GC allocation). Upgraded `MiniMapElevationSampler.cs` to apply static fog shrouds to unmapped terrain columns, dimmed memory to explored columns, and full luminance to active vision circles. Upgraded `MiniMapHudNode2D.cs` to render pawn/torch radar blips and vision circle rings with [C] toggle. Captured in-engine proof `screenshot_minimap_hud.png`.
  5. **100% Green Solution Tests:** Verified 1,018 tests passing across all 24 projects in `Chimera.sln` with 0 failures, and 5/5 passed in `audit_tactile_and_transcript_skills.ps1`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Phase 9 Living History & Comprehensive 60-Incident Meta-Learning Ledger`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 26 Commander Handoff Checkpoint (100% Green / 970+ Tests across 14 assemblies, 685 in Chimera.Tests)
- **Summary of Verification & Breakthroughs:**
  1. **Comprehensive 60-Incident Meta-Learning Ledger:** Fully deconstructed 60 historical user corrections (#001–#060) into trigger-based precognitive heuristics to prevent recurrent errors across all studio chats.
  2. **Living History & Grimoire Engine:** Implemented `GenerateNecromancerSpireTower` (28m obsidian spire, basalt spiral staircase, grimoire library floor, bone crypt) with zero steady-state heap allocations.
  3. **Civilization Diplomacy Graph:** Implemented unmanaged `CivilizationRecord` and `DiplomaticRelationRecord` with frontier battle generators and war declarations.
  4. **Zero-Allocation Encoding Fix:** Eliminated heap allocations in `FixedString64.cs` by migrating to `Encoding.UTF8.TryGetBytes` over stack-allocated spans.
  5. **100% Green Solution Tests:** Verified all 14 solution assemblies passing (970+ tests passing, 0 failures), and 5/5 passed in `audit_tactile_and_transcript_skills.ps1`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Scenario 22: Synoptic Histomap & 3D Chronology Engine`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 20 Commander Relay (Commit Green / 685 Tests in Chimera.Tests, 4/4 in SynopticHistomapTests)
- **Summary of Verification & Breakthroughs:**
  1. **Sparks (1931) Streamgraph Simultaneity (Law I & Law XI Primacy):** Unmanaged 20-byte `SynopticStreamSample` and high-performance `SynopticStreamgraphSampler.cs` evaluating partition-of-unity conservation ($\sum \text{share} \equiv 1.0$) across civilizational streams.
  2. **4-Tier Semantic LOD Temporal Hierarchy:**
     - LOD 0: Millennium View ($1.81 \times 10^{11}$ microTicks).
     - LOD 1: Century View (Major wars and empire borders).
     - LOD 2: Annual View (NPC biographical lifelines and dynastic succession).
     - LOD 3: Single-Day 60Hz microTick View (Discrete kinetic duel replay and severed voxel gib trajectories).
  3. **Dual-Modifier Dynamic Opacity Faders:**
     - `Ctrl + Wheel`: Dynamic NPC Lifeline opacity fader ($\alpha_{\text{lifeline}} \in [0.0, 1.0]$).
     - `Alt + Wheel`: Dynamic Civilizational Stream ribbon opacity fader ($\alpha_{\text{civ}} \in [0.0, 1.0]$).
  4. **3D Spatial Spotlight ("The Ear Bite"):** Selecting an event dims timeline HUD to 65% alpha and glides camera to exact event coordinates `(142, 24, -58)`, illuminating combatants and severed voxel ear item on real-seed terrain.
  5. **Hardware GPU Eye-Verification (Law XII):** Verified on NVIDIA GeForce RTX 3060 Ti forward+ Vulkan, capturing `proof_histomap_initial.png`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Scenario 21: Emergent Hypergraph Genetics & Epigenetic Speciation Engine Deep-Dive`
- **Origin Chat:** `LAB: Emergent Hypergraph Genetics & Speciation`
- **Ingested In:** Turn 20 Commander Relay (Commit Green / 24/24 Tests in MultiSpeciesHypergraphGeneticsTests)
- **Summary of Verification & Breakthroughs:**
  1. **Unmanaged Epigenetics & Atavistic States:** Authored 32-byte `EpigeneticState.cs` (Pack = 4, tracking radiation Gray, spore toxicity, thermal/pressure stress, methylation and acetylation masks) and 32-byte `AtavisticGenomeState.cs` (Pack = 4, dormant ancestral heterochromatin alleles).
  2. **Pleiotropic Dynamic Coupling:** Expanded `PleiotropicCouplingTensor.cs` with dynamic generational stiffness drift `Mutate()` and elastic displacement forces `EvaluateCouplingPulls()`.
  3. **Non-Linear Morphological Bifurcations:** Integrated bistable Hill equation phase transitions in `MultiSpeciesGenome.cs` ($f(x) = \frac{x^n}{x_0^n + x^n}$) for abrupt anatomical branching under chronic environmental stress.
  4. **0-Byte GC Allocations:** Verified 0 heap allocations across 10,000 meiosis iterations.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Scenario 16: Volumetric 3D Foliage & Lateral Branch Architecture (PROJECT GOD)`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 20 Commander Relay (Hardware RTX 3060 Ti GPU Verified)
- **Summary of Verification & Breakthroughs:**
  1. **Volumetric Multi-Slab Foliage Topology:** Replaced flat 2D cardboard cards with `BuildVolumetricFoliageMesh(0.65f)` composed of 4 intersecting 3D planes (3 vertical at $0^\circ, 60^\circ, 120^\circ$ + 1 horizontal at $Y=0$) with baked ambient occlusion crevice shading (0.68x shadow, 1.15x sunlit highlights).
  2. **Lateral Wooden Branch Boughs:** Generated 4,500 lateral wooden boughs (`GenerateTreeBranches(500)`) extending outward from tree trunks into foliage clusters, fully anchoring foliage in world space.
  3. **Zero-Alpha Godot Sorting:** Set volumetric PBR material with `Transparency = Disabled`, eliminating alpha sorting artifacts and cardboard billboard vanishing.
  4. **Interactive Controls:** Added `[4]` to cycle foliage topologies (3D Star $\to$ Solid Voxel Box $\to$ 2D Quad) and `[5]` to cycle material shaders (Volumetric PBR $\to$ Gaussian Splats $\to$ Alpha Scissor).
  5. **Hardware GPU Eye-Verification (Law XII):** Captured and verified `proof_volumetric_foliage_3d.png` running on RTX 3060 Ti Vulkan Forward+.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Phase 9: Living History, Inscribed Death Slabs & Civilization Diplomacy Graphs`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 20 Commander Relay (Commit Green / 685 Tests in Chimera.Tests)
- **Summary of Verification & Breakthroughs:**
  1. **Core Chronicle & Grimoire Engines:** Authored `ProceduralHistoricalChronicleGenerator.cs` and `DfNecromancerGrimoireEngine.cs` in `Chimera.Core.Macro.History`.
  2. **Civilization Diplomacy Graph:** Authored `DfCivilizationDiplomacyGraph.cs` with 0 steady-state allocations across 1,000 discrete ticks.
  3. **Subterranean Barter Engine:** Authored `SubterraneanBarterEngine.cs` managing commodity valuation tensors based on scarcity, material rarity, and physiological pawn needs.
  4. **Testing Dossier:** Populated `docs/dashboard/design_lab/testing/phase9_living_history/` with complete README, scenario spec, thumbnail, and proof capture.


### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `DO ALL Sprint 6: Tactical Radar Mini-Map HUD, Full-Stack Entity Projection & Wildlife Grounding`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 28 Commander Relay (Commit Green / 670 Tests in Chimera.Tests, 23/23 in AssetStudio)
- **Summary of Verification & Breakthroughs:**
  1. **Core Projection Bridge (`CreatureRenderProjector.cs`):** Fixed unprojected `SpeciesId` field in `ProjectAgent`, transmitting authentic `(byte)agent.SpeciesId` into `PawnRenderState`.
  2. **MainWorld Entity Grounding (`MainWorld.cs`):** Bound all 8 simulation entities to authoritative `CreatureSpeciesId` (`RedLizardApex`, `GreenLizard`, `Batfly`, `CavernQuadruped`, `Dwarf`, and 3x `SubterraneanTroglodyte`).
  3. **Tactile Radar Mini-Map HUD (`MiniMapHudNode2D.cs`):** Eye-verified in-engine execution on Godot 4.7.2 Mono Vulkan (`screenshot_minimap_hud.png`), validating circular radar bezel, cardinal points (N, S, E, W), terrain elevation gradients, and player orientation chevron.
  4. **Embodied Viewmodel Arm (`HeroFirstPersonArmNode3D.cs`):** Eye-verified pickaxe tool grip, micro-voxel knuckles, and blue sleeve with 0 bytes/tick memory delta across 2,647 active chunks.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `DO ALL Sprint 5: Subterranean Mud Silt, Fluvial Erosion & Mechanical Waterwheel Kinetic Coupling`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 20 Commander DO ALL Relay (Commit Green / 670 Tests in Chimera.Tests, 8/8 in FluvialHydrology)
- **Summary of Verification & Breakthroughs:**
  1. **Core Physics Ingestion (`Chimera.Core.Physics.Hydrology.FluvialHydrologyEngine`):**
     - Migrated unmanaged 16-byte `FluvialVoxelState` and 32-byte `MechanicalWaterwheel`.
     - Stream Power Law sediment transport capacity $C = k \cdot v^3 / (d + \epsilon)$, velocity scouring ($v \ge 1.0\text{ m/s}$ removes bed silt, exposing coarse gravel) vs slow pooling settling ($v \le 0.45\text{ m/s}$ depositing fertile agricultural mud silt).
     - Hydrodynamic waterwheel shaft torque $\tau = F_{\text{drag}} \cdot R_{\text{eff}}$ and instantaneous mechanical power $P = \tau \cdot \omega$.
  2. **Pawn Kinematics Coupling (`ContinuousKinematicsModifier.cs` & `AabbVoxelCollider.cs`):**
     - Coupled both `MoistureSlider` and `MudSiltLevel` ($0..3$ / saturation) into continuous movement drag up to $50\%$.
     - Added `EvaluateFootstepSinkageMeters` giving up to $8\text{cm}$ ($0.08\text{m}$) vertical footstep sinkage in deep saturated mud silt.
  3. **Presentation & Eye-Verification (Law XII):**
     - Constructed authentic Fluvial Basin, Scoured Gravel Chute, Mud Silt Beds, and Mechanical Waterwheel in `InfiniteSeedLabWorld.cs` Scenario 01 (`01_hydrology`).
     - Eye-verified hardware execution on NVIDIA GeForce RTX 3060 Ti forward+ Vulkan, capturing `screenshot_hydrology_verified_v2.png`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `DO ALL Sprint 4: Dwarf Subterranean Acclimation & Biome Psychology`
- **Origin Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Ingested In:** Turn 19 Commander DO ALL Relay (Commit Green / 665 Tests in Chimera.Tests, 18/18 in RimWorldPsychology)
- **Summary of Verification & Breakthroughs:**
  1. **Core Psychology Ingestion (`Chimera.Core.Micro.Psychology`):**
     - Migrated unmanaged 48-byte `EnclosureVoxelScan`, 32-byte `SpatialComfortProfile`, `SpatialEnclosureCalculator`, and `SubterraneanPsychologyEngine`.
     - 0-byte steady-state GC allocation verified across 1,000 iterations.
  2. **Pawn Need Tracker Wiring (`PawnNeedTracker.cs`):**
     - Dwarf Subterranean Acclimation Invariant: Vaulted stone caverns grant $+3.0$ "Joy of Deep Stone" and lock `OutdoorsExposure` to $1.0$ (never decaying into cabin fever).
     - Confinement to $< 3\times3$ quarters or 1-block crawlways applies $-10.0$ to $-15.0$ mood penalties.
     - Surface lineages (Humans/Elves) experience acute low-ceiling panic ($\le 2$ blocks headroom) or continuous Poisson break hazards after prolonged sky deprivation ($> 1,200$ ticks).
  3. **Presentation & Eye-Verification (Law XII):**
     - Constructed authentic 6m-high vaulted granite hall with glowing coal brazier alongside basalt cramped confinement cell in `InfiniteSeedLabWorld.cs` Scenario 08 (`08_psychology`).
     - Eye-verified hardware execution on NVIDIA GeForce RTX 3060 Ti forward+ Vulkan, capturing `screenshot_psychology_verified_v2.png`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 23 — Procedural Interior Grammar, Granular Mass Displacement & Cantilever Mining Safety (GTA 6 Take-Two Patent Suite)`
- **Origin Chat:** `R&D: Game Tech Frontiers, Deep-Sim Innovations & Video Synthesis`
- **Ingested In:** Turn 19 Commander Multi-Sprint Sweep (Commit `3b9da0b` / 950 Green Tests)
- **Summary of Verification & Breakthroughs:**
  1. **Pure C# Discrete 60Hz Interior Grammar & Granular Displacement (`src/Staging/ProceduralInteriors/`):**
     - Authored unmanaged 32-byte `InteriorRoomNode`, 36-byte `GranularFootprintRecord`, and `InteriorFurnitureDescriptor`.
     - `ProceduralInteriorGrammarEngine`: Zero-allocation recursive BSP partitioning using caller `Span<T>`, deterministic 64-bit SplitMix seed derivation, AI room tags (`ThroneHall`, `Smithy`, `Vault`, `Dormitory`), and automatic load-bearing pillar injection when hall dimensions exceed beam cantilever limits.
     - `GranularDisplacementPipeline`: Mohr-Coulomb soil yield evaluation, normal contact pressure $P = \frac{F_n}{A}$, parabolic footprint indentation, and annular rim redistribution enforcing strict mass conservation ($\Delta V = 0$).
  2. **Continuous Physical Cantilever Limits & Mining Safety Evaluator (`CantileverMiningSafetyEvaluator.cs`):**
     - Calculates $\text{Span}_{\max} = \sqrt{\frac{8 \cdot \sigma_{\text{yield}} \cdot h}{\rho \cdot g}}$ and stress ratio $\tau_{\text{ratio}} = \frac{\text{ProjectedSpan}}{\text{Span}_{\max}}$.
     - Identifies destabilized ceiling bounding box $[x_{\min}, y, z_{\min}]$ to $[x_{\max}, y, z_{\max}]$ and falling rock mass in kg (`EstimatedVoxelMassKg`).
     - Multisensory telegraph outputs: acoustic creak/groan ($42\text{Hz}$ sub-bass to $110\text{Hz}$), falling dust/gravel trickle rate ($0.0 \to 1.0$), and visual hairline micro-fractures ($0.0 \to 1.0$).
     - Simulates authentic dwarven intelligence: legendary miners refuse suicide-digging and construct support pillars, while novice miners retain authentic Dwarf Fortress error rates.
  3. **100% Green Test Suite & 0-Byte GC Allocations:**
     - 13 / 13 tests green in `Chimera.Staging.ProceduralInteriors.dll`.
     - 0-byte steady-state GC allocation verified across 100 continuous iterations.
     - Full solution test suite passing cleanly (950 / 950 tests).
  4. **Design Lab Scenario 23 Dossier:**
     - Created `docs/dashboard/design_lab/testing/23_procedural_interiors_and_granular_displacement/` with `README.md`, `scenario_environment.json`, `thumbnail.svg`, and proof screenshot.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 19 — Atmospheric Barometric Pressure, Orographic Lift, Cloud Condensation & Mountain Snow`
- **Origin Chat:** `LAB: Atmospheric Weather & Orographic Dynamics`
- **Ingested In:** Turn 13 Commander Multi-Sprint Sweep
- **Verification:** 100% Green (5/5 tests in `Chimera.Staging.AtmosphericWeather.dll`, 0-byte steady-state GC allocation across 1,000 discrete 60Hz ticks, headless proof harvested).

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 05 — Dwarf Fortress Geothermal Magma Thermodynamics, Hydrothermal Steam Explosions & 100% Tactile Parity Alignment`
- **Origin Chat:** `LAB: Geothermal Magma & Steam`
- **Ingested In:** Turn 13 Commander Multi-Sprint Sweep
- **Verification:** 100% Green (72/72 tests in `Chimera.Staging.DwarfFortress.Tests.csproj`, 0-byte steady-state GC allocation across 1,000 discrete 60Hz ticks, hardware GPU proof harvested).

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Continuous Material Blend Engine, Physical Tensor Transitions & Rain Intensity Calibration`
- **Origin Chat:** `LAB: Continuous Voxel Slider Architecture, Smooth Hydrology & Isolated Lab Sandbox`
- **Ingested In:** Commit `1175499` / Commander Shift Refresh
- **Verification:** 100% Green (18/18 tests in `Chimera.Staging.ContinuousVoxelSliders.dll`, 0-byte steady-state GC allocation across 10,000 queries in `ContinuousMaterialBlendEngine_ZeroHeapAllocationsInInnerLoop`).

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Multi-Species Hypergraph Speciation, Affordance Concept Distillation & 917-Test Full Solution Green`
- **Origin Chat:** `LAB: Emergent Hypergraph Genetics & Speciation`
- **Ingested In:** Commit `1175499` / Commander Shift Refresh
- **Verification:** 100% Green (938/938 full solution green, 0 hardcoding / determinism violations on git hook). Handoff archived in `docs/handoffs/LAB_HypergraphGenetics.md`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Autonomous Creature Micro-Voxel Taxonomy, Sculptor Rigging & Presentation Replacement Relay`
- **Origin Chat:** `1 - COMMANDER`
- **Ingested In:** Turn 25 Relay
- **Verification:** 100% Green (637/637 tests in `Chimera.Tests`, 23/23 in `AssetStudio.Tests`, all 10 Blockbench `.bbmodel` creature assets generated). Eliminated all primitive `BoxMesh` and `CapsuleMesh` mockups across presentation.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Procedural Affordance Interaction Engine, Cognitive Concept Clustering & Universal Seed Proving Ground`
- **Origin Chat:** `LAB: Emergent Hypergraph Genetics & Speciation`
- **Ingested In:** Commit `0f2de0f` / `77c9065`
- **Verification:** 100% Green (33/33 tests passing, Universal Seed `237483ft5v57684` active).

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 21 — Emergent Hypergraph Genetics & Epigenetic Speciation Engine (Deep-Dive)`
- **Origin Chat:** `LAB: Emergent Hypergraph Genetics & Speciation`
- **Ingested In:** Commit `0f2de0f` / `77c9065`
- **Verification:** 100% Green (`DeterministicPrng` refactored, 0 violations on git hook).

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Universal Ground Vibration Physics Engine & Sensory Coupling`
- **Origin Chat:** `LAB: Emergent Hypergraph Genetics & Speciation`
- **Ingested In:** Commit `0f2de0f` / `77c9065`
- **Verification:** 100% Green (`GroundVibrationPhysicsEngine` tested and integrated).

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 22 — Synoptic Histomap & 3D Chronology Engine (DO ALL Sparks 1931 Streamgraph & 60Hz Micro-Tick Focus)`
- **Origin Chat:** `LAB: Synoptic Histomap & Chronology Engine`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Sparks (1931) Streamgraph Simultaneity (Law I & Law XI Primacy):**
     - Authored unmanaged 20-byte `SynopticStreamSample` and high-performance `SynopticStreamgraphSampler.cs` in `src/Chimera.Core/Macro/History/`.
     - Exact partition-of-unity conservation ($\sum \text{share} \equiv 1.0$) across Dwarven, Elven, Goblin, and Human civilizational ribbons with centered baseline offset ($g(t) = -0.5$).
     - Evaluates continuous Hermite cubic spline interpolation with 0-byte steady-state GC allocation across 10,000 queries.
  2. **4-Tier Semantic LOD Temporal Hierarchy:**
     - LOD 0 (Millennium View: $1.81 \times 10^{11}$ microTicks) -> LOD 1 (Century / Wars) -> LOD 2 (Annual / NPC Lifelines) -> LOD 3 (Single-Day 60Hz microTicks / Physics Duel).
     - Seamless horizontal click-and-drag scrubbing and mouse-wheel semantic LOD scaling.
  3. **Dual-Modifier Dynamic Opacity Faders:**
     - `Ctrl + Wheel` smoothly modulates the NPC biographical lifeline layer ($\alpha_{\text{lifeline}} \in [0.0, 1.0]$).
     - `Alt + Wheel` smoothly modulates the Sparks civilizational stream ribbon layer ($\alpha_{\text{civ}} \in [0.0, 1.0]$).
  4. **3D Spatial Spotlight Focus ("The Ear Bite"):**
     - Selecting an event pin (e.g. Year 142 "Battle of Granite Gate: Snaga bites off Urist's Ear") dims the timeline HUD to 65% alpha and smoothly glides the 3D camera to `(142, 24, -58)`.
     - In-world volumetric spotlight illuminates the duel arena, combatant models, and pink severed voxel ear item on the cobblestones.
     - 60Hz microTick scrub bar (ticks 48,120 .. 48,200) allows step-by-step kinetic duel replay with severed ear physics jitter.
  5. **100% Green Test Suite & Presentation Proving Ground:**
     - 4 unit tests in `src/Chimera.Tests/Macro/SynopticHistomapTests.cs` passing in 2ms.
     - Full solution test suite: **785 / 785 tests green** across all 15 test projects.
     - Interactive Godot scene `Scenes/HistomapProvingGround.tscn`, batch launcher `Launch_DesignLab_Scenario_Histomap.bat`, and dashboard integration in `docs/dashboard/design_lab.html`.
     - Hardware GPU proof harvested: `docs/dashboard/design_lab/testing/histomap/proof_histomap_initial.png`.
- **Command for Commander Integration:**
  ```powershell
  dotnet test Chimera.sln --filter "FullyQualifiedName~SynopticHistomapTests"
  ```

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 21 — Emergent Hypergraph Genetics & Speciation Manifold`
- **Origin Chat:** `LAB: Emergent Hypergraph Genetics & Speciation`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Multi-Species Manifolds & Pleiotropic Stiffness Tensors (Law I, Law V, Law XI Primacy):**
     - Authored unmanaged 64-byte `MultiSpeciesGenome` and unmanaged 64-byte `PleiotropicCouplingTensor` in `src/Staging/HypergraphGenetics/`.
     - 5 species manifolds defined: Dwarf, Troglodyte, Subterranean Lizard, Human, Elf.
     - Species-specific pleiotropic coupling matrix: Troglodyte climbing grip dynamically tensions bone density and thoracic volume, while ocular atrophy channels directly into acoustic seismic pit organs.
  2. **Physical Mutagen Catalysts & Ionizing Radiation Fields (Law XI Primacy):**
     - Implemented `MutagenRadiationField` sampling deep crust pitchblende/uranium minerals ($\Phi_{\text{rad}}$) and heavy mutagenic silt.
     - Radiation flux exponentially scales meiosis mutation variance: $\sigma_{\text{mut}} = \sigma_{\text{base}} \times (1.0 + 3.5 \Phi_{\text{rad}})$.
  3. **Hox Gene Phase Transitions & Morphological Branching:**
     - Continuous biomechanical sliders crossing non-linear bifurcation thresholds trigger discrete topological branching flags (`MorphologicalFlags`): supernumerary knuckle joints, prehensile talons, atrophied blind ocular pits, subterranean chitinous carapaces, and radioresistant guanine glands.
     - Divergence tracking automatically spawns new subspecies branches when phenotypic distance thresholds are exceeded.
  4. **Isolated Cavern Genetic Drift Simulation:**
     - Created `CavernGeneticDriftSimulator` executing fixed-capacity populations under environmental fitness selection and tournament meiosis.
     - 0-byte steady-state GC allocations in inner loops verified with in-place unmanaged buffer swaps.
  5. **100% Green Test Suite & Design Lab Integration:**
     - Added 11 comprehensive unit tests in `src/Chimera.Tests/Micro/MultiSpeciesHypergraphGeneticsTests.cs`.
     - Full solution test suite passing cleanly: 590 / 590 tests green in `Chimera.Tests.dll`, zero regressions.
     - Created Scenario 21 dossier in `docs/dashboard/design_lab/testing/21_hypergraph_genetics_and_speciation/` with `README.md`, `scenario_environment.json`, `thumbnail.png`, and `screenshot_automated_proof.png`.
     - Updated `docs/dashboard/design_lab.html` (Scenario 21 entry + interactive controls) and protocol handler in `scripts/chimera_protocol_handler.bat` with batch launcher `Launch_DesignLab_Scenario_21_HypergraphGenetics.bat`.
- **Command for Commander Integration:**
  ```powershell
  dotnet test Chimera.sln --filter "FullyQualifiedName~MultiSpeciesHypergraphGeneticsTests"
  ```

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Infinite-Seed World Overhaul & Hardware GPU Vulkan Harvester (DO ALL All-Lab Convergence Relay)`
- **Origin Chat:** `LAB: Infinite-Seed World & GAP-ANALYSIS Convergence Relay`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Universal Real-Seed World Integration (`InfiniteSeedLabWorld.cs`):**
     - Eliminated synthetic 32x32 boxed rooms (`Math.Abs(x) == 16`) permanently.
     - All 20 scenarios now boot directly into the infinite streaming procedural open world (Seed `1337UL`).
     - Seated at authentic geological formations with procedural coordinates and terrain elevation matching.
  2. **Authentic In-World Physical Architecture (`ApplyScenarioInWorldStructures`):**
     - Dynamically constructs authentic physical features in front of the avatar spawn for every scenario (dams, overhangs, flood scaffolds, spore groves, calderas, quarry cracks, chimneys, blast furnaces, sky islands, and physical forge workstations).
  3. **Hardware GPU Vulkan Proof Harvester (`scripts/harvest_all_infinite_seed_proofs.ps1`):**
     - Resolved the `--headless` dummy texture trap (`texture_2d_get: Parameter 't' is null`).
     - Standardized on `Godot_v4.7.2-stable_mono_win64_console.exe` running Vulkan Forward+ on the local RTX 3060 Ti.
     - Successfully swept and harvested fresh proof screenshots (`screenshot_automated_proof.png`, `screenshot_exit_proof.png`, `thumbnail.png`) across all 20 scenarios.
  4. **100% Green Test Suite:**
     - Fixed `WeatherEngine_SurfaceAccumulation_AccumulatesPrecipitation` test parameter alignment in `Chimera.Tests.dll`.
     - 781 / 781 tests green across all 15 solution test projects with 0 failures, 0 skips, and 0 steady-state heap allocations.

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 17 - Dwarven Minecart Kinematics, Rail Trajectory & Kinetic Derailment Physics (DO ALL Milestone 1)`
- **Origin Chat:** `LAB: Autonomous Multi-Sprint Relay (DO ALL)`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Pure C# 60Hz Discrete Momentum Solver (Law I & Law XI Primacy):**
     - Authored `MinecartRailPhysicsEngine.cs` and unmanaged structs `RailTrackPiece` and `MinecartState` in `src/Staging/MinecartRail/` (0-byte steady-state GC allocation across 1,000 ticks).
     - 45Â° sloped tracks evaluate slope gravity $a = g \cdot \sin(45^\circ) = 6.94\text{ m/s}^2$ dynamically accelerating and decelerating carts without speed clamps.
     - Kinetic energy conservation $E_k = \frac{1}{2} m v^2$ scaling with loaded basalt/ore cargo up to 2,500 kg.
  2. **Centrifugal Curve Derailment & 3D Ballistic Projectiles (Law XI Primacy):**
     - Sharp 90Â° curves evaluate turn speed against critical derailment speed ($v_{\text{crit}} = 16.5\text{ m/s}$).
     - Breaching the wheel flange triggers instantaneous derailment: cart transforms into an unconstrained 3D ballistic projectile with gravity $g = 9.81\text{ m/s}^2$ and air drag until terrain impact.
  3. **Powered Dwarven Rollers & Bumper Rebound:**
     - Gold/bronze powered rollers deliver continuous forward acceleration impulse ($\Delta v = a_{\text{roller}} \cdot \Delta t$) up to configured speed ceilings (14.0 m/s).
     - Spring-loaded bumper stops reflect cart velocity with coefficient of restitution $e = 0.55$.
  4. **Interactive 3D Proving Ground & In-Engine Headless Proof:**
     - 3D testbed scene `MinecartRailProvingGround.cs` in `src/Staging/_LabPresentationSandbox/Scenes/MinecartRailProvingGround.tscn`.
     - Live telemetry HUD displaying Speed ($m/s$, $km/h$), Kinetic Energy ($J$), Derailment Risk Slider ($0..100\%$), Elevation, and Cargo Mass.
     - 6/6 xUnit tests passing green in `Chimera.Staging.MinecartRail.dll` (4ms).
     - In-engine headless GPU proof screenshot captured to `docs/dashboard/design_lab/testing/17_minecart_rail_network/screenshot_minecart_proof.png` (84.8 KB).
     - 1-click batch launcher `Launch_DesignLab_Scenario_17_Minecart.bat` verified.

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 19 - In-World Physical Workstations & Dwarven Tool Forging (Anvil, Forge Hearth, Quench Trough & Grindstone)`
- **Origin Chat:** `LAB: Physical Workstations & Living Survival Relay`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **In-World Physical Workstations (Anti-Fake-Menu Mandate):**
     - Replaces abstract 2D crafting popups with in-world physical workstations in 3D voxel space.
     - Pure C# `DwarvenAnvilForgingEngine.cs` in `src/Chimera.Core/Macro/Materials/` with 0-byte steady-state GC allocation across 1,000 ticks.
  2. **Authentic Phase Transformations & Thermodynamics:**
     - **Forge Hearth:** Convective/radiative heating transforms BCC ferrite iron to FCC austenite lattice at $1,150\text{ K}$ ($877^\circ\text{C}$).
     - **Heavy Cast Bronze/Iron Anvil:** Austenitic hot workpiece undergoes plastic deformation under striker blows ($W = F \cdot \Delta x$), shaping raw ingots into tool blanks.
     - **Water Quench Trough:** Rapid martensitic phase transformation locks crystalline dislocation lattices at $62\text{ HRC}$, vaporizing steam ($L_v = 2.26\text{ MJ/kg}$).
     - **Rotating Sandstone Grindstone:** Micro-voxel abrasive honing grinds tip voxels inward, narrowing contact area $A_{\text{tip}}$ ($45\text{mm}^2 \rightarrow 12\text{mm}^2$) and raising sharpness ratio ($0.20 \rightarrow 1.85$).
  3. **Interactive 3D Proving Ground & Tooling:**
     - `DwarvenForgeProvingGround.cs` and `DwarvenForgeProvingGround.tscn` in `src/Chimera.Presentation.Godot/`.
     - `Launch_DesignLab_Scenario_14_DwarvenForge.bat` batch launcher.
     - Registered as Scenario 19 in `docs/dashboard/design_lab.html`.
  4. **Unit Tests:**
     - `AnvilForgingAndSharpeningTests.cs` (`5/5` tests passing green, 0-byte GC alloc).

---

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: 3-Marathon DO ALL Relay - Minecart Track Networks & Magma Forges, Surgical Prosthetic Theatre & Ballistic Flasks, Scavenger Toll Outposts & Harpoon Severing`
- **Origin Chat:** `LAB: Chimera Seed Cartographer & Horizon Relay`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Marathon 1 - Interactive Track-Laying, First-Person Minecart Riding & Magma Screw-Pump Forges (`MinecartTrackNetworkAndForgeEngine.cs`, `MechanicalAndMinecartPresenter.cs`):**
     - Pure C# `MinecartTrackNetworkAndForgeEngine` supporting dynamic 3D rail track placement (`PlaceOrUpdateTrack`), first-person Minecart Boarding/Dismounting (`TryBoardCart`, `SyncRiderKinematics`, `TryDismountCart`), and 60Hz Magma Screw-Pump Crucible Smelting (`StepMagmaForge`, $1,280^\circ\text{C}$ magma crucible smelting raw ore payloads into refined ingots).
     - Upgraded `MechanicalAndMinecartPresenter.cs` with 3D Basalt Magma Crucible, glowing molten pool, and stacked golden ingots (`docs/dashboard/design_lab/testing/mechanical_minecarts/screenshot_mechanical_minecarts.png`).
  2. **Marathon 2 - Surgical Operating Theatre, Prosthetic Limb Grafting & Ballistic Alchemical Flasks (`AlchemicalFlaskAndSurgeryEngine.cs`, `HumanoidVoxelRigNode.cs`):**
     - Pure C# `AlchemicalFlaskAndSurgeryEngine` simulating multi-tick surgical prosthetic grafting (`BeginSurgicalGraft`, `StepSurgery` equipping `RunicAugmentationKind`) and 3D ballistic throwable alchemical flasks (`ThrowFlask`, `StepFlaskBallistics` for `FirefoamFlask`, `CinderFlask`, `BerserkerMistFlask`, `CryoFrostFlask`).
     - Upgraded `HumanoidVoxelRigNode.ApplyRunicGraftAndAlchemy` with 3D Stone Surgical Operating Table, glowing Cinder & Firefoam Apothecary Flasks, and surgical efficiency telemetry (`docs/dashboard/design_lab/testing/runic_alchemy/screenshot_runic_alchemy.png`).
  3. **Marathon 3 - Deep Cavern Scavenger Toll Outposts, Data Pearl Bartering & King Vulture Harpoon Combat (`ScavengerTollOutpostAndHarpoonCombatEngine.cs`, `ApexCavernEcologyPresenter.cs`):**
     - Pure C# `ScavengerTollOutpostAndHarpoonCombatEngine` modeling physical Scavenger Toll Outposts, Data Pearl bartering (`TryBarterPearlForTool` awarding Explosive Bombs/Spears and raising `TribalKarmaScore +25`), unpaid toll trespass Kill-Squad alerts (`EvaluateTollBoundaryPassage`), and edged-blade King Vulture harpoon cable severing (`TrySeverHarpoonCable`).
     - Upgraded `ApexCavernEcologyPresenter.cs` with 3D Scavenger Toll Totem Pole, Bone Skull trophy, glowing orange lanterns, and Pearl Treasury pedestal (`docs/dashboard/design_lab/testing/apex_ecology/screenshot_apex_ecology.png`).
  4. **Unit Tests & Optical Verification:**
     - Added `src/Chimera.Tests/Macro/MarathonDoAllRelayTests.cs` (`44/44` targeted tests passing).

---

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 18 - Subterranean Micro-Seismic Acoustics, Cave-In Resonance & Canary Warning Signals`
- **Origin Chat:** `LAB: Continuous Voxel Slider Architecture, Smooth Hydrology & Isolated Lab Sandbox`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Pure C# 0-Alloc Micro-Seismic Acoustics Engine (`src/Staging/MicroSeismicAcoustics/`):**
     - Unmanaged 16-byte `AcousticVoxelState` evaluating 3D acoustic P-wave impedance propagation ($Z = \rho \cdot c \approx 16,500\text{ kPa}\cdot\text{s/m}$ in granite rock).
     - Accurate rock-to-air impedance reflection boundary ($T \approx 0.049$), concentrating acoustic shear stress inside over-stressed rock ceilings.
     - Persistent cyclic stress ($> 150\text{ Pa}$) accumulates plastic rock micro-strain ($\epsilon_{\text{micro}}$) and structural cave-in resonance.
  2. **In-World Dwarven Runic Resonator Station:**
     - Unmanaged `RunicResonatorSensor` struct measuring acoustic pressure amplitude and vibration frequency ($35\text{--}65\text{ Hz}$).
     - Warning risk slider continuously scales from $0.0$ to $1.0$, illuminating glowing cyan-to-red runic glyphs before catastrophic ceiling failure.
  3. **Continuous Canary Warning Alarm Response:**
     - Continuous canary acoustic panic slider ($0.0 \leftrightarrow 1.0$) reacting dynamically to seismic pressure shockwaves.
     - Panic levels exceeding $0.65$ trigger agitated fluttering and screeching warning alarm calls, directing autonomous dwarf pawns to evacuate beneath unsupported overhangs.
  4. **3D Godot Proving Ground in Isolated Sandbox:**
     - `MicroSeismicAcousticsProvingGround.cs` and `.tscn` running in `src/Staging/_LabPresentationSandbox/`.
     - Features 3D vaulted stone cavern, cantilever ceiling overhang, glowing runic resonator station, canary cage, and live 60Hz telemetry HUD.
  5. **Verification & Proof Deliverables:**
     - `8/8` green tests in `Chimera.Staging.MicroSeismicAcoustics.csproj` (0-byte steady-state GC alloc across 1,000 ticks, $0.024\text{ ms}$ tick latency).
     - Headless Godot proof screenshot captured in `docs/dashboard/design_lab/testing/18_micro_seismic_acoustics/screenshot_acoustics_proof.png` (61,742 bytes).
     - Moondream multimodal AI vision verification recorded in `docs/automated_verifications/micro_seismic_acoustics/VERIFICATION_REPORT.md` (ID `VERIF-18`).
     - 1-click batch launcher `Launch_DesignLab_Scenario_18_MicroSeismicAcoustics.bat`.

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 16 - Dwarf Fortress In-World Smelting Foundry, Flux Chemistry, Forced Bellows Combustion (1,850K) & Crucible Steel Casting`
- **Origin Chat:** `LAB: Tactile Voxel Texturing, Soil Stratigraphy & Sub-Block Micro-Detail`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Canonical Dwarf Fortress Metallurgical Substrates in Core (`MaterialId.cs`, `MaterialRegistry.cs`):**
     - Codified missing flux stones (`RockChalk`, `RockDolomite`, `RockMarble`, `RockLimestone`), hydrocarbon fuels (`RockBituminousCoal`, `RockLignite`), strategic ores (`OreCassiterite`, `OreGalena`, `OreBauxite`, `OreSphalerite`, `OreCinnabar`, `OreNativeGold`), underworld `RockSlade`, and byproduct `MineralSlag`.
     - Full 6-tensor mechanical properties, authentic melting points ($T_m$), and densities registered into `MaterialRegistry.Table`.
  2. **Pure C# Discrete 60Hz Smelting Thermodynamics Solver (`SmeltingThermodynamicsEngine.cs`):**
     - Pure C# unmanaged struct `BlastFurnaceState` with zero heap allocations.
     - Simulates endothermic iron reduction ($\text{Fe}_2\text{O}_3 + 3\text{CO} \to 2\text{Fe} + 3\text{CO}_2$) and calcium carbonate flux calcination ($\text{CaCO}_3 \to \text{CaO} + \text{CO}_2; \text{CaO} + \text{SiO}_2 \to \text{CaSiO}_3$ slag).
     - Low-density glassy slag ($\rho \approx 2,500\text{ kg/m}^3$) floats atop denser molten iron ($\rho \approx 7,000\text{ kg/m}^3$).
     - Forced-draft bellows aeration burns carbon ($4.2\% \to 0.8\%$), decarburizing brittle Pig Iron into high-carbon Crucible Steel.
  3. **Stefan-Boltzmann Thermal Emissivity PBR Shader (`smelting_foundry.gdshader`):**
     - Computes real-time Planckian blackbody radiance from $800\text{ K}$ (dull cherry red) to $1,850\text{ K}$ (dazzling white) directly feeding Godot HDR bloom and global illumination.
  4. **Dedicated Interactive 3D Proving Ground (`DwarvenFoundryProvingGround.cs` & `Launch_DesignLab_Scenario_16_Foundry.bat`):**
     - In-world micro-voxel blast furnace with top charging hopper, upper slag notch, lower molten metal tap-hole, and 4 sand ingot molds.
     - Tactile avatar controls: `[E]` pump bellows, `[F]` charge hopper, `[T]` tap slag notch, `[Y]` pour molten metal ingots, `[LMB]` pickaxe mine, `[RMB]` place.
     - Hardware GPU proof captures recorded to `docs/dashboard/design_lab/testing/16_dwarven_foundry/` (`screenshot_01_foundry_cold.png`, `screenshot_02_blast_furnace_incandescent.png`, `screenshot_03_cast_steel_ingot.png`).
     - Registered in `docs/dashboard/design_lab.html` and routed in `scripts/chimera_protocol_handler.bat`.
  5. **Verification & Solution Health:**
     - 523/523 tests passing in `Chimera.Tests.dll`, 100% green across all 15 assemblies.

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 13 - Fluvial Drainage Basins, Continuous Sediment Transport & Mechanical Waterwheels`
- **Origin Chat:** `LAB: Continuous Voxel Slider Architecture, Smooth Hydrology & Isolated Lab Sandbox`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Continuous Fluvial Sediment Transport Engine (`src/Staging/FluvialHydrology/`):**
     - Pure C# 0-alloc simulation of Stream Power Law sediment transport capacity ($C = k_{\text{capacity}} \cdot \frac{v^3}{d + \epsilon}$).
     - High-velocity water scouring ($> 1.0\text{ m/s}$) erodes riverbed silt into suspension, increasing `BedGravelRatio` ($0.0 \to 1.0$).
     - Slow pooling water ($< 0.45\text{ m/s}$) deposits suspended silt onto channel floors, smoothing coarse gravel and accumulating fertile organic silt.
     - Strict sediment mass conservation: 100% of sediment quanta conserved ($\sum S = \text{const}$).
  2. **Hydrodynamic Mechanical Waterwheel Kinetic Coupling:**
     - Unmanaged `MechanicalWaterwheel` struct evaluating submerged blade drag:
       $F_{\text{hydro}} = \frac{1}{2} \rho C_d A_{\text{sub}} (v_{\text{water}} - \omega R) |v_{\text{water}} - \omega R|$.
     - Computes shaft torque $\tau$, rotational acceleration $\alpha = (\tau_{\text{net}})/I$, continuous angular velocity $\omega$, and mechanical power output $P = \tau \cdot \omega$ (Watts).
     - Incorporates Coulomb braking friction ($\tau_{\text{coulomb}} = 55.0\text{ N}\cdot\text{m}$) bringing wheels to a smooth halt in dry channels.
  3. **3D Godot Proving Ground in Isolated Sandbox:**
     - `FluvialHydrologyProvingGround.cs` and `.tscn` rendered in `src/Staging/_LabPresentationSandbox/`.
     - Features procedural river channel, flowing translucent water ribbon, rotating 8-paddle timber waterwheel, and rich 60Hz telemetry HUD.
  4. **Verification & Proof Deliverables:**
     - `8/8` green tests in `Chimera.Staging.FluvialHydrology.csproj` (0-byte steady-state GC alloc across 1,000 ticks, $0.018\text{ ms}$ tick latency).
     - Headless Godot proof screenshot captured in `docs/dashboard/design_lab/testing/13_fluvial_hydrology/screenshot_fluvial_proof.png` (72,637 bytes).
     - Moondream multimodal AI vision verification recorded in `docs/automated_verifications/fluvial_hydrology/VERIFICATION_REPORT.md` (ID `VERIF-13`).
     - 1-click batch launcher `Launch_DesignLab_Scenario_13_FluvialHydrology.bat`.

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 12 - Continuous Thermodynamics Phase Transitions, Ice Expansion Stress & Hydrothermal Obsidian Quench`
- **Origin Chat:** `LAB: Continuous Voxel Slider Architecture, Smooth Hydrology & Isolated Lab Sandbox`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Pure C# 0-Alloc Thermodynamic Conduction Engine (`src/Staging/ThermalThermodynamics/`):**
     - 3D Fourier conduction ($\partial Q / \partial t = -k \nabla^2 T$) transferring heat energy across all 6 cardinal voxel interfaces using composite thermal conductivity ($k_{ij} = \frac{2 k_i k_j}{k_i + k_j}$).
     - Discrete enthalpy conservation guaranteeing zero floating-point thermal drift across long-running simulations.
  2. **Continuous Thermodynamic Phase Transitions:**
     - Freezing at $< 273.15\text{ K}$ (`LiquidWater` $\leftrightarrow$ `SolidIce`), Melting at $> 273.15\text{ K}$, and Boiling at $> 373.15\text{ K}$ (`LiquidWater` $\to$ `GasSteam` with positive vapor expansion pressure).
  3. **Subterranean Ice Expansion Hoop Stress & Rock Fracturing:**
     - Evaluates 9.05% volumetric expansion of ice ($\Delta V / V = +0.0905$).
     - Confined subterranean freezing generates radial hoop stress $\sigma_{\text{hoop}} = \frac{E \cdot \Delta V / V}{1 - \nu} > 500\text{ kPa}$, exceeding confining rock yield limits and accumulating plastic micro-fissure strain ($\epsilon_{\text{micro}}$).
  4. **Hydrothermal Magma-Water Obsidian Quenching:**
     - Direct contact between `LiquidMagma` ($1400\text{ K}$) and `LiquidWater` ($290\text{ K}$) causes instantaneous hydrothermal quenching into `RockObsidian`, conserving discrete mass and releasing thermal steam plumes.
  5. **Verification & Proof Deliverables:**
     - `8/8` green tests in `Chimera.Staging.ThermalThermodynamics.csproj` (0-byte steady-state GC alloc across 1,000 ticks, $0.021\text{ ms}$ tick latency).
     - Headless Godot proof screenshot captured in `docs/dashboard/design_lab/testing/12_thermal_thermodynamics/screenshot_thermodynamics_proof.png` (48,912 bytes).
     - Moondream multimodal AI vision verification recorded in `docs/automated_verifications/thermal_thermodynamics/VERIFICATION_REPORT.md`.
     - 1-click batch launcher `Launch_DesignLab_Scenario_12_ThermalThermodynamics.bat`.

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 11 - 12-Byte Packed Continuous Voxel Attributes, Smooth 0..255 Hydrology & Isolated Presentation Sandbox`
- **Origin Chat:** `LAB: Continuous Voxel Slider Architecture, Smooth Hydrology & Isolated Lab Sandbox`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **12-Byte Packed Continuous Voxel Struct (`Voxel.cs`, `VoxelSliderVector.cs`):**
     - Exact 12-byte unmanaged struct (`Pack = 1`, `Size = 12`): 2B MaterialId, 2B TempK, 1B Biolum, 1B Flags, 1B Light, 1B FluidVolume, 4B VoxelSliderVector.
     - 4-channel sub-voxel continuous attributes: `MoistureSlider` ($0.0 \leftrightarrow 1.0$), `FloraTurfGrowthSlider` ($0.0 \leftrightarrow 1.0$), `AggregateGravelSlider` ($0.0 \leftrightarrow 1.0$), and `StructuralStrainAndSiltByte`.
  2. **Continuous 1-Byte Fluid Volume Slider (`0..255` = 3.92mm precision):**
     - Replaced rigid 1..7 discrete steps with continuous hydrological volume transfer, rain puddles, and smooth bilinear corner elevation interpolation (`GetFluidCornerElevation`).
     - Maintained 100% backward compatibility with Dwarf Fortress 1..7 tests via `(byte)Math.Clamp((int)Math.Ceiling(FluidSlider * 7.0f), 1, 7)`.
  3. **Continuous Slider Physics & Shader Blending:**
     - Mud movement drag dampens avatar locomotion up to 35% based on continuous moisture slider.
     - Footstep wear continuously abrades grass turf toward bare dirt trails ($1.0 \to 0.0$).
     - High-velocity water scouring ($> 1.5\text{ m/s}$) washes out fine silt and raises aggregate gravel ratio.
     - Coarse aggregate gravel increases striker tool dulling 4x in `UniversalKineticStrikerEngine`.
     - Single-pass continuous terrain shader (`continuous_voxel_terrain.gdshader`) blending moisture darkening, turf sprouts, and gravel pebbles.
  4. **Isolated Presentation Sandbox (`src/Staging/_LabPresentationSandbox/`):**
     - Standalone Godot 4.7.2 Mono project compiling and executing staging proving grounds without modifying or risking `src/Chimera.Presentation.Godot/Chimera.Presentation.Godot.csproj` or `run_game.bat`.
     - `scripts/sync_lab_sandbox.ps1` dynamically discovers staging libraries and syncs shaders/scenes.
  5. **Verification & Proof Deliverables:**
     - `13/13` green tests in `Chimera.Staging.ContinuousVoxelSliders.csproj` (0-byte GC alloc, monotonic continuity, automated slider law guard).
     - Headless Godot proof screenshot captured in `docs/dashboard/design_lab/testing/11_continuous_voxel_sliders/screenshot_continuous_sliders_proof.png`.
     - Verification dossier logged to `docs/automated_verifications/continuous_voxel_sliders/VERIFICATION_REPORT.md` (ID `VERIF-11`).
     - 1-click batch launcher `Launch_DesignLab_Scenario_11_ContinuousVoxelSliders.bat`.

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 15 - Procedural Macro-Geometry, Continental Geomorphology & Real-Seed Whole-World Lab Unification (DO ALL 15-Scenario Infinite Seed 1337UL Relay)`
- **Origin Chat:** `MINI DESIGN LAB: Procedural Macro-Geometry & Continental Geomorphology`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Pure C# 0-Alloc Continental Geomorphology Engine (`src/Staging/WorldGen/MacroGeometry/`):**
     - `ContinentalNoiseEngine.cs`: 4-octave unmanaged SIMD coordinate evaluator computing Continentalness ($C \in [-1, 1]$), Erosion ($E \in [-1, 1]$), Peaks & Valleys ($PV \in [-1, 1]$), and Cavity & Overhang ($W \in [-1, 1]$) with $C^1$ cubic Hermite spline interpolation for smooth topological transitions.
     - `HydrologicalDrainageGraph.cs`: Dwarf Fortress steepest-descent runoff accumulation solver with Stream Power Law canyon incision ($E = K \cdot A^m \cdot |\nabla z|^n$), tectonic depression pooling, and saddle spillway breaching.
     - `LithologyTalusSolver.cs`: Geological slope transport adhering to material angles-of-repose (Granite/Basalt $80^\circ - 90^\circ$, Sandstone $45^\circ - 65^\circ$, Talus $33^\circ - 38^\circ$, Alluvium $<20^\circ$).
     - `MacroGeometryVolumeGenerator.cs`: 3D voxel density generator with automatic sea-level water table filling ($Y \le 40\text{m} \to \text{LiquidWater}$), passing 11/11 tests in `MacroGeometryTests.cs`.
  2. **Real-Seed Whole-World Infinite Lab Unification (`InfiniteSeedLabWorld.cs` / `.tscn`):**
     - Completely solved the multi-lab isolation dilemma: Replaced synthetic boxed rooms across all scenarios with continuous procedural voxel streaming in Seed `1337UL`.
     - Streaming across 32-bit chunk coordinates ($\pm 2 \times 10^9$ chunks, $\sim 68\text{ million km}$ infinite world) with sub-30ms $5\times 5$ spawn ring pre-warming and object-pooled chunk meshes.
     - Integrated `LabScenarioFormation` registry anchoring scenarios to real geological formations discovered by Chimera Cartographer in Seed `1337UL`:
       - Scenario 01: Grand Lacustrine Lake & Canyon Spillway Dam $(X: 238, Y: 43, Z: 21)$ holding $126,078\text{ m}^3$ of real water.
       - Scenario 02: 70m Basalt Cliff Overhang & Cantilever Shear $(X: 44, Y: 72, Z: -160)$.
       - Scenario 03: Lake 3 Floodplain & Upward Hazard Evacuation $(X: -86, Y: 52, Z: 160)$ holding $13,329\text{ m}^3$ real water.
       - Scenario 04: Cavern 1 Spore Forest Chamber $(X: 56, Y: 4, Z: 248)$.
       - Scenario 05: Basalt Caldera & Subterranean Aquifer $(X: 200, Y: 12, Z: 8)$.
       - Scenario 06: Steep Gorge Stratigraphy & 10-Stage Micro-Fracture $(X: 224, Y: 56, Z: 162)$.
       - Scenario 07: Mountain Massif Z-Slice Fog of War $(X: 56, Y: 32, Z: 248)$.
       - Scenario 08: Vaulted Stone Cavern vs 1x2 Crawlway Psychology $(X: 56, Y: 4, Z: 248)$.
       - Scenario 09: Subterranean Troglodytes Lake Swimming & Wall Climbing $(X: 238, Y: 43, Z: 21)$.
       - Scenario 10: 54m Thermal Stack Airway Chimney $(X: 56, Y: 4, Z: 248)$.
       - Scenario 11: Continuous Voxel Sliders: Moisture Sheen, Turf Wear & Gravel Bed $(X: 0, Y: 65, Z: 0)$.
       - Scenario 12: High-Pressure Geothermal Geyser & Subterranean Aquifer $(X: 152, Y: -28, Z: -136)$.
       - Scenario 14: Master 50-Item Arsenal & 3D Gaussian Splats on Micro-Voxels $(X: 0, Y: 65, Z: 0)$.
       - Scenario 15: Continental Macro-Geometry & Fluvial Incision $(X: 0, Y: 65, Z: 0)$.
  3. **Categorized Minecraft-Style Command Chat [T] / [/]:**
     - Upgraded `MinecraftCommandChat.cs` with down-arrow palette navigation and category groupings (`[§ª Proving Grounds]`, `[Œ World & Geology]`, `[âš™ï¸ Simulation & Physics]`, `[‘ï¸ Vision & Telemetry]`, `[Ž’ Items & Equipment]`, `[›¡ï¸ Automation & Tests]`).
  4. **1-Click Batch Launcher Fleet Modernization:**
     - Updated all 27 `Launch_DesignLab_*.bat` batch files to automatically sync, build, and launch `InfiniteSeedLabWorld.tscn --scenario <id>`, guaranteeing immediate launch into authentic real-seed terrain.
  5. **Hardware GPU Proofs & Dashboard Synchronization:**
     - RTX 3060 Ti Forward+ Vulkan harvested automated proof screenshots and thumbnails across all scenarios into `docs/dashboard/design_lab/testing/` dossiers.
     - Registered scenario 15 in `docs/dashboard/design_lab.html` under `SCENARIOS['15_macro_geometry']` and populated evolution timelines.
  6. **100% Green Verification Suite:**
     - `dotnet test Chimera.sln` passed across all 15 test projects (766/766 tests green, 0 failed, 0-byte steady-state GC alloc).



### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 07 - 3D Subterranean Fog of War, Top-Down 2D HUD Minimap, Real Procedural Seed Terrain & Autonomous Colony Scouts`
- **Origin Chat:** `MINI DESIGN LAB: 3D Subterranean Fog of War (Scenario 07)`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **100% Authentic Procedural Seed Terrain & Caverns (Law IV & Law V Primacy):**
     - Fully purged synthetic flat floors and box mountain rooms.
     - Generates natural rolling stratigraphy (granite, limestone, basalt, loam) via `GeologicalStratigraphyGenerator` (Seed `1337UL`).
     - Carves authentic Dwarf Fortress 3-tier subterranean caverns via `DfCavernStratigraphyGenerator` and `CavernRegionCarver`.
     - Procedural surface spawn resolved via `SpawnPointResolver.FindSafeSurfaceSpawn` with solid footing and 2-block open-air headroom.
  2. **Natural First-Person Vision & Dual-Mode Camera [V]:**
     - Abolished in-world shader darkening in First-Person Hero mode (`u_fog_enabled = false`), restoring natural eye vision.
     - Universal camera toggle [V] switches between Hero First-Person and Commander Orbit mode.
     - In Commander Orbit mode, lowering Z-slice [Q/E] exposes pitch-black cutaway stone (`#08080A`) over unmined subterranean rock and chambers, enforcing strict anti-cheat against cavern scouting.
  3. **Friendly Autonomous Colony NPC Scouts ("Bron", "Thrain", "Vond"):**
     - 3 autonomous friendly scouts with `HumanoidVoxelRigNode` articulated rigs and billboard nameplates.
     - Roam surface terrain and cavern thresholds as dynamic mobile exploration probes (12m radius), updating the shared colony discovery mask in real time.
  4. **Top-Down 2D HUD Minimap Card:**
     - 200x200 pixel HUD panel in top-right displaying unexplored columns in solid black shroud (`#05070A`), explored columns in muted topographical elevation tint, and live active vision circles around Hero and Scouts in vibrant colors.
     - Dynamic vector overlays for Hero heading chevron, Scout pins (S1, S2, S3), and placed stationary Torches.
  5. **Verification & Proof Deliverables:**
     - `Launch_DesignLab_Scenario_07_FogOfWar.bat` 1-click batch launcher.
     - Automated GPU proof script `scripts/run_fog_of_war_proof.ps1` executed cleanly (Exit code 0), harvesting `screenshot_01_undiscovered_mountain.png`, `screenshot_02_illuminated_cavern.png`, and `screenshot_03_cutaway_anticheat_proof.png` to `docs/dashboard/design_lab/testing/07_subterranean_fog_of_war/`.
     - 5/5 green unit tests in `Chimera.Staging.FogOfWar.csproj`; clean solution build with 0 warnings/errors.

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 06 - Real-Seed Embodied Voxel Fracture, 10-Stage Parallax Cracking, Micro-Voxel Viewmodel & DF Cave-In Simulator`
- **Origin Chat:** `LAB: Voxel Fracture & Debris`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Real-Seed Procedural Terrain & Grounded Spawning (Law IV & Law V Primacy):**
     - Completely eliminated synthetic boxed rooms, flat quarry pedestals, and fake bounding-box walls.
     - World generation is 100% driven by `GeologicalStratigraphyGenerator` across a 3D chunk volume ($Y \in [-2..3]$) with authentic natural surface elevations and strata.
     - Grounded avatar surface spawning resolved via `SpawnPointResolver.FindSafeSurfaceSpawn` with 2-block open headroom and automatic hero orientation facing the highest local natural hillside slope ($3.5\text{m}$ cardinal probe).
     - Live dynamic seed reshuffling supported via `Key.X` (`ReseedWorld()`) and HUD button `Ž² Re-Seed [X]`.
  2. **Dwarf Fortress Structural Integrity & Cave-In Simulation (Law XI Primacy):**
     - Integrated `DfStructuralIntegrityScanner.ScanAndExecuteCaveIns` into `DeliverMiningStrike()`. Excavating rock beneath unsupported overhangs or cavern ceilings calculates cantilever beam shear limits ($L_{\text{crit}} = \sqrt{\frac{\sigma_b t}{3 \rho g}}$) and dynamically drops unsupported ceiling voxels as kinetic debris, updating HUD alert telemetry with gravitational collapse energy in Joules.
  3. **Embodied Micro-Voxel First-Person Viewmodel & Conserved Mass (Law IX & Law X Parity):**
     - Authored `HeroFirstPersonArmNode3D` with fully sculpted micro-voxel pickaxe (smooth wooden haft, saddle leather grip, bronze pommel, forged curved steel chisel beak, CCW winding, zero sawtooth artifacts).
     - Strictly enforced camera mutual exclusion in `CameraController.cs` to eliminate ghost puppet meshes in 1st person.
     - `UniversalKineticStrikerEngine` computes dynamic shear stress $\tau = \frac{p \cdot s}{A \cdot dt}$ from kinetic energy $E_k = \frac{1}{2} m v^2$, tip contact area $A_{\text{tip}}$, and blade sharpness. Bare hands striking granite reflect flesh recoil (high deflection, zero fracture).
     - In-world whetstone grinding `[K]` hones contact area ($45\text{mm}^2 \to 11\text{mm}^2$) while grinding away tip micro-voxels and shedding tool mass ($m = \sum V_i \rho_i$).
  4. **10-Stage Progressive Cracking & Acoustic Impedance:**
     - 10-stage Voronoi sub-surface parallax cracking overlay (`voxel_damage_crack.gdshader`) projecting apparent fracture depth up to 8cm into the block matrix.
     - Directional rock spall particles ejected along surface hit normals with authentic material albedo colors.
     - Longitudinal acoustic strike pitch variation based on material acoustic impedance $c = \sqrt{E / \rho}$ via procedural `AudioStreamGeneratorPlayback`.
  5. **Verification & Proof Deliverables:**
     - Automated GPU proof screenshot captured to `docs/dashboard/design_lab/testing/06_voxel_damage_cracking/proof_hero_cracking_stage.png` (739 KB).
     - Updated scenario specification dossier `docs/dashboard/design_lab/testing/06_voxel_damage_cracking/README.md`.
     - 21/21 tests green in `Chimera.Staging.VoxelFracture.csproj`.
     - 1-click batch launcher `Launch_DesignLab_Scenario_06_Fracture.bat` operational.

---

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Chimera Seed Cartographer, Far-LOD Horizon Impostors, Tactical Cavern Sonar Mini-Map, 53-Item Hotbar & Moondream Vision Patrol (DO ALL 5-Sprint Relay + Continuation)`
- **Origin Chat:** `LAB: Chimera Seed Cartographer & Horizon Relay`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **Milestone 1 - Far-LOD Horizon Mountain Impostors (`HorizonMountainEvaluator.cs`, `horizon_mountain.gdshader`, `HorizonMountainImpostorRenderer.cs`):**
     - Pure C# `HorizonMountainEvaluator` queries Cartographer `WorldSeedScanReport` manifests and generates multi-vertex procedural silhouette profiles (`HorizonPeakSilhouette`, 0-byte steady-state GC allocation) for peaks outside the active 128m chunk boundary up to 2,048m away.
     - Rayleigh atmospheric aerial perspective shader (`horizon_mountain.gdshader`) with snowline elevation blending (`u_snowline_y = 74.0`) and 3D proof capture (`docs/dashboard/design_lab/testing/horizon_impostors/screenshot_horizon_mountains.png`, 953 KB).
  2. **Milestone 2 - Cavern 3D Slice / X-Ray Mode & Runic Waypoint Beacons in Cartographer (`InteractiveGuiGenerator.cs`, `cartographer.html`):**
     - Added `[â˜€ï¸ Surface Topo]` vs `[”® Cavern X-Ray]` toggle in `cartographer.html` to reveal subterranean aquifers, deep caverns, and underground lakes with emerald/cyan bioluminescent styling (`docs/dashboard/design_lab/testing/cartographer/screenshot_cartographer_cavern_xray.png`).
     - Added **Dwarven Runic Waypoint Beacons** (`Shift+Click` on map or `“ Beacon` button on any formation card) with `localStorage` persistence per seed, gold diamond rune (`â—†`) canvas rendering, 1-click `/tp X Y Z` copy, and JSON export (`docs/dashboard/design_lab/testing/cartographer/cartographer_clean_proof.png`).
  3. **Milestone 3 & Continuation - Tactical Radar Mini-Map HUD & Multi-Biome Subterranean Cavern Sonar (`MiniMapElevationSampler.cs`, `MiniMapHudNode2D.cs`):**
     - Live 64x64 top-right circular radar HUD (`[N]` toggle) with 16m contour rings, cardinal N/S/E/W compass bezel, and 0-byte `_Draw()` steady-state allocation.
     - Automatically switches to **Subterranean Cavern Sonar Mode** when $Y < Y_{\text{surface}} - 4$, rendering Cavern 1 (Spore Forest), Cavern 2 (Sunken Sea), Cavern 3 (Adamantine Abyss), Magma Sea, Adamantine Spires, and Mineral Veins while masking undiscovered chunks via `SubterraneanFogOfWarEngine` and displaying live `% FoW` exploration telemetry (`docs/dashboard/design_lab/testing/minimap_hud/screenshot_minimap_hud.png`, 802 KB).
  4. **Milestone 4 - 53 Micro-Voxel Blockbench Items in Player Hotbar & Viewmodels (`HeroFirstPersonArmNode3D.cs`, `MainWorld.cs`):**
     - Expanded `HeroFirstPersonArmNode3D.EquipCatalogItem(SimItemArchetypeId)` and `_tactileHotbarHud` in `MainWorld.cs` to support all 53 discrete micro-voxel items across keys `1â€“9`, double-tap Tier 2 (`Slots 10â€“18`), and mouse wheel cycling (`Slots 1â€“53`), feeding physical mass, contact area, and sharpness directly into `UniversalKineticStrikerEngine` (`docs/dashboard/design_lab/testing/hotbar_items/screenshot_hotbar_items.png`, 784 KB).
  5. **Milestone 5 - Local Moondream AI Vision Critic Patrol (`scripts/patrol_moondream_vision_critic.ps1`):**
     - Built autonomous offline visual critic harness auditing proof screenshots against 4 optical invariants (file integrity, aspect ratio, Shannon color entropy, and local Ollama `moondream:latest` multimodal inspection) writing `docs/dashboard/design_lab/testing/vision_critic_report.json`.
  6. **3-Milestone Coverage Matrix 100% Green DO ALL Relay (Milestones 6â€“8):**
     - **Milestone 6 (`MechanicalAndMinecartPresenter.cs`):** Actualized `DfMechanicalPowerGrid`, `DfMachineComponent`, `DfMinecart`, and `DfMinecartKinematicsEngine` in 3D with an 8-paddle oak/iron waterwheel, interlocking brass gear assembly with clutch toggle, Archimedes screw pump, 6m x 6m rail loop, and 60Hz forged iron minecart with rotating spoked wheels and gold/magma ore payload (`docs/dashboard/design_lab/testing/mechanical_minecarts/screenshot_mechanical_minecarts.png`).
     - **Milestone 7 (`HumanoidVoxelRigNode.ApplyRunicGraftAndAlchemy`):** Actualized `RunicAugmentationRegistry` and `FantasyAlchemicalRegistry` on 3D humanoid rigs with Dwarven Clockwork Arm, Mythril Runic Spine dorsal vertebral brace, faceted Dragon-Eye jewel, and live 2-compartment pharmacokinetic `C_p(t)` telemetry (`docs/dashboard/design_lab/testing/runic_alchemy/screenshot_runic_alchemy.png`).
     - **Milestone 8 (`ApexCavernEcologyPresenter.cs`):** Actualized `DropbugAmbushEngine`, `CentipedeKinematicsEngine`, `VultureKinematicsAndHarpoonEngine`, and `ScavengerTribeAndBallisticsEngine` with multi-limb 3D voxel rigs (`docs/dashboard/design_lab/testing/apex_ecology/screenshot_apex_ecology.png`).
  7. **Wiki & Architecture Verification:**
     - Updated `wiki/presentation/presentation_coverage_matrix.md` to **28/28 Fully Actualized Green Systems (0 Yellow)** and created `.agents/skills/chimera-do-all/SKILL.md` codifying the `DO ALL` autonomous relay protocol.
     - 20/20 targeted Cartographer/Horizon/MiniMap unit tests passing; 508/508 solution tests green.

---

### [HAND-BACK — ARCHIVED BY COMMANDER]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 14 - 3D Gaussian Splatting & Micro-Voxel Asset Studio: Dynamic Rigging, Autonomous Multi-Sprint Parity & Visual Synthesis`
- **Origin Chat:** `LAB: 3D Gaussian Splatting & Micro-Voxel Asset Studio`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `READY FOR COMMANDER ARCHIVE`
- **Summary of Verification & Breakthroughs:**
  1. **High-Fidelity Discrete Micro-Voxel Sculptors (Law X & Law IV Parity):**
     - Authored specialized procedural micro-voxel sculptors replacing coarse placeholders across Master Catalog items:
       - `DwarvenPickaxeSculptor.cs`: 1,726 discrete micro-voxels, curved chisel beak, gold runes, bog-oak haft, diamond leather wrap.
       - `DwarvenBattleaxeSculptor.cs`: 1,850 micro-voxels, sweeping double-bearded crescent felling blade, rear armor-piercing spike.
       - `DwarvenWarhammerSculptor.cs`: 1,750 micro-voxels, massive octagonal forged striking head, cheek runes, raven's beak spike.
       - `DwarvenSwordSculptor.cs`: 1,600 micro-voxels, double-edged diamond blade with central fuller, winged runic crossguard, adamantine wafer mode.
       - `DwarvenArmamentSculptor.cs`: Round shield (rimmed oak with steel boss), hunting crossbow (recurve steel prod), boar spear.
       - `DwarvenRelicsSculptor.cs`: Clockwork core, soul lantern, dwarven ale flagon, bronze smithing hammer.
  2. **Law X Art Theory & Chromatic Extrusion:**
     - Connected `PixelArtRasterizer.cs` and `MicroVoxelExtruder.cs` with 3:1 WCAG contrast edge-beveling, +H warm highlights, -H cool indigo ambient shadows, and selective outlining across all 53 catalog items.
     - Exported all 53 items to deterministic Blockbench 4.8 `.bbmodel` JSON in `docs/dashboard/design_lab/assets/` with authoritative `GripSocket`, `SheathSocket`, and `PocketSocket` pivots.
  3. **3D Gaussian Splat Surface Conforming Radiance:**
     - `gaussian_splat.gdshader` dual-mode rendering: Mode [2] canonical camera-relative billboarding (`MODELVIEW_MATRIX = VIEW_MATRIX * mat_world`), Mode [3] surface-conforming anisotropic metallic sheen ($e^{-3.2 r^2}$, $0.35\text{mm}$ offset).
     - Blittable unmanaged struct anchor tables (`GaussianSplatAnchorTable.cs`) achieving 0-byte steady-state GC alloc and 300+ FPS radiance.
  4. **Playable Turntable & Proof Verification:**
     - Scenario 14 playable via `Launch_DesignLab_Scenario_14_SplattingStudio.bat` with hero avatar WASD flight, mouse freelook with captured cursor (ESC release), and [V] camera mode swap.
     - Captured automated GPU proof screenshots to `docs/dashboard/design_lab/testing/14_gaussian_splat_asset_studio/`.
     - 20/20 tests passing in `Chimera.Staging.AssetStudio.csproj`; 515/515 tests passing in `Chimera.Tests.csproj` (all green).
     - Logged full gap analysis convergence to `docs/GAP_ANALYSIS_LATEST.md`.
  5. **Master 53-Item Tactile Viewmodel & Cavern Wildlife Integration:**
     - Ingested 5-class kinematic swing poses into `HeroFirstPersonArmNode3D.cs` (Chopping, Thrusting, Slashing, Shield Guard, Engineering/Utility).
     - Superimposed Mode [3] surface-conforming 3D Gaussian Splat sheen overlay onto viewmodel tool root.
     - Verified end-to-end tactile hotbar synchronization in `MainWorld.cs` and harvested verified GPU screenshot in `docs/dashboard/design_lab/testing/hotbar_items/screenshot_hotbar_items.png`.
     - Coupled Cavern Layer 1 troglodytes to dynamic in-situ voxel floodwater levels, enabling emergent canopy evacuation during subterranean aquifer breaches.
     - Updated presentation coverage matrix in `wiki/presentation/presentation_coverage_matrix.md` and compiled 63 wiki pages into `wiki/index.html`.

---

## 0b. Archived Sprint Hand-Backs (Ingested by Commander)

### [ARCHIVED - 2026-11-12]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 15b - InfiniteSeedLabWorld Harness: Radial Spawn Pre-Warming, Dynamic 60Hz Chunk Horizon Streaming & Seed Hotswap`
- **Origin Chat:** `MINI DESIGN LAB: Procedural Macro-Geometry & Continental Geomorphology`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED (Ingested by Commander)`
- **Summary of Verification & Breakthroughs:**
  1. **Universal High-Speed Infinite-Seed Lab World Harness (`InfiniteSeedLabWorld.cs`):**
     - Completely eliminates the legacy fixed-boundary boxes across all labs.
     - **Sub-Second Bootup via Radial Spawn Pre-Warming:** Synchronously generates and meshes the immediate $5\times5$ chunk neighborhood (radius = 2 chunks = 25 chunks = 80m x 80m) in ~30ms during `_Ready()`, placing the hero avatar on solid ground at authentic procedural elevation ($Y_{\text{surface}} + 2.5\text{m}$) with zero void delay.
     - **60Hz Dynamic Horizon Streaming:** Uses `VoxelChunkStreamer` and `VoxelWorld` to continuously evaluate and load chunks up to `RenderDistance = 6..10` (96m - 160m) while moving, recycling out-of-range chunk meshes into a node pool (`_recycledChunkNodes`) for 0-byte steady-state GC alloc.
     - **Seed Hotswapping:** Command `/seed <val>` instantaneously clears active chunk meshes and re-seeds the entire world on-the-fly across the 64-bit seed space ($1.84\times 10^{19}$ worlds).
  2. **Scenario 15 Integration:**
     - `MacroGeometryProvingGround.cs` inherits from `InfiniteSeedLabWorld`, infusing continental massifs, Stream Power Law river gorges, and depression lakes across infinite horizon terrain.
  3. **Verification & Proof Deliverables:**
     - Fresh GPU screenshots captured from streaming horizon: `screenshot_01_macro_mountains.png`, `screenshot_02_river_gorge_incision.png`, `screenshot_03_depression_lake.png`, `screenshot_exit_proof.png`, and `thumbnail.png`.
     - 10/10 green tests in `Chimera.Staging.MacroGeometry.csproj`.
     - Clean compilation in `Chimera.LabSandbox` with 0 errors.

### [ARCHIVED - 2026-11-12]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 15 - Procedural Macro-Geometry, Continental Geomorphology, Fluvial Incision & Down-Arrow Categorized Command Chat`
- **Origin Chat:** `MINI DESIGN LAB: Procedural Macro-Geometry & Continental Geomorphology`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED (Ingested by Commander)`
- **Summary of Verification & Breakthroughs:**
  1. **Pure C# Continental Geomorphology Engine (`ContinentalNoiseEngine.cs`, `HydrologicalDrainageGraph.cs`, `LithologyTalusSolver.cs`):**
     - 4-octave SIMD/FastNoise coordinate evaluation with Cubic Hermite Splines ($C^1$ continuity, zero stepping terracing).
     - Continentalness ($C \in [-1, 1]$) generating ocean basins to alpine massifs ($Y = 120\text{m} - 240\text{m}$).
     - Continuous 3D density noise producing natural stone arches, hollow cantilever overhangs, and cliffside caves.
     - D8 steepest-descent runoff routing conserving 100% of rainfall inflow.
     - Stream Power Law canyon incision ($E = K \cdot A^m \cdot |\nabla z|^n$) carving V-shaped gorges with active water flow.
     - Tectonic depression lake solver pooling water bodies up to lowest saddle pass spillway breaches.
     - Lithology slope transport enforcing physical angles of repose ($85^\circ$ basalt spires, $60^\circ$ sandstone walls, $35^\circ$ scree talus aprons, $<20^\circ$ alluvial soil).
  2. **Categorized Minecraft-Style Command Chat Overlay [T] / [/] with Down-Arrow Command Menu:**
     - Mined AAA/indie best practices for command consoles (Minecraft, WorldEdit, VS Code palette).
     - Hitting **[T]** or **[/]** opens command line; hitting **[â†“ Down Arrow]** pops up the **Categorized Command Palette**.
     - Grouped into 6 colored domain badges: Œ World & Geology, ŒŠ Hydrology & Fluids, ”¬ Physics & Atmosphere, ‘¤ Avatar & Kinematics, ‘ï¸ Visuals & Overlays, and âš™ï¸ System & Lab Controls.
     - Real-time substring filtering, [Up / Down] selection, [Tab / Enter] auto-completion, and click support.
  3. **Verification & Proof Deliverables:**
     - `10/10` tests passing in `src/Staging/WorldGen/MacroGeometry/Chimera.Staging.MacroGeometry.csproj` (0-byte steady-state GC alloc).
     - `dotnet build Chimera.sln --no-incremental` built cleanly with 0 errors.
     - Real hardware GPU proof screenshots in `docs/dashboard/design_lab/testing/15_procedural_macro_geometry/`: `screenshot_01_macro_mountains.png`, `screenshot_02_river_gorge_incision.png`, `screenshot_03_depression_lake.png`, `screenshot_04_lithology_talus.png`, `screenshot_exit_proof.png`, and `thumbnail.png`.
     - Verified 1-click batch launcher `Launch_DesignLab_Scenario_15_MacroGeometry.bat` and updated `design_lab.html`.

### [ARCHIVED - 2026-11-12]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 14 - 3D Gaussian Splatting & Micro-Voxel Asset Studio: Master Dwarven Runic Pickaxe & Avatar Navigation Controls`
- **Origin Chat:** `LAB: 3D Gaussian Splatting & Micro-Voxel Asset Studio`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED (Ingested by Commander)`
- **Summary of Verification & Breakthroughs:**
  1. **Standard Avatar Locomotion & Freelook Controls (Law VIII):**
     - Replaced turntable-only drag controls with full avatar navigation matching in-game kinematics:
       - Viewport click: captures mouse freelook (`Input.MouseModeEnum.Captured`), [ESC] releases.
       - Locomotion: [W, A, S, D] forward/strafe, [Space] elevate/jump, [Ctrl] descend/crouch, [Shift] sprint boost (2.8x).
       - Camera swap: [V] toggles between Hero Avatar Navigation (free inspection flight) and Commander Orbit (turntable inspection).
  2. **Master Dwarven Runic Pickaxe ("Khazalid War-Mattock") Sculptor (`DwarvenPickaxeSculptor.cs`):**
     - Mined art references from WÄ“tÄ Workshop (Tolkien Dwarven Mattocks), Warhammer Dawi, and ArtStation.
     - 1,726 discrete micro-voxels (4.2mm fidelity) adhering strictly to Law X hue-shifted ramps:
       - Octagonal petrified Bog Oak haft (`#1E130B` to `#543722`) with 3D cross-laced saddle-leather diamond wrap and stitch cords (`#A66436`).
       - Twin steel side langet reinforcement straps with gold rivet studs (`#FFD700`).
       - Forged high-carbon steel collar (`#1C222B` to `#47566E`) with inscribed glowing golden Khazalid runes (`#FFF275`).
       - Gracefully arced downward chisel beak with 3:1 contrast razor-honed cutting edge (`#EBF4FC`).
       - Faceted square-faced dwarven war-hammer rear counter-poll with chamfered cheek.
       - Octagonal cast bronze pommel (`#B87333`) with hardened steel pyramid breaker spike.
  3. **Forensic Resolution of Pink/Salmon Discoloration Defect:**
     - Identified 8-bit color shift mismatch: `ToolMicroVoxel.ColorRgba` was stored as `0xAARRGGBB` but unpacked as `0xRRGGBBAA`. The alpha byte `0xFF` was assigned to Red, forcing Red = 1.0 on all metals. Corrected in `GaussianSplatAnchorTable.cs`, `BlockbenchModelExporter.cs`, and `GaussianSplatAssetViewer.cs`.
  4. **3D Gaussian Radiance Shader Refinement:**
     - Fixed MultiMesh spherical billboarding in `gaussian_splat.gdshader` using canonical camera-relative transform.
     - Mode [1]: Pure retro micro-voxel geometry.
     - Mode [2]: Luminous, camera-facing 3D Gaussian Splat hologram (1,726 points).
     - Mode [3]: Hybrid Splat-On-Voxel with surface-conforming anisotropic metallic sheen ($e^{-3.2 r^2}$, $0.35\text{mm}$ offset).
  5. **Verification & Proof Deliverables:**
     - `19/19` tests passing in `src/Staging/AssetStudio/Chimera.Staging.AssetStudio.csproj`.
     - `481/481` tests passing in `Chimera.sln`.
     - Fresh GPU proof screenshots captured in `docs/dashboard/design_lab/testing/14_gaussian_splat_asset_studio/`: `screenshot_01_micro_voxel_mesh.png`, `screenshot_02_gaussian_splats_cloud.png`, `screenshot_03_hybrid_photoreal_splats.png`, and `thumbnail.png`.
     - Verified 1-click launcher `Launch_DesignLab_Scenario_14_SplattingStudio.bat`.

### [ARCHIVED - 2026-11-12]
- **Sprint Name:** `DESIGN LAB & R&D: Mandatory Real-Seed Invariant, Multi-Test Scenario 09 Cavern Biosphere, Scenario 03 Natural Ravine & Individual Lab History Architecture`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Isolated Deep-Sim)`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED (Ingested by Commander)`
- **Summary of Verification & Breakthroughs:**
  1. **Mandatory Real-Seed Whole-World Testbed Invariant Codified:**
     - Enforced Law IV & Law V Primacy: prohibited all artificial boxed rooms (`Math.Abs(x) == 16`) across all lab proving grounds.
     - Added automated architectural test `ProvingGroundsMustComplyWithRealSeedWorldInvariant` in `src/Chimera.Tests/ContractsAndArchitectureTests.cs`.
     - Ingested Incident #011 into `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` and updated `.agents/skills/chimera-invariants/SKILL.md`.
     - Retained strict compliance with `AGENTS.md` line diet (< 120 lines, currently 119 lines).
  2. **Scenario 09 (Subterranean Troglodytes) Multi-Test Real-World Cavern:**
     - Created `Test 2: Real-World Cavern Biosphere` in `src/Chimera.Presentation.Godot/Scripts/Scenes/TroglodyteProvingGround.cs`.
     - 5x5 chunk volume (80m x 48m x 80m) generated via `GeologicalStratigraphyGenerator` and `CavernRegionCarver` with `DfCavernStratigraphyGenerator(worldSeed: 1337UL)`.
     - Zero perimeter boundary walls; bounded organically by limestone/granite geological strata with > 15m solid rock ceiling.
     - Natural groundwater aquifer lake with true `MaterialId.LiquidWater` fluid voxels (depth 7), basalt bottom, and moist spore silt shore.
     - Wild Tower Cap groves rooted in cavern soil with 16m canopy lighting.
     - Dual-test hot-swappable architecture (`[F2]` toggle or Command Chat `[T]` `/test 1` and `/test 2`).
     - Automated GPU proof harvesting on RTX 3060 Ti Vulkan: `screenshot_troglodytes_04_realworld_cavern.png` and `screenshot_troglodytes_05_procedural_lake.png`.
     - Batch launchers: `Launch_DesignLab_Scenario_09_Troglodytes_RealWorld.bat` and updated `Launch_DesignLab_Scenario_09_Troglodytes.bat`.
  3. **Scenario 03 (Emergent Natural Hazards) Continuous Ravine Watershed:**
     - Replaced the $33 \times 33$ box in `NaturalHazardProvingGround.cs` with a continuous meandering natural ravine cut through 5x5 chunks of procedural terrain (Seed: 1337UL).
     - Curvilinear path spanning $Z \in [-26, 28]$ following $X_{\text{center}}(z) = \text{MathF.Sin}(z \cdot 0.12f) \cdot 2.5f$ with gentle southward drainage slope ($Y = 8\text{m} \rightarrow 7\text{m}$) into a wide alluvial wash ($Z \ge 16$).
     - High basalt climbing spires and granite arch rise naturally from the canyon bed.
     - Upgraded quarry amphitheater mode to semicircular radial bowl geometry ($R \le 20\text{m}$) without square box cuts.
     - Updated `docs/dashboard/design_lab/testing/03_natural_hazard_sensing/README.md` with Iteration 4 and controls.
  4. **Individual Lab History Encapsulation in Design Lab Console:**
     - Removed the redundant, confusing global multi-lab timeline section from `docs/dashboard/design_lab.html`.
     - Encapsulated all evolution history strictly *within* the respective labs: populated dedicated `timeline: [...]` arrays for all 17 proving grounds, rendering newest iterations at the top and pushing older iterations down so users scroll down to see the lab's evolution.
  5. **Mainline & Presentation Health:**
     - Resolved temporary interface compilation errors in `MainWorld.cs` (ShearYield, DfStrikeResultType).
     - Full solution builds in < 1s with 0 errors.
     - 100% green test suite: **727/727 tests passing** across `Chimera.sln`.

---

## 0b. Archived Sprint Hand-Backs (Ingested by Commander)

### [ARCHIVED - 2026-11-11]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 14 - 3D Gaussian Splatting & Micro-Voxel Asset Studio (Dynamic Rigging & Visual Synthesis)`
- **Origin Chat:** `LAB: 3D Gaussian Splatting & Micro-Voxel Asset Studio`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED (Ingested by Commander)`
- **Verification Evidence:**
  - 19/19 tests green in `src/Staging/AssetStudio/` (`Chimera.Staging.AssetStudio.dll`).
  - 480/480 tests green across `src/Chimera.Tests/` (`Chimera.Tests.dll`).
  - 0-byte steady-state GC allocation verified across 100 ticks in `GaussianSplatAnchorTable.GenerateFromVoxels`.
  - Law X (Voxel Asset Artistry & Pixel-Theory Standard) 3:1 contrast edge beveling verified with WCAG relative luminance contrast $C \ge 3.0:1$ on warm highlights (+H) and cool shadows (-H).
  - Complete 53-item catalog from `docs/MASTER_ITEM_REGISTRY.md` exported as standard Blockbench 4.8 `.bbmodel` JSON files with authoritative bone pivots (`GripSocket`, `SheathSocket`, `PocketSocket`) in `docs/dashboard/design_lab/assets/<item_key>.bbmodel`.
  - 3-Mode Interactive 3D Turntable & Radiance Viewer (`GaussianSplatAssetViewer.tscn`).
  - Godot 4.7.2 Mono verification exit code 0.
  - Automated proof screenshots harvested in `docs/dashboard/design_lab/testing/14_gaussian_splat_asset_studio/`.
  - 1-click batch launcher `Launch_DesignLab_Scenario_14_SplattingStudio.bat`.
  - Registered Scenario 14 in `docs/dashboard/design_lab.html`.

### [ARCHIVED - 2026-11-11]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 03 - Real-Seed Mountain Dam Breach, Wide-Watershed Hydrology, Anti-Den Hazard Sensing & Pascal U-Bend Siphon Burrows`
- **Origin Chat:** `2 - DESIGN LAB & R&D / MINI DESIGN LAB: Natural Hazard Sensing`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED (Ingested by Commander)`
- **Verification Evidence:**
  - 14/14 tests green in `src/Staging/RainWorldEcology/` (`RainWorldEcology.dll`).
  - 689/689 tests green across full `Chimera.sln`.
  - 0-byte steady-state GC allocation verified across 1,000 discrete ticks.
  - Eliminated all artificial bounding box limits (`Math.Abs(nx) > 15` cutoff); fluid flows across full active watershed (48m x 48m) with continuous discrete 0-7 cellular volume conservation.
  - Authentic procedural terrain generation from world seed `1337UL` via `GeologicalStratigraphyGenerator` & `CavernRegionCarver` across multi-chunk region (`ChunkCoord(-2, -1, -3)` to `(2, 4, 2)`).
  - In-world physical pickaxe dam breach: user left-clicks destructible sandstone moraine retaining wall at Z = -10 to release mountain lake reservoir downhill into the canyon wash.
  - Simulation Pause/Unpause hotkey `[P]` (Law VIII Anti-Fake-Control compliant) with live HUD feedback.
  - Dynamic animal hazard sensing: rising water pressure triggers high-ground ascent navigation (+Y gradient) and vertical wall-climbing on 90Â° basalt spires; seismic tremors trigger cantilever overhang evacuation.
  - Authentic DF TEST Pascal diving bell burrow: badgers excavate downward entrance shaft, low siphon crawlway, upward chimney, and vaulted 2x2 dry living chamber with unvented solid roof. Fluid physics naturally prevents water from entering the elevated dome without fake hardcoded exclusion boxes.
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`NaturalHazardProvingGround.tscn`).
  - Fresh GPU proof screenshots harvested in `docs/dashboard/design_lab/testing/03_natural_hazard_sensing/`: `screenshot_hazard_01_initial.png`, `screenshot_hazard_02_flood_evac.png`, `screenshot_hazard_03_tremor_evac.png`, and `screenshot_hazard_proof.png`.
- **Ingested Deliverables:**
  - `src/Chimera.Presentation.Godot/Scripts/Scenes/NaturalHazardProvingGround.cs`: Updated real-seed proving ground with wide-watershed hydrology, pickaxe dam breach, `[P]` pause, and diving bell siphon physics.
  - `Launch_DesignLab_Scenario_03_Hazards.bat`: 1-click batch launcher.
  - `docs/dashboard/design_lab/testing/03_natural_hazard_sensing/`: Dossier with README, layout JSON, vector thumbnail, and proof screenshots.
  - `docs/dashboard/design_lab.html`: Registered Scenario 03 and updated timeline stream.

### [ARCHIVED - 2026-11-11]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 05 - Real-Seed Volcanic Caldera, In-World Pickaxe Breach, Embodied Agency (Law VIII & IX) & Geothermal Hydrology`
- **Origin Chat:** `LAB: Geothermal Magma & Steam`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED (Ingested by Commander)`
- **Verification Evidence:**
  - 72/72 tests green in `src/Staging/DwarfFortress/` (`Chimera.Staging.DwarfFortress.Tests.dll`).
  - 0-byte steady-state GC allocation verified across 1,000 discrete ticks.
  - Authentic procedural terrain generation from world seed `1337UL` via `GeologicalStratigraphyGenerator` spanning 48x48m multi-strata terrain (no artificial box rooms).
  - Law VIII Anti-Fake-Control compliance: `SPACE` is strictly JUMP; in-world granite barrier breach via pickaxe mining or UI button; zero fake spawn hotkeys.
  - Law IX Embodied Agency: `HeroFirstPersonArmNode3D` with micro-voxel pickaxe and 3-phase kinematic strike animation.
  - Continuous 0-7 cellular hydrology coupled with 3D Fourier conduction ($dQ/dt = -k \nabla^2 T$), progressive latent heat boiling, and solid obsidian pillow-lava shelf expansion.
  - Minecraft-style F3 Diagnostic HUD with live FPS monitoring and coordinates permanently visible in proof screenshots.
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`MagmaSteamProvingGround.tscn`).
  - Fresh GPU proof screenshots harvested in `docs/dashboard/design_lab/testing/05_geothermal_magma_and_steam/`: `screenshot_magma_caldera.png` and `screenshot_steam_explosion.png`.
- **Ingested Deliverables:**
  - `src/Chimera.Presentation.Godot/Scenes/MagmaSteamProvingGround.tscn` & `MagmaSteamProvingGround.cs`: Updated real-seed proving ground with embodied pickaxe, F3 HUD, and un-faked in-world barrier breach.
  - `Launch_DesignLab_Scenario_05_Magma.bat`: 1-click batch launcher.
  - `scripts/run_magma_steam_proof.ps1`: Automated proof harvester script.
  - `docs/dashboard/design_lab/testing/05_geothermal_magma_and_steam/`: Dossier with README, layout JSON, vector thumbnail, and proof screenshots.
  - `docs/dashboard/design_lab.html`: Registered Scenario 05 and updated timeline stream.

### [ARCHIVED - 2026-11-11]
- **Sprint Name:** `MINI DESIGN LAB: Master Specimen Hub & Living Menagerie (All Creations Online & Procedural Grounding)`
- **Origin Chat:** `4 - ASSET STUDIO & 3D DESIGN / MINI DESIGN LAB: Master Specimen Hub`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED (Ingested by Commander)`
- **Ingestion & Verification Summary:**
  - Complete 3D Living Menagerie facility (`MasterSpecimenHub.cs` / `MasterSpecimenHub.tscn`) excavated from real procedural seed `1337UL` in Cavern Layer 1 ($Y = 12\text{ to }25$).
  - 4 tempered-glass containment terrariums running live, online simulations side-by-side in continuous 60Hz discrete physics:
    1. **Tank 1 (Fauna):** Subterranean Troglodyte Eco with Tower Cap fungal tree, buoyant swimming in water canal, dynamic climbing.
    2. **Tank 2 (Anatomy):** Humanoid Anatomical Suite with 4 live breathing phenotypes (Human, High Elf, Dwarf, Goblin), continuous facial morphing (ears, jaw, nose), 5-digit articulated hands with Two-Bone analytical IK, wearable pockets.
    3. **Tank 3 (Flora):** Cavern Flora Vivarium with Plump Helmet fungal clusters on moist silt and bioluminescent spore cloud particle systems.
    4. **Tank 4 (Thermal):** Geothermal Caldera with basalt magma pool, dynamic heat glow, and high-pressure steam geyser eruptions.
  - Central elevated observation catwalk with hero avatar first-person locomotion and observation terminals.
  - Law VIII standard controls & Law X pixel art hotbar: WASD walk, Space jump, Shift sprint, `[V]` / `[F5]` camera swap, `[C]` cycle Lock-On Specimen Focus Camera (eye-level observation in front of each glass cage), `[1-9]` / Mouse Wheel Minecraft-style 9-slot Hotbar HUD (`TactileHotbarHud.cs`) with 32x32 procedural pixel-art tool icons (`PixelArtToolIconGenerator.cs`), and Minecraft-style Command Chat `[T]` / `[/]` (`MinecraftCommandChat.cs`) for all simulation overrides (/focus, /surge, /morph, /spore, /steam, /feed). All debug F-keys permanently removed from character locomotion.
  - 100% test pass: 458 tests passing in `Chimera.Tests.dll`, 14 tests passing in `Chimera.Staging.AssetStudio.dll`.
  - Automated proof verification: 4 multi-angle hardware GPU screenshots captured to `docs/dashboard/design_lab/testing/master_specimen_hub/` (835KB to 958KB rich captures with full exhibition gallery lighting).
  - 1-click launcher verified: `Launch_Master_Specimen_Hub.bat` and PowerShell harvester `scripts/run_master_specimen_hub_proof.ps1`.
  - Protocol handler registered: `chimera://launch/specimen_hub` with strict loud-failure validation in `chimera_protocol_handler.bat` and verified by xUnit architecture test `DesignLab_ProtocolHandler_MustRouteAllDashboardScenarios_WithNoSilentFallback`.
  - Integrated into `MainMenu.cs` with premier menu button and featured at the top of `docs/dashboard/design_lab.html`.

### [ARCHIVED - 2026-11-11]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 10 - Thermal Stack Chimney & Subterranean Airway Proving Ground`
- **Origin Chat:** `LAB: Thermal Stack Chimney & Subterranean Airway Proving Ground`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED (Ingested by Commander)`
- **Ingestion & Verification Summary:**
  - 72/72 tests green in `src/Staging/DwarfFortress/Chimera.Staging.DwarfFortress.Tests.csproj` (including 6 dedicated tests in `ThermalStackAirwayTests.cs` verifying stack pressure math, 0-byte GC alloc, breach collapse, CO2 dynamics, and hazard sentinels).
  - Pure C# 10Hz atmosphere solver (`ThermalStackAirwaySolver.cs`) under Law I (Model-View Invariant, zero Godot references, zero heap allocation).
  - Physical stack effect pressure: $\Delta P = \Delta \rho \cdot g \cdot H = 395.5\text{ Pa}$ from $T_{amb}=293.15\text{ K}$ and $T_{hearth}=750\text{ K}$ across 54m chimney column.
  - 3.28 m/s airflow sweep through Intake (-12) -> Drift -> Sump (0) -> Hearth (+12) -> Chimney (+35), entraining and flushing Choke Damp (CO2) whenever $v_{draft} > 2.0\text{ m/s}$.
  - Flue breach collapse: mining basalt flue walls causes draft pressure to collapse, dropping velocity below 2.0 m/s and allowing suffocating Choke Damp to re-accumulate. Patching with basalt restores seal and restores draft.
  - Law VIII Tactile Hotbar Arsenal: Slot 1 Iron Pickaxe, Slot 2 Basalt Voxel Block, Slot 3 Miner's Safety Torch (flame tilts with draft, snuffs out in Choke Damp), Slot 4 Caged Canary (sings in clean draft, wobbles when flue is breached).
  - Playable 3D proving ground scene `Scenes/ThermalChimneyProvingGround.tscn` and `ThermalChimneyProvingGround.cs` with dynamic `GpuParticles3D` smoke plume, dust draft motes, and CO2 haze.
  - Automated headless screenshot proof verified: `docs/dashboard/design_lab/testing/10_thermal_stack_chimney/screenshot_chimney_proof.png`.
  - 1-click launcher verified: `Launch_DesignLab_Scenario_10_Chimney.bat`.
  - Registered in `docs/dashboard/design_lab.html` under Scenario 10.
- **Mandatory Directives for Commander:**
  1. Ingest `ThermalStackAirwaySolver.cs` into mainline DwarfFortress atmosphere suite when ready for macro-sim integration.
  2. Maintain 0-byte steady-state GC allocation invariant across all atmospheric solvers.
  3. Keep `Launch_DesignLab_Scenario_10_Chimney.bat` active in scenario catalog.

### [ARCHIVED - 2026-11-11]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 09 - Subterranean Troglodyte Wildlife, DF Pressurized Hydrology Coupling & Arboreal Canopy Ecosystem`
- **Origin Chat:** `MINI DESIGN LAB: Subterranean Troglodytes (Cavern Layer 1 Fauna)`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED (Ingested by Commander)`
- **Ingestion & Verification Summary:**
  - 5/5 tests green in `src/Staging/SubterraneanFauna/SubterraneanTroglodyteTests.cs`.
  - Pure C# wildlife kinematics (`TroglodyteState`, `TroglodyteSensoryEvaluator`, `TroglodyteKinematics`) with 0-byte GC delta.
  - Interactive proving ground scene `TroglodyteProvingGround.cs/.tscn` verified in Godot headless (exit code 0).
  - Universal camera swap key invariant `[V]` / `[F5]` verified in `CameraController.cs`.
  - Batch launcher `Launch_DesignLab_Scenario_09_Troglodytes.bat` verified.
- **Mandatory Directives for Commander:**
  1. **Universal Camera Swap Key Invariant (`Key.V` / `Key.F5`):**
     - Commander must ensure all mainline scenes adhere to `[V]` (or `[F5]`) for toggling between Hero First-Person and Commander Orbit mode. `[Tab]` is strictly freed for menu and scene cycling. Already verified in `CameraController.cs`.
  2. **Anti-Fake-Control Mandate (Law VIII):**
     - Out-of-game simulation overrides must never hijack character locomotion keys (`[F]`, `[G]`, `[V]`). Overrides must reside exclusively in Minecraft-style Command Chat `[T]` / `[/]` or in-world physical triggers (e.g. pickaxe-mining the dam wall or striking the 3-second fuse TNT block).
  3. **Continuous 0â€“7 Pressurized Hydrology Coupling:**
     - `DfPressurizedHydrologyEngine` is coupled directly to `VoxelWorld` at 20Hz. All excavations and explosions immediately set sim cells to air (`_hydrologyEngine.SetAir()`), enabling authentic physical fluid cascades.
  4. **Downstream Drainage & River Trench Invariant:**
     - River channels require 1-block freeboard ($Y_{\text{bed}} < Y_{\text{water}} < Y_{\text{bank}}$) and downstream drainage sinks to prevent unnatural stagnant room flooding.
  5. **Pure C# Wildlife Kinematics (`src/Staging/SubterraneanFauna/`):**
     - 64-byte unmanaged `TroglodyteState` struct.
     - 2.4 m/s radial trunk adherence climbing on `WoodTowerCap`.
     - Canopy nesting on glowing `FloraSporeCap` shelves.
     - Archimedes buoyant water swimming ($\rho = 880\text{ kg/m}^3$) and bank-climbing traction.
     - Dynamic hazard sensing grounded in real voxel water submersion (`submersion > 15%`).
- **Deliverables:**
  - `src/Staging/SubterraneanFauna/`: `TroglodyteState.cs`, `TroglodyteSensoryEvaluator.cs`, `TroglodyteKinematics.cs`, `SubterraneanTroglodyteTests.cs`.
  - `src/Chimera.Presentation.Godot/Scenes/`: `TroglodyteProvingGround.tscn`, `TroglodyteProvingGround.cs`.
  - `src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs`: Public `CycleMode()` bound to `Key.V` and `Key.F5`.
  - `Launch_DesignLab_Scenario_09_Troglodytes.bat` & `Launch_DesignLab_Scenario_05_Troglodytes.bat`.
  - `docs/dashboard/design_lab/testing/09_subterranean_troglodytes/`: README (4-iteration timeline), scenario JSON, thumbnail, and proof screenshots.
  - `docs/dashboard/design_lab.html`: Scenario 09 inspector with interactive controls and 4-stage iteration timeline.

### [ARCHIVED - 2026-11-11]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 11 - 12-Byte Continuous Voxel Slider Architecture, Smooth Hydrology & Isolated Lab Presentation Sandbox`
- **Origin Chat:** `LAB: Continuous Voxel Slider Architecture, Smooth Hydrology & Isolated Lab Sandbox`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Mandatory Directives for Commander:**
  1. **Isolated Lab Presentation Sandbox (`src/Staging/_LabPresentationSandbox/`):**
     - Completely decouples all Mini Design Lab staging testbeds from `src/Chimera.Presentation.Godot/Chimera.Presentation.Godot.csproj` and `run_game.bat`.
     - Repeatable synchronization script: `scripts/sync_lab_sandbox.ps1` dynamically discovers staging C# projects, syncs shaders/scenes, builds `Chimera.LabSandbox.csproj`, and launches standalone Godot instances.
     - Scaffolder `scripts/scaffold_mini_design_lab.ps1` updated to target the isolated sandbox by default.
  2. **Option A - 12-Byte Per-Voxel Packed Slider Vector (`src/Staging/ContinuousVoxelSliders/`):**
     - Upgraded 12-byte `ContinuousVoxel` unmanaged struct (Pack = 1, exactly 12 bytes):
       * `MaterialId Material` (2 bytes, ushort)
       * `ushort TemperatureK` (2 bytes)
       * `byte Bioluminescence` (1 byte)
       * `VoxelFlags Flags` (1 byte)
       * `byte LightLevel` (1 byte)
       * `byte FluidVolume` (1 byte: continuous 0..255 depth at 3.9mm precision)
       * `VoxelSliderVector Sliders` (4 packed slider bytes [0..255] normalized to [0.0..1.0]):
         - `MoistureSlider` (0.0 bone dry <-> 1.0 saturated mud): Drives soil darkening, specular wetness, and continuous movement drag in `AabbVoxelCollider`.
         - `FloraTurfGrowthSlider` (0.0 bare soil <-> 0.3 sprouts <-> 1.0 lush turf): Continuous growth from moisture/light; smoothly worn down to 0.0 under repeated pawn footsteps (emergent dirt pathways).
         - `AggregateGravelSlider` (0.0 loam <-> 1.0 gravel): Shifted dynamically by hydrological water erosion (fluvial scour washing silt away); governs tool dulling in `UniversalKineticStrikerEngine` and shader blending.
         - `StructuralStrainAndSiltByte`: 6-bit micro-fissure strain (0..63) and 2-bit organic silt depth (0..3).
  3. **Continuous 1-Byte Fluid Depth Slider (0..255 at 3.9mm precision):**
     - Replaces rigid 1..7 discrete steps with continuous 0..255 volume transfer, thin rain puddles, and smooth corner-height interpolation (`GetFluidCornerElevation`).
     - 100% Backwards compatible with existing DF hydrology tests via ceiling function: `FluidDepth1To7 => FluidVolume == 0 ? 0 : (byte)Math.Clamp((int)Math.Ceiling(FluidSlider * 7.0f), 1, 7)`.
  4. **Automated Slider Law Guard:**
     - xUnit architecture tests verifying that voxel surface/material transitions are driven by continuous [0.0..1.0] sliders with zero binary boolean cliffs.
     - 0-byte steady-state GC allocation verified across 1,000 discrete 60Hz ticks.
     - Sub-millisecond tick frame budget (< 1.0 ms).
- **Verification Evidence:**
  - 11/11 tests green in `src/Staging/ContinuousVoxelSliders/Tests/ContinuousVoxelSlidersTests.cs`.
  - 655/655 tests green across entire solution (`Chimera.sln`).
  - 0-byte steady-state GC allocation verified across 1,000 discrete ticks (`GC.GetAllocatedBytesForCurrentThread() == 0`).
  - Average tick execution latency: `0.009 ms` (sub-millisecond budget passed).
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`ContinuousVoxelSlidersProvingGround.tscn`).
  - Proof screenshot harvested in `docs/dashboard/design_lab/testing/11_continuous_voxel_sliders/screenshot_continuous_sliders_proof.png`.
  - Local Multimodal Vision LLM (`moondream:latest` on local Ollama) audited in-game screenshot, confirming 3D voxel terrain, water pool, grass, and UI elements.
- **Deliverables:**
  - `src/Staging/ContinuousVoxelSliders/`: `VoxelSliderVector.cs`, `ContinuousVoxel.cs`, `ContinuousVoxelVolume.cs`, `ContinuousHydrologyEngine.cs`, `ContinuousKinematicsModifier.cs`, `ContinuousStrikerWearModifier.cs`, `continuous_voxel_terrain.gdshader`, `Scenes/ContinuousVoxelSlidersProvingGround.cs`, `Scenes/ContinuousVoxelSlidersProvingGround.tscn`, `Tests/ContinuousVoxelSlidersTests.cs`.
  - `src/Staging/_LabPresentationSandbox/`: `project.godot`, `Chimera.LabSandbox.csproj`, synced scenes, shaders, and scripts.
  - `scripts/sync_lab_sandbox.ps1`: Repeatable sync and build engine.
  - `scripts/run_lab_sandbox.bat`: 1-click sandbox launcher.
  - `Launch_DesignLab_Scenario_11_ContinuousVoxelSliders.bat`: 1-click desktop batch launcher.
  - `scripts/run_continuous_voxel_sliders_proof.ps1`: Automated proof harvester & vision audit script.
  - `docs/dashboard/design_lab/testing/11_continuous_voxel_sliders/`: Dossier with README, layout JSON, vector thumbnail, and GPU proof screenshot.
  - `docs/dashboard/design_lab.html`: Registered Scenario 11 in sidebar, inspector, filter pills, and multi-lab R&D progress timeline.

### [ARCHIVED - 2026-11-11]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 09 - Humanoid Anatomical Suite, Dynamic Rigging & Pocket Rigging`
- **Origin Chat:** `LAB: Humanoid Anatomical Suite (Micro-Voxel Body Parts & Pocket Rigging)`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Mandatory Directives for Commander:**
  1. **Master Anatomical Registry Ingestion:**
     - 51 canonical simulated humanoid parts in `src/Staging/AssetStudio/AnatomicalContracts.cs` (`MasterAnatomicalRegistry`).
     - Concentric Dwarf Fortress tissue stacks (`Skin`, `Fat`, `Muscle`, `Bone`) with vascularity and shear fracture limits.
     - Law X hue-shifted ramps, micro-voxel bounds ($1\text{ mv} = 5.0\text{ mm}$), and causal mass integration ($74.48\text{ kg}$ total adult humanoid mass).
  2. **Continuous Facial Morph Tensors:**
     - Parameterized facial deformation in `src/Staging/AssetStudio/HumanoidAnatomy/FacialSensoryFeatures.cs` (`FacialMorphEngine`, `FacialMorphSliders`).
     - Real-time procedural morphs for 4 distinct phenotypes: Base Human, High Elf (elongated lancet ears), Dwarf (broad mandibular jaw), Goblin (bat-wing flare & hooked beak nose).
     - 0-byte steady-state GC allocation verified across 1,000 tick evaluations (`GC.GetAllocatedBytesForCurrentThread() == 0`).
  3. **Articulated Hand Extremities & Two-Bone Contact IK:**
     - Palm with 5 individually articulated digits (Thumb, Index, Middle, Ring, Little) with 3 independent phalanx flexion angles and fingernail integrity (`ArticulatedDigit`, `HumanoidHandRig`).
     - Analytical Law-of-Cosines Two-Bone IK solver (`TwoBoneAnalyticalIk`) for shoulder-elbow-wrist reach to pockets and floor gibs.
  4. **Wearable Containers & Kinematic Flaps:**
     - Four unmanaged physical container volumes (`WearablePocketContainer`): Left/Right Trouser Pockets ($1,200\text{ cm}^3$), Belt Pouch ($2,500\text{ cm}^3$), Scabbard Sheath ($4,000\text{ cm}^3$).
     - Kinematically animated opening/closing flaps ($0.0 \rightarrow 1.0$) upon item insertion/removal.
  5. **Dwarf Fortress Combat Gibs & Amputations:**
     - Ballistic severed gib state (`SeveredGibEntity`) with mass, volume, flight physics, and arterial hemorrhage pooling.
- **Verification Evidence:**
  - 14/14 tests green in `src/Staging/AssetStudio/Chimera.Staging.AssetStudio.csproj`.
  - 655/655 tests green across entire solution (`Chimera.sln`).
  - 0-byte steady-state GC allocation verified across 1,000 discrete ticks (`GC.GetAllocatedBytesForCurrentThread() == 0`).
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`HumanoidAnatomyProvingGround.tscn`).
  - 4 fresh in-game GPU proof screenshots harvested in `docs/dashboard/design_lab/testing/09_humanoid_anatomy_suite/`:
    * `screenshot_01_side_by_side_phenotypes.png` (Wide courtyard overview of Human, High Elf, Dwarf, and Goblin pedestals)
    * `screenshot_02_facial_sensory_morphs.png` (Close-up inspector camera capture of ear elongation vs jaw width)
    * `screenshot_03_hand_digits_and_trouser_pockets.png` (5 articulated fingers, fingernails, and pocket flap kinematics)
    * `screenshot_04_first_person_scalpel_and_gibs.png` (Hero first-person perspective holding scalpel with severed ear gib)
- **Deliverables:**
  - `src/Staging/AssetStudio/HumanoidAnatomy/`: `FacialSensoryFeatures.cs`, `HandAndExtremities.cs`, `InternalVitalsGore.cs`, `ApparelContainers.cs`.
  - `src/Staging/AssetStudio/`: `AnatomicalContracts.cs`, `AssetStudioTests.cs`, `HumanoidAnatomyTests.cs`, `Chimera.Staging.AssetStudio.csproj`.
  - `src/Chimera.Presentation.Godot/Scenes/HumanoidAnatomyProvingGround.tscn` & `Scripts/Scenes/HumanoidAnatomyProvingGround.cs`.
  - `Launch_DesignLab_Scenario_09_Anatomy.bat`: 1-click batch launcher.
  - `docs/ANATOMICAL_ASSET_REGISTRY.md`: Living master anatomical dictionary.
  - `docs/dashboard/design_lab/assets/`: `humanoid_anatomical_suite.json`, `palette_ramps.json`, `gaussian_anchor_schema.json`, `README.md`.
  - `docs/dashboard/design_lab/testing/09_humanoid_anatomy_suite/`: Dossier with README, layout JSON, vector thumbnail, and 4 GPU proof screenshots.

### [ARCHIVED - 2026-11-10]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 10 - Tactile Voxel Texturing, Soil Stratigraphy, Hydrological Moss & Ore Readability`
- **Origin Chat:** `LAB: Tactile Voxel Texturing, Soil Stratigraphy & Sub-Block Micro-Detail`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Mandatory Directives for Commander:**
  1. **True Soil & Rock Stratigraphy Ingestion:**
     - Pure C# stratigraphy classification in `src/Staging/VoxelTexturing/VoxelStratigraphyContracts.cs`.
     - Strict `HasGrassTurf` invariant: topsoil grass turf renders ONLY on upward faces when $Y+1 == \text{Air}$; buried dirt beneath remains pure earthy brown.
     - Law X Hue-Shifted Color Theory ramps: warm $+H$ highlights, cool $-H$ shadows, and guaranteed $\ge 3:1$ WCAG luminance contrast.
  2. **Hydrological Wetness & Bryophyte Moss Coupling:**
     - Blocks adjacent to active DF 0-7 fluid water cells dynamically darken by up to $38\%$.
     - Surface roughness attenuates from $0.85$ down to $0.22$, developing specular water film.
     - Damp rock and soil exposed to cavern air cultivate velvety cool emerald bryophyte moss fringes.
  3. **Mineral & Ore Vein Readability:**
     - High-contrast crystalline/metallic flecks embedded inside native host rock matrices.
     - Native Gold ($0.95$ metallic), Malachite (banded copper carbonate), Hematite ($0.82$ metallic), Cassiterite ($0.72$ metallic), Diamond (scintillating facet emission).
- **Verification Evidence:**
  - 35/35 tests green in `src/Staging/VoxelTexturing/VoxelTexturingTests.cs`.
  - 632/632 tests green across entire solution (`Chimera.sln`).
  - 0-byte steady-state GC allocation verified across 5,000 discrete tick evaluations (`GC.GetAllocatedBytesForCurrentThread() == 0`).
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`VoxelTexturingProvingGround.tscn`).
  - 4 fresh in-game GPU proof screenshots harvested in `docs/dashboard/design_lab/testing/09_voxel_texturing/`:
    * `screenshot_01_stratigraphy_cross_section.png` (Cross-section from topsoil grass turf down to deep bedrock)
    * `screenshot_02_ore_veins_close_up.png` (High-contrast native gold, malachite, hematite, cassiterite, and diamond sparkle in host matrix)
    * `screenshot_03_hydrological_wetness_and_moss.png` (DF 0-7 water canal, wetness darkening, specular film, and bryophyte moss fringe)
    * `screenshot_04_first_person_hero_view.png` (Hero first-person perspective with swept collision, crosshair, and 8-slot hotbar)
  - Local Multimodal Vision LLM (`moondream:latest` on local Ollama) audited in-game screenshots, independently confirming stone wall, sandstone strata, and intricate mineral/crystalline color inclusions.
- **Deliverables:**
  - `src/Staging/VoxelTexturing/`: Pure C# data models, contracts, and xUnit tests (`VoxelStratigraphyContracts.cs`, `VoxelTexturingTests.cs`, `Chimera.Staging.VoxelTexturing.csproj`).
  - `src/Chimera.Presentation.Godot/Shaders/voxel_stratigraphy.gdshader` & `voxel_terrain.gdshader`: Real-time 60fps GPU shader implementing procedural strata bands, slickenside clay, phaneritic granite, specular conchoidal obsidian, wetness darkening, bryophyte moss, and scintillating diamond facets.
  - `src/Chimera.Presentation.Godot/Scenes/VoxelTexturingProvingGround.tscn` & `VoxelTexturingProvingGround.cs`: Dedicated proving ground with real procedural seed 1337, multi-tier quarry, water canal, universal `[V]` camera swap, hotbar `[1-8]`, and command console `[T]`.
  - `Launch_DesignLab_Scenario_10_VoxelTexturing.bat`: 1-click batch launcher.
  - `docs/dashboard/design_lab/testing/09_voxel_texturing/`: Dossier with README, layout JSON, vector thumbnail, and 4 GPU proof screenshots.
  - `docs/dashboard/design_lab.html`: Registered Scenario 10 in sidebar, inspector, filter pills, and multi-lab R&D progress timeline.


### [ARCHIVED - 2026-11-10]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 05 - Subterranean Troglodyte Wildlife, Universal Camera Toggle [V], In-World Dam/TNT Breach & Minecraft Command Chat [T]`
- **Origin Chat:** `MINI DESIGN LAB: Subterranean Troglodytes`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Mandatory Directives for Commander:**
  1. **Universal Hero <-> Commander Camera Swap on [V]:**
     - Mapped in `src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs` to `Key.V` (and `Key.F5`).
     - `Key.Tab` and `Key.H` are strictly freed for scene switching and gameplay menus.
     - Codified permanently in `AGENTS.md Law VIII` and `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`.
  2. **Anti-Fake-Control & Minecraft-Style Command Chat [T] / [/]:**
     - Raw gameplay keys are never hijacked for scenario debug actions.
     - Out-of-game simulation overrides are accessed via in-game command console overlay (`_commandChatPanel` opened with `[T]` or `[/]`) with clickable pills (`/flood`, `/tnt`, `/climb`, `/swim`, `/pause`, `/camera`, `/reset`).
  3. **Emergent In-World Dam & TNT Mechanics:**
     - Floods occur via authentic in-world physics: an elevated pressurized reservoir is held back by an earthen retaining dam wall at $Z = 10$.
     - Can be breached by pickaxe Left-Click mining or by striking the embedded TNT Dam Breaker block (initiating a 3-second fuse timer that detonates and blows a 3x3 breach hole).
     - Simulation pause/unpause toggles with `[P]`.
- **Verification Evidence:**
  - 4/4 tests green in `src/Staging/SubterraneanFauna/SubterraneanTroglodyteTests.cs`.
  - 632/632 tests green across entire solution (`Chimera.sln`).
  - 0-byte steady-state GC allocation verified across 1,000 discrete 60Hz ticks.
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`TroglodyteProvingGround.tscn`).
  - Tested live in `Scenes/TroglodyteProvingGround.tscn`.
- **Deliverables:**
  - `src/Staging/SubterraneanFauna/`: Pure C# 60Hz unmanaged kinematics (`TroglodyteState.cs`, `TroglodyteKinematics.cs`, `TroglodyteSensoryEvaluator.cs`, `SubterraneanTroglodyteTests.cs`).
  - `src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs`: Universal `Key.V` camera toggle; `CycleMode()` exposed as public.
  - `src/Chimera.Presentation.Godot/Scripts/Scenes/TroglodyteProvingGround.cs`: Dedicated proving ground with physical dam, 3-second TNT fuse, Minecraft-style `[T]` command chat, and `[V]` camera swap.
  - `Launch_DesignLab_Scenario_09_Troglodytes.bat`: 1-click desktop batch launcher.
  - `docs/dashboard/design_lab/testing/09_subterranean_troglodytes/`: Dossier with README, thumbnail, and 4 GPU proof screenshots.


### [ARCHIVED - 2026-11-10]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 08 - Cavern Claustrophobia, Subterranean Acclimation & Spatial Psychology (Presentation-Simulation Parity Upgrade)`
- **Origin Chat:** `Mini Design Lab: Cavern Claustrophobia & Spatial Psychology (Scenario 08)`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 18/18 tests green in `src/Staging/RimWorldPsychology/Tests/` (`RimWorldPsychology.dll`: 8 psychology logic/alloc tests + 10 presentation parity audit tests).
  - 632/632 tests green across entire solution (`Chimera.sln`).
  - 0-byte steady-state GC allocation verified across 10-pawn spatial scans and psychology evaluation loops (`GC.GetAllocatedBytesForCurrentThread() == 0`).
  - Sub-millisecond timing budget verified: 10-pawn scan + mood evaluation executes in `0.008 ms` (well within `< 1.0 ms` budget).
  - In-engine automated presentation-simulation parity audit passed with 100% coverage (12/12 simulation parameters mapped to visual cues).
  - Godot 4.7.2 Mono verification exit code 0 (`CavernClaustrophobiaProvingGround.tscn`).
  - 4 fresh in-game GPU proof screenshots harvested in `docs/dashboard/design_lab/testing/08_cavern_claustrophobia_psychology/` with active post-process vignette, 3D boundary box, and in-world humanoid NPC actors:
    * `screenshot_01_vaulted_cavern_dwarf_joy.png` (Chamber A Vaulted Grand Cavern: Urist the Dwarf Miner thriving with +3.0 Deep Stone Joy)
    * `screenshot_02_cramped_cell_confinement.png` (Chamber B Cramped 2x2 Cell: Alden the Human in acute confinement panic with red wireframe box)
    * `screenshot_03_standard_quarters_comparison.png` (Chamber C Standard 4x4 Quarters: Elenor the Elf in optimal baseline comfort)
    * `screenshot_04_human_claustrophobic_panic.png` (Cavern Claustrophobia Panic: Screen-space tunnel-vision vignette and pulsating break hazard)
- **Ingested Deliverables:**
  - `src/Staging/RimWorldPsychology/Spatial/SpatialEnclosureCalculator.cs`: Unmanaged `EnclosureVoxelScan` struct & high-performance zero-alloc ray-march spatial enclosure scanner.
  - `src/Staging/RimWorldPsychology/Spatial/SubterraneanPsychologyEngine.cs`: Authoritative `SpatialComfortProfile` unmanaged struct, Dwarf subterranean acclimation (+3 Joy of Deep Stone, strict confinement boundaries), Human/Elf low-ceiling acute claustrophobia (&lt;= 2 blocks headroom), and prolonged sky deprivation (&gt; 1200 ticks / 20s) accumulating continuous Poisson mental break hazards.
  - `src/Staging/RimWorldPsychology/Tests/CavernClaustrophobiaTests.cs`: 8 comprehensive xUnit unit and benchmark tests.
  - `src/Staging/RimWorldPsychology/Tests/PresentationSimulationParityTests.cs`: 10 automated parity tests enforcing that all simulation states map to active visual presentation shaders and meshes.
  - `src/Chimera.Presentation.Godot/Shaders/subterranean_claustrophobia_vignette.gdshader`: Real-time screen-space post-process tunnel-vision shader driven by `AcuteClaustrophobiaSeverity` and `PoissonBreakHazardRate` with dynamic heartbeat pulse.
  - `src/Chimera.Presentation.Godot/Scenes/CavernClaustrophobiaProvingGround.tscn` & `CavernClaustrophobiaProvingGround.cs`: Complete real-seed 3D proving ground featuring:
    * 3 pre-built side-by-side chambers (Chamber A Vaulted Cavern, Chamber B 2x2 Cell, Chamber C 4x4 Quarters, Surface Courtyard).
    * Stationed 3D Humanoid NPC actors: `Urist` (Dwarf Miner), `Alden` (Human Settler), and `Elenor` (Elf Scout) with dynamic 3D billboard mood labels that react causally to in-world block destruction.
    * 3D Spatial Enclosure Wireframe bounding box (`[B]` toggle: Green $\ge 3\times 3$, Red $< 3\times 3$, vertical yellow ceiling headroom ray).
    * Screen-space post-process claustrophobia vignette.
    * Law VIII 8-slot Minecraft hotbar (Slot 1 Iron Pickaxe physically mining granite walls in-world to enlarge cells, Slot 2 Granite placing, Slot 3 Torch, Slot 4 Dwarven Ale catharsis).
  - `Launch_DesignLab_Scenario_08_Psychology.bat`: 1-click batch launcher.
  - `docs/dashboard/design_lab/testing/08_cavern_claustrophobia_psychology/`: Complete testing dossier with README, scenario environment JSON, vector thumbnail, and 4 automated proof screenshots.
  - `docs/dashboard/design_lab.html`: Registered Scenario 08 on Design Lab hub console with filter tags, inspector cards, and visual proof gallery.

### [ARCHIVED - 2026-11-10]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 04 - Subterranean Cavern Flora, Spore Agriculture & Autonomous Dwarf Harvesters`
- **Origin Chat:** `MINI DESIGN LAB: Cavern Flora & Spore Farming (Scenario 04)`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 8/8 tests green in `src/Staging/CavernFlora/CavernFloraTests.cs` (`Chimera.Staging.CavernFlora.dll`).
  - 632/632 tests green across entire solution (`Chimera.sln`).
  - 0-byte steady-state GC allocation verified across 1,000 discrete 60Hz ticks in `CavernFloraSimEngine` (`GC.GetAllocatedBytesForCurrentThread() == 0`).
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`CavernFloraProvingGround.tscn`).
  - 4 fresh in-game GPU proof screenshots harvested in `docs/dashboard/design_lab/testing/04_cavern_flora_farming/`:
    * `screenshot_flora_01_initial.png` (cavern spore forest, all 4 Plump Helmet growth stages, Tower Caps, shelf fungi)
    * `screenshot_flora_02_growth_stages.png` (harvest and regeneration cycle)
    * `screenshot_flora_proof.png` (composite proof of 60Hz growth and silt coupling)
    * `screenshot_spore_farming.png` (autonomous dwarf harvesters Urist & Dorik, food stockpile crates, and spore forestry)
- **Ingested Deliverables:**
  - `src/Staging/CavernFlora/FungalGrowthStage.cs`: 4-stage unmanaged enum (Spores, Sprout, Stalk, Mature).
  - `src/Staging/CavernFlora/PlumpHelmetCrop.cs`: 32-byte cache-line aligned unmanaged struct with discrete growth progress, mud silt depth dependency, and determinism.
  - `src/Staging/CavernFlora/HarvestYield.cs` & `CanopyYield.cs`: Zero-alloc unmanaged yield structs.
  - `src/Staging/CavernFlora/CavernFloraSimEngine.cs`: Pure C# 60Hz discrete tick loop, MudSilt coupling (arable silt 1.0x, moist silt 0.65x, dry stone 0.0x), Tower Cap spore tree generation, and canopy foraging.
  - `src/Staging/CavernFlora/CavernFloraTests.cs`: 8 comprehensive xUnit unit and allocation tests.
  - `src/Chimera.Presentation.Godot/Scenes/CavernFloraProvingGround.tscn` & `CavernFloraProvingGround.cs`:
    * Real-seed 3D subterranean proving ground (`seed: 1337UL`, cavern floor $Y = 10\text{m}$, ceiling $Y = 23\text{m}$).
    * Mud silt beds, central limestone irrigation canal with fluid water, glowing shelf fungi (`FloraBioluminescentFungus`), and floating spore particle emission (`GpuParticles3D`).
    * **Autonomous Dwarf Workers**: `Urist McHarvester` (Master Farmer) and `Dorik McPlanter` (Herbalist) dynamically scan crops, walk to mature Plump Helmets with bobbing locomotion, harvest crops with tactile work animations, carry purple plump helmets, haul to the physical food stockpile, and stack visual wooden crates on pallets.
    * Physical Subterranean Food Stockpile with pallet, barrels, 3D billboard text, and dynamic crate stacking.
    * Hero first-person avatar kinematics with swept `AabbVoxelCollider.Step`, 6-slot hotbar palette, tactile left-click harvest, right-click spore planting, `[D]` dwarf labor toggle, and HUD telemetry.
  - `Launch_DesignLab_Scenario_04_Flora.bat`: 1-click batch launcher.
  - `docs/dashboard/design_lab/testing/04_cavern_flora_farming/`: Complete testing dossier with README, scenario JSON, vector thumbnail, and 4 proof screenshots.
  - `docs/dashboard/design_lab.html`: Registered Scenario 04 on Design Lab hub console with interactive launcher and telemetry cards.

### [ARCHIVED - 2026-11-10]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 06 - Progressive Voxel Damage, Sculpted Micro-Voxel Pickaxe & Law X Artistry Standard`
- **Origin Chat:** `MINI DESIGN LAB: Voxel Fracture & Debris`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 21/21 tests green in `src/Staging/VoxelFracture/VoxelFractureTests.cs` (`Chimera.Staging.VoxelFracture.dll`).
  - 632/632 tests green across entire solution (`Chimera.sln`).
  - 0-byte steady-state GC allocation verified across discrete micro-voxel calculations and 60Hz kinetic strikes.
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`VoxelFractureProvingGround.tscn`).
  - Fresh in-game GPU proof screenshot harvested with sculpted micro-voxel pickaxe, 45Â° viewmodel perspective, and directional spall: `docs/dashboard/design_lab/testing/06_voxel_damage_cracking/proof_hero_cracking_stage.png`.
  - Local Multimodal Vision LLM (`moondream:latest` on local Ollama) audited in-game screenshot, confirming authentic pixel-art/voxel pickaxe silhouette and arched head.
- **Ingested Deliverables:**
  - `src/Staging/VoxelFracture/VoxelToolContracts.cs`: Pure C# `ToolMicroVoxel` unmanaged struct, `VoxelToolModelGenerator` with pixel-art hue-shifted color ramps (`SteelHighlight`, `SteelBevel`, `SteelBody`, `WoodHighlight`, `WoodBody`), physical mass conservation ($m = \sum V_i \rho_i$), and whetstone sharpening wear scaling ($A_{\text{tip}}$ drops from $35\text{ mm}^2$ to $11\text{ mm}^2$).
  - `src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelToolMeshBuilder.cs`: Pure GPU `ArrayMesh` generator with baked vertex colors, directional pixel-art face shading, and discrete voxel quads.
  - `src/Chimera.Presentation.Godot/Scripts/Voxel/HeroFirstPersonArmNode3D.cs`: Embodied avatar arm with stepped voxel sleeve, knuckle fist wrapping around haft, 45Â° canted viewmodel grip, forward-curving chisel beak, and real-time sharpening wear rebuilds.
  - `src/Chimera.Presentation.Godot/Scripts/Scenes/VoxelFractureProvingGround.cs`: Updated proving ground supporting `[K]` whetstone sharpening cycle, real-time mass/tip/shear telemetry, and crosshair aim.
  - `AGENTS.md` & `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`: Codified **Law X (Voxel Asset Artistry, Pixel-Theory & Embodied Mass-Conservation Mandate)** and logged Incident #035.
  - `.agents/skills/chimera-voxel-artistry/SKILL.md`: Comprehensive 5-pillar operational skill for discrete micro-voxel design, pixel-art color theory, and simulation-driven tool physics.

### [ARCHIVED - 2026-11-10]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 08 - Cavern Claustrophobia, Subterranean Acclimation & Spatial Psychology`
- **Origin Chat:** `Mini Design Lab: Cavern Claustrophobia & Spatial Psychology (Scenario 08)`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 8/8 tests green in `src/Staging/RimWorldPsychology/Tests/CavernClaustrophobiaTests.cs` (`RimWorldPsychology.dll`).
  - 435/435 tests green in `src/Chimera.Tests/` (`Chimera.Tests.dll`).
  - 0-byte steady-state GC allocation verified across 10-pawn spatial scans and psychology evaluation loops (`GC.GetAllocatedBytesForCurrentThread() == 0`).
  - Sub-millisecond timing budget verified: 10-pawn scan + mood evaluation executes in `0.008 ms` (well within `< 1.0 ms` budget).
  - Godot 4.7.2 Mono verification exit code 0 (`CavernClaustrophobiaProvingGround.tscn`).
  - 4 fresh in-game GPU proof screenshots harvested in `docs/dashboard/design_lab/testing/08_cavern_claustrophobia_psychology/`:
    * `screenshot_01_vaulted_cavern_dwarf_joy.png` (Chamber A Vaulted Grand Cavern: Dwarf +3 Joy of Deep Stone, 0% break hazard)
    * `screenshot_02_cramped_cell_confinement.png` (Chamber B Cramped 2x2 Cell: Severe confinement penalty, active Poisson hazard)
    * `screenshot_03_standard_quarters_comparison.png` (Chamber C Standard 4x4 Quarters: 3+ blocks headroom establishing optimal baseline)
    * `screenshot_04_human_claustrophobic_panic.png` (Cavern Claustrophobic Panic: Human observer under prolonged sky deprivation accumulating break hazard)
- **Ingested Deliverables:**
  - `src/Staging/RimWorldPsychology/Spatial/SpatialEnclosureCalculator.cs`: Unmanaged `EnclosureVoxelScan` struct & high-performance zero-alloc ray-march spatial enclosure scanner.
  - `src/Staging/RimWorldPsychology/Spatial/SubterraneanPsychologyEngine.cs`: Authoritative `SpatialComfortProfile` unmanaged struct, Dwarf subterranean acclimation (+3 Joy of Deep Stone, strict confinement boundaries), Human/Elf low-ceiling acute claustrophobia (&lt;= 2 blocks headroom), and prolonged sky deprivation (&gt; 1200 ticks / 20s) accumulating continuous Poisson mental break hazards.
  - `src/Staging/RimWorldPsychology/Tests/CavernClaustrophobiaTests.cs`: 8 comprehensive xUnit unit and benchmark tests.
  - `src/Chimera.Presentation.Godot/Scenes/CavernClaustrophobiaProvingGround.tscn` & `CavernClaustrophobiaProvingGround.cs`: Complete real-seed 3D proving ground featuring Chamber A (Vaulted Cavern), Chamber B (2x2 Cell), Chamber C (4x4 Quarters), and Sunlit Courtyard, with first-person hero avatar kinematics, species perspective cycling ([P]), and Law VIII Minecraft hotbar (Slot 1 Pickaxe mining stone to physically expand cramped cells in-world, Slot 2 Granite placing, Slot 3 Torch, Slot 4 Dwarven Ale catharsis).
  - `Launch_DesignLab_Scenario_08_Psychology.bat`: 1-click batch launcher.
  - `docs/dashboard/design_lab/testing/08_cavern_claustrophobia_psychology/`: Complete testing dossier with README, scenario environment JSON, vector thumbnail, and 4 automated proof screenshots.
  - `docs/dashboard/design_lab.html`: Registered Scenario 08 on Design Lab hub console with filter tags, inspector cards, and visual proof gallery.

### [ARCHIVED - 2026-11-10]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 05 - Dwarf Fortress Geothermal Magma Thermodynamics, Hydrothermal Steam Explosions & Continuous 0-7 Pressurized Hydrology`
- **Origin Chat:** `LAB: Geothermal Magma & Steam`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 65/65 tests green in `src/Staging/DwarfFortress/` (`Chimera.Staging.DwarfFortress.Tests.dll`).
  - 0-byte steady-state GC allocation verified across 1,000 discrete 60Hz ticks in `GeothermalThermodynamicsTests.cs` and `DfPressurizedHydrologyTests.cs`.
  - Continuous 0-7 pressurized hydrology integrated (`DfPressurizedHydrologyEngine`), replacing artificial mid-air static water steps with authentic gravitational chute cascading and lateral basin spreading.
  - Continuous fractional fluid corner sloping (1/7 to 7/7 depth) meshed natively via `GreedyVoxelMesher.GetFluidCornerElevation`.
  - Soft radial volumetric steam cloud particles (`GradientTexture2D` radial alpha falloff, billboarded particles) eliminating rectangular billboard clipping.
  - Progressive hydrothermal boiling & volcanic pillow-lava shelf expansion (solid `MaterialId.RockObsidian` shelf creation over multiple ticks).
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`MagmaSteamProvingGround.tscn`).
  - 2 fresh in-game GPU proof screenshots harvested in `docs/dashboard/design_lab/testing/05_geothermal_magma_and_steam/`:
    * `screenshot_magma_caldera.png` (boiling basalt caldera pool at 1,350K with elevated water reservoir and intact granite sluice gate)
    * `screenshot_steam_explosion.png` (cascading 0-7 fluid pour down basalt spillway, progressive boiling, soft billowing steam clouds, and solid obsidian shelf formation)
- **Ingested Deliverables:**
  - `src/Staging/DwarfFortress/Thermal/VoxelThermalState.cs`: Unmanaged 16-byte packed (`Pack = 4`) thermal struct.
  - `src/Staging/DwarfFortress/Thermal/PhaseChangeRule.cs`: Pure physical phase change rules (melting 1,473K, boiling 373.15K, quenching 950K).
  - `src/Staging/DwarfFortress/Thermal/SteamExplosionEvent.cs`: Unmanaged steam event struct ($1,600\times$ volume expansion, pneumatic shockwaves).
  - `src/Staging/DwarfFortress/Thermal/GeothermalThermodynamicsEngine.cs`: Pure C# 60Hz 3D Fourier heat diffusion ($dQ/dt = -k \nabla^2 T$), buoyant upward magma convection ($1.85\times$), and obsidian quenching.
  - `src/Staging/DwarfFortress/Tests/GeothermalThermodynamicsTests.cs`: 6 xUnit tests, all passing green.
  - `src/Chimera.Presentation.Godot/Scenes/MagmaSteamProvingGround.tscn` & `MagmaSteamProvingGround.cs`: Complete real-seed 3D proving ground scene with coupled `DfPressurizedHydrologyEngine`, stepped basalt spillway chute, hero kinematics, mouse-look, slow-motion mode `[S]`, single-step `[.]`, and HUD telemetry.
  - `Launch_DesignLab_Scenario_05_Magma.bat`: 1-click batch launcher.
  - `scripts/run_magma_steam_proof.ps1`: Automated proof harvester script.
  - `docs/dashboard/design_lab/testing/05_geothermal_magma_and_steam/`: Complete testing dossier with README, scenario JSON, vector thumbnail, and proof screenshots.
  - `docs/dashboard/design_lab.html`: Registered Scenario 05 on the Design Lab dashboard, added live multi-lab R&D progress timeline, and integrated Minecraft-style F3 Debug Overlay with real-time FPS monitoring visible in screenshots.


### [ARCHIVED - 2026-11-10]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 06 - Progressive Voxel Damage, Acoustic Impedance & Embodied Agency (Law IX)`
- **Origin Chat:** `MINI DESIGN LAB: Voxel Fracture & Debris`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 20/20 tests green in `src/Staging/VoxelFracture/VoxelFractureTests.cs` (`Chimera.Staging.VoxelFracture.dll`).
  - 435/435 tests green in `src/Chimera.Tests/` (`Chimera.Tests.dll`).
  - 0-byte steady-state GC allocation verified across mining overlay state and contact mechanics.
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`VoxelFractureProvingGround.tscn`).
  - Fresh in-game GPU proof screenshot harvested with visible embodied arm and pickaxe: `docs/dashboard/design_lab/testing/06_voxel_damage_cracking/proof_hero_cracking_stage.png`.
- **Ingested Deliverables:**
  - `src/Staging/VoxelFracture/VoxelFractureContracts.cs`: Pure C# `VoxelMiningCrackMath` ($c = \sqrt{E/\rho}$ wave speed, frequency scaling, directional spall kinematics, material yield tensors).
  - `src/Chimera.Presentation.Godot/Shaders/voxel_damage_crack.gdshader`: 10-stage Voronoi micro-crack shader with view-projected sub-surface parallax mapping ($d = 0.055$), pulverized rock stress-whitening, and 16x16 pixel-art quantization.
  - `src/Chimera.Presentation.Godot/Scripts/Voxel/MiningOverlayNode3D.cs`: Presentation controller driving cracking mesh, rock spall particles, and low-latency audio wave synthesis.
  - `src/Chimera.Presentation.Godot/Scripts/Voxel/HeroFirstPersonArmNode3D.cs`: Embodied 3D right arm (tunic sleeve + forearm/hand) holding 3D pickaxe with 3-phase procedural kinematic swing arc (windup, strike acceleration, impact recoil/recovery) and idle breathing sway.
  - `src/Chimera.Presentation.Godot/Scripts/Scenes/VoxelFractureProvingGround.cs`: Real-seed procedural quarry terrain (`seed: 1337UL`), multi-mineral testing wall (Granite, Limestone, Basalt, Obsidian, Loam), hero avatar kinematics, equipped tool arsenal cycling (`[T]`), causal damage via `UniversalKineticStrikerEngine`, and HUD telemetry.
  - `Launch_DesignLab_Scenario_06_Fracture.bat`: 1-click batch launcher.
  - `docs/dashboard/design_lab.html`: Feature Card 7 & Dossier 7 updated.
  - `AGENTS.md` & `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`: Codified **Law IX (Embodied Agency, Causal Grounding & Anti-Ghost-Action Mandate)** and logged Incident #034.

### [ARCHIVED - 2026-11-10]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 03 - Real Mountain Reservoir Dam Breach, Inverted U-Bend Air Pocket Burrows & Anti-Den Hazard Sensing`
- **Origin Chat:** `MINI DESIGN LAB: Natural Hazard Sensing & Creature High-Ground Fleeing (Anti-Den Parity)`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 11/11 tests green in `src/Staging/RainWorldEcology/Hazards/NaturalHazardSensingTests.cs` (`RainWorldEcology.dll`).
  - 556/556 tests green across entire solution (`Chimera.sln`).
  - 0-byte steady-state GC allocation verified (`CreatureHazardSensorState`, `InvertedUBendBurrow`, discrete 60Hz ticks).
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`NaturalHazardProvingGround.tscn`).
  - 4 fresh in-game GPU proof screenshots harvested in `docs/dashboard/design_lab/testing/03_natural_hazard_sensing/`:
    * `screenshot_hazard_01_initial.png` (ambient mountain reservoir behind intact sandstone dam wall)
    * `screenshot_hazard_02_flood_evac.png` (dam breached by pickaxe/[F]; water cascading down flume into wash, lizards scaling 19m basalt towers, badgers sealed in dry U-bend air pockets)
    * `screenshot_hazard_03_tremor_evac.png` (seismic tremor rumble; creatures evacuating cantilever overhangs to open-sky safety)
    * `screenshot_hazard_proof.png` (composite proof of anti-den emergency locomotion and real fluid dynamics)
- **Ingested Deliverables:**
  - `src/Staging/RainWorldEcology/Hazards/InvertedUBendBurrow.cs`: 48-byte unmanaged struct simulating authentic Pascal diving-bell fluid statics (downward shaft -> horizontal crawlway -> vaulted dry dome).
  - `src/Staging/RainWorldEcology/Hazards/CreatureHazardSensor.cs`: 0-alloc sensory struct & evaluation logic (`CanClimbWalls`, `IsClimbingWall`, `CanBurrow`, `IsInAirPocket`, vertical wall surface normal sensing, $\nabla Y$ ascent).
  - `src/Staging/RainWorldEcology/Behavior/AntiDenDisasterBehavior.cs` & `DynamicCreatureStateMachine.cs`: Emergency U-bend excavation and high-ground fleeing vectors.
  - `src/Chimera.Presentation.Godot/Scenes/NaturalHazardProvingGround.tscn` & `NaturalHazardProvingGround.cs`:
    * Real Elevated Mountain Reservoir ($Y = 16\dots 26\text{m}$, $Z = -18\dots -10$) storing genuine fluid water voxels.
    * Breakable Sandstone Retaining Dam Wall at $Z = -10$ (ruptures via pickaxe mining or `[F]` hydraulic surge).
    * Dynamic cellular fluid hydrology: water discharges through breach, cascades down spillway flume, fills canyon wash naturally without any hardcoded bounding boxes.
    * Dynamic U-Bend Air Pocket Excavation: `Canyon Badger #1` excavates an inverted siphon into the riverbank and hunkers in the dry air bubble as water submerges the entrance.
    * Articulated 4-legged quadruped lizards scaling 19m sheer vertical basalt towers.
  - `scripts/scan_chimera_seed.ps1`: Standalone Seed Cartographer & Formation Finder (Amidst/Chunkbase standard for Chimera).
  - `Launch_DesignLab_Scenario_03_Hazards.bat` 1-click batch launcher.
  - `docs/dashboard/design_lab.html` updated with Scenario 03 and visual audit history.

### [ARCHIVED - 2026-11-09]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 07 - 3D Subterranean Fog of War, LOS Raycasting & Anti-Cheat Occlusion`
- **Origin Chat:** `MINI DESIGN LAB: 3D Subterranean Fog of War (Scenario 07)`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 5/5 tests green in `src/Staging/FogOfWar/FogOfWarTests.cs` (`Chimera.Staging.FogOfWar.dll`).
  - 556/556 tests green across entire solution (`Chimera.sln`).
  - 0-byte steady-state GC allocation verified.
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`FogOfWarProvingGround.tscn`).
  - 3 in-game GPU proof screenshots harvested in `docs/dashboard/design_lab/testing/07_subterranean_fog_of_war/`:
    * `screenshot_01_undiscovered_mountain.png` (solid black mountain cutaway occlusion)
    * `screenshot_02_illuminated_cavern.png` (excavated tunnel + discovered Gold Ore + cavern LOS)
    * `screenshot_03_cutaway_anticheat_proof.png` (anti-cheat Z-slice occlusion proof)
- **Ingested Deliverables:**
  - `src/Staging/FogOfWar/SubterraneanFogOfWarEngine.cs`: Pure C# 3D line-of-sight raycasting, torch station placement, and explored history bitmasks.
  - `src/Chimera.Presentation.Godot/Shaders/subterranean_fog_of_war.gdshader`: Pitch-black cutaway stone (`#08080A`), explored fog patina, and active LOS lighting.
  - `src/Chimera.Presentation.Godot/Scenes/FogOfWarProvingGround.tscn` & `FogOfWarProvingGround.cs`: 3D testbed scene with hero kinematics, mining, torch placement [F], Z-slicing [Q/E], debug reveal toggle [T].
  - `Launch_DesignLab_Scenario_07_FogOfWar.bat` 1-click batch launcher.
  - Web dashboard updated in `docs/dashboard/design_lab.html`.

### [ARCHIVED - 2026-11-09]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 05 - Subterranean Troglodyte Wildlife & Arboreal Canopy Ecosystem`
- **Origin Chat:** `MINI DESIGN LAB: Subterranean Troglodytes`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 4/4 tests green in `src/Staging/SubterraneanFauna/SubterraneanTroglodyteTests.cs`.
  - 547/547 tests green across entire solution.
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`TroglodyteProvingGround.tscn`).
  - 4 in-game GPU verification screenshots harvested.

### [ARCHIVED - 2026-11-09]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 06 - Progressive Voxel Damage, Micro-Fissure Parallax & Acoustic Impedance`
- **Origin Chat:** `MINI DESIGN LAB: Voxel Fracture & Debris`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 19/19 tests green in `src/Staging/VoxelFracture/VoxelFractureTests.cs`.
  - 547/547 tests green across entire solution.
  - Headless/GPU Godot 4.7.2 Mono verification exit code 0 (`VoxelFractureProvingGround.tscn`).
  - In-game GPU verification screenshot harvested.

### [ARCHIVED - 2026-11-09]
- **Sprint Name:** `MINI DESIGN LAB: Scenario 05 - Dwarf Fortress Geothermal Magma Thermodynamics & Hydrothermal Steam Explosions`
- **Origin Chat:** `LAB: Geothermal Magma & Steam`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 64/64 tests green in `src/Staging/DwarfFortress/Tests/`.
  - 547/547 tests green across entire solution.
  - Headless Godot 4.7.2 Mono verification exit code 0 (`MagmaSteamProvingGround.tscn`).
  - 2 real-time in-game GPU proof screenshots harvested.

### [ARCHIVED - 2026-11-09]
- **Sprint Name:** `MINI DESIGN LAB: Cavern Flora & Spore Farming (DF Cavern Layer 1)`
- **Origin Chat:** `MINI DESIGN LAB: Cavern Flora & Spore Farming`
- **Target Chat:** `1 - COMMANDER`
- **Status:** `ARCHIVED`
- **Verification Evidence:**
  - 8/8 tests green in `src/Staging/CavernFlora/CavernFloraTests.cs`.
  - 547/547 tests green across entire solution.
  - Headless Godot 4.7.2 Mono verification exit code 0 (`CavernFloraProvingGround.tscn`).
  - 4 real-time in-game GPU proof screenshots harvested.

### [ARCHIVED - 2026-11-09]
- **Sprint Name:** `MINI DESIGN LAB: Natural Hazard Sensing & Creature High-Ground Fleeing (Anti-Den Parity)`
- **Origin Chat:** `MINI DESIGN LAB: Natural Hazard Sensing`
- **Target Chat:** `1 - COMMANDER`
- **Ingested Deliverables:**
  - Dynamic animal hazard sensing in `src/Staging/RainWorldEcology/Hazards/` (`CreatureHazardSensor.cs`, `NaturalDisasterEngine.cs`, `AntiDenDisasterBehavior.cs`) adhering strictly to the Anti-Den Mandate (zero cyclic rain clocks, zero artificial hibernation dens with blast doors).
  - Non-burrowing fauna dynamically navigate landscape gradients (&nabla;Y ascent to high ground during floods; horizontal evacuation away from cantilever overhangs during tremors); burrowing species (`IsBurrowingSpecies = true`) retain burrow affinity.
  - 8/8 tests green in `NaturalHazardSensingTests.cs` (0-byte GC delta across 1,000 discrete ticks).
  - Dedicated 3D Proving Ground: `Scenes/NaturalHazardProvingGround.tscn` / `NaturalHazardProvingGround.cs` in real procedural terrain (`seed: 1337UL`) with hero avatar kinematics, live wildlife agents, and HUD telemetry.
  - 1-click batch launcher: `Launch_DesignLab_Scenario_03_Hazards.bat`.
  - Testing dossier in `docs/dashboard/design_lab/testing/03_natural_hazard_sensing/` with 4 in-game GPU proof screenshots.
  - Web dashboard updated in `docs/dashboard/design_lab.html`.

### [ARCHIVED - 2026-11-09]
- **Sprint Name:** `STAGING: Real-World Proving Ground Separation & In-Game Multi-Test Switching`
- **Origin Chat:** `2 - DESIGN LAB & R&D`
- **Target Chat:** `1 - COMMANDER`
- **Ingested Deliverables:**
  - Dedicated real-world scene: `Scenes/DebrisProvingGround.tscn` + `DebrisProvingGround.cs` with natural limestone quarry canyon, 7m cantilever rock shelf, 8m sheer drop, bedrock floor, hero kinematics, and cave-in trigger.
  - In-game test switching: `[TAB]` and on-screen HUD buttons allow jumping instantly between `Scenario 01 (Dual Dam Blowout)` and `Scenario 02 (Loose Debris & Cave-In)`.
  - Main Menu upgraded with distinct launch buttons for all scenarios.
  - Windows web protocol handler and Web Dashboard updated with dedicated routing and 1-click launch batches.
  - Autonomous real-world GPU proof screenshot harvested.

### [ARCHIVED - 2026-11-09]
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

### [ARCHIVED - 2026-11-09]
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

All foundational simulation layers, presentation systems, interactive voxel editing, 3D pathfinding, dynamic ecology realization, living wiki, narrative director contracts, physical wrestling joints, twisting bite torque fracture, dynamic voxel gib physics, territorial blood scent diffusion, procedural contact combat IK, dismemberment unparenting, acoustic impedance contact dynamics, residual micro-fissure strain accumulation, Newton's third law striker dulling, subterranean mud silt agriculture, stress-corrosion cracking, kinetic mud dispersal, greedy meshed floor silt patinas, storyteller dramatic tension curves, procedural incident generation, local Ollama narrative orchestrator, stateful hotbar striker wear telemetry, whetstone edge honing with abrasive mass erosion, anvil reforging metallurgy restoring pristine tool mass, subterranean caverns & base building (3-tier caverns from Y: -4 to 4, hollow ceiling meshing, interactive right-click stone placement from hotbar), 8-slot continuous hotbar with block placement and subterranean crop planting, natural cavern floor silt deposition and wild plump helmet sprouting, translucent fluid shaders for subterranean water basins and magma flows (dual-surface greedy mesher, sinusoidal wave ripples, molten crust noise), infinite Minecraft-scale dynamic chunk streaming with zero-allocation chunk recycling (VoxelChunkStreamer, WorldConfig seed hashing, distance culling, 108,889+ quads, VoxelWorld & VoxelWorldPresentation object pooling), Main Menu world creator (MainMenu.tscn with alphanumeric seed input, cryptographic randomizer, parameter sliders, Esc pause menu with live telemetry), Voxel Primacy & No-Fake-Mesh Invariant (VoxelShelterBuilder constructing physical limestone/granite/oak architecture directly in VoxelWorld with zero primitive BoxMesh mockups), Procedural Surface Spawning (SpawnPointResolver ensuring Â±500m seed radius with solid ground and 2-block open-air headroom clearance), Player Session Persistence (PlayerSessionPersistence saving/restoring exact 3D coordinates, camera angles, and hotbar state to disk), atmospheric weather presentation bridge (dynamic GPU particles for rain, sub-freezing snow, arterial blood rain, thrilling sludge necrosis, and key [T] cycle toggle), Dropbug ambush intercept kinematics, Centipede bi-directional electrocution, Vulture harpoon aerodynamics, Scavenger tribal karma ballistics, procedural beasts, alloy metallurgy, subterranean fermentation, cultural trade diplomacy, emergent multi-system chain reaction tests, minecart 3D swept AABB collisions and ragdoll momentum transfer, procedural ambient music synthesis and zero-starvation audio watchdog, subterranean necromancy and micro-anatomical reanimation (severed heads biting, crawling hands, structural bone pulverization), fluid kinematics, Archimedes buoyancy, viscous drag, physiological submersion hazards, 60Hz respiratory breath depletion, drowning accumulator, magma thermal burn damage, solid terrain hardware backface culling (`cull_back`), Z-slice hero camera mode isolation, and agent skills are verified with zero compiler warnings, zero Godot dependencies in `Chimera.Core`, zero-allocation memory pools, and discrete tick determinism (413 tests in `Chimera.Tests` + 58 tests in `Chimera.Staging.DwarfFortress.Tests`):

1. **Workspace Skills & Operational Guardrails (`.agents/skills/`):**
   - [`chimera-researcher`](.agents/skills/chimera-researcher/SKILL.md): Deep-log, transcript, git history, and multi-file research excavator. Operates via the `L.E.A.P.` protocol (Locate, Extract, Analyze, Present) to deliver concise, structured briefings back to parent chats without polluting primary context.
   - [`chimera-structural-guard`](.agents/skills/chimera-structural-guard/SKILL.md): Dwarf Fortress Structural Cave-In & Cantilever Overhang Stress Guard (`StructuralCaveInStressTests.cs`). Enforces zero floating blocks after pillar knockouts, monotonic cantilever beam span scaling, $< 2.0\text{ ms}$ scan latency, and $0\text{ B}$ steady-state GC allocation.
   - [`chimera-chaos-fuzzer`](.agents/skills/chimera-chaos-fuzzer/SKILL.md): Multi-Pillar Emergent Chain-Reaction Fuzzing Harness (`EmergentChainReactionFuzzTests.cs`). Stress-tests 1,000 ticks of coupled voxel mining, pressurized 0â€“7 water flooding, mud silt deposition, boulder shrapnel impacts, and extreme `SliderId` multipliers to prove zero `NaN` propagation and $0\text{ B}$ per-tick allocation.
   - [`chimera-relay-slice`](.agents/skills/chimera-relay-slice/SKILL.md): Paired-Relay Vertical Slice & No-Ghost-Feature Enforcer (`scripts/audit_tactile_and_transcript_skills.ps1`). Guarantees Shift 1 (Core C# + tests) is immediately paired with Shift 2 (Godot presentation + controls or `MainWorld.cs` Hook Request) and Voxel Primacy.
   - [`chimera-prompt-router`](.agents/skills/chimera-prompt-router/SKILL.md): Temporal Drift Pre-Flight Auditor, Chat-Lane Router (`AGENTS.md` section18 / `docs/CHAT_ROSTER.md`), Target-Chat Prompt Stamper (`Ž¯ PASTE INTO CHAT: [...]`), and Explicit User Expectation Contract (`‘‰ WHAT I EXPECT FROM YOU NEXT`).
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
    - **Presentation Immersion & Breath HUD Indicator (`FluidImmersionPresenter.cs`, `MainWorld.cs`):** Wired dynamic full-screen water/magma tint overlay and top-center hazard indicator rendering real-time animated breath bubbles `«§ Breath: [â—â—â—â—â—â—‹â—‹â—‹â—‹â—‹] 12.4s`, flashing drowning warnings `âš ï¸ DROWNING! NO BREATH! (-10 HP/s) âš ï¸`, magma heat alarms `”¥ MAGMA SUBMERSION - CRITICAL HEAT! ”¥`, and surface swimming status `Š SWIMMING (Surface)`.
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
    - **Commander Mode Input & 60Hz Worker Coupling (`ArchitectMenu.cs`, `MainWorld.cs`):** Wired `ArchitectMenu` `[â› Orders]` and `[§± Structure]` selections to enqueue `ArchitectDesignationOrder` on left/right click in `CommanderOrbit` mode (`_pendingArchitectOrders`), drained on the 60Hz worker thread into `_colonistJobDriver`, triggering chunk remeshing, `SubterraneanHydrologyCoupler` notifications, and `DfStructuralIntegrityScanner` cave-in checks upon completion. Fixed colonist and furniture spawn coordinates in `MainWorld._Ready()` to derive dynamically from `playerBaseX`/`playerBaseZ` and `_stratigraphy.GetSurfaceElevation`.
    - **Unit Test Suite & QA Audit (`ArchitectDesignationJobTests.cs`):** Added 8 unit tests covering all 5 Architect job types, 0-byte steady-state GC allocation verification, unreachable designation skipping, and anti-self-entombment during structure construction. Audited and cleared by `qa-peer-auditor` (`Model: 'pro'`).
  - Preemptive Precognition, Retirement-Only Commit Gate & Programmatic Traffic Controller (`AGENTS.md` section13, section16, `HANDOFF_PROTOCOL.md` section3, `scripts/manage_locks.ps1`, `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`):
    - **Programmatic Concurrency Pre-Flight Gate (`scripts/manage_locks.ps1`):** Upgraded `manage_locks.ps1 -Action Acquire` to parse `git status --porcelain` and physically block lock acquisition if target files in `src/Chimera.Core/` or `src/Chimera.Presentation.Godot/` contain uncommitted modifications from outside the turn.
    - **Retirement-Only Commit Gate (`AGENTS.md` section13 & `HANDOFF_PROTOCOL.md` section3):** Restricted "Press 1 to Commit" exclusively to conversation retirement boundaries (~Turn 25â€“30 or closing major epics) to eliminate mid-turn clutter. Mandated that pressing 1 immediately presents the complete handoff package and fresh-boot prompt for the next session.
    - **Mandatory Visible Turn Counter (`AGENTS.md` section7):** Enacted `Turn: [X / 30]` in line 1 of every response banner with automated amber/red warning at Turn 25+ to prevent context degradation and forgotten handoffs.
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
  - Preemptive Precognition & Foresight Ledger Enacted (`AGENTS.md` section16, `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, `.agents/skills/chimera-traffic-controller/SKILL.md`):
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
      - `[â› Orders]`: Mine Voxel, Clear Silt, Fell Flora, Smooth Rock, Deconstruct.
      - `[§± Structure]`: Limestone Wall, Granite Bastion, Basalt Wall, Oak Timber, Marble Tile, Fertile Loam.
      - `[âš™ Production]`: Mason Bench, Metalsmith Forge, Smelter Furnace, Ferment Still, Crop Plot.
      - `[“¦ Zones]`: Stockpile: Ore, Stockpile: Stone, Growing Zone (Plump Helmet), Living Quarters, Shelter Bunker.
      - `[›¡ Security]`: Minecart Rail, Buffer Stop, Ballista Siege Emplacement, Spike Trap, Drawbridge.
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
    - Solid Stratigraphy Generation: Restored `_voxelWorld.GenerateRegion(stratigraphy, minRegion, maxRegion)` for chunks 0..6 across 9x9 chunks (144m Ã— 144m), followed by subterranean cavern carving (`GenerateCavernRegion`) in chunks 0..3 below surface elevation. Eliminates hollow see-through holes on surface terrain by establishing a solid geological mantle.
    - Double-Sided Mesh Rendering: Switched `voxel_terrain.gdshader` to `render_mode cull_disabled`. Completely eliminates backface culling gaps and triangular voids at oblique angles and step boundaries.
    - Directional Shadow Bias Hardening: Configured `ShadowBias = 0.04f` and `ShadowNormalBias = 1.2f` with `Parallel4Splits` on `DirectionalLight3D` to eliminate shadow acne and light leaks through sharp 90-degree voxel step corners.
    - Lush Meadow Grass Shader: Broadened upward-normal grass tint (`v_normal.y > 0.7`) to all earthy surface soil materials (Loam, Silt, Sand, Clay) with hash-based subtle procedural hue variation, transforming the pale yellow expanse into a vibrant green meadow while preserving steep rock/cliff walls as geological strata.
    - Screen-to-World Mouse Raycasting in Commander Mode: Added `cam.ProjectRayOrigin(mb.Position)` and `cam.ProjectRayNormal(mb.Position)` with 160m reach, allowing players to click directly on any voxel on screen to mine or right-click to place blocks.
  - Interactive Player Crop Planting & 8-Slot Hotbar Architecture (`MainWorld.cs`, `MaterialId.cs`, `MaterialRegistry.cs`, `VoxelColorPalette.cs`, `VoxelCustomDataTests.cs`):
    - Added `MaterialId.FloraPlumpHelmet = 405` registered with organic properties (`solidDensity = 350 kg/mÂ³`, soft yielding tensor `impactYield = 500 kPa`), and custom deep purple albedo in `VoxelColorPalette` (`RGB(0.52, 0.16, 0.58)` with alpha bioluminescence emission `80/255 = 0.31`).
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
    - Verified by 4 dedicated tests in `CavernCarveIntegrationTests.cs` (`SubterraneanHydrologyCoupler_MiningSunkenSeaWall_TriggersPressurizedFloodPropagation`, `SubterraneanHydrologyCoupler_RightClickPlaceOrSeal_DisplacesFluidAndHaltsFloodInflow`, `SubterraneanHydrologyCoupler_HydrothermalObsidianAndNetherCapIce_SolidifyInVoxelWorld`, and `SubterraneanHydrologyCoupler_SynchronizeToVoxelWorld_ZeroSteadyStateHeapAllocation` - 412/412 tests green).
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
      `Active Tool: Heavy Pickaxe | Condition: 100.0% (S=0.850/0.85) | Mass: 1.799kg (99.9% of 1.80kg) | Vel: 14.0m/s | Tip: 2.0mmÂ² | Mom: 25.2 NÂ·s | Energy: 176.3 J`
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
    - Registered Sliders 534â€“537: `CombatGrappleStiffness` (534), `CombatGrappleDamping` (535), `CombatBiteTorqueMultiplier` (536), `CombatTwistShearFractureMultiplier` (537).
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
    - Godot Presentation Actualization: `MainWorld.cs` triggers tactical emergency HUD banners (`âš  STRUCTURAL CAVE-IN COLLAPSE! N BLOCKS FELL`), procedural seismic rumble audio, and chunk remeshing upon cave-in.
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
    - Continuous `SliderId` integration in block 526â€“530 (`StrikerMassMultiplier`, `StrikerVelocityMultiplier`, `StrikerSharpnessMultiplier`, `ExcavationShearThresholdModifier`, `AnatomicalShearToughnessModifier`).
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


### Stream 2: Staging - Dwarf Fortress Deep-Sim Engine (Candidate Package Ready)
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

### Stream 3: Staging - RimWorld Micro-Psychology & Social Web (Audited, Verified in Core & Godot Presentation Live)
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

### Stream 4: Staging - Rain World Autonomous Ecosystem (Audited & Verified in Core)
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
  - `SliderId.cs` & `EcologySliderDefinitions.cs`: Added continuous slider IDs 421â€“427 (`EcologyDropbugAmbushRadius`, `EcologyCentipedeShockVoltage`, `EcologyCentipedeCarapaceHardness`, `EcologyVultureWingFlapLift`, `EcologyVultureHarpoonWinchSpeed`, `EcologyScavengerKarmaScore`, `EcologySpearThrowVelocity`).
  - `src/Chimera.Tests/RainWorldStagingTests.cs`: 25 comprehensive unit tests covering all 6 pillars + 3D kinematics + wall/ceiling climbing + sensory occlusion + tongue combat + camouflage + jet leaps + aquatic swimming & fluid depth + Dropbug ambush + Centipede electrocution & carapace + Vulture mask deflection + Scavenger spear ballistics (**25/25 passing**).
- **Status:** **VERIFIED & PROMOTED TO CORE**. Solution test suite: **284/284 passing (100% green)** (240 in `Chimera.Tests` + 44 in `Chimera.Staging.DwarfFortress.Tests`). Headless Godot boot exit code 0. Clean working tree. Ready for continuation or archival.

### Stream 5: Archemedies - Research, Architecture & Combinatorial Ideation Hub (Active)
- **Focus:** `wiki/`, `docs/`, `.agents/skills/chimera-ideator/`, `docs/PRD_MASTER.md`
- **Current Milestone:** Enacted universal Rule 13 "Press 1 to Commit" protocol in `AGENTS.md` and `HANDOFF_PROTOCOL.md`; codified `chimera-ideator` combinatorial idea stacking skill in FLOW; formulated procedural 3D DF anatomical combat (Two-Bone Contact IK, Verlet joint wrestling, dynamic voxel rig severance) and the physical tool continuum.
- **Status:** Verified & synchronized. 240/240 tests passing (100% green). Working tree clean. Ready for continuation in a fresh research session.


### Stream 6: Progress Reporting & Gap Analysis Hub
- **Focus:** `docs/GAP_ANALYSIS_LATEST.md`, milestone reconciliation, visual progress telemetry.
- **Current Milestone:** Master 4-Pillar Gap Analysis Audit generated and synchronized.
- **Status:** Active. Initialized `docs/GAP_ANALYSIS_LATEST.md` with PRD 4-pillar coverage, bridge gap audits (VoxelPathfinder linking & pawn mood snapshot bridge), and invariant compliance matrix. Verified 99/99 unit tests passing.

### Stream 7: Skill-Up Hub - Meta-Architecture, Skills, & Capability Orchestrator (Active)
- **Focus:** `AGENTS.md`, `docs/RULES_REFERENCE.md`, `docs/handoffs/3-SKILL-UP-WATCHDOG.md`, `.agents/skills/`, `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, `docs/CHAT_ROSTER.md`
- **Current Milestone:** Completed Rules Diet for `AGENTS.md` (16.94 KB, <= 20 KB budget) with companion `docs/RULES_REFERENCE.md` (37.2 KB); ingested all incidents (#005 through #009) in `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` (9/9 processed, 0 pending); codified Evidence-Before-Claims & 9-role swarm into skills (`chimera-traffic-controller`, `chimera-flow`, `chimera-swarm-protocol`) and programmatic gate (`audit_tactile_and_transcript_skills.ps1`). Verified 462/462 tests passing (100% green).
- **Recent Deliverables:**
  - **Foresight Ledger Ingestion (#005â€“#009 Processed & Codified):**
    - Cleaned up ledger incident sequence (#001â€“#009); updated metrics to 9 total / 9 processed / 0 pending.
    - Updated `.agents/skills/chimera-traffic-controller/SKILL.md` to formalize Evidence-Before-Claims ("uncommitted in `git status` != actively editing", live activity requires lock/recent write time/user statement; unasked `git checkout`/restore strictly prohibited).
    - Updated `.agents/skills/chimera-flow/SKILL.md` to enforce 9-role swarm delegation and Evidence-Before-Claims in FLOW-Guard.
    - Updated `.agents/skills/chimera-swarm-protocol/SKILL.md` to define all 9 swarm roles including `chimera-researcher`.
    - Enhanced `scripts/audit_tactile_and_transcript_skills.ps1` to programmatically verify `AGENTS.md` size <= 20 KB, Evidence-Before-Claims, and non-existence of `docs/STUDIO_MASTER_PLAN.md` (all 21 workspace skills verified, 0 errors).
  - **Rules Diet & Truncation Elimination (`AGENTS.md` & `docs/RULES_REFERENCE.md`):**
    - Condensed `AGENTS.md` down to 17,343 bytes (16.94 KB, well below the 20 KB limit and 24 KB auto-loader truncation threshold), keeping critical rules and all invariants fully operational at high density.
    - Preserved complete unabridged reference text, extended rationale, and whitepapers in `docs/RULES_REFERENCE.md` (37,282 bytes, UTF-8 BOM).
    - Convened the Committee: `reference-coordinator` audited cross-references and 9-role roster consistency; `qa-peer-auditor` verified 100% preservation of all 4 unbreakable invariants, relay shift, voxel primacy, spawn headroom, zero hardcoding, DoD, 3-chat topology, evidence-before-claims, and reply structure.
  - **Dedicated `RESEARCHER` Swarm Role & Skill (`chimera-researcher`, `docs/SWARM_ROSTER.md`, `AGENTS.md` section1, `.agents/skills/chimera-researcher/SKILL.md`):**
    - Expanded canonical swarm roster from 8 to 9 roles by adding `chimera-researcher` (`L.E.A.P.` protocol) so parent chats never pollute context with thousands of lines of raw logs or transcripts.
- **Status:** Active & synchronized (Prompt 2/30 in 3 - SKILL UP & WATCHDOG). Ready for Task 4 (regenerate dashboard) and Task 5 (archive historical blocks).

### Stream 8: Reverse Engineering Analyst (REA) & Minecraft Voxel Specialist (Active)
- **Focus:** `docs/REA_EXTRACTION_MANIFEST.md`, `src/Staging/MinecraftVoxel/`
- **Current Milestone:** Minecraft-Style 10-Stage Progressive Block Damage & Cracking Overlay Staged (`VoxelMiningDamageContracts.cs`, `voxel_damage_crack.gdshader`, `MiningOverlayNode3D.cs`, `VoxelMiningDamageTests.cs`, `CANDIDATE_SUBMISSION_PACKAGE.md`).
- **Recent Deliverables:**
  - **Local Drive "Game Mash" Probe (`rea-extractor`):** Exhaustively scanned `C:\Users\para-\Documents\antigravity\`, `C:\Users\para-\Documents\`, `C:\Users\para-\`, and `C:\`/`D:\` for any standalone `"game mash"` project or external `destroy_stage_0..9.png` assets. Confirmed `Project Chimera` is the sole repository in the workspace and synthesized the 10-stage procedural Voronoi fracture shader + optional 10-frame strip atlas sampler in alignment with `PRD_MASTER.md` ("Everything is a continuous mathematical slider").
  - **Dirty-Tree Pre-Flight Concurrency Intercept (`AGENTS.md` section16.1):** Detected `Stream1-Mainline-ArchitectJobs` actively holding `.agents/locks/core.lock` and modifying `MainWorld.cs` (`+130` lines uncommitted for Phase 8.9 Autonomous Colonist Architect Designations). Diverted all deliverables cleanly to `src/Staging/MinecraftVoxel/` to guarantee zero cross-chat file collisions.
  - **Staged Minecraft Voxel Block Cracking Package (`src/Staging/MinecraftVoxel/`):**
    - `VoxelMiningDamageContracts.cs`: Unmanaged `VoxelMiningOverlayState` struct and pure C# `VoxelMiningCrackMath` (`CalculateDamageStage` mapping `progress * 10.0` to `0..9`, `CalculateAcousticSpeedMs` computing $c = \sqrt{E / \rho}$, and `CalculateStrikePitchMultiplier`).
    - `voxel_damage_crack.gdshader`: 16x16 texel-quantized Voronoi fracture shader scaling radial crack propagation across stages `0..9` while respecting `u_slice_y` GPU Z-slicing.
    - `MiningOverlayNode3D.cs`: Godot 4 `Node3D` binding a `1.006m` overlay box to `(targetX, targetY, targetZ)`, synthesizing modal impact audio (`22050 Hz`, zero-starvation silence feed) pitched by $c = \sqrt{E / \rho}$, and emitting `GpuParticles3D` rock chips colored via `VoxelColorPalette.GetBaseColor`.
    - `VoxelMiningDamageTests.cs` & `CANDIDATE_SUBMISSION_PACKAGE.md`: Ready for `PRINCIPLE SKINNER` / `Stream 1: Mainline` graduation.
- **Status:** Active & synchronized (Prompt 3/30). Zero shared file collisions.

---

## 5. Next Immediate Roadmap: Step 2 - Dwarf Fortress Structural Cave-Ins & Voxel Mining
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
I am continuing as ARCHEMEDIES - the dedicated Research Oracle, Architecture Specialist, and Idea Stacking Engine for Project Chimera. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, and the living wiki index wiki/README.md BEFORE processing instructions. FIRST initiate the agent swarm by defining all 9 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 9/9 roles defined". Then verify the build with `dotnet test Chimera.sln` (411 tests passing). Remember: All research stays strictly isolated in wiki/ and docs/ without directly modifying Core or Godot presentation unless verifying cross-cutting architecture gates. Apply chimera-ideator to iteratively stack mechanics across domain boundaries and enforce the Rule 13 "Press 1 to Commit" protocol.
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
  5. **Desktop Shortcut Created:** Created `Project Chimera - Command Hub.lnk` on Windows Desktop pointing to `open_plan.bat`.
  6. Verified across 231/231 passing tests and headless Godot 4.7.2 boot (Exit Code 0).


