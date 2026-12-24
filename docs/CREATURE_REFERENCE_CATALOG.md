# Project Chimera — Master Creature Reference Catalog & Bestiary (ChimeraForge Edition)

> **Document Class:** Authoritative Creature Taxonomy, Visual Reference Index & Rigging Criteria Registry  
> **Governing Standard:** [STUDIO_ASSET_AND_CREATURE_REGULATIONS.md](STUDIO_ASSET_AND_CREATURE_REGULATIONS.md)  
> **Machine Manifest (ChimeraForge):** `ChimeraForge/workspace/reference_sheets/creatures/creatures_manifest.json`  
> **Machine Manifest (Project Chimera):** `docs/assets/creatures/references/creatures_manifest.json`

---

## 1. Mandatory 12-Point Creature Criteria Summary (Required for Every ChimeraForge & Sim Asset)

1. **Canonical Asset ID:** `cre_<class>_<biome>_<slug>_v<N>` (`category: "creatures"`).
2. **Species Record:** Registered `CreatureSpeciesId`, `BaseMassKg > 0`, `AdultStatureMeters > 0`, `TrophicLevel`.
3. **Acyclic Hierarchical Bones:** `BoneJointDef[]` with **exactly 1 root** (`ParentBoneId = -1`), positive mass & length.
4. **Explicit Tendons & Ligaments:** `TendonConnectorDef[]` linking valid bones with `StiffnessNPerM > 0`, `TearStressKPa > 0`, `RestLengthMeters > 0`.
5. **Rigging Sockets:** `RigSocketDef[]` (`Jaw`, `WeaponHand`, `MountSaddle`, `SensoryLure`, `FinPropulsor`, `BackpackCargo`, `ClawPincer`).
6. **Decapitation & Sever Points:** `SeverDecapitationPointDef[]` with **at least 1 fatal decapitation or vital sever point** (`ShearFractureKPa`, `ArterialBleedMlPerTick`, `GibVolumeCm3`).
7. **DF Concentric Tissue Layers:** `Skin -> Fat/Blubber -> Muscle -> Bone/Cartilage`.
8. **Continuous `SliderId` Bindings:** `CreatureAllometricScale` (`1148`), `CreatureMorphologyVariance` (`1149`), `CreatureTendonElasticity` (`1150`), `CreatureDecapitationShearMultiplier` (`1151`).
9. **60Hz Kinematics Engine:** `AabbVoxelCollider`, `VertebralSpineKinematicEngine`, `AquaticCreatureKinematicsEngine`, or `SkyCreatureEcologyEngine`.
10. **Biome & Depth Pressure Envelope:** Allowed `BiomeId`, `MinDepthMeters..MaxDepthMeters`, `HydrostaticCrushTolerance` MPa.
11. **Orthographic Reference Sheet:** `.png` at `docs/assets/creatures/references/<asset_id>.png` & mirrored in `ChimeraForge/workspace/reference_sheets/creatures/`.
12. **Dual-Workspace Validation:** Passes C# `CreatureRigCriteriaValidator` + Python `validate_creature_asset_spec()` + Blind Grader `creature.json`.

---

## 1A. Mandatory 5-Stage Creature Creation Pipeline

Every creature added to Project Chimera or ChimeraForge **MUST** progress strictly through these 5 ordered stages—never skip directly to sensory features or fine sculpting before skeleton, voxel grid base, and locomotion are verified:

1. **Stage 1 — Skeleton, Tendons, Rigging & Voxel Grid Base:** Every creature MUST start with bones, tendons, and rigging matching its anatomical structure right down to fingers/claws, plus a voxel grid base in place from the start. These anatomical details (complete `BoneJointDef[]`, `TendonConnectorDef[]`, `RigSocketDef[]`, `SeverDecapitationPointDef[]`, and base micro-voxel grid layout) MUST always be filled out whenever a creature is added to the creature list.
2. **Stage 2 — Body Parts & Locomotion Verification:** Create body parts over the Stage 1 skeleton/voxel grid and verify they work and the creature can walk or fly (or swim/slither via its 60Hz kinematics engine) with its limbs correctly *before* adding sensory details.
3. **Stage 3 — Sensory Details:** Add eyes, ears, nose, gills, antennae, lures, and related sensory organs only after Stage 2 locomotion is verified.
4. **Stage 4 — Limb Joining & Fine Sculpting:** Join the limbs cleanly across joints/tendons and sculpt finer anatomical details (hue-shifted ramps, stepped tapering, tissue contours).
5. **Stage 5 — Iterative Refinement Queue:** Add the creature to the **Iterative Refinement Queue** below for repeated sculpting, locomotion, and visual-critic passes until quality converges.

### Stage 5 Iterative Refinement Queue
*All newly created creatures MUST be queued here upon reaching Stage 5 for repeated sculpting, locomotion, and visual-critic passes:*

| Asset ID | Species | Current Pass | Focus Next (Sculpting / Locomotion / Visual) | Status |
|---|---|---|---|---|
| `cre_humanoid_subterranean_dwarf_v1` | `Dwarf` | Pass 2 | Sculpting / BipedalWalk / Visual | Stage 5 Queued |
| `cre_humanoid_canopy_elf_v1` | `Elf` | Pass 2 | Sculpting / BipedalWalk / Visual | Stage 5 Queued |
| `cre_humanoid_cavern_goblin_v1` | `Goblin` | Pass 2 | Sculpting / BipedalWalk / Visual | Stage 5 Queued |
| `cre_humanoid_raider_uruk_v1` | `Uruk` | Pass 2 | Sculpting / BipedalWalk / Visual | Stage 5 Queued |
| `cre_humanoid_skirmisher_snaga_v1` | `Snaga` | Pass 2 | Sculpting / BipedalWalk / Visual | Stage 5 Queued |
| `cre_terrestrial_highland_bear_v1` | `Bear` | Pass 2 | Sculpting / QuadrupedWalk / Visual | Stage 5 Queued |
| `cre_terrestrial_pack_wolf_v1` | `Wolf` | Pass 2 | Sculpting / QuadrupedWalk / Visual | Stage 5 Queued |
| `cre_terrestrial_subterranean_cave_lizard_v1` | `CaveLizard` | Pass 2 | Sculpting / QuadrupedWalk / Visual | Stage 5 Queued |
| `cre_humanoid_mountain_giant_v1` | `Giant` | Pass 2 | Sculpting / BipedalWalk / Visual | Stage 5 Queued |
| `cre_humanoid_hill_troll_v1` | `HillTroll` | Pass 2 | Sculpting / BipedalWalk / Visual | Stage 5 Queued |
| `cre_humanoid_cave_troll_v1` | `CaveTroll` | Pass 2 | Sculpting / BipedalWalk / Visual | Stage 5 Queued |
| `cre_sky_volcanic_fire_drake_v1` | `FireDrake` | Pass 2 | Sculpting / WingedFlight / Visual | Stage 5 Queued |
| `cre_sky_ancient_great_dragon_v1` | `GreatDragon` | Pass 2 | Sculpting / WingedFlight / Visual | Stage 5 Queued |
| `cre_terrestrial_subterranean_forgotten_beast_v1` | `ForgottenBeast` | Pass 2 | Sculpting / QuadrupedWalk / Visual | Stage 5 Queued |
| `cre_terrestrial_subterranean_cyan_lizard_v1` | `CyanLizard` | Pass 2 | Sculpting / JetLeapQuadruped / Visual | Stage 5 Queued |
| `cre_sky_highland_allometric_wyvern_v1` | `AllometricWyvern` | Pass 2 | Sculpting / WingedFlight / Visual | Stage 5 Queued |

---

## 2. Foundational Basic Rigged Archetypes (Complete Bones, Tendons, Sockets, Decapitation & Sliders)

### 2.1 `cre_humanoid_universal_biped_standard_v1` — Canonical Humanoid Biped
![Canonical Humanoid Biped Reference](assets/creatures/references/cre_humanoid_universal_biped_standard_v1.png)
- **Species Covered:** `Dwarf` (1), `HighElf` (2), `Human` (3), `Goblin` (4), `SubterraneanTroglodyte` (10)
- **Base Mass / Stature:** `75.0 kg` / `1.35 m` (Dwarf base; morphed continuously via `1148`, `1149`)
- **Bones (7 core + 51 full DF parts):** `Torso` (`-1`), `Neck` (`0`), `SkullHead` (`1`), `ArmL` (`0`), `ArmR` (`0`), `LegL` (`0`), `LegR` (`0`)
- **Tendons (6):** `cervical_flexor` (`24 kN/m`), `atlanto_occipital` (`22 kN/m`), `rotator_cuff_l/r` (`19.5 kN/m`), `achilles_l/r` (`31 kN/m`)
- **Rigging Sockets (4):** `WeaponHand` (R/L), `BackpackCargo` (`Torso`, `32,000 cm³`), `Jaw` (`SkullHead`)
- **Decapitation & Sever Points (3):**
  - `cervical_decapitation` (`Neck`, **Fatal Decapitation**, `7,200 kPa`, `4.5 ml/tick`, `5,200 cm³`)
  - `left_arm_sever` / `right_arm_sever` (`5,100 kPa`, `1.8 ml/tick`, `4,100 cm³`)

### 2.2 `cre_terrestrial_subterranean_cavern_stalker_v1` — Subterranean Quadruped & Lizard Stalker
![Subterranean Cavern Stalker Reference](assets/creatures/references/cre_terrestrial_subterranean_cavern_stalker_v1.png)
- **Species Covered:** `CavernQuadruped` (11), `GreenLizard` (20), `PinkLizard` (21), `RedLizardApex` (22), `WhiteLizard` (23), `CyanLizard` (24)
- **Base Mass / Stature:** `180.0 kg` / `1.45 m` | **Kinematics:** `VertebralSpineKinematicEngine`
- **Bones (8):** `ThoracicSpine` (`-1`), `CervicalNeck` (`0`), `ArmoredSkull` (`1`), `WhipTail` (`0`), `ForelegL/R` (`0`), `HindlegL/R` (`0`)
- **Tendons (7):** `cervical_nuchal` (`28 kN/m`), `jaw_masseter` (`34 kN/m`), `caudal_flexor` (`21 kN/m`), 4× limb flexor/extensors (`26–28 kN/m`)
- **Rigging Sockets (2):** `Jaw` (`ArmoredSkull`), `MountSaddle` (`ThoracicSpine`, `45,000 cm³`)
- **Decapitation & Sever Points (2):**
  - `cervical_decapitation` (`CervicalNeck`, **Fatal Decapitation**, `8,800 kPa`, `6.0 ml/tick`, `16,500 cm³`)
  - `tail_sever` (`WhipTail`, `4,800 kPa`, `1.4 ml/tick`, `9,800 cm³`)

### 2.3 `cre_marine_epipelagic_reef_manta_ray_v1` — Epipelagic Reef Manta Ray
![Epipelagic Reef Manta Ray Reference](assets/creatures/references/cre_marine_epipelagic_reef_manta_ray_v1.png)
- **Species ID:** `ReefMantaRay` (41) | **Biome:** `Ocean` (`0–140 m`, `1.80 MPa` crush tolerance)
- **Base Mass / Stature:** `420.0 kg` / `2.40 m` | **Kinematics:** `AquaticCreatureKinematicsEngine`
- **Bones (5):** `CoreDisc` (`-1`), `CephalicHead` (`0`), `WingFinL` (`0`), `WingFinR` (`0`), `WhipTail` (`0`)
- **Tendons (4):** `cervical_flexor` (`18 kN/m`), `pectoral_l/r` (`22 kN/m`), `caudal_tendon` (`15 kN/m`)
- **Rigging Sockets (3):** `MountSaddle` (`CoreDisc`, `25,000 cm³`), `Jaw` (`CephalicHead`), `FinPropulsor` (`WingFinL`)
- **Decapitation & Sever Points (3):**
  - `cervical_decapitation` (`CephalicHead`, **Fatal Decapitation**, `6,400 kPa`, `7.5 ml/tick`, `24,000 cm³`)
  - `wing_sever_l` (`4,200 kPa`), `tail_sever` (`3,100 kPa`)

### 2.4 `cre_marine_bathypelagic_abyssal_angler_v1` — Bathypelagic Bioluminescent Angler
![Bathypelagic Abyssal Angler Reference](assets/creatures/references/cre_marine_bathypelagic_abyssal_angler_v1.png)
- **Species ID:** `AbyssalAngler` (42) | **Biome:** `DeepOcean` (`60–320 m`, `4.50 MPa` crush tolerance)
- **Base Mass / Stature:** `68.0 kg` / `1.15 m` | **Kinematics:** `AquaticCreatureKinematicsEngine`
- **Bones (5):** `BulbousTorso` (`-1`), `Cranium` (`0`), `HingedMandible` (`1`), `IlliciumLureStalk` (`1`), `CaudalTail` (`0`)
- **Tendons (4):** `cervical_trunk` (`21 kN/m`), `snap_jaw_masseter` (`32 kN/m`), `lure_stalk_tendon` (`9.5 kN/m`), `caudal_propulsor` (`18.5 kN/m`)
- **Rigging Sockets (2):** `Jaw` (`HingedMandible`), `SensoryLure` (`IlliciumLureStalk`, driven by `MarineBioluminescenceDensity` `1147`)
- **Decapitation & Sever Points (2):**
  - `cervical_decapitation` (`Cranium`, **Fatal Decapitation**, `5,900 kPa`, `3.8 ml/tick`, `11,000 cm³`)
  - `lure_sever` (`IlliciumLureStalk`, `1,800 kPa`, extinguishes lure light!)

### 2.5 `cre_marine_abyssal_leviathan_v1` — Colossal Abyssal Trench Leviathan
![Colossal Abyssal Leviathan Reference](assets/creatures/references/cre_marine_abyssal_leviathan_v1.png)
- **Species ID:** `AbyssalLeviathan` (43) | **Biome:** `DeepOcean` (`100–450 m`, `12.0 MPa` crush tolerance)
- **Base Mass / Stature:** `14,500.0 kg` / `14.0 m` | **Kinematics:** `AquaticCreatureKinematicsEngine`
- **Bones (8):** `ThoraxCore` (`-1`), `CervicalNeck` (`0`), `ArmoredCranium` (`1`), `LowerMandible` (`2`), `MidSpine` (`0`), `CaudalFluke` (`4`), `FlipperL/R` (`0`)
- **Tendons (7):** `cervical_cable` (`145 kN/m`), `cranial_ligament` (`160 kN/m`), `jaw_crusher` (`210 kN/m`), `spinal_dorsal` (`155 kN/m`), `fluke_tendon` (`130 kN/m`), `flipper_l/r` (`85 kN/m`)
- **Rigging Sockets (3):** `Jaw` (`LowerMandible`), `MountSaddle` (`ThoraxCore`, `120,000 cm³`), `SensoryLure` (`ArmoredCranium`)
- **Decapitation & Sever Points (2):**
  - `cervical_decapitation` (`CervicalNeck`, **Fatal Decapitation**, `38,000 kPa`, `42.0 ml/tick`, `950,000 cm³`)
  - `fluke_sever` (`CaudalFluke`, `22,000 kPa`, `11.5 ml/tick`, `480,000 cm³`)

### 2.6 `cre_marine_benthic_trench_crab_v1` — Armored Benthic Trench Crab
![Armored Benthic Trench Crab Reference](assets/creatures/references/cre_marine_benthic_trench_crab_v1.png)
- **Species ID:** `ArmoredTrenchCrab` (44) | **Biome:** `DeepOcean` / `Ocean` (`20–420 m`, `10.5 MPa`)
- **Base Mass / Stature:** `185.0 kg` / `1.35 m` | **Kinematics:** `AabbVoxelCollider`
- **Bones (8):** `ChitinCarapace` (`-1`), `EyestalkHead` (`0`), `CrusherClawL` (`0`), `CutterClawR` (`0`), 4× walking legs (`0`)
- **Tendons (7):** `ocular_stalk_retractor` (`24 kN/m`), `apodeme_crusher_l/r` (`42 kN/m`), 4× leg flexors (`26 kN/m`)
- **Rigging Sockets (3):** `ClawPincer` (L/R), `BackpackCargo` (`ChitinCarapace`, `60,000 cm³` buildable/cargo shell)
- **Decapitation & Sever Points (3):**
  - `head_decapitation` (`EyestalkHead`, **Fatal Decapitation**, `12,500 kPa`, `2.8 ml/tick`, `9,500 cm³`)
  - `claw_sever_l/r` (`9,800 kPa`, `1.9 ml/tick`, `14,000 cm³`)

---

## 3. Complete Project Chimera Species Directory (All Registered Species & Canonical Labels)

| `CreatureSpeciesId` | Enum | Canonical Asset ID | Archetype Sheet | Mass (kg) | Stature (m) | Trophic | Biome / Domain |
|---|---|---|---|---|---|---|---|
| `Dwarf` | 1 | `cre_humanoid_universal_biped_standard_v1` | [Humanoid Sheet](assets/creatures/references/cre_humanoid_universal_biped_standard_v1.png) | 75.0 | 1.35 | 2 | Subterranean / Colony |
| `HighElf` | 2 | `cre_humanoid_universal_biped_standard_v1` | [Humanoid Sheet](assets/creatures/references/cre_humanoid_universal_biped_standard_v1.png) | 58.0 | 1.88 | 2 | Giant Redwood / Canopy |
| `Human` | 3 | `cre_humanoid_universal_biped_standard_v1` | [Humanoid Sheet](assets/creatures/references/cre_humanoid_universal_biped_standard_v1.png) | 78.0 | 1.78 | 2 | Plains / Castles |
| `Goblin` | 4 | `cre_humanoid_universal_biped_standard_v1` | [Humanoid Sheet](assets/creatures/references/cre_humanoid_universal_biped_standard_v1.png) | 46.0 | 1.25 | 2 | Caves / Raider Camps |
| `SubterraneanTroglodyte` | 10 | `cre_humanoid_universal_biped_standard_v1` | [Humanoid Sheet](assets/creatures/references/cre_humanoid_universal_biped_standard_v1.png) | 65.0 | 1.45 | 3 | Cavern Layer 1–2 |
| `CavernQuadruped` | 11 | `cre_terrestrial_subterranean_cavern_stalker_v1` | [Stalker Sheet](assets/creatures/references/cre_terrestrial_subterranean_cavern_stalker_v1.png) | 320.0 | 1.65 | 1 | Cavern Pack Herbivore |
| `GreenLizard` | 20 | `cre_terrestrial_subterranean_cavern_stalker_v1` | [Stalker Sheet](assets/creatures/references/cre_terrestrial_subterranean_cavern_stalker_v1.png) | 38.0 | 0.70 | 3 | Cavern Ambush |
| `PinkLizard` | 21 | `cre_terrestrial_subterranean_cavern_stalker_v1` | [Stalker Sheet](assets/creatures/references/cre_terrestrial_subterranean_cavern_stalker_v1.png) | 24.0 | 0.60 | 3 | Cavern Climber |
| `RedLizardApex` | 22 | `cre_terrestrial_subterranean_cavern_stalker_v1` | [Stalker Sheet](assets/creatures/references/cre_terrestrial_subterranean_cavern_stalker_v1.png) | 85.0 | 0.95 | 4 | Deep Cavern Apex |
| `WhiteLizard` | 23 | `cre_terrestrial_subterranean_cavern_stalker_v1` | [Stalker Sheet](assets/creatures/references/cre_terrestrial_subterranean_cavern_stalker_v1.png) | 22.0 | 0.58 | 3 | Chameleon Ambush |
| `CyanLizard` | 24 | `cre_terrestrial_subterranean_cavern_stalker_v1` | [Stalker Sheet](assets/creatures/references/cre_terrestrial_subterranean_cavern_stalker_v1.png) | 20.0 | 0.56 | 3 | Jet-Leap Aerial Cavern |
| `Batfly` | 30 | `cre_sky_subterranean_batfly_v1` | *Mini-winged swarmer (0.15 kg)* | 0.15 | 0.22 | 1 | Cavern Swarm Prey |
| `ForgottenBeastQuadruped` | 31 | `cre_terrestrial_subterranean_cavern_stalker_v1` | [Stalker Sheet](assets/creatures/references/cre_terrestrial_subterranean_cavern_stalker_v1.png) | 4200.0 | 3.40 | 4 | DF Cavern Titan |
| `ForgottenBeastSerpent` | 32 | `cre_marine_abyssal_leviathan_v1` | [Leviathan Sheet](assets/creatures/references/cre_marine_abyssal_leviathan_v1.png) | 3600.0 | 4.20 | 4 | DF Serpent Titan |
| `ForgottenBeastBlob` | 33 | `cre_abyssal_subterranean_amorphous_titan_v1` | *Procedural blob morphology* | 2800.0 | 2.80 | 4 | DF Amorphous Titan |
| `ForgottenBeastArthropod` | 34 | `cre_marine_benthic_trench_crab_v1` | [Trench Crab Sheet](assets/creatures/references/cre_marine_benthic_trench_crab_v1.png) | 3100.0 | 3.10 | 4 | DF Arthropod Titan |
| `ForgottenBeastAvian` | 35 | `cre_sky_subterranean_avian_titan_v1` | *Winged titan morphology* | 2600.0 | 3.60 | 4 | DF Avian Titan |
| `ForgottenBeastHumanoid` | 36 | `cre_humanoid_universal_biped_standard_v1` | [Humanoid Sheet](assets/creatures/references/cre_humanoid_universal_biped_standard_v1.png) | 3900.0 | 3.80 | 4 | DF Humanoid Titan |
| `ThrallSeveredHand` | 37 | `cre_undead_universal_severed_hand_v1` | *Necromantic gib rig* | 1.8 | 0.35 | 3 | Necromantic Thrall |
| `ThrallSeveredHead` | 38 | `cre_undead_universal_severed_head_v1` | *Necromantic gib rig* | 4.2 | 0.42 | 3 | Necromantic Thrall |
| `ThrallSkeletalRemains` | 39 | `cre_humanoid_universal_biped_standard_v1` | [Humanoid Sheet](assets/creatures/references/cre_humanoid_universal_biped_standard_v1.png) | 18.0 | 1.45 | 3 | Necromantic Thrall |
| `EvolutionaryRobot` | 40 | `cre_clockwork_universal_evo_automaton_v1` | *P1-H Clockwork Automaton* | 45.0 | 0.90 | 2 | Clockwork Tester |
| `ReefMantaRay` | 41 | `cre_marine_epipelagic_reef_manta_ray_v1` | [Manta Ray Sheet](assets/creatures/references/cre_marine_epipelagic_reef_manta_ray_v1.png) | 420.0 | 2.40 | 2 | Epipelagic Ocean |
| `AbyssalAngler` | 42 | `cre_marine_bathypelagic_abyssal_angler_v1` | [Abyssal Angler Sheet](assets/creatures/references/cre_marine_bathypelagic_abyssal_angler_v1.png) | 68.0 | 1.15 | 3 | Bathypelagic Ocean |
| `AbyssalLeviathan` | 43 | `cre_marine_abyssal_leviathan_v1` | [Leviathan Sheet](assets/creatures/references/cre_marine_abyssal_leviathan_v1.png) | 14500.0 | 14.0 | 4 | Abyssal Trench |
| `ArmoredTrenchCrab` | 44 | `cre_marine_benthic_trench_crab_v1` | [Trench Crab Sheet](assets/creatures/references/cre_marine_benthic_trench_crab_v1.png) | 185.0 | 1.35 | 2 | Benthic Seafloor |
| `SoarManta` *(Sky)* | — | `cre_marine_epipelagic_reef_manta_ray_v1` | [Manta Ray Sheet](assets/creatures/references/cre_marine_epipelagic_reef_manta_ray_v1.png) | — | — | — | Sky Archipelago Glider |
| `SkyLeviathan` *(Sky)* | — | `cre_marine_abyssal_leviathan_v1` | [Leviathan Sheet](assets/creatures/references/cre_marine_abyssal_leviathan_v1.png) | — | — | — | Sky Archipelago Colossus |

---

## 4. Numbered Creature Codex (`absorbed` vs. `became`) & `Redeem` Per-Species Rules (`REQ-ORB-12`)

- **Sequential ID Invariant:** Every creature and humanoid holds a permanent sequential Codex ID (`1..N`). Any newly introduced species **must append at the end** without renumbering existing entries.
- **`absorbed` Rule (All Mortal/Physical Entries):** Killing an individual of a species (and absorbing its First-Soul orb) unlocks **`absorbed`** for that Codex entry immediately upon discovery.
- **`Redeem` & `became` Rule:** Once the player has discovered at least **`CodexRedeemMin`** (`30`) creatures, the Codex **`Redeem`** button unlocks. Clicking **`Redeem`** unlocks **`became`** for any entry whose qualifying feat has been earned via one of three paths:
  1. **Lifecycle / Offspring:** Completing the species' natural lifecycle or spawning offspring.
  2. **Possession Lock-In:** Selecting **Stay as host** / locking into that species as a primary host via orb possession (`HostLockSec`).
  3. **Empathy / Befriending:** Building empathy through non-violent care (feeding, patting, gifting, or calming) up to the species' threshold.

| Codex ID | `CreatureSpeciesId` | `absorbed` Rule (Kill & Orb Absorb) | `became` Earning Rules (Redeemable at `CodexRedeemMin = 30`) |
|---|---|---|---|
| `1` | `Dwarf` | Slay a Dwarf and absorb its orb | **(1)** Raise offspring to adulthood; **(2)** Lock in Dwarf host; **(3)** Befriend/aid via tavern/workplace empathy (`1.0`) |
| `2` | `HighElf` | Slay a High Elf and absorb its orb | **(1)** Complete canopy lineage/offspring; **(2)** Lock in High Elf host; **(3)** Empathize/trade peacefully (`1.0`) |
| `3` | `Human` | Slay a Human and absorb its orb | **(1)** Raise human offspring; **(2)** Lock in Human host; **(3)** Befriend via aid/barter (`1.0`) |
| `4` | `Goblin` | Slay a Goblin raider and absorb its orb | **(1)** Breed/mature raider lineage; **(2)** Lock in Goblin host; **(3)** Pacify & feed/gift repeatedly (`1.35`) |
| `5` | `SubterraneanTroglodyte` | Slay a Troglodyte and absorb its orb | **(1)** Survive deep-cavern brood cycle; **(2)** Lock in Troglodyte host; **(3)** Offer glowing fungi/meat without combat (`1.40`) |
| `6` | `CavernQuadruped` | Slay a Cavern Quadruped and absorb its orb | **(1)** Rear calf/offspring; **(2)** Lock in Quadruped host; **(3)** Feed moss & pat flank (`0.85`) |
| `7` | `GreenLizard` | Slay a Green Lizard and absorb its orb | **(1)** Hatch/mature lizard brood; **(2)** Lock in Green Lizard host; **(3)** Tame by feeding live/dead prey (`1.0`) |
| `8` | `PinkLizard` | Slay a Pink Lizard and absorb its orb | **(1)** Complete climber lifecycle/offspring; **(2)** Lock in Pink Lizard host; **(3)** Feed batflies & pat crest (`1.0`) |
| `9` | `RedLizardApex` | Slay a Red Lizard Apex and absorb its orb | **(1)** Spawn apex brood; **(2)** Lock in Red Lizard host; **(3)** Sustained apex prey-gifting (`1.75`) |
| `10` | `WhiteLizard` | Slay a White Lizard and absorb its orb | **(1)** Complete ambush brood cycle; **(2)** Lock in White Lizard host; **(3)** Feed prey while unstealthed (`1.15`) |
| `11` | `CyanLizard` | Slay a Cyan Lizard and absorb its orb | **(1)** Complete aerial leap brood; **(2)** Lock in Cyan Lizard host; **(3)** Feed & reciprocate jet-perch play (`1.10`) |
| `12` | `Batfly` | Swat/slay a Batfly and absorb its micro-orb | **(1)** Complete swarm lifecycle / spawn brood; **(2)** Lock in Batfly host; **(3)** Scatter sweet spores to gather swarm (`0.70`) |
| `13` | `ForgottenBeastQuadruped` | Slay the Quadruped Titan and absorb its orb | **(1)** Endure full subterranean epoch / offspring; **(2)** Lock in Titan host *(Empathy N/A)* |
| `14` | `ForgottenBeastSerpent` | Slay the Serpent Titan and absorb its orb | **(1)** Complete shedding/spawning cycle; **(2)** Lock in Serpent Titan host *(Empathy N/A)* |
| `15` | `ForgottenBeastBlob` | Dissolve/slay the Blob Titan and absorb its orb | **(1)** Complete mitotic split/offspring; **(2)** Lock in Blob Titan host *(Empathy N/A)* |
| `16` | `ForgottenBeastArthropod` | Slay the Arthropod Titan and absorb its orb | **(1)** Complete molt/brood cycle; **(2)** Lock in Arthropod Titan host *(Empathy N/A)* |
| `17` | `ForgottenBeastAvian` | Slay the Avian Titan and absorb its orb | **(1)** Complete cavern roost brood; **(2)** Lock in Avian Titan host *(Empathy N/A)* |
| `18` | `ForgottenBeastHumanoid` | Slay the Humanoid Titan and absorb its orb | **(1)** Complete ancient titan cycle; **(2)** Lock in Humanoid Titan host *(Empathy N/A)* |
| `19` | `ThrallSeveredHand` | Destroy the Severed Hand thrall and absorb its orb | **(2)** Lock in via possession *(no lifecycle/empathy)* |
| `20` | `ThrallSeveredHead` | Destroy the Severed Head thrall and absorb its orb | **(2)** Lock in via possession *(no lifecycle/empathy)* |
| `21` | `ThrallSkeletalRemains` | Shatter the Skeletal Remains thrall and absorb its orb | **(2)** Lock in via possession *(no lifecycle/empathy)* |
| `22` | `EvolutionaryRobot` | Disable the Clockwork Automaton and absorb its core orb | **(2)** Lock in via possession; **(3)** Calibrate/pat chassis (`1.20`) *(no biological offspring)* |
| `23` | `ReefMantaRay` | Slay a Reef Manta Ray and absorb its orb | **(1)** Complete pelagic migration/pup birth; **(2)** Lock in Manta host; **(3)** Swim alongside & feed (`0.90`) |
| `24` | `AbyssalAngler` | Slay an Abyssal Angler and absorb its orb | **(1)** Complete bathypelagic spawning cycle; **(2)** Lock in Angler host *(Empathy N/A)* |
| `25` | `AbyssalLeviathan` | Slay an Abyssal Leviathan and absorb its orb | **(1)** Complete trench brood cycle; **(2)** Lock in Leviathan host *(Empathy N/A)* |
| `26` | `ArmoredTrenchCrab` | Slay an Armored Trench Crab and absorb its orb | **(1)** Complete benthic molt/spawn; **(2)** Lock in Trench Crab host; **(3)** Offer mineral shells & pat carapace (`1.05`) |
| `27+` | `SoarManta` / `SkyLeviathan` / *Appended* | Slay individual and absorb its orb | Appended sequentially at the end; earns `became` via **(1)** lifecycle/offspring, **(2)** possession lock-in, or **(3)** empathy/befriending per species tag |
