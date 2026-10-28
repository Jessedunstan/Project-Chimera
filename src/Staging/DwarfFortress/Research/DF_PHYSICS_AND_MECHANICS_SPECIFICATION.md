# Dwarf Fortress Macro-Simulation Reverse-Engineering & Architecture Specification
**Project Chimera — Staging Research Document**  
**Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Status:** In-Development Candidate Specification  
**Target:** Pure Unmanaged C# (.NET 8.0) in `src/Staging/DwarfFortress/`

---

## 1. Executive Summary & Objective

The objective of this module is to reverse-engineer and cleanly translate the entirety of Dwarf Fortress's physical, geological, metallurgical, hydrological, thermal, and historical simulation systems into deterministic, unmanaged C# for Project Chimera.

All candidate code developed under `src/Staging/DwarfFortress/` adheres strictly to:
1. **Zero Garbage Collection (GC) Allocations:** Hot simulation loops operate solely on unmanaged structs (`readonly struct`, `Span<T>`, fixed arrays, and native memory blocks).
2. **Deterministic 60 Hz Discrete Ticks:** Simulation time is indexed by `ulong microTickIndex` (60 Hz), with fixed stepped updates for thermal and hydrological diffusion.
3. **Model-View Decoupling:** Zero references to Godot scene trees, nodes, or rendering APIs. All spatial math uses `System.Numerics`.
4. **Continuous Slider Scaling:** Every material, rock stratum, hydraulic rate, and geothermal parameter is exposed through `SliderId : ushort` handles.

---

## 2. Dwarf Fortress Mechanical Stress Tensor Mathematics

In Dwarf Fortress, every material (metal, stone, wood, bone, gem, cloth) is governed by six distinct mechanical stress deformation tensors. Each tensor defines three critical physical thresholds:
1. **Yield Point ($\sigma_y$ in $kPa$):** The stress threshold at which permanent plastic deformation begins. Below this threshold, strain is purely elastic.
2. **Fracture Point ($\sigma_f$ in $kPa$):** The ultimate stress threshold at which the material ruptures or shatters completely.
3. **Strain at Yield ($\epsilon_y$, dimensionless raw integer scaled by $10^5$):** The strain at which yielding occurs. In DF, this dimensionless integer is defined such that:
   $$E = \frac{\sigma_y}{\epsilon_y} \times 10^8\text{ Pa}$$
   where $\sigma_y$ is in $kPa$ and $\epsilon_y$ is the raw DF token value.

### 2.1 The Six Mechanical Deformation Tensors
| Tensor | DF Yield Token | DF Fracture Token | DF Strain Token | Physical Meaning |
|---|---|---|---|---|
| **Impact** | `IMPACT_YIELD` | `IMPACT_FRACTURE` | `IMPACT_STRAIN_AT_YIELD` | Resistance to dynamic crushing and blunt shockwaves (maces, hammers, falls). |
| **Compressive** | `COMPRESSIVE_YIELD` | `COMPRESSIVE_FRACTURE` | `COMPRESSIVE_STRAIN_AT_YIELD` | Resistance to static load and crushing under immense weight (cave-ins, bedrock). |
| **Tensile** | `TENSILE_YIELD` | `TENSILE_FRACTURE` | `TENSILE_STRAIN_AT_YIELD` | Resistance to pulling forces and longitudinal elongation (stretching, ropes). |
| **Torsion** | `TORSION_YIELD` | `TORSION_FRACTURE` | `TORSION_STRAIN_AT_YIELD` | Resistance to rotational twisting along the longitudinal axis. |
| **Shear** | `SHEAR_YIELD` | `SHEAR_FRACTURE` | `SHEAR_STRAIN_AT_YIELD` | Resistance to transverse cutting and slicing forces (swords, axes, shears). |
| **Bending** | `BENDING_YIELD` | `BENDING_FRACTURE` | `BENDING_STRAIN_AT_YIELD` | Resistance to structural flexure and perpendicular transverse moments. |

### 2.2 Elastic Moduli Derivations
From the DF raw mechanical tokens, the isotropic elastic constants are derived deterministically:
- **Young's Modulus ($E$):**
  $$E = \frac{\text{TensileYield}}{\text{TensileStrainAtYield}} \times 10^8\text{ Pa}$$
- **Shear Modulus ($G$):**
  $$G = \frac{\text{ShearYield}}{\text{ShearStrainAtYield}} \times 10^8\text{ Pa}$$
- **Poisson's Ratio ($\nu$):**
  $$\nu = \frac{E}{2G} - 1$$
- **Bulk Modulus ($K$):**
  $$K = \frac{E}{3(1 - 2\nu)}$$

### 2.3 Edged Strike vs. Blunt Impact Mechanics
Dwarf Fortress models physical strikes based on weapon momentum, contact area, and the target's material tensors:

#### Edged Attacks (Cut / Slash / Pierce):
1. **Weapon Momentum ($p$):** Computed from weapon velocity $v$ and effective mass $m$:
   $$p = m \cdot v$$
2. **Contact Area ($A$):** Weapon edge profile (swords $\approx 20\text{ mm}^2$, spears $\approx 5\text{ mm}^2$, axes $\approx 100\text{ mm}^2$).
3. **Sharpness Multiplier ($S$):** Derived from `MAX_EDGE` token ($10,000$ for iron/steel, $100,000$ for diamond/adamantine).
4. **Effective Shear Stress ($\tau_{\text{eff}}$):**
   $$\tau_{\text{eff}} = \frac{p \cdot S}{A \cdot \Delta t_{\text{impact}}}$$
5. **Penetration Criteria:**
   - If $\tau_{\text{eff}} < \text{ShearYield}_{\text{target}}$: Deflected completely (no cut; converts remaining energy to blunt bruise).
   - If $\text{ShearYield}_{\text{target}} \le \tau_{\text{eff}} < \text{ShearFracture}_{\text{target}}$: Partial tearing / denting.
   - If $\tau_{\text{eff}} \ge \text{ShearFracture}_{\text{target}}$: Full penetration / severing cut.

#### Blunt Attacks (Hammer / Mace / Fall):
1. **Kinetic Energy ($E_k$):**
   $$E_k = \frac{p^2}{2m}$$
2. **Structural Deflection vs Fracture:**
   - Impact stress $\sigma_{\text{impact}} = \frac{F_{\text{peak}}}{A_{\text{contact}}}$.
   - If $\sigma_{\text{impact}} > \text{ImpactFracture}_{\text{target}}$: Bone / rock shatters into fragments.
   - If $\text{ImpactYield} \le \sigma_{\text{impact}} < \text{ImpactFracture}$: Structural bending and plastic deformation.

---

## 3. Subterranean Hydrology & Aquifers

Dwarf Fortress subterranean hydrology is characterized by damp stone, light/heavy aquifers, fluid pressure simulation, and hydro-thermal reactions:

### 3.1 Water Levels & Flow Dynamics
- Fluid volumes range from $0$ to $7$ (or continuous normalized $0.0$ to $1.0$ representing $m^3$ of fluid per $1\text{ m}^3$ voxel).
- **Evaporation:** Voxel water levels below $1/7$ exposed to warm air or sunlight evaporate over discrete tick intervals.
- **Gravity Flow:** Fluid immediately drops down if the cell below is unblocked and has capacity ($V_{\text{below}} < 7$).
- **Lateral Equalization:** Fluid equalizes with the 4 horizontal neighbors according to hydrostatic head differences:
  $$\Delta V = \min\left(V_{\text{source}} - V_{\text{target}}, \frac{V_{\text{source}} - V_{\text{target}}}{2}\right)$$
- **Pressurization (U-Tube / Siphon Effect):** Fluid fed from a high elevation head exerts vertical hydrostatic pressure, forcing fluid upwards through tunnels until the pressure head equilibrates.

### 3.2 Aquifer Permeability
- **Dry Strata:** Permeability $= 0$.
- **Damp Stone:** Adjacent to water bodies or aquifers; mining into it triggers damp warnings.
- **Light Aquifer:** Slowly seeps water into adjacent excavated tiles ($1/7$ water generated every $N$ ticks).
- **Heavy Aquifer:** High transmissivity porous stone (e.g. saturated sandstone/gravel). Generates up to $7/7$ water per tick into excavated cavities, requiring flash-freezing, cave-in plugs, or magma pumping to breach.

### 3.3 Hydro-Thermal Reaction Matrix (Water + Magma)
When water ($T \approx 10000\text{ Urist}$) contacts magma ($T \approx 12000\text{ Urist}$):
1. The water immediately boils into high-pressure **Steam** ($T > 10180\text{ Urist}$).
2. The magma rapidly cools below its melting point ($12000 \to <11500\text{ Urist}$), precipitating into **Obsidian** (solid extrusive rock).
3. If fluid pressure is confined, the rapid steam expansion generates acoustic shock and kinetic impulse.

---

## 4. Atmospheric & Subterranean Thermodynamics

### 4.1 The Degrees Urist Temperature Scale
Dwarf Fortress uses a proprietary integer temperature scale centered around water phase transitions:
- $10000\text{ Urist} = 0^\circ\text{C} = 273.15\text{ K}$ (Water Freezing Point)
- $10080\text{ Urist} \approx 21.1^\circ\text{C} = 294.26\text{ K}$ (Room Temperature)
- $10180\text{ Urist} \approx 36.7^\circ\text{C} = 309.82\text{ K}$ (Standard Body Temperature)
- $10212\text{ Urist} = 100^\circ\text{C} = 373.15\text{ K}$ (Water Boiling Point)
- $12000\text{ Urist} \approx 1111.1^\circ\text{C} = 1384.26\text{ K}$ (Standard Magma Temperature)

**Conversion Formula:**
$$T_{\text{Kelvin}} = \frac{T_{\text{Urist}} - 10000}{1.8} + 273.15$$
$$T_{\text{Urist}} = 10000 + (T_{\text{Kelvin}} - 273.15) \cdot 1.8$$

### 4.2 Geothermal Gradient & Heat Conduction
- **Geothermal Gradient:** Ambient subterranean temperature increases linearly with depth towards the mantle:
  $$T_{\text{ambient}}(y) = T_{\text{surface}} + \Gamma \cdot \max(0, y_{\text{surface}} - y)$$
  where $\Gamma \approx 0.15\text{ Urist/meter}$ (or $\approx 25^\circ\text{C/km}$).
- **Fourier Heat Conduction:** Heat conducts between adjacent voxels across surface area $A$:
  $$\frac{dQ}{dt} = -k \cdot A \cdot \frac{T_1 - T_2}{\Delta x}$$
  where $k$ is the material's thermal conductivity.
- **Phase Changes:**
  - Solid $\to$ Liquid at $T \ge \text{MeltingPointK}$ (absorbs latent heat of fusion).
  - Liquid $\to$ Gas at $T \ge \text{BoilingPointK}$ (absorbs latent heat of vaporization).
  - Flammability: Materials ignite into flames when $T \ge \text{IgnitePoint}$.

---

## 5. Geological Stratigraphy & 3-Tier Cavern System

Dwarf Fortress stratigraphy is divided into distinct geological zones:
1. **Soil & Subsoil (Elevation $y_{\text{surface}} - 5\text{m}$ to $y_{\text{surface}}$):** Loam, silt, clay, sand, peat.
2. **Sedimentary Strata:** Sandstone, limestone, shale, chalk, dolomite; hosts coal and iron ores.
3. **Metamorphic Strata:** Quartzite, marble, slate, gneiss; hosts gold, silver, gems.
4. **Igneous Intrusive & Extrusive:** Granite, diorite, gabbro, basalt, obsidian; hosts platinum, magnetite.
5. **The 3 Deep Cavern Layers:**
   - **Cavern 1 (Depth $30\text{m} - 50\text{m}$):** Shallow wet caverns, mud lakes, tower caps, troglodytes.
   - **Cavern 2 (Depth $60\text{m} - 90\text{m}$):** Dense subterranean fungal forests, goblin-caps, giant toads.
   - **Cavern 3 (Depth $100\text{m} - 140\text{m}$):** Deep chasm, cavern lakes, deadly forgotten beasts.
6. **Magma Sea & Semi-Molten Rock (SMR):**
   - Vast underground sea of liquid magma ($12000\text{ Urist}$).
   - Bedrock of Semi-Molten Rock (indestructible boundary layer).
7. **Raw Adamantine Hollow Spires:**
   - Vertical columns of pure Adamantine piercing upwards from the underworld through the Magma Sea.
   - Center of spire is hollow, containing the demonic underworld breach.

---

## 6. Historical Civilization Ledgers & World Chronicle

Dwarf Fortress records world history as an immutable directed graph of historical events:
- **Historical Figures:** Entity ID, species, birth tick, death tick, titles, kills, artifact bindings.
- **Civilization Entities:** Entity ID, race, government type, population count, territory polygons.
- **Historical Events:** Battles, site conquests, peace treaties, artifact creations, masterwork items, beast slayings.
- **Unmanaged Implementation:** Stored in flat unmanaged memory buffers indexed by monotonic 64-bit IDs, using `FixedString64` for zero-allocation strings.
