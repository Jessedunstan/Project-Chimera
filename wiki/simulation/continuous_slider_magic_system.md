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
| **Substance Core (`MagicSubstanceCore`)** | 0 to 8 | Water, Magma, Granite, Steam, Lightning, Void, Force (Acoustic), Plasma (Solar). |
| **Source Discipline (`MagicSourceDiscipline`)** | 0.0 to 1.0 | Ambient Extraction (zero mana in humid caves), Substrate Transmutation, Planar Conjuration. |
| **Thermal Enthalpy (`TemperatureKelvin`)** | 150K to 3000K | Authentic Dwarf Fortress phase state: Cryo Ice (<273K), Liquid (273-373K), Steam (373-1100K), Magma (1050-1700K), Solar Plasma (>1700K). |
| **Mass Flow Rate (`MassFlowRateKgPerSec`)** | 0.1 to 100 kg/s | Continuous mass generation; determines momentum thrust ($F = \dot{m} v$) and kinetic power ($P = \frac{1}{2} \dot{m} v^2$). |
| **Muzzle Velocity (`MuzzleVelocityMps`)** | 1.0 to 65.0 m/s | Velocity of projected stream or bolides. |
| **Destructive Overpressure (`DestructiveYieldOverpressureKpa`)** | 0 to 50,000 kPa | Blast overpressure exceeding material yield strength pulverizes and craters geometry. |
| **Area of Effect (`AreaOfEffectRadiusM`)** | 0.5 to 16.0 meters | Spherical blast radius, dispersion boundary, or orbital shower footprint. |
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
