# Aquatic Undulation, Overhead Ceiling Crawling & 3D Voxel Compound Kinematics
**Project Chimera — Rain World Sub-Wiki**  
**Directory:** `wiki/rain_world/`  
**System Owner:** `rainworld-ecosystem`  
**Maintained For:** `Chimera.Core.Ecology.Kinematics` & `Chimera.Presentation.Godot.Voxel`

---

## 1. Overview & Architectural Motivation

In Rain World, creature locomotion is not limited to horizontal planar movement:
- **Aquatic Creatures (Salamanders, Jetfish, Leviathans):** Move effortlessly through fluid volumes using sinusoidal transverse body undulation (anguilliform / carangiform wave propulsion) combined with dynamic buoyancy and viscous hydrodynamic drag.
- **Vertical & Inverted Crawlers (Dropbugs, White Lizards, Blue Lizards):** Adhere to vertical rock walls ($\vec{N} = (\pm 1, 0, 0)$ or $(0, 0, \pm 1)$) and hang fully inverted from subterranean cavern ceilings ($\vec{N} = (0, -1, 0)$), waiting in stealth to drop onto prey.
- **3D Compound Voxel Rig Presentation:** In Godot, segmented multi-chunk creatures are visualized as compound Minecraft/Blockbench cubic voxel models (`SegmentedCreatureVoxelRigNode`), where each segment derives its 3D orientation (yaw, pitch, roll) from the relative vector between adjacent body chunks.

---

## 2. Aquatic Hydrodynamics & Undulatory Propulsion Engine

### 2.1 The Physics Model
When body chunks enter a fluid volume (detected via `Voxel.IsFluid` or immersion depth $y \le y_{\text{water}}$), they transition into fluid dynamics simulation:

```mermaid
flowchart TD
    Submersion["Voxel Fluid & Water Surface Check"]
    Buoyancy["Archimedean Buoyancy (F_b = M * -g * BuoyancyFactor)"]
    Drag["Hydrodynamic Viscous Drag (F_d = -0.5 * rho * Cd * A * v * |v|)"]
    Undulation["Sinusoidal Transverse Undulation Wave (theta_i = A * sin(omega*t - k*i))"]
    Thrust["Forward Reaction Thrust (F_thrust = forward * C * omega^2 * amp^2)"]
    Verlet["Discrete 60Hz Verlet Step (Single Accumulated Force)"]

    Submersion --> Buoyancy
    Submersion --> Drag
    Submersion --> Undulation
    Undulation --> Thrust
    Buoyancy --> Verlet
    Drag --> Verlet
    Thrust --> Verlet
```

### 2.2 Mathematical Formulations

1. **Neutral & Modulated Archimedean Buoyancy:**
   Rather than using arbitrary volume estimates, tissue density in living creatures naturally approaches fluid density ($\rho_{\text{tissue}} \approx \rho_{\text{fluid}}$). We modulate buoyancy through the continuous slider `EcologyBuoyancyFactor` (ID 419):
   $$\vec{F}_b = M_{\text{chunk}} \cdot (-\vec{g}) \cdot \text{BuoyancyFactor}$$
   - When $\text{BuoyancyFactor} = 1.0$: Perfectly cancels downward gravity ($M \vec{g} + \vec{F}_b = 0$), yielding true **neutral buoyancy**.
   - When $\text{BuoyancyFactor} > 1.0$: Creature gently floats to the surface.
   - When $\text{BuoyancyFactor} < 1.0$: Creature gently sinks into subterranean depths.

2. **Hydrodynamic Drag:**
   Counteracts excessive swimming velocity through quadratic fluid resistance:
   $$\vec{F}_d = -\frac{1}{2} \rho_{\text{water}} C_d (\pi r^2) \|\vec{v}\| \vec{v}$$
   where $\rho_{\text{water}} = 1000\text{ kg/m}^3$ and $C_d \approx 0.47$ (blunt spherical drag).

3. **Sinusoidal Wave Undulation (Anguilliform Swimming):**
   A traveling transverse wave propagates along the spine from head to tail:
   $$\theta_i(t) = A_{\text{rad}} \cdot \left(\frac{i}{N}\right) \cdot \sin(\omega t - 2\pi \frac{i}{N})$$
   where $\omega = 2\pi f_{\text{undulation}}$. The reaction force against the water imparts forward thrust:
   $$\vec{F}_{\text{thrust}} = \vec{n}_{\text{forward}} \cdot \left[ C_{\text{thrust}} \cdot \omega^2 \cdot A^2 \cdot \text{PropulsionForceMultiplier} \right]$$

---

## 3. Overhead Ceiling Crawling & Inverted Wall Climbing

### 3.1 Surface Normal Adhesion
In `Procedural3DLocomotionEngine.cs`, surface contact checks evaluate solid voxels across all 6 cardinal directions:
- **Floor Contact:** $\vec{N} = (0, 1, 0)$ (standard bipedal/quadrupedal ground contact).
- **Vertical Cliff Adhesion:** $\vec{N} = (\pm 1, 0, 0)$ or $(0, 0, \pm 1)$ (vertical wall crawling).
- **Overhead Ceiling Adhesion:** $\vec{N} = (0, -1, 0)$ (hanging inverted from cavern roofs).

### 3.2 Effective Gravity Neutralization
When `GripFactor > 0.5f` (e.g. White Lizard or Dropbug), the effective downward gravitational pull is scaled to allow clinging:
$$g_{\text{effective}} = g \cdot (1.0 - \text{Clamp}(\text{GripFactor}, 0.0, 1.0))$$
At $\text{GripFactor} = 1.0$, gravity is completely counterbalanced by muscular and claw adhesion, allowing creatures to patrol upside-down indefinitely.

### 3.3 Dynamic 3D Foot Anchor Raycasting (`FindSurfaceVoxelContact`)
Foot placement dynamically tracks the current `SurfaceNormal`:
- When climbing ceilings ($\vec{N}_y < -0.5$), foot raycasts check upward ($+Y$) for solid ceiling blocks.
- When on walls, feet anchor horizontally against the solid rock face.
- Feet remain separated laterally across the surface plane via robust cross-product fallbacks, preventing foot collapse during vertical or inverted navigation.

---

## 4. Compound 3D Voxel Rig Presentation (`SegmentedCreatureVoxelRigNode.cs`)

In the Godot presentation layer, multi-segment creatures are rendered as Minecraft / Blockbench-style compound cuboids:

```mermaid
flowchart LR
    Head["Head Segment (MeshInstance3D Box)"]
    Torso["Torso Segment (MeshInstance3D Box)"]
    Hips["Hips Segment (MeshInstance3D Box)"]
    Tail["Tail Segments 1..N (Tapering Box Meshes)"]
    LeftFoot["Left Foot Block (Stepping Anchor)"]
    RightFoot["Right Foot Block (Stepping Anchor)"]

    Head --- Torso --- Hips --- Tail
    Torso -.-> LeftFoot
    Torso -.-> RightFoot
```

### Segment Orientation Derivation
For each segment $i$ at position $\vec{P}_i$:
$$\vec{D}_i = \begin{cases} \vec{P}_0 - \vec{P}_1 & \text{for Head } (i=0) \\ \vec{P}_{i-1} - \vec{P}_i & \text{for Body Segment } (i > 0) \end{cases}$$
$$\text{Yaw} = \text{atan2}(D_x, D_z), \quad \text{Pitch} = -\arcsin\left(\frac{D_y}{\|\vec{D}\|}\right)$$
This ensures each cubic block naturally twists and tilts along the physical body's spine curvature, producing organic segmented motion without skeletal skinning bottlenecks.

---

## 5. Universal Slider Mapping (`SliderId.cs`)

| `SliderId` | Enum Name | Default | Valid Range | Physical Effect |
|---|---|---|---|---|
| `418` | `EcologyAquaticPropulsionForce` | 1.0 | 0.0 – 5.0 | Multiplier for undulatory wave thrust in water |
| `419` | `EcologyBuoyancyFactor` | 1.0 | 0.5 – 1.5 | 1.0 = Neutral buoyancy; >1.0 = Floats; <1.0 = Sinks |
| `420` | `EcologySubmersionTolerance` | 1.0 | 0.0 – 10.0 | Maximum duration (seconds) before oxygen depletion |
