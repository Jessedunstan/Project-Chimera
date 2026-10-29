---
name: chimera-ideator
description: >-
  Combinatorial Synthesis & Iterative Idea Stacking Engine for Project Chimera. Surveys diverse game
  mechanics and natural sciences, dynamically crosses them across domain boundaries, iteratively
  stacks emergent mechanics layer-upon-layer into novel designs, and stress-tests them through the
  Tri-Council Panels of Experts.
---

# Chimera Combinatorial Ideator & Idea Stacking Engine

The **Chimera Ideator** is the project's creative synthesis engine. Rather than inventing mechanics in a vacuum or relying on stock genre tropes, it systematically surveys landmark systems across natural sciences, robotics, and legendary simulation games, fuses them across domain boundaries, and iteratively stacks new emergent mechanics on top of previous discoveries.

---

## 1. The 4-Phase Iterative Idea Stacking Protocol

```mermaid
flowchart TD
    A["1. Survey & Extract\n(First-principles mechanics from DF, RW, Rain World, Minecraft, Physics)"] --> B["2. Cross-Domain Fusion\n(Pair orthogonal systems: e.g. Verlet springs + Tissue shear tensors)"]
    B --> C["3. Iterative Idea Stacking\n(Stack emergent mechanics on top of previous combinations: Gen 1 -> Gen 2 -> Gen N)"]
    C --> D["4. Adversarial Tri-Council Logic Gate\n(Stress-test against 60Hz ticks, 0 GC allocations, and Presentation feasibility)"]
    D -->|Passed| E["Certified Architectural Specification\n(Ready for Staging & Prototyping)"]
    D -->|Failed / Invariant Breach| C
```

### Phase 1: Survey & First-Principles Extraction
Deconstruct external references to their lowest physical and mathematical primitives:
- **Dwarf Fortress:** 6 mechanical stress tensors ($\text{kPa}$), concentric tissue layers (Skin $\rightarrow$ Fat $\rightarrow$ Muscle $\rightarrow$ Bone), 0–7 fluid levels, Degrees Urist heat diffusion.
- **Rain World:** Multi-segment Verlet ragdoll integration, distance spring-damper constraints, dynamic threat memory vectors, territorial scent grids.
- **RimWorld:** Continuous mood equilibrium differential equations, Poisson break hazard accumulators, pairwise social affinity matrices.
- **Minecraft:** Sparse 16x16x16 voxel chunks, fast Amanatides & Woo 3D DDA raycasting, swept AABB collision stepping.
- **Robotics & Kinematics:** Two-bone Fast Analytic Inverse Kinematics (FABRIK), Cyclic Coordinate Descent (CCD), angular momentum conservation.

### Phase 2: Cross-Domain Combinatorial Fusion
Combine two or more systems that have never coexisted in a single game engine:
* *Example Formula:*  
  $$\text{Rain World Verlet Springs} \oplus \text{DF Concentric Tissue Tensors} \oplus \text{Minecraft Swept Voxel AABB}$$
* *Resulting Hybrid:*  
  A physical wrestling system where grapples create distance-spring constraints between body chunks, while edged strikes evaluate shear stress through concentric tissue layers, severing individual voxel sub-boxes that drop as swept AABB physics items.

### Phase 3: Deep Iterative Stacking ("Ideas on Top of Ideas")
Do not stop at a single combination. Iteratively stack new layers of emergence on top of previous hybrids:
1. **Generation 1 (Base Hybrid):** Grappling creates Verlet distance springs between attacker jaw and defender ear.
2. **Generation 2 (Tissue Fracture):** Attacker applies bite torque. When bite shear stress exceeds ear cartilage fracture threshold, `SeveredLimb` triggers.
3. **Generation 3 (Voxel Rig Severance):** Ear voxel box detaches from `HumanoidVoxelRigNode`, drops onto the terrain as an interactive item, leaving a bleeding cross-section shader.
4. **Generation 4 (Ecological Reaction):** Blood scent diffuses through `TerritoryGrid`. A nearby Rain World scavenger detects the scent pheromone and stalks the battlefield to eat the severed ear.
5. **Generation 5 (Psychological Trauma):** Defender's RimWorld need tracker injects an extreme negative thought memory (`"Disfigured by bite"`), scaling social opinion vectors and triggering a berserk Poisson break hazard.

### Phase 4: The Adversarial Tri-Council Logic Gate
Every stacked idea must survive rigorous skepticism before entering the living wiki or codebase:
1. **Council 1 (Natural Sciences & Realism):** Does the formula respect mass conservation, Kleiber's Law, and realistic tissue shear limits?
2. **Council 2 (Game Systems & Perspective):** Does this enhance gameplay across both Top-Down Commander mode and First-Person Hero mode without causing visual chaos?
3. **Council 3 (High-Perf C# & DoD Invariants):**
   - Can this execute at **60 Hz discrete micro-ticks**?
   - Can this run with **zero steady-state heap allocations** (`Span<T>`, unmanaged structs)?
   - Does this preserve pure Model-View isolation (simulation completely decoupled from Godot)?
