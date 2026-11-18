# 1 - COMMANDER (Mainline & Gameplay) - Handoff
Owns: src/Chimera.Core/, src/Chimera.Presentation.Godot/ (incl. MainWorld.cs), src/Chimera.Tests/, docs/MASTER_PLAN_SYNC.json. Also acts as the former "Hub": priorities, arbitration, spawning sprints.
Boot: AGENTS.md (read fully, sections 0, 18, 19, 20), HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, wiki/README.md, docs/CHAT_ROSTER.md, this file, then the "Stream 1" block of HANDOFF_STATE.md for history.

## Status (as of 2026-11-19, verified by dotnet test and godot --headless)
- Tests: 955/955 PASSING (100% green across all 27 projects in Chimera.sln, including Chimera.Tests [644 tests], DwarfFortress.Tests [72], VoxelTexturing [45], AssetStudio [23], VoxelFracture [21], RimWorldPsychology [18], ContinuousVoxelSliders [18], UnifiedPhysics [17], RainWorldEcology [14], MacroGeometry [11], GranularMechanics [10], CavernFlora [9], ProceduralInteriors [8], FluvialHydrology [8], ThermalThermodynamics [8], MicroSeismicAcoustics [8], MinecartRail [6], SubterraneanFauna [5], FogOfWar [5], DualContouring [5], GeothermalGeyser [3]).
- Non-incremental build: 0 Errors across all 27 projects.
- Godot Headless Engine: `World.tscn` boots, generates terrain (69,746 greedy quads, 69 mountain impostors), persists player session, and exits cleanly (Code 0).
- Rules Diet Compliance: `AGENTS.md` is 20,197 bytes (limit 20,480 bytes) and 117 lines (limit 120 lines).

## Completed This Shift
- **[Completed] Colony Designation Lifecycle & Harvest Jobs in MainWorld:**
  - Integrated `ColonyDesignationRegistry.RemoveDesignation(...)` upon order completion in `MainWorld.cs` (eliminating nonexistent `CompleteOrder`).
  - Added full bulk volume enqueue support with `AddDesignation` and wired `HarvestCrop` colony job kind into worker task dispatch.
- **[Completed] Godot World.tscn Script Instantiation & Clean Engine Boot:**
  - Validated headless Godot Mono 4.7.2 boot of `res://Scenes/World.tscn`, generating 69,746 greedy quads, 139,492 triangles, 464 landmark formations, and Far-LOD mountain silhouettes.
- **[Completed] Repository Integrity & Rules Diet Budget Enforcement:**
  - Tightened `AGENTS.md` text to 20,197 bytes (< 20,480 bytes budget) while retaining all 12 Unbreakable Laws, anti-redstone, and pre-suggestion deduplication mandates.
- **[Completed] Staged Micro Systems & Adventure Social Integration:**
  - Integrated `TraumaAndCatharsisSystem.cs`, `AdventureSocialDialogueEngine.cs`, `SocialBrawlCombatResolver.cs`, and `GranularMeshBridge.cs`.
  - Added and passed `AdventureSocialDialogueTests.cs` (bringing `Chimera.Tests` to 644 passing tests).
- **[Completed] Full-Stack Creature Micro-Voxel Taxonomy & Presentation Integration (Law IV & Law X Primacy):**
  - Created `src/Chimera.Core/Ecology/CreatureSpeciesCatalog.cs` with authoritative `CreatureSpeciesId` enum (10 biological phenotypes: Dwarf, HighElf, Human, Goblin, SubterraneanTroglodyte, CavernQuadruped, GreenLizard, PinkLizard, RedLizardApex, Batfly) and unmanaged 32-byte `CreatureSpeciesRecord` struct.
  - Updated `PawnRenderState` in `src/Chimera.Core/Presentation/WorldRenderSnapshot.cs` with `byte SpeciesId`.
  - Expanded `CreatureMicroVoxelSculptor.cs` in `Chimera.Staging.AssetStudio` with authentic 3:1 hue-shifted micro-voxel sculptors: `BuildCavernLizard` (armored spatulate head shield, dorsal spine crest, sprawled clawed legs, whip-tail), `BuildBatfly` (bioluminescent abdomen, compound eyes, dual translucent wings, 3 pairs of hanging cling claws, forward antennae), and articulated rig generators.
  - Eliminated primitive `BoxMesh` and `CapsuleMesh` mockups in `src/Chimera.Presentation.Godot/Scripts/Scenes/HypergraphGeneticsVisualizer.cs` and `src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelWorldPresentation.cs`, wiring both to cached `VoxelToolMeshBuilder.BuildMesh(...)` micro-voxel meshes.
  - Added comprehensive regression tests in `src/Staging/AssetStudio/SplattingAvatarTests.cs` validating all 10 species models and exporting valid Blockbench `.bbmodel` JSON files into `docs/dashboard/design_lab/assets/creatures/`.
  - Verified 100% green across all 26 projects in `Chimera.sln` (637 `Chimera.Tests` + 23 `AssetStudio.Tests` + all staging suites, 0 failures).
- **[Completed] Locomotion Friction & Mud Drag:** Connected `Voxel.Sliders.MoistureSlider` and `Voxel.Sliders.MudSiltLevel` to velocity drag in `UnifiedHumanoidLocomotionEngine.cs` and step cost in `VoxelPathfinder.cs` (Commit `58ac5e6`).
- **[Completed] Unmanaged DwarfAssociativeMemory:** 64-byte blittable perceptron struct with 7 associative categories and gradient descent updates, dynamically weighting pathfinding step costs (Commit `99a7de8`).
- **[Completed] Discrete-to-Continuous Slider Refactors:** Converted rigid timers to continuous fatigue, chamber pressure, and circadian ODE melatonin decay across RainWorld & RimWorld engines (Commit `ce17c5d`).
- **[Completed] Unmanaged DwarfGenome with Pleiotropic Manifold & Epigenetics:** 52-byte struct (`Pack = 4`) with SplitMix PRNG, pleiotropic trade-offs, thrifty phenotype, Trivers-Willard sex skewing, and evolvable `PleiotropicCouplingRigidity` (Commit `648923c`, `59f0099`).
- **[Completed] Multi-Species Hypergraph Genetics & Proving Ground:** 64-byte `MultiSpeciesGenome` and `PleiotropicCouplingTensor` with discrete Hox phase transitions and Scenario 21 proving ground (Commit `861376a`).
- **[Completed] Elder Dwarf Teaching Fatigue & Joy:** 32-byte `ElderTeachingState` tracking teaching stamina, joy accumulation, and habitual mentorship (Commit `a2abd48`).
- **[Completed] Automated Hardcoding & Randomness Auditor:** Created `scripts/audit_hardcoding_and_randomness.ps1` and active `.git/hooks/post-commit` running after every git commit.
- **[Completed] Cumulative Plant Pharmacokinetics & Toxicokinetics:** 32-byte unmanaged `PawnToxicoKineticProfile` tracking caffeine clearance, adrenal burnout, acute withdrawal lethargy, and teratogenic mutagen transmission to offspring (Commit `07b2251`).
- **[Completed] Atavistic "Junk DNA" Throwback Engine:** 32-byte `AtavisticGenomeState` storing latent non-coding ancestral loci un-silenced by chronic water submersion (gills), deep darkness (tapetum lucidum/echolocation), or cave spore mutagens (Commit `07b2251`).
- **[Completed] Triadic Inner Senate & Hangry Decision Skew:** 32-byte `TriadicInnerSenateState` and 12-byte `SenateDeliberationResult` evaluating high-stakes dilemmas across Pioneer, Guardian, and Arbiter voices, amplifying risk-aversion and social friction when $H_{\text{metabolic}} < 0.35$ (Commit `48961bb`).
- **[Completed] Active Inference Curiosity Engine:** 32-byte `ActiveInferenceCuriosityEngine` modeling Karl Friston's Free Energy Principle and Surprise Minimization, driving organic level exploration towards high-entropy unmapped voxels without artificial waypoints (Commit `48961bb`).
- **[Completed] Ingested Scenario 22 Synoptic Histomap:** Swept and verified `HistomapProvingGround.cs`, `SynopticStreamgraphSampler.cs`, protocol routing, and testing dossier into mainline (Commit `48961bb`).

## Prioritized Backlog
- **[S = 4.40] Priority A — Tactile Block Selection Highlight, Progressive Crack Stages & Hero First-Person Arm in MainWorld.cs:** Wire `MiningOverlayNode3D`, `HeroFirstPersonArmNode3D`, and `voxel_damage_crack.gdshader` into `MainWorld.cs` for kinetic impact audio, sub-voxel chipping particles, and cracking overlay.
- **[S = 4.25] Priority B — Automated Local Vision Critic (moondream:latest) + 4-Waypoint Camera Patrol on MainWorld:** Step camera across Surface, Soil Cut, Cavern, and Z-Slice, capturing GPU frames and passing to local Ollama `moondream:latest`.
- **[S = 4.15] Priority C — Subterranean Troglodyte Wildlife Spawning in MainWorld.cs:** Populate Cavern 1 Spore Forest with autonomous Rain World-style climbing/swimming troglodytes (`TroglodyteKinematics`, `TroglodyteState`).
- **[S = 4.05] Priority D — Autonomous Cartographic 2D Minimap & Colony Exploration Bitmask:** Implement top-down HUD minimap displaying discovered terrain columns, unit vision circles, and static fog (Incident #037 Mandate).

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
