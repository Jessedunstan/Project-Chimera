# Dwarf Fortress Material Tensors & Combat Physics
**Project Chimera — Living Sub-Wiki**  
**Category:** Dwarf Fortress Simulation | Materials & Combat  
**Source Implementation:** [`src/Staging/DwarfFortress/Materials/`](../../src/Staging/DwarfFortress/Materials/)

---

## 1. The Six Mechanical Stress Deformation Tensors

In Dwarf Fortress, physical materials (metals, rocks, woods, bones, cloth, and gems) are not characterized by arbitrary "defense" or "attack" integers. Instead, every material possesses **six distinct physical stress deformation tensors**, each specifying three critical mechanical thresholds:

$$\text{Mechanical Tensor} = \{\sigma_y\text{ (Yield)}, \sigma_f\text{ (Fracture)}, \epsilon_y\text{ (Strain at Yield)}\}$$

```mermaid
classDiagram
    class DfMaterialTensor {
        +ushort MaterialCode
        +float SolidDensity
        +float SpecificHeat
        +float MeltingPointK
        +float BoilingPointK
        +float IgnitePointK
        +float ImpactYield
        +float ImpactFracture
        +float CompressiveYield
        +float CompressiveFracture
        +float TensileYield
        +float TensileFracture
        +float TorsionYield
        +float TorsionFracture
        +float ShearYield
        +float ShearFracture
        +float BendingYield
        +float BendingFracture
        +float MaxEdge
        +TensileYoungsModulusPa
        +ShearModulusPa
        +PoissonsRatio
        +BulkModulusPa
    }
```

### 1.1 The 6 Stress Modes
| Stress Tensor | DF Raw Tokens | Physical Deformation Mode | Real-World Application in Chimera |
|---|---|---|---|
| **Impact** | `IMPACT_YIELD`<br>`IMPACT_FRACTURE`<br>`IMPACT_STRAIN_AT_YIELD` | Dynamic shockwave and impulse loading. | Warhammer strikes, mace impacts, falling boulders, cave-ins. |
| **Compressive** | `COMPRESSIVE_YIELD`<br>`COMPRESSIVE_FRACTURE`<br>`COMPRESSIVE_STRAIN_AT_YIELD` | Uniaxial crushing force pressing material together. | Structural pillars supporting cavern ceilings, weight of overburden rock. |
| **Tensile** | `TENSILE_YIELD`<br>`TENSILE_FRACTURE`<br>`TENSILE_STRAIN_AT_YIELD` | Longitudinal pulling force stretching material apart. | Drawbridges, ropes, projectile impact rebound, armor stretching. |
| **Torsion** | `TORSION_YIELD`<br>`TORSION_FRACTURE`<br>`TORSION_STRAIN_AT_YIELD` | Rotational twisting along longitudinal axis. | Drill bits, joint wrenching, creature bite twists. |
| **Shear** | `SHEAR_YIELD`<br>`SHEAR_FRACTURE`<br>`SHEAR_STRAIN_AT_YIELD` | Transverse cutting force sliding layers past one another. | Sword cuts, battleaxe chops, spear thrusts, shearing scissors. |
| **Bending** | `BENDING_YIELD`<br>`BENDING_FRACTURE`<br>`BENDING_STRAIN_AT_YIELD` | Flexural moment perpendicular to structural axis. | Horizontal floor spans, weapon shaft resilience, lever mechanisms. |

---

## 2. Derivation of Isotropic Elastic Moduli

From the DF raw tokens, the isotropic elastic constants are derived deterministically in standard SI units (Pascals, $\text{Pa}$):

### 2.1 Young's Modulus ($E$)
Dwarf Fortress defines strain at yield as a dimensionless integer scaled such that:
$$E = \frac{\sigma_{\text{tensile\_yield}}}{\epsilon_{\text{tensile\_strain}}} \times 10^8\text{ Pa}$$
*Example (Steel):*
$$\sigma_y = 752,500\text{ kPa}, \quad \epsilon_y = 717 \implies E = \frac{752,500}{717} \times 10^8 \approx 1.05 \times 10^{11}\text{ Pa} \ (105\text{ GPa})$$

### 2.2 Shear Modulus ($G$)
$$G = \frac{\sigma_{\text{shear\_yield}}}{\epsilon_{\text{shear\_strain}}} \times 10^8\text{ Pa}$$

### 2.3 Poisson's Ratio ($\nu$) and Bulk Modulus ($K$)
Using classical isotropic elasticity relations:
$$\nu = \frac{E}{2G} - 1 \quad (\text{clamped between } 0.05 \text{ and } 0.49)$$
$$K = \frac{E}{3(1 - 2\nu)}$$

---

## 3. Edged Strike Physics: Shear Penetration vs. Deflection

Edged weapons (swords, axes, spears) focus momentum into an extremely narrow contact area, generating massive localized shear stress.

```mermaid
flowchart TD
    Strike["Edged Strike: Momentum p = m * v"] --> Edge["Apply Sharpness Multiplier: S = MaxEdge / 10000"]
    Edge --> Area["Concentrate over Contact Area A (e.g. 15-50 mm^2)"]
    Area --> Stress["Compute Applied Shear Stress: tau = (p * S) / (A * dt)"]
    Stress --> Check{"tau vs Target Shear Yield & Fracture"}
    Check -- "tau < ShearYield" --> Deflect["Deflected: Armor Repels Blade. Converted to Minor Blunt Bruise."]
    Check -- "ShearYield <= tau < ShearFracture" --> Partial["Plastic Deformation: Dented / Partial Cut."]
    Check -- "tau >= ShearFracture" --> Pierce["Fracture Piercing: Complete Armor Penetration & Tissue Severing."]
```

### 3.1 Mathematical Formulation
1. **Strike Momentum:** $p = m \cdot v$ (where $m$ is weapon mass, $v$ is strike velocity).
2. **Sharpness Ratio:** $S = \frac{\text{MaxEdge}}{10,000.0}$.
3. **Applied Shear Stress ($\tau_{\text{applied}}$):**
   $$\tau_{\text{applied}} = \frac{p \cdot S}{A_{\text{contact}} \cdot \Delta t_{\text{impact}}}$$
   where $\Delta t_{\text{impact}} \approx 1\text{ ms} = 0.001\text{ s}$.
4. **Penetration Depth ($d$):**
   - If $\tau_{\text{applied}} < \text{ShearYield}_{\text{target}}$: $d = 0\text{ mm}$ (Deflected).
   - If $\text{ShearYield}_{\text{target}} \le \tau_{\text{applied}} < \text{ShearFracture}_{\text{target}}$:
     $$d = t_{\text{layer}} \cdot \frac{\tau_{\text{applied}} - \text{ShearYield}_{\text{target}}}{\text{ShearFracture}_{\text{target}} - \text{ShearYield}_{\text{target}}}$$
   - If $\tau_{\text{applied}} \ge \text{ShearFracture}_{\text{target}}$:
     $$d = t_{\text{layer}} \cdot \frac{\tau_{\text{applied}}}{\text{ShearFracture}_{\text{target}}}$$
     (If $d \ge t_{\text{layer}}$, armor is completely pierced).

---

## 4. Blunt Impact Physics: Kinetic Shockwave & Shattering

Blunt weapons (warhammers, maces, morningstars, falling boulders) do not cut armor. Instead, they transfer kinetic shockwaves through the armor into underlying bones and structures.

### 4.1 Kinetic Energy & Density Transfer
1. **Kinetic Energy:** $E_k = \frac{1}{2} m v^2$.
2. **Peak Force:** $F_{\text{peak}} = \frac{p}{\Delta t_{\text{impact}}}$ ($\Delta t \approx 2\text{ ms}$).
3. **Effective Compressive/Impact Stress:**
   $$\sigma_{\text{applied}} = \frac{F_{\text{peak}}}{A_{\text{contact}}} \cdot \left(\frac{\rho_{\text{striker}}}{\rho_{\text{iron}}}\right)$$
   *Critical Dwarf Fortress Insight:* Denser striker metals (e.g., Platinum $\rho = 21,450\text{ kg/m}^3$ vs. Iron $\rho = 7,850\text{ kg/m}^3$) generate significantly higher shockwave transmission! A Platinum warhammer shatters skulls where an Iron warhammer merely dents helmets.

---

## 5. Universal Kinetic Striker Engine & Continuous StrikerGeometry

In `Chimera.Core.Macro.Materials`, discrete weapon/tool enums are abolished in favor of the continuous **`StrikerGeometry`** unmanaged struct:
- $\text{MassKg}$ ($kg$): total tool/weapon/head mass.
- $\text{VelocityMs}$ ($m/s$): swing or impact velocity.
- $\text{ContactAreaMm2}$ ($mm^2$): effective contact area at the leading tip/edge.
- $\text{SharpnessRatio}$: dimensionless sharpness multiplier ($1.0 = \text{standard razor}$, $0.85 = \text{pickaxe chisel tip}$, $0.02 = \text{blunt hammer face}$, $\ge 2.0 = \text{obsidian/adamantine}$).
- $\text{BallisticDragCoefficient}$ ($C_d$): dimensionless aerodynamic drag coefficient ($0.47$ for boulders, $0.20-0.25$ for arrows/spears).
- $\text{SectionalDensity}$ ($kg/m^2$): ratio of mass to cross-sectional area, governing aerodynamic drag deceleration.

```mermaid
flowchart LR
    Striker["StrikerGeometry\n(Mass, Velocity, ContactArea, Sharpness, Cd, SD)"] --> Engine["UniversalKineticStrikerEngine\ntau = (p * sharpness) / (area * dt)"]
    Engine --> Voxel["Voxel Excavation (Mining)\n(Rock / Soil / Ore Fracture)"]
    Engine --> Anatomy["Anatomical Striking\n(Skin -> Fat -> Muscle -> Bone)"]
    Engine --> Shrapnel["Secondary Shrapnel Dispersion\n(tau >= ShearFracture Rock Splinters)"]
    Shrapnel --> Anatomy
```

### 5.1 The Unified Shear Stress Equation
Both mining voxel excavation and creature combat striking are governed by the exact same physical law:
$$\tau = \frac{\text{momentum} \times \text{sharpness}}{\text{area} \times \Delta t_{\text{impact}}}$$
- **Voxel Excavation:**
  - $\tau < \text{ShearYield}$: Deflected; 0 excavation progress, tool bounces.
  - $\text{ShearYield} \le \tau < \text{ShearFracture}$: Plastic chipping; surface spalling & strain accumulation.
  - $\tau \ge \text{ShearFracture}$: Catastrophic fracture; rock cell is cleanly excavated into rubble and replaced with `Voxel.Air`.
- **Secondary Unmanaged Shrapnel Dispersion:**
  - When high-kinetic projectiles (catapult boulders, ballista spears, arrows, falling cave-in rocks) shatter solid rock ($\tau \ge \text{ShearFracture}$), secondary unmanaged `ShrapnelFragment`s are generated.
  - Fragments carry remaining kinetic energy ($E_{\text{remaining}} = E_k - E_{\text{fracture}}$) into a hemispherical reflection cone around the impact normal.
  - Velocity attenuates via aerodynamic ballistic drag ($v(d) = v_0 \exp(-0.5 \rho (C_d / SD) d)$) before impacting nearby pawn anatomy.
- **Anatomical Tissue Penetration:**
  - Evaluates $\tau$ sequentially across concentric layers (Skin $\rightarrow$ Fat $\rightarrow$ Muscle $\rightarrow$ Bone).
  - Energy is consumed proportional to fracture volume: $\Delta E = \tau_{\text{fracture}} \times A_{\text{contact}} \times t_{\text{layer}}$.
  - If bone layer fractures with sufficient energy and mass $\ge 1.0\text{ kg}$, limb is cleanly severed with arterial hemorrhage!

---

## 6. Universal Slider Scaling for Materials & Strikers

In Project Chimera, materials and strikers scale dynamically via continuous `SliderId`:
- `StrikerMassMultiplier` ($526$): Continuous multiplier on striker mass ($0.2\times$ to $3.0\times$).
- `StrikerVelocityMultiplier` ($527$): Continuous multiplier on swing speed ($0.2\times$ to $3.0\times$).
- `StrikerSharpnessMultiplier` ($528$): Continuous multiplier on edge sharpness ($0.1\times$ to $4.0\times$).
- `ExcavationShearThresholdModifier` ($529$): Modulates rock matrix shear fracture resistance ($0.5\times$ to $2.0\times$).
- `AnatomicalShearToughnessModifier` ($530$): Modulates anatomical tissue toughness ($0.5\times$ to $2.0\times$).
- `StrikerDragMultiplier` ($531$): Modulates aerodynamic ballistic drag ($0.2\times$ to $3.0\times$).
- `ShrapnelDispersionMultiplier` ($532$): Modulates shrapnel fragmentation energy and speed ($0.2\times$ to $3.0\times$).
- `MaterialMetalTensileMultiplier` ($504$): Modulates metal tensile and shear strength by $0.5\times$ to $1.5\times$.

---

## 7. Structural Timber Framing & Stone Arch Masonry (`StructuralTimberFramingEngine.cs`)

Located in [`src/Chimera.Core/Construction/`](../../src/Chimera.Core/Construction/):
- **Law IV & V Voxel Primacy:** Load-bearing members exist as authentic discrete voxels in `VoxelWorld` (Oak Wood `MaterialId.WoodOak`, Granite `MaterialId.RockGranite`, Limestone `MaterialId.RockLimestone`).
- **Cantilever Beam Bending Mechanics:**
  Maximum flexural bending moment for a horizontal beam extending from a column support:
  $$M_{\max} = \frac{w L^2}{2} + P L$$
  Where $w$ is self-weight per meter ($\rho A g$), $L$ is cantilever span length, and $P$ is concentrated vertical load.
- **Diagonal Knee-Brace Moment Reduction:**
  Integrating a $45^\circ$ diagonal knee brace effectively halves the unsupported cantilever span ($L_{\text{eff}} = \frac{L}{2}$), reducing peak bending moment by $50\%\text{ to }75\%$:
  $$M_{\text{braced}} \le \frac{w (L/2)^2}{2} = \frac{M_{\max}}{4}$$
  Directing vertical loads into compressive thrust along the brace axis ($F_c = \frac{P}{\sin 45^\circ}$).
- **Granite Voussoir Arch & Keystone Thrust:**
  A semicircular voussoir arch transforms vertical ceiling overburden into purely compressive lateral thrust lines along the parabolic catenary curve:
  $$H = \frac{w L^2}{8 r}$$
  Where $H$ is horizontal thrust at the abutments and $r$ is arch rise. At the central keystone voussoir, bending moment drops to **$0\text{ N}\cdot\text{m}$**, eliminating tensile stress and preventing cavern roof collapses.

---

## 8. Structural Crack Lattice Propagation & Griffith Energy Release (`StructuralCrackPropagationEngine.cs`)

Located in [`src/Staging/StructuralCrackPropagation/`](../../src/Staging/StructuralCrackPropagation/):
- **Griffith Energy Release Criterion:** Crack propagation occurs when the strain energy release rate $G$ exceeds critical fracture energy $G_c$:
  $$G = \frac{\sigma^2 \pi a}{E} \ge G_c$$
  Where $\sigma$ is applied tensile/shear stress, $a$ is half-crack length, $E$ is Young's modulus, and $G_c$ is critical energy release rate ($J/\text{m}^2$).
- **Stress Intensity Factor ($K_I$):**
  $$K_I = Y \sigma \sqrt{\pi a} \ge K_{Ic}$$
  Where $Y$ is geometric boundary factor and $K_{Ic}$ is plane-strain fracture toughness.
- **Lattice Graph Micro-Cracks:**
  Tracks interconnected unmanaged crack nodes across discrete voxel faces. High overburden stress or kinetic strikes initiate micro-cracks ($a \approx 0.05\text{ m}$), which dynamically propagate along material grain orientations and grain boundaries until coalescing into macro-fracture faults and trigger catastrophic structural cave-ins.

