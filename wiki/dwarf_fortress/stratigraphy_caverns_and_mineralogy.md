# Geological Stratigraphy, Caverns & Mineralogy
**Project Chimera — Living Sub-Wiki**  
**Category:** Dwarf Fortress Simulation | Geology & Caverns  
**Source Implementation:** [`src/Staging/DwarfFortress/Geology/`](../../src/Staging/DwarfFortress/Geology/)

---

## 1. 4-Tier Geological Stratigraphy

Dwarf Fortress simulates realistic geology by organizing the earth's crust into four major petrological strata, each hosting distinct minerals and mineral veins:

```mermaid
flowchart TD
    Soil["1. Surface Soil & Humus (0 to 5m)<br>Loam, Sand, Clay, Silt, Peat"] --> Sed["2. Sedimentary Band (Depth 5m to 40m)<br>Limestone, Sandstone, Dolomite, Chalk, Shale"]
    Sed --> Met["3. Metamorphic Band (Depth 40m to 80m)<br>Marble, Quartzite, Slate, Gneiss, Schist"]
    Met --> Ign["4. Igneous Intrusive / Extrusive Band (Depth 80m+)<br>Granite, Diorite, Gabbro, Basalt, Obsidian"]
    Ign --> Cav["Subterranean Cavern System (3 Cavern Layers)"]
    Cav --> Magma["Magma Sea (Elevation <= 15m)"]
    Magma --> SMR["Semi-Molten Rock Bedrock (Elevation <= 3m)"]
    Magma --> Spire["Raw Adamantine Hollow Spires (Piercing the Underworld)"]
```

---

## 2. Host Rock Mineral Matrix & Vein Placement

Dwarf Fortress strictly enforces realistic geological host-rock associations. In Project Chimera, this is deterministically generated using 3D tubular ridge noise:

| Stratum Type | Primary Host Rocks | Characteristic Veins & Inclusions | DF Economic Significance |
|---|---|---|---|
| **Soil** | Loam, Sand, Clay, Peat | Alluvial sand, clay deposits | Farming, brickmaking, glassmaking |
| **Sedimentary** | Limestone, Dolomite, Chalk, Sandstone, Shale | **Bituminous Coal**, **Lignite**, **Hematite**, **Limonite** | Primary iron smelting hub; flux stone sources |
| **Metamorphic** | Marble, Quartzite, Slate, Gneiss, Schist | **Native Gold**, **Native Silver**, **Ruby**, **Sapphire** | High-value jewelry, noble furnishings, minting |
| **Igneous Extrusive** | Basalt, Obsidian, Andesite, Dacite | Native sulfur, volcanic glass | Surgical scalpel sharpness (`MaxEdge` 100,000) |
| **Igneous Intrusive** | Granite, Diorite, Gabbro | **Magnetite**, **Native Platinum**, **Malachite** | Massive iron clusters, highest density blunt weapons |
| **Kimberlite Pipes** | Kimberlite diatreme | **Diamond** gemstone clusters | Deep vertical cylindrical conduits cutting through crust |

---

## 3. The 3 Deep Cavern Biomes

Beneath the solid crust lie three distinct subterranean cavern layers, separated by stone partitions and interconnected by natural ramps, giant sinkholes, and underground rivers:

```mermaid
flowchart LR
    Surface["Surface Terrain"] --> Crust["Solid Upper Crust"]
    Crust --> C1["Cavern Layer 1 (Wet, Mud, Tower Caps, Troglodytes)"]
    C1 --> C2["Cavern Layer 2 (Fungal Forests, Spore Caps, Giant Fauna)"]
    C2 --> C3["Cavern Layer 3 (Deep Chasms, Magma Fissures, Forgotten Beasts)"]
    C3 --> MS["Magma Sea & Raw Adamantine Spires"]
```

### 3.1 Cavern Characteristics & Biome Types

In `DfCavernBiomeType.cs` and `DfCavernStratigraphyGenerator.cs`, the subterranean strata are categorized into 3 distinct procedural cavern biomes:

1. **Cavern Layer 1 — Spore Forest (`DfCavernBiomeType.SporeForest`, $y = 75 - 95\text{m}$):**
   - Dense subterranean fungal jungles, massive multi-tile spore trunks, and spore trees.
   - Flora: Tower caps (subterranean timber), sweet pods, quarry bushes, goblin-cap (crimson fungus).
   - Fauna: Blind cave bears, troglodytes, giant bats.
2. **Cavern Layer 2 — Sunken Sea (`DfCavernBiomeType.SunkenSea`, $y = 45 - 70\text{m}$):**
   - Vast subterranean lakes, high humidity, submerged gravel beds, and Nether-Cap groves.
   - Flora: Nether-cap (perpetual $10,000\text{ Urist}$ freezing wood creating natural ice dams), fungiwood.
   - Fauna: Giant olms, subterranean toad riders, voracious cave crawlers.
3. **Cavern Layer 3 — Adamantine Abyss (`DfCavernBiomeType.AdamantineAbyss`, $y = 16 - 40\text{m}$):**
   - Dangerous deep abyss, bottomless chasms, sheer magma fissures, and divine Adamantine hollow spires.
   - Flora: Deep spore lichen clinging to sheer rock cliffs.
   - Fauna: Deadly procedurally generated **Forgotten Beasts** wielding poisonous vapors, web-spinning, and diamond scales.

---

## 4. The Magma Sea & Raw Adamantine Hollow Spires

At the deepest layer of the world lies the ultimate reward and greatest danger of Dwarf Fortress:

### 4.1 The Magma Sea ($y \le 15\text{m}$)
- A colossal reservoir of molten magma ($12,000\text{ Urist}$) spanning the world's lower mantle.
- Eliminates the need for fuel in dwarf smelters and forges, but creates catastrophic risks of magma floods.
- Underlain by **Semi-Molten Rock (SMR)** ($y \le 3\text{m}$), an indestructible bedrock barrier.

### 4.2 Raw Adamantine Hollow Spires
- Divine cylindrical columns of pure **Adamantine** rising out of the magma sea into Cavern 3.
- Adamantine has near-zero density ($200\text{ kg/m}^3$), infinite edge sharpness ($100,000$), and virtually unbreakable tensile strength ($5,000,000\text{ kPa}$).
- **The Deadly Secret:** Every Adamantine spire is **hollow**. Mining into the central core breaches the hollow interior, opening an entrance to the Underworld and unleashing legions of demons into the fortress.

---

## 5. Continuous Slider Hooks

- `GeologicalAgeSliderId` ($256$): Modulates erosion and sedimentary stratum depth ($0.1\times$ to $10\times$).
- `MineralVeinAbundanceSliderId` ($261$): Scales frequency and thickness of ore veins ($0\times$ to $2.5\times$).
- `CavernFrequencySliderId` ($262$): Adjusts subterranean void volume and open cavern heights ($0.2\times$ to $2.0\times$).
- `TectonicActivitySliderId` ($257$): Increases volcanic extrusion and fault-line fracturing.

---

## 6. Subterranean Acoustic Resonance & Seismic Cavern Echoes (Scenario 41)

Located in [`src/Chimera.Core/Macro/Acoustics/SubterraneanAcousticResonanceEngine.cs`](../../src/Chimera.Core/Macro/Acoustics/SubterraneanAcousticResonanceEngine.cs):
- **Sabine Reverberation Equation (RT60):** Models the duration required for reflected acoustic sound energy to decay by $60\text{ dB}$:
  $$\text{RT60} = \frac{0.161 \cdot V}{A \cdot \alpha}$$
  Where $V$ is cavern chamber air volume ($\text{m}^3$), $A$ is boundary wall surface area ($\text{m}^2$), and $\alpha$ is rock acoustic absorption.
- **Rock Acoustic Absorption Coefficients:**
  - **Granite:** $\alpha = 0.015$ (highly reflective stone).
  - **Basalt:** $\alpha = 0.020$.
  - **Limestone:** $\alpha = 0.025$.
  - **Porous Soil/Clay:** $\alpha = 0.080$.
- **Helmholtz Cavern Resonator Frequency:** Natural cavity acoustic resonance is derived continuously from throat geometry:
  $$f_H = \frac{c}{2\pi} \sqrt{\frac{A_{\text{throat}}}{V \cdot L_{\text{neck}}}}$$
  Where $c = 343\text{ m/s}$ is the speed of sound in subterranean air.
- **Seismic Round-Trip Echo Delay:**
  $$t_{\text{echo}} = \frac{2 \cdot d_{\text{wall}}}{c} \times 1000\text{ ms}$$
- **Zero-Allocation Blittable Struct:** State is tracked in an unmanaged 44-byte struct (`SubterraneanAcousticResonanceState`, Pack = 4) with 0-byte steady-state GC allocation across 60Hz discrete ticks.

---

## 7. Volumetric 3D FDTD Acoustic Wave Propagation

Promoted to [`src/Chimera.Core/Macro/Acoustics/VolumetricAcousticWaveEngine.cs`](../../src/Chimera.Core/Macro/Acoustics/VolumetricAcousticWaveEngine.cs), this subsystem solves the 3D acoustic wave equation across discrete spatial cells using a Finite-Difference Time-Domain (FDTD) formulation:

$$\frac{\partial^2 p}{\partial t^2} = c^2 \nabla^2 p - 2\alpha \frac{\partial p}{\partial t}$$

### 7.1 Key Invariants & Parameters
- **Acoustic Pressure Field ($p$):** Tracked in Pascals relative to ambient reference pressure $p_0 = 20\,\mu\text{Pa}$ ($0\text{ dB SPL}$).
- **Courant-Friedrichs-Lewy (CFL) Stability:** Discrete integration step enforces the 3D acoustic CFL limit ($c \cdot \Delta t / \Delta x \le 1 / \sqrt{3}$).
- **Material Boundary Reflection & Occlusion:** Solid stone voxels reflect acoustic pressure with material-specific absorption coefficients ($\alpha_{\text{granite}} = 0.015$, $\alpha_{\text{limestone}} = 0.025$, $\alpha_{\text{soil}} = 0.080$). Occluded cavern chambers experience dynamic sound attenuation and low-pass filtering.
- **0-Byte GC Delta:** Double-buffered unmanaged pressure arrays (`_cells` and `_nextPressureBuffer`) operate over flat memory buffers without steady-state allocations.
