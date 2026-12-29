# Dwarf Fortress Traps, Bridges & Bridge-Crusher Physics
**Project Chimera — Living Architectural Sub-Wiki**  
**Directory:** `wiki/dwarf_fortress/`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `Chimera.Core` & `Chimera.Core-Integrator` (PRINCIPLE SKINNER)

---

## 1. Executive Summary & Dwarven Mechanical Engineering

Bridges and pressure plates form the backbone of dwarven engineering defense in Dwarf Fortress. Bridges operate not merely as pathways across chasms, but as dynamic barriers and destructive machines. Most famously, a lowering Raising Bridge acts as the **"Dwarven Bridge-Crusher"**, generating near-infinite compressive crushing stress that deletes any item, fluid voxel, or non-megabeast creature beneath its footprint.

```mermaid
stateDiagram-v2
    [*] --> Lowered: Traversable Floor
    Lowered --> Raising: Signal Active (Open Command)
    Raising --> Raised: Vertical Wall Barrier (Raising) or Open Gap (Retracting)
    Raised --> Lowering: Signal Inactive (Close Command)
    Lowering --> BridgeCrushTouchdown: Touchdown on Footprint
    BridgeCrushTouchdown --> Lowered: Compress / Delete Submerged Entities
```

---

## 2. Mechanical Classifications & Physics

### Retracting vs. Raising Bridges
- **Retracting Bridge:** Expands or retracts into surrounding stone. When open, voxels become empty air, dropping walking entities into chasms, magma pools, or spike pits below.
- **Raising Bridge:** Hinged on a chosen side. When raised, forms a solid, unpassable vertical wall (immune to standard building destroyers). When lowered, drops with immense structural mass.

### The Dwarven Bridge-Crusher Invariant
In original Dwarf Fortress, lowering a drawbridge onto solid ground obliterates any items or regular creatures caught beneath it:
$$\sigma_{\text{crush}} = \infty, \quad \text{Volume} \to 0$$
In Project Chimera DoD staging, when `bridge.State == Lowering` completes its transition to `Lowered`, `BridgeCrushExecuted` flags true, causing all intersecting fluid volumes, debris items, and vulnerable creatures to be cleanly obliterated with zero residual corpses or debris, preventing clutter-induced lag.

### Pressure Plate Triggers
Pressure plates monitor weight ($M \ge M_{\text{threshold}}$) or fluid level ($D_{\text{fluid}} \ge 4$). Modulated by `PressurePlateSensitivitySliderId`, sensor pulses trigger mechanical link networks without GC memory allocation.

---

## 3. Continuous Slider Integration

| Slider ID | Slider Name | Physical Range | Behavioral Effect |
|---|---|---|---|
| `531` | `BridgeOperationSpeedSliderId` | `0.5x .. 3.0x` | Transition speed multiplier for bridge raising/lowering. |
| `532` | `PressurePlateSensitivitySliderId` | `0.2x .. 2.0x` | Sensor sensitivity scaling trigger mass/fluid threshold. |
