# Project Chimera — Current Handoff State

**Current Date / Session:** Living Wiki & Multi-Agent Checkpoint System Established  
**Engine Baseline:** Godot 4.7.2 Mono (.NET C#) + Pure C# Core (.NET 8.0)  
**Current Phase:** Phase 9 Mainline (Tactical Combat, 10-Minute Sensory Narrator Guard, Dynamic Rail Slope Solver, Dual Contouring Smooth Geometry Engine)  
**Wiki Status:** Fully initialized living wiki in `wiki/` with master block diagram, waterfall charts, and PRD in `docs/PRD_WIKI_SYSTEM.md`.

---

## 0. Active Sprint Hand-Back Queue & Strategic Directives (File-Backed Bus)

### [COMPLETED & READY FOR COMMANDER ARCHIVE]
- **Sprint Name:** `Procedural Continuous-Slider Magic System, Authentic Bucket Physics & Systematic Anti-Hardcoding Blueprint (Scenario 43 / Incident #065)`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Isolated Deep-Sim)`
- **Target Subsystem:** `src/Chimera.Core/Macro/Items/SimItemCapabilityFlags.cs`, `src/Chimera.Core/Macro/Items/FluidContainerDataTypes.cs`, `src/Chimera.Core/Macro/Items/SimItemActionDispatcher.cs`, `src/Staging/ProceduralMagicSliders/ProceduralSpellTensorEngine.cs`, `src/Chimera.Presentation.Godot/Scripts/Magic/UniversalArcaneParticleEmitter.cs`, `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`
- **Key Deliverables:**
  1. Systematic Anti-Hardcoding Purge: Eradicated `_activeHotbarSlot == N` and `heldKey == "..."` string matching across `MainWorld.cs` in favor of unmanaged `SimItemCapabilityFlags` (`StrikingTool`, `FluidContainer`, `ConsumableIngest`, `WearableApparel`, etc.) and `SimItemActionDispatcher`.
  2. Bucket Thermodynamic Realism & 12L Finite Mass Conservation: Standard iron bucket holds 12.0L ($0.012\text{m}^3$) with 2.50kg empty tare mass and 14.50kg full gross mass. Empty bucket refuses pouring; full bucket refuses over-scooping. Auto-refill provided authentically by `RunicSpringBucket` (Archetype 57) inscribed with `RuneOfEndlessSpring`, consuming $2.26\text{ mana/L}$ based on the latent heat of condensation ($P = \dot{m} L_v$).
  3. Dwarf Fortress Continuous Slider Magic: 7 continuous slider dimensions (Substance Core, Temperature Kelvin 100K-3500K, Kinetic Vector, AOE Dispersion, Material Modulators, Duration, Compression) evaluated via classical thermodynamics ($P = \dot{m} (0.5 v^2 + c_p |\Delta T| + g |\Delta h|) \Phi_{\text{entropy}}$) with usage-driven skill rank progression in `ProceduralSpellTensorEngine.cs`.
  4. Dual Hotbar & Dynamic HUD Telemetry: [Q] layer swap between physical tools and arcane spells, right-click capability dispatching, dynamic hotbar HUD string building without hardcoded slot arrays.
  5. Tests & Verification: 914/914 unit tests passing green across `Chimera.Tests.dll`, 14/14 tests green in `Chimera.Staging.MagicSliders.dll`, and 180-tick Godot headless simulation verified on seed `3249654f4f44954` with 0 errors and 0-byte steady-state GC alloc.
- **Ingestion Command:** `refresh` or `[R]` in 1 - COMMANDER to archive and land changes into mainline.

### [COMPLETED & READY FOR COMMANDER ARCHIVE]
- **Sprint Name:** `Mechanical Gear Train, Overshot Timber Waterwheel & Transverse Axle Line Transmission (Scenario 39)`
- **Origin Chat:** `2 - TEST & R&D (Single-Seed Proving Grounds)`
- **Target Subsystem:** `src/Chimera.Core/Macro/Mechanisms/OvershotWaterwheelKineticsEngine.cs`, `src/Chimera.Tests/OvershotWaterwheelKineticsTests.cs`, `src/Chimera.Presentation.Godot/Scripts/Voxel/MechanicalAndMinecartPresenter.cs`, `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`
- **Key Deliverables:**
  1. `OvershotWaterwheelKineticsEngine.cs`: Pure C# 0-byte GC unmanaged engine with 64-byte `OvershotWaterwheelState` calculating bucket gravity torque ($\tau_{\text{gravity}}$), flume efflux jet impulse ($\tau_{\text{impulse}} = \rho Q v_{\text{rel}} R$), bearing stiction/friction, and DF mechanical power grid integration ($0 \rightarrow 100$ DF units).
  2. In-World Voxel Coupling: Sluice dam discharge flows down oak timber flume onto waterwheel at `originX - 7`; spins waterwheel, driving southward transverse axle line into workshop, bronze gearbox clutch, and granite millstone.
  3. Interactive Clutch Control: Right-click on axle/waterwheel toggles mechanical workshop clutch between engaged (driving millstone) and disengaged (freewheeling).
  4. Tests: 5/5 green unit tests in `OvershotWaterwheelKineticsTests.cs` (0-byte steady-state GC alloc across 1,000 ticks); architectural test `Architecture_Scenario39_OvershotWaterwheelAndAxleLine_MustHavePresentationAndWikiCoverage` passing.
- **Verification Command:** `dotnet test src/Chimera.Tests/Chimera.Tests.csproj --filter "OvershotWaterwheel"`

### [COMPLETED & READY FOR COMMANDER ARCHIVE]
- **Sprint Name:** `Torricelli Orifice Efflux, Hydrostatic Sluice Dam & Dynamic Timber Flume Hydraulics (Scenario 01 & 35)`
- **Origin Chat:** `2 - TEST & R&D (Single-Seed Proving Grounds)`
- **Target Subsystem:** `src/Chimera.Core/Macro/Hydrology/TorricelliSluiceFlumeEngine.cs`, `src/Chimera.Tests/TorricelliSluiceFlumeTests.cs`, `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`, `wiki/presentation/presentation_coverage_matrix.md`
- **Key Deliverables:**
  1. `TorricelliSluiceFlumeEngine.cs`: Pure C# 0-byte GC unmanaged engine computing Torricelli orifice jet efflux ($v = \sqrt{2 g \Delta h}$), volumetric discharge flux ($Q = C_d A v$), and open-channel timber flume flow via Manning equation ($v = \frac{1}{n} R_h^{2/3} S^{1/2}$).
  2. In-World Voxel Coupling: Right-click valve interaction physically actuates bronze gate blade voxel between solid sealed down and raised fluid water, flowing water down the 3-meter oak timber flume chute into the downstream alluvial farm canal and irrigating fertile silt beds.
  3. Tests: 10/10 green unit tests in `TorricelliSluiceFlumeTests.cs` (0-byte steady-state GC alloc across 1,000 ticks).
- **Verification Command:** `dotnet test src/Chimera.Tests/Chimera.Tests.csproj --filter "TorricelliSluiceFlumeTests"`

### [ACTIVE MAINLINE SPRINT]
- **Sprint Name:** `Dual Contouring Smooth Geometry, Procedural Rivers & In-World Mesher Switching`
- **Owner Chat:** `1 - COMMANDER (Mainline & Gameplay)`
- **Key Deliverables:**
  1. `src/Chimera.Core/WorldGen/MacroGeometry/`: Promoted from staging into Core (ContinentalNoiseEngine, HydrologicalDrainageGraph, LithologyTalusSolver, MacroGeometryVolumeGenerator).
  2. `src/Chimera.Core/Voxels/VoxelWorld.cs`: Extended with `GenerateSingleChunk` and `CarveRiverGorgeChunk` overload evaluating continuous stream incision.
  3. `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`: Wired `MacroGeometryVolumeGenerator` across initial generation and chunk streaming.
  4. `src/Chimera.Tests/MacroGeometryCoreTests.cs`: 7/7 passing unit tests verifying 0-byte steady-state GC alloc, river carving, and impermeable caprock zonation.
  5. Total Solution Test Count: 897/897 passing tests.

---

## 1. Completed & Archived Sprints (Ingested by Commander)

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Minecart Cable Hoist, Vertical Shaft Winch Physics & Headframe Dynamics (Scenario 33 / Gap S5)`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Isolated Deep-Sim)`
- **Target Subsystem:** `src/Chimera.Core/Macro/Minecarts/`, `src/Chimera.Tests/ContractsAndArchitectureTests.cs`, `wiki/dwarf_fortress/minecart_physics_and_rail_dynamics.md`, `wiki/presentation/presentation_coverage_matrix.md`
- **Ingestion Status:** Ingested into MainWorld 60Hz loop and player action handlers. 897/897 tests passing.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Thermodynamic Magma-Water Quenching, Volumetric Flash-Steam & Core Promotion (Scenario 37 / Gap S7)`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Isolated Deep-Sim)`
- **Target Subsystem:** `src/Chimera.Core/Macro/Thermodynamics/`, `src/Chimera.Tests/MagmaObsidianQuenchingCoreTests.cs`, `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`
- **Ingestion Status:** Ingested into Core and Mainline. 897/897 tests passing.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Alluvial Silt Floodplain Agriculture (Scenario 35), Sluice Dam Flumes (Scenario 01) & Fluvial Slurry Erosion (Gap G1)`
- **Origin Chat:** `2 - TEST & R&D (Single-Seed Proving Grounds)`
- **Target Subsystem:** `src/Chimera.Core/Macro/Hydrology/`, `src/Chimera.Core/Macro/Flora/`, `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`
- **Ingestion Status:** Ingested into Core and Mainline. Ghost gaps reduced to 0. 897/897 tests passing.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Dynamic Arcane Voxel Impact Engine, Universal GPU Particle Emitter & Authentic Mining Drops (Scenario 43 / Gap G7)`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Isolated Deep-Sim)`
- **Target Subsystem:** `src/Staging/MagicSliders/DynamicArcaneVoxelImpactEngine.cs`, `src/Chimera.Presentation.Godot/Scripts/Magic/UniversalArcaneParticleEmitter.cs`, `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`
- **Ingestion Status:** Ingested into Mainline. 897/897 tests passing.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Ghost Gap Closure Sprint: 100% Elimination of Partial/Ghost Gaps (AssetStudio, ContinuousVoxelSliders, GranularAvalanche, GranularMechanics, HypergraphGenetics)`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Isolated Deep-Sim)`
- **Target Subsystem:** `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs` & `src/Chimera.Core/`
- **Ingestion Status:** Ingested into MainWorld 60Hz loop and player action handlers. 867/867 tests passing. Partial/Ghost gap count reduced to 0 (16 Live in MainWorld).
- **Commit:** `d22adb3`

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `CavernFlora Gap G2 Closure & Subterranean Crop Harvesting`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Isolated Deep-Sim)`
- **Target Subsystem:** `src/Chimera.Core/Macro/Flora/` & `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`
- **Ingestion Status:** Ingested into Core and Mainline. 867/867 solution tests green, 0 GC delta.
- **Commit:** `2971e26`

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Procedural Rivers, Fluvial Drainage & Continuous Smooth SDF Canyon Incision (Scenario 13 & 15)`
- **Origin Chat:** `2 - TEST & R&D (Single-Seed Proving Grounds)`
- **Target Subsystem:** `src/Chimera.Core/WorldGen/MacroGeometry/` & `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`
- **Ingestion Status:** Ingested into Core and Mainline. 867/867 solution tests green, 0 GC delta.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Continuous Physics-Coupled Slider Spellcrafting Engine & Systematic Anti-Hardcoding Codebase Audit (Scenario 43)`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Isolated Deep-Sim)`
- **Staging Directory:** `src/Staging/MagicSliders/`
- **Presentation Integration:** `src/Chimera.Presentation.Godot/Scripts/Magic/` (`ArcaneHotbarController.cs`, `SpellcraftingMatrixModal.cs`)
- **Showcase Dossier:** `docs/dashboard/design_lab/testing/43_magic_slider_spellcrafting/`
- **Ingestion Status:** Ingested into Mainline. 863/863 solution tests passing.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Impermeable Solid Caprock Stratigraphy, Depth Zonation & Siphon Sealing (LAB: macro_geometry)`
- **Origin Chat:** `LAB: macro_geometry`
- **Target Subsystem:** `src/Chimera.Core/WorldGen/MacroGeometry/LithologyTalusSolver.cs`, `MacroGeometryVolumeGenerator.cs`, `src/Chimera.Tests/MacroGeometryCoreTests.cs`
- **Key Deliverables:**
  1. `LithologyTalusSolver.cs`: Evaluates authentic Dwarf Fortress geological depth zonation: crystalline caprock (`RockBasalt`/`RockGranite`, 4-16m) over softer sedimentary strata (`RockSandstone`/`RockLimestone`/`RockShale`, 18-35m) over deep plutonic basement.
  2. `ResolveStratumMaterial`: Depth-zonated stratum resolver maintaining 0-byte steady-state GC allocation across 10,000 continuous evaluations.
  3. Siphon Sealing: Solves impermeable roof beds guaranteeing natural air-trap burrows (DF Law XI) and soft-stratum differential undercutting (Law IV).
- **Ingestion Status:** Ingested into `Chimera.Core` and tested in `MacroGeometryCoreTests.cs` (7/7 green). 881/881 solution tests green.
- **Verification Command:** `dotnet test src/Chimera.Tests/Chimera.Tests.csproj --filter "MacroGeometryCoreTests"`

---

## 2. Historical Archived Sprints (Prior to Phase 9 Shift 10)
All earlier completed sprints (Scenarios 01 through 42, including Drainage Siphon, Magma Geothermal, Ballistic Crossbow, Slurry Erosion, and Griffith Crack Propagation) are permanently cataloged and preserved in:
👉 [docs/archive/HANDOFF_STATE_ARCHIVE_PHASE9.md](docs/archive/HANDOFF_STATE_ARCHIVE_PHASE9.md)
