# Dwarf Fortress Siege Engines & Heavy Ballistics
**Project Chimera — Living Architectural Sub-Wiki**  
**Directory:** `wiki/dwarf_fortress/`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `Chimera.Core` & `Chimera.Core-Integrator` (PRINCIPLE SKINNER)

---

## 1. Overview & Weapon Classifications

Heavy siege weapons in Dwarf Fortress operate on rigid-body physics, mechanical torsion tension, and devastating kinetic momentum. Unlike small-arms bows or crossbows, siege engines launch massive projectiles capable of shattering fortress walls, dismembering heavily armored megabeasts, and piercing lines of siege invaders.

```mermaid
flowchart TD
    subgraph Catapult_System ["Catapult Ballistics"]
        C_Load["Load 30-50kg Rough Stone Boulder"]
        C_Wind["Torsion Arm Winch (300 Ticks)"]
        C_Fire["High-Arc Parabolic Lob (40 deg)"]
        C_Hit["Lethal Area Impact & Wall Crushing"]
        C_Load --> C_Wind --> C_Fire --> C_Hit
    end

    subgraph Ballista_System ["Ballista Ballistics"]
        B_Load["Load 10-15kg Heavy Ballista Arrow"]
        B_Wind["Steel Bowstring Winch (300 Ticks)"]
        B_Fire["High-Velocity Direct Horizontal Flight (~55 m/s)"]
        B_Pierce["Multi-Target Piercing Penetration"]
        B_Load --> B_Wind --> B_Fire --> B_Pierce
    end
```

---

## 2. Ballistic Equations & Penetration Physics

### Trajectory Integration & Ballistic Aerodynamic Drag
Trajectories are integrated at discrete 60Hz ticks ($\Delta t = \frac{1}{60}\text{ s}$), incorporating gravitational acceleration and physical air drag via `StrikerGeometry.BallisticDragCoefficient` ($C_d$) and `SectionalDensity` ($SD$):
$$\vec{a}_{\text{drag}} = -\frac{1}{2} \rho_{\text{air}} \|\vec{v}\| \vec{v} \left(\frac{C_d}{SD}\right)$$
$$\vec{v}_{t+1} = \vec{v}_t + (\vec{g} + \vec{a}_{\text{drag}}) \Delta t$$
$$\vec{x}_{t+1} = \vec{x}_t + \vec{v}_{t+1} \Delta t$$

### Kinetic Energy & Penetration
Total kinetic energy of the projectile:
$$E_k = \frac{1}{2} M v^2$$

- **Catapult Boulder ($M = 40\text{ kg}, v = 28\text{ m/s}$):**
  $$E_k \approx \frac{1}{2} \cdot 40 \cdot 28^2 \approx 15,680\text{ Joules}$$
  Delivers catastrophic blunt impact trauma, shattering bone and initiating structural cave-in scans on unreinforced stone masonry.
  Upon impacting solid rock ($\tau \ge \text{ShearFracture}$), the boulder shatters the rock matrix into rubble (`Voxel.Air`) and ejects secondary high-velocity stone `ShrapnelFragment`s into nearby pawn anatomy!

- **Ballista Arrow ($M = 12\text{ kg}, v = 55\text{ m/s}$):**
  $$E_k \approx \frac{1}{2} \cdot 12 \cdot 55^2 \approx 18,150\text{ Joules}$$
  Maintains extreme momentum capable of skewering multiple consecutive targets in a row.

### Multi-Target Penetration Drag Formula
Upon piercing an entity with body mass $M_{\text{target}}$:
$$\Delta v_{\text{drop}} = \text{Clamp}\left(\frac{M_{\text{target}}}{M_{\text{target}} + 3 M_{\text{arrow}}} \cdot 0.40 \cdot M_{\text{pierce\_loss}}, 0.05, 0.90\right)$$
$$\vec{v}_{\text{remaining}} = \vec{v} \cdot (1 - \Delta v_{\text{drop}})$$
The projectile continues until $E_k < 200\text{ J}$ or it strikes a solid voxel wall.

### Unification with UniversalKineticStrikerEngine
Every `DfSiegeProjectile` exposes `ToStrikerGeometry()`, translating siege ammo into the continuous physical continuum:
- Catapult boulder: mass $40\text{ kg}$, $C_d = 0.47$, $SD = 550\text{ kg/m}^2$, blunt contact area $1500\text{ mm}^2$, sharpness $0.02$.
- Ballista spear: mass $12\text{ kg}$, $C_d = 0.20$, $SD = 4200\text{ kg/m}^2$, bodkin tip area $15\text{ mm}^2$, sharpness $1.15$.
- Falling cave-in boulder: mass $85\text{ kg}$, $C_d = 0.47$, $SD = 680\text{ kg/m}^2$, contact area $2500\text{ mm}^2$, sharpness $0.01$.
- Hand bow arrow: mass $0.045\text{ kg}$, $C_d = 0.22$, $SD = 850\text{ kg/m}^2$, bodkin tip area $2.5\text{ mm}^2$, sharpness $1.25$.

When an impact occurs against solid rock:
$$\tau = \frac{\text{momentum} \times \text{sharpness}}{\text{area} \times \Delta t}$$
If $\tau \ge \text{ShearFracture}$, `GenerateRockShatterShrapnel` generates secondary unmanaged razor-sharp splinters ejecting outward along the reflection cone, inflicting tissue wounds, arterial bleeding, and bone fractures on nearby pawn bodies!

---

## 3. Continuous Slider Integration

| Slider ID | Slider Name | Physical Range | Behavioral Effect |
|---|---|---|---|
| `525` | `SiegeEngineTensionForceSliderId` | `0.5x .. 2.5x` | Torsion spring elasticity multiplier scaling muzzle velocity and maximum range. |
| `526` | `StrikerMassMultiplierSliderId` | `0.2x .. 3.0x` | Projectile and striker mass continuous scaling. |
| `527` | `StrikerVelocityMultiplierSliderId` | `0.2x .. 3.0x` | Launch velocity continuous scaling. |
| `528` | `StrikerSharpnessMultiplierSliderId` | `0.1x .. 4.0x` | Chisel tip / bodkin edge sharpness multiplier. |
| `529` | `ExcavationShearThresholdModifierSliderId` | `0.5x .. 2.0x` | Rock matrix fracture resistance modifier. |
| `530` | `AnatomicalShearToughnessModifierSliderId` | `0.5x .. 2.0x` | Pawn tissue / bone resistance modifier. |
| `531` | `StrikerDragMultiplierSliderId` | `0.2x .. 3.0x` | Aerodynamic ballistic drag multiplier. |
| `532` | `ShrapnelDispersionMultiplierSliderId` | `0.2x .. 3.0x` | Shrapnel fragmentation velocity and mass multiplier. |

---

## 4. Chimera Invariant Compliance
- **System.Numerics Vector3:** Zero Godot vector dependencies.
- **Unmanaged Memory:** `DfSiegeEngineState` and `DfSiegeProjectile` contain zero reference types or pointers.
- **Fixed Discrete Ticks:** Zero float `deltaTime`; strictly 60Hz microTicks.
