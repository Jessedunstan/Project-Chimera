# Project Chimera — Rain World Autonomous Ecosystem Specification
*Isolated Staging Sandbox (`src/Staging/RainWorldEcology/`)*

## 1. Executive Summary & Design Vision

This specification details the deep ecological simulation architecture for Project Chimera, directly inspired by **Rain World** (Videocult, 2017). Project Chimera integrates this paradigm into its destructible 3D voxel sandbox, adhering to the 4 unbreakable invariants:
1. **Zero Godot references in Core:** Pure C# (.NET 8.0) implementation.
2. **Discrete 60 Hz micro-ticks:** Strict discrete tick stepping (`ulong microTickIndex`), no variable floating-point `deltaTime`.
3. **Zero steady-state heap allocations:** Contiguous memory buffers, unmanaged structs, fixed-size arrays (`fixed float`), and `Span<T>` manipulation in inner simulation loops.
4. **Lock-free publication:** Visual presentation consumes simulation snapshots solely via `DoubleBufferedSnapshot<T>`.

---

## 2. Six Core Simulation Pillars

```mermaid
flowchart TD
    subgraph MacroOffscreen ["1. Autonomous Off-Screen Food Web"]
        RoomGraph["Room Graph & Topology"]
        TrophicNodes["5-Tier Trophic Biomass"]
        Lineage["Lineage Evolution Engine"]
    end

    subgraph MicroRealized ["2. 60 Hz Dynamic Creature Behavior"]
        Memory["Unmanaged Fear/Aggression Matrix"]
        Territory["Territory Scent Grid"]
        Steering["Zero-Alloc Voxel Pathfinder Steering"]
    end

    subgraph EnvironmentalCycle ["3. Diluvian Hazard & Shelter"]
        Barometric["Barometric Pressure & Tremors"]
        LethalRain["Lethal Hydraulic Downpour (>15kN)"]
        ShelterDens["Hydraulic Sealed Dens & Food Pips"]
    end

    RoomGraph --> TrophicNodes
    TrophicNodes --> Lineage
    TrophicNodes -.->|Realization Boundary| MicroRealized
    MicroRealized --> Steering
    Memory --> Steering
    Territory --> Steering
    EnvironmentalCycle -->|Precycle Warning / Evacuate| MicroRealized
    MicroRealized -->|Flee to Den| ShelterDens
```

---

### Pillar 1: Autonomous Off-Screen Food Webs
In Rain World, creatures live, hunt, reproduce, and migrate even when off-screen.
- **Topological Room Graph:** World rooms and subterranean conduits are modeled as connected nodes.
- **Migration Probability Vectors:** Creatures migrate between adjacent rooms based on room preference weights (`Forbidden` = 0.0, `Avoid` = 0.1, `Neutral` = 1.0, `Like` = 3.0, `Stay` = 10.0) and food density.
- **Trophic Energy Transfer:** Lindeman efficiency ($\eta = 0.10$) governs energy conversion from consumed prey biomass into predator biomass.
- **Starvation Culling & Lineage Evolution:** If a creature starves or is killed off-screen, its den lineage rolls a deterministic transition to an evolutionary descendant or variant (e.g. Green Lizard $\rightarrow$ Pink Lizard $\rightarrow$ Red Lizard).

---

### Pillar 2: Dynamic Trophic Biomass
Ecological biomass is balanced across 5 canonical trophic tiers:
1. **Primary Producers (Tier 0):** Voxel foliage, fungal colonies, bioluminescent moss. Regrow according to solar/geothermal constants:
   $$\frac{dB_0}{dt} = r \cdot B_0 \left(1 - \frac{B_0}{K}\right) - C_1$$
2. **Primary Consumers (Tier 1):** Batflies, lantern mice, slugcats, herbivorous mollusks.
3. **Secondary Consumers (Tier 2):** Lizards (Green, Pink, Blue), squidcadas, dropwigs.
4. **Apex Predators (Tier 3):** Red Lizards, Vultures, King Vultures, Leviathans.
5. **Scavengers & Detritivores (Tier 4):** Scavenger tribes, trash worms, spore centipedes.

**Allometric Scaling (Kleiber's Law):**
Metabolic energy consumption scales with body mass to the 3/4 power:
$$P_{metabolic} = P_0 \cdot \left(\frac{M}{M_0}\right)^{0.75}$$

---

### Pillar 3: Persistent Fear/Aggression Memory Vectors
Creatures track individual and species-level relationships using unmanaged memory buffers (`UnmanagedCreatureMemory`):
- **Fixed Memory Capacity:** Each creature maintains up to 16 recent entity memories in a flat unmanaged struct (zero heap allocations).
- **Fear Modulation:**
  $$\text{Fear}(t) = \text{BaseFear} \times \left(\frac{M_{\text{threat}}}{M_{\text{self}}}\right) \times (1.0 - \text{HealthRatio}) + \text{Trauma}$$
- **Aggression Modulation:**
  $$\text{Aggression}(t) = \text{BaseAggression} \times \left(\frac{M_{\text{self}}}{M_{\text{target}}}\right) \times (1.0 + \text{Hunger}) - \text{Fear}(t)$$
- **Memory Decay:** Traumatic threats decay exponentially over time toward baseline instincts:
  $$\Delta \text{Memory}(t) = \text{Memory}(0) \cdot e^{-\lambda t}$$

---

### Pillar 4: Territorial Dynamics & Scent Grids
- **Voxel Scent Cells:** Spatial markers stored in a flat 3D unmanaged buffer `TerritoryCell` storing `OwnerEntityId`, `ScentStrength` (0.0 to 1.0), and `LastMarkedMicroTick`.
- **Territory Patrolling:** Alpha predators periodically mark boundaries with pheromones while patrolling.
- **Dispute Resolution:** Intruders detect scent gradients. If intruder aggression exceeds territory owner strength, a contest occurs; otherwise, intruder backs off (`StayOutOfWay`).

---

### Pillar 5: Shelter Den Hibernation & Food Pip Quota
- **Food Pip Thresholds:** To survive hibernation, a creature requires a minimum caloric quota:
  $$\text{PipsSatisfied} = \frac{\text{CaloricIntake}}{\text{CaloricPerPip}} \ge \text{MinSurvivePips}$$
- **Starvation Hibernation:** If $\text{PipsSatisfied} < \text{MinSurvivePips}$, creature enters starvation mode: maximum speed reduced by 30%, health capped at 50%, and must reach full pips in the next cycle or perish.
- **Dormancy Lock:** When den hydraulic blast doors seal, occupants enter `InShelter` state, immune to exterior environmental pressure.

---

### Pillar 6: Diluvian Rain Hazard Cycles
- **Cycle Timing:** 10-minute deterministic cycle ($600\text{ s} = 36,000\text{ micro-ticks}$ at 60 Hz).
- **Hazard Progression:**
  1. `Calm` ($0\% \text{ to } 70\%$): Standard ecosystem foraging.
  2. `PrecycleTremor` ($70\% \text{ to } 85\%$): Low-frequency seismic tremors ($0.0 \to 0.4$), barometric pressure drops.
  3. `WaterAccumulation` ($85\% \text{ to } 95\%$): Drizzle begins, surface water accumulates, creatures enter emergency `ShelterSeeking`.
  4. `LethalDownpour` ($95\% \text{ to } 100\%$): Terminal kinetic rain. Hydraulic crushing force $> 15,000\text{ N}$ applied to all exposed voxels.
  5. `ShelterHibernation`: Blast doors sealed shut.
