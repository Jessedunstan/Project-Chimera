# Dwarf Fortress Drainage Basins & Fluvial Erosion
**Project Chimera — Living Architectural Sub-Wiki**  
**Directory:** `wiki/dwarf_fortress/`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `Chimera.Core` & `Chimera.Core-Integrator` (PRINCIPLE SKINNER)

---

## 1. Executive Summary & Fluvial Worldgen

In Dwarf Fortress world generation, rivers and drainage basins are not drawn with spline curves. Instead, they are carved deterministically through **fluvial erosion**: precipitation falls across the heightmap, water drains down the steepest slope (D8 flow routing), accumulates into drainage basins, and stream power bedrock incision cuts deep river canyons and gorges into rock strata.

```mermaid
flowchart LR
    Rain["Precipitation Runoff"] --> Flow["D8 Steepest Descent Routing"]
    Flow --> Catchment["Cumulative Drainage Catchment Area (A)"]
    Catchment --> Threshold{"A >= A_threshold?"}
    Threshold -- Yes --> River["Birth River Channel"]
    River --> Power["Stream Power Incision: DeltaH = k * A^0.5 * S"]
    Power --> Canyon["Carve Canyon into Rock Strata"]
```

---

## 2. Mathematical Equations

### D8 Flow Direction
For each surface cell $(x, z)$ with elevation $h(x, z)$, the hydraulic gradient $S_d$ across all 8 neighbors is:
$$S_d = \frac{h(x, z) - h(x + \Delta x_d, z + \Delta z_d)}{\text{Distance}_d}$$
Water flows in the direction of maximum positive slope $S_{\max}$.

### Catchment Area Accumulation
Upstream flow accumulation $A(x, z)$ sums runoff from all cells that drain through $(x, z)$. When:
$$A(x, z) \ge 10 \cdot M_{\text{basin\_threshold}}$$
the cell is designated as an active river channel (`IsRiver = true`).

### Stream Power Bedrock Incision
Bedrock erosion rate per unit time:
$$\Delta h = E_{\text{rate}} \cdot \sqrt{A(x, z)} \cdot S_{\max} \cdot \Delta t$$
where $E_{\text{rate}}$ is modulated by `FluvialErosionRateSliderId`. This formula causes rivers to carve gentle, broad valleys in lowlands and steep, dramatic gorges in mountainous uplands.

---

## 3. Continuous Slider Integration

| Slider ID | Slider Name | Physical Range | Behavioral Effect |
|---|---|---|---|
| `529` | `FluvialErosionRateSliderId` | `0.1x .. 5.0x` | Multiplier on bedrock incision speed, deepening canyons over geological time. |
| `530` | `DrainageBasinThresholdSliderId` | `0.2x .. 2.0x` | Upstream catchment area needed before a trickle becomes a formal river channel. |

---

## 4. Fluid Slurry Alluvial Fan Erosion & Sediment Transport (`FluidSlurryErosionEngine.cs`)

Located in [`src/Staging/FluidSlurryErosion/`](../../src/Staging/FluidSlurryErosion/):
- **Shields Parameter & Incipient Motion:** Sediment entrainment threshold governed by dimensionless bed shear stress:
  $$\theta = \frac{\tau_b}{(\rho_s - \rho_w) g D_p}$$
  Where $\tau_b = \rho_w g R S$ is bottom shear stress, $\rho_s$ is sediment particle density ($2650\text{ kg/m}^3$), $\rho_w$ is fluid density ($1000\text{ kg/m}^3$), and $D_p$ is mean grain diameter ($0.002\text{ m}$).
- **Erosion & Deposition Mass Exchange:**
  - When $\theta > \theta_c$ (critical Shields value $\approx 0.045$), bedrock and soil voxels scour into fluid slurry:
    $$\Delta m_{\text{erode}} = k_e (\theta - \theta_c)^{1.5} \Delta t$$
  - When $\theta < \theta_c$, suspended sediment settles into alluvial fan silt layers:
    $$\Delta m_{\text{deposit}} = w_s C_{\text{sed}} \Delta t$$
    Where $w_s$ is settling velocity derived from Stokes' law and $C_{\text{sed}}$ is local sediment concentration.
- **Rouse Concentration Profile:** Vertical concentration gradient across subterranean channels:
  $$\frac{C(y)}{C_a} = \left(\frac{h - y}{y} \frac{a}{h - a}\right)^Z, \quad Z = \frac{w_s}{\kappa u_*}$$
- **Authentic Alluvial Fan Formation:** Slurry spilling from steep cavern pipes into wide chambers decelerates rapidly ($S \downarrow, \theta < \theta_c$), depositing cone-shaped alluvial fans of arable `SoilSilt` for mushroom farming.

---

## 5. 3D Granular Debris Flow & Dynamic Angle of Repose Talus Avalanche (Scenario 42)

Located in [`src/Chimera.Core/Macro/Granular/GranularAvalanchePhysicsEngine.cs`](../../src/Chimera.Core/Macro/Granular/GranularAvalanchePhysicsEngine.cs):
- **Mohr-Coulomb Angle of Repose Stability:** Loose particulate piles remain stable strictly below material internal friction limits:
  $$\tan\theta \le \tan\phi_{\text{repose}}$$
  Where $\phi = 32^\circ$ for dry sand, $35^\circ$ for bulk gravel, and $40^\circ$ to $45^\circ$ for angular blasted granite scree.
- **Critical Slip Threshold & Pairwise Mass Slumping:** When excavation, mining, or cave-ins produce over-steepening ($\Delta h > \Delta h_{crit} = \Delta x \tan\phi$), loose particulate volumes dynamically cascade downstream:
  $$V_{\text{slump}} = \frac{1}{2} (\Delta h - \Delta h_{crit}) \cdot \Delta x^2$$
- **Downhill Kinetic Acceleration:** Sliding particulate mass accelerates according to:
  $$a = g(\sin\theta - \tan\phi \cos\theta)$$
- **Dynamic Kinetic Impact Forces:** Cascading debris imposes dynamic impact pressure against structural supports or mining colonists:
  $$F_{\text{impact}} = \frac{1}{2}\rho_{\text{bulk}} v^2 A$$
  Delivering $1,240\text{ N}$ at $1.85\text{ m/s}$, capable of damaging unbraced wooden posts or knocking back miners.
- **Strict Mass Conservation & Zero GC Allocation:** Cellular transfer maintains total material volume ($\Delta V = 0$), depositing natural talus aprons with 0-byte steady-state GC allocation across 60Hz discrete tick evaluations.

