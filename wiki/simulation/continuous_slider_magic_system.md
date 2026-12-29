# Continuous Slider Magic System, Geometry Destruction & Universal GPU Particle System

## Architectural Overview
The **Continuous Slider Magic System** in Project Chimera is a unified, mathematical, and physical continuum that accomplishes all fantasy, literary, cinematic, and game magic through continuous slider permutations rather than hardcoded spells or discrete archetype scripts.

Following **Law I** (Zero-allocation pure C# simulation, discrete 60Hz ticks), **Law IV** (Voxel Primacy), **Law VIII** (Standard Controls & Anti-Fake Controls), and **Law XI** (Authentic Dwarf Fortress Thermodynamics), the system models magic as continuous mass-energy tensors acting directly upon the authoritative voxel substrate.

---

## 1. The Mathematical Spell Tensor (`SpellTensorDescriptor`)
Spells are defined as unmanaged blittable structs evaluated across discrete 60Hz microticks with 0-byte steady-state GC allocation:

| Dimension / Slider | Range | Physical Effect |
| :--- | :--- | :--- |
| **Vector Topology (`MagicVectorShape`)** | 0 to 5 | Geometry delivery pattern: Collimated Beam, Ballistic Orb, Conical Wave, Radial Shockwave, Celestial Cascade, Vortex Singularity. |
| **Cascade Count (`CascadeCount`)** | 1 to 16 | Number of simultaneous bolides/missiles cascading down in celestial showers. |
| **Substance Core (`MagicSubstanceCore`)** | 0 to 8 | Water, Magma, Granite, Steam, Lightning, Void, Force (Acoustic), Sunfire (Solar). |
| **Source Discipline (`MagicSourceDiscipline`)** | 0.0 to 1.0 | Ambient Extraction (zero mana in humid caves), Substrate Transmutation, Planar Conjuration. |
| **Thermal Enthalpy (`TemperatureKelvin`)** | 150K to 3000K | Authentic Dwarf Fortress phase state: Cryo Ice (<273K), Liquid (273-373K), Steam (373-1100K), Magma (1050-1700K), Solar Sunfire (>1700K). |
| **Mass Flow Rate (`MassFlowRateKgPerSec`)** | 0.1 to 100 kg/s | Continuous mass generation; determines momentum thrust ($F = \dot{m} v$) and kinetic power ($P = \frac{1}{2} \dot{m} v^2$). |
| **Muzzle Velocity (`MuzzleVelocityMps`)** | 1.0 to 65.0 m/s | Velocity of projected stream or bolides. |
| **Destructive Overpressure (`DestructiveYieldOverpressureKpa`)** | 0 to 50,000 kPa | Blast overpressure exceeding material yield strength pulverizes and craters geometry. |
| **Area of Effect (`AreaOfEffectRadiusM`)** | 0.5 to 16.0 meters | Spherical blast radius, dispersion boundary, or meteor-shower footprint. |
| **Brittleness Modifier (`BrittlenessModifier`)** | 0.01 to 5.0 | Modulates material yield stress (e.g. 0.04 reduces granite yield from 4,800 kPa to 200 kPa for rapid excavation). |
| **Gravity Tensor (`GravityTensorFactor`)** | -2.0 to +3.0 | Modulates local gravitational acceleration: -2.0g (levitation / singularity pull) to +3.0g (crushing hyper-gravity). |

---

## 2. Dynamic Geometry Destruction & Meteor Cascades
Implemented in `DynamicArcaneVoxelImpactEngine.cs`:
- **Radial Concussive Shockwaves (`ApplyRadialShockwaveDestruction`)**:
  - Distance-attenuated overpressure $P(r) = P_0 \cdot \max(0, 1 - r/R)$.
  - Any voxel whose material compressive/shear yield threshold is exceeded is pulverized into Air.
  - Concussive camera trauma shake is applied dynamically via `CameraController.AddTrauma`.
- **Celestial Meteor Showers (`ApplyCelestialMeteorCascade`)**:
  - Descends multiple incandescent bolides from the sky along a golden-angle phyllotaxis spiral.
  - Traces downward surface penetration, excavates overlapping craters, and spawns molten impact beds (liquid magma / obsidian).
- **Void Singularity Implosions (`ApplyVoidSingularityImplosion`)**:
  - Event-horizon gravitational collapse that pulls inward and annihilates all matter into the vacuum void.

---

## 3. Universal Slider-Driven GPU Particle System (`UniversalArcaneParticleEmitter.cs`)
To prevent bespoke particle asset duplication, a single, unified Godot 4 `GPUParticles3D` system is configured dynamically on the fly from the active spell tensor:
- **Continuous Color Spectrum**: Evaluates blackbody / thermodynamic color continuously from `TemperatureKelvin` and `SubstanceCore` (Cryo cyan-white, Steam billow, Flame orange-yellow, Lightning violet-cyan, Void cosmic purple, Force shockwave white).
- **Geometric Emission Modulation**:
  - `RadialShockwave`: Spherical 360° explosive burst with radial acceleration ($Explosiveness = 1.0$).
  - `CelestialCascade`: High box emitter raining bolides downward with hyper-gravity.
  - `ConicalWave`: Conical spray spreading with `DispersionRatio`.
  - `CollimatedBeam`: Pinpoint linear stream.
  - `VortexSingularity`: Toroidal ring emitter with inward negative radial acceleration pulling particles into a singular point.
- **Embodied Dynamic Lighting**: Synchronized `OmniLight3D` flashes with matching thermodynamic hue and tween-fades across the particle lifetime.

---

## 4. Controls & Tactile Integration
- **`[Q]` Key**: Standard immutable toggle between Mundane Hotbar (pickaxes, shovels, weapons) and Arcane Spell Hotbar.
- **`[M]` Key**: Opens the in-game Universal Arcane Spellcrafting Matrix Modal with real-time GPU SubViewport preview and instant physical telemetry.
- **Right-Click**: Casts the active spell, drains continuous mana/stamina ODE pools, applies voxel impact/cratering, and triggers the universal GPU particle emitter.
- **`[1-9]` Hotbar Slots**: 9 universal preset spells covering all archetypes (Cryo Lance, Hydro Jet, Steam Surge, Magma Blast, Radial Shockwave, Meteor Shower, Lightning Arc, Void Singularity, Terra Barrier).

---

## 5. Classical Thermodynamic Power, Mana Draw & Destabilization Hazards

Implemented in `src/Staging/ProceduralMagicSliders/ProceduralSpellTensorEngine.cs`:
- **Classical Power Equation**:
  $$P = \dot{m} \left(\frac{1}{2} v^2 + c_p |\Delta T| + g |\Delta h|\right) \times \Phi_{\text{entropy}}$$
  where:
  - $\dot{m}$: Mass flow rate ($\text{kg/s}$).
  - $v$: Muzzle velocity ($\text{m/s}$).
  - $c_p$: Specific heat capacity ($\text{J}/(\text{kg}\cdot\text{K})$): Water $4,184$, Magma $1,250$, Granite $790$, Steam $2,080$, Sunfire $5,200$.
  - $\Delta T$: Absolute delta between spell temperature and ambient temperature $|T_{\text{spell}} - T_{\text{ambient}}|$.
  - $\Phi_{\text{entropy}}$: Caster skill efficiency penalty factor ($\Phi = 1.0 + 2.5(1 - \text{SkillRank})$).
  - Instantaneous Mana draw: $1\text{ Mana/sec}$ per $10,000\text{ Watts}$ of thermodynamic energy.
- **Arcane Destabilization Hazards**:
  - `ThermalLeakage`: Exceeding allowable thermal bounds by $>25\%$ burns or flash-freezes caster extremities.
  - `CavitationRecoil`: Exceeding allowable muzzle velocity by $>30\%$ imparts violent kinetic recoil knocking the caster backward.
  - `AcousticResonance`: Exceeding yield overpressure thresholds by $>20\%$ generates low-frequency Helmholtz infrasound alerting subterranean fauna and triggering cantilever ceiling tremors.

---

## 6. Finite 12L Bucket Realism & Runic Phase Transducer

Implemented in `src/Chimera.Core/Macro/Items/FluidContainerDataTypes.cs`:
- **Strict 12L Finite Mass Conservation**:
  - Standard Iron-Banded Water Bucket holds exactly $12.0\text{L}$ ($0.012\text{m}^3$).
  - Tare mass: $2.50\text{kg}$ empty.
  - Gross mass: $14.50\text{kg}$ with water; $34.90\text{kg}$ with molten magma ($2.70\text{kg/L}$).
  - Empty containers refuse pouring; full containers refuse over-scooping.
- **Runic Spring Bucket (`RunicSpringBucket`, Archetype 57)**:
  - Inscribed with `RuneOfEndlessSpring`.
  - Operates as an atmospheric phase transducer condensing ambient moisture ($2.26\text{ mana/L}$ based on latent heat of condensation $P = \dot{m} L_v$).

---

## 7. Procedural Dwarf Fortress Spell Naming Algorithm

Procedurally synthesizes authentic Dwarf Fortress titles directly from continuous tensor parameters:
- Thermal prefix based on Kelvin temperature: `Absolute Frigid` (<220K), `Glacial Cryo` (<273K), `Temperate` (<330K), `Scalding` (<500K), `Blazing` (<1200K), `White-Hot Incandescent` (>=1200K).
- Vector shape noun: `Lance`, `Bolide`, `Torrent`, `Detonation`, `Meteor Shower`, `Singularity`.
- Overpressure suffix: `of Subterranean Shaping` (<1.2 MPa), `of Structural Fracture` (1.2-4.8 MPa), `of Granite Scouring` (4.8-15 MPa), `of Cataclysmic Pulverization` (>=15 MPa).
