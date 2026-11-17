# Inner Senate, Active Inference & Metabolic Decision Bias Architecture

## Executive Overview
**Owner:** 1 - COMMANDER, 2 - STAGING R&D, 3 - SKILL UP  
**Target Consumer:** `Chimera.Core.Micro.Psychology`, `ColonyGovernance`, Autonomous Level-Testers  
**Upstream References:** `docs/DWARF_GENETICS_AND_EMERGENT_PSYCHOLOGY.md`, `docs/COLONY_WISDOM_AND_FOLKLORE_ENGINE.md`

---

## 1. The Triadic Inner Senate (Modulated by Personality Sliders)

Rather than single-threaded monolithic decision making, high-stakes decisions (e.g., digging into deep obsidian crust, allocating winter rations, declaring war, or choosing an untested path) are deliberated across an internal **Triadic Senate**:

```mermaid
flowchart TD
    Dilemma["High-Stakes Dilemma\n(e.g., Breach Ancient Vault)"] --> Triad{"Triadic Deliberation"}
    
    Triad --> Pioneer["1. The Pioneer (Architect)\nWeight = AmbitionSlider * MetabolicVigor"]
    Triad --> Guardian["2. The Guardian (Skeptic)\nWeight = RiskAversionSlider * (1.0 + HungerSkew)"]
    Triad --> Arbiter["3. The Arbiter (Judge)\nWeight = ConformitySlider + CognitiveStability"]
    
    Pioneer -->|Pushes High-Leverage Reward| Debate["Consensus Weighting Formula"]
    Guardian -->|Highlights Traps, Regressions & Caloric Drain| Debate
    Arbiter -->|Enforces Tribal Dogma & Survival Invariants| Debate
    
    Debate --> Synthesis["Resolved Action Vector (Zero Token Cost)"]
```

### The Personality Sliders (Genetic Invariants):
1. **`AmbitionWeight` ($S_{\text{ambition}} \in [0.0, 1.0]$):** Scales the Pioneer's voice. High = Daring exploratory breakthroughs; Low = Complacent stagnation.
2. **`ParanoiaWeight` ($S_{\text{paranoia}} \in [0.0, 1.0]$):** Scales the Guardian's voice. High = Hyper-vigilant defense; Low = Reckless vulnerability.
3. **`DogmaticWeight` ($S_{\text{dogma}} \in [0.0, 1.0]$):** Scales the Arbiter's voice. High = Rigid adherence to ancestral traditions; Low = Radical pragmatic flexibility.

---

## 2. Biological Reality: The "Hangry" Decision Skew

In human behavioral psychology, the famous **Judicial Decision-Making Study (Danziger et al.)** proved that judges rule significantly more harshly before lunch, granting favorable parole only after eating.

In Project Chimera, this is formalized through the **Metabolic Bias Function**:

$$\text{MetabolicHungerSkew} = \max\left(0.0, 1.0 - \frac{H_{\text{metabolic}}}{\text{OptimalCaloricSetPoint}}\right)$$

### Mechanical Impact on Deliberation:
* **When Satiated ($H_{\text{metabolic}} \approx 1.0$):**
  * The Pioneer operates at full strength.
  * Creativity, tolerance for ambiguity, and willingness to collaborate are maximized.
  * Social dialogue choices skew toward warmth, trust, and humor.
* **When Fasting / Depleted ($H_{\text{metabolic}} < 0.35$):**
  * The Guardian's voice is amplified by $+150\%$.
  * The dwarf becomes irritable, risk-averse, and cynical.
  * Neutral actions by peers are interpreted as insults ($\Delta S_{\text{social}} < 0$), triggering social brawls.
  * Level-testing bots prioritize immediate safe calories over risky acrobatic shortcuts.

---

## 3. Active Inference: Curiosity via Surprise Minimization

To eliminate reliance on artificial "carrots" for level exploration, autonomous bots and dwarfs utilize **Karl Friston’s Free Energy Principle (Active Inference)**:

$$\text{Action}^* = \arg\min_{a} \mathbb{E}\left[ \mathcal{F}(\text{SensoryObservations}, \text{InternalWorldModel}) \right]$$

### How It Operates Without Heavy Math:
1. **The Predictive Voxel Map:** Each agent maintains a coarse mental expectancy grid of surrounding voxels.
2. **Surprise as Fuel ($\text{Free Energy}$):**
   * If a dwarf turns a corner and sees expected stone walls, $\text{Surprise} \approx 0.0$ (Boredom/Stagnation).
   * If a dwarf sees a pitch-black chasm or hears unmapped acoustic echoes, $\text{Surprise} \gg 0.0$.
3. **The Organic Drive of Curiosity:**
   * Exploration is simply the agent **moving toward areas of high sensory ambiguity to eliminate uncertainty**.
   * Level-testing bots naturally sweep and map entire levels, discovering blind spots and geometry glitches purely through the innate urge to make the world predictable!
