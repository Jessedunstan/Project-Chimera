# Colony Wisdom, Folklore & Ebbinghaus Forgetting Engine

## Executive Overview
**Owner:** 1 - COMMANDER & 3 - SKILL UP  
**Target Consumer:** `Chimera.Core.Micro.Psychology`, `Chimera.Core.Macro.History`, and Autonomous Level-Testers  
**Upstream References:** `docs/DWARF_GENETICS_AND_EMERGENT_PSYCHOLOGY.md`, `docs/SOMATIC_SLIDER_REWARD_ARCHITECTURE.md`

---

## 1. Core Concept: Distilling Reflexion into In-Game Folklore
In standard simulation games, individual agent trauma vanishes upon death or resets on load. 
The **Colony Wisdom Engine** adapts the 3-step Reflexion Bank (`Trigger -> Root Cause -> Invariant Resolution`) into an unmanaged, persistent C# cultural memory ledger.

When an entity survives a catastrophic hazard (cave-in, magma breach, ambush) or discovers a vital survival pattern, it commits an unmanaged **16-byte Wisdom Entry** to the colony's shared memory pool.

---

## 2. Unmanaged Memory Layout (`ColonyWisdomEntry`)

```csharp
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 16)]
public struct ColonyWisdomEntry
{
    // Categorical Hazard & Invariant
    public ushort HazardArchetypeId;  // 0: CaveIn, 1: Magma, 2: RottenSpores, 3: Ambush, 4: SinkingMud
    public ushort InvariantActionId;  // 0: AvoidTile, 1: EquipShield, 2: IgniteTorch, 3: ChannelWater
    
    // Spatial & Emotional Weight
    public int PackedVoxelCoord;      // Encoded (X, Y, Z) coordinate where trauma occurred
    public ushort EmotionalValence;   // Initial trauma / triumph shock (0..65535)
    public ushort CurrentSalience;     // Current vividness after Ebbinghaus decay (0..65535)

    // Chronology & Lineage
    public ushort ScribeGeneration;   // In-game generation index when inscribed
    public ushort TransmissionCount;  // Number of times shared in taverns / written on slabs
}
```

---

## 3. Dynamic Memory Pruning: The Ebbinghaus Forgetting Curve

To prevent unbounded save-file bloat and simulate organic historical degradation across centuries, memories decay according to the **Hermann Ebbinghaus Retention Function**:

$$R(t) = e^{-\frac{t}{S \cdot (1 + \mu \cdot \text{Transmissions})}}$$

Where:
* $t$ is the elapsed ticks or in-game seasons since the incident.
* $S$ is the initial emotional shock (`EmotionalValence`).
* $\text{Transmissions}$ is the number of times the story was told in a tavern or carved into a stone slab.
* $\mu$ is the cultural reinforcement coefficient.

```mermaid
flowchart TD
    Trauma["Fresh Trauma (Salience: 100%)\nExact Voxel Tile + Hazard Type Recorded"] --> Decay["Passive Time Decay\nSalience Drops Season by Season"]
    Decay --> Tavern{"Story Shared in Tavern\nor Carved on Stone Slab?"}
    Tavern -->|Yes| Boost["Salience Boosted (+30%)\nTransmission Count Increments"]
    Tavern -->|No| Fade["Salience Drops Below Threshold (15%)"]
    Fade --> Distort["Mythic Lore Distortion\nExact coordinates fade into regional folklore: 'The Haunted Depths'"]
    Distort --> Prune["Zero Salience: Entry Recycled in Unmanaged Ring Buffer (Zero Allocations)"]
```

---

## 4. Emergent Gameplay: From Tactical Avoidance to Mythic Folklore

1. **Immediate Tactical Caution (Decade 1):**  
   Dwarfs avoid the exact packed voxel coordinate where a cave-in occurred. The A* pathfinder penalizes that tile proportional to `CurrentSalience`.
2. **Oral Transmission at the Tavern (Decade 5):**  
   Dwarfs drinking ale share stories of past disasters, resetting the decay timer and keeping the memory alive across generations.
3. **Mythic Lore Drift (Decade 15+):**  
   As centuries pass without recurrence, the exact tile coordinate fades, but the categorical warning remains: *"Do not dig deep beneath the basalt pillars."*
4. **Zero-Token Autonomous Pruning:**  
   When an entry’s `CurrentSalience` hits zero, its slot in the colony's pre-allocated 1,024-entry ring buffer is overwritten. Memory footprint never exceeds **16 Kilobytes per colony**.
