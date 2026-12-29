# Project Chimera — Handoff State

- **From:** `1 - COMMANDER (Mainline & Gameplay)`
- **Target Chat:** `1 - COMMANDER (Mainline & Gameplay)` (Next Session)
- **Archive:** Older sprint handoffs are stored in `docs/archive/` (including `docs/archive/HANDOFF_STATE_2026-12-28.md`).

## Next Thing To Do
1. **Monitor / Integrate `OPEN_FOR_SHAUN` Tracks (`docs/architecture/BRANCH_ROADMAP_BOARD.json`):**
   - `branch_shaun_electrohydrodynamic_ion_thrusters` (`OPEN_FOR_SHAUN`, owner `SHAUN`) — `ElectrohydrodynamicIonThrusterEngine` + `MainWorld.ElectrohydrodynamicIonThrusters.cs` + `ElectrohydrodynamicIonThrusterEngineTests.cs`.
   - `branch_shaun_spin_caloritronic_heat_valves` (`OPEN_FOR_SHAUN`, owner `SHAUN`) — `SpinCaloritronicHeatValveEngine` + `MainWorld.SpinCaloritronicHeatValves.cs` + `SpinCaloritronicHeatValveEngineTests.cs`.
2. **Pick Up Next Pillar 7+ / Roadmap Item (`docs/PROJECT_GOALS_AND_TODO.md`):**
   - Check remaining `OPEN` / Pillar 9+ tracks in `docs/architecture/BRANCH_ROADMAP_BOARD.json` once verified.

## Latest Completed Integrations (`2026-12-29`)
- **`MagnetostrictiveAcousticPumps` & `CryogenicSuperfluidHeatpipes` (`MERGED_ON_MAIN`):** Added pure C# 0B-GC `MagnetostrictiveAcousticPumpEngine` and `CryogenicSuperfluidHeatpipeEngine`, unit tests (`MagnetostrictiveAcousticPumpEngineTests`, `CryogenicSuperfluidHeatpipeEngineTests`), `MainWorld.*` init/step/render/F3/`/magnetopump`/`/superfluid` hooks, and updated `docs/architecture/BRANCH_ROADMAP_BOARD.json` (with 2 new `OPEN_FOR_SHAUN` tracks queued).
- **`MaterialRegistry` Ternary Cleanup (9 Core Files):** Replaced hardcoded `MaterialId` property ternaries with `MaterialRegistry` queries across `FluidContainerDataTypes`, `CryogenicBrinePipeEngine`, `MagnetocaloricCryoRegeneratorEngine`, `MaterialFractureProfiles`, `PiezomagneticStrainDamperEngine`, `SuperconductingFluxLevitationEngine`, `ThermoacousticCryocoolerEngine`, `AtmosphericThermalColumnSampler`, and `SubterraneanHydrologyCoupler`.
- **`GiantCrabWalker` Full 2D + Strafe + Climb Control:** Upgraded `GiantCrabWalker.cs`, `MainWorld.Crab.cs`, and `MainWorld.HeroPhysics.cs` for full omnidirectional 2D movement, strafing, and surface/wall climbing.
- **Avatar 400% Verticality Tropical Alien Jungle (R1+R2) & Hollow Earth Scale Sync:** Enhanced `HollowSphereGenerator.cs` (400% verticality crust/relief scales: `OuterRadius = 560m` / `1160m` / `5760m` / `11080m`), `DragonSunLighting.cs`, `FloatingPlanetoidField.cs`, `RadialFloraField.cs`, `NaturalForestPlacementEngine.cs`, `GeologicalStratigraphyGenerator.cs`, `ProceduralTreeGenomeEngine.cs`, `MicroVoxelForestPresenter.cs`, `MainWorld.RadialHollowEarth*.cs`, `nature_microvoxel_tree.gdshader`, `voxel_terrain.gdshader`, and synced `HollowEarthParityTests.cs` & `HollowEarthPortalBridgeTests.cs`.

## Earlier Integrations (`2026-12-28`)
- **`P1-I` Pass 2 Visual & Streaming Parity:**
  - `GeologicalStratigraphyGenerator.cs`: Added steep crag shoulder bare fractured rock spur exposure (`SampleRockCragFracture3D`) and unified `ComputeStrataBounds` for bit-identical `SampleVoxel` / `SampleVoxelInColumn` strata bounds.
  - `voxel_terrain.gdshader` & `voxel_fluid.gdshader`: Enhanced terrain rock/grass micro-detail, shallow-water caustic clarity envelope & chromatic dispersion, and grazing-angle Fresnel sky/cloud horizon mirror reflections.
  - `VolumetricCloudRenderer.cs`: Replaced `PlaneMesh` with CW-wound `ArrayMesh` canopy + high-altitude multi-octave FBM cirrus canopy (`MeshSizeM = 4800m`), Mie silver-lining colors, and horizon fade parameters.
  - `MainWorld.TeleportStreaming.cs`: Added inner-ring (`0-60m`) fast completion check cadence, elevated post-teleport GPU mesh upload budget (`64`) with `12.5ms` frame-freeze guard, and automatic budget restoration.
- **`MarketEconomy.TryBestTrade` Fix (`MarketEconomy.cs`):** Fixed trade route evaluation to skip zero-coin destination markets (`_markets[n].Coin <= 0.0`) and evaluate `TryRoute` profit across every positive-margin linked market instead of only the highest-margin neighbor.
- **Hollow Earth Sprints 3–5 (`c6c0c39`):** Integrated 10 km scale (`InnerRadius = 5000m`), real 3D biomes/mountains/lakes, Abyssal/ManaArena guards, `Camera.Near = 0.05f`, chunk/flora streaming budgets, 4-layer flora, and visible spawn water (`18,179L`).
- **`branch_shaun_magnetorheological_shock_arrestors` & `branch_shaun_thermogalvanic_brine_cells`:** Integrated into `main` with `0B`-GC Core engines, CW `ArrayMesh` visuals, `UnifiedPotentialField`, `CausalFluxBus`, and `F3` / Command Chat hooks.
- **`branch_shaun_magnetostrictive_acoustic_pumps` & `branch_shaun_cryogenic_superfluid_heatpipes`:** Wired `Init*`, `Step*`, `Render*`, F3 debug lines, and `/magnetopump` & `/superfluid` Command Chat hooks into `MainWorld` hubs on `main`.
