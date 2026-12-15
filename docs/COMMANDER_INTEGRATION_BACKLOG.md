# Project Chimera - Prioritized Commander Integration & Cleanup Backlog

> **Generated:** 2026-12-14 | **Source:** `docs/UNFINISHED_WORK_TRACKER.md` (`scripts/audit_unfinished_work.ps1`)
> **Owner:** `1 - COMMANDER (Mainline & Gameplay)` (Watchdog cannot edit `src/` per Law I / §1 Lane Guard)

This document triages the **63 Core-Orphaned**, **2 Tool-Only**, **52 Staging-Linked-Uncalled**, and **18 Staging-Only** files in `docs/UNFINISHED_WORK_TRACKER.md` into an actionable backlog so nothing built by past chats stays forgotten.
*(Note: Wave 2 Recipes 7 & 8 — `VoxelChunkStreamer.TryRegisterDeClusteredLandmark` and `ColonistRenderState` — are already live in mainline; `MainWorld.cs` was split into 62 partial files mapped in `docs/MAINWORLD_FILE_MAP.md`.)*

---

## 1. Priority 1 - Wire Into `MainWorld.cs` / `WorldRenderSnapshot.cs` (High-Value Gameplay)

| Priority | System / File(s) | What It Already Does in Core | Missing Game Hook |
|---|---|---|---|
| **BM-1** | `src/Chimera.Core/Macro/Architecture/BlueprintConstructionSite.cs`, `BlueprintCatalog.cs`, `HolographicBlueprintProjector.cs`, `ArchitectMenu.cs` | Blueprint layout, placement check, bottom-up construction site, `ColonyConstructionLedger` | **DONE 2026-12-10 (PR `feat/building-mode-1`):** wired in `MainWorld.BuildingMode.cs`; Architect dock `[Blueprints]`, hologram, `/blueprint`, proof capture. |
| **BM-2** | `src/Chimera.Core/Micro/AI/BlueprintBuilderCrew.cs`, `src/Chimera.Core/Macro/Architecture/ConstructionMaterialStockpile.cs` | 7 builders claim steps, load block units, walk, and place voxels in the lowest incomplete layer | **DONE 2026-12-10 (PR `feat/building-mode-2`):** wired in `MainWorld.BuildingMode.cs` + `BuilderCrewPresenter.cs`; `/stockpile`; proof capture. |
| **BM-3** | `PawnJobDriver3D`, `BlueprintBuilderCrew.Supply.cs` | Colonist jobs (`HarvestCrop`, `HaulToStockpile`), quarry supply loop, wood scaffolds, horizontal reach limit | **DONE:** quarry supply via `MineVoxelWithStriker`, wood scaffolds, `HarvestCrop`/`HaulToStockpile` completion, and horizontal reach limit live & tested. |
| **ELF-1** | `src/Chimera.Core/Macro/Settlements/ElvenSettlementEngine.cs`, `ElvenCanopySettlement.cs`, `GiantRedwoodLocator.cs`, `src/Chimera.Core/Micro/Races/Elven*.cs` | Elves that live in the giant redwood canopy: traits from sliders 600-625, song-shaped talans, dwellings and bridges as real voxels, tree health, grief | **DONE 2026-12-10 (PR `feat/elven-canopy`):** wired in `MainWorld.Elves.cs` + `ElvenCanopyPresenter.cs` (`/elves`, `/elves go`, `/elves set`, HUD line, beacon, friction on tree harm). |
| **ELF-2** | `ElvenSettlementEngine` | Spiral stair from ground to heart talan, births/deaths, children, speech bubbles, stable elf IDs, grove trade caravans, 3h night need floor | **DONE:** spiral stair, births/deaths, speech bubbles, `DfTradeAndDiplomacyEngine` grove caravan link, and 3h night need floor (`300s` + `0` neglect deaths at `60s`) live & tested. |
| **COMBAT-1** | `src/Chimera.Core/Macro/Anatomy/DfAnatomicalDamageEvaluator.cs`, `DfBodyPartAnatomy.cs` | Tissue layer wounds, severed limbs | **DONE 2026-12-10 (PR `feat/hardening-step7`):** `AnatomicalCombatResolver.cs` + `MainWorld.Combat.cs`; Forgotten Beast contact attacks strike one Hero body part; severed limbs leave the Hero rig; wounds bleed over time and clot; `/beast strike [count] [seed]`. |
| **COMBAT-2** | `AnatomicalCombatResolver`, `HumanoidCombatAnatomy` | Segment-based tissue wall, reduced-mass strike energy, heart-flow bleed cap, thrall strikes, `/bandage`, `/heal`, death pose, colonist brawl & severed limbs | **DONE:** wired in `MainWorld.Combat.cs`, social brawl routed through `AnatomicalCombatResolver`, and colonist `SeveredLimbRenderEvent` applied to `HumanoidVoxelRigNode`s. |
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

## 1B. Post-PR#32 Tribunal VETO Remediation Queue (Immediate Commander Priority)

Open Tribunal VETO items from Commander's PR #32 audit requiring real Core/Godot closure (no proxies):

1. **Castle Worker Rendering (`MainWorld.Castle.cs`):** `HumanCastleSettlementEngine` simulates human castle workers, but the people are not drawn in Godot. Wire a real humanoid presenter with reach checks and proof capture.
2. **Grapple 3D Rope + Mouse/Key Input + Backward-Climb Fix (`MainWorld.Grapple.cs`):** `CD-1` is currently Chat-only (`/grapple`, `/climb`); wire 3D rope geometry, mouse/key bindings, and fix backward-climb behavior.
3. **`PlaceSkyIslandBlock` Real Material/Inventory Consumption (`MainWorld.SkyIsland.cs`):** Replace free block placement with real Hero backpack/inventory material consumption and Law X mass updates.
4. **Afterlife Amulet Walking & `AmuletHolder.Person` Rendering (`MainWorld.Afterlife.cs`):** Render the amulet when held by a companion/person (`AmuletHolder.Person`) and wire walking/pickup parity.
5. **`_orographicWeatherEngine` Thread Sync:** Move/synchronize `_orographicWeatherEngine` access strictly onto the simulation worker + snapshot boundary (zero cross-thread mutation).
6. **`StoreMaterials` Local Geology (`MerchantStorePlan` / `MainWorld.MerchantStores.cs`):** Derive merchant store masonry/timber materials from local seed geology rather than fixed defaults.
7. **Physical `/enchant` Station (`MainWorld.MageMerchant.cs`):** Replace chat-only `/enchant` with an in-world physical runic enchanting station / mage interaction.
8. **Mac-Native `audit_hardcoding_and_randomness.ps1` Parity (`ContractsAndArchitectureTests.cs`):** Port the 5 checks from `scripts/audit_hardcoding_and_randomness.ps1` (non-deterministic RNGs, rigid timers, primitive mesh mockups, hardcoded air-pocket boxes, Law VIII debug hotkeys with state-gated Afterlife `[H]`/`[G]` carve-out, Anti-Redstone) into `ContractsAndArchitectureTests.cs` so macOS runs enforce them natively without PowerShell.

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
