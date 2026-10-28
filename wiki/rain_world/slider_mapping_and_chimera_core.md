# Universal Slider Mapping & Chimera Core Integration
**Project Chimera — Living Architectural Sub-Wiki (`wiki/rain_world/`)**  
**System Owner:** `rainworld-ecosystem`  
**Core Standard:** `Chimera.Core.MathEngine.SliderId` & `Chimera.Core.MathEngine.ContinuousCurves`

---

## 1. Executive Summary & Design Vision

In Project Chimera, **"Everything is a continuous mathematical slider."**  
Creatures, ecosystems, and behaviors do not rely on discrete script branches or hardcoded entity classes. Instead, any creature type (from a timid slugcat to an apex red lizard or giant leviathan) can be configured, mutated, or dynamically modified by adjusting continuous mathematical sliders in `Chimera.Core`.

---

## 2. Universal Slider Index for Ecology & Creatures

The table below establishes the canonical slider mappings for Rain World autonomous ecology and creature mechanics:

| Domain | Slider Name | `SliderId` Enum | Unit / Range | Mathematical Role & Transfer Function |
|---|---|---|---|---|
| **Physiology** | `BioBodySize` | `100` | $[0.1, 10.0]$ | Base physical scale; drives mass $M = \text{Density} \times S^3$. |
| **Physiology** | `BioMetabolicRate` | `101` | $[0.5, 3.0]$ | Caloric burn multiplier; scales via Kleiber's Law $M^{0.75}$. |
| **Physiology** | `BioBaseMass` | `108` | $kg$ | Inertial resistance and collision momentum transfer. |
| **Anatomy** | `EcologySpineFlexibility` | `412` | $[0.1, 1.0]$ | Angular spring stiffness between consecutive body chunks. |
| **Anatomy** | `EcologySegmentCount` | `413` | $[1, 24]$ | Number of discrete physical body chunks in the ragdoll. |
| **Locomotion** | `EcologyLocomotionAgility` | `414` | $[0.1, 5.0]$ | Ground propulsion force, leap impulse, and stride frequency. |
| **Locomotion** | `EcologyGripFactor` | `415` | $[0.0, 1.0]$ | Wall-climb adherence and ceiling traversal capability. |
| **Behavior** | `EcologyFearScore` | `400` | $[0.0, 1.0]$ | Baseline aversion to threats; modulated by mass ratio and health. |
| **Behavior** | `EcologyAggressionScore` | `401` | $[0.0, 2.0]$ | Hunting and combat drive; amplified by hunger ratio. |
| **Behavior** | `EcologyTerritorialDominance` | `402` | $[0.0, 1.0]$ | Scent deposit strength and willingness to contest intruders. |
| **Behavior** | `EcologyTerritoryFamiliarity` | `403` | $[0.0, 1.0]$ | Pathing speed bonus and fear reduction in home territory. |
| **Behavior** | `EcologyCaloricSatisfaction` | `404` | $[0.0, 1.0]$ | Current nourishment; drops below $0.4$ to trigger hunting. |
| **Ecosystem** | `EcologySeasonalScarcityFactor` | `408` | $[0.0, 0.9]$ | Damps primary producer regrowth rate in macro food web. |
| **Ecosystem** | `EcologyTrophicBiomassDensity` | `410` | $kg / m^3$ | Regional carrying capacity for trophic energy cascades. |
| **Ecosystem** | `EcologyLineageTier` | `411` | $[0, 5]$ | Evolutionary rank determining successor spawn probability on death. |
| **Adaptation** | `BioChromaticAdaptationRate` | `103` | $[0.1, 5.0]$ | Dynamic skin color shift speed toward background terrain. |
| **Combat** | `EcologyBiteForceMultiplier` | `416` | $[0.2, 5.0]$ | Kinetic bite crush damage delivered upon jaw closure. |
| **Territory** | `EcologyScentEmissionRate` | `417` | $[0.0, 2.0]$ | Frequency and intensity of pheromone marking on voxel surfaces. |

---

## 3. Mathematical Transfer Curves

Creature responses are driven by smooth, differentiable continuous functions from `Chimera.Core.MathEngine.ContinuousCurves`:

```mermaid
flowchart LR
    Sliders["Continuous Sliders\n(Mass, Hunger, Fear, Agility)"]
    Curves["ContinuousCurves\n(Sigmoid, SmoothStep, Allometric)"]
    Motor["Kinematic Engine\n(Spring Forces, Steering Vectors)"]

    Sliders --> Curves --> Motor
```

### 1. Dynamic Aggression Sigmoid:
$$\text{AggressionThreshold}(h, m) = \text{Sigmoid}\left(\text{Hunger}, \text{midpoint}=0.5, \text{steepness}=6.0\right) \times \text{Allometric}(m_{\text{ratio}}, c=1.0, e=0.5)$$

### 2. Spring-Damper Joint Mechanics:
For each joint between chunk $i$ and chunk $i+1$:
$$\vec{F}_{\text{spring}} = -k_{\text{stiff}} \cdot (\|\vec{P}_{i+1} - \vec{P}_i\| - L_{\text{rest}}) \cdot \hat{u}_{ij}$$
$$\vec{F}_{\text{damping}} = -c_{\text{damp}} \cdot (\vec{V}_{i+1} - \vec{V}_i)$$
Where $k_{\text{stiff}}$ and $c_{\text{damp}}$ are derived directly from `EcologySpineFlexibility` and `EcologyLocomotionAgility`.
