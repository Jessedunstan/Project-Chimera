# Project Chimera — Handoff State

- **From:** `1 - COMMANDER (Mainline & Gameplay)`
- **Target Chat:** `1 - COMMANDER (Mainline & Gameplay)` (Next Session)
- **Archive:** Older sprint handoffs are stored in `docs/archive/`.

## Next Thing To Do
1. **Pick Up Next `OPEN_FOR_SHAUN` Tracks or `P1-I` Visual Pass 2 / Pillar 7+:** Two fresh `OPEN_FOR_SHAUN` tracks are registered in `docs/architecture/BRANCH_ROADMAP_BOARD.json`:
   - `branch_shaun_magnetohydrodynamic_brine_pumps` (`MagnetohydrodynamicBrinePumpEngine`, `MainWorld.MagnetohydrodynamicBrinePumps.cs`)
   - `branch_shaun_barometric_cavern_whistles` (`BarometricCavernWhistleEngine`, `MainWorld.BarometricCavernWhistles.cs`)

## Latest Completed Integration (Overnight `/do-all` Relay — 2026-12-28)
- **Goal 8 — Water Sprint + AAA Meniscus, Caustics & Steepest-Gradient Hydrology (`DONE 2026-12-28`):** Fixed stagnant/diagonal water minima via steepest-gradient flow in `DfPressurizedHydrologyEngine`, replaced drained surface blocks with capillary puddles / wet soil, and added smooth meniscus & caustics water meshing across `GreedyVoxelMesher`, `DualContourMesher`, `voxel_fluid.gdshader`, `MainWorld.PressurizedHydrology.cs`, and `GreedyVoxelMesherFluidTests.cs`.
- **Goal 9 — Physical Collision Backlog (`DONE 2026-12-28`):** Wired unified `VoxelWorld` + `AabbVoxelCollider` / `MainWorld.HeroPhysics.cs` collision across `MainWorld.HollowEarthDimension.cs`, `MainWorld.ProvingGroundsGraduated.cs`, `MainWorld.ManaBossArena.cs`, `TestSeedCreatureBestiarySite.cs`, `TestSeedBotNeuroArenaSite.cs`, `MobileVoxelPlatformPresenter.cs`, `MainWorld.MobileMounts.cs`, `ApexCavernEcologyPresenter.cs`, `SkyCreaturePresenter.cs`, and `MainWorld.Input.Interactions.cs`.
- **Goal 10 — Day/Night Cycle, Ecology, Genetics & Real Stockpiles/Beds (`DONE 2026-12-28`):** Wired live day/night cycle (`MainWorld.Process.Atmosphere.cs`, `MainWorld.Elves.cs`), `FoodWebEcosystem`, `CavernFloraSimEngine`, genetics, and real somatic needs across 3D creature presenters (`DayNightAndCreatureSomaticLoopTests.cs`), and replaced infinite-stockpile/float-only eating & sleeping in `ColonistLogisticsEngine`, `HumanCastleSettlementEngine`, and `PawnJobDriver3D` with real inventory & bed consumption (`ColonistEatsHarvestTests.cs`).
- **Giant/Alien Chlorophyll & SpeedTree Forest Overhaul (`DONE 2026-12-28`):** Upgraded `ProceduralTreeGenomeEngine` (14 species), `NaturalForestPlacementEngine`, `MicroVoxelForestPresenter`, and `nature_microvoxel_tree.gdshader` (`MainWorld.TreeLeavesProof.cs`, `MainWorld.RadialHollowEarth.Trees.cs`).
- **Integrated `OPEN_FOR_SHAUN` Tracks (`MERGED_ON_MAIN`):**
  - `branch_shaun_electrostatic_dust_precipitators` (`ElectrostaticDustPrecipitatorEngine`, `MainWorld.ElectrostaticPrecipitators.cs`, `ElectrostaticDustPrecipitatorEngineTests.cs`).
  - `branch_shaun_acoustic_cavern_sonar` (`AcousticCavernSonarEngine`, `MainWorld.AcousticCavernSonar.cs`, `AcousticCavernSonarEngineTests.cs`).
  - `branch_shaun_thermoelectric_peltier_coolers` (`ThermoelectricPeltierCoolerEngine`, `MainWorld.ThermoelectricPeltierCoolers.cs`, `/peltier`, wired with `_causalFluxBus` + `F3` overlay).
  - `branch_shaun_bioluminescent_spore_lanterns` (`BioluminescentSporeLanternEngine`, `MainWorld.BioluminescentSporeLanterns.cs`, `/sporelantern`, wired with `_causalFluxBus` + `F3` overlay).
