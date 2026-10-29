---
title: "Universal Slider Math Engine & Thermodynamics"
category: "simulation"
status: "stable"
last_updated: "2026-10-27"
owner_role: "slider-math-engine"
source_files:
  - "src/Chimera.Core/MathEngine/Thermodynamics/ReactionMatrix.cs"
  - "src/Chimera.Core/MathEngine/Thermodynamics/SpellPhysicsMath.cs"
  - "src/Chimera.Core/MathEngine/Social/SocialMath.cs"
  - "src/Chimera.Core/Contracts/ISliderModifiable.cs"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
---

# Universal Slider Math Engine & Thermodynamics

[Wiki Home](../README.md) > Simulation > Slider Math Engine

---

## 1. Core Philosophy: Everything is a Continuous Slider

In Project Chimera, game entities, spells, materials, and physics do not branch on discrete hardcoded conditionals. Instead, **everything is a continuous mathematical slider**:

$$\text{Parameter} \in [0.0, 1.0] \quad \text{or explicit physical SI units } (\text{kg}, \text{K}, \text{N})$$

When an entity changes temperature, size, mass, or aggression, it scales continuous mathematical equations and shader uniforms. No new assets or special-case scripts are required.

---

## 2. Allometric Metabolic Scaling (Kleiber's Law)

Biological energy consumption and movement physics scale allometrically with body mass $M$:

$$\text{BasalMetabolicRate} = B_0 \cdot M^{\frac{3}{4}}$$

$$\text{MaxSprintForce} = F_0 \cdot M^{\frac{2}{3}}$$

$$\text{Inertia} = M \cdot a$$

- **Generational Size Loop:** Caloric deficit suppresses reproductive size sliders in offspring; caloric abundance promotes gigantism, until Kleiber's Law creates an insurmountable caloric wall.

---

## 3. Thermodynamic Reaction Matrix & Spell Vectors

Spells and environmental interactions are modeled as **Thermodynamic and Kinetic Force Vectors**:

$$\vec{V}_{\text{effect}} = \begin{bmatrix} \Delta T \\ \vec{F}_{\text{kinetic}} \\ \Phi_{\text{photonic}} \\ \Psi_{\text{acoustic}} \end{bmatrix}$$

```mermaid
flowchart LR
    Vector["Reaction Vector (dT, Force, Flux)"] --> Thermal{"Temperature Shift (dT)"}
    Thermal -->|dT > Ignition| Combustion["Ignition / Fire Particles\nMaterial Consumption"]
    Thermal -->|dT < Freezing| Freezing["Phase Shift: Water -> Ice\nKinetic Friction Reduction"]
    
    Vector --> Kinetic["Kinetic Impulse (F)"]
    Kinetic --> Blast["Displaces Entities & Fractures Brittle Voxels"]
    
    Vector --> Flux["Photonic Flux (Phi)"]
    Flux --> ShaderUniforms["Illuminates Dynamic Voxel Lighting Grid"]
```

### Phase Transition Evaluation
For any voxel with temperature $T$, melting point $T_m$, and boiling point $T_b$:
- If $T < T_m$: Solid phase ($Young's\ Modulus = E_{\text{solid}}$).
- If $T_m \le T < T_b$: Liquid phase (Viscous fluid mechanics, flow simulation).
- If $T \ge T_b$: Gas phase (Volumetric particle expansion, smoke/vapor).

---

## 4. Planckian Thermal Curve & Shader Integration

Blackbody thermal emission scales with temperature $T$ (Kelvin) via the Stefan-Boltzmann law:

$$P = \sigma \cdot T^4$$

The shader calculates blackbody chromaticity along the Planckian locus, shifting visually:
- $T < 500\text{ K}$: Non-luminous.
- $500\text{ K} - 1200\text{ K}$: Dull red to cherry red glow.
- $1200\text{ K} - 3000\text{ K}$: Bright orange to incandescent yellow.
- $3000\text{ K} +$: Blinding white-hot incandescence.

---

## 5. Acoustic Impedance & Work-Hardening Fatigue Continuum

Mechanical kinetic impacts, tool strikes, and voxel excavation operate along continuous physical sliders:

### 1. Acoustic Impedance Contact Duration ($dt$):
$$dt = \text{clamp}\left( \frac{2.0 \cdot R_{\text{tip}}}{\sqrt{E_{\text{target}} / \rho_{\text{target}}}}, 0.0002\text{ s}, 0.0030\text{ s} \right)$$
Deceleration duration $dt$ scales continuously between $0.2\text{ ms}$ (supersonic shockwave in stiff rock/metal) and $3.0\text{ ms}$ (cushioned deceleration in soft soils).

### 2. Work-Hardening Striker Degradation (Newton's Third Law):
$$\Delta \text{Sharpness} = k_{\text{dull}} \cdot \text{Slider}(533) \cdot J \cdot \left(\frac{H_{\text{target}} - H_{\text{striker}}}{H_{\text{target}}}\right)$$
Where $H = \text{ImpactYield}$ (indentation hardness in $kPa$) and $J$ is transferred impulse in $N \cdot s$.

### 3. Dedicated Macro Striker Sliders (Block 526–533):
- `526`: `StrikerMassMultiplier` ($0.2\times$ to $3.0\times$)
- `527`: `StrikerVelocityMultiplier` ($0.2\times$ to $3.0\times$)
- `528`: `StrikerSharpnessMultiplier` ($0.1\times$ to $4.0\times$)
- `529`: `ExcavationShearThresholdModifier` ($0.5\times$ to $2.0\times$)
- `530`: `AnatomicalShearToughnessModifier` ($0.5\times$ to $2.0\times$)
- `531`: `StrikerDragMultiplier` ($0.2\times$ to $3.0\times$)
- `532`: `ShrapnelDispersionMultiplier` ($0.2\times$ to $3.0\times$)
- `533`: `StrikerDullingRateModifier` ($0.1\times$ to $5.0\times$)
