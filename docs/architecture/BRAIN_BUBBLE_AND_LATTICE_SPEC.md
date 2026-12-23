# Project Chimera — Brain-Bubble Causal Lattice & Closed-Loop Architecture

> **Status:** Authoritative Specification (Pillar 9) | **Target UI:** `tools/Chimera.Observatory` (live) + static JSON `docs/architecture/causal_lattice.json`

---

## 1. The Stretchy Brain Bubble & Sensory Membrane Invariant

Every individual dwarf/NPC mind is modeled as a **closed internal manifold ("Brain Bubble")** separated from the external world by an explicit **Sensory Membrane**:

1. **Zero Telepathic Bypass:** No external world node (`VoxelWorld`, `DfThermodynamicsEngine`, `SocialInteractionSimulator`, `Threat`) may directly mutate an internal drive, thought, or dopamine level. Every external-to-internal edge **must** pass through a `sensory_membrane` transducer:
   - `sense_sight` (light, beauty, threats, peers, Gore/corpses, foveal cone)
   - `sense_sound` (acoustics, speech, screams, seismic/cave-in rumble)
   - `sense_touch_pain` (nociception, kinetic impact, wetness, bed/chair comfort)
   - `sense_taste_smell` (food palatability, miasma, alcohol, smoke/spores)
   - `sense_thermo_atmo` (ambient Kelvin, wind chill, oxygen/CO2/spore inhalation)
   - `sense_interoception` (internal caloric deficit, fatigue, blood volume, toxicity)

2. **Genetic Root Control (`DwarfGenome` + `TraitPsychologyProfile`):**
   - Offspring inherit deterministic parent-recombined floats via `DwarfGenome` meiosis + pleiotropic coupling (`PainSensitivity`, `MetabolicRate`, `CaloricEfficiency`, `ThermalToleranceWidth`, `SocialMimicryDrive`, `ConformityWeight`, `TeachingWillingness`, `TeachingJoyBonus`, plus extended temperament traits `Empathy`, `DopamineSensitivity`, `Neuroticism`, `Curiosity`).
   - Genes parameterize **baselines, decay rates, gain slopes, and break thresholds**—never hardcoded personality switches.

---

## 2. Closed-Loop Drive, Want & Dopamine Satiation Law

Every internal behavioral loop follows the **Satiation-Gated Dopamine Law**:

$$\text{Depletion} \rightarrow \text{Homeostatic Signal} \rightarrow \text{Want}_k \in [0,1] \rightarrow \text{Action} \rightarrow \text{Goal Satisfied} \rightarrow \Delta \text{Dopamine}_k$$

$$\Delta \text{Dopamine}_k = k_{\text{gene,dopamine}} \cdot \text{Want}_k \cdot \text{Satisfaction}_k \cdot (1 - \text{Tolerance}_k)$$

- **Anti-Exploit Invariant:** When $\text{Want}_k \rightarrow 0$, $\Delta \text{Dopamine}_k \rightarrow 0$. An NPC cannot farm infinite dopamine by repeating an already-satiated action (e.g., binge-eating when full), and completing the goal immediately drops $\text{Want}_k$.

### Canonical Internal Brain Loops

| Loop ID | Homeostatic / Cognitive Driver | Want / Goal Node | External Action / Resolution | Reward / Feedback Edge | Gene Modulators |
|---|---|---|---|---|---|
| `loop_hunger` | `Exertion` + `MetabolicRate` → `CaloricDeficit` → `Hunger` | `want_eat` | `PawnJobDriver3D` (forage/eat) | `FoodSaturation` ↑ → `want_eat` ↓ + `dopamine` | `MetabolicRate`, `CaloricEfficiency`, `DopamineSensitivity` |
| `loop_rest` | `AwakeDuration` + `Exertion` → `Fatigue` | `want_sleep` | `PawnJobDriver3D` (seek bed) | `RestEnergy` ↑ → `want_sleep` ↓ + `dopamine` | `MetabolicRate` |
| `loop_safety` | `sense_sight`/`sense_sound` (threat/cave-in) → `Fear` | `want_safety` | `Flee / Take Cover / Fight` | `ThreatCleared` → `want_safety` ↓ + `dopamine` (relief) | `Neuroticism`, `PainSensitivity` |
| `loop_social_empathy` | `sense_sight`/`sense_sound` (peer distress/loneliness) → `Empathy` | `want_bond_help` | `SocialInteraction` / `Rescue` / `Teach` | `SocialAffinity` ↑ → `want_bond_help` ↓ + `dopamine` | `Empathy`, `SocialMimicryDrive`, `TeachingJoyBonus`, `ConformityWeight` |
| `loop_curiosity` | `ActiveInferenceCuriosityEngine` (prediction error) | `want_explore` | `Explore / Inspect / Experiment` | `UncertaintyReduced` → `want_explore` ↓ + `dopamine` | `Curiosity`, `DopamineSensitivity` |
| `loop_comfort_beauty` | `sense_touch_pain` + `sense_sight` (room/enclosure) | `want_comfort` | `SeekShelter / Decorate / Sit` | `SpatialComfort` ↑ → `want_comfort` ↓ + `dopamine` | `ThermalToleranceWidth`, `ConformityWeight` |
| `loop_faith_meaning` | `IdeoligionDogmaAndRituals` + `Trauma` | `want_ritual` | `Pray / Ritual / Sacrifice` | `FaithPowerReservoir` ↑ + `Catharsis` → `dopamine` | `ConformityWeight`, `Neuroticism` |
| `loop_pain_survival` | `DfBodyPartAnatomy` damage → `sense_touch_pain` → `Pain` | `want_heal` | `SeekMed / Rest / Flee` | `BleedStopped / TissueHealed` → `want_heal` ↓ | `PainSensitivity` |

---

## 3. Color-Coded Status & External Grouping Taxonomy

- **6 Status Categories (Left Resizable Inventory):**
  1. `wired_running` (`#22c55e` Green): Live in `Chimera.Core` and consumed in `Chimera.Presentation.Godot`.
  2. `wired_partial` (`#38bdf8` Cyan/Blue): Live in Core & Presentation, but missing depth/polish or edge wiring.
  3. `core_unwired` (`#f59e0b` Amber): Built in `Chimera.Core` with 0 Godot-reachable refs (`UNFINISHED_WORK_TRACKER.md`).
  4. `staged_rd` (`#a855f7` Purple): Prototyped in `src/Staging/`, not yet graduated to `Chimera.Core`.
  5. `df_missing` (`#fb923c` Orange): Dwarf Fortress simulation depth not yet implemented.
  6. `rimworld_missing` (`#f43f5e` Rose/Red): RimWorld simulation depth not yet implemented.

- **6 External Filter Groups (Right Lattice Outer Ring):**
  1. `voxel_physics` (Terrain, Hydrology, Thermodynamics, Structural, Vehicles)
  2. `anatomy_medical` (Tissues, Organs, Pharmacokinetics, Wounds, Prosthetics)
  3. `social_culture` (Social Web, Faith, History, Diplomacy, Crime/Law)
  4. `economy_work` (Blueprints, Hauling, Crafting, Enterprises, Logistics)
  5. `ecology_fauna` (Food Web, Beasts, Flora, Climate, Hazards)
  6. `df_rimworld_missing` (Candidate unbuilt systems from DF & RimWorld)

---

## 4. Automated Phase-Boundary Quality Cadence

To preserve quality without wasting tokens on every micro-step:
- **Phase Start:** Run `gap-analysis` + `/goal` anti-sandbagging check against `PROJECT_GOALS_AND_TODO.md`.
- **During Phase:** Build Path B first-principles code in `Chimera.Core` + Presentation + tests; keep chats capped at **~5 turns** with `HANDOFF_STATE.md`.
- **Phase Boundary (Automated Gate):** Run `scripts/verify_all.ps1` (which includes `scripts/audit_causal_lattice.ps1`), `/bullshit` audit, and a **2–3 seat Read-Only Tribunal** (`EnableWriteTools: false`). Never advance to the next phase while any gate fails.
