# Project Chimera — Authoritative Goals, Direction & Gap-Analysis To-Do

> **Purpose:** This document is the permanent North Star for Project Chimera when autonomous chats or collaborators work without the owner present. Every item below is ordered by **prerequisite dependency** (what must be built *first* so nothing is faked or skipped).
> **Commander Single-Task Rule:** `1 - COMMANDER` does **not** need to read this entire file. Read **only the first unblocked item** in Section 0 (or the next unblocked task after completing it), execute it end-to-end, and advance one by one. Back-queue items (Pillar 7+) are **dependency-locked** until every listed prerequisite (`P0 -> P1 -> P2...`) is verified complete.

---

## 0. Immediate Short-Term Goals (Active Sprint Targets for Autonomous Chats)

When automating (`/do-all`, `/goal`, or autonomous sprints) without the owner present, prioritize these **immediate short-term goals** in order:

1. **Honest Telemetry & Behavioral Test Hardening:** Make `FEATURE_GAP_MANIFEST.json` require real `Chimera.Presentation.Godot` wiring + runtime tests for `LIVE` status; convert the 44 static source-scan tests in `Chimera.Tests` into runtime behavioral tests. **DONE 2026-12-10:** `FeatureGapHonestAudit` + `TenThousandTickChaosFuzzTests`.
2. **Commander Building Mode (`[V]` Key) Vertical Slice:** **DONE 2026-12-11 (`feat/building-mode-1`, `feat/building-mode-2`, `feat/scaffold`, `feat/companions`):** blueprint placement, 7-builder crew, quarry/scaffold supply, and 7 pledged companions live in `TEST SEED 3249654f4f44954`.
3. **Voice-to-Sim Foundation (DF Synonym Resolver + LLM NPC Humanizer):** **DONE 2026-12-10 (`feat/voice`):** `VoiceEntityIndex` + `VoiceIntentParser` + `ColonistAnswerComposer` + async Ollama `ColonistDialogueHumanizer` live in `MainWorld.Voice.cs`.
4. **Wire Already-Built Core Modules into Gameplay:** **DONE 2026-12-10 (`feat/hardening-step7`, `feat/combat2`, `feat/ecology`):** `AnatomicalCombatResolver` + `VoxelChromaticCamouflageEngine` + `AntiDenDisasterBehavior` + `CavernFlora` harvest loops live.
5. **Pre-Play History & Faith Power Foundations:** **DONE 2026-12-10 (`feat/history`, `feat/faith`):** 2,000+ year `ProceduralHistoricalChronicleGenerator` and continuous `FaithPowerReservoir` live.
6. **Post-PR#32 Tribunal VETO Remediation:** **DONE 2026-12-15 (`fea7612`):** closed §1B-1..1B-8 in `docs/COMMANDER_INTEGRATION_BACKLOG.md` (Castle worker rendering, Grapple 3D rope + input + backward-climb fix, `PlaceSkyIslandBlock` inventory consumption, Afterlife amulet `Person` rendering, `_orographicWeatherEngine` thread sync, `StoreMaterials` local geology, physical `/enchant` station, and Mac-native `ContractsAndArchitectureTests.cs` hardcoding parity).
7. **Next Unblocked Target (`P1-I` Visual Pass 2 / Pillar 7):** Close remaining `P1-I` visual parity items (rock crags, foreground grass detail, cloud quality, water reflection, streaming gap after teleport) or begin Pillar 7 (`CD-1`–`CD-4`) per `docs/STUDIO_RADAR.json`.
8. **Water Sprint (Hydrology Flow, Capillary Puddles & Smooth Meniscus Meshing — near `P1-I` / Pillar 7):** **DONE 2026-12-28:**
   - Fixed stagnant/stuck water blocks via steepest-gradient flow in `DfPressurizedHydrologyEngine`, replaced drained surface blocks with capillary puddle/wet-soil states, and upgraded `GreedyVoxelMesher` / `DualContourMesher` / `voxel_fluid.gdshader` to smooth AAA meniscus & caustics water surface meshing (`GreedyVoxelMesherFluidTests`).
   - Fixed Water Shoreline Contouring (`GreedyVoxelMesher.TryComputeBaseFluidCornerElevation`) and Static Water Cliff Cascade (`RadialFluidSimulator` priority waking) (`WaterShorelineAndCliffCascadeTests`).
9. **Physical Collision Backlog (Law III / Law IX — `scripts/audit_physical_collisions.ps1`):** **DONE 2026-12-28:**
   - Wired remaining uncollided dioramas/arenas into real `VoxelWorld` + Hero physical collision (`MainWorld.HeroPhysics.cs` / `AabbVoxelCollider`): `HollowEarthDimension` (`MainWorld.HollowEarthDimension.cs`), `ProvingGroundsGraduated` (`MainWorld.ProvingGroundsGraduated.cs`), `ManaBossArena` (`MainWorld.ManaBossArena.cs`), and `BestiarySite` (`TestSeedCreatureBestiarySite.cs` + `TestSeedBotNeuroArenaSite.cs`).
   - Cleared remaining `Scripts/` scanner findings (`MobileVoxelPlatformPresenter.cs`, `MainWorld.MobileMounts.cs`, `ApexCavernEcologyPresenter.cs`, `SkyCreaturePresenter.cs`, `MainWorld.Input.Interactions.cs`).
10. **Ecological, Genetic, Day/Night & Food-Web Completeness (Whole-System Parity):** **DONE 2026-12-28:**
    - Wired live world **Day/Night Cycle** (`_sunLight` + `Daylight01` in `MainWorld.Process.Atmosphere.cs` / `MainWorld.Elves.cs`) driving circadian rest, foraging, and nocturnal predator activity.
    - Connected `FoodWebEcosystem`, `CavernFloraSimEngine`, genetics (`MultiSpeciesGenome` / `DwarfGenome`), and real somatic needs (hunger burn, eating/prey consumption, sleep, fear, stamina) across 3D creature presenters (`DayNightAndCreatureSomaticLoopTests`).
    - Replaced fake float-only / infinite-stockpile eating & sleeping in `ColonistLogisticsEngine`, `HumanCastleSettlementEngine`, and `PawnJobDriver3D` with real inventory & bed consumption (`ColonistEatsHarvestTests`).
11. **Remaining `PROJECT GOD` Handoff Integration (`PROJECT GOD/docs/HANDOFF_TO_COMMANDER.md`):** **DONE 2026-12-27:**
    - Verified all 13 baked `.glb` creature rigs (`elf`, `uruk`, `snaga`, `giant`, `hilltroll`, `cavetroll`, `cavelizard`, `greatdragon`, plus 5 existing) in `src/Chimera.Presentation.Godot/assets/forge/creatures/`.
    - Integrated & unified `VoxelShipHullEngine`, `ocean_waves.gdshader`, `TestSeedOceanWavesSite.cs`, `VoiceCommandSanitizer`, `DiegeticChronicleLedger`, `CommanderChoreBarnEngine` (`_choreBarnEngine` unified), and `ActiveRagdollLimbEngine` parry/finisher methods (`BeginParryGuard`, `EvaluateIncomingStrikeParry`, `TriggerFinisherStrike`).
12. **Remaining Static Diorama Collisions & `BoxMesh` Remediation:** **DONE 2026-12-27:**
    - Wired Hero + `VoxelWorld` / `AabbVoxelCollider` physical collision for `ProvingGroundsGraduated`, `UnifiedPhysicsGraduated`, `ThermalNecroGraduated`, `AssetStudioGraduated`, `CampfireAndAbyss`, `PortalsAndGuild`, `TestSeedSnowTestSite`, `Cd5To10AndOcean` (`JailCell`/`Wyvern`/`Submarine`/`Airship`), and `PhaseEHeroTraversalCombat` overlay targets; replaced `ApexCavernEcologyPresenter` `AddBox`/`BuildCwBoxArrayMesh` rigs with `ToolMicroVoxel` + `VoxelToolMeshBuilder` micro-voxel rigs.
13. **Giant/Alien Chlorophyll & SpeedTree Forest Overhaul + Branch Integrations:** **DONE 2026-12-28:**
    - Upgraded `ProceduralTreeGenomeEngine` (14 giant/alien chlorophyll & SpeedTree-grade species), `NaturalForestPlacementEngine`, `MicroVoxelForestPresenter`, and `nature_microvoxel_tree.gdshader` for organic multi-tier foliage crowns and micro-voxel canopy lighting (`MainWorld.TreeLeavesProof.cs`).
    - Integrated `branch_shaun_soot_ward_runes` (`SootWardRuneEngine`, `MainWorld.SootWardRunes.cs`) and `branch_shaun_stone_echo_horns` (`StoneEchoHornEngine`, `MainWorld.StoneEchoHorn.cs`).
14. **Floating Planetoid #2 Teleport Freeze Remediation (Hollow Earth):** **DONE 2027-01-03 (`c8d3006`):**
    - Replaced synchronous `CarvePlanetoidChunks` and `maxCarves: int.MaxValue` in `MainWorld.Commands.Teleport.cs` (`TeleportRadialHollowEarthToPlanetoid` / `FinalizeRadialTeleportUnsafe`) with non-blocking 24-chunk immediate footing bubble + asynchronous streaming, budgeted tree cluster uploads (`MainWorld.RadialHollowEarth.Trees.cs`), and main/render-thread-safe `FreeRid` guards (`VoxelChunkNode.cs`, `MainWorld.RadialHollowEarth.ChunkPool.cs`, `MainWorld.RadialHollowEarth.ComputeHiZ.cs`).
15. **Light-Glyph & Wave Rendering Backlog (`LG-01`–`LG-06`, from `Wave Compute R&D Chat`, prototype in `scratch/wave-compute/web/` Tab 5):**
    - **LG-01 — Multi-State Dwarven Rune & Lore Glyphs (`REQ-PRES-07`):** Pack Dormant, Mana-Active, and Corrupted states into orthogonal channels/harmonics of a single glyph texture; blend smoothly via shader uniforms without extra texture swaps or geometry.
    - **LG-02 — Ground-Projected Parallax/Shell Grass & Moss Glyphs (`REQ-PRES-07`):** Project 3D grass blades, crystal shoots, and moss upward from flat `VoxelWorld` top faces via raymarched parallax/shell slicing in `.gdshader`.
    - **LG-03 — Distant Tree & Bush Foliage Octahedral Impostors (`REQ-ECO-06`):** Upgrade distant turning billboards (`>64–128 m`) to multi-angle Light-Glyph impostors encoding view-dependent normal/depth + wind + pulsing sun/mushroom lighting channel in 1 quad.
    - **LG-04 — Procedural Unique Item "Light-Glyph" Auras (`REQ-PRES-11`):** Keep physical items as exact `MicroVoxelItemCatalog` voxels (collision, mass, sharpening wear) and project unique procedural/LLM-seeded 3D holographic runes outward from a bounding shell.
    - **LG-05 — Predictive Sun & Stationary Light Splat Lattice (`REQ-PRES-10`):** Cache deterministic sun + stationary bioluminescent mushroom/pod irradiance splats; re-bake dirty local cells on voxel edits/character motion with pulse-channel IDs.
    - **LG-06 — Additional Zero-Polygon Light-Glyph Use Cases & Forward Cone Splatting (`REQ-PRES-08`, `REQ-PRES-09`, `REQ-PRES-12`, `REQ-PRES-13`, `REQ-PRES-14`):** Surface mining cracks/chisel depth, 2D FFT water caustics & ripples, volumetric spore/waterfall mist splats, footprints/scorch trails with rising 3D embers, and forward frustum-culled LOD splatting for ultra-distant Hollow-Earth vistas.

---

## 1. Long-Term Vision & Direction

1. **Pure C# Core (`Chimera.Core`) + Godot Presentation:** 60Hz/1Hz/Macro deterministic simulation, 0-byte steady-state GC allocation, zero `Godot.*` references in Core, lock-free `DoubleBufferedSnapshot<T>` presentation.
2. **Total Emergence & Connected Neural-Style Sliders:** Continuous `SliderId : ushort` weights; zero hardcoded `if/else` ladders; zero magical spawning unless cast via a real conjuring spell.
3. **2,000+ Years of Pre-Play History & Belief-Powered Religions:** Evolution, civilization rise/fall, and faiths whose real power scales with belief, prayer, commitment, and sacrifice.
4. **Voice-to-Sim, DF Synonym Translation & LLM NPC Humanization:** Speak naturally to the computer; resolve synonyms & ground items (e.g. *"hat"* → `"cap"`, *"severed ear"*) into sim directives; humanize NPC responses via local Ollama weighted by personality trait sliders.
5. **Dual-Mode Play (First-Person Hero ↔ `[V]` Commander Mode):** Gather 7 pledged companions, build settlements from blueprints with AI assistance, and play across **Dwarven Fortresses**, **Elven Giant Trees**, **Human Castles**, **Nomad Giant Roaming Crabs & Flying Mounts**, **Goblins/Giants**, and custom races.
6. **Quantum States & Predictive-Brain Rendering:** Continuous terrain percentage blends that quantize into 12.5cm micro-voxels on fracture/inspection, with foveated observer-collapse rendering.

---

## 2. Gap-Analysis Dependency-Ordered To-Do (What Must Be Built FIRST)

### Pillar 1: Honest Telemetry & Test Foundation *(Prerequisite for Everything)*
- **Current Gap:** `FEATURE_GAP_MANIFEST.json` reports `36/36 LIVE` by checking file presence only; 15 modules have unreferenced key classes in Presentation; 44 of 1,080 tests in `Chimera.Tests` are static source-scan checks.
- **Do First:**
  1. Update the gap manifest audit so `LIVE` requires a real `Chimera.Presentation.Godot` consumer + at least one runtime behavioral test.
  2. Convert the 44 static source-scan tests into real runtime behavioral tests. **DONE 2026-12-10:** the 10,000-tick multi-system chaos fuzz test (`TenThousandTickChaosFuzzTests`).

### Pillar 2: Commander Building Mode (`[V]` Key) & Settlement Loop
- **Current Gap:** `[V]` camera toggle, `BlueprintCatalog`, `AetherBlueprintProjector`, `ArchitectMenu`, and `ColonyDesignationRegistry` exist, but end-to-end blueprint placement + pledged-companion construction + room/settlement habitation is not wired.
- **Do First:**
  1. **DONE 2026-12-10 (PR `feat/building-mode-1`):** `BlueprintCatalog` placement in `[V]` Commander Mode (`MainWorld.BuildingMode.cs` + `BlueprintConstructionSite.cs`); players place multi-voxel blueprints in `TEST SEED 3249654f4f44954`.
  2. **DONE 2026-12-10 (PR `feat/building-mode-2`):** `BlueprintBuilderCrew` (7 builders) hauls matching `MaterialId` block units from `ConstructionMaterialStockpile` and constructs the blueprint voxels on `StartSimulationWorker`. Open: a mining/hauling supply loop for the stockpile and scaffolds (backlog `BM-3`).
  3. Wire the **7 pledged companions** recruitment/oath state and settlement habitation behaviors.

### Pillar 3: Voice-to-Sim, DF Semantic Synonym Engine & LLM NPC Humanizer
- **Current Gap:** `VoiceCommandParser.cs` (13 keywords) is unwired; no Whisper STT mic capture; no synonym/entity resolver; `OllamaClient` is only used by `DirectorOrchestrator`, not NPCs; `AdventureSocialDialogueEngine` uses 13 hardcoded templates.
- **Do First:**
  1. Build a pure-C# **Semantic Synonym & Entity Resolver** in `Chimera.Core` / `Chimera.Voice` indexing `SimItemArchetypeRegistry`, `MaterialRegistry`, and `DfBodyPartAnatomy` (e.g., `"hat"` → `cap`, `"severed ear"` → ground anatomical gib/item).
  2. Wire `VoiceCommandParser` + Semantic Resolver into `MainWorld.cs` (initially via text/chat + push-to-talk Whisper STT hook) so spoken intent mutates `Chimera.Core`.
  3. Build an async **Ollama NPC Dialogue Humanizer** conditioned on `TraitPsychologyProfile`, `TriadicInnerSenate`, and `ContinuousMoodModel` sliders, with deterministic fallback when Ollama is offline.

### Pillar 4: Living History (2,000+ Years), Evolution & Belief-Powered Religions
- **Current Gap:** `ProceduralHistoricalChronicleGenerator` simulates ~250 years; `IdeoligionDogmaAndRituals` has 5 faith memes and mood offsets, but no prayer/sacrifice power accumulation or miracle/blessing system.
- **Do First:**
  1. Benchmark and scale `ProceduralHistoricalChronicleGenerator` from 250 years to **2,000+ years** with zero-alloc snapshot compression.
  2. Add a continuous **Faith Power Reservoir & Miracle/Sacrifice Tensor** to `IdeoligionDogmaAndRituals` driven by `Devotion`, prayer frequency, and sacrifice events.
  3. Connect `DwarfGenome` / `AtavisticJunkDnaEngine` / `MultiSpeciesGenome` into historical worldgen & live creature spawning so traits actually evolve over centuries.

### Pillar 5: Multi-Race Societies, Giant Roaming Crabs & Ecosystem Loops
- **Current Gap:** Rain World `VoxelChromaticCamouflageEngine` / `AntiDenDisasterBehavior` are unwired; giant buildable roaming crabs, flying nomad mounts, and non-dwarf settlement architectures are not yet built.
- **Do First:**
  1. **DONE 2026-12-10:** `DfAnatomicalDamageEvaluator` is wired into live combat through `AnatomicalCombatResolver` (`MainWorld.Combat.cs`; severed limbs on the Hero rig). Open: `DfBodyPartAnatomy` and visceral intimidation (not checked).
  2. Build a **Mobile Structure / Giant Crab Platform** contract in `Chimera.Core` (an articulated creature body carrying a local `VoxelChunk` / `MicroVoxelBrick` buildable grid) + nomad/flying mount AI.
  3. Wire `VoxelChromaticCamouflageEngine` and `AntiDenDisasterBehavior` into `ApexCavernEcologyPresenter`.

### Pillar 6: Quantum Foveated Presentation
- **Current Gap:** Terrain stores `VoxelSliderVector` blends and CoW `MicroVoxelBrick8x8x8`, and `AdaptiveOctreeQefCollapser` handles Level-2 4×4×4 LOD, but gaze-cone / velocity-based foveal collapse is not implemented.
- **Do First:**
  1. Add observer gaze-cone + angular-velocity priority scoring to `VoxelWorldPresentation` / `DualContourMesher` LOD selection so peripheral chunks stay coarse while foveal chunks instantiate full QEF / micro-voxel detail.

---

### Pillar 7 (Back of Queue): Crimson Desert "Go Further" Physical Sandbox & Expansion Systems
> **Placement & Exclusion Rule:** Placed at the **very back** of the queue per owner direction (2026-12-08). **Excluded:** pet diving helmets and faction helmet disguises. Every item below passed **Recursive Prerequisite Gap-Analysis** (`R0 -> R1 -> R2...` until zero holes remain) and is **LOCKED** until all earlier prerequisites are built.

#### 7A. Hero Physical Traversal & Combat (`CD-1` to `CD-4`)
- **Locked Until Prerequisites Built (Recursive Chain):**
  - *Hole Check `R0` (Test & Telemetry Gate):* Pillar 1 (Honest `LIVE` Telemetry + Runtime Behavioral Tests) must be green so new physics aren't static-scan theater.
  - *Hole Check `R1` (Universal Grapple & Wall-Impact Contract):* Extend existing `PhysicalGrappleJoint.cs` to support **static voxel-face anchors** (with `VoxelWorld` material shear-retention check so hooks rip out of sand/ice) and **entity-to-entity throw release impulses** wired into `UniversalKineticStrikerEngine.cs`.
  - *Hole Check `R2` (Surface-Grip, Atmospheric Coupling & Sky-Stone Ore):* Expose `VoxelMaterial` surface roughness/wetness for climbing grip; expose `AtmosphericWeatherEngine.WindVelocity` + vertical thermal column queries inside `WorldRenderSnapshot.Environment` (lazy per-glider column, `<0.05ms`); register **Altitude-Locked Magnetic Sky-Stones** underground ($F_y = k_{\text{mag}}(Y_{\text{eq}} - y)$) with NPC/player subterranean discovery & reverse-engineering (since Sky Nomads guard their abundant tech).
  - *Hole Check `R3` (Lattice Elemental Injection):* Wire `BallisticElementalCoupler` so projectiles/strikes inject thermal/phase deltas into `UniversalPhysicsEngine.cs` (e.g., cryo-bolt freezing water cells into walkable ice) before stacking combinatorial `SimRuneCoreRecord` weapon cores.
- **Queued Tasks (Execute in Order Only After `R0–R3`):**
  1. **Voxel Grappling Hook & Surface-Friction Climbing (`CD-1`):** Pendulum swing, reel-in, and roughness×wetness climbing in TEST SEED `3249654f4f44954` (`/test grapple_climb`).
  2. **Thermal Gliding & Magnetic Sky-Stone Lift Harnesses (`CD-2`):** Era-appropriate wing lift/drag + lava/fire thermal updrafts + **shuttered Altitude-Locked Magnetic Sky-Stone harnesses** (zero sci-fi jetpacks; unlocked by discovering underground stones or learning Sky Nomad tech) (`/test glide_skystone`).
  3. **Combat Grapple/Throw, Momentum Parry & Boss Gauntlet (`CD-3`):** Wall-slam voxel fracture throws, mass-conserving parries, finishers, and multi-phase Arena Boss Gauntlet (`/test combat_boss`).
  4. **Elemental Ballistics & Combinatorial Rune-Cores (`CD-4`):** Wind-deflected arrows, water-freezing ice bridges, and multi-slot `SimRuneCoreRecord` ability merging (`/test elemental_runes`).

#### 7B. Living Crimes, Bounties & Allometric Wyvern/Mount Growth (`CD-5` to `CD-6`)
- **Locked Until Prerequisites Built (Recursive Chain):**
  - *Hole Check `R0` (Grapple & Habitation):* Requires `7A.R1` (`PhysicalGrappleJoint` rope constraint) + Pillar 2 (`PawnJobDriver3D` / settlement cells) + Pillar 5 (`MountSocketCoupler` / `SegmentedBodyChunk3D` rider link).
  - *Hole Check `R1` (Allometric Growth & Clockwork Automata Contract):* Add continuous `M^0.75` Kleiber growth state to `CreatureAgent` (scaling mass, wingspan, lift thrust, and saddle capacity from real consumed biomass), AND add a **Dwarven Gear-Train & Runic Soul-Stone Torque Contract** (mechanical gears + magically imbued soul/rune-stone power core — zero sci-fi mechs).
  - *Hole Check `R2` (Voxel Prison & Bounty Ledger):* Add crime/bounty state in `HistoricalEventLedger` + voxel cell enclosure validation (so prisoners can attempt real digging escapes or gangmate rescues).
- **Queued Tasks (Execute in Order Only After `R0–R2`):**
  1. **Dynamic Pickpockets, Rope Hogtying & Voxel Jails (`CD-5`):** City thieves, `PhysicalGrappleJoint` hogtying, carrying bounties to voxel jails (`/test city_bounty`).
  2. **Allometric Wyvern Raising, Combat Pets, Mounts & Dwarven Clockwork Automata (`CD-6`):** Feed hatchlings into rideable dragons, combat-assisting companions, horses, wagons, and **gear-driven Dwarven Clockwork Automata powered by Runic Soul-Stones** (zero sci-fi mechs) (`/test wyvern_automata`).

#### 7C. Destructible Voxel Vehicles: Ships, Submarines & Sky Airships (`CD-7` to `CD-9`)
- **Locked Until Prerequisites Built (Recursive Chain):**
  - *Hole Check `R0` (Isolated Local OBB Voxel Grid):* **CRITICAL ENGINE PREREQUISITE** — Implement multi-volume **Oriented Bounding Box (OBB)** local voxel grids (`Teardown` pattern) with swept collision & fixed 16–32 point buoyancy sampling (`<0.5ms`, 0B GC). Never re-voxelize vehicles into the global 1m grid!
  - *Hole Check `R1` (Deep Ocean Trenches & Spectral Swells):* Implement unified `WaterSeaLevelY`, `-150m` to `-300m` negative-Y ocean trenches, `SpectralOceanField` storm waves, and hydrostatic crush pressure ($P = P_0 + \rho g h$) before ships/submarines — plus the Water Sprint items in §0 item 8 (fix flat/diagonal local-minima stagnant water blocks, replace drained leftover blocks with capillary puddles / wet-earth soil state, and replace square-topped greedy water quads with smooth sloped/meniscus surface meshing).
  - *Hole Check `R2` (Fluid Breach, Ballast & Sky-Stone Equilibrium Coupling):* Couple OBB interior compartments to `DfPressurizedFluidCell` (waterline hull breaches flood compartments; submarine ballast tanks flood/purge to dive/surface) and couple **Altitude-Locked Magnetic Sky-Stone** clusters ($F_y = k_{\text{mag}}(Y_{\text{eq}} - y)$) + wind sails for Sky Nomad / player airships.
- **Queued Tasks (Execute in Order Only After `R0–R2`):**
  1. **Destructible Voxel Ships, Crew & Naval Combat (`CD-7`):** Build/sail voxel ships with autonomous crew, hull-breach flooding, island stronghold raids, and Ghost Ship hazard (`/test naval_ship`).
  2. **Abyssal Diving Suits, Floodable Underwater Bases & Voxel Submarines (`CD-8`):** Pressure suits, aquatic mounts, ballast-tank submarines, and siphon-air underwater bases (`/test abyss_sub`).
  3. **Player-Built Voxel Sky Airships & Nomadic Sky Merchants (`CD-9`):** Era-appropriate voxel airships buoyed by **harnessed Magnetic Sky-Stones** + wind sails (earned via underground stone research or Sky Nomad trade/theft) + dockable Sky Galleon merchant platforms (`/test sky_airship`).

#### 7D. Modular Stronghold Renovation, Colony Businesses & Social/Romance (`CD-10`)
- **Locked Until Prerequisites Built (Recursive Chain):**
  - *Hole Check `R0` (Colony Logistics, Blueprints & Dialogue):* Requires Pillar 2 (`BlueprintCatalog` + `PawnJobDriver3D` hauling/building), Pillar 3 (Ollama NPC Dialogue Humanizer + `ContinuousMoodModel`), and Pillar 4 (`DwarfGenome` / `HistoricalEventLedger`).
  - *Hole Check `R1` (Zero-Fake Enterprise Supply Chain):* Wire real agricultural/foraged inventory + thermodynamic hearth cooking + room beauty/warmth scoring + `1–5` star renown tensor before opening Restaurants, Tailor Shops, or Forges.
- **Queued Tasks (Execute in Order Only After `R0–R1`):**
  1. **Stronghold Renovation, Live Businesses & Romance/Weddings (`CD-10`):** Micro-voxel interior/fort customization, staff uniforms, real-ingredient Restaurants/Tailors/Forges, organic ally camp visits, and wedding ceremonies (`/test stronghold_tycoon`).

---

### Pillar 8: Vector Graphics, MSDF & Hidden SDF Primitives
> **Full Specification:** [docs/requirements/REQ_VECTOR_GRAPHICS_AND_SDF.md](requirements/REQ_VECTOR_GRAPHICS_AND_SDF.md)
- **Queued Tasks (DONE 2026-12-22 `a5626c9` — `REQ-VEC-01..04`):**
  - `[x]` **Hidden SDF Primitives for Cloth, Hair & Snow/Mud Deformation:** Wrap spheres, capsules, or low-res SDFs inside characters, creatures, and props so cloth, hair, water ripples, and footsteps in mud/snow deform smoothly without triangle collision.
  - `[x]` **SDF Proximity Ground-Contact Blending & Soft Contact Shadows:** Extend `VoxelSliderVector` cavity/curvature shader to blend dirt/grime/dampness into ground seams and cast cheap soft contact shadows under feet and debris.
  - `[x]` **Expand MSDF Beyond Heraldry to Diegetic World Text & UI:** Reuse `heraldry.py` MSDF pipeline for all in-world signage, stone inscriptions, and crisp zoom-independent UI/minimap icons.
  - `[x]` **Vector-Graphics Living Anatomy (Muscles, Tendons & Cuts):** Render muscles, tendons, and cuts on living creatures and trees with vector graphics / parametric SDFs so they flex, stretch, and scale in size with zero pixelation and low memory overhead.

---

### Pillar 9: Brain-Bubble Causal Lattice, Closed-Loop Physiology & DF/RimWorld Parity Workbench
> **Specification & Live Data:** [BRAIN_BUBBLE_AND_LATTICE_SPEC.md](architecture/BRAIN_BUBBLE_AND_LATTICE_SPEC.md) | [causal_lattice.json](architecture/causal_lattice.json) | [BRANCH_ROADMAP_BOARD.json](architecture/BRANCH_ROADMAP_BOARD.json) *(Shaun / overnight agents: `git pull`, pick any `OPEN_FOR_SHAUN` branch, never touch `IN_PROGRESS_LOCAL` or `LOCKED_BY_PREREQ`)*
> **Automated Phase-Boundary Gate (Mandatory on Every Phase Close):** Every phase below MUST pass: (1) `scripts/verify_all.ps1` (incl. `audit_causal_lattice.ps1`), (2) `/bullshit` anti-stub/anti-proxy audit, (3) 2–3 seat Read-Only Tribunal (`EnableWriteTools: false`), and (4) `~5`-turn chat cap with `HANDOFF_STATE.md` auto-resume.

- **Phase 1 — Master Inventory & Causal Schema (`DONE`):** Generated `docs/architecture/causal_lattice.json` + `scripts/build_causal_lattice.ps1` + `scripts/audit_causal_lattice.ps1` (6 color-coded status buckets, Brain Bubble, Sensory Membrane, and missing DF/RimWorld parity items).
- **Phase 2 — Closed-Loop Brain & Gene Wiring in `Chimera.Core` (`DONE`):** Unified `DwarfGenome` + `ContinuousNeedCurves` + `ActiveInferenceCuriosityEngine` + `TriadicInnerSenate` + satiation-gated dopamine in `BrainBubbleClosedLoopEngine.cs` with 0-GC tests (`BrainBubbleClosedLoopTests.cs`).
- **Phase 3 — Interactive Split-Pane Lattice Workbench (`tools/Chimera.Observatory`) (`DONE`):** Resizable left inventory sidebar (word-wrapping, 6 color-coded statuses) + filterable right causal lattice (stretchy Brain Bubble + sensory membrane + upstream/downstream highlight) at `/lattice` + `/api/lattice`.
- **Phase 4 — Live Fortress NPC Telemetry (`DONE`):** Wired 60Hz 0-GC `BrainBubbleState` per SimBot into `ChimeraObservatoryEngine`, exposed `/api/lattice/live`, and added live NPC brain polling & node glow in `lattice.html`.

---

### Pillar 10: Ardenfall Sandbox RPG, Game-Biome Registry, Modular Seed Structures & Embodied Dwarf
> **Full Specification:** [ARDENFALL_BIOME_MODULAR_ARCHITECTURE_BACKLOG.md](ARDENFALL_BIOME_MODULAR_ARCHITECTURE_BACKLOG.md)
- **Dependency-Ordered Queue:**
  1. **Phase 10A — Tactile Directional Melee, Kick & Sandbox Throwables:** Mouse-vector directional weapon swings (slash/cleave/thrust/chop on the same weapon), charged heavy attacks, directional jump/evade, physical kick, timed parry, and throwable knives/potions/scrolls.
  2. **Phase 10B — Elemental Magic Synergy & Traversal Spells:** Levitation, Mark & Recall, Ice Wall/Summoning, Silence potions, fire/lightning-wet elemental lattice coupling, enemy mage wards, and camp alarm gongs.
  3. **Phase 10C — Seed-Driven Modular Buildings, Dungeons, Ruins & Great Walls (4-Pass):** Socketed elevation-adaptive voxel modules clipping together in millions of combinations; Pass 1 (biome/Z-level/feature affinity) -> Pass 2 (socket assembly + decay) -> Pass 3 (enemies/traps) -> Pass 4 (causal loot scaled to enemies & obstacle: e.g., dead mage with spellbook/drawers for magic-gated rooms).
  4. **Phase 10D — Game-Inspired Biome Registry & Flora/Alchemy:** Dedicated biome per copied game (split where needed: *Ardenfall* Plains + Flooded Wetlands, *DF* Mountainhome + Haunted Tundra, *Rain World* Cyclopean Aqueducts + Shaded Sump, *RimWorld* Frontier, *Crimson Desert* Highlands, *Minecraft* Overworld/Karst, *Elden Ring* Erdtree, *Teardown* Quarry/Stronghold) with biome-foraged alchemy.
  5. **Phase 10E — Embodied Dwarf Hero & Movement-Driven Lag Testing:** Hybrid blocky + smooth 3D model (articulated fingers/limbs, bones/tendons/muscles, severable ears/parts), wall-shielding left hand IK in 1st/3rd person, real 1st-person visible feet, and mandatory **moving-player** lag/frame-budget benchmarks across chunk boundaries.
