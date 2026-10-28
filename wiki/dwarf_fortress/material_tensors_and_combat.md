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

## 5. Universal Slider Scaling for Materials

In Project Chimera, materials are not locked into hardcoded discrete values. All tensors scale dynamically via continuous sliders:
- `MetalTensileMultiplierSliderId` ($260$): Modulates tensile and shear strength by $0.5\times$ to $1.5\times$.
- `GlobalBrittlenessSliderId`: Adjusts the ratio between compressive yield and tensile yield.
- `UniversalSharpnessSliderId`: Continuous multiplier on `MaxEdge` ($0.1\times$ to $5.0\times$).
