---
title: "Autonomous Ecosystem, Food Webs & Rain Hazard Cycles"
category: "simulation"
status: "stable"
last_updated: "2026-10-27"
owner_role: "rainworld-ecosystem"
source_files:
  - "src/Chimera.Core/Ecology/Realization/EcologyRealizer.cs"
  - "src/Chimera.Core/Ecology/Realization/ShelterEvacuationController.cs"
  - "src/Chimera.Core/Navigation/ZeroAllocPathfinderSteering.cs"
  - "src/Chimera.Core/Navigation/VoxelPathfinder.cs"
  - "src/Chimera.Core/Ecology/Cycle/EnvironmentalHazardCycle.cs"
  - "src/Chimera.Core/Ecology/FoodWeb/FoodWebEcosystem.cs"
  - "src/Chimera.Core/Ecology/Behavior/FearAggressionEvaluator.cs"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
  - "wiki/simulation/voxels_and_kinematics.md"
---

# Autonomous Ecosystem, Food Webs & Rain Hazard Cycles (Rain World Layer)

[Wiki Home](../README.md) > Simulation > Ecology & Food Webs

---

## 1. Overview & Rain World Lineage

Inspired by **Rain World**, Project Chimera features an autonomous, persistent ecosystem that functions both on-screen (3D realized kinematic agents) and off-screen (macro-ecological food web nodes):
- **Trophic Biomass Dynamics:** Producers, Primary Consumers, Secondary Consumers, and Apex Predators with dynamic carrying capacities.
- **Continuous Fear & Aggression:** Dynamic relationship matrix where creatures remember past violence, evaluate relative size ratios, and adapt hunting vs fleeing instincts.
- **Environmental Hazard Cycles (The Rain):** A recurring environmental cycle of increasing tremors, flood accumulation, and catastrophic lethal downpours that force all creatures to seek secure shelter dens.

---

## 2. Rain Hazard Cycle State Machine

The cycle duration is parameterized (default $600\text{ seconds} = 10\text{ minutes}$) and steps deterministically:

```mermaid
stateDiagram-v2
    [*] --> Calm: Cycle Start
    Calm --> PrecycleTremor: Time > 70% (Visual/Audio Tremor Warnings)
    PrecycleTremor --> WaterAccumulation: Time > 85% (Surface Floods, Drizzle)
    WaterAccumulation --> LethalDownpour: Time > 95% (Crushing Rain > 15,000 N)
    LethalDownpour --> HibernationLockdown: Shelters Sealed & Locked
    HibernationLockdown --> Calm: New Cycle Reset
```

### Hazard Phases & Mechanical Consequences
| Phase Enum | % of Cycle | Creature Behavior | Physical Impact |
|---|---|---|---|
| `Calm` | $0\%\text{ to }70\%$ | Standard foraging, hunting, territory patrols | Normal physics |
| `PrecycleTremor` | $70\%\text{ to }85\%$ | Unease, grazing creatures stop, heading toward shelters | Screen rumble, audio cues |
| `WaterAccumulation` | $85\%\text{ to }95\%$ | Urgent shelter-seeking (`ShelterSeeking`) | Low-lying areas submerge; swim mechanics active |
| `LethalDownpour` | $95\%\text{ to }100\%$ | Panic; any creature outside shelter dies | Crush force $>15,000\text{ N}$; terrain flooding |
| `HibernationLockdown` | Post-Cycle | `InShelter`; doors sealed shut | Dens airtight; early exit forbidden |

---

## 3. Realized Creature Behavior (`EcologyRealizer.cs`)

On-screen creatures evaluate nearby entities and the environmental hazard cycle every tick at 60 Hz:

```mermaid
flowchart TD
    Start["Tick Creature Agent"] --> HazardCheck{"IsShelterSeekingPhase?"}
    HazardCheck -->|Yes| SeekShelter["State = ShelterSeeking\n(Pathfind to closest ShelterDen)"]
    HazardCheck -->|No| HungerCheck{"Hunger > Threshold?"}
    
    HungerCheck -->|Yes| EvaluatePrey["Find closest lower-trophic creature\nFearAggressionEvaluator(Mass, Fear, Aggression)"]
    EvaluatePrey --> HuntState["State = Hunting\n(Pursue prey with kinematic steering)"]
    
    HungerCheck -->|No| PredatorCheck{"Apex Predator nearby?"}
    PredatorCheck -->|Yes| FleeState["State = Fleeing\n(Direct kinematic repulsion)"]
    PredatorCheck -->|No| IdleState["State = Idle\n(Territory patrol / wandering)"]
```

### Continuous Fear/Aggression Formula:
$$\text{AggressionScore} = \text{BaseAggression} \times \left(\frac{M_{\text{self}}}{M_{\text{target}}}\right) \times (1.0 - \text{Fear}) \times (1.0 + \text{Hunger})$$

When $\text{AggressionScore} < 0.8$, the creature transitions to `Fleeing`; when $> 1.2$, it commits to `Hunting`.

---

## 4. Shelter Den Management (`ShelterEvacuationController.cs`)

Shelter Dens (e.g. `DEN_SURFACE_ALPHA`) act as reinforced bunkers:
- **Capacity Limits:** Maximum occupants tracked per den.
- **Safe Zone Sealing:** Automatically seals entrance doors when `hazardCycle.SheltersLocked` is triggered.
- **Crush Protection:** Shielded from the lethal $>15,000\text{ N}$ hydraulic rain forces.

---

## 5. Staged Deep Ecosystem Architecture (`src/Staging/RainWorldEcology/`)

Developed in an isolated staging sandbox adhering to zero-allocation DoD rules and discrete 60Hz determinism:

### 5.1 Unmanaged Memory & Dynamic Relationships
- **`UnmanagedCreatureMemory`**: Fixed-buffer unmanaged struct (`fixed ulong EntityIds[16]`, `fixed float FearScores[16]`, `fixed float AggressionScores[16]`). Zero GC allocations in inner loops; LRU eviction on saturation; exponential temporal decay.
- **`UnmanagedRelationshipMatrix`**: Contiguous 2D table (`UnmanagedRelationshipRecord[16 * 16]`) providing $O(1)$ relationship lookups and allometric mass-scaled dynamic threat responses.

### 5.2 3D Territorial Dynamics
- **`TerritoryGrid` & `TerritoryCell`**: Flat 3D spatial scent grid tracking pheromone deposition, rival takeovers, and discrete decay.

### 5.3 Autonomous Off-Screen Food Web
- **`AutonomousOffscreenEcosystem` & `TrophicBiomassRegister`**: Room adjacency graph, Lindeman energy transfer cascades, logistic growth for producers, starvation culling, and deterministic lineage replacement upon creature elimination.

### 5.4 Zero-Allocation Voxel Navigation (`ZeroAllocPathfinderSteering.cs`)
- **`ZeroAllocPathfinderSteering`**: Integrated directly into `Chimera.Core.Navigation`. Bridges realized agents and `EcologyRealizer` directly to `VoxelPathfinder` using pre-allocated waypoint buffers and horizontal distance thresholds. Enables hunting, fleeing, and evacuation behaviors to steer through multi-point 3D paths around obstacles and navigate up 1-block steps with zero steady-state heap allocations.

### 5.5 Diluvian Hazard & Shelter Refuge
- **`DiluvianRainHazardEngine`**: Full barometric pressure drop, micro-seismic tremor intensity, flood water accumulation, and $>15,000\text{ N}$ hydraulic crush force with solid voxel ceiling occlusion checks.
- **`ShelterDenRefugeController`**: Hydraulic blast door sealing, distance-based entry admission, and food pip hibernation verification (evaluating full pips, starvation penalty, double-starvation demise, and lockout).

---

## 6. Dedicated Rain World Sub-Wiki

For an exhaustive architectural deep-dive into Rain World creature anatomy, 3D Verlet ragdoll kinematics, continuous slider math, allometric power laws, and 3D voxel presentation, visit the dedicated sub-wiki:
👉 [**Rain World Autonomous Ecosystem Sub-Wiki Hub (`wiki/rain_world/README.md`)**](../rain_world/README.md)
- [Creature Anatomy & Physical Ragdolls](../rain_world/creature_anatomy_and_physics.md)
- [Dynamic AI, Relationship Matrices & Unmanaged Memory](../rain_world/dynamic_ai_and_relationship_matrices.md)
- [Trophic Food Webs, Energy & Lineage](../rain_world/trophic_food_webs_and_spawning.md)
- [3D Voxel Adaptation & Compound Presentation](../rain_world/3d_voxel_adaptation_and_presentation.md)
- [Universal Slider Mapping & Chimera Core](../rain_world/slider_mapping_and_chimera_core.md)
