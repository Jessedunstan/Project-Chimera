# Project Chimera & ChimeraForge — Unified Studio Asset, Labeling & Creature Rigging Regulations

> **Document Version:** 1.0.0  
> **Status:** RATIFIED & MACHINE-ENFORCED  
> **Scope:** **ALL** Chats, Subagents, `Project Chimera` (`src/`), `ChimeraForge` (`workspace/`, `chimera_forge/`), and any future asset-authoring session.  
> **Authority:** Project Chimera Laws I, IV, V, VIII, IX, X, XI, XII + Global Invariant V & VI.

---

## 1. The Single-Pipeline Law (One Orderly Way Across All Chats)

Every chat or tool that creates, modifies, imports, or reviews assets—whether in **Project Chimera** (C# Core / Godot 4.7.2 / Blockbench `.bbmodel`) or **ChimeraForge** (Python DSL / Blender / `.glb` / `.vox` / `.tscn`)—MUST follow this **one unified standard**. Informal folder dumping, unlabelled prototypes, primitive `BoxMesh` mockups, and tissue-less mesh shells are prohibited.

### 1.1 Canonical Asset Categories (Exact Allowed Enum)
Every asset belongs to **exactly one** of these 8 canonical categories:
1. `creatures` — Living fauna, intelligent humanoids, forgotten beasts, thralls, mounts, aquatic/sky life.
2. `props` — Environmental clutter, tools, containers, workstations, instruments, lanterns.
3. `weapons` — Strikers, swords, axes, spears, crossbows, natural weapon tips.
4. `vessels` — Boats, ships, bathyscaphes, diving bells, airships, minecarts.
5. `building_parts` — Modular walls, beams, arches, roofs, doors, bridges, stairs.
6. `flora` — Trees, fungal tower-caps, crops, kelp, bioluminescent coral, vines.
7. `furniture` — Beds, desks, chairs, shelves, chests, altars.
8. `materials` — Raw physical strata, ores, alloys, fluids, tissues, gases (`MaterialId`).

### 1.2 Canonical Asset ID & Labeling Format (Regex-Enforced)
Every asset MUST carry a globally unique, lowercase `snake_case` canonical Asset ID matching:

```text
<domain>_<category>_<biome>_<slug>_v<N>
Regex: ^[a-z]+_[a-z]+_[a-z0-9]+_[a-z0-9_]+_v[0-9]+$
```

- **`<domain>`** (short lowercase code):
  - `cre` = `creatures`
  - `prp` = `props`
  - `wpn` = `weapons`
  - `vsl` = `vessels`
  - `bld` = `building_parts`
  - `flr` = `flora`
  - `frn` = `furniture`
  - `mat` = `materials`
- **`<category>`**: Biome/anatomical class or archetype (e.g., `humanoid`, `terrestrial`, `marine`, `abyssal`, `sky`, `cavern`, `undead`, `clockwork`).
- **`<biome>`**: Primary biome or depth stratum tag (e.g., `universal`, `epipelagic`, `bathypelagic`, `abyssal`, `benthic`, `subterranean`, `alpine`, `sky`).
- **`<slug>`**: Concise lowercase snake_case asset name (e.g., `biped_standard`, `reef_manta_ray`, `abyssal_angler`, `abyssal_leviathan`, `trench_crab`).
- **`v<N>`**: Integer version suffix (`v1`, `v2`, ...).

**Examples:**
- `cre_humanoid_universal_biped_standard_v1`
- `cre_terrestrial_subterranean_cavern_stalker_v1`
- `cre_marine_epipelagic_reef_manta_ray_v1`
- `cre_marine_bathypelagic_abyssal_angler_v1`
- `cre_marine_abyssal_leviathan_v1`
- `cre_marine_benthic_trench_crab_v1`

### 1.3 Canonical Folder & Manifest Layout
1. **Project Chimera Visual Reference Sheets:** `docs/assets/<category>/references/<asset_id>.png`
2. **Project Chimera Authoritative Bestiary & Specs:** `docs/CREATURE_REFERENCE_CATALOG.md`
3. **ChimeraForge Mirror / Working Reference Packs:** `ChimeraForge/workspace/reference_sheets/<category>/<asset_id>.png` and `<category>_manifest.json`
4. **ChimeraForge Asset Output Folder:** `ChimeraForge/workspace/assets/<asset_id>/` (`manifest.json`, `graph.json`, `renders/`, `export/`)

Every `manifest.json` MUST include these mandatory keys:
- `schema_version` (e.g., `"1.0.0"`)
- `asset_id` (matching canonical regex)
- `category` (one of the 8 canonical categories)
- `biome` (string or non-empty string array)
- `material_ids` (non-empty list of valid Chimera `MaterialId` names/IDs)
- `slider_ids` (dictionary of bound `SliderId` names/IDs and continuous ranges)
- `reference_image` (relative or repo-canonical path to `.png` reference sheet)
- `provenance` (`author_chat`, `created_utc`, `source_spec`)

---

## 2. Mandatory 12-Point Creature Asset Criteria (Zero Exceptions)

Every creature created in **Project Chimera** (`Chimera.Core` + `Chimera.Presentation.Godot`) or **ChimeraForge** MUST satisfy all 12 criteria below before it can be marked complete or pass CI/Grader checks:

| # | Criterion | Core C# / Forge Schema Requirement | Physics & Anti-Fake Invariant |
|---|---|---|---|
| **1** | **Canonical Asset ID & Category Label** | Matches `^[a-z]+_[a-z]+_[a-z0-9]+_[a-z0-9_]+_v[0-9]+$`; `category == "creatures"` | Prevents naming collisions across C# Core, Godot, and Python Forge |
| **2** | **Species Record & Kleiber Mass/Stature** | Registered `CreatureSpeciesId` + `BaseMassKg > 0`, `AdultStatureMeters > 0`, `TrophicLevel` | Metabolic burn & stride/tail-beat scale via Kleiber's Law ($P \propto M^{0.75}$) |
| **3** | **Hierarchical Acyclic Bone Skeleton** | `BoneJointDef[]` with **exactly 1 root** (`ParentBoneId = -1`), valid parent indices, zero cycles, `MassKg > 0`, `LengthMeters > 0` | No floating disconnected parts; single kinematic root |
| **4** | **Explicit Tendons & Ligaments** | `TendonConnectorDef[]` (`>= 1` per articulated limb/spine joint) with `OriginBoneId`, `InsertionBoneId`, `StiffnessNPerM > 0`, `TearStressKPa > 0`, `RestLengthMeters > 0` | Enables joint tension, recoil, tendon-snapping cripple states, and elastic slider modulation |
| **5** | **Rigging & Attachment Sockets** | `RigSocketDef[]` (`>= 1` socket: Mouth/Jaw, Saddle/Mount, Grasper, Fin, Sensory Lure, or Backpack) pinned to valid `BoneId` | Ensures equipment, riders, combat IK effectors, and lures attach physically |
| **6** | **Decapitation & Dismemberment Points** | `SeverDecapitationPointDef[]` with **at least 1 fatal decapitation or critical vital sever point** (`IsDecapitation == true` or `IsFatalOnSever == true`), `ShearFractureKPa > 0`, `ArterialBleedMlPerTick >= 0`, `GibVolumeCm3 > 0` | Kinetic weapon/bite strikes exceeding shear yield sever real physical voxel gibs with blood loss |
| **7** | **Concentric DF Tissue Layers** | Every bone/body segment defines `DfTissueLayer` stack (`Skin -> Fat/Blubber -> Muscle -> Bone/Chitin`) | Real penetration/shear physics rather than flat HP pools |
| **8** | **Continuous `SliderId` Bindings** | Bound to `CreatureAllometricScale` (`1148`), `CreatureMorphologyVariance` (`1149`), `CreatureTendonElasticity` (`1150`), `CreatureDecapitationShearMultiplier` (`1151`), plus species-specific biome/biolum sliders | Scaling sliders dynamically transforms mass, tendons, fracture thresholds, and rendering |
| **9** | **60Hz Locomotion Kinematics Binding** | Explicit binding to `AquaticCreatureKinematicsEngine`, `VertebralSpineKinematicEngine`, `AabbVoxelCollider`, or `SkyCreatureEcologyEngine` | Discrete 60Hz deterministic simulation; zero variable `deltaTime` |
| **10** | **Biome, Depth & Pressure Envelope** | Allowed `BiomeId[]`, `MinDepthMeters`, `MaxDepthMeters`, and `HydrostaticCrushTolerance` kPa | Abyssal vs shallow vs subterranean habitats enforced physically |
| **11** | **Visual Reference Sheet Image** | Valid PNG image at `docs/assets/creatures/references/<asset_id>.png` (and mirrored in `ChimeraForge`) | Gives ChimeraForge's Vision Critique & human artists an unmistakable visual target |
| **12** | **Dual-Workspace Machine Validation** | Passes C# `CreatureRigCriteriaValidator.Validate()` AND Python `chimera_forge.checklists.validate_creature_asset_spec()` + Blind Grader `creature.json` rubric | Zero self-grading; enforces Invariant VI across both repos |

---

## 3. Continuous Slider Scaling Laws (Zero Hardcoded Branches)

When scaling any creature or weather-driven system via `SliderId`:
- **Allometric Scale ($s$ from `CreatureAllometricScale` `1148`):**
  - Bone lengths & radii scale linearly: $L = L_0 \cdot s$, $r = r_0 \cdot s$.
  - Mass scales cubically (conserving density): $M = M_0 \cdot s^3$.
  - Metabolic power scales by Kleiber's Law: $P_{\text{metabolic}} = P_0 \cdot (M / M_0)^{0.75} = P_0 \cdot s^{2.25}$.
  - Stride / tail-beat frequency scales inversely with root length: $f = f_0 \cdot s^{-0.5}$.
- **Tendon Elasticity ($e$ from `CreatureTendonElasticity` `1150`):**
  - Effective stiffness: $k_{\text{eff}} = k_0 / \max(0.1, e)$ (higher elasticity = softer spring stretch, lower stiffness).
  - Effective tear threshold scales conservatively with cross-sectional area $s^2$.
- **Decapitation Shear ($m$ from `CreatureDecapitationShearMultiplier` `1151`):**
  - Effective sever threshold: $\tau_{\text{eff}} = \tau_0 \cdot \max(0.05, m)$.
- **Weather-to-Ocean Waves (`1140–1144`):**
  - Driven directly from `AtmosphericWeatherEngine` (`WindVelocity`, `PressureHPa`, `PrecipitationRateMmHr`) using Beaufort/JONSWAP significant wave height $H_s = 0.0246 \cdot U_{10}^{1.24} \cdot F^{0.33} + 0.01 \cdot \Delta P$, finite-depth dispersion $\omega^2 = g k \tanh(k d)$, clamped Gerstner steepness $\sum Q_i A_i k_i \le 0.95$, and traveling KdV `sech²` rogue swells.

---

## 4. Machine-Enforced Gates

| Layer | Enforcement File / Tool | What It Blocks |
|---|---|---|
| **Project Chimera Core** | `src/Chimera.Core/Ecology/Anatomy/CreatureSkeletonRigSpec.cs` (`CreatureRigCriteriaValidator`) | Rejects cyclic bones, missing tendons, missing decapitation points, invalid asset IDs, zero mass |
| **Project Chimera Tests** | `src/Chimera.Tests/CreatureRigAndAnatomyCriteriaTests.cs` & `SpectralOceanWaveTests.cs` | Blocks PRs/commits if any catalog creature fails the 12 criteria or allocates GC bytes |
| **ChimeraForge Checklists** | `ChimeraForge/chimera_forge/checklists.py` (`validate_creature_asset_spec`, `validate_asset_manifest_labeling`, `validate_material_spec`, `validate_non_creature_voxel_grid`) | Blocks unlabelled, uncategorized, or anatomically incomplete creature exports, materials missing `single_voxel_break_shape`, and non-creature assets missing a material-mapped local voxel grid |
| **ChimeraForge Blind Grader** | `ChimeraForge/chimera_forge/grader.py` & `workspace/grader_rubrics/creature.json` | Rejects creature meshes missing bones, tendons, rigging sockets, decapitation points, or reference match |

---

## 5. Smooth-Mesh Fracture, Local Voxel Grids & Single-Voxel Break Shapes

Every non-creature item (`props`, `weapons`, `vessels`, `building_parts`, `flora`, `furniture`) and every `MaterialId` MUST obey the following fracture and representation contract:

1. **Corresponding Material-Mapped Local Voxel Grid (Non-Creatures):**
   - Every non-creature item MUST ship with a local voxel grid (`.vox` + `.microvoxel.json`) whose voxel slots map directly to the overlapping `MaterialId`s.
   - Voxels remain **hidden** during normal rendering; the item renders in its **smooth mesh form** at all times.
2. **Smooth-Mesh Preservation During Partial Destruction:**
   - Even when an item is half-destroyed or severed (e.g., a tree chopped in half), both the remaining rooted/attached portion and any large severed pieces MUST remain in their **smooth mesh form**—never reverting the whole item to blocky cubes.
3. **Multi-Voxel Detached Chunks (`>= 2` linked voxels):**
   - Any detached cluster of 2 or more linked voxels MUST undergo a fast, **non-self-intersecting remesh** (clean manifold surface / cap generation with zero self-intersecting faces) so the broken chunk reads as a solid smooth fragment.
4. **Single-Voxel Detached Bits (`1` voxel) — Material Break Shapes:**
   - Single-voxel detached debris MUST NOT render as a plain square block or trigger expensive per-voxel remeshing.
   - Instead, single-voxel debris swaps to the material's declared `single_voxel_break_shape` (e.g., `wood_chip` for wood/timber, `stone_chunk` for granite, `slate_flake` for slate, `crystal_splinter` for gems, `metal_shard` for metals, `leaf_cluster` for foliage, `soil_clod` / `clay_lump` / `sand_clump` for soils).
   - **Mandatory Material Requirement:** Every `MaterialId` (existing and future) MUST declare a valid `single_voxel_break_shape` (never `"box"`, `"cube"`, or `"square"`), enforced by `chimera_forge/checklists.py` (`validate_material_spec`) and `chimera_forge/geometry/voxel_debris.py`.
