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
