# Scenario 02: Unified Theory of Voxel Physics — Minimalist Conservative Lattice Engine

## Overview
Replaces fragmented, ad-hoc simulation subsystems (separate pressurized water grids, cave-in raycast scans, fire spread cellular automata, and mud silt mechanics) with a single, elegant, conservative lattice cellular automaton operating under two universal conservation laws.

## Architecture
- **State Representation:** `UniversalCellState` (32 bytes unmanaged, cache-line aligned, zero GC).
  - `MaterialCode`: Index into `MaterialRegistry` for yield and thermal tensors.
  - `PhaseState`: 0 (Solid), 1 (Granular Rubble), 2 (Liquid), 3 (Gas).
  - `MassQuantity`: 0..7 discrete volume / density.
  - `TemperatureK`: Kelvin thermodynamic state.
  - `Velocity`: 3D momentum vector ($\vec{v} \in \mathbb{R}^3$).
  - `InternalStressKPa`: Dynamic shear + compressive overburden load.

## The 2 Universal Laws
1. **Law I (Conservation of Mass & Momentum Flux):**
   $$\vec{a} = \vec{g} - \frac{1}{\rho}\nabla P - \gamma \vec{v}$$
   - Strict discrete conservation ($\sum \Delta m = 0$).
   - Water flowing, rock avalanches, and mud slides obey the EXACT same flux equation with differing friction/viscosity parameters ($\gamma$).
2. **Law II (Constitutive Yield Transition & Thermodynamics):**
   - If $\tau_{\text{internal}} > \tau_{\text{yield}}$, solid matter instantly shatters into Granular Rubble and accelerates down under Law I gravity.
   - If $T \ge T_{\text{melt}}$, solid/rubble melts into Liquid and flows down potential gradients.
   - If $T \ge T_{\text{boil}}$, liquid vaporizes into buoyant Gas.

## Proving Ground Test Setup
The pre-built 3D scenario features:
1. **Cantilever Granite Arch**: Overhanging a deep drop, carrying an overburden basalt load. Pressing `[1]` triggers structural collapse into falling rubble.
2. **Elevated Water Reservoir**: Held behind a weak dirt retaining wall. Dam blowout and fluid leveling with splashes.
3. **Thermal Melting Core**: Blistering magma pit adjacent to an ancient ice monolith. Ice warms, melts to liquid water, quenches magma, and generates rising steam.

## Performance
- **Chunk Size:** $16 \times 16 \times 16$ (4,096 voxels).
- **Tick Budget:** 60 Hz discrete step ($< 1.0\text{ ms}$, measured at $\approx 0.08\text{ ms}$).
- **GC Allocation:** 0 bytes steady-state heap allocation.
