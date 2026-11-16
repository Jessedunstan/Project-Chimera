# Somatic Slider Reward Architecture & Evolutionary Level-Testing Robots

## Directive Overview
**Owner:** 3 - SKILL UP & WATCHDOG  
**Consumer:** Level-Testing Robots, Design Lab, and Autonomous Agent Evaluators  
**Cross-Reference:** `docs/UNIVERSAL_SLIDER_ARCHITECTURE.md`, `docs/MATHEMATICAL_SLIDER_SPECIFICATION.md`

---

## 1. Core Philosophy: Somatic Polar Sliders as Pseudo-Feelings
Biological intelligence does not process raw high-dimensional sensory feeds in isolation. The brain unifies distributed memories and sensory cortices (sight, sound, proprioception, smell) via **somatic markers** (Antonio Damasio's Somatic Marker Hypothesis).

In Project Chimera, autonomous level-testing robots evaluate procedural levels using **bipolar continuous sliders** $[-1.0, +1.0]$. A specific combination of sliders forms a unique, low-cost **somatic signature** representing the emotional and physical state of the robot in the environment.

### Canonical Somatic Sliders:
1. **`Kinetic Flow vs. Friction` ($S_{\text{flow}}$):** $[-1.0 = \text{Trapped/Stuck}, +1.0 = \text{Fluid Momentum}]$
2. **`Safety vs. Lethality` ($S_{\text{danger}}$):** $[-1.0 = \text{Terminal Hazard}, +1.0 = \text{Secure Sanctuary}]$
3. **`Novelty vs. Stagnation` ($S_{\text{curiosity}}$):** $[-1.0 = \text{Repetitive Loop}, +1.0 = \text{Unexplored Frontier}]$
4. **`Energy vs. Depletion` ($S_{\text{metabolic}}$):** $[-1.0 = \text{Exhaustion/Starvation}, +1.0 = \text{Peak Vigor}]$
5. **`Spatial Openness vs. Claustrophobia` ($S_{\text{spatial}}$):** $[-1.0 = \text{Constricted Crevice}, +1.0 = \text{Vast Expanse}]$

---

## 2. Mathematical Formalization of Pseudo-Feelings
Biological feelings (pain, relief, fear, joy) are not static rewards; they are **derivatives of homeostatic error**:

$$\text{Discomfort}(t) = \sum_{i} w_i \cdot \left| S_i(t) - S_i^* \right|^p$$

Where:
* $S_i(t)$ is the current value of slider $i$.
* $S_i^*$ is the optimal homeostatic setpoint (e.g., Safety $= +0.8$, Energy $= +1.0$).
* $w_i$ is the motivational weight of that dimension.

### The Pseudo-Feeling Signal:
* **Distress / Pain ($\Delta \text{Discomfort} > 0$):** Moving further away from equilibrium (e.g., entering lava, losing stamina).
* **Pleasure / Relief ($\Delta \text{Discomfort} < 0$):** Rapid restoration toward equilibrium (e.g., escaping a trap, finding high ground).

The agent navigates to **minimize cumulative discomfort** while maximizing the gradient of relief.

---

## 3. Evolutionary Testing Dynamics: Decaying Carrot & Population Flooding
To rigorously test platforming, puzzle, and survival levels in Godot, level-testing robots utilize an evolutionary reinforcement mechanic:

```mermaid
flowchart LR
    Spawn["Robot Spawn (Generation N)"] --> Run["Traverse Procedural Level"]
    Run --> Goal{"Reach Decaying Carrot"}
    Goal -->|Immediate (Carrot @ 5x)| Fast["Spawns 5 Offspring"]
    Goal -->|Delayed (Carrot @ 1x)| Med["Spawns 1 Offspring"]
    Goal -->|Timeout (Carrot Decayed to 0)| Dead["Lineage Terminates"]
    Fast --> Mutate["Offspring Inherit & Mutate Slider Weights"]
```

### The Decaying Carrot Function:
A goal target (checkpoint, level exit, or resource cache) begins with maximum reward mass $C_0 = 5.0$ and decays rapidly over time:

$$C(t) = \max\left(0, C_0 \cdot e^{-\lambda t}\right)$$

* **Decisive Problem Solving:** Robots that reason cleanly and navigate effortlessly claim the carrot while $C(t) \approx 5.0$, granting **5 offspring** for the next generation.
* **Population Flooding:** Successful strategies rapidly flood the level environment with high-performing variants, naturally weeding out navigation deadlocks, impassable jumps, and confusing level architecture.
* **Level Health Diagnostic:** If a level cannot be solved before $C(t) \to 0$ by any lineage, the level is flagged as structurally defective or overly punishing.

---

## 4. Multimodal Sensory Flash (Latent Spatial Grounding)
Before initiating path planning, the robot receives a low-dimensional "sensory flash" (a coarse $16 \times 16 \times 16$ voxel occupancy/affordance grid). 
Even without rendering high-resolution pixels, this spatial intuition provides immediate awareness of:
* Slope gradients (mud, slip, incline).
* Occlusion and drop-off edges.
* Acoustic resonance (echo/reverberation from nearby cavern walls).
