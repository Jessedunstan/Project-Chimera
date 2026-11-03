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
  - "src/Chimera.Core/Macro/Materials/StrikerGeometry.cs"
  - "src/Chimera.Core/Macro/Materials/UniversalKineticStrikerEngine.cs"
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
- **Compressive Stress:** `CompressiveYield`, `CompressiveFracture`, `CompressiveStrainAtYield`
- **Tensile Stress:** `TensileYield`, `TensileFracture`, `TensileStrainAtYield`
- **Torsion Stress:** `TorsionYield`, `TorsionFracture`, `TorsionStrainAtYield`
- **Shear Stress:** `ShearYield`, `ShearFracture`, `ShearStrainAtYield`
- **Bending Stress:** `BendingYield`, `BendingFracture`, `BendingStrainAtYield`
- **Max Edge Sharpness:** `MaxEdge` (integer sharpness coefficient, baseline 10,000; adamantine 100,000)

### Physical & Thermal Constants:
- **Solid Density:** $\rho\text{ in } kg/m^3$
- **Specific Heat:** $c\text{ in } J/(kg \cdot K)$
- **Melting & Boiling Points:** Internal Kelvin ($K$), with standard Urist conversion:
  $$T_K = \frac{T_U - 10000}{1.8} + 273.15$$
- **Young's Modulus ($E$):**
  $$E = \frac{\text{Yield}}{\text{StrainAtYield}} \times 10^8\text{ Pa}$$

---

## 4. Verified Deep-Simulation Macro Engine (`src/Staging/DwarfFortress/` -> `Chimera.Core.Macro`)

The comprehensive candidate implementation package has been fully audited and verified by the Committee of Specialists (`qa-peer-auditor`, `slider-math-engine`, `df-simulation`) under PRINCIPLE SKINNER:
1. **Full 6-Tensor Mechanical System (`DfMaterialTensor.cs`):** Complete yield, fracture, and strain-at-yield tensors across impact, compression, tension, torsion, shear, and bending, deriving Young's Modulus, Shear Modulus, Bulk Modulus, and Poisson's ratio.
2. **Edged & Blunt Combat Evaluator (`DfMaterialCalculations.cs`):** Exact continuum physics equations for edged blade cut penetration vs. shear fracture, and blunt trauma impact momentum transfer vs. shattering. Guarded against division-by-zero on equal yield/fracture limits.
3. **Subterranean Hydrology & Aquifers (`DfSubterraneanHydrologyEngine.cs`):** Discrete 0-7 fluid volumes, light and heavy aquifers, gravity drop, double-buffered lateral spreading, hydrostatic pressure heads, and hydrothermal obsidianization (water + magma -> obsidian solid rock). Strictly energy-conserving steam pressure dissipation.
4. **Atmospheric & Geothermal Thermodynamics (`DfThermodynamicsEngine.cs`):** Continuous geothermal gradient, Fourier thermal conduction, degrees Urist conversions, phase transitions (ice, water, steam, magma, obsidian), and flashpoint ignition stepping strictly via deterministic 60Hz micro-ticks (`FixedDeltaTime = 1.0f / 60.0f`).
5. **3-Tier Cavern Stratigraphy (`DfCavernStratigraphyGenerator.cs`):** Procedural generation of Cavern Layer 1 (shallow mud & spore caps), Cavern Layer 2 (fungal forests), Cavern Layer 3 (deep chasm), Magma Sea, Semi-Molten Rock (SMR), and hollow Adamantine Spires.
6. **Civilization Historical Chronicle Ledger (`DfHistoricalLedger.cs`):** Lock-free unmanaged native memory event chronicle with zero-allocation filtering, `ObjectDisposedException` safety, and `DfFixedString64`.
7. **Continuous Universal Sliders (`DfSliderDefinitions.cs`):** Strongly typed `SliderId` integration in block 500-599 (`GeologyAge`, `GeologyTectonicActivity`, `HydrologyAquiferPermeability`, `GeologyGeothermalGradient`, `MaterialMetalTensileMultiplier`, `GeologyMineralVeinAbundance`, `GeologyCavernFrequency`, `HydrologyFlowRate`, `ThermodynamicsAtmosphericConduction`).

---

## 5. Universal Kinetic Striker Engine & Continuous StrikerGeometry

In `Chimera.Core.Macro.Materials`, discrete weapon/tool enums are abolished in favor of the continuous **`StrikerGeometry`** unmanaged struct (`MassKg`, `VelocityMs`, `ContactAreaMm2`, `SharpnessRatio`, `StrikerMaterial`).

Both voxel excavation (mining) and anatomical flesh/bone striking are unified under the exact same shear stress equation:
$$\tau = \frac{\text{momentum} \times \text{sharpness}}{\text{area} \times \Delta t_{\text{impact}}}$$
Where:
- $\text{area} = \text{ContactAreaMm2} \times 10^{-6}\text{ m}^2$
- $R_{\text{tip}} = \sqrt{\text{area} / \pi}$ (effective striker tip radius in meters)
- $\tau_{\text{kPa}} = \frac{(\text{momentum} \times \text{sharpness}) / \Delta t}{\text{ContactAreaMm2} \times 10^{-3}}$

### Acoustic Impedance & Dynamic Contact Duration:
Rather than a constant impact duration, $\Delta t$ is calculated physically as a function of target acoustic speed:
$$c_{\text{target}} = \sqrt{\frac{E_{\text{target}}}{\rho_{\text{target}}}}$$
$$\Delta t = \text{clamp}\left(\frac{2.0 \cdot R_{\text{tip}}}{c_{\text{target}}}, 0.2\text{ ms}, 3.0\text{ ms}\right)$$
Where $E_{\text{target}}$ is the target material Young's modulus (in Pascals) and $\rho_{\text{target}}$ is solid density ($kg/m^3$). Hard, dense rocks and metals produce brief, intense deceleration impulses ($\sim 0.2\text{ ms}$), generating massive transient peak shear forces, while softer soils cushion impacts ($\sim 1.0\text{--}3.0\text{ ms}$).

### Plastic Strain Accumulation & Micro-Fissure Fatigue:
When a striker impacts rock with shear stress between yield and fracture ($\tau_{\text{yield}} \le \tau < \tau_{\text{fracture}}$):
- The rock does not immediately shatter, but undergoes plastic deformation and micro-fissuring.
- Residual micro-fissure strain is written into the 8-byte cell's **`Voxel.CustomData`** (`VoxelCustomData` bits 0..5, range $0..63$, where $63$ represents $100\%$ strain at fracture, $\approx 1.587\%$ resolution per quantum).
- Bits 6..7 independently store subterranean mud silt depth ($0..3$), guaranteeing absolute zero bit collisions between physical excavation fatigue and hydrological silt deposition.
- Subsequent strikes to the cell read prior accumulated damage from `Voxel.CustomData.StrainNormalized`, accumulating fatigue until the fracture threshold is reached and the voxel cleanly breaks into `Voxel.Air`.

### Newton's Third Law & Striker Dulling:
By Newton's third law, the counter-force exerted by the rock on the striker tip causes tool wear:
- Striking rock whose hardness ($H_{\text{target}}$) exceeds striker material hardness ($H_{\text{striker}}$) causes plastic blunting of the chisel/pick edge:
  $$\Delta \text{Sharpness} = k_{\text{dull}} \cdot J \cdot \left(\frac{H_{\text{target}} - H_{\text{striker}}}{H_{\text{target}}}\right)$$
  Where $J = \int F \, dt = \Delta p$ is transferred impulse in $N \cdot s$.
- Striking softer material ($H_{\text{target}} \le H_{\text{striker}}$) causes zero edge degradation.
- Tool degradation is strictly proportional to transferred impulse $J$.

### Catastrophic Fracture & Secondary Unmanaged Shrapnel Dispersion:
When high-kinetic projectiles (siege catapult boulders, ballista spears, arrows, falling cave-in rocks) impact solid rock at or above the shear fracture threshold ($\tau \ge \text{ShearFracture}$):
- The voxel is excavated into rubble (`Voxel.Air`), consuming fracture energy $E_{\text{fracture}} = \tau_{\text{fracture}} \cdot V_{\text{crater}}$.
- Residual kinetic energy $E_{\text{remaining}} = E_k - E_{\text{fracture}}$ is partitioned into secondary unmanaged **`ShrapnelFragment`** structs.
- Shrapnel splinters eject outward into the hemispherical reflection cone facing the surface normal $\vec{N}$.
- Each fragment carries razor sharpness ($1.2\times$ to $2.2\times$), aerodynamic drag ($C_d = 0.75$, $SD = 500\text{ kg/m}^2$), and inflicts flesh lacerations, arterial bleeding, and bone fractures on nearby pawn bodies.

### Continuous Sliders:
Fully integrated with `SliderId` identifiers 526–533:
- 526: `StrikerMassMultiplier` ($0.2\times$ to $3.0\times$)
- 527: `StrikerVelocityMultiplier` ($0.2\times$ to $3.0\times$)
- 528: `StrikerSharpnessMultiplier` ($0.1\times$ to $4.0\times$)
- 529: `ExcavationShearThresholdModifier` ($0.5\times$ to $2.0\times$)
- 530: `AnatomicalShearToughnessModifier` ($0.5\times$ to $2.0\times$)
- 531: `StrikerDragMultiplier` ($0.2\times$ to $3.0\times$)
- 532: `ShrapnelDispersionMultiplier` ($0.2\times$ to $3.0\times$)
- 533: `StrikerDullingRateModifier` ($0.1\times$ to $5.0\times$ fatigue wear rate)

---

## 6. Historical Chronicle Ledger (`HistoricalLedger.cs`)

World events (mine strikes, beast kills, migrations, battles) are recorded in an ultra-high-performance unmanaged ledger:
- **Allocation-Free Storage:** Backed by unmanaged native memory (`NativeMemory.AllocZeroed`).
- **Lock-Free Concurrency:** Parallel threads log events concurrently via `Interlocked.Increment`.
- **Cache-Optimized Strings:** Text descriptions use [`FixedString64`](../../src/Chimera.Core/Macro/History/FixedString64.cs), a 64-byte unmanaged UTF-8 buffer that never touches the garbage-collected heap.

---

## 7. Structural Integrity & Cave-In Mechanics (`DfStructuralIntegrityScanner.cs`)

Project Chimera breaks away from standard Minecraft float-physics by enforcing the **No-Floating-Blocks Invariant** and authentic Dwarf Fortress structural cave-in mechanics:

### 1. Cantilever Beam Bending Mechanics & Critical Span:
Every ceiling, overhang, and arch voxel is evaluated against Euler-Bernoulli cantilever beam fracture limits:
$$\sigma_{\max} = \frac{3 \rho g L^2}{t} \le \text{BendingFracture}$$
$$L_{\text{crit}} = \sqrt{\frac{\text{BendingFracture} \cdot t}{3 \rho g}}$$
Where:
- $\rho = \text{SolidDensity}$ ($kg/m^3$)
- $g = 9.81\text{ m/s}^2$
- $t = \text{beamThicknessMeters} = 1.0\text{ m}$
- $L_{\text{crit}}$ is the maximum safe unsupported span in meters (voxels).
- Typical values: Soil $< 3\text{ m}$, Sandstone $\approx 6.8\text{ m}$, Granite $\approx 10.1\text{ m}$, Obsidian $\approx 12.4\text{ m}$, Adamantine $> 50\text{ m}$.

### 2. Multi-Source BFS Support Propagation & No-Floating-Blocks Invariant:
When interactive mining occurs in `MainWorld.cs`:
1. `DfStructuralIntegrityScanner.ScanAndExecuteCaveIns` runs a bounded multi-source Breadth-First Search (BFS) starting from all column-grounded blocks (blocks whose column extends down to bedrock).
2. Any block disconnected from ground (floating island, cut pillar, or distance to nearest grounded pillar $> L_{\text{crit}}$) fails structural equilibrium.
3. Collapsing voxels are sorted by elevation ($Y$ ascending) and fall downward along $-\hat{Y}$ until impacting the solid floor below.
4. The airborne block is cleared (`Voxel.Air`), impact debris is placed on the floor (`Voxel(material)`), stacking naturally into rubble heaps.
5. Emits `DfCaveInEvent` records with kinetic energy:
   $$E_k = m g h = \rho V g (Y_{\text{start}} - Y_{\text{impact}})$$
6. Zero heap allocations ($0\text{ B GC}$) via pre-allocated thread-local buffers (`ThreadLocal<StructuralScanBuffers>`).
7. Presentation receives `CaveInEvents` in `WorldRenderSnapshot`, triggering tactical HUD warnings, audio rumble synthesis, and dirty mesh updates.

---

## 8. Subterranean Hydrology & Mud Silt Deposition (`DfSubterraneanHydrologyEngine.cs`)

Project Chimera models Dwarf Fortress conserved fluid dynamics and subterranean agriculture via [`DfSubterraneanHydrologyEngine.cs`](../../src/Chimera.Core/Macro/Hydrology/DfSubterraneanHydrologyEngine.cs) and [`SubterraneanHydrologyCoupler.cs`](../../src/Chimera.Core/Voxels/SubterraneanHydrologyCoupler.cs):

### 1. Conserved Cellular Fluid Mechanics:
- **0–7 Discrete Fluid Levels:** Discrete water and magma depths stepped deterministically at 10 Hz without floating-point drift.
- **Hydrostatic Pressure & Siphoning:** Water propagates through U-tubes and siphons upward under pressure heads.
- **Hydrothermal Obsidianization:** Contact between water and magma triggers instant phase change into solid obsidian blocks (`MaterialId.RockObsidian`) with steam venting.
- **Nether-Cap Permafrost Dams:** Nether-Cap chilled trunks flash-freeze adjacent water into solid ice dams.

### 2. Mud Silt Deposition & Subterranean Farming:
- **Receding Water Deposition:** When water drains or evaporates over solid rock floors, it leaves behind permanent `MudSiltDepth.ArableSporeSoil` (Level 3).
- **Zero Bit Collision:** Stored in bits 6..7 of `VoxelCustomData`, strictly isolating silt levels from micro-fissure strain (bits 0..5).
- **Visual Mud Patina:** Upward floor quads darken visually via `VoxelColorPalette.GetVoxelVertexColor` by up to $75\%$ towards rich peat/humus `RGB(0.18, 0.14, 0.10)`.
- **Mushroom Agriculture:** Bare dry rock floors reject spore planting; once silted by drained water, Hotbar Slot [7] immediately permits planting bioluminescent Plump Helmet crops.
- **Simulation Loop Coupling:** Stepped at 10 Hz for fluid kinetics, and synchronized at 1 Hz via `SynchronizeMudSiltToVoxelWorld` in `MainWorld.cs`.
