---
title: "Geological Stratigraphy & Raw Material Yield Tensors"
category: "simulation"
status: "stable"
last_updated: "2026-10-27"
owner_role: "df-simulation"
source_files:
  - "src/Chimera.Core/Macro/Geology/GeologicalStratigraphyGenerator.cs"
  - "src/Chimera.Core/Macro/Geology/StratigraphicLayerType.cs"
  - "src/Chimera.Core/Macro/Materials/RawMaterialProperties.cs"
  - "src/Chimera.Core/Macro/Materials/MaterialId.cs"
  - "src/Chimera.Core/Macro/History/HistoricalLedger.cs"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
---

# Geological Stratigraphy & Raw Material Physics (DF Foundation)

[Wiki Home](../README.md) > Simulation > Geology & Materials

---

## 1. Overview & Dwarf Fortress Lineage

Project Chimera models its macro-geological foundation directly on **Dwarf Fortress** geological science:
- Deterministic multi-tier stratigraphy (Soil, Sedimentary, Metamorphic, Igneous, Plutonic).
- Realistic host-rock ore vein placement (e.g. hematite and coal in sedimentary layers; gold and platinum in metamorphic/igneous veins).
- Full Dwarf Fortress physical yield and fracture tensors measured in SI units and converted into continuous mathematical sliders.

---

## 2. 4-Tier Geological Stratigraphy

The procedural generator [`GeologicalStratigraphyGenerator`](../../src/Chimera.Core/Macro/Geology/GeologicalStratigraphyGenerator.cs) computes rock strata and elevation deterministically from world seeds using coherent 3D noise:

```mermaid
flowchart TD
    A["Surface Layer: Soil & Humus (0 to 5m)"] --> B["Sedimentary Band (Coal, Limestone, Iron/Hematite)"]
    B --> C["Metamorphic Band (Marble, Quartzite, Slate, Gold/Silver)"]
    C --> D["Igneous Extrusive/Intrusive Band (Basalt, Granite, Gabbro, Platinum)"]
    D --> E["Plutonic Core & Mantle Spire (Magma & Raw Adamantine)"]
```

### Stratigraphic Layer Classification
| Layer Enum | Elevation Depth | Characteristic Host Rocks | Associated Mineral Veins |
|---|---|---|---|
| `Soil` | $0\text{ to }5\text{ m}$ | Loam, Sand, Clay, Silt, Peat | Topsoil, alluvial deposits |
| `Sedimentary` | Shallow-Mid | Limestone, Chalk, Dolomite, Sandstone | Bituminous Coal, Lignite, Hematite, Limonite |
| `Metamorphic` | Mid-Deep | Marble, Quartzite, Slate, Gneiss, Schist | Native Gold, Native Silver, Gemstones |
| `IgneousExtrusive`| Volcanic caps | Basalt, Obsidian, Andesite, Dacite | Volcanic glass, sulfur |
| `IgneousIntrusive`| Deep basement | Granite, Diorite, Gabbro | Magnetite, Native Platinum, Chromite |
| `PlutonicCore` | Deep mantle | Deep magma rock, mantle crust | Raw Adamantine spires |

---

## 3. Raw Material Yield Tensors & Physical Properties

All material definitions are stored in unmanaged struct [`RawMaterialProperties`](../../src/Chimera.Core/Macro/Materials/RawMaterialProperties.cs) matching DF mechanical tensors:

### Mechanical Yield & Fracture Tensors ($kPa$):
- **Impact Stress:** `ImpactYield`, `ImpactFracture`, `ImpactStrainAtYield`
- **Compressive Stress:** `CompressiveYield`, `CompressiveFracture`
- **Tensile Stress:** `TensileYield`, `TensileFracture`
- **Shear Stress:** `ShearYield`, `ShearFracture`
- **Max Edge Sharpness:** `MaxEdge` (integer sharpness coefficient)

### Physical & Thermal Constants:
- **Solid Density:** $\rho\text{ in } kg/m^3$
- **Specific Heat:** $c\text{ in } J/(kg \cdot K)$
- **Melting & Boiling Points:** Internal Kelvin ($K$), with standard Urist conversion:
  $$T_K = \frac{T_U - 10000}{1.8} + 273.15$$
- **Young's Modulus ($E$):**
  $$E = \frac{\text{Yield}}{\text{StrainAtYield}} \times 10^8\text{ Pa}$$

---

## 4. Historical Chronicle Ledger (`HistoricalLedger.cs`)

World events (mine strikes, beast kills, migrations, battles) are recorded in an ultra-high-performance unmanaged ledger:
- **Allocation-Free Storage:** Backed by unmanaged native memory (`NativeMemory.AllocZeroed`).
- **Lock-Free Concurrency:** Parallel threads log events concurrently via `Interlocked.Increment`.
- **Cache-Optimized Strings:** Text descriptions use [`FixedString64`](../../src/Chimera.Core/Macro/History/FixedString64.cs), a 64-byte unmanaged UTF-8 buffer that never touches the garbage-collected heap.
