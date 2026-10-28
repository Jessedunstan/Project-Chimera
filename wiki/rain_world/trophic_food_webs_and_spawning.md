# Autonomous Off-Screen Food Webs, Trophic Energy & Lineage
**Project Chimera — Living Architectural Sub-Wiki (`wiki/rain_world/`)**  
**System Owner:** `rainworld-ecosystem`  
**Reference Sources:** Rain World C# Engine Decompilation (`World.cs`, `AbstractCreature.cs`, `Lineage.cs`, `OverWorld.cs`)

---

## 1. Executive Summary: Off-Screen Macro Simulation

In Rain World, only a fraction of the world is rendered on screen at any moment. However, creatures outside the player's active room continue to exist as **`AbstractCreature`** instances:
- They move across a topological graph of connected rooms and subterranean conduits.
- They consume local room biomass, hunt prey, and deplete resource swarms.
- They suffer starvation when carrying capacity is exceeded.
- When an abstract creature dies, its lineage slot deterministically rolls for replacement by stronger or mutated descendants.

In Project Chimera, this architecture forms our **Macro-Ecological Engine**, operating at 1 Hz on worker threads with zero heap allocations in inner simulation loops.

---

## 2. Five-Tier Trophic Energy Flow

Chimera's ecological food web models 5 discrete trophic tiers with Lindeman energy transfer efficiency:

```mermaid
flowchart TD
    Tier0["Tier 0: Primary Producers\n(Voxel Flora, Fungal Moss, Bioluminescent Spores)"]
    Tier1["Tier 1: Primary Consumers\n(Batflies, Lantern Mice, Herbivores)"]
    Tier2["Tier 2: Secondary Consumers\n(Green/Pink Lizards, Squidcadas)"]
    Tier3["Tier 3: Apex Predators\n(Red Lizards, Vultures, King Vultures)"]
    Tier4["Tier 4: Scavengers & Detritivores\n(Scavenger Tribes, Trash Worms)"]

    Tier0 -->|Harvest Biomass\nη = 0.10| Tier1
    Tier1 -->|Harvest Biomass\nη = 0.10| Tier2
    Tier2 -->|Harvest Biomass\nη = 0.10| Tier3
    Tier1 -.->|Carrion & Scraps| Tier4
    Tier2 -.->|Carrion & Scraps| Tier4
    Tier3 -.->|Corpses & Bones| Tier4
    Tier4 -.->|Nutrient Recycling| Tier0
```

### 1. Primary Producer Logistic Regrowth:
$$\frac{dB_0}{dt} = r \cdot B_0 \left(1 - \frac{B_0}{K}\right) \cdot (1 - S_{scarcity})$$
Where $r$ is basal growth rate, $K$ is carrying capacity, and $S_{scarcity}$ is the seasonal scarcity slider.

### 2. Lindeman Trophic Transfer ($\eta = 0.10$):
When a predator consumes prey biomass $B_{prey}$, only $10\%$ is converted into predator biomass $B_{predator}$, with $90\%$ lost to metabolic heat and waste:
$$\Delta B_{predator} = B_{prey} \times \eta$$

### 3. Kleiber's Law Allometric Metabolic Scaling:
Metabolic caloric demand scales with body mass to the 3/4 power:
$$\text{BurnRate} = P_0 \cdot (M_{\text{creature}})^{0.75}$$

---

## 3. Lineage Evolution Engine

Rain World features a persistent lineage system: killing a dangerous predator in a specific den does not mean the region remains safe permanently. Instead, dens maintain a lineage evolution chain:

$$\text{LineageReplacement} \sim \text{Categorical}(\{ C_k, P_k \})$$

### Canonical Lineage Chain Example:
```mermaid
stateDiagram-v2
    [*] --> GreenLizard: Initial Spawn
    GreenLizard --> PinkLizard: On Death (p = 0.20)
    GreenLizard --> GreenLizard: On Death (p = 0.80)
    PinkLizard --> BlueLizard: On Death (p = 0.15)
    BlueLizard --> RedLizard: On Death (p = 0.05, Apex)
```

In Chimera, lineage transitions are registered as unmanaged transition records:
```csharp
public readonly record struct LineageTransition(
    byte PredecessorSpecies,
    byte SuccessorSpecies,
    float TransitionProbability);
```
When an off-screen creature starves or is killed in combat, its home territory rolls against the transition table, spawning an evolved successor into the world graph.
