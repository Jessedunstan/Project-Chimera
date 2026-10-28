# Dynamic AI, Relationship Matrices & Unmanaged Memory
**Project Chimera — Living Architectural Sub-Wiki (`wiki/rain_world/`)**  
**System Owner:** `rainworld-ecosystem`  
**Reference Sources:** Rain World C# Engine Decompilation (`CreatureTemplate.Relationship`, `StaticWorld.cs`, `RelationshipTracker.cs`, `SocialMemory.cs`)

---

## 1. Executive Summary & Philosophy

In conventional sandbox AI, non-player entities use monolithic, hardcoded behavior states (e.g. "always attack player on sight", "flee if health < 20%"). 

In Rain World, creature behavior emerges from **continuous, multi-layered relationship evaluations**:
1. **Species-Level Static Baseline:** How Species A instinctively views Species B in the wild.
2. **Dynamic Situational Modulators:** Real-time variables (relative mass ratios, health vulnerability, hunger drive, weapon possession).
3. **Individual Persistent Memory:** Creature memory of specific entities based on past trauma or aid.
4. **Community Sympathy / Global Reputation:** Regional faction sentiment across entire tribes (e.g. Scavenger culture).

---

## 2. Species-Level Relationship Types

Every creature evaluates surrounding species via a pairwise relationship structure $\langle \text{Type}, \text{Intensity} \rangle$:

| Relationship Type | Intensity Range ($I$) | Mechanical Behavior |
|---|---|---|
| **`Ignores`** | $0.0$ | Moves past target without targeting or steering deviation. |
| **`Eats`** | $0.1 \text{ to } 1.0$ | Predatory tracking; pathfinds to prey and attempts bite/consumption. |
| **`Attacks`** | $0.1 \text{ to } 1.0$ | Territorial defense or competitive aggression without nutritional consumption. |
| **`Afraid`** | $0.1 \text{ to } 1.0$ | Avoidance / panic; pathfinding maximizes Euclidean distance or seeks shelter/nooks. |
| **`StayOutOfWay`** | $0.1 \text{ to } 0.5$ | Yields right-of-way in tight corridors or terrain bottlenecks. |
| **`Antagonizes`** | $0.2 \text{ to } 0.8$ | Harassment, non-lethal posturing, stone throwing, hiss warnings. |
| **`PlaysWith`** | $0.1 \text{ to } 0.6$ | Non-lethal interaction, social bonding, following behavior. |

---

## 3. Dynamic Intent Evaluation & Mathematical Formulas

In Project Chimera, we ground Rain World's relationship dynamics in continuous mathematical transfer functions:

```mermaid
flowchart LR
    Static[Species Baseline\nBaseFear, BaseAggression] --> Eval{Dynamic Threat\nEvaluator}
    Mass[Mass Ratio\nM_self / M_target] --> Eval
    Health[Self Health Ratio\n1.0 - Health] --> Eval
    Hunger[Caloric Deficit\nHunger Drive] --> Eval
    Memory[Unmanaged Memory\nTrauma & Provocation] --> Eval
    
    Eval --> Intent["Effective Intent &\nSteering Vector"]
```

### Continuous Mathematical Formulations:

1. **Fear Modulation:**
   $$\text{FearScore} = \text{BaseFear} \times \min\left(3.0, \frac{M_{\text{threat}}}{M_{\text{self}}}\right) \times (1.5 - 0.5 \cdot \text{HealthRatio}) + \text{RememberedTrauma}$$

2. **Aggression Modulation:**
   $$\text{AggressionScore} = \text{BaseAggression} \times \min\left(3.0, \frac{M_{\text{self}}}{M_{\text{target}}}\right) \times (1.0 + \text{HungerRatio}) + \text{Provocation} - (0.5 \cdot \text{FearScore})$$

3. **Behavior State Transitions:**
   - When $\text{FearScore} > 0.6$ and $\text{FearScore} > \text{AggressionScore} \implies$ **`Fleeing`**.
   - When $\text{AggressionScore} \ge 0.8$ or ($\text{Type} == \text{Eats}$ and $\text{AggressionScore} \ge 0.5$) $\implies$ **`Hunting`**.
   - Otherwise $\implies$ **`Idle` / Territorial Patrol**.

---

## 4. Persistent Unmanaged Social Memory (`UnmanagedCreatureMemory`)

To satisfy Chimera's zero steady-state heap allocation invariant, creature social memory is stored as a flat, unmanaged blittable struct:

```csharp
[StructLayout(LayoutKind.Sequential)]
public unsafe struct UnmanagedCreatureMemory
{
    public const int MaxTrackedEntities = 16;

    public fixed ulong EntityIds[MaxTrackedEntities];
    public fixed float FearScores[MaxTrackedEntities];
    public fixed float AggressionScores[MaxTrackedEntities];
    public fixed ulong LastSeenTicks[MaxTrackedEntities];
    public fixed byte ActiveSlots[MaxTrackedEntities];
    public int TrackedCount;
}
```

### Key Mechanical Features:
- **LRU / Oldest Replacement:** When tracking capacity (16 entities) is saturated, the oldest entity entry is automatically evicted for new threats.
- **Exponential Time Decay:**
  $$\text{Memory}(t) = \text{Memory}_0 \cdot e^{-\lambda t}$$
  Memories fade back to baseline instincts over discrete simulation time, clearing memory clutter.
