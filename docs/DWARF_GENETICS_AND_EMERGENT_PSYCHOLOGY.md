# Dwarf Genetics & Emergent Psychology Architecture

## Executive Mandate
**Target Entity:** The Dwarf (Archetype Prototype)  
**Owners:** Staging R&D, Skill Up & Watchdog  
**Upstream References:** `docs/UNIVERSAL_SLIDER_ARCHITECTURE.md`, `docs/SOMATIC_SLIDER_REWARD_ARCHITECTURE.md`, `docs/MATHEMATICAL_SLIDER_SPECIFICATION.md`

---

## 1. Fractional Slider Zooming & Lazy Cognitive Resolution
When an agent or human perceives a continuous slider (e.g., $S_{\text{friction}} = -0.8$), the native architecture does **not** evaluate infinite subdivisions upfront.
* **Lazy Precision (LOD for Cognition):** Sliders remain quantized (coarse floating-point intervals) in background memory.
* **Focal Sub-division:** Only when the agent explicitly focuses attention on a specific sensation (e.g., during fine tool manipulation or micro-seismic hazard evaluation) does the neural/slider manifold dynamically expand into fractional sub-divisions (e.g., $-0.81452$).
* **Computational Advantage:** Prevents token and FLOP bloat by evaluating cognitive depth strictly on-demand.

---

## 2. Hardcoded Biological Invariants vs. Emergent Feelings
In natural systems, complex emotions (embarrassment, fear of mud, cultural taboo) are **never hardcoded**. They emerge associatively from minimal evolutionary imperatives.

### A. The Only Things Hardcoded by Biology:
1. **Homeostatic Boundaries:**
   * Tissue Integrity ($H_{\text{health}} \in [0.0, 1.0]$): Depletion = Catastrophic failure/death.
   * Caloric Reservoir ($H_{\text{metabolic}} \in [0.0, 1.0]$): Continuous metabolic burn over time.
   * Thermal Stability ($H_{\text{thermal}} \in [0.0, 1.0]$): Operating zone $[260K, 330K]$.
2. **The Reproductive Imperative:**
   * High fitness/rewards grant replication rights (gene duplication).
3. **Biological Valences (Reward / Nociception):**
   * $\Delta \text{Discomfort} > 0$ triggers nociceptive signaling (alarm/cortisol).
   * $\Delta \text{Discomfort} < 0$ triggers dopaminergic/endorphinergic relief.
4. **Social Belonging Drive:**
   * Solitary survival multiplier $< 0.15$ (isolated creatures perish).

### B. Emergent Learning (Why Slipping in Mud Feels Bad):
* Mud is **not** hardcoded as negative.
* When the Dwarf steps into mud:
  $$\text{Friction} \uparrow \implies \text{Velocity} \downarrow \implies \text{Caloric Burn per Meter} \uparrow \implies \Delta H_{\text{metabolic}} < 0$$
* The Dwarf's associative matrix links the visual/tactile sensation of mud with the spike in homeostatic discomfort. Through repeated experience, the Dwarf "learns" to dislike mud organically.

### C. Emergent Societal Norms & Social Pain:
* **The Mimicry Drive ($G_{\text{mimic}}$):** Offspring observe tribal elders and mimic common behaviors.
* **Social Deviation Penalty:** If an individual violates tribal convention, peers register friction ($\Delta S_{\text{social}} < 0$) and withhold cooperation.
* Because survival depends on cooperation, social friction directly increases mortality risk, generating the psychological experience of **shame, fear of ostracization, and embarrassment**.

---

## 3. The Unmanaged Dwarf Genome (`DwarfGenome`)
Project Chimera currently tracks continuous entity physics and psychology, but requires an unmanaged struct for genetic heredity and mutation.

```csharp
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DwarfGenome
{
    // Evolutionary & Biological Bounds
    public float PainSensitivity;        // Scales nociceptive response
    public float MetabolicRate;          // Caloric drain per tick
    public float CaloricEfficiency;      // Work output per calorie
    public float ThermalToleranceWidth;  // Temperature resistance span

    // Social & Behavioral Invariants
    public float SocialMimicryDrive;     // Tendency to copy peer norms
    public float ConformityWeight;       // Sensitivity to peer disapproval
    public float TeachingWillingness;    // Drive to share skills with offspring
    public float TeachingJoyBonus;       // Neurochemical reward from teaching
    public float TeachingCooldownTicks;  // Interval between teaching sessions

    // Evolutionary Mutability
    public float MutationRate;           // Variance applied during meiosis
    public uint GenerationIndex;         // Lineage depth
    public ulong LineageHash;            // Immutable ancestry fingerprint
}
```

---

## 4. Breeding, Obligate Mating & Lineage Tracking

```mermaid
flowchart TD
    A["Dwarf Reaches 5 Offspring via Decaying Carrot"] --> B["Replication Counter Locks"]
    B --> C["Obligate Mating Required with Peer Dwarf"]
    C --> D["Meiosis & Crossover: Combine Parent Sliders"]
    D --> E["Gaussian Mutation Applied (Scaled by Parent MutationRate)"]
    E --> F["New Offspring Born with Unlabeled Feelings"]
    F --> G["Learns Semantics & Skills from Parents via Teaching Cooldown"]
    G --> H["Ancestry Hash Recorded in Lineage Ledger"]
```

### Obligate Mating Invariant:
1. **The 5-Offspring Cap:** An individual robot/dwarf that earns 5 offspring through test-level performance has its solitary cloning ability disabled.
2. **Genetic Recombination:** To produce further generations, it must cross-breed with another high-performing peer.
3. **Crossover Formula:**
   $$G_{\text{child}}[i] = \left( \alpha \cdot G_{\text{parentA}}[i] + (1 - \alpha) \cdot G_{\text{parentB}}[i] \right) + \mathcal{N}(0, \sigma^2)$$
   Where $\alpha \in [0.0, 1.0]$ is randomly sampled per slider, and $\sigma$ is governed by `MutationRate`.
4. **Blank Emotional Slate:** Newborn offspring inherit raw homeostatic sensors, but **no emotional labels**. They label their feelings dynamically through observation, parental teaching, and experiential trial-and-error.
