# Project Chimera — Current Handoff State

**Current Date / Session:** Living Wiki & Multi-Agent Checkpoint System Established  
**Engine Baseline:** Godot 4.7.2 Mono (.NET C#) + Pure C# Core (.NET 8.0)  
**Current Phase:** Phase 7 Underway (Realized Creatures, Shelter Bunker Presentation, Rain Hazard Cycle Live in Godot)  
**Wiki Status:** Fully initialized living wiki in `wiki/` with master block diagram, waterfall charts, and PRD in `docs/PRD_WIKI_SYSTEM.md`.

---

## 0. Active Sprint Hand-Back Queue & Strategic Directives (File-Backed Bus)

### [READY FOR COMMANDER ARCHIVE]
- **Sprint Name:** `Continuous Physics-Coupled Slider Spellcrafting Engine & Systematic Anti-Hardcoding Codebase Audit (Scenario 43)`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Isolated Deep-Sim)`
- **Staging Directory:** `src/Staging/MagicSliders/`
- **Presentation Integration:** `src/Chimera.Presentation.Godot/Scripts/Magic/` (`ArcaneHotbarController.cs`, `SpellcraftingMatrixModal.cs`)
- **Showcase Dossier:** `docs/dashboard/design_lab/testing/43_magic_slider_spellcrafting/`
- **Key Deliverables & File Modifications:**
  1. `src/Staging/MagicSliders/ContinuousMagicSliderEngine.cs`:
     - Continuous physics & thermodynamic tensor evaluator in pure C# (0-byte steady-state GC alloc across 10,000 tick evaluations).
     - Couples instantaneous thrust ($F = \dot{m} \cdot v$), kinetic power ($P = \frac{1}{2} \dot{m} v^2$), specific enthalpy, and temperature-driven phase transitions ($150\text{K}$ cryo ice needles to $1450\text{K}$ molten basalt magma).
     - Modulates voxel yield strength ($4800\text{ kPa} \rightarrow 200\text{ kPa}$), local gravity vectors ($-1.0g \dots +2.0g$), and acoustic dampening.
  2. `src/Staging/MagicSliders/SpellTensorDescriptor.cs`:
     - Blittable unmanaged struct encapsulating mass flow ($0.1 \dots 100\text{ kg/s}$), velocity ($1 \dots 65\text{ m/s}$), enthalpy ($150\text{K} \dots 2000\text{K}$), AoE ($0.5 \dots 16\text{m}$), and source disciplines.
  3. `src/Staging/MagicSliders/SpellMasteryTracker.cs`:
     - Experiential unmanaged record clamping and expanding allowable thresholds (Novice $1.5\text{m}$ AoE to Archmage $16.0\text{m}$ AoE).
  4. `src/Chimera.Presentation.Godot/Scripts/Magic/ArcaneHotbarController.cs`:
     - Standard **[Q]** key toggle swapping between Mundane Physical Tools and Arcane Spell Hotbar with first-person runic viewmodel hand rig and dynamic color pulse.
  5. `src/Chimera.Presentation.Godot/Scripts/Magic/SpellcraftingMatrixModal.cs`:
     - Interactive vector-lattice sandbox with live GPU SubViewport 3D proof, real-time physical telemetry HUD, and 1-click slot inscription.
  6. **Anti-Hardcoding Codebase Audit:**
     - Cleared hardcoded slot checks (`_activeHotbarSlot == 7`, `_activeHotbarSlot == 6`, fallback tool slot switch in block placement) in `MainWorld.cs`. Action dispatch now derives strictly from item archetypes/keys (`heldKey is "plump_helmet" or "feed"`).
  7. `src/Chimera.Tests/ContractsAndArchitectureTests.cs`:
     - Enacted permanent AST architecture regression test `Architecture_ActionDispatch_ProhibitsHardcodedNumericSlotBranches_LawVAndLawVIII`.
- **Verification Summary:**
  - **100% Green Solution Tests:** 858/858 tests passing in `Chimera.Tests.dll`, 6/6 tests passing in `Chimera.Staging.MagicSliders.dll`.
  - **Zero-Allocation DoD Invariant:** 0-byte steady-state GC delta verified across 10,000 evaluations.
- **Ingestion Command for Commander:**
  ```powershell
  # Commander: Ingest Continuous Magic Slider Engine, Arcane Hotbar, and Anti-Hardcoding Audit
  dotnet build Chimera.sln --no-incremental
  dotnet test Chimera.sln
  git add src/Staging/MagicSliders/ src/Chimera.Presentation.Godot/Scripts/Magic/ src/Chimera.Presentation.Godot/Chimera.Presentation.Godot.csproj src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs src/Chimera.Tests/ContractsAndArchitectureTests.cs docs/dashboard/design_lab/testing/43_magic_slider_spellcrafting/ docs/dashboard/design_lab.html scripts/chimera_protocol_handler.bat Chimera.sln wiki/presentation/presentation_coverage_matrix.md HANDOFF_STATE.md docs/PREEMPTIVE_FORESIGHT_LEDGER.md AGENTS.md
  git commit -m "feat(magic-sliders): Continuous physics-coupled slider spellcrafting engine, arcane hotbar matrix, and anti-hardcoding AST audit"
  ```

### [READY FOR COMMANDER ARCHIVE]
- **Sprint Name:** `Single-Seed Proving Grounds Standard, Grid Card Directory & Thread-Safety Engine Fix (Seed 3249654f4f44954)`
- **Origin Chat:** `2 - TEST & R&D (Single-Seed Proving Grounds)`
- **Target Seed:** `3249654f4f44954` (`0x03249654F4F44954` / `226475459341404500`)
- **Key Deliverables & File Modifications:**
  1. `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`:
     - **Thread-Safety Invariant Fix:** Extracted bioluminescent spore calculation out of background 60Hz worker thread into pure C# unmanaged state (`_sporeLightAnchorPos`, `_pendingSporeLightEnergy`, `_pendingSporeLightColor`). Resolved Godot 4 `get_position()` / `set_color()` cross-thread access violation; deferred presentation synchronization safely to `_Process` on the main thread.
     - **Dynamic Test & Spawn Routing:** Added `--test <name>` and `--spawn <x,y,z>` command-line parsing to `MainWorld._Ready()`. Resolves test aliases (`dam`, `flora`, `debris`, `troglodytes`, `forge`, `brewery`, `crate`, `sunken_sea`, `trade_depot`, `magma`, `crossbow`, `drainage`, `shaft`, `psychology`, `hoist`, `spire`, `spawn`) directly to seed coordinates. Overrides prior saved session in `PlayerSessionPersistence` with 2-block open-air headroom.
     - **Unified In-Game Chat Teleportation:** Upgraded `/test <name>` command in `MinecraftCommandChat.cs` to leverage `ResolveTestScenarioSpawn`.
  2. `TESTS/Launch_TestGame_Seed_3249654f4f44954.bat`:
     - Added `%*` argument pass-through to forward `--test <name>` and `--spawn` flags into engine launch.
  3. `docs/dashboard/test_grounds.html`:
     - Delivered full cyber-industrial Proving Grounds Card Console with 16 co-existing test zones, depth badges, historical improvement logs, visual proof screenshots, 1-click launch buttons, and in-game `/test` copy commands.
  4. `docs/dashboard/index.html`:
     - Added the "Single-Seed Test Grounds Console" launcher card and upgraded clipboard script `copyText()` to automatically prepend `cd "C:\Users\para-\Documents\antigravity\Project Chimera"; `, permanently resolving PowerShell directory mismatch exceptions.
- **Verification Summary:**
  - **100% Green Solution Tests:** 822/822 tests passing in `Chimera.Tests.dll`, 0 failures across all staging assemblies.
  - **Zero-Allocation DoD Loops:** 0-byte steady-state GC delta verified.
  - **Headless Engine Run:** Godot headless execution verified for 180 frames with 0 errors and 0 warnings (`test_thread_err.txt` empty).
- **Ingestion Command for Commander:**
  ```powershell
  # Commander: Ingest Single-Seed Proving Grounds Standard & verify clean build
  dotnet build Chimera.sln --no-incremental
  dotnet test Chimera.sln
  git add src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs TESTS/Launch_TestGame_Seed_3249654f4f44954.bat docs/dashboard/test_grounds.html docs/dashboard/index.html
  git commit -m "feat(test-grounds): Single-seed authentic proving grounds standard, thread safety fix, and dashboard card directory"
  ```

### [READY FOR COMMANDER ARCHIVE]
- **Sprint Name:** `Frontier Sprint 11 (Scenario 37): Thermodynamic Magma Solidification & Obsidian Glass Quenching`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Frontiers & Deep-Sim)`
- **Staging Directory:** `src/Staging/MagmaObsidianQuenching/`
- **Showcase Dossier:** `docs/dashboard/design_lab/testing/37_magma_obsidian_quenching/`
- **Verification Summary:**
  1. **Thermodynamic Contact & Flash Steam Phase Change:** Evaluates boiling heat flux ($15,000\text{ W/(m}^2\cdot\text{K)}$) and latent vaporization ($2.26\text{ MJ/kg}$) at $1:1600$ volumetric steam expansion with unmanaged structs (`MagmaThermalCellState` 24B, `QuenchTelemetry` 16B, `SolidifiedRockDescriptor` 20B).
  2. **Glass Transition Kinetics & Vitrification:** When quench rate $\frac{dT}{dt} \ge 45\text{ K/s}$, molten magma vitrifies into amorphous `MaterialId.RockObsidian` with $4.2\text{nm}$ scalpel-edge conchoidal sharpness; slow cooling forms crystalline `MaterialId.RockBasalt`.
  3. **100% Green Tests:** 5/5 tests passing in `MagmaObsidianQuenchingTests.cs` (0-byte steady-state GC alloc).

### [READY FOR COMMANDER ARCHIVE]
- **Sprint Name:** `PROJECT GOD Frontier Engine Suite: GPU Compute Cluster Culling (87 FPS), Voxel Ground Cover Engine, Analytical Terrain Crest Occlusion, LBM Atmospheric Coupling & SH Radiance`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Project God Frontiers)`
- **Sandbox Directory:** `C:\Users\para-\Documents\antigravity\PROJECT GOD\`
- **Core Production Files Delivered:**
  1. `ActiveNotchedTrunkNode.cs`: 40cm geometric void gap, dynamic holding hinge, and cantilever gravity micro-lean.
  2. `foliage_gaussian_splat.gdshader`: Radial botanical needle sprig & leaflet cutout synthesis with SH L2 ground bounce light and torch firelight injection.
  3. `VoxelAnchorFoliageGenerator.cs`: Golden-ratio ($\phi = 137.5^\circ$) phyllotaxis canopy synthesis and enclosed conifer boughs (`0.40f` canopy radius ratio).
  4. `LatticeBoltzmannWindGrid.cs`: D3Q7 unmanaged cellular atmospheric lattice (9,216 cells) with multi-source thermal convective updrafts (torches, forest fires, campfires, crucibles).
  5. `SphericalHarmonicsRadianceField.cs`: 9-coefficient $L_2$ directional irradiance field (82,944 coeffs/channel) with ground diffuse bounce and point light probe injection.
  6. `MicroSeismicShockwaveSolver.cs`: Rankine-Hugoniot anelastic elastic shockwave dissipation replacing arbitrary screen shake.
  7. `GpuGroundCoverEngine.cs`: High-speed procedural ground cover culler (35,000 grass tufts / ferns) binned into 16m spatial patches with 1.65ms culling latency and 0-byte GC alloc.
  8. `ground_cover_sim_sway.gdshader`: Sim-synced LBM wind sway, physical avatar capsule trampling displacement, and blade tip translucency.
  9. `GpuClusterCuller.cs`: Upgraded with analytical terrain crest horizon occlusion culling against rolling voxel surfaces ($Y = \sin(0.04X)\cdot 3.5 + \cos(0.04Z)\cdot 3.5$).
  10. `ProbeReflectionVolume.cs`: 2,048 local specular reflection probes ($16 \times 8 \times 16$ lattice) evaluating split-sum specular environment radiance without cubemaps (0-byte GC alloc).
  11. `KineticWoodcuttingEngine.cs` & `ComputeClusterCullingProvingGround.cs`: Dynamic felling zone boundary feedback ($0.35\text{m} \le Y_{\text{rel}} \le 1.95\text{m}$), 244k cluster canopy rendering, reflection cache integration, and proof capture telemetry.
- **Verification Gates Passed:**
  - Non-incremental build: `dotnet build Chimera.sln --no-incremental` passed with **0 errors**, 3 warnings.
  - Unit tests: `dotnet test --filter ContractsAndArchitectureTests` passed: **37/37 green**.
  - Headless engine execution: `Godot_v4.7.2-stable_mono_win64_console.exe --headless` exited with **code 0**.
  - Steady-state heap allocation: **0 bytes GC delta**.
  - Hardware Eye-Verification (Law XII): Forward+ Vulkan screenshot captured on RTX 3060 Ti (`proof_volumetric_foliage_3d.png`) verifying 244,000 canopy clusters + 35,000 ground cover tufts, LBM thermal buoyancy, and terrain occlusion culling dropping visible tufts to 14,556 (~43% vertex saving).
- **Ingestion Command for Commander:**
  ```powershell
  # Commander: Ingest verified PROJECT GOD engine upgrade suite into Chimera mainline:
  Copy-Item -Path "C:\Users\para-\Documents\antigravity\PROJECT GOD\game\src\Chimera.Presentation.Godot\Scripts\Voxel\*" -Destination "src\Chimera.Presentation.Godot\Scripts\Voxel\" -Recurse -Force
  Copy-Item -Path "C:\Users\para-\Documents\antigravity\PROJECT GOD\game\src\Chimera.Presentation.Godot\Shaders\*" -Destination "src\Chimera.Presentation.Godot\Shaders\" -Recurse -Force
  Copy-Item -Path "C:\Users\para-\Documents\antigravity\PROJECT GOD\game\src\Chimera.Presentation.Godot\Scripts\Scenes\ComputeClusterCullingProvingGround.cs" -Destination "src\Chimera.Presentation.Godot\Scripts\Scenes\ComputeClusterCullingProvingGround.cs" -Force
  ```

---

## 1. Completed & Archived Sprints (Ingested by Commander)

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Frontier Sprint 12 (Scenario 42): 3D Granular Debris Flow & Dynamic Angle of Repose Avalanche`
- **Origin Chat:** `2 - DESIGN LAB & R&D (Frontiers & Deep-Sim)`
- **Target Subsystem:** `src/Chimera.Core/Macro/Granular/GranularAvalanchePhysicsEngine.cs`
- **Showcase Dossier:** `docs/dashboard/design_lab/testing/42_granular_talus_avalanche/`
- **Verification Summary:**
  1. **Mohr-Coulomb Angle of Repose:** Unmanaged structs (`GranularCellState` 24B, `AvalancheTelemetry` 16B, `TalusSlopeApronDescriptor` 24B) determining cellular stability via critical slope gradient $\Delta h_{\text{crit}} = \Delta x \tan\phi$.
  2. **Mass-Conserved Granular Slumping ($\Delta V = 0$):** Unstable particulate volumes transfer downhill into adjacent cells, forming stable talus aprons without volume drift.
  3. **Dynamic Kinetic Momentum & Impact Forces:** Calculates impact forces ($F = \frac{1}{2}\rho v^2 A$) delivered to colliding barriers or pawns.
  4. **Hardware Eye-Verification (Law XII):** Forward+ Vulkan proof captured and eye-verified on RTX 3060 Ti (`screenshot_talus_avalanche.png`, 658,228 bytes) showing first-person viewmodel, active chat logs (`Granular Talus: Repose 36.5° | Stored Vol 18.5 m³`), and 0-byte steady-state GC alloc.
  5. **100% Green Solution Tests:** 5/5 tests passing in `GranularAvalanchePhysicsEngineTests.cs`.

### [ARCHIVED & INGESTED BY COMMANDER]
- **Sprint Name:** `Single-Seed Authentic Engine Testing & Verification Pipeline (Seed 3249654f4f44954)`
- **Origin Chat:** `2 - TEST & R&D (Single-Seed Proving Grounds)`
- **Target Seed:** `3249654f4f44954` (`0x03249654F4F44954` / `226475459341404500`)
- **Verification Summary:** Decommissioned 22 synthetic labs, added `/test` command suite across seed terrain, verified 180-frame headless boot, 1000-tick chaos fuzzer, and 0-byte steady-state GC alloc. All solution tests green.

---

## 2. Historical Archived Sprints (Prior to Phase 9 Shift 10)
All earlier completed sprints (Scenarios 01 through 42, including Drainage Siphon, Magma Geothermal, Ballistic Crossbow, Slurry Erosion, and Griffith Crack Propagation) are permanently cataloged and preserved in:
👉 [docs/archive/HANDOFF_STATE_ARCHIVE_PHASE9.md](docs/archive/HANDOFF_STATE_ARCHIVE_PHASE9.md)
