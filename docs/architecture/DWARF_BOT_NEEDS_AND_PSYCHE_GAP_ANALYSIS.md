# Dwarven SimBot Physical Needs, Psyche, Sensory & Social Gap Analysis (DF × RimWorld × Chimera.Core)

> **Purpose:** Exhaustive cross-reference between **Dwarf Fortress**, **RimWorld**, and **`Chimera.Core`** (`docs/architecture/causal_lattice.json` — 205 nodes) defining every physical prop, invisible circadian/homeostatic drive, sensory pain/heat/pressure transducer, social relationship link, and mortality-selection loop required for a self-sustaining Dwarven SimBot ecosystem.

---

## 1. Current State Summary (From `causal_lattice.json` & `Chimera.Core`)
- **Total Causal Lattice Nodes:** `205` (`40` Wired & Running, `6` Wired Partial, `67` Core Unwired, `70` Staged R&D, `11` DF Missing, `11` RimWorld Missing).
- **What Already Exists in `Chimera.Core`:**
  - `BrainBubbleClosedLoopEngine.cs`: 0-GC homeostatic loop (`Hunger01`, `Fatigue01`, `Fear01`, `EmpathyDistress01`, `CuriosityDrive01`, `Discomfort01`, `Pain01`, `RitualNeed01`), satiation-gated Dopamine, `ContinuousMoodModel`, `TriadicInnerSenate`.
  - `PawnNeedTracker.cs` / `NeedDef.cs`: RimWorld `Food`, `Rest`, `Joy`, `Comfort`, `Beauty`, `Outdoors`, `RoomSize`, `RecreationKind` tolerance.
  - `DwarfGenome.cs` & `TraitPsychologyProfile.cs`: 52-byte heritable genome + Big-5/trait flags.
  - `PawnSensoryPerception.cs`: 64-bit `EpistemicBelief` bitmask & trust-weighted belief propagation (`Wired Partial`).

---

## 2. Exhaustive DF × RimWorld × Chimera Physical & Invisible Needs Matrix

### A. Physical World Props & Stations Required for Bots
| # | Physical Prop / Station | DF / RimWorld Equivalent | Required Chimera Behaviour | Status |
|---|---|---|---|---|
| **P1** | **Physical Beds (Wood/Stone)** | DF Bed / RimWorld Bed | Bots with `WantSleep01` or Night circadian phase path to an assigned/vacant bed; sleeping in a bed restores `Rest` 2.5× faster than floor-collapse and grants `SleptInBed` / `SleptOnGround` mood delta. | **Wiring Now (`M3`)** |
| **P2** | **Dining Table, Chair & Stockpile Meals/Ale** | DF Dining Hall + Booze / RimWorld Table + Paste | Eating at a table avoids `AteWithoutTable` mood penalty; Dwarven Ale satisfies `Chemical`/`Social` recreation + `NeedToDrink`. | `Core Unwired` |
| **P3** | **Hearth / Brazier / Room HVAC** | DF Hearth / RimWorld Heater & Cooler | Ambient thermal field (`DegreesUrist`); prevents hypothermia (`ThermoStress01`) and provides `WarmByFire` mood buff. | **Heat/Pressure Senses Wiring Now (`M3`)** |
| **P4** | **Tavern / Temple / Guildhall Zones** | DF Meeting Zones / RimWorld Rec Room | Social & Ritual gathering anchors; satisfies `RitualNeed01` and `RecreationKind.Social`/`Music`. | `DF Missing` (`df_miss_taverns_temples`) |
| **P5** | **Hospital Bed, Splints, Sutures & Crutches** | DF Hospital / RimWorld Medical Bed | Treats `Pain01`, bleeding, and infection (`rw_miss_hediff_infection`); wounded bots seek medical beds (`WantHeal01`). | `DF/RW Missing` |
| **P6** | **Nested Stockpiles, Bins & Barrels** | DF `p`/`q` Stockpiles / RimWorld Zones | Physical storage for harvested food, ore, timber, and tools. | `DF/RW Missing` |
| **P7** | **Workbenches & Conditional Work Orders** | DF Manager (`j-m`) / RimWorld Bills | Bots haul inputs and craft beds/meals/weapons based on `1-4` work priorities. | `DF/RW Missing` |
| **P8** | **Wells, Cisterns & Water Filtration** | DF Well / RimWorld Clean Water | Clean drinking water when ale runs dry; avoids contaminated water sickness. | `DF Missing` (`df_miss_aquifers_wells`) |

### B. Invisible Internal Drives, Circadian Rhythms & Senses
| # | Invisible System | DF / RimWorld Equivalent | Required Chimera Behaviour | Status |
|---|---|---|---|---|
| **I1** | **Circadian 24h Day/Night & Sleep Drive** | RimWorld 24h Schedule / DF Drowsiness | `TimeOfDay01` (`0..1`) increases `WantSleep01` at night (`nightFactor`), driving bots to seek a physical bed before exhaustion collapse. | **Wiring Now (`M3`)** |
| **I2** | **Somatic Heat & Pressure Nociception** | DF Tissue Burns & Crushing / RimWorld Hypo/Hyperthermia | Bots sense real ambient temperature (`ThermoStress01` from magma/fire/blizzard) and mechanical pressure (`TouchPain01` from blast overpressure, cave-in crush, or high-speed collision), take real HP damage, and flee/recoil from painful stimuli. | **Wiring Now (`M3`)** |
| **I3** | **Mortality & Non-Heritable Temperament Selection** | RimWorld Colonist Death / Evolutionary Pruning | Bots can take fatal damage and die (`IsAlive == false`, `DeathTick`). **Critical Rule:** Deceased bots' temperaments/tendencies are marked as **failed** via Counterfactual Attribution and **never** passed on to replacement bots. | **Wiring Now (`M4`)** |
| **I4** | **Eyelid Blink & Sensory Gating** | DF Eyelid Anatomy | Protects eyes from dust/spores; `SightThreat01` & `SightPeerDistress01` gated through real LOS/cone. | `DF Missing` (`df_miss_eyelid_blink`) |
| **I5** | **Strange Moods & Catharsis** | DF Fey/Secretive/Fell Moods / RimWorld Mental Breaks | Extreme sustained low `Mood01` triggers catharsis or strange mood artifact crafting. | `DF Missing` (`df_miss_strange_moods`) |

### C. Social Relationships & Player-Bot Affect Loop
| # | Relationship System | DF / RimWorld Equivalent | Required Chimera Behaviour | Status |
|---|---|---|---|---|
| **S1** | **Bot↔Bot & Bot↔Player Affinity Matrix** | DF Relationships / RimWorld Opinion (`-100..+100`) | Symmetric/asymmetric opinion scores updated by proximity chat, shared meals, rescuing downed peers (`WantBondHelp01`), or friendly-fire/player neglect. | **Wiring Now (`M3`)** |
| **S2** | **Peer Distress Empathy & Rescue** | DF Tantrum/Comfort / RimWorld Rescue | Seeing an injured/burning peer (`SightPeerDistress01`) spikes `EmpathyDistress01` (weighted by `traits.Empathy`) and triggers `WantBondHelp01`. | **Wiring Now (`M3`)** |
| **S3** | **Player-Bot Trust & Command Compliance** | RimWorld Inspiration / DF Noble Respect | Player actions (building beds, healing, feeding, or blasting near bots) shift bot→player opinion, affecting mood and morale. | **Wiring Now (`M3`)** |

---

## 3. Sustainable Closed-Loop Architecture
1. **Sensory Membrane (`SensoryMembraneInput`)** → reads real `VoxelWorld` hazards (heat, fluid, blast pressure, darkness/night, nearby bed, peer distress, player proximity).
2. **Brain Bubble (`BrainBubbleClosedLoopEngine`)** → updates homeostatic drives, `Want*` sliders, `ContinuousMoodModel`, and `TriadicInnerSenate`.
3. **Embodied Action & Physical World** → bots move to beds at night, flee heat/pressure hazards, take real damage/die if overwhelmed, and exchange social opinion with peers & player.
4. **Lattice Heatmap & Counterfactual Attribution (`localhost:7777/lattice`)** → every active neuron glows **Red** (`1.0`) → fades through **Purple/Blue** → turns **White** after `10s` of inactivity; deaths emit counterfactual failure records and steer replacement genomes away from failed temperaments.
