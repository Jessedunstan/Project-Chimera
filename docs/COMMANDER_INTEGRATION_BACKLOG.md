# Project Chimera - Prioritized Commander Integration & Cleanup Backlog

> **Generated:** 2026-12-08 | **Source:** `docs/UNFINISHED_WORK_TRACKER.md` (`scripts/audit_unfinished_work.ps1`)
> **Owner:** `1 - COMMANDER (Mainline & Gameplay)` (Watchdog cannot edit `src/` per Law I / §1 Lane Guard)

This document triages the **106 Core-Orphaned**, **2 Tool-Only**, **62 Staging-Linked-Uncalled**, and **39 Staging-Only** files in `docs/UNFINISHED_WORK_TRACKER.md` into an actionable backlog so nothing built by past chats stays forgotten.
*(Note: Wave 2 Recipes 7 & 8 — `VoxelChunkStreamer.TryRegisterDeClusteredLandmark` at `MainWorld.cs:722-737` and `ColonistRenderState` at `WorldRenderSnapshot.cs:105-113` — are already live in mainline.)*

---

## 1. Priority 1 - Wire Into `MainWorld.cs` / `WorldRenderSnapshot.cs` (High-Value Gameplay)

| Priority | System / File(s) | What It Already Does in Core | Missing Game Hook |
|---|---|---|---|
| **BM-1** | `src/Chimera.Core/Macro/Architecture/BlueprintConstructionSite.cs`, `BlueprintCatalog.cs`, `HolographicBlueprintProjector.cs`, `ArchitectMenu.cs` | Blueprint layout, placement check, bottom-up construction site, `ColonyConstructionLedger` | **DONE 2026-12-10 (PR `feat/building-mode-1`):** wired in `MainWorld.BuildingMode.cs`; Architect dock `[Blueprints]`, hologram, `/blueprint`, proof capture. |
| **BM-2** | `src/Chimera.Core/Micro/AI/BlueprintBuilderCrew.cs`, `src/Chimera.Core/Macro/Architecture/ConstructionMaterialStockpile.cs` | 7 builders claim steps, load block units, walk, and place voxels in the lowest incomplete layer | **DONE 2026-12-10 (PR `feat/building-mode-2`):** wired in `MainWorld.BuildingMode.cs` + `BuilderCrewPresenter.cs`; `/stockpile`; proof capture. |
| **BM-3** | `PawnJobDriver3D` (`HarvestCrop`, `HaulToStockpile` have no goal action and never complete; `ConstructStructure` places with no material), `ColonistLogisticsEngine` (stepped on the main thread, projected on the worker) | Colonist jobs and the abstract 256-agent logistics crowd | Give the stockpile a real supply loop (mine/haul jobs deposit block units), add scaffolds for high layers, and fix the two job kinds that never complete. |
| **ELF-1** | `src/Chimera.Core/Macro/Settlements/ElvenSettlementEngine.cs`, `ElvenCanopySettlement.cs`, `GiantRedwoodLocator.cs`, `src/Chimera.Core/Micro/Races/Elven*.cs` | Elves that live in the giant redwood canopy: traits from sliders 600-625, song-shaped talans, dwellings and bridges as real voxels, tree health, grief | **DONE 2026-12-10 (PR `feat/elven-canopy`):** wired in `MainWorld.Elves.cs` + `ElvenCanopyPresenter.cs` (`/elves`, `/elves go`, `/elves set`, HUD line, beacon, friction on tree harm). |
| **ELF-2** | `ElvenSettlementEngine` | No births or deaths, no path from the ground to the talans, no speech, no trade caravan from the grove | Add a rope ladder or stair job, link the grove to `DfTradeAndDiplomacyEngine` caravans, give the elves speech lines |
| **COMBAT-1** | `src/Chimera.Core/Macro/Anatomy/DfAnatomicalDamageEvaluator.cs`, `DfBodyPartAnatomy.cs` | Tissue layer wounds, severed limbs | **DONE 2026-12-10 (PR `feat/hardening-step7`):** `AnatomicalCombatResolver.cs` + `MainWorld.Combat.cs`; Forgotten Beast contact attacks strike one Hero body part; severed limbs leave the Hero rig; wounds bleed over time and clot; `/beast strike [count] [seed]`. |
| **COMBAT-2** | `AnatomicalCombatResolver`, `HumanoidCombatAnatomy` | All body parts use the limb tissue thickness: a bone-deep cut destroys a trunk part, so a Forgotten Beast kills in 1 to 4 strikes (tune with sliders 640-641); only the Hero is a victim; thralls and the social brawl still use fixed damage; a dead Hero has no game state | Give each body part its own tissue thickness, send thrall and brawl strikes through the resolver, emit `SeveredLimbRenderEvent` for colonists, add a death and respawn state |
| **P1-A** | `Macro/Beasts/DfBeastGenerator.cs` | Procedural Forgotten Beasts & Titans with anatomical/syndrome tensors | Spawn & render generated beasts in deep caverns via `MainWorld.cs` |
| **P1-B** | `Macro/Brewing/DfBrewingEngine.cs` & `Macro/Crafting/DfArtifactWorkshopEngine.cs` | Dwarven brewing vats & Strange Mood artifact crafting | Wire in-world workshop stations + HUD/hotbar outputs |
| **P1-C** | `Macro/Engineering/DfBridgeEngine.cs` & `Macro/Siege/DfSiegeBallisticsEngine.cs` | Raising/retracting drawbridges, atom-smashers, siege ballistics | Wire voxel bridge actuation & siege projectile entities |
| **P1-D** | `Macro/Diplomacy/DfTradeAndDiplomacyEngine.cs` & `Macro/Syndromes/DfSyndromeEngine.cs` | Caravan trade/diplomacy & toxin/venom syndrome progression | Wire caravan arrivals & combat syndrome inoculation |
| **P1-E** | `Macro/History/DfNecromancerGrimoireEngine.cs` | Necromancer grimoires & reanimation lore (both Core and Staging copies are currently unwired) | Wire grimoire artifacts & necromancy triggers into `MainWorld.cs` |
| **P1-F** | `Ecology/Appearance/VoxelChromaticCamouflageEngine.cs` & `Ecology/Kinematics/CyanLizardJetImpulseEngine.cs` | White Lizard camouflage & Cyan Lizard jet-leap impulses | Wire into `CreatureRenderProjector` & lizard AI loop |
| **P1-G** | `Micro/Psychology/TraumaAndCatharsisSystem.cs`, `SocialInteractionSimulator.cs`, `StorytellerTensionEngine.cs` | Trauma/catharsis, social affinity web, storyteller incident pacing | Wire into `PawnNeedTracker` / `DirectorOrchestrator` |
| **P1-H** | `Micro/AI/EvolutionaryLevelTesterEngine.cs` | Evolutionary level-tester engine (currently Core-Orphaned with 0 `tools/` or Godot callers) | Wire into `tools/Chimera.SimRunner/` or `MainWorld.cs` if still needed |
| **P1-I** | `docs/SKILL_UP_VISUAL_PARITY_DIRECTIVE.md` + `docs/references/alpine_lake_steppe_target.jpg` | Alpine lake & steppe visual parity target. **Pass 1 DONE 2026-12-10 (PR `feat/visual-parity-p1i`):** `AlpineSurfaceClimate.cs` snow line, steppe grass, cloud shadows, blue haze, lake colours, proof `TESTS/proofs/46_visual_parity_p1i/`. **Pass 2 open:** rock crags, foreground grass detail, cloud quality, water reflection, streaming gap after teleport. | Run `/gap-analysis` in `MainWorld.cs` / `voxel_terrain.gdshader` / `volumetric_clouds.gdshader` inside TEST SEED `3249654f4f44954` |
| **P1-J** | `src/Chimera.Tests/ChimeraCartographerTests.cs:66` | `Cartographer_MultithreadedScanning_Scans32x32Region_Under500ms` (passes `9/9` isolated, hit `549.82 ms` under 35-project parallel load) | **DONE 2026-12-10:** all `Chimera.Tests` timing classes run in the serial `Perf` xUnit collection (`PerfTestCollection.cs`); Staging timing tests retry with a wait. Budgets unchanged. |

---

## 2. Priority 2 - Superseded / Duplicate Engines (Audit for Removal or Consolidation)

| File(s) | Live Counterpart Already in Game | Recommended Action |
|---|---|---|
| `WorldGen/LandmarkDeClusteringEngine.cs` | `VoxelChunkStreamer.ResolveBlueNoiseDeClusteredCandidates` (`MainWorld.cs:722`) | Archive/delete standalone engine if superseded by `VoxelChunkStreamer` **Audit 2026-12-10: keep.** Not a duplicate: it relaxes pinned anchors by pairwise repulsion; the streamer rejects candidates by blue noise. Users: its own tests only. Wire it or archive it by decision of the owner. |
| `Ecology/FoodWeb/AutonomousOffscreenEcosystem.cs`, `FoodWebEcosystem.cs`, `EcosystemSimulation.cs` | `EcologyRealizer.cs` + `SimdEcosystemKernels.cs` | Confirm if any unique formulas remain, then archive/delete **Audit 2026-12-10: Staging copy removed** (`src/Staging/RainWorldEcology/FoodWeb/AutonomousOffscreenEcosystem.cs` was the same as the Core file, zero users). Core files stay: `RainWorldStagingTests` and other tests use them. |
| `Ecology/Hazards/DiluvianRainHazardEngine.cs` | `EnvironmentalHazardCycle.cs` (`MainWorld.cs`) | Confirm tremor audio / flood hooks, then retire duplicate **Audit 2026-12-10: keep.** `DynamicCreatureStateMachine.cs` (Core and Staging) uses it. The Staging copy is the same as the Core file; remove it when the Staging state machine uses the Core type. |
| `Physics/Hydrology/DfPressurizedHydrologyEngine.cs`, `ContinuousHydrologyEngine.cs`, `FluvialHydrologyEngine.cs`, `Macro/Hydrology/DfFluvialBasinEngine.cs` | `DfSubterraneanHydrologyEngine.cs` + `SubterraneanHydrologyCoupler.cs` + `VoxelWorld.EvaluateHydrostaticBreach` + `FluidSlurryErosionEngine` (`MainWorld.cs`) | Merge any missing U-tube/fluvial math or archive superseded prototypes **Audit 2026-12-10: keep.** `DfPressurizedHydrologyEngine` and `DfFluvialBasinEngine` each have a Staging copy that is the same as the Core file; Staging tests use the copies. Change those tests to the Core types, then remove the copies. |
| `Staging/DwarfFortress/Necromancy/DfNecromancyEngine.cs` | Unwired (`Core/Macro/History/DfNecromancerGrimoireEngine.cs` is also Core-Orphaned) | Consolidate into one Core necromancy module or archive **Audit 2026-12-10: keep.** Staging tests use it; no Core copy. |
| `Staging/RimWorldPsychology/Fantasy/AlchemicalPharmacokineticsEngine.cs` | `src/Chimera.Core/Micro/Fantasy/FantasyAlchemicalRegistry.cs` | Remove staging copy if Core registry supersedes it **Audit 2026-12-10: keep.** `StagingSteadyStateAllocationBenchmarkTests` and Staging tests use it. |
| `Staging/DwarfFortress/Thermal/GeothermalThermodynamicsEngine.cs` | Linked in `Chimera.Presentation.Godot.csproj` with 0 callers | Either wire into `MainWorld.cs` cavern vents or unlink from `.csproj` **Audit 2026-12-10: unlinked** from `Chimera.Presentation.Godot.csproj` (zero callers in the game). The Staging test project still builds and tests it. |

---

## 3. Priority 3 - Tooling / Runner-Only (Keep As-Is, Matches `UNFINISHED_WORK_TRACKER.md` Section 3)
- `src/Chimera.Core/Simulation/ChimeraObservatoryEngine.cs` (used by `tools/Chimera.Observatory/`)
- `src/Chimera.Core/Simulation/LatentBotHarness.cs` (used by `tools/Chimera.SimRunner/Program.cs:37,43`)
